using Xslt.Transform.Compilation;

namespace Xslt.Transform.Streaming.Analysis;

/// <summary>What one run of the pass hands to its analyzers.</summary>
/// <param name="Cc">The compile context of the package being analysed.</param>
/// <param name="Declarations">The declarations of the package (the XElement trees; instructions are not compiled into a walkable tree).</param>
/// <param name="Violations">Where analyzers report; the first one, in the order added, becomes the XTSE3430 error.</param>
/// <param name="Expressions">The expression walker.</param>
internal sealed record PassContext(CompileContext Cc, IReadOnlyList<Declaration> Declarations, ViolationList Violations, PostureSweepAnalyzer Expressions)
{
    /// <summary>Which constructs the analyzers decided or could not decide (feeds <see cref="StreamabilityMap"/>).</summary>
    public ConstructLog Log { get; } = new();
}

/// <summary>
/// The streamability analysis (XSLT 3.0 chapter 19) as a separate pass over the validated declaration elements of one package, run by
/// <c>StylesheetCompiler.Build</c> (once per package: <c>PackageCompiler</c> builds every package through it). It is off unless
/// <see cref="XsltCompilerOptions.EnableStreamabilityAnalysis"/> is set and ignored in XSLT 2.0 mode. It changes nothing at run time: it either returns or
/// throws the static error XTSE3430. A doubtful construct is accepted: every analyzer call is guarded, an exception of the analyzer itself
/// (not a violation) is swallowed, and unknown constructs yield <see cref="PostureSweep.Unknown"/>.
/// The analyzers plug in as partial method implementations in their own files (A4 <c>StreamabilityPass.Templates.cs</c>, A5
/// <c>StreamabilityPass.Functions.cs</c>, C2 <c>StreamabilityPass.Accumulators.cs</c>, C3 <c>StreamabilityPass.Merge.cs</c>); a partial method without an
/// implementation is removed by the compiler, so with none present the pass analyses nothing and accepts everything.
/// </summary>
internal static partial class StreamabilityPass
{
    /// <summary>True when the pass applies to this compilation.</summary>
    public static bool IsEnabled(XsltCompilerOptions options) =>
        options.EnableStreamabilityAnalysis && options.ProcessorVersion == XsltProcessorVersion.Xslt30;

    /// <summary>True when the pass runs: for the analysis (XTSE3430) or, advisory, for streaming execution (E2: records the map, never throws).</summary>
    public static bool IsActive(XsltCompilerOptions options) =>
        (options.EnableStreamabilityAnalysis || options.EnableStreaming) && options.ProcessorVersion == XsltProcessorVersion.Xslt30;

    /// <summary>
    /// Analyses one package and returns the per-construct acceptance map (null when the pass does not run). Throws <c>XsltStaticException</c> XTSE3430
    /// (or a neighbouring code) for the first violation only when <see cref="XsltCompilerOptions.EnableStreamabilityAnalysis"/> is set (advisory mode records only).
    /// </summary>
    public static StreamabilityMap? Run(CompileContext cc, IReadOnlyList<Declaration>? declarations)
    {
        if (declarations == null || !IsActive(cc.Options)) return null;
        var violations = new ViolationList();
        var analyzer = new PostureSweepAnalyzer();
        UserFunctionClassifier.Install(cc, analyzer);   // A5: declared signatures and call rules of stylesheet functions
        var ctx = new PassContext(cc, declarations, violations, analyzer);
        Guard(ctx, AnalyzeTemplates);
        Guard(ctx, AnalyzeFunctions);
        Guard(ctx, AnalyzeAccumulators);
        Guard(ctx, AnalyzeAttributeSets);
        Guard(ctx, AnalyzeMerge);
        if (cc.Options.EnableStreamabilityAnalysis && !violations.IsEmpty) throw StreamabilityDiagnostics.ToException(violations.Items[0]);
        return StreamabilityMap.Build(ctx.Log, violations.Items);
    }

    /// <summary>An analyzer that fails on its own is treated as having accepted (the conservative rule): the violations it reported before are kept.</summary>
    private static void Guard(PassContext ctx, Action<PassContext> analyzer)
    {
        try { analyzer(ctx); }
        catch (Exception) { /* a bug or an unsupported construct in the analysis must never reject or crash a compilation */ }
    }

    // Plug-in points. Each is a void partial method: its implementation lives in the file of the package that owns it.

    /// <summary>A4: template rules of streamable modes (pattern rule, body posture and sweep, parameters); C1: instructions that need their own rules.</summary>
    static partial void AnalyzeTemplatesCore(PassContext ctx);

    /// <summary>A5: stylesheet functions with a streamability category (su-*).</summary>
    static partial void AnalyzeFunctionsCore(PassContext ctx);

    /// <summary>C2: streamable accumulators.</summary>
    static partial void AnalyzeAccumulatorsCore(PassContext ctx);

    /// <summary>A4: attribute sets with streamable="yes" (19.8.6).</summary>
    static partial void AnalyzeAttributeSetsCore(PassContext ctx);

    /// <summary>C3: xsl:source-document streamable, xsl:merge-source streamable, xsl:stream.</summary>
    static partial void AnalyzeMergeCore(PassContext ctx);

    private static void AnalyzeTemplates(PassContext ctx) => AnalyzeTemplatesCore(ctx);
    private static void AnalyzeFunctions(PassContext ctx) => AnalyzeFunctionsCore(ctx);
    private static void AnalyzeAccumulators(PassContext ctx) => AnalyzeAccumulatorsCore(ctx);
    private static void AnalyzeAttributeSets(PassContext ctx) => AnalyzeAttributeSetsCore(ctx);
    private static void AnalyzeMerge(PassContext ctx) => AnalyzeMergeCore(ctx);
}
