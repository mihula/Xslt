using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests.Functions31;

/// <summary>op:hexBinary-less-than and friends (XPath 3.1): octet-wise ordering, off unless the caller asks for it.</summary>
public class BinaryOrderingTests
{
    private static XsBinary Hex(params byte[] b) => new(b, XsType.HexBinary);
    private static XsBinary B64(params byte[] b) => new(b, XsType.Base64Binary);

    [Theory]
    [InlineData(BinaryOp.ValLt, new byte[] { 1 }, new byte[] { 2 }, true)]
    [InlineData(BinaryOp.ValLt, new byte[] { 2 }, new byte[] { 1 }, false)]
    [InlineData(BinaryOp.ValLt, new byte[] { 1 }, new byte[] { 1, 0 }, true)]
    [InlineData(BinaryOp.ValGt, new byte[] { 1, 0 }, new byte[] { 1 }, true)]
    [InlineData(BinaryOp.ValGt, new byte[] { 0xFF }, new byte[] { 0x01 }, true)]
    [InlineData(BinaryOp.ValLt, new byte[] { }, new byte[] { 0 }, true)]
    [InlineData(BinaryOp.ValLe, new byte[] { 3 }, new byte[] { 3 }, true)]
    [InlineData(BinaryOp.ValGe, new byte[] { 3 }, new byte[] { 4 }, false)]
    public void Ordering(object opArg, byte[] a, byte[] b, bool expected)
    {
        var op = (BinaryOp)opArg;
        Assert.Equal(expected, Atomics.ValueCompare(op, Hex(a), Hex(b), null, binaryOrdering: true));
        Assert.Equal(expected, Atomics.ValueCompare(op, B64(a), B64(b), null, binaryOrdering: true));
    }

    [Fact]
    public void OrderingIsXPTY0004ByDefault()
    {
        var e = Assert.Throws<XPathDynamicException>(() => Atomics.ValueCompare(BinaryOp.ValLt, Hex(1), Hex(2)));
        Assert.Equal("XPTY0004", e.ErrorCode);
    }

    [Fact]
    public void MixedBinaryTypesStillFail()
    {
        var e = Assert.Throws<XPathDynamicException>(() => Atomics.ValueCompare(BinaryOp.ValLt, Hex(1), B64(2), null, true));
        Assert.Equal("XPTY0004", e.ErrorCode);
    }

    [Fact]
    public void EqualityUnchanged() => Assert.True(Atomics.ValueCompare(BinaryOp.ValEq, Hex(1), Hex(1)));
}
