
using Xslt.XPath;

namespace Xslt;

/// <summary>Error codes of security policy violations. All of them abort the run: <c>xsl:try</c>/<c>xsl:catch</c> and XQuery <c>try/catch</c> never catch them (host extension errors, XEXT0001, stay catchable).</summary>
public static class SecurityErrorCodes
{
    /// <summary>Access denied by the policy (file, network, scheme, result document).</summary>
    public const string AccessDenied = "XSEC0001";
    /// <summary>A size or depth limit was exceeded (depth, nodes, string, sequence, output, entity characters).</summary>
    public const string LimitExceeded = "XSEC0002";
    /// <summary>The time or step budget is exhausted.</summary>
    public const string BudgetExhausted = "XSEC0003";
    /// <summary>The run was cancelled.</summary>
    public const string Cancelled = "XSEC0004";
    /// <summary>A feature that the policy disables was used.</summary>
    public const string FeatureDisabled = "XSEC0005";
    /// <summary>The regular expression budget was exceeded.</summary>
    public const string RegexBudget = "XSEC0006";

    /// <summary>False only for the security codes that abort a run inside <c>doc-available</c>, <c>unparsed-text-available</c> and <c>stream-available</c> (everything of the XSEC family except <see cref="AccessDenied"/>).</summary>
    internal static bool IsAvailabilityAnswer(string? code) => !IsSecurityCode(code) || code == AccessDenied;

    /// <summary>True for every code of the XSEC family.</summary>
    public static bool IsSecurityCode(string? code) => code != null && code.StartsWith("XSEC", StringComparison.Ordinal);
}

/// <summary>A security policy violation (codes XSEC0001 to XSEC0006, see <see cref="SecurityErrorCodes"/>). Not recoverable by <c>xsl:try</c>.</summary>
public sealed class SecurityPolicyException : XPathDynamicException
{
    /// <summary>Creates the exception for one of the <see cref="SecurityErrorCodes"/>.</summary>
    public SecurityPolicyException(string errorCode, string message) : base(errorCode, message) { }

    /// <summary>XSEC0001.</summary>
    public static SecurityPolicyException Denied(string message) => new(SecurityErrorCodes.AccessDenied, message);
    /// <summary>XSEC0002.</summary>
    public static SecurityPolicyException LimitExceeded(string message) => new(SecurityErrorCodes.LimitExceeded, message);
    /// <summary>XSEC0003.</summary>
    public static SecurityPolicyException BudgetExhausted(string message) => new(SecurityErrorCodes.BudgetExhausted, message);
    /// <summary>XSEC0004.</summary>
    public static SecurityPolicyException Cancelled(string message) => new(SecurityErrorCodes.Cancelled, message);
    /// <summary>XSEC0005.</summary>
    public static SecurityPolicyException FeatureDisabled(string message) => new(SecurityErrorCodes.FeatureDisabled, message);
    /// <summary>XSEC0006.</summary>
    public static SecurityPolicyException RegexBudget(string message) => new(SecurityErrorCodes.RegexBudget, message);
}
