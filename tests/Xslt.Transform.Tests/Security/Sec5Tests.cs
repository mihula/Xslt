using System.Diagnostics;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Security;

/// <summary>SEC5: regex budget (XSEC0006), string / sequence limits and the output character limit (XSEC0002) in XSLT; Permissive and no policy change nothing.</summary>
public sealed class Sec5Tests
{
    private static string Run(string body, SecurityLimits? limits = null, SecurityPolicy? policy = null)
    {
        var o = new XsltCompilerOptions();
        if (policy != null) o.Security = SecurityPolicyBuilder.From(policy);
        if (limits != null) o.Security.Limits = limits;
        var t = T.Compile(T.Body(body), o).CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        var r = t.Transform();
        return r.Serialize(r.Serialization with { OmitXmlDeclaration = true });
    }

    private static string Code(string body, SecurityLimits? limits = null)
    {
        try { Run(body, limits); }
        catch (XPathErrorException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }

    private static readonly SecurityLimits Rx = new() { RegexMatchTimeout = TimeSpan.FromMilliseconds(150) };
    private const string Evil = "concat(string-join(for $i in 1 to 40 return 'a', ''), 'b')";

    [Fact]
    public void AnalyzeString_Instruction_HitsTheRegexTimeout()
    {
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0006", Code($"<xsl:analyze-string select=\"{Evil}\" regex=\"^(a+)+$\"><xsl:matching-substring>m</xsl:matching-substring></xsl:analyze-string>", Rx));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), sw.Elapsed.ToString());
    }

    [Fact]
    public void RegexFunctions_HitTheTimeout_AndAreNotCatchable()
    {
        Assert.Equal("XSEC0006", Code($"<xsl:try><xsl:value-of select=\"matches({Evil}, '^(a+)+$')\"/><xsl:catch>caught</xsl:catch></xsl:try>", Rx));
        Assert.Equal("XSEC0006", Code("<xsl:value-of select=\"replace(" + Evil + ", '^(a+)+$', 'x')\"/>", Rx));
        Assert.Equal("XSEC0006", Code("<xsl:value-of select=\"count(tokenize(" + Evil + ", '^(a+)+$'))\"/>", Rx));
        // an ordinary regex error stays catchable
        Assert.Equal("caught", Run("<xsl:try><xsl:value-of select=\"matches('a', '(')\"/><xsl:catch>caught</xsl:catch></xsl:try>", Rx));
    }

    [Fact]
    public void Limits_ApplyInsideCalledTemplates()
    {
        // the body of a called template runs in a copy of the global context: the copy must carry the policy
        string body = $"<xsl:call-template name=\"t\"/><xsl:apply-templates select=\"/doc\"/>";
        var o = new XsltCompilerOptions();
        o.Security.Limits = Rx;
        string sheet = T.Body(body).Replace("</xsl:stylesheet>", $"<xsl:template name=\"t\"><xsl:value-of select=\"matches({Evil}, '^(a+)+$')\"/></xsl:template></xsl:stylesheet>");
        var t = T.Compile(sheet, o).CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        var e = Assert.ThrowsAny<XPathErrorException>(() => t.Transform());
        Assert.Equal("XSEC0006", e.ErrorCode);
    }

    [Fact]
    public void Regex_WithoutTimeout_BehavesAsBefore()
    {
        const string body = "<xsl:value-of select=\"matches('aaaa', '^(a+)+$')\"/>";
        Assert.Equal("true", Run(body));
        Assert.Equal("true", Run(body, policy: SecurityPolicy.Permissive));
        Assert.Equal("true", Run(body, Rx));
        const string analyze = "<xsl:analyze-string select=\"'abc'\" regex=\"b\"><xsl:matching-substring>[<xsl:value-of select=\".\"/>]</xsl:matching-substring></xsl:analyze-string>";
        Assert.Equal("[b]", Run(analyze, Rx));
    }

    [Fact]
    public void StringAndSequenceLimits_AbortTheRun()
    {
        var l = new SecurityLimits { MaxStringLength = 20, MaxSequenceLength = 50 };
        Assert.Equal("XSEC0002", Code("<xsl:value-of select=\"string-join(for $i in 1 to 30 return 'x', '')\"/>", l));
        Assert.Equal("XSEC0002", Code("<xsl:value-of select=\"count(1 to 51)\"/>", l));
        Assert.Equal("XSEC0002", Code("<xsl:try><xsl:value-of select=\"count(1 to 51)\"/><xsl:catch>caught</xsl:catch></xsl:try>", l));
        Assert.Equal("30", Run("<xsl:value-of select=\"count(1 to 30)\"/>", l));
        // the same stylesheet is fine without limits
        Assert.Equal("30", Run("<xsl:value-of select=\"string-length(string-join(for $i in 1 to 30 return 'x', ''))\"/>"));
    }

    [Fact]
    public void OutputLimit_AbortsWithXsec0002()
    {
        var l = new SecurityLimits { MaxOutputCharacters = 50 };
        const string big = "<xsl:for-each select=\"1 to 100\"><xsl:text>0123456789</xsl:text></xsl:for-each>";
        Assert.Equal("XSEC0002", Code(big, l));
        Assert.Equal("XSEC0002", Code("<xsl:try>" + big + "<xsl:catch>caught</xsl:catch></xsl:try>", l));
        Assert.Equal("XSEC0002", Code("<xsl:value-of select=\"string-join(for $i in 1 to 40 return 'abc', '')\"/>", l));
        Assert.Equal("XSEC0002", Code("<a x=\"" + new string('v', 60) + "\"/>", l));
        Assert.Equal(60, Run("<xsl:for-each select=\"1 to 6\"><xsl:text>0123456789</xsl:text></xsl:for-each>", new SecurityLimits { MaxOutputCharacters = 60 }).Length);
        Assert.Equal(1000, Run(big).Length);
    }

    [Fact]
    public void OutputLimit_CountsMarkup_EmptyElementsAreNotFree()
    {
        var l = new SecurityLimits { MaxOutputCharacters = 1000 };
        Assert.Equal("XSEC0002", Code("<xsl:for-each select=\"1 to 100000\"><a/></xsl:for-each>", l));
        Assert.Equal("XSEC0002", Code("<xsl:for-each select=\"1 to 100000\"><xsl:comment/></xsl:for-each>", l));
        Assert.Equal("XSEC0002", Code("<xsl:variable name=\"n\" select=\"/doc\"/><xsl:for-each select=\"1 to 100000\"><xsl:copy-of select=\"$n\"/></xsl:for-each>", l));
        Assert.Contains("<a/>", Run("<xsl:for-each select=\"1 to 10\"><a/></xsl:for-each>", l));
    }

    [Fact]
    public void Limits_ApplyInsideFunctionsPatternsKeysAndSorts()
    {
        string evil = $"matches({Evil}, '^(a+)+$')";
        var o = new XsltCompilerOptions();
        o.Security.Limits = Rx;
        string decls = $"<xsl:function name=\"f:x\"><xsl:sequence select=\"{evil}\"/></xsl:function><xsl:key name=\"k\" match=\"doc\" use=\"{evil}\"/>"
            + $"<xsl:template match=\"doc[{evil}]\" mode=\"p\">m</xsl:template>";
        string[] bodies =
        [
            "<xsl:value-of select=\"f:x()\"/>",
            "<xsl:value-of select=\"count(key('k', 'true'))\"/>",
            $"<xsl:for-each select=\"(1,2)\"><xsl:sort select=\"{evil}\"/>x</xsl:for-each>",
            "<xsl:apply-templates select=\"doc\" mode=\"p\"/>",
        ];
        foreach (var body in bodies)
        {
            string sheet = T.Body(body, "xmlns:f=\"urn:f\"").Replace("</xsl:stylesheet>", decls + "</xsl:stylesheet>");
            var t = T.Compile(sheet, o).CreateTransformation();
            t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
            string code = "NO-ERROR"; try { t.Transform(); } catch (XPathErrorException ex) { code = ex.ErrorCode; }
            Assert.True(code == "XSEC0006", body + " -> " + code);
        }
    }

    [Fact]
    public void Permissive_IsUnchanged()
    {
        const string body = "<xsl:for-each select=\"1 to 100\"><xsl:text>0123456789</xsl:text></xsl:for-each>";
        Assert.Equal(1000, Run(body, policy: SecurityPolicy.Permissive).Length);
        Assert.Equal(1000, Run(body, policy: SecurityPolicy.Legacy).Length);
        Assert.Equal("XSEC0002", Code(body, new SecurityLimits { MaxOutputCharacters = 999 }));
    }
}
