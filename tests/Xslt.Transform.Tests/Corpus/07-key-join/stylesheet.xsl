<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:output method="xml" omit-xml-declaration="yes"/>
  <xsl:key name="by-cust" match="o" use="@cust"/>
  <xsl:key name="cust" match="c" use="@id"/>
  <xsl:template match="/data">
    <result>
      <xsl:for-each select="customers/c">
        <xsl:variable name="os" select="key('by-cust', @id)"/>
        <customer name="{.}" orders="{count($os)}" sum="{sum($os/@total)}"/>
      </xsl:for-each>
      <xsl:for-each select="orders/o[empty(key('cust', @cust))]">
        <orphan order="{@id}"/>
      </xsl:for-each>
    </result>
  </xsl:template>
</xsl:stylesheet>