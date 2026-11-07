using System.Diagnostics;
using System.Text;
using Xslt.Transform;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XQuery;
using Xslt.XPath;

namespace SecurityFuzz;

/// <summary>
/// One hostile-input probe: builds an input of the given depth/size, runs it and returns <c>"ok"</c>, the error code of the
/// <see cref="XPathErrorException"/> it raised, or <c>EXC:TypeName</c> for anything else. <see cref="Allowed"/> is the set of acceptable results.
/// Probes run in a child process (<c>SecurityFuzz probe</c>) so that a stack overflow cannot take down a test host: the parent sees BEGIN without END.
/// </summary>
public sealed record Probe(string Name, string Group, string[] Allowed, Func<int, SecurityPolicy?, string> Run, int Depth = 100_000)
{
    /// <summary>Finding id of a known vulnerability: the probe kills the process or breaks its limit today, so it is skipped by default (<c>--include-known</c> runs it) and its test is skipped.</summary>
    public string? Known { get; init; }
    /// <summary>Takes more than about a second: skipped by <c>probe --quick</c> (the default test run), included by the slow test and by a plain <c>probe</c>.</summary>
    public bool Slow { get; init; }
}

public static class Probes
{
    internal static readonly StaticContext XPath31 = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).Build();
    private const string XslNs = "http://www.w3.org/1999/XSL/Transform";

    internal static string H(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace("\"", "&quot;");

    internal static string Rep(string s, int n) => new StringBuilder(s.Length * n).Insert(0, s, n).ToString();

    internal static string Classify(Action a)
    {
        try { a(); return "ok"; }
        catch (XPathErrorException e) { return e.ErrorCode; }
        catch (Exception e) { return "EXC:" + e.GetType().Name; }
    }

    internal static void RunXPath(string xpath, SecurityPolicy? policy)
    {
        var ctx = new DynamicContext(XdmTreeBuilder.Parse("<a/>").Root);
        if (policy != null) ctx.Security = policy;
        XPathExpression.Compile(xpath, XPath31).Evaluate(ctx);
    }

    internal static void RunXQuery(string query, SecurityPolicy? policy)
    {
        var c = new XQueryCompiler { Security = policy };
        c.Compile(query).Evaluate((IItem?)null);
    }

    internal static string Sheet(string body, string decls = "") =>
        $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{XslNs}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">{decls}<xsl:template match=\"/\">{body}</xsl:template></xsl:stylesheet>";

    internal static XsltTransformation Prepare(string xsl, string xml, SecurityPolicy? policy, bool analyze = false)
    {
        policy ??= SecurityPolicy.Legacy;   // SEC10a: the library default is Restricted; "no policy" here has always meant the old default
        var o = new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30, Security = SecurityPolicyBuilder.From(policy), StreamabilityAnalysis = analyze };
        var exe = new XsltCompiler(o).Compile(new Uri("file:///test/main.xsl"), new MemoryStream(Encoding.UTF8.GetBytes(xsl)));
        var t = exe.CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse(xml).Root;
        t.Security = SecurityPolicyBuilder.From(policy);
        t.MessageHandler = _ => { };
        t.ResultDocumentHandler = (_, _) => { };
        return t;
    }

    internal static void RunXslt(string xsl, string xml, SecurityPolicy? policy, bool serialize = true, bool analyze = false)
    {
        var r = Prepare(xsl, xml, policy, analyze).Transform();
        if (serialize) r.Serialize();
    }

    private static string Deep(int n, string open = "<x>", string close = "</x>") => Rep(open, n) + Rep(close, n);

    private const string IdentityMode = "<xsl:template match=\"*\" mode=\"id\"><xsl:copy><xsl:apply-templates mode=\"id\"/></xsl:copy></xsl:template>";

    public static readonly IReadOnlyList<Probe> All = Build();

    private static List<Probe> Build()
    {
        string[] depthCode = ["XSEC0002"];
        string[] depthOrOk = ["XSEC0002", "ok"];
        var l = new List<Probe>();
        void Add(string name, string group, string[] allowed, Func<int, SecurityPolicy?, string> run, int depth = 100_000) => l.Add(new Probe(name, group, allowed, run, depth));
        void XP(string name, string[] allowed, Func<int, string> expr, int depth = 100_000) => Add(name, "parser", allowed, (n, p) => Classify(() => RunXPath(expr(n), p)), depth);
        void XQ(string name, string[] allowed, Func<int, string> expr, int depth = 100_000) => Add(name, "parser", allowed, (n, p) => Classify(() => RunXQuery(expr(n), p)), depth);

        // ---- XPath parser and evaluator nesting
        XP("xpath-parens", depthCode, n => Rep("(", n) + "1" + Rep(")", n));
        XP("xpath-calls", depthCode, n => Rep("abs(", n) + "1" + Rep(")", n));
        XP("xpath-predicates", depthCode, n => Rep("a[", n) + "1" + Rep("]", n));
        XP("xpath-if", depthCode, n => Rep("if (1) then ", n) + "1 else 2");
        XP("xpath-unary", depthCode, n => Rep("-", n) + "1");
        XP("xpath-inline-functions", depthCode, n => Rep("function() { ", n) + "1" + Rep(" }", n));
        XP("xpath-sequence-types", depthCode, n => "1 instance of " + Rep("array(", n) + "item()" + Rep(")", n));
        XP("xpath-map-constructors", depthCode, n => Rep("map{'a':", n) + "1" + Rep("}", n));
        XP("xpath-array-constructors", depthCode, n => Rep("[", n) + "1" + Rep("]", n));
        XP("xpath-curly-array", depthCode, n => Rep("array{", n) + "1" + Rep("}", n));
        XP("xpath-comments", depthOrOk, n => Rep("(:", n) + Rep(":)", n) + "1");
        XP("xpath-for", depthCode, n => Rep("for $x in 1 return ", n) + "1");
        XP("xpath-quantified", depthCode, n => Rep("some $x in 1 satisfies ", n) + "1");
        XP("xpath-chain-plus", depthCode, n => "1" + Rep("+1", n));
        XP("xpath-chain-concat", depthCode, n => "'a'" + Rep(" || 'a'", n));
        XP("xpath-chain-comma", depthOrOk, n => "1" + Rep(",1", n));
        XP("xpath-chain-and", depthCode, n => "true()" + Rep(" and true()", n));
        XP("xpath-chain-path", depthOrOk, n => "a" + Rep("/a", n));
        XP("xpath-chain-predicate", depthOrOk, n => "a" + Rep("[1]", n));
        XP("xpath-chain-simple-map", depthOrOk, n => "1" + Rep(" ! (. + 1)", n));
        XP("xpath-chain-lookup", depthOrOk, n => "map{'a':1}" + Rep("?a", n));
        XP("xpath-chain-union", depthOrOk, n => "a" + Rep(" | a", n));
        XP("xpath-chain-dynamic-call", depthOrOk, n => "abs#1" + Rep("(1)", n));

        // ---- RT-13: long left-associative chains that pass the parser's chain budget (so every later recursive pass must cope). Run at 1000 and at 3900 links.
        // Each family: XPath main expression, XQuery main expression, XQuery prolog variable initializer, XSLT select/attribute value template/global variable.
        foreach (int links in new[] { 1000, 3900 })
        {
            var families = new (string Name, string Head, string Link, string Tail)[]
            {
                ("plus", "1", "+1", ""), ("plus-err", "'a'", "+1", ""), ("minus-mul", "1", "*1", ""), ("or", "true()", " or true()", ""), ("and", "true()", " and true()", ""),
                ("concat", "'a'", " || 'a'", ""), ("comma", "1", ",1", ""), ("path", "a", "/a", ""), ("predicate", "a", "[1]", ""), ("simple-map", "1", " ! (. + 1)", ""),
                ("lookup", "map{'a':1}", "?a", ""), ("union", "a", " | a", ""), ("dynamic-call", "abs#1", "(1)", ""), ("range-add", "1", " + 1 - 1", ""),
                ("except", "a", " except a", ""),
            };
            foreach (var (fam, head, link, tail) in families)
            {
                string e(int n) => head + Rep(link, n) + tail;
                string suffix = "-" + links;
                // The same families may legitimately end in a static/type error that is not a crash; the allowed set is "no process death and no foreign exception".
                string[] allowed = ["XSEC0002", "ok", "XPTY0004", "XPTY0019", "FORG0001", "XPDY0002", "XPST0003"];
                Add("rt13-xpath-" + fam + suffix, "parser", allowed, (n, p) => Classify(() => RunXPath(e(n), p)), links);
                Add("rt13-xquery-" + fam + suffix, "parser", allowed, (n, p) => Classify(() => RunXQuery(e(n), p)), links);
                Add("rt13-xquery-prolog-" + fam + suffix, "parser", allowed, (n, p) => Classify(() => RunXQuery("declare variable $v := " + e(n) + "; $v", p)), links);
                Add("rt13-xsl-select-" + fam + suffix, "parser", allowed, (n, p) => Classify(() => RunXslt(Sheet("<xsl:value-of select=\"" + H(e(n)) + "\"/>"), "<doc><a/></doc>", p)), links);
                Add("rt13-xsl-global-" + fam + suffix, "parser", allowed, (n, p) => Classify(() => RunXslt(Sheet("<xsl:value-of select=\"$v\"/>", "<xsl:variable name=\"v\" select=\"" + H(e(n)) + "\"/>"), "<doc><a/></doc>", p)), links);
                Add("rt13-xsl-avt-" + fam + suffix, "parser", allowed, (n, p) => Classify(() => RunXslt(Sheet("<r a=\"{" + H(e(n)) + "}\"/>"), "<doc><a/></doc>", p)), links);
            }
            // XSLT-only entry points: match patterns, use-when, xsl:evaluate, streamable modes (the streamability analysis walks the expression trees too), sort and key expressions.
            string[] xslAllowed = ["XSEC0002", "ok", "XTDE3175", "XTSE0500", "XTSE3430", "XPTY0004"];
            string[] allowed2 = ["XSEC0002", "ok", "XPTY0004", "XPST0003"];
            Add("rt13-xsl-pattern-union-" + links, "parser", xslAllowed, (n, p) => Classify(() => RunXslt($"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{XslNs}\"><xsl:template match=\"doc{Rep("|doc", n)}\">x</xsl:template><xsl:template match=\"/\"><xsl:apply-templates/></xsl:template></xsl:stylesheet>", "<doc/>", p)), links);
            Add("rt13-xsl-pattern-predicate-" + links, "parser", xslAllowed, (n, p) => Classify(() => RunXslt($"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{XslNs}\"><xsl:template match=\"doc{Rep("[1]", n)}\">x</xsl:template><xsl:template match=\"/\"><xsl:apply-templates/></xsl:template></xsl:stylesheet>", "<doc/>", p)), links);
            Add("rt13-xsl-pattern-path-" + links, "parser", xslAllowed, (n, p) => Classify(() => RunXslt($"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{XslNs}\"><xsl:template match=\"{Rep("doc/", n)}doc\">x</xsl:template><xsl:template match=\"/\"><xsl:apply-templates/></xsl:template></xsl:stylesheet>", "<doc/>", p)), links);
            Add("rt13-xsl-usewhen-" + links, "parser", xslAllowed, (n, p) => Classify(() => RunXslt($"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{XslNs}\"><xsl:template match=\"/\" use-when=\"{H("1" + Rep(" + 1", n) + " gt 0")}\">x</xsl:template></xsl:stylesheet>", "<doc/>", p)), links);
            Add("rt13-xsl-test-sort-key-" + links, "parser", xslAllowed, (n, p) => Classify(() => RunXslt($"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{XslNs}\"><xsl:key name=\"k\" match=\"doc\" use=\"{H("1" + Rep(" + 1", n))}\"/><xsl:template match=\"/\"><xsl:if test=\"{H("1" + Rep(" + 1", n) + " gt 0")}\"><xsl:for-each select=\"doc\"><xsl:sort select=\"{H("1" + Rep(" + 1", n))}\"/>x</xsl:for-each></xsl:if></xsl:template></xsl:stylesheet>", "<doc/>", p)), links);
            Add("rt13-xsl-streamable-plus-" + links, "parser", xslAllowed, (n, p) => Classify(() => RunXslt($"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{XslNs}\"><xsl:mode streamable=\"yes\"/><xsl:template match=\"doc\"><xsl:value-of select=\"{H("1" + Rep(" + 1", n))}\"/></xsl:template><xsl:template match=\"/\"><xsl:apply-templates select=\"doc\"/></xsl:template></xsl:stylesheet>", "<doc/>", p, analyze: true)), links);
            Add("rt13-xsl-streamable-path-" + links, "parser", xslAllowed, (n, p) => Classify(() => RunXslt($"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{XslNs}\"><xsl:mode streamable=\"yes\"/><xsl:template match=\"doc\"><xsl:value-of select=\"{H("string(.)" + Rep(" || 'a'", n))}\"/></xsl:template><xsl:template match=\"/\"><xsl:apply-templates select=\"doc\"/></xsl:template></xsl:stylesheet>", "<doc/>", p, analyze: true)), links);
            // the streamability analysis (opt-in) walks patterns, predicates and select expressions of a streamable mode
            foreach (var (sname, match, sel) in new (string, string, string)[]
            {
                ("pattern-union", "doc" + "|doc", "'x'"), ("pattern-and-predicate", "doc[@a and @b]", "'x'"), ("select-or", "doc", "true()"), ("select-union", "doc", "a"), ("select-path", "doc", "a"),
                ("select-minus", "doc", "1"), ("select-predicate", "doc", "a"), ("select-simple-map", "doc", "1"), ("select-comma", "doc", "1"), ("select-dynamic", "doc", "abs#1"), ("select-lookup", "doc", "map{'a':1}"),
            })
            {
                string chainLink = sname switch { "pattern-union" => "|doc", "pattern-and-predicate" => " and @a", "select-or" => " or true()", "select-union" => " | a", "select-path" => "/a", "select-minus" => " - 1", "select-predicate" => "[1]", "select-simple-map" => " ! (. + 1)", "select-comma" => ",1", "select-dynamic" => "(1)", _ => "?a" };
                Add("rt13-xsl-analysis-" + sname + "-" + links, "parser", xslAllowed, (n, p) => Classify(() => RunXslt(
                    $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{XslNs}\"><xsl:mode streamable=\"yes\"/><xsl:template match=\"{H(sname.StartsWith("pattern-and") ? "doc[@a" + Rep(chainLink, n) + "]" : match + (sname == "pattern-union" ? Rep(chainLink, n) : ""))}\"><xsl:value-of select=\"{H(sname.StartsWith("select") ? sel + Rep(chainLink, n) : sel)}\"/></xsl:template><xsl:template match=\"/\"><xsl:apply-templates select=\"doc\"/></xsl:template></xsl:stylesheet>", "<doc/>", p, analyze: true)), links);
            }
            foreach (var (qname, qbody) in new (string, Func<int, string>)[]
            {
                ("function-body", n => "declare function local:f($x) { $x" + Rep(" + 1", n) + " }; local:f(1)"),
                ("function-concat", n => "declare function local:f($x) { $x" + Rep(" || 'a'", n) + " }; local:f('a')"),
                ("where", n => "for $x in 1 where $x" + Rep(" and true()", n) + " return $x"),
                ("return", n => "for $x in 1 return $x" + Rep(" + 1", n)),
                ("order-by", n => "for $x in 1 order by $x" + Rep(" + 1", n) + " return $x"),
                ("element-content", n => "<a>{1" + Rep(" + 1", n) + "}</a>"),
                ("attribute-value", n => "<a b=\"{1" + Rep(" + 1", n) + "}\"/>"),
                ("computed-element", n => "element a { 1" + Rep(" + 1", n) + " }"),
                ("typeswitch", n => "typeswitch (1) case xs:integer return 1" + Rep(" + 1", n) + " default return 0"),
                ("try-catch", n => "try { 1" + Rep(" + 1", n) + " } catch * { 0 }"),
                ("switch", n => "switch (1" + Rep(" + 1", n) + ") case 1 return 1 default return 0"),
                ("string-constructor", n => "``[`{1" + Rep(" + 1", n) + "}`]``"),
            })
                Add("rt13-xquery-" + qname + "-" + links, "parser", allowed2, (n, p) => Classify(() => RunXQuery(qbody(n), p)), links);
            Add("rt13-xsl-evaluate-plus-" + links, "parser", ["XSEC0002", "ok", "XTDE3175", "XTDE3160", "XSEC0001"], (n, p) => Classify(() => RunXslt(Sheet("<xsl:evaluate xpath=\"'" + "1" + Rep(" + 1", n) + "'\"/>"), "<doc/>", SecurityPolicy.Permissive)), links);
            Add("rt13-xpath-else-if-" + links, "parser", ["XSEC0002", "ok"], (n, p) => Classify(() => RunXPath(Rep("if (1) then 1 else ", n) + "2", p)), links);
            Add("rt13-xquery-else-if-" + links, "parser", ["XSEC0002", "ok"], (n, p) => Classify(() => RunXQuery(Rep("if (1) then 1 else ", n) + "2", p)), links);
            Add("rt13-xquery-flwor-chain-" + links, "parser", ["XSEC0002", "ok"], (n, p) => Classify(() => RunXQuery("let $x := 1 " + Rep("let $y := $x + 1 ", n) + "return $x", p)), links);
        }

        // ---- evaluator recursion and deep values
        Add("xpath-recursive-inline", "recursion", depthCode, (n, p) => Classify(() => RunXPath("let $f := function($f, $n) { $f($f, $n + 1) + 1 } return $f($f, 1)", p)), 1);
        string Arr(int n) => $"fold-left(1 to {n}, [], function($a, $i) {{ [$a] }})";
        string Map(int n) => $"fold-left(1 to {n}, map{{}}, function($a, $i) {{ map{{'k': $a}} }})";
        void Val(string name, string[] allowed, Func<int, string> expr, int depth = 20_000) => Add(name, "recursion", allowed, (n, p) => Classify(() => RunXPath(expr(n), p)), depth);
        Val("value-build-array", depthOrOk, n => $"count({Arr(n)})");
        Val("value-deep-equal-array", depthOrOk, n => $"let $a := {Arr(n)} return deep-equal($a, $a)");
        Val("value-flatten-array", depthOrOk, n => $"count(array:flatten({Arr(n)}))");
        Val("value-serialize-json-array", depthOrOk, n => $"string-length(serialize({Arr(n)}, map{{'method':'json'}}))");
        Val("value-serialize-adaptive-array", depthOrOk, n => $"string-length(serialize({Arr(n)}, map{{'method':'adaptive'}}))");
        Val("value-atomize-array", depthOrOk, n => $"count(data({Arr(n)}))");
        Val("value-deep-equal-map", depthOrOk, n => $"let $a := {Map(n)} return deep-equal($a, $a)");
        Val("value-serialize-json-map", depthOrOk, n => $"string-length(serialize({Map(n)}, map{{'method':'json'}}))");
        Val("value-map-to-string", depthOrOk, n => $"string-length(string-join(map:keys({Map(n)}), ''))");
        XP("parse-json-deep-arrays", ["XSEC0002", "FOJS0001", "ok"], n => "parse-json('" + Rep("[", n) + Rep("]", n) + "')");
        XP("parse-json-deep-objects", ["XSEC0002", "FOJS0001", "ok"], n => "parse-json('" + Rep("{\"a\":", n) + "1" + Rep("}", n) + "')");
        XP("regex-nested-groups", depthOrOk, n => "matches('a', '" + Rep("(", n) + "a" + Rep(")", n) + "')");
        XP("regex-nested-classes", ["XSEC0002", "FORX0002", "ok"], n => "matches('a', '" + Rep("[a-z-[", n) + "b" + Rep("]]", n) + "')");
        XP("regex-long-alternation", depthOrOk, n => "matches('a', '" + Rep("a|", n) + "b')");
        XP("regex-quantifier-chain", depthOrOk, n => "matches('a', '" + Rep("a?", n) + "')", 10_000);

        // ---- XQuery
        XQ("xquery-parens", depthCode, n => Rep("(", n) + "1" + Rep(")", n));
        XQ("xquery-flwor", depthCode, n => Rep("for $x in 1 return ", n) + "1");
        XQ("xquery-direct-constructors", ["XSEC0002", "XPST0003"], n => Rep("<a>", n) + Rep("</a>", n));
        XQ("xquery-computed-constructors", ["XSEC0002", "XPST0003"], n => Rep("element a {", n) + Rep("}", n));
        XQ("xquery-comments", depthOrOk, n => Rep("(:", n) + Rep(":)", n) + "1");
        XQ("xquery-enclosed-expressions", depthCode, n => Rep("<a>{", n) + "1" + Rep("}</a>", n));
        Add("xquery-recursive-function", "recursion", ["XSEC0002", "XQDY9001"], (n, p) => Classify(() => RunXQuery("declare function local:f($n) { local:f($n + 1) + 1 }; local:f(1)", p)), 1);

        // ---- XML: stylesheet text, source documents, copies and serialization
        Add("xml-stylesheet-nesting", "xml", depthCode, (n, p) => Classify(() => RunXslt(Sheet(Deep(n)), "<doc/>", p)));
        Add("xml-stylesheet-xsl-if-nesting", "xml", depthCode, (n, p) => Classify(() => RunXslt(Sheet(Rep("<xsl:if test=\"true()\">", n) + Rep("</xsl:if>", n)), "<doc/>", p)));
        Add("xml-stylesheet-choose-nesting", "xml", depthCode, (n, p) => Classify(() => RunXslt(Sheet(Rep("<xsl:choose><xsl:otherwise>", n) + Rep("</xsl:otherwise></xsl:choose>", n)), "<doc/>", p)));
        Add("xml-source-load-only", "xml", depthOrOk, (n, p) => Classify(() => XdmTreeBuilder.Parse(Deep(n))));
        Add("xml-source-copy-of", "xml", depthOrOk, (n, p) => Classify(() => RunXslt(Sheet("<xsl:copy-of select=\".\"/>"), Deep(n), p, serialize: false)), 20_000);
        Add("xml-source-copy-of-serialize", "xml", depthOrOk, (n, p) => Classify(() => RunXslt(Sheet("<xsl:copy-of select=\".\"/>"), Deep(n), p)), 20_000);
        Add("xml-source-xpath-descendants", "xml", depthOrOk, (n, p) => Classify(() => RunXslt(Sheet("<xsl:value-of select=\"count(//*), count(//x[ancestor::x]), string-length(string(.))\"/>"), Deep(n), p)), 5_000);
        Add("xml-source-identity-templates", "xml", depthOrOk, (n, p) => Classify(() => RunXslt(Sheet("<xsl:apply-templates mode=\"id\"/>", IdentityMode), Deep(n), p)), 5_000);
        Add("xml-source-wide-attributes", "xml", depthOrOk, (n, p) => Classify(() => XdmTreeBuilder.Parse("<x " + string.Join(' ', Enumerable.Range(0, n).Select(i => $"a{i}='v'")) + "/>")), 50_000);
        Add("xml-parse-xml-function", "xml", depthOrOk, (n, p) => Classify(() => RunXPath("parse-xml('" + Deep(n) + "')", p)));
        const string NestedTemplate = "<xsl:template name=\"n\"><xsl:param name=\"d\"/><x><xsl:if test=\"$d gt 0\"><xsl:call-template name=\"n\"><xsl:with-param name=\"d\" select=\"$d - 1\"/></xsl:call-template></xsl:if></x></xsl:template>";
        Add("xml-result-tree-recursion", "recursion", depthCode, (n, p) => Classify(() => RunXslt(
            Sheet("<xsl:call-template name=\"n\"><xsl:with-param name=\"d\" select=\"" + n + "\"/></xsl:call-template>", NestedTemplate), "<doc/>", p)), 1_000_000);
        Add("xml-result-tree-recursion-moderate", "recursion", depthOrOk, (n, p) => Classify(() => RunXslt(
            Sheet("<xsl:call-template name=\"n\"><xsl:with-param name=\"d\" select=\"" + n + "\"/></xsl:call-template>", NestedTemplate), "<doc/>", p)), 1_000);
        Add("xsl-variable-chain-large", "recursion", depthOrOk, (n, p) => Classify(() => RunXslt(
            Sheet("<xsl:variable name=\"v0\" select=\"0\"/>" + string.Concat(Enumerable.Range(1, n).Select(i => $"<xsl:variable name=\"v{i}\" select=\"$v{i - 1} + 1\"/>")) + $"<xsl:value-of select=\"$v{n}\"/>"), "<doc/>", p)), 20_000);
        Add("xsl-deep-array-in-run", "recursion", depthOrOk, (n, p) => Classify(() => RunXslt(
            Sheet($"<xsl:variable name=\"a\" select=\"fold-left(1 to {n}, [], function($a, $i) {{ [$a] }})\"/><xsl:value-of select=\"deep-equal($a, $a), string-length(serialize($a, map{{'method':'json'}})), count(data($a))\"/>"), "<doc/>", p)), 200_000);
        Add("xsl-variable-chain", "recursion", depthOrOk, (n, p) => Classify(() => RunXslt(
            Sheet("<xsl:variable name=\"v0\" select=\"0\"/>" + string.Concat(Enumerable.Range(1, n).Select(i => $"<xsl:variable name=\"v{i}\" select=\"$v{i - 1} + 1\"/>")) + $"<xsl:value-of select=\"$v{n}\"/>"), "<doc/>", p)), 3_000);
        Add("xsl-global-variable-chain", "recursion", depthOrOk, (n, p) => Classify(() => RunXslt(
            Sheet($"<xsl:value-of select=\"$v{n}\"/>", "<xsl:variable name=\"v0\" select=\"0\"/>" + string.Concat(Enumerable.Range(1, n).Select(i => $"<xsl:variable name=\"v{i}\" select=\"$v{i - 1} + 1\"/>"))), "<doc/>", p)), 3_000);
        Add("xsl-evaluate-deep", "parser", ["XSEC0002", "XTDE3175"], (n, p) => Classify(() => RunXslt(
            Sheet("<xsl:evaluate xpath=\"'" + Rep("(", n) + "1" + Rep(")", n) + "'\"/>"), "<doc/>", p)));
        // Self test of the runner: this probe overflows the stack on purpose (the child process dies, the parent reports CRASH).
        Add("selftest-crash", "selftest", ["ok"], (n, p) => Classify(() => _ = Overflow(0)), 1);
        // SEC13 fixed SEC11-F1, F2, F3 and F5: only the self test crashes on purpose. The Known mechanism stays for the next finding.
        var known = new Dictionary<string, string> { ["selftest-crash"] = "SELFTEST" };
        // regex-in-run and deep-array-in-run: the same bombs as value-*/regex-nested-groups, but inside an XSLT run (big stack); the array one needs 1 000 000 levels to say anything
        Add("xsl-regex-nested-groups", "parser", depthOrOk, (n, p) => Classify(() => RunXslt(
            Sheet("<xsl:value-of select=\"matches('a', '" + Rep("(", n) + "a" + Rep(")", n) + "')\"/>"), "<doc/>", p)));
        Add("xsl-regex-nested-groups-3m", "parser", depthOrOk, (n, p) => Classify(() => RunXslt(
            Sheet("<xsl:value-of select=\"matches('a', '" + Rep("(", n) + "a" + Rep(")", n) + "')\"/>"), "<doc/>", p)), 3_000_000);
        Add("xsl-deep-array-in-run-1m", "recursion", depthOrOk, (n, p) => Classify(() => RunXslt(
            Sheet($"<xsl:variable name=\"a\" select=\"fold-left(1 to {n}, [], function($a, $i) {{ [$a] }})\"/><xsl:value-of select=\"deep-equal($a, $a), string-length(serialize($a, map{{'method':'json'}})), count(data($a))\"/>"), "<doc/>", p)), 1_000_000);
        string[] slow = ["xml-result-tree-recursion", "xsl-variable-chain", "xsl-global-variable-chain", "xsl-deep-array-in-run-1m", "xsl-regex-nested-groups-3m", "value-map-to-string"];
        // RT-13: ~270 probes; the quick (default test) run keeps a representative subset at 3900 links, the slow run all of them.
        var rt13Quick = new System.Text.RegularExpressions.Regex(
            "^rt13-(((xpath|xquery|xquery-prolog|xsl-select|xsl-global|xsl-avt)-(plus|plus-err|or|concat|union|simple-map|dynamic-call|path|predicate)-3900)"
            + "|xsl-analysis-[a-z-]+-3900|xsl-pattern-[a-z]+-3900|xsl-usewhen-3900|xsl-streamable-[a-z]+-3900|xsl-test-sort-key-3900|xsl-evaluate-plus-3900"
            + "|xpath-else-if-3900|xquery-else-if-3900|xquery-flwor-chain-3900|xquery-(function-body|where|switch|typeswitch|try-catch|element-content|string-constructor)-3900)$");
        for (int i = 0; i < l.Count; i++)
            if (slow.Contains(l[i].Name) || (l[i].Name.StartsWith("rt13-", StringComparison.Ordinal) && !rt13Quick.IsMatch(l[i].Name))) l[i] = l[i] with { Slow = true };
        for (int i = 0; i < l.Count; i++) if (known.TryGetValue(l[i].Name, out var id)) l[i] = l[i] with { Known = id };
        return l;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static int Overflow(int n) => Overflow(n + 1) + n;

    /// <summary>Runs one probe, prints flushed BEGIN/END lines and returns true when the outcome is allowed.</summary>
    public static bool Execute(Probe probe, int depth, SecurityPolicy? policy)
    {
        Console.Out.WriteLine($"BEGIN {probe.Name}");
        Console.Out.Flush();
        var sw = Stopwatch.StartNew();
        string result = probe.Run(depth, policy);
        bool pass = Array.IndexOf(probe.Allowed, result) >= 0;
        Console.Out.WriteLine($"END {probe.Name} {(pass ? "PASS" : "FAIL")} result={result} ms={sw.ElapsedMilliseconds}");
        Console.Out.Flush();
        return pass;
    }
}
