<xsl:stylesheet version="2.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:fx="urn:xslt-runner:ext-fixtures" exclude-result-prefixes="fx">
  
  <xsl:template match="/">
    <out><xsl:value-of select="fx:round-to(2.675, 2), fx:round-to(-2.5, 0)"/></out>
  </xsl:template>
</xsl:stylesheet>
