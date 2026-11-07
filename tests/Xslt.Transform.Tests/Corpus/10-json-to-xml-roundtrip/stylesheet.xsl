<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:j="http://www.w3.org/2005/xpath-functions" exclude-result-prefixes="j">
  <xsl:output method="xml" omit-xml-declaration="yes"/>
  <xsl:param name="json" select="'{&quot;name&quot;:&quot;Ann&quot;,&quot;age&quot;:30,&quot;tags&quot;:[&quot;a&quot;,&quot;b&quot;],&quot;addr&quot;:null,&quot;ok&quot;:true}'"/>
  <xsl:template name="main">
    <xsl:variable name="x" select="json-to-xml($json)"/>
    <result>
      <person name="{$x/j:map/j:string[@key='name']}" age="{$x/j:map/j:number[@key='age']}" tags="{$x/j:map/j:array[@key='tags']/j:string}" addr-null="{exists($x/j:map/j:null[@key='addr'])}" ok="{$x/j:map/j:boolean[@key='ok']}"/>
      <json><xsl:value-of select="xml-to-json($x)"/></json>
    </result>
  </xsl:template>
</xsl:stylesheet>