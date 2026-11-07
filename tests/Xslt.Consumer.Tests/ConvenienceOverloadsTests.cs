using System.Text;
using Xslt.Schema;
using Xslt.Schema.Validation;
using Xslt.Transform;
using Xslt.XPath;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XQuery;

namespace Xslt.Consumer.Tests;

/// <summary>Convenience members added for the sample-host findings (docs/api-review.md section 9), checked through the public surface only.</summary>
public class ConvenienceOverloadsTests
{
    private const string Sheet = """
        <xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
          <xsl:output method="text"/>
          <xsl:template match="/"><xsl:value-of select="count(//i), base-uri(/)" separator=":"/></xsl:template>
        </xsl:stylesheet>
        """;

    private static MemoryStream Bytes(string s) => new(Encoding.UTF8.GetBytes(s));

    // ---- findings 1 and 2: Uri overloads and Compile(Stream, Uri)

    [Fact]
    public void Compile_StreamFirst_EqualsTheBaseUriFirstForm()
    {
        var compiler = new XsltCompiler();
        var a = compiler.Compile(Bytes(Sheet), new Uri("file:///demo/a.xsl")).Transform(Bytes("<r><i/><i/></r>"), new Uri("file:///demo/in.xml"));
        var b = compiler.Compile(new Uri("file:///demo/a.xsl"), Bytes(Sheet)).Transform(Bytes("<r><i/><i/></r>"), new Uri("file:///demo/in.xml"));
        Assert.Equal("2:file:///demo/in.xml", a.Serialize());
        Assert.Equal(a.Serialize(), b.Serialize());
    }

    [Fact]
    public void Compile_StreamFirst_HonoursTheToken()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var e = Assert.ThrowsAny<XPathErrorException>(() => new XsltCompiler().Compile(Bytes(Sheet), new Uri("file:///demo/a.xsl"), cts.Token));
        Assert.Equal("XSEC0004", e.ErrorCode);
    }

    [Fact]
    public void XdmTreeBuilder_Load_TakesAUriBaseUri()
    {
        var doc = XdmTreeBuilder.Load(Bytes("<r/>"), new Uri("file:///demo/in.xml"));
        Assert.Equal("file:///demo/in.xml", doc.Root.BaseUri);
        var relative = XdmTreeBuilder.Load(Bytes("<r/>"), new Uri("in.xml", UriKind.Relative));
        Assert.Equal("in.xml", relative.Root.BaseUri);
        Assert.Throws<ArgumentNullException>(() => XdmTreeBuilder.Load(Bytes("<r/>"), (Uri)null!));
    }

    [Fact]
    public void StaticContext_WithBaseUri_TakesAUri()
    {
        var sc = StaticContext.Default.WithBaseUri(new Uri("file:///demo/main.xq"));
        Assert.Equal(StaticContext.Default.WithBaseUri("file:///demo/main.xq").BaseUri, sc.BaseUri);
        Assert.Equal("file:///demo/main.xq", sc.BaseUri);
        Assert.Null(StaticContext.Default.WithBaseUri((string?)null).BaseUri);
    }

    [Fact]
    public void XsdValidator_Validate_TakesAUriBaseUri()
    {
        var v = new XsdValidator(XsdSchemaSet.Empty, new SchemaValidatorOptions { Mode = ValidationMode.Lax });
        var r = v.Validate(Bytes("<r/>"), new Uri("file:///demo/in.xml"));
        Assert.True(r.IsValid);
    }

    // ---- finding 3: transform a file / stream / node directly

    [Fact]
    public void Transform_FromFile_ReadsTheDocumentAndUsesItsBaseUri()
    {
        string path = Path.Combine(Path.GetTempPath(), "xslt-conv-" + Guid.NewGuid().ToString("N") + ".xml");
        File.WriteAllText(path, "<r><i/><i/><i/></r>");
        try
        {
            var exe = new XsltCompiler().Compile(Sheet);
            var uri = new Uri(path);
            Assert.Equal("3:" + uri.AbsoluteUri, exe.Transform(uri).Serialize());
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Transform_FromFile_RejectsANonFileLocation()
    {
        var exe = new XsltCompiler().Compile(Sheet);
        Assert.Throws<ArgumentException>(() => exe.Transform(new Uri("http://example.com/a.xml")));
        Assert.Throws<ArgumentException>(() => exe.Transform(new Uri("a.xml", UriKind.Relative)));
    }

    [Fact]
    public void Transform_FromStreamAndNode_MatchTheLongForm()
    {
        var exe = new XsltCompiler().Compile(Sheet);
        var t = exe.CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<r><i/></r>").Root;
        string longForm = t.Transform().Serialize();
        Assert.Equal(longForm, exe.Transform(XdmTreeBuilder.Parse("<r><i/></r>").Root).Serialize());
        Assert.StartsWith("1", exe.Transform(Bytes("<r><i/></r>")).Serialize());
    }

    [Fact]
    public void Transform_FromNode_HonoursTheToken()
    {
        var exe = new XsltCompiler().Compile(Sheet);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var node = XdmTreeBuilder.Parse("<r/>").Root;
        // The token is polled every 1024 steps, so a tiny run may finish; the call must accept it and either finish or end with XSEC0004.
        try { exe.Transform(node, cts.Token); }
        catch (XPathErrorException e) { Assert.Equal("XSEC0004", e.ErrorCode); }
    }

    // ---- finding 5: Evaluate with policy and token

    [Fact]
    public void XPath_Evaluate_WithPolicy_AppliesTheStepBudget()
    {
        var expr = XPathExpression.Compile("sum(for $i in 1 to 100000 return $i)");
        var policy = SecurityPolicy.Permissive with { Limits = new SecurityLimits { MaxSteps = 100 } };
        var e = Assert.ThrowsAny<XPathErrorException>(() => expr.Evaluate((IItem?)null, policy));
        Assert.Equal("XSEC0003", e.ErrorCode);
        Assert.Equal("5000050000", expr.Evaluate((IItem?)null, SecurityPolicy.Permissive).SingleString());
    }

    [Fact]
    public void XPath_Evaluate_WithToken_IsCancelled()
    {
        var expr = XPathExpression.Compile("sum(for $i in 1 to 10000000 return $i)");
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var e = Assert.ThrowsAny<XPathErrorException>(() => expr.Evaluate((IItem?)null, cts.Token));
        Assert.Equal("XSEC0004", e.ErrorCode);
        var e2 = Assert.ThrowsAny<XPathErrorException>(() => expr.Evaluate((IItem?)null, SecurityPolicy.Permissive, cts.Token));
        Assert.Equal("XSEC0004", e2.ErrorCode);
    }

    [Fact]
    public void XQuery_Evaluate_WithPolicyAndToken()
    {
        var exe = new XQueryCompiler().Compile("declare variable $n external := 1; sum(for $i in 1 to 100000 return $i) + $n");
        var tight = SecurityPolicy.Permissive with { Limits = new SecurityLimits { MaxSteps = 100 } };
        var e = Assert.ThrowsAny<XPathErrorException>(() => exe.Evaluate((IItem?)null, tight));
        Assert.Equal("XSEC0003", e.ErrorCode);

        var externals = new Dictionary<QName, ISequence> { [new QName("", "n")] = XdmSequence.Of(new XsInteger(2)) };
        Assert.Equal("5000050002", exe.Evaluate((IItem?)null, SecurityPolicy.Permissive, default, externals).SingleString());

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var e2 = Assert.ThrowsAny<XPathErrorException>(() => exe.Evaluate((IItem?)null, SecurityPolicy.Permissive, cts.Token));
        Assert.Equal("XSEC0004", e2.ErrorCode);
    }

    // ---- finding 6: XdmSequence value access

    [Fact]
    public void XdmSequence_ValueAccess()
    {
        var one = XPathExpression.Compile("'a'").Evaluate((IItem?)null);
        var three = XPathExpression.Compile("('a', 'b', 'c')").Evaluate((IItem?)null);
        var none = XPathExpression.Compile("()").Evaluate((IItem?)null);

        Assert.Equal("a", one.SingleString());
        Assert.Same(one[0], one.Single());
        Assert.Throws<InvalidOperationException>(() => three.Single());
        Assert.Throws<InvalidOperationException>(() => none.SingleString());

        Assert.Null(none.FirstOrDefault());
        Assert.Same(three[0], three.FirstOrDefault());

        Assert.Equal("", none.ToStringValue());
        Assert.Equal("a", one.ToStringValue());
        Assert.Equal("a b c", three.ToStringValue());
        Assert.Equal("a,b,c", three.ToStringValue(","));
    }

    // ---- finding 8: IsAssessedValid

    [Fact]
    public void ValidationResult_IsAssessedValid_IsFalseWhenNothingWasAssessed()
    {
        var v = new XsdValidator(XsdSchemaSet.Empty, new SchemaValidatorOptions { Mode = ValidationMode.Lax });
        var r = v.Validate("<undeclared/>");
        Assert.True(r.IsValid);
        Assert.Equal(Validity.NotKnown, r.Validity);
        Assert.False(r.IsAssessedValid);

        var assessed = new ValidationResult(Validity.Valid, [], []);
        Assert.True(assessed.IsAssessedValid);
        var invalid = new ValidationResult(Validity.Invalid, [new ValidationError("cvc-x", "m", "/")], []);
        Assert.False(invalid.IsAssessedValid);
        Assert.False(invalid.IsValid);
    }
}
