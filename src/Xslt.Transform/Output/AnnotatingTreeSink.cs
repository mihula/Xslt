using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Output;

/// <summary>
/// SC9: a <see cref="TreeSink"/> that keeps the schema type annotations it is told about (<see cref="IResultSink.ElementType"/>,
/// <see cref="IResultSink.TypedAttribute"/>). Created only by a schema-aware stylesheet, so <see cref="TreeSink"/> and <see cref="FixupSink"/>
/// carry no extra field for it and the default path allocates exactly as before.
/// </summary>
internal sealed class AnnotatingTreeSink : TreeSink, IResultSink
{
    private ISchemaType? _elementType;
    private bool _nilled;
    private Dictionary<QName, ISchemaType>? _attributeTypes;

    public AnnotatingTreeSink(string? baseUri = null, bool standaloneRoot = false) : base(baseUri, standaloneRoot) { }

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
    }

    protected override void EmitStartElement(QName name, IReadOnlyList<(string Prefix, string Uri)> namespaces, IReadOnlyList<(QName Name, string Value)> attributes)
    {
        _builder.StartElement(name);
        foreach (var (p, u) in namespaces) _builder.Namespace(p, u);
        foreach (var (n, v) in attributes)
        {
            _builder.Attribute(n, v);
            if (_attributeTypes != null && _attributeTypes.TryGetValue(n, out var t)) _builder.AnnotateLastAttribute(t);
        }
        if (_elementType != null) _builder.AnnotateCurrentElement(_elementType, _nilled);
        _elementType = null; _nilled = false; _attributeTypes?.Clear();
    }
}
