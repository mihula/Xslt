<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns:f="urn:corpus:csv" xmlns:fn="http://www.w3.org/2005/xpath-functions" exclude-result-prefixes="xs f fn">
  <xsl:output method="xml" omit-xml-declaration="yes"/>
  <xsl:function name="f:fields" as="xs:string*">
    <xsl:param name="line" as="xs:string"/>
    <xsl:sequence select="for $m in analyze-string(concat($line, ','), '(&quot;[^&quot;]*&quot;|[^,]*),')/fn:match return replace(string($m/fn:group[@nr = 1]), '^&quot;(.*)&quot;$', '$1')"/>
  </xsl:function>
  <xsl:template name="main">
    <xsl:variable name="lines" select="tokenize(unparsed-text('data.csv'), '\r?\n')[normalize-space()]"/>
    <xsl:variable name="header" select="f:fields($lines[1])"/>
    <rows total="{sum(for $l in $lines[position() gt 1] return f:fields($l)[3][. ne ''] ! xs:decimal(.))}">
      <xsl:for-each select="$lines[position() gt 1]">
        <xsl:variable name="v" select="f:fields(.)"/>
        <row>
          <xsl:for-each select="1 to count($header)">
            <xsl:attribute name="{$header[current()]}" select="$v[current()]"/>
          </xsl:for-each>
        </row>
      </xsl:for-each>
    </rows>
  </xsl:template>
</xsl:stylesheet>