using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

internal static partial class AtomicTypes
{
    /// <summary>Type names added by the derived-integer and binary work (kept apart from the core table to limit merge conflicts).</summary>
    public static readonly (string Local, XsType Type)[] ExtraTypeNames =
    [
        ("long", XsType.Long), ("int", XsType.Int), ("short", XsType.Short), ("byte", XsType.Byte),
        ("nonNegativeInteger", XsType.NonNegativeInteger), ("positiveInteger", XsType.PositiveInteger),
        ("nonPositiveInteger", XsType.NonPositiveInteger), ("negativeInteger", XsType.NegativeInteger),
        ("unsignedLong", XsType.UnsignedLong), ("unsignedInt", XsType.UnsignedInt),
        ("unsignedShort", XsType.UnsignedShort), ("unsignedByte", XsType.UnsignedByte),
        ("hexBinary", XsType.HexBinary), ("base64Binary", XsType.Base64Binary),
        ("normalizedString", XsType.NormalizedString), ("token", XsType.Token), ("language", XsType.Language),
        ("NMTOKEN", XsType.NmToken), ("Name", XsType.Name), ("NCName", XsType.NcName),
        ("ID", XsType.Id), ("IDREF", XsType.IdRef), ("ENTITY", XsType.Entity),
    ];

    private static bool TryResolveExtra(string local, out XsType type)
    {
        foreach (var (n, t) in ExtraTypeNames)
            if (n == local) { type = t; return true; }
        type = default;
        return false;
    }
}
