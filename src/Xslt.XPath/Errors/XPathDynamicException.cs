using Xslt.XPath;

namespace Xslt;

/// <summary>Dynamic/type XPath error carrying a W3C error code (FORG0001, XPTY0004, FOAR0001, ...). Static errors are <c>XPathStaticException</c>; both derive from <see cref="XPathErrorException"/>.</summary>
public class XPathDynamicException : XPathErrorException
{
    /// <summary>Creates a dynamic error with its W3C error code; the message is prefixed with the code.</summary>
    public XPathDynamicException(string errorCode, string message) : base(errorCode, $"{errorCode}: {message}")
    {
    }

    /// <summary>As above, keeping the exception that caused the error (for example the exception a host extension function threw).</summary>
    public XPathDynamicException(string errorCode, string message, Exception? innerException) : base(errorCode, $"{errorCode}: {message}", innerException)
    {
    }
}
