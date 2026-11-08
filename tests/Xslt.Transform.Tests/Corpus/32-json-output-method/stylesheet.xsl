<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:output method="json"/>
  <xsl:template match="/items">
    <xsl:sequence select="map { 'items': array { for $i in item return map { 'id': xs:integer($i/@id) } } }" xmlns:xs="http://www.w3.org/2001/XMLSchema"/>
  </xsl:template>
</xsl:stylesheet>