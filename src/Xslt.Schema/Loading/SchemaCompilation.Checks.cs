using Xslt.Schema.Components;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.Loading;

internal sealed partial class SchemaCompilation
{
    /// <summary>Whole-schema structural checks that need every component defined: substitution groups, group cycles, xs:all placement, ID attributes, keyref targets.</summary>
    private void PostDefine()
    {
        // Substitution groups: inherited types, cycles, derivation of the member's type from the head's.
        foreach (var (decl, _, _) in _inheritType)
        {
            ISchemaType? t = null;
            var visited = new HashSet<XsdElementDecl> { decl };
            for (var h = decl.SubstitutionGroup; h != null && visited.Add(h); h = h.SubstitutionGroup)
                if (h.Type != null) { t = h.Type; break; }
            decl.Type = t ?? AnyType;
        }
        var inherited = _inheritType.Select(x => x.Decl).ToHashSet();
        foreach (var decl in _elementDecls)
        {
            if (decl.SubstitutionGroup is not { } head) continue;
            var visited = new HashSet<XsdElementDecl> { decl };
            bool cycle = false;
            for (var h = head; h != null; h = h.SubstitutionGroup)
                if (!visited.Add(h)) { cycle = ReferenceEquals(h, decl); break; }
            if (cycle) { ReportComponent("e-props-correct.6", SchemaDiagnosticSeverity.Error, SchemaErrors.Format("e-props-correct.6", decl.Name), decl); continue; }
            if (inherited.Contains(decl) || head.Type == null) continue;
            if (!DerivedOrMember(decl.Type, head.Type))
                ReportComponent("e-props-correct.4", SchemaDiagnosticSeverity.Error, SchemaErrors.Format("e-props-correct.4", decl.Name, head.Name), decl);
        }

        // An extension that writes no particle takes the content kind of its base; the base may have been unfinished when a nested type was defined.
        for (int pass = 0; pass < 2; pass++)
            foreach (var ct in _complexTypes)
                if (ct.Derivation == DerivationMethod.Extension && ct.Particle == null && ct.Content == ComplexContentKind.Empty
                    && ct.BaseType is { Kind: SchemaTypeKind.Complex, ContentKind: ComplexContentKind.ElementOnly or ComplexContentKind.Mixed } b)
                {
                    ct.Content = b.ContentKind;
                    ct.Mixed = ct.Content == ComplexContentKind.Mixed;
                }

        // Model group definitions: a cycle through directly contained groups.
        foreach (var d in _allDefs.Where(d => d.Kind == "group"))
        {
            var g = ((XsdGroupDefinition)d.Component).Group;
            if (Reaches(g, g, [])) Report("mg-props-correct.2", d.Doc, d.El, d.Name.Local);
        }

        // xs:all only as the whole content model.
        foreach (var ct in _complexTypes)
        {
            if (ct.Particle is not { } p) continue;
            if (p.Term is XsdModelGroup { Compositor: Compositor.All } top)
            {
                if (p.MaxOccurs != 1 || p.MinOccurs > 1) Flag(p);
                WalkAll(top, []);
            }
            else if (p.Term is XsdModelGroup m) WalkAll(m, []);
        }
        foreach (var d in _allDefs.Where(d => d.Kind == "group"))
            WalkAll(((XsdGroupDefinition)d.Component).Group, []);

        // At most one attribute of type ID.
        foreach (var (label, uses, kind, owner) in _idChecks)
            if (uses.Count(u => !u.Prohibited && IsIdType(u.Declaration.Type)) > 1)
                ReportComponent(kind == "ct" ? "ct-props-correct.5" : "ag-props-correct.3", SchemaDiagnosticSeverity.Error,
                    SchemaErrors.Format(kind == "ct" ? "ct-props-correct.5" : "ag-props-correct.3", label), owner);

        // keyref targets.
        foreach (var kr in _keyrefs)
        {
            if (string.IsNullOrEmpty(kr.ReferName.Local)) continue;
            if (!_constraints.TryGetValue(kr.ReferName, out var target))
            {
                ReportComponent("src-resolve", SchemaDiagnosticSeverity.Error, SchemaErrors.Format("src-resolve", kr.ReferName), kr);
                continue;
            }
            kr.Refer = target;
            if (target.Category == IdentityConstraintCategory.KeyRef)
                ReportComponent("c-props-correct.2", SchemaDiagnosticSeverity.Error, SchemaErrors.Format("c-props-correct.2", kr.Name, target.Name), kr);
            else if (target.Fields.Count != kr.Fields.Count)
                ReportComponent("c-props-correct.1", SchemaDiagnosticSeverity.Error, SchemaErrors.Format("c-props-correct.1", kr.Name, kr.Fields.Count, target.Name, target.Fields.Count), kr);
        }

        void Flag(XsdParticle p) => ReportComponent("cos-all-limited.1.2", SchemaDiagnosticSeverity.Error, SchemaErrors.Format("cos-all-limited.1.2"), p);
        void WalkAll(XsdModelGroup g, HashSet<XsdModelGroup> seen)
        {
            if (!seen.Add(g)) return;
            foreach (var p in g.Particles)
                if (p.Term is XsdModelGroup m)
                {
                    if (m.Compositor == Compositor.All) Flag(p);
                    WalkAll(m, seen);
                }
        }
    }

    private static bool Reaches(XsdModelGroup from, XsdModelGroup target, HashSet<XsdModelGroup> seen)
    {
        foreach (var p in from.Particles)
            if (p.Term is XsdModelGroup m)
            {
                if (ReferenceEquals(m, target)) return true;
                if (seen.Add(m) && Reaches(m, target, seen)) return true;
            }
        return false;
    }

    private static bool Derived(ISchemaType t, ISchemaType ancestor) => t.IsDerivedFrom(ancestor);

    private static bool DerivedOrMember(ISchemaType t, ISchemaType head)
    {
        if (Derived(t, head)) return true;
        if (head.Variety == SimpleTypeVariety.Union) return head.MemberTypes.Any(m => DerivedOrMember(t, m));
        return false;
    }

    private static bool CanValidate(ISchemaType t) => t switch
    {
        XsdSimpleType s => s.Validator != null && s.Variety != SimpleTypeVariety.None && !(s.Variety == SimpleTypeVariety.Atomic && s.PrimitiveType is XsType.QName),
        BuiltInSchemaType b => b.PrimitiveType is { } p && p is not XsType.QName,
        _ => false,
    };

    /// <summary>Default and fixed values must be valid for the type (a-props-correct.2, e-props-correct.2); only checked once a simple-type validator exists for the type, so the loader works without SC2.</summary>
    private void CheckValueConstraints()
    {
        foreach (var a in _attributeDecls)
        {
            if (a.Type == null) continue;
            string? v = a.Fixed ?? a.Default;
            if (v == null) continue;
            if (IsIdType(a.Type)) { ReportComponent("a-props-correct.3", SchemaDiagnosticSeverity.Error, SchemaErrors.Format("a-props-correct.3", a.Name), a); continue; }
            if (CanValidate(a.Type) && !a.Type.TryValidate(v, null, out _, out _))
                ReportComponent("a-props-correct.2", SchemaDiagnosticSeverity.Error, SchemaErrors.Format("a-props-correct.2", a.Name, v), a);
        }
        foreach (var e in _elementDecls)
        {
            string? v = e.Fixed ?? e.Default;
            if (v == null || e.Type == null) continue;
            var t = e.Type is XsdComplexType { Content: ComplexContentKind.Simple } ct ? ct.SimpleContentType : e.Type;
            if (t != null && t.Kind == SchemaTypeKind.Simple && CanValidate(t) && !t.TryValidate(v, null, out _, out _))
                ReportComponent("e-props-correct.2", SchemaDiagnosticSeverity.Error, SchemaErrors.Format("e-props-correct.2", e.Name, v), e);
        }
    }
}
