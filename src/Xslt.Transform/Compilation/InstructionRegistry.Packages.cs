namespace Xslt.Transform.Compilation;

// Registers the instructions and declarations of packages (Instruction("name", Factory.Compile); Declaration("name", Handler)),
// and adds the matching version-tagged rows to Static/XsltSchema.Packages.cs.
internal static partial class InstructionRegistry
{
    private static void RegisterPackages()
    {
        // The package manifest (xsl:expose, xsl:use-package with its xsl:accept and xsl:override) is read by Packages/PackageInfo and
        // Packages/PackageLinker; as declarations they compile to nothing.
        Declaration("expose", (_, _, _) => { });
        Declaration("use-package", (_, _, _) => { });
    }
}
