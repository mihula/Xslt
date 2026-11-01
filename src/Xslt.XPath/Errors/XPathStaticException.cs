using Xslt.XPath.Xdm;

namespace Xslt.XPath;

/// <summary>
/// Static (compile-time) XPath error. ErrorCode is the W3C code, e.g. XPST0003 (syntax), XPST0081 (unknown prefix).
/// Derives from <see cref="XPathErrorException"/>, not from <see cref="XPathDynamicException"/>.
/// </summary>
public sealed class XPathStaticException : XPathErrorException
{
    /// <summary>0-based character offset into the expression, or -1 if unknown.</summary>
    public int Position { get; }

    /// <summary>Creates a static error with its W3C error code and, when known, the 0-based character offset in the expression.</summary>
    public XPathStaticException(string errorCode, string message, int position = -1)
        : base(errorCode, position >= 0 ? $"{errorCode} at position {position}: {message}" : $"{errorCode}: {message}")
    {
        Position = position;
    }
}
