<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:fx="urn:xslt-runner:ext-fixtures" xmlns:xs="http://www.w3.org/2001/XMLSchema" exclude-result-prefixes="fx xs">
  
  <xsl:template match="/">
    <out><xsl:value-of select="function-lookup(QName('urn:xslt-runner:ext-fixtures', 'slug'), 1)('A B'), fx:slug#1('C D'), function-arity(fx:slug#1), fx:slug#1 instance of function(xs:string) as xs:string"/></out>
  </xsl:template>
</xsl:stylesheet>
