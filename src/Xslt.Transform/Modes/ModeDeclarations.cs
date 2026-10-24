using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Templates;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Modes;

/// <summary>
/// <c>xsl:mode</c> (XSLT 3.0 section 6.6.1). The handler records one declaration per element; <see cref="Build"/> merges the declarations of each mode
/// when the stylesheet model is built: every attribute takes the value of the declarations of highest import precedence that specify it, and two
/// such declarations that disagree are XTSE0545. The attribute values themselves are checked by the validator (<c>Validator.Modes.cs</c>).
/// </summary>
internal static class ModeDeclarations
{
    private sealed record Raw(QName Name, int Precedence, Dictionary<string, object> Values);

    private static readonly ConditionalWeakTable<CompileContext, List<Raw>> Pending = new();

    public static void Compile(CompileContext cc, Declaration d, Scope scope)
    {
        var el = d.Element;
        var name = el.Attribute("name") is { } n ? ModeSyntax.ResolveEQName(n.Value, scope, "XTSE0020") : ModeNames.Default;
        if (name.Namespace.Length == 0 && name.Local is "#default" or "#unnamed") name = ModeNames.Default;
        var values = new Dictionary<string, object>();
        foreach (var a in el.Attributes())
        {
            if (a.IsNamespaceDeclaration || a.Name.Namespace != XNamespace.None) continue;
            string v = a.Value.Trim();
            switch (a.Name.LocalName)
            {
                case "on-no-match": values["on-no-match"] = ParseOnNoMatch(v); break;
                case "on-multiple-match": values["on-multiple-match"] = v == "fail"; break;
                case "warning-on-no-match": case "warning-on-multiple-match": case "streamable":
                    values[a.Name.LocalName] = ModeSyntax.ParseBoolean(v) ?? false; break;
                case "typed": values["typed"] = v is "yes" or "true" or "1" or "strict"; values["typedNo"] = v is "no" or "false" or "0"; values["typedLax"] = v == "lax"; values["typedKeywordStrict"] = v == "strict"; break;
                case "visibility": values["visibility"] = v; break;
                case "use-accumulators": values["use-accumulators"] = ParseAccumulators(v, scope); break;
            }
        }
        Pending.GetOrCreateValue(cc).Add(new Raw(name, d.Precedence, values));
    }

    private static OnNoMatch ParseOnNoMatch(string v) => v switch
    {
        "shallow-copy" => OnNoMatch.ShallowCopy,
        "deep-copy" => OnNoMatch.DeepCopy,
        "shallow-skip" => OnNoMatch.ShallowSkip,
        "deep-skip" => OnNoMatch.DeepSkip,
        "fail" => OnNoMatch.Fail,
        _ => OnNoMatch.TextOnlyCopy,
    };

    /// <summary>The accumulator names as a canonical, order-independent value (<c>#all</c> alone, or the sorted expanded names).</summary>
    private static string ParseAccumulators(string v, Scope scope)
    {
        var tokens = v.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Contains("#all")) return "#all";
        var names = tokens.Select(t => ModeSyntax.ResolveEQName(t, scope, "XTSE0020")).Select(q => $"Q{{{q.Namespace}}}{q.Local}").Distinct().Order(StringComparer.Ordinal);
        return string.Join(' ', names);
    }

    /// <summary>Merges the <c>xsl:mode</c> declarations of the compilation; XTSE0545 for conflicting values at the same import precedence.</summary>
    public static ModeTable Build(CompileContext cc)
    {
        if (!Pending.TryGetValue(cc, out var raws)) return ModeTable.Empty;
        var result = new Dictionary<QName, ModeInfo>();
        foreach (var group in raws.GroupBy(r => r.Name))
        {
            object? Effective(string key)
            {
                var specifying = group.Where(r => r.Values.ContainsKey(key)).ToList();
                if (specifying.Count == 0) return null;
                int top = specifying.Max(r => r.Precedence);
                var atTop = specifying.Where(r => r.Precedence == top).Select(r => r.Values[key]).ToList();
                if (atTop.Any(v => !v.Equals(atTop[0])))
                    throw new XsltStaticException("XTSE0545", $"Conflicting {key} attributes on the xsl:mode declarations of mode '{group.Key}'");
                return atTop[0];
            }
            string accumulators = (string?)Effective("use-accumulators") ?? "";
            result[group.Key] = new ModeInfo
            {
                Declared = true,
                OnNoMatch = (OnNoMatch?)Effective("on-no-match") ?? OnNoMatch.TextOnlyCopy,
                FailOnMultipleMatch = (bool?)Effective("on-multiple-match") ?? false,
                WarnOnNoMatch = (bool?)Effective("warning-on-no-match") ?? false,
                WarnOnMultipleMatch = (bool?)Effective("warning-on-multiple-match") ?? true,
                TypedStrict = (bool?)Effective("typed") ?? false,
                TypedNo = (bool?)Effective("typedNo") ?? false,
                TypedLax = (bool?)Effective("typedLax") ?? false,
                TypedKeywordStrict = (bool?)Effective("typedKeywordStrict") ?? false,
                Streamable = (bool?)Effective("streamable") ?? false,
                Visibility = (string?)Effective("visibility"),
                UseAllAccumulators = accumulators == "#all",
                UseAccumulators = accumulators is "" or "#all" ? [] : accumulators.Split(' ').Select(ParseExpanded).ToList(),
            };
        }
        return new ModeTable(result);
    }

    private static QName ParseExpanded(string s)
    {
        int close = s.IndexOf('}');
        return new QName(s[2..close], s[(close + 1)..]);
    }
}
