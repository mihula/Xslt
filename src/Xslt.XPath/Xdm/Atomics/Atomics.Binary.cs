using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Xdm;

/// <summary>xs:hexBinary / xs:base64Binary value (immutable byte sequence plus the type tag).</summary>
public sealed class XsBinary : ItemBase, IAtomicValue
{
    private readonly byte[] _bytes;
    private readonly XsType _type;

    /// <summary>Creates an xs:hexBinary or xs:base64Binary item (<paramref name="type"/>) from the bytes.</summary>
    public XsBinary(byte[] bytes, XsType type)
    {
        _bytes = bytes ?? throw new ArgumentNullException(nameof(bytes));
        _type = type is XsType.HexBinary or XsType.Base64Binary ? type : throw new ArgumentException("Not a binary type", nameof(type));
    }

    /// <summary>The octets.</summary>
    public ReadOnlySpan<byte> Bytes => _bytes;
    /// <summary>The number of octets.</summary>
    public int Length => _bytes.Length;
    /// <inheritdoc/>
    public XsType Type => _type;

    /// <summary>Canonical lexical form: upper-case hex, or canonical base64.</summary>
    public override string StringValue => _type == XsType.HexBinary ? Convert.ToHexString(_bytes) : Convert.ToBase64String(_bytes);
    /// <inheritdoc/>
    public override string ToString() => StringValue;

    /// <summary>True when the types and the octets are equal.</summary>
    public bool ValueEquals(XsBinary o) => _type == o._type && _bytes.AsSpan().SequenceEqual(o._bytes);
}

