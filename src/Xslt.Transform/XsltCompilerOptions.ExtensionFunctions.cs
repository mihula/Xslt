using Xslt.XPath.Extensions;

namespace Xslt.Transform;

/// <summary>Compiler options of work package EX0 (host extension functions).</summary>
public sealed partial class XsltCompilerOptions
{
    /// <summary>
    /// The host functions stylesheets may call (see <c>docs/extension-functions-design.md</c>). Null (the default) switches the feature off and the
    /// compiler behaves exactly as before. The set is immutable and may be shared by many compilers; the compiler integration is work package EX3.
    /// </summary>
    public ExtensionFunctionSet? ExtensionFunctions { get; set; }
}
