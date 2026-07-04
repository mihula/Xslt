namespace StreamBench;

/// <summary>One fixed stylesheet per streaming shape of docs/streaming-execution.md section 1. All run on the generated record document, which every
/// shape reads with <c>xsl:source-document</c> from the file URI passed as the stylesheet parameter <c>src</c> (no initial context item, so neither mode builds a tree up front).</summary>
public sealed record Shape(string Id, string Description, string Body);

public static class Shapes
{
    private const string Ns = "xmlns:xsl='http://www.w3.org/1999/XSL/Transform' xmlns:xs='http://www.w3.org/2001/XMLSchema'";
    private const string Open = "<xsl:source-document href='{$src}' streamable='yes'>";
    private const string Close = "</xsl:source-document>";

    public static readonly Shape[] All =
    [
        new("sum", "grounded-consuming body: sum over striding select",
            Initial($"{Open}<r><xsl:value-of select='sum(/root/rec/@id)'/></r>{Close}")),
        new("count", "grounded-consuming body: count of selected records",
            Initial($"{Open}<r><xsl:value-of select='count(/root/rec[@k])'/></r>{Close}")),
        new("copy-of", "copy-of of the selected records",
            Initial($"{Open}<out><xsl:copy-of select='/root/rec'/></out>{Close}")),
        new("for-each", "for-each over striding select, one row per record",
            Initial($"{Open}<out><xsl:for-each select='root/rec'><row id='{{@id}}'><xsl:value-of select='a'/></row></xsl:for-each></out>{Close}")),
        new("apply-templates", "apply-templates in a streamable mode",
            "<xsl:mode name='m' streamable='yes'/>" + Initial($"{Open}<out><xsl:apply-templates select='root/rec' mode='m'/></out>{Close}")
            + "<xsl:template match='rec' mode='m'><row id='{@id}'><xsl:value-of select='b'/></row></xsl:template>"),
        new("iterate", "iterate with a running total",
            Initial($"{Open}<xsl:iterate select='root/rec'><xsl:param name='t' select='0' as='xs:integer'/>"
            + "<xsl:on-completion><r><xsl:value-of select='$t'/></r></xsl:on-completion>"
            + $"<xsl:next-iteration><xsl:with-param name='t' select='$t + xs:integer(@id)'/></xsl:next-iteration></xsl:iterate>{Close}")),
    ];

    private static string Initial(string body) => $"<xsl:param name='src'/><xsl:template name='xsl:initial-template'>{body}</xsl:template>";

    public static string Stylesheet(Shape s) => $"<xsl:stylesheet version='3.0' {Ns} exclude-result-prefixes='xs'>{s.Body}</xsl:stylesheet>";
}
