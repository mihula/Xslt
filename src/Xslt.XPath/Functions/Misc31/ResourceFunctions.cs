using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Functions.Misc31;

/// <summary>
/// Functions that reach outside the expression through the hooks of <see cref="DynamicContext"/>: <c>fn:parse-xml</c>,
/// <c>parse-xml-fragment</c>, <c>unparsed-text</c>, <c>unparsed-text-lines</c>, <c>unparsed-text-available</c>,
/// <c>environment-variable</c>, <c>available-environment-variables</c> and <c>uri-collection</c>.
/// </summary>
internal static class ResourceFunctions
{
    public static ISequence ParseXml(DynamicContext c, ISequence[] a, bool fragment)
    {
        string fn = fragment ? "fn:parse-xml-fragment" : "fn:parse-xml";
        string? text = Conv.StringOpt(a[0], fn);
        if (text == null) return Seq.Empty;
        string? baseUri = c.Static.BaseUri;
        return fragment ? c.XmlParser.ParseXmlFragment(text, baseUri, c) : c.XmlParser.ParseXml(text, baseUri, c);
    }

    // ---- unparsed-text

    /// <summary>Resolves the href against the static base URI; FOUT1170 when it is not a usable absolute URI or has a fragment.</summary>
    private static string Absolute(DynamicContext c, string href, string fn)
    {
        if (href.Contains('#')) throw new XPathDynamicException("FOUT1170", $"{fn}: the URI \"{href}\" contains a fragment identifier");
        if (!Uri.TryCreate(href, UriKind.RelativeOrAbsolute, out var u)) throw new XPathDynamicException("FOUT1170", $"{fn}: invalid URI \"{href}\"");
        if (u.IsAbsoluteUri) return href;
        if (c.Static.BaseUri is { } b && Uri.TryCreate(b, UriKind.Absolute, out var bu) && Uri.TryCreate(bu, href, out var r)) return r.IsFile ? r.AbsoluteUri : r.ToString();
        throw new XPathDynamicException("FOUT1170", $"{fn}: the relative URI \"{href}\" cannot be resolved: there is no base URI");
    }

    private static string Retrieve(DynamicContext c, ISequence[] a, string fn)
    {
        string href = Conv.StringReq(a[0], fn);
        string? enc = a.Length > 1 ? Conv.StringReq(a[1], fn) : null;
        string abs = Absolute(c, href, fn);
        // SEC8: without a host resolver, a policy on the context decides what the built-in reader may open.
        if (ReferenceEquals(c.UnparsedTextResolver, DefaultHooks.UnparsedText)) return Xslt.XPath.Security.PolicyAccess.ReadText(c, abs, enc, fn, true);
        return c.UnparsedTextResolver.Retrieve(abs, enc, c);
    }

    public static ISequence UnparsedText(DynamicContext c, ISequence[] a)
    {
        const string fn = "fn:unparsed-text";
        if (a[0].Count == 0) return Seq.Empty;
        return XsString.Of(Retrieve(c, a, fn));
    }

    public static ISequence UnparsedTextLines(DynamicContext c, ISequence[] a)
    {
        const string fn = "fn:unparsed-text-lines";
        if (a[0].Count == 0) return Seq.Empty;
        return SplitLines(Retrieve(c, a, fn));
    }

    public static ISequence UnparsedTextAvailable(DynamicContext c, ISequence[] a)
    {
        const string fn = "fn:unparsed-text-available";
        string? href = Conv.StringOpt(a[0], fn);
        if (a.Length > 1) Conv.StringOpt(a[1], fn);
        if (href == null) return XsBoolean.False;
        try { Retrieve(c, a, fn); return XsBoolean.True; }
        catch (XPathDynamicException e) when (e.ErrorCode is "FOUT1170" or "FOUT1190" or "FOUT1200") { return XsBoolean.False; }
    }

    internal static ISequence SplitLines(string text)
    {
        var b = new Seq.Builder();
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (ch != '\n' && ch != '\r') continue;
            b.Add(XsString.Of(text[start..i]));
            if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
            start = i + 1;
        }
        if (start < text.Length) b.Add(XsString.Of(text[start..]));
        return b.ToSequence();
    }

    // ---- environment

    public static ISequence EnvironmentVariable(DynamicContext c, ISequence[] a)
    {
        string name = Conv.StringReq(a[0], "fn:environment-variable");
        string? v = c.EnvironmentProvider.GetVariable(name);
        return v == null ? Seq.Empty : XsString.Of(v);
    }

    public static ISequence AvailableEnvironmentVariables(DynamicContext c)
    {
        var b = new Seq.Builder();
        foreach (var n in c.EnvironmentProvider.VariableNames) b.Add(XsString.Of(n));
        return b.ToSequence();
    }

    // ---- uri-collection

    public static ISequence UriCollection(DynamicContext c, ISequence[] a)
    {
        const string fn = "fn:uri-collection";
        string? uri = a.Length == 0 ? null : Conv.StringOpt(a[0], fn);
        string? abs = null;
        if (uri != null)
        {
            if (!Uri.TryCreate(uri, UriKind.RelativeOrAbsolute, out var u) || uri.Contains('\\') || uri.Contains(" ") || HasBadEscape(uri))
                throw new XPathDynamicException("FODC0004", $"{fn}: invalid URI \"{uri}\"");
            abs = u.IsAbsoluteUri ? uri
                : c.Static.BaseUri is { } b && Uri.TryCreate(b, UriKind.Absolute, out var bu) && Uri.TryCreate(bu, uri, out var r) ? r.ToString() : uri;
        }
        var items = c.CollectionResolver?.Invoke(abs)
            ?? throw new XPathDynamicException("FODC0002", abs == null ? $"{fn}: no default collection is available" : $"{fn}: collection \"{abs}\" is not available");
        var res = new Seq.Builder();
        foreach (var item in items)
        {
            string? u = item is XdmNode x ? x.BaseUri : null;
            if (u != null) res.Add(XsAnyUri.Of(u));
        }
        return res.ToSequence();
    }

    private static bool HasBadEscape(string s)
    {
        for (int i = 0; i < s.Length; i++)
            if (s[i] == '%' && (i + 2 >= s.Length || !Uri.IsHexDigit(s[i + 1]) || !Uri.IsHexDigit(s[i + 2]))) return true;
        return false;
    }
}
