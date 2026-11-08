<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:output method="xml" omit-xml-declaration="yes"/>
  <xsl:template match="@* | node()">
    <xsl:copy><xsl:apply-templates select="@* | node()"/></xsl:copy>
  </xsl:template>
  <xsl:template match="book[@draft = 'yes']"/>
  <xsl:template match="comment()" priority="1"/>
  <xsl:template match="price">
    <xsl:copy><xsl:attribute name="currency">EUR</xsl:attribute><xsl:apply-templates/></xsl:copy>
  </xsl:template>
</xsl:stylesheet>