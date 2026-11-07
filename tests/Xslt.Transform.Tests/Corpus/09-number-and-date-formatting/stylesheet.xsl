<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:xs="http://www.w3.org/2001/XMLSchema">
  <xsl:output method="text"/>
  <xsl:decimal-format name="eu" decimal-separator="," grouping-separator="."/>
  <xsl:template name="main">
    <xsl:variable name="lines" as="xs:string*" select="(
      format-number(1234567.891, '#,##0.00'),
      format-number(0.5, '0%'),
      format-number(-12.5, '#.0;(#.0)'),
      format-number(1234.5, '#.##0,00', 'eu'),
      format-number(xs:double('NaN'), '0.0'),
      format-integer(14, 'I'),
      format-integer(14, 'w'),
      format-integer(3, 'a'),
      format-integer(1234, '#,##0'),
      format-date(xs:date('2024-02-29'), '[FNn], [D1o] [MNn] [Y]', 'en', (), ()),
      format-time(xs:time('17:05:09'), '[h]:[m01] [P]', 'en', (), ()))"/>
    <xsl:value-of select="$lines" separator="&#10;"/>
    <xsl:text>&#10;</xsl:text>
    <xsl:number value="7" format="001"/><xsl:text>&#10;</xsl:text>
    <xsl:number value="28" format="A"/>
  </xsl:template>
</xsl:stylesheet>