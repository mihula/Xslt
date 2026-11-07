<xsl:stylesheet version="2.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns:f="urn:corpus:inv" exclude-result-prefixes="xs f">
  <xsl:output method="text"/>
  <xsl:function name="f:amount" as="xs:decimal">
    <xsl:param name="l" as="element(line)"/>
    <xsl:sequence select="xs:decimal($l/@qty) * xs:decimal($l/@price)"/>
  </xsl:function>
  <xsl:function name="f:money" as="xs:string">
    <xsl:param name="n" as="xs:decimal"/>
    <xsl:sequence select="format-number($n, '0.00')"/>
  </xsl:function>
  <xsl:template match="/invoice">
    <xsl:value-of select="concat('Invoice ', @no, ' of ', format-date(xs:date(@date), '[D] [MNn] [Y]', 'en', (), ()))"/>
    <xsl:text>&#10;</xsl:text>
    <xsl:for-each select="line">
      <xsl:value-of select="concat(@sku, ' x', @qty, ' @ ', f:money(xs:decimal(@price)), ' = ', f:money(f:amount(.)))"/>
      <xsl:text>&#10;</xsl:text>
    </xsl:for-each>
    <xsl:value-of select="concat('Total: ', f:money(sum(for $l in line return f:amount($l))))"/>
  </xsl:template>
</xsl:stylesheet>