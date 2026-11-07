<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:xs="http://www.w3.org/2001/XMLSchema">
  <xsl:output method="xml" omit-xml-declaration="yes"/>
  <xsl:mode use-accumulators="bal"/>
  <xsl:accumulator name="bal" as="xs:decimal" initial-value="0">
    <xsl:accumulator-rule match="tx" phase="end" select="$value + xs:decimal(@amt)"/>
  </xsl:accumulator>
  <xsl:template match="/ledger">
    <lines start="{accumulator-before('bal')}" end="{accumulator-after('bal')}">
      <xsl:apply-templates select="tx"/>
    </lines>
  </xsl:template>
  <xsl:template match="tx">
    <line before="{accumulator-before('bal')}" after="{accumulator-after('bal')}"/>
  </xsl:template>
</xsl:stylesheet>