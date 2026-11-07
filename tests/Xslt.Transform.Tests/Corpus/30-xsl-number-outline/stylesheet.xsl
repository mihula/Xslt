<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:output method="text"/>
  <xsl:template match="/doc"><xsl:apply-templates select="section"/></xsl:template>
  <xsl:template match="section">
    <xsl:number level="multiple" count="section" format="1.1."/>
    <xsl:text> </xsl:text><xsl:value-of select="@title"/><xsl:text>&#10;</xsl:text>
    <xsl:apply-templates select="section"/>
  </xsl:template>
</xsl:stylesheet>