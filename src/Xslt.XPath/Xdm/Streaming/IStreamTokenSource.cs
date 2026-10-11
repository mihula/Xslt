using System.Xml;

namespace Xslt.XPath.Xdm.Streaming;

internal enum StreamTokenKind { None, StartElement, EndElement, Text, Comment, ProcessingInstruction, Other }

/// <summary>
/// Extension point: a forward-only pull tokenizer feeding <see cref="StreamingCursor"/>.
/// <para>
/// The shipped implementation is <see cref="XmlReaderTokenSource"/> (System.Xml.XmlReader, DTD prohibited).
/// <b>Planned (NOT implemented) variant:</b> a UTF-8 tokenizer over <c>ReadOnlySpan&lt;byte&gt;</c>/PipeReader that
/// exposes names as spans so that no string is ever created for non-matching nodes. Such a source would
/// implement the *Span members below natively (the defaults just wrap the string members) and the cursor/
/// NameMatcher would need no change. XmlReader exposes strings, not spans, so with the XmlReader source the
/// zero-allocation guarantee depends on NameTable atomization (names are interned once, then reused).
/// </para>
/// <para>Attribute members (<see cref="MoveToFirstAttribute"/> ...) make the name/value properties refer to the
/// attribute until <see cref="MoveToElement"/> is called.</para>
/// </summary>
internal interface IStreamTokenSource : IDisposable
{
    bool Read();
    StreamTokenKind Kind { get; }
    bool IsEmptyElement { get; }
    /// <summary>Element/attribute namespace URI; "" for none. Atomized in <see cref="NameTable"/> if one exists.</summary>
    string NamespaceUri { get; }
    /// <summary>Element/attribute local name, or PI target.</summary>
    string LocalName { get; }
    string Prefix { get; }
    /// <summary>Comment text, PI data or attribute value (allocates a string).</summary>
    string Value { get; }
    XmlNameTable? NameTable { get; }

    ReadOnlySpan<char> LocalNameSpan => LocalName;
    ReadOnlySpan<char> NamespaceUriSpan => NamespaceUri;

    /// <summary>Upper bound of attributes (includes xmlns declarations).</summary>
    int AttributeCount { get; }
    bool MoveToFirstAttribute();
    bool MoveToNextAttribute();
    bool MoveToElement();
    /// <summary>True when the current attribute is an xmlns declaration.</summary>
    bool IsNamespaceDeclaration { get; }
    string? GetAttribute(string ns, string local);
    /// <summary>Compares an attribute value of the current element with <paramref name="value"/>, avoiding a string
    /// allocation when the source can. <paramref name="scratch"/> is caller-owned working space.</summary>
    bool AttributeValueEquals(string ns, string local, string value, char[] scratch);

    /// <summary>Copies a chunk of the current text token; 0 at the end of the token.</summary>
    bool CanReadValueChunk { get; }
    int ReadValueChunk(char[] buffer, int offset, int count);
    /// <summary>Skips the content of the current start element; positions on the token after its end tag.</summary>
    void SkipSubtree();
    IDictionary<string, string> GetNamespacesInScope();
}

/// <summary><see cref="IStreamTokenSource"/> over an <see cref="XmlReader"/>.</summary>
internal sealed class XmlReaderTokenSource : IStreamTokenSource
{
    private readonly XmlReader _r;
    private readonly bool _owns;

    public XmlReaderTokenSource(XmlReader reader, bool ownsReader = false) { _r = reader; _owns = ownsReader; }

    public static XmlReaderSettings CreateSettings() => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreWhitespace = false,
        IgnoreComments = false,
        IgnoreProcessingInstructions = false,
        NameTable = new NameTable(),
    };

    public static XmlReaderTokenSource Create(Stream stream, string? baseUri = null) =>
        new(XmlReader.Create(stream, CreateSettings(), baseUri ?? ""), true);

    public static XmlReaderTokenSource Create(TextReader reader, string? baseUri = null) =>
        new(XmlReader.Create(reader, CreateSettings(), baseUri ?? ""), true);

    public bool Read() => _r.Read();

    public StreamTokenKind Kind => _r.NodeType switch
    {
        XmlNodeType.Element => StreamTokenKind.StartElement,
        XmlNodeType.EndElement => StreamTokenKind.EndElement,
        XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace => StreamTokenKind.Text,
        XmlNodeType.Comment => StreamTokenKind.Comment,
        XmlNodeType.ProcessingInstruction => StreamTokenKind.ProcessingInstruction,
        XmlNodeType.None => StreamTokenKind.None,
        _ => StreamTokenKind.Other,
    };

    public bool IsEmptyElement => _r.IsEmptyElement;
    public string NamespaceUri => _r.NamespaceURI;
    public string LocalName => _r.LocalName;
    public string Prefix => _r.Prefix;
    public string Value => _r.Value;
    public XmlNameTable? NameTable => _r.NameTable;
    public int AttributeCount => _r.AttributeCount;
    public bool MoveToFirstAttribute() => _r.MoveToFirstAttribute();
    public bool MoveToNextAttribute() => _r.MoveToNextAttribute();
    public bool MoveToElement() => _r.MoveToElement();
    public bool IsNamespaceDeclaration => _r.Prefix == "xmlns" || (_r.Prefix.Length == 0 && _r.LocalName == "xmlns");
    public string? GetAttribute(string ns, string local) => _r.GetAttribute(local, ns);

    public bool AttributeValueEquals(string ns, string local, string value, char[] scratch)
    {
        if (!_r.MoveToAttribute(local, ns)) return false;
        try
        {
            if (!_r.CanReadValueChunk) return _r.Value == value;
            int pos = 0;
            while (true)
            {
                int n = _r.ReadValueChunk(scratch, 0, scratch.Length);
                if (n == 0) break;
                if (pos + n > value.Length || !value.AsSpan(pos, n).SequenceEqual(scratch.AsSpan(0, n))) return false;
                pos += n;
            }
            return pos == value.Length;
        }
        finally { _r.MoveToElement(); }
    }

    public int ReadValueChunk(char[] buffer, int offset, int count) => _r.ReadValueChunk(buffer, offset, count);
    public void SkipSubtree() => _r.Skip();
    public IDictionary<string, string> GetNamespacesInScope() =>
        _r is IXmlNamespaceResolver nr
            ? nr.GetNamespacesInScope(XmlNamespaceScope.All)
            : throw new NotSupportedException("The XmlReader does not expose in-scope namespaces (IXmlNamespaceResolver).");

    public bool CanReadValueChunk => _r.CanReadValueChunk;

    public void Dispose() { if (_owns) _r.Dispose(); }
}
