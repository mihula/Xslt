using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Tests.XQuery;

/// <summary>Direct element, comment and processing instruction constructors.</summary>
public class XQueryDirectConstructorTests
{
    private static ISequence Eval(string q)
    {
        var sc = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XQuery31).Build();
        return XPathExpression.Compile(q, sc).Evaluate(new DynamicContext());
    }

    private static string Xml(string q) => string.Join("", Eval(q).Select(i => i is INode n ? Serialize(n) : i.StringValue));

    private static string Serialize(INode n) => Xslt.XPath.Serialization31.Serializer31.Serialize(n, new Xslt.XPath.Serialization31.SerializationParameters());

    private static string ErrorOf(string q)
    {
        try { Eval(q); }
        catch (XPathErrorException e) { return e.ErrorCode; }
        return "none";
    }

    [Theory]
    [InlineData("<a/>", "<a/>")]
    [InlineData("<a b=\"v\">t</a>", "<a b=\"v\">t</a>")]
    [InlineData("<a b=\"v{1+1}w\">x{2}y</a>", "<a b=\"v2w\">x2y</a>")]
    [InlineData("<a>{(1,2,3)}</a>", "<a>1 2 3</a>")]
    [InlineData("<a>{1}{2}</a>", "<a>12</a>")]
    [InlineData("<a>{{x}}</a>", "<a>{x}</a>")]
    [InlineData("<a b=\"{{}}\"/>", "<a b=\"{}\"/>")]
    [InlineData("<a>&lt;&amp;&#65;&#x42;</a>", "<a>&lt;&amp;AB</a>")]
    [InlineData("<a><![CDATA[<x>&]]></a>", "<a>&lt;x&gt;&amp;</a>")]
    [InlineData("<a><b/><!--c--><?t d?></a>", "<a><b/><!--c--><?t d?></a>")]
    [InlineData("<a b=\"{(1,2)}\"/>", "<a b=\"1 2\"/>")]
    [InlineData("<a b='it''s'/>", "<a b=\"it's\"/>")]
    [InlineData("<a b=\"x\ty\"/>", "<a b=\"x y\"/>")]
    [InlineData("<a>]]></a>", "<a>]]&gt;</a>")]
    [InlineData("<!--hi-->", "<!--hi-->")]
    [InlineData("<?pi data?>", "<?pi data?>")]
    [InlineData("<a xmlns=\"u\"><b/></a>", "<a xmlns=\"u\"><b/></a>")]
    [InlineData("<p:a xmlns:p=\"u\" p:x=\"1\"/>", "<p:a xmlns:p=\"u\" p:x=\"1\"/>")]
    [InlineData("<a xmlns:p=\"u\" b=\"{namespace-uri(<p:c/>)}\"/>", "<a xmlns:p=\"u\" b=\"u\"/>")]
    [InlineData("<a>{<b/>, <c/>}</a>", "<a><b/><c/></a>")]
    [InlineData("count(<a>{attribute x {1}}</a>/@x)", "1")]
    public void Constructs(string q, string expected)
    {
        Assert.Equal(expected, Xml(q));
    }

    [Theory]
    [InlineData("<a>  <b/>  </a>", "<a><b/></a>")]
    [InlineData("<a> x </a>", "<a> x </a>")]
    [InlineData("<a>  {1}  </a>", "<a>1</a>")]
    [InlineData("<a>&#x20;</a>", "<a> </a>")]
    [InlineData("<a><![CDATA[ ]]></a>", "<a> </a>")]
    [InlineData("<a> <![CDATA[x]]> </a>", "<a> x </a>")]
    public void BoundarySpace(string q, string expected)
    {
        Assert.Equal(expected, Xml(q));
    }

    [Theory]
    [InlineData("<a></b>", "XQST0118")]
    [InlineData("<a>", "XPST0003")]
    [InlineData("<a b='1' b='2'/>", "XQST0040")]
    [InlineData("<a x:b='1' xmlns:x='u' xmlns:y='u' y:b='1'/>", "XQST0040")]
    [InlineData("<a xmlns:p='u' xmlns:p='v'/>", "XQST0071")]
    [InlineData("<a xmlns='{1}'/>", "XQST0022")]
    [InlineData("<a xmlns:xml='u'/>", "XQST0070")]
    [InlineData("<a xmlns:xmlns='u'/>", "XQST0070")]
    [InlineData("<a xmlns:p='http://www.w3.org/XML/1998/namespace'/>", "XQST0070")]
    [InlineData("<a>&#0;</a>", "XQST0090")]
    [InlineData("<a>&bogus;</a>", "XPST0003")]
    [InlineData("<a>&amp</a>", "XPST0003")]
    [InlineData("<a>}</a>", "XPST0003")]
    [InlineData("<a b='<'/>", "XPST0003")]
    [InlineData("<a b='}'/>", "XPST0003")]
    [InlineData("<a b='1'c='2'/>", "XPST0003")]
    [InlineData("<p:a/>", "XPST0081")]
    [InlineData("<a q:b='1'/>", "XPST0081")]
    [InlineData("<!-- a -- b -->", "XPST0003")]
    [InlineData("<?xml x?>", "XPST0003")]
    [InlineData("<a>{1</a>", "XPST0003")]
    [InlineData("<a>{attribute x {1}}{attribute x {2}}</a>", "XQDY0025")]
    [InlineData("<a>t{attribute x {1}}</a>", "XQTY0024")]
    [InlineData("<a>{ 1 div 0 }</a>", "FOAR0001")]
    public void Errors(string q, string code)
    {
        Assert.Equal(code, ErrorOf(q));
    }

    [Fact]
    public void NamespaceScopeEndsWithTheElement()
    {
        Assert.Equal("XPST0081", ErrorOf("(<a xmlns:p='u'/>, <p:b/>)"));
    }

    [Fact]
    public void DefaultNamespaceOfElementAppliesToEnclosedNames()
    {
        Assert.Equal("1", Xml("<a xmlns='u'>{count(<b/>/self::*:b)}</a>/string()"));
        Assert.Equal("u", Xml("<a xmlns='u'>{namespace-uri(<b/>)}</a>/string()"));
    }

    [Fact]
    public void EachEvaluationCreatesNewNodes()
    {
        Assert.Equal("false", Xml("let $f := function() { <a/> } return $f() is $f()"));
    }

    [Fact]
    public void XPathLevelsDoNotParseConstructors()
    {
        var sc = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).Build();
        Assert.Throws<XPathStaticException>(() => XPathExpression.Compile("<a/>", sc));
    }
}
