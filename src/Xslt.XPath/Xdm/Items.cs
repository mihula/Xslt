using System.Collections;

namespace Xslt.XPath.Xdm;

/// <summary>XDM sequence. Always flat; never contains a nested sequence. Items are themselves singleton sequences.</summary>
public interface ISequence : IEnumerable<IItem>
{
    int Count { get; }
    IItem this[int index] { get; }          // 0-based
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

public enum XsType
{
    UntypedAtomic, String, Boolean, Integer, Decimal, Float, Double, AnyUri, QName,
    Date,
    // Pre-allocated for the QT3 conformance drive (implementations land in separate worktrees; do not reorder).
    // Date/time family:
    DateTime, Time, Duration, YearMonthDuration, DayTimeDuration,
    GYearMonth, GYear, GMonthDay, GDay, GMonth,
    // Binary:
    HexBinary, Base64Binary,
    // Derived integer types:
    Long, Int, Short, Byte,
    NonNegativeInteger, PositiveInteger, NonPositiveInteger, NegativeInteger,
    UnsignedLong, UnsignedInt, UnsignedShort, UnsignedByte,
    // Derived string types (appended; values are XsString instances carrying this tag, see Atomics.StringTypes.cs).
    // NormalizedString..Entity must stay contiguous: Atomics.IsStringFamily relies on the range.
    NormalizedString, Token, Language, NmToken, Name, NcName, Id, IdRef, Entity,
}

public interface IAtomicValue : IItem
{
    XsType Type { get; }
}

public enum NodeKind { Document, Element, Attribute, Text, Comment, ProcessingInstruction, Namespace }

public interface INode : IItem
{
    NodeKind Kind { get; }
    /// <summary>Node name; default(QName) for document/text/comment nodes. PI: Local = target. Namespace node: Local = prefix.</summary>
    QName Name { get; }
    bool HasName { get; }
    INode? Parent { get; }
    /// <summary>Children (document/element only; empty otherwise). Attributes excluded.</summary>
    IEnumerable<INode> Children { get; }
    IEnumerable<INode> Attributes { get; }
    /// <summary>Total order across all nodes: same tree by document order, different trees stable by tree id.</summary>
    int CompareDocumentOrder(INode other);
    bool IsSameNode(INode other);
    /// <summary>Typed value as xs:untypedAtomic (Phase 1: no schema types).</summary>
    IAtomicValue TypedValue { get; }
}

/// <summary>Convenience base so items get sequence behaviour for free.</summary>
public abstract class ItemBase : IItem
{
    /// <summary>The base class cannot be derived from outside the library (the data model is closed, see <see cref="ISequence"/>).</summary>
    private protected ItemBase() { }

    void ISequence.Seal() { }

    public abstract string StringValue { get; }
    int ISequence.Count => 1;
    IItem ISequence.this[int index] => index == 0 ? this : throw new ArgumentOutOfRangeException(nameof(index));
    public IEnumerator<IItem> GetEnumerator() { yield return this; }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
