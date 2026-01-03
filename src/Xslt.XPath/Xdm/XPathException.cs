namespace Xslt.XPath.Xdm;

/// <summary>Dynamic/static XPath error carrying a W3C error code (FORG0001, XPTY0004, FOAR0001, ...).</summary>
public class XPathException : Exception
{
    public string ErrorCode { get; }

    public XPathException(string errorCode, string message) : base($"{errorCode}: {message}")
    {
        ErrorCode = errorCode;
    }
}
