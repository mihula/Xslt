namespace Xslt.Transform.Compilation;

// Registers the declarations of accumulators. xsl:accumulator is a declaration (its xsl:accumulator-rule children are read by the handler, so the rule is not an
// instruction).
internal static partial class InstructionRegistry
{
    private static void RegisterAccumulators()
    {
        Declaration("accumulator", Accumulators.AccumulatorDefinition.Compile);
    }
}
