using Xslt.XPath.Xdm;

namespace Xslt.Transform.Output;

/// <summary>
/// Push-based receiver of constructed content. Instructions never build strings and re-parse them: they push events here.
/// Implementations: <see cref="TreeSink"/> (builds an XDM tree), <see cref="SequenceSink"/> (collects items),
/// <see cref="StringSink"/> (simple content as a string) and the serializer sink.
/// Attributes and namespaces are only legal directly after <see cref="StartElement"/> (XTDE0410 otherwise).
/// </summary>
internal interface IResultSink
{
    void StartElement(QName name);
    void Attribute(QName name, string value);
    void Namespace(string prefix, string uri);
    void EndElement();
    void Text(string value);
    void Comment(string value);
    void ProcessingInstruction(string target, string data);
    /// <summary>
    /// An item of a sequence constructor result: atomic values become text (adjacent atomic values are separated by a single
    /// space); nodes are copied into a tree-building sink, or kept as they are by <see cref="SequenceSink"/>.
    /// </summary>
    void Item(IItem item);
    /// <summary>
    /// Text whose output escaping is disabled (<c>disable-output-escaping="yes"</c>). Only a sink that writes a final result tree keeps the
    /// property; every other sink treats it as ordinary text (temporary trees and sequences ignore it).
    /// </summary>
    void RawText(string value) => Text(value);
    /// <summary>
    /// inherit-namespaces="no": the element just started (before any child) does not pass its in-scope namespaces on to its child elements.
    /// Sinks that do not build a tree keep the default (nothing to do); wrappers forward it.
    /// </summary>
    void NoInheritNamespaces() { }
    /// <summary>SC9: the element just started (before any child) carries this schema type annotation (and <c>nilled</c>). Sinks that build no annotated tree ignore it (the default); wrappers forward it.</summary>
    void ElementType(Xslt.XPath.Schema.ISchemaType type, bool nilled) { }
    /// <summary>SC9: the sink that a transparent wrapper (<c>validation="preserve"</c>) forwards to; null for every other sink. Checks of the output state look through wrappers (<see cref="NodeCopier.Unwrap"/>).</summary>
    IResultSink? Wrapped => null;
    /// <summary>SC9: an attribute with a schema type annotation; a sink that keeps no annotations adds the plain attribute.</summary>
    void TypedAttribute(QName name, string value, Xslt.XPath.Schema.ISchemaType type) => Attribute(name, value);
}
