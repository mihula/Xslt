<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" expand-text="yes">
  <xsl:output method="xml" omit-xml-declaration="yes"/>
  <xsl:template match="/u/n">
    <p id="{@born}">Hello {@first} {@last}, aged {2000 - @born} {{literal}} 2+2={2 + 2}; upper: {upper-case(@first)} <span xsl:expand-text="no">{raw}</span></p>
  </xsl:template>
</xsl:stylesheet>