<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:axsl="urn:corpus:alias">
  <xsl:output method="xml" omit-xml-declaration="yes"/>
  <xsl:namespace-alias stylesheet-prefix="axsl" result-prefix="xsl"/>
  <xsl:template match="/rules">
    <axsl:stylesheet version="1.0">
      <xsl:for-each select="rule">
        <axsl:template match="{@match}"><xsl:element name="{@out}"/></axsl:template>
      </xsl:for-each>
    </axsl:stylesheet>
  </xsl:template>
</xsl:stylesheet>