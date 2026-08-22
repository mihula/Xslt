using Xslt.Transform.Output;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Runtime;

/// <summary>An executable instruction of the compiled stylesheet. Instances are immutable after compilation and shared between runs.</summary>
internal abstract class Instruction
{
    /// <summary>Source position of the instruction (module URI and line/column of its start tag; line 0 = unknown), reported by <c>$err:module</c> and <c>$err:line-number</c>.</summary>
    public SourceLocation Location { get; set; }

    public abstract void Execute(ExecContext ctx, IResultSink output);
}

/// <summary>Implemented by instructions that introduce a variable binding for their following siblings (xsl:variable).</summary>
internal interface IVariableBinding
{
    QName VariableName { get; }
}

/// <summary>A compiled sequence constructor.</summary>
internal sealed class SequenceConstructor(Instruction[] items, bool declaresVariables)
{
    public static readonly SequenceConstructor Empty = new([], false);

    public Instruction[] Items { get; } = items;
    public bool IsEmpty => Items.Length == 0;
    /// <summary>The static base URI of the constructor (xml:base on the instruction included): the base URI of the trees <see cref="BuildTree"/> creates.</summary>
    public string? BaseUri { get; init; }

    public void Execute(ExecContext ctx, IResultSink output)
    {
        if (Items.Length == 0) return;
        // Variables declared in the body bind in place; fork so they do not outlive the constructor.
        if (declaresVariables) ctx = ctx.Fork();
        foreach (var i in Items)
        {
            try { i.Execute(ctx, output); }
            catch (XPathErrorException e) when (SourceLocation.Annotate(e, i)) { throw; }   // the filter only records the innermost instruction and never catches
        }
    }

    /// <summary>Evaluates to a sequence of items (node identity of xsl:sequence results is preserved).</summary>
    public ISequence Evaluate(ExecContext ctx)
    {
        var sink = new SequenceSink(BaseUri) { KeepRawText = ctx.Run.Model.ProcessorVersion == XsltProcessorVersion.Xslt30, Annotated = ctx.Run.Model.SchemaAware };
        ctx.Run.TemporaryDepth++;
        try { Execute(ctx, sink); }
        finally { ctx.Run.TemporaryDepth--; }
        return sink.Result();
    }

    /// <summary>S9b: evaluates to a sequence while the output state stays final (the body of a template with an <c>as</c> attribute, XSLT 3.0 section 24.2).</summary>
    public ISequence EvaluateInFinalState(ExecContext ctx)
    {
        var sink = new SequenceSink(BaseUri) { KeepRawText = ctx.Run.Model.ProcessorVersion == XsltProcessorVersion.Xslt30, FinalOutputState = true, Annotated = ctx.Run.Model.SchemaAware };
        Execute(ctx, sink);
        return sink.Result();
    }

    /// <summary>Evaluates into a temporary tree (a document node), the value of a variable without select.</summary>
    public XdmDocument BuildTree(ExecContext ctx, bool preserve = false)
    {
        // SC9: a schema-aware stylesheet keeps type annotations in its temporary trees (the implicit document node of a variable preserves them; xsl:document strips unless asked otherwise).
        bool aware = ctx.Run.Model.SchemaAware;
        var sink = aware ? AnnotationFactory.NewTree(BaseUri, false) : new TreeSink(BaseUri);
        ctx.Run.TemporaryDepth++;
        try { Execute(ctx, preserve && aware ? AnnotationFactory.Preserving(sink, 0, null) : sink); }
        finally { ctx.Run.TemporaryDepth--; }
        var tree = sink.Complete();
        if (BaseUri != null) Functions.Defined.ConstructedTrees.Mark(tree); // has a base URI but no document URI
        return tree;
    }

    /// <summary>Evaluates as simple content joined with <paramref name="separator"/>.</summary>
    public string EvaluateString(ExecContext ctx, string separator)
    {
        var sink = new StringSink(separator);
        ctx.Run.TemporaryDepth++;
        try { Execute(ctx, sink); }
        finally { ctx.Run.TemporaryDepth--; }
        return sink.Result();
    }
}
