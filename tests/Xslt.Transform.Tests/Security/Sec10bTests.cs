using Xslt.Transform.Functions;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Security;

/// <summary>
/// SEC10b (docs/security-decision-brief.md step 10, RS-03): the policy-less fallback of <c>fn:transform</c> is no longer Legacy. A hook that is installed process-wide and meets an evaluation without a
/// policy uses the policy the host registered, else <c>Restricted</c> (the function is off). The tests use a hook on the context, not the process-wide registry, so they do not disturb each other.
/// </summary>
public sealed class Sec10bTests
{
    private static string CodeOf(DynamicContext ctx, string xpath)
    {
        try { XPathExpression.Compile(xpath, ctx.Static).Evaluate(ctx); return "NO-ERROR"; }
        catch (XPathDynamicException e) { return e.ErrorCode; }
    }

    private static DynamicContext Context(ITransformHook hook) => new((IItem?)null) { TransformHook = hook, Static = StaticContext.Default.WithLanguageVersion(XPathLanguageVersion.XPath31) };

    // an invalid options map reaches the options check only when the feature switch let the call through (the switch comes first)
    private const string Call = "transform(map { 'stylesheet-text': '<x/>' })";

    [Fact]
    public void HookWithoutRegisteredPolicy_OnAContextWithoutPolicy_IsRestricted_FnTransformIsOff()
    {
        Assert.Equal("XSEC0005", CodeOf(Context(new FnTransformHook(null)), Call));
    }

    [Fact]
    public void RegisteredPermissivePolicy_IsTheFallbackOfAContextWithoutPolicy()
    {
        Assert.NotEqual("XSEC0005", CodeOf(Context(new FnTransformHook(null, fallback: SecurityPolicy.Permissive)), Call));
        Assert.NotEqual("XSEC0005", CodeOf(Context(new FnTransformHook(null, fallback: SecurityPolicy.Legacy)), Call));
    }

    [Fact]
    public void RegisteredFallback_NeverWidensAPolicyTheContextCarries()
    {
        var ctx = Context(new FnTransformHook(null, fallback: SecurityPolicy.Permissive));
        ctx.Security = SecurityPolicy.Restricted;
        Assert.Equal("XSEC0005", CodeOf(ctx, Call));
    }

    [Fact]
    public void EntryPointDefaultState_IsNotAHostPolicy_SoItDoesNotSwitchFnTransformOnOrOff()
    {
        // the expression names doc(), so the entry point attaches the default access state; fn:transform still sees "no policy"
        var ctx = Context(new FnTransformHook(null, fallback: SecurityPolicy.Permissive));
        Assert.NotEqual("XSEC0005", CodeOf(ctx, "(doc-available('file:///nonexistent/a.xml'), " + Call + ")"));
        var off = Context(new FnTransformHook(null));
        Assert.Equal("XSEC0005", CodeOf(off, "(doc-available('file:///nonexistent/a.xml'), " + Call + ")"));
    }

    [Fact]
    public void XsltFnTransformRegister_RejectsANullPolicy() => Assert.Throws<ArgumentNullException>(() => XsltFnTransform.Register(null!));
}
