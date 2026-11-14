using Xslt.Schema;

namespace Xslt.Transform;

/// <summary>Compiler options of work package SC8 (static schema awareness). Everything here is opt-in: with <see cref="EnableSchemaAwareness"/> false the processor behaves as a basic (non-schema-aware) one.</summary>
public sealed partial class XsltCompilerOptions
{
    /// <summary>
    /// Switches schema awareness on: <c>xsl:import-schema</c> is processed (instead of XTSE1650), schema types are usable in <c>as</c> and in
    /// patterns, and <c>type-available</c> knows the schema types. Default false (today's behaviour, byte-identical).
    /// <c>system-property('xsl:is-schema-aware')</c> answers "yes" only when this is true and a schema set is available
    /// (<see cref="SchemaSet"/> or a schema imported by the stylesheet).
    /// </summary>
    public bool EnableSchemaAwareness { get; set; }

    /// <summary>
    /// Compiled schemas that are imported for every stylesheet (the equivalent of an <c>xsl:import-schema</c> in each module). Ignored unless
    /// <see cref="EnableSchemaAwareness"/> is true. An <c>xsl:import-schema</c> adds to a copy of this set; the namespaces it already defines are not imported again.
    /// </summary>
    public XsdSchemaSet? SchemaSet { get; set; }

    /// <summary>
    /// Opens a schema document named by <c>xsl:import-schema</c> (absolute URI, and the namespace being imported or null); trusted like
    /// <see cref="StylesheetResolver"/>. Without it, schema documents are read through the security policy of <see cref="Security"/>.
    /// For <c>xsl:import-schema namespace="..."</c> without a location the URI is <c>urn:x-schema:</c> followed by the namespace.
    /// </summary>
    public SchemaResolver? SchemaResolver { get; set; }
}
