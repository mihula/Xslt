using Xslt.XPath.Xdm;

namespace Xslt.XPath.Parsing;

/// <summary>The single seam through which the parser creates literal atomic values.</summary>
internal static class Literals
{
    public static IAtomicValue String(string value) => new XsString(value);
    public static IAtomicValue Integer(long value) => XsInteger.Of(value);
    public static IAtomicValue BigInteger(System.Numerics.BigInteger value) => Atomics.MakeInteger(value, XsType.Integer);
    public static IAtomicValue Decimal(decimal value) => new XsDecimal(value);
    public static IAtomicValue Double(double value) => new XsDouble(value);
}
