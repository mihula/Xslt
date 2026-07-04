using System.Collections.Concurrent;
using System.Text;

namespace XsltRunner;

/// <summary>Outcome of comparing the in-memory and the streamed run of one test.</summary>
public enum DifferentialKind
{
    /// <summary>Same serialized result, error code, error message, messages and result documents.</summary>
    Identical,
    /// <summary>The streamed run differs from the in-memory run.</summary>
    Different,
    /// <summary>The streamed run was refused (XTDE3365 / XTSE3430) while the in-memory run was not: the executor declined, which is not a semantic difference.</summary>
    Refused,
}

/// <summary>Everything the differential gate compares of one run.</summary>
public sealed record RunFingerprint(
    string? ErrorCode, string? ErrorMessage, string? Serialized, string? SerializationError,
    IReadOnlyList<string> Messages, IReadOnlyList<KeyValuePair<string, string>> ResultDocuments)
{
    /// <summary>Builds the fingerprint of a run: serializes the principal result and every secondary result document (ordered by URI).</summary>
    public static RunFingerprint From(ActualResult a)
    {
        var (text, err) = Serialize(a.Output);
        var docs = new List<KeyValuePair<string, string>>();
        foreach (var (uri, doc) in a.ResultDocuments)
        {
            var (t, e) = Serialize(doc);
            docs.Add(new(uri.AbsoluteUri, t ?? ("!" + e)));
        }
        docs.Sort((x, y) => string.CompareOrdinal(x.Key, y.Key));
        return new RunFingerprint(a.ErrorCode, a.ErrorMessage, text, err, a.Messages, docs);
    }

    /// <summary>A fingerprint for a run that crashed (an exception that is not a W3C error).</summary>
    public static RunFingerprint Crashed(Exception ex) =>
        new("crash:" + ex.GetType().Name, ex.Message, null, null, [], []);

    private static (string? Text, string? Error) Serialize(OutputDocument? o)
    {
        if (o?.Serializer == null) return (null, null);
        try { return (o.Serializer(), null); }
        catch (EngineErrorException ex) { return (null, ex.Code + ": " + ex.Message); }
        catch (Exception ex) { return (null, "crash:" + ex.GetType().Name + ": " + ex.Message); }
    }
}

/// <summary>One compared test of the differential gate.</summary>
public sealed record StreamingComparison(string Set, string Test, DifferentialKind Kind, IReadOnlyList<string> Differences, bool StreamedPath, IReadOnlyDictionary<string, int>? RefusedReasons = null)
{
    public string Key => Set + "/" + Test;
}

public static class StreamingDifferential
{
    /// <summary>Error codes with which the streaming executor declines a stylesheet (docs/streaming-execution.md section 3).</summary>
    public static readonly string[] RefusalCodes = ["XTDE3365", "XTSE3430"];

    /// <summary>Compares the streamed run with the in-memory run. A pure refusal of the streamed run is <see cref="DifferentialKind.Refused"/>, any other discrepancy <see cref="DifferentialKind.Different"/>.</summary>
    public static (DifferentialKind Kind, List<string> Differences) Compare(RunFingerprint inMemory, RunFingerprint streamed)
    {
        var diffs = new List<string>();
        if (streamed.ErrorCode is { } sc && RefusalCodes.Contains(sc, StringComparer.Ordinal) && inMemory.ErrorCode != sc)
            return (DifferentialKind.Refused, [$"streamed run refused with {sc}: {Shorten(streamed.ErrorMessage)}"]);

        if (inMemory.ErrorCode != streamed.ErrorCode)
            diffs.Add($"error code: in-memory {inMemory.ErrorCode ?? "(none)"}, streamed {streamed.ErrorCode ?? "(none)"}");
        else if (inMemory.ErrorMessage != streamed.ErrorMessage)
            diffs.Add($"error message: in-memory '{Shorten(inMemory.ErrorMessage)}', streamed '{Shorten(streamed.ErrorMessage)}'");
        if (Normalize(inMemory.Serialized) != Normalize(streamed.Serialized))
            diffs.Add($"result: in-memory '{Shorten(inMemory.Serialized)}', streamed '{Shorten(streamed.Serialized)}'");
        if (inMemory.SerializationError != streamed.SerializationError)
            diffs.Add($"serialization error: in-memory '{Shorten(inMemory.SerializationError)}', streamed '{Shorten(streamed.SerializationError)}'");
        if (!inMemory.Messages.SequenceEqual(streamed.Messages, StringComparer.Ordinal))
            diffs.Add($"messages: in-memory [{string.Join("|", inMemory.Messages.Select(Shorten))}], streamed [{string.Join("|", streamed.Messages.Select(Shorten))}]");
        if (!inMemory.ResultDocuments.SequenceEqual(streamed.ResultDocuments))
            diffs.Add($"result documents: in-memory {inMemory.ResultDocuments.Count} [{string.Join(", ", inMemory.ResultDocuments.Select(d => d.Key))}], streamed {streamed.ResultDocuments.Count} [{string.Join(", ", streamed.ResultDocuments.Select(d => d.Key))}] or their content differs");
        return (diffs.Count == 0 ? DifferentialKind.Identical : DifferentialKind.Different, diffs);
    }

    private static readonly System.Text.RegularExpressions.Regex GeneratedId = new(@"\bd\d+n(\d+)\b", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>generate-id() embeds a process-wide document counter (d53813n3), which differs between two runs of the same test; only the node part is compared.</summary>
    internal static string? Normalize(string? s) => s == null ? null : GeneratedId.Replace(s, "dXn$1");

    private static string Shorten(string? s)
    {
        if (s == null) return "(null)";
        s = s.Replace("\r", "\\r").Replace("\n", "\\n");
        return s.Length > 200 ? s[..200] + "..." : s;
    }

    /// <summary>Per test-set counts plus the totals.</summary>
    public static IReadOnlyList<(string Set, int Identical, int Different, int Refused, int Streamed)> PerSet(IEnumerable<StreamingComparison> cs) =>
        cs.GroupBy(c => c.Set).OrderBy(g => g.Key, StringComparer.Ordinal)
          .Select(g => (g.Key, g.Count(c => c.Kind == DifferentialKind.Identical), g.Count(c => c.Kind == DifferentialKind.Different),
                        g.Count(c => c.Kind == DifferentialKind.Refused), g.Count(c => c.StreamedPath))).ToList();

    /// <summary>The summary line, e.g. <c>streaming-execution: identical=2300 differing=0 streamed-refused=31 ran-streamed=0</c>.</summary>
    public static string SummaryLine(IReadOnlyCollection<StreamingComparison> cs) =>
        $"streaming-execution: identical={cs.Count(c => c.Kind == DifferentialKind.Identical)} differing={cs.Count(c => c.Kind == DifferentialKind.Different)} " +
        $"streamed-refused={cs.Count(c => c.Kind == DifferentialKind.Refused)} ran-streamed={cs.Count(c => c.StreamedPath)}";

    /// <summary>Per-set table, the differences and the refusals, as text (also written to <c>streaming-differences.txt</c>).</summary>
    public static string Report(IReadOnlyCollection<StreamingComparison> cs)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"{"test-set",-48} {"identical",9} {"different",9} {"refused",7} {"streamed",8}");
        foreach (var (set, i, d, r, s) in PerSet(cs)) sb.AppendLine($"{set,-48} {i,9} {d,9} {r,7} {s,8}");
        sb.AppendLine();
        foreach (var c in cs.Where(c => c.Kind == DifferentialKind.Different).OrderBy(c => c.Key, StringComparer.Ordinal))
        {
            sb.AppendLine("DIFFERENT " + c.Key);
            foreach (var d in c.Differences) sb.AppendLine("    " + d);
        }
        foreach (var c in cs.Where(c => c.Kind == DifferentialKind.Refused).OrderBy(c => c.Key, StringComparer.Ordinal))
            sb.AppendLine("REFUSED   " + c.Key + "  " + string.Join("; ", c.Differences));
        var reasons = cs.Where(c => c.RefusedReasons != null).SelectMany(c => c.RefusedReasons!.Keys).GroupBy(k => k).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).ToList();
        if (reasons.Count > 0)
        {
            sb.AppendLine("construct refusal reasons (number of tests with at least one refused construct):");
            foreach (var g in reasons) sb.AppendLine($"    {g.Count(),6}  {g.Key}");
        }
        sb.AppendLine(SummaryLine(cs));
        return sb.ToString();
    }
}
