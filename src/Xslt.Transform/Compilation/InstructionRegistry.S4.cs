namespace Xslt.Transform.Compilation;

// Work package S4: maps, arrays and function items in XSLT (xsl:map, xsl:map-entry), the sequence-type adapter and the formatting adapter.
// See docs/xslt3-plan.md, decision 4.
internal static partial class InstructionRegistry
{
    private static void RegisterS4()
    {
        Instruction("map", Maps.MapInstruction.Compile);
        Instruction("map-entry", Maps.MapEntryInstruction.Compile);
        Instruction("copy", Maps.CopySelectInstruction.Compile);
    }
}
