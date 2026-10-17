using Xslt.XPath.Evaluation;
using Xslt.XPath.Extensions;
using Xslt.XPath.Functions;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests.Extensions;

/// <summary>Package EX0: the core model of host extension functions (builder, set, registration, error mapping).</summary>
public class ExtensionFunctionTests
{
    private const string Ns = "urn:acme:fn";

    private sealed class Counter { public int Calls; public int Next() => Interlocked.Increment(ref Calls); }

    private static ExtensionFunctionSet StandardSet(ExtensionInvokerMode mode = ExtensionInvokerMode.Compiled, ExtensionExceptionDetail detail = ExtensionExceptionDetail.Type)
    {
        var counter = new Counter();
        return new ExtensionFunctionSetBuilder()
            .InvokerMode(mode).ExceptionDetail(detail)
            .Namespace(Ns, ns => ns
                .Function("slug", (string s) => s.ToLowerInvariant().Replace(' ', '-'), o => o.Deterministic().Description("slugify"))
                .Function("twice", (double d) => d * 2)
                .Function("add", (long a, long b) => a + b)
                .Function("add-int", (int a, int b) => a + b)
                .Function("round-to", (decimal v, int places) => Math.Round(v, places))
                .Function("not", (bool b) => !b)
                .Function("opt-len", (string? s) => s?.Length)
                .Function("opt-str", string? (string? s) => s)
                .Function("sum", (long[] values) => values.Sum())
                .Function("join", (IEnumerable<string> parts) => string.Join("+", parts))
                .Function("list-len", (List<string> parts) => parts.Count)
                .Function("range", (long n) => Enumerable.Range(1, (int)n).Select(i => (long)i))
                .Function("words", (string s) => s.Split(' '))
                .Function("first", (XdmSequence s) => s.IsEmpty ? XdmSequence.Empty : XdmSequence.Of(s[0]))
                .Function("count-items", (ISequence s) => s.Count)
                .Function("item-string", (IItem i) => i.StringValue)
                .Function("nothing", () => { })
                .Function("counter", () => counter.Next())
                .Function("null-result", () => (string)null!)
                .Function("fail", () => { throw new InvalidOperationException("secret detail"); }, o => o.Description("always fails"))
                .Function("fail-code", () => { throw new XPathDynamicException("ACME0001", "custom"); })
                .Function("cancel", () => { throw new OperationCanceledException(); })
                .Function("path", (ExtensionContext c) => c.HasContextItem ? c.ContextItem.StringValue + "@" + c.Position + "/" + c.Size : "none")
                .Function("typed-seq", (XdmSequence s) => s, o => o.Returns("xs:integer*"))
                .RawFunction("raw", 1, 2, (c, a) => XsString.Of("raw" + a.Length))
                .RawFunction("raw-typed", 1, 1, (c, a) => a[0], new FunctionSignature([Sig("xs:integer")], Sig("xs:integer")))
                .RawFunction("raw-many", 1, -1, (c, a) => XsInteger.Of(a.Length)))
            .Build();
    }

    private static Ast.SequenceType Sig(string t) => Functions.Signatures.SignatureParser.Type(t);

    private static StaticContext Ctx(ExtensionFunctionSet set, XPathLanguageVersion v = XPathLanguageVersion.XPath31) =>
        StaticContext.CreateBuilder().LanguageVersion(v).AddNamespace("a", Ns).AddExtensionFunctions(set).Build();

    private static XdmSequence Run(ExtensionFunctionSet set, string xpath, IItem? item = null) =>
        XPathExpression.Compile(xpath, Ctx(set)).Evaluate(item);

    private static string Str(ExtensionFunctionSet set, string xpath) => string.Join(" ", Run(set, xpath).Select(i => i.StringValue));

    private static string Code(ExtensionFunctionSet set, string xpath)
    {
        try { Run(set, xpath); }
        catch (XPathErrorException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }

    private static ExtensionRegistrationException Reject(Action a) => Assert.Throws<ExtensionRegistrationException>(a);

    // ---------------------------------------------------------------- typed functions

    [Theory]
    [InlineData(ExtensionInvokerMode.Compiled)]
    [InlineData(ExtensionInvokerMode.Reflection)]
    public void TypedFunctionsConvertArgumentsAndResults(ExtensionInvokerMode mode)
    {
        var set = StandardSet(mode);
        Assert.Equal("hello-world", Str(set, "a:slug('Hello World')"));
        Assert.Equal("6", Str(set, "a:twice(3)"));                 // integer promoted to xs:double
        Assert.Equal("7", Str(set, "a:add(3, 4)"));
        Assert.Equal("7", Str(set, "a:add-int(3, 4)"));
        Assert.Equal("3.14", Str(set, "a:round-to(3.14159, 2)"));
        Assert.Equal("false", Str(set, "a:not(true())"));
        Assert.Equal("3", Str(set, "a:opt-len('abc')"));
        Assert.Equal("", Str(set, "a:opt-len(())"));
        Assert.Equal("", Str(set, "a:opt-str(())"));
        Assert.Equal("6", Str(set, "a:sum((1, 2, 3))"));
        Assert.Equal("0", Str(set, "a:sum(())"));
        Assert.Equal("a+b+c", Str(set, "a:join(('a', 'b', 'c'))"));
        Assert.Equal("2", Str(set, "a:list-len(('x', 'y'))"));
        Assert.Equal("1 2 3", Str(set, "a:range(3)"));
        Assert.Equal("", Str(set, "a:range(0)"));
        Assert.Equal("a b c", Str(set, "a:words('a b c')"));
        Assert.Equal("x", Str(set, "a:first(('x', 'y'))"));
        Assert.Equal("3", Str(set, "a:count-items((1, 2, 3))"));
        Assert.Equal("5", Str(set, "a:item-string(5)"));
        Assert.Equal("", Str(set, "a:nothing()"));
        Assert.Equal("raw1", Str(set, "a:raw(1)"));
        Assert.Equal("raw2", Str(set, "a:raw(1, 2)"));
        Assert.Equal("3", Str(set, "a:raw-many(1, 2, 3)"));
    }

    [Fact]
    public void ArgumentsFollowTheConversionRules()
    {
        var set = StandardSet();
        Assert.Equal("5", Str(set, "a:add(xs:untypedAtomic('2'), 3)"));         // untypedAtomic cast to xs:integer
        Assert.Equal("abc", Str(set, "a:slug(xs:anyURI('ABC'))"));              // anyURI promoted to string
        Assert.Equal("XPTY0004", Code(set, "a:slug(1)"));
        Assert.Equal("XPTY0004", Code(set, "a:slug(())"));                      // mandatory parameter, empty argument
        Assert.Equal("XPTY0004", Code(set, "a:slug(('a', 'b'))"));
        Assert.Equal("FORG0001", Code(set, "a:add-int(3000000000, 1)"));         // does not fit int
        Assert.Equal("XPTY0004", Code(set, "a:item-string(())"));
        Assert.Equal("XPTY0004", Code(set, "a:typed-seq(('x'))"));              // declared result xs:integer*
        Assert.Equal("1 2", Str(set, "a:typed-seq((1, 2))"));
    }

    [Fact]
    public void NullResultIsXext0002()
    {
        var set = StandardSet();
        Assert.Equal("XEXT0002", Code(set, "a:null-result()"));
    }

    [Fact]
    public void ExtensionContextGivesFocusAndIsNotAnXPathParameter()
    {
        var set = StandardSet();
        Assert.Equal("none", Str(set, "a:path()"));
        var items = new IItem[] { XsString.Of("p"), XsString.Of("q") };
        var seq = XPathExpression.Compile("(a:path(), for $i in ('p','q') return a:path())", Ctx(set)).Evaluate((IItem?)null);
        Assert.Equal("none", seq[0].StringValue);
        var d = set.Functions.Single(f => f.LocalName == "path");
        Assert.True(d.UsesContext);
        Assert.Equal(0, d.MinArity);
        Assert.False(d.AvailableInUseWhen);
        Assert.NotNull(items);
    }

    [Fact]
    public void ContextItemAndPositionAreVisible()
    {
        var set = StandardSet();
        var r = XPathExpression.Compile("(1 to 3) ! a:path()", Ctx(set)).Evaluate(XsString.Of("ctx"));
        Assert.Equal(["1@1/3", "2@2/3", "3@3/3"], r.Select(i => i.StringValue).ToArray());
    }

    // ---------------------------------------------------------------- error mapping

    [Fact]
    public void HostExceptionBecomesXext0001WithoutStackTraceOrMessageByDefault()
    {
        var set = StandardSet();
        var e = Assert.Throws<XPathDynamicException>(() => Run(set, "a:fail()"));
        Assert.Equal("XEXT0001", e.ErrorCode);
        Assert.IsType<InvalidOperationException>(e.InnerException);
        Assert.Contains("InvalidOperationException", e.Message);
        Assert.Contains(Ns, e.Message);
        Assert.DoesNotContain("secret detail", e.Message);
        Assert.DoesNotContain(" at ", e.Message);
    }

    [Fact]
    public void ExceptionDetailLevels()
    {
        var withMessage = Assert.Throws<XPathDynamicException>(() => Run(StandardSet(detail: ExtensionExceptionDetail.TypeAndMessage), "a:fail()"));
        Assert.Contains("secret detail", withMessage.Message);
        var full = Assert.Throws<XPathDynamicException>(() => Run(StandardSet(detail: ExtensionExceptionDetail.Full), "a:fail()"));
        Assert.Contains("secret detail", full.Message);
        Assert.Contains("InvalidOperationException", full.Message);
    }

    [Fact]
    public void Xext0001IsAnXPathErrorTheCatchMachineryHandles()
    {
        // xsl:try and XQuery try/catch catch XPathErrorException by its code; XEXT0001 is one (no uncatchable marker).
        var set = StandardSet();
        var e = Assert.ThrowsAny<XPathErrorException>(() => Run(set, "a:fail()"));
        Assert.Equal("XEXT0001", e.ErrorCode);
    }

    [Fact]
    public void XPathExceptionsOfTheHostPassThroughAndCancellationIsNotMapped()
    {
        var set = StandardSet();
        Assert.Equal("ACME0001", Code(set, "a:fail-code()"));
        Assert.Throws<OperationCanceledException>(() => Run(set, "a:cancel()"));
    }

    [Fact]
    public void ReflectionInvokerUnwrapsHostExceptions()
    {
        var set = StandardSet(ExtensionInvokerMode.Reflection);
        Assert.Equal("XEXT0001", Code(set, "a:fail()"));
        Assert.Equal("ACME0001", Code(set, "a:fail-code()"));
        Assert.Throws<OperationCanceledException>(() => Run(set, "a:cancel()"));
    }

    // ---------------------------------------------------------------- registration rules

    [Theory]
    [InlineData("")]
    [InlineData("http://www.w3.org/2005/xpath-functions")]
    [InlineData("http://www.w3.org/2001/XMLSchema")]
    [InlineData("http://www.w3.org/2005/xpath-functions/math")]
    [InlineData("http://www.w3.org/2005/xpath-functions/map")]
    [InlineData("http://www.w3.org/2005/xpath-functions/array")]
    [InlineData("http://www.w3.org/1999/XSL/Transform")]
    [InlineData("http://www.w3.org/2005/xqt-errors")]
    [InlineData("http://www.w3.org/XML/1998/namespace")]
    [InlineData("http://www.w3.org/2001/XMLSchema-instance")]
    [InlineData("http://exslt.org/common")]
    public void ReservedNamespacesAreRejected(string ns)
    {
        var e = Reject(() => new ExtensionFunctionSetBuilder().Function(ns, "f", () => 1));
        Assert.Equal(ExtensionErrorCodes.ReservedNamespace, e.ErrorCode);
    }

    [Fact]
    public void DuplicateRegistrationIsRejected()
    {
        var b = new ExtensionFunctionSetBuilder().Function(Ns, "f", (string s) => s);
        Assert.Equal(ExtensionErrorCodes.Duplicate, Reject(() => b.Function(Ns, "f", (string s) => s)).ErrorCode);
        b.Function(Ns, "f", (string s, string t) => s);                       // another arity is fine
        Assert.Equal(ExtensionErrorCodes.Duplicate, Reject(() => b.RawFunction(Ns, "f", 0, -1, (c, a) => Seq.Empty)).ErrorCode);
        b.Function("urn:other", "f", (string s) => s);                        // another namespace is fine
    }

    [Fact]
    public void AllowListRestrictsNamespaces()
    {
        var b = new ExtensionFunctionSetBuilder().AllowNamespaces(Ns);
        b.Function(Ns, "ok", () => 1);
        Assert.Equal(ExtensionErrorCodes.NamespaceNotAllowed, Reject(() => b.Function("urn:evil", "f", () => 1)).ErrorCode);
        Assert.Equal(ExtensionErrorCodes.NamespaceNotAllowed, Reject(() => b.Namespace("urn:evil", n => n.Function("f", () => 1))).ErrorCode);
        // calling AllowNamespaces after registrations checks them too
        var late = new ExtensionFunctionSetBuilder().Function("urn:x", "f", () => 1);
        Assert.Equal(ExtensionErrorCodes.NamespaceNotAllowed, Reject(() => late.AllowNamespaces("urn:y")).ErrorCode);
        var set = b.Build();
        Assert.True(set.IsNamespaceAllowed(Ns));
        Assert.False(set.IsNamespaceAllowed("urn:evil"));
    }

    [Fact]
    public void AsyncMethodsAreRejectedWithAClearError()
    {
        var b = new ExtensionFunctionSetBuilder();
        foreach (var d in new Delegate[] { () => Task.CompletedTask, () => Task.FromResult(1), () => new ValueTask<int>(1), () => ValueTask.CompletedTask, (Task<string> t) => 1 })
        {
            var e = Reject(() => b.Function(Ns, "a", d));
            Assert.Equal(ExtensionErrorCodes.AsyncNotSupported, e.ErrorCode);
            Assert.Contains("XEXT0011", e.Message);
        }
    }

    [Fact]
    public void UnsupportedAndInvalidSignaturesAreRejected()
    {
        var b = new ExtensionFunctionSetBuilder();
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => b.Function(Ns, "a", (DateTime d) => 1)).ErrorCode);
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => b.Function(Ns, "a", () => new System.Text.StringBuilder())).ErrorCode);
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => b.Function(Ns, "a", (List<DateTime> l) => 1)).ErrorCode);
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => b.Function(Ns, "a", (int[,] m) => 1)).ErrorCode);
    }

    [Fact]
    public void InvalidNamesDelegatesAndOptionsAreRejected()
    {
        var b = new ExtensionFunctionSetBuilder();
        Assert.Equal(ExtensionErrorCodes.InvalidRegistration, Reject(() => b.Function(Ns, "not a name", () => 1)).ErrorCode);
        Assert.Equal(ExtensionErrorCodes.InvalidRegistration, Reject(() => b.Function(Ns, "m", (Func<int>)(() => 1) + (() => 2))).ErrorCode);
        Assert.Equal(ExtensionErrorCodes.InvalidRegistration, Reject(() => b.Function(Ns, "c", (string s, ExtensionContext c) => 1)).ErrorCode);
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => b.Function(Ns, "r", () => "x", o => o.Returns("xs:integer"))).ErrorCode);   // a string cannot hold xs:integer (EX1: Returns overrides mapped results too)
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => b.Function(Ns, "u", (XdmSequence s) => s, o => o.Returns("acme:money"))).ErrorCode);
        Assert.Equal(ExtensionErrorCodes.InvalidRegistration, Reject(() => b.RawFunction(Ns, "bad", 2, 1, (c, a) => Seq.Empty)).ErrorCode);
        Assert.Equal(ExtensionErrorCodes.InvalidRegistration, Reject(() => b.RawFunction(Ns, "bad2", 0, 2, (c, a) => Seq.Empty, new FunctionSignature([], Sig("item()*")))).ErrorCode);
    }

    // ---------------------------------------------------------------- the set: immutability, description, flags

    [Fact]
    public void SetIsImmutableAndIndependentOfTheBuilder()
    {
        var b = new ExtensionFunctionSetBuilder().Function(Ns, "one", () => 1);
        var first = b.Build();
        b.Function(Ns, "two", () => 2);
        var second = b.Build();
        Assert.Single(first.Functions);
        Assert.Equal(2, second.Functions.Count);
        Assert.False(first.Contains(new QName(Ns, "two"), 0));
        Assert.IsNotType<List<ExtensionFunctionDescriptor>>(first.Functions);
        Assert.Throws<NotSupportedException>(() => ((IList<ExtensionFunctionDescriptor>)first.Functions).Add(null!));
        Assert.Throws<NotSupportedException>(() => ((IList<string>)first.Namespaces).Add("x"));
    }

    [Fact]
    public void DescribeIsDeterministicAndSorted()
    {
        var a = StandardSet().Describe();
        var b = StandardSet().Describe();
        Assert.Equal(a, b);
        Assert.Contains("Q{urn:acme:fn}slug(xs:string) as xs:string [deterministic, use-when] - slugify", a);
        Assert.Contains("Q{urn:acme:fn}opt-len(xs:string?) as xs:integer?", a);
        Assert.Contains("Q{urn:acme:fn}sum(xs:integer*) as xs:integer", a);
        Assert.Contains("Q{urn:acme:fn}raw-many#1..* (raw)", a);
        var keys = a.TrimEnd('\n').Split('\n').Select(l => l[..l.IndexOfAny(['(', '#'])]).ToArray();
        Assert.Equal(keys.Order(StringComparer.Ordinal).ToArray(), keys);
    }

    [Fact]
    public void DescriptorMetadata()
    {
        var set = new ExtensionFunctionSetBuilder()
            .Function(Ns, "pure", (string s) => s, o => o.Deterministic())
            .Function(Ns, "impure", (string s) => s)
            .Function(Ns, "visible", (string s) => s, o => o.Deterministic().VisibleInDynamicEvaluation())
            .Function(Ns, "pure-ctx", (ExtensionContext c, string s) => s, o => o.Deterministic())
            .Function(Ns, "forced", (string s) => s, o => o.AvailableInUseWhen(true))
            .Build();
        ExtensionFunctionDescriptor D(string n) => set.Functions.Single(f => f.LocalName == n);
        Assert.True(D("pure").Deterministic);
        Assert.True(D("pure").AvailableInUseWhen);
        Assert.False(D("impure").Deterministic);
        Assert.False(D("impure").AvailableInUseWhen);
        Assert.False(D("impure").VisibleInDynamicEvaluation);       // default: hidden from xsl:evaluate
        Assert.True(D("visible").VisibleInDynamicEvaluation);
        Assert.False(D("pure-ctx").AvailableInUseWhen);             // uses the focus
        Assert.True(D("forced").AvailableInUseWhen);
        Assert.Equal(["xs:string"], D("pure").ParameterTypes);
        Assert.Equal("xs:string", D("pure").ReturnType);
    }

    // ---------------------------------------------------------------- visibility in the library

    [Fact]
    public void FunctionsAreRegisteredWithArityAndSignature()
    {
        var set = StandardSet();
        var lib = Ctx(set).Functions;
        var slug = new QName(Ns, "slug");
        Assert.True(lib.TryGet(slug, 1, out _));
        Assert.False(lib.TryGet(slug, 0, out _));
        Assert.False(lib.TryGet(slug, 2, out _));
        Assert.True(lib.TryGetSignature(slug, 1, out var sig));
        Assert.Equal("string", Names(sig.ParamTypes[0]));
        Assert.True(lib.TryGet(new QName(Ns, "raw"), 2, out _));
        Assert.False(lib.TryGet(new QName(Ns, "raw"), 3, out _));
        Assert.True(lib.TryGet(new QName(Ns, "raw-many"), 12, out _));   // variadic
        Assert.False(lib.TryGet(new QName(Ns, "raw-many"), 0, out _));
        Assert.False(FunctionLibrary.Default20.TryGet(slug, 1, out _));  // the shared standard library is untouched
        Assert.False(FunctionLibrary.Default31.TryGet(slug, 1, out _));
    }

    private static string Names(Ast.SequenceType t) => t.AtomicType?.Local ?? "?";

    [Theory]
    [InlineData("function-lookup(xs:QName('a:slug'), 1) => exists()", "true")]
    [InlineData("function-lookup(QName('urn:acme:fn', 'slug'), 0) => exists()", "false")]
    [InlineData("function-lookup(QName('urn:acme:fn', 'slug'), 2) => exists()", "false")]
    [InlineData("function-arity(function-lookup(QName('urn:acme:fn', 'add'), 2))", "2")]
    [InlineData("function-arity(a:add#2)", "2")]
    [InlineData("local-name-from-QName(function-name(a:slug#1))", "slug")]
    [InlineData("function-lookup(QName('urn:acme:fn', 'slug'), 1)('Ab C')", "ab-c")]
    [InlineData("a:slug#1 instance of function(xs:string) as xs:string", "true")]
    [InlineData("a:slug#1 instance of function(xs:integer) as xs:string", "false")]
    [InlineData("a:add#2 instance of function(xs:integer, xs:integer) as xs:integer", "true")]
    [InlineData("a:opt-len#1 instance of function(xs:string?) as xs:integer?", "true")]
    [InlineData("a:sum#1 instance of function(xs:integer*) as xs:integer", "true")]
    [InlineData("for-each(('A B', 'C D'), a:slug#1)", "a-b c-d")]
    [InlineData("a:raw-typed#1 instance of function(xs:integer) as xs:integer", "true")]
    [InlineData("a:raw#1 instance of function(item()*) as item()*", "true")]
    public void FunctionLookupArityAndNamedReferencesSeeExtensionFunctions(string xpath, string expected) =>
        Assert.Equal(expected, Str(StandardSet(), xpath));

    [Fact]
    public void FunctionItemsCoerceTheirArguments()
    {
        var set = StandardSet();
        Assert.Equal("XPTY0004", Code(set, "a:slug#1(5)"));                // typed function item: the argument is checked
        Assert.Equal("6", Str(set, "a:twice#1(3)"));
    }

    [Fact]
    public void SignaturesSurviveALanguageVersionSwitch()
    {
        var set = StandardSet();
        var ctx = StaticContext.Default.WithExtensionFunctions(set).WithNamespace("a", Ns)
            .WithLanguageVersion(XPathLanguageVersion.XPath30).WithLanguageVersion(XPathLanguageVersion.XPath31);
        Assert.True(ctx.Functions.TryGetSignature(new QName(Ns, "slug"), 1, out _));
        Assert.True(ctx.Functions.TryGet(new QName(Ns, "slug"), 1, out _));
        Assert.Single(ctx.ExtensionFunctions);
        Assert.Equal("true", string.Join("", XPathExpression.Compile("a:slug#1 instance of function(xs:string) as xs:string", ctx).Evaluate((IItem?)null).Select(i => i.StringValue)));
    }

    [Fact]
    public void WithExtensionFunctionsDoesNotChangeTheOriginalContext()
    {
        var set = StandardSet();
        var plain = StaticContext.Default;
        var extended = plain.WithExtensionFunctions(set);
        Assert.False(plain.Functions.TryGet(new QName(Ns, "slug"), 1, out _));
        Assert.True(extended.Functions.TryGet(new QName(Ns, "slug"), 1, out _));
        Assert.Empty(plain.ExtensionFunctions);
    }

    [Fact]
    public void WithoutExtensionFunctionsNothingChanges()
    {
        var ctx = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).Build();
        Assert.Same(FunctionLibrary.Default31, ctx.Functions);
        Assert.Empty(ctx.ExtensionFunctions);
        Assert.Same(FunctionLibrary.Default20, StaticContext.Default.Functions);
        // the empty set registers nothing but does not break
        var withEmpty = StaticContext.CreateBuilder().AddExtensionFunctions(ExtensionFunctionSet.Empty).Build();
        Assert.Empty(ExtensionFunctionSet.Empty.Functions);
        Assert.True(withEmpty.Functions.TryGet(new QName(FunctionLibrary.FnNamespace, "concat"), 3, out _));
    }

    [Fact]
    public void BuiltInFunctionsAreNotReplaceable()
    {
        // fn: is reserved, so a host cannot shadow a built-in; the registration itself fails.
        Assert.Equal(ExtensionErrorCodes.ReservedNamespace,
            Reject(() => new ExtensionFunctionSetBuilder().Function(FunctionLibrary.FnNamespace, "concat", (string a) => a)).ErrorCode);
    }

    // ---------------------------------------------------------------- thread safety

    [Fact]
    public void ConcurrentCallsAndFirstCallCompilationAreSafe()
    {
        var set = StandardSet();                      // nothing compiled yet: threads race on the lazy invokers
        var ctx = Ctx(set);
        var errors = new List<Exception>();
        Parallel.For(0, 16, new ParallelOptions { MaxDegreeOfParallelism = 16 }, t =>
        {
            try
            {
                for (int i = 0; i < 300; i++)
                {
                    var r = XPathExpression.Compile($"a:add({i}, {t}) + string-length(a:slug('A B')) + a:sum((1, 2))", ctx).Evaluate((IItem?)null);
                    if (((XsInteger)r[0]).Value != i + t + 3 + 3) throw new InvalidOperationException("wrong result");
                }
            }
            catch (Exception e) { lock (errors) errors.Add(e); }
        });
        Assert.Empty(errors);
    }

    [Fact]
    public void StatefulHostFunctionIsCalledPerEvaluation()
    {
        var set = StandardSet();
        var ctx = Ctx(set);
        var e = XPathExpression.Compile("(a:counter(), a:counter(), a:counter())", ctx);
        var r = e.Evaluate((IItem?)null);
        Assert.Equal(3, r.Count);
        Assert.Equal(["1", "2", "3"], r.Select(i => i.StringValue).Order().ToArray());
    }

    [Fact]
    public void WarmupBuildsAllInvokers()
    {
        var set = StandardSet();
        set.Warmup();
        Assert.Equal("7", Str(set, "a:add(3, 4)"));
    }

    [Fact]
    public void ServicesAreReachableThroughTheContext()
    {
        var sp = new Provider();
        IServiceProvider? seen = null;
        var set = new ExtensionFunctionSetBuilder().Services(sp)
            .Function(Ns, "svc", (ExtensionContext c) => { seen = c.Services; return c.FunctionName.Local; })
            .Build();
        Assert.Equal("svc", Str(set, "a:svc()"));
        Assert.Same(sp, seen);
        Assert.Same(sp, set.Services);
    }

    private sealed class Provider : IServiceProvider { public object? GetService(Type t) => null; }

    [Fact]
    public void InstanceMethodsOfHostObjectsAreRegisteredAsDelegates()
    {
        var host = new Greeter("Hi");
        var set = new ExtensionFunctionSetBuilder().Function(Ns, "greet", host.Greet).Function(Ns, "static", Greeter.Shout).Build();
        Assert.Equal("Hi Bob", Str(set, "a:greet('Bob')"));
        Assert.Equal("BOB", Str(set, "a:static('bob')"));
    }

    private sealed class Greeter(string greeting)
    {
        public string Greet(string name) => greeting + " " + name;
        public static string Shout(string s) => s.ToUpperInvariant();
    }
}
