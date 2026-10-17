using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>
/// A fact that is skipped unless the environment variable <c>XSLT_SLOW_TESTS=1</c> is set. The hostile-input suite keeps the default <c>dotnet test</c> run to a few seconds per test;
/// the long variants (full probe set, long fuzz run) are behind this switch. See docs/security.md, "Hostile-input tests and fuzzing".
/// </summary>
public sealed class SlowFactAttribute : FactAttribute
{
    public SlowFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("XSLT_SLOW_TESTS") != "1") Skip = "slow hostile-input test: set XSLT_SLOW_TESTS=1 to run it";
    }
}

/// <summary>Helpers shared by the hostile-input tests: stylesheets, policies, a run wrapper that returns text or the error code.</summary>
internal static class H
{
    public const string Xsl = T.XslNs;

    public static string Sheet(string body, string decls = "", string attrs = "") =>
        $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{Xsl}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:f=\"urn:f\" {attrs}>{decls}<xsl:template match=\"/\">{body}</xsl:template></xsl:stylesheet>";

    public static string AttrEscape(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace("\"", "&quot;");

    public static string Rep(string s, int n) => new StringBuilder(s.Length * n).Insert(0, s, n).ToString();

    /// <summary>The secure preset with some of its limits replaced (the preset itself sets no step, time, string or sequence limit).</summary>
    public static SecurityPolicy Limited(Func<SecurityLimits, SecurityLimits> limits, SecurityPolicy? basis = null)
    {
        basis ??= SecurityPolicy.Restricted;
        return basis with { Limits = limits(basis.Limits) };
    }

    /// <summary>Restricted, with the dynamic features on (to exercise nested runs under the other limits).</summary>
    public static SecurityPolicy RestrictedWithDynamic => SecurityPolicy.Restricted with { Features = SecurityFeatures.DynamicEvaluation | SecurityFeatures.FnTransform };

    public static string Serialize(XdmResult r) => r.Serialize(r.Serialization with { OmitXmlDeclaration = true });

    /// <summary>Compiles and runs <paramref name="xsl"/> under <paramref name="policy"/> (null: the library default, `Restricted` since SEC10a) and returns the serialized result.</summary>
    public static string Out(string xsl, SecurityPolicy? policy = null, string xml = "<doc/>", Action<XsltTransformation>? setup = null, string baseUri = "file:///test/main.xsl", CancellationToken token = default)
    {
        var options = new XsltCompilerOptions();
        if (policy != null) options.Security = SecurityPolicyBuilder.From(policy);
        var t = T.Compile(xsl, options, baseUri).CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse(xml).Root;
        if (policy != null) t.Security = SecurityPolicyBuilder.From(policy);
        setup?.Invoke(t);
        return Serialize(token == default ? t.Transform() : t.Transform(token));
    }

    /// <summary>The error code of the failure, <c>"ok"</c> when the run succeeded; any other exception propagates (a failing test).</summary>
    public static string Code(string xsl, SecurityPolicy? policy = null, string xml = "<doc/>", Action<XsltTransformation>? setup = null, string baseUri = "file:///test/main.xsl", CancellationToken token = default)
    {
        try { Out(xsl, policy, xml, setup, baseUri, token); return "ok"; }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    /// <summary>The same run wrapped in <c>xsl:try</c>/<c>xsl:catch</c> around <paramref name="body"/>: an XSEC error must pass through (the code comes out), a recoverable one is caught (<c>"caught"</c>).</summary>
    public static string TryCode(string body, SecurityPolicy? policy = null, string decls = "", Action<XsltTransformation>? setup = null, string baseUri = "file:///test/main.xsl")
    {
        string xsl = Sheet($"<xsl:try>{body}<xsl:catch>caught</xsl:catch></xsl:try>", decls);
        try { return Out(xsl, policy, "<doc/>", setup, baseUri); }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    public static T TimeBoxed<T>(TimeSpan limit, Func<T> f, string what)
    {
        var sw = Stopwatch.StartNew();
        var r = f();
        Assert.True(sw.Elapsed < limit, $"{what} took {sw.Elapsed.TotalSeconds:F1}s (limit {limit.TotalSeconds:F0}s)");
        return r;
    }

    /// <summary>A fresh temporary directory tree that is deleted on dispose.</summary>
    public sealed class TempTree : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "xslt-hostile-" + Guid.NewGuid().ToString("N"));
        public TempTree() => Directory.CreateDirectory(Root);
        public string Dir(string name) { var d = Path.Combine(Root, name); Directory.CreateDirectory(d); return d; }
        public string File(string rel, string content)
        {
            var p = Path.Combine(Root, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            System.IO.File.WriteAllText(p, content);
            return p;
        }
        public static string Uri(string path) => new System.Uri(path).AbsoluteUri;
        public void Dispose()
        {
            try { ForceDelete(Root); } catch (Exception) { }
        }

        private static void ForceDelete(string dir)
        {
            // Junctions and symbolic links are removed as links (never followed), then the rest.
            foreach (var d in Directory.EnumerateDirectories(dir))
            {
                var info = new DirectoryInfo(d);
                if (info.LinkTarget != null || info.Attributes.HasFlag(FileAttributes.ReparsePoint)) { try { info.Delete(); } catch (Exception) { } }
                else ForceDelete(d);
            }
            foreach (var f in Directory.EnumerateFiles(dir)) { try { System.IO.File.Delete(f); } catch (Exception) { } }
            try { Directory.Delete(dir); } catch (Exception) { }
        }
    }

    /// <summary>Creates a directory link (a junction on Windows, a symbolic link elsewhere). False when the platform or privileges do not allow it: the caller then has nothing to test.</summary>
    public static bool TryLinkDirectory(string link, string target)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true });
                p!.StandardOutput.ReadToEnd();
                p.WaitForExit(10_000);
                return Directory.Exists(link);
            }
            Directory.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception) { return false; }
    }

    public static bool TryLinkFile(string link, string target)
    {
        try { File.CreateSymbolicLink(link, target); return true; }
        catch (Exception) { return false; }   // Windows needs a privilege or developer mode
    }

    public static void RemoveLink(string link)
    {
        try { new DirectoryInfo(link).Delete(); } catch (Exception) { try { File.Delete(link); } catch (Exception) { } }
    }
}

/// <summary>A loopback HTTP server (HttpListener) for SSRF and download tests. Counts requests so that "never contacted" can be asserted.</summary>
internal sealed class HostileServer : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly Thread _thread;
    public int Port { get; }
    public int Hits;

    public HostileServer(Action<HttpListenerContext> handler)
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        Port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        _listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
        _listener.Start();
        _thread = new Thread(() =>
        {
            while (_listener.IsListening)
            {
                HttpListenerContext c;
                try { c = _listener.GetContext(); } catch (Exception) { return; }
                Interlocked.Increment(ref Hits);
                // Each request on its own thread: a slow response must not block the next one.
                ThreadPool.UnsafeQueueUserWorkItem(_ =>
                {
                    try { handler(c); } catch (Exception) { }
                    finally { try { c.Response.Close(); } catch (Exception) { try { c.Response.Abort(); } catch (Exception) { } } }
                }, null);
            }
        }) { IsBackground = true };
        _thread.Start();
    }

    public string Url(string path, string host = "127.0.0.1") => $"http://{host}:{Port}{path}";

    public static void Send(HttpListenerContext c, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        c.Response.ContentType = "application/xml";
        c.Response.OutputStream.Write(bytes, 0, bytes.Length);
    }

    public static void Redirect(HttpListenerContext c, string location)
    {
        c.Response.StatusCode = 302;
        c.Response.Headers["Location"] = location;
    }

    public void Dispose() { try { _listener.Close(); } catch (Exception) { } }
}

/// <summary>
/// Runs the hostile probes of tools/SecurityFuzz in a child process. A probe that overflows the stack or hangs ends the child, never this test host: the
/// runner restarts the child without the probe and reports it as CRASH or HANG.
/// </summary>
internal sealed class ProbeRun
{
    public sealed record Outcome(string Status, string Result, long Ms);

    public Dictionary<string, Outcome> Results { get; } = new();
    public string Log { get; private set; } = "";

    public static ProbeRun Execute(string policy, int stackKb, bool quick, string? only = null, bool includeKnown = false, TimeSpan? timeout = null)
    {
        var run = new ProbeRun();
        var skip = new List<string>();
        var log = new StringBuilder();
        for (int attempt = 0; attempt < 12; attempt++)
        {
            string args = $"\"{Path.Combine(AppContext.BaseDirectory, "SecurityFuzz.dll")}\" probe --policy {policy} --stack-kb {stackKb}" + (quick ? " --quick" : "")
                          + (only != null ? $" --only {only}" : "") + (includeKnown ? " --include-known" : "") + (skip.Count > 0 ? $" --skip {string.Join(',', skip)}" : "");
            var psi = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet", args)
            {
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            };
            using var p = Process.Start(psi)!;
            var stdout = new List<string>();
            var errors = new StringBuilder();
            p.OutputDataReceived += (_, e) => { if (e.Data != null) lock (stdout) stdout.Add(e.Data); };
            p.ErrorDataReceived += (_, e) => { if (e.Data != null && errors.Length < 2000) errors.AppendLine(e.Data); };
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            bool exited = p.WaitForExit((int)(timeout ?? TimeSpan.FromSeconds(180)).TotalMilliseconds);
            if (!exited) { try { p.Kill(true); } catch (Exception) { } p.WaitForExit(5000); }
            p.WaitForExit();   // drain the async readers
            string? begun = null;
            lock (stdout)
                foreach (var line in stdout)
                {
                    var parts = line.Split(' ');
                    if (parts.Length >= 2 && parts[0] == "BEGIN") begun = parts[1];
                    else if (parts.Length >= 5 && parts[0] == "END")
                    {
                        run.Results[parts[1]] = new Outcome(parts[2], parts[3].Replace("result=", ""), long.Parse(parts[4].Replace("ms=", "")));
                        begun = null;
                    }
                }
            log.AppendLine($"[attempt {attempt}] args={args} exit={(exited ? p.ExitCode.ToString() : "timeout")}");
            if (begun != null)
            {
                run.Results[begun] = new Outcome(exited ? "CRASH" : "HANG", exited ? "process ended during the probe (stack overflow?) " + errors.ToString().Split('\n').FirstOrDefault() : "no result before the time limit", 0);
                skip.Add(begun);
                continue;   // run the remaining probes
            }
            break;
        }
        run.Log = log.ToString();
        return run;
    }

    public string Describe(string probe) => Results.TryGetValue(probe, out var o) ? $"{probe}: {o.Status} {o.Result} ({o.Ms} ms)" : $"{probe}: no result\n{Log}";
}
