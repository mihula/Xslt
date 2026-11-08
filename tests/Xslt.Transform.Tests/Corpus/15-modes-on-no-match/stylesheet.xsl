<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:err="http://www.w3.org/2005/xqt-errors">
  <xsl:output method="xml" omit-xml-declaration="yes"/>
  <xsl:mode name="sc" on-no-match="shallow-copy"/>
  <xsl:mode name="dc" on-no-match="deep-copy"/>
  <xsl:mode name="tc" on-no-match="text-only-copy"/>
  <xsl:mode name="ds" on-no-match="deep-skip"/>
  <xsl:mode name="f" on-no-match="fail"/>
  <xsl:template match="c" mode="sc"><C/></xsl:template>
  <xsl:template match="b" mode="ds"><got><xsl:value-of select="."/></got></xsl:template>
  <xsl:template match="/">
    <r>
      <shallow><xsl:apply-templates select="doc" mode="sc"/></shallow>
      <deep><xsl:apply-templates select="doc" mode="dc"/></deep>
      <text><xsl:apply-templates select="doc" mode="tc"/></text>
      <deepskip><xsl:apply-templates select="doc/node()" mode="ds"/></deepskip>
      <xsl:try>
        <xsl:apply-templates select="doc" mode="f"/>
        <xsl:catch><failed code="{local-name-from-QName($err:code)}"/></xsl:catch>
      </xsl:try>
    </r>
  </xsl:template>
</xsl:stylesheet>