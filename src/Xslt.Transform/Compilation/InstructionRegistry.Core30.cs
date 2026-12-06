namespace Xslt.Transform.Compilation;

// Registers the instructions and declarations of the core XSLT 3.0 features (Instruction("name", Factory.Compile); Declaration("name", Handler)),
// and adds the matching version-tagged rows to Static/XsltSchema.Core30.cs.
internal static partial class InstructionRegistry
{
    private static void RegisterCore30()
    {
        Instruction("assert", Xslt.Transform.Instructions.AssertInstruction.Compile);
        Declaration("global-context-item", Static.ContextItemDeclaration.CompileGlobal);
    }
}
