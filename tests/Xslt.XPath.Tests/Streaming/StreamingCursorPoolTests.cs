using System.Buffers;
using Xslt.XPath.Xdm.Streaming;

namespace Xslt.XPath.Tests.Streaming;

/// <summary>RT-05-R7: the pooled char buffers of a <see cref="StreamingCursor"/> hold document text; they go back to the shared pool cleared.</summary>
public class StreamingCursorPoolTests
{
    private static bool PoolHolds(string marker, params int[] sizes)
    {
        foreach (var size in sizes)
        {
            var rented = ArrayPool<char>.Shared.Rent(size);
            try { if (new string(rented).Contains(marker, StringComparison.Ordinal)) return true; }
            finally { ArrayPool<char>.Shared.Return(rented, clearArray: true); }
        }
        return false;
    }

    [Fact]
    public void TextBuffer_IsClearedOnDispose_AndWhenItGrows()
    {
        const string marker = "SECRET-STREAM-5e21aa";
        // a text node longer than the initial 1024 chars: the buffer grows (2048, 4096, ...), the old ones are returned in Ensure
        string xml = "<r>" + marker + new string('x', 5000) + marker + "</r>";
        using (var c = StreamingCursor.FromString(xml))
        {
            while (c.MoveNext()) { }
        }
        Assert.False(PoolHolds(marker, 1024, 2048, 4096, 8192, 16384));
    }

    [Fact]
    public void ScratchBuffer_IsClearedOnDispose()
    {
        const string marker = "SECRET-ATTR-93bc07";
        string xml = "<r a='" + marker + "'/>";
        using (var c = StreamingCursor.FromString(xml))
        {
            while (c.MoveNext() && c.CurrentLocalName != "r") { }
            Assert.True(c.AttributeEquals("a", "", marker));
        }
        Assert.False(PoolHolds(marker, 256));
    }
}
