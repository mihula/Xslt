<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns:map="http://www.w3.org/2005/xpath-functions/map" xmlns:array="http://www.w3.org/2005/xpath-functions/array">
  <xsl:output method="text"/>
  <xsl:param name="json" select="'[{&quot;n&quot;:&quot;x&quot;,&quot;v&quot;:3},{&quot;n&quot;:&quot;y&quot;,&quot;v&quot;:5},{&quot;n&quot;:&quot;x&quot;,&quot;v&quot;:4}]'"/>
  <xsl:template name="main">
    <xsl:variable name="records" select="parse-json($json)" as="array(map(xs:string, item()))"/>
    <xsl:variable name="sums" as="map(xs:string, xs:double)"
      select="fold-left($records?*, map{}, function($acc, $r) { map:put($acc, $r?n, ($acc($r?n), 0)[1] + $r?v) })"/>
    <xsl:for-each select="sort(map:keys($sums))">
      <xsl:value-of select="., $sums(.)" separator="="/><xsl:text>&#10;</xsl:text>
    </xsl:for-each>
    <xsl:variable name="m" as="map(*)">
      <xsl:map>
        <xsl:map-entry key="'size'" select="array:size($records)"/>
        <xsl:map-entry key="'first'" select="$records(1)?n"/>
        <xsl:map-entry key="'sorted'" select="array:sort($records, (), function($r) { -$r?v })"/>
      </xsl:map>
    </xsl:variable>
    <xsl:value-of select="$m?size, $m?first, array:size($m?sorted), $m?sorted(1)?n, $m?sorted(3)?v"/>
  </xsl:template>
</xsl:stylesheet>