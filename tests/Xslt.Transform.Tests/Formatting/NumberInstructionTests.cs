namespace Xslt.Transform.Tests.Formatting;

public class NumberInstructionTests
{
    private static string Num(string attrs, string xml = "<doc/>") => T.Do($"<xsl:number {attrs}/>", xml);

    // ---------------------------------------------------------------- format tokens

    [Theory]
    [InlineData("value='7'", "7")]
    [InlineData("value='0'", "0")]
    [InlineData("value='7' format='01'", "07")]
    [InlineData("value='7' format='001'", "007")]
    [InlineData("value='123' format='01'", "123")]
    [InlineData("value='7' format='a'", "g")]
    [InlineData("value='27' format='a'", "aa")]
    [InlineData("value='52' format='A'", "AZ")]
    [InlineData("value='0' format='a'", "0")]
    [InlineData("value='4' format='i'", "iv")]
    [InlineData("value='1999' format='I'", "MCMXCIX")]
    [InlineData("value='100000' format='i'", "100000")]
    [InlineData("value='5' format='(1) '", "(5) ")]
    [InlineData("value='5' format='[1]'", "[5]")]
    [InlineData("value='5' format='&#x0661;'", "٥")]
    [InlineData("value='3' format='&#x2460;'", "③")]
    [InlineData("value='0' format='&#x2460;'", "⓪")]
    [InlineData("value='21' format='&#x2460;'", "㉑")]
    [InlineData("value='60' format='&#x2460;'", "60")]
    [InlineData("value='2' format='&#x03b1;'", "β")]
    [InlineData("value='26' format='&#x03b1;'", "αα")]
    [InlineData("value='5' format='?'", "?5?")]
    [InlineData("value='5' format=''", "5")]
    [InlineData("value='5' format='x'", "5")]
    public void FormatTokens(string attrs, string expected) => Assert.Equal(expected, Num(attrs));

    [Theory]
    [InlineData("value='(5, 13, 7)' format='A-001(i)'", "E-013(vii)")]
    [InlineData("value='(1, 2, 3)' format='1.1.1'", "1.2.3")]
    [InlineData("value='(1, 2, 3)' format='1.1'", "1.2.3")]
    [InlineData("value='(1, 2, 3)' format='1-1'", "1-2-3")]
    [InlineData("value='(1, 2)' format='[1] '", "[1.2] ")]
    [InlineData("value='(1, 2, 3)' format='1'", "1.2.3")]
    [InlineData("value='()' format='(1)'", "()")]
    public void FormatSequences(string attrs, string expected) => Assert.Equal(expected, Num(attrs));

    [Theory]
    [InlineData("value='1234567' grouping-separator=',' grouping-size='3'", "1,234,567")]
    [InlineData("value='1234567' grouping-separator='.' grouping-size='2'", "1.23.45.67")]
    [InlineData("value='1234567' grouping-separator=','", "1234567")]
    [InlineData("value='1234567' grouping-size='3'", "1234567")]
    [InlineData("value='5' grouping-separator=',' grouping-size='3'", "5")]
    public void Grouping(string attrs, string expected) => Assert.Equal(expected, Num(attrs));

    [Theory]
    [InlineData("value='0' format='w'", "zero")]
    [InlineData("value='13' format='w'", "thirteen")]
    [InlineData("value='21' format='Ww'", "Twenty One")]
    [InlineData("value='101' format='W'", "ONE HUNDRED AND ONE")]
    [InlineData("value='1990' format='w'", "one thousand nine hundred and ninety")]
    [InlineData("value='2000' format='w'", "two thousand")]
    [InlineData("value='1001' format='w'", "one thousand and one")]
    [InlineData("value='2' format='w' ordinal='yes'", "second")]
    [InlineData("value='21' format='w' ordinal='yes'", "twenty first")]
    [InlineData("value='12' format='Ww' ordinal='yes'", "Twelfth")]
    [InlineData("value='20' format='w' ordinal='yes'", "twentieth")]
    [InlineData("value='1' format='1' ordinal='yes'", "1st")]
    [InlineData("value='2' format='1' ordinal='yes'", "2nd")]
    [InlineData("value='3' format='1' ordinal='yes'", "3rd")]
    [InlineData("value='11' format='1' ordinal='yes'", "11th")]
    [InlineData("value='22' format='1' ordinal='yes'", "22nd")]
    [InlineData("value='5' format='a' ordinal='yes'", "e")]
    public void EnglishWords(string attrs, string expected) => Assert.Equal(expected, Num(attrs));

    [Theory]
    [InlineData("value='3' format='w' lang='de'", "drei")]
    [InlineData("value='13' format='w' lang='de'", "dreizehn")]
    [InlineData("value='21' format='w' lang='de'", "einundzwanzig")]
    [InlineData("value='115' format='W' lang='de'", "EINHUNDERTFÜNFZEHN")]
    [InlineData("value='134' format='W' lang='de'", "EINHUNDERTVIERUNDDREISSIG")]
    [InlineData("value='201' format='w' lang='de'", "zweihunderteins")]
    [InlineData("value='1005' format='W' lang='de'", "EINTAUSENDFÜNF")]
    [InlineData("value='2134816' format='Ww' lang='de'", "Zwei Millionen Einhundertvierunddreißigtausendachthundertsechzehn")]
    [InlineData("value='3' format='w' lang='de' ordinal='-e'", "dritte")]
    [InlineData("value='10' format='w' lang='de' ordinal='-er'", "zehnter")]
    [InlineData("value='13' format='w' lang='de' ordinal='-es'", "dreizehntes")]
    [InlineData("value='20' format='w' lang='de' ordinal='-en'", "zwanzigsten")]
    [InlineData("value='201' format='w' lang='de' ordinal='-e'", "zweihunderterste")]
    [InlineData("value='1' format='w' lang='de' ordinal='-e'", "erste")]
    [InlineData("value='7' format='w' lang='de' ordinal='-r'", "siebtr")]
    [InlineData("value='134' format='W' lang='de' ordinal='-es'", "EINHUNDERTVIERUNDDREISSIGSTES")]
    [InlineData("value='115' format='W' lang='de' ordinal='-er'", "EINHUNDERTFÜNFZEHNTER")]
    [InlineData("value='1000' format='W' lang='de' ordinal='-en'", "EINTAUSENDSTEN")]
    [InlineData("value='2' format='w' lang='it' ordinal='%spellout-ordinal-masculine'", "secondo")]
    [InlineData("value='3' format='Ww' lang='it' ordinal='%spellout-ordinal-feminine'", "Terza")]
    [InlineData("value='13' format='a' lang='de'", "m")]
    [InlineData("value='5' format='w' lang='xx'", "five")]
    [InlineData("value='5' format='w' lang='en-US'", "five")]
    public void GermanAndFallbackLanguages(string attrs, string expected) => Assert.Equal(expected, Num(attrs));

    [Fact]
    public void AttributesAreAttributeValueTemplates() =>
        Assert.Equal("[007]", T.Do("<xsl:variable name='f' select=\"'001'\"/><xsl:number value='7' format='[{$f}]'/>"));

    // ---------------------------------------------------------------- value attribute

    [Theory]
    [InlineData("1.5", "2")]
    [InlineData("2.5", "3")]
    [InlineData("0.4", "0")]
    [InlineData("xs:untypedAtomic('12')", "12")]
    [InlineData("1e100", "10000000000000000159028911097599180468360808563945281389781327557747838772170381060813469985856815104")]
    [InlineData("12345678901234567890123", "12345678901234567890123")]
    public void ValueIsRoundedToAnInteger(string value, string expected) =>
        Assert.Equal(expected, T.Out(T.Body($"<xsl:number value=\"{value}\"/>", "xmlns:xs='http://www.w3.org/2001/XMLSchema'")));

    [Theory]
    [InlineData("-1")]
    [InlineData("-1.6")]
    [InlineData("xs:double('NaN')")]
    [InlineData("xs:double('INF')")]
    [InlineData("'abc'")]
    public void InvalidValueIsXtde0980(string value) =>
        Assert.Equal("XTDE0980", T.Code(T.Body($"<xsl:number value=\"{value}\"/>", "xmlns:xs='http://www.w3.org/2001/XMLSchema'")));

    [Theory]
    [InlineData("()", "NaN")]
    [InlineData("'fizz'", "NaN")]
    [InlineData("(7, 8)", "7")]
    [InlineData("2.5", "3")]
    public void BackwardsCompatibleValueNeverFails(string value, string expected) =>
        Assert.Equal(expected, T.Do($"<v xsl:version='1.0'><xsl:number value=\"{value}\"/></v>").Replace("<v>", "").Replace("</v>", "").Replace("<v/>", ""));

    [Fact]
    public void StylesheetVersionOneEnablesBackwardsCompatibility() =>
        Assert.Equal("NaN", T.Out(T.Sheet("<xsl:template match='/'><xsl:number value='()'/></xsl:template>").Replace("version=\"2.0\"", "version=\"1.0\"")));

    // ---------------------------------------------------------------- position in the document

    private const string Doc =
        "<doc><title>t0</title><chapter><title>c1</title><section><title>c1s1</title><sub><title>c1s1a</title></sub><sub><title>c1s1b</title></sub></section>" +
        "<section><title>c1s2</title></section></chapter><chapter><title>c2</title><section><title>c2s1</title></section></chapter><appendix><title>ap</title></appendix></doc>";

    [Fact]
    public void SingleLevelCountsSiblingsOfTheSameName() =>
        Assert.Equal("1,2,1,", T.Do("<xsl:for-each select='//section'><xsl:number/>,</xsl:for-each>", Doc));

    [Fact]
    public void SingleLevelOnChapters() =>
        Assert.Equal("1,2,", T.Do("<xsl:for-each select='//chapter'><xsl:number/>,</xsl:for-each>", Doc));

    [Fact]
    public void SingleLevelWithCountPattern() =>
        Assert.Equal("1,2,3,", T.Do("<xsl:for-each select='//chapter | //appendix'><xsl:number count='chapter|appendix'/>,</xsl:for-each>", Doc));

    [Fact]
    public void MultipleLevelProducesHierarchicalNumbers() =>
        Assert.Equal("1.1.2,", T.Do("<xsl:for-each select='//sub[2]'><xsl:number level='multiple' count='chapter|section|sub' format='1.1.1'/>,</xsl:for-each>", Doc));

    [Fact]
    public void MultipleLevelWithFrom() =>
        Assert.Equal("1.2,", T.Do("<xsl:for-each select='//sub[2]'><xsl:number level='multiple' count='section|sub' from='chapter' format='1.1'/>,</xsl:for-each>", Doc));

    [Fact]
    public void AnyLevelCountsAllPrecedingNodes() =>
        Assert.Equal("1,2,3,4,5,6,7,8,9,", T.Do("<xsl:for-each select='//title'><xsl:number level='any' count='title'/>,</xsl:for-each>", Doc));

    [Fact]
    public void AnyLevelWithFromRestartsCounting() =>
        Assert.Equal("1,2,1,", T.Do("<xsl:for-each select='//section'><xsl:number level='any' count='section' from='chapter'/>,</xsl:for-each>", Doc));

    [Fact]
    public void SelectChoosesTheNumberedNode() =>
        Assert.Equal("2", T.Do("<xsl:number select='/doc/chapter[2]'/>", Doc));

    [Fact]
    public void NodeKindDefaultsToTheSelectedNode() =>
        Assert.Equal("2", T.Do("<xsl:number select='/doc/b[2]'/>", "<doc><a/><b/><a/><b/></doc>"));

    [Fact]
    public void UnmatchedNodeGivesEmptyPlaceMarkerWithPrefixAndSuffix() =>
        Assert.Equal("[]", T.Do("<xsl:number count='nothing' format='[1]'/>", "<doc/>"));

    [Fact]
    public void CurrentInCountPatternIsTheNodeBeingMatched() =>
        Assert.Equal("1|2|3|", T.Do("<xsl:for-each select='root/foo'><xsl:number count='foo[@bar = current()/@bar]'/>|</xsl:for-each>", "<root><foo bar='a'/><foo bar='b'/><foo bar='a'/></root>"));

    // ---------------------------------------------------------------- errors

    [Theory]
    [InlineData("value='1' select='/'")]
    [InlineData("value='1' level='any'")]
    [InlineData("value='1' count='a'")]
    [InlineData("value='1' from='a'")]
    public void ValueWithSelectLevelCountOrFromIsXtse0975(string attrs) =>
        Assert.Equal("XTSE0975", T.CodeOfBody($"<xsl:number {attrs}/>"));

    [Theory]
    [InlineData("count='*[empty(current-group())]'", "XTSE1060")]
    [InlineData("from='*[current-group()]'", "XTSE1060")]
    [InlineData("count='*[empty(current-grouping-key())]'", "XTSE1070")]
    public void GroupFunctionsInCountOrFromPatternsAreStaticErrors(string attrs, string code) =>
        Assert.Equal(code, T.CodeOfBody($"<xsl:number {attrs}/>"));

    [Fact]
    public void InvalidLevelIsStaticError() => Assert.Equal("XTSE0020", T.CodeOfBody("<xsl:number level='deep'/>"));

    [Fact]
    public void NonNodeContextItemIsXtte0990() =>
        Assert.Equal("XTTE0990", T.CodeOfBody("<xsl:for-each select='1 to 3'><xsl:number/></xsl:for-each>"));

    [Fact]
    public void AttributeValuesAreValidatedBeforeTheNodeIsSelected() =>
        Assert.Equal("XTDE0030", T.CodeOfBody("<xsl:number select='/doc/*' lang='#'/>", "<doc><a/><a/></doc>"));

    [Fact]
    public void SelectOfSeveralNodesIsXtte1000() => Assert.Equal("XTTE1000", T.CodeOfBody("<xsl:number select='/doc/*'/>", "<doc><a/><a/></doc>"));

    [Theory]
    [InlineData("lang='#####'")]
    [InlineData("lang='42'")]
    [InlineData("lang='en_US'")]
    [InlineData("lang='abcdefghi'")]
    [InlineData("letter-value='sometimes'")]
    [InlineData("grouping-size='x' grouping-separator=','")]
    public void InvalidAttributeValueIsXtde0030(string attrs) => Assert.Equal("XTDE0030", T.CodeOfBody($"<xsl:number value='1' {attrs}/>"));

    // ---------------------------------------------------------------- level="any" cache (O1)

    private const string NestedDoc = "<doc><chapter a='1'><section a='1'><title a='1'/><title a='2'/></section><section><title/></section></chapter><title/><chapter><title><title/></title><section><title/><x><title a='9'/></x></section></chapter></doc>";

    [Theory]
    [InlineData("count='title'", "count='title[true()]'")]
    [InlineData("count='title' from='chapter'", "count='title[true()]' from='chapter'")]
    [InlineData("count='title|section' from='section'", "count='title[true()]|section[true()]' from='section'")]
    [InlineData("count='title|chapter' from='chapter[title]'", "count='title|chapter' from='chapter[title]'")]
    [InlineData("count='title/title|section' from='chapter'", "count='title/title[true()]|section' from='chapter'")]
    public void AnyLevelCachedMatchesUncached(string structural, string general)
    {
        // The structural form uses the per-document running counts; the predicate form takes the original walk.
        foreach (string select in new[] { "//title", "//section", "//title/@a", "//chapter", "//*", "//title | //section" })
        {
            string a = T.Do($"<xsl:for-each select='{select}'><xsl:number level='any' {structural}/>,</xsl:for-each>", NestedDoc);
            string b = T.Do($"<xsl:for-each select='{select}'><xsl:number level='any' {general}/>,</xsl:for-each>", NestedDoc);
            Assert.Equal(b, a);
        }
    }
    [Fact]
    public void AnyLevelAttributeSelected()
    {
        Assert.Equal("2,3,", T.Do("<xsl:for-each select='//title/@a'><xsl:number level='any' count='title|@a'/>,</xsl:for-each>", "<doc><title a='1'/><title a='2'/></doc>"));  // old walk gives the same: the attribute itself plus the elements up to and including its parent
    }

    [Fact]
    public void AnyLevelOverManyNodesIsBounded()
    {
        var sb = new System.Text.StringBuilder("<root>");
        for (int i = 0; i < 600; i++) sb.Append("<item/>");
        sb.Append("</root>");
        var sw = System.Diagnostics.Stopwatch.StartNew();
        long before = GC.GetAllocatedBytesForCurrentThread();
        string r = T.Do("<xsl:for-each select='/root/item'><xsl:number level='any' count='item'/>,</xsl:for-each>", sb.ToString());
        long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.EndsWith("599,600,", r);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(3), $"took {sw.Elapsed}");
        Assert.True(alloc < 200_000_000, $"allocated {alloc}");
    }}
