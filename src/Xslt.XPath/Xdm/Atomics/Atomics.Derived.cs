using Xslt.XPath.Ast;
using System.Globalization;
using System.Numerics;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Xdm;

/// <summary>
/// An integer outside the 64-bit range (reachable through xs:unsignedLong above long.MaxValue). Kept separate from
/// <see cref="XsInteger"/> so the common path stays a plain long. Arithmetic treats it as a decimal (gap: result type).
/// </summary>
public sealed class XsBigInteger : ItemBase, IAtomicValue
{
    /// <summary>The value.</summary>
    public BigInteger Value { get; }
    private readonly XsType _type;
    internal XsBigInteger(BigInteger value, XsType type) { Value = value; _type = type; }
    /// <summary>The canonical lexical form.</summary>
    public override string StringValue => Value.ToString(CultureInfo.InvariantCulture);
    /// <inheritdoc/>
    public XsType Type => _type;
    /// <inheritdoc/>
    public override string ToString() => StringValue;
}
