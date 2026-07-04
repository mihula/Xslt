using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath.Xdm.Streaming;
using Xunit;

namespace Xslt.XPath.Tests.Streaming;

/// <summary>T3 fixes in the cursor: windows of empty elements finish, and StripWhitespace applies inside consumed text and windows.</summary>
public class StreamingStripWindowTests
{
    private static StreamingCursor Open(string xml, bool strip) =>
        StreamingCursor.FromString(xml, new StreamingOptions { SubtreeBuffering = true, TrackAncestors = true, StripWhitespace = strip });

    [Fact]
    public void WindowOfEmptyElement_ThenCursorContinues()
    {
        using var c = Open("<r><e a='1'/><e a='2'/><f/></r>", false);
        var seen = new List<string>();
        var sel = StreamSelect.FromPath(c, (Xslt.XPath.Ast.Path)Xslt.XPath.Parsing.XPathParser.Parse("r/e"));
        while (sel.MoveNext())
        {
            var w = c.MaterializeWindow();
            seen.Add(w.Element.Attributes.Single().StringValue);
            if (seen.Count > 5) break;
        }
        Assert.Equal(["1", "2"], seen);
    }

    [Fact]
    public void ConsumedStringValue_DropsWhitespaceOnlyTextNodes_WhenStripping()
    {
        const string xml = "<r><e> <a>x</a> <b> y </b>\n</e></r>";
        foreach (var (strip, expected) in new[] { (true, "x y "), (false, " x  y \n") })
        {
            using var c = Open(xml, strip);
            while (c.MoveNext())
                if (c.CurrentKind == NodeKind.Element && c.MatchesName("", "e")) { Assert.Equal(expected, c.ConsumeStringValue()); break; }
        }
    }

    [Fact]
    public void Window_DropsWhitespaceOnlyTextNodes_WhenStripping()
    {
        using var c = Open("<r>\n <e>\n <a>x</a>\n </e>\n</r>", true);
        while (c.MoveNext())
            if (c.CurrentKind == NodeKind.Element && c.MatchesName("", "e"))
            {
                var w = c.MaterializeWindow();
                Assert.Single(w.Element.Children);
                Assert.Equal("x", w.Element.StringValue);
                return;
            }
        Assert.Fail("no e");
    }
}
