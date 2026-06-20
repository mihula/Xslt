using System.Text;

namespace StreamBench;

public static class Data
{
    /// <summary>Writes a deterministic document of at least <paramref name="targetBytes"/> bytes: records of about 200 bytes (design section 4).</summary>
    public static long Write(string path, long targetBytes, int seed = 42)
    {
        var rnd = new Random(seed);
        long count = 0;
        using var w = new StreamWriter(path, false, new UTF8Encoding(false), 1 << 16);
        w.Write("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<root>\n"); count += 45;
        for (int i = 1; count < targetBytes; i++)
        {
            var s = $"<rec id=\"{i}\" k=\"k{rnd.Next(0, 5000)}\"><a>alpha {rnd.Next(0, 1000000):000000} beta gamma delta</a><b>{rnd.Next(0, 1000000):000000} epsilon zeta eta theta iota</b><note>record number {i} with some filler text to reach roughly two hundred bytes</note></rec>\n";
            w.Write(s); count += s.Length;
        }
        w.Write("</root>\n");
        return count + 8;
    }
}
