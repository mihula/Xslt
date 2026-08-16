<xsl:stylesheet version="2.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:fx="urn:xslt-runner:ext-fixtures" exclude-result-prefixes="fx">
  
  <xsl:template match="/">
    <out><a xsl:use-when="fx:slug('A B') = 'a-b'"/><b xsl:use-when="fx:slug('A B') = 'x'"/></out>
  </xsl:template>
</xsl:stylesheet>
