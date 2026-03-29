namespace Xslt.Transform.Static;

// Work package S1: its XSLT 3.0 element and attribute rows (b.E(..., since30: true) for a new element, a leading '^' on an attribute
// that is new on an existing element). Empty until the package fills it; see docs/xslt3-plan.md, decision 4.
internal static partial class XsltSchema
{
    /// <summary>The standard attributes that exist only in XSLT 3.0 and are owned by S1 (expand-text); S2 adds default-mode in its own file.</summary>
    public static bool IsStandardAttribute30(string name, XsltProcessorVersion mode) =>
        mode == XsltProcessorVersion.Xslt30 && name is "expand-text";

    private static void RegisterS1(Builder b)
    {
        // static="yes": XSLT 3.0 static parameters and variables (the value is checked by StaticDeclarations, it also takes true/false/1/0).
        b.E("variable", "name!:qname select as ^static", ContentModel.SequenceConstructor, instruction: true, declaration: true);
        b.E("param", "name!:qname select as required:yn tunnel:yn ^static", ContentModel.SequenceConstructor, declaration: true);
    }
}
