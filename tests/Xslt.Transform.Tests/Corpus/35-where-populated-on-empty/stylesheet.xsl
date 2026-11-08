<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:output method="xml" omit-xml-declaration="yes"/>
  <xsl:template match="/doc"><doc><xsl:apply-templates select="sec"/></doc></xsl:template>
  <xsl:template match="sec">
    <sec>
      <xsl:where-populated><ul><xsl:apply-templates select="item[@ok]"/></ul></xsl:where-populated>
      <xsl:on-empty><p>none</p></xsl:on-empty>
    </sec>
  </xsl:template>
  <xsl:template match="item"><li><xsl:value-of select="."/></li></xsl:template>
</xsl:stylesheet>