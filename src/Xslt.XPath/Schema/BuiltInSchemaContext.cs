using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Schema;

/// <summary>
/// The schema context of untyped processing: only the built-in types (the <see cref="XsType"/> tables plus xs:anyType, xs:untyped,
/// xs:anySimpleType and xs:anyAtomicType) and no element or attribute declarations. It is the default of <see cref="StaticContext.Schema"/>
/// so the context is never null. Instances are immutable and thread-safe.
/// </summary>
public sealed class BuiltInSchemaContext : ISchemaContext
{
    public const string XsNamespace = "http://www.w3.org/2001/XMLSchema";

    private static readonly string[] PrimitiveNames =
    [
        "string", "boolean", "decimal", "float", "double", "duration", "dateTime", "time", "date", "gYearMonth", "gYear", "gMonthDay",
        "gDay", "gMonth", "hexBinary", "base64Binary", "anyURI", "QName", "untypedAtomic", "integer", "yearMonthDuration", "dayTimeDuration",
    ];

    public static BuiltInSchemaContext Instance { get; } = new();

    private readonly Dictionary<string, BuiltInSchemaType> _byLocal = new(StringComparer.Ordinal);
    private readonly Dictionary<XsType, BuiltInSchemaType> _byTag = [];

    public BuiltInSchemaType AnyType { get; }
    public BuiltInSchemaType Untyped { get; }
    public BuiltInSchemaType AnySimpleType { get; }
    public BuiltInSchemaType AnyAtomicType { get; }

    private BuiltInSchemaContext()
    {
        AnyType = Add(new BuiltInSchemaType("anyType", null, SchemaTypeKind.Complex, null, ComplexContentKind.Mixed, true));
        Untyped = Add(new BuiltInSchemaType("untyped", AnyType, SchemaTypeKind.Complex, null, ComplexContentKind.Mixed, false));
        AnySimpleType = Add(new BuiltInSchemaType("anySimpleType", AnyType, SchemaTypeKind.Simple, null, ComplexContentKind.NotApplicable, true));
        AnyAtomicType = Add(new BuiltInSchemaType("anyAtomicType", AnySimpleType, SchemaTypeKind.Simple, null, ComplexContentKind.NotApplicable, true));
        // Immediate base of every built-in atomic type; types missing here derive from xs:anyAtomicType (primitives and xs:untypedAtomic).
        var baseOf = new Dictionary<string, string>
        {
            ["integer"] = "decimal", ["nonPositiveInteger"] = "integer", ["negativeInteger"] = "nonPositiveInteger",
            ["long"] = "integer", ["int"] = "long", ["short"] = "int", ["byte"] = "short",
            ["nonNegativeInteger"] = "integer", ["positiveInteger"] = "nonNegativeInteger",
            ["unsignedLong"] = "nonNegativeInteger", ["unsignedInt"] = "unsignedLong", ["unsignedShort"] = "unsignedInt", ["unsignedByte"] = "unsignedShort",
            ["normalizedString"] = "string", ["token"] = "normalizedString", ["language"] = "token", ["NMTOKEN"] = "token",
            ["Name"] = "token", ["NCName"] = "Name", ["ID"] = "NCName", ["IDREF"] = "NCName", ["ENTITY"] = "NCName",
            ["yearMonthDuration"] = "duration", ["dayTimeDuration"] = "duration",
        };
        var all = new List<(string Local, XsType Tag)>();
        foreach (var local in PrimitiveNames) if (AtomicTypes.TryResolve(new QName(XsNamespace, local), out var t)) all.Add((local, t));
        foreach (var (local, t) in AtomicTypes.ExtraTypeNames) all.Add((local, t));
        // Insert in dependency order: a base is always added before its derived types.
        var pending = new List<(string Local, XsType Tag)>(all);
        while (pending.Count > 0)
        {
            int before = pending.Count;
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                var (local, tag) = pending[i];
                BuiltInSchemaType? parent;
                if (baseOf.TryGetValue(local, out var b)) { if (!_byLocal.TryGetValue(b, out parent)) continue; }
                else parent = AnyAtomicType;
                var ty = Add(new BuiltInSchemaType(local, parent, SchemaTypeKind.Simple, tag, ComplexContentKind.NotApplicable, false));
                _byTag[tag] = ty;
                pending.RemoveAt(i);
            }
            if (pending.Count == before) throw new InvalidOperationException("Built-in type table has a missing base");
        }
    }

    private BuiltInSchemaType Add(BuiltInSchemaType t) { _byLocal[t.Name.Local] = t; return t; }

    /// <summary>The built-in type for an atomic type tag (xs:untypedAtomic for <see cref="XsType.UntypedAtomic"/>).</summary>
    public ISchemaType Of(XsType tag) => _byTag[tag];

    public bool IsSchemaAware => false;

    public bool TryGetType(QName name, out ISchemaType type)
    {
        if (name.Namespace == XsNamespace && _byLocal.TryGetValue(name.Local, out var t)) { type = t; return true; }
        type = null!;
        return false;
    }

    public bool TryGetElement(QName name, out ISchemaElementDecl declaration) { declaration = null!; return false; }
    public bool TryGetAttribute(QName name, out ISchemaAttributeDecl declaration) { declaration = null!; return false; }
}

/// <summary>A built-in simple or complex type of the XML Schema namespace. Values are validated by the existing cast code (<see cref="Atomics.TryCast"/>).</summary>
public sealed class BuiltInSchemaType : ISchemaType
{
    private readonly XsType? _tag;

    internal BuiltInSchemaType(string local, ISchemaType? baseType, SchemaTypeKind kind, XsType? tag, ComplexContentKind content, bool isAbstract)
    {
        Name = new QName(BuiltInSchemaContext.XsNamespace, local, "xs");
        BaseType = baseType; Kind = kind; _tag = tag; ContentKind = content; IsAbstract = isAbstract;
    }

    public QName Name { get; }
    public SchemaTypeKind Kind { get; }
    public SimpleTypeVariety Variety => Kind == SchemaTypeKind.Complex ? SimpleTypeVariety.None : _tag != null ? SimpleTypeVariety.Atomic : SimpleTypeVariety.None;
    public ComplexContentKind ContentKind { get; }
    public ISchemaType? BaseType { get; }
    public XsType? PrimitiveType => _tag;
    public ISchemaType? ItemType => null;
    public IReadOnlyList<ISchemaType> MemberTypes => [];
    public bool IsAbstract { get; }

    public bool TryValidate(string lexical, Func<string, string?>? prefixResolver, out IAtomicValue[] values, out string? error)
    {
        values = [];
        error = null;
        if (_tag is not { } tag) { error = $"{Name} has no lexical space"; return false; }
        // xs:QName needs the in-scope namespaces, which a plain cast cannot see.
        if (tag == XsType.QName) { error = "xs:QName needs a namespace context"; return false; }
        if (Atomics.TryCast(new XsUntypedAtomic(lexical), tag, out var v) && v != null) { values = [v]; return true; }
        error = $"'{lexical}' is not a valid {Name}";
        return false;
    }

    public override string ToString() => Name.ToString();
}
