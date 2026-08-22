using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Validation;

/// <summary>
/// SC9: the sink an instruction with <c>validation="strict|lax"</c> or <c>type</c> writes its content to. It builds the constructed element (or the
/// children of a document node, <paramref name="document"/>) in a private tree, which gives namespace fixup before assessment, and on
/// <see cref="Complete"/> validates the tree through the schema validator and delivers the annotated result to the real output. Validation is a
/// boundary step: the buffered tree was already built under the limits and the budget of the run, and one budget tick is taken per validation.
/// </summary>
internal sealed class ValidatingSink : IResultSink
{
    private readonly ExecContext _ctx;
    private readonly ValidationSpec _spec;
    private readonly bool _document;
    private readonly TreeSink _tree;

    public ValidatingSink(ExecContext ctx, ValidationSpec spec, bool document)
    {
        _ctx = ctx; _spec = spec; _document = document;
        _tree = new TreeSink(null, standaloneRoot: !document);
    }

    public void StartElement(QName name) => _tree.StartElement(name);
    public void EndElement() => _tree.EndElement();
    public void Attribute(QName name, string value) => _tree.Attribute(name, value);
    public void Namespace(string prefix, string uri) => _tree.Namespace(prefix, uri);
    public void NoInheritNamespaces() => _tree.NoInheritNamespaces();
    public void Text(string value) => _tree.Text(value);
    public void RawText(string value) => _tree.RawText(value);
    public void Comment(string value) => _tree.Comment(value);
    public void ProcessingInstruction(string target, string data) => _tree.ProcessingInstruction(target, data);
    public void Item(IItem item) => _tree.Item(item);

    /// <summary>Validates what was written and delivers it: the element, or for a document node its children (a document node item into a sequence).</summary>
    public void Complete(IResultSink output)
    {
        var doc = _tree.Complete();
        if (!_document)
        {
            var root = doc.Root;
            if (root.Kind != NodeKind.Element) return;
            ValidationRuntime.Deliver(output, ValidationRuntime.ValidateElement(_ctx, root, _spec));
            return;
        }
        var validated = ValidationRuntime.ValidateDocument(_ctx, doc.Root, _spec);
        if (output is SequenceSink) output.Item(validated);
        else ValidationRuntime.Deliver(output, validated);
    }
}
