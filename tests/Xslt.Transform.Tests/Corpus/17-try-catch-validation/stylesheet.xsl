<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns:err="http://www.w3.org/2005/xqt-errors" xmlns:app="urn:corpus:app">
  <xsl:output method="xml" omit-xml-declaration="yes"/>
  <xsl:template match="/vals">
    <out>
      <xsl:for-each select="v">
        <xsl:try>
          <n><xsl:value-of select="xs:integer(.)"/></n>
          <xsl:catch errors="err:FORG0001"><bad code="{local-name-from-QName($err:code)}" input="{.}"/></xsl:catch>
        </xsl:try>
      </xsl:for-each>
      <xsl:try>
        <xsl:sequence select="error(QName('urn:corpus:app', 'app:E01'), 'custom')"/>
        <xsl:catch errors="app:*"><custom msg="{$err:description}" code="{local-name-from-QName($err:code)}"/></xsl:catch>
        <xsl:catch><other/></xsl:catch>
      </xsl:try>
    </out>
  </xsl:template>
</xsl:stylesheet>