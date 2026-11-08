<xsl:package xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:f="urn:corpus:fmt" name="urn:corpus:fmt" package-version="1.0" version="3.0">
  <xsl:function name="f:money" visibility="public">
    <xsl:param name="n"/>
    <xsl:sequence select="format-number($n, '#,##0.00') || ' EUR'"/>
  </xsl:function>
  <xsl:template name="banner" visibility="abstract"/>
  <xsl:template name="report" visibility="public">
    <xsl:call-template name="banner"/>
    <xsl:text>|</xsl:text>
    <xsl:value-of select="f:money(1234.5)"/>
  </xsl:template>
</xsl:package>