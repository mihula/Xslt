using System.Diagnostics;
using System.Text;
using Xslt.Transform;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XQuery;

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

    internal static XsltTransformation Prepare(string xsl, string xml, SecurityPolicy? policy)
    {
        var o = new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30 };
        if (policy != null) o.Security = XsltSecurityOptions.From(policy);
        var exe = new XsltCompiler(o).Compile(new Uri("file:///test/main.xsl"), new MemoryStream(Encoding.UTF8.GetBytes(xsl)));
        var t = exe.CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse(xml).Root;
        if (policy != null) t.Security = XsltSecurityOptions.From(policy);
        t.MessageHandler = _ => { };
        t.ResultDocumentHandler = (_, _) => { };
        return t;
    }

    internal static void RunXslt(string xsl, string xml, SecurityPolicy? policy, bool serialize = true)
    {
        var r = Prepare(xsl, xml, policy).Transform();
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
        Add("xquery-recursive-function", "recursion", depthCode, (n, p) => Classify(() => RunXQuery("declare function local:f($n) { local:f($n + 1) + 1 }; local:f(1)", p)), 1);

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
        var known = new Dictionary<string, string>
        {
            ["value-deep-equal-array"] = "SEC11-F1", ["value-flatten-array"] = "SEC11-F1", ["value-serialize-json-array"] = "SEC11-F1", ["value-serialize-adaptive-array"] = "SEC11-F1",
            ["value-atomize-array"] = "SEC11-F1", ["value-deep-equal-map"] = "SEC11-F1", ["value-serialize-json-map"] = "SEC11-F1", ["xsl-deep-array-in-run"] = "SEC11-F1",
            ["regex-nested-groups"] = "SEC11-F2", ["parse-json-deep-objects"] = "SEC11-F5",
            ["xsl-variable-chain-large"] = "SEC11-F3", ["xsl-deep-array-in-run-1m"] = "SEC11-F1", ["xsl-regex-nested-groups-3m"] = "SEC11-F2", ["selftest-crash"] = "SELFTEST",
        };
        // regex-in-run and deep-array-in-run: the same bombs as value-*/regex-nested-groups, but inside an XSLT run (big stack); the array one needs 1 000 000 levels to say anything
        Add("xsl-regex-nested-groups", "parser", depthOrOk, (n, p) => Classify(() => RunXslt(
            Sheet("<xsl:value-of select=\"matches('a', '" + Rep("(", n) + "a" + Rep(")", n) + "')\"/>"), "<doc/>", p)));
        Add("xsl-regex-nested-groups-3m", "parser", depthOrOk, (n, p) => Classify(() => RunXslt(
            Sheet("<xsl:value-of select=\"matches('a', '" + Rep("(", n) + "a" + Rep(")", n) + "')\"/>"), "<doc/>", p)), 3_000_000);
        Add("xsl-deep-array-in-run-1m", "recursion", depthOrOk, (n, p) => Classify(() => RunXslt(
            Sheet($"<xsl:variable name=\"a\" select=\"fold-left(1 to {n}, [], function($a, $i) {{ [$a] }})\"/><xsl:value-of select=\"deep-equal($a, $a), string-length(serialize($a, map{{'method':'json'}})), count(data($a))\"/>"), "<doc/>", p)), 1_000_000);
        string[] slow = ["xml-result-tree-recursion", "xsl-variable-chain", "xsl-global-variable-chain", "xsl-deep-array-in-run-1m", "xsl-regex-nested-groups-3m", "value-map-to-string"];
        for (int i = 0; i < l.Count; i++) if (slow.Contains(l[i].Name)) l[i] = l[i] with { Slow = true };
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
