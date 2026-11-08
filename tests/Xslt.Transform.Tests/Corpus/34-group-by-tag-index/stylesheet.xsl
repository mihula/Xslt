<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:output method="xml" omit-xml-declaration="yes"/>
  <xsl:template match="/posts">
    <tags>
      <xsl:for-each-group select="post" group-by="tokenize(@tags)">
        <xsl:sort select="current-grouping-key()"/>
        <tag name="{current-grouping-key()}" posts="{current-group()/@id}"/>
      </xsl:for-each-group>
    </tags>
  </xsl:template>
</xsl:stylesheet>