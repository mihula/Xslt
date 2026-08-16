<xsl:stylesheet version="2.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:fx="urn:xslt-runner:ext-fixtures" exclude-result-prefixes="fx">
  
  <xsl:template match="/">
    <out><a xsl:use-when="function-available('fx:slug', 1)"/><b xsl:use-when="function-available('fx:slug', 3)"/><c xsl:use-when="function-available('fx:nope')"/></out>
  </xsl:template>
</xsl:stylesheet>
