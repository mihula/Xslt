using Xslt.XPath.Xdm;

namespace Xslt.XPath.Extensions;

/// <summary>
/// The streamability a host declares for an extension function (work package EX5). It only informs the streamability analysis of the XSLT
/// compiler, which itself is off by default; it never changes what a function computes.
/// </summary>
public enum ExtensionStreamability
{
    /// <summary>Nothing is declared (the default): the analysis cannot say anything about a call (Unknown), so a stylesheet using the function is accepted but a streaming execution of the surrounding construct falls back to the in-memory path.</summary>
    Unclassified = 0,

    /// <summary>
    /// The function only reads its (atomic) arguments: it is analysed like a built-in function that absorbs its operands, with a grounded and motionless
    /// result. Every parameter must be of an atomic type (registration check); a raw function needs a signature for that check. A streamed node passed
    /// as argument is atomized by the call conversion, which is why it is allowed. A function that declares an <see cref="ExtensionContext"/> is only
    /// classified where the focus is grounded.
    /// </summary>
    Motionless = 1,
}

internal static class ExtensionStreamabilityRules
{
    /// <summary>The registration check of <see cref="ExtensionStreamability.Motionless"/>: every parameter has an atomic type. Returns null when valid, else the reason.</summary>
    internal static string? CheckMotionless(FunctionSignature? signature)
    {
        if (signature == null) return "Streamability Motionless needs a signature (a raw function without one may receive nodes)";
        for (int i = 0; i < signature.ParamTypes.Length; i++)
            if (signature.ParamTypes[i].AtomicType == null)
                return $"Streamability Motionless requires atomic parameter types; parameter {i + 1} is not atomic";
        return null;
    }
}
