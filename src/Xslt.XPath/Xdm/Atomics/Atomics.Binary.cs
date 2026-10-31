using Xslt.XPath.Ast;

namespace Xslt.XPath.Xdm;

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

internal static partial class Atomics
{
    private static IAtomicValue CastToBinary(IAtomicValue v, XsType target)
    {
        switch (v)
        {
            case XsBinary b: return new XsBinary(b.Bytes.ToArray(), target);
            case XsString or XsUntypedAtomic:
                var s = v.StringValue;
                return new XsBinary(target == XsType.HexBinary ? ParseHex(s) : ParseBase64(s), target);
            default: throw BadCast(v, target);
        }
    }

    private static byte[] ParseHex(string raw)
    {
        var s = Trim(raw);
        if ((s.Length & 1) != 0) throw BadLexical(raw, XsType.HexBinary);
        var r = new byte[s.Length / 2];
        for (int i = 0; i < r.Length; i++)
        {
            int hi = HexVal(s[2 * i]), lo = HexVal(s[2 * i + 1]);
            if (hi < 0 || lo < 0) throw BadLexical(raw, XsType.HexBinary);
            r[i] = (byte)(hi << 4 | lo);
        }
        return r;
    }

    private static int HexVal(char c) => c >= '0' && c <= '9' ? c - '0' : c >= 'A' && c <= 'F' ? c - 'A' + 10 : c >= 'a' && c <= 'f' ? c - 'a' + 10 : -1;

    /// <summary>XML Schema base64Binary lexical space: whitespace allowed between characters, padding rules enforced.</summary>
    private static byte[] ParseBase64(string raw)
    {
        var sb = new System.Text.StringBuilder(raw.Length);
        foreach (char c in raw)
        {
            if (IsWs(c)) continue;
            sb.Append(c);
        }
        var s = sb.ToString();
        if (s.Length % 4 != 0) throw BadLexical(raw, XsType.Base64Binary);
        int pad = s.EndsWith("==", StringComparison.Ordinal) ? 2 : s.EndsWith('=') ? 1 : 0;
        for (int i = 0; i < s.Length - pad; i++)
        {
            char c = s[i];
            if (!(c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '+' || c == '/'))
                throw BadLexical(raw, XsType.Base64Binary);
        }
        // Non-canonical trailing bits are forbidden by the schema lexical space.
        if (pad == 2 && "AQgw".IndexOf(s[^3]) < 0) throw BadLexical(raw, XsType.Base64Binary);
        if (pad == 1 && "AEIMQUYcgkosw048".IndexOf(s[^2]) < 0) throw BadLexical(raw, XsType.Base64Binary);
        try { return Convert.FromBase64String(s); }
        catch (FormatException) { throw BadLexical(raw, XsType.Base64Binary); }
    }

    /// <summary>
    /// eq / ne on binary values (F&amp;O op:hexBinary-equal / op:base64Binary-equal). The ordering operators (op:hexBinary-less-than,
    /// op:hexBinary-greater-than and the base64Binary ones, XPath 3.1) compare the octets lexicographically and are only defined
    /// when <paramref name="ordering"/> is set (the caller passes it for language version 3.1); otherwise they are XPTY0004.
    /// </summary>
    private static bool BinaryCompare(BinaryOp op, IAtomicValue a, IAtomicValue b, bool ordering = false)
    {
        if (a is not XsBinary x || b is not XsBinary y || x.Type != y.Type)
            throw new XPathDynamicException("XPTY0004", $"Cannot compare {a.Type} with {b.Type}");
        if (op == BinaryOp.ValEq || op == BinaryOp.ValNe) return x.ValueEquals(y) == (op == BinaryOp.ValEq);
        if (!ordering) throw new XPathDynamicException("XPTY0004", $"{a.Type} supports only eq and ne");
        int c = x.Bytes.SequenceCompareTo(y.Bytes);
        return op switch
        {
            BinaryOp.ValLt => c < 0,
            BinaryOp.ValLe => c <= 0,
            BinaryOp.ValGt => c > 0,
            _ => c >= 0,
        };
    }
}
