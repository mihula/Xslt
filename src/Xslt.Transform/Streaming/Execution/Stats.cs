namespace Xslt.Transform.Streaming.Execution;

/// <summary>
/// Refusal reasons the executor reports through <c>XsltTransformation.StreamingStatistics.RefusedReasons</c> for run-time refusals (the static ones come from
/// <see cref="StreamPlanBuilder"/> as <c>reason</c> strings such as <c>analysis-rejected</c> or <c>window-body:last(</c>). All of them are decided before the
/// first output of the construct, so a refused <c>xsl:source-document</c> simply runs in memory.
/// </summary>
internal static class StreamRefusal
{
    public const string NoPackageOption = "option-off-in-package";
    public const string SequenceOutput = "sequence-output";
    public const string HrefFragment = "href-fragment";
    public const string HrefNotAbsolute = "href-not-absolute";
    public const string ResultUriConflict = "result-uri-conflict";
    public const string NoStream = "no-stream-source";
    public const string Doctype = "doctype";
    public const string Unreadable = "unreadable-source";
    public const string XmlSpacePreserve = "xml-space-preserve";
}
