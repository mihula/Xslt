using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Instructions;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.Transform.Variables;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Validation;

/// <summary>
/// SC9: wraps the instruction compilers' results. Only a schema-aware compilation whose instruction has an effective validation other than strip gets a
/// decorator; every other instruction is returned as it is, so the default path compiles and runs exactly as before.
/// </summary>
internal static class ValidationDecorators
{
    /// <summary>xsl:element and literal result elements: the constructed element is validated, or marked xs:anyType (preserve).</summary>
    public static Instruction Element(CompileContext cc, XElement el, Instruction inner) =>
        ValidationSpec.Parse(cc, el) is { } spec ? new ValidatedElement(inner, spec) : cc.Options.SchemaAware && cc.SchemaSet != null ? new StrippedElement(inner) : inner;

    public static Instruction Attribute(CompileContext cc, XElement el, Instruction inner) =>
        ValidationSpec.Parse(cc, el) is { } spec && spec.Validates ? new ValidatedAttribute(inner, spec) : inner;   // preserve on xsl:attribute is strip

    public static Instruction Copy(CompileContext cc, XElement el, Instruction inner) =>
        ValidationSpec.Parse(cc, el) is { } spec ? new ValidatedCopy(inner, spec) : inner;

    public static Instruction CopyOf(CompileContext cc, XElement el, CopyOfInstruction inner) =>
        ValidationSpec.Parse(cc, el) is { } spec ? new ValidatedCopyOf(inner, spec) : inner;

    /// <summary>The built-in shallow-copy rule of a schema-aware stylesheet: xsl:copy with validation="preserve".</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public static Instruction Preserve(Instruction copy) => new ValidatedCopy(copy, new ValidationSpec(ValidationKind.Preserve, null));

    public static Instruction Document(CompileContext cc, XElement el, DocumentInstruction inner) =>
        ValidationSpec.Parse(cc, el) is { } spec ? new ValidatedDocument(inner, spec) : inner;

    /// <summary>xsl:source-document validates only on an explicit validation or type (default-validation does not apply).</summary>
    public static Instruction SourceDocument(CompileContext cc, XElement el, SourceDocumentInstruction inner) =>
        ValidationSpec.Parse(cc, el, useDefault: false) is { Validates: true } spec ? new ValidatedSourceDocument(inner, spec) : inner;

    internal static ISchemaType AnyType => BuiltInSchemaContext.Instance.AnyType;

    /// <summary>A new tree sink that keeps annotations when the run is schema-aware.</summary>
    internal static TreeSink NewTree(ExecContext ctx) => ctx.Run.Model.SchemaAware ? AnnotationFactory.NewTree(null, false) : new TreeSink();
}

/// <summary>xsl:document with a validation other than strip: preserve keeps the annotations of what is copied in, the others validate the document node.</summary>
internal sealed class ValidatedDocument(DocumentInstruction inner, ValidationSpec spec) : Instruction
{
    public override void Execute(ExecContext ctx, IResultSink output)
    {
        if (spec.Preserves) { output.Item(inner.Body.BuildTree(ctx, preserve: true).Root); return; }
        var tree = inner.Body.BuildTree(ctx);
        output.Item(ValidationRuntime.ValidateDocument(ctx, tree.Root, spec));
    }
}

/// <summary>xsl:source-document with strict, lax or type: the document that is read is validated.</summary>
internal sealed class ValidatedSourceDocument(SourceDocumentInstruction inner, ValidationSpec spec) : Instruction
{
    public override void Execute(ExecContext ctx, IResultSink output) => inner.Execute(ctx, output, spec);
}

/// <summary>An element constructor (xsl:element, literal result element) with a validation other than strip.</summary>
internal sealed class ValidatedElement(Instruction inner, ValidationSpec spec) : Instruction
{
    public override void Execute(ExecContext ctx, IResultSink output)
    {
        if (spec.Validates)
        {
            var sink = new ValidatingSink(ctx, spec, document: false);
            inner.Execute(ctx, sink);
            sink.Complete(output);
        }
        else inner.Execute(ctx, AnnotationFactory.Preserving(output, 1, ValidationDecorators.AnyType));
    }
}

/// <summary>xsl:attribute with strict, lax or type: the attribute is assessed on its own and carries the annotation.</summary>
internal sealed class ValidatedAttribute(Instruction inner, ValidationSpec spec) : Instruction
{
    public override void Execute(ExecContext ctx, IResultSink output)
    {
        var capture = new CaptureSink();
        inner.Execute(ctx, capture);
        if (spec.Type is { Kind: SchemaTypeKind.Complex }) throw new XsltDynamicException("XTTE1540", "An attribute cannot be validated against a complex type");
        var type = ValidationRuntime.ValidateAttribute(ctx, capture.Name, capture.Value, spec);
        if (type != null) output.TypedAttribute(capture.Name, capture.Value, type);
        else output.Attribute(capture.Name, capture.Value);
    }

    private sealed class CaptureSink : IResultSink
    {
        public QName Name;
        public string Value = "";
        public void Attribute(QName name, string value) { Name = name; Value = value; }
        public void StartElement(QName name) => throw new InvalidOperationException();
        public void Namespace(string prefix, string uri) { }
        public void EndElement() { }
        public void Text(string value) { }
        public void Comment(string value) { }
        public void ProcessingInstruction(string target, string data) { }
        public void Item(IItem item) { }
    }
}

/// <summary>xsl:copy with strict, lax, type or preserve: the effect depends on the kind of the node copied (XSLT 3.0 24.4).</summary>
internal sealed class ValidatedCopy(Instruction inner, ValidationSpec spec) : Instruction
{
    public override void Execute(ExecContext ctx, IResultSink output)
    {
        if (ctx.Dc.ContextItem is not XdmNode node) { inner.Execute(ctx, output); return; }
        switch (node.Kind)
        {
            case NodeKind.Element:
                if (output is SequenceSink seq) seq.LastCompleted = null;
                if (spec.Validates)
                {
                    var sink = new ValidatingSink(ctx, spec, document: false);
                    inner.Execute(ctx, sink);
                    sink.Complete(output);
                }
                else inner.Execute(ctx, new PreservingSink(output, 1, ValidationDecorators.AnyType));   // the copy is xs:anyType, its content is not copied
                if (output is SequenceSink seq2 && seq2.LastCompleted != null) Functions.Defined.XsltFunctionSet.CopyBaseUri(seq2.LastCompleted, node, deep: false);
                break;
            case NodeKind.Document:
                if (spec.Validates)
                {
                    var sink = new ValidatingSink(ctx, spec, document: true);
                    inner.Execute(ctx, sink);
                    sink.Complete(output);
                }
                else if (output is SequenceSink)
                {
                    var tree = new AnnotatingTreeSink();
                    inner.Execute(ctx, new PreservingSink(tree, 0, null));
                    output.Item(tree.Complete().Root);
                }
                else inner.Execute(ctx, new PreservingSink(output, 0, null));
                break;
            case NodeKind.Attribute:
                CopyAttribute(ctx, output, node, spec);
                break;
            default:
                inner.Execute(ctx, output);
                break;
        }
    }

    /// <summary>Copies one attribute with validation (xsl:copy, xsl:copy-of).</summary>
    internal static void CopyAttribute(ExecContext ctx, IResultSink output, XdmNode attribute, ValidationSpec spec)
    {
        if (spec.Type is { Kind: SchemaTypeKind.Complex }) throw new XsltDynamicException("XTTE1535", "The type of xsl:copy or xsl:copy-of is a complex type and an attribute node is copied");
        if (spec.Validates)
        {
            var type = ValidationRuntime.ValidateAttribute(ctx, attribute.Name, attribute.StringValue, spec);
            if (type != null) output.TypedAttribute(attribute.Name, attribute.StringValue, type); else output.Attribute(attribute.Name, attribute.StringValue);
        }
        else if (attribute.TypeAnnotation is { } t)
        {
            if (ValidationRuntime.IsNamespaceSensitive(t)) throw new XsltDynamicException("XTTE0950", "An attribute with namespace-sensitive content is copied with validation=\"preserve\" without its parent element");
            output.TypedAttribute(attribute.Name, attribute.StringValue, t);
        }
        else output.Attribute(attribute.Name, attribute.StringValue);
    }
}

/// <summary>xsl:copy-of with strict, lax, type or preserve.</summary>
internal sealed class ValidatedCopyOf(CopyOfInstruction inner, ValidationSpec spec) : Instruction
{
    public override void Execute(ExecContext ctx, IResultSink output)
    {
        var items = inner.Select.Evaluate(ctx.Dc);
        foreach (var item in items) CopyOne(ctx, output, item, items);
    }

    private void CopyOne(ExecContext ctx, IResultSink output, IItem item, ISequence all)
    {
        if (item is not XdmNode node) { inner.CopyItem(ctx, output, item); return; }
        switch (node.Kind)
        {
            case NodeKind.Attribute:
                if (spec.Validates) ValidatedCopy.CopyAttribute(ctx, output, node, spec);
                else if (node.TypeAnnotation is { } at)
                {
                    if (ValidationRuntime.IsNamespaceSensitive(at) && !ParentIsSelected(node, all))
                        throw new XsltDynamicException("XTTE0950", "An attribute with namespace-sensitive content is copied with validation=\"preserve\" without its parent element");
                    output.TypedAttribute(node.Name, node.StringValue, at);
                }
                else output.Attribute(node.Name, node.StringValue);
                break;
            case NodeKind.Element when spec.Validates:
            {
                var tree = new TreeSink(null, standaloneRoot: true);
                NodeCopier.Copy(tree, node, inner.CopiesNamespaces);
                var validated = ValidationRuntime.ValidateElement(ctx, tree.Complete().Root, spec);
                if (output is SequenceSink seq)
                {
                    ValidationRuntime.Deliver(output, validated);
                    if (seq.LastCompleted != null)
                    {
                        Functions.Defined.XsltFunctionSet.CopyBaseUri(seq.LastCompleted, node, deep: true);
                        if (inner.CopiesAccumulators) Accumulators.AccumulatorState.For(ctx.Run).NoteCopy(seq.LastCompleted, node);
                    }
                }
                else ValidationRuntime.Deliver(output, validated);
                break;
            }
            case NodeKind.Document when spec.Validates && !(output is StringSink && ctx.Run.Model.ProcessorVersion == XsltProcessorVersion.Xslt30):
            {
                var tree = new TreeSink();
                NodeCopier.Copy(tree, node, inner.CopiesNamespaces);
                var validated = ValidationRuntime.ValidateDocument(ctx, tree.Complete().Root, spec);
                if (output is SequenceSink) output.Item(validated);
                else ValidationRuntime.Deliver(output, validated);
                break;
            }
            case NodeKind.Element or NodeKind.Document when spec.Preserves:
                if (!inner.CopiesNamespaces && node.Document.HasTypeAnnotations && HasNamespaceSensitiveContent(node))
                    throw new XsltDynamicException("XTTE0950", "A node with namespace-sensitive content is copied with copy-namespaces=\"no\" and validation=\"preserve\"");
                inner.CopyItem(ctx, output, item, preserve: true);
                break;
            default:
                inner.CopyItem(ctx, output, item);
                break;
        }
    }

    private static bool ParentIsSelected(XdmNode attribute, ISequence all)
    {
        var parent = attribute.Parent;
        if (parent == null) return false;
        foreach (var i in all) if (i is INode n && n.Equals(parent)) return true;
        return false;
    }

    private static bool HasNamespaceSensitiveContent(XdmNode node)
    {
        if (node.Kind == NodeKind.Element)
        {
            if (ValidationRuntime.IsNamespaceSensitive(node.TypeAnnotation)) return true;
            foreach (var a in node.Attributes) if (a is XdmNode { TypeAnnotation: { } t } && ValidationRuntime.IsNamespaceSensitive(t)) return true;
        }
        foreach (var c in node.Children) if (c is XdmNode x && HasNamespaceSensitiveContent(x)) return true;
        return false;
    }
}
