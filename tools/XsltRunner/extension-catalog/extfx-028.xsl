<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:fx="urn:xslt-runner:ext-fixtures" exclude-result-prefixes="fx">
  <xsl:template name="xsl:initial-template">
    <xsl:source-document href="weights.xml" streamable="yes">
      <out><xsl:value-of select="fx:sum-weights(/root/rec/b)"/></out>
    </xsl:source-document>
  </xsl:template>
</xsl:stylesheet>
