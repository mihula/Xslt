using System.Reflection;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests.Evaluation;

/// <summary>
/// LIM4a (docs/lim-carrier-design.md 3.3 and 3.6): the setters of the host-service properties of <see cref="DynamicContext"/> change their own context and the copies made from it afterwards,
/// never an existing copy and never the context it was copied from (invariant I1). Written against main first; they must not move when the properties are held by one immutable holder.
/// </summary>
public sealed class HostServicesTests
{
    private class Stub : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => throw new NotSupportedException();
    }

    private static T Hook<T>() where T : class => DispatchProxy.Create<T, Stub>();

    /// <summary>Name, setter, getter and two distinct values of each of the host-service properties.</summary>
    public static IEnumerable<object[]> Properties()
    {
        static object[] P<V>(string name, Action<DynamicContext, V> set, Func<DynamicContext, V> get, V a, V b) where V : class? => [new Prop<V>(name, set, get, a, b)];
        yield return P<Func<string, INode?>?>("DocumentResolver", (c, v) => c.DocumentResolver = v, c => c.DocumentResolver, _ => null, _ => null);
        yield return P<Func<string?, ISequence?>?>("CollectionResolver", (c, v) => c.CollectionResolver = v, c => c.CollectionResolver, _ => null, _ => null);
        yield return P<ISerializerHook>("Serializer", (c, v) => c.Serializer = v, c => c.Serializer, Hook<ISerializerHook>(), Hook<ISerializerHook>());
        yield return P<IUnparsedTextResolver>("UnparsedTextResolver", (c, v) => c.UnparsedTextResolver = v, c => c.UnparsedTextResolver, Hook<IUnparsedTextResolver>(), Hook<IUnparsedTextResolver>());
        yield return P<IEnvironmentProvider>("EnvironmentProvider", (c, v) => c.EnvironmentProvider = v, c => c.EnvironmentProvider, Hook<IEnvironmentProvider>(), Hook<IEnvironmentProvider>());
        yield return P<IXmlParserHook>("XmlParser", (c, v) => c.XmlParser = v, c => c.XmlParser, Hook<IXmlParserHook>(), Hook<IXmlParserHook>());
        yield return P<IFunctionItemResolver>("FunctionItemResolver", (c, v) => c.FunctionItemResolver = v, c => c.FunctionItemResolver, Hook<IFunctionItemResolver>(), Hook<IFunctionItemResolver>());
        yield return P<ITransformHook>("TransformHook", (c, v) => c.TransformHook = v, c => c.TransformHook, Hook<ITransformHook>(), Hook<ITransformHook>());
        yield return P<IXQueryModuleLoader>("XQueryLoader", (c, v) => c.XQueryLoader = v, c => c.XQueryLoader, Hook<IXQueryModuleLoader>(), Hook<IXQueryModuleLoader>());
        yield return P<Func<QName, DynamicContext, ISequence?>?>("GlobalVariables", (c, v) => c.GlobalVariables = v, c => c.GlobalVariables, (_, _) => null, (_, _) => null);
        yield return P<Action<string, ISequence>?>("TraceHandler", (c, v) => c.TraceHandler = v, c => c.TraceHandler, (_, _) => { }, (_, _) => { });
        yield return P<SecurityPolicy?>("Security", (c, v) => c.Security = v, c => c.Security, SecurityPolicy.Legacy, SecurityPolicy.Restricted);
    }

    public interface IProp { string Name { get; } void Check(); }

    public sealed record Prop<V>(string Name, Action<DynamicContext, V> Set, Func<DynamicContext, V> Get, V A, V B) : IProp where V : class?
    {
        public void Check()
        {
            V a = A, b = B;
            var original = new DynamicContext((IItem?)null);
            var untouched = Get(original);

            // set on a copy: the original keeps its value
            var copy = original.WithFocus(null, 1, 1);
            Set(copy, a);
            Assert.Same(a, Get(copy));
            Assert.Equal(untouched, Get(original));
            Assert.NotSame(a, Get(original));

            // set on the original after copying: the copy keeps its value
            var original2 = new DynamicContext((IItem?)null);
            var copy2 = original2.WithFocus(null, 1, 1);
            Set(original2, a);
            Assert.Same(a, Get(original2));
            Assert.NotSame(a, Get(copy2));

            // set before copying: the copy has it, and a later change of the original does not reach it
            var original3 = new DynamicContext((IItem?)null);
            Set(original3, a);
            var copy3 = original3.WithFocus(null, 1, 1);
            Assert.Same(a, Get(copy3));
            Set(original3, b);
            Assert.Same(a, Get(copy3));
            Assert.Same(b, Get(original3));
            Assert.Same(a, Get(copy3.WithVariable(new QName("", "x"), Seq.Empty)));
            Assert.Same(a, Get(copy3.CloneWithStatic(StaticContext.Default)));
            Assert.Same(a, Get(copy3.ForBody(StaticContext.Default, [], [])));
        }

    }

    [Theory]
    [MemberData(nameof(Properties))]
    public void Setter_ChangesOnlyItsOwnContextAndLaterCopies(IProp prop) => prop.Check();

    [Fact]
    public void SecurityAssignedTwice_GivesTwoStates_WithAnEmptyCacheEachTime()
    {
        var c = new DynamicContext((IItem?)null);
        c.Security = SecurityPolicy.Legacy;
        var first = c.SecurityState;
        c.Security = SecurityPolicy.Legacy;
        var second = c.SecurityState;
        Assert.NotNull(first);
        Assert.NotSame(first, second);
        Assert.Same(SecurityPolicy.Legacy, c.Security);
    }

    [Fact]
    public void Doc_IsSameInstanceAcrossCopiesOfOneContext_WithAHostSetPolicy()
    {
        string dir = Path.Combine(Path.GetTempPath(), "hs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "a.xml"), "<r/>");
            var sc = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).BaseUri(new Uri(Path.Combine(dir, "q.xml")).AbsoluteUri).Build();
            var ctx = new DynamicContext((IItem?)null) { Static = sc, Security = SecurityPolicy.Legacy };
            var e = XPathExpression.Compile("doc('a.xml')", sc);
            var d1 = e.Evaluate(ctx)[0];
            Assert.Same(d1, e.Evaluate(ctx.WithFocus(null, 1, 1))[0]);
            ctx.Security = SecurityPolicy.Legacy;   // a new state: an empty cache
            Assert.NotSame(d1, e.Evaluate(ctx)[0]);
        }
        finally { Directory.Delete(dir, true); }
    }

    // ---- 4 (needs the holder, so it could not run on main)
    [Fact]
    public void ACopyShares_TheHolder_AndSettingTheCurrentValueKeepsIt()
    {
        Assert.Null(new DynamicContext((IItem?)null).Host);   // I6: nothing set, nothing allocated
        var root = new DynamicContext((IItem?)null) { Security = SecurityPolicy.Restricted };
        var hook = Hook<ITransformHook>();
        root.TransformHook = hook;
        var copy = root.WithFocus(null, 1, 1);
        Assert.NotNull(root.Host);
        Assert.Same(root.Host, copy.Host);
        Assert.Same(root.Host, root.WithVariable(new QName("", "x"), Seq.Empty).Host);
        Assert.Same(root.Host, root.CloneWithStatic(StaticContext.Default).Host);
        Assert.Same(root.Host, root.ForBody(StaticContext.Default, [], []).Host);
        var before = root.Host;
        root.TransformHook = hook;
        Assert.Same(before, root.Host);   // the value it already has: no new holder
        new DynamicContext((IItem?)null).Security = null;   // clearing what is not there allocates nothing either
        var plain = new DynamicContext((IItem?)null);
        plain.Security = null;
        Assert.Null(plain.Host);
        // a setter replaces the holder of its own context only
        copy.TransformHook = Hook<ITransformHook>();
        Assert.NotSame(root.Host, copy.Host);
        Assert.Same(before, root.Host);
        Assert.Same(root.SecurityState, copy.SecurityState);   // the state is shared by the holders of one lineage
    }

    [Fact]
    public void LimitsFollowTheHolder_AndOnlyAPolicyWithLimitsHasThem()
    {
        var none = new DynamicContext((IItem?)null) { Security = SecurityPolicy.Legacy };
        Assert.Null(none.Limits);
        var limited = new DynamicContext((IItem?)null) { Security = SecurityPolicy.Legacy with { Limits = SecurityPolicy.Legacy.Limits with { MaxSequenceLength = 7, RegexMatchTimeout = TimeSpan.FromSeconds(1) } } };
        Assert.Equal(7, limited.Limits!.MaxSequenceLength);
        Assert.Equal(TimeSpan.FromSeconds(1), limited.Limits.RegexMatchTimeout);
        Assert.Same(limited.Limits, limited.WithFocus(null, 1, 1).Limits);
        limited.Security = null;
        Assert.Null(limited.Limits);
        Assert.Null(limited.WithFocus(null, 1, 1).Limits);
    }

    // ---- 5 (red on main: a copy of a context with a host policy costs a side-table entry)
    private static long BytesPerCopy(DynamicContext c)
    {
        for (int i = 0; i < 1000; i++) c.WithFocus(null, 1, 1);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10_000; i++) c.WithFocus(null, 1, 1);
        return (GC.GetAllocatedBytesForCurrentThread() - before) / 10_000;
    }

    [Fact]
    public void CopyOfAContextWithLoaderAndGlobals_AllocatesAsMuchAsACopyOfAPlainContext_LIM4b()
    {
        long plain = BytesPerCopy(new DynamicContext((IItem?)null));
        var withBoth = new DynamicContext((IItem?)null) { XQueryLoader = Hook<IXQueryModuleLoader>(), GlobalVariables = (_, _) => null };
        long both = BytesPerCopy(withBoth);
        Assert.True(plain == both, $"plain {plain}, with loader and globals {both}");
        Assert.True(withBoth.HasExplicitXQueryLoader);
        Assert.False(new DynamicContext((IItem?)null).HasExplicitXQueryLoader);
    }

    [Fact]
    public void NoSideTableKeyedByDynamicContext_Remains_LIM4b()
    {
        // invariant I7: the loader and the global-variable hook live in the holder, there is no ConditionalWeakTable keyed by the context any more
        var tables = typeof(DynamicContext).GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
            .Where(f => f.FieldType.IsGenericType && f.FieldType.GetGenericTypeDefinition() == typeof(System.Runtime.CompilerServices.ConditionalWeakTable<,>));
        Assert.Empty(tables);
    }

    [Fact]
    public void LoaderAndGlobals_SurviveASecurityChange_AndSecuritySurvivesThem()
    {
        var loader = Hook<IXQueryModuleLoader>();
        Func<QName, DynamicContext, ISequence?> globals = (_, _) => null;
        var c = new DynamicContext((IItem?)null) { XQueryLoader = loader, GlobalVariables = globals };
        c.Security = SecurityPolicy.Restricted;
        Assert.Same(loader, c.XQueryLoader);
        Assert.Same(globals, c.GlobalVariables);
        Assert.NotNull(c.Security);
        c.Security = null;
        Assert.Same(loader, c.XQueryLoader);
        Assert.Same(globals, c.GlobalVariables);
        c.GlobalVariables = null;
        Assert.Null(c.GlobalVariables);
        Assert.Same(loader, c.XQueryLoader);
    }

    [Fact]
    public void CopyOfAContextWithHostSecurity_AllocatesAsMuchAsACopyOfAPlainContext()
    {
        long plain = BytesPerCopy(new DynamicContext((IItem?)null));
        long secured = BytesPerCopy(new DynamicContext((IItem?)null) { Security = SecurityPolicy.Restricted });
        Assert.True(plain == secured, $"plain {plain}, secured {secured}");
    }

    [Fact]
    public void AllHooksAndResolversLiveInTheHolder_NoHookFieldOnTheContext_LIM4c()
    {
        // LIM4c: the context holds one reference to the holder; no hook, resolver, delegate or table field of its own (instance or static)
        var fields = typeof(DynamicContext).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).ToList();
        var offenders = fields.Where(f => (f.FieldType.IsInterface && f.FieldType != typeof(IItem)) || typeof(Delegate).IsAssignableFrom(f.FieldType)
            || f.FieldType.Name.StartsWith("ConditionalWeakTable", StringComparison.Ordinal) || f.FieldType.Name.StartsWith("Dictionary", StringComparison.Ordinal)).Select(f => f.Name).ToList();
        Assert.True(offenders.Count == 0, "hook, delegate or table fields on DynamicContext: " + string.Join(", ", offenders));
        Assert.Single(fields, f => f.FieldType == typeof(HostServices));
        Assert.DoesNotContain(typeof(DynamicContext).GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public),
            f => !f.IsLiteral && f.FieldType.Name.StartsWith("ConditionalWeakTable", StringComparison.Ordinal));
        // and a copy shrinks with it: the instance is not larger than the pinned number of reference fields allows
        int references = fields.Count(f => !f.FieldType.IsValueType);
        Assert.True(references <= 7, $"DynamicContext has {references} reference fields (ContextItem, Scope, _static, _functions, _namespaces, _host, _invokedThrough)");
    }

    [Fact]
    public void CopyOfAContextWithEveryHookAndResolverSet_AllocatesAsMuchAsACopyOfAPlainContext_LIM4c()
    {
        long plain = BytesPerCopy(new DynamicContext((IItem?)null));
        var full = new DynamicContext((IItem?)null)
        {
            DocumentResolver = _ => null, CollectionResolver = _ => null, Serializer = Hook<ISerializerHook>(), UnparsedTextResolver = Hook<IUnparsedTextResolver>(),
            EnvironmentProvider = Hook<IEnvironmentProvider>(), XmlParser = Hook<IXmlParserHook>(), FunctionItemResolver = Hook<IFunctionItemResolver>(), TraceHandler = (_, _) => { },
            TransformHook = Hook<ITransformHook>(), XQueryLoader = Hook<IXQueryModuleLoader>(), GlobalVariables = (_, _) => null, Security = SecurityPolicy.Restricted,
        };
        long all = BytesPerCopy(full);
        Assert.True(plain == all, $"plain {plain}, with every slot set {all}");
        Assert.Same(full.Host, full.WithFocus(null, 1, 1).Host);   // the holder is shared, not copied
    }

    [Fact]
    public void SettingAHookToItsCurrentValue_AllocatesNoHolder_AndNullOnAFreshContextKeepsHostNull_LIM4c()
    {
        var c = new DynamicContext((IItem?)null);
        c.DocumentResolver = null; c.CollectionResolver = null; c.TraceHandler = null;
        Assert.Null(c.Host);
        var ser = Hook<ISerializerHook>();
        c.Serializer = ser;
        var h = c.Host;
        Assert.NotNull(h);
        c.Serializer = ser;
        Assert.Same(h, c.Host);
        c.TraceHandler = (_, _) => { };
        Assert.NotSame(h, c.Host);
        Assert.Same(ser, c.Serializer);   // the other slots survive a change of one
    }

    [Fact]
    public void ResolversAndHooks_SurviveASecurityChange_LIM4c()
    {
        Func<string, INode?> docs = _ => null;
        var c = new DynamicContext((IItem?)null) { DocumentResolver = docs, Serializer = Hook<ISerializerHook>() };
        c.Security = SecurityPolicy.Restricted;
        Assert.Same(docs, c.DocumentResolver);
        c.Security = null;
        Assert.Same(docs, c.DocumentResolver);
        Assert.NotNull(c.Serializer);
    }
}
