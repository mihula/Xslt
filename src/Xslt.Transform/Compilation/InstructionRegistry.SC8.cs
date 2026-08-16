namespace Xslt.Transform.Compilation;

// Work package SC8: xsl:import-schema is processed as a whole by Static/SchemaImports.cs before any declaration is compiled; the declaration itself has nothing left to do.
internal static partial class InstructionRegistry
{
    private static void RegisterSC8()
    {
        Declaration("import-schema", static (_, _, _) => { });
    }
}
