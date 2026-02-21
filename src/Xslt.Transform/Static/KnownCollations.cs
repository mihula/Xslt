namespace Xslt.Transform.Static;

/// <summary>
/// The collation URIs this processor recognizes (XSLT 2.0 section 3.6.1: an unrecognized <c>default-collation</c> is XTSE0125, an
/// unrecognized <c>xsl:key/@collation</c> is XTSE1210). The XPath library supports only the Unicode codepoint collation today, so
/// that is the only entry; a package that adds a collation must add its URI here.
/// </summary>
internal static class KnownCollations
{
    public static readonly string[] Uris = ["http://www.w3.org/2005/xpath-functions/collation/codepoint"];
}
