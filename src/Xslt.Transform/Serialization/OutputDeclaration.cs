using Xslt.Transform.Compilation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Serialization;

/// <summary>Compiles the top-level <c>xsl:output</c> declaration (the unnamed one; named output definitions are WP-B6).</summary>
internal static class OutputDeclaration
{
    public static void Compile(CompileContext cc, Declaration d, Scope scope)
    {
        var el = d.Element;
        if (el.Attribute("name") != null) return; // named output definitions: WP-B6
        var p = cc.Output;
        if (CompileContext.Attr(el, "method") is { } method)
        {
            string m = method.Trim();
            p = p with { Method = m.Contains(':') ? m[(m.IndexOf(':') + 1)..] : m };
        }
        if (el.Attribute("omit-xml-declaration") != null) p = p with { OmitXmlDeclaration = CompileContext.YesNo(el, "omit-xml-declaration", false) };
        if (el.Attribute("indent") != null) p = p with { Indent = CompileContext.YesNo(el, "indent", false) };
        if (CompileContext.Attr(el, "encoding") is { } enc) p = p with { Encoding = enc.Trim() };
        if (CompileContext.Attr(el, "standalone") is { } sa)
        {
            sa = sa.Trim();
            if (sa is not ("yes" or "no" or "omit" or "true" or "false" or "1" or "0"))
                throw new XsltStaticException("XTSE0020", $"Invalid standalone value '{sa}'");
            p = p with { Standalone = sa is "omit" ? null : sa is "yes" or "true" or "1" ? "yes" : "no" };
        }
        if (CompileContext.Attr(el, "version") is { } ver) p = p with { Version = ver.Trim() };
        if (CompileContext.Attr(el, "media-type") is { } mt) p = p with { MediaType = mt };
        if (CompileContext.Attr(el, "doctype-public") is { } dp) p = p with { DoctypePublic = dp };
        if (CompileContext.Attr(el, "doctype-system") is { } ds) p = p with { DoctypeSystem = ds };
        if (CompileContext.Attr(el, "cdata-section-elements") is { } cd)
        {
            var list = new List<QName>();
            foreach (var tok in cd.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                list.Add(scope.ResolveQName(tok, true, el));
            p = p with { CdataSectionElements = list };
        }
        cc.Output = p;
    }
}
