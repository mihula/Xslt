using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace Xslt.XPath.Xdm;

internal static partial class Atomics
{
    // ---------------------------------------------------------------- derived string types
    //
    // Design: the derived string types are XsString instances carrying an XsType tag (like XsInteger for the derived
    // integers). Hierarchy (XML Schema Part 2, 3.3): string > normalizedString > token > {language, NMTOKEN, Name};
    // Name > NCName > {ID, IDREF, ENTITY}.

    /// <summary>True for xs:string and every type derived from it.</summary>
    public static bool IsStringFamily(XsType t) => t == XsType.String || (t >= XsType.NormalizedString && t <= XsType.Entity);

    private static XsType? StringBaseOf(XsType t) => t switch
    {
        XsType.NormalizedString => XsType.String,
        XsType.Token => XsType.NormalizedString,
        XsType.Language or XsType.NmToken or XsType.Name => XsType.Token,
        XsType.NcName => XsType.Name,
        XsType.Id or XsType.IdRef or XsType.Entity => XsType.NcName,
        _ => null,
    };

    private static string StringTypeName(XsType t) => t switch
    {
        XsType.NmToken => "xs:NMTOKEN",
        XsType.Name => "xs:Name",
        XsType.NcName => "xs:NCName",
        XsType.Id => "xs:ID",
        XsType.IdRef => "xs:IDREF",
        XsType.Entity => "xs:ENTITY",
        _ => DerivedName(t),
    };

    private static readonly Regex LanguagePattern = new("^[a-zA-Z]{1,8}(-[a-zA-Z0-9]{1,8})*$", RegexOptions.CultureInvariant);

    /// <summary>whiteSpace=replace: tab, LF and CR become a space.</summary>
    private static string ReplaceWs(string s) =>
        s.AsSpan().IndexOfAny('\t', '\n', '\r') < 0 ? s : s.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');

    /// <summary>whiteSpace=collapse: replace, then trim and squeeze runs of spaces.</summary>
    private static string CollapseWs(string s)
    {
        s = ReplaceWs(s);
        int a = 0, b = s.Length;
        while (a < b && s[a] == ' ') a++;
        while (b > a && s[b - 1] == ' ') b--;
        if (a == 0 && b == s.Length && !s.Contains("  ")) return s;
        var sb = new StringBuilder(b - a);
        bool prevSpace = false;
        for (int i = a; i < b; i++)
        {
            if (s[i] == ' ') { if (prevSpace) continue; prevSpace = true; } else prevSpace = false;
            sb.Append(s[i]);
        }
        return sb.ToString();
    }

    private static bool Verifies(Func<string, string> verify, string s)
    {
        if (s.Length == 0) return false;
        try { verify(s); return true; }
        catch (XmlException) { return false; }
    }

    /// <summary>Casts any atomic value to a derived string type: string value, whitespace facet, lexical-space check (FORG0001).</summary>
    private static IAtomicValue CastToDerivedString(IAtomicValue v, XsType target)
    {
        string s = v.StringValue;
        s = target == XsType.NormalizedString ? ReplaceWs(s) : CollapseWs(s);
        bool ok = target switch
        {
            XsType.NormalizedString or XsType.Token => true,
            XsType.Language => LanguagePattern.IsMatch(s),
            XsType.NmToken => Verifies(XmlConvert.VerifyNMTOKEN, s),
            XsType.Name => Verifies(XmlConvert.VerifyName, s),
            _ => Verifies(XmlConvert.VerifyNCName, s), // NCName, ID, IDREF, ENTITY
        };
        if (!ok) throw new XPathDynamicException("FORG0001", $"Invalid value \"{s}\" for cast to {StringTypeName(target)}");
        return new XsString(s, target);
    }
}
