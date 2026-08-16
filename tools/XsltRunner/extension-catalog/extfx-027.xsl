<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:fx="urn:xslt-runner:ext-fixtures" xmlns:xs="http://www.w3.org/2001/XMLSchema" exclude-result-prefixes="fx xs">
  <xsl:function name="fx:slug" as="xs:string" override-extension-function="no"><xsl:param name="s" as="xs:string"/><xsl:sequence select="'sheet'"/></xsl:function>
  <xsl:template match="/">
    <out><xsl:value-of select="fx:slug('A B')"/></out>
  </xsl:template>
</xsl:stylesheet>
