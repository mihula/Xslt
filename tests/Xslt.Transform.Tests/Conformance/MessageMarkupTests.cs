using Xslt.Transform.Serialization;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Tests.Conformance;

/// <summary>The content of xsl:message is a document node that hosts can receive with its markup (<see cref="XsltTransformation.MessageNodeHandler"/>).</summary>
public class MessageMarkupTests
{
    private static List<string> Messages(string body)
    {
        var list = new List<string>();
        T.Run(T.Body(body), setup: t => t.MessageNodeHandler = n => list.Add(NodeSerialization.ToXmlFragment(n)));
        return list;
    }

    [Fact]
    public void ElementContentKeepsItsMarkup() =>
        Assert.Equal(["<a b=\"1\">x &amp; y</a>"], Messages("<xsl:message><a b=\"1\">x &amp; y</a></xsl:message>"));

    [Fact]
    public void SelectedNodesAndContentAreOneDocument() =>
        Assert.Equal(["<doc/>text"], Messages("<xsl:message select=\"/doc\">text</xsl:message>"));

    [Fact]
    public void TextOnlyMessageIsEscapedText() =>
        Assert.Equal(["1 &lt; 2"], Messages("<xsl:message select=\"'1 &lt; 2'\"/>"));
}
