using System.Xml;
using System.Xml.Linq;

using Xslt.Schema.Loading;
using Xslt.Schema;
namespace Xslt;

/// <summary>
/// Loads XSD 1.0 schema documents and compiles them into an immutable <see cref="XsdSchemaSet"/>. Usage: configure (<see cref="Security"/>,
/// <see cref="Resolver"/>, <see cref="Catalog"/>), add documents with <see cref="Load(Uri)"/>, <see cref="Load(Stream, Uri?)"/>, <see cref="Load(XmlReader)"/>
/// or <see cref="Add(XElement, string?)"/>, then <see cref="Compile"/>. Problems in the schema are diagnostics with a location, never exceptions
/// (<see cref="SchemaCompilationResult.GetSchemaOrThrow"/> converts them when wanted). <see cref="Compile"/> can be called repeatedly (it re-reads nothing: the added documents are kept as XML trees).
/// </summary>
public sealed class XsdSchemaCompiler
{
    private readonly record struct Root(XElement Element, string? Uri, string? Namespace);

    private readonly List<Root> _roots = [];
    private readonly List<SchemaDiagnostic> _pending = [];

    /// <summary>Policy of the built-in loader for <c>import</c>, <c>include</c> and <c>redefine</c> locations (default: restrictive, see <see cref="SchemaSecurityOptions"/>).</summary>
    public SchemaSecurityOptions Security { get; set; } = new();
    /// <summary>Host hook that opens referenced schema documents; trusted, tried before the built-in loader.</summary>
    public SchemaResolver? Resolver { get; set; }
    /// <summary>Namespace and location redirections, consulted before the location written in the schema.</summary>
    public SchemaCatalog Catalog { get; } = new();
    /// <summary>When false, <c>schemaLocation</c> hints of <c>xs:import</c> are ignored (the catalog and <see cref="Resolver"/> still apply to <see cref="LoadNamespace"/>); <c>include</c> and <c>redefine</c> always load.</summary>
    public bool FollowImportHints { get; set; } = true;

    /// <summary>
    /// A token that stops loading and compiling. It is polled while a schema document is read (<see cref="Load(Uri)"/>, <see cref="Load(Stream, Uri?)"/>, <see cref="Load(XmlReader)"/>, and the
    /// documents that <c>import</c>, <c>include</c> and <c>redefine</c> pull in), before every schema document is processed and while <see cref="Compile"/> builds and checks the components; a cancelled token ends the
    /// call with a <c>SecurityPolicyException</c> with the code XSEC0004 (an exception, not a diagnostic: the result would be incomplete). The default (<c>default</c>, which cannot be cancelled) adds nothing:
    /// the readers are not wrapped and no delegate is allocated. Set it before the first <c>Load</c>; it applies to every later call on this instance. It is not part of <see cref="Security"/> (a policy
    /// is copied and compared, a token is neither) and not read by <c>XsdValidator</c>, which does not poll (see docs/security.md, "Known limitations"). Not polled: a <see cref="Resolver"/> stream that blocks inside its own
    /// <c>Read</c> (trusted host code) and the host-configured <see cref="Catalog"/> files. The XSLT compiler sets it from the token of its compilation for <c>xsl:import-schema</c>.
    /// </summary>
    public CancellationToken Cancellation { get; set; }

    /// <summary>Simple-type seam: built-in types missing from <c>BuiltInSchemaContext</c> (NMTOKENS, IDREFS, ENTITIES, NOTATION); the default is the simple-type package.</summary>
    internal IBuiltInTypeProvider? BuiltInTypes { get; set; } = new SimpleTypesSeam();
    /// <summary>Simple-type seam.</summary>
    internal ISimpleTypeCompleter? SimpleTypeCompleter { get; set; }
    /// <summary>Content-model seam.</summary>
    internal IComplexTypeCompleter? ComplexTypeCompleter { get; set; }
    /// <summary>Installs the simple-type package (built-ins, facet checks, validators) and the content-model package (effective content, UPA, derivation checks) behind the seams.</summary>
    public XsdSchemaCompiler UseFullChecking()
    {
        var simple = new SimpleTypesSeam();
        BuiltInTypes = simple;
        SimpleTypeCompleter = simple;
        ComplexTypeCompleter = new ContentModelsSeam();
        return this;
    }

    /// <summary>Further whole-schema steps, run in order after the type completers.</summary>
    internal IList<ISchemaCompletionStep> CompletionSteps { get; } = [];

    /// <summary>Reads the schema document at <paramref name="location"/> (a root document: its directory becomes readable for its own references; the read itself is checked by <see cref="Security"/> like any other, a network location needs <see cref="SchemaSecurityOptions.AllowNetwork"/> and an allowed host, <see cref="Xslt.FileAccessMode.Deny"/> denies it). A <see cref="Resolver"/> is trusted and tried first.</summary>
    public void Load(Uri location)
    {
        Xslt.XPath.Security.LimitChecks.ThrowIfCancelled(Cancellation);
        if (!location.IsAbsoluteUri) location = new Uri(Path.GetFullPath(location.OriginalString));
        var access = new SchemaAccess(Security);
        try
        {
            using var stream = Resolver?.Invoke(location, null) ?? access.OpenRoot(location)
                ?? throw new FileNotFoundException("not found", location.ToString());
            Load(stream, location);
        }
        catch (Xslt.XPath.Security.AccessDeniedException e)
        {
            _pending.Add(new("XSEC0001", SchemaDiagnosticSeverity.Error, SchemaErrors.Format("XSEC0001", access.Redact(location.AbsoluteUri + " (" + e.Message + ")")), location.AbsoluteUri, 0, 0));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _pending.Add(new("schema_reference.4", SchemaDiagnosticSeverity.Error, SchemaErrors.Format("schema_reference.4", access.Redact(location.ToString())), location.AbsoluteUri, 0, 0));
        }
    }

    /// <summary>Reads a schema document from <paramref name="stream"/> (closed afterwards). <paramref name="baseUri"/> resolves relative <c>schemaLocation</c> values.</summary>
    public void Load(Stream stream, Uri? baseUri = null)
    {
        var settings = new SchemaAccess(Security).ReaderSettings();
        try
        {
            using var reader = XmlReader.Create(Xslt.XPath.Security.PollingStream.Wrap(stream, Cancellation), settings, baseUri?.AbsoluteUri);
            Load(reader);   // polls Cancellation
        }
        catch (XmlException e) { Parse(e, baseUri?.AbsoluteUri); }
    }

    /// <summary>Reads a schema document from <paramref name="reader"/> (not closed). The reader should have DTD processing prohibited.</summary>
    public void Load(XmlReader reader)
    {
        try
        {
            var doc = XDocument.Load(Xslt.XPath.Security.PollingXmlReader.Wrap(reader, Cancellation), LoadOptions.SetLineInfo | LoadOptions.SetBaseUri);
            string? uri = string.IsNullOrEmpty(reader.BaseURI) ? doc.Root?.BaseUri : reader.BaseURI;
            if (doc.Root != null) _roots.Add(new(doc.Root, string.IsNullOrEmpty(uri) ? null : uri, null));
        }
        catch (XmlException e) { Parse(e, reader.BaseURI); }
    }

    /// <summary>Adds an <c>xs:schema</c> element (for example the inline schema of <c>xsl:import-schema</c>); <paramref name="baseUri"/> resolves its relative locations.</summary>
    public void Add(XElement schema, string? baseUri = null) => _roots.Add(new(schema, baseUri ?? (string.IsNullOrEmpty(schema.BaseUri) ? null : schema.BaseUri), null));

    /// <summary>Adds a schema document that is already parsed; <paramref name="baseUri"/> resolves its includes, imports and redefines.</summary>
    public void Add(XDocument document, string? baseUri = null) { if (document.Root != null) Add(document.Root, baseUri); }

    /// <summary>Loads the schema for <paramref name="namespaceUri"/> through the <see cref="Catalog"/> or the <see cref="Resolver"/> (<c>xsl:import-schema namespace=""</c> without a location).</summary>
    public void LoadNamespace(string namespaceUri) => _roots.Add(new(null!, null, namespaceUri));

    private void Parse(XmlException e, string? uri) =>
        _pending.Add(new("src-parse", SchemaDiagnosticSeverity.Error, SchemaErrors.Format("src-parse", e.Message), uri ?? e.SourceUri, e.LineNumber, e.LinePosition));

    /// <summary>Resolves, checks and builds every component of the added documents.</summary>
    public SchemaCompilationResult Compile()
    {
        var run = new SchemaCompilation(this);
        foreach (var d in _pending) run.AddDiagnostic(d);
        foreach (var r in _roots)
        {
            if (r.Namespace != null) run.LoadNamespaceRoot(r.Namespace);
            else run.AddRoot(r.Element, r.Uri);
        }
        return run.Run();
    }
}
