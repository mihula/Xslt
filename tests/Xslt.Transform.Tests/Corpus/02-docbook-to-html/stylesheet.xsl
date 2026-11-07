<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:output method="html" html-version="5" include-content-type="no"/>
  <xsl:key name="sect" match="sect1" use="@id"/>
  <xsl:template match="/article">
    <html>
      <head><title><xsl:value-of select="title"/></title></head>
      <body><h1><xsl:value-of select="title"/></h1><xsl:apply-templates select="sect1"/></body>
    </html>
  </xsl:template>
  <xsl:template match="sect1">
    <div id="{@id}"><h2><xsl:value-of select="title"/></h2><xsl:apply-templates select="* except title"/></div>
  </xsl:template>
  <xsl:template match="para"><p><xsl:apply-templates/></p></xsl:template>
  <xsl:template match="emphasis"><em><xsl:apply-templates/></em></xsl:template>
  <xsl:template match="code"><code><xsl:apply-templates/></code></xsl:template>
  <xsl:template match="itemizedlist"><ul><xsl:apply-templates/></ul></xsl:template>
  <xsl:template match="listitem"><li><xsl:apply-templates select="para/node()"/></li></xsl:template>
  <xsl:template match="xref"><a href="#{@linkend}"><xsl:value-of select="key('sect', @linkend)/title"/></a></xsl:template>
</xsl:stylesheet>