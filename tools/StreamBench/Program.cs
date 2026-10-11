using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Xslt.Transform;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath.Security;

namespace StreamBench;

public sealed class Measurement
{
    public string Shape { get; set; } = "";
    public int Mb { get; set; }
    public string Mode { get; set; } = "";
    public bool Ok { get; set; } = true;
    public string? Error { get; set; }
    public double PeakWsMb { get; set; }
    public double MaxHeapMb { get; set; }
    public double AllocMb { get; set; }
    public int Gen0 { get; set; }
    public int Gen1 { get; set; }
    public int Gen2 { get; set; }
    public double Ms { get; set; }
    public string ResultSha { get; set; } = "";
    /// <summary>Streamed mode only: the streaming executor ran at least one construct (false: the run fell back to memory, see <see cref="Refused"/>).</summary>
    public bool Streamed { get; set; }
    public string? Refused { get; set; }
    /// <summary>Streamed mode: the principal result was serialized while the transformation ran (T11), not built as a tree first.</summary>
    public bool OutputStreamed { get; set; }
    public long ResultBytes { get; set; }
}

public sealed class ResultFile
{
    public int Format { get; set; } = 1;
    public string Created { get; set; } = "";
    public string Machine { get; set; } = "";
    public List<Measurement> Results { get; set; } = [];
}

public static class Program
{
    private const string Usage = """
        StreamBench: memory measurement of streaming execution at stylesheet level (docs/streaming-execution.md section 4, docs/benchmarking.md)

        dotnet run -c Release --project tools/StreamBench -- <command> [options]

          run    [--sizes 4,16,64] [--shapes sum,count,...] [--modes memory,streamed] [--runs 1] [--out results.json] [--csv results.csv] [--dir <temp>]
                 one child process per measurement; generates the inputs in a temp dir and deletes them afterwards
          check  <results.json> [--max-growth 1.25]      acceptance: streamed peak working set grows at most 1.25x between smallest and largest size; exit 1 on failure
          list                                           the shapes
          measure --shape s --file f.xml --mode memory|streamed      (child: prints one RESULT line; used by run)
        """;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public static int Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help") { Console.WriteLine(Usage); return 0; }
        var o = new Dictionary<string, string>(); var pos = new List<string>();
        for (int i = 1; i < args.Length; i++)
            if (args[i].StartsWith("--")) o[args[i][2..]] = i + 1 < args.Length ? args[++i] : "true"; else pos.Add(args[i]);
        switch (args[0])
        {
            case "list": foreach (var s in Shapes.All) Console.WriteLine($"{s.Id,-16} {s.Description}"); return 0;
            case "measure": return MeasureChild(o);
            case "run": return Run(o);
            case "check":
                if (pos.Count != 1) { Console.Error.WriteLine("check needs <results.json>"); return 2; }
                return Check(pos[0], double.Parse(o.GetValueOrDefault("max-growth", "1.25"), CultureInfo.InvariantCulture));
            default: Console.Error.WriteLine(Usage); return 2;
        }
    }

    // ---------------- child: one measurement in a clean process ----------------

    private static int MeasureChild(Dictionary<string, string> o)
    {
        var m = new Measurement { Shape = o["shape"], Mode = o["mode"], Mb = int.Parse(o.GetValueOrDefault("mb", "0")) };
        long maxHeap = 0; bool stop = false;
        var sampler = new Thread(() => { while (!stop) { maxHeap = Math.Max(maxHeap, GC.GetTotalMemory(false)); Thread.Sleep(10); } }) { IsBackground = true };
        try
        {
            var shape = Shapes.All.First(s => s.Id == m.Shape);
            var opts = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Permissive, ProcessorVersion = XsltProcessorVersion.Xslt30, StreamingExecution = m.Mode is "streamed" or "exec" };
            var exe = new XsltCompiler(opts).Compile(new Uri("file:///streambench/main.xsl"), new MemoryStream(Encoding.UTF8.GetBytes(Shapes.Stylesheet(shape))));
            GC.Collect();
            long a0 = GC.GetTotalAllocatedBytes(true);
            sampler.Start();
            var sw = Stopwatch.StartNew();
            // Both modes hand the file to the stylesheet as the URI parameter $src, which every shape reads with xsl:source-document: in memory the
            // document is loaded as a tree, streamed (StreamingExecution) the executor reads the file through the cursor and builds no tree.
            var t = exe.CreateTransformation();
            t.Security = SecurityPolicyBuilder.Permissive;
            t.Parameters[new Xslt.XPath.Xdm.QName("", "src")] = Xslt.XPath.Xdm.XsString.Of(new Uri(Path.GetFullPath(o["file"])).AbsoluteUri);
            // memory: Transform() builds the result tree, then it is serialized; exec: streamed input, the result tree is still built (T3 alone);
            // streamed: streamed input and the result serialized while it is produced (T11, TransformTo), no result tree.
            using var hash = new HashStream();
            using (var tw = new StreamWriter(hash, new UTF8Encoding(false), 1 << 16, leaveOpen: true))
            {
                if (m.Mode == "streamed") m.OutputStreamed = t.TransformTo(tw).Streamed;
                else t.Transform().Serialize(tw);
            }
            m.Streamed = t.StreamingStats.Streamed;
            m.Refused = t.StreamingStats.RefusedReasons.Count == 0 ? null : string.Join(",", t.StreamingStats.RefusedReasons.Keys);
            sw.Stop();
            m.Ms = Math.Round(sw.Elapsed.TotalMilliseconds, 1);
            m.ResultSha = hash.Final(); m.ResultBytes = hash.Length;
            stop = true;
            m.AllocMb = Math.Round((GC.GetTotalAllocatedBytes(true) - a0) / 1048576.0, 1);
        }
        catch (Exception e) { m.Ok = false; m.Error = (e.GetType().Name + ": " + e.Message.Split('\n')[0]); if (m.Error.Length > 200) m.Error = m.Error[..200]; }
        stop = true;
        m.MaxHeapMb = Math.Round(maxHeap / 1048576.0, 1);
        m.Gen0 = GC.CollectionCount(0); m.Gen1 = GC.CollectionCount(1); m.Gen2 = GC.CollectionCount(2);
        using (var p = Process.GetCurrentProcess()) m.PeakWsMb = Math.Round(p.PeakWorkingSet64 / 1048576.0, 1);
        Console.Out.WriteLine("RESULT " + JsonSerializer.Serialize(m));
        return 0;
    }

    private sealed class HashStream : Stream
    {
        private readonly IncrementalHash _h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        private long _len;
        public string Final() => Convert.ToHexString(_h.GetHashAndReset())[..16];
        public override void Write(byte[] b, int o, int c) { _h.AppendData(b, o, c); _len += c; }
        public override void Write(ReadOnlySpan<byte> b) { _h.AppendData(b); _len += b.Length; }
        public override bool CanRead => false; public override bool CanSeek => false; public override bool CanWrite => true;
        public override long Length => _len; public override long Position { get => _len; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] b, int o, int c) => throw new NotSupportedException();
        public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
        protected override void Dispose(bool d) { if (d) _h.Dispose(); base.Dispose(d); }
    }

    // ---------------- driver ----------------

    private static int Run(Dictionary<string, string> o)
    {
        var sizes = o.GetValueOrDefault("sizes", "4,16,64").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
        var shapes = o.TryGetValue("shapes", out var sh) ? sh.Split(',') : Shapes.All.Select(s => s.Id).ToArray();
        var modes = o.GetValueOrDefault("modes", "memory,streamed").Split(',');
        int runs = int.Parse(o.GetValueOrDefault("runs", "1"));
        var dir = Path.Combine(o.GetValueOrDefault("dir", Path.GetTempPath()), "streambench-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        var file = new ResultFile { Created = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"), Machine = $"{Environment.ProcessorCount} cores, {System.Runtime.InteropServices.RuntimeInformation.OSDescription.Trim()}, {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}" };
        var dll = Assembly.GetExecutingAssembly().Location;
        try
        {
            Console.WriteLine($"{"shape",-16} {"MB",4} {"mode",-8} {"peakWS MB",10} {"maxHeap MB",11} {"alloc MB",9} {"gc0/1/2",9} {"ms",9}  sha");
            foreach (var mb in sizes)
            {
                var path = Path.Combine(dir, $"rec-{mb}mb.xml");
                Data.Write(path, mb * 1_000_000L);
                foreach (var shape in shapes) foreach (var mode in modes)
                {
                    var runList = new List<Measurement>();
                    for (int r = 0; r < runs; r++) runList.Add(Spawn(dll, shape, path, mode, mb));
                    var ok = runList.Where(x => x.Ok).OrderBy(x => x.PeakWsMb).ToList();
                    var m = ok.Count > 0 ? ok[ok.Count / 2] : runList[0];
                    file.Results.Add(m);
                    Console.WriteLine(m.Ok
                        ? $"{m.Shape,-16} {m.Mb,4} {m.Mode,-8} {m.PeakWsMb,10:F0} {m.MaxHeapMb,11:F0} {m.AllocMb,9:F0} {m.Gen0 + "/" + m.Gen1 + "/" + m.Gen2,9} {m.Ms,9:F0}  {m.ResultSha}"
                        : $"{m.Shape,-16} {m.Mb,4} {m.Mode,-8} FAILED {m.Error}");
                }
                File.Delete(path);
            }
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
        if (o.TryGetValue("out", out var outPath)) { File.WriteAllText(outPath, JsonSerializer.Serialize(file, Json)); Console.WriteLine($"Saved {outPath}"); }
        if (o.TryGetValue("csv", out var csv))
        {
            var sb = new StringBuilder("shape,mb,mode,peak_ws_mb,max_heap_mb,alloc_mb,gc0,gc1,gc2,ms,result_sha\n");
            foreach (var m in file.Results.Where(m => m.Ok))
                sb.AppendLine(string.Join(',', m.Shape, m.Mb, m.Mode, F(m.PeakWsMb), F(m.MaxHeapMb), F(m.AllocMb), m.Gen0, m.Gen1, m.Gen2, F(m.Ms), m.ResultSha));
            File.WriteAllText(csv, sb.ToString()); Console.WriteLine($"Saved {csv}");
        }
        return file.Results.Any(m => !m.Ok) ? 1 : 0;
    }

    private static string F(double d) => d.ToString("0.#", CultureInfo.InvariantCulture);

    private static Measurement Spawn(string dll, string shape, string file, string mode, int mb)
    {
        var psi = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in new[] { dll, "measure", "--shape", shape, "--file", file, "--mode", mode, "--mb", mb.ToString() }) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var err = p.StandardError.ReadToEndAsync();
        var outp = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        var line = outp.Split('\n').FirstOrDefault(l => l.StartsWith("RESULT "));
        if (line == null) return new Measurement { Shape = shape, Mb = mb, Mode = mode, Ok = false, Error = $"child exit {p.ExitCode}: {err.Result.Trim().Split('\n').FirstOrDefault()}" };
        return JsonSerializer.Deserialize<Measurement>(line[7..])!;
    }

    // ---------------- check ----------------

    private static int Check(string path, double maxGrowth)
    {
        var f = JsonSerializer.Deserialize<ResultFile>(File.ReadAllText(path), Json)!;
        int failures = 0;
        Console.WriteLine($"{"shape",-16} {"small MB",8} {"large MB",8} {"mem growth",11} {"streamed growth",16} {"hash",6}  verdict (streamed growth <= {maxGrowth:0.##}x)");
        foreach (var g in f.Results.GroupBy(r => r.Shape))
        {
            var mem = g.Where(r => r.Mode == "memory").OrderBy(r => r.Mb).ToList();
            var str = g.Where(r => r.Mode == "streamed").OrderBy(r => r.Mb).ToList();
            if (str.Count < 2) { Console.WriteLine($"{g.Key,-16} needs streamed results at two or more sizes"); failures++; continue; }
            var s0 = str[0]; var s1 = str[^1];
            if (!s0.Ok || !s1.Ok) { Console.WriteLine($"{g.Key,-16} FAIL: streamed run failed ({(s0.Ok ? s1.Error : s0.Error)})"); failures++; continue; }
            double sg = s1.PeakWsMb / s0.PeakWsMb;
            if (!s1.Streamed) { Console.WriteLine($"{g.Key,-16} {s0.Mb,8} {s1.Mb,8} {"",11} {"",16}x {"",6}  fallback (ran in memory: {s1.Refused ?? "executor not used"}; not counted as a failure)"); continue; }
            string memG = mem.Count >= 2 && mem[0].Ok && mem[^1].Ok ? $"{mem[^1].PeakWsMb / mem[0].PeakWsMb:F2}x" : "n/a";
            var m1 = mem.LastOrDefault(r => r.Ok && r.Mb == s1.Mb);
            bool hashOk = m1 == null || (m1.ResultSha == s1.ResultSha && m1.ResultBytes == s1.ResultBytes);
            bool pass = sg <= maxGrowth && hashOk;
            if (!pass) failures++;
            Console.WriteLine($"{g.Key,-16} {s0.Mb,8} {s1.Mb,8} {memG,11} {sg,15:F2}x {(hashOk ? "same" : "DIFF"),6}  {(pass ? "PASS" : "FAIL")}");
        }
        Console.WriteLine($"{failures} failing shape(s).");
        return failures > 0 ? 1 : 0;
    }
}
