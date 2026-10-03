using Xslt.Transform;
using System.Globalization;
using System.Text;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Extensions;
using Xslt.XPath.Functions;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Acme.Functions
{
    /// <summary>Sample for the AddAssembly section of docs/extension-functions.md: a static class found by the assembly scan.</summary>
    [XPathNamespace("urn:acme:text")]
    public static class TextFunctions
    {
        [XPathFunction("shout", Deterministic = true)]
        public static string Shout(string s) => s.ToUpperInvariant() + "!";

        [XPathFunction("initials")]
        public static string Initials(string name) => string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => w[0]));
    }
}

namespace Xslt.Consumer.Tests
{
    /// <summary>
    /// Package EX8: every code sample of docs/extension-functions.md is compiled and run here and the documented output is asserted. When a sample in the
    /// guide changes, change the matching test (the test names say which section they belong to).
    /// </summary>
    public class ExtensionFunctionsGuideTests
    {
        // ------------------------------------------------------------------------------------------------ shared helpers

        private const string Ns = "urn:acme:fn";

        /// <summary>The stylesheet wrapper the guide uses for its snippets: a template body inside a template matching the document node.</summary>
        private static string Sheet(string body, string decls = "", string attrs = "") =>
            $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\" xmlns:acme=\"{Ns}\" xmlns:err=\"http://www.w3.org/2005/xqt-errors\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" exclude-result-prefixes=\"acme err xs\" {attrs}>" +
            $"<xsl:output method=\"text\"/>{decls}<xsl:template match=\"/\">{body}</xsl:template></xsl:stylesheet>";

        private static string Run(ExtensionFunctionSet set, string body, string decls = "", string xml = "<doc/>", Action<XsltTransformation>? setup = null, string attrs = "") =>
            T.Out(Sheet(body, decls, attrs), xml, setup, new XsltCompilerOptions { Security = XsltSecurityOptions.Legacy, ExtensionFunctions = set });

        private static string? Code(ExtensionFunctionSet set, string body, string decls = "", Action<XsltTransformation>? setup = null)
        {
            try { Run(set, body, decls, setup: setup); return null; }
            catch (XPathErrorException e) { return e.ErrorCode; }
        }

        private static string Eval(ExtensionFunctionSet set, string xpath, IItem? item = null)
        {
            var sc = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).AddNamespace("acme", Ns).AddExtensionFunctions(set).Build();
            return string.Join(" ", XPathExpression.Compile(xpath, sc).Evaluate(item).Select(i => i.StringValue));
        }

        private static string? EvalCode(ExtensionFunctionSet set, string xpath)
        {
            try { Eval(set, xpath); return null; }
            catch (XPathErrorException e) { return e.ErrorCode; }
        }

        private static string? RegistrationCode(Action register)
        {
            try { register(); return null; }
            catch (ExtensionRegistrationException e) { return e.ErrorCode; }
        }

        private sealed class Provider(params object[] services) : IServiceProvider
        {
            public int Requests;
            public object? GetService(Type t) { Requests++; return services.FirstOrDefault(t.IsInstanceOfType); }
        }

        // ------------------------------------------------------------------------------------------------ 2. quick start

        [Fact]
        [DocSample("docs/extension-functions.md", 1)]
        public void QuickStart_DelegateRegistrationAndTransformation()
        {
            // --- guide: "Quick start"
            var ext = new ExtensionFunctionSetBuilder()
                .Namespace("urn:acme:fn", ns => ns
                    .Function("slug", (string s) => s.Trim().ToLowerInvariant().Replace(' ', '-'), o => o.Deterministic())
                    .Function("round-to", (decimal v, int places) => Math.Round(v, places), o => o.Deterministic())
                    .Function("where", (ExtensionContext c) => c.Position + "/" + c.Size))
                .Build();

            const string stylesheet = """
                <xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform"
                                xmlns:acme="urn:acme:fn" exclude-result-prefixes="acme">
                  <xsl:output method="text"/>
                  <xsl:template match="/">
                    <xsl:value-of select="acme:slug('  Hello World '), acme:round-to(3.14159, 2)"/>
                    <xsl:text>|</xsl:text>
                    <xsl:for-each select="('a', 'b')"><xsl:value-of select="acme:where()"/>;</xsl:for-each>
                  </xsl:template>
                </xsl:stylesheet>
                """;

            var options = new XsltCompilerOptions { ExtensionFunctions = ext };
            XsltExecutable compiled = new XsltCompiler(options).Compile(new Uri("file:///acme/report.xsl"), new MemoryStream(Encoding.UTF8.GetBytes(stylesheet)));
            XsltTransformation t = compiled.CreateTransformation();
            t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
            string output = t.Transform().Serialize();
            // --- end

            Assert.Equal("hello-world 3.14|1/2;2/2;", output);
        }

        [Fact]
        [DocSample("docs/extension-functions.md", 2)]
        public void QuickStart_XPathOnlyHost()
        {
            var ext = new ExtensionFunctionSetBuilder()
                .Namespace("urn:acme:fn", ns => ns.Function("slug", (string s) => s.Trim().ToLowerInvariant().Replace(' ', '-')))
                .Build();

            // --- guide: "Using the set without XSLT"
            StaticContext context = StaticContext.CreateBuilder()
                .LanguageVersion(XPathLanguageVersion.XPath31)    // the default level is XPath 2.0
                .AddNamespace("acme", "urn:acme:fn")
                .AddExtensionFunctions(ext)
                .Build();
            XdmSequence result = XPathExpression.Compile("acme:slug('Hello World')", context).Evaluate((IItem?)null);
            // --- end

            Assert.Equal("hello-world", result[0].StringValue);
            // function-lookup works in plain XPath; function-available is an XSLT function
            Assert.Equal("1", Eval(ext, "function-arity(function-lookup(QName('urn:acme:fn', 'slug'), 1))"));
            Assert.Equal("hello", Eval(ext, "acme:slug#1('HELLO')"));
        }

        [Fact]
        [DocSample("src/Xslt.Transform/README.nuget.md", 2)]
        public void NuGetReadme_TransformExample()
        {
            var stylesheetStream = new MemoryStream(Encoding.UTF8.GetBytes(Sheet("<xsl:value-of select=\"acme:slug('Hello World')\"/>")));
            // --- Xslt.Transform README.nuget.md
            var functions = new ExtensionFunctionSetBuilder()
                .Namespace("urn:acme:fn", ns => ns
                    .Function("slug", (string s) => s.Trim().ToLowerInvariant().Replace(' ', '-')))
                .Build();

            // the stylesheet declares xmlns:acme="urn:acme:fn" and calls acme:slug('Hello World')
            var executable = new XsltCompiler(new XsltCompilerOptions { ExtensionFunctions = functions })
                .Compile(new Uri("file:///stylesheet.xsl"), stylesheetStream);
            // --- end
            var run = executable.CreateTransformation();
            run.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
            Assert.Equal("hello-world", run.Transform().Serialize());
        }

        [Fact]
        [DocSample("src/Xslt.XPath/README.nuget.md", 2)]
        public void NuGetReadme_XPathExample()
        {
            // --- Xslt.XPath README.nuget.md
            var functions = new ExtensionFunctionSetBuilder()
                .Namespace("urn:acme:fn", ns => ns
                    .Function("slug", (string s) => s.Trim().ToLowerInvariant().Replace(' ', '-')))
                .Build();

            StaticContext context = StaticContext.CreateBuilder()
                .LanguageVersion(XPathLanguageVersion.XPath31)
                .AddNamespace("acme", "urn:acme:fn")
                .AddExtensionFunctions(functions)
                .Build();
            XdmSequence result = XPathExpression.Compile("acme:slug('Hello World')", context).Evaluate((IItem?)null);
            // --- end
            Assert.Equal("hello-world", result[0].StringValue);
        }

        // ------------------------------------------------------------------------------------------------ 3. registration styles

        public interface ITaxService { decimal Rate(string country); }

        private sealed class FixedTax(decimal rate) : ITaxService { public decimal Rate(string country) => country == "DE" ? 0.19m : rate; }

        // --- guide: "Attributes: Type<T>()"
        [XPathNamespace("urn:acme:fn")]
        public sealed class AcmeFunctions(ITaxService tax)
        {
            [XPathFunction("vat")]                                      // name defaults to kebab-case of the method name
            public decimal Vat(decimal net, string? country = null)     // optional parameter: arities 1 and 2
                => net * tax.Rate(country ?? "CZ");

            [XPathFunction("concat-all")]
            public string ConcatAll(params string[] parts) => string.Concat(parts);   // variadic

            [XPathFunction("sum-weights", Deterministic = true, Streamability = ExtensionStreamability.Motionless)]
            [return: XPathType("xs:double")]
            public double Sum(IReadOnlyList<double> weights) => weights.Sum();
        }
        // --- end

        [Fact]
        [DocSample("docs/extension-functions.md", 3, 9)]
        public void Registration_Delegate_TypedBuilderRawAndMethodInfo()
        {
            // --- guide: "Delegates"
            var set = new ExtensionFunctionSetBuilder()
                .Function("urn:acme:fn", "upper", (string s) => s.ToUpperInvariant())                  // explicit parameter types
                .Function<string, string>("urn:acme:fn", "bang", s => s + "!")                         // implicit lambda: typed overload
                .Namespace("urn:acme:fn", ns => ns
                    .Function("twice", (long n) => n * 2)
                    .Function("pi", () => Math.PI))
                .Build();
            // --- end
            Assert.Equal("ABC hi! 14 3.141592653589793", Run(set, "<xsl:value-of select=\"acme:upper('abc'), acme:bang('hi'), acme:twice(7), acme:pi()\"/>"));

            // --- guide: "Methods and static classes"
            var method = new ExtensionFunctionSetBuilder()
                .Function("urn:acme:fn", "max", typeof(Math).GetMethod(nameof(Math.Max), [typeof(long), typeof(long)])!)
                .Build();
            // --- end
            Assert.Equal("9", Run(method, "<xsl:value-of select=\"acme:max(4, 9)\"/>"));
        }

        // --- guide: "Raw functions" (FINDING API1-F1, see the Skip reason; the sample below is the guide's text, kept as a comment because it cannot compile)
        //   var raw = new ExtensionFunctionSetBuilder()
        //       .RawFunction("urn:acme:fn", "count-args", 0, -1, (ExtensionContext context, ISequence[] args) => XsInteger.Of(args.Length))
        //       .RawFunction("urn:acme:fn", "first", 1, 1, (context, args) => args[0].Count == 0 ? XdmSequence.Empty : XdmSequence.Of(args[0].First()),
        //           new FunctionSignature([new SequenceType(null, null, '*', IsAnyItem: true)], new SequenceType(null, null, '?', IsAnyItem: true)))
        //       .Build();
        // --- end
        [Fact(Skip = "FINDING API1-F1: docs/extension-functions.md 'Raw functions' (lines ~104-114) documents ExtensionFunctionSetBuilder.RawFunction, FunctionSignature and Xslt.XPath.Ast.SequenceType, all internal since R2d (c4c4742); the sample does not compile for a consumer.")]
        [DocSample("docs/extension-functions.md", 4)]
        public void Registration_RawFunctions_GuideSampleDoesNotCompileForConsumers() { }

        [Fact]
        [DocSample("docs/extension-functions.md", 5, 6)]
        public void Registration_Attributes_InstanceAndServiceProvider()
        {
            // --- guide: "Attributes: a shared instance"
            var withInstance = new ExtensionFunctionSetBuilder()
                .Type(new AcmeFunctions(new FixedTax(0.21m)))     // bound to this instance: shared, must be thread-safe
                .Build();
            // --- end
            Assert.Equal("21 19 abc 6", Run(withInstance, "<xsl:value-of select=\"acme:vat(100), acme:vat(100, 'DE'), acme:concat-all('a', 'b', 'c'), acme:sum-weights((1, 2, 3))\"/>"));
        }

        [Fact]
        [DocSample("docs/extension-functions.md", 7)]
        public void Registration_Attributes_InstanceFromTheServiceProvider()
        {
            // --- guide: "Attributes: instance from a service provider"
            var set = new ExtensionFunctionSetBuilder()
                .Type<AcmeFunctions>()                            // instance methods ask the service provider for an AcmeFunctions
                .Build();
            var provider = new Provider(new AcmeFunctions(new FixedTax(0.21m)));   // in an application: your DI container's scope
            // --- end
            string output = Run(set, "<xsl:value-of select=\"acme:vat(100)\"/>", setup: t => t.Services = provider);
            Assert.Equal("21", output);
            Assert.Equal("XEXT0016", Code(set, "<xsl:value-of select=\"acme:vat(100)\"/>"));     // no provider: no instance, the engine never constructs one
        }

        [Fact]
        [DocSample("docs/extension-functions.md", 18)]
        public void Registration_Factory_Lifetimes()
        {
            // --- guide: "Instance lifetimes"
            var perRun = new ExtensionFunctionSetBuilder()
                .Type<CounterFunctions>(sp => new CounterFunctions(), ExtensionLifetime.PerTransformation)
                .Build();
            // --- end
            const string body = "<xsl:value-of select=\"acme:next(), acme:next(), acme:next()\"/>";
            Assert.Equal("1 2 3", Run(perRun, body));
            Assert.Equal("1 2 3", Run(perRun, body));          // a new transformation: a new instance

            var shared = new ExtensionFunctionSetBuilder().Type<CounterFunctions>(sp => new CounterFunctions(), ExtensionLifetime.Singleton).Build();
            Assert.Equal("1 2 3", Run(shared, body));
            Assert.Equal("4 5 6", Run(shared, body));          // one instance for every transformation of the set

            var perCall = new ExtensionFunctionSetBuilder().Type<CounterFunctions>(sp => new CounterFunctions(), ExtensionLifetime.PerCall).Build();
            Assert.Equal("1 1 1", Run(perCall, body));
        }

        [XPathNamespace("urn:acme:fn")]
        public sealed class CounterFunctions
        {
            private int _n;
            [XPathFunction("next")] public long Next() => ++_n;
        }

        [Fact]
        [DocSample("docs/extension-functions.md", 8)]
        public void Registration_AddAssembly_ScansOnlyWhatTheHostAsksFor()
        {
            // --- guide: "AddAssembly"
            var set = new ExtensionFunctionSetBuilder()
                .AddAssembly(typeof(Acme.Functions.TextFunctions).Assembly, t => t.Namespace == "Acme.Functions")
                .Build();
            // --- end
            Assert.Equal(["urn:acme:text"], set.Namespaces);
            Assert.Equal("HI! JD", Eval(set, "Q{urn:acme:text}shout('hi'), Q{urn:acme:text}initials('John Doe')"));
        }

        // ------------------------------------------------------------------------------------------------ 4. namespaces

        [Fact]
        [DocSample("docs/extension-functions.md", 10, 11, 12)]
        public void Namespaces_ReservedSetAllowListAndDuplicates()
        {
            // --- guide: "Namespaces"
            Assert.Contains("http://www.w3.org/2005/xpath-functions", ExtensionFunctionSetBuilder.ReservedNamespaces);
            // --- end
            Assert.Equal(11, ExtensionFunctionSetBuilder.ReservedNamespaces.Count);
            foreach (var ns in new[]
            {
                "http://www.w3.org/2005/xpath-functions", "http://www.w3.org/2001/XMLSchema", "http://www.w3.org/2001/XMLSchema-instance",
                "http://www.w3.org/2005/xpath-functions/math", "http://www.w3.org/2005/xpath-functions/map", "http://www.w3.org/2005/xpath-functions/array",
                "http://www.w3.org/1999/XSL/Transform", "http://www.w3.org/2005/xqt-errors", "http://www.w3.org/XML/1998/namespace",
                "http://www.w3.org/2005/xquery-local-functions", "http://exslt.org/common",
            })
                Assert.Contains(ns, ExtensionFunctionSetBuilder.ReservedNamespaces);

            Assert.Equal("XEXT0012", RegistrationCode(() => new ExtensionFunctionSetBuilder().Function("http://www.w3.org/2005/xpath-functions", "mine", () => 1)));
            Assert.Equal("XEXT0012", RegistrationCode(() => new ExtensionFunctionSetBuilder().Function("", "mine", () => 1)));

            // --- guide: "Namespaces: allow-list"
            var builder = new ExtensionFunctionSetBuilder().AllowNamespaces("urn:acme:fn");
            builder.Function("urn:acme:fn", "ok", () => 1);              // fine
            // builder.Function("urn:other", "no", () => 1);             // XEXT0014: not in the allow-list
            // --- end
            Assert.Equal("XEXT0014", RegistrationCode(() => builder.Function("urn:other", "no", () => 1)));

            // --- guide: "Namespaces: duplicates"
            // the same name with an overlapping arity is XEXT0013:
            //   .Function(ns, "f", (string a) => a).Function(ns, "f", (string a) => a)       // arity 1 twice
            //   .Function(ns, "f", (string a, string b = "") => a)                           // arities 1 and 2, overlaps
            // different arities of one name are fine:
            var overloads = new ExtensionFunctionSetBuilder()
                .Function("urn:acme:fn", "f", (string a) => "one")
                .Function("urn:acme:fn", "f", (string a, string b) => "two")
                .Build();
            // --- end
            Assert.Equal("one two", Run(overloads, "<xsl:value-of select=\"acme:f('a'), acme:f('a', 'b')\"/>"));
            Assert.Equal("XEXT0013", RegistrationCode(() => new ExtensionFunctionSetBuilder().Function(Ns, "f", (string a) => a).Function(Ns, "f", (string a) => a)));
            Assert.Equal("XEXT0013", RegistrationCode(() => new ExtensionFunctionSetBuilder().Function(Ns, "f", (string a) => a).Function(Ns, "f", (string a, string? b = null) => a)));
        }

        [Fact]
        [DocSample("docs/extension-functions.md", 13)]
        public void Namespaces_StylesheetsKeepTheirOwnPrefixes_AndLegacyUrisWork()
        {
            // --- guide: "Namespaces: legacy namespace URIs"
            var legacy = new ExtensionFunctionSetBuilder()
                .Function("http://example.com/legacy-ext", "format-money", (decimal v) => v.ToString("N2", CultureInfo.InvariantCulture))
                .Build();
            // an existing stylesheet that declares xmlns:ext="http://example.com/legacy-ext" and calls ext:format-money(...) now runs unchanged
            // --- end
            string xsl = "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\" xmlns:ext=\"http://example.com/legacy-ext\" exclude-result-prefixes=\"ext\">" +
                         "<xsl:output method=\"text\"/><xsl:template match=\"/\"><xsl:value-of select=\"ext:format-money(1234.5)\"/></xsl:template></xsl:stylesheet>";
            Assert.Equal("1,234.50", T.Out(xsl, options: new XsltCompilerOptions { ExtensionFunctions = legacy }));
        }

        // ------------------------------------------------------------------------------------------------ 5. type mapping

        private sealed record Money(decimal Amount, string Currency);

        private sealed class MoneyMapper : ExtensionTypeMapper<Money>
        {
            public override string XdmItemType => "map(xs:string, item()*)";
            public override IItem ToItem(Money value) => XdmMap.Empty.Put(XsString.Of("amount"), XsDecimal.Of(value.Amount)).Put(XsString.Of("currency"), XsString.Of(value.Currency));
            public override Money FromItem(IItem item) { var m = (XdmMap)item; return new Money(((XsDecimal)m.Get(XsString.Of("amount"))[0]).Value, m.Get(XsString.Of("currency"))[0].StringValue); }
        }

        [Fact]
        [DocSample("docs/extension-functions.md", 14, 15)]
        public void TypeMapping_TableRowsInAction()
        {
            // --- guide: "Type mapping: examples"
            var set = new ExtensionFunctionSetBuilder()
                .AddTypeMapper(new MoneyMapper())                                           // host types first: mappers apply to later registrations
                .Namespace("urn:acme:fn", ns => ns
                    .Function("days-between", (DateOnly a, DateOnly b) => (long)(b.DayNumber - a.DayNumber))
                    .Function("tomorrow", (DateOnly d) => d.AddDays(1))
                    .Function("at-noon", (DateOnly d) => new DateTimeOffset(d.Year, d.Month, d.Day, 12, 0, 0, TimeSpan.Zero))
                    .Function("hours", (TimeSpan span) => span.TotalHours)
                    .Function("first-or-none", string? (string[] items) => items.Length > 0 ? items[0] : null)   // explicit string? result type: () for null
                    .Function("opt-length", (string? s) => s?.Length)                                    // long? result and string? parameter
                    .Function("squares", (long n) => Enumerable.Range(1, (int)n).Select(i => (long)i * i))
                    .Function("lengths", (string[] words) => words.ToDictionary(w => w, w => (long)w.Length))   // becomes map(xs:string, xs:integer)
                    .Function("total", (IReadOnlyDictionary<string, long> m) => m.Values.Sum())
                    .Function("hex", ([XPathType("xs:hexBinary")] byte[] data) => data.Length)
                    .Function("uri-host", (Uri uri) => uri.Host)
                    .Function("count-nodes", (INode[] nodes) => nodes.Length)
                    .Function("apply", (Func<string, string> f, string v) => f(v))
                    .Function("small", (int n) => n)
                    .Function("price", (decimal amount) => new Money(amount, "CZK"))
                    .Function("amount-of", (Money m) => m.Amount))
                .Build();
            // --- end

            Assert.Equal("30", Eval(set, "acme:days-between(xs:date('2026-01-01'), xs:date('2026-01-31'))"));
            Assert.Equal("2026-03-01", Eval(set, "acme:tomorrow(xs:date('2026-02-28'))"));
            Assert.Equal("2026-05-04T12:00:00Z", Eval(set, "acme:at-noon(xs:date('2026-05-04'))"));
            Assert.Equal("36", Eval(set, "acme:hours(xs:dayTimeDuration('P1DT12H'))"));
            Assert.Equal("a", Eval(set, "acme:first-or-none(('a', 'b'))"));
            Assert.Equal("0", Eval(set, "count(acme:first-or-none(()))"));
            Assert.Equal("3 0", Eval(set, "acme:opt-length('abc'), count(acme:opt-length(()))"));
            Assert.Equal("1 4 9", Eval(set, "acme:squares(3)"));
            Assert.Equal("2", Eval(set, "Q{http://www.w3.org/2005/xpath-functions/map}get(acme:lengths(('ab', 'cde')), 'ab')"));
            Assert.Equal("5", Eval(set, "acme:total(map{'a': 2, 'b': 3})"));
            Assert.Equal("2", Eval(set, "acme:hex(xs:hexBinary('CAFE'))"));
            Assert.Equal("example.com", Eval(set, "acme:uri-host(xs:anyURI('https://example.com/x'))"));
            Assert.Equal("2", Eval(set, "acme:count-nodes(/r/a)", XdmTreeBuilder.Parse("<r><a/><a/></r>").Root));
            Assert.Equal("HELLO", Eval(set, "acme:apply(upper-case#1, 'hello')"));
            Assert.Equal("7", Eval(set, "acme:small(7)"));
            Assert.Equal("FORG0001", EvalCode(set, "acme:small(3000000000)"));       // does not fit an int
            Assert.Equal("XPTY0004", EvalCode(set, "acme:small('x')"));               // wrong type
            Assert.Equal("XPTY0004", EvalCode(set, "acme:small((1, 2))"));            // cardinality
            Assert.Equal("CZK", Eval(set, "Q{http://www.w3.org/2005/xpath-functions/map}get(acme:price(5), 'currency')"));
            Assert.Equal("5", Eval(set, "acme:amount-of(map{'amount': 5.0, 'currency': 'EUR'})"));
        }

        [Fact]
        [DocSample("docs/extension-functions.md", 16)]
        public void TypeMapping_OverridesAndDeclaredResultTypes()
        {
            // --- guide: "Type mapping: [XPathType] and Returns"
            var set = new ExtensionFunctionSetBuilder()
                .Namespace("urn:acme:fn", ns => ns
                    .Function("host-of", ([XPathType("xs:anyURI")] string uri) => new Uri(uri).Host)
                    .Function("evens", (XdmSequence items) => items, o => o.Returns("xs:integer*")))     // checked against xs:integer*
                .Build();
            // --- end
            Assert.Equal("example.org", Eval(set, "acme:host-of(xs:anyURI('http://example.org/a'))"));
            Assert.Equal("1 2", Eval(set, "acme:evens((1, 2))"));
            Assert.Equal("XPTY0004", EvalCode(set, "acme:evens(('a'))"));
            var plus = new ExtensionFunctionSetBuilder().Function(Ns, "non-empty", ([XPathType("xs:string+")] string[] items) => items.Length).Build();
            Assert.Equal("2", Eval(plus, "acme:non-empty(('a', 'b'))"));
            Assert.Equal("XPTY0004", EvalCode(plus, "acme:non-empty(())"));
            Assert.Equal("XEXT0010", RegistrationCode(() => new ExtensionFunctionSetBuilder().Function(Ns, "bad", (Money m) => 1)));                 // unmapped host type
            Assert.Equal("XEXT0010", RegistrationCode(() => new ExtensionFunctionSetBuilder().Function(Ns, "big", (ulong n) => n)));                 // no 64-bit unsigned
            Assert.Equal("XEXT0010", RegistrationCode(() => new ExtensionFunctionSetBuilder().Function(Ns, "t", (string s) => s, o => o.Returns("acme:money"))));
            Assert.Equal("XEXT0011", RegistrationCode(() => new ExtensionFunctionSetBuilder().Function(Ns, "async", (string s) => Task.FromResult(s))));
        }

        [Fact]
        public void TypeMapping_ResultsThatCannotBeConverted_AreXEXT0002()
        {
            var set = new ExtensionFunctionSetBuilder()
                .Function(Ns, "null-result", () => (string)null!)
                .Function(Ns, "wrong-type", (XdmSequence s) => s, o => o.Returns("xs:string"))
                .Build();
            Assert.Equal("XEXT0002", Code(set, "<xsl:value-of select=\"acme:null-result()\"/>"));
            Assert.Equal("XPTY0004", Code(set, "<xsl:value-of select=\"acme:wrong-type(1)\"/>"));
        }

        // ------------------------------------------------------------------------------------------------ 6. optionals and params

        [Fact]
        [DocSample("docs/extension-functions.md", 17)]
        public void OptionalsAndParams_ProduceOneRegistrationPerArity()
        {
            // --- guide: "Optional parameters and params"
            var set = new ExtensionFunctionSetBuilder()
                .Function("urn:acme:fn", "greet", (string name, string? suffix = null) => "Hello " + name + suffix)         // arities 1 and 2
                .Function("urn:acme:fn", "pad", (string s, [XPathOptional] long? width) => s.PadLeft((int)(width ?? 0), '*')) // no C# default needed
                .Function("urn:acme:fn", "join-all", (string sep, params string[] parts) => string.Join(sep, parts))          // 1 or more arguments
                .Build();
            // --- end
            Assert.Equal("Hello Ann|Hello Ann!|**ab|ab|a-b-c|", Run(set,
                "<xsl:value-of select=\"acme:greet('Ann'), acme:greet('Ann', '!'), acme:pad('ab', 4), acme:pad('ab'), acme:join-all('-', 'a', 'b', 'c'), acme:join-all('-')\" separator=\"|\"/>"));
            Assert.Equal("true false true true", Run(set,
                "<xsl:value-of select=\"function-available('acme:greet', 1), function-available('acme:greet', 3), function-available('acme:join-all', 1), function-available('acme:join-all', 40)\"/>"));
            // the signature of a params function is typed up to MaxVariadicArity (16 extra arities by default); calls beyond still work
            Assert.Equal("3", Eval(set, "function-arity(function-lookup(QName('urn:acme:fn', 'join-all'), 3))"));
            Assert.Equal("a-b-c-d-e-f-g-h-i-j-k-l-m-n-o-p-q-r-s-t", Eval(set, "acme:join-all('-', 'a','b','c','d','e','f','g','h','i','j','k','l','m','n','o','p','q','r','s','t')"));
        }

        // ------------------------------------------------------------------------------------------------ 7. determinism and use-when

        [Fact]
        [DocSample("docs/extension-functions.md", 20)]
        public void Determinism_UseWhen()
        {
            // --- guide: "Determinism and use-when"
            var set = new ExtensionFunctionSetBuilder()
                .Function("urn:acme:fn", "slug", (string s) => s.ToLowerInvariant(), o => o.Deterministic())     // callable in use-when
                .Function("urn:acme:fn", "stamp", () => "now")                                                    // default: not deterministic
                .Function("urn:acme:fn", "edition", () => "pro", o => o.AvailableInUseWhen(true))                 // explicit override
                .Build();
            // --- end
            Assert.Equal("kept", Run(set, "<xsl:if test=\"true()\" use-when=\"acme:slug('X') = 'x'\">kept</xsl:if>"));
            Assert.Equal("kept", Run(set, "<xsl:if test=\"true()\" use-when=\"function-available('acme:stamp')\">kept</xsl:if>"));    // availability is always allowed
            Assert.Equal("XEXT0003", Code(set, "<xsl:if test=\"true()\" use-when=\"acme:stamp() = 'now'\">x</xsl:if>"));
            Assert.Equal("pro", Run(set, "<xsl:if test=\"true()\" use-when=\"acme:edition() = 'pro'\">pro</xsl:if>"));
            Assert.Equal("kept", Run(set, "<xsl:if test=\"true()\" use-when=\"not(function-available('acme:missing'))\">kept</xsl:if>"));
        }

        [Fact]
        public void Determinism_FocusDependentFunctionsAreNotCallableInUseWhen()
        {
            var set = new ExtensionFunctionSetBuilder()
                .Function(Ns, "ctx", (ExtensionContext c) => c.HasContextItem, o => o.Deterministic())
                .Build();
            Assert.Equal("XEXT0003", Code(set, "<xsl:if test=\"true()\" use-when=\"acme:ctx()\">x</xsl:if>"));
        }

        [Fact]
        [DocSample("docs/extension-functions.md", 19)]
        public void OverrideExtensionFunction_StylesheetFunctionWinsByDefault()
        {
            var set = new ExtensionFunctionSetBuilder().Function(Ns, "label", (string s) => "host:" + s).Build();
            // --- guide: "Stylesheet functions with the same name"
            const string yes = """<xsl:function name="acme:label"><xsl:param name="s"/><xsl:sequence select="'sheet:' || $s"/></xsl:function>""";
            const string no = """<xsl:function name="acme:label" override-extension-function="no"><xsl:param name="s"/><xsl:sequence select="'sheet:' || $s"/></xsl:function>""";
            // acme:label('x') gives sheet:x with the first declaration and host:x with the second
            // --- end
            Assert.Equal("sheet:x", Run(set, "<xsl:value-of select=\"acme:label('x')\"/>", yes));
            Assert.Equal("host:x", Run(set, "<xsl:value-of select=\"acme:label('x')\"/>", no));
        }

        // ------------------------------------------------------------------------------------------------ 8. xsl:evaluate

        [Fact]
        [DocSample("docs/extension-functions.md", 21)]
        public void DynamicEvaluation_OnlyVisibleFunctions()
        {
            // --- guide: "Visibility in xsl:evaluate"
            var set = new ExtensionFunctionSetBuilder()
                .Function("urn:acme:fn", "internal", (string s) => "internal:" + s)                                   // static code only
                .Function("urn:acme:fn", "safe", (string s) => "safe:" + s, o => o.VisibleInDynamicEvaluation())     // also in dynamic code
                .Build();
            // --- end
            Assert.Equal("internal:x", Run(set, "<xsl:value-of select=\"acme:internal('x')\"/>"));
            Assert.Equal("safe:x", Run(set, "<xsl:evaluate xpath=\"'Q{urn:acme:fn}safe(''x'')'\"/>"));
            Assert.Equal("XTDE3160", Code(set, "<xsl:evaluate xpath=\"'Q{urn:acme:fn}internal(''x'')'\"/>"));
            Assert.Equal("true true", Run(set, "<xsl:value-of select=\"function-available('acme:internal'), function-available('acme:safe')\"/>"));
            Assert.Equal("0 1", Run(set, "<xsl:evaluate xpath=\"'count(function-lookup(QName(''urn:acme:fn'', ''internal''), 1)), count(function-lookup(QName(''urn:acme:fn'', ''safe''), 1))'\"/>"));
            // with AllowDynamicEvaluation off the instruction itself is refused
            string? code = null;
            try { T.Out(Sheet("<xsl:evaluate xpath=\"'1'\"/>"), options: new XsltCompilerOptions { ExtensionFunctions = set, AllowDynamicEvaluation = false }); }
            catch (XPathErrorException e) { code = e.ErrorCode; }
            Assert.NotNull(code);
        }

        // ------------------------------------------------------------------------------------------------ 9. security

        [Fact]
        [DocSample("docs/extension-functions.md", 23)]
        public void Security_HostFailuresAreXEXT0001_AndCatchable()
        {
            // --- guide: "Errors from host code"
            var set = new ExtensionFunctionSetBuilder()
                .Function("urn:acme:fn", "parse-int", (string s) => int.Parse(s))                                  // throws FormatException
                .Function("urn:acme:fn", "checked", new Func<string, string>(s =>
                    throw new XPathException("ACME0001", "invalid order " + s)))                                   // own error code
                .Build();
            // --- end
            const string guarded = """
                <xsl:try>
                  <xsl:value-of select="acme:parse-int('x1')"/>
                  <xsl:catch>failed with <xsl:value-of select="local-name-from-QName($err:code)"/></xsl:catch>
                </xsl:try>
                """;
            Assert.Equal("failed with XEXT0001", Run(set, guarded).Trim());
            Assert.Equal("XEXT0001", Code(set, "<xsl:value-of select=\"acme:parse-int('x1')\"/>"));
            Assert.Equal("ACME0001", Code(set, "<xsl:value-of select=\"acme:checked('7')\"/>"));
            Assert.Equal("caught ACME0001", Run(set, "<xsl:try><xsl:value-of select=\"acme:checked('7')\"/><xsl:catch>caught <xsl:value-of select=\"local-name-from-QName($err:code)\"/></xsl:catch></xsl:try>"));

            // the default message names the function and the exception type, nothing else
            string message = "";
            try { Run(set, "<xsl:value-of select=\"acme:parse-int('secret-input')\"/>"); } catch (XPathErrorException e) { message = e.Message; }
            Assert.Contains("parse-int", message);
            Assert.Contains("FormatException", message);
            Assert.DoesNotContain("secret-input", message);
            Assert.DoesNotContain(" at ", message);
        }

        [Fact]
        [DocSample("docs/extension-functions.md", 24)]
        public void Security_ExceptionDetailLevels()
        {
            string Message(ExtensionExceptionDetail detail)
            {
                // --- guide: "Errors from host code: ExceptionDetail"
                var set = new ExtensionFunctionSetBuilder()
                    .ExceptionDetail(ExtensionExceptionDetail.TypeAndMessage)      // default is Type; Full adds the stack trace (debugging only)
                    // --- end
                    .ExceptionDetail(detail)
                    .Function(Ns, "boom", new Func<string>(() => throw new InvalidOperationException("db password rejected")))
                    .Build();
                try { Run(set, "<xsl:value-of select=\"acme:boom()\"/>"); } catch (XPathErrorException e) { return e.Message; }
                return "";
            }
            Assert.DoesNotContain("db password", Message(ExtensionExceptionDetail.Type));
            Assert.Contains("db password rejected", Message(ExtensionExceptionDetail.TypeAndMessage));
            Assert.Contains("ExtensionFunctionsGuideTests", Message(ExtensionExceptionDetail.Full));
        }

        [Fact]
        [DocSample("docs/extension-functions.md", 26, 27)]
        public void Security_TrustedReadsThroughThePolicy()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ex8-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "rates.txt");
            File.WriteAllText(file, "0.21");
            try
            {
                // --- guide: "Reading resources: Trusted"
                var set = new ExtensionFunctionSetBuilder()
                    .Function("urn:acme:fn", "read-text", (ExtensionContext c, string uri) =>
                    {
                        using var reader = new StreamReader(c.OpenRead(new Uri(uri)));   // checked against the transformation's policy
                        return reader.ReadToEnd();
                    }, o => o.Trusted())
                    .Function("urn:acme:fn", "read-untrusted", (ExtensionContext c, string uri) => c.OpenRead(new Uri(uri)).Length)   // not Trusted
                    .Build();
                // --- end
                string uriText = new Uri(file).AbsoluteUri;
                string call = $"<xsl:value-of select=\"acme:read-text('{uriText}')\"/>";
                // --- guide: "Reading resources: policy"
                // t.Security.FileAccess = FileAccessMode.Deny;                       -> XSEC0001, not catchable
                // t.Security.FileAccess = FileAccessMode.BaseRelative;
                // t.Security.AllowedDirectories.Add(directory);                      -> reads inside the directory
                // --- end
                Assert.Equal("XSEC0001", Code(set, call, setup: t => t.Security.FileAccess = FileAccessMode.Deny));
                Assert.Equal("XSEC0001", Code(set, call, setup: t => t.Security.FileAccess = FileAccessMode.BaseRelative));
                Assert.Equal("0.21", Run(set, call, setup: t => { t.Security.FileAccess = FileAccessMode.BaseRelative; t.Security.AllowedDirectories.Add(dir); }));
                Assert.Equal("XEXT0003", Code(set, $"<xsl:value-of select=\"acme:read-untrusted('{uriText}')\"/>", setup: t => t.Security.FileAccess = FileAccessMode.Unrestricted));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Fact]
        [DocSample("docs/extension-functions.md", 28, 29)]
        public void Security_CancellationTimeoutAndMessages()
        {
            // --- guide: "Cancellation and time limits"
            var set = new ExtensionFunctionSetBuilder()
                .Function("urn:acme:fn", "slow-lookup", (ExtensionContext c, string key) =>
                {
                    c.CancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));    // stands in for I/O that takes the token
                    c.CancellationToken.ThrowIfCancellationRequested();
                    return "value of " + key;
                }, o => o.CallTimeout(TimeSpan.FromMilliseconds(100)))                    // per call, cooperative
                .Function("urn:acme:fn", "log", (ExtensionContext c, string text) => { c.Message("log: " + text); return text; })
                .Build();
            // --- end
            Assert.Equal("XSEC0003", Code(set, "<xsl:try><xsl:value-of select=\"acme:slow-lookup('k')\"/><xsl:catch>caught</xsl:catch></xsl:try>"));

            // --- guide: "Cancellation and time limits: the run token"
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
            // t.CancellationToken = cts.Token;      // a cancelled run ends with XSEC0004, also while a function waits on c.CancellationToken
            // --- end
            var slowRun = new ExtensionFunctionSetBuilder()
                .Function(Ns, "wait", (ExtensionContext c) => { c.CancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(10)); c.CancellationToken.ThrowIfCancellationRequested(); return "no"; })
                .Build();
            Assert.Equal("XSEC0004", Code(slowRun, "<xsl:value-of select=\"acme:wait()\"/>", setup: t => t.CancellationToken = cts.Token));

            var messages = new List<string>();
            Assert.Equal("a", Run(set, "<xsl:value-of select=\"acme:log('a')\"/>", setup: t => t.MessageHandler = messages.Add));
            Assert.Equal(["log: a"], messages);
        }

        [Fact]
        [DocSample("docs/extension-functions.md", 25)]
        public void Security_PolicyDenialsAreNotCatchable_HostFailuresAre()
        {
            // --- guide: "XSEC and XEXT errors"
            var set = new ExtensionFunctionSetBuilder()
                .Function("urn:acme:fn", "deny", new Func<string>(() => throw SecurityPolicyException.Denied("not allowed here")))   // XSEC0001
                .Function("urn:acme:fn", "boom", new Func<string>(() => throw new InvalidOperationException("x")))                    // XEXT0001
                .Build();
            // --- end
            string Try(string f) => $"<xsl:try><xsl:value-of select=\"acme:{f}()\"/><xsl:catch>caught</xsl:catch></xsl:try>";
            Assert.Equal("XSEC0001", Code(set, Try("deny")));
            Assert.Equal("caught", Run(set, Try("boom")));
        }

        [Fact]
        [DocSample("docs/extension-functions.md", 30)]
        public void Security_NoSetMeansNoFunctions()
        {
            // --- guide: "The default: nothing is callable"
            var none = new XsltCompilerOptions();                                              // ExtensionFunctions is null
            var empty = new XsltCompilerOptions { ExtensionFunctions = ExtensionFunctionSet.Empty };
            // a stylesheet that calls acme:slug(...) fails to compile with XPST0017 under both
            // --- end
            string xsl = Sheet("<xsl:value-of select=\"acme:slug('x')\"/>");
            foreach (var o in new[] { none, empty })
            {
                string? code = null;
                try { T.Out(xsl, options: o); } catch (XPathErrorException e) { code = e.ErrorCode; }
                Assert.Equal("XPST0017", code);
            }
            Assert.Equal("false", T.Out(Sheet("<xsl:value-of select=\"function-available('acme:slug')\"/>")));
        }

        // ------------------------------------------------------------------------------------------------ 10. streaming metadata

        [Fact]
        [DocSample("docs/extension-functions.md", 31)]
        public void Streaming_MotionlessNeedsAtomicParameters()
        {
            // --- guide: "Streaming metadata"
            var set = new ExtensionFunctionSetBuilder()
                .Function("urn:acme:fn", "net-to-gross", (decimal net) => net * 1.21m,
                    o => o.Deterministic().Streamability(ExtensionStreamability.Motionless))       // reads only its atomic argument
                .Build();
            // --- end
            Assert.Equal("121", Run(set, "<xsl:value-of select=\"acme:net-to-gross(100)\"/>"));
            Assert.Contains("motionless", set.Describe());
            Assert.Equal("XEXT0015", RegistrationCode(() => new ExtensionFunctionSetBuilder().Function(Ns, "bad", (INode[] nodes) => nodes.Length, o => o.Streamability(ExtensionStreamability.Motionless)).Build()));
            // FINDING API1-F1: the XEXT0015 case "Motionless on a raw function without signature" cannot be written, RawFunction is internal.
        }

        // ------------------------------------------------------------------------------------------------ 11. performance

        [Fact]
        [DocSample("docs/extension-functions.md", 32)]
        public void Performance_WarmupAndInvokerModes()
        {
            // --- guide: "Performance"
            var set = new ExtensionFunctionSetBuilder()
                .InvokerMode(ExtensionInvokerMode.Compiled)        // default; ExtensionInvokerMode.Reflection avoids dynamic code
                .Function("urn:acme:fn", "slug", (string s) => s.ToLowerInvariant().Replace(' ', '-'))
                .Build();
            set.Warmup();                                          // compile every invoker now instead of at the first call of each function
            // --- end
            var reflection = new ExtensionFunctionSetBuilder().InvokerMode(ExtensionInvokerMode.Reflection)
                .Function(Ns, "slug", (string s) => s.ToLowerInvariant().Replace(' ', '-')).Build();
            reflection.Warmup();
            Assert.Equal("a-b", Run(set, "<xsl:value-of select=\"acme:slug('A B')\"/>"));
            Assert.Equal("a-b", Run(reflection, "<xsl:value-of select=\"acme:slug('A B')\"/>"));
        }

        // ------------------------------------------------------------------------------------------------ 12. describe and inspection

        [Fact]
        [DocSample("docs/extension-functions.md", 22)]
        public void UsingTheSetFromXQuery()
        {
            var set = new ExtensionFunctionSetBuilder()
                .Namespace("urn:acme:fn", ns => ns.Function("slug", (string s) => s.Trim().ToLowerInvariant().Replace(' ', '-')))
                .Build();
            // --- guide: "Using the set from XQuery"
            var compiler = new Xslt.XQuery.XQueryCompiler { ExtensionFunctions = set };
            var exe = compiler.Compile("declare namespace acme = 'urn:acme:fn'; acme:slug('Hello World')");
            var result = exe.Evaluate((IItem?)null);   // hello-world
            // --- end
            Assert.Equal("hello-world", result[0].StringValue);
        }

        [Fact]
        [DocSample("docs/extension-functions.md", 33)]
        public void Describe_ListsTheSetForAuditAndGoldenTests()
        {
            // --- guide: "Inspecting a set"
            var set = new ExtensionFunctionSetBuilder()
                .Namespace("urn:acme:fn", ns => ns
                    .Function("slug", (string s) => s.ToLowerInvariant(), o => o.Deterministic().Description("URL-safe name"))
                    .Function("greet", (string name, string? suffix = null) => "Hello " + name + suffix)
                    .Function("where", (ExtensionContext c) => c.Position))
                .Build();
            string listing = set.Describe();
            // --- end
            Assert.Equal(
                "Q{urn:acme:fn}greet(xs:string, xs:string?) as xs:string [arity 1..2]\n" +
                "Q{urn:acme:fn}slug(xs:string) as xs:string [deterministic, use-when] - URL-safe name\n" +
                "Q{urn:acme:fn}where() as xs:integer [context]\n", listing.Replace("\r\n", "\n"));
            Assert.Equal(["urn:acme:fn"], set.Namespaces);
            Assert.Equal(["greet", "slug", "where"], set.Functions.Select(f => f.LocalName));
            Assert.True(set.Contains(new QName("urn:acme:fn", "greet"), 2));
            Assert.False(set.Contains(new QName("urn:acme:fn", "greet"), 3));
        }

        // ------------------------------------------------------------------------------------------------ 13. troubleshooting: the XEXT code table

        [Fact]
        public void Troubleshooting_EveryXextCodeCanBeProvoked()
        {
            // registration time (ExtensionRegistrationException.ErrorCode)
            Assert.Equal("XEXT0010", RegistrationCode(() => new ExtensionFunctionSetBuilder().Function(Ns, "f", (Money m) => 1)));
            Assert.Equal("XEXT0011", RegistrationCode(() => new ExtensionFunctionSetBuilder().Function(Ns, "f", (string s) => Task.FromResult(s))));
            Assert.Equal("XEXT0012", RegistrationCode(() => new ExtensionFunctionSetBuilder().Function("http://www.w3.org/2001/XMLSchema", "f", () => 1)));
            Assert.Equal("XEXT0013", RegistrationCode(() => new ExtensionFunctionSetBuilder().Function(Ns, "f", () => 1).Function(Ns, "f", () => 2)));
            Assert.Equal("XEXT0014", RegistrationCode(() => new ExtensionFunctionSetBuilder().AllowNamespaces("urn:a").Function(Ns, "f", () => 1)));
            Assert.Equal("XEXT0015", RegistrationCode(() => new ExtensionFunctionSetBuilder().Function(Ns, "not a name", () => 1)));
            Assert.Equal("XEXT0015", RegistrationCode(() => new ExtensionFunctionSetBuilder().Type(typeof(NoAttribute))));

            // run time
            var set = new ExtensionFunctionSetBuilder()
                .Function(Ns, "boom", new Func<string>(() => throw new InvalidOperationException("x")))
                .Function(Ns, "null-result", () => (string)null!)
                .Function(Ns, "counter", () => 1L)
                .Type<CounterFunctions>()
                .Build();
            Assert.Equal("XEXT0001", Code(set, "<xsl:value-of select=\"acme:boom()\"/>"));
            Assert.Equal("XEXT0002", Code(set, "<xsl:value-of select=\"acme:null-result()\"/>"));
            Assert.Equal("XEXT0003", Code(set, "<xsl:if test=\"true()\" use-when=\"acme:counter() = 1\">x</xsl:if>"));
            Assert.Equal("XEXT0016", Code(set, "<xsl:value-of select=\"acme:next()\"/>"));

            // the usual non-XEXT outcomes of a mistake
            Assert.Equal("XPST0017", Code(set, "<xsl:value-of select=\"acme:missing()\"/>"));
            Assert.Equal("XPST0017", Code(set, "<xsl:value-of select=\"acme:boom(1)\"/>"));      // wrong arity
        }

        public sealed class NoAttribute { public string Hello() => "x"; }

        // ------------------------------------------------------------------------------------------------ 14. worked example

        // --- guide: "Worked example: invoices"
        public sealed record Rate(string Country, decimal Value);

        public interface IRateSource { decimal VatRate(string country); }

        public sealed class TenantRates(IReadOnlyList<Rate> rates) : IRateSource
        {
            public decimal VatRate(string country) =>
                rates.FirstOrDefault(r => r.Country == country)?.Value ?? throw new KeyNotFoundException(country);
        }

        [XPathNamespace("urn:acme:invoice")]
        public static class InvoiceFunctions
        {
            [XPathFunction("vat-rate")]
            public static decimal VatRate(ExtensionContext context, string country) =>
                context.GetRequiredService<IRateSource>().VatRate(country);         // the tenant's rates, supplied per transformation

            [XPathFunction("money", Deterministic = true)]
            public static string Money(decimal amount, string? currency = null) =>
                amount.ToString("N2", CultureInfo.InvariantCulture) + " " + (currency ?? "CZK");

            [XPathFunction("audit")]
            public static void Audit(ExtensionContext context, string text) => context.Message("audit: " + text);
        }
        // --- end

        [Fact]
        [DocSample("docs/extension-functions.md", 34, 35)]
        public void WorkedExample_Invoices()
        {
            // --- guide: "Worked example: host code"
            // once per application
            ExtensionFunctionSet functions = new ExtensionFunctionSetBuilder()
                .Type(typeof(InvoiceFunctions))                       // static class: the non-generic overload
                .Build();
            functions.Warmup();

            const string stylesheet = """
                <xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform"
                                xmlns:xs="http://www.w3.org/2001/XMLSchema"
                                xmlns:inv="urn:acme:invoice" exclude-result-prefixes="inv xs">
                  <xsl:output method="text"/>
                  <xsl:template match="/invoice">
                    <xsl:variable name="rate" select="inv:vat-rate(@country)"/>
                    <xsl:for-each select="line">
                      <xsl:value-of select="@item || ': ' || inv:money(xs:decimal(@net) * (1 + $rate), @currency)"/>
                      <xsl:text>&#10;</xsl:text>
                    </xsl:for-each>
                    <xsl:sequence select="inv:audit('rate ' || $rate || ' applied')"/>
                  </xsl:template>
                </xsl:stylesheet>
                """;
            XsltExecutable executable = new XsltCompiler(new XsltCompilerOptions { ExtensionFunctions = functions })
                .Compile(new Uri("file:///acme/invoice.xsl"), new MemoryStream(Encoding.UTF8.GetBytes(stylesheet)));

            // once per request: the executable is shared, the transformation and the services are not
            string Render(string xml, IRateSource rates, List<string> log)
            {
                XsltTransformation t = executable.CreateTransformation();
                t.InitialContextItem = XdmTreeBuilder.Parse(xml).Root;
                t.Services = new Provider(rates);                    // IServiceProvider: the tenant's services
                t.MessageHandler = log.Add;                          // receives ExtensionContext.Message and xsl:message
                return t.Transform().Serialize();
            }
            // --- end

            const string invoice = """<invoice country="CZ"><line item="Widget" net="100" currency="CZK"/><line item="Gadget" net="250.50"/></invoice>""";
            var log = new List<string>();
            string output = Render(invoice, new TenantRates([new Rate("CZ", 0.21m)]), log);
            Assert.Equal("Widget: 121.00 CZK\nGadget: 303.11 CZK\n", output.Replace("\r\n", "\n"));
            Assert.Equal(["audit: rate 0.21 applied"], log);

            // the same executable, another tenant, concurrently
            var results = new string[2];
            Parallel.For(0, 2, i => results[i] = Render(invoice, new TenantRates([new Rate("CZ", i == 0 ? 0.10m : 0.20m)]), []));
            Assert.Equal("Widget: 110.00 CZK\nGadget: 275.55 CZK\n", results[0].Replace("\r\n", "\n"));
            Assert.Equal("Widget: 120.00 CZK\nGadget: 300.60 CZK\n", results[1].Replace("\r\n", "\n"));

            // an unknown country: the host exception is XEXT0001 (the message has the function and the exception type only)
            try { Render(invoice.Replace("CZ", "XX"), new TenantRates([new Rate("CZ", 0.21m)]), []); Assert.Fail("expected XEXT0001"); }
            catch (XPathErrorException e) { Assert.Equal("XEXT0001", e.ErrorCode); }
        }
    }
}
