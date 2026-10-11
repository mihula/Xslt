using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Streaming.Analysis;
using Xslt.Transform.Streaming.Execution;
using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Extensions;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xunit;
using Xslt.XPath.Security;

namespace Xslt.Transform.Tests.Streaming;

/// <summary>
/// Package EX5: the declared <see cref="ExtensionStreamability"/> of host functions in the streamability analysis (Unknown by default, Motionless like an
/// absorbing built-in), the registration check, the executor guard, and "nothing changes" for the default path. The XSLT call path itself belongs to EX3;
/// until it is on main the analyzer is driven directly with a compile context that carries the set, like the function call rule tests.
/// </summary>
public class ExtensionStreamabilityTests
{
    private const string Ns = "urn:acme:fn";
    private static readonly PostureSweep Striding = new(Posture.Striding, Sweep.Motionless);
    private static readonly PostureSweep StridingConsuming = new(Posture.Striding, Sweep.Consuming);
    private static readonly PostureSweep GM = PostureSweep.GroundedMotionless;
    private static readonly PostureSweep GC = PostureSweep.GroundedConsuming;

    private static ExtensionFunctionSet Set() => new ExtensionFunctionSetBuilder()
        .Function(Ns, "plain", (string s) => s)
        .Function(Ns, "pure", (string s) => s, o => o.Streamability(ExtensionStreamability.Motionless))
        .Function(Ns, "pure2", (string a, double b) => a + b, o => o.Streamability(ExtensionStreamability.Motionless))
        .Function(Ns, "zero", () => 1, o => o.Streamability(ExtensionStreamability.Motionless))
        .Function(Ns, "focus", (ExtensionContext c, string s) => s, o => o.Streamability(ExtensionStreamability.Motionless))
        .Build();

    private static Env NewEnv(ExtensionFunctionSet? set) =>
        new(new CompileContext(new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30, ExtensionFunctions = set }), new ViolationList());

    private static PostureSweep Apply(ExtensionFunctionSet? set, string xpath, Focus focus, params PostureSweep[] args)
    {
        var ns = new StaticNamespaces().Add("a", Ns);
        var call = Assert.IsType<FunctionCall>(XPathParser.Parse(xpath, ns, version: XPathLanguageVersion.XPath31));
        return new PostureSweepAnalyzer().ApplyFunctionCall(call, args, focus, NewEnv(set));
    }

    private static readonly Focus StridingFocus = Focus.Striding(UType.Element);

    [Fact]
    public void Default_IsUnclassified_AndUnknown()
    {
        var set = Set();
        Assert.True(set.TryGetDescriptor(new QName(Ns, "plain"), 1, out var d));
        Assert.Equal(ExtensionStreamability.Unclassified, d.Streamability);
        Assert.True(Apply(set, "a:plain(x)", StridingFocus, Striding).IsUnknown);
        Assert.True(Apply(set, "a:plain(x)", StridingFocus, GM).IsUnknown);
    }

    [Fact]
    public void NoSetRegistered_StaysUnknown() =>
        Assert.True(Apply(null, "a:pure(x)", StridingFocus, Striding).IsUnknown);

    [Fact]
    public void UnknownCallNeverProducesAViolation() =>
        Assert.True(Apply(Set(), "a:plain(x)", StridingFocus, StridingConsuming).IsStreamable);

    [Fact]
    public void Motionless_GroundedArgument_IsGroundedMotionless() =>
        Assert.Equal(GM, Apply(Set(), "a:pure(x)", StridingFocus, GM));

    [Fact]
    public void Motionless_StreamedNodeArgument_IsAbsorbed_LikeABuiltIn()
    {
        var set = Set();
        var r = Apply(set, "a:pure(x)", StridingFocus, StridingConsuming);
        Assert.Equal(GC, r);
        Assert.Equal(Apply(null, "string(x)", StridingFocus, StridingConsuming), r);   // the same as string(x)
    }

    [Fact]
    public void Motionless_TwoConsumingStreamedArguments_AreNotStreamable() =>
        Assert.True(Apply(Set(), "a:pure2(x, y)", StridingFocus, StridingConsuming, StridingConsuming).IsViolation);

    [Fact]
    public void Motionless_NoArguments_IsGroundedMotionless() =>
        Assert.Equal(GM, Apply(Set(), "a:zero()", StridingFocus));

    [Fact]
    public void Motionless_FocusUsingFunction_OnlyClassifiedOverAGroundedFocus()
    {
        var set = Set();
        Assert.True(Apply(set, "a:focus(x)", StridingFocus, GM).IsUnknown);
        Assert.Equal(GM, Apply(set, "a:focus(x)", Focus.Grounded, GM));
    }

    [Fact]
    public void StylesheetFunctionOfTheSameNameStillWinsOverTheSet()
    {
        // A name that is not in the set stays Unknown, whatever else the set declares.
        Assert.True(Apply(Set(), "a:other(x)", StridingFocus, GM).IsUnknown);
        Assert.True(Apply(Set(), "a:pure(x, y)", StridingFocus, GM, GM).IsUnknown);   // wrong arity: not registered
    }

    // ---- registration

    [Fact]
    public void Motionless_WithNodeOrItemParameter_IsRejectedAtBuild()
    {
        var b = new ExtensionFunctionSetBuilder().Function(Ns, "n", (IItem i) => 1, o => o.Streamability(ExtensionStreamability.Motionless));
        var ex = Assert.Throws<ExtensionRegistrationException>(() => b.Build());
        Assert.Equal(ExtensionErrorCodes.InvalidRegistration, ex.ErrorCode);
    }

    [Fact]
    public void Motionless_RawFunctionWithoutSignature_IsRejectedAtBuild()
    {
        var b = new ExtensionFunctionSetBuilder().RawFunction(Ns, "r", 1, 1, (_, a) => a[0], null, o => o.Streamability(ExtensionStreamability.Motionless));
        Assert.Throws<ExtensionRegistrationException>(() => b.Build());
    }

    [Fact]
    public void Motionless_IsShownInDescribe_AndUnclassifiedIsNot()
    {
        var text = Set().Describe();
        Assert.Contains("motionless", text.Split('\n').First(l => l.Contains("}pure(")));
        Assert.DoesNotContain("motionless", text.Split('\n').First(l => l.Contains("}plain(")));
    }

    // ---- executor guard and the default path

    [Fact]
    public void ExecutorGuard_RefusesExtensionCallsInAWindowBody()
    {
        var xsl = XNamespace.Get("http://www.w3.org/1999/XSL/Transform");
        foreach (var call in new[] { "a:pure(@id)", "Q{urn:acme:fn}pure(@id)" })
        {
            var el = XElement.Parse($"<xsl:for-each xmlns:xsl='{xsl}' xmlns:a='{Ns}' select='root/rec'><xsl:value-of select='{call}'/></xsl:for-each>");
            Assert.NotNull(WindowBody.Scan(el));
        }
    }

    [Fact]
    public void RegisteringASetDoesNotChangeStreamingExecution()
    {
        const string xsl = "<xsl:stylesheet version='3.0' xmlns:xsl='http://www.w3.org/1999/XSL/Transform'><xsl:param name='src'/><xsl:template name='xsl:initial-template'>" +
            "<xsl:source-document href='{$src}' streamable='yes'><r><xsl:value-of select='sum(root/rec/@id)'/></r></xsl:source-document></xsl:template></xsl:stylesheet>";
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ex5-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            var path = System.IO.Path.Combine(dir, "in.xml");
            File.WriteAllText(path, "<root><rec id='1'/><rec id='2'/></root>");
            string Run(ExtensionFunctionSet? set, bool streaming, out bool streamed)
            {
                var exe = T.Compile(xsl, new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30, StreamingExecution = streaming, StreamabilityAnalysis = streaming, ExtensionFunctions = set, Security = SecurityPolicyBuilder.Permissive });
                var t = exe.CreateTransformation();
                t.Security = SecurityPolicyBuilder.Permissive;
                t.Parameters[new QName("", "src")] = XsString.Of(new Uri(path).AbsoluteUri);
                var r = t.Transform();
                streamed = t.StreamingStats.Streamed;
                return r.Serialize(r.Serialization with { OmitXmlDeclaration = true });
            }
            var mem = Run(null, false, out var s0);
            var plain = Run(null, true, out var s1);
            var withSet = Run(Set(), true, out var s2);
            Assert.False(s0);
            Assert.True(s1);
            Assert.True(s2);
            Assert.Equal(mem, plain);
            Assert.Equal(mem, withSet);
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }
}
