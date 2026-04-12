namespace Xslt.Transform.Compilation;

// Work package S5a: accumulators. xsl:accumulator is a declaration (its xsl:accumulator-rule children are read by the handler, so the rule is not an
// instruction). See docs/xslt3-plan.md, decision 4.
internal static partial class InstructionRegistry
{
    private static void RegisterS5a()
    {
        Declaration("accumulator", Accumulators.AccumulatorDefinition.Compile);
    }
}
