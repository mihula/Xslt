<xsl:package name="urn:xslt-runner:ext-fixtures:lib" package-version="1.0" version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:fx="urn:xslt-runner:ext-fixtures" xmlns:lib="urn:xslt-runner:ext-fixtures:lib" exclude-result-prefixes="fx lib">
  <xsl:function name="lib:shout" visibility="public"><xsl:param name="s"/><xsl:sequence select="fx:slug($s) || '!'"/></xsl:function>
</xsl:package>
