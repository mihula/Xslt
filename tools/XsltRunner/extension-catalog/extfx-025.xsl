<xsl:package name="urn:xslt-runner:ext-fixtures:main" package-version="1.0" version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:lib="urn:xslt-runner:ext-fixtures:lib" exclude-result-prefixes="lib">
  <xsl:use-package name="urn:xslt-runner:ext-fixtures:lib" package-version="1.0"/>
  <xsl:template name="main" visibility="public"><ok>pkg-<xsl:value-of select="lib:shout('X')"/></ok></xsl:template>
</xsl:package>
