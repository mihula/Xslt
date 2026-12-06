using Xslt.XPath;
using Xslt.Transform;

namespace Xslt;

/// <summary>Compiler options for host extension functions.</summary>
public sealed partial class XsltCompilerOptions
{
    /// <summary>
    /// The host functions stylesheets may call (see <c>docs/extension-functions-design.md</c>). Null (the default) switches the feature off and the
    /// compiler behaves as without extension functions. The set is immutable and may be shared by many compilers.
    /// </summary>
    public ExtensionFunctionSet? ExtensionFunctions { get; set; }
}
