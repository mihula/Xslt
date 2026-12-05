using System.Xml;
using System.Xml.Linq;
using Xslt.Schema.Components;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.Loading;

/// <summary>One schema document in the compilation: the tree, its effective target namespace and the defaults of the schema element.</summary>
internal sealed class SchemaDoc
{
    public required XElement Root { get; init; }
    public string? Uri { get; init; }
    /// <summary>Effective target namespace ("" = absent); for a chameleon include that of the including document.</summary>
    public required string Tns { get; init; }
    public bool Chameleon { get; init; }
    public required ImportScope Imports { get; init; }
    public bool ElementQualified { get; set; }
    public bool AttributeQualified { get; set; }
    public string? BlockDefault { get; set; }
    public string? FinalDefault { get; set; }
}

/// <summary>Namespaces imported by a schema document and the documents it includes (they share the imports, as processors do in practice).</summary>
internal sealed class ImportScope { public HashSet<string> Namespaces { get; } = []; }

internal enum DefState { New, InProgress, Done }

/// <summary>A top-level definition waiting to be turned into its component.</summary>
internal sealed class Def
{
    public required string Kind { get; init; } // simpleType, complexType, element, attribute, group, attributeGroup, notation
    public required XElement El { get; init; }
    public required SchemaDoc Doc { get; init; }
    public QName Name { get; init; }
    public required object Component { get; init; }
    public DefState State { get; set; }
    /// <summary>For a redefinition: the definition it replaces (self references resolve to it).</summary>
    public Def? Original { get; set; }
    public bool IsType => Kind is "simpleType" or "complexType";
}

/// <summary>One run of <see cref="XsdSchemaCompiler.Compile"/>: documents, registries, definition and checks. Partial over several files.</summary>
internal sealed partial class SchemaCompilation
{
    internal static readonly XNamespace Xs = "http://www.w3.org/2001/XMLSchema";
    internal const string XsNs = "http://www.w3.org/2001/XMLSchema";
    internal const string XmlNs = "http://www.w3.org/XML/1998/namespace";
    internal const string XsiNs = "http://www.w3.org/2001/XMLSchema-instance";

    private readonly XsdSchemaCompiler _options;
    private readonly SchemaAccess _access;
    private readonly List<SchemaDiagnostic> _diagnostics = [];
    private readonly List<Uri> _rootUris = [];

    private readonly List<SchemaDoc> _docs = [];
    private readonly Dictionary<(string, string), SchemaDoc> _loaded = [];
    private readonly HashSet<string> _loadedNamespaces = [];

    private readonly List<Def> _allDefs = [];
    private readonly Dictionary<QName, Def> _types = [], _elements = [], _attributes = [], _groups = [], _attributeGroups = [], _notations = [];
    private readonly Dictionary<QName, XsdIdentityConstraint> _constraints = [];

    private readonly List<XsdSimpleType> _simpleTypes = [];
    private readonly List<XsdComplexType> _complexTypes = [];
    private readonly List<XsdElementDecl> _elementDecls = [];
    private readonly List<XsdAttributeDecl> _attributeDecls = [];

    public SchemaCompilation(XsdSchemaCompiler options)
    {
        _options = options;
        _access = new SchemaAccess(options.Security);
    }

    public void AddDiagnostic(SchemaDiagnostic d) => _diagnostics.Add(d);

    // ---------------------------------------------------------------- diagnostics

    private void Report(string code, SchemaDoc? doc, XObject? at, params object?[] args) => Report(code, SchemaDiagnosticSeverity.Error, doc, at, args);

    private void Report(string code, SchemaDiagnosticSeverity severity, SchemaDoc? doc, XObject? at, params object?[] args)
    {
        int line = 0, col = 0;
        if (at is IXmlLineInfo { } li && li.HasLineInfo()) { line = li.LineNumber; col = li.LinePosition; }
        string? uri = doc?.Uri ?? at?.BaseUri;
        _diagnostics.Add(new SchemaDiagnostic(code, severity, SchemaErrors.Format(code, args), string.IsNullOrEmpty(uri) ? null : uri, line, col));
    }

    private readonly HashSet<string> _componentReports = [];

    private void ReportComponent(string code, SchemaDiagnosticSeverity severity, string message, SchemaComponent? c)
    {
        // The seam packages repeat some structural checks of the loader; the same finding is reported once.
        if (_componentReports.Add($"{code}|{c?.SourceUri}|{c?.Line}|{message}"))
            _diagnostics.Add(new SchemaDiagnostic(code, severity, message, c?.SourceUri, c?.Line ?? 0, 0));
    }

    private static void Locate(SchemaComponent c, SchemaDoc doc, XElement el)
    {
        c.SourceUri = doc.Uri;
        c.Line = el is IXmlLineInfo { } li && li.HasLineInfo() ? li.LineNumber : 0;
    }

    // ---------------------------------------------------------------- driver

    public void AddRoot(XElement root, string? uri)
    {
        if (Uri.TryCreate(uri, UriKind.Absolute, out var u)) _rootUris.Add(u);
        var scope = new ImportScope();
        // A root document without targetNamespace is absent-namespace; a root is never chameleon.
        ProcessDocument(root, uri, null, scope);
    }

    public void LoadNamespaceRoot(string ns)
    {
        if (_loadedNamespaces.Contains(ns)) return;
        foreach (var candidate in _options.Catalog.ForNamespace(ns))
        {
            if (FetchDocument(null, candidate.AbsoluteUri, null, ns, true, true) is { } f)
            {
                CheckImportedTns(null, f.Root, ns, f.Uri, null);
                ProcessDocument(f.Root, f.Uri, null, new ImportScope());
                return;
            }
        }
        if (_options.Resolver != null && Uri.TryCreate("urn:x-schema:" + ns, UriKind.Absolute, out var pseudo) && _options.Resolver(pseudo, ns) is { } s)
        {
            if (ParseStream(s, null, null, true) is { } root) ProcessDocument(root, null, null, new ImportScope());
            return;
        }
        _diagnostics.Add(new SchemaDiagnostic("schema_reference.4", SchemaDiagnosticSeverity.Error, SchemaErrors.Format("schema_reference.4", ns), null, 0, 0));
    }

    /// <summary>RT-05: XSEC0004 when the compilation was cancelled (a flag read; nothing without a token).</summary>
    private void Poll() => Xslt.XPath.Security.LimitChecks.ThrowIfCancelled(_options.Cancellation);

    public SchemaCompilationResult Run()
    {
        Poll();
        // Definition of every component (creates the per-kind lists in dependency order).
        foreach (var d in _allDefs.ToArray()) { Poll(); EnsureDefined(d); }
        PostDefine();

        var builder = new XsdSchemaSetBuilder();
        foreach (var d in _types.Values) builder.AddType((ISchemaType)d.Component);
        foreach (var d in _elements.Values) builder.AddElement((XsdElementDecl)d.Component);
        foreach (var d in _attributes.Values) builder.AddAttribute((XsdAttributeDecl)d.Component);
        foreach (var d in _groups.Values) builder.AddGroup((XsdGroupDefinition)d.Component);
        foreach (var d in _attributeGroups.Values) builder.AddAttributeGroup((XsdAttributeGroup)d.Component);
        foreach (var d in _notations.Values) builder.AddNotation((XsdNotation)d.Component);
        foreach (var c in _constraints.Values) builder.AddIdentityConstraint(c);
        var set = builder.Build();

        var ctx = new SchemaCompilationContext(set, _simpleTypes, _complexTypes, _elementDecls, _attributeDecls,
            (code, sev, msg, c) => ReportComponent(code, sev, msg, c));
        foreach (var t in _simpleTypes) { Poll(); _options.SimpleTypeCompleter?.Complete(t, ctx); }
        foreach (var t in _complexTypes) { Poll(); _options.ComplexTypeCompleter?.Complete(t, ctx); }
        foreach (var step in _options.CompletionSteps) { Poll(); step.Run(ctx); }
        CheckValueConstraints();
        return new SchemaCompilationResult(set, _diagnostics);
    }

    // ---------------------------------------------------------------- documents

    private sealed record Fetched(XElement Root, string? Uri);

    /// <summary>Loads (or finds) one document; null when it cannot be read or is already loaded (include of a loaded document).</summary>
    private SchemaDoc? ProcessDocument(XElement root, string? uri, string? includerTns, ImportScope scope)
    {
        Poll();   // RT-05: a cancelled token stops before another document is processed (also one that has no children to poll in)
        if (root.Name != Xs + "schema")
        {
            Report("s4s-elt-must-match.1", null, root, root.Name.LocalName);
            return null;
        }
        var tnsAttr = root.Attribute("targetNamespace");
        string? declared = tnsAttr?.Value;
        var probeDoc = new SchemaDoc { Root = root, Uri = uri, Tns = declared ?? includerTns ?? "", Imports = scope };
        if (declared != null && declared.Trim().Length == 0)
        {
            Report("s4s-att-invalid-value", probeDoc, tnsAttr, "schema", "targetNamespace", declared);
            declared = null;
        }
        bool chameleon = declared == null && !string.IsNullOrEmpty(includerTns);
        string tns = declared ?? includerTns ?? "";
        var key = (uri ?? "", tns);
        if (uri != null && _loaded.TryGetValue(key, out var existing)) return existing;
        var doc = new SchemaDoc { Root = root, Uri = uri, Tns = tns, Chameleon = chameleon, Imports = scope };
        if (uri != null) _loaded[key] = doc;
        _docs.Add(doc);
        _loadedNamespaces.Add(tns);

        Check(doc, root, "targetNamespace version id elementFormDefault attributeFormDefault blockDefault finalDefault", "",
            "include import redefine annotation simpleType complexType group attributeGroup element attribute notation");
        doc.ElementQualified = ParseForm(doc, root, "elementFormDefault") == true;
        doc.AttributeQualified = ParseForm(doc, root, "attributeFormDefault") == true;
        doc.BlockDefault = root.Attribute("blockDefault")?.Value;
        doc.FinalDefault = root.Attribute("finalDefault")?.Value;
        if (doc.BlockDefault != null) ParseDerivationSet(doc, root, "blockDefault", doc.BlockDefault, DerivationSet.Extension | DerivationSet.Restriction | DerivationSet.Substitution);
        if (doc.FinalDefault != null) ParseDerivationSet(doc, root, "finalDefault", doc.FinalDefault, DerivationSet.Extension | DerivationSet.Restriction | DerivationSet.List | DerivationSet.Union);

        foreach (var child in root.Elements(Xs + "include")) ProcessInclude(doc, child, false);
        foreach (var child in root.Elements(Xs + "import")) ProcessImport(doc, child);
        foreach (var child in root.Elements(Xs + "redefine")) ProcessInclude(doc, child, true);
        foreach (var child in root.Elements())
        {
            Poll();
            if (child.Name.Namespace != Xs) continue;
            switch (child.Name.LocalName)
            {
                case "simpleType" or "complexType" or "element" or "attribute" or "group" or "attributeGroup" or "notation":
                    Register(doc, child, null);
                    break;
            }
        }
        return doc;
    }

    private void ProcessInclude(SchemaDoc doc, XElement el, bool redefine)
    {
        Check(doc, el, "schemaLocation id", "schemaLocation", redefine ? "annotation simpleType complexType group attributeGroup" : "annotation");
        string? loc = el.Attribute("schemaLocation")?.Value;
        if (loc == null) return;
        var f = FetchDocument(doc, loc, null, null, true, false);
        if (f == null) return;
        string? declared = f.Root.Attribute("targetNamespace")?.Value;
        if (declared != null && declared != doc.Tns)
        {
            Report("src-include.2.1", doc, el, f.Uri ?? loc, declared);
            return;
        }
        var target = ProcessDocument(f.Root, f.Uri, doc.Tns, doc.Imports);
        if (!redefine) return;
        foreach (var child in el.Elements())
        {
            if (child.Name.Namespace != Xs || child.Name.LocalName == "annotation") continue;
            Register(doc, child, target);
        }
    }

    private void ProcessImport(SchemaDoc doc, XElement el)
    {
        Check(doc, el, "namespace schemaLocation id", "", "annotation");
        string? ns = el.Attribute("namespace")?.Value.Trim();
        if (ns != null && ns == doc.Tns && ns.Length > 0) { Report("src-import.1.1", doc, el, ns); return; }
        if (ns == null && doc.Tns.Length == 0) { Report("src-import.1.2", doc, el); return; }
        string effective = ns ?? "";
        doc.Imports.Namespaces.Add(effective);
        if (_loadedNamespaces.Contains(effective)) return; // importing an already loaded namespace is a no-op

        string? loc = _options.FollowImportHints ? el.Attribute("schemaLocation")?.Value : null;
        Fetched? f = null;
        if (loc != null) f = FetchDocument(doc, loc, null, effective, false, false);
        if (f == null && loc == null)
            foreach (var candidate in _options.Catalog.ForNamespace(effective))
                if ((f = FetchDocument(doc, candidate.AbsoluteUri, null, effective, false, true)) != null) break;
        if (f == null) return;
        if (!CheckImportedTns(doc, f.Root, ns, f.Uri, el)) return;
        ProcessDocument(f.Root, f.Uri, null, new ImportScope());
    }

    private bool CheckImportedTns(SchemaDoc? doc, XElement root, string? ns, string? uri, XElement? at)
    {
        string? declared = root.Attribute("targetNamespace")?.Value;
        if (ns != null && declared != ns)
        {
            Report("src-import.3.1", doc, at ?? root, uri ?? "", declared ?? "", ns);
            return false;
        }
        if (ns == null && declared != null)
        {
            Report("src-import.3.2", doc, at ?? root, uri ?? "");
            return false;
        }
        return true;
    }

    private Fetched? FetchDocument(SchemaDoc? from, string location, XElement? at, string? ns, bool mandatory, bool locationIsAbsolute)
    {
        at ??= from?.Root;
        var severity = mandatory ? SchemaDiagnosticSeverity.Error : SchemaDiagnosticSeverity.Warning;
        Uri? abs = null;
        if (locationIsAbsolute) Uri.TryCreate(location, UriKind.Absolute, out abs);
        else if (Uri.TryCreate(location, UriKind.Absolute, out var direct)) abs = direct;
        else if (from?.Uri != null && Uri.TryCreate(from.Uri, UriKind.Absolute, out var b)) Uri.TryCreate(b, location, out abs);
        if (abs == null)
        {
            Report("schema_reference.4", severity, from, at, location);
            return null;
        }
        if (_options.Catalog.TryMapLocation(abs, out var mapped)) abs = mapped;
        Stream? stream = _options.Resolver?.Invoke(abs, ns);
        if (stream == null)
        {
            Uri.TryCreate(from?.Uri, UriKind.Absolute, out var referrer);
            try
            {
                if (_access.DenyRead(abs, referrer, _rootUris) is { } reason)
                {
                    Report("XSEC0001", severity, from, at, _access.Redact(abs.AbsoluteUri + " (" + reason + ")", _access.ScopeFor(referrer, _rootUris)));
                    return null;
                }
                stream = _access.Open(abs, referrer, _rootUris);
            }
            catch (Xslt.XPath.Security.AccessDeniedException e)
            {
                Report("XSEC0001", severity, from, at, _access.Redact(abs.AbsoluteUri + " (" + e.Message + ")", _access.ScopeFor(referrer, _rootUris)));
                return null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { stream = null; }
        }
        if (stream == null)
        {
            Report("schema_reference.4", severity, from, at, _access.Redact(abs.AbsoluteUri));
            return null;
        }
        var root = ParseStream(stream, abs.AbsoluteUri, from, true);
        return root == null ? null : new Fetched(root, abs.AbsoluteUri);
    }

    private XElement? ParseStream(Stream stream, string? uri, SchemaDoc? from, bool report)
    {
        try
        {
            using var reader = XmlReader.Create(Xslt.XPath.Security.PollingStream.Wrap(stream, _options.Cancellation), _access.ReaderSettings(), uri);
            return XDocument.Load(Xslt.XPath.Security.PollingXmlReader.Wrap(reader, _options.Cancellation), LoadOptions.SetLineInfo | LoadOptions.SetBaseUri).Root;   // RT-05
        }
        catch (XmlException e)
        {
            if (report) _diagnostics.Add(new SchemaDiagnostic("src-parse", SchemaDiagnosticSeverity.Error, SchemaErrors.Format("src-parse", _access.Redact(e.Message)), uri ?? e.SourceUri, e.LineNumber, e.LinePosition));
            return null;
        }
        catch (Exception e) when (e is IOException or InvalidOperationException)
        {
            if (report) _diagnostics.Add(new SchemaDiagnostic("src-parse", SchemaDiagnosticSeverity.Error, SchemaErrors.Format("src-parse", _access.Redact(e.Message)), uri, 0, 0));
            return null;
        }
    }

    // ---------------------------------------------------------------- registration

    private Dictionary<QName, Def> RegistryOf(string kind) => kind switch
    {
        "simpleType" or "complexType" => _types,
        "element" => _elements,
        "attribute" => _attributes,
        "group" => _groups,
        "attributeGroup" => _attributeGroups,
        _ => _notations,
    };

    /// <summary>Registers a top-level definition (or, for <paramref name="redefined"/> not null, a redefinition replacing one of that document).</summary>
    private void Register(SchemaDoc doc, XElement el, SchemaDoc? redefined)
    {
        string kind = el.Name.LocalName;
        if (redefined != null && kind is not ("simpleType" or "complexType" or "group" or "attributeGroup")) return; // content error reported by Check on the redefine element's children
        string? name = el.Attribute("name")?.Value.Trim();
        if (name == null || !IsNCName(name))
        {
            if (name == null) Report("s4s-att-must-appear", doc, el, kind, "name");
            else Report("s4s-att-invalid-value", doc, el, kind, "name", name);
            return;
        }
        var qn = new QName(doc.Tns, name);
        var registry = RegistryOf(kind);
        Def? original = null;
        if (redefined != null)
        {
            if (!registry.TryGetValue(qn, out original) || (original.Kind != kind && !(original.IsType && kind is "simpleType" or "complexType")))
            {
                Report("src-resolve", doc, el, name);
                return;
            }
        }
        else if (registry.ContainsKey(qn))
        {
            Report("sch-props-correct.2", doc, el, KindLabel(kind), name);
            return;
        }
        object component = kind switch
        {
            "simpleType" => new XsdSimpleType { Name = qn },
            "complexType" => new XsdComplexType { Name = qn },
            "element" => new XsdElementDecl { Name = qn, Scope = DeclarationScope.Global },
            "attribute" => new XsdAttributeDecl { Name = qn, Scope = DeclarationScope.Global },
            "group" => new XsdGroupDefinition { Name = qn, Group = new XsdModelGroup() },
            "attributeGroup" => new XsdAttributeGroup { Name = qn },
            _ => new XsdNotation { Name = qn },
        };
        var def = new Def { Kind = kind, El = el, Doc = doc, Name = qn, Component = component, Original = original };
        Locate((SchemaComponent)component, doc, el);
        if (component is XsdGroupDefinition g) Locate(g.Group, doc, el);
        registry[qn] = def;
        _allDefs.Add(def);
    }

    private static string KindLabel(string kind) => kind switch { "simpleType" or "complexType" => "type", "attributeGroup" => "attribute group", _ => kind };

    private static bool IsNCName(string s)
    {
        if (s.Length == 0) return false;
        try { XmlConvert.VerifyNCName(s); return true; } catch (XmlException) { return false; }
    }
}
