<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:output method="xml" omit-xml-declaration="yes"/>
  <xsl:template match="/doc"><out><xsl:apply-templates><xsl:with-param name="lvl" select="3" tunnel="yes"/></xsl:apply-templates></out></xsl:template>
  <xsl:template match="wrap"><w><xsl:apply-templates/></w></xsl:template>
  <xsl:template match="item[@type = 'a']" priority="2"><A><xsl:next-match/></A></xsl:template>
  <xsl:template match="item">
    <xsl:param name="lvl" tunnel="yes" select="0"/>
    <item-out lvl="{$lvl}"><xsl:value-of select="."/></item-out>
  </xsl:template>
</xsl:stylesheet>