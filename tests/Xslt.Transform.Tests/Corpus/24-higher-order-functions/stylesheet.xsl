<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns:f="urn:corpus:hof" xmlns:fn="http://www.w3.org/2005/xpath-functions">
  <xsl:output method="text"/>
  <xsl:function name="f:compose" as="function(*)">
    <xsl:param name="g" as="function(*)"/>
    <xsl:param name="h" as="function(*)"/>
    <xsl:sequence select="function($x) { $g($h($x)) }"/>
  </xsl:function>
  <xsl:template name="main">
    <xsl:variable name="results" as="xs:string*" select="(
      string(fold-left(1 to 5, 0, function($a, $b) { $a + $b })),
      string-join(for-each(('a', 'b'), upper-case#1), ' '),
      string-join(filter(1 to 10, function($x) { $x mod 3 = 0 }) ! string(.), ' '),
      string-join(sort(('pear', 'fig', 'apple'), (), string-length#1), ' '),
      string(((1 to 4) ! (. * .)) => sum()),
      fold-right(('a', 'b', 'c'), '', function($x, $acc) { $acc || $x }),
      apply(concat#3, ['x', 'y', 'z']),
      string(function-lookup(xs:QName('fn:abs'), 1)(-3)),
      string((function($a) { function($b) { $a + $b } })(2)(3)),
      string-join(sort((3, 1, 2), (), function($x) { -$x }) ! string(.), ' '),
      f:compose(upper-case#1, f:compose(normalize-space#1, concat(?, ' tail')))('head'))"/>
    <xsl:value-of select="$results" separator="&#10;"/>
  </xsl:template>
</xsl:stylesheet>