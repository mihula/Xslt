using System.Globalization;

namespace Xslt.XPath.Xdm;

public sealed class XsString : ItemBase, IAtomicValue
{
    public static readonly XsString Empty = new("");
    public string Value { get; }
    // Derived string types (xs:normalizedString ... xs:ENTITY) reuse this class with a type tag, like XsInteger:
    // every function that pattern-matches XsString accepts them, and plain xs:string pays one field.
    private readonly XsType _type = XsType.String;
    public XsString(string value) { Value = value ?? throw new ArgumentNullException(nameof(value)); }
    internal XsString(string value, XsType type) { Value = value; _type = type; }
    public static XsString Of(string value) => value.Length == 0 ? Empty : new XsString(value);
    public override string StringValue => Value;
    public XsType Type => _type;
    public override string ToString() => Value;
}

public sealed class XsUntypedAtomic : ItemBase, IAtomicValue
{
    public string Value { get; }
    public XsUntypedAtomic(string value) { Value = value ?? throw new ArgumentNullException(nameof(value)); }
    public static XsUntypedAtomic Of(string value) => new(value);
    public override string StringValue => Value;
    public XsType Type => XsType.UntypedAtomic;
    public override string ToString() => Value;
}

public sealed class XsBoolean : ItemBase, IAtomicValue
{
    public static readonly XsBoolean True = new(true);
    public static readonly XsBoolean False = new(false);
    public bool Value { get; }
    private XsBoolean(bool v) { Value = v; }
    public static XsBoolean Of(bool v) => v ? True : False;
    public override string StringValue => Value ? "true" : "false";
    public XsType Type => XsType.Boolean;
    public override string ToString() => StringValue;
}

public sealed class XsInteger : ItemBase, IAtomicValue
{
    private const int CacheMin = -128, CacheMax = 1023;
    private static readonly XsInteger[] Cache = BuildCache();
    private static XsInteger[] BuildCache()
    {
        var c = new XsInteger[CacheMax - CacheMin + 1];
        for (int i = 0; i < c.Length; i++) c[i] = new XsInteger(i + CacheMin);
        return c;
    }
    // Derived integer types (xs:long ... xs:unsignedByte) reuse this class with a type tag: arithmetic, comparison and
    // function code that pattern-matches XsInteger then accepts them for free, and plain xs:integer pays nothing extra
    // beyond one field. Only xs:unsignedLong values above long.MaxValue need XsBigInteger (see Atomics.Derived.cs).
    private readonly XsType _type = XsType.Integer;
    public long Value { get; }
    public XsInteger(long value) { Value = value; }
    internal XsInteger(long value, XsType type) { Value = value; _type = type; }
    public static XsInteger Of(long v) => v >= CacheMin && v <= CacheMax ? Cache[v - CacheMin] : new XsInteger(v);
    public override string StringValue => Value.ToString(CultureInfo.InvariantCulture);
    public XsType Type => _type;
    public override string ToString() => StringValue;
}

public sealed class XsDecimal : ItemBase, IAtomicValue
{
    public decimal Value { get; }
    public XsDecimal(decimal value) { Value = value; }
    public static XsDecimal Of(decimal v) => new(v);
    public override string StringValue => XsFormat.Decimal(Value);
    public XsType Type => XsType.Decimal;
    public override string ToString() => StringValue;
}

public sealed class XsDouble : ItemBase, IAtomicValue
{
    public double Value { get; }
    public XsDouble(double value) { Value = value; }
    public static XsDouble Of(double v) => new(v);
    public override string StringValue => XsFormat.Double(Value);
    public XsType Type => XsType.Double;
    public override string ToString() => StringValue;
}

public sealed class XsFloat : ItemBase, IAtomicValue
{
    public float Value { get; }
    public XsFloat(float value) { Value = value; }
    public static XsFloat Of(float v) => new(v);
    public override string StringValue => XsFormat.Float(Value);
    public XsType Type => XsType.Float;
    public override string ToString() => StringValue;
}

public sealed class XsAnyUri : ItemBase, IAtomicValue
{
    public string Value { get; }
    public XsAnyUri(string value) { Value = value ?? throw new ArgumentNullException(nameof(value)); }
    public static XsAnyUri Of(string value) => new(value);
    public override string StringValue => Value;
    public XsType Type => XsType.AnyUri;
    public override string ToString() => Value;
}

public sealed class XsQName : ItemBase, IAtomicValue
{
    public QName Value { get; }
    public XsQName(QName value) { Value = value; }
    public static XsQName Of(QName v) => new(v);
    public override string StringValue => Value.ToString();
    public XsType Type => XsType.QName;
    public override string ToString() => StringValue;
}
