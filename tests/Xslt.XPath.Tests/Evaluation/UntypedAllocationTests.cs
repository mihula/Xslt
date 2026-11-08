using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xunit.Abstractions;

namespace Xslt.XPath.Tests.Evaluation;

/// <summary>
/// Zero-cost gate of schema awareness (docs/schema-design.md, "Zero-cost gate"): evaluating on untyped documents allocates exactly what it
/// allocated before the typed-XDM work (SC6). The expected values were measured on the tree before SC6 (main at 4e536a3) with
/// <see cref="GC.GetAllocatedBytesForCurrentThread"/> (thread-local and deterministic: minimum over repeated runs after a warm-up) and are
/// compared with a tolerance of 0.5 % (the allocation of a string or array can differ by an alignment step between runtime builds).
/// PERF2: a context copy is 96 bytes (was 144: "now" and the implicit timezone packed, the invoking function's name a reference), so every value without the path changes is 96 bytes lower again; the two predicate values also lost the sorting of the //i step. LIM4c: every expected value is 128 bytes lower than the SC6 measurement, because each of the two contexts of an evaluation lost 64 bytes (208 to 144, the hooks and resolvers live in the shared holder).
/// If one fails after a deliberate engine change on the default path, re-measure with the output of the failing test and justify it.
/// </summary>
public class UntypedAllocationTests(ITestOutputHelper output)
{
    private const string Xml =
        "<r><i id='a1' n='1'>10</i><i id='a2' n='2'>20</i><i id='a3' n='3'>30</i><i id='a4' n='4'>40</i><i id='a5' n='5'>50</i>"
        + "<i id='a6' n='6'>60</i><i id='a7' n='7'>70</i><i id='a8' n='8'>80</i><i id='a9' n='9'>90</i><i id='b1' n='10'>100</i></r>";

    private static readonly StaticContext Context = StaticContext.Default.WithLanguageVersion(XPathLanguageVersion.XPath31);

    private static long Measure(Action run)
    {
        for (int i = 0; i < 8; i++) run();
        long best = long.MaxValue;
        for (int i = 0; i < 12; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            run();
            best = Math.Min(best, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        return best;
    }

    private long MeasureExpression(string xpath)
    {
        var root = XdmTreeBuilder.Parse(Xml).Root;
        var expr = XPathExpression.Compile(xpath, Context);
        long bytes = Measure(() => expr.Evaluate(new DynamicContext(root)));
        output.WriteLine($"{xpath} => {bytes}");
        return bytes;
    }

    private void Check(string xpath, long expected)
    {
        long actual = MeasureExpression(xpath);
        Assert.True(Math.Abs(actual - expected) <= Math.Max(16, expected * 0.005), $"{xpath}: expected about {expected} bytes, measured {actual}");
    }

    [Fact] public void General_comparison_of_attributes() => Check("count(//i[@id = 'a7'])", GeneralComparison);
    [Fact] public void Numeric_predicate_on_untyped_attribute() => Check("//i[@n > 8]", NumericPredicate);
    [Fact] public void Sum_atomizes_untyped_elements() => Check("sum(//i)", Sum);
    [Fact] public void Data_of_untyped_elements() => Check("data(//i)", Data);
    [Fact] public void String_join_of_attributes() => Check("string-join(//i/@id, ',')", StringJoin);
    [Fact] public void Instance_of_element_sequence() => Check("//i instance of element(i)+", InstanceOf);
    [Fact] public void Instance_of_untyped_element_type() => Check("//i instance of element(i, xs:untyped)+", InstanceOfTyped);
    [Fact] public void Cast_and_constructor() => Check("(//i/@n/xs:integer(.), (//i)[1] cast as xs:integer, xs:string((//i)[2]))", CastAndConstructor);
    [Fact] public void Value_comparison_of_atomized_nodes() => Check("(//i)[1] eq '10'", ValueComparison);
    [Fact] public void Nilled_of_untyped_element() => Check("(nilled(//i[1]), data(//i[1]/@id))", Nilled);
    [Fact] public void Min_and_deep_equal_over_untyped_values() => Check("(min(//i/@n), deep-equal(//i[1], //i[1]), distinct-values(//i/@n)[2])", MinDeepEqual);

    [Fact]
    public void Atomize_item_of_an_untyped_node_allocates_only_the_value()
    {
        var node = (XdmNode)XdmTreeBuilder.Parse(Xml).Root.Children.First();
        // The reference: what the untyped path always did (string of the value, one untypedAtomic).
        long reference = Measure(() => { _ = new XsUntypedAtomic(node.StringValue); });
        long actual = Measure(() => { _ = Atomics.AtomizeItem(node); });
        output.WriteLine($"reference {reference}, AtomizeItem {actual}");
        Assert.Equal(reference, actual);
    }

    [Fact]
    public void Atomize_sequence_of_untyped_nodes_allocates_array_plus_values()
    {
        var elements = new IItem[10];
        int k = 0;
        foreach (var c in XdmTreeBuilder.Parse(Xml).Root.Children.First().Children) elements[k++] = c;
        var seq = Seq.Of(elements);
        long reference = Measure(() =>
        {
            var r = new IAtomicValue[10];
            for (int i = 0; i < 10; i++) r[i] = new XsUntypedAtomic(((INode)elements[i]).StringValue);
        });
        long actual = Measure(() => { _ = Atomics.Atomize(seq); });
        output.WriteLine($"reference {reference}, Atomize {actual}");
        Assert.Equal(reference, actual);
    }

    // Measured on the tree before SC6 (see the class remarks).
    private const long GeneralComparison = 4240;   // PERF2: //i[@id = ..] is evaluated as descendant::i[..] (was 7760)
    private const long NumericPredicate = 4120;   // PERF2: as above (was 7640)
    private const long Sum = 2528;
    private const long Data = 2096;
    private const long StringJoin = 3952;
    private const long InstanceOf = 1376;
    private const long InstanceOfTyped = 1376;
    private const long CastAndConstructor = 6384;   // perf item 3: (//i)[1] stops at the first node (was 7680)
    private const long ValueComparison = 368;   // perf item 3: (//i)[1] stops at the first node (was 1664)
    private const long Nilled = 9688;
    private const long MinDeepEqual = 18840;
}
