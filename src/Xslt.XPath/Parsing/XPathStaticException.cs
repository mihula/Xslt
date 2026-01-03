namespace Xslt.XPath.Parsing;

/// <summary>Static (compile-time) XPath error. ErrorCode is the W3C code, e.g. XPST0003 (syntax), XPST0081 (unknown prefix).</summary>
public sealed class XPathStaticException : Exception
{
    public string ErrorCode { get; }
    /// <summary>0-based character offset into the expression, or -1 if unknown.</summary>
    public int Position { get; }

    public XPathStaticException(string errorCode, string message, int position = -1)
        : base(position >= 0 ? $"{errorCode} at position {position}: {message}" : $"{errorCode}: {message}")
    {
        ErrorCode = errorCode;
        Position = position;
    }
}
