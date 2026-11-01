<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:output method="text"/>

  <!-- The price list is outside the directory of this stylesheet and of the input: the default (Restricted) policy refuses it. -->
  <xsl:variable name="prices" select="doc('../lookup/prices.xml')"/>

  <xsl:template match="/orders">
    <xsl:for-each select="order">
      <xsl:variable name="price" select="$prices/prices/item[@sku = current()/@sku]/@price"/>
      <xsl:value-of select="concat(@sku, ': ', @qty, ' x ', $price, ' = ', format-number(@qty * $price, '0.00'), '&#10;')"/>
    </xsl:for-each>
    <xsl:value-of select="'total: ' || format-number(sum(for $o in order return $o/@qty * $prices/prices/item[@sku = $o/@sku]/@price), '0.00')"/>
  </xsl:template>
</xsl:stylesheet>
