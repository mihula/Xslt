using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform;

/// <summary>
/// Static (compile-time) stylesheet error carrying the W3C code (XTSE0010, ...). XPath static errors found in
/// stylesheet expressions (XPST0003, XPST0008, ...) are reported through this type with their own XPath code.
/// </summary>
public sealed class XsltStaticException : XPathErrorException
{
    /// <summary>Creates a static error with its W3C error code; the message is prefixed with the code.</summary>
    public XsltStaticException(string errorCode, string message) : base(errorCode, $"{errorCode}: {message}") { }

    private XsltStaticException(string errorCode, string fullMessage, bool _) : base(errorCode, fullMessage) { }

    /// <summary>Re-wraps an XPath error (the message already starts with the code).</summary>
    internal static XsltStaticException FromXPath(XPathErrorException e) => new(e.ErrorCode, e.Message, true);
}

/// <summary>
/// Dynamic error raised while running a transformation, carrying the W3C code (XTDE0040, ...). Dynamic XPath errors
/// (FORG0001, XPTY0004, ...) are reported through this type with their own code.
/// </summary>
public sealed class XsltDynamicException : XPathErrorException
{
    /// <summary>Creates a dynamic error with its W3C error code; the message is prefixed with the code.</summary>
    public XsltDynamicException(string errorCode, string message) : base(errorCode, $"{errorCode}: {message}") { }

    private XsltDynamicException(string errorCode, string fullMessage, bool _) : base(errorCode, fullMessage) { }

    /// <summary>Re-wraps an XPath error (the message already starts with the code).</summary>
    internal static XsltDynamicException FromXPath(XPathErrorException e) => new(e.ErrorCode, e.Message, true);
}

/// <summary>
/// RT-13: the compile-time counterpart of <see cref="RecursionGuard"/>. A recursive pass over an expression tree (pattern analysis, streamability analysis, static typing) calls <see cref="Check"/>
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
