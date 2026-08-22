namespace Xslt.Transform.Static;

// Work package S1: its XSLT 3.0 element and attribute rows (b.E(..., since30: true) for a new element, a leading '^' on an attribute
// that is new on an existing element). Empty until the package fills it; see docs/xslt3-plan.md, decision 4.
internal static partial class XsltSchema
{
    /// <summary>The standard attributes that exist only in XSLT 3.0 and are owned by S1 (expand-text); S2 adds default-mode in its own file.</summary>
    public static bool IsStandardAttribute30(string name, XsltProcessorVersion mode) =>
        mode == XsltProcessorVersion.Xslt30 && name is "expand-text" or "default-validation";   // S9a: default-validation is a 3.0 standard attribute on any element

    /// <summary>XSLT 3.0 yes-or-no attributes also take <c>true</c>, <c>false</c>, <c>1</c> and <c>0</c> (the value is trimmed first).</summary>
    public static bool IsBoolean30(string value, XsltProcessorVersion mode) =>
        mode == XsltProcessorVersion.Xslt30 && value.Trim() is "true" or "false" or "1" or "0";

    private static void RegisterS1(Builder b)
    {
        // static="yes": XSLT 3.0 static parameters and variables (the value is checked by StaticDeclarations, it also takes true/false/1/0).
        b.E("variable", "name!:qname select as ^static", ContentModel.SequenceConstructor, instruction: true, declaration: true);
        b.E("param", "name!:qname select as required:yn tunnel:yn ^static", ContentModel.SequenceConstructor, declaration: true);
        // xsl:function, declaration side only (S1): the 3.0 attributes are accepted and checked for their values, S4 gives them meaning (cache, new-each-time), S6 visibility in packages.
        b.E("function", "name!:qname as override:yn ^visibility:public|private|final|abstract ^streamability ^override-extension-function:yn ^new-each-time:yes|no|maybe|true|false|1|0 ^cache:yn", ContentModel.ParamsThenSequence, declaration: true);
        b.E("assert","test! select error-code:~", ContentModel.SequenceConstructor, instruction: true, since30: true);
        b.E("validate", "validation:validation type", ContentModel.SequenceConstructor, instruction: true, since30: true);   // SC9
        // xsl:context-item (first child of xsl:template) and xsl:global-context-item: the required type of the context item and whether there is one.
        b.E("context-item", "as use:required|optional|absent", ContentModel.Empty, since30: true);
        b.E("global-context-item", "as use:required|optional|absent", ContentModel.Empty, declaration: true, since30: true);
    }
}
