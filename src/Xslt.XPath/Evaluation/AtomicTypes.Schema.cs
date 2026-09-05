using Xslt.XPath.Ast;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Evaluation;

/// <summary>
/// Schema-aware parts of type matching (XPath 3.1 sections 2.5.5, 2.5.6.1): annotated nodes against <c>element(N, T)</c>, <c>schema-element(N)</c>
/// and friends, and annotated atomic values against user-defined types. Everything here is reached only for annotated trees, user-defined type
/// names or the schema kind tests; the untyped paths of <see cref="AtomicTypes.MatchesKind(INode, in NodeTest)"/> do not enter it.
/// </summary>
internal static partial class AtomicTypes
{
    private static ISchemaContext Context(ISchemaContext? schema) => schema ?? BuiltInSchemaContext.Instance;

    /// <summary>True when matching this node test can depend on the schema context (so a caller that evaluates many nodes reads the context once per step).</summary>
    public static bool UsesSchema(in NodeTest t) =>
        t.Kind is NodeTestKind.SchemaElement or NodeTestKind.SchemaAttribute
        || (t.Kind is NodeTestKind.Element or NodeTestKind.Attribute && t.TypeName != null)
        || (t.Kind == NodeTestKind.Document && t.ContentTest is { } inner && UsesSchema(inner));

    /// <summary>The type annotation of a node: the annotation of an <see cref="XdmNode"/> of a validated tree, or null when it is untyped (xs:untyped / xs:untypedAtomic).</summary>
    internal static ISchemaType? AnnotationOf(INode n) => n is XdmNode { Document.Annotations: not null } xn ? xn.TypeAnnotation : null;

    /// <summary><c>element(N, T)</c> / <c>attribute(N, T)</c> on a node: annotated nodes compare their type through the derivation chain; untyped nodes keep the built-in rule.</summary>
    private static bool NodeTypeAllows(INode n, in NodeTest t, bool attribute, ISchemaContext? schema)
    {
        if (t.TypeName is not { } tn) return true;
        var actual = AnnotationOf(n);
        if (actual == null) return TypeAllows(t, attribute);
        var ctx = Context(schema);
        if (IsNumericUnion(tn))   // xs:numeric: the union of xs:double, xs:float and xs:decimal
        {
            bool numeric = false;
            foreach (var m in new[] { XsType.Double, XsType.Float, XsType.Decimal })
                if (ctx.TryGetType(new QName(XsNamespace, m == XsType.Double ? "double" : m == XsType.Float ? "float" : "decimal"), out var mt) && ctx.IsDerived(actual, mt)) { numeric = true; break; }
            if (!numeric) return false;
        }
        else
        {
            if (!ctx.TryGetType(tn, out var wanted)) return false;
            if (!ctx.IsDerived(actual, wanted) && !IsAtomicMemberOf(actual, wanted, ctx)) return false;
        }
        // element(N, T) without '?' does not match a nilled element.
        return attribute || t.TypeNillable || n is not XdmNode { IsNilled: true };
    }

    /// <summary>XPath 3.0: a node annotated with an atomic type that is a member type of the union <paramref name="union"/> (or of a union nested in it) matches the union in an element or attribute test. List member types do not count.</summary>
    private static bool IsAtomicMemberOf(ISchemaType actual, ISchemaType union, ISchemaContext ctx)
    {
        if (union.Variety != SimpleTypeVariety.Union) return false;
        foreach (var m in union.MemberTypes)
            if (m.Variety == SimpleTypeVariety.Union ? IsAtomicMemberOf(actual, m, ctx) : m.Variety == SimpleTypeVariety.Atomic && ctx.IsDerived(actual, m)) return true;
        return false;
    }

    /// <summary><c>schema-element(N)</c> / <c>schema-attribute(N)</c> (XPath 3.1 section 2.5.5.3): the name is N or (elements) a member of N's substitution group, and the annotation derives from the declared type.</summary>
    private static bool SchemaDeclarationMatches(INode n, in NodeTest t, ISchemaContext? schema)
    {
        var ctx = Context(schema);
        if (t.Kind == NodeTestKind.SchemaAttribute)
        {
            if (n.Kind != NodeKind.Attribute || n.Name != t.Name || !ctx.TryGetAttribute(t.Name, out var attributeDecl)) return false;
            return ctx.IsDerived(AnnotationOf(n) ?? BuiltInSchemaContext.Instance.Of(XsType.UntypedAtomic), attributeDecl.Type);
        }
        if (n.Kind != NodeKind.Element || !ctx.TryGetElement(t.Name, out var head)) return false;
        var declared = head;
        if (n.Name != t.Name)
        {
            // a member of the substitution group of N: the annotation is compared with the type declared for the member itself (W3C validation-1001)
            if (!ctx.TryGetElement(n.Name, out var member) || !member.IsSubstitutableFor(head)) return false;
            declared = member;
        }
        var actual = AnnotationOf(n) ?? BuiltInSchemaContext.Instance.Untyped;
        if (!ctx.IsDerived(actual, declared.Type)) return false;
        return head.Nillable || n is not XdmNode { IsNilled: true };
    }

    // ---------------------------------------------------------------- atomic values and user-defined types

    /// <summary>The schema type of an atomic value: its label, or the built-in type of its tag.</summary>
    public static ISchemaType? EffectiveType(IAtomicValue v) =>
        XsAnnotated.AnnotationOf(v) ?? (BuiltInSchemaContext.Instance.TryOf(v.Type, out var t) ? t : null);

    /// <summary>Is the value an instance of a user-defined (or schema-defined) atomic or union type? A union matches when any member does; a list type has no atomic instances.</summary>
    public static bool IsInstanceOfSchemaType(IAtomicValue v, ISchemaType type, ISchemaContext schema)
    {
        var actual = EffectiveType(v);
        return actual != null && TypeMatches(actual, type, schema);
    }

    private static bool TypeMatches(ISchemaType actual, ISchemaType type, ISchemaContext schema)
    {
        if (schema.IsDerived(actual, type)) return true;
        if (type.Variety == SimpleTypeVariety.Union)
            foreach (var m in type.MemberTypes)
                if (TypeMatches(actual, m, schema)) return true;
        return false;
    }

    /// <summary>True for a user union type that restricts another union type or has a list type among its (transitive) members: it cannot be an item type (XPST0051).</summary>
    internal static bool IsUnsupportedUnion(ISchemaType type)
    {
        if (type.Variety != SimpleTypeVariety.Union) return false;
        if (type.BaseType is { Variety: SimpleTypeVariety.Union }) return true;
        foreach (var m in type.MemberTypes)
            if (m.Variety == SimpleTypeVariety.List || IsUnsupportedUnion(m)) return true;
        return false;
    }

    /// <summary>A labelled value against a built-in atomic type: its label must derive from the built-in type (the underlying value's own tag is not enough for types between the two).</summary>
    public static bool AnnotatedIsInstance(XsAnnotated a, XsType target) =>
        BuiltInSchemaContext.Instance.TryOf(target, out var t) && a.Annotation.IsDerivedFrom(t);

    /// <summary>True when the type is xs:NOTATION or derives from it (the built-in is not a <see cref="BuiltInSchemaContext"/> type: it is recognised by name).</summary>
    public static bool DerivesFromNotation(ISchemaType type)
    {
        for (var t = type; t != null; t = t.BaseType)
            if (t.Name.Namespace == XsNamespace && t.Name.Local == "NOTATION") return true;
        return false;
    }

    /// <summary>True when <paramref name="type"/> can be named as an item type in <c>instance of</c>, <c>treat as</c>, <c>as</c>: a simple atomic or union type (never a list or complex type).</summary>
    public static bool IsAtomicOrUnionType(ISchemaType type) =>
        type.Kind == SchemaTypeKind.Simple && (type.Variety is SimpleTypeVariety.Union || (type.Variety == SimpleTypeVariety.Atomic && type.PrimitiveType != null) || type.Name.Local == "anyAtomicType");

    /// <summary>
    /// <c>t</c> as an item type that this schema context resolves to a user-defined type, or null: built-in names are never looked up here
    /// (they are decided by <see cref="TryResolve"/>), so the untyped paths are unaffected.
    /// </summary>
    public static bool TryResolveSchemaType(QName name, ISchemaContext? schema, out ISchemaType type)
    {
        type = null!;
        return schema is { IsSchemaAware: true } && name.Namespace != XsNamespace && schema.TryGetType(name, out type);
    }

    /// <summary>A value labelled with a schema type derived from xs:NOTATION (the built-in type itself is abstract and has no unlabelled instances).</summary>
    public static bool IsNotationInstance(IAtomicValue v)
    {
        if (v is not XsAnnotated a) return false;
        for (var t = a.Annotation; t != null; t = t.BaseType)
            if (t.Name.Namespace == XsNamespace && t.Name.Local == "NOTATION") return true;
        return false;
    }

    /// <summary>Subtype test between two atomic or union type names, for function-signature subtyping with schema types.</summary>
    public static bool SchemaTypeSubtype(QName a, QName b, ISchemaContext? schema)
    {
        if (schema is not { IsSchemaAware: true } || !schema.TryGetType(a, out var ta) || !schema.TryGetType(b, out var tb)) return false;
        return TypeMatches(ta, tb, schema);
    }
}
