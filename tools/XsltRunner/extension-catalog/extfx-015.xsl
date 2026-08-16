<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:fx="urn:xslt-runner:ext-fixtures" xmlns:err="http://www.w3.org/2005/xqt-errors" exclude-result-prefixes="fx err">
  
  <xsl:template match="/">
    <out><xsl:try><xsl:value-of select="fx:fail('secret-detail')"/><xsl:catch><xsl:value-of select="contains($err:description, 'secret-detail')"/></xsl:catch></xsl:try></out>
  </xsl:template>
</xsl:stylesheet>
