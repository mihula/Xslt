using System.Xml.Linq;

namespace Xslt.Transform.Streaming.Analysis;

/// <summary>A streamability rule that a construct violates.</summary>
/// <param name="Code">The error code: <c>XTSE3430</c> (the only code the specification defines for "declared streamable but not guaranteed-streamable").</param>
/// <param name="Rule">A short diagnostic name of the rule (for example <c>sx-GeneralComp</c>, <c>si-for-each</c>, <c>su-absorbing</c>), used in the message and in tests.</param>
/// <param name="Message">What is wrong.</param>
/// <param name="At">The stylesheet node the rule failed on (for the location in the message), if known.</param>
internal sealed record Violation(string Code, string Rule, string Message, XObject? At = null)
{
    public const string NotGuaranteedStreamable = "XTSE3430";

    public string Location => LocationOf(At);

    internal static string LocationOf(XObject? at)
    {
        if (at == null) return "";
        if (at is XElement el && Runtime.SourceLocation.Of(el) is { Line: > 0 } loc) return $"{loc.Module}:{loc.Line}";
        return at.BaseUri;
    }
}

/// <summary>The outcome of analysing one construct: its posture and sweep and the violations found on the way (empty when the construct is accepted).</summary>
internal sealed record AnalysisResult(PostureSweep Streamability, IReadOnlyList<Violation> Violations)
{
    public static AnalysisResult Accepted { get; } = new(PostureSweep.Unknown, []);
    public bool IsAccepted => Violations.Count == 0;
}

/// <summary>The violations collected while a declaration is analysed, in document order. A rule adds one; the walk continues.</summary>
internal sealed class ViolationList
{
    private readonly List<Violation> _items = [];
    public IReadOnlyList<Violation> Items => _items;
    public bool IsEmpty => _items.Count == 0;

    public void Add(string rule, string message, XObject? at = null, string code = Violation.NotGuaranteedStreamable) =>
        _items.Add(new Violation(code, rule, message, at));
}

/// <summary>Turns a violation into the static error that the compiler reports.</summary>
internal static class StreamabilityDiagnostics
{
    /// <summary>The exception for a violation: <c>XTSE3430: rule: message (module:line)</c>.</summary>
    public static XsltStaticException ToException(Violation v)
    {
        var where = v.Location;
        return new XsltStaticException(v.Code, $"{v.Rule}: {v.Message}" + (where.Length > 0 ? $" ({where})" : ""));
    }
}
