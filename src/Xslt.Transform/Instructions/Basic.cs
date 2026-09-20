using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.Transform.Sorting;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Instructions;

/// <summary>A text node of the stylesheet (also the content of xsl:text).</summary>
internal sealed class TextInstruction(string text) : Instruction
{
    public static Instruction CompileXslText(CompileContext cc, XElement el, Scope scope)
    {
        if (el.Elements().Any()) throw new XsltStaticException("XTSE0010", "xsl:text must contain only text");
        bool escaping = CompileContext.YesNo(el, "disable-output-escaping", false);
        if (scope.Ns.ExpandText) return TextValueTemplate.Compile(cc, el.Value, scope, el, escaping);
        return new TextInstruction(el.Value, escaping);
    }

    private readonly bool _disableEscaping;

    public TextInstruction(string text, bool disableEscaping) : this(text) { _disableEscaping = disableEscaping; }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        if (_disableEscaping) output.RawText(text); else output.Text(text);
    }
}

/// <summary><c>xsl:value-of</c>.</summary>
internal sealed class ValueOfInstruction(XPathExpression? select, SequenceConstructor? body, Avt? separator, bool firstItemOnly, bool disableEscaping) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var select = cc.OptionalXPath(el, "select", scope);
        bool hasContent = el.Nodes().Any();
        if (select != null && hasContent) throw new XsltStaticException("XTSE0870", "xsl:value-of has both select and content");
        var instruction = new ValueOfInstruction(select, select == null ? cc.Body(el, scope) : null, cc.OptionalAvt(el, "separator", scope),
            select != null && el.Attribute("separator") == null && Variables.Compat.IsBackwardsCompatible(el), // backwards compatible: only the first item
            CompileContext.YesNo(el, "disable-output-escaping", false));
        if (cc.Options.StreamingExecution) Streaming.Execution.StreamLinks.Register(el, instruction);
        return instruction;
    }

    /// <summary>T3: the parts the streamed executor reads (see <c>StreamPlanBuilder</c>).</summary>
    internal XPathExpression? Select => select;
    internal bool HasSeparatorOrBody => body != null || separator != null || firstItemOnly;
    /// <summary>T4: true for content instead of <c>select</c>, or the backwards-compatible first-item rule.</summary>
    internal bool HasBodyOrFirstItemOnly => body != null || firstItemOnly;
    /// <summary>T4: the separator when it is a constant, else null.</summary>
    internal string? ConstantSeparator => separator is { IsConstant: true } ? separator.Constant : null;
    internal bool HasComputedSeparator => separator is { IsConstant: false };
    internal bool DisableEscaping => disableEscaping;

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        if (ctx.Run.Stream is { } stream && stream.TryExecute(this, ctx, output)) return;
        string sep = separator?.Evaluate(ctx) ?? (select != null ? " " : "");
        ISequence? items = select?.Evaluate(ctx.Dc);
        if (firstItemOnly && items is { Count: > 1 }) items = items[0];
        string s = items != null ? Util.JoinAtomized(items, sep) : body!.EvaluateString(ctx, sep);
        if (disableEscaping) output.RawText(s); else output.Text(s);
    }
}

/// <summary><c>xsl:if</c>.</summary>
internal sealed class IfInstruction(XPathExpression test, SequenceConstructor body) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope) =>
        new IfInstruction(cc.XPath(CompileContext.RequiredAttr(el, "test"), scope, el), cc.Body(el, scope));

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        if (Atomics.EffectiveBooleanValue(test.Evaluate(ctx.Dc))) body.Execute(ctx, output);
    }
}

/// <summary><c>xsl:choose</c>.</summary>
internal sealed class ChooseInstruction((XPathExpression Test, SequenceConstructor Body)[] whens, SequenceConstructor? otherwise) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var whens = new List<(XPathExpression, SequenceConstructor)>();
        SequenceConstructor? otherwise = null;
        foreach (var child in el.Nodes())
        {
            if (child is not XElement ce) throw new XsltStaticException("XTSE0010", "xsl:choose may only contain xsl:when and xsl:otherwise");
            var inner = scope.Enter(ce);
            if (ce.Name == XsltNs.Xsl + "when")
            {
                if (otherwise != null) throw new XsltStaticException("XTSE0010", "xsl:when after xsl:otherwise");
                whens.Add((cc.XPath(CompileContext.RequiredAttr(ce, "test"), inner, ce), cc.Body(ce, inner)));
            }
            else if (ce.Name == XsltNs.Xsl + "otherwise")
            {
                if (otherwise != null) throw new XsltStaticException("XTSE0010", "Duplicate xsl:otherwise");
                otherwise = cc.Body(ce, inner);
            }
            else throw new XsltStaticException("XTSE0010", $"Unexpected element {ce.Name.LocalName} in xsl:choose");
        }
        if (whens.Count == 0) throw new XsltStaticException("XTSE0010", "xsl:choose requires at least one xsl:when");
        return new ChooseInstruction(whens.ToArray(), otherwise);
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        foreach (var (test, body) in whens)
        {
            if (Atomics.EffectiveBooleanValue(test.Evaluate(ctx.Dc))) { body.Execute(ctx, output); return; }
        }
        otherwise?.Execute(ctx, output);
    }
}

/// <summary><c>xsl:for-each</c>.</summary>
internal sealed class ForEachInstruction(XPathExpression select, Sorter? sorter, SequenceConstructor body) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var select = cc.XPath(CompileContext.RequiredAttr(el, "select"), scope, el);
        var sorter = Sorter.Compile(cc, el, scope);
        var instruction = new ForEachInstruction(select, sorter, cc.Body(el.Nodes().Where(n => !Sorter.IsSort(n)), scope));
        if (cc.Options.StreamingExecution) Streaming.Execution.StreamLinks.Register(el, instruction);
        return instruction;
    }

    /// <summary>T3: the parts the streamed executor reads (see <c>StreamPlanBuilder</c>).</summary>
    internal XPathExpression Select => select;
    internal bool HasSorter => sorter != null;
    internal SequenceConstructor Body => body;

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        if (ctx.Run.Stream is { } stream && stream.TryExecute(this, ctx, output)) return;
        ISequence items = select.Evaluate(ctx.Dc);
        if (sorter != null) items = sorter.Sort(ctx, items);
        int n = items.Count;
        if (n == 0) return;
        var dc = ctx.Dc;
        var holder = ctx.Run.Current;
        var savedItem = dc.ContextItem; int savedPos = dc.Position, savedSize = dc.Size;
        var savedCurrent = holder.Value;
        var inner = ctx.WithoutCurrentRule();   // the current template rule is absent inside xsl:for-each
        var budget = ctx.Run.Budget;
        try
        {
            for (int i = 0; i < n; i++)
            {
                budget?.Tick();
                var item = items[i];
                dc.ContextItem = item; dc.Position = i + 1; dc.Size = n;
                holder.Value = item;
                body.Execute(inner, output);
            }
        }
        finally
        {
            dc.ContextItem = savedItem; dc.Position = savedPos; dc.Size = savedSize;
            holder.Value = savedCurrent;
        }
    }
}

/// <summary><c>xsl:sequence</c>: returns the selected items as they are (no copy).</summary>
internal sealed class SequenceInstruction(XPathExpression select) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        if (el.Elements().Any(e => e.Name != XsltNs.Xsl + "fallback") || el.Nodes().OfType<XText>().Any())
            throw new XsltStaticException("XTSE0010", "xsl:sequence may only contain xsl:fallback");
        var instruction = new SequenceInstruction(cc.XPath(CompileContext.RequiredAttr(el, "select"), scope, el));
        if (cc.Options.StreamingExecution) Streaming.Execution.StreamLinks.Register(el, instruction);   // T4
        return instruction;
    }

    /// <summary>T4: the select the streamed executor reads.</summary>
    internal XPathExpression Select => select;

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        if (ctx.Run.Stream is { } stream && stream.TryExecute(this, ctx, output)) return;   // T4
        foreach (var item in select.Evaluate(ctx.Dc)) output.Item(item);
    }
}

/// <summary><c>xsl:copy-of</c>: copies the selected items (atomic values as they are, nodes as new nodes).</summary>
internal sealed class CopyOfInstruction(XPathExpression select, bool copyNamespaces, bool copyAccumulators = false) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        foreach (var a in el.Attributes())
        {
            if (a.IsNamespaceDeclaration || a.Name.Namespace != XNamespace.None) continue;
            if (a.Name.LocalName is not ("select" or "copy-namespaces" or "type" or "validation" or "copy-accumulators") && !scope.Forwards
                && !Static.XsltSchema.IsStandardAttribute30(a.Name.LocalName, cc.Options.ProcessorVersion))
                throw new XsltStaticException("XTSE0090", $"Unknown attribute '{a.Name.LocalName}' on xsl:copy-of");
        }
        if (el.Nodes().Any(n => n is XElement || (n is XText t && !string.IsNullOrWhiteSpace(t.Value))))
            throw new XsltStaticException("XTSE0260", "xsl:copy-of must be empty");
        var instruction = new CopyOfInstruction(cc.XPath(CompileContext.RequiredAttr(el, "select"), scope, el), CompileContext.YesNo(el, "copy-namespaces", true),
            cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30 && CompileContext.YesNo(el, "copy-accumulators", false));
        if (cc.Options.StreamingExecution) Streaming.Execution.StreamLinks.Register(el, instruction);
        return cc.Options.SchemaAware ? Validation.ValidationDecorators.CopyOf(cc, el, instruction) : instruction;
    }

    /// <summary>T3: the parts the streamed executor reads (see <c>StreamPlanBuilder</c>).</summary>
    internal XPathExpression Select => select;
    internal bool CopiesNamespaces => copyNamespaces;
    internal bool CopiesAccumulators => copyAccumulators;

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        if (ctx.Run.Stream is { } stream && stream.TryExecute(this, ctx, output)) return;
        foreach (var item in select.Evaluate(ctx.Dc)) CopyItem(ctx, output, item);
    }

    /// <summary>Copies one selected item (the body of the loop of <see cref="Execute"/>; the streamed executor calls it with a window node).</summary>
    internal void CopyItem(ExecContext ctx, IResultSink output, IItem item, bool preserve = false)
    {
        {
            if (item is INode { Kind: NodeKind.Document } && output is StringSink && ctx.Run.Model.ProcessorVersion == XsltProcessorVersion.Xslt30)
                output.Item(item);   // XSLT 3.0 simple content: a document node is one item, atomized, not replaced by its children (S8c)
            else if (item is INode { Kind: NodeKind.Document } doc && output is SequenceSink)
            {
                // Into a sequence a copied document node stays a document node (into a tree its children are simply added).
                var tree = ctx.Run.Model.SchemaAware ? Output.AnnotationFactory.NewTree(null, false) : ctx.Run.NewTree();
                NodeCopier.Copy(tree, doc, copyNamespaces, preserve);
                var copy = tree.Complete();
                Functions.Defined.XsltFunctionSet.InheritUnparsedEntities(copy, doc);
                if (copyAccumulators) Accumulators.AccumulatorState.For(ctx.Run).NoteCopy(copy, doc);
                output.Item(copy.Root);
            }
            else if (item is INode node)
            {
                if (node.Kind == NodeKind.Element && output is SequenceSink seq)
                {
                    seq.LastCompleted = null;
                    NodeCopier.Copy(output, node, copyNamespaces, preserve);
                    if (seq.LastCompleted != null)
                    {
                        Functions.Defined.XsltFunctionSet.CopyBaseUri(seq.LastCompleted, node, deep: true);
                        if (copyAccumulators) Accumulators.AccumulatorState.For(ctx.Run).NoteCopy(seq.LastCompleted, node);
                    }
                }
                else NodeCopier.Copy(output, node, copyNamespaces, preserve);
            }
            else output.Item(item);
        }
    }
}

/// <summary><c>xsl:copy</c>: shallow copy of the context item.</summary>
internal sealed class CopyInstruction(bool copyNamespaces, QName[] attributeSets, SequenceConstructor body, bool inheritNamespaces = true) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var built = new CopyInstruction(CompileContext.YesNo(el, "copy-namespaces", true), AttributeSetRefs.Parse(el, "use-attribute-sets", scope), cc.Body(el, scope),
            cc.Options.ProcessorVersion != XsltProcessorVersion.Xslt30 || CompileContext.YesNo(el, "inherit-namespaces", true));
        return cc.Options.SchemaAware ? Validation.ValidationDecorators.Copy(cc, el, built) : built;
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        var item = ctx.Dc.ContextItem ?? throw new XsltDynamicException("XTTE0945", "xsl:copy requires a context item");
        if (item is not INode node) { output.Item(item); return; }
        switch (node.Kind)
        {
            case NodeKind.Document:
                if (output is SequenceSink)
                {
                    // In a sequence the copy is a new document node; elsewhere its content is simply added to the result.
                    var tree = ctx.Run.NewTree();
                    body.Execute(ctx, tree);
                    var copy = tree.Complete();
                    Functions.Defined.XsltFunctionSet.InheritUnparsedEntities(copy, node);
                    output.Item(copy.Root);
                }
                else body.Execute(ctx, new DocumentContentGuard(output));
                break;
            case NodeKind.Element:
                if (output is SequenceSink seq) seq.LastCompleted = null;
                NodeCopier.StartElementCopy(output, node, copyNamespaces);
                if (!inheritNamespaces) output.NoInheritNamespaces();
                AttributeSetRefs.Apply(ctx, attributeSets, output);
                body.Execute(ctx, output);
                output.EndElement();
                if (output is SequenceSink seq2 && seq2.LastCompleted != null) Functions.Defined.XsltFunctionSet.CopyBaseUri(seq2.LastCompleted, node, deep: false);
                break;
            case NodeKind.Attribute: output.Attribute(node.Name, node.StringValue); break;
            case NodeKind.Text: output.Text(node.StringValue); break;
            case NodeKind.Comment: output.Comment(node.StringValue); break;
            case NodeKind.ProcessingInstruction: output.ProcessingInstruction(node.Name.Local, node.StringValue); break;
            case NodeKind.Namespace: output.Namespace(node.Name.Local, node.StringValue); break;
        }
    }
}
