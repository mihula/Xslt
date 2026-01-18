namespace Xslt.XPath.Xdm;

/// <summary>
/// Common base of <see cref="XPathException"/> (dynamic and type errors) and
/// <c>XPathStaticException</c> (parse and static-analysis errors): catch this to handle any XPath error by its W3C code.
/// The two concrete types remain siblings so that an existing <c>catch (XPathException)</c> keeps catching only
/// dynamic errors (and a <c>catch (XPathStaticException)</c> placed after it still compiles).
/// </summary>
public abstract class XPathErrorException : Exception
{
    /// <summary>The W3C error code, e.g. XPST0003, FORG0001, XPTY0004.</summary>
    public string ErrorCode { get; }

    protected XPathErrorException(string errorCode, string message) : base(message) { ErrorCode = errorCode; }
}
