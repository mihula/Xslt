<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:output method="text"/>
  <xsl:template match="/people">
    <xsl:for-each select="p">
      <xsl:sort select="@d"/>
      <xsl:sort select="@s" data-type="number" order="descending"/>
      <xsl:sort select="@n"/>
      <xsl:value-of select="@d, @n, @s"/><xsl:text>&#10;</xsl:text>
    </xsl:for-each>
  </xsl:template>
</xsl:stylesheet>