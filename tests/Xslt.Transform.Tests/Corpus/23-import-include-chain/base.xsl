<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:include href="common.xsl"/>
  <xsl:template match="item"><b><xsl:call-template name="label"/><xsl:value-of select="."/></b></xsl:template>
</xsl:stylesheet>