namespace Xslt.Transform.Compilation;

// Work package S5b: xsl:merge (its parts are read by the instruction, so they are not instructions), xsl:evaluate, xsl:source-document.
// See docs/xslt3-plan.md, decision 4.
internal static partial class InstructionRegistry
{
    private static void RegisterS5b()
    {
        Instruction("merge", Merge.MergeInstruction.Compile);
        Instruction("source-document", SourceDocumentInstruction.Compile);
        Instruction("evaluate", Evaluate.EvaluateInstruction.Compile);
    }
}
