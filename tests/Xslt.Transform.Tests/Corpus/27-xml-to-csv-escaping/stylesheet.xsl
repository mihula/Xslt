<xsl:stylesheet version="2.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:f="urn:corpus:csv" exclude-result-prefixes="f">
  <xsl:output method="text"/>
  <xsl:function name="f:csv" as="xs:string" xmlns:xs="http://www.w3.org/2001/XMLSchema">
    <xsl:param name="s" as="xs:string"/>
    <xsl:sequence select="if (matches($s, '[&quot;,]')) then concat('&quot;', replace($s, '&quot;', '&quot;&quot;'), '&quot;') else $s"/>
  </xsl:function>
  <xsl:template match="/people">
    <xsl:text>name,age&#10;</xsl:text>
    <xsl:for-each select="p">
      <xsl:value-of select="string-join((f:csv(string(@name)), f:csv(string(@age))), ',')"/>
      <xsl:text>&#10;</xsl:text>
    </xsl:for-each>
  </xsl:template>
</xsl:stylesheet>