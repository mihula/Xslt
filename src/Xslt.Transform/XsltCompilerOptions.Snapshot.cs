namespace Xslt.Transform;

public sealed partial class XsltCompilerOptions
{
    /// <summary>
    /// The cancellation token of the compilation these options belong to (set on the snapshot by <see cref="XsltCompiler"/>; never on a host's options). Polled between modules and declarations
    /// and attached to the budget of static expressions, so that a compilation can be stopped (XSEC0004, RT-05).
    /// </summary>
    internal CancellationToken CompileToken { get; set; }

    /// <summary>Stops the compilation (XSEC0004) when its token was cancelled; one flag read when it cannot be.</summary>
    internal void ThrowIfCancelled()
    {
        if (CompileToken.IsCancellationRequested) throw XPath.SecurityPolicyException.Cancelled("The compilation was cancelled");
    }

    /// <summary>
    /// An independent copy of the options as they are now. <see cref="XsltCompiler.Compile(Uri, Stream)"/> compiles with a snapshot and hands the same snapshot to the executable, so
    /// changing the options object afterwards (it is mutable, and often shared) changes neither a compilation in progress nor what an executable does later. The security
    /// builder and the static parameters are copied; every other member is an immutable value or a delegate/set that is only read. A reflection test fails when a public property is added and not copied here.
    /// </summary>
    internal XsltCompilerOptions Snapshot(CancellationToken token = default)
    {
        var c = new XsltCompilerOptions
        {
            StylesheetResolver = StylesheetResolver,
            Security = Security?.Clone()!,
            OnMultipleMatch = OnMultipleMatch,
            EnableStreaming = EnableStreaming,
            RequireStreamedExecution = RequireStreamedExecution,
            ExtensionFunctions = ExtensionFunctions,
            EnableAssertions = EnableAssertions,
            PackageResolver = PackageResolver,
            EnableStreamabilityAnalysis = EnableStreamabilityAnalysis,
            PackageVersionSelection = PackageVersionSelection,
            AllowDynamicEvaluation = AllowDynamicEvaluation,
            EnableSchemaAwareness = EnableSchemaAwareness,
            SchemaSet = SchemaSet,
            SchemaResolver = SchemaResolver,
            MaxExpressionDepth = MaxExpressionDepth,
            ProcessorVersion = ProcessorVersion,
            CompileToken = token,
        };
        foreach (var (name, value) in StaticParameters) c.StaticParameters[name] = value;
        return c;
    }
}
