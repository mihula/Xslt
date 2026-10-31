using Xslt.Transform.Tests.Security.Hostile;

namespace Xslt.Transform.Tests;

/// <summary>Performance track item 4: FixupSink.FlushPending lost its closures; namespace fixup output must be unchanged.</summary>
public sealed class NamespaceFixupRefactorTests
{
    private static string Run(string body, string xml = "<doc/>") =>
        H.Out(H.Sheet(body, attrs: "xmlns:p='urn:p' exclude-result-prefixes='p'"), null, xml).Replace(" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"", "").Replace(" xmlns:f=\"urn:f\"", "");

    [Fact]
    public void InheritedDeclarationsAreNotRepeated_ChangedOnesAre()
    {
        string r = Run("<a xmlns:x='urn:x'><b xmlns:x='urn:x'><c xmlns:x='urn:other'/></b></a>");
        Assert.Equal("<a xmlns:x=\"urn:x\"><b><c xmlns:x=\"urn:other\"/></b></a>", r.Replace(" />", "/>"));
    }

    [Fact]
    public void ElementPrefixClashWithOwnDeclaration_GetsAnotherPrefix()
    {
        // The literal element is in urn:p written with prefix p, and xsl:namespace binds p to another URI on the same element.
        string r = Run("<xsl:element name='p:e' namespace='urn:p'><xsl:namespace name='p'>urn:else</xsl:namespace></xsl:element>");
        Assert.DoesNotContain("<p:e xmlns:p=\"urn:else\"", r);
        Assert.Contains("urn:p", r);
        Assert.Contains("urn:else", r);
    }

    [Fact]
    public void RepeatedChildrenWithTheSameNamespace_DeclareItOnce()
    {
        string r = Run("<root><xsl:for-each select='1 to 3'><p:i xmlns:p='urn:p'/></xsl:for-each></root>");
        Assert.Equal(3, System.Text.RegularExpressions.Regex.Matches(r, "xmlns:p=\"urn:p\"").Count);   // once per sibling: the parent never declared it
        string nested = Run("<p:root xmlns:p='urn:p'><xsl:for-each select='1 to 3'><p:i xmlns:p='urn:p'/></xsl:for-each></p:root>");
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(nested, "xmlns:p=\"urn:p\""));
    }
}
