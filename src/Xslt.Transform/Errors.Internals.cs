using Xslt.XPath;

namespace Xslt.Transform;

/// <summary>
/// The compile-time counterpart of <see cref="RecursionGuard"/>. A recursive pass over an expression tree (pattern analysis, streamability analysis, static typing) calls <see cref="Check"/>
/// once per node: a tree deeper than the stack allows (a left-deep chain such as <c>1+1+1+...</c> that the parser's chain budget lets through) ends in the static error XSEC0002 instead of a process-killing stack overflow.
/// The check is a stack-pointer comparison.
/// </summary>
internal static class CompileGuard
{
    public static void Check()
    {
        if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw new XsltStaticException("XSEC0002", "A stylesheet expression is nested too deeply for the analysis: the execution stack is exhausted (depth limit exceeded)");
    }
}

/// <summary>Engine limit (XSEC0002, formerly XTDE9001): runaway recursion (templates, functions) becomes a dynamic error instead of a process-killing stack overflow.</summary>
internal static class RecursionGuard
{
    public static void Check()
    {
        if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw new XsltDynamicException("XSEC0002", "Recursion is too deep: the execution stack is exhausted (probable infinite recursion)");
    }
}
