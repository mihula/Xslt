<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:xs="http://www.w3.org/2001/XMLSchema" xpath-default-namespace="http://www.w3.org/2005/Atom" exclude-result-prefixes="xs">
  <xsl:output method="html" html-version="5" include-content-type="no"/>
  <xsl:template match="/feed">
    <html>
      <head><title><xsl:value-of select="title"/></title></head>
      <body>
        <h1><xsl:value-of select="title"/></h1>
        <ul>
          <xsl:for-each select="entry">
            <xsl:sort select="xs:dateTime(updated)" order="descending"/>
            <li><a href="{link/@href}"><xsl:value-of select="title"/></a><xsl:text> (</xsl:text><xsl:value-of select="format-dateTime(xs:dateTime(updated), '[Y0001]-[M01]-[D01]')"/><xsl:text>)</xsl:text><xsl:if test="summary"> - <xsl:value-of select="summary"/></xsl:if></li>
          </xsl:for-each>
        </ul>
      </body>
    </html>
  </xsl:template>
</xsl:stylesheet>