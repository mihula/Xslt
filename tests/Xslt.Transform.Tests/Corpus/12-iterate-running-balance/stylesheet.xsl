<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:xs="http://www.w3.org/2001/XMLSchema">
  <xsl:output method="xml" omit-xml-declaration="yes"/>
  <xsl:template match="/t">
    <running>
      <xsl:iterate select="e">
        <xsl:param name="bal" select="0"/>
        <xsl:choose>
          <xsl:when test="xs:integer(@v) lt 0"><stop at="{position()}" bal="{$bal}"/><xsl:break/></xsl:when>
          <xsl:otherwise>
            <step n="{position()}" bal="{$bal + @v}"/>
            <xsl:next-iteration><xsl:with-param name="bal" select="$bal + @v"/></xsl:next-iteration>
          </xsl:otherwise>
        </xsl:choose>
      </xsl:iterate>
      <xsl:iterate select="names/n">
        <xsl:param name="acc" select="()"/>
        <xsl:on-completion><joined><xsl:value-of select="$acc" separator="-"/></joined></xsl:on-completion>
        <xsl:next-iteration><xsl:with-param name="acc" select="$acc, string(.)"/></xsl:next-iteration>
      </xsl:iterate>
    </running>
  </xsl:template>
</xsl:stylesheet>