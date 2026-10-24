namespace Xslt.Transform.Compilation;

// Work package S5b: xsl:merge (its parts are read by the instruction, so they are not instructions), xsl:evaluate, xsl:source-document.
// See docs/xslt3-plan.md, decision 4.
internal static partial class InstructionRegistry
{
    private static void RegisterS5b()
    {
        Instruction("merge", Merge.MergeInstruction.Compile);
        Instruction("source-document", SourceDocumentInstruction.Compile);
        Instruction("stream", SourceDocumentInstruction.Compile);   // P6.0b: xsl:stream (the XSLT 3.0 working-draft name) runs like xsl:source-document, non-streaming
        Instruction("evaluate", Evaluate.EvaluateInstruction.Compile);
    }
}
