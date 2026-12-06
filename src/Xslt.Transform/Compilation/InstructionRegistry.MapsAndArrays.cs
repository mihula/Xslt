namespace Xslt.Transform.Compilation;

// Registers the instructions of maps, arrays and function items in XSLT (xsl:map, xsl:map-entry), the sequence-type adapter and the formatting adapter.
internal static partial class InstructionRegistry
{
    private static void RegisterMapsAndArrays()
    {
        Instruction("map", Maps.MapInstruction.Compile);
        Instruction("map-entry", Maps.MapEntryInstruction.Compile);
        Instruction("copy", Maps.CopySelectInstruction.Compile);
    }
}
