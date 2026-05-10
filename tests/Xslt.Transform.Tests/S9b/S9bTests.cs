using Xunit;

namespace Xslt.Transform.Tests.S9b;

/// <summary>S9b: gaps outside streaming (see the work package notes in the commit messages).</summary>
public class S9bTests
{
    private const string Xsl = "xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\"";

    [Fact]
    public void ElementAvailable_UsesTheDefaultNamespaceForUnprefixedNames_InXslt30()
    {
        var xsl = $"<xsl:stylesheet version=\"3.0\" {Xsl}><xsl:template match=\"/\">" +
                  "<xsl:param name=\"p\" select=\"'value-of'\"/>" +
                  "<variable name=\"v\" xmlns=\"http://www.w3.org/1999/XSL/Transform\" select=\"element-available($p)\"/>" +
                  "<xsl:value-of select=\"$v, element-available($p)\"/></xsl:template></xsl:stylesheet>";
        Assert.Equal("true false", T.Out(xsl));
    }

    [Fact]
    public void SubtypeOfElementWithoutTypeIsNotElementWithAnyType()
    {
        var xsl = $"<xsl:stylesheet version=\"3.0\" {Xsl} xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:f=\"urn:f\"><xsl:function name=\"f:e\" as=\"element(e)?\"><e/></xsl:function>" +
                  "<xsl:template match=\"/\"><xsl:value-of select=\"f:e#0 instance of function() as element(e, xs:anyType)?, " +
                  "f:e#0 instance of function() as element(e)?, f:e#0 instance of function() as element(*, xs:anyType)*, f:e#0 instance of function() as element(e, xs:anyType?)?\"/></xsl:template></xsl:stylesheet>";
        Assert.Equal("false true false true", T.Out(xsl));
    }

    [Fact]
    public void ResultDocumentInInitialTemplateWithAsIsAllowed()
    {
        var xsl = $"<xsl:stylesheet version=\"3.0\" {Xsl}><xsl:template name=\"xsl:initial-template\" as=\"element(a)\">" +
                  "<xsl:result-document href=\"urn:x/out.xml\"><o/></xsl:result-document><a>1</a></xsl:template></xsl:stylesheet>";
        var t = T.Compile(xsl).CreateTransformation();
        var seen = new List<string>();
        t.ResultDocumentHandler = (uri, _) => seen.Add(uri.ToString());
        t.InitialTemplate = new Xslt.XPath.Xdm.QName("http://www.w3.org/1999/XSL/Transform", "initial-template", "xsl");
        var r = t.Transform();
        Assert.Equal("<a>1</a>", r.Serialize(r.Serialization with { OmitXmlDeclaration = true }));
        Assert.Single(seen);
    }

    [Fact]
    public void ResultDocumentInVariableIsStillAnError()
    {
        var body = "<xsl:variable name=\"v\"><xsl:result-document href=\"urn:x/o.xml\"><o/></xsl:result-document></xsl:variable>";
        Assert.Equal("XTDE1480", T.Code(T.Sheet($"<xsl:template match=\"/\">{body}</xsl:template>").Replace("version=\"2.0\"", "version=\"3.0\"")));
    }

    [Fact]
    public void XmlToJson_AttributeInFunctionsNamespaceIsInvalid()
    {
        var xsl = $"<xsl:stylesheet version=\"3.0\" {Xsl} xmlns:j=\"http://www.w3.org/2005/xpath-functions\"><xsl:template match=\"/\">" +
                  "<xsl:variable name=\"in\"><j:boolean j:what=\"1\">true</j:boolean></xsl:variable><xsl:value-of select=\"xml-to-json($in)\"/></xsl:template></xsl:stylesheet>";
        Assert.Equal("FOJS0006", T.Code(xsl));
    }

    [Fact]
    public void FunctionLookup_InAnOverriddenPackage_FindsTheOriginal()
    {
        var lib = "<xsl:package xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\" name=\"urn:lib\" package-version=\"1.0\" version=\"3.0\" xmlns:f=\"urn:f\">" +
                  "<xsl:function name=\"f:add\" visibility=\"public\"><xsl:param name=\"x\"/><xsl:sequence select=\"$x + 1\"/></xsl:function>" +
                  "<xsl:template name=\"look\" visibility=\"public\"><xsl:value-of select=\"function-lookup(QName('urn:f', 'add'), 1)(10), exists(function-lookup(QName('http://www.w3.org/1999/XSL/Transform', 'original'), 1))\"/></xsl:template></xsl:package>";
        var main = "<xsl:package xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\" version=\"3.0\" xmlns:f=\"urn:f\"><xsl:use-package name=\"urn:lib\"><xsl:override>" +
                   "<xsl:function name=\"f:add\" visibility=\"public\"><xsl:param name=\"x\"/><xsl:sequence select=\"$x + 100\"/></xsl:function></xsl:override></xsl:use-package>" +
                   "<xsl:template name=\"main\" visibility=\"public\"><xsl:value-of select=\"f:add(10), function-lookup(QName('urn:f', 'add'), 1)(10), ' '\"/><xsl:call-template name=\"look\"/></xsl:template></xsl:package>";
        var options = T.Resolver(new Dictionary<string, string>());
        options.PackageResolver = name => name == "urn:lib"
            ? [new XsltPackageSource("urn:lib", "1.0", new Uri("file:///test/lib.xsl"), () => new MemoryStream(System.Text.Encoding.UTF8.GetBytes(lib)))]
            : [];
        var t = T.Compile(main, options).CreateTransformation();
        t.InitialTemplate = new Xslt.XPath.Xdm.QName("", "main");
        var r = t.Transform();
        Assert.Equal("110 110  11 false", r.Serialize(r.Serialization with { OmitXmlDeclaration = true }));
    }
}
