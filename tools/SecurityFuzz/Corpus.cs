using System.Text;
using System.Text.RegularExpressions;
using Xslt.Transform;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XQuery;
using Xslt.XPath.Security;

namespace SecurityFuzz;

/// <summary>Seed inputs: hand-written hostile-ish seeds plus every string literal of the repo's test sources that compiles (stylesheets, XPath, XQuery, XML), and any files in <c>--corpus</c>.</summary>
internal sealed class Corpus
{
    public List<string> XPath { get; } = [];
    public List<string> XQuery { get; } = [];
    public List<string> Xslt { get; } = [];
    public List<string> Xml { get; } = [];

    private static readonly Regex Regular = new("\"((?:[^\"\\\\\\r\\n]|\\\\.)*)\"", RegexOptions.Compiled);
    private static readonly Regex Verbatim = new("@\"((?:[^\"]|\"\")*)\"", RegexOptions.Compiled);

    public static string? FindRepoRoot(string? explicitRoot)
    {
        if (explicitRoot != null) return Directory.Exists(Path.Combine(explicitRoot, "tests")) ? explicitRoot : null;
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "Xslt.slnx"))) return d.FullName;
        return null;
    }

    public static Corpus Load(string? repoRoot, string? corpusDir, Random rng, bool verbose)
    {
        var c = new Corpus();
        c.AddBuiltIn();
        var literals = new HashSet<string>(StringComparer.Ordinal);
        if (repoRoot != null) ScanSources(Path.Combine(repoRoot, "tests"), literals);
        if (corpusDir != null && Directory.Exists(corpusDir))
            foreach (var f in Directory.EnumerateFiles(corpusDir, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                string text;
                try { text = File.ReadAllText(f); } catch (IOException) { continue; }
                if (text.Length > 30_000) continue;
                switch (ext)
                {
                    case ".xsl" or ".xslt": c.Xslt.Add(text); break;
                    case ".xq" or ".xquery" or ".xqm": c.XQuery.Add(text); break;
                    case ".xml": c.Xml.Add(text); break;
                    case ".xpath": foreach (var line in text.Split('\n')) if (line.Trim().Length > 0) c.XPath.Add(line.Trim()); break;
                }
            }
        // Literals are shuffled first so that the cap does not always keep the alphabetically first files.
        var all = literals.OrderBy(_ => rng.Next()).ToList();
        int xp = 0, xq = 0, xs = 0, xm = 0;
        foreach (var s in all)
        {
            if (s.Length is < 1 or > 6000) continue;
            if (s.Contains("<xsl:", StringComparison.Ordinal) || s.Contains("<stylesheet", StringComparison.Ordinal))
            {
                if (xs < 1500 && TryXslt(s) is { } sheet) { c.Xslt.Add(sheet); xs++; }
            }
            else if (s[0] == '<' && s.Contains('>'))
            {
                if (xm < 600 && TryXml(s)) { c.Xml.Add(s); xm++; }
            }
            else if (!s.Contains('\n') && s.Length <= 300)
            {
                if (xp < 4000 && TryXPath(s)) { c.XPath.Add(s); xp++; }
                if (xq < 1500 && TryXQuery(s)) { c.XQuery.Add(s); xq++; }
            }
        }
        if (verbose) Console.WriteLine($"corpus: xpath={c.XPath.Count} xquery={c.XQuery.Count} xslt={c.Xslt.Count} xml={c.Xml.Count} (literals scanned: {literals.Count})");
        return c;
    }

    private static void ScanSources(string dir, HashSet<string> into)
    {
        if (!Directory.Exists(dir)) return;
        foreach (var f in Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            if (f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") || f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")) continue;
            if (f.Contains($"{Path.DirectorySeparatorChar}Hostile{Path.DirectorySeparatorChar}")) continue;   // generated hostile strings are not seeds
            string text;
            try { text = File.ReadAllText(f); } catch (IOException) { continue; }
            foreach (Match m in Regular.Matches(text)) into.Add(Unescape(m.Groups[1].Value));
            foreach (Match m in Verbatim.Matches(text)) into.Add(m.Groups[1].Value.Replace("\"\"", "\""));
        }
    }

    private static string Unescape(string s)
    {
        if (s.IndexOf('\\') < 0) return s;
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] != '\\' || i + 1 >= s.Length) { sb.Append(s[i]); continue; }
            char n = s[++i];
            switch (n)
            {
                case 'n': sb.Append('\n'); break;
                case 't': sb.Append('\t'); break;
                case 'r': sb.Append('\r'); break;
                case '"': sb.Append('"'); break;
                case '\\': sb.Append('\\'); break;
                case '\'': sb.Append('\''); break;
                case '0': sb.Append('\0'); break;
                case 'u' when i + 4 < s.Length && int.TryParse(s.AsSpan(i + 1, 4), System.Globalization.NumberStyles.HexNumber, null, out int cp): sb.Append((char)cp); i += 4; break;
                default: sb.Append('\\').Append(n); break;
            }
        }
        return sb.ToString();
    }

    private static bool TryXPath(string s)
    {
        try { XPathExpression.Compile(s, Probes.XPath31); return true; } catch (Exception) { return false; }
    }

    private static bool TryXQuery(string s)
    {
        if (s.Length < 3) return false;
        try { new XQueryCompiler().Compile(s); return true; } catch (Exception) { return false; }
    }

    private static bool TryXml(string s)
    {
        try { XdmTreeBuilder.Parse(s); return true; } catch (Exception) { return false; }
    }

    /// <summary>A literal that is a full stylesheet, or a template body or declarations, as a compilable stylesheet text; null when it does not compile.</summary>
    private static string? TryXslt(string s)
    {
        string xsl = "http://www.w3.org/1999/XSL/Transform";
        string[] candidates = s.Contains("<xsl:stylesheet", StringComparison.Ordinal) || s.Contains("<xsl:transform", StringComparison.Ordinal) || s.Contains("<stylesheet", StringComparison.Ordinal)
            ? [s]
            : s.Contains("<xsl:template", StringComparison.Ordinal) || s.Contains("<xsl:function", StringComparison.Ordinal) || s.Contains("<xsl:variable", StringComparison.Ordinal) || s.Contains("<xsl:param", StringComparison.Ordinal)
                ? [$"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{xsl}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">{s}</xsl:stylesheet>"]
                : [Probes.Sheet(s)];
        foreach (var cand in candidates)
        {
            try
            {
                var o = new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30, Security = SecurityPolicyBuilder.Legacy };   // seed validity only: the old library default, so the seed set is unchanged (SEC10a)
                new XsltCompiler(o).Compile(new Uri("file:///test/main.xsl"), new MemoryStream(Encoding.UTF8.GetBytes(cand)));
                return cand;
            }
            catch (Exception) { }
        }
        return null;
    }

    private void AddBuiltIn()
    {
        XPath.AddRange([
            "matches('abc', '^(a+)+$')", "replace('aaa', '(a)', '$1$1')", "tokenize('a,b,c', ',')", "analyze-string('abc', '(b)')", "string-join((1 to 10) ! string(.), ',')",
            "format-number(1234.5, '#,##0.00')", "format-dateTime(current-dateTime(), '[Y0001]-[M01]-[D01]')", "parse-json('{\"a\":[1,2,{\"b\":null}]}')", "serialize(map{'a':[1,2]}, map{'method':'json'})",
            "let $f := function($x) { $x + 1 } return $f(1)", "for $i in 1 to 100 return $i * $i", "fold-left(1 to 100, 0, function($a, $b) { $a + $b })", "sort((3,1,2))", "map:merge((map{'a':1}, map{'b':2}))",
            "array:join(([1],[2]))", "xs:integer('12345678901234567890')", "'a' || 'b' || 'c'", "string-to-codepoints('abc')", "codepoints-to-string((65, 66))", "doc('file:///nonexistent.xml')",
            "unparsed-text('nonexistent.txt')", "json-doc('x.json')", "collection()", "transform(map{'stylesheet-text': '<x/>'})", "outermost(//*)", "path(.)", "generate-id(.)", "round(1.5e300)",
            "xs:duration('P1Y2M3DT4H5M6S') * 1e10", "xs:dateTime('2000-01-01T00:00:00') + xs:dayTimeDuration('P99999999D')", "1 to 100000000", "string-length(string-join((1 to 1000) ! 'x'))",
            "if (1 = 1) then 'a' else 'b'", "some $x in (1,2,3) satisfies $x gt 2", "typeswitch (1) case xs:integer return 'i' default return 'd'", "(1,2,3)[. gt 1]", "//*[position() = last()]",
            "matches('x', '[a-z-[aeiou]]')", "matches('x', '\\p{L}+')", "matches('xx', '(.)\\1')", "replace('abc', '(?:a)', '')", "normalize-unicode('abc', 'NFKC')", "random-number-generator(1)?next()?number",
        ]);
        XQuery.AddRange([
            "for $i in 1 to 10 return $i", "let $x := 1 return $x + 1", "<a b=\"1\">{1 + 1}</a>", "element e { attribute a { 1 }, 'text' }", "for $x in (1,2,3) group by $k := $x mod 2 return $k",
            "for tumbling window $w in (1 to 10) start at $s when true() end at $e when $e - $s eq 2 return $w", "declare function local:f($n) { if ($n le 1) then 1 else $n * local:f($n - 1) }; local:f(10)",
            "declare variable $v := 1; $v", "1 instance of xs:integer", "try { error() } catch * { 'caught' }", "(1 to 5) ! (. * 2)", "map { 'a': 1 }?a", "[1, 2, 3]?*", "string-join(for $i in 1 to 5 return string($i), '-')",
            "switch (1) case 1 return 'one' default return 'other'", "<r>{ for $i in 1 to 3 return <i>{$i}</i> }</r>", "doc('file:///nonexistent.xml')", "import module namespace m = 'urn:m' at 'file:///nonexistent.xqm'; 1",
        ]);
        Xml.AddRange([
            "<a/>", "<a><b>text</b><c d=\"e\"/></a>", "<?xml version=\"1.0\"?><a xmlns=\"urn:x\"><b/></a>", "<a>&#65;&amp;&lt;</a>", "<!-- c --><a><?pi x?><![CDATA[<>]]></a>",
            "<!DOCTYPE a [<!ENTITY e \"v\">]><a>&e;</a>", "<!DOCTYPE a [<!ENTITY a \"1234567890\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;\"><!ENTITY c \"&b;&b;&b;&b;&b;&b;&b;&b;&b;&b;\">]><x>&c;</x>",
            "<!DOCTYPE a SYSTEM \"file:///c:/windows/win.ini\"><a/>", "<!DOCTYPE a [<!ENTITY x SYSTEM \"file:///c:/windows/win.ini\">]><a>&x;</a>", "<!DOCTYPE a [<!ELEMENT a ANY><!ATTLIST a id ID #IMPLIED>]><a id=\"i\"/>",
            "<a xml:base=\"http://localhost/\" xml:lang=\"en\"><b xml:space=\"preserve\"> </b></a>",
        ]);
        Xslt.AddRange([
            Probes.Sheet("<xsl:value-of select=\"count(//*)\"/>"),
            Probes.Sheet("<xsl:for-each select=\"1 to 20\"><xsl:sort select=\"-.\"/><xsl:value-of select=\".\"/></xsl:for-each>"),
            Probes.Sheet("<xsl:analyze-string select=\"'abc'\" regex=\"(b)\"><xsl:matching-substring><m><xsl:value-of select=\"regex-group(1)\"/></m></xsl:matching-substring><xsl:non-matching-substring><n/></xsl:non-matching-substring></xsl:analyze-string>"),
            Probes.Sheet("<xsl:iterate select=\"1 to 10\"><xsl:param name=\"s\" select=\"0\"/><xsl:on-completion><xsl:value-of select=\"$s\"/></xsl:on-completion><xsl:next-iteration><xsl:with-param name=\"s\" select=\"$s + .\"/></xsl:next-iteration></xsl:iterate>"),
            Probes.Sheet("<xsl:evaluate xpath=\"'1 + 1'\"/>"),
            Probes.Sheet("<xsl:value-of select=\"serialize(transform(map{'stylesheet-text': '&lt;xsl:stylesheet version=&quot;3.0&quot; xmlns:xsl=&quot;http://www.w3.org/1999/XSL/Transform&quot;&gt;&lt;xsl:template match=&quot;/&quot;&gt;x&lt;/xsl:template&gt;&lt;/xsl:stylesheet&gt;', 'source-node': .})?output)\"/>"),
            Probes.Sheet("<xsl:result-document href=\"out.xml\"><o/></xsl:result-document>"),
            Probes.Sheet("<xsl:message><xsl:value-of select=\"'m'\"/></xsl:message><xsl:number value=\"1234\" format=\"I\"/>"),
            Probes.Sheet("<xsl:value-of select=\"key('k', 'a')\"/>", "<xsl:key name=\"k\" match=\"*\" use=\"name()\"/>"),
            Probes.Sheet("<xsl:value-of select=\"document('nonexistent.xml')\"/>"),
            Probes.Sheet("<xsl:copy-of select=\"unparsed-text('nonexistent.txt')\"/>"),
            Probes.Sheet("<xsl:apply-templates/>", "<xsl:template match=\"*\"><xsl:copy><xsl:apply-templates/></xsl:copy></xsl:template>"),
            Probes.Sheet("<xsl:value-of select=\"f:fact(10)\"/>", "<xsl:function name=\"f:fact\" xmlns:f=\"urn:f\"><xsl:param name=\"n\"/><xsl:sequence select=\"if ($n le 1) then 1 else $n * f:fact($n - 1)\"/></xsl:function>").Replace("<xsl:stylesheet ", "<xsl:stylesheet xmlns:f=\"urn:f\" "),
            Probes.Sheet("<xsl:for-each-group select=\"1 to 20\" group-by=\". mod 3\"><g k=\"{current-grouping-key()}\"><xsl:value-of select=\"current-group()\"/></g></xsl:for-each-group>"),
            Probes.Sheet("<xsl:value-of select=\"format-number(1234.567, '#,##0.00')\"/>"),
        ]);
    }
}
