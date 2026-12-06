namespace Xslt.Transform.Compilation;

// Registers the instructions and declarations of modes (Instruction("name", Factory.Compile); Declaration("name", Handler)),
// and adds the matching version-tagged rows to Static/XsltSchema.Modes.cs.
internal static partial class InstructionRegistry
{
    private static void RegisterModes()
    {
        Declaration("mode", Modes.ModeDeclarations.Compile);
    }
}
