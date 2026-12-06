using Xslt.XPath.Xdm;

namespace Xslt.XPath;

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
