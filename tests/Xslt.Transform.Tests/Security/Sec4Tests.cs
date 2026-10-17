using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Security;

/// <summary>SEC4: the immutable SecurityPolicy, its presets, the builder round trip, the XSEC error family.</summary>
public sealed class Sec4Tests
{
    [Fact]
    public void Restricted_IsSecure()
    {
        var p = SecurityPolicy.Restricted;
        Assert.Equal(DtdMode.InternalSubset, p.Dtd);
        Assert.Equal(FileAccessMode.BaseRelative, p.Read.Files);
        Assert.False(p.Read.AllowsNetwork);
        Assert.Equal(FileAccessMode.Deny, p.Write.Files);
        Assert.Equal(SecurityFeatures.None, p.Features);
        Assert.Equal(1_000_000, p.Limits.MaxEntityCharacters);
        Assert.Equal(2000, p.Limits.MaxRecursionDepth);
        Assert.Equal(10_000_000, p.Limits.MaxNodes);
        Assert.Equal(100_000_000, p.Limits.MaxOutputCharacters);
        Assert.Equal(TimeSpan.FromSeconds(2), p.Limits.RegexMatchTimeout);
        Assert.True(p.Redaction.RedactPaths);
    }

    [Fact]
    public void Permissive_IsTheOldPermissive()
    {
        var o = SecurityPolicyBuilder.Permissive;
        Assert.Equal(DtdMode.ExternalSubset, o.Dtd);
        Assert.Equal(FileAccessMode.Unrestricted, o.FileAccess);
        Assert.Equal(FileAccessMode.Unrestricted, o.ResultDocumentAccess);
        Assert.False(o.AllowNetwork);
        Assert.Equal(1_000_000, o.MaxCharactersFromEntities);
        var p = SecurityPolicy.Permissive;
        Assert.True(p.Features.HasFlag(SecurityFeatures.DynamicEvaluation | SecurityFeatures.FnTransform));
        Assert.Null(p.Limits.MaxNodes);
        Assert.False(p.Redaction.RedactPaths);
    }

    private static void AssertSame(SecurityPolicy a, SecurityPolicy b)
    {
        Assert.Equal(a.Dtd, b.Dtd);
        Assert.Equal(a.Read.Files, b.Read.Files);
        Assert.Equal(a.Write.Files, b.Write.Files);
        Assert.Equal(a.Read.Schemes, b.Read.Schemes);
        Assert.Equal(a.Read.BaseDirectories, b.Read.BaseDirectories);
        Assert.Equal(a.Write.BaseDirectories, b.Write.BaseDirectories);
        Assert.Equal(a.Limits, b.Limits);
        Assert.Equal(a.Features, b.Features);
        Assert.Equal(a.Redaction, b.Redaction);
    }

    [Fact] public void Legacy_EqualsTodaysDefaults() => AssertSame(SecurityPolicy.Legacy, new SecurityPolicyBuilder().Build());

    [Fact]
    public void Presets_RoundTripThroughTheBuilder()
    {
        foreach (var p in new[] { SecurityPolicy.Legacy, SecurityPolicy.Restricted, SecurityPolicy.Permissive })
            AssertSame(p, SecurityPolicyBuilder.From(p).Build());
    }

    [Fact]
    public void Builder_MapsEveryMemberIntoThePolicy()
    {
        var o = new SecurityPolicyBuilder { Dtd = DtdMode.Prohibit, MaxCharactersFromEntities = 5, FileAccess = FileAccessMode.Deny, AllowNetwork = true, ResultDocumentAccess = FileAccessMode.Unrestricted };
        o.AllowedDirectories.Add("/r");
        o.AllowedOutputDirectories.Add("/w");
        var p = o.Build();
        Assert.Equal(DtdMode.Prohibit, p.Dtd);
        Assert.Equal(5, p.Limits.MaxEntityCharacters);
        Assert.Equal(FileAccessMode.Deny, p.Read.Files);
        Assert.True(p.Read.AllowsNetwork);
        Assert.True(p.Features.HasFlag(SecurityFeatures.Network));
        Assert.Equal(["/r"], p.Read.BaseDirectories);
        Assert.Equal(["/w"], p.Write.BaseDirectories);
        // the policy is frozen: later builder changes do not leak into it
        o.AllowedDirectories.Add("/x");
        Assert.Single(p.Read.BaseDirectories);
        Assert.Equal(2, o.ToBuilder().AllowedDirectories.Count);
        Assert.Equal(2, o.Clone().AllowedDirectories.Count);
        Assert.Null(new SecurityPolicyBuilder { MaxCharactersFromEntities = 0 }.Build().Limits.MaxEntityCharacters);
    }

    [Fact]
    public void ErrorCodes_AreDefined()
    {
        Assert.Equal("XSEC0001", SecurityErrorCodes.AccessDenied);
        Assert.Equal("XSEC0002", SecurityPolicyException.LimitExceeded("x").ErrorCode);
        Assert.Equal("XSEC0003", SecurityPolicyException.BudgetExhausted("x").ErrorCode);
        Assert.Equal("XSEC0004", SecurityPolicyException.Cancelled("x").ErrorCode);
        Assert.Equal("XSEC0005", SecurityPolicyException.FeatureDisabled("x").ErrorCode);
        Assert.Equal("XSEC0006", SecurityPolicyException.RegexBudget("x").ErrorCode);
        Assert.False(SecurityErrorCodes.IsSecurityCode("XEXT0001"));
    }

    private static string Run(string body, Action<XsltCompilerOptions>? options = null, Action<XsltTransformation>? setup = null)
    {
        var o = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy };
        options?.Invoke(o);
        var t = T.Compile(T.Body(body), o).CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        setup?.Invoke(t);
        var r = t.Transform();
        return r.Serialize(r.Serialization with { OmitXmlDeclaration = true });
    }

    [Fact]
    public void DynamicEvaluationFeature_SwitchesXslEvaluateOff()
    {
        var e = Assert.ThrowsAny<XPathErrorException>(() => Run("<xsl:evaluate xpath=\"'1'\"/>", o => o.Security.Features = SecurityFeatures.FnTransform));
        Assert.Equal("XTDE3175", e.ErrorCode);
        Assert.Equal("1", Run("<xsl:evaluate xpath=\"'1'\"/>"));
    }

    [Fact]
    public void Xsec_IsNotCatchableByXslTry()
    {
        const string body = "<xsl:try><xsl:value-of select=\"doc('file:///nowhere/x.xml')\"/><xsl:catch>caught</xsl:catch></xsl:try>";
        var e = Assert.ThrowsAny<XPathErrorException>(() => Run(body, null, t => t.Security.FileAccess = FileAccessMode.Deny));
        Assert.Equal("XSEC0001", e.ErrorCode);
        // an ordinary error stays catchable
        Assert.Equal("caught", Run("<xsl:try><xsl:value-of select=\"error()\"/><xsl:catch>caught</xsl:catch></xsl:try>"));
    }

    [Fact]
    public void CatchabilityRule()
    {
        Assert.False(Xslt.Transform.Instructions.ErrorCodes.IsCatchable(SecurityPolicyException.LimitExceeded("x")));
        Assert.True(Xslt.Transform.Instructions.ErrorCodes.IsCatchable(new XPathDynamicException("XEXT0001", "host")));
    }
}
