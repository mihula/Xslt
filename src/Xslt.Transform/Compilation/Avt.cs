using System.Text;
using System.Xml.Linq;
using Xslt.Transform.Runtime;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Compilation;

/// <summary>An attribute value template, compiled once: literal parts and XPath expressions.</summary>
internal sealed class Avt
{
    private readonly object[] _parts;   // string or XPathExpression
    private readonly bool _backwards;   // backwards-compatible behavior: only the first item of an expression's value is used

    private Avt(object[] parts, bool backwards) { _parts = parts; _backwards = backwards; }

    public bool IsConstant => _parts.Length == 0 || (_parts.Length == 1 && _parts[0] is string);

    public string Constant => _parts.Length == 0 ? "" : (string)_parts[0];

    public static Avt Compile(CompileContext cc, string text, Scope scope, XElement el)
    {
        var parts = new List<object>();
        var lit = new StringBuilder();
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '{')
            {
                if (i + 1 < text.Length && text[i + 1] == '{') { lit.Append('{'); i += 2; continue; }
                int end = FindClose(text, i + 1, cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30);
                if (end < 0) throw new XsltStaticException("XTSE0350", $"Unclosed '{{' in attribute value template '{text}'");
                // XSLT 3.0: an absent expression (nothing or only comments between the curly brackets) is the empty string.
                if (cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30 && IsBlank(text[(i + 1)..end])) { i = end + 1; continue; }
                if (lit.Length > 0) { parts.Add(lit.ToString()); lit.Clear(); }
                parts.Add(cc.XPath(text[(i + 1)..end], scope, el));
                i = end + 1;
            }
            else if (c == '}')
            {
                if (i + 1 < text.Length && text[i + 1] == '}') { lit.Append('}'); i += 2; continue; }
                throw new XsltStaticException("XTSE0370", $"Unmatched '}}' in attribute value template '{text}'");
            }
            else { lit.Append(c); i++; }
        }
        if (lit.Length > 0) parts.Add(lit.ToString());
        return new Avt(parts.ToArray(), scope.Backwards);
    }

    /// <summary>Finds the '}' that closes an expression starting at <paramref name="start"/>, skipping string literals.</summary>
    internal static int FindClose(string s, int start, bool nested = false)
    {
        char quote = '\0';
        int depth = 0; // XSLT 3.0: curly brackets nest inside the expression (map constructors, inline function bodies)
        int comments = 0; // XPath comments (: ... :) nest and may contain curly brackets
        for (int i = start; i < s.Length; i++)
        {
            char c = s[i];
            if (comments > 0)
            {
                if (c == ':' && i + 1 < s.Length && s[i + 1] == ')') { comments--; i++; }
                else if (c == '(' && i + 1 < s.Length && s[i + 1] == ':') { comments++; i++; }
                continue;
            }
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '\'' or '"') quote = c;
            else if (c == '(' && i + 1 < s.Length && s[i + 1] == ':') { comments++; i++; }
            else if (nested && c == '{') depth++;
            else if (c == '}') { if (depth == 0) return i; depth--; }
        }
        return -1;
    }

    /// <summary>True if an expression text is empty or only XPath comments and whitespace (an empty expression in a 3.0 value template).</summary>
    internal static bool IsBlank(string expr)
    {
        int i = 0;
        while (i < expr.Length)
        {
            if (char.IsWhiteSpace(expr[i])) { i++; continue; }
            if (expr[i] == '(' && i + 1 < expr.Length && expr[i + 1] == ':')
            {
                int depth = 1; i += 2;
                while (i < expr.Length && depth > 0)
                {
                    if (expr[i] == '(' && i + 1 < expr.Length && expr[i + 1] == ':') { depth++; i += 2; }
                    else if (expr[i] == ':' && i + 1 < expr.Length && expr[i + 1] == ')') { depth--; i += 2; }
                    else i++;
                }
                if (depth > 0) return false;
                continue;
            }
            return false;
        }
        return true;
    }

    /// <summary>Evaluates an attribute value template whose value must be yes or no; anything else is XTDE0030.</summary>
    public bool EvaluateYesNo(ExecContext ctx)
    {
        string v = Evaluate(ctx).Trim();
        return v switch
        {
            "yes" => true,
            "no" => false,
            "true" or "1" when ctx.Run.Model.ProcessorVersion == XsltProcessorVersion.Xslt30 => true,
            "false" or "0" when ctx.Run.Model.ProcessorVersion == XsltProcessorVersion.Xslt30 => false,
            _ => throw new XsltDynamicException("XTDE0030", $"The value '{v}' is not one of the permitted values (yes, no)"),
        };
    }

    public string Evaluate(ExecContext ctx)
    {
        if (_parts.Length == 0) return "";
        if (_parts.Length == 1 && _parts[0] is string only) return only;
        var sb = new StringBuilder();
        foreach (var p in _parts)
        {
            if (p is string s) sb.Append(s);
            else
            {
                var value = ((XPathExpression)p).Evaluate(ctx.Dc);
                sb.Append(_backwards ? Util.FirstAtomized(value) : Util.JoinAtomized(value, " "));
            }
        }
        return sb.ToString();
    }
}

internal static class Util
{
    /// <summary>The string value of the atomized first item (empty string for an empty sequence): XSLT 2.0 backwards-compatible behavior.</summary>
    public static string FirstAtomized(ISequence seq)
    {
        if (seq.Count == 0) return "";
        if (Atomics.IsTyped(seq[0])) return Atomics.Atomize(Seq.Of(seq[0])) is { Length: > 0 } typed ? typed[0].StringValue : "";   // SC8: a list-typed or nilled node of a schema-annotated tree
        return Atomics.AtomizeItem(seq[0]).StringValue;
    }

    /// <summary>
    /// Simple content (XSLT 2.0 section 5.7.2): zero-length text nodes are discarded, adjacent text nodes are merged, the sequence is
    /// atomized and the string values are joined with <paramref name="separator"/>.
    /// </summary>
    public static string JoinAtomized(ISequence seq, string separator)
    {
        seq = Maps.ItemRules.ExpandArrays(seq);   // XSLT 3.0: arrays atomize to their members (never happens in 2.0 mode)
        int n = seq.Count;
        if (n == 0) return "";
        if (n == 1) return Atomics.IsTyped(seq[0]) ? string.Join(separator, Atomics.Atomize(seq).Select(a => a.StringValue)) : Atomics.AtomizeItem(seq[0]).StringValue;
        var sb = new StringBuilder();
        bool first = true;
        StringBuilder? text = null;     // the merged run of adjacent text nodes
        void Emit(string s)
        {
            if (!first) sb.Append(separator);
            sb.Append(s);
            first = false;
        }
        void FlushText()
        {
            if (text is { Length: > 0 }) Emit(text.ToString());
            text = null;
        }
        for (int i = 0; i < n; i++)
        {
            var item = seq[i];
            if (item is INode { Kind: NodeKind.Text } t)
            {
                (text ??= new StringBuilder()).Append(t.StringValue);
                continue;
            }
            FlushText();
            if (Atomics.IsTyped(item)) { foreach (var a in Atomics.Atomize(Seq.Of(item))) Emit(a.StringValue); continue; }   // SC8: typed values of a schema-annotated node (a list type gives several, a nilled element none)
            Emit(Atomics.AtomizeItem(item).StringValue);
        }
        FlushText();
        return sb.ToString();
    }
}

