<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns:c="urn:example:catalog"
                exclude-result-prefixes="xs c">
  <xsl:output method="text"/>

  <!-- The schema is in a directory next to the one of this stylesheet, not below it: under the default (Restricted) policy the import is refused (XSEC0001) until
       the host names that directory. Schema awareness itself is off until the host sets XsltCompilerOptions.EnableSchemaAwareness. -->
  <xsl:import-schema namespace="urn:example:catalog" schema-location="../schemas/catalog.xsd"/>

  <xsl:template match="/">
    <!-- strict validation of the source: an invalid document stops the run here -->
    <xsl:variable name="catalog" as="document-node(schema-element(c:catalog))">
      <xsl:copy-of select="." validation="strict"/>
    </xsl:variable>

    <xsl:for-each select="$catalog/c:catalog/c:item">
      <!-- typed values: the schema types, not text (an xs:decimal prints in its canonical form, 2.50 as 2.5) -->
      <xsl:value-of select="@sku || ': ' || c:quantity || ' x ' || c:price || ', price is ' || (if (c:price/data() instance of xs:decimal) then 'xs:decimal' else 'untyped')
                            || ', quantity is ' || (if (c:quantity/data() instance of xs:positiveInteger) then 'xs:positiveInteger' else 'untyped')
                            || ', added in ' || year-from-date(@added) || ' (' || (if (@added/data() instance of xs:date) then 'xs:date' else 'untyped') || ')&#10;'"/>
    </xsl:for-each>

    <!-- xsl:validate on a constructed element: the content is checked against the declaration of c:summary -->
    <xsl:variable name="summary" as="element(c:summary)">
      <xsl:validate validation="strict">
        <c:summary>
          <c:lines><xsl:value-of select="count($catalog/c:catalog/c:item)"/></c:lines>
          <c:total><xsl:value-of select="sum($catalog/c:catalog/c:item ! (c:price * c:quantity))"/></c:total>
        </c:summary>
      </xsl:validate>
    </xsl:variable>
    <xsl:value-of select="'lines: ' || $summary/c:lines || ', total: ' || format-number($summary/c:total, '0.00') || ' (' || ($summary/c:total/data() instance of xs:decimal) || ')'"/>
  </xsl:template>
</xsl:stylesheet>
