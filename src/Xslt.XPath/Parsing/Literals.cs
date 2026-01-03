using System.Globalization;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Parsing;

/// <summary>
/// The single seam through which the parser creates literal atomic values.
/// The classes below are minimal stand-ins; once the real atomics (XsString, XsInteger, ...) exist,
/// swap the bodies of these four Create methods (a one-file change) and delete the stand-in classes.
/// </summary>
internal static class Literals
{
    public static IAtomicValue String(string value) => new LiteralString(value);
    public static IAtomicValue Integer(long value) => new LiteralInteger(value);
    public static IAtomicValue Decimal(decimal value) => new LiteralDecimal(value);
    public static IAtomicValue Double(double value) => new LiteralDouble(value);
}

internal sealed class LiteralString(string value) : ItemBase, IAtomicValue
{
    public string Value { get; } = value;
    public XsType Type => XsType.String;
    public override string StringValue => Value;
    public override string ToString() => $"\"{Value}\"";
}

internal sealed class LiteralInteger(long value) : ItemBase, IAtomicValue
{
    public long Value { get; } = value;
    public XsType Type => XsType.Integer;
    public override string StringValue => Value.ToString(CultureInfo.InvariantCulture);
    public override string ToString() => StringValue;
}

internal sealed class LiteralDecimal(decimal value) : ItemBase, IAtomicValue
{
    public decimal Value { get; } = value;
    public XsType Type => XsType.Decimal;
    public override string StringValue => Value.ToString(CultureInfo.InvariantCulture);
    public override string ToString() => StringValue;
}

internal sealed class LiteralDouble(double value) : ItemBase, IAtomicValue
{
    public double Value { get; } = value;
    public XsType Type => XsType.Double;
    // Placeholder lexical form; the real xs:double canonicalisation arrives with the real atomics.
    public override string StringValue => Value.ToString("R", CultureInfo.InvariantCulture);
    public override string ToString() => StringValue + "e0";
}
