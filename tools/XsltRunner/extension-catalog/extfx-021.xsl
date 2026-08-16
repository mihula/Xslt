<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:fx="urn:xslt-runner:ext-fixtures" xmlns:map="http://www.w3.org/2005/xpath-functions/map" exclude-result-prefixes="fx map">
  
  <xsl:template match="/">
    <out><xsl:variable name="m" select="fx:lengths(('a', 'bb', 'a'))"/><xsl:value-of select="map:size($m), $m?bb, $m?a"/></out>
  </xsl:template>
</xsl:stylesheet>
