using Xslt.XPath.Xdm;

namespace XsltRunner;

/// <summary>
/// The thin adapter between the runner and an XSLT engine. The runner only ever talks to this interface, so it can run end to end
/// against <see cref="StubEngine"/> before <c>src/Xslt.Transform</c> exists. The real binding lives in <c>EngineBinding.cs</c> and maps these
/// types onto <c>XsltCompiler.Compile(baseUri, stream)</c> / <c>XsltExecutable.CreateTransformation()</c> / <c>XsltTransformation.Transform()</c>.
/// </summary>
public interface IXsltEngine
{
    string Name { get; }

    /// <summary>
    /// Compiles the principal stylesheet and runs one transformation. Static (XTSE*) and dynamic (XTDE*) errors must surface as
    /// <see cref="EngineErrorException"/> carrying the W3C code; anything else thrown is reported as an engine crash.
    /// An engine that cannot do the work at all throws <see cref="EngineNotImplementedException"/> (reported as a failure, never as a pass).
    /// </summary>
    OutputDocument Run(TransformRequest request);
}

/// <summary>A result tree plus the means to serialize it with the serialization parameters the stylesheet declared.</summary>
/// <param name="Tree">The result as a document node, or null if the engine only produced serialized text.</param>
/// <param name="Serializer">Produces the serialized form (may throw <see cref="EngineErrorException"/> with an SE* code); null if unavailable.</param>
/// <param name="Items">The items the invocation delivered, when it delivers a sequence rather than a tree (the initial function); null otherwise.</param>
public sealed record OutputDocument(INode? Tree, Func<string>? Serializer, ISequence? Items = null);

/// <summary>Everything one transformation needs, in the shape of the public API contract of the plan (WP-A0).</summary>
public sealed class TransformRequest
{
    /// <summary>Base URI of the principal stylesheet module (a file: URI).</summary>
    public required Uri StylesheetUri { get; init; }
    /// <summary>The principal stylesheet module's bytes (passed as the Stream to Compile).</summary>
    public required byte[] Stylesheet { get; init; }

    /// <summary>Global context item (source role="."), null if absent.</summary>
    public IItem? InitialContextItem { get; set; }
    /// <summary>Initial match selection from initial-mode/@select (evaluated), null if absent.</summary>
    public ISequence? InitialMatchSelection { get; set; }
    /// <summary>Initial mode; the special names are QName("", "#default") and QName("", "#unnamed"). Null = not requested.</summary>
    public QName? InitialMode { get; set; }
    /// <summary>Initial named template (xsl:initial-template when the test names none), null = not requested.</summary>
    public QName? InitialTemplate { get; set; }

    /// <summary>Initial function (the call-function entry point) and its arguments; null = not requested.</summary>
    public QName? InitialFunction { get; set; }
    public List<ISequence> InitialFunctionArguments { get; } = [];

    /// <summary>The test requires enable_assertions to be absent (satisfied="false"): xsl:assert is not evaluated.</summary>
    public bool DisableAssertions { get; set; }

    /// <summary>Phase 6: run the engine's streamability analysis (XsltCompilerOptions.EnableStreamabilityAnalysis); set for bucket H tests only (the test expects a streamability error).</summary>
    public bool StreamabilityAnalysis { get; set; }

    /// <summary>T9: run with <c>XsltCompilerOptions.EnableStreaming</c> (the second run of the differential gate).</summary>
    public bool StreamingExecution { get; set; }

    /// <summary>T9: receives the streaming statistics of the run (also when the run fails after the transformation was created).</summary>
    public Action<StreamingRunInfo>? StreamingStatsHandler { get; set; }

    /// <summary>The test requires dynamic_evaluation to be absent (satisfied="false"): xsl:evaluate is switched off.</summary>
    public bool DisableDynamicEvaluation { get; set; }

    /// <summary>The test requires package_version_resolution="lowest_version": the lowest matching version of a used package is selected.</summary>
    public bool PackageVersionLowest { get; set; }

    /// <summary>The test asks for the raw result sequence (<c>output tree="no"</c>): the engine delivers the items instead of a result tree.</summary>
    public bool RawResult { get; set; }

    /// <summary>The test requires ambiguous template rule matches to raise XTRE0540 (dependency on-multiple-match="error"); otherwise the engine recovers.</summary>
    public bool FailOnMultipleMatch { get; set; }

    /// <summary>SC7 (<c>--schema</c>): the stylesheet is compiled schema-aware (<c>XsltCompilerOptions.EnableSchemaAwareness</c>). False (the default) leaves the engine untouched.</summary>
    public bool SchemaAware { get; set; }

    /// <summary>SC7 (<c>--schema</c>): the schemas the environment's <c>stylesheet-import</c> roles name, imported for every stylesheet (<c>XsltCompilerOptions.SchemaSet</c>); null when none.</summary>
    public Xslt.Schema.XsdSchemaSet? SchemaSet { get; set; }

    /// <summary>The library packages that <c>xsl:use-package</c> can find (XSLT 3.0).</summary>
    public List<PackageResource> Packages { get; } = [];

    /// <summary>Non-static stylesheet parameters.</summary>
    public Dictionary<QName, ISequence> Parameters { get; } = [];
    /// <summary>Static parameters (param static="yes"): must be known at compile time.</summary>
    public Dictionary<QName, ISequence> StaticParameters { get; } = [];
    /// <summary>Parameters passed to the initial template / initial mode (non-tunnel).</summary>
    public Dictionary<QName, ISequence> TemplateParameters { get; } = [];
    /// <summary>Tunnel parameters passed to the initial template / initial mode.</summary>
    public Dictionary<QName, ISequence> TunnelParameters { get; } = [];

    /// <summary>doc(), document() and source documents: receives the absolute URI, returns null when unknown.</summary>
    public Func<string, INode?>? DocumentResolver { get; set; }
    /// <summary>T3: the source of xsl:source-document as a stream (streamed execution only): receives the absolute URI, returns null when the document must be loaded through <see cref="DocumentResolver"/> instead.</summary>
    public Func<string, Stream?>? StreamResolver { get; set; }
    /// <summary>unparsed-text() resources.</summary>
    public Func<Uri, TextReader>? UnparsedTextResolver { get; set; }
    /// <summary>collection(): receives the collection URI (null = default collection), returns null when unknown.</summary>
    public Func<string?, ISequence?>? CollectionResolver { get; set; }

    /// <summary>Base output URI against which xsl:result-document/@href is resolved.</summary>
    public Uri? BaseOutputUri { get; init; }
    /// <summary>xsl:result-document capture (absolute URI of each secondary result).</summary>
    public Action<Uri, OutputDocument>? ResultDocumentHandler { get; set; }
    /// <summary>xsl:message capture (the message body serialized as an XML fragment / text).</summary>
    public Action<string>? MessageHandler { get; set; }
    /// <summary>Receives the warnings of the run (assert-warning).</summary>
    public Action<string>? WarningHandler { get; set; }
}

/// <summary>T9: what the streaming executor did in one run (copy of <c>XsltTransformation.StreamingStatistics</c>).</summary>
public sealed record StreamingRunInfo(bool Streamed, int StreamedConstructs, string? RefusedReason, IReadOnlyDictionary<string, int>? RefusedReasons = null);

/// <summary>A library package of the test environment: its name, version, location and source.</summary>
public sealed record PackageResource(string Name, string Version, Uri BaseUri, byte[] Bytes);

/// <summary>A static or dynamic XSLT error with its W3C code.</summary>
public sealed class EngineErrorException(string code, string message, bool isStatic = false) : Exception(message)
{
    public string Code { get; } = code;
    public bool IsStatic { get; } = isStatic;
}

public sealed class EngineNotImplementedException(string message) : Exception(message);

/// <summary>Placeholder engine: every transformation is "not implemented". Lets the runner run the whole catalog today with 0 passes.</summary>
public sealed class StubEngine : IXsltEngine
{
    public string Name => "stub";
    public OutputDocument Run(TransformRequest request) => throw new EngineNotImplementedException("XSLT engine not implemented (StubEngine)");
}
