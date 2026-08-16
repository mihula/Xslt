using System.Numerics;
using System.Reflection;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Extensions;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Tests.Extensions;

/// <summary>Package EX2: attribute discovery (Type, AddAssembly), instance lifetimes, optional parameters, MethodInfo registration, typed delegate overloads, rejected signatures.</summary>
public class ExtensionDiscoveryTests
{
    internal const string Ns = "urn:acme:disc";

    // ------------------------------------------------------------------ fixtures

    [XPathNamespace(Ns)]
    public sealed class Sample
    {
        public Sample() { }
        public Sample(int id) { Id = id; }
        public int Id { get; }

        [XPathFunction] public string WhoAmI() => "inst" + Id;
        [XPathFunction("concat-all")] public string ConcatAll(params string[] parts) => string.Concat(parts) + Id;
        [XPathFunction(Deterministic = true, Description = "adds one")] public static long AddOne(long n) => n + 1;
        [XPathFunction] public static string Greet(string name, string? greeting = null) => (greeting ?? "Hello") + " " + name;
        [XPathFunction] public static string Opt(string a, [XPathOptional] string? b, [XPathOptional] long? c) => $"{a}/{b ?? "-"}/{c?.ToString() ?? "-"}";
        [XPathFunction] public static string WithContext(ExtensionContext c, string s) => c.FunctionName.Local + ":" + s;
        [XPathFunction(Streamability = ExtensionStreamability.Motionless)] public static double SumWeights(IReadOnlyList<double> weights) => weights.Sum();
        [XPathFunction] public static string XMLParserName(string s) => s;
        public static string Hidden(string s) => s;          // no attribute: never registered
        public string AlsoHidden() => "no";
    }

    [XPathNamespace(Ns)]
    public static class StaticFns
    {
        [XPathFunction] public static string Twice(string s) => s + s;
    }

    [XPathNamespace(Ns)] public sealed class AsyncFns { [XPathFunction] public static Task<string> Slow(string s) => Task.FromResult(s); }
    [XPathNamespace(Ns)] public sealed class AsyncVoid { [XPathFunction] public static Task Slow(string s) => Task.CompletedTask; }
    [XPathNamespace(Ns)] public sealed class ValueTaskFns { [XPathFunction] public static ValueTask<string> Slow(string s) => ValueTask.FromResult(s); }
    [XPathNamespace(Ns)] public sealed class UlongFns { [XPathFunction] public static ulong Big(ulong n) => n; }
    [XPathNamespace(Ns)] public sealed class BigIntFns { [XPathFunction] public static BigInteger Big(BigInteger n) => n; }
    [XPathNamespace(Ns)] public sealed class GenericFns { [XPathFunction] public static T Id<T>(T t) => t; }
    [XPathNamespace(Ns)] public sealed class RefFns { [XPathFunction] public static string R(ref string s) => s; }
    [XPathNamespace(Ns)] public sealed class OutFns { [XPathFunction] public static string O(out int n) { n = 1; return ""; } }
    [XPathNamespace(Ns)] public sealed class PrivateFns { [XPathFunction] private static string P(string s) => s; }
    [XPathNamespace(Ns)] public sealed class NoMethods { public static string P(string s) => s; }
    public sealed class NoNamespace { [XPathFunction] public static string P(string s) => s; }
    [XPathNamespace("http://www.w3.org/2005/xpath-functions")] public sealed class ReservedFns { [XPathFunction] public static string P(string s) => s; }
    [XPathNamespace(Ns)] public sealed class BadOptional { [XPathFunction] public static string P([XPathOptional] string notNullable) => notNullable; }
    [XPathNamespace(Ns)] public sealed class BadOptionalOrder { [XPathFunction] public static string P([XPathOptional] string? a, string b) => b; }
    [XPathNamespace(Ns)] public sealed class OverlapFns { [XPathFunction("f")] public static string A(string s) => s; [XPathFunction("f")] public static string B(string s) => s; }
    [XPathNamespace(Ns)] public sealed class Overloads { [XPathFunction("f")] public static string A(string s) => "1" + s; [XPathFunction("f")] public static string B(string s, string t) => "2" + s + t; }
    [XPathNamespace(Ns)] public sealed class BadName { [XPathFunction("not a name")] public static string A(string s) => s; }

    public sealed class Plain
    {
        public string Name { get; init; } = "";
        public string Hello(string who) => Name + who;
        public static string Stat(string s) => s + "!";
        public static Task<int> Later() => Task.FromResult(1);
        public static T Generic<T>(T t) => t;
        public static string Ref(ref int n) => "";
        public static ulong Big() => 1;
        public static string Opt(string a, string? b = null, long c = 5) => $"{a}{b}{c}";
    }

    private sealed class Provider(params object[] services) : IServiceProvider
    {
        public object? GetService(Type t) => services.FirstOrDefault(t.IsInstanceOfType);
    }

    // ------------------------------------------------------------------ helpers

    public static TheoryData<ExtensionInvokerMode> Modes => new() { ExtensionInvokerMode.Compiled, ExtensionInvokerMode.Reflection };

    private static StaticContext Ctx(ExtensionFunctionSet set) =>
        StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).AddNamespace("a", Ns).AddExtensionFunctions(set).Build();

    private static readonly XdmNode Root = XdmTreeBuilder.Parse("<r><x>5</x></r>").Root;

    private static string Str(ExtensionFunctionSet set, string xpath) => string.Join(" ", XPathExpression.Compile(xpath, Ctx(set)).Evaluate(Root).Select(i => i.StringValue));

    private static string Code(ExtensionFunctionSet set, string xpath)
    {
        try { Str(set, xpath); }
        catch (XPathErrorException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }

    private static string Reject(Action a) => Assert.Throws<ExtensionRegistrationException>(a).ErrorCode;

    private static ExtensionFunctionSetBuilder B(ExtensionInvokerMode mode = ExtensionInvokerMode.Compiled) => new ExtensionFunctionSetBuilder().InvokerMode(mode);

    // ------------------------------------------------------------------ Type<T>

    [Theory, MemberData(nameof(Modes))]
    public void StaticMethodsNeedNoInstance(ExtensionInvokerMode mode)
    {
        var set = B(mode).Type<Sample>().Build();
        Assert.Equal("3", Str(set, "a:add-one(2)"));
        Assert.Equal("Hello x", Str(set, "a:greet('x')"));
        Assert.Equal("Hi x", Str(set, "a:greet('x', 'Hi')"));
        Assert.Equal("with-context:q", Str(set, "a:with-context('q')"));
        Assert.Equal("6", Str(set, "a:sum-weights((1, 2, 3))"));
        Assert.Equal("v", Str(set, "a:xml-parser-name('v')"));
    }

    [Fact]
    public void OnlyAttributedMethodsAreRegistered_AndNamesAreKebabCase()
    {
        var set = B().Type<Sample>().Build();
        var names = set.Functions.Select(f => f.LocalName).Distinct().Order().ToArray();
        Assert.Equal(["add-one", "concat-all", "greet", "opt", "sum-weights", "who-am-i", "with-context", "xml-parser-name"], names);
        Assert.Equal("XPST0017", Code(set, "a:hidden('x')"));
        Assert.Equal("XPST0017", Code(set, "a:also-hidden()"));
        Assert.DoesNotContain(set.Functions, f => f.LocalName is "object" or "to-string" or "get-hash-code" or "equals");
        var add = set.Functions.Single(f => f.LocalName == "add-one");
        Assert.True(add.Deterministic);
        Assert.Equal("adds one", add.Description);
        Assert.Equal(ExtensionStreamability.Motionless, set.Functions.Single(f => f.LocalName == "sum-weights").Streamability);
        Assert.Contains("Q{" + Ns + "}add-one(xs:integer) as xs:integer", set.Describe());
        Assert.True(set.IsNamespaceAllowed(Ns));
    }

    [Theory]
    [InlineData("ConcatAll", "concat-all")]
    [InlineData("XMLParser", "xml-parser")]
    [InlineData("Get2Items", "get2-items")]
    [InlineData("vat", "vat")]
    [InlineData("A", "a")]
    [InlineData("HTTPGet", "http-get")]
    public void KebabCase(string net, string expected) =>
        Assert.Equal(expected, Xslt.XPath.Extensions.Discovery.ExtensionDiscovery.KebabCase(net));

    [Theory, MemberData(nameof(Modes))]
    public void InstanceMethodWithoutAnInstanceFailsAtRunTime(ExtensionInvokerMode mode)
    {
        var set = B(mode).Type<Sample>().Build();
        Assert.Equal("XEXT0016", Code(set, "a:who-am-i()"));          // nobody supplies a Sample: the engine never creates one
        Assert.Equal("XEXT0016", Code(set, "a:concat-all('x')"));
    }

    [Theory, MemberData(nameof(Modes))]
    public void ExplicitInstanceIsASingleton(ExtensionInvokerMode mode)
    {
        var set = B(mode).Type(new Sample(7)).Build();
        Assert.Equal("inst7", Str(set, "a:who-am-i()"));
        Assert.Equal("ab7", Str(set, "a:concat-all('a', 'b')"));
        Assert.Equal("7", Str(set, "a:concat-all()"));
        Assert.Equal("inst7", Str(set, "a:who-am-i()"));
    }

    [Theory, MemberData(nameof(Modes))]
    public void InstanceFromTheServiceProvider(ExtensionInvokerMode mode)
    {
        var set = B(mode).Services(new Provider(new Sample(3))).Type<Sample>().Build();
        Assert.Equal("inst3", Str(set, "a:who-am-i()"));
        Assert.Equal("xy3", Str(set, "a:concat-all('x', 'y')"));
    }

    [Fact]
    public void ProviderIsAskedForEachCall_TheHostControlsLifetime()
    {
        int asked = 0;
        var provider = new CountingProvider(() => { asked++; return new Sample(asked); });
        var set = B().Services(provider).Type<Sample>().Build();
        Assert.Equal("inst1", Str(set, "a:who-am-i()"));
        Assert.Equal("inst2", Str(set, "a:who-am-i()"));
    }

    private sealed class CountingProvider(Func<object> make) : IServiceProvider
    {
        public object? GetService(Type t) => t == typeof(Sample) ? make() : null;
    }

    [Fact]
    public void FactorySingleton_RunsOnceWithTheSetProvider()
    {
        int made = 0;
        IServiceProvider? seen = null;
        var provider = new Provider();
        var set = B().Services(provider).Type<Sample>(sp => { made++; seen = sp; return new Sample(made); }, ExtensionLifetime.Singleton).Build();
        Assert.Equal("inst1", Str(set, "a:who-am-i()"));
        Assert.Equal("inst1", Str(set, "a:who-am-i()"));
        Assert.Equal(1, made);
        Assert.Same(provider, seen);
    }

    [Fact]
    public async Task FactorySingleton_IsCreatedOnceUnderConcurrency()
    {
        int made = 0;
        var set = B().Type<Sample>(_ => { Interlocked.Increment(ref made); Thread.Sleep(20); return new Sample(1); }, ExtensionLifetime.Singleton).Build();
        var tasks = Enumerable.Range(0, 8).Select(_ => Task.Run(() => Str(set, "a:who-am-i()"))).ToArray();
        var results = await Task.WhenAll(tasks);
        Assert.All(results, r => Assert.Equal("inst1", r));
        Assert.Equal(1, made);
    }

    [Fact]
    public void FactoryPerCall_AndPerTransformationOutsideARun()
    {
        int made = 0;
        var perCall = B().Type<Sample>(_ => new Sample(++made), ExtensionLifetime.PerCall).Build();
        Assert.Equal("inst1 inst2", Str(perCall, "(a:who-am-i(), a:who-am-i())"));
        made = 0;
        var perRun = B().Type<Sample>(_ => new Sample(++made), ExtensionLifetime.PerTransformation).Build();   // plain XPath has no run: behaves per call
        Assert.Equal("inst1 inst2", Str(perRun, "(a:who-am-i(), a:who-am-i())"));
    }

    [Fact]
    public void FactoryReturningNull_IsXEXT0016()
    {
        var set = B().Type<Sample>(_ => null!, ExtensionLifetime.PerCall).Build();
        Assert.Equal("XEXT0016", Code(set, "a:who-am-i()"));
    }

    [Fact]
    public void NonGenericTypeForAStaticClass()
    {
        var set = B().Type(typeof(StaticFns)).Build();
        Assert.Equal("aa", Str(set, "a:twice('a')"));
    }

    [Fact]
    public void ConfigureAppliesToAllFunctionsOfTheType()
    {
        var set = B().Type<Sample>(o => o.VisibleInDynamicEvaluation()).Build();
        Assert.All(set.Functions, f => Assert.True(f.VisibleInDynamicEvaluation));
    }

    [Fact]
    public void OverloadsWithDifferentAritiesShareAName()
    {
        var set = B().Type<Overloads>().Build();
        Assert.Equal("1a", Str(set, "a:f('a')"));
        Assert.Equal("2ab", Str(set, "a:f('a', 'b')"));
    }

    // ------------------------------------------------------------------ optional parameters

    [Theory, MemberData(nameof(Modes))]
    public void OptionalParametersGiveArities(ExtensionInvokerMode mode)
    {
        var set = B(mode).Type<Sample>().Build();
        Assert.Equal("x/-/-", Str(set, "a:opt('x')"));
        Assert.Equal("x/y/-", Str(set, "a:opt('x', 'y')"));
        Assert.Equal("x/y/4", Str(set, "a:opt('x', 'y', 4)"));
        Assert.Equal("x/-/4", Str(set, "a:opt('x', (), 4)"));
        Assert.Equal("XPST0017", Code(set, "a:opt()"));
        Assert.Equal("XPST0017", Code(set, "a:opt('x', 'y', 4, 5)"));
        var d = set.Functions.Single(f => f.LocalName == "opt");
        Assert.Equal((1, 3), (d.MinArity, d.MaxArity));
        Assert.Equal(["xs:string", "xs:string?", "xs:integer?"], d.ParameterTypes);
    }

    [Fact]
    public void XPathOptionalWorksOnLambdaParameters()
    {
        var set = B().Function(Ns, "l", ([XPathOptional] string? a) => a ?? "none").Build();
        Assert.Equal("none", Str(set, "a:l()"));
        Assert.Equal("v", Str(set, "a:l('v')"));
    }

    [Fact]
    public void OptionalPartlyViaCSharpDefaultsAndAttribute_OnMethodInfo()
    {
        var m = typeof(Plain).GetMethod(nameof(Plain.Opt))!;
        var set = B().Function(Ns, "o", m).Build();
        Assert.Equal("x5", Str(set, "a:o('x')"));
        Assert.Equal("xy5", Str(set, "a:o('x', 'y')"));
        Assert.Equal("xy9", Str(set, "a:o('x', 'y', 9)"));
    }

    // ------------------------------------------------------------------ rejected signatures

    [Fact]
    public void RejectedSignatures()
    {
        Assert.Equal(ExtensionErrorCodes.AsyncNotSupported, Reject(() => B().Type<AsyncFns>()));
        Assert.Equal(ExtensionErrorCodes.AsyncNotSupported, Reject(() => B().Type<AsyncVoid>()));
        Assert.Equal(ExtensionErrorCodes.AsyncNotSupported, Reject(() => B().Type<ValueTaskFns>()));
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => B().Type<UlongFns>()));
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => B().Type<BigIntFns>()));
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => B().Type<GenericFns>()));
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => B().Type<RefFns>()));
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => B().Type<OutFns>()));
        Assert.Equal(ExtensionErrorCodes.InvalidRegistration, Reject(() => B().Type<PrivateFns>()));
        Assert.Equal(ExtensionErrorCodes.InvalidRegistration, Reject(() => B().Type<NoMethods>()));
        Assert.Equal(ExtensionErrorCodes.InvalidRegistration, Reject(() => B().Type<NoNamespace>()));
        Assert.Equal(ExtensionErrorCodes.ReservedNamespace, Reject(() => B().Type<ReservedFns>()));
        Assert.Equal(ExtensionErrorCodes.InvalidRegistration, Reject(() => B().Type<BadOptional>()));
        Assert.Equal(ExtensionErrorCodes.InvalidRegistration, Reject(() => B().Type<BadOptionalOrder>()));
        Assert.Equal(ExtensionErrorCodes.Duplicate, Reject(() => B().Type<OverlapFns>()));
        Assert.Equal(ExtensionErrorCodes.InvalidRegistration, Reject(() => B().Type<BadName>()));
        Assert.Equal(ExtensionErrorCodes.InvalidRegistration, Reject(() => B().Type(typeof(Sample), new object())));
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => B().Type(typeof(List<>))));
    }

    [Fact]
    public void NamespaceAllowListAppliesToDiscovery()
    {
        Assert.Equal(ExtensionErrorCodes.NamespaceNotAllowed, Reject(() => B().AllowNamespaces("urn:other").Type<Sample>()));
        Assert.NotEmpty(B().AllowNamespaces(Ns).Type<Sample>().Build().Functions);
    }

    [Fact]
    public void FailedTypeRegistrationRegistersNothing()
    {
        var b = B().Function(Ns, "keep", (string s) => s);
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => b.Type<UlongFns>()));
        Assert.Equal(["keep"], b.Build().Functions.Select(f => f.LocalName));
        // A type that clashes with an earlier registration half-way leaves the builder as it was.
        var c = B().Function(Ns, "greet", (string s) => s);
        Assert.Equal(ExtensionErrorCodes.Duplicate, Reject(() => c.Type<Sample>()));
        Assert.Equal(["greet"], c.Build().Functions.Select(f => f.LocalName));
    }

    // ------------------------------------------------------------------ MethodInfo + target

    [Theory, MemberData(nameof(Modes))]
    public void MethodInfoWithTarget(ExtensionInvokerMode mode)
    {
        var plain = new Plain { Name = "hi " };
        var set = B(mode)
            .Function(Ns, "hello", typeof(Plain).GetMethod(nameof(Plain.Hello))!, plain)
            .Function(Ns, "stat", typeof(Plain).GetMethod(nameof(Plain.Stat))!)
            .Namespace(Ns, n => n.Function("hello2", typeof(Plain).GetMethod(nameof(Plain.Hello))!, new Plain { Name = "yo " }))
            .Build();
        Assert.Equal("hi bob", Str(set, "a:hello('bob')"));
        Assert.Equal("yo bob", Str(set, "a:hello2('bob')"));
        Assert.Equal("x!", Str(set, "a:stat('x')"));
    }

    [Fact]
    public void MethodInfoRejections()
    {
        var t = typeof(Plain);
        Assert.Equal(ExtensionErrorCodes.InvalidRegistration, Reject(() => B().Function(Ns, "h", t.GetMethod(nameof(Plain.Hello))!)));                   // instance, no target
        Assert.Equal(ExtensionErrorCodes.InvalidRegistration, Reject(() => B().Function(Ns, "h", t.GetMethod(nameof(Plain.Hello))!, "not a Plain")));
        Assert.Equal(ExtensionErrorCodes.InvalidRegistration, Reject(() => B().Function(Ns, "h", t.GetMethod(nameof(Plain.Stat))!, new Plain())));        // static with a target
        Assert.Equal(ExtensionErrorCodes.AsyncNotSupported, Reject(() => B().Function(Ns, "h", t.GetMethod(nameof(Plain.Later))!)));
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => B().Function(Ns, "h", t.GetMethod(nameof(Plain.Generic))!)));
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => B().Function(Ns, "h", t.GetMethod(nameof(Plain.Ref))!)));
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => B().Function(Ns, "h", t.GetMethod(nameof(Plain.Big))!)));
        Assert.Equal(ExtensionErrorCodes.UnsupportedType, Reject(() => B().Function(Ns, "h", t.GetMethod(nameof(Plain.Generic))!.MakeGenericMethod(typeof(ulong)))));
        Assert.Throws<ArgumentNullException>(() => B().Function(Ns, "h", (MethodInfo)null!));
    }

    // ------------------------------------------------------------------ typed delegate overloads

    [Theory, MemberData(nameof(Modes))]
    public void TypedFuncOverloads_ZeroToEightParameters(ExtensionInvokerMode mode)
    {
        var set = B(mode)
            .Function<string>(Ns, "f0", () => "zero")
            .Function<string, string>(Ns, "f1", a => a + "1")
            .Function<string, string, string>(Ns, "f2", (a, b) => a + b)
            .Function<long, long, long, long>(Ns, "f3", (a, b, c) => a + b + c)
            .Function<long, long, long, long, long>(Ns, "f4", (a, b, c, d) => a + b + c + d)
            .Function<long, long, long, long, long, long>(Ns, "f5", (a, b, c, d, e) => a + b + c + d + e)
            .Function<long, long, long, long, long, long, long>(Ns, "f6", (a, b, c, d, e, f) => a + b + c + d + e + f)
            .Function<long, long, long, long, long, long, long, long>(Ns, "f7", (a, b, c, d, e, f, g) => a + b + c + d + e + f + g)
            .Function<long, long, long, long, long, long, long, long, long>(Ns, "f8", (a, b, c, d, e, f, g, h) => a + b + c + d + e + f + g + h)
            .Function<ExtensionContext, string, string>(Ns, "fc", (c, s) => c.FunctionName.Local + s)
            .Namespace(Ns, n => n.Function<long, long>("nsf", x => x * 2))
            .Build();
        Assert.Equal("zero", Str(set, "a:f0()"));
        Assert.Equal("x1", Str(set, "a:f1('x')"));
        Assert.Equal("xy", Str(set, "a:f2('x', 'y')"));
        Assert.Equal("6", Str(set, "a:f3(1, 2, 3)"));
        Assert.Equal("10", Str(set, "a:f4(1, 2, 3, 4)"));
        Assert.Equal("15", Str(set, "a:f5(1, 2, 3, 4, 5)"));
        Assert.Equal("21", Str(set, "a:f6(1, 2, 3, 4, 5, 6)"));
        Assert.Equal("28", Str(set, "a:f7(1, 2, 3, 4, 5, 6, 7)"));
        Assert.Equal("36", Str(set, "a:f8(1, 2, 3, 4, 5, 6, 7, 8)"));
        Assert.Equal("fcz", Str(set, "a:fc('z')"));
        Assert.Equal("8", Str(set, "a:nsf(4)"));
        Assert.Equal("XPTY0004", Code(set, "a:f1(1)"));
    }

    [Fact]
    public void ExistingLambdaAndDelegateRegistrationsStillWork()
    {
        var set = B()
            .Function(Ns, "lam", (string s) => s + "!")
            .Function(Ns, "func", new Func<string, string>(s => s + "?"))
            .Function(Ns, "grp", Plain.Stat)
            .Build();
        Assert.Equal("a! a? a!", Str(set, "(a:lam('a'), a:func('a'), a:grp('a'))"));
    }

    // ------------------------------------------------------------------ AddAssembly

    [Fact]
    public void AddAssembly_RegistersAttributedTypesOnly()
    {
        var set = B().Services(new Provider(new Sample(9)))
            .AddAssembly(typeof(ExtensionDiscoveryTests).Assembly, t => t.DeclaringType == typeof(ExtensionDiscoveryTests) && t.Name is nameof(Sample) or nameof(StaticFns))
            .Build();
        Assert.Equal("aa", Str(set, "a:twice('a')"));
        Assert.Equal("inst9", Str(set, "a:who-am-i()"));
        Assert.Equal("XPST0017", Code(set, "a:hidden('x')"));
        Assert.Equal(["Q{" + Ns + "}"], set.Namespaces.Select(n => "Q{" + n + "}"));
    }

    [Fact]
    public void AddAssembly_NothingRegisteredWithoutTheCall_AndRejectionsFailTheWholeCall()
    {
        Assert.Empty(B().Build().Functions);
        var b = B();
        // Unfiltered, the scan reaches the fixtures with rejected signatures: the call fails and registers nothing.
        Assert.IsType<ExtensionRegistrationException>(Record.Exception(() => b.AddAssembly(typeof(ExtensionDiscoveryTests).Assembly)));
        Assert.Empty(b.Build().Functions);
        Assert.Empty(b.Build().Namespaces);
    }

    [Fact]
    public void AddAssembly_FilterAndAssemblyWithoutAttributedTypes()
    {
        var none = B().AddAssembly(typeof(ExtensionFunctionSet).Assembly).Build();       // the engine assembly has no attributed types
        Assert.Empty(none.Functions);
        var filtered = B().AddAssembly(typeof(ExtensionDiscoveryTests).Assembly, t => false).Build();
        Assert.Empty(filtered.Functions);
        Assert.Throws<ArgumentNullException>(() => B().AddAssembly(null!));
    }

    // ------------------------------------------------------------------ the default path

    [Fact]
    public void EmptyAndPlainBuildersAreUntouched()
    {
        Assert.Empty(ExtensionFunctionSet.Empty.Functions);
        var plain = new ExtensionFunctionSetBuilder().Function(Ns, "p", (string s) => s).Build();
        Assert.Equal("v", Str(plain, "a:p('v')"));
    }
}
