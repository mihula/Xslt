using Xslt.XPath.Extensions;

namespace Xslt.Transform;

/// <summary>Compiler options of work package EX3 (XSLT integration of host extension functions).</summary>
public sealed partial class XsltCompilerOptions
{
    /// <summary>
    /// The set the compiler binds, or null when the feature is off: a null or empty <see cref="ExtensionFunctions"/> leaves compilation and
    /// execution exactly as they were (no extra library registrations, no extra objects).
    /// </summary>
    internal ExtensionFunctionSet? ActiveExtensionFunctions => ExtensionFunctions is { Functions.Count: > 0 } set ? set : null;
}
