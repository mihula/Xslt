using Xslt.Transform;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.XQuery.Tests;

/// <summary>
/// LIM4a (R3=B): every copy of an XSLT run sees the run's security state. A module that <c>fn:load-xquery-module</c> loads in such a context must still read only below the roots of the load,
/// whatever its <c>declare base-uri</c> says: the loader puts module code under the roots of the load when the context shows no state or only the state of an XSLT run.
/// (In a real XSLT run a module cannot reach the readers at all, the XSLT variants of <c>doc</c> and <c>json-doc</c> need the run's variables, XTDE1360; this test builds the context of a run by hand.)
/// </summary>
public sealed class Lim4aXsltModuleTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lim4a-" + Guid.NewGuid().ToString("N"));
    private readonly string _site, _secret;

    public Lim4aXsltModuleTests()
    {
        _site = Path.Combine(_root, "site");
        _secret = Path.Combine(_root, "secret");
        Directory.CreateDirectory(_site);
        Directory.CreateDirectory(_secret);
        File.WriteAllText(Path.Combine(_secret, "secret.xml"), "<d>TOP-SECRET-XML</d>");
        File.WriteAllText(Path.Combine(_secret, "secret.txt"), "TOP-SECRET-TEXT");
        string secretDir = new Uri(_secret + Path.DirectorySeparatorChar).AbsoluteUri;
        File.WriteAllText(Path.Combine(_site, "rebase.xqm"), $"module namespace m = 'urn:m'; declare base-uri '{secretDir}'; declare function m:f() {{ string(doc('secret.xml')) }}; declare function m:t() {{ unparsed-text('secret.txt') }};");
    }

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    private static readonly SecurityFeatures Dynamic = SecurityFeatures.FnTransform | SecurityFeatures.DynamicEvaluation | SecurityFeatures.LoadXQueryModule;

    public static IEnumerable<object[]> Policies() =>
    [
        ["legacy", SecurityPolicy.Legacy, true],
        ["restricted", SecurityPolicy.Restricted with { Features = Dynamic }, true],
        ["legacy+limits", SecurityPolicy.Legacy with { Limits = SecurityPolicy.Legacy.Limits with { MaxSequenceLength = 1_000_000 } }, true],
        ["permissive-base-relative", SecurityPolicy.Permissive with { Read = SecurityPolicy.Permissive.Read with { Files = FileAccessMode.BaseRelative } }, true],
        ["permissive", SecurityPolicy.Permissive, false],
    ];

    /// <summary>Gives a context what <c>XsltTransformation.RunCore</c> gives the global context of a run: the state of an XSLT run, flagged as such.</summary>
    private static void AsRunContext(DynamicContext ctx, SecurityPolicy policy) =>
        ctx.Host = HostServices.ForRun(null, new SecurityState(policy, xsltRun: true), RunLimits.For(policy.Limits, null));

    private string Run(string fn, SecurityPolicy policy)
    {
        var sc = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).BaseUri(new Uri(Path.Combine(_site, "main.xsl")).AbsoluteUri).Build();
        var ctx = new DynamicContext((IItem?)null) { Static = sc };
        AsRunContext(ctx, policy);
        ctx.XQueryLoader = new XQueryModuleHost(null, policy);   // LIM4b: the loader lives in the holder, so it is set after the holder of the run is installed (a replaced holder starts empty)
        string query = $"load-xquery-module('urn:m', map{{'location-hints': 'rebase.xqm'}})?functions?(QName('urn:m','{fn}'))?0()";
        try { return string.Join(" ", XPathExpression.Compile(query, sc).Evaluate(ctx).Select(i => i.StringValue)); }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    [Theory, MemberData(nameof(Policies))]
    public void ModuleLoadedUnderTheStateOfARun_CannotMoveItsRoots_WithDeclareBaseUri(string name, SecurityPolicy policy, bool denied)
    {
        Assert.Equal(denied ? "XSEC0001" : "TOP-SECRET-XML", Run("f", policy));
        Assert.Equal(denied ? "XSEC0001" : "TOP-SECRET-TEXT", Run("t", policy));
        _ = name;
    }
}
