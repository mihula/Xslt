<xsl:stylesheet version="2.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:fx="urn:xslt-runner:ext-fixtures" exclude-result-prefixes="fx">
  
  <xsl:template match="/">
    <out><xsl:for-each select="('a', 'b')"><xsl:value-of select="fx:focus()"/><xsl:text> </xsl:text></xsl:for-each></out>
  </xsl:template>
</xsl:stylesheet>
