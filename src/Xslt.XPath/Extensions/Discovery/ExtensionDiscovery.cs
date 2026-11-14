using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text;

namespace Xslt.XPath.Extensions.Discovery;

internal static class ExtensionDiscovery
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    /// <summary>The methods of <paramref name="type"/> carrying <see cref="XPathFunctionAttribute"/>, in a deterministic order; a non-public one is an error (nothing is silently skipped).</summary>
    [RequiresDynamicCode("Discovers extension functions by reflection over a host type.")]
    [RequiresUnreferencedCode("Discovers extension functions by reflection over a host type; trimming can remove its members.")]
    public static List<(MethodInfo Method, XPathFunctionAttribute Attribute)> Find(System.Type type)
    {
        var list = new List<(MethodInfo, XPathFunctionAttribute)>();
        foreach (var m in type.GetMethods(All))
        {
            var a = m.GetCustomAttribute<XPathFunctionAttribute>(false);
            if (a == null) continue;
            if (!m.IsPublic) throw new ExtensionRegistrationException(ExtensionErrorCodes.InvalidRegistration, $"{type.FullName}.{m.Name} has [XPathFunction] but is not public");
            list.Add((m, a));
        }
        list.Sort((x, y) =>
        {
            int c = string.CompareOrdinal(x.Item1.Name, y.Item1.Name);
            return c != 0 ? c : x.Item1.GetParameters().Length.CompareTo(y.Item1.GetParameters().Length);
        });
        return list;
    }

    public static void Apply(XPathFunctionAttribute a, ExtensionFunctionOptions o)
    {
        if (a.Deterministic) o.Deterministic();
        if (a.VisibleInDynamicEvaluation) o.VisibleInDynamicEvaluation();
        if (a.Trusted) o.Trusted();
        if (a.Streamability != ExtensionStreamability.Unclassified) o.Streamability(a.Streamability);
        if (a.Description != null) o.Description(a.Description);
    }

    /// <summary><c>ConcatAll</c> to <c>concat-all</c>, <c>XMLParser</c> to <c>xml-parser</c>, <c>Get2Items</c> to <c>get2-items</c>.</summary>
    public static string KebabCase(string name)
    {
        var sb = new StringBuilder(name.Length + 4);
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (c == '_') { sb.Append('-'); continue; }
            if (char.IsUpper(c))
            {
                bool afterLower = i > 0 && (char.IsLower(name[i - 1]) || char.IsDigit(name[i - 1]));
                bool acronymEnd = i > 0 && char.IsUpper(name[i - 1]) && i + 1 < name.Length && char.IsLower(name[i + 1]);
                if (afterLower || acronymEnd) sb.Append('-');
                sb.Append(char.ToLowerInvariant(c));
            }
            else sb.Append(c);
        }
        return sb.ToString();
    }
}
