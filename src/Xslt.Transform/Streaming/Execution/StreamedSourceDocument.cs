using Xslt.XPath.Security;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Instructions;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath.Xdm.Streaming;
using Xslt.XPath;

namespace Xslt.Transform.Streaming.Execution;

/// <summary>
/// Streamed execution of one <c>xsl:source-document</c> (T3, shapes 1 and 2 of docs/streaming-execution.md). Held by the instruction when
/// <see cref="XsltCompilerOptions.StreamingExecution"/> is on. <see cref="TryExecute"/> decides, before anything is written, whether this
/// execution runs streamed: the plan must exist (analysis accepted, shapes recognised), the source must be openable as a stream and free of a DOCTYPE,
/// and the output must be one the copies of windows are identical on. Otherwise it returns false after recording the reason, and the
/// instruction runs in memory as always. When it runs, the body executes with an empty placeholder document as context item; the recognised
/// instructions of the plan ask the <see cref="StreamScope"/> to run them on a cursor, everything else of the body is context free.
/// </summary>
internal sealed class StreamedSourceDocument(SourceDocumentInstruction instruction, XElement element)
{
    private readonly object _gate = new();
    private StylesheetModel? _model;
    private StreamPlan? _plan;
    private string _reason = "";

    private StreamPlan? PlanFor(StylesheetModel model, out string reason)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(_model, model))
            {
                _plan = StreamPlanBuilder.Build(element, model, out _reason);
                _model = model;
            }
            reason = _reason;
            return _plan;
        }
    }

    private static readonly Lazy<XdmNode> Placeholder = new(() => new XdmTreeBuilder().Complete().Root);

    public bool TryExecute(ExecContext ctx, IResultSink output, string uri)
    {
        var run = ctx.Run;
        if (!run.Model.StreamingExecution) return false;
        var stats = run.Transformation.StreamingStats;
        var plan = PlanFor(run.Model, out var reason);
        if (plan == null) { stats.RecordRefused(reason); return false; }
        if (plan.UsesWindows && output is SequenceSink) { stats.RecordRefused(StreamRefusal.SequenceOutput); return false; }

        string absolute = Functions.Defined.XsltFunctionSet.ResolveSourceUri(ctx.Dc, uri, instruction.BaseUri, out string fragment);
        if (fragment.Length > 0) { stats.RecordRefused(StreamRefusal.HrefFragment); return false; }
        if (!Uri.TryCreate(absolute, UriKind.Absolute, out var parsed)) { stats.RecordRefused(StreamRefusal.HrefNotAbsolute); return false; }
        if (run.Results.Uris.Contains(parsed.AbsoluteUri)) { stats.RecordRefused(StreamRefusal.ResultUriConflict); return false; }   // the in-memory path raises XTDE1500

        // The probe opens the source once to see that it can be streamed (no DOCTYPE: the cursor prohibits DTDs); it reads up to the first element only.
        var refusal = Probe(run, absolute, plan.StripWhitespace);
        if (refusal != null) { stats.RecordRefused(refusal); return false; }

        run.Results.ReadUris.Add(parsed.AbsoluteUri);
        var scope = new StreamScope(plan, run, absolute);
        var inner = ctx.WithoutCurrentRule().Fork();
        var doc = Placeholder.Value;
        inner.Dc.ContextItem = doc; inner.Dc.Position = 1; inner.Dc.Size = 1;
        var holder = run.Current;
        var savedItem = holder.Value;
        var savedScope = run.Stream;
        holder.Value = doc;
        run.Stream = scope;
        stats.RecordStreamed();
        try { instruction.Body.Execute(inner, output); }
        finally { holder.Value = savedItem; run.Stream = savedScope; }
        return true;
    }

    private static string? Probe(RunState run, string absolute, bool stripping)
    {
        Stream? stream;
        try { stream = run.Transformation.OpenStreamSource(run, absolute); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or AccessDeniedException) { return StreamRefusal.NoStream; }
        if (stream == null) return StreamRefusal.NoStream;
        using (stream)
        {
            try
            {
                using var reader = XmlReader.Create(stream, XmlReaderTokenSource.CreateSettings());
                // The cursor strips whitespace without looking at xml:space="preserve" (the in-memory strip honours it): such a document is not streamed.
                while (reader.Read())
                {
                    if (reader.NodeType != XmlNodeType.Element) continue;
                    if (!stripping) break;
                    if (reader.GetAttribute("space", "http://www.w3.org/XML/1998/namespace") == "preserve") return StreamRefusal.XmlSpacePreserve;
                }
                return null;
            }
            catch (XmlException e) { return e.Message.Contains("DTD", StringComparison.OrdinalIgnoreCase) ? StreamRefusal.Doctype : StreamRefusal.Unreadable; }
        }
    }
}

/// <summary>The streamed execution in progress for one <c>xsl:source-document</c>: its plan and the means to open a fresh cursor on the source (one per recognised instruction).</summary>
internal sealed class StreamScope(StreamPlan plan, RunState run, string absoluteUri)
{
    /// <summary>Runs <paramref name="instruction"/> on the cursor when the plan recognised it; false for every other instruction.</summary>
    public bool TryExecute(Instruction instruction, ExecContext ctx, IResultSink output)
    {
        if (!plan.Items.TryGetValue(instruction, out var item)) return false;
        try
        {
            switch (item.Kind)
            {
                case PlanKind.ValueOfPath: Consuming.ValueOfPath(this, (ValueOfInstruction)instruction, item, output); break;
                case PlanKind.ValueOfAggregate: Consuming.ValueOfAggregate(this, (ValueOfInstruction)instruction, item, ctx, output); break;
                case PlanKind.CopyOf: Windows.CopyOf(this, (CopyOfInstruction)instruction, item, ctx, output); break;
                case PlanKind.ForEach: Windows.ForEach(this, (ForEachInstruction)instruction, item, ctx, output); break;
                case PlanKind.SequenceElements: Windows.SequenceElements(this, item, output); break;
                case PlanKind.SequenceAggregate: Consuming.SequenceAggregate(this, item, ctx, output); break;
                case PlanKind.ApplyTemplates: Windows.ApplyTemplates(this, item, ctx, output); break;
            }
        }
        catch (XmlException e)
        {
            // The in-memory path reports an unparsable source as FODC0002 before it runs the body.
            throw new XPathDynamicException("FODC0002", $"Cannot load the document '{absoluteUri}': {e.Message}");
        }
        return true;
    }

    /// <summary>A fresh cursor over the source; windows need subtree buffering and the ancestor skeleton.</summary>
    public StreamingCursor OpenCursor(bool windows)
    {
        var stream = run.Transformation.OpenStreamSource(run, absoluteUri) ?? throw new XPathDynamicException("FODC0002", $"Cannot retrieve the document '{absoluteUri}'");
        return StreamingCursor.Create(stream, new StreamingOptions { SubtreeBuffering = windows, TrackAncestors = windows, StripWhitespace = plan.StripWhitespace });
    }
}
