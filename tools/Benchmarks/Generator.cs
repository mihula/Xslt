using System.Globalization;
using System.Text;

namespace Benchmarks;

/// <summary>
/// Deterministic generator of large input documents. The same (kind, target size, seed) always yields the same bytes.
/// Kinds: invoice (orders with line items), flat (one wide list of items), deep (long nested chains), wide (one parent, many tiny children).
/// </summary>
public static class Generator
{
    public static readonly string[] Kinds = ["invoice", "flat", "deep", "wide"];

    /// <summary>Writes a document of at least <paramref name="targetBytes"/> characters (the content is ASCII, so characters equal bytes).</summary>
    public static void Write(string kind, long targetBytes, TextWriter output, int seed = 42, int depth = 1000)
    {
        var w = new CountingWriter(output);
        var rnd = new Random(seed);
        w.Write("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
        switch (kind)
        {
            case "invoice": Invoice(w, rnd, targetBytes); break;
            case "flat": Flat(w, rnd, targetBytes); break;
            case "deep": Deep(w, rnd, targetBytes, depth); break;
            case "wide": Wide(w, targetBytes); break;
            default: throw new ArgumentException($"unknown kind '{kind}' (use {string.Join(", ", Kinds)})");
        }
    }

    public static string ToText(string kind, long targetBytes, int seed = 42, int depth = 1000)
    {
        var sw = new StringWriter(CultureInfo.InvariantCulture);
        Write(kind, targetBytes, sw, seed, depth);
        return sw.ToString();
    }

    /// <summary>Writes the document to a file (UTF-8, no BOM) and returns its size in bytes.</summary>
    public static long WriteFile(string kind, long targetBytes, string path, int seed = 42, int depth = 1000)
    {
        using (var sw = new StreamWriter(path, false, new UTF8Encoding(false), 1 << 16)) Write(kind, targetBytes, sw, seed, depth);
        return new FileInfo(path).Length;
    }

    private static void Invoice(CountingWriter w, Random r, long target)
    {
        w.Write("<invoices>\n");
        for (int i = 1; w.Count < target; i++)
        {
            w.Write($"<invoice id=\"{i}\" date=\"2025-{1 + i % 12:00}-{1 + i % 28:00}\" customer=\"cust{r.Next(1, 2000)}\" currency=\"{(i % 3 == 0 ? "EUR" : "CZK")}\">\n");
            w.Write($"  <header><number>INV-{i:000000}</number><note>Order {i} processed by clerk {r.Next(1, 50)}</note></header>\n");
            int lines = r.Next(2, 9);
            for (int l = 1; l <= lines; l++)
                w.Write($"  <line no=\"{l}\" sku=\"S{r.Next(1, 500):0000}\" qty=\"{r.Next(1, 20)}\" price=\"{(r.Next(100, 99999) / 100.0m).ToString(CultureInfo.InvariantCulture)}\">Item description {r.Next(0, 100000)} alpha beta</line>\n");
            w.Write("</invoice>\n");
        }
        w.Write("</invoices>\n");
    }

    private static void Flat(CountingWriter w, Random r, long target)
    {
        w.Write("<root>\n");
        for (int i = 1; w.Count < target; i++)
            w.Write($"<item id=\"{i}\" cat=\"c{r.Next(0, 50)}\" value=\"{r.Next(0, 1000)}\" key=\"k{r.Next(0, 5000)}\" name=\"n{r.Next(0, 100000)}\">text {i}</item>\n");
        w.Write("</root>\n");
    }

    private static void Deep(CountingWriter w, Random r, long target, int depth)
    {
        w.Write("<root>\n");
        while (w.Count < target)
        {
            for (int d = 0; d < depth; d++) w.Write($"<n{d % 7} lvl=\"{d}\">");
            w.Write($"<leaf v=\"{r.Next(0, 1000)}\"/>");
            for (int d = depth - 1; d >= 0; d--) w.Write($"</n{d % 7}>");
            w.Write("\n");
        }
        w.Write("</root>\n");
    }

    private static void Wide(CountingWriter w, long target)
    {
        w.Write("<root>");
        for (int i = 1; w.Count < target; i++) w.Write($"<e i=\"{i}\"/>");
        w.Write("</root>\n");
    }

    private sealed class CountingWriter(TextWriter inner)
    {
        public long Count { get; private set; }
        public void Write(string s) { Count += s.Length; inner.Write(s); }
    }
}
