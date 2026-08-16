<xsl:stylesheet version="2.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:fx="urn:xslt-runner:ext-fixtures" exclude-result-prefixes="fx">
  
  <xsl:template match="/">
    <out><xsl:value-of select="fx:join(('a','b','c')), fx:join(('a','b','c'), '-')"/></out>
  </xsl:template>
</xsl:stylesheet>
