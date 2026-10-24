namespace Xslt.Transform.Compilation;

// Work package S1: registers its instructions and declarations here (Instruction("name", Factory.Compile); Declaration("name", Handler)),
// and adds the matching version-tagged rows to Static/XsltSchema.Core30.cs. Empty until the package fills it; see docs/xslt3-plan.md, decision 4.
internal static partial class InstructionRegistry
{
    private static void RegisterS1()
    {
        Instruction("assert", Xslt.Transform.Instructions.AssertInstruction.Compile);
        Declaration("global-context-item", Static.ContextItemDeclaration.CompileGlobal);
    }
}
