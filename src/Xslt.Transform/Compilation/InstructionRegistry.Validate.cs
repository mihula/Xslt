namespace Xslt.Transform.Compilation;

// Work package SC9: xsl:validate (XSLT 3.0). The validation and type attributes of the other instructions are handled by Validation/ValidationDecorators.cs.
internal static partial class InstructionRegistry
{
    private static void RegisterSC9()
    {
        Instruction("validate", Validation.ValidateInstruction.Compile);
    }
}
