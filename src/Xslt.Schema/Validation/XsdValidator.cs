using System.Xml;
using System.Xml.Linq;
using Xslt.XPath.Xdm;

using Xslt.Schema.Validation;
using Xslt.Schema;
namespace Xslt;

/// <summary>
/// Convenience drivers over <see cref="SchemaValidator"/>: (a) an <see cref="XmlReader"/>, <see cref="XDocument"/>, string or stream is validated and optionally built into an
/// annotated <see cref="XdmDocument"/>; (b) an existing <see cref="XdmNode"/> tree (document or element) is re-validated into a new annotated tree
/// (<c>xsl:validate</c>, <c>validation="strict|lax"</c> on copies); (c) <see cref="SchemaValidator"/> itself is the push API for a result-sink wrapper.
/// The validator is created per call, so one <see cref="XsdValidator"/> is safe to share between threads (the schema set is immutable).
/// </summary>
public sealed class XsdValidator
{
    private readonly XsdSchemaSet _schemas;

    /// <summary>Creates a validator over a compiled schema set; the options default to <see cref="SchemaValidatorOptions"/> defaults.</summary>
    /// <param name="schemas">The compiled schema set to validate against.</param>
    /// <param name="options">The validation options, or <c>null</c> for the defaults.</param>
    /// <exception cref="ArgumentNullException"><paramref name="schemas"/> is <c>null</c>.</exception>
    public XsdValidator(XsdSchemaSet schemas, SchemaValidatorOptions? options = null)
    {
        _schemas = schemas ?? throw new ArgumentNullException(nameof(schemas));
        Options = options ?? new SchemaValidatorOptions();
    }

    /// <summary>The options every call of this validator uses.</summary>
    public SchemaValidatorOptions Options { get; }

    /// <summary>A validator state machine for push use, configured with these options.</summary>
    internal SchemaValidator CreateValidator(IValidatedContentSink? sink = null, SchemaValidatorOptions? options = null) => new(_schemas, options ?? Options, sink);

    // ---- (a) readers and text

    /// <summary>Validates the document the reader is positioned before; with <paramref name="buildTree"/> the result carries the annotated tree.</summary>
    /// <param name="reader">The reader positioned before the document.</param>
    /// <param name="buildTree"><c>true</c> to build the annotated tree into <see cref="ValidationResult.Document"/> and <see cref="ValidationResult.Root"/>.</param>
    /// <param name="mode">Overrides <see cref="SchemaValidatorOptions.Mode"/> for this call, or <c>null</c> to use it.</param>
    /// <returns>The outcome with the errors, warnings and, when requested, the annotated tree.</returns>
    /// <exception cref="XmlException">The input is not well-formed XML.</exception>
    public ValidationResult Validate(XmlReader reader, bool buildTree = false, ValidationMode? mode = null)
    {
        var options = Options;
        if (mode is { } m && m != options.Mode) options = Clone(options, m);
        if (options.BaseUri == null && !string.IsNullOrEmpty(reader.BaseURI)) { if (ReferenceEquals(options, Options)) options = Clone(options, options.Mode); options.BaseUri = reader.BaseURI; }
        var sink = buildTree ? new XdmTreeSink(options.BaseUri) : null;
        var validator = new SchemaValidator(_schemas, options, sink);
        validator.StartDocument(options.BaseUri);
        Pump(reader, validator);
        var result = validator.EndDocument();
        return Finish(result, sink);
    }

    /// <summary>
    /// Validates XML text; with <paramref name="buildTree"/> the result carries the annotated tree. <paramref name="mode"/> overrides <see cref="SchemaValidatorOptions.Mode"/>.
    /// </summary>
    /// <param name="xml">The XML text.</param>
    /// <param name="buildTree"><c>true</c> to build the annotated tree into <see cref="ValidationResult.Document"/> and <see cref="ValidationResult.Root"/>.</param>
    /// <param name="mode">Overrides <see cref="SchemaValidatorOptions.Mode"/> for this call, or <c>null</c> to use it.</param>
    /// <param name="baseUri">The base URI of the document, or <c>null</c> for none.</param>
    /// <returns>The outcome with the errors, warnings and, when requested, the annotated tree.</returns>
    /// <exception cref="XmlException">The input is not well-formed XML.</exception>
    public ValidationResult Validate(string xml, bool buildTree = false, ValidationMode? mode = null, string? baseUri = null)
    {
        using var sr = new StringReader(xml);
        using var reader = XmlReader.Create(sr, ReaderSettings(), baseUri);
        return Validate(reader, buildTree, mode);
    }

    /// <summary>Validates XML read from a stream; <paramref name="baseUri"/> resolves relative schema location hints.</summary>
    /// <param name="stream">The stream with the XML document.</param>
    /// <param name="baseUri">The base URI of the document, or <c>null</c> for none.</param>
    /// <param name="buildTree"><c>true</c> to build the annotated tree into <see cref="ValidationResult.Document"/> and <see cref="ValidationResult.Root"/>.</param>
    /// <param name="mode">Overrides <see cref="SchemaValidatorOptions.Mode"/> for this call, or <c>null</c> to use it.</param>
    /// <returns>The outcome with the errors, warnings and, when requested, the annotated tree.</returns>
    /// <exception cref="XmlException">The input is not well-formed XML.</exception>
    public ValidationResult Validate(Stream stream, string? baseUri = null, bool buildTree = false, ValidationMode? mode = null)
    {
        using var reader = XmlReader.Create(stream, ReaderSettings(), baseUri);
        return Validate(reader, buildTree, mode);
    }

    /// <summary>As <see cref="Validate(Stream, string?, bool, ValidationMode?)"/> with the base URI as a <see cref="Uri"/>.</summary>
    /// <param name="stream">The stream with the XML document.</param>
    /// <param name="baseUri">The base URI of the document.</param>
    /// <param name="buildTree"><c>true</c> to build the annotated tree into <see cref="ValidationResult.Document"/> and <see cref="ValidationResult.Root"/>.</param>
    /// <param name="mode">Overrides <see cref="SchemaValidatorOptions.Mode"/> for this call, or <c>null</c> to use it.</param>
    /// <returns>The outcome with the errors, warnings and, when requested, the annotated tree.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="baseUri"/> is <c>null</c>.</exception>
    /// <exception cref="XmlException">The input is not well-formed XML.</exception>
    public ValidationResult Validate(Stream stream, Uri baseUri, bool buildTree = false, ValidationMode? mode = null)
    {
        ArgumentNullException.ThrowIfNull(baseUri);
        return Validate(stream, baseUri.IsAbsoluteUri ? baseUri.AbsoluteUri : baseUri.OriginalString, buildTree, mode);
    }

    /// <summary>Validates a LINQ to XML document.</summary>
    /// <param name="document">The document to validate.</param>
    /// <param name="buildTree"><c>true</c> to build the annotated tree into <see cref="ValidationResult.Document"/> and <see cref="ValidationResult.Root"/>.</param>
    /// <param name="mode">Overrides <see cref="SchemaValidatorOptions.Mode"/> for this call, or <c>null</c> to use it.</param>
    /// <returns>The outcome with the errors, warnings and, when requested, the annotated tree.</returns>
    public ValidationResult Validate(XDocument document, bool buildTree = false, ValidationMode? mode = null)
    {
        using var reader = document.CreateReader(ReaderOptions.None);
        return Validate(reader, buildTree, mode);
    }

    /// <summary>Validates a LINQ to XML element as the root of the assessment.</summary>
    /// <param name="element">The element to validate.</param>
    /// <param name="buildTree"><c>true</c> to build the annotated tree into <see cref="ValidationResult.Document"/> and <see cref="ValidationResult.Root"/>.</param>
    /// <param name="mode">Overrides <see cref="SchemaValidatorOptions.Mode"/> for this call, or <c>null</c> to use it.</param>
    /// <returns>The outcome with the errors, warnings and, when requested, the annotated tree.</returns>
    public ValidationResult Validate(XElement element, bool buildTree = false, ValidationMode? mode = null)
    {
        using var reader = element.CreateReader(ReaderOptions.None);
        return Validate(reader, buildTree, mode);
    }

    /// <summary>Reader settings of the string and stream overloads: whitespace kept, DTD processing off (inline entities are not expanded), no resolver.</summary>
    /// <param name="allowDtd"><c>true</c> to parse a DTD; the default ignores it.</param>
    /// <returns>New reader settings.</returns>
    public static XmlReaderSettings ReaderSettings(bool allowDtd = false) => new()
    {
        DtdProcessing = allowDtd ? DtdProcessing.Parse : DtdProcessing.Ignore,
        XmlResolver = null,
        IgnoreWhitespace = false,
        IgnoreComments = false,
        IgnoreProcessingInstructions = false,
    };

    // ---- (b) XDM trees

    /// <summary>
    /// Validates an XDM document or element node and builds a new annotated tree (<see cref="ValidationResult.Document"/>, <see cref="ValidationResult.Root"/>);
    /// the source tree is not modified. An element is validated as a subtree root with the given <paramref name="mode"/> (default <see cref="SchemaValidatorOptions.Mode"/>),
    /// optionally against a <paramref name="type"/> (<c>xsl:validate type=</c>).
    /// </summary>
    internal ValidationResult Validate(XdmNode source, ValidationMode? mode = null, XPath.Schema.ISchemaType? type = null, bool buildTree = true)
    {
        var options = Options;
        var m = mode ?? options.Mode;
        bool element = source.Kind == NodeKind.Element;
        if (options.BaseUri == null && source.BaseUri != null) { options = Clone(options, options.Mode); options.BaseUri = source.BaseUri; }
        var sink = buildTree ? new XdmTreeSink(source.BaseUri, standaloneRoot: element) : null;
        var validator = new SchemaValidator(_schemas, options, sink);
        validator.StartDocument(options.BaseUri);
        if (element || type != null) validator.BeginSubtree(m, type);
        else if (m != options.Mode) validator.BeginSubtree(m);
        PumpTree(source, validator);
        var result = validator.EndDocument();
        return Finish(result, sink);
    }

    private static ValidationResult Finish(ValidationResult result, XdmTreeSink? sink)
    {
        if (sink == null) return result;
        var doc = sink.Complete();
        return new ValidationResult(result.Validity, result.Errors, result.Warnings, doc, doc.Root);
    }

    private static SchemaValidatorOptions Clone(SchemaValidatorOptions o, ValidationMode mode) => new()
    {
        Mode = mode, AllowSchemaLocationHints = o.AllowSchemaLocationHints, Security = o.Security, SchemaResolver = o.SchemaResolver, BaseUri = o.BaseUri,
        InsertDefaults = o.InsertDefaults, StripElementOnlyWhitespace = o.StripElementOnlyWhitespace, CheckIdentityConstraints = o.CheckIdentityConstraints, IdentityTrackerFactory = o.IdentityTrackerFactory, MaxErrors = o.MaxErrors,
    };

    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";

    private static void Pump(XmlReader reader, SchemaValidator v)
    {
        var info = reader as IXmlLineInfo;
        bool hasLines = info is { } li && li.HasLineInfo();
        while (reader.Read())
        {
            if (hasLines) { v.Line = info!.LineNumber; v.Column = info.LinePosition; }
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                {
                    bool empty = reader.IsEmptyElement;
                    v.StartElement(new QName(reader.NamespaceURI, reader.LocalName, reader.Prefix));
                    if (reader.HasAttributes)
                    {
                        while (reader.MoveToNextAttribute())
                        {
                            if (reader.NamespaceURI == XmlnsNamespace) v.NamespaceDeclaration(reader.Prefix.Length == 0 ? "" : reader.LocalName, reader.Value);
                            else v.Attribute(new QName(reader.NamespaceURI, reader.LocalName, reader.Prefix), reader.Value);
                        }
                        reader.MoveToElement();
                    }
                    if (empty) v.EndElement();
                    break;
                }
                case XmlNodeType.EndElement: v.EndElement(); break;
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    v.Characters(reader.Value);
                    break;
                case XmlNodeType.Comment: v.Comment(reader.Value); break;
                case XmlNodeType.ProcessingInstruction: v.ProcessingInstruction(reader.Name, reader.Value); break;
            }
        }
    }

    private static void PumpTree(XdmNode source, SchemaValidator v)
    {
        // iterative walk: (node, children enumerator)
        var stack = new Stack<IEnumerator<INode>>();
        void Enter(XdmNode n, XdmNode? parent)
        {
            switch (n.Kind)
            {
                case NodeKind.Element:
                {
                    v.StartElement(n.Name);
                    var parentScope = parent is { Kind: NodeKind.Element } ? parent.InScopeNamespaces().ToDictionary(t => t.prefix, t => t.uri) : null;
                    foreach (var (prefix, uri) in n.InScopeNamespaces())
                    {
                        if (prefix == "xml") continue;
                        if (parentScope != null && parentScope.TryGetValue(prefix, out var pu) && pu == uri) continue;
                        v.NamespaceDeclaration(prefix, uri);
                    }
                    foreach (var a in n.Attributes) v.Attribute(a.Name, a.StringValue);
                    stack.Push(n.Children.GetEnumerator());
                    break;
                }
                case NodeKind.Text: v.Characters(n.StringValue); break;
                case NodeKind.Comment: v.Comment(n.StringValue); break;
                case NodeKind.ProcessingInstruction: v.ProcessingInstruction(n.Name.Local, n.StringValue); break;
            }
        }

        if (source.Kind == NodeKind.Document)
        {
            stack.Push(source.Children.GetEnumerator());
        }
        else
        {
            Enter(source, null);
            if (source.Kind != NodeKind.Element) return;
        }
        var owners = new Stack<XdmNode>();
        if (source.Kind == NodeKind.Element) owners.Push(source);
        else owners.Push(source);
        while (stack.Count > 0)
        {
            var e = stack.Peek();
            if (!e.MoveNext())
            {
                stack.Pop();
                var owner = owners.Pop();
                if (owner.Kind == NodeKind.Element) v.EndElement();
                continue;
            }
            var child = (XdmNode)e.Current;
            int before = stack.Count;
            Enter(child, owners.Peek());
            if (stack.Count > before) owners.Push(child);
        }
    }
}
