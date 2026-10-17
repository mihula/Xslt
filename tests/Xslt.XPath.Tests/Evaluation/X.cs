using System.Text;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Tests.Evaluation;

/// <summary>Shared helpers: evaluate through the real parser against optional XML documents.</summary>
internal static class X
{
    public const string Doc = "<root><a id=\"1\">x</a><a id=\"2\">y</a><b><a id=\"3\">z</a><c/></b>tail</root>";

    public static INode Parse(string xml) => XdmTreeBuilder.Parse(xml).Root;

    public static ISequence Eval(string xpath, string? xml = null, StaticNamespaces? ns = null,
        IReadOnlyDictionary<QName, ISequence>? vars = null) =>
        XPathEvaluator.Evaluate(xpath, xml == null ? null : Parse(xml), ns, vars);

    /// <summary>Items joined by a single space, using each item's string value.</summary>
    public static string S(string xpath, string? xml = null, StaticNamespaces? ns = null,
        IReadOnlyDictionary<QName, ISequence>? vars = null) => Str(Eval(xpath, xml, ns, vars));

    public static string Str(ISequence s)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < s.Count; i++)
        {
            if (i > 0) sb.Append(' ');
            sb.Append(s[i].StringValue);
        }
        return sb.ToString();
    }

    /// <summary>Evaluates <paramref name="xpath"/> with the node selected by <paramref name="contextPath"/> as context item.</summary>
    public static string At(string xml, string contextPath, string xpath, StaticNamespaces? ns = null)
    {
        var doc = Parse(xml);
        var ctx = XPathEvaluator.Evaluate(contextPath, doc, ns);
        return Str(XPathEvaluator.Evaluate(xpath, (INode)ctx[0], ns));
    }

    /// <summary>Returns the W3C error code raised by the expression (static or dynamic).</summary>
    public static string Code(string xpath, string? xml = null, StaticNamespaces? ns = null,
        IReadOnlyDictionary<QName, ISequence>? vars = null)
    {
        try { Eval(xpath, xml, ns, vars); }
        catch (XPathDynamicException e) { return e.ErrorCode; }
        catch (XPathStaticException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }
}
