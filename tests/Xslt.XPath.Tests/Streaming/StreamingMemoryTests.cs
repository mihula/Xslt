using System.Xml;
using Xslt.XPath.Ast;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath.Xdm.Streaming;
using Xunit.Abstractions;
using Path = Xslt.XPath.Ast.Path;

namespace Xslt.XPath.Tests.Streaming;

/// <summary>
/// The live-heap test reads <c>GC.GetTotalMemory</c>, which counts every thread of the process, so another test class running at the same time inflates the "streaming" figure.
/// A collection without parallelization runs on its own, after the parallel ones (process.md, flake list).
/// </summary>
[CollectionDefinition("Timing", DisableParallelization = true)]
public sealed class TimingCollection { }

[Collection("Timing")]
public class StreamingMemoryTests(ITestOutputHelper output, StreamingMemoryTests.BigFile file) : IClassFixture<StreamingMemoryTests.BigFile>
{
    public const int Items = 200_000;

    /// <summary>200k+ elements (items with nested name element + attributes) written through an XmlWriter to a temp file.</summary>
    public sealed class BigFile : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "xslt-stream-" + Guid.NewGuid().ToString("N") + ".xml");

        public BigFile()
        {
            using var w = XmlWriter.Create(Path, new XmlWriterSettings { Indent = false });
            w.WriteStartElement("catalog");
            for (int g = 0; g < Items / 1000; g++)
            {
                w.WriteStartElement("group");
                w.WriteAttributeString("n", g.ToString());
                for (int i = 0; i < 1000; i++)
                {
                    int id = g * 1000 + i;
                    w.WriteStartElement("item");
                    w.WriteAttributeString("id", "i" + id);
                    w.WriteAttributeString("price", (id % 97).ToString());
                    w.WriteElementString("name", "Item number " + id);
                    w.WriteEndElement();
                }
                w.WriteEndElement();
            }
            w.WriteEndElement();
        }

        public void Dispose() { try { File.Delete(Path); } catch { } }
    }

    private static StreamSelect Select(StreamingCursor c, string xpath) => StreamSelect.FromPath(c, (Path)XPathParser.Parse(xpath));

    [Fact]
    public void Generated_document_has_expected_size()
    {
        using var c = StreamingCursor.Create(File.OpenRead(file.Path));
        int el = 0;
        while (c.MoveNext()) if (c.CurrentKind == NodeKind.Element) el++;
        Assert.Equal(1 + Items / 1000 + 2 * Items, el);
    }

    [Fact]
    public void Select_by_attribute_over_200k_elements_finds_the_one_item()
    {
        using var c = StreamingCursor.Create(File.OpenRead(file.Path));
        var sel = Select(c, "//item[@id='i123456']");
        Assert.True(sel.MoveNext());
        Assert.Equal("i123456", c.GetAttribute("id"));
        Assert.False(sel.MoveNext());
    }

    [Fact]
    public void Streaming_allocates_a_small_fraction_of_tree_building()
    {
        // warm up both paths (JIT, static caches)
        RunStream("//item[@id='i1']");
        BuildTree();
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();

        long a0 = GC.GetAllocatedBytesForCurrentThread();
        int hits = RunStream("//item[@id='i199999']");
        long streamAlloc = GC.GetAllocatedBytesForCurrentThread() - a0;
        Assert.Equal(1, hits);

        a0 = GC.GetAllocatedBytesForCurrentThread();
        var tree = BuildTree();
        long treeAlloc = GC.GetAllocatedBytesForCurrentThread() - a0;
        GC.KeepAlive(tree);

        double ratio = (double)treeAlloc / streamAlloc;
        output.WriteLine($"allocated: stream={streamAlloc:N0} B, tree build={treeAlloc:N0} B, ratio={ratio:F1}x");
        Assert.True(ratio > 20, $"expected a big allocation ratio, got {ratio:F1}x (stream {streamAlloc:N0}, tree {treeAlloc:N0})");
    }

    [Fact]
    public void Streaming_retains_no_document_memory_while_tree_retains_a_lot()
    {
        long baseline = Settled();
        // streaming: sample live heap during the pull loop
        long maxLive = 0;
        using (var c = StreamingCursor.Create(File.OpenRead(file.Path)))
        {
            var sel = Select(c, "//item[@id='i100000']");
            while (sel.MoveNext()) { }
            // sample after run too
            maxLive = Math.Max(maxLive, GC.GetTotalMemory(true) - baseline);
        }
        // sample mid-stream as well
        using (var c = StreamingCursor.Create(File.OpenRead(file.Path)))
        {
            int k = 0;
            while (c.MoveNext())
                if (++k == 300_000) { maxLive = Math.Max(maxLive, GC.GetTotalMemory(true) - baseline); break; }
        }

        var tree = BuildTree();
        long treeLive = GC.GetTotalMemory(true) - baseline;
        GC.KeepAlive(tree);
        output.WriteLine($"live heap: streaming max={maxLive:N0} B, tree={treeLive:N0} B ({tree.NodeCount:N0} nodes), ratio={(double)treeLive / Math.Max(1, maxLive):F0}x");
        Assert.True(treeLive > 20 * Math.Max(maxLive, 1), $"tree {treeLive:N0} vs streaming {maxLive:N0}");
        Assert.True(maxLive < 2_000_000, $"streaming live heap too large: {maxLive:N0}");
    }

    [Fact]
    public void Descendant_attribute_select_counts_all_attributes_lazily()
    {
        using var c = StreamingCursor.Create(File.OpenRead(file.Path));
        var sel = Select(c, "//item/@price");
        int n = 0;
        while (sel.MoveNext()) n++;
        Assert.Equal(Items, n);
    }

    [Fact]
    public void Allocation_does_not_scale_with_document_size_for_skip_and_full_scan()
    {
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        using (var c = StreamingCursor.Create(File.OpenRead(file.Path)))
        {
            var sel = Select(c, "/catalog/nothing");   // every group is skipped
            while (sel.MoveNext()) { }
        }
        long skipAlloc = GC.GetAllocatedBytesForCurrentThread() - a0;

        a0 = GC.GetAllocatedBytesForCurrentThread();
        using (var c = StreamingCursor.Create(File.OpenRead(file.Path)))
            while (c.MoveNext()) { }
        long fullAlloc = GC.GetAllocatedBytesForCurrentThread() - a0;
        output.WriteLine($"skip-all alloc={skipAlloc:N0}, full scan alloc={fullAlloc:N0}");
        // both are dominated by one-off XmlReader buffers: neither scales with the 600k nodes
        Assert.True(skipAlloc < 400_000 && fullAlloc < 400_000, $"skip {skipAlloc:N0}, full {fullAlloc:N0}");
    }

    [Fact]
    public void Name_matching_path_does_not_allocate_per_node()
    {
        // elements, text and attribute-free structure only: names are atomized by the reader's NameTable
        var sb = new System.Text.StringBuilder("<root>");
        for (int i = 0; i < 20_000; i++) sb.Append("<item><name>n</name><other/></item>");
        sb.Append("</root>");
        var bytes = System.Text.Encoding.UTF8.GetBytes(sb.ToString());

        using var ms = new MemoryStream(bytes);
        using var c = StreamingCursor.Create(ms);
        var m = NameMatcher.Create(new NodeTest(NodeTestKind.Name, new QName("", "name")), c.NameTable);
        // warm-up: JIT + buffer growth + name atomization
        for (int i = 0; i < 2000; i++) { c.MoveNext(); c.Matches(m); c.MatchesName("", "name"); }

        long before = GC.GetAllocatedBytesForCurrentThread();
        int nodes = 0, hits = 0, spanHits = 0;
        while (c.MoveNext())
        {
            nodes++;
            if (c.Matches(m)) hits++;
            if (c.MatchesName("", "name")) spanHits++;
        }
        long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
        output.WriteLine($"{nodes:N0} nodes, {hits:N0} hits, allocated {alloc:N0} B ({(double)alloc / nodes:F3} B/node)");
        Assert.True(hits > 15_000 && hits == spanHits);
        Assert.True(alloc < 4096, $"expected ~zero allocation, got {alloc:N0} bytes for {nodes:N0} nodes");
    }

    [Fact]
    public void Skip_loop_does_not_allocate_per_node()
    {
        var sb = new System.Text.StringBuilder("<root>");
        for (int i = 0; i < 20_000; i++) sb.Append("<skipme><a><b/></a>text</skipme><keep/>");
        sb.Append("</root>");
        using var ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(sb.ToString()));
        using var c = StreamingCursor.Create(ms);
        for (int i = 0; i < 1000; i++) { if (c.MoveNext() && c.CurrentKind == NodeKind.Element && c.CurrentLocalName == "skipme") c.Skip(); }
        long before = GC.GetAllocatedBytesForCurrentThread();
        int keep = 0;
        while (c.MoveNext())
        {
            if (c.CurrentKind != NodeKind.Element) continue;
            if (c.MatchesName("", "skipme")) c.Skip(); else if (c.MatchesName("", "keep")) keep++;
        }
        long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
        output.WriteLine($"skip loop allocated {alloc:N0} B");
        Assert.True(keep > 15_000);
        Assert.True(alloc < 8192, $"allocated {alloc:N0}");
    }

    private int RunStream(string xpath)
    {
        using var c = StreamingCursor.Create(File.OpenRead(file.Path));
        var sel = Select(c, xpath);
        int n = 0;
        while (sel.MoveNext()) n++;
        return n;
    }

    private XdmDocument BuildTree()
    {
        using var s = File.OpenRead(file.Path);
        return XdmTreeBuilder.Load(s);
    }

    private static long Settled()
    {
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        return GC.GetTotalMemory(true);
    }
}
