namespace Xslt.Transform.Static;

// The XSLT 3.0 element and attribute rows of modes (b.E(..., since30: true) for a new element, a leading '^' on an attribute
// that is new on an existing element).
internal static partial class XsltSchema
{
    private static void RegisterModes(Builder b)
    {
        // The attribute values are checked by Validator.Modes.cs (boolean spellings, enumerations and visibility depend on more than one attribute).
        b.E("mode", "name streamable on-no-match on-multiple-match warning-on-no-match warning-on-multiple-match typed visibility use-accumulators",
            ContentModel.Empty, declaration: true, since30: true);
    }

    /// <summary>Standard attributes that exist only in XSLT 3.0 and (see <c>default-mode</c>); allowed on every XSLT element.</summary>
    public static bool IsS2StandardAttribute(string name, XsltProcessorVersion mode) =>
        mode == XsltProcessorVersion.Xslt30 && name == "default-mode";
}
