<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:output method="xml" omit-xml-declaration="yes"/>
  <xsl:template match="/doc"><doc><xsl:apply-templates select="t"/></doc></xsl:template>
  <xsl:template match="t">
    <p>
      <xsl:analyze-string select="." regex="\*([^*]+)\*|_([^_]+)_">
        <xsl:matching-substring>
          <xsl:choose>
            <xsl:when test="regex-group(1) != ''"><b><xsl:value-of select="regex-group(1)"/></b></xsl:when>
            <xsl:otherwise><i><xsl:value-of select="regex-group(2)"/></i></xsl:otherwise>
          </xsl:choose>
        </xsl:matching-substring>
        <xsl:non-matching-substring><xsl:value-of select="."/></xsl:non-matching-substring>
      </xsl:analyze-string>
    </p>
  </xsl:template>
</xsl:stylesheet>