using System.Collections.Concurrent;
using Xslt.Schema.Components;

namespace Xslt.Schema.ContentModels;

/// <summary>
/// Compiles and caches the content models of the complex types of a schema set and creates matchers over them. Thread-safe; the types must not be modified
/// after their model was requested. The schema set (optional) provides the substitution groups: a leaf for a global element declaration also accepts the non-abstract
/// members of its group.
/// </summary>
internal sealed class ContentModelFactory
{
    private readonly ConcurrentDictionary<XsdComplexType, CompiledContentModel> _models = new(ReferenceEqualityComparer.Instance);
    private readonly ConcurrentDictionary<XsdComplexType, IReadOnlyList<ContentModelDiagnostic>> _checks = new(ReferenceEqualityComparer.Instance);
    private readonly Lazy<Dictionary<XsdElementDecl, XsdElementDecl[]>> _members;

    public ContentModelFactory(XsdSchemaSet? schema = null) : this(schema?.Elements ?? []) { }

    /// <summary>Uses the given global element declarations as the universe of substitution group members.</summary>
    public ContentModelFactory(IEnumerable<XsdElementDecl> globalElements)
    {
        var elements = globalElements.ToArray();
        _members = new(() => BuildSubstitutionIndex(elements));
    }

    public CompiledContentModel GetModel(XsdComplexType type) => _models.GetOrAdd(type, t => ContentModelCompiler.Compile(t, this));

    public ContentModelMatcher CreateMatcher() => new(this);

    /// <summary>
    /// Schema-component checks of the content model of <paramref name="type"/>: compile errors, <c>xs:all</c> limits, Element Declarations Consistent and
    /// Unique Particle Attribution. Cached per type.
    /// </summary>
    public IReadOnlyList<ContentModelDiagnostic> CheckContentModel(XsdComplexType type) => _checks.GetOrAdd(type, t =>
    {
        var model = GetModel(t);
        var result = new List<ContentModelDiagnostic>(model.BuildDiagnostics);
        ContentModelAnalyzer.CheckElementConsistent(model, result);
        ContentModelAnalyzer.CheckUniqueParticleAttribution(model, this, result);
        return result;
    });

    /// <summary>The substitution group members (transitive, abstract ones included, the head excluded) that may substitute for <paramref name="head"/>.</summary>
    public IReadOnlyList<XsdElementDecl> SubstitutionMembers(XsdElementDecl head) =>
        _members.Value.TryGetValue(head, out var m) ? m : [];

    private static Dictionary<XsdElementDecl, XsdElementDecl[]> BuildSubstitutionIndex(XsdElementDecl[] elements)
    {
        var byHead = new Dictionary<XsdElementDecl, List<XsdElementDecl>>(ReferenceEqualityComparer.Instance);
        var byName = elements.GroupBy(e => e.Name).ToDictionary(g => g.Key, g => g.First());
        foreach (var e in elements)
        {
            var seen = new HashSet<XsdElementDecl>(ReferenceEqualityComparer.Instance) { e };
            for (var h = e.SubstitutionGroup; h != null && seen.Add(h); h = h.SubstitutionGroup)
            {
                // The head instance may be a different object with the same name than the one the particle refers to: index the canonical global one.
                var key = byName.TryGetValue(h.Name, out var canon) ? canon : h;
                if (!TypeDerivation.IsSubstitutionAllowed(e, h)) continue;
                if (!byHead.TryGetValue(key, out var list)) byHead[key] = list = [];
                if (!list.Contains(e)) list.Add(e);
            }
        }
        return byHead.ToDictionary(kv => kv.Key, kv => kv.Value.ToArray(), (IEqualityComparer<XsdElementDecl>)ReferenceEqualityComparer.Instance);
    }
}
