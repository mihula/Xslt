using System.Xml.Linq;
using Xslt.Transform.Accumulators;
using Xslt.Transform.Compilation;
using Xslt.Transform.Functions.Defined;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform;

/// <summary>
/// <c>xsl:source-document</c>: loads the document at <c>href</c> and evaluates its sequence constructor with the document node as the context item.
/// This is the non-streaming implementation: <c>streamable="yes"</c> is accepted and the document is simply loaded as a tree (as with <c>doc()</c>),
/// so the streamability rules are not enforced and the sequence constructor may use the whole tree.
/// With <see cref="XsltCompilerOptions.StreamingExecution"/> a recognised streamable body runs on the streaming cursor instead
/// (<see cref="Streaming.Execution.StreamedSourceDocument"/>, docs/streaming-execution.md); everything else is unchanged.
/// </summary>
internal sealed class SourceDocumentInstruction(Avt href, string baseUri, QName[]? accumulators, SequenceConstructor body) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var href = Avt.Compile(cc, CompileContext.RequiredAttr(el, "href"), scope, el);
        // Without use-accumulators no accumulator is applicable to the document.
        var accumulators = el.Attribute("use-accumulators") is { } ua ? SourceDocumentAccumulators.Parse(ua.Value, scope) : [];
        var instruction = new SourceDocumentInstruction(href, scope.Ns.BaseUri, accumulators, cc.Body(el, scope));
        if (cc.Options.StreamingExecution) instruction.StreamedPath = new Streaming.Execution.StreamedSourceDocument(instruction, el);
        return cc.Options.SchemaAware && el.Name.LocalName == "source-document" ? Validation.ValidationDecorators.SourceDocument(cc, el, instruction) : instruction;   // SC9
    }

    /// <summary>T3: the streamed execution of this instruction; null unless <see cref="XsltCompilerOptions.StreamingExecution"/> was on at compile time.</summary>
    internal Streaming.Execution.StreamedSourceDocument? StreamedPath { get; private set; }
    internal Avt Href => href;
    internal string BaseUri => baseUri;
    internal QName[]? Accumulators => accumulators;
    internal SequenceConstructor Body => body;

    public override void Execute(ExecContext ctx, IResultSink output) => Execute(ctx, output, null);

    /// <summary>Runs the instruction; <paramref name="validation"/> (SC9, xsl:source-document with strict, lax or type) validates the document node that is read.</summary>
    internal void Execute(ExecContext ctx, IResultSink output, Validation.ValidationSpec? validation)
    {
        string uri = href.Evaluate(ctx).Trim();
        if (StreamedPath != null && validation is not { Validates: true } && StreamedPath.TryExecute(ctx, output, uri)) return;
        var doc = XsltFunctionSet.LoadDocumentFor(ctx.Dc, uri, baseUri);
        if (validation is { Validates: true } && doc is XdmNode { Kind: NodeKind.Document } loaded) doc = Validation.ValidationRuntime.ValidateDocument(ctx, loaded, validation);
        if (doc is XdmNode root) AccumulatorState.For(ctx.Run).SetApplicable(root, accumulators);
        var inner = ctx.WithoutCurrentRule().Fork();
        inner.Dc.ContextItem = doc; inner.Dc.Position = 1; inner.Dc.Size = 1;
        var holder = ctx.Run.Current;
        var saved = holder.Value;
        holder.Value = doc;
        try { body.Execute(inner, output); }
        finally { holder.Value = saved; }
    }
}
