<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:import href="base.xsl"/>
  <xsl:output method="xml" omit-xml-declaration="yes"/>
  <xsl:template match="/"><list><xsl:apply-templates select="//item"/></list></xsl:template>
  <xsl:template match="item"><li><xsl:apply-imports/></li></xsl:template>
  <xsl:template name="label"><xsl:text>M:</xsl:text></xsl:template>
</xsl:stylesheet>