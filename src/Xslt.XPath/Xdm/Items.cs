using System.Collections;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Xdm;

/// <summary>XDM sequence. Always flat; never contains a nested sequence. Items are themselves singleton sequences.</summary>
public interface ISequence : IEnumerable<IItem>
{
    /// <summary>The number of items.</summary>
    int Count { get; }
    /// <summary>The item at the 0-based position.</summary>
    IItem this[int index] { get; }          // 0-based
    /// <summary>True when the sequence has no items.</summary>
    bool IsEmpty => Count == 0;

    /// <summary>
    /// Closes the data model to implementations outside the library: an <c>internal</c> abstract member cannot be implemented by an external type, so the item and sequence
    /// types of the engine are the only implementations (hosts create values through <see cref="XdmSequence"/>, the <c>Xs*</c> classes and the tree builder). Not called.
    /// </summary>
    internal void Seal();
}

/// <summary>An XDM item: atomic value or node. Every item is also a singleton sequence (no wrapper allocation).</summary>
public interface IItem : ISequence
{
    /// <summary>The string value of the item (nodes: XDM string-value; atomics: canonical lexical form).</summary>
    string StringValue { get; }
}

/// <summary>The atomic type tag carried by every atomic value (built-in XSD types of XDM 3.1, section 3.3.1).</summary>
public enum XsType
{
    /// <summary>xs:untypedAtomic.</summary>
    UntypedAtomic,
    /// <summary>xs:string.</summary>
    String,
    /// <summary>xs:boolean.</summary>
    Boolean,
    /// <summary>xs:integer.</summary>
    Integer,
    /// <summary>xs:decimal.</summary>
    Decimal,
    /// <summary>xs:float.</summary>
    Float,
    /// <summary>xs:double.</summary>
    Double,
    /// <summary>xs:anyURI.</summary>
    AnyUri,
    /// <summary>xs:QName.</summary>
    QName,
    /// <summary>xs:date.</summary>
    Date,
    // Pre-allocated for the QT3 conformance drive (implementations land in separate worktrees; do not reorder).
    // Date/time family:
    /// <summary>xs:dateTime.</summary>
    DateTime,
    /// <summary>xs:time.</summary>
    Time,
    /// <summary>xs:duration.</summary>
    Duration,
    /// <summary>xs:yearMonthDuration.</summary>
    YearMonthDuration,
    /// <summary>xs:dayTimeDuration.</summary>
    DayTimeDuration,
    /// <summary>xs:gYearMonth.</summary>
    GYearMonth,
    /// <summary>xs:gYear.</summary>
    GYear,
    /// <summary>xs:gMonthDay.</summary>
    GMonthDay,
    /// <summary>xs:gDay.</summary>
    GDay,
    /// <summary>xs:gMonth.</summary>
    GMonth,
    // Binary:
    /// <summary>xs:hexBinary.</summary>
    HexBinary,
    /// <summary>xs:base64Binary.</summary>
    Base64Binary,
    // Derived integer types:
    /// <summary>xs:long.</summary>
    Long,
    /// <summary>xs:int.</summary>
    Int,
    /// <summary>xs:short.</summary>
    Short,
    /// <summary>xs:byte.</summary>
    Byte,
    /// <summary>xs:nonNegativeInteger.</summary>
    NonNegativeInteger,
    /// <summary>xs:positiveInteger.</summary>
    PositiveInteger,
    /// <summary>xs:nonPositiveInteger.</summary>
    NonPositiveInteger,
    /// <summary>xs:negativeInteger.</summary>
    NegativeInteger,
    /// <summary>xs:unsignedLong.</summary>
    UnsignedLong,
    /// <summary>xs:unsignedInt.</summary>
    UnsignedInt,
    /// <summary>xs:unsignedShort.</summary>
    UnsignedShort,
    /// <summary>xs:unsignedByte.</summary>
    UnsignedByte,
    // Derived string types (appended; values are XsString instances carrying this tag, see Atomics.StringTypes.cs).
    // NormalizedString..Entity must stay contiguous: Atomics.IsStringFamily relies on the range.
    /// <summary>xs:normalizedString.</summary>
    NormalizedString,
    /// <summary>xs:token.</summary>
    Token,
    /// <summary>xs:language.</summary>
    Language,
    /// <summary>xs:NMTOKEN.</summary>
    NmToken,
    /// <summary>xs:Name.</summary>
    Name,
    /// <summary>xs:NCName.</summary>
    NcName,
    /// <summary>xs:ID.</summary>
    Id,
    /// <summary>xs:IDREF.</summary>
    IdRef,
    /// <summary>xs:ENTITY.</summary>
    Entity,
}

/// <summary>An XDM atomic value; its XSD type is <see cref="Type"/>.</summary>
public interface IAtomicValue : IItem
{
    /// <summary>The type tag of the value.</summary>
    XsType Type { get; }
}

/// <summary>The seven XDM node kinds.</summary>
public enum NodeKind
{
    /// <summary>A document node.</summary>
    Document,
    /// <summary>An element node.</summary>
    Element,
    /// <summary>An attribute node.</summary>
    Attribute,
    /// <summary>A text node.</summary>
    Text,
    /// <summary>A comment node.</summary>
    Comment,
    /// <summary>A processing-instruction node.</summary>
    ProcessingInstruction,
    /// <summary>A namespace node.</summary>
    Namespace,
}

/// <summary>An XDM node: document, element, attribute, text, comment, processing instruction or namespace node.</summary>
public interface INode : IItem
{
    /// <summary>The node kind.</summary>
    NodeKind Kind { get; }
    /// <summary>Node name; default(QName) for document/text/comment nodes. PI: Local = target. Namespace node: Local = prefix.</summary>
    QName Name { get; }
    /// <summary>True when the node has a name (element, attribute, processing instruction; namespace nodes with a non-empty prefix).</summary>
    bool HasName { get; }
    /// <summary>The parent node, or null for a root.</summary>
    INode? Parent { get; }
    /// <summary>Children (document/element only; empty otherwise). Attributes excluded.</summary>
    IEnumerable<INode> Children { get; }
    /// <summary>The attribute nodes of an element (empty for other kinds).</summary>
    IEnumerable<INode> Attributes { get; }
    /// <summary>Total order across all nodes: same tree by document order, different trees stable by tree id.</summary>
    int CompareDocumentOrder(INode other);
    /// <summary>True when both are the same node (node identity, the <c>is</c> operator).</summary>
    bool IsSameNode(INode other);
    /// <summary>Typed value as xs:untypedAtomic (no schema types).</summary>
    IAtomicValue TypedValue { get; }
}

/// <summary>Convenience base so items get sequence behaviour for free.</summary>
public abstract class ItemBase : IItem
{
    /// <summary>The base class cannot be derived from outside the library (the data model is closed, see <see cref="ISequence"/>).</summary>
    private protected ItemBase() { }

    void ISequence.Seal() { }

    /// <summary>The string value of the item (nodes: XDM string-value; atomics: canonical lexical form).</summary>
    public abstract string StringValue { get; }
    int ISequence.Count => 1;
    IItem ISequence.this[int index] => index == 0 ? this : throw new ArgumentOutOfRangeException(nameof(index));
    /// <summary>Enumerates the item itself, since an item is a singleton sequence.</summary>
    public IEnumerator<IItem> GetEnumerator() { yield return this; }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
