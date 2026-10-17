namespace Xslt.Transform;

/// <summary>Compiler options of work package SEC3 (depth limits; the full policy type comes with SEC4).</summary>
public sealed partial class XsltCompilerOptions
{
    /// <summary>
    /// Maximum nesting depth of an XPath expression (parentheses, function arguments, predicates, ...) and of the elements of a stylesheet
    /// module. A deeper input is the error XSEC0002 instead of a process-killing stack overflow. The default is 500.
    /// </summary>
    public int MaxExpressionDepth { get; set; } = 500;
}
