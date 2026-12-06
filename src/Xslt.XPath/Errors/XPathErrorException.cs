using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt;

/// <summary>
/// Root of every error that carries a W3C error code, in XPath, XQuery and XSLT: catch this to handle any of them by its code. The family:
/// <list type="bullet">
/// <item><see cref="XPathStaticException"/>: parse and static-analysis errors of XPath and XQuery (XPST, XQST, ...).</item>
/// <item><see cref="XPathDynamicException"/>: dynamic and type errors (FORG, XPTY, FOAR, ...); <see cref="SecurityPolicyException"/> (XSEC) is a special kind of it that <c>xsl:try</c> and <c>try/catch</c> never catch.</item>
/// <item><c>XsltStaticException</c> and <c>XsltDynamicException</c> (package Xslt.Transform): the same split for stylesheets; XPath errors found in a stylesheet keep their XPath code.</item>
/// </list>
/// The leaves are siblings, so a <c>catch (XPathDynamicException)</c> keeps catching only dynamic errors. Not part of the family by design: <c>ExtensionRegistrationException</c> (an
/// <see cref="ArgumentException"/>: the host passed a bad registration, nothing a query or stylesheet can cause) and <c>SchemaCompilationException</c> (a list of schema diagnostics, no single code).
/// Every member of the family has <see cref="ErrorCode"/>, <see cref="ErrorName"/> and <see cref="Location"/>.
/// </summary>
public abstract class XPathErrorException : Exception
{
    private QName? _explicitName;
    private QName? _derivedName;

    /// <summary>The local part of the W3C error code, e.g. XPST0003, FORG0001, XPTY0004.</summary>
    public string ErrorCode { get; }

    /// <summary>
    /// The error code as a QName (namespace plus code), never null: the name the error was raised with (XQuery <c>$err:code</c> of an error raised by <c>fn:error</c> with
    /// a namespaced code), else the standard <c>err</c> namespace (<c>http://www.w3.org/2005/xqt-errors</c>).
    /// </summary>
    public QName ErrorName
    {
        get => _explicitName ?? (_derivedName ??= new QName(ErrNamespace, ErrorCode, "err"));
        set => _explicitName = value;
    }

    internal const string ErrNamespace = "http://www.w3.org/2005/xqt-errors";

    /// <summary>The name given explicitly through <see cref="ErrorName"/>, or null when the code is in the <c>err</c> namespace and was never set; used where the difference matters (XQuery <c>catch</c>, security codes).</summary>
    internal QName? ExplicitErrorName => _explicitName;

    /// <summary>The value passed to <c>fn:error</c> (<c>$err:value</c>), or null.</summary>
    public ISequence? Value { get; set; }

    /// <summary>Where the error was raised (<c>$err:module</c>, <c>$err:line-number</c>, <c>$err:column-number</c>), or null when unknown.</summary>
    public ErrorLocation? Location { get; set; }

    /// <summary>Creates the exception for the W3C error <paramref name="errorCode"/>.</summary>
    protected XPathErrorException(string errorCode, string message) : base(message) { ErrorCode = errorCode; }

    /// <summary>Creates the exception for the W3C error <paramref name="errorCode"/>, keeping the exception that caused it.</summary>
    protected XPathErrorException(string errorCode, string message, Exception? innerException) : base(message, innerException) { ErrorCode = errorCode; }
}

/// <summary>Source position of an error: module URI (null for the main module), 1-based line and column (0 = unknown).</summary>
/// <param name="Module">The URI of the module; null for the main module.</param>
/// <param name="Line">The 1-based line; 0 when unknown.</param>
/// <param name="Column">The 1-based column; 0 when unknown.</param>
public readonly record struct ErrorLocation(string? Module, int Line, int Column);
