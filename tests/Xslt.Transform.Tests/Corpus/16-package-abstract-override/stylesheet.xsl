<xsl:package xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:f="urn:corpus:fmt" name="urn:corpus:main" package-version="1.0" version="3.0">
  <xsl:output method="text"/>
  <xsl:use-package name="urn:corpus:fmt" package-version="1.*">
    <xsl:override>
      <xsl:template name="banner"><xsl:text>== Q4 ==</xsl:text></xsl:template>
    </xsl:override>
  </xsl:use-package>
  <xsl:template name="main" visibility="public">
    <xsl:call-template name="report"/>
    <xsl:text>|</xsl:text>
    <xsl:value-of select="f:money(0.5)"/>
  </xsl:template>
</xsl:package>