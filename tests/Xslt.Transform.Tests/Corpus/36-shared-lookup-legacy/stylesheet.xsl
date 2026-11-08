<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:output method="xml" omit-xml-declaration="yes"/>
  <xsl:variable name="rates" select="document('../_shared/rates.xml')/rates"/>
  <xsl:template match="/prices">
    <eur><xsl:for-each select="p"><p cur="{@cur}" eur="{format-number(@amt div $rates/rate[@cur = current()/@cur]/@v, '0.00')}"/></xsl:for-each></eur>
  </xsl:template>
</xsl:stylesheet>