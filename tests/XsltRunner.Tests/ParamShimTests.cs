using System.Xml.Linq;
using Xslt;
using Xslt.XPath.Xdm;
using XsltRunner;

namespace XsltRunner.Tests;

public class ParamShimTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("xr-shim").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    [Theory]
    [InlineData("unicode-90", "unicode90-Nd-005", "Nd")]
    [InlineData("unicode-90", "unicode90-LC-001", "LC")]
    [InlineData("unicode-90", "unicode90-C-024", "C")]
    [InlineData("unicode-90", "unicode90-Zs-038", "Zs")]
    [InlineData("unicode-90", "unicode90-001", null)]
    [InlineData("unicode-90", "unicode90-107", null)]
    [InlineData("other-set", "unicode90-Nd-005", null)]
    public void CategoryComesFromTheTestNameOfTheUnicode90SetOnly(string set, string test, string? expected) =>
        Assert.Equal(expected, ParamShims.Unicode90Category(set, test));

    [Fact]
    public void CatalogParameterWins()
    {
        var own = new EnvParam { Name = ParamShims.CharClass, Select = "'Lu'" };
        Assert.Empty(ParamShims.Extra("unicode-90", "unicode90-Nd-005", [own]));
        Assert.Single(ParamShims.Extra("unicode-90", "unicode90-Nd-005", []));
        Assert.Empty(ParamShims.Extra("unicode-90", "unicode90-001", []));
    }

    private sealed class FakeEngine(Func<TransformRequest, OutputDocument> run) : IXsltEngine
    {
        public string Name => "fake";
        public OutputDocument Run(TransformRequest r) => run(r);
    }

    [Fact]
    public void ExecutorPassesTheDerivedParameterAndKeepsTheAssertion()
    {
        File.WriteAllText(Path.Combine(_dir, "s.xsl"), "<xsl:stylesheet version='2.0' xmlns:xsl='http://www.w3.org/1999/XSL/Transform'/>");
        var xml = """
            <test-set xmlns="http://www.w3.org/2012/10/xslt-test-catalog" name="unicode-90">
              <dependencies><spec value="XSLT20+"/></dependencies>
              <test-case name="unicode90-Nd-005"><description/><test><stylesheet file="s.xsl"/></test>
                <result><assert>/res = 'true'</assert></result></test-case>
            </test-set>
            """;
        var set = Catalog.ParseSet(XDocument.Parse(xml), Path.Combine(_dir, "_s.xml"));
        TransformRequest? seen = null;
        var engine = new FakeEngine(r => { seen = r; return new(XmlCompare.ParseFragment("<res>false</res>"), () => "<res>false</res>"); });
        var result = new TestExecutor(engine, SupportTable.ForXsltTransform(), 5000).Run(set, set.Cases[0]);
        Assert.Equal(Status.Fail, result.Status); // assertion is not weakened
        Assert.Equal("Nd", string.Concat(seen!.Parameters[ParamShims.CharClass].Select(i => ((IItem)i).StringValue)));
    }
}
