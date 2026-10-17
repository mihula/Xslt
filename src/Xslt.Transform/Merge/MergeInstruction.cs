using System.Xml.Linq;
using Xslt.Transform.Accumulators;
using Xslt.Transform.Compilation;
using Xslt.Transform.Functions.Defined;
using Xslt.Transform.Modes;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.Transform.Sorting;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

namespace Xslt.Transform.Merge;

/// <summary>
/// The merge group of the xsl:merge-action that is running: what <c>current-merge-group()</c> and <c>current-merge-key()</c> report. It is bound as a
/// reserved variable in the execution context of the action, so that it is absent in called templates, templates applied and stylesheet functions
/// (those start from the global context), which is what the specification asks for.
/// </summary>
internal sealed class MergeState(string?[] sourceNames, ISequence[] groups, ISequence all, ISequence key) : ISequence
{
    void ISequence.Seal() { }
    public static readonly QName VariableName = new("urn:xslt-transform:internal", "merge");

    public ISequence All { get; } = all;
    public ISequence Key { get; } = key;

    /// <summary>The group of the merge source with this name; null when there is none.</summary>
    public ISequence? Group(string name)
    {
        int i = Array.IndexOf(sourceNames, name);
        return i < 0 ? null : groups[i];
    }

    public int Count => 0;
    public IItem this[int index] => throw new ArgumentOutOfRangeException(nameof(index));
    public IEnumerator<IItem> GetEnumerator() { yield break; }
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>One compiled xsl:merge-source.</summary>
internal sealed class MergeSource
{
    public string? Name { get; private init; }
    private XPathExpression? _forEachItem, _forEachSource;
    private XPathExpression _select = null!;
    private bool _sortBeforeMerge;
    private QName[]? _accumulators;   // the applicable accumulators of a document loaded by for-each-source; null: all of them
    private Sorter.SortKey[] _keys = [];
    private string _baseUri = "";

    public int KeyCount => _keys.Length;

    public static MergeSource Compile(CompileContext cc, XElement el, Scope scope)
    {
        var s = new MergeSource
        {
            Name = el.Attribute("name")?.Value.Trim(),
            _forEachItem = cc.OptionalXPath(el, "for-each-item", scope),
            _forEachSource = cc.OptionalXPath(el, "for-each-source", scope),
            _select = cc.XPath(CompileContext.RequiredAttr(el, "select"), scope, el),
            _sortBeforeMerge = CompileContext.YesNo(el, "sort-before-merge", false),
            _baseUri = scope.Ns.BaseUri,
        };
        // Without use-accumulators no accumulator is applicable to a document that for-each-source loads.
        s._accumulators = el.Attribute("use-accumulators") is { } ua ? SourceDocumentAccumulators.Parse(ua.Value, scope) : [];
        var keys = new List<Sorter.SortKey>();
        foreach (var mk in el.Elements(XsltNs.Xsl + "merge-key")) keys.Add(Sorter.SortKey.Compile(cc, mk, scope.Enter(mk)));
        s._keys = keys.ToArray();
        return s;
    }

    /// <summary>The effective attribute values of the merge keys (see <see cref="Sorter.SortKey.Signature"/>).</summary>
    public string[] Signatures(ExecContext ctx) => _keys.Select(k => k.Signature(ctx)).ToArray();

    public Sorter.ResolvedKey[] Resolve(ExecContext ctx) => _keys.Select(k => k.Resolve(ctx)).ToArray();

    /// <summary>One item of the source with its merge key values.</summary>
    internal sealed record Row(IItem Item, Sorter.KeyValue[] Keys, IAtomicValue?[] Atoms);

    /// <summary>
    /// The merge inputs of the source, each a list of rows (the items with their keys). Every item of for-each-item and every document of
    /// for-each-source is an input of its own, which has to be sorted on its own; without either there is one input.
    /// </summary>
    public List<List<Row>> Inputs(ExecContext ctx, Sorter.ResolvedKey[] resolved)
    {
        var inputs = new List<List<Row>>();
        var holder = ctx.Run.Current;
        var saved = holder.Value;
        try
        {
            foreach (var items in InputItems(ctx))
            {
                var rows = new List<Row>();
                foreach (var item in items)
                {
                    var fc = ctx.Fork();
                    fc.Dc.ContextItem = item; fc.Dc.Position = 1; fc.Dc.Size = 1;   // the merge keys are evaluated with a singleton focus
                    holder.Value = item;
                    var values = new Sorter.KeyValue[_keys.Length];
                    var atoms = new IAtomicValue?[_keys.Length];
                    for (int k = 0; k < _keys.Length; k++) values[k] = _keys[k].Evaluate(fc, resolved[k], out atoms[k]);
                    rows.Add(new Row(item, values, atoms));
                }
                inputs.Add(rows);
            }
        }
        finally { holder.Value = saved; }
        return inputs;
    }

    private List<List<IItem>> InputItems(ExecContext ctx)
    {
        var result = new List<List<IItem>>();
        var holder = ctx.Run.Current;
        var saved = holder.Value;
        try
        {
            if (_forEachItem != null)
            {
                var items = _forEachItem.Evaluate(ctx.Dc);
                for (int i = 0; i < items.Count; i++) result.Add(Selected(ctx, items[i], i + 1, items.Count));
            }
            else if (_forEachSource != null)
            {
                var uris = _forEachSource.Evaluate(ctx.Dc);
                for (int i = 0; i < uris.Count; i++)
                {
                    var atom = Atomics.AtomizeItem(uris[i]);
                    if (atom is not (XsString or XsUntypedAtomic or XsAnyUri))
                        throw new XPathDynamicException("XPTY0004", $"for-each-source of xsl:merge-source must supply strings, found {atom.Type}");
                    var doc = XsltFunctionSet.LoadDocumentFor(ctx.Dc, atom.StringValue, _baseUri);
                    if (doc is XdmNode root) AccumulatorState.For(ctx.Run).SetApplicable(root, _accumulators);
                    result.Add(Selected(ctx, doc, i + 1, uris.Count));
                }
            }
            else result.Add([.. _select.Evaluate(ctx.Dc)]);
        }
        finally { holder.Value = saved; }
        return result;
    }

    private List<IItem> Selected(ExecContext ctx, IItem context, int position, int size)
    {
        var fc = ctx.Fork();
        fc.Dc.ContextItem = context; fc.Dc.Position = position; fc.Dc.Size = size;
        ctx.Run.Current.Value = context;
        return [.. _select.Evaluate(fc.Dc)];
    }

    public bool SortBeforeMerge => _sortBeforeMerge;
}

/// <summary><c>xsl:merge</c>: merges the (already sorted) inputs of its xsl:merge-source children and runs xsl:merge-action once per group of equal keys.</summary>
internal sealed class MergeInstruction(MergeSource[] sources, SequenceConstructor action) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var sources = new List<MergeSource>();
        SequenceConstructor? action = null;
        foreach (var child in el.Elements())
        {
            if (child.Name == XsltNs.Xsl + "merge-source") sources.Add(MergeSource.Compile(cc, child, scope.Enter(child)));
            else if (child.Name == XsltNs.Xsl + "merge-action") action = cc.Body(child, scope.Enter(child));
        }
        return new MergeInstruction(sources.ToArray(), action ?? SequenceConstructor.Empty);
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        // The keys of corresponding positions have to be defined alike in every source (XTDE2210).
        var resolved = sources[0].Resolve(ctx);
        var signature = sources[0].Signatures(ctx);
        for (int s = 1; s < sources.Length; s++)
        {
            var other = sources[s].Signatures(ctx);
            for (int k = 0; k < signature.Length; k++)
                if (signature[k] != other[k])
                    throw new XsltDynamicException("XTDE2210", $"The merge keys at position {k + 1} are defined differently in the merge sources ('{signature[k]}' and '{other[k]}')");
        }

        int Compare(MergeSource.Row a, MergeSource.Row b)
        {
            try
            {
                for (int k = 0; k < resolved.Length; k++)
                {
                    int c = resolved[k].Compare(a.Keys[k], b.Keys[k]);
                    if (c != 0) return resolved[k].Descending ? -c : c;
                }
                return 0;
            }
            catch (XsltDynamicException e) when (e.ErrorCode == "XTDE1030")
            {
                throw new XsltDynamicException("XTTE2230", "Merge keys that cannot be compared: " + e.Message);
            }
        }

        // Every merge input (one per item of for-each-item, per document of for-each-source, or the whole source) is sorted on its own.
        var inputs = new List<(int Source, List<MergeSource.Row> Rows)>();
        for (int s = 0; s < sources.Length; s++)
            foreach (var input in sources[s].Inputs(ctx, resolved))
            {
                var rows = input;
                if (sources[s].SortBeforeMerge) rows = StableSort(rows, Compare);
                else
                    for (int i = 1; i < rows.Count; i++)
                        if (Compare(rows[i - 1], rows[i]) > 0)
                            throw new XsltDynamicException("XTDE2220", "The input of an xsl:merge-source is not sorted on its merge keys");
                inputs.Add((s, rows));
            }

        var names = sources.Select(s => s.Name).ToArray();
        var pos = new int[inputs.Count];
        var merged = new List<(IItem First, MergeState State)>();
        while (true)
        {
            MergeSource.Row? min = null;
            for (int s = 0; s < inputs.Count; s++)
                if (pos[s] < inputs[s].Rows.Count && (min == null || Compare(inputs[s].Rows[pos[s]], min) < 0)) min = inputs[s].Rows[pos[s]];
            if (min == null) break;

            // The group: the items of every input whose key equals the least key, in the order of the inputs.
            var perSource = new List<IItem>[sources.Length];
            for (int s = 0; s < sources.Length; s++) perSource[s] = [];
            var all = new List<IItem>();
            for (int s = 0; s < inputs.Count; s++)
            {
                var (source, rows) = inputs[s];
                while (pos[s] < rows.Count && Compare(rows[pos[s]], min) == 0)
                {
                    perSource[source].Add(rows[pos[s]].Item);
                    all.Add(rows[pos[s]++].Item);
                }
            }
            var groups = perSource.Select(l => (ISequence)Seq.Of(l)).ToArray();
            var key = new List<IItem>();
            foreach (var atom in min.Atoms) if (atom != null) key.Add(atom);

            merged.Add((all[0], new MergeState(names, groups, Seq.Of(all), Seq.Of(key))));
        }

        // The action runs once per group with the first item of the group as the context item and the number of the group as the context position.
        var holder = ctx.Run.Current;
        var saved = holder.Value;
        try
        {
            for (int g = 0; g < merged.Count; g++)
            {
                var inner = ctx.Fork();
                inner.Dc.ContextItem = merged[g].First; inner.Dc.Position = g + 1; inner.Dc.Size = merged.Count;
                holder.Value = merged[g].First;
                inner.Bind(MergeState.VariableName, merged[g].State);
                action.Execute(inner, output);
            }
        }
        finally { holder.Value = saved; }
    }

    private static List<MergeSource.Row> StableSort(List<MergeSource.Row> rows, Comparison<MergeSource.Row> compare)
    {
        // A top-down merge sort: stable, and (unlike List.Sort) it lets the comparison's XTTE2230 reach the caller unwrapped.
        var a = rows.ToArray();
        var buffer = new MergeSource.Row[a.Length];
        Sort(0, a.Length);
        return [.. a];

        void Sort(int lo, int hi)
        {
            if (hi - lo < 2) return;
            int mid = (lo + hi) >>> 1;
            Sort(lo, mid);
            Sort(mid, hi);
            int i = lo, j = mid, k = lo;
            while (i < mid && j < hi) buffer[k++] = compare(a[j], a[i]) < 0 ? a[j++] : a[i++];
            while (i < mid) buffer[k++] = a[i++];
            while (j < hi) buffer[k++] = a[j++];
            Array.Copy(buffer, lo, a, lo, hi - lo);
        }
    }
}
