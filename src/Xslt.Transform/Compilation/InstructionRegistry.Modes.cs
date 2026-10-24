namespace Xslt.Transform.Compilation;

// Work package S2: registers its instructions and declarations here (Instruction("name", Factory.Compile); Declaration("name", Handler)),
// and adds the matching version-tagged rows to Static/XsltSchema.Modes.cs. See docs/xslt3-plan.md, decision 4.
internal static partial class InstructionRegistry
{
    private static void RegisterS2()
    {
        Declaration("mode", Modes.ModeDeclarations.Compile);
    }
}
