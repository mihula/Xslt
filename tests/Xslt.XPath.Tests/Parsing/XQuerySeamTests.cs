using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests.Parsing;

/// <summary>Package XQ0: the XQuery seams must not change XPath behaviour and must fail with named errors until their package lands.</summary>
public class XQuerySeamTests
{
    private const LanguageFeatures XQueryOnly = LanguageFeatures.XQueryExpressions | LanguageFeatures.XQueryProlog | LanguageFeatures.XQueryLexical;

    [Fact]
    public void XQueryLevelIsASupersetOf31AndTheXPathLevelsHaveNoXQueryFlags()
    {
        var f31 = LanguageFeatureTable.For(XPathLanguageVersion.XPath31);
        var fq = LanguageFeatureTable.For(XPathLanguageVersion.XQuery31);
        Assert.Equal(f31, fq & ~XQueryOnly);
        Assert.Equal(XQueryOnly, fq & XQueryOnly);
        foreach (var v in new[] { XPathLanguageVersion.XPath20, XPathLanguageVersion.XPath30, XPathLanguageVersion.XPath31 })
            Assert.Equal(LanguageFeatures.None, LanguageFeatureTable.For(v) & XQueryOnly);
        Assert.True(XPathLanguageVersion.XQuery31 >= XPathLanguageVersion.XPath31);
    }

    [Fact]
    public void XQueryLevelParsesPlainXPathLikeLevel31()
    {
        const string q = "for $i in (1, 2, 3) return $i * 2";
        Assert.Equal(XPathParser.Parse(q, null, false, XPathLanguageVersion.XPath31).ToString(),
            XPathParser.Parse(q, null, false, XPathLanguageVersion.XQuery31).ToString());
    }

    [Theory]
    [InlineData("1 + 1", "2")]
    [InlineData("string-join(('a','b'), '-')", "a-b")]
    [InlineData("map { 'k': 1 }?k", "1")]
    public void XQueryLevelEvaluatesExpressions(string q, string expected)
    {
        var sc = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XQuery31).Build();
        var r = XPathExpression.Compile(q, sc).Evaluate(new DynamicContext());
        Assert.Equal(expected, string.Join("-", r.Select(i => i.StringValue)).Replace("--", "-"));
    }

    [Theory]
    [InlineData("typeswitch (1) case xs:integer return 1 default return 2", XPathLanguageVersion.XQuery31)]
    [InlineData("<a/>", XPathLanguageVersion.XQuery31)]
    [InlineData("typeswitch (1) case xs:integer return 1 default return 2", XPathLanguageVersion.XPath31)]
    public void UnimplementedXQuerySyntaxIsXpst0003AtEveryLevel(string q, XPathLanguageVersion v)
    {
        var ex = Assert.Throws<XPathStaticException>(() => XPathParser.Parse(q, null, false, v));
        Assert.Equal("XPST0003", ex.ErrorCode);
    }

    [Fact]
    public void XQueryAstNodesEvaluateToANamedNotImplementedError()
    {
        Expr[] nodes =
        [
            new Flwor([], new Literal(Literals.Integer(1))),
            new Typeswitch(new Literal(Literals.Integer(1)), [], null, new Literal(Literals.Integer(1))),
            new TryCatch(new Literal(Literals.Integer(1)), []),
            new OrderedExpr(true, new Literal(Literals.Integer(1))),
            new DirElem(new QName("", "a"), [], [], []),
            new ComputedConstructor(ComputedKind.Text, null, null, null),
        ];
        foreach (var n in nodes)
        {
            var ex = Assert.Throws<XPathException>(() => XPathEvaluator.Evaluate(n, new DynamicContext()));
            Assert.Equal("XPST0003", ex.ErrorCode);
            Assert.Contains("not implemented", ex.Message);
        }
    }

    [Fact]
    public void ParseModuleParsesPrologAndBody()
    {
        var ast = XQueryParser.ParseModule("xquery version \"3.1\"; declare variable $x := 1; $x");
        Assert.Equal("3.1", ast.Version);
        Assert.IsType<VariableDeclaration>(Assert.Single(ast.Declarations));
        Assert.IsType<VarRef>(ast.Body);
        var ex = Assert.Throws<XPathStaticException>(() => XQueryParser.ParseModule("declare variable $x := 1;"));
        Assert.Equal("XPST0003", ex.ErrorCode);
    }

    [Fact]
    public void LexerSeekRepositionsTheLexer()
    {
        var lex = new XPathLexer("a + b");
        var t1 = lex.Next();
        Assert.Equal(1, lex.Position);
        lex.Seek(0);
        Assert.Equal(t1, lex.Next());
        lex.Seek(4);
        Assert.Equal(TokenKind.Name, lex.Next().Kind);
        lex.Seek(99);
        Assert.Equal(TokenKind.Eof, lex.Next().Kind);
    }

    [Fact]
    public void ErrorExceptionsCarryOptionalNameValueAndLocation()
    {
        var plain = new XPathException("FOAR0001", "x");
        Assert.Null(plain.ErrorName);
        Assert.Null(plain.Value);
        Assert.Null(plain.Location);
        var ex = new XPathException("FOER0000", "x") { ErrorName = new QName("urn:e", "boom"), Location = new ErrorLocation("urn:m", 3, 7) };
        Assert.Equal("urn:e", ex.ErrorName!.Value.Namespace);
        Assert.Equal(7, ex.Location!.Value.Column);
    }
}
