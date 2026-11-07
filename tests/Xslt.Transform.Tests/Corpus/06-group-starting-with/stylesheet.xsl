<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:output method="xml" omit-xml-declaration="yes"/>
  <xsl:template match="/doc">
    <doc>
      <xsl:for-each-group select="*" group-starting-with="h">
        <xsl:choose>
          <xsl:when test="self::h"><section title="{.}"><xsl:copy-of select="current-group()[position() gt 1]"/></section></xsl:when>
          <xsl:otherwise><front><xsl:copy-of select="current-group()"/></front></xsl:otherwise>
        </xsl:choose>
      </xsl:for-each-group>
    </doc>
  </xsl:template>
</xsl:stylesheet>