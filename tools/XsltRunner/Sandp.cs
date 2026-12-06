using System.Xml.Linq;
using Xslt;
using Xslt.Transform.Streaming.Analysis;

namespace XsltRunner;

/// <summary>
/// the W3C sweep-and-posture tests (<c>tests/sandp/*</c>, feature <c>sweep_and_posture</c>, commented out in catalog.xml; bucket S, level 30,
/// switched on by <c>--include-sandp</c>). A test asserts the posture and sweep of one or more XPath expressions in a given context posture; all parts
/// must agree. The suite checkout is not edited: the sets are found by scanning <c>tests/sandp</c>. Failures are <see cref="Status.ExpectedFail"/>
/// (the analysis is measured here, like bucket H), passes are passes.
/// </summary>
public static class Sandp
{
    private static readonly XNamespace C = "http://www.w3.org/2012/10/xslt-test-catalog";
    private static readonly Dictionary<string, string> Ns = new() { ["ex"] = "http://example.com" };

    public static List<SetRef> FindSets(string suite)
    {
        var dir = Path.Combine(suite, "tests", "sandp");
        var list = new List<SetRef>();
        if (!Directory.Exists(dir)) return list;
        foreach (var f in Directory.EnumerateFiles(dir, "*-test-set.xml", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal))
        {
            var rel = Path.GetRelativePath(suite, f).Replace('\\', '/');
            list.Add(new SetRef("sandp/" + Path.GetFileNameWithoutExtension(f).TrimStart('_').Replace("-test-set", ""), rel));
        }
        return list;
    }

    public static List<TestResult> RunSet(string suite, SetRef s, Func<string, bool> testFilter)
    {
        var results = new List<TestResult>();
        var doc = XDocument.Load(Path.Combine(suite, s.File.Replace('/', Path.DirectorySeparatorChar)));
        foreach (var tc in doc.Descendants(C + "test-case"))
        {
            var name = (string?)tc.Attribute("name") ?? "?";
            if (!testFilter(name)) continue;
            var pas = tc.Descendants(C + "posture-and-sweep").FirstOrDefault();
            var asr = tc.Descendants(C + "assert-posture-and-sweep").FirstOrDefault();
            if (pas == null || asr == null) { results.Add(new TestResult(s.Name, name, Status.Skip, "bucket S: no posture-and-sweep")); continue; }
            string cp = (string?)pas.Attribute("context-posture") ?? "striding";
            string want = (string?)asr.Attribute("result-posture") + "/" + (string?)asr.Attribute("result-sweep");
            var bad = new List<string>();
            int parts = 0;
            foreach (var x in pas.Elements(C + "xpath"))
            {
                parts++;
                string got;
                try { got = PostureProbe.Assess(x.Value, cp, Ns); }
                catch (Exception ex) { got = "error: " + ex.GetType().Name; }
                if (got != want) bad.Add($"[{(string?)x.Attribute("part")}] {x.Value.Trim()} => {got}");
            }
            results.Add(bad.Count == 0
                ? new TestResult(s.Name, name, Status.Pass, $"{parts} parts, {want}", want, want)
                : new TestResult(s.Name, name, Status.ExpectedFail, $"expected-fail until P6 (sandp): want {want}; {bad.Count}/{parts} wrong: " + string.Join("; ", bad.Take(200)), want, "sandp mismatch"));
        }
        return results;
    }
}
