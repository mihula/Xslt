
using Xslt.XPath;

namespace Xslt;

/// <summary>
/// The <c>XEXT</c> error code family of host extension functions (a project code family like <c>XSEC</c>). Run-time codes are raised as
/// <see cref="XPathDynamicException"/> (catchable by <c>xsl:try</c> and XQuery <c>try/catch</c>); registration codes appear in
/// <see cref="ExtensionRegistrationException.ErrorCode"/>.
/// </summary>
public static class ExtensionErrorCodes
{
    /// <summary>Run time: the host code threw an exception (the original is the <see cref="Exception.InnerException"/>).</summary>
    public const string HostFailure = "XEXT0001";
    /// <summary>Run time: the result of the host code cannot be converted to the declared type (null for a mandatory result, unmapped value).</summary>
    public const string ResultNotConvertible = "XEXT0002";
    /// <summary>Denied: a function that is not usable at compile time (not deterministic, uses the focus, or switched off) called in <c>use-when</c> or a static expression, or a read through <c>ExtensionContext.ResolveReadAccess</c> by a function not registered as trusted, outside a transformation, or with a relative URI and no absolute static base URI; raised by the XSLT integration and the extension context.</summary>
    public const string Denied = "XEXT0003";
    /// <summary>Registration: a .NET type in a signature cannot be mapped to an XDM type (or an XDM type name is unknown).</summary>
    public const string UnsupportedType = "XEXT0010";
    /// <summary>Registration: an asynchronous method (<c>Task</c>, <c>ValueTask</c>) was registered.</summary>
    public const string AsyncNotSupported = "XEXT0011";
    /// <summary>Registration: the namespace is reserved by the engine or by a standard, or empty.</summary>
    public const string ReservedNamespace = "XEXT0012";
    /// <summary>Registration: the same (namespace, name, arity) was registered twice.</summary>
    public const string Duplicate = "XEXT0013";
    /// <summary>Registration: the namespace is not in the allow-list of the builder.</summary>
    public const string NamespaceNotAllowed = "XEXT0014";
    /// <summary>Registration: the function name, delegate or options are invalid.</summary>
    public const string InvalidRegistration = "XEXT0015";
    /// <summary>Run time: an instance method was called but the host supplied no instance (no service of the type, a factory returned null).</summary>
    public const string InstanceUnavailable = "XEXT0016";
}

/// <summary>A registration of an extension function was rejected at build time; <see cref="ErrorCode"/> is one of <see cref="ExtensionErrorCodes"/>.</summary>
public sealed class ExtensionRegistrationException : ArgumentException
{
    /// <summary>The registration error code (<c>XEXT*</c>), see <see cref="ExtensionErrorCodes"/>.</summary>
    public string ErrorCode { get; }

    /// <summary>Creates a registration error with its code, message and, when it concerns an argument, the parameter name.</summary>
    public ExtensionRegistrationException(string errorCode, string message, string? paramName = null) : base($"{errorCode}: {message}", paramName) => ErrorCode = errorCode;
}

/// <summary>How much of a host exception is copied into the XPath error raised for it (<see cref="ExtensionErrorCodes.HostFailure"/>).</summary>
public enum ExtensionExceptionDetail
{
    /// <summary>Function name and exception type name only (default): no message, no stack trace.</summary>
    Type,
    /// <summary>Adds the exception message.</summary>
    TypeAndMessage,
    /// <summary>Adds <c>ToString()</c> (stack trace): a debugging aid only.</summary>
    Full,
}

/// <summary>How the typed delegate invokers are produced.</summary>
public enum ExtensionInvokerMode
{
    /// <summary>Compiled expression trees (the reflection-free hot path); falls back to reflection where dynamic code is not available.</summary>
    Compiled,
    /// <summary>Always the reflection invoker (slower; no dynamic code).</summary>
    Reflection,
}
