<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:output method="xml" omit-xml-declaration="yes"/>
  <xsl:template name="main">
    <merged>
      <xsl:merge>
        <xsl:merge-source name="a" select="doc('a.xml')/log/e"><xsl:merge-key select="@t"/></xsl:merge-source>
        <xsl:merge-source name="b" select="doc('b.xml')/log/e"><xsl:merge-key select="@t"/></xsl:merge-source>
        <xsl:merge-action>
          <group key="{current-merge-key()}" a="{count(current-merge-group('a'))}" b="{count(current-merge-group('b'))}"><xsl:value-of select="(current-merge-group('a'), current-merge-group('b'))/@m" separator=","/></group>
        </xsl:merge-action>
      </xsl:merge>
    </merged>
  </xsl:template>
</xsl:stylesheet>