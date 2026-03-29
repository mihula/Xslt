using System.Text;
using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Variables;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Static;

/// <summary>
/// XSLT 3.0 static parameters and static variables (<c>static="yes"</c> on a top-level <c>xsl:param</c> or <c>xsl:variable</c>), and the
/// shadow attributes (<c>_name</c>) that are evaluated with them (XSLT 3.0 sections 9.5 and 3.14). Both are evaluated while the stylesheet
/// is loaded, in document order, so that <c>use-when</c> and later declarations can see them. Work package S1.
/// </summary>
internal sealed class StaticDeclarations
{
    /// <summary>The value of every static variable and parameter declared so far.</summary>
    public Dictionary<QName, ISequence> Values { get; } = [];

    /// <summary>The value of each static declaration element, so that the declaration handler can bind the same value at run time.</summary>
    public Dictionary<XElement, ISequence> ByElement { get; } = [];

    /// <summary>The <c>xsl:global-context-item</c> declaration, or null.</summary>
    public ContextItemDeclaration? GlobalContextItem { get; set; }

    /// <summary>True for an <c>xsl:param</c> or <c>xsl:variable</c> whose <c>static</c> attribute is true; an invalid value is XTSE0020.</summary>
    public static bool IsStatic(XElement el)
    {
        if (el.Name.Namespace != XsltNs.Xsl || el.Name.LocalName is not ("variable" or "param")) return false;
        var a = el.Attribute("static");
        if (a == null) return false;
        return a.Value.Trim() switch
        {
            "yes" or "true" or "1" => true,
            "no" or "false" or "0" => false,
            _ => throw new XsltStaticException("XTSE0020", $"The value '{a.Value}' of the static attribute is not yes, no, true, false, 1 or 0"),
        };
    }

    /// <summary>Evaluates a top-level static declaration and records its value (the element stays in the tree: it is also a global variable).</summary>
    public void Declare(CompileContext cc, XElement el)
    {
        var scope = cc.RootScopeFor(el);
        bool isParam = el.Name.LocalName == "param";
        var name = scope.ResolveQName(CompileContext.RequiredAttr(el, "name"), false, el);
        var select = el.Attribute("select");
        if (el.Nodes().Any())
        {
            if (select != null) throw new XsltStaticException("XTSE0620", $"The static {(isParam ? "parameter" : "variable")} ${name} has both a select attribute and content");
            throw new XsltStaticException("XTSE0010", $"The static {(isParam ? "parameter" : "variable")} ${name} must not have content");
        }
        bool required = isParam && el.Attribute("required") is { } r && YesNo(r);
        if (required && select != null) throw new XsltStaticException("XTSE0010", $"The required static parameter ${name} must not have a select attribute");
        if (el.Attribute("visibility") != null) throw new XsltStaticException("XTSE0090", $"The static {(isParam ? "parameter" : "variable")} ${name} must not have a visibility attribute");
        if (Values.ContainsKey(name)) throw new XsltStaticException("XTSE3450", $"The static variable ${name} is declared twice");
        var type = el.Attribute("as") is { } asAttr ? SeqType.Compile(cc, asAttr.Value, scope, scope.Backwards) : null;

        ISequence value;
        if (isParam && cc.Options.StaticParameters.TryGetValue(name, out var supplied))
            value = type == null ? supplied : type.Convert(supplied, VariableValue.ParameterTypeError, $"The value supplied for the static parameter ${name}");
        else if (required)
            throw new XsltStaticException("XTDE0050", $"No value was supplied for the required static parameter ${name}");
        else
        {
            value = select != null ? UseWhen.EvaluateStatic(cc, select.Value, scope, el) : type != null ? Seq.Empty : XsString.Of("");
            if (type != null)
            {
                bool absent = select == null;
                try { value = type.Convert(value, isParam ? VariableValue.ParameterDefaultError : VariableValue.VariableTypeError, $"The value of ${name}"); }
                catch (XsltDynamicException e) when (absent && isParam) { throw new XsltStaticException("XTDE0700", e.Message); }
                catch (XsltDynamicException e) { throw new XsltStaticException(isParam ? "XTDE0050" : e.ErrorCode, e.Message); }
            }
        }
        Values[name] = value;
        ByElement[el] = value;
    }

    private static bool YesNo(XAttribute a) => a.Value.Trim() switch
    {
        "yes" or "true" or "1" => true,
        "no" or "false" or "0" => false,
        _ => throw new XsltStaticException("XTSE0020", $"The value '{a.Value}' of the attribute {a.Name.LocalName} is not yes or no"),
    };

    // ------------------------------------------------------------------ shadow attributes

    /// <summary>
    /// Replaces every shadow attribute <c>_name</c> of an XSLT element by the attribute <c>name</c>, whose value is the shadow's value template
    /// evaluated statically (it wins over an attribute of the same name). Attributes of literal result elements are never shadows.
    /// </summary>
    public static void ResolveShadowAttributes(CompileContext cc, XElement el)
    {
        if (cc.Options.ProcessorVersion != XsltProcessorVersion.Xslt30 || el.Name.Namespace != XsltNs.Xsl) return;
        List<XAttribute>? shadows = null;
        foreach (var a in el.Attributes())
            if (a.Name.Namespace == XNamespace.None && a.Name.LocalName.Length > 1 && a.Name.LocalName[0] == '_' && XsltNs.IsNCName(a.Name.LocalName[1..]))
                (shadows ??= []).Add(a);
        if (shadows == null) return;
        var scope = cc.RootScopeFor(el);
        foreach (var a in shadows)
        {
            string value = EvaluateValueTemplate(cc, a.Value, scope, el);
            a.Remove();
            el.SetAttributeValue(a.Name.LocalName[1..], value);
        }
    }

    /// <summary>A static value template: <c>{expression}</c> parts evaluated now (the items joined by a space), <c>{{</c> and <c>}}</c> as escapes.</summary>
    private static string EvaluateValueTemplate(CompileContext cc, string text, Scope scope, XElement el)
    {
        var sb = new StringBuilder();
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '{')
            {
                if (i + 1 < text.Length && text[i + 1] == '{') { sb.Append('{'); i += 2; continue; }
                int end = Avt.FindClose(text, i + 1, nested: true);
                if (end < 0) throw new XsltStaticException("XTSE0350", $"Unclosed '{{' in the shadow attribute value '{text}'");
                string expr = text[(i + 1)..end];
                if (!Avt.IsBlank(expr)) sb.Append(Util.JoinAtomized(UseWhen.EvaluateStatic(cc, expr, scope, el), " "));
                i = end + 1;
            }
            else if (c == '}')
            {
                if (i + 1 < text.Length && text[i + 1] == '}') { sb.Append('}'); i += 2; continue; }
                throw new XsltStaticException("XTSE0370", $"Unmatched '}}' in the shadow attribute value '{text}'");
            }
            else { sb.Append(c); i++; }
        }
        return sb.ToString();
    }
}
