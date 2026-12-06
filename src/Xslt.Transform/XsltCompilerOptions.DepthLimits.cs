using Xslt.Transform;

namespace Xslt;

/// <summary>Compiler options for the nesting depth limits.</summary>
public sealed partial class XsltCompilerOptions
{
    /// <summary>
    /// Maximum nesting depth of an XPath expression (parentheses, function arguments, predicates, ...) and of the elements of a stylesheet
    /// module. A deeper input is the error XSEC0002 instead of a process-killing stack overflow. The default is 500.
    /// </summary>
    public int MaxExpressionDepth { get; set; } = 500;
}
