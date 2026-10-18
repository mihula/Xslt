using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Functions.Defined;

/// <summary>Work package S5b: loading a document by URI for xsl:merge-source and xsl:source-document (the same path as <c>fn:doc</c>, so strip-space and document identity apply).</summary>
internal static partial class XsltFunctionSet
{
    /// <summary>Resolves <paramref name="uri"/> against <paramref name="baseUri"/> and splits off the fragment identifier (an ID of the document: shorthand pointer).</summary>
    internal static string ResolveSourceUri(DynamicContext c, string uri, string? baseUri, out string fragment)
    {
        string absolute = uri;
        if (!AbsoluteUriRegex.IsMatch(uri) && !string.IsNullOrEmpty(baseUri))
            absolute = CallLibrary(c, "resolve-uri", XsString.Of(EscapeUri(uri)), XsString.Of(baseUri)).FirstOrDefault()?.StringValue ?? uri;
        int hash = absolute.IndexOf('#');
        fragment = hash < 0 ? "" : absolute[(hash + 1)..];
        if (hash >= 0) absolute = absolute[..hash];
        return absolute;
    }

    /// <summary>Loads the document at <paramref name="uri"/>, resolved against <paramref name="baseUri"/>; a document that cannot be retrieved is FODC0002.</summary>
    internal static INode LoadDocumentFor(DynamicContext c, string uri, string? baseUri)
    {
        string absolute = ResolveSourceUri(c, uri, baseUri, out string fragment);
        var loaded = CallLibrary(c, "doc", XsString.Of(absolute));
        if (loaded.Count != 1 || loaded[0] is not INode doc) throw new XPathDynamicException("FODC0002", $"Cannot retrieve the document '{uri}'");
        if (fragment.Length == 0) return doc;
        foreach (var found in CallLibrary(c, "id", XsString.Of(fragment), doc))
            if (found is INode n) return n;
        throw new XPathDynamicException("FODC0002", $"The document '{absolute}' has no element with the ID '{fragment}'");
    }
}
