<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:fx="urn:xslt-runner:ext-fixtures" exclude-result-prefixes="fx">
  
  <xsl:template match="/">
    <out><xsl:evaluate xpath="'Q{urn:xslt-runner:ext-fixtures}upper(&quot;abc&quot;)'"/></out>
  </xsl:template>
</xsl:stylesheet>
