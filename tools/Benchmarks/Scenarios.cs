using System.Text;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm.Nodes;
using static Benchmarks.Data;

namespace Benchmarks;

public static class Scenarios
{
    /// <summary>All scenarios. <paramref name="scale"/> multiplies the input sizes (1 = default, about 2 MB documents).</summary>
    public static List<Scenario> All(double scale, long bigBytes)
    {
        long Mb(double mb) => (long)(mb * 1_000_000 * scale);
        int N(int n) => Math.Max(1, (int)(n * scale));
        var list = new List<Scenario>();
        void Add(string name, string group, Func<Action> setup) => list.Add(new Scenario(name, group, setup));
        void XP(string name, string expr, string kind = "flat", double mb = 2, int depth = 1000) => Add(name, "xpath", () => XPath(expr, Doc(kind, Mb(mb), depth)));

        // ---------- XPath expression evaluation ----------
        XP("xp-path-descendant", "count(//item)");
        XP("xp-path-child-steps", "count(/root/item/@name)");
        XP("xp-predicate-attr-eq", "count(//item[@cat = 'c7'])");
        XP("xp-predicate-numeric", "sum(//item[@value > 500]/@value)");
        XP("xp-predicate-position", "count(//item[position() mod 100 = 1])");
        XP("xp-predicate-last", "count(/root/item[last() - 5 < position()])");
        XP("xp-union-doc-order", "count(//item[@cat = 'c1'] | //item[@cat = 'c2'])");
        XP("xp-following-sibling", "count(/root/item[1]/following-sibling::item)");
        XP("xp-ancestor-deep", "count(//leaf/ancestor::*)", "deep", 2, 1000);
        XP("xp-descendant-deep", "count(/root//*)", "deep", 2, 1000);
        XP("xp-string-functions", "string-length(string-join(//item[position() < 5000]/upper-case(substring(@name, 1, 5)), ','))");
        XP("xp-string-contains", "count(//item[contains(@name, 'a7') or starts-with(@name, 'n9')])");
        XP("xp-regex-matches", "count(//item[matches(@name, '^n[0-9]*5$')])");
        XP("xp-tokenize-replace", "count(tokenize(replace(string-join(//item/@cat, ' '), 'c', 'x'), '\\s+'))");
        XP("xp-distinct-values", "count(distinct-values(//item/@key))");
        XP("xp-sequence-range-sum", "sum(for $i in 1 to 300000 return $i * 2)", "flat", 0.01);
        XP("xp-sequence-nested-for", "count(for $i in 1 to 400, $j in 1 to 400 return $i * $j)", "flat", 0.01);
        XP("xp-sequence-quantified", "(some $i in 1 to 500000 satisfies $i = 499999)", "flat", 0.01);
        Add("xp-early-exit", "xpath", () =>
        {
            var doc = Doc("flat", Mb(2));
            var sc = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).Build();
            var compiled = XPathExpression.Compile("string-join((string(exists(//item)), string(empty(//item)), string(exists(/root/item/@name)), string(head(//item)/@id), string((//item)[1]/@id), string(exists(//nothing))), ',')", sc);
            return () => { foreach (var _ in compiled.Evaluate(doc.Root)) { } };
        });
        Add("xp-early-exit-2", "xpath", () =>
        {
            var doc = Doc("flat", Mb(2));
            var sc = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).Build();
            var compiled = XPathExpression.Compile("string-join((string(some $i in //item satisfies $i/@id), string(boolean(//item[@cat = 'c1'])), string(not(//item[@cat = 'none'])), string(exists(//item[1])), string(exists(//item[@id][@cat = 'c1'])), string(count(//item[@cat = 'c1']))), ',')", sc);
            return () => { foreach (var _ in compiled.Evaluate(doc.Root)) { } };
        });
        XP("xp-sequence-index-of", "count(index-of(for $i in 1 to 20000 return $i mod 100, 7))", "flat", 0.01);
        Add("xp-compile-only", "xpath", () =>
        {
            const string e = "for $i in //item[@cat = ('c1','c2') and number(@value) > 10] return concat(upper-case(substring($i/@name, 1, 3)), '-', string-join($i/ancestor-or-self::*/name(), '/'))";
            return () => { for (int i = 0; i < N(500); i++) XPathExpression.Compile(e); };
        });

        // ---------- parse and compile cost versus run cost ----------
        Add("parse-flat-2mb", "parse", () => { var t = Text("flat", Mb(2)); return () => XdmTreeBuilder.Parse(t); });
        Add("parse-invoice-2mb", "parse", () => { var t = Text("invoice", Mb(2)); return () => XdmTreeBuilder.Parse(t); });
        Add("parse-deep-1000", "parse", () => { var t = Text("deep", Mb(2), 1000); return () => XdmTreeBuilder.Parse(t); });
        Add("parse-wide-2mb", "parse", () => { var t = Text("wide", Mb(2)); return () => XdmTreeBuilder.Parse(t); });
        Add("compile-small-stylesheet", "compile", () =>
        {
            var xsl = Sheet("<xsl:template match='/'><out><xsl:value-of select='count(//item)'/></out></xsl:template>");
            return () => { for (int i = 0; i < N(50); i++) Compile(xsl); };
        });
        Add("compile-100-templates", "compile", () => { var xsl = ManyTemplates(100); return () => Compile(xsl); });
        Add("compile-1000-templates", "compile", () => { var xsl = ManyTemplates(1000); return () => Compile(xsl); });
        Add("compile-large-realistic", "compile", () => { var xsl = InvoiceSheet(); return () => { for (int i = 0; i < N(20); i++) Compile(xsl); }; });

        // ---------- XSLT transforms ----------
        void XS(string name, string decls, string kind = "flat", double mb = 2, bool serialize = false, int depth = 1000, string group = "xslt") =>
            Add(name, group, () => RunXslt(Sheet(decls), Doc(kind, Mb(mb), depth), serialize));

        XS("xs-identity-apply-templates", "<xsl:template match='@*|node()'><xsl:copy><xsl:apply-templates select='@*|node()'/></xsl:copy></xsl:template>");
        XS("xs-templates-modes", "<xsl:mode name='m' on-no-match='shallow-skip'/><xsl:template match='/'><xsl:apply-templates select='//item' mode='m'/></xsl:template><xsl:template match='item[@value > 500]' mode='m' priority='2'><hi><xsl:value-of select='@id'/></hi></xsl:template><xsl:template match='item' mode='m'><lo><xsl:value-of select='@id'/></lo></xsl:template>");
        XS("xs-for-each", "<xsl:template match='/'><out><xsl:for-each select='/root/item'><r id='{@id}' v='{@value * 2}'><xsl:value-of select='.'/></r></xsl:for-each></out></xsl:template>");
        XS("xs-sort-numeric", "<xsl:template match='/'><out><xsl:for-each select='/root/item'><xsl:sort select='@value' data-type='number'/><xsl:sort select='@id' data-type='number' order='descending'/><r><xsl:value-of select='@id'/></r></xsl:for-each></out></xsl:template>");
        XS("xs-sort-string", "<xsl:template match='/'><out><xsl:for-each select='/root/item'><xsl:sort select='@name'/><r><xsl:value-of select='@id'/></r></xsl:for-each></out></xsl:template>");
        XS("xs-group-by", "<xsl:template match='/'><out><xsl:for-each-group select='/root/item' group-by='@key'><g k='{current-grouping-key()}' n='{count(current-group())}' s='{sum(current-group()/@value)}'/></xsl:for-each-group></out></xsl:template>");
        XS("xs-group-adjacent", "<xsl:template match='/'><out><xsl:for-each-group select='/root/item' group-adjacent='@cat'><g n='{count(current-group())}'/></xsl:for-each-group></out></xsl:template>");
        XS("xs-group-starting-with", "<xsl:template match='/'><out><xsl:for-each-group select='/root/item' group-starting-with='item[@value &lt; 20]'><g n='{count(current-group())}'/></xsl:for-each-group></out></xsl:template>");
        XS("xs-keys", "<xsl:key name='k' match='item' use='@key'/><xsl:variable name='root' select='/'/><xsl:template match='/'><out><xsl:for-each select='distinct-values(/root/item/@cat)'><xsl:variable name='c' select='.'/><c><xsl:value-of select='count(key(\"k\", concat(\"k\", position() * 3), $root))'/></c></xsl:for-each><xsl:for-each select='1 to 20000'><xsl:value-of select='count(key(\"k\", concat(\"k\", . mod 5000), $root))'/></xsl:for-each></out></xsl:template>");
        XS("xs-number-any", "<xsl:template match='/'><out><xsl:for-each select='/root/item'><n><xsl:number level='any' count='item' format='1'/></n></xsl:for-each></out></xsl:template>", mb: 0.02);
        XS("xs-number-any-600", "<xsl:template match='/'><out><xsl:for-each select='/root/item'><n><xsl:number level='any' count='item' format='1'/></n></xsl:for-each></out></xsl:template>", mb: 0.05);
        XS("xs-number-single", "<xsl:template match='/'><out><xsl:apply-templates select='//line'/></out></xsl:template><xsl:template match='line'><n><xsl:number level='single' count='line' format='a'/></n></xsl:template>", "invoice");
        XS("xs-format-number", "<xsl:template match='/'><out><xsl:for-each select='/root/item'><n><xsl:value-of select='format-number(@value * 1234.567, \"#,##0.00\")'/></n></xsl:for-each></out></xsl:template>");
        XS("xs-format-datetime", "<xsl:template match='/'><out><xsl:for-each select='1 to 20000'><d><xsl:value-of select='format-dateTime(xs:dateTime(\"2025-01-01T10:00:00\") + xs:dayTimeDuration(\"PT1H\") * ., \"[Y0001]-[M01]-[D01] [H01]:[m01]\")'/></d></xsl:for-each></out></xsl:template>", "flat", 0.01);
        XS("xs-format-integer", "<xsl:template match='/'><out><xsl:for-each select='1 to 20000'><d><xsl:value-of select='format-integer(., \"w\")'/></d></xsl:for-each></out></xsl:template>", "flat", 0.01);
        XS("xs-regex-analyze-string", "<xsl:template match='/'><out><xsl:for-each select='/root/item'><xsl:analyze-string select='@name' regex='[0-9]+'><xsl:matching-substring><m><xsl:value-of select='regex-group(0)'/></m></xsl:matching-substring></xsl:analyze-string></xsl:for-each></out></xsl:template>");
        XS("xs-regex-replace", "<xsl:template match='/'><out><xsl:for-each select='/root/item'><r><xsl:value-of select='replace(@name, \"([a-z])([0-9])\", \"$2$1\")'/></r></xsl:for-each></out></xsl:template>");
        XS("xs-maps-arrays", "<xsl:variable name='m' select='map:merge(for $i in 1 to 20000 return map { \"k\" || $i : $i })'/><xsl:template match='/'><out><xsl:for-each select='1 to 20000'><v><xsl:value-of select='$m(\"k\" || .)'/></v></xsl:for-each><xsl:value-of select='array:size(array:join(for $i in 1 to 2000 return [1 to 10]))'/></out></xsl:template>", "flat", 0.01);
        XS("xs-iterate", "<xsl:template match='/'><out><xsl:iterate select='/root/item'><xsl:param name='sum' select='0'/><xsl:on-completion><total><xsl:value-of select='$sum'/></total></xsl:on-completion><xsl:next-iteration><xsl:with-param name='sum' select='$sum + @value'/></xsl:next-iteration></xsl:iterate></out></xsl:template>");
        Add("xs-merge", "xslt", () =>
        {
            var exe = Compile(Sheet("<xsl:template match='/'><out><xsl:merge><xsl:merge-source name='a' select='/root/item[@id mod 2 = 0]'><xsl:merge-key select='xs:integer(@id)'/></xsl:merge-source><xsl:merge-source name='b' select='/root/item[@id mod 2 = 1]'><xsl:merge-key select='xs:integer(@id)'/></xsl:merge-source><xsl:merge-action><m n='{count(current-merge-group())}'/></xsl:merge-action></xsl:merge></out></xsl:template>"));
            return Transform(exe, Doc("flat", Mb(2)));
        });
        XS("xs-invoice-realistic", InvoiceDecls(), "invoice", 2, serialize: true, group: "realistic");
        XS("xs-keys-invoice-lookup", "<xsl:key name='by-sku' match='line' use='@sku'/><xsl:variable name='root' select='/'/><xsl:template match='/'><out><xsl:for-each select='distinct-values(//line/@sku)'><s sku='{.}' n='{count(key(\"by-sku\", ., $root))}'/></xsl:for-each></out></xsl:template>", "invoice");

        // ---------- serialization ----------
        const string identity = "<xsl:template match='@*|node()'><xsl:copy><xsl:apply-templates select='@*|node()'/></xsl:copy></xsl:template>";
        Add("ser-xml", "serialize", () => SerializeOnly(identity, "flat", Mb(2), ""));
        Add("ser-xml-indent", "serialize", () => SerializeOnly(identity, "flat", Mb(2), "<xsl:output indent='yes'/>"));
        Add("ser-html", "serialize", () => SerializeOnly(identity, "flat", Mb(2), "<xsl:output method='html'/>"));
        Add("ser-text", "serialize", () => SerializeOnly("<xsl:template match='/'><xsl:for-each select='//item'><xsl:value-of select='@id'/><xsl:text>,</xsl:text><xsl:value-of select='@name'/><xsl:text>&#10;</xsl:text></xsl:for-each></xsl:template>", "flat", Mb(2), "<xsl:output method='text'/>"));
        Add("ser-json", "serialize", () => SerializeOnly("<xsl:template match='/'><xsl:sequence select='array { for $i in //item[position() &lt; 20000] return map { \"id\": xs:integer($i/@id), \"name\": string($i/@name) } }'/></xsl:template>", "flat", Mb(2), "<xsl:output method='json'/>"));

        // ---------- stress ----------
        Add("st-recursion-named-template-5000", "stress", () => RunXslt(Sheet("<xsl:template name='r'><xsl:param name='n' select='0'/><xsl:if test='$n &lt; 5000'><xsl:call-template name='r'><xsl:with-param name='n' select='$n + 1'/></xsl:call-template></xsl:if><xsl:if test='$n = 5000'><done/></xsl:if></xsl:template>"), null, initialTemplate: "r"));
        Add("st-recursion-function-5000", "stress", () => RunXslt(Sheet("<xsl:function name='f:sum'><xsl:param name='n' as='xs:integer'/><xsl:sequence select='if ($n = 0) then 0 else $n + f:sum($n - 1)'/></xsl:function><xsl:template name='main'><out><xsl:value-of select='f:sum(5000)'/></out></xsl:template>"), null, initialTemplate: "main"));
        Add("st-recursion-tail-100000", "stress", () => RunXslt(Sheet("<xsl:function name='f:loop'><xsl:param name='n' as='xs:integer'/><xsl:param name='acc' as='xs:integer'/><xsl:sequence select='if ($n = 0) then $acc else f:loop($n - 1, $acc + $n)'/></xsl:function><xsl:template name='main'><out><xsl:value-of select='f:loop(100000, 0)'/></out></xsl:template>"), null, initialTemplate: "main"));
        Add("st-deep-apply-templates-1000", "stress", () => RunXslt(Sheet("<xsl:template match='*'><xsl:copy><xsl:apply-templates/></xsl:copy></xsl:template>"), Doc("deep", Mb(1), 1000)));
        Add("st-deep-apply-templates-3000", "stress", () => RunXslt(Sheet("<xsl:template match='*'><xsl:copy><xsl:apply-templates/></xsl:copy></xsl:template>"), Doc("deep", Mb(1), 3000)));
        Add("st-large-sequence-1m", "stress", () => RunXslt(Sheet("<xsl:template name='main'><out><xsl:value-of select='sum(1 to 1000000)'/>,<xsl:value-of select='count((1 to 1000000)[. mod 3 = 0])'/></out></xsl:template>"), null, initialTemplate: "main"));
        Add("st-large-string-join-200k", "stress", () => RunXslt(Sheet("<xsl:template name='main'><out><xsl:value-of select='string-length(string-join(for $i in 1 to 200000 return string($i), \",\"))'/></out></xsl:template>"), null, initialTemplate: "main"));
        Add("st-wide-document-apply", "stress", () => RunXslt(Sheet("<xsl:template match='/root'><out><xsl:apply-templates/></out></xsl:template><xsl:template match='e'><x><xsl:value-of select='@i'/></x></xsl:template>"), Doc("wide", Mb(2))));
        Add("st-wide-position-last", "stress", () => RunXslt(Sheet("<xsl:template match='/root'><out><xsl:for-each select='e[position() mod 50 = 0]'><x p='{position()}' l='{last()}'/></xsl:for-each></out></xsl:template>"), Doc("wide", Mb(2))));
        Add("st-many-templates-1000", "stress", () =>
        {
            var sb = new StringBuilder("<root>");
            for (int i = 0; i < 20000; i++) sb.Append($"<t{i % 1000} a='{i}'/>");
            sb.Append("</root>");
            return RunXslt(ManyTemplatesSheet(1000), XdmTreeBuilder.Parse(sb.ToString()));
        });
        Add("st-group-500k-items", "stress", () =>
        {
            var doc = Doc("flat", Mb(40));   // ~500,000 items at scale 1
            return RunXslt(Sheet("<xsl:template match='/'><out><xsl:for-each-group select='/root/item' group-by='@name'><g n='{count(current-group())}'/></xsl:for-each-group></out></xsl:template>"), doc);
        });
        Add("st-keys-500k-items", "stress", () =>
        {
            var doc = Doc("flat", Mb(40));
            return RunXslt(Sheet("<xsl:key name='k' match='item' use='@name'/><xsl:variable name='root' select='/'/><xsl:template match='/'><out><xsl:for-each select='1 to 20000'><xsl:value-of select='count(key(\"k\", concat(\"n\", .), $root))'/></xsl:for-each></out></xsl:template>"), doc);
        });
        Add("st-sort-500k-items", "stress", () =>
        {
            var doc = Doc("flat", Mb(40));
            return RunXslt(Sheet("<xsl:template match='/'><out><xsl:for-each select='/root/item'><xsl:sort select='xs:integer(@value)'/><xsl:sort select='@name'/><x/></xsl:for-each></out></xsl:template>"), doc);
        });
        Add("st-batch-2000-small-docs", "stress", () =>
        {
            var exe = Compile(Sheet("<xsl:template match='/'><out><xsl:for-each select='//item'><r><xsl:value-of select='@id'/></r></xsl:for-each></out></xsl:template>"));
            var docs = new string[200];
            for (int i = 0; i < docs.Length; i++) docs[i] = Generator.ToText("flat", 2000, i);
            return () =>
            {
                for (int i = 0; i < N(2000); i++)
                {
                    var t = exe.CreateTransformation();
                    t.InitialContextItem = XdmTreeBuilder.Parse(docs[i % docs.Length]).Root;
                    _ = t.Transform().Serialize();
                }
            };
        });
        Add("st-concurrent-4-threads", "stress", () =>
        {
            var exe = Compile(Sheet("<xsl:template match='/'><out><xsl:for-each-group select='//item' group-by='@cat'><g n='{count(current-group())}'/></xsl:for-each-group></out></xsl:template>"));
            var doc = Doc("flat", Mb(0.2));
            return () =>
            {
                var tasks = Enumerable.Range(0, 4).Select(_ => Task.Factory.StartNew(() =>
                {
                    for (int i = 0; i < N(50); i++) { var t = exe.CreateTransformation(); t.InitialContextItem = doc.Root; t.Transform(); }
                }, TaskCreationOptions.LongRunning)).ToArray();
                Task.WaitAll(tasks);
            };
        });
        if (bigBytes > 0)
            Add($"big-file-parse-{bigBytes / 1_000_000}mb", "big", () =>
            {
                var path = Path.Combine(Path.GetTempPath(), $"xslt-bench-big-{bigBytes}.xml");
                if (!File.Exists(path)) Generator.WriteFile("flat", bigBytes, path);
                return () => { using var fs = File.OpenRead(path); XdmTreeBuilder.Load(fs); };
            });
        ExtensionBench.AddScenarios(list, scale);
        return list;
    }

    private static string ManyTemplates(int n) => ManyTemplatesSheet(n);

    private static string ManyTemplatesSheet(int n)
    {
        var sb = new StringBuilder("<xsl:template match='/root'><out><xsl:apply-templates/></out></xsl:template>");
        for (int i = 0; i < n; i++) sb.Append($"<xsl:template match='t{i}'><x><xsl:value-of select='@a'/></x></xsl:template><xsl:template match='t{i}[@a = \"{i}\"]' priority='3'><y><xsl:value-of select='@a'/></y></xsl:template>");
        return Sheet(sb.ToString());
    }

    private static Action SerializeOnly(string decls, string kind, long bytes, string output)
    {
        var exe = Compile(Sheet(output + decls));
        var doc = Doc(kind, bytes);
        var t = exe.CreateTransformation();
        t.InitialContextItem = doc.Root;
        var result = t.Transform();
        return () => { _ = result.Serialize(); };
    }

    /// <summary>A realistic invoice-to-report stylesheet: templates, grouping, keys, sorting, number formatting, string functions.</summary>
    internal static string InvoiceDecls() => """
        <xsl:output indent='yes'/>
        <xsl:key name='by-customer' match='invoice' use='@customer'/>
        <xsl:function name='f:total' as='xs:decimal'><xsl:param name='inv' as='element(invoice)'/><xsl:sequence select='sum($inv/line/(xs:decimal(@price) * xs:integer(@qty)))'/></xsl:function>
        <xsl:template match='/invoices'>
          <report count='{count(invoice)}'>
            <xsl:for-each-group select='invoice' group-by='@currency'>
              <xsl:sort select='current-grouping-key()'/>
              <currency code='{current-grouping-key()}' total='{format-number(sum(current-group()/f:total(.)), "#,##0.00")}'>
                <xsl:for-each-group select='current-group()' group-by='substring(@date, 1, 7)'>
                  <xsl:sort select='current-grouping-key()'/>
                  <month m='{current-grouping-key()}' n='{count(current-group())}'/>
                </xsl:for-each-group>
              </currency>
            </xsl:for-each-group>
            <xsl:apply-templates select='invoice[position() &lt;= 2000]'><xsl:sort select='f:total(.)' data-type='number' order='descending'/></xsl:apply-templates>
          </report>
        </xsl:template>
        <xsl:template match='invoice'>
          <inv no='{header/number}' total='{format-number(f:total(.), "0.00")}' customer-invoices='{count(key("by-customer", @customer))}'>
            <xsl:apply-templates select='line'/>
            <note><xsl:value-of select='upper-case(normalize-space(header/note))'/></note>
          </inv>
        </xsl:template>
        <xsl:template match='line'><l sku='{@sku}' sum='{xs:decimal(@price) * xs:integer(@qty)}'><xsl:value-of select='substring-before(., " alpha")'/></l></xsl:template>
        """;
    private static string InvoiceSheet() => Sheet(InvoiceDecls());
}
