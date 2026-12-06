using System.Text.RegularExpressions;
using Xslt;
using Xslt.XPath.Xdm;

namespace XsltRunner;

/// <summary>
/// Runner-side deviations from the catalog that restore evident intent, kept in one place so they are explicit and testable
/// (documented in docs/testing.md, "misc/unicode-90 classification"). A shim only ever adds a stylesheet parameter the catalog
/// omitted; it never touches an assertion and never overrides a parameter the catalog does give.
/// </summary>
public static class ParamShims
{
    /// <summary>The catalog's <c>_unicode-90-test-set.xml</c> is generated from a stylesheet that names the category in the test name
    /// (<c>unicode90-Nd-005</c>) and in the source (<c>docs/unicode-Nd.xml</c>), but the generator never emits
    /// <c>&lt;param name="charclass"&gt;</c>, so <c>unicode90-Gen-001.xsl</c> would test <c>\p{Ll}</c> against the data of every category.</summary>
    private static readonly Regex Unicode90Name = new(@"^unicode90-(?<cat>[A-Z][A-Za-z]?)-\d{3}$", RegexOptions.CultureInvariant);

    public static readonly QName CharClass = new("", "charclass");

    /// <summary>The general category a <c>misc/unicode-90</c> test is named after, or null if the test is not one of the generated ones.</summary>
    public static string? Unicode90Category(string setName, string testName)
    {
        if (setName != "unicode-90") return null;
        var m = Unicode90Name.Match(testName);
        return m.Success ? m.Groups["cat"].Value : null;
    }

    /// <summary>Parameters to add to a test: <c>charclass</c> for the generated unicode-90 tests unless <paramref name="existing"/> already has it.</summary>
    public static IEnumerable<EnvParam> Extra(string setName, string testName, IEnumerable<EnvParam> existing)
    {
        var cat = Unicode90Category(setName, testName);
        if (cat != null && !existing.Any(p => p.Name == CharClass && !p.Static))
            yield return new EnvParam { Name = CharClass, Select = "'" + cat + "'" };
    }
}
