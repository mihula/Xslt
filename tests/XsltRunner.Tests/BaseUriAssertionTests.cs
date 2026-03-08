using System.Xml.Linq;
using XsltRunner;

namespace XsltRunner.Tests;

/// <summary>Assertions evaluate fn:base-uri with the xml:base rules (result-document-0102).</summary>
public class BaseUriAssertionTests
{
    private static Verdict V(string xpath, string xml)
    {
        var a = Assertion.Parse(XElement.Parse("<assert xmlns=\"" + Catalog.Ns + "\">" + System.Security.SecurityElement.Escape(xpath) + "</assert>"), Path.GetTempPath());
        var doc = SourceLoader.LoadText(xml, "file:///t/out/second.xml");
        return new AssertionEvaluator().Evaluate(a, new ActualResult { Output = new OutputDocument(doc.Root, () => xml) }).Verdict;
    }

    private const string Doc = "<two><k>Kilo</k><l xml:base=\"in/third.xml\">Lima</l></two>";

    [Fact]
    public void DocumentAndElementsTakeTheDocumentBase() =>
        Assert.Equal(Verdict.Pass, V("ends-with(base-uri(/), '/out/second.xml') and ends-with(base-uri(/*/k), '/out/second.xml')", Doc));

    [Fact]
    public void XmlBaseIsResolvedAgainstTheParentBase() =>
        Assert.Equal(Verdict.Pass, V("ends-with(base-uri(/*/l), '/out/in/third.xml') and ends-with(base-uri(/*/l/text()), '/out/in/third.xml')", Doc));

    [Fact]
    public void AbsoluteXmlBaseReplacesIt() =>
        Assert.Equal(Verdict.Pass, V("base-uri(/*/l) = 'http://x/y.xml'", "<two><l xml:base=\"http://x/y.xml\"/></two>"));
}
