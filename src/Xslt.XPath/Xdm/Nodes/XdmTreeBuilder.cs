using System.Collections;
using System.Xml;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;
using Xslt.XPath;


namespace Xslt.Xdm;

/// <summary>Options of <see cref="XdmTreeBuilder"/> and its parsing helpers.</summary>
public sealed class XdmTreeBuilderOptions
{
    /// <summary>Drop whitespace-only text nodes while parsing. Default false (strip nothing).</summary>
    public bool StripWhitespace { get; set; }
    /// <summary>Allow DTDs (entities are expanded). Default false (DtdProcessing.Prohibit).</summary>
    public bool AllowDtd { get; set; }
    /// <summary>
    /// Build a tree whose root is the single top-level node itself (element, text, comment, processing instruction or attribute) instead
    /// of a document node: the root has no parent, <c>root()</c> returns it and a rooted path <c>/</c> on it raises XPDY0050.
    /// Exactly one top-level node must be added before <see cref="XdmTreeBuilder.Complete"/>. Default false (document-rooted).
    /// </summary>
    public bool StandaloneRoot { get; set; }
    /// <summary>When set, parsing stops with XSEC0002 as soon as the tree has more nodes (elements, attributes, text, comments, processing instructions) than this. Null (default): unlimited, no counting.</summary>
    public long? MaxNodes { get; set; }
    /// <summary>The execution budget (token and deadline) of the evaluation that parses; the reader is polled every 256 reads and a cancelled or expired budget ends the parse with XSEC0004 or XSEC0003. Null: no polling.</summary>
    internal Xslt.XPath.Security.ExecutionBudget? Budget { get; set; }
}

/// <summary>
/// Builds an <see cref="XdmDocument"/>. Use the static Parse/Load helpers for XML text, or the
/// StartElement/Attribute/Text/... methods to construct a tree programmatically.
/// </summary>
public sealed class XdmTreeBuilder
{
    private byte[] _kind = new byte[64];
    private int[] _name = new int[64], _parent = new int[64], _end = new int[64], _vStart = new int[64], _vLen = new int[64], _attrCount = new int[64];
    private char[] _text = new char[256];
    private char[] _misc = new char[64];
    private int _textLen, _miscLen, _count;
    private readonly long _maxNodes;   // checked where the node arrays grow (so at most twice over) and at Complete; long.MaxValue: unlimited
    private readonly List<QName> _names = [];
    private readonly Dictionary<(string, string, string), int> _nameMap = [];
    private readonly Dictionary<int, (int, int)> _nsDecls = [];
    private readonly List<(string, string)> _nsList = [];
    private HashSet<int>? _noInherit;
    private Dictionary<int, string[]>? _hidden;
    private readonly Stack<int> _open = new();
    // Base URIs of elements read from external entities (their own location), by node index, and the effective base while reading.
    private Dictionary<int, string>? _entityBases;
    private readonly Stack<string?> _readBases = new();
    private string? _baseUri;
    private bool _attrsAllowed;
    private int _currentElement = -1;
    private HashSet<int>? _idAttrs, _idrefAttrs;
    // Schema type annotations (sparse while building; null for every tree built without a schema, so untyped building pays nothing).
    private AnnotationSet? _ann;

    private readonly bool _standalone;

    /// <summary>
    /// The base URI recorded for the finished tree (the base URI of its root: the document node, or the element of a standalone
    /// root). It may be changed until <see cref="Complete"/>, so a caller that only learns it while building (a copied element
    /// keeps the base URI of its original, XDM element copy) can set it late.
    /// </summary>
    public string? BaseUri { get => _baseUri; set => _baseUri = value; }

    /// <summary>Creates a builder; <paramref name="baseUri"/> becomes the base URI of the document.</summary>
    /// <param name="baseUri">The base URI of the document, or <c>null</c> for none.</param>
    public XdmTreeBuilder(string? baseUri = null) : this(baseUri, null) { }

    /// <summary>Creates a builder with options.</summary>
    /// <param name="baseUri">The base URI of the document, or <c>null</c> for none.</param>
    /// <param name="options">The options (<see cref="XdmTreeBuilderOptions.StandaloneRoot"/> and <see cref="XdmTreeBuilderOptions.MaxNodes"/> apply to the builder), or <c>null</c> for the defaults.</param>
    public XdmTreeBuilder(string? baseUri, XdmTreeBuilderOptions? options)
    {
        _baseUri = baseUri;
        _standalone = options?.StandaloneRoot ?? false;
        _maxNodes = options?.MaxNodes ?? long.MaxValue;
        int d = NewNode(NodeKind.Document, -1, -1);
        _vStart[d] = 0;
        _open.Push(d);
    }

    // ------------------------------------------------------------------ static helpers

    /// <summary>Parses XML text into a document; DTDs are prohibited unless the options allow them.</summary>
    /// <param name="xml">The XML text.</param>
    /// <param name="options">The parse options, or <c>null</c> for the defaults.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/> is <c>null</c>.</exception>
    /// <exception cref="System.Xml.XmlException">The input is not well-formed XML, or it has a DTD and <see cref="XdmTreeBuilderOptions.AllowDtd"/> is not set.</exception>
    /// <exception cref="SecurityPolicyException">The document has more nodes than <see cref="XdmTreeBuilderOptions.MaxNodes"/> allows.</exception>
    public static XdmDocument Parse(string xml, XdmTreeBuilderOptions? options = null)
    {
        using var sr = new StringReader(xml);
        using var r = XmlReader.Create(sr, Settings(options));
        return Load(r, null, options);   // Load(XmlReader) polls options.Budget
    }

    /// <summary>Parses XML from a stream into a document.</summary>
    /// <param name="stream">The stream with the XML document.</param>
    /// <param name="baseUri">The base URI of the document, or <c>null</c> for none.</param>
    /// <param name="options">The parse options, or <c>null</c> for the defaults.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <c>null</c>.</exception>
    /// <exception cref="System.Xml.XmlException">The input is not well-formed XML, or it has a DTD and <see cref="XdmTreeBuilderOptions.AllowDtd"/> is not set.</exception>
    /// <exception cref="SecurityPolicyException">The document has more nodes than <see cref="XdmTreeBuilderOptions.MaxNodes"/> allows.</exception>
    public static XdmDocument Load(Stream stream, string? baseUri = null, XdmTreeBuilderOptions? options = null)
    {
        using var r = XmlReader.Create(stream, Settings(options), baseUri ?? "");
        return Load(r, baseUri, options);
    }

    /// <summary>As <see cref="Load(Stream, string?, XdmTreeBuilderOptions?)"/> with the base URI as a <see cref="Uri"/> (<see cref="Uri.OriginalString"/> for a relative one, else <see cref="Uri.AbsoluteUri"/>).</summary>
    /// <param name="stream">The stream with the XML document.</param>
    /// <param name="baseUri">The base URI of the document.</param>
    /// <param name="options">The parse options, or <c>null</c> for the defaults.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="baseUri"/> is <c>null</c>.</exception>
    /// <exception cref="System.Xml.XmlException">The input is not well-formed XML, or it has a DTD and <see cref="XdmTreeBuilderOptions.AllowDtd"/> is not set.</exception>
    /// <exception cref="SecurityPolicyException">The document has more nodes than <see cref="XdmTreeBuilderOptions.MaxNodes"/> allows.</exception>
    public static XdmDocument Load(Stream stream, Uri baseUri, XdmTreeBuilderOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(baseUri);
        return Load(stream, baseUri.IsAbsoluteUri ? baseUri.AbsoluteUri : baseUri.OriginalString, options);
    }

    /// <summary>Builds a document from the content of the reader.</summary>
    /// <param name="reader">The reader to read the document from.</param>
    /// <param name="baseUri">The base URI of the document, or <c>null</c> to use the base URI of the reader.</param>
    /// <param name="options">The parse options, or <c>null</c> for the defaults.</param>
    /// <returns>The document.</returns>
    /// <exception cref="SecurityPolicyException">The document has more nodes than <see cref="XdmTreeBuilderOptions.MaxNodes"/> allows.</exception>
    public static XdmDocument Load(XmlReader reader, string? baseUri = null, XdmTreeBuilderOptions? options = null)
    {
        if (options?.Budget != null) reader = Xslt.XPath.Security.PollingXmlReader.Wrap(reader, options.Budget);   // the wrapper forwards Settings, so the DTD default cap still applies
        var b = new XdmTreeBuilder(baseUri ?? (string.IsNullOrEmpty(reader.BaseURI) ? null : reader.BaseURI));
        b.ReadFrom(reader, options?.StripWhitespace ?? false, options?.MaxNodes ?? long.MaxValue);
        return b.Complete();
    }

    private static XmlReaderSettings Settings(XdmTreeBuilderOptions? o)
    {
        var s = new XmlReaderSettings
        {
            DtdProcessing = o?.AllowDtd == true ? DtdProcessing.Parse : DtdProcessing.Prohibit,
            IgnoreWhitespace = o?.StripWhitespace ?? false,
            XmlResolver = null,
        };
        return s;
    }

    // Attribute types declared by <!ATTLIST> in the internal DTD subset: (element name, attribute name) -> true = ID, false = IDREF/IDREFS.
    // XmlReader does not expose DTD attribute types without validation, so the declarations are read from the DOCTYPE text.
    private Dictionary<(string Element, string Attribute), bool>? _dtdAttTypes;

    private static readonly System.Text.RegularExpressions.Regex AttlistRx =
        new(@"<!ATTLIST\s+([^\s>]+)\s+((?:[^>""']|""[^""]*""|'[^']*')*)>", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    private static readonly System.Text.RegularExpressions.Regex AttTokenRx =
        new(@"""[^""]*""|'[^']*'|\([^)]*\)|[^\s(""']+", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private void ReadDtdAttributeTypes(string internalSubset)
    {
        foreach (System.Text.RegularExpressions.Match m in AttlistRx.Matches(internalSubset))
        {
            string element = m.Groups[1].Value;
            var tokens = AttTokenRx.Matches(m.Groups[2].Value).Select(t => t.Value).ToArray();
            for (int i = 0; i + 1 < tokens.Length;)
            {
                string name = tokens[i], type = tokens[i + 1];
                i += 2;
                if (type == "NOTATION" && i < tokens.Length) i++;      // NOTATION (a|b)
                if (i < tokens.Length)
                {
                    if (tokens[i] == "#FIXED") i += 2;                  // #FIXED "value"
                    else i++;                                           // #REQUIRED | #IMPLIED | "default"
                }
                bool? isId = type switch { "ID" => true, "IDREF" or "IDREFS" => false, _ => null };
                if (isId != null) (_dtdAttTypes ??= [])[(element, name)] = isId.Value;
            }
        }
    }

    private static readonly char[] XmlIdSeparators = [' ', (char)9, (char)10, (char)13];

    private void ReadFrom(XmlReader reader, bool strip, long maxNodes = long.MaxValue)
    {
        // attribute values that come from <!ATTLIST> defaults are charged against the entity cap of the reader (MaxCharactersFromEntities): they multiply like
        // entity references (one declaration, a copy per element) and the reader does not count them. Only a document with a DOCTYPE pays for the test.
        bool hasDtd = false;
        long defaultBudget = long.MaxValue;
        while (reader.Read())
        {
            if (_count > maxNodes) throw Xslt.SecurityPolicyException.LimitExceeded($"The document has more than {maxNodes} nodes (MaxNodes)");
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    bool empty = reader.IsEmptyElement;
                    string elementRawName = reader.Name;
                    StartElement(new QName(reader.NamespaceURI, reader.LocalName, reader.Prefix));
                    NoteEntityBase(reader.BaseURI, reader.GetAttribute("base", "http://www.w3.org/XML/1998/namespace") != null);
                    if (reader.HasAttributes)
                    {
                        while (reader.MoveToNextAttribute())
                        {
                            if (hasDtd && reader.IsDefault && (defaultBudget -= reader.Value.Length) < 0)
                                throw new XmlException($"The document gets more than {reader.Settings?.MaxCharactersFromEntities} characters from the attribute defaults of its DTD (the limit on characters from entities)");
                            if (reader.Prefix == "xmlns") Namespace(reader.LocalName, reader.Value);
                            else if (reader.Prefix.Length == 0 && reader.LocalName == "xmlns") Namespace("", reader.Value);
                            else
                            {
                                Attribute(new QName(reader.NamespaceURI, reader.LocalName, reader.Prefix),
                                    // xml:id is processed as an attribute of type ID: its value is whitespace-normalized (xml:id Version 1.0 section 4)
                                    reader.LocalName == "id" && reader.NamespaceURI == "http://www.w3.org/XML/1998/namespace"
                                        ? string.Join(' ', reader.Value.Split(XmlIdSeparators, StringSplitOptions.RemoveEmptyEntries)) : reader.Value);
                                if (_dtdAttTypes != null && _dtdAttTypes.TryGetValue((elementRawName, reader.Name), out bool isId))
                                    (isId ? _idAttrs ??= [] : _idrefAttrs ??= []).Add(_count - 1);
                            }
                        }
                        reader.MoveToElement();
                    }
                    if (empty) { EndElement(); _readBases.Pop(); }
                    break;
                case XmlNodeType.DocumentType:
                    hasDtd = true;
                    if (reader.Settings is { MaxCharactersFromEntities: > 0 } readerSettings) defaultBudget = readerSettings.MaxCharactersFromEntities;
                    if (reader.Value.Length > 0) ReadDtdAttributeTypes(reader.Value);
                    break;
                case XmlNodeType.EndElement:
                    EndElement();
                    _readBases.Pop();
                    break;
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    if (_open.Count == 1 && string.IsNullOrWhiteSpace(reader.Value)) break; // prolog/epilog
                    if (strip && reader.NodeType != XmlNodeType.CDATA && string.IsNullOrWhiteSpace(reader.Value)) break;
                    Text(reader.Value);
                    break;
                case XmlNodeType.Comment:
                    Comment(reader.Value);
                    break;
                case XmlNodeType.ProcessingInstruction:
                    ProcessingInstruction(reader.Name, reader.Value);
                    // a processing instruction inside an external entity has the entity's URI as its base URI
                    if (reader.BaseURI.Length > 0 && _readBases.Count > 0 && _readBases.Peek() is { } enclosing && reader.BaseURI != enclosing)
                        (_entityBases ??= [])[_count - 1] = reader.BaseURI;
                    break;
            }
        }
    }

    /// <summary>
    /// Records the location of an element that comes from an external entity: the reader reports the entity's URI as the base URI of its nodes,
    /// which differs from that of the enclosing element. (An element with xml:base is left to the xml:base rules.)
    /// </summary>
    private void NoteEntityBase(string readerBase, bool hasXmlBase)
    {
        string? effective = _readBases.Count > 0 ? _readBases.Peek() : _baseUri;
        if (readerBase.Length > 0 && effective != null && readerBase != effective && _readBases.Count > 0)
        {
            (_entityBases ??= [])[_currentElement] = readerBase;
            effective = readerBase;
        }
        _readBases.Push(effective);
    }

    // ------------------------------------------------------------------ programmatic API

    /// <summary>Starts an element; attributes and namespace declarations are added next.</summary>
    /// <param name="name">The name of the element.</param>
    public void StartElement(QName name)
    {
        int parent = _open.Peek();
        int i = NewNode(NodeKind.Element, Intern(name), parent);
        _vStart[i] = _textLen;
        _open.Push(i);
        _currentElement = i;
        _attrsAllowed = true;
    }

    /// <summary>Adds an attribute to the element just started (must precede any content).</summary>
    /// <param name="name">The name of the attribute.</param>
    /// <param name="value">The value of the attribute.</param>
    /// <exception cref="InvalidOperationException">An attribute does not directly follow <see cref="StartElement"/> or another attribute or namespace declaration.</exception>
    public void Attribute(QName name, string value)
    {
        bool freeAttr = _standalone && _open.Count == 1 && _count == 1;
        if (!_attrsAllowed && !freeAttr) throw new InvalidOperationException("Attributes must directly follow StartElement");
        int el = _open.Peek();
        int i = NewNode(NodeKind.Attribute, Intern(name), el);
        SetMisc(i, value);
        _end[i] = i + 1;
        _attrCount[el]++;
    }

    /// <summary>Records a namespace declaration on the element just started.</summary>
    /// <param name="prefix">The namespace prefix; the empty string declares the default namespace.</param>
    /// <param name="uri">The namespace URI.</param>
    /// <exception cref="InvalidOperationException">The declaration does not directly follow <see cref="StartElement"/>.</exception>
    public void Namespace(string prefix, string uri)
    {
        if (!_attrsAllowed) throw new InvalidOperationException("Namespaces must directly follow StartElement");
        int el = _open.Peek();
        if (_nsDecls.TryGetValue(el, out var r)) _nsDecls[el] = (r.Item1, r.Item2 + 1);
        else _nsDecls[el] = (_nsList.Count, 1);
        _nsList.Add((prefix, uri));
    }

    /// <summary>Marks the element just started as not inheriting the namespaces of its parent (its in-scope namespaces are its own declarations only).</summary>
    /// <exception cref="InvalidOperationException">The call does not directly follow <see cref="StartElement"/>.</exception>
    public void NoInheritNamespaces()
    {
        if (!_attrsAllowed) throw new InvalidOperationException("NoInheritNamespaces must directly follow StartElement");
        (_noInherit ??= []).Add(_open.Peek());
    }

    /// <summary>Marks the element just started as not seeing the namespace bindings of the given prefixes of its ancestors.</summary>
    /// <param name="prefixes">The prefixes to hide.</param>
    /// <exception cref="InvalidOperationException">The call does not directly follow <see cref="StartElement"/>.</exception>
    public void HideNamespaces(string[] prefixes)
    {
        if (!_attrsAllowed) throw new InvalidOperationException("HideNamespaces must directly follow StartElement");
        (_hidden ??= [])[_open.Peek()] = prefixes;
    }

    /// <summary>Ends the innermost open element.</summary>
    /// <exception cref="InvalidOperationException">No element is open.</exception>
    public void EndElement()
    {
        if (_open.Count <= 1) throw new InvalidOperationException("No open element");
        int el = _open.Pop();
        _end[el] = _count;
        _vLen[el] = _textLen - _vStart[el];
        _attrsAllowed = false;
    }

    /// <summary>Adds a text node (adjacent text is merged; empty text adds nothing).</summary>
    /// <param name="value">The text.</param>
    public void Text(string value)
    {
        if (value.Length == 0) return;
        _attrsAllowed = false;
        int last = _count - 1;
        EnsureText(value.Length);
        if (last > 0 && _kind[last] == (byte)NodeKind.Text && _parent[last] == _open.Peek())
        {
            // Adjacent text nodes are merged; the text buffer tail belongs to the last text node.
            value.CopyTo(0, _text, _textLen, value.Length);
            _textLen += value.Length;
            _vLen[last] += value.Length;
            return;
        }
        int i = NewNode(NodeKind.Text, -1, _open.Peek());
        _vStart[i] = _textLen;
        _vLen[i] = value.Length;
        value.CopyTo(0, _text, _textLen, value.Length);
        _textLen += value.Length;
        _end[i] = i + 1;
    }

    /// <summary>
    /// Adds the free-standing text node of a <see cref="XdmTreeBuilderOptions.StandaloneRoot"/> tree; unlike <see cref="Text"/> the value may be empty
    /// (an empty text node is a node, XQuery <c>text { "" }</c>).
    /// </summary>
    /// <param name="value">The text, possibly empty.</param>
    /// <exception cref="InvalidOperationException">The builder is not an empty standalone builder.</exception>
    public void FreeText(string value)
    {
        if (!_standalone || _open.Count != 1 || _count != 1) throw new InvalidOperationException("FreeText needs an empty standalone builder");
        _attrsAllowed = false;
        EnsureText(value.Length);
        int i = NewNode(NodeKind.Text, -1, _open.Peek());
        _vStart[i] = _textLen;
        _vLen[i] = value.Length;
        value.CopyTo(0, _text, _textLen, value.Length);
        _textLen += value.Length;
        _end[i] = i + 1;
    }

    /// <summary>Adds a comment node.</summary>
    /// <param name="value">The text of the comment.</param>
    public void Comment(string value)
    {
        _attrsAllowed = false;
        int i = NewNode(NodeKind.Comment, -1, _open.Peek());
        SetMisc(i, value);
        _end[i] = i + 1;
    }

    /// <summary>Adds a processing-instruction node.</summary>
    /// <param name="target">The target of the processing instruction.</param>
    /// <param name="data">The data of the processing instruction.</param>
    public void ProcessingInstruction(string target, string data)
    {
        _attrsAllowed = false;
        int i = NewNode(NodeKind.ProcessingInstruction, Intern(new QName("", target)), _open.Peek());
        SetMisc(i, data);
        _end[i] = i + 1;
    }

    /// <summary>Finishes the tree and returns it; the builder cannot be used afterwards.</summary>
    /// <returns>The finished document.</returns>
    /// <exception cref="InvalidOperationException">An element is still open, or a standalone tree does not have exactly one top-level node.</exception>
    /// <exception cref="SecurityPolicyException">The document has more nodes than <see cref="XdmTreeBuilderOptions.MaxNodes"/> allows.</exception>
    public XdmDocument Complete()
    {
        if (_open.Count != 1) throw new InvalidOperationException("Unclosed element");
        if (_count > _maxNodes) TooManyNodes();
        if (_standalone) return CompleteStandalone();
        _end[0] = _count;
        _vLen[0] = _textLen;
        int n = _count;
        var doc = new XdmDocument(
            _kind.AsSpan(0, n).ToArray(), _name.AsSpan(0, n).ToArray(), _parent.AsSpan(0, n).ToArray(), _end.AsSpan(0, n).ToArray(),
            _vStart.AsSpan(0, n).ToArray(), _vLen.AsSpan(0, n).ToArray(), _attrCount.AsSpan(0, n).ToArray(),
            _text.AsSpan(0, _textLen).ToArray(), _misc.AsSpan(0, _miscLen).ToArray(), _names.ToArray(),
            _nsDecls, _nsList, _baseUri);
        doc.IdAttributes = _idAttrs;
        doc.IdRefAttributes = _idrefAttrs;
        doc.NoInheritNamespaces = _noInherit;
        doc.HiddenNamespaces = _hidden;
        doc.EntityBaseUris = _entityBases;
        if (_ann != null) ApplyAnnotations(doc, 0);
        return doc;
    }

    /// <summary>Drops the private document node: the single top-level node becomes node 0 and loses its parent.</summary>
    private XdmDocument CompleteStandalone()
    {
        if (_count < 2 || TopLevelCount() != 1) throw new InvalidOperationException("A standalone tree needs exactly one top-level node");
        int n = _count - 1;
        var kind = _kind.AsSpan(1, n).ToArray();
        var name = _name.AsSpan(1, n).ToArray();
        var parent = new int[n]; var end = new int[n];
        for (int i = 0; i < n; i++) { parent[i] = _parent[i + 1] - 1; end[i] = _end[i + 1] - 1; }
        var vStart = _vStart.AsSpan(1, n).ToArray();
        var vLen = _vLen.AsSpan(1, n).ToArray();
        var attrCount = _attrCount.AsSpan(1, n).ToArray();
        var nsDecls = new Dictionary<int, (int, int)>();
        foreach (var (k, v) in _nsDecls) if (k > 0) nsDecls[k - 1] = v;
        var doc = new XdmDocument(kind, name, parent, end, vStart, vLen, attrCount,
            _text.AsSpan(0, _textLen).ToArray(), _misc.AsSpan(0, _miscLen).ToArray(), _names.ToArray(), nsDecls, _nsList, _baseUri);
        if (_idAttrs != null) doc.IdAttributes = [.. _idAttrs.Select(i => i - 1)];
        if (_idrefAttrs != null) doc.IdRefAttributes = [.. _idrefAttrs.Select(i => i - 1)];
        if (_noInherit != null) doc.NoInheritNamespaces = [.. _noInherit.Where(i => i > 0).Select(i => i - 1)];
        if (_hidden != null) doc.HiddenNamespaces = _hidden.Where(kv => kv.Key > 0).ToDictionary(kv => kv.Key - 1, kv => kv.Value);
        if (_ann != null) ApplyAnnotations(doc, 1);
        return doc;
    }

    /// <summary>
    /// Annotates the element that is currently open (the last <see cref="StartElement"/> not yet ended) with the schema type it was validated against,
    /// and records whether it is nilled (xsi:nil). Only schema-aware callers use this; a tree without annotations keeps no annotation storage.
    /// </summary>
    internal void AnnotateCurrentElement(ISchemaType type, bool nilled = false)
    {
        ArgumentNullException.ThrowIfNull(type);
        int el = _open.Peek();
        if (_kind[el] != (byte)NodeKind.Element) throw new InvalidOperationException("No open element to annotate");
        var a = _ann ??= new AnnotationSet();
        a.Types[el] = type;
        if (nilled) (a.Nilled ??= []).Add(el);
    }

    /// <summary>Annotates the attribute added last (it must be the most recently added node) with its schema type.</summary>
    internal void AnnotateLastAttribute(ISchemaType type)
    {
        ArgumentNullException.ThrowIfNull(type);
        int a = _count - 1;
        if (a < 1 || _kind[a] != (byte)NodeKind.Attribute) throw new InvalidOperationException("The last node is not an attribute");
        (_ann ??= new AnnotationSet()).Types[a] = type;
    }

    /// <summary>Marks the attribute added last as an ID (<paramref name="idRef"/> false: is-id) or as IDREF/IDREFS (true: is-idrefs); used by schema validation for xs:ID / xs:IDREF typed attributes.</summary>
    /// <param name="idRef"><c>false</c> to mark an ID, <c>true</c> to mark IDREF or IDREFS.</param>
    /// <exception cref="InvalidOperationException">The last node added is not an attribute.</exception>
    public void MarkLastAttributeIdKind(bool idRef)
    {
        int a = _count - 1;
        if (a < 1 || _kind[a] != (byte)NodeKind.Attribute) throw new InvalidOperationException("The last node is not an attribute");
        (idRef ? _idrefAttrs ??= [] : _idAttrs ??= []).Add(a);
    }

    /// <summary>Marks the open element as an ID (is-id) or IDREF/IDREFS (is-idrefs) because its typed value is of type xs:ID / xs:IDREF; call before <see cref="EndElement"/>.</summary>
    /// <param name="idRef"><c>false</c> to mark an ID, <c>true</c> to mark IDREF or IDREFS.</param>
    /// <exception cref="InvalidOperationException">No element is open.</exception>
    public void MarkCurrentElementIdKind(bool idRef)
    {
        int el = _open.Peek();
        if (_kind[el] != (byte)NodeKind.Element) throw new InvalidOperationException("No open element to mark");
        (idRef ? _idrefAttrs ??= [] : _idAttrs ??= []).Add(el);
    }

    /// <summary>Sparse annotations while building (one reference in the builder, null for untyped trees).</summary>
    private sealed class AnnotationSet
    {
        public readonly Dictionary<int, ISchemaType> Types = [];
        public HashSet<int>? Nilled;
    }

    private void ApplyAnnotations(XdmDocument doc, int shift)
    {
        int n = doc.NodeCount;
        var set = _ann!;
        var types = new List<ISchemaType?> { null };   // id 0 = not annotated (xs:untyped / xs:untypedAtomic)
        var ids = new Dictionary<ISchemaType, int>(ReferenceEqualityComparer.Instance);
        var ann = new int[n];
        foreach (var (node, type) in set.Types)
        {
            int i = node - shift;
            if (i < 0 || i >= n) continue;
            if (!ids.TryGetValue(type, out int id)) { id = types.Count; types.Add(type); ids[type] = id; }
            ann[i] = id;
        }
        BitArray? bits = null;
        if (set.Nilled != null)
        {
            bits = new BitArray(n);
            foreach (int node in set.Nilled) { int i = node - shift; if (i >= 0 && i < n) bits[i] = true; }
        }
        doc.Annotations = new XdmAnnotations(ann, types.ToArray(), bits);
    }

    private int TopLevelCount()
    {
        int c = 0;
        for (int j = 1; j < _count; j = _end[j]) c++;
        return c;
    }

    // ------------------------------------------------------------------ internals

    private int NewNode(NodeKind kind, int name, int parent)
    {
        if (_count == _kind.Length)
        {
            if (_count > _maxNodes) TooManyNodes();
            int n = _count * 2;
            Array.Resize(ref _kind, n); Array.Resize(ref _name, n); Array.Resize(ref _parent, n); Array.Resize(ref _end, n);
            Array.Resize(ref _vStart, n); Array.Resize(ref _vLen, n); Array.Resize(ref _attrCount, n);
        }
        int i = _count++;
        _kind[i] = (byte)kind; _name[i] = name; _parent[i] = parent;
        _end[i] = 0; _vStart[i] = 0; _vLen[i] = 0; _attrCount[i] = 0;
        return i;
    }

    private void TooManyNodes() => throw Xslt.SecurityPolicyException.LimitExceeded($"The tree has more than {_maxNodes} nodes (MaxNodes)");

    private void SetMisc(int i, string value)
    {
        if (_miscLen + value.Length > _misc.Length) Array.Resize(ref _misc, Math.Max(_misc.Length * 2, _miscLen + value.Length));
        value.CopyTo(0, _misc, _miscLen, value.Length);
        _vStart[i] = _miscLen;
        _vLen[i] = value.Length;
        _miscLen += value.Length;
    }

    private void EnsureText(int extra)
    {
        if (_textLen + extra > _text.Length) Array.Resize(ref _text, Math.Max(_text.Length * 2, _textLen + extra));
    }

    private int Intern(QName q)
    {
        var key = (q.Namespace, q.Local, q.Prefix);
        if (_nameMap.TryGetValue(key, out int idx)) return idx;
        idx = _names.Count;
        _names.Add(q);
        _nameMap[key] = idx;
        return idx;
    }
}
