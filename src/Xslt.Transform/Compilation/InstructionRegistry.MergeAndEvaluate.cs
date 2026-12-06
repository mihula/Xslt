namespace Xslt.Transform.Compilation;

// Registers the instructions of merge and evaluate: xsl:merge (its parts are read by the instruction, so they are not instructions), xsl:evaluate, xsl:source-document.
internal static partial class InstructionRegistry
{
    private static void RegisterMergeAndEvaluate()
    {
        Instruction("merge", Merge.MergeInstruction.Compile);
        Instruction("source-document", SourceDocumentInstruction.Compile);
        Instruction("stream", SourceDocumentInstruction.Compile);   // xsl:stream (the XSLT 3.0 working-draft name) runs like xsl:source-document, non-streaming
        Instruction("evaluate", Evaluate.EvaluateInstruction.Compile);
    }
}
