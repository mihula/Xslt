<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:xs="http://www.w3.org/2001/XMLSchema">
  <xsl:output method="text"/>
  <xsl:template name="sum-to">
    <xsl:param name="n" as="xs:integer"/>
    <xsl:param name="acc" as="xs:integer" select="0"/>
    <xsl:choose>
      <xsl:when test="$n = 0"><xsl:value-of select="$acc"/></xsl:when>
      <xsl:otherwise><xsl:call-template name="sum-to"><xsl:with-param name="n" select="$n - 1"/><xsl:with-param name="acc" select="$acc + $n"/></xsl:call-template></xsl:otherwise>
    </xsl:choose>
  </xsl:template>
  <xsl:template name="main"><xsl:call-template name="sum-to"><xsl:with-param name="n" select="5000"/></xsl:call-template></xsl:template>
</xsl:stylesheet>