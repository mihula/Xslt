namespace Xslt.Transform.Streaming.Analysis;

/// <summary>
/// XSLT 3.0 section 19.1: a U-type, a set of the 28 fundamental item types (the 7 node kinds, the 19 primitive atomic types, function(*) and
/// xs:untypedAtomic), as a flag set. The empty set U{} is <see cref="None"/> (its only instance is the empty sequence).
/// </summary>
[Flags]
internal enum UType
{
    None = 0,
    Document = 1 << 0,
    Element = 1 << 1,
    Attribute = 1 << 2,
    Text = 1 << 3,
    Comment = 1 << 4,
    ProcessingInstruction = 1 << 5,
    Namespace = 1 << 6,
    Boolean = 1 << 7,
    Double = 1 << 8,
    Decimal = 1 << 9,
    Float = 1 << 10,
    String = 1 << 11,
    DateTime = 1 << 12,
    Date = 1 << 13,
    Time = 1 << 14,
    GYear = 1 << 15,
    GYearMonth = 1 << 16,
    GMonth = 1 << 17,
    GMonthDay = 1 << 18,
    GDay = 1 << 19,
    AnyUri = 1 << 20,
    QName = 1 << 21,
    Notation = 1 << 22,
    Base64Binary = 1 << 23,
    HexBinary = 1 << 24,
    Duration = 1 << 25,
    Function = 1 << 26,
    UntypedAtomic = 1 << 27,

    /// <summary>U{N}: the seven node kinds.</summary>
    Node = Document | Element | Attribute | Text | Comment | ProcessingInstruction | Namespace,
    /// <summary>U{A}: all atomic values (the 19 primitive types plus xs:untypedAtomic).</summary>
    Atomic = Boolean | Double | Decimal | Float | String | DateTime | Date | Time | GYear | GYearMonth | GMonth | GMonthDay | GDay | AnyUri | QName | Notation | Base64Binary | HexBinary | Duration | UntypedAtomic,
    /// <summary>U{xs:decimal, xs:double, xs:float}: the types of a positional predicate.</summary>
    Numeric = Decimal | Double | Float,
    /// <summary>U{document-node(), element()}: the nodes that can have children (an absorption of anything else is only an inspection).</summary>
    CanHaveChildren = Document | Element,
    /// <summary>U{*}: every fundamental item type (the default static type).</summary>
    Any = Node | Atomic | Function,
}

internal static class UTypeOps
{
    public static bool Intersects(this UType a, UType b) => (a & b) != UType.None;

    /// <summary>True if no item of the type can have children: absorption of such nodes is inspection (19.8.1).</summary>
    public static bool CannotHaveChildren(this UType t) => !t.Intersects(UType.CanHaveChildren);

    /// <summary>True if the type is a (possibly empty) subtype of the numeric types, the "non-positional" test for predicates is its negation (19.8.10).</summary>
    public static bool IsNumericOnly(this UType t) => t != UType.None && (t & ~UType.Numeric) == UType.None;
}
