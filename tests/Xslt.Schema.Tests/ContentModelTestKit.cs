using Xslt.Schema;
using Xslt.Schema.Components;
using Xslt.Schema.ContentModels;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.Tests;

/// <summary>Programmatic schema construction for the content-model tests (the loader does not exist yet).</summary>
internal static class Cm
{
    public const string Xs = BuiltInSchemaContext.XsNamespace;
    public const int Unb = XsdParticle.Unbounded;

    public static ISchemaType Builtin(string local) =>
        BuiltInSchemaContext.Instance.TryGetType(new QName(Xs, local), out var t) ? t : throw new InvalidOperationException(local);

    public static ISchemaType Str => Builtin("string");
    public static ISchemaType Int => Builtin("int");
    public static ISchemaType AnyType => Builtin("anyType");

    public static XsdElementDecl Elem(string local, ISchemaType? type = null, string ns = "", bool global = true) =>
        new() { Name = new QName(ns, local), Type = type ?? Str, Scope = global ? DeclarationScope.Global : DeclarationScope.Local };

    public static XsdParticle P(XsdTerm term, int min = 1, int max = 1) => new() { Term = term, MinOccurs = min, MaxOccurs = max };

    public static XsdParticle E(XsdElementDecl e, int min = 1, int max = 1) => P(e, min, max);

    public static XsdParticle E(string local, int min = 1, int max = 1, ISchemaType? type = null) => P(Elem(local, type, global: false), min, max);

    public static XsdParticle Group(Compositor c, int min, int max, params XsdParticle[] kids)
    {
        var g = new XsdModelGroup { Compositor = c };
        g.Particles.AddRange(kids);
        return P(g, min, max);
    }

    public static XsdParticle Seq(params XsdParticle[] kids) => Group(Compositor.Sequence, 1, 1, kids);
    public static XsdParticle Seq(int min, int max, params XsdParticle[] kids) => Group(Compositor.Sequence, min, max, kids);
    public static XsdParticle Choice(params XsdParticle[] kids) => Group(Compositor.Choice, 1, 1, kids);
    public static XsdParticle Choice(int min, int max, params XsdParticle[] kids) => Group(Compositor.Choice, min, max, kids);
    public static XsdParticle All(params XsdParticle[] kids) => Group(Compositor.All, 1, 1, kids);

    public static XsdParticle Any(int min = 1, int max = 1, ProcessContents pc = ProcessContents.Strict, XsdWildcard? w = null) =>
        P(w ?? new XsdWildcard { ProcessContents = pc }, min, max);

    public static XsdWildcard Wild(NamespaceConstraintVariety v, ProcessContents pc = ProcessContents.Strict, params string[] ns)
    {
        var w = new XsdWildcard { Variety = v, ProcessContents = pc };
        w.Namespaces.AddRange(ns);
        return w;
    }

    public static XsdComplexType Type(string name, XsdParticle? particle, bool mixed = false, ISchemaType? baseType = null, DerivationMethod method = DerivationMethod.Restriction)
    {
        var t = new XsdComplexType
        {
            Name = new QName("", name),
            Particle = particle,
            Mixed = mixed,
            Content = particle is null && !mixed ? ComplexContentKind.Empty : mixed ? ComplexContentKind.Mixed : ComplexContentKind.ElementOnly,
            BaseType = baseType ?? AnyType,
            Derivation = method,
        };
        return t;
    }

    public static XsdComplexType SimpleContentType(string name, ISchemaType simple, ISchemaType? baseType = null, DerivationMethod method = DerivationMethod.Extension) =>
        new() { Name = new QName("", name), Content = ComplexContentKind.Simple, SimpleContentType = simple, BaseType = baseType ?? simple, Derivation = method };

    public static XsdAttributeUse Attr(string name, ISchemaType? type = null, bool required = false, string? fixedValue = null, string? defaultValue = null, bool prohibited = false, string ns = "") =>
        new()
        {
            Declaration = new XsdAttributeDecl { Name = new QName(ns, name), Type = type ?? Str, Scope = DeclarationScope.Local },
            Required = required, Fixed = fixedValue, Default = defaultValue, Prohibited = prohibited,
        };

    public static XsdSimpleType Restrict(string name, ISchemaType @base) =>
        new() { Name = new QName("", name), BaseType = @base, Variety = @base.Variety, PrimitiveType = @base.PrimitiveType, Derivation = DerivationMethod.Restriction };

    public static ContentModelFactory Factory(params XsdElementDecl[] globals)
    {
        var b = new XsdSchemaSetBuilder();
        foreach (var g in globals) b.AddElement(g);
        return new ContentModelFactory(b.Build());
    }

    /// <summary>Feeds the names to a fresh matcher; returns null when all accepted (and, if <paramref name="end"/>, the content can end), otherwise the failing description.</summary>
    public static string? Run(ContentModelFactory f, XsdComplexType type, string names, bool end = true)
    {
        var m = f.CreateMatcher();
        m.Start(type);
        foreach (var n in names.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int colon = n.IndexOf('|');
            var (ns, local) = colon < 0 ? ("", n) : (n[..colon], n[(colon + 1)..]);
            var r = m.TryAccept(local, ns);
            if (r.IsError) return "rejected " + n + " (" + r.ErrorCode + ")";
        }
        if (end && !m.CanEnd()) return "cannot end";
        return null;
    }

    public static bool Accepts(ContentModelFactory f, XsdComplexType type, string names) => Run(f, type, names) is null;

    public static IEnumerable<string> Codes(IEnumerable<ContentModelDiagnostic> d) => d.Select(x => x.Code);
}
