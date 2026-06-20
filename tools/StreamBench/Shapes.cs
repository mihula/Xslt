namespace StreamBench;

/// <summary>One fixed stylesheet per streaming shape of docs/streaming-execution.md section 1. All run on the generated record document.</summary>
public sealed record Shape(string Id, string Description, string Body);

public static class Shapes
{
    private const string Ns = "xmlns:xsl='http://www.w3.org/1999/XSL/Transform' xmlns:xs='http://www.w3.org/2001/XMLSchema'";

    public static readonly Shape[] All =
    [
        new("sum", "grounded-consuming body: sum over striding select",
            "<xsl:template match='/'><r><xsl:value-of select='sum(/root/rec/@id)'/></r></xsl:template>"),
        new("count", "grounded-consuming body: count of selected records",
            "<xsl:template match='/'><r><xsl:value-of select='count(/root/rec[@k])'/></r></xsl:template>"),
        new("copy-of", "copy-of of the selected records",
            "<xsl:template match='/'><out><xsl:copy-of select='/root/rec'/></out></xsl:template>"),
        new("for-each", "for-each over striding select, one row per record",
            "<xsl:template match='/'><out><xsl:for-each select='root/rec'><row id='{@id}'><xsl:value-of select='a'/></row></xsl:for-each></out></xsl:template>"),
        new("apply-templates", "apply-templates in a streamable mode",
            "<xsl:mode name='m' streamable='yes'/><xsl:template match='/'><out><xsl:apply-templates select='root/rec' mode='m'/></out></xsl:template>"
            + "<xsl:template match='rec' mode='m'><row id='{@id}'><xsl:value-of select='b'/></row></xsl:template>"),
        new("iterate", "iterate with a running total",
            "<xsl:template match='/'><xsl:iterate select='root/rec'><xsl:param name='t' select='0' as='xs:integer'/>"
            + "<xsl:on-completion><r><xsl:value-of select='$t'/></r></xsl:on-completion>"
            + "<xsl:next-iteration><xsl:with-param name='t' select='$t + xs:integer(@id)'/></xsl:next-iteration></xsl:iterate></xsl:template>"),
    ];

    public static string Stylesheet(Shape s) => $"<xsl:stylesheet version='3.0' {Ns} exclude-result-prefixes='xs'>{s.Body}</xsl:stylesheet>";
}
