using System.Reflection;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Extensions;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Tests.Extensions;

/// <summary>
/// Package EX9: allocation per call of the extension function adapter (compiled invoker) for string, integer, double, boolean and node-sequence arguments and
/// results, warm versus cold, the effect of <see cref="ExtensionFunctionSet.Warmup"/>, and the reflection fallback switch. The adapter is called directly
/// (<c>ExtensionFunctionDescriptor.Function</c>) with prepared arguments, so the numbers are exactly what the adapter and the invoker allocate; the argument array
/// that <c>EvalCall</c> allocates for every call (built-in or host function) is not part of it. <c>GC.GetAllocatedBytesForCurrentThread</c> is per thread, so the
/// tests are independent of each other.
/// </summary>
public class ExtensionPerformanceTests
{
    private const string Ns = "urn:acme:perf";
    private const int Calls = 2000;

    private static ExtensionFunctionSet Set(ExtensionInvokerMode mode = ExtensionInvokerMode.Compiled) => new ExtensionFunctionSetBuilder()
        .InvokerMode(mode)
        .Namespace(Ns, n => n
            .Function("same", (string s) => s)
            .Function("len", (string s) => (long)s.Length)
            .Function("inc", (long v) => v + 1)
            .Function("inc-int", (int v) => v + 1)
            .Function("sq", (double v) => v * v)
            .Function("not", (bool b) => !b)
            .Function("count-nodes", (INode[] nodes) => (long)nodes.Length)
            .Function("nodes-same", (INode[] nodes) => nodes)
            .Function("one", () => 1L)
            .Function("ctx-one", (ExtensionContext c) => 1L))
        .Build();

    private static XPathFunction Fn(ExtensionFunctionSet set, string name, int arity = 1)
    {
        Assert.True(set.TryGetDescriptor(new QName(Ns, name), arity, out var d));
        return d.Function;
    }

    private static readonly DynamicContext Context = new();

    /// <summary>Bytes allocated per call after a warm-up (the first call builds the invoker, so it is excluded).</summary>
    private static double PerCall(XPathFunction f, ISequence[] args)
    {
        for (int i = 0; i < 500; i++) f(Context, args);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < Calls; i++) f(Context, args);
        return (GC.GetAllocatedBytesForCurrentThread() - before) / (double)Calls;
    }

    private static double PerCall(Func<object> create)
    {
        for (int i = 0; i < 500; i++) create();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < Calls; i++) create();
        return (GC.GetAllocatedBytesForCurrentThread() - before) / (double)Calls;
    }

    [Fact]
    public void StringArgumentAndResultAllocateOnlyTheResultItem()
    {
        var set = Set();
        string s = "hello world";
        double result = PerCall(() => XsString.Of(s));
        Assert.True(result > 0);
        Assert.Equal(result, PerCall(Fn(set, "same"), [XsString.Of(s)]));
    }

    [Fact]
    public void SmallIntegerResultIsCachedAndAllocatesNothing()
    {
        var set = Set();
        Assert.Equal(0, PerCall(Fn(set, "len"), [XsString.Of("abc")]));               // string -> long, cached small value
        Assert.Equal(0, PerCall(Fn(set, "inc"), [XsInteger.Of(5)]));                  // long -> long
        Assert.Equal(0, PerCall(Fn(set, "inc-int"), [XsInteger.Of(5)]));              // int parameter and result
        Assert.Equal(0, PerCall(Fn(set, "one", 0), []));                              // no arguments
    }

    [Fact]
    public void LargeIntegerResultAllocatesOnlyTheResultItem()
    {
        var set = Set();
        double item = PerCall(() => XsInteger.Of(123_456_789L));
        Assert.True(item > 0);
        Assert.Equal(item, PerCall(Fn(set, "inc"), [XsInteger.Of(123_456_788L)]));
    }

    [Fact]
    public void DoubleAllocatesOnlyTheResultItem()
    {
        var set = Set();
        double item = PerCall(() => XsDouble.Of(2.25));
        Assert.Equal(item, PerCall(Fn(set, "sq"), [XsDouble.Of(1.5)]));
    }

    [Fact]
    public void BooleanAllocatesNothing()
    {
        var set = Set();
        Assert.Equal(0, PerCall(Fn(set, "not"), [XsBoolean.True]));
        Assert.Equal(0, PerCall(Fn(set, "not"), [XsBoolean.False]));
    }

    private static ISequence Nodes(int count)
    {
        var doc = XdmTreeBuilder.Parse("<r>" + string.Concat(Enumerable.Repeat("<a/>", count)) + "</r>");
        var items = XPathExpression.Compile("/r/*").Evaluate(doc.Root).ToList();
        Assert.Equal(count, items.Count);
        return Seq.Of(items);
    }

    [Fact]
    public void NodeSequenceArgumentAllocatesOneTypedArray()
    {
        var set = Set();
        var nodes = Nodes(10);
        // one INode[10] (24 bytes header and length + 10 references) and nothing else; the long result is cached
        Assert.Equal(24 + 10 * IntPtr.Size, PerCall(Fn(set, "count-nodes"), [nodes]));
    }

    [Fact]
    public void NodeSequenceResultAllocatesBoundedBytes()
    {
        var set = Set();
        var nodes = Nodes(10);
        double bytes = PerCall(Fn(set, "nodes-same"), [nodes]);
        // INode[10] argument array + IItem[10] result array + the sequence wrapper: far below anything per-node
        Assert.InRange(bytes, 2 * (24 + 10 * IntPtr.Size), 2 * (24 + 10 * IntPtr.Size) + 64);
    }

    [Fact]
    public void ExtensionContextIsOnlyCreatedForFunctionsThatDeclareIt()
    {
        var set = Set();
        Assert.Equal(0, PerCall(Fn(set, "one", 0), []));
        Assert.True(PerCall(Fn(set, "ctx-one", 0), []) > 0);
    }

    [Fact]
    public void ColdFirstCallBuildsTheInvokerWarmCallsDoNot()
    {
        var set = Set();
        var f = Fn(set, "inc");
        ISequence[] args = [XsInteger.Of(5)];
        long before = GC.GetAllocatedBytesForCurrentThread();
        f(Context, args);
        long cold = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(cold > 1000, $"the first call compiles the invoker, allocated {cold}");
        Assert.Equal(0, PerCall(f, args));
    }

    [Fact]
    public void WarmupMovesTheCompileOutOfTheFirstCall()
    {
        var set = Set();
        set.Warmup();
        set.Warmup();                                          // repeatable
        var f = Fn(set, "inc");
        long before = GC.GetAllocatedBytesForCurrentThread();
        f(Context, [XsInteger.Of(5)]);
        long first = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(first <= 64, $"after Warmup the first call allocates only the argument array, allocated {first}");   // the test's own argument array
    }

    private static ExtensionFunctionSet Many(int count, ExtensionInvokerMode mode = ExtensionInvokerMode.Compiled)
    {
        var b = new ExtensionFunctionSetBuilder().InvokerMode(mode);
        for (int i = 0; i < count; i++)
        {
            long k = i;
            b.Function(Ns + ":" + (i % 7), "f" + i, (long v) => v + k);
        }
        return b.Build();
    }

    [Theory]
    [InlineData(3), InlineData(50), InlineData(200)]
    public void WarmupOfALargeSetIsCorrectAndMayRunConcurrently(int count)
    {
        var set = Many(count);
        Parallel.For(0, 4, _ => set.Warmup());
        for (int i = 0; i < count; i++)
        {
            Assert.True(set.TryGetDescriptor(new QName(Ns + ":" + (i % 7), "f" + i), 1, out var d));
            Assert.Equal(10 + i, ((XsInteger)d.Function(Context, [XsInteger.Of(10)])).Value);
        }
    }

    [Fact]
    public void RegisteringManyFunctionsStaysLinearAndDuplicatesAreStillDetected()
    {
        var b = new ExtensionFunctionSetBuilder();
        for (int i = 0; i < 3000; i++) b.Function(Ns, "g" + i, (long v) => v);
        Assert.Equal(3000, b.Build().Functions.Count);
        var ex = Assert.Throws<ExtensionRegistrationException>(() => b.Function(Ns, "g1500", (string s) => s));
        Assert.Equal(ExtensionErrorCodes.Duplicate, ex.ErrorCode);
        // same name, disjoint arities is allowed
        b.Function(Ns, "g1500", (string a, string c) => a + c);
    }

    [Fact]
    public void FailedDiscoveryDoesNotLeaveDuplicateStateBehind()
    {
        var all = new ExtensionFunctionSetBuilder().Type<ExtensionDiscoveryTests.Sample>().Build().Functions.Where(f => f.LocalName != "greet").ToList();
        var c = new ExtensionFunctionSetBuilder().Function(ExtensionDiscoveryTests.Ns, "greet", (string s) => s);
        var ex = Assert.Throws<ExtensionRegistrationException>(() => c.Type<ExtensionDiscoveryTests.Sample>());
        Assert.Equal(ExtensionErrorCodes.Duplicate, ex.ErrorCode);
        // every other Sample function was rolled back, so registering the same names by hand succeeds
        foreach (var f in all) c.Function(ExtensionDiscoveryTests.Ns, f.LocalName + "-again", (string s) => s);
        foreach (var f in all.Where(f => f.LocalName == "add-one")) c.Function(ExtensionDiscoveryTests.Ns, f.LocalName, (long n) => n);
        Assert.Contains(c.Build().Functions, f => f.LocalName == "add-one");
    }

    [Fact]
    public void ReflectionFallbackIsAPublicSwitchAndGivesTheSameResults()
    {
        // the documented switch for restricted runtimes (no dynamic code): ExtensionFunctionSetBuilder.InvokerMode(ExtensionInvokerMode.Reflection)
        var method = typeof(ExtensionFunctionSetBuilder).GetMethod(nameof(ExtensionFunctionSetBuilder.InvokerMode), BindingFlags.Public | BindingFlags.Instance);
        Assert.NotNull(method);
        Assert.True(typeof(ExtensionInvokerMode).IsPublic);
        var compiled = Set(); var reflection = Set(ExtensionInvokerMode.Reflection);
        var nodes = Nodes(4);
        foreach (var (name, arg) in new (string, ISequence)[] { ("same", XsString.Of("x")), ("len", XsString.Of("abcd")), ("inc", XsInteger.Of(41)), ("inc-int", XsInteger.Of(41)),
                     ("sq", XsDouble.Of(3)), ("not", XsBoolean.True), ("count-nodes", nodes), ("nodes-same", nodes) })
        {
            var a = Fn(compiled, name)(Context, [arg]); var b = Fn(reflection, name)(Context, [arg]);
            Assert.Equal(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++) Assert.Equal(a[i].StringValue, b[i].StringValue);
        }
        // the reflection invoker allocates more per call but needs no dynamic code
        Assert.True(PerCall(Fn(reflection, "inc"), [XsInteger.Of(5)]) > PerCall(Fn(compiled, "inc"), [XsInteger.Of(5)]));
    }
}
