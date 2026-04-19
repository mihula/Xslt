using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Runtime;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Sorting;

/// <summary>
/// The <c>xsl:sort</c> children of an instruction (xsl:for-each, xsl:apply-templates, xsl:for-each-group, xsl:perform-sort)
/// compiled once. <see cref="Sort"/> orders an item sequence, <see cref="Order"/> computes the permutation (used for groups).
/// The sort is stable and runs in O(N log N): every sort key is evaluated once per item.
/// </summary>
internal sealed partial class Sorter
{
    private readonly SortKey[] _keys;

    private Sorter(SortKey[] keys) { _keys = keys; }

    public static bool IsSort(XNode n) => n is XElement e && e.Name == XsltNs.Xsl + "sort";

    /// <summary>Returns null when <paramref name="parent"/> has no xsl:sort children.</summary>
    public static Sorter? Compile(CompileContext cc, XElement parent, Scope scope)
    {
        var keys = new List<SortKey>();
        bool otherSeen = false;
        foreach (var node in parent.Nodes())
        {
            if (node is XElement e && e.Name == XsltNs.Xsl + "sort")
            {
                if (otherSeen) throw new XsltStaticException("XTSE0010", "xsl:sort must come before any other content of its parent");
                if (keys.Count > 0 && e.Attribute("stable") != null)
                    throw new XsltStaticException("XTSE1017", "The stable attribute is only allowed on the first xsl:sort");
                keys.Add(SortKey.Compile(cc, e, scope.Enter(e)));
            }
            else if (node is XElement we && we.Name == XsltNs.Xsl + "with-param" || node is XComment || node is XProcessingInstruction) { }
            else if (node is XText t && string.IsNullOrWhiteSpace(t.Value)) { }
            else otherSeen = true;
        }
        return keys.Count == 0 ? null : new Sorter(keys.ToArray());
    }

    /// <summary>Sorts <paramref name="items"/>; sort keys are evaluated with each item as context item (position and size from the input order).</summary>
    public ISequence Sort(ExecContext ctx, ISequence items)
    {
        var order = Order(ctx, items, null);
        var b = new Seq.Builder();
        foreach (int i in order) b.Add(items[i]);
        return b.ToSequence();
    }

    /// <summary>
    /// Computes the sorted order of <paramref name="focusItems"/> as indexes into it. <paramref name="enter"/> runs after the focus
    /// is set to item i and before its keys are evaluated (xsl:for-each-group sets the current group there).
    /// </summary>
    public int[] Order(ExecContext ctx, ISequence focusItems, Action<int>? enter)
    {
        int n = focusItems.Count;
        ctx = ctx.WithoutCurrentRule();   // sort keys are evaluated without a current template rule
        var resolved = new ResolvedKey[_keys.Length];
        for (int k = 0; k < _keys.Length; k++) resolved[k] = _keys[k].Resolve(ctx);

        var rows = new Row[n];
        var dc = ctx.Dc;
        var holder = ctx.Run.Current;
        var savedItem = dc.ContextItem; int savedPos = dc.Position, savedSize = dc.Size;
        var savedCurrent = holder.Value;
        try
        {
            for (int i = 0; i < n; i++)
            {
                var item = focusItems[i];
                dc.ContextItem = item; dc.Position = i + 1; dc.Size = n;
                holder.Value = item;
                enter?.Invoke(i);
                var vals = new KeyValue[_keys.Length];
                for (int k = 0; k < _keys.Length; k++) vals[k] = _keys[k].Evaluate(ctx, resolved[k]);
                rows[i] = new Row(i, vals);
            }
        }
        finally
        {
            dc.ContextItem = savedItem; dc.Position = savedPos; dc.Size = savedSize;
            holder.Value = savedCurrent;
        }

        if (n > 1)
        {
            MergeSort(rows, (a, b) =>
            {
                for (int k = 0; k < resolved.Length; k++)
                {
                    int c = resolved[k].Compare(a.Keys[k], b.Keys[k]);
                    if (c != 0) return resolved[k].Descending ? -c : c;
                }
                return 0;
            });
        }
        var result = new int[n];
        for (int i = 0; i < n; i++) result[i] = rows[i].Index;
        return result;
    }

    /// <summary>Stable O(n log n) merge sort. (Array.Sort is not stable and wraps exceptions of the comparison, which would hide XTDE1030.)</summary>
    private static void MergeSort(Row[] a, Comparison<Row> compare)
    {
        var tmp = new Row[a.Length];
        Sort(a, tmp, 0, a.Length);

        void Sort(Row[] src, Row[] buf, int lo, int hi)
        {
            if (hi - lo < 2) return;
            int mid = (lo + hi) >>> 1;
            Sort(src, buf, lo, mid);
            Sort(src, buf, mid, hi);
            if (compare(src[mid - 1], src[mid]) <= 0) return;   // already in order
            int i = lo, j = mid, k = lo;
            while (i < mid && j < hi) buf[k++] = compare(src[j], src[i]) < 0 ? src[j++] : src[i++];
            while (i < mid) buf[k++] = src[i++];
            while (j < hi) buf[k++] = src[j++];
            Array.Copy(buf, lo, src, lo, hi - lo);
        }
    }

    private sealed record Row(int Index, KeyValue[] Keys);

    internal enum DataKind { Natural, Text, Number }

    /// <summary>The value of one sort key for one item.</summary>
    internal readonly record struct KeyValue(string? Text, double Number, IAtomicValue? Atom);

    /// <summary>The run-time values of the attributes of one xsl:sort.</summary>
    internal sealed class ResolvedKey(bool descending, DataKind kind, XPathCollation? collation, string? collationError)
    {
        public bool Descending { get; } = descending;
        public DataKind Kind { get; } = kind;
        public XPathCollation Collation => collation ?? throw new XsltDynamicException("XTDE1035", collationError ?? "Unknown collation");

        public int Compare(in KeyValue a, in KeyValue b)
        {
            switch (Kind)
            {
                case DataKind.Number: return CompareDouble(a.Number, b.Number);
                case DataKind.Text: return Collation.Compare(a.Text!, b.Text!);
                default:
                    if (a.Atom == null) return b.Atom == null ? 0 : -1;   // an empty key sorts before every value
                    if (b.Atom == null) return 1;
                    return CompareNatural(a.Atom, b.Atom);
            }
        }

        private int CompareNatural(IAtomicValue a, IAtomicValue b)
        {
            if (IsStringLike(a) && IsStringLike(b)) return Collation.Compare(a.StringValue, b.StringValue);
            try { return Atomics.Compare(a, b); }
            catch (XPathException e) { throw new XsltDynamicException("XTDE1030", $"Sort keys of type {a.Type} and {b.Type} cannot be compared: {e.Message}"); }
        }

        private static bool IsStringLike(IAtomicValue v) => v.Type is XsType.String or XsType.UntypedAtomic or XsType.AnyUri || Atomics.IsStringFamily(v.Type);

        private static int CompareDouble(double x, double y)
        {
            // NaN sorts before every other number and equals itself.
            bool nx = double.IsNaN(x), ny = double.IsNaN(y);
            if (nx || ny) return nx && ny ? 0 : nx ? -1 : 1;
            return x < y ? -1 : x > y ? 1 : 0;
        }
    }

    /// <summary>One compiled xsl:sort.</summary>
    internal sealed class SortKey
    {
        private XPathExpression? _select;
        private SequenceConstructor? _body;
        private Attr _lang = null!, _order = null!, _caseOrder = null!, _dataType = null!, _collation = null!;
        private XPathCollation _defaultCollation = null!;
        private string _baseUri = "";
        private bool _compat;   // backwards-compatible behaviour: only the first item of a sort key value counts

        public static SortKey Compile(CompileContext cc, XElement el, Scope scope)
        {
            var key = new SortKey();
            key._select = cc.OptionalXPath(el, "select", scope);
            bool hasContent = el.Nodes().Any();
            if (key._select != null && hasContent)
                throw new XsltStaticException("XTSE1015", "xsl:sort has both a select attribute and content");
            if (key._select == null && hasContent) key._body = cc.Body(el, scope);
            key._lang = Attr.Compile(cc, el, "lang", scope, v => LangPattern().IsMatch(v) || v.Length == 0);
            key._order = Attr.Compile(cc, el, "order", scope, v => v is "ascending" or "descending");
            key._caseOrder = Attr.Compile(cc, el, "case-order", scope, v => v is "upper-first" or "lower-first");
            key._dataType = Attr.Compile(cc, el, "data-type", scope, v => v is "text" or "number" || IsQName(v));
            key._collation = Attr.Compile(cc, el, "collation", scope, v => true);
            Attr.Compile(cc, el, "stable", scope, v => v is "yes" or "no");
            key._baseUri = scope.Ns.BaseUri;
            key._compat = Variables.Compat.IsBackwardsCompatible(el);
            key._defaultCollation = CollationScope.DefaultFor(el, scope);
            return key;
        }

        /// <summary>The effective values of the AVT attributes (order, data-type, collation, lang, case-order): xsl:merge requires them to be the same for corresponding keys of all its sources (XTDE2210).</summary>
        public string Signature(ExecContext ctx) =>
            string.Join("|", _order.Get(ctx) ?? "ascending", _dataType.Get(ctx), _collation.Get(ctx), _lang.Get(ctx), _caseOrder.Get(ctx));

        public ResolvedKey Resolve(ExecContext ctx)
        {
            string? order = _order.Get(ctx);
            string? dt = _dataType.Get(ctx);
            var kind = dt switch { "text" => DataKind.Text, "number" => DataKind.Number, _ => DataKind.Natural };
            XPathCollation? coll = null;
            string? error = null;
            if (kind != DataKind.Number)
            {
                string? uri = _collation.Get(ctx);
                if (uri != null)
                {
                    coll = Collations.TryResolve(uri, _baseUri);
                    if (coll == null) error = $"The collation '{uri}' is not supported";
                }
                else
                {
                    string? lang = _lang.Get(ctx), caseOrder = _caseOrder.Get(ctx);
                    coll = string.IsNullOrEmpty(lang) && caseOrder == null ? _defaultCollation : Collations.ForLang(lang, caseOrder);
                }
            }
            if (kind != DataKind.Number && coll == null)
                throw new XsltDynamicException("XTDE1035", error ?? "Unknown collation");
            return new ResolvedKey(order == "descending", kind, coll, error);
        }

        public KeyValue Evaluate(ExecContext ctx, ResolvedKey rk) => Evaluate(ctx, rk, out _);

        /// <summary>As the two-argument overload, also returning the atomized key value itself (null for an empty key); xsl:merge needs it for current-merge-key().</summary>
        public KeyValue Evaluate(ExecContext ctx, ResolvedKey rk, out IAtomicValue? atom)
        {
            ISequence value = _select != null ? _select.Evaluate(ctx.Dc) : _body != null ? _body.Evaluate(ctx) : ctx.Dc.ContextItem ?? Seq.Empty;
            var atoms = Atomics.Atomize(value);
            if (atoms.Length > 1 && _compat) atoms = [atoms[0]];
            if (atoms.Length > 1)
                throw new XsltDynamicException("XTTE1020", "A sort key value is a sequence of more than one item");
            atom = atoms.Length == 0 ? null : atoms[0];
            switch (rk.Kind)
            {
                case DataKind.Number:
                    return new KeyValue(null, atoms.Length == 0 ? double.NaN : ToNumber(atoms[0]), null);
                case DataKind.Text:
                    return new KeyValue(atoms.Length == 0 ? "" : atoms[0].StringValue, 0, null);
                default:
                    return new KeyValue(null, 0, atoms.Length == 0 ? null : atoms[0]);
            }
        }

        private static double ToNumber(IAtomicValue v)
        {
            if (v is XsDouble d) return d.Value;
            return Atomics.TryCast(v, XsType.Double, out var r) && r is XsDouble dd ? dd.Value : double.NaN;
        }

        private static bool IsQName(string v) => XsltNs.IsNCName(v) || (v.IndexOf(':') is var i and > 0 && XsltNs.IsNCName(v[..i]) && XsltNs.IsNCName(v[(i + 1)..]));
    }

    /// <summary>An attribute that is an AVT: constants are validated statically (XTSE0020), computed values dynamically (XTDE0030).</summary>
    private sealed class Attr
    {
        private Avt? _avt;
        private string? _constant;
        private Func<string, bool> _valid = null!;
        private string _name = "";

        public static Attr Compile(CompileContext cc, XElement el, XName name, Scope scope, Func<string, bool> valid)
        {
            var a = new Attr { _valid = valid, _name = name.LocalName };
            var attr = el.Attribute(name);
            if (attr == null) return a;
            var avt = Avt.Compile(cc, attr.Value, scope, el);
            if (avt.IsConstant)
            {
                string v = avt.Constant.Trim();
                if (!valid(v)) throw new XsltStaticException("XTSE0020", $"Invalid value '{attr.Value}' of the attribute {name.LocalName} of xsl:sort");
                a._constant = v;
            }
            else a._avt = avt;
            return a;
        }

        public string? Get(ExecContext ctx)
        {
            if (_avt == null) return _constant;
            string v = _avt.Evaluate(ctx).Trim();
            if (!_valid(v)) throw new XsltDynamicException("XTDE0030", $"Invalid value '{v}' of the attribute {_name} of xsl:sort");
            return v;
        }
    }

    [GeneratedRegex("^[A-Za-z]{1,8}(-[A-Za-z0-9]{1,8})*$")]
    private static partial Regex LangPattern();
}

/// <summary>Compile-time lookup of <c>default-collation</c> (inherited from ancestors like any standard attribute).</summary>
internal static class CollationScope
{
    public static XPathCollation DefaultFor(XElement el, Scope scope)
    {
        for (var e = el; e != null; e = e.Parent)
        {
            var a = e.Attribute(e.Name.Namespace == XsltNs.Xsl ? "default-collation" : XsltNs.Xsl + "default-collation");
            if (a == null) continue;
            return Collations.TryResolveList(a.Value, scope.Ns.BaseUri)
                ?? throw new XsltStaticException("XTSE0125", $"None of the collations in default-collation=\"{a.Value}\" is supported");
        }
        return Collations.Codepoint;
    }
}
