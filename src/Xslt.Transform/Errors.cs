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

/// <summary>Engine limit (XSEC0002, formerly XTDE9001): runaway recursion (templates, functions) becomes a dynamic error instead of a process-killing stack overflow.</summary>
internal static class RecursionGuard
{
    public static void Check()
    {
        if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw new XsltDynamicException("XSEC0002", "Recursion is too deep: the execution stack is exhausted (probable infinite recursion)");
    }
}
