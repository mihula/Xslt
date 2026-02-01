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

    private Avt(object[] parts) { _parts = parts; }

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
                int end = FindClose(text, i + 1);
                if (end < 0) throw new XsltStaticException("XTSE0350", $"Unclosed '{{' in attribute value template '{text}'");
                if (lit.Length > 0) { parts.Add(lit.ToString()); lit.Clear(); }
                parts.Add(cc.XPath(text[(i + 1)..end], scope, el));
                i = end + 1;
            }
            else if (c == '}')
            {
                if (i + 1 < text.Length && text[i + 1] == '}') { lit.Append('}'); i += 2; continue; }
                throw new XsltStaticException("XTSE0350", $"Unmatched '}}' in attribute value template '{text}'");
            }
            else { lit.Append(c); i++; }
        }
        if (lit.Length > 0) parts.Add(lit.ToString());
        return new Avt(parts.ToArray());
    }

    /// <summary>Finds the '}' that closes an expression starting at <paramref name="start"/>, skipping string literals.</summary>
    private static int FindClose(string s, int start)
    {
        char quote = '\0';
        for (int i = start; i < s.Length; i++)
        {
            char c = s[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '\'' or '"') quote = c;
            else if (c == '}') return i;
        }
        return -1;
    }

    public string Evaluate(ExecContext ctx)
    {
        if (_parts.Length == 0) return "";
        if (_parts.Length == 1 && _parts[0] is string only) return only;
        var sb = new StringBuilder();
        foreach (var p in _parts)
        {
            if (p is string s) sb.Append(s);
            else sb.Append(Util.JoinAtomized(((XPathExpression)p).Evaluate(ctx.Dc), " "));
        }
        return sb.ToString();
    }
}

internal static class Util
{
    /// <summary>Atomizes the sequence and joins the string values with <paramref name="separator"/>.</summary>
    public static string JoinAtomized(ISequence seq, string separator)
    {
        int n = seq.Count;
        if (n == 0) return "";
        if (n == 1) return Atomics.AtomizeItem(seq[0]).StringValue;
        var sb = new StringBuilder();
        for (int i = 0; i < n; i++)
        {
            if (i > 0) sb.Append(separator);
            sb.Append(Atomics.AtomizeItem(seq[i]).StringValue);
        }
        return sb.ToString();
    }
}
