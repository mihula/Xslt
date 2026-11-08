<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:xs="http://www.w3.org/2001/XMLSchema">
  <xsl:output method="text"/>
  <xsl:template name="fact">
    <xsl:param name="n" as="xs:integer"/>
    <xsl:choose>
      <xsl:when test="$n le 1"><xsl:sequence select="1"/></xsl:when>
      <xsl:otherwise>
        <xsl:variable name="r"><xsl:call-template name="fact"><xsl:with-param name="n" select="$n - 1"/></xsl:call-template></xsl:variable>
        <xsl:sequence select="$n * xs:integer($r)"/>
      </xsl:otherwise>
    </xsl:choose>
  </xsl:template>
  <xsl:template name="gcd">
    <xsl:param name="a" as="xs:integer"/>
    <xsl:param name="b" as="xs:integer"/>
    <xsl:choose>
      <xsl:when test="$b = 0"><xsl:value-of select="$a"/></xsl:when>
      <xsl:otherwise><xsl:call-template name="gcd"><xsl:with-param name="a" select="$b"/><xsl:with-param name="b" select="$a mod $b"/></xsl:call-template></xsl:otherwise>
    </xsl:choose>
  </xsl:template>
  <xsl:template name="reverse">
    <xsl:param name="s" as="xs:string"/>
    <xsl:if test="$s != ''">
      <xsl:call-template name="reverse"><xsl:with-param name="s" select="substring($s, 2)"/></xsl:call-template>
      <xsl:value-of select="substring($s, 1, 1)"/>
    </xsl:if>
  </xsl:template>
  <xsl:template name="sum-to">
    <xsl:param name="n" as="xs:integer"/>
    <xsl:param name="acc" as="xs:integer" select="0"/>
    <xsl:choose>
      <xsl:when test="$n = 0"><xsl:value-of select="$acc"/></xsl:when>
      <xsl:otherwise><xsl:call-template name="sum-to"><xsl:with-param name="n" select="$n - 1"/><xsl:with-param name="acc" select="$acc + $n"/></xsl:call-template></xsl:otherwise>
    </xsl:choose>
  </xsl:template>
  <xsl:template name="main">
    <xsl:text>10! = </xsl:text><xsl:call-template name="fact"><xsl:with-param name="n" select="10"/></xsl:call-template><xsl:text>&#10;</xsl:text>
    <xsl:text>gcd(48,18) = </xsl:text><xsl:call-template name="gcd"><xsl:with-param name="a" select="48"/><xsl:with-param name="b" select="18"/></xsl:call-template><xsl:text>&#10;</xsl:text>
    <xsl:text>reverse(stylesheet) = </xsl:text><xsl:call-template name="reverse"><xsl:with-param name="s" select="'stylesheet'"/></xsl:call-template><xsl:text>&#10;</xsl:text>
    <xsl:text>sum(1..1500) = </xsl:text><xsl:call-template name="sum-to"><xsl:with-param name="n" select="1500"/></xsl:call-template>
  </xsl:template>
</xsl:stylesheet>