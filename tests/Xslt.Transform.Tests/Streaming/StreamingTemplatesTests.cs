using Xunit;
using Xslt.XPath.Security;

namespace Xslt.Transform.Tests.Streaming;

/// <summary>T4: shape 3 (<c>apply-templates</c> into a streamable mode from a streamed document): plan building, refusals and identical results streamed vs in memory.</summary>
public class StreamingTemplatesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "strmtpl-" + Guid.NewGuid().ToString("N")[..8]);

    public StreamingTemplatesTests() => Directory.CreateDirectory(_dir);

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private const string Doc =
        "<root lang='en'>\n  <rec id='1' k='a'><a>x</a><b>10</b></rec>\n  <rec id='2'><a>y</a><b>20.5</b></rec>\n  <rec id='3' k='a'><a>z</a><b>30</b><n><m>deep</m><m>deeper</m></n></rec>\n  <other id='9'>text</other>\n</root>";

    private const string Mode = "<xsl:mode name='m' streamable='yes'/>";

    private static string Sheet(string rules, string select = "root/*", string top = Mode, string call = "") =>
        "<xsl:stylesheet version='3.0' xmlns:xsl='http://www.w3.org/1999/XSL/Transform' xmlns:xs='http://www.w3.org/2001/XMLSchema'>" + top +
        "<xsl:param name='src'/><xsl:template name='xsl:initial-template'><xsl:source-document href='{$src}' streamable='yes'><out>" +
        (call.Length > 0 ? call : $"<xsl:apply-templates select='{select}' mode='m'/>") + "</out></xsl:source-document></xsl:template>" + rules + "</xsl:stylesheet>";

    private (string Out, XsltStreamingStats Stats) Run(string sheet, bool streaming)
    {
        var path = Path.Combine(_dir, "in.xml");
        File.WriteAllText(path, Doc);
        var exe = T.Compile(sheet, new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30, StreamingExecution = streaming, Security = SecurityPolicyBuilder.Permissive });
        var t = exe.CreateTransformation();
        t.Security = SecurityPolicyBuilder.Permissive;
        t.Parameters[new Xslt.XPath.Xdm.QName("", "src")] = Xslt.XPath.Xdm.XsString.Of(new Uri(path).AbsoluteUri);
        var r = t.Transform();
        return (r.Serialize(r.Serialization with { OmitXmlDeclaration = true }), t.StreamingStats);
    }

    private XsltStreamingStats Same(string sheet)
    {
        var mem = Run(sheet, false);
        var str = Run(sheet, true);
        Assert.Equal(mem.Out, str.Out);
        Assert.False(mem.Stats.Streamed);
        return str.Stats;
    }

    [Theory]
    [InlineData("<xsl:template match='rec' mode='m'><row id='{@id}' n='{position()}'><xsl:value-of select='b'/></row></xsl:template>")]
    [InlineData("<xsl:template match='rec' mode='m'><row><xsl:copy-of select='.'/></row></xsl:template>")]
    [InlineData("<xsl:template match='rec[@k]' mode='m' priority='2'><k><xsl:value-of select='a'/></k></xsl:template><xsl:template match='rec' mode='m'><r/></xsl:template>")]
    [InlineData("<xsl:template match='rec' mode='m'><r anc='{count(ancestor::*)}' l='{../@lang}'><xsl:apply-templates select='*' mode='m'/></r></xsl:template><xsl:template match='a|b|n' mode='m'><x><xsl:value-of select='.'/></x></xsl:template>")]
    [InlineData("<xsl:template match='rec' mode='m'><r><xsl:apply-templates mode='m'/></r></xsl:template><xsl:template match='n/m' mode='m'><mm><xsl:value-of select='position()'/></mm></xsl:template>")]
    public void Rules_AreStreamedAndIdentical(string rules)
    {
        var stats = Same(Sheet(rules));
        Assert.True(stats.Streamed, string.Join(",", stats.RefusedReasons.Keys));
        Assert.Null(stats.RefusedReason);
    }

    [Fact]
    public void BuiltInRulesRunOnWindowsWithNoMatchingRule()
    {
        // 'other' and 'rec' have no rule: the built-in text-only-copy runs on the window and reaches the rule for 'a'
        var stats = Same(Sheet("<xsl:template match='a' mode='m'><A><xsl:value-of select='.'/></A></xsl:template>"));
        Assert.True(stats.Streamed, string.Join(",", stats.RefusedReasons.Keys));
    }

    [Fact]
    public void ShallowCopyModeIsStreamed()
    {
        var stats = Same(Sheet("<xsl:template match='b' mode='m'><B/></xsl:template>", top: "<xsl:mode name='m' streamable='yes' on-no-match='shallow-copy'/>"));
        Assert.True(stats.Streamed, string.Join(",", stats.RefusedReasons.Keys));
    }

    [Theory]
    [InlineData("<xsl:template match='rec[1]' mode='m'><r/></xsl:template>", "rule-pattern-predicate")]
    [InlineData("<xsl:template match='rec' mode='m'><r><xsl:value-of select='last()'/></r></xsl:template>", "window-body:last(")]
    [InlineData("<xsl:template match='rec' mode='m'><r><xsl:call-template name='c'/></r></xsl:template><xsl:template name='c'><c/></xsl:template>", "window-body:xsl:call-template")]
    public void UnsafeRules_AreRefusedAndRunInMemory(string rules, string reason)
    {
        var stats = Same(Sheet(rules));
        Assert.False(stats.Streamed);
        Assert.True(stats.RefusedReason == reason || stats.RefusedReason == "rule-not-accepted", stats.RefusedReason);
    }

    [Fact]
    public void ParamsAndSortOnTheStreamedApply_AreRefused()
    {
        const string rule = "<xsl:template match='rec' mode='m'><r/></xsl:template>";
        var withParam = Same(Sheet(rule, call: "<xsl:apply-templates select='root/rec' mode='m'><xsl:with-param name='p' select='1'/></xsl:apply-templates>"));
        Assert.Equal("apply-templates-params-or-sort", withParam.RefusedReason);
        var current = Same(Sheet(rule, call: "<xsl:apply-templates select='root/rec' mode='#current'/>"));
        Assert.Equal("apply-templates-current-mode", current.RefusedReason);
    }

    [Fact]
    public void InnerApplyToOtherMode_OrUpward_IsRefused()
    {
        var other = Same(Sheet("<xsl:template match='rec' mode='m'><xsl:apply-templates select='*' mode='o'/></xsl:template>"));
        Assert.False(other.Streamed);
        var up = Same(Sheet("<xsl:template match='b' mode='m'/><xsl:template match='rec' mode='m'><xsl:apply-templates select='../other' mode='m'/></xsl:template>"));
        Assert.False(up.Streamed);
    }

    [Theory]
    [InlineData("<r><xsl:value-of select='root/rec/a' separator='-'/></r>")]
    [InlineData("<r><xsl:value-of select='string-join(root/rec/a, \"|\")'/></r>")]
    [InlineData("<r><xsl:value-of select='string-join(root/rec/@id)'/></r>")]
    [InlineData("<r><xsl:value-of select='boolean(root/rec)'/></r>")]
    [InlineData("<r><xsl:value-of select='round(sum(root/rec/b))'/></r>")]
    [InlineData("<r><xsl:value-of select='round(avg(root/rec/b))'/></r>")]
    [InlineData("<r><xsl:value-of select='string(count(root/rec[@k]))'/></r>")]
    [InlineData("<r><xsl:value-of select='not(exists(root/rec))'/></r>")]
    [InlineData("<r><xsl:sequence select='sum(root/rec/b)'/></r>")]
    [InlineData("<r><xsl:sequence select='root/rec'/></r>")]
    [InlineData("<r><xsl:sequence select='root/rec[@k]'/></r>")]
    public void ExpressionForms_AreStreamedAndIdentical(string body)
    {
        var sheet = "<xsl:stylesheet version='3.0' xmlns:xsl='http://www.w3.org/1999/XSL/Transform'><xsl:param name='src'/><xsl:template name='xsl:initial-template'>" +
                    $"<xsl:source-document href='{{$src}}' streamable='yes'>{body}</xsl:source-document></xsl:template></xsl:stylesheet>";
        var stats = Same(sheet);
        Assert.True(stats.Streamed, string.Join(",", stats.RefusedReasons.Keys));
    }

    [Fact]
    public void NonStreamableModeIsRefusedByTheAnalysisMap()
    {
        var stats = Same(Sheet("<xsl:template match='rec' mode='m'><r/></xsl:template>", top: ""));
        Assert.False(stats.Streamed);
    }
}
