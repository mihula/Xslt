# Performance optimization notes (Phase 7)

These are the owner's original requirements for Phase 7 (performance and benchmarking), translated from Czech. The current plan is [roadmap.md](roadmap.md) (Performance section) and measurement is described in [benchmarking.md](benchmarking.md).

## Status against the current plan

| Requirement in these notes | State | Where |
| --- | --- | --- |
| Stress test: deep tree recursion (depth over 1,000) | done: scenarios with 1,000 and 3,000 levels, recursion 5,000 and 100,000 deep; text archived below | [benchmarking.md](benchmarking.md#scenarios-70) |
| Stress test: massive grouping (500,000+ items) | partial: 500,000-item grouping, keys and sort scenarios exist; allocation was reduced, time gain is limited by per-item node access | [roadmap.md](roadmap.md#performance-phase-7) |
| Stress test: allocation and GC pressure (batch of small documents) | partial: a batch of 2,000 small documents is measured with GC counts (not 10,000); zero-allocation parsing is still open (see technique 1) | [benchmarking.md](benchmarking.md#first-measurement-this-machine-scale-1-24-cores-net-10013) |
| Stress tests overall: leak check, statement of enforced limits, edge-case catalogue | open | [roadmap.md](roadmap.md#performance-phase-7) |
| Benchmark project with `[MemoryDiagnoser]`-style output (section 2) | done, superseded: an own harness `tools/Benchmarks` is used instead of BenchmarkDotNet, because that package is not in the offline NuGet cache; it reports allocated bytes, GC counts and peak working set, with a JSON baseline and a compare command. Also `tools/StreamBench` for streaming memory. Text archived below | [benchmarking.md](benchmarking.md) |
| Technique 1: span-based tokenization and parsing | open: part of "Memory of large documents" (span-based tokenizing and parsing, UTF-8 token source of the cursor) | [roadmap.md](roadmap.md#performance-phase-7) |
| Technique 2: object pooling (`ArrayPool<T>` / `ObjectPool`) | partial (PERF2, 2026-11-18): the per-template-application copy of the global `DynamicContext` is recycled through a small per-run free list (measured: quick total -8.4 percent allocation, identity templates -25 percent); no `ArrayPool` use yet | [benchmarking.md](benchmarking.md#perf2-measurements-2026-11-18) |
| Technique 3: name interning (QName table, integer comparison) | open: "name interning and template-rule indexing" | [roadmap.md](roadmap.md#performance-phase-7) |
| Technique 4: lazy evaluation and struct enumerators | partial (PERF2): `some`/`every` over a descendant path and the effective boolean value of a path run on a lazy node search instead of a materialized sequence; general sequences are still materialized (1,000,000 integers about 140 bytes per item, observation 9); the input side already has the streaming cursor | [benchmarking.md](benchmarking.md#first-measurement-this-machine-scale-1-24-cores-net-10013) |

Also done since these notes were written, and not mentioned in them: a deterministic large-document generator, the `xsl:number level="any"` fix (it was super-linear, now near-linear) and the allocation reduction in sorting, key index and grouping.

---

The goal is to build a full-featured, native and reliable XSLT 2.0 / XPath 2.0 (3.x) library in C# (based on modern .NET 10) that would offer what the ecosystem so desperately lacks (an alternative to the heavy Saxon and to the abandoned XSLT 1.0 stack).

I will want to move to the phase of **stress testing, measuring and hard optimizations**. I will need a specific arsenal that tests the limits of the AST, the parser and the memory model.

Here is the strategic plan and the set of tools for building robust stress tests and benchmarks specifically for an XSLT/XPath engine in C# .NET 10:

---

### 1. Design of specialized stress tests (what to test before publishing)

Ordinary unit tests reveal logic errors, but stress tests must examine the behaviour of the engine under extreme conditions, where the difference between a slow and a lightning-fast engine is decided:

* **Deep tree recursion test:** archived below (done).

* **Massive grouping stress test (`xsl:for-each-group`):**
  * *Input:* A huge flat XML file containing 500,000+ items, where you require grouping by a dynamic key.
  * *Goal:* Test whether the engine indexes keys in memory efficiently (for example with fast hashing structures using `ReadOnlySpan` or `Memory<T>`) or whether it falls into $O(N^2)$ complexity.

* **Memory allocation stress test (GC pressure / allocation stress):**
  * *Input:* Batch processing of 10,000 medium-sized XML files in quick succession.
  * *Goal:* Observe the behaviour of the Garbage Collector (Gen 0/1/2 collections). The aim is to achieve **zero or minimal heap allocations** (zero-allocation parsing) when parsing attributes and node names.

---

### 2. Design of benchmarks in .NET 10 (BenchmarkDotNet)

Archived below (done, superseded by `tools/Benchmarks`).

---

### 3. Modern optimization techniques for .NET 10 that you can deploy

When you tune performance, .NET 10 gives you tools with which you can beat even traditional C++ libraries:

1. **Span-based tokenization and parsing:**
   * When parsing XPath expressions or reading element names from `XmlReader`, avoid creating substrings (`string.Substring`). Work with `ReadOnlySpan<char>` and `ReadOnlyMemory<char>` instead, which keeps allocations at zero.

2. **Object pooling (`ArrayPool<T>` / `ObjectPool`):**
   * While evaluating sequences (`XdmSequence`) and intermediate AST results, a huge number of temporary arrays for item lists is created. Using `ArrayPool<T>.Shared` for internal buffers radically reduces the pressure on the Garbage Collector.

3. **Name interning (name pooling / QName table):**
   * XSLT and XPath constantly compare names of elements, attributes and namespace URIs. If you convert the names to internal integer IDs (indexes in a global string table), all comparisons in the AST shrink to fast integer (`int`) comparisons, which dramatically speeds up evaluation of conditions and axes.

4. **Lazy evaluation and struct enumerators:**
   * Never fill sequences into full `List<T>` collections unless necessary. Define sequences as custom `struct` enumerators implementing the `IEnumerator` pattern, or using modern `IAsyncEnumerable` / low-level iterators, so that they are evaluated lazily, only when the calling element asks for it.

Once the complete scope is finished and it is possible to start profiling memory and speed, we can move on to the detailed design of these optimization structures and write the exact code for the benchmarks!

## Archived (done or superseded)

<details>
<summary>Deep tree recursion stress test (done)</summary>

* **Deep tree recursion test:**
  * *Input:* An XML document with element depth $N > 1000$ (for example a tree structure with recursive `xsl:apply-templates`).
  * *Goal:* Verify that your parser and evaluator do not cause a `StackOverflowException` on the managed stack (call stack), and that evaluation of the axes (`descendant`, `ancestor`) handles an iterative or efficiently optimized traversal without needlessly allocating contexts.

</details>

<details>
<summary>Section 2: design of benchmarks in .NET 10 with BenchmarkDotNet (superseded by tools/Benchmarks)</summary>

For measuring and comparing optimizations, build a dedicated benchmark project using the **BenchmarkDotNet** library. It should measure the following scenarios:

```csharp
[MemoryDiagnoser] // Key: shows you the exact number of allocated bytes and GC collections
public class XsltEngineBenchmarks
{
    private string _xmlInput;
    private string _stylesheet;
    private Xsl2Engine _engine;

    [GlobalSetup]
    public void Setup()
    {
        _xmlInput = File.ReadAllText("data/large-invoice.xml");
        _stylesheet = File.ReadAllText("transforms/transform.xslt");
        _engine = new Xsl2Engine();
    }

    [Benchmark(Baseline = true)]
    public void RunBaselineTransform()
    {
        // Your current implementation of the transformation
        _engine.Transform(_xmlInput, _stylesheet);
    }

    [Benchmark]
    public void RunOptimizedTransform()
    {
        // Your new optimized version (for example with streaming or span-based parsing)
        _engine.TransformOptimized(_xmlInput, _stylesheet);
    }
}

```

</details>
