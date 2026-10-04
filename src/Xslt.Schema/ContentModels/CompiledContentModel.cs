using Xslt.Schema.Components;
using Xslt.XPath.Schema;

namespace Xslt.Schema.ContentModels;

/// <summary>Node of the compiled particle tree. Immutable after compilation; <see cref="Max"/> is <see cref="int.MaxValue"/> for unbounded.</summary>
internal abstract class CNode
{
    public int Id;
    public int Min = 1;
    public int Max = 1;
    /// <summary>The particle can match the empty sequence (minOccurs 0, or its body is emptiable).</summary>
    public bool Nullable;
}

/// <summary>An element declaration (with the non-abstract members of its substitution group) or a wildcard.</summary>
internal sealed class LeafNode : CNode
{
    public XsdElementDecl? Decl;
    public XsdElementDecl[] Members = [];
    public XsdWildcard? Wildcard;
}

internal sealed class GroupNode : CNode
{
    public Compositor Kind;
    public CNode[] Children = [];
    public bool BodyNullable;
}

/// <summary>
/// The content model of one complex type compiled for matching: the particle tree with occurrence counters (no unfolding, so
/// <c>maxOccurs="1000000"</c> costs nothing). Create through <see cref="ContentModelFactory.GetModel"/>; immutable and thread-safe, shared by all matchers.
/// </summary>
internal sealed class CompiledContentModel
{
    internal CompiledContentModel(XsdComplexType type, CNode? root, int nodeCount, List<ContentModelDiagnostic> diagnostics)
    {
        Type = type; Root = root; NodeCount = nodeCount; BuildDiagnostics = diagnostics;
    }

    public XsdComplexType Type { get; }
    internal CNode? Root { get; }
    internal int NodeCount { get; }
    /// <summary>Violations found while compiling (circular groups, misplaced <c>xs:all</c>, bad occurrence ranges).</summary>
    public IReadOnlyList<ContentModelDiagnostic> BuildDiagnostics { get; }
    public ComplexContentKind ContentKind => Type.Content;
    /// <summary>Character data is allowed between the children (mixed content) or is the whole content (simple content).</summary>
    public bool AllowsText => Type.Content is ComplexContentKind.Mixed or ComplexContentKind.Simple;
    /// <summary>The type has no element particle (empty, simple, or mixed/element-only with no particle).</summary>
    public bool HasNoElements => Root is null;
    /// <summary>The content model accepts the empty element sequence.</summary>
    public bool IsEmptiable => Root is null || Root.Nullable;
}

internal static class ContentModelCompiler
{
    public static CompiledContentModel Compile(XsdComplexType type, ContentModelFactory factory)
    {
        var diags = new List<ContentModelDiagnostic>();
        CNode? root = null;
        int id = 0;
        if (type.Content is ComplexContentKind.ElementOnly or ComplexContentKind.Mixed && type.Particle is { } p)
            root = CompileParticle(p, true, factory, diags, new HashSet<XsdModelGroup>(ReferenceEqualityComparer.Instance), ref id, type);
        return new CompiledContentModel(type, root, id, diags);
    }

    private static CNode? CompileParticle(XsdParticle p, bool isRoot, ContentModelFactory f, List<ContentModelDiagnostic> diags, HashSet<XsdModelGroup> stack, ref int id, XsdComplexType owner)
    {
        if (p.MaxOccurs == 0) return null;                     // such a particle is dropped (3.9.2)
        int min = p.MinOccurs;
        int max = p.MaxOccurs == XsdParticle.Unbounded ? int.MaxValue : p.MaxOccurs;
        if (min < 0 || (p.MaxOccurs < 0 && p.MaxOccurs != XsdParticle.Unbounded))
        {
            diags.Add(new(ContentModelCodes.ParticleProps, "Negative occurrence bound", p));
            min = Math.Max(min, 0);
            if (max < 0) max = int.MaxValue;
        }
        if (min > max)
        {
            diags.Add(new(ContentModelCodes.ParticleProps + ".2.1", $"minOccurs {min} is greater than maxOccurs {max}", p));
            max = min;
        }
        switch (p.Term)
        {
            case XsdElementDecl e:
            {
                var members = e.Scope == DeclarationScope.Global ? f.SubstitutionMembers(e) : [];
                return new LeafNode { Id = id++, Min = min, Max = max, Decl = e, Members = members.Where(m => !m.Abstract).ToArray(), Nullable = min == 0 };
            }
            case XsdWildcard w:
                return new LeafNode { Id = id++, Min = min, Max = max, Wildcard = w, Nullable = min == 0 };
            case XsdModelGroup g:
            {
                if (!stack.Add(g))
                {
                    diags.Add(new(ContentModelCodes.GroupCircular, "A model group refers to itself", g));
                    return null;
                }
                var node = new GroupNode { Id = id++, Kind = g.Compositor, Min = min, Max = max };
                if (g.Compositor == Compositor.All)
                {
                    if (!isRoot) diags.Add(new(ContentModelCodes.AllLimitedPlacement, "xs:all is only allowed as the whole content model of a complex type", g));
                    else if (min > 1 || max != 1) diags.Add(new(ContentModelCodes.AllLimitedPlacement, "The particle of xs:all must have minOccurs 0 or 1 and maxOccurs 1", p));
                }
                var children = new List<CNode>(g.Particles.Count);
                foreach (var cp in g.Particles)
                {
                    var c = CompileParticle(cp, false, f, diags, stack, ref id, owner);
                    if (c is null) continue;
                    if (g.Compositor == Compositor.All && !(c is LeafNode { Decl: not null } && c.Max <= 1))
                    {
                        diags.Add(new(ContentModelCodes.AllLimitedChildren, "Particles of xs:all must be element declarations with maxOccurs 0 or 1", cp));
                        continue;
                    }
                    children.Add(c);
                }
                stack.Remove(g);
                node.Children = children.ToArray();
                node.BodyNullable = g.Compositor switch
                {
                    Compositor.Choice => node.Children.Any(c => c.Nullable),
                    _ => node.Children.All(c => c.Nullable),
                };
                node.Nullable = min == 0 || node.BodyNullable;
                return node;
            }
            default:
                diags.Add(new(ContentModelCodes.ParticleProps, "Particle without a term", p));
                return null;
        }
    }
}
