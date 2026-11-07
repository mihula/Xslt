<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:output method="xml" omit-xml-declaration="yes"/>
  <xsl:template name="main">
    <stats>
      <xsl:source-document href="prices.xml" streamable="yes">
        <xsl:fork>
          <xsl:sequence><count><xsl:value-of select="count(prices/p)"/></count></xsl:sequence>
          <xsl:sequence><sum><xsl:value-of select="sum(prices/p/@v)"/></sum></xsl:sequence>
          <xsl:sequence><max><xsl:value-of select="max(prices/p/@v ! xs:decimal(.))" xmlns:xs="http://www.w3.org/2001/XMLSchema"/></max></xsl:sequence>
        </xsl:fork>
      </xsl:source-document>
    </stats>
  </xsl:template>
</xsl:stylesheet>