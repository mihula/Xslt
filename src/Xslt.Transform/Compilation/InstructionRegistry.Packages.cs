namespace Xslt.Transform.Compilation;

// Work package S6: registers its instructions and declarations here (Instruction("name", Factory.Compile); Declaration("name", Handler)),
// and adds the matching version-tagged rows to Static/XsltSchema.Packages.cs. See docs/xslt3-plan.md, decision 4.
internal static partial class InstructionRegistry
{
    private static void RegisterS6()
    {
        // The package manifest (xsl:expose, xsl:use-package with its xsl:accept and xsl:override) is read by Packages/PackageInfo and
        // Packages/PackageLinker; as declarations they compile to nothing.
        Declaration("expose", (_, _, _) => { });
        Declaration("use-package", (_, _, _) => { });
    }
}
