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
        return instruction;
    }

    /// <summary>T3: the streamed execution of this instruction; null unless <see cref="XsltCompilerOptions.StreamingExecution"/> was on at compile time.</summary>
    internal Streaming.Execution.StreamedSourceDocument? StreamedPath { get; private set; }
    internal Avt Href => href;
    internal string BaseUri => baseUri;
    internal QName[]? Accumulators => accumulators;
    internal SequenceConstructor Body => body;

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        string uri = href.Evaluate(ctx).Trim();
        if (StreamedPath != null && StreamedPath.TryExecute(ctx, output, uri)) return;
        var doc = XsltFunctionSet.LoadDocumentFor(ctx.Dc, uri, baseUri);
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
