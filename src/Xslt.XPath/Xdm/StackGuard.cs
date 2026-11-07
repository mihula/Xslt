namespace Xslt.XPath.Xdm;

/// <summary>
/// SEC13: recursion over values (nested arrays and maps built at run time by <c>fold-left</c> and the like) is not bounded by the parser depth limit.
/// A recursive walker calls <see cref="Check"/> once per level: it costs a stack-pointer comparison, and ends a runaway nesting in XSEC0002 (a limit error that
/// <c>try/catch</c> does not recover) instead of a process-killing stack overflow.
/// </summary>
internal static class StackGuard
{
    public static void Check()
    {
        if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack()) throw TooDeep();
    }

    /// <summary>RT-13: the same guard for a recursive pass over a parsed expression (static checks, analysis): a tree deeper than the stack allows is the static error XSEC0002.</summary>
    public static void CheckExpression()
    {
        if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw new XPathStaticException("XSEC0002", "The expression is nested too deeply: the execution stack is exhausted (depth limit exceeded)");
    }

    internal static XPathDynamicException TooDeep() => new("XSEC0002", "A value is nested too deeply: the execution stack is exhausted (depth limit exceeded)");
}
