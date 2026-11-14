using Xslt.XPath;

namespace Xslt.Schema.Tests;

/// <summary>3.3: <c>SchemaSecurityOptions.From(SecurityPolicy)</c>, one policy for the transformation and the schemas it loads. Each row of the mapping table of the doc comment has a test.</summary>
public sealed class SchemaSecurityFromPolicyTests
{
    [Theory]
    [InlineData(DtdMode.Prohibit, DtdMode.Prohibit)]
    [InlineData(DtdMode.InternalSubset, DtdMode.InternalSubset)]
    [InlineData(DtdMode.ExternalSubset, DtdMode.InternalSubset)]   // the loader never loads external subsets: ExternalSubset behaves as InternalSubset
    public void Dtd_IsMapped(DtdMode policy, DtdMode expected) =>
        Assert.Equal(expected, SchemaSecurityOptions.From(new SecurityPolicy { Dtd = policy }).Dtd);

    [Theory]
    [InlineData(FileAccessMode.Deny)]
    [InlineData(FileAccessMode.BaseRelative)]
    [InlineData(FileAccessMode.Unrestricted)]
    public void FileAccess_IsMapped(FileAccessMode mode) =>
        Assert.Equal(mode, SchemaSecurityOptions.From(new SecurityPolicy { Read = new UriPolicy { Files = mode } }).FileAccess);

    [Fact]
    public void Directories_NetworkAndHosts_AreMapped()
    {
        var o = SchemaSecurityOptions.From(new SecurityPolicy
        {
            Read = new UriPolicy { BaseDirectories = ["/a", "/b"], Schemes = UriPolicy.NetworkSchemes, Hosts = ["example.org", "*.example.net"] },
        });
        Assert.Equal(["/a", "/b"], o.AllowedDirectories);
        Assert.True(o.AllowNetwork);
        Assert.Equal(["example.org", "*.example.net"], o.AllowedHosts);
    }

    [Fact]
    public void Hosts_WithoutNetworkSchemes_AreNotCopied()
    {
        var o = SchemaSecurityOptions.From(new SecurityPolicy { Read = new UriPolicy { Hosts = ["example.org"] } });
        Assert.False(o.AllowNetwork);
        Assert.Empty(o.AllowedHosts);
    }

    [Fact]
    public void RedactionEntityCapAndRegexTimeout_AreMapped()
    {
        var o = SchemaSecurityOptions.From(new SecurityPolicy
        {
            Redaction = new SecurityRedaction { RedactPaths = true },
            Limits = new SecurityLimits { MaxEntityCharacters = 777, RegexMatchTimeout = TimeSpan.FromMilliseconds(250) },
        });
        Assert.True(o.RedactPaths);
        Assert.Equal(777, o.MaxCharactersFromEntities);
        Assert.Equal(TimeSpan.FromMilliseconds(250), o.RegexMatchTimeout);
        var none = SchemaSecurityOptions.From(new SecurityPolicy { Limits = new SecurityLimits { MaxEntityCharacters = null } });
        Assert.Equal(0, none.MaxCharactersFromEntities);   // unlimited
        Assert.False(none.RedactPaths);
        Assert.Null(none.RegexMatchTimeout);
    }

    [Fact]
    public void Restricted_Preset()
    {
        var o = SchemaSecurityOptions.From(SecurityPolicy.Restricted);
        Assert.Equal(DtdMode.InternalSubset, o.Dtd);
        Assert.Equal(FileAccessMode.BaseRelative, o.FileAccess);
        Assert.Empty(o.AllowedDirectories);
        Assert.False(o.AllowNetwork);
        Assert.Empty(o.AllowedHosts);
        Assert.True(o.RedactPaths);
        Assert.Equal(1_000_000, o.MaxCharactersFromEntities);
        Assert.Equal(TimeSpan.FromSeconds(2), o.RegexMatchTimeout);
    }

    [Fact]
    public void Permissive_Preset_IsTheSchemaPermissivePreset()
    {
        var o = SchemaSecurityOptions.From(SecurityPolicy.Permissive);
        var p = SchemaSecurityOptions.Permissive;
        Assert.Equal(p.Dtd, o.Dtd);   // ExternalSubset becomes InternalSubset
        Assert.Equal(p.FileAccess, o.FileAccess);
        Assert.Equal(p.AllowNetwork, o.AllowNetwork);
        Assert.Equal(p.RedactPaths, o.RedactPaths);
        Assert.Equal(p.MaxCharactersFromEntities, o.MaxCharactersFromEntities);
        Assert.Equal(p.RegexMatchTimeout, o.RegexMatchTimeout);
    }

    [Fact]
    public void Legacy_Preset()
    {
        var o = SchemaSecurityOptions.From(SecurityPolicy.Legacy);
        Assert.Equal(DtdMode.InternalSubset, o.Dtd);
        Assert.Equal(FileAccessMode.BaseRelative, o.FileAccess);
        Assert.False(o.AllowNetwork);
        Assert.False(o.RedactPaths);
        Assert.Equal(1_000_000, o.MaxCharactersFromEntities);
        Assert.Null(o.RegexMatchTimeout);
    }

    [Fact]
    public void Result_IsIndependentOfThePolicy_AndNullIsRefused()
    {
        var policy = new SecurityPolicy { Read = new UriPolicy { BaseDirectories = ["/a"] } };
        var o = SchemaSecurityOptions.From(policy);
        o.AllowedDirectories.Add("/b");
        Assert.Equal(["/a"], policy.Read.BaseDirectories);
        Assert.Throws<ArgumentNullException>(() => SchemaSecurityOptions.From(null!));
    }

    [Fact]
    public void Unmapped_Facets_DoNotChangeTheResult()
    {
        var plain = SchemaSecurityOptions.From(SecurityPolicy.Restricted);
        var more = SchemaSecurityOptions.From(SecurityPolicy.Restricted with
        {
            Write = new UriPolicy { Files = FileAccessMode.Unrestricted },
            Features = SecurityFeatures.DynamicEvaluation,
            Limits = SecurityPolicy.Restricted.Limits with { MaxSteps = 1, MaxNodes = 1, MaxDocumentBytes = 1 },
        });
        Assert.Equal(plain.Dtd, more.Dtd);
        Assert.Equal(plain.FileAccess, more.FileAccess);
        Assert.Equal(plain.AllowNetwork, more.AllowNetwork);
        Assert.Equal(plain.MaxCharactersFromEntities, more.MaxCharactersFromEntities);
    }
}
