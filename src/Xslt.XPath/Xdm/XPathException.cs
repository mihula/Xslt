namespace Xslt.XPath.Xdm;

/// <summary>Dynamic/type XPath error carrying a W3C error code (FORG0001, XPTY0004, FOAR0001, ...). Static errors are <c>XPathStaticException</c>; both derive from <see cref="XPathErrorException"/>.</summary>
public class XPathException : XPathErrorException
{
    public XPathException(string errorCode, string message) : base(errorCode, $"{errorCode}: {message}")
    {
    }

    /// <summary>As above, keeping the exception that caused the error (for example the exception a host extension function threw).</summary>
    public XPathException(string errorCode, string message, Exception? innerException) : base(errorCode, $"{errorCode}: {message}", innerException)
    {
    }
}
