using Xslt.XPath.Security;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>fn:transform and xsl:evaluate used against the engine: self-recursion, shared budget, nesting limit, inherited policy, redaction of nested errors.</summary>
[Collection("S8 serial recursion")]
public sealed class NestedRunHostileTests : IDisposable
{
    private readonly H.TempTree _tree = new();
    private readonly string _site;

    public NestedRunHostileTests() => _site = _tree.Dir("site");

    public void Dispose() => _tree.Dispose();

    private string MainUri => H.TempTree.Uri(Path.Combine(_site, "main.xsl"));

    /// <summary>A stylesheet that transforms itself (by stylesheet-location) and writes itself to disk so that the location resolves.</summary>
    private string SelfTransformingSheet(string body = "")
    {
        string sheet = H.Sheet($"{body}<xsl:variable name=\"r\" select=\"transform(map{{'stylesheet-location': '{MainUri}', 'source-node': ., 'delivery-format': 'raw'}})\"/><xsl:value-of select=\"count($r)\"/>");
        File.WriteAllText(Path.Combine(_site, "main.xsl"), sheet);
        return sheet;
    }

    [Fact]
    public void SelfTransform_IsStoppedByTheNestingLimit()
    {
        string sheet = SelfTransformingSheet();
        string code = H.TimeBoxed(TimeSpan.FromSeconds(60), () => H.Code(sheet, H.RestrictedWithDynamic, baseUri: MainUri), "self transform");
        Assert.Equal("XSEC0002", code);
    }

    [Fact]
    public void SelfTransform_Inside_XslTry_IsNotCatchable()
    {
        string inner = H.Sheet("<xsl:try><xsl:variable name=\"r\" select=\"transform(map{'stylesheet-location': '" + MainUri + "', 'source-node': .})\"/><xsl:value-of select=\"count($r)\"/><xsl:catch>caught</xsl:catch></xsl:try>");
        File.WriteAllText(Path.Combine(_site, "main.xsl"), inner);
        Assert.Equal("XSEC0002", H.TimeBoxed(TimeSpan.FromSeconds(60), () => H.Code(inner, H.RestrictedWithDynamic, baseUri: MainUri), "self transform in try"));
    }

    [Fact]
    public void SelfTransform_WithoutANestingLimit_IsStoppedByTheSharedStepBudget()
    {
        string sheet = SelfTransformingSheet();
        var policy = H.Limited(l => l with { MaxNestedTransforms = null, MaxSteps = 150 }, H.RestrictedWithDynamic);
        Assert.Equal("XSEC0003", H.TimeBoxed(TimeSpan.FromSeconds(60), () => H.Code(sheet, policy, baseUri: MainUri), "self transform, steps"));
    }

    [Fact]
    public void SelfTransform_WithoutAnyLimit_IsStoppedByTheWallClock()
    {
        string sheet = SelfTransformingSheet();
        var policy = H.Limited(l => l with { MaxNestedTransforms = null, WallClockTimeout = TimeSpan.FromMilliseconds(800) }, H.RestrictedWithDynamic);
        Assert.Equal("XSEC0003", H.TimeBoxed(TimeSpan.FromSeconds(60), () => H.Code(sheet, policy, baseUri: MainUri), "self transform, wall clock"));
    }

    [Fact]
    public void FanOutBomb_IsBoundedByTheNestingLimit()
    {
        // every level transforms twice; the limit of 3 levels cuts the 2^n tree
        string two = "<xsl:variable name=\"a\" select=\"transform(map{'stylesheet-location': '" + MainUri + "', 'source-node': .})\"/><xsl:variable name=\"b\" select=\"transform(map{'stylesheet-location': '" + MainUri + "', 'source-node': .})\"/>";
        string sheet = H.Sheet(two + "<xsl:value-of select=\"1\"/>");
        File.WriteAllText(Path.Combine(_site, "main.xsl"), sheet);
        var policy = H.Limited(l => l with { MaxNestedTransforms = 3 }, H.RestrictedWithDynamic);
        Assert.Equal("XSEC0002", H.TimeBoxed(TimeSpan.FromSeconds(60), () => H.Code(sheet, policy, baseUri: MainUri), "fan-out"));
    }

    [Fact]
    public void NestedRun_InheritsTheFilePolicy()
    {
        _tree.File("secret/secret.xml", "<d>secret</d>");
        string secret = H.TempTree.Uri(Path.Combine(_tree.Root, "secret", "secret.xml"));
        string inner = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{H.Xsl}\"><xsl:template match=\"/\"><xsl:value-of select=\"doc('{secret}')\"/></xsl:template></xsl:stylesheet>";
        File.WriteAllText(Path.Combine(_site, "inner.xsl"), inner);
        string outer = H.Sheet("<xsl:value-of select=\"serialize(transform(map{'stylesheet-location': '" + H.TempTree.Uri(Path.Combine(_site, "inner.xsl")) + "', 'source-node': .})?output)\"/>");
        Assert.Equal("XSEC0001", H.Code(outer, H.RestrictedWithDynamic, baseUri: MainUri));
        Assert.Equal("XSEC0001", H.TryCode("<xsl:value-of select=\"serialize(transform(map{'stylesheet-location': '" + H.TempTree.Uri(Path.Combine(_site, "inner.xsl")) + "', 'source-node': .})?output)\"/>", H.RestrictedWithDynamic, baseUri: MainUri));
    }

    [Fact]
    public void NestedRun_CannotReadTheNetwork_WhenTheCallerCannot()
    {
        using var server = new HostileServer(c => HostileServer.Send(c, "<d>net</d>"));
        string inner = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{H.Xsl}\"><xsl:template match=\"/\"><xsl:value-of select=\"doc('{server.Url("/doc")}')\"/></xsl:template></xsl:stylesheet>";
        File.WriteAllText(Path.Combine(_site, "inner.xsl"), inner);
        string outer = H.Sheet("<xsl:value-of select=\"serialize(transform(map{'stylesheet-location': '" + H.TempTree.Uri(Path.Combine(_site, "inner.xsl")) + "', 'source-node': .})?output)\"/>");
        Assert.Equal("XSEC0001", H.Code(outer, H.RestrictedWithDynamic, baseUri: MainUri));
        Assert.Equal(0, server.Hits);
    }

    [Fact]
    public void NestedRun_DoesNotWriteFiles_ItsResultDocumentsComeBackInTheResultMap()
    {
        string target = H.TempTree.Uri(Path.Combine(_site, "nested-out.xml"));
        string inner = H.Sheet($"<xsl:result-document href=\"{target}\"><o/></xsl:result-document>");
        string outer = H.Sheet($"<xsl:value-of select=\"count(transform(map{{'stylesheet-text': '{H.AttrEscape(inner).Replace("'", "''")}', 'source-node': .}}))\"/>");
        // fn:transform hands the secondary results back in its result map; nothing is written to disk
        Assert.Equal("ok", H.Code(outer, H.RestrictedWithDynamic, baseUri: MainUri));
        Assert.False(File.Exists(Path.Combine(_site, "nested-out.xml")));
    }

    [Fact]
    public void NestedStylesheetText_WithADepthBomb_IsRefused()
    {
        string bomb = "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"" + H.Xsl + "\"><xsl:template match=\"/\"><xsl:value-of select=\"" + H.Rep("(", 50_000) + "1" + H.Rep(")", 50_000) + "\"/></xsl:template></xsl:stylesheet>";
        string outer = H.Sheet("<xsl:value-of select=\"count(transform(map{'stylesheet-text': '" + H.AttrEscape(bomb.Replace("'", "''")) + "', 'source-node': .}))\"/>");
        Assert.Equal("XSEC0002", H.Code(outer, H.RestrictedWithDynamic));
    }

    // ---------------------------------------------------------------- xsl:evaluate

    private const string EvaluateRecursion =
        "<xsl:function name=\"f:r\" visibility=\"public\"><xsl:param name=\"n\"/><xsl:param name=\"ns\"/><xsl:evaluate xpath=\"'f:r($n + 1, $ns)'\" namespace-context=\"$ns\" with-params=\"map{QName('', 'n'): $n, QName('', 'ns'): $ns}\"/></xsl:function>";

    private const string DocWithF = "<doc xmlns:f=\"urn:f\"/>";

    [Fact]
    public void EvaluateSelfRecursion_ThroughAPublicFunction_IsStoppedByTheSharedStepBudget()
    {
        // A stylesheet function is visible to the evaluated expression only when it is public (the default, private, gives XTDE3160).
        var policy = H.Limited(l => l with { MaxSteps = 20_000 }, H.RestrictedWithDynamic);
        string sheet = H.Sheet("<xsl:value-of select=\"f:r(1, /*)\"/>", EvaluateRecursion);
        Assert.Equal("XSEC0003", H.TimeBoxed(TimeSpan.FromSeconds(60), () => H.Code(sheet, policy, DocWithF), "evaluate recursion"));
        string tried = H.Sheet("<xsl:try><xsl:value-of select=\"f:r(1, /*)\"/><xsl:catch>caught</xsl:catch></xsl:try>", EvaluateRecursion);
        Assert.Equal("XSEC0003", H.TimeBoxed(TimeSpan.FromSeconds(60), () => H.Code(tried, policy, DocWithF), "evaluate recursion in try"));
    }

    [Fact]
    public void EvaluateRecursion_ThroughAPrivateFunction_CannotStart() =>
        Assert.Equal("XTDE3160", H.Code(H.Sheet("<xsl:value-of select=\"f:r(1, /*)\"/>", EvaluateRecursion.Replace(" visibility=\"public\"", "")), H.RestrictedWithDynamic, DocWithF));

    [SlowFact]
    public void EvaluateSelfRecursion_WithoutABudget_EndsAtTheStackGuard_AfterAboutAMinute() =>
        Assert.Equal("XSEC0002", H.TimeBoxed(TimeSpan.FromMinutes(3), () => H.Code(H.Sheet("<xsl:value-of select=\"f:r(1, /*)\"/>", EvaluateRecursion), H.RestrictedWithDynamic, DocWithF), "evaluate recursion, no budget"));

    [Fact]
    public void EvaluateOfADepthBomb_IsXSEC0002()
    {
        var sheet = H.Sheet("<xsl:evaluate xpath=\"'" + H.Rep("(", 50_000) + "1" + H.Rep(")", 50_000) + "'\"/>");
        Assert.Equal("XSEC0002", H.Code(sheet, H.RestrictedWithDynamic));
    }

    [Fact]
    public void EvaluateCannotReadWhatTheRunCannot()
    {
        _tree.File("secret/secret.txt", "secret");
        string secret = H.TempTree.Uri(Path.Combine(_tree.Root, "secret", "secret.txt"));
        Assert.Equal("XSEC0001", H.Code(H.Sheet($"<xsl:evaluate xpath=\"&quot;unparsed-text('{secret}')&quot;\"/>"), H.RestrictedWithDynamic, baseUri: MainUri));
    }

    [Fact]
    public void EvaluateOfAnInfiniteLoop_IsStoppedByTheBudget()
    {
        var policy = H.Limited(l => l with { MaxSteps = 50_000 }, H.RestrictedWithDynamic);
        Assert.Equal("XSEC0003", H.TimeBoxed(TimeSpan.FromSeconds(60), () => H.Code(H.Sheet("<xsl:evaluate xpath=\"'count(for $i in 1 to 100000000 return $i)'\"/>"), policy), "evaluate loop"));
    }
}
