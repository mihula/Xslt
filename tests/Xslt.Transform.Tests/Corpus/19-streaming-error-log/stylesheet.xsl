<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:output method="xml" omit-xml-declaration="yes"/>
  <xsl:mode name="s" streamable="yes"/>
  <xsl:template name="main">
    <errors>
      <xsl:source-document href="log.xml" streamable="yes">
        <xsl:apply-templates select="log/entry" mode="s"/>
      </xsl:source-document>
    </errors>
  </xsl:template>
  <xsl:template match="entry[@level = 'ERROR']" mode="s"><err><xsl:value-of select="msg"/></err></xsl:template>
  <xsl:template match="entry" mode="s"/>
</xsl:stylesheet>