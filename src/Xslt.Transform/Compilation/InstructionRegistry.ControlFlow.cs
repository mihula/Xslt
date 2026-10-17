namespace Xslt.Transform.Compilation;

// Work package S3: control flow (xsl:iterate, xsl:try, conditional content construction, xsl:fork). xsl:message 3.0 is the existing
// registration in InstructionRegistry.cs (Instructions/Message.cs). See docs/xslt3-plan.md, decision 4.
internal static partial class InstructionRegistry
{
    private static void RegisterS3()
    {
        Instruction("iterate", Iterate.IterateInstruction.Compile);
        Instruction("next-iteration", Iterate.NextIterationInstruction.Compile);
        Instruction("break", Iterate.BreakInstruction.Compile);
        Instruction("try", Try.TryInstruction.Compile);
        // Registered so that element-available('xsl:catch') is true; outside xsl:try the validator rejects it (XTSE0010) before this is reached.
        Instruction("catch", (_, _, _) => throw new XsltStaticException("XTSE0010", "xsl:catch is only allowed as a child of xsl:try"));
        Instruction("sequence", Xslt.Transform.Instructions.SequenceContentInstruction.Compile);
        Instruction("where-populated", Populated.WherePopulatedInstruction.Compile);
        Instruction("on-empty", Populated.ConditionalContent.CompileOnEmpty);
        Instruction("on-non-empty", Populated.ConditionalContent.CompileOnNonEmpty);
        Instruction("fork", Populated.ForkInstruction.Compile);
    }
}
