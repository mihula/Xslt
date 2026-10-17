using System.Text.RegularExpressions;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Functions.Defined;

/// <summary>
/// URI reference handling for base URIs as text (<c>xml:base</c> values, static base URIs). <see cref="Uri"/> is avoided on
/// purpose: it reads <c>d://tests/</c> as a DOS path and escapes or rejects things XML base URIs allow.
/// </summary>
internal static class BaseUris
{
    private static readonly Regex Scheme = new("^[A-Za-z][A-Za-z0-9+.-]*:", RegexOptions.CultureInvariant);

    /// <summary>True if the URI reference starts with a scheme.</summary>
    public static bool IsAbsolute(string uri) => Scheme.IsMatch(uri);

    /// <summary>Resolves a reference against an absolute base per RFC 3986 (null if either is unusable).</summary>
    public static string? TryResolve(string baseUri, string relative)
    {
        if (IsAbsolute(relative)) return relative;
        try
        {
            if (FunctionLibrary.Default.TryGet(new QName(FunctionLibrary.FnNamespace, "resolve-uri"), 2, out var resolve))
                return resolve(new DynamicContext(), [XsString.Of(relative), XsString.Of(baseUri)]).FirstOrDefault()?.StringValue;
        }
        catch (XPathDynamicException) { /* unusable base or reference */ }
        return null;
    }
}
