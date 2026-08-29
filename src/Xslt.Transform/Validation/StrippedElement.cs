using Xslt.Transform.Instructions;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Validation;

/// <summary>
/// SC11a: an element constructor (xsl:element, literal result element) whose effective validation is strip, in a schema-aware compilation. The new element
/// is xs:untyped and so is everything its content constructs (XSLT 3.0 section 5.7.1: the nodes of the content are copied with the validation of the
/// constructing instruction), so an <c>xsl:attribute type=</c> or a typed child created inside it loses its annotation. Never created for a
/// stylesheet without schemas.
/// </summary>
internal sealed class StrippedElement(Instruction inner) : Instruction
{
    public override void Execute(ExecContext ctx, IResultSink output) => inner.Execute(ctx, new StrippingSink(output));

    private sealed class StrippingSink(IResultSink target) : IResultSink
    {
        IResultSink? IResultSink.Wrapped => target;
        public void StartElement(QName name) => target.StartElement(name);
        public void Attribute(QName name, string value) => target.Attribute(name, value);
        public void Namespace(string prefix, string uri) => target.Namespace(prefix, uri);
        public void EndElement() => target.EndElement();
        public void Text(string value) => target.Text(value);
        public void Comment(string value) => target.Comment(value);
        public void ProcessingInstruction(string pitarget, string data) => target.ProcessingInstruction(pitarget, data);
        public void Item(IItem item) => target.Item(item);
        public void RawText(string value) => target.RawText(value);
        public void NoInheritNamespaces() => target.NoInheritNamespaces();
        public void ElementType(ISchemaType type, bool nilled) { }
        public void TypedAttribute(QName name, string value, ISchemaType type) => target.Attribute(name, value);
    }
}
