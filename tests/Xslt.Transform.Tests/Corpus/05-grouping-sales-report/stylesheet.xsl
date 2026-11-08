<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:output method="xml" omit-xml-declaration="yes"/>
  <xsl:template match="/sales">
    <report>
      <xsl:for-each-group select="sale" group-by="@region">
        <xsl:sort select="current-grouping-key()"/>
        <region name="{current-grouping-key()}" total="{format-number(sum(current-group()/@amount), '0.00')}" count="{count(current-group())}">
          <xsl:for-each-group select="current-group()" group-by="@product">
            <xsl:sort select="current-grouping-key()"/>
            <product name="{current-grouping-key()}" total="{format-number(sum(current-group()/@amount), '0.00')}"/>
          </xsl:for-each-group>
        </region>
      </xsl:for-each-group>
    </report>
  </xsl:template>
</xsl:stylesheet>