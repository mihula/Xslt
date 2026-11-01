<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:xs="http://www.w3.org/2001/XMLSchema">
  <xsl:output method="text"/>

  <!-- The host supplies the compiled schema (XsltCompilerOptions.SchemaSet): the source document is validated here and its totals are xs:decimal values, not text. -->
  <xsl:template match="/">
    <xsl:variable name="v" as="document-node(schema-element(orders))">
      <xsl:copy-of select="." validation="strict"/>
    </xsl:variable>
    <xsl:value-of select="'typed: ' || ($v/orders/order[1]/total/data() instance of xs:decimal) || ', sum: ' || sum($v/orders/order/total)"/>
  </xsl:template>
</xsl:stylesheet>
