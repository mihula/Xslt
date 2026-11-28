using System.Text;
using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Serialization;

/// <summary>Per-run bookkeeping of the final result trees: the URIs already used (XTDE1490) and a principal result created by an <c>xsl:result-document</c> without href.</summary>
internal sealed class ResultDocumentState
{
    public HashSet<string> Uris { get; } = [];
    /// <summary>The absolute URIs of the documents read by the run (doc, document, ...): writing a result tree to one of them is XTDE1500.</summary>
    public HashSet<string> ReadUris { get; } = [];
    /// <summary>The final result tree written to the base output URI by an explicit xsl:result-document (it becomes the principal result).</summary>
    public XdmResult? Principal { get; set; }
}

/// <summary><c>xsl:result-document</c>: builds a final result tree and hands it, with its URI, to the result-document handler.</summary>
internal sealed class ResultDocumentInstruction : Instruction
{
    private static readonly string[] AvtAttributes =
    [
        "method", "byte-order-mark", "doctype-public", "doctype-system", "encoding", "escape-uri-attributes", "include-content-type",
        "indent", "media-type", "normalization-form", "omit-xml-declaration", "standalone", "undeclare-prefixes",
    ];

    /// <summary>XSLT 3.0 attribute value templates (S7): the names are the keys of the output parameters.</summary>
    private static readonly (string Attribute, string Key)[] Avt30Attributes =
    [
        ("html-version", "html-version"), ("item-separator", "item-separator"), ("json-node-output-method", "json-node-output-method"),
        ("allow-duplicate-names", "allow-duplicate-names"), ("build-tree", "build-tree"), ("parameter-document", "parameter-document"),
    ];

    private readonly bool _v30;
    private readonly Avt? _suppress;

    private readonly Avt? _format, _href, _cdata;
    private readonly (string Name, Avt Value)[] _overrides;
    private readonly QName[] _charMaps;
    private readonly SequenceConstructor _body;
    private readonly Scope _scope;
    private readonly XElement _element;

    private ResultDocumentInstruction(Avt? format, Avt? href, Avt? cdata, (string, Avt)[] overrides, QName[] charMaps, SequenceConstructor body, Scope scope, XElement element, bool v30, Avt? suppress)
    {
        _v30 = v30; _suppress = suppress;
        _format = format; _href = href; _cdata = cdata; _overrides = overrides; _charMaps = charMaps; _body = body; _scope = scope; _element = element;
    }

    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        if (!cc.Options.EnableSchemaAwareness && (el.Attribute("type") != null || el.Attribute("validation") is { } v && (v.Value.Trim() is "strict" || v.Value.Trim() is "lax" && cc.Options.ProcessorVersion != XsltProcessorVersion.Xslt30)))
            throw new XsltStaticException("XTSE1660", "Schema validation of result documents is not supported");
        var overrides = new List<(string, Avt)>();
        foreach (var a in AvtAttributes)
            if (el.Attribute(a) is { } at) overrides.Add((a, Avt.Compile(cc, at.Value, scope, el)));
        if (el.Attribute("output-version") is { } ov) overrides.Add(("version", Avt.Compile(cc, ov.Value, scope, el)));
        bool v30 = cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30;
        if (v30)
            foreach (var (attribute, key) in Avt30Attributes)
                if (el.Attribute(attribute) is { } at30)
                {
                    var avt30 = Avt.Compile(cc, at30.Value, scope, el);
                    if (avt30 is { IsConstant: true } && key != "parameter-document") OutputAttributes.Normalize(key, avt30.Constant, el, scope, "XTSE0020", "XTSE1570", true);
                    overrides.Add((key, avt30));
                }
        var maps = new List<QName>();
        if (el.Attribute("use-character-maps") is { } uc)
            foreach (var tok in uc.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) maps.Add(QNames.Resolve(scope, tok, false, el, "XTSE1590"));
        cc.Outputs.NoteMapUses(maps);
        var format = cc.OptionalAvt(el, "format", scope);
        if (format is { IsConstant: true }) QNames.Resolve(scope, format.Constant, false, el, "XTDE1460");
        return new ResultDocumentInstruction(format, cc.OptionalAvt(el, "href", scope), cc.OptionalAvt(el, "cdata-section-elements", scope),
            overrides.ToArray(), maps.ToArray(), cc.Body(el, scope), scope, el, v30, v30 ? cc.OptionalAvt(el, "suppress-indentation", scope) : null);
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        // XSLT 3.0 also allows it where simple content is built (xsl:attribute, xsl:value-of, xsl:comment, ...): its result is not part of that value.
        output = NodeCopier.Unwrap(output);   // SC9: a validation=preserve wrapper does not change the output state
        bool simpleContent = output is StringSink or Instructions.MessageInstruction.LenientSink && ctx.Run.Model.ProcessorVersion == XsltProcessorVersion.Xslt30;
        if (output is not IFinalResultSink && output is not BufferingSink { FinalOutputState: true } && output is not SequenceSink { FinalOutputState: true } && !simpleContent) // a try or conditional-content buffer keeps the state of the sink it stands for
            throw new XsltDynamicException("XTDE1480", "xsl:result-document is evaluated in temporary output state");
        var run = ctx.Run;
        var defs = run.Model.Outputs;

        // Output definition and overrides.
        OutputParameters p = defs.Unnamed;
        if (_format != null)
        {
            QName fq;
            try { fq = QNames.Resolve(_scope, _format.Evaluate(ctx), false, _element, "XTDE1460"); }
            catch (XsltStaticException e) { throw new XsltDynamicException("XTDE1460", e.Message); }
            if (!defs.Named.TryGetValue(fq, out var named))
                throw new XsltDynamicException("XTDE1460", $"No xsl:output declaration is named '{fq}'");
            p = named;
        }
        var attrs = new Dictionary<string, string>();
        string? invalid = null;
        foreach (var (name, avt) in _overrides)
        {
            // An invalid value is a serialization error (SEPM0016): it surfaces when the result is serialized.
            try { attrs[name] = OutputAttributes.Normalize(name, avt.Evaluate(ctx), _element, _scope, "XTDE0030", "XTDE1570", _v30); }
            catch (XsltStaticException e) { invalid ??= e.Message; }
        }
        var over = OutputAttributes.Parse(attrs, "XTDE0030", _v30) with { InvalidValue = invalid };
        if (_cdata != null)
        {
            var list = new List<QName>();
            foreach (var tok in _cdata.Evaluate(ctx).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                try { list.Add(_scope.ResolveQName(tok, true, _element)); }
                catch (XsltStaticException e) { throw new XsltDynamicException("XTDE0030", e.Message); }
            }
            over = over with { CdataSectionElements = list };
        }
        if (_suppress != null)
        {
            var list = new List<QName>();
            foreach (var tok in _suppress.Evaluate(ctx).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                try { list.Add(_scope.ResolveQName(tok, true, _element)); }
                catch (XsltStaticException e) { throw new XsltDynamicException("XTDE0030", e.Message); }
            }
            over = over with { SuppressIndentation = list };
        }
        if (_charMaps.Length > 0) over = over with { CharacterMap = defs.Combine(_charMaps) };
        p = p.Overlay(over);
        if (_v30) p = ParameterDocuments.Apply(p, run);

        // The URI of the result tree.
        string href = _href?.Evaluate(ctx) ?? "";
        var baseUri = run.Transformation.BaseOutputUri ?? DefaultBase;
        Uri abs;
        try { abs = href.Length == 0 ? baseUri : new Uri(baseUri, href); }
        catch (UriFormatException) { throw new XsltDynamicException("XTDE1490", $"'{href}' is not a valid URI reference"); }
        bool principal = abs.AbsoluteUri == baseUri.AbsoluteUri;
        if (run.Model.ProcessorVersion == XsltProcessorVersion.Xslt30 && run.Results.ReadUris.Contains(abs.AbsoluteUri))
            throw new XsltDynamicException("XTDE1500", $"The URI {abs} is both read and written by the transformation");
        if (!run.Results.Uris.Add(abs.AbsoluteUri))
            throw new XsltDynamicException("XTDE1490", $"Two final result trees are written to the URI {abs}");

        // T11: with EnableStreaming an eligible secondary result is serialized while it is produced (to the host's writer or the file).
        TextWriter? streamed = null;
        var validation = run.Model.SchemaAware ? Validation.ValidationSpec.ParseAtRun(run.Model, _element) : null;   // SC9: parsed per run from the element, so the instruction carries no field for it
        var open = principal || validation is { Validates: true } ? null : run.Transformation.StreamingResultDocumentOpener(run, abs, p, _v30);   // a validated result tree is never streamed
        IFinalResultSink sink = open != null
            ? new GuardedFinalSink(new StreamingResultSink(() => streamed = open(), p), p.ItemSeparator)
            : FinalSinks.Create(p, abs.AbsoluteUri, _v30, run.Model.SchemaAware);
        sink = FinalSinks.Limit(sink, run.OutputLimit, p.CharacterMap);   // SEC9, R2: the result documents and the principal result share the per-run counter (no wrapper without the limit)
        string? outerUri = run.ResultUri;
        int outerTemporary = run.TemporaryDepth;
        run.ResultUri = abs.AbsoluteUri;
        run.TemporaryDepth = 0;
        XdmResult result;
        try { if (validation is { Validates: true }) ExecuteValidated(ctx, sink, validation, p.ItemSeparator != null); else _body.Execute(ctx, sink); result = sink.Complete(p); }
        finally { run.ResultUri = outerUri; run.TemporaryDepth = outerTemporary; streamed?.Dispose(); }
        if (result.IsStreamed) return;
        if (principal) { run.Results.Principal = result; return; }
        if (run.Transformation.ResultDocumentHandler is { } handler) handler(abs, result);
        else if (abs.IsFile)
        {
            if (run.Access.DenyWrite(abs) is { } reason) throw new XsltDynamicException("XSEC0001", $"Access denied: {reason}");
            WriteFile(abs, result, run.Access);
        }
    }

    /// <summary>SC9: strict, lax or type on xsl:result-document: the result tree is built, validated as a document node (XSLT 3.0 24.4.2) and the validated tree (defaults inserted) is what is serialized.</summary>
    private void ExecuteValidated(ExecContext ctx, IResultSink sink, Validation.ValidationSpec validation, bool itemSeparator)
    {
        var buffer = new BufferingSink { FinalOutputState = true };
        _body.Execute(ctx, buffer);
        var tree = new TreeSink();
        buffer.Replay(tree);
        var root = tree.Complete().Root;
        // With an item-separator the separator text nodes between the top-level items make the document invalid (W3C validation-0214).
        if (itemSeparator && root.Children.Count() > 1) throw new XsltDynamicException("XTTE1550", "The result document has several top-level items and an item-separator: its children include text nodes");
        var validated = Validation.ValidationRuntime.ValidateDocument(ctx, root, validation, resultDocument: true);
        NodeCopier.Copy(sink, validated, true);
    }

    /// <summary>
    /// The base output URI of a run without one: the current directory at the time of the call. The directory is read on every call (it can change between runs); the Uri built from it is kept
    /// while the directory string is equal, because building it copied the path about ten times per run (PERF3: about 20 bytes per character of the directory and run, in a loop of tiny transformations
    /// that made an allocation baseline depend on the length of the working directory of the machine that took it). A single immutable entry, replaced as a whole, so no lock is needed.
    /// </summary>
    internal static Uri DefaultBase
    {
        get
        {
            string directory = Directory.GetCurrentDirectory();
            var cached = _defaultBase;
            if (cached != null && string.Equals(cached.Directory, directory, StringComparison.Ordinal)) return cached.Base;
            var uri = new Uri(new Uri(directory + Path.DirectorySeparatorChar), "result");
            _defaultBase = new DefaultBaseEntry(directory, uri);
            return uri;
        }
    }

    private sealed class DefaultBaseEntry(string directory, Uri @base)
    {
        public readonly string Directory = directory;
        public readonly Uri Base = @base;
    }

    private static volatile DefaultBaseEntry? _defaultBase;

    internal static Encoding EncodingOf(OutputParameters p) =>
        (p.EncodingRaw is { } name && EncodingSupport.IsSupported(name)) ? Encoding.GetEncoding(name.Trim()) : new UTF8Encoding(false);

    private static void WriteFile(Uri uri, XdmResult result, AccessScope access)
    {
        string text = result.Serialize();
        try
        {
            using var writer = new StreamWriter(access.OpenWrite(uri), EncodingOf(result.Output));
            writer.Write(text);
        }
        catch (AccessDeniedException e) { throw new XsltDynamicException("XSEC0001", $"Access denied: {e.Message}"); }
    }

    /// <summary>T11: opens the file of a streamed secondary result (same policy checks, directory creation and encoding as <see cref="WriteFile"/>).</summary>
    internal static TextWriter OpenFile(Uri uri, OutputParameters p, AccessScope access)
    {
        try { return new StreamWriter(access.OpenWrite(uri), EncodingOf(p), 1 << 16); }
        catch (AccessDeniedException e) { throw new XsltDynamicException("XSEC0001", $"Access denied: {e.Message}"); }
    }
}
