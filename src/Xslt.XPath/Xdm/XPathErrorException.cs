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

    /// <summary>The full error name (namespace plus code) when known; null means the code is in the <c>err</c> namespace. Used by XQuery <c>catch</c> (<c>$err:code</c>).</summary>
    public QName? ErrorName { get; set; }

    /// <summary>The value passed to <c>fn:error</c> (<c>$err:value</c>), or null.</summary>
    public ISequence? Value { get; set; }

    /// <summary>Where the error was raised (<c>$err:module</c>, <c>$err:line-number</c>, <c>$err:column-number</c>), or null when unknown.</summary>
    public ErrorLocation? Location { get; set; }

    protected XPathErrorException(string errorCode, string message) : base(message) { ErrorCode = errorCode; }

    protected XPathErrorException(string errorCode, string message, Exception? innerException) : base(message, innerException) { ErrorCode = errorCode; }
}

/// <summary>Source position of an error: module URI (null for the main module), 1-based line and column (0 = unknown).</summary>
public readonly record struct ErrorLocation(string? Module, int Line, int Column);
