using Xslt.XPath.Xdm;

namespace Xslt.Transform.Modes;

/// <summary>What a mode does with a node that no template rule matches (the built-in template rule family, XSLT 3.0 section 6.7).</summary>
internal enum OnNoMatch { TextOnlyCopy, ShallowCopy, DeepCopy, ShallowSkip, DeepSkip, Fail }

/// <summary>The effective properties of one mode, merged from its <c>xsl:mode</c> declarations; a mode that was never declared has <see cref="Default"/>.</summary>
internal sealed class ModeInfo
{
    public static readonly ModeInfo Default = new();

    public OnNoMatch OnNoMatch { get; init; } = OnNoMatch.TextOnlyCopy;
    /// <summary><c>on-multiple-match="fail"</c>: two matching rules of equal rank are XTRE0540.</summary>
    public bool FailOnMultipleMatch { get; init; }
    public bool WarnOnNoMatch { get; init; }
    public bool WarnOnMultipleMatch { get; init; } = true;
    /// <summary><c>typed="yes"</c> or <c>"strict"</c>: every node must be typed, which no node of this processor is (XTTE3100).</summary>
    public bool TypedStrict { get; init; }
    /// <summary><c>typed="no"</c>: selecting an annotated element or attribute is XTTE3110 (only reachable with a schema-aware stylesheet).</summary>
    public bool TypedNo { get; init; }
    /// <summary><c>typed="lax"</c>: with a schema set, untyped elements and attributes are XTTE3100 as for strict (no XTSE3105 check of the patterns).</summary>
    public bool TypedLax { get; init; }
    /// <summary>The value is literally <c>strict</c> (not <c>yes</c>): the patterns are checked for XTSE3105.</summary>
    public bool TypedKeywordStrict { get; init; }
    /// <summary><c>typed="no"</c> or <c>"lax"</c>: the mode needs the extra check of <c>TemplateExecution</c> (a single flag test per selected node on the default path).</summary>
    public bool TypedCheck => TypedNo || TypedLax;
    /// <summary>The declared visibility, or null when none was declared (a mode that was declared <c>private</c> cannot be the initial mode).</summary>
    public string? Visibility { get; init; }
    public bool Streamable { get; init; }
    /// <summary>The accumulators the mode applies to its nodes (registration only until work package S5a); <c>#all</c> is <see cref="UseAllAccumulators"/>.</summary>
    public IReadOnlyList<QName> UseAccumulators { get; init; } = [];
    public bool UseAllAccumulators { get; init; }
    /// <summary>True when an <c>xsl:mode</c> declaration names this mode (it exists even without template rules).</summary>
    public bool Declared { get; init; }
}

/// <summary>The modes of a stylesheet that have an <c>xsl:mode</c> declaration, by name (the unnamed mode is <see cref="Templates.ModeNames.Default"/>).</summary>
internal sealed class ModeTable(Dictionary<QName, ModeInfo> modes)
{
    public static readonly ModeTable Empty = new([]);

    public ModeInfo Get(QName mode) => modes.TryGetValue(mode, out var m) ? m : ModeInfo.Default;

    public bool Declares(QName mode) => modes.ContainsKey(mode);

    public IReadOnlyCollection<QName> Names => modes.Keys;

    /// <summary>S6: this table plus the modes that a package acquired from a used package (a mode declared here keeps its own declaration).</summary>
    public ModeTable WithInherited(IReadOnlyDictionary<QName, ModeInfo> inherited)
    {
        if (inherited.Count == 0) return this;
        var merged = new Dictionary<QName, ModeInfo>(modes);
        foreach (var (name, info) in inherited) merged.TryAdd(name, info);
        return new ModeTable(merged);
    }
}
