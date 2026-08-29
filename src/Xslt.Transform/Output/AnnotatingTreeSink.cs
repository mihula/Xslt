using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Output;

/// <summary>
/// SC9: a <see cref="TreeSink"/> that keeps the schema type annotations it is told about (<see cref="IResultSink.ElementType"/>,
/// <see cref="IResultSink.TypedAttribute"/>). Created only by a schema-aware stylesheet, so <see cref="TreeSink"/> and <see cref="FixupSink"/>
/// carry no extra field for it and the default path allocates exactly as before.
/// </summary>
internal class AnnotatingTreeSink : TreeSink, IResultSink
{
    private ISchemaType? _elementType;
    private bool _nilled;
    private Dictionary<QName, ISchemaType>? _attributeTypes;

    public AnnotatingTreeSink(string? baseUri = null, bool standaloneRoot = false) : base(baseUri, standaloneRoot) { }

    /// <summary>True when the element about to be emitted has been given a type (valid while <c>EmitStartElement</c> runs).</summary>
    protected bool HasPendingElementType => _elementType != null;

    /// <summary>Forgets the annotations of the element about to be emitted (the final result tree strips what lies under an untyped element).</summary>
    protected void DropPendingAnnotations() { _elementType = null; _nilled = false; _attributeTypes?.Clear(); }

    public void ElementType(ISchemaType type, bool nilled) { _elementType = type; _nilled = nilled; }

    public void TypedAttribute(QName name, string value, ISchemaType type)
    {
        Attribute(name, value);
        (_attributeTypes ??= [])[name] = type;
    }

    /// <summary>Adds a free-standing typed attribute (a standalone-root sink only, before anything else).</summary>
    public void FreeTypedAttribute(QName name, string value, ISchemaType type)
    {
        FreeAttribute(name, value);
        _builder.AnnotateLastAttribute(type);
        MarkIdKind(type, attribute: true);
    }

    /// <summary>SC11b: the is-id / is-idrefs property follows from the annotation (a copy through events loses the marks the validator set).</summary>
    private void MarkIdKind(ISchemaType? type, bool attribute)
    {
        if (type?.SimpleContentType is { } sc) type = sc;
        int kind = IdKindOf(type);   // 1 = xs:ID, 2 = xs:IDREF or a list of it
        if (kind == 0) return;
        if (attribute) _builder.MarkLastAttributeIdKind(kind == 2); else _builder.MarkCurrentElementIdKind(kind == 2);
    }

    private static int IdKindOf(ISchemaType? type)
    {
        for (var t = type; t != null; t = t.BaseType)
        {
            if (t.ItemType is { } item) return IdKindOf(item) == 2 ? 2 : 0;
            if (t.Name.Namespace != "http://www.w3.org/2001/XMLSchema") continue;
            if (t.Name.Local == "ID") return 1;
            if (t.Name.Local is "IDREF" or "IDREFS") return 2;
        }
        return 0;
    }

    protected override void EmitStartElement(QName name, IReadOnlyList<(string Prefix, string Uri)> namespaces, IReadOnlyList<(QName Name, string Value)> attributes)
    {
        _builder.StartElement(name);
        foreach (var (p, u) in namespaces) _builder.Namespace(p, u);
        foreach (var (n, v) in attributes)
        {
            _builder.Attribute(n, v);
            if (_attributeTypes != null && _attributeTypes.TryGetValue(n, out var t)) { _builder.AnnotateLastAttribute(t); MarkIdKind(t, attribute: true); }
        }
        if (_elementType != null) { _builder.AnnotateCurrentElement(_elementType, _nilled); if (!_nilled) MarkIdKind(_elementType, attribute: false); }
        _elementType = null; _nilled = false; _attributeTypes?.Clear();
    }
}
