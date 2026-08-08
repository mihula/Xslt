using Xslt.Transform;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Tests;

public class SecurityPolicyTests
{
    [Fact]
    public void Presets_HaveDistinctMeaning()
    {
        Assert.Equal(FileAccessMode.Unrestricted, SecurityPolicy.Permissive.Read.Files);
        Assert.Equal(FileAccessMode.BaseRelative, SecurityPolicy.Legacy.Read.Files);
        Assert.Equal(SecurityFeatures.None, SecurityPolicy.Restricted.Features);
        Assert.NotSame(SecurityPolicy.Legacy, SecurityPolicy.Restricted);
    }

    [Fact]
    public void PolicyIsImmutableWithCopy()
    {
        var p = SecurityPolicy.Restricted with { Dtd = DtdMode.Prohibit };
        Assert.Equal(DtdMode.Prohibit, p.Dtd);
        Assert.Equal(DtdMode.InternalSubset, SecurityPolicy.Restricted.Dtd);
    }

    [Fact]
    public void DynamicContext_SecurityIsNullByDefault()
    {
        var c = new DynamicContext(XdmTreeBuilder.Parse("<a/>").Root);
        Assert.Null(c.Security);
        c.Security = SecurityPolicy.Restricted;
        Assert.Same(SecurityPolicy.Restricted, c.Security);
    }

    [Fact]
    public void ErrorCodes_Family()
    {
        Assert.True(SecurityErrorCodes.IsSecurityCode("XSEC0006"));
        Assert.False(SecurityErrorCodes.IsSecurityCode("XEXT0001"));
        Assert.Equal("XSEC0005", SecurityPolicyException.FeatureDisabled("m").ErrorCode);
    }
}
