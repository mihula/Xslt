<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:output method="xml" omit-xml-declaration="yes"/>
  <xsl:mode streamable="yes"/>
  <xsl:template match="/list"><out><xsl:apply-templates select="e"/></out></xsl:template>
  <xsl:template match="e"><e pos="{count(preceding-sibling::e) + 1}"/></xsl:template>
</xsl:stylesheet>