<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:output method="xml" omit-xml-declaration="yes"/>
  <xsl:output name="chapter" method="xml" omit-xml-declaration="yes"/>
  <xsl:template match="/book">
    <toc>
      <xsl:for-each select="chapter">
        <entry href="out/ch-{@n}.xml"><xsl:value-of select="title"/></entry>
        <xsl:result-document href="out/ch-{@n}.xml" format="chapter">
          <html><h1><xsl:value-of select="title"/></h1><xsl:copy-of select="p"/></html>
        </xsl:result-document>
      </xsl:for-each>
    </toc>
  </xsl:template>
</xsl:stylesheet>