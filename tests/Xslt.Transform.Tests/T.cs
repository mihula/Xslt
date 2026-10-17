using System.Text;
using Xslt.Transform.Serialization;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

namespace Xslt.Transform.Tests;

/// <summary>Test helper: compile and run stylesheets given as text, assert by output text or W3C error code.</summary>
internal static class T
{
    public const string XslNs = "http://www.w3.org/1999/XSL/Transform";

    /// <summary>Wraps top-level declarations (or a template body for <see cref="Body"/>) in an xsl:stylesheet.</summary>
    public static string Sheet(string declarations, string attrs = "") =>
        $"<xsl:stylesheet version=\"2.0\" xmlns:xsl=\"{XslNs}\" {attrs}>{declarations}</xsl:stylesheet>";

    /// <summary>A stylesheet whose only template matches the document node and produces <paramref name="body"/>.</summary>
    public static string Body(string body, string attrs = "") => Sheet($"<xsl:template match=\"/\">{body}</xsl:template>", attrs);

    public static XsltExecutable Compile(string xsl, XsltCompilerOptions? options = null, string baseUri = "file:///test/main.xsl") =>
        new XsltCompiler(options).Compile(new Uri(baseUri), new MemoryStream(Encoding.UTF8.GetBytes(xsl)));

    public static XdmResult Run(string xsl, string xml = "<doc/>", Action<XsltTransformation>? setup = null, XsltCompilerOptions? options = null)
    {
        var t = Compile(xsl, options).CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse(xml).Root;
        setup?.Invoke(t);
        return t.Transform();
    }

    /// <summary>Result serialized without an XML declaration.</summary>
    public static string Out(string xsl, string xml = "<doc/>", Action<XsltTransformation>? setup = null, XsltCompilerOptions? options = null)
    {
        var r = Run(xsl, xml, setup, options);
        return r.Serialize(r.Serialization with { OmitXmlDeclaration = true });
    }

    /// <summary>Output of a stylesheet that only has one template matching "/" with the given body.</summary>
    public static string Do(string body, string xml = "<doc/>", string attrs = "") => Out(Body(body, attrs), xml);

    /// <summary>The W3C error code raised while compiling or running, or null if everything succeeded.</summary>
    public static string? Code(string xsl, string xml = "<doc/>", Action<XsltTransformation>? setup = null, XsltCompilerOptions? options = null)
    {
        try { Run(xsl, xml, setup, options); return null; }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    public static string? CodeOfBody(string body, string xml = "<doc/>") => Code(Body(body), xml);

    public static XsltCompilerOptions Resolver(Dictionary<string, string> files) => new()
    {
        StylesheetResolver = uri => files.TryGetValue(uri.AbsoluteUri, out var s) ? new MemoryStream(Encoding.UTF8.GetBytes(s)) : null,
    };
}
