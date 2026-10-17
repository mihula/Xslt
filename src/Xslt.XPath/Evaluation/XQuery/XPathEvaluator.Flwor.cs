using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

internal static partial class XPathEvaluator
{
    /// <summary>
    /// FLWOR expression (XQuery 3.1 section 3.12). The tuple stream is the immutable <see cref="VarScope"/> chain: for/let/where/count/window
    /// clauses stream (recursion over the clause list), while <c>group by</c> and <c>order by</c> materialize the tuples of the
    /// preceding segment, transform them and start a new segment.
    /// </summary>
    private static ISequence EvalFlwor(Flwor e, DynamicContext c)
    {
        var run = new FlworRun(e, c);
        var saved = c.Scope;
        try { return run.Execute(); }
        finally { c.Scope = saved; }
    }

    private sealed class FlworRun(Flwor f, DynamicContext c)
    {
        private readonly FlworClause[] _clauses = f.Clauses;
        private List<VarScope?>? _collect;
        private Seq.Builder _result;
        private int[] _counters = [];
        private int _segmentEnd;
        private readonly long _maxSeq = c.Limits?.MaxSequenceLength ?? long.MaxValue;   // read once per FLWOR

        public ISequence Execute()
        {
            var tuples = new List<VarScope?> { c.Scope };
            int idx = 0, n = _clauses.Length;
            while (true)
            {
                int b = idx;
                while (b < n && _clauses[b] is not (GroupByClause or OrderByClause)) b++;
                _segmentEnd = b;
                _counters = new int[n];
                bool last = b == n;
                _collect = last ? null : new List<VarScope?>();
                foreach (var t in tuples)
                {
                    c.Scope = t;
                    Run(idx);
                }
                if (last) return _result.ToSequence();
                tuples = _collect!;
                tuples = _clauses[b] is GroupByClause g ? GroupBy(g, b, tuples) : OrderBy((OrderByClause)_clauses[b], tuples);
                idx = b + 1;
            }
        }

        private void Run(int i)
        {
            if (i == _segmentEnd)
            {
                c.TickBudget();   // R1: one step per tuple of the tuple stream
                if (_collect != null) _collect.Add(c.Scope);
                else AddAll(ref _result, Eval(f.Return, c));
                if (_maxSeq != long.MaxValue && (_collect?.Count ?? _result.Count) > _maxSeq) Xslt.XPath.Security.LimitChecks.Sequence(_collect?.Count ?? _result.Count, _maxSeq);   // SEC5
                return;
            }
            var saved = c.Scope;
            switch (_clauses[i])
            {
                case ForClause fc:
                {
                    var seq = Eval(fc.In, c);
                    int n = seq.Count;
                    if (n == 0 && fc.AllowingEmpty)
                    {
                        CheckType(Seq.Empty, fc.Type, c);
                        var s = new VarScope(fc.Var, Seq.Empty, saved);
                        if (fc.PositionVar is { } pv0) s = new VarScope(pv0, XsInteger.Of(0), s);
                        c.Scope = s;
                        Run(i + 1);
                        break;
                    }
                    for (int k = 0; k < n; k++)
                    {
                        c.TickBudget();   // R1: one step per iteration of a for clause (also when the rest of the tuple is filtered out)
                        var item = seq[k];
                        CheckType(item, fc.Type, c);
                        var s = new VarScope(fc.Var, item, saved);
                        if (fc.PositionVar is { } pv) s = new VarScope(pv, XsInteger.Of(k + 1), s);
                        c.Scope = s;
                        Run(i + 1);
                    }
                    break;
                }
                case LetClause lc:
                {
                    var v = Eval(lc.Value, c);
                    CheckType(v, lc.Type, c);
                    c.Scope = new VarScope(lc.Var, v, saved);
                    Run(i + 1);
                    break;
                }
                case WhereClause wc:
                    if (Atomics.EffectiveBooleanValue(Eval(wc.Condition, c))) Run(i + 1);
                    break;
                case CountClause cc:
                    c.Scope = new VarScope(cc.Var, XsInteger.Of(++_counters[i]), saved);
                    Run(i + 1);
                    break;
                case WindowClause wcl:
                    RunWindow(wcl, i);
                    break;
                default:
                    throw new XPathDynamicException("XPST0003", "Unsupported FLWOR clause");
            }
            c.Scope = saved;
        }

        private static void CheckType(ISequence v, SequenceType? t, DynamicContext c)
        {
            if (t != null && !Matches(v, t, c.Schema))
                throw new XPathDynamicException("XPTY0004", "The value bound by a FLWOR clause does not match the declared type");
        }

        // ------------------------------------------------------------------ windows

        private VarScope? BindCondition(VarScope? scope, in WindowCondition w, ISequence items, int pos)
        {
            if (w.Current is { } cur) scope = new VarScope(cur, items[pos], scope);
            if (w.Position is { } p) scope = new VarScope(p, XsInteger.Of(pos + 1), scope);
            if (w.Previous is { } prev) scope = new VarScope(prev, pos > 0 ? items[pos - 1] : Seq.Empty, scope);
            if (w.Next is { } next) scope = new VarScope(next, pos < items.Count - 1 ? items[pos + 1] : Seq.Empty, scope);
            return scope;
        }

        private void RunWindow(WindowClause w, int i)
        {
            var baseScope = c.Scope;
            var items = Eval(w.In, c);
            int n = items.Count;
            int s = 0;
            while (s < n)
            {
                c.TickBudget();   // R1: one step per candidate window start
                var startScope = BindCondition(baseScope, w.Start, items, s);
                c.Scope = startScope;
                if (!Atomics.EffectiveBooleanValue(Eval(w.Start.When, c))) { s++; continue; }
                int e = -1;
                VarScope? endScope = startScope;
                if (w.End is { } end)
                {
                    for (int j = s; j < n; j++)
                    {
                        c.TickBudget();   // R1
                        var es = BindCondition(startScope, end, items, j);
                        c.Scope = es;
                        if (Atomics.EffectiveBooleanValue(Eval(end.When, c))) { e = j; endScope = es; break; }
                    }
                    if (e < 0)
                    {
                        if (w.OnlyEnd) { s++; continue; }
                        e = n - 1;
                        endScope = BindCondition(startScope, end, items, e);
                    }
                }
                else
                {
                    // No end condition: the window extends to the end of the input; a tumbling window ends before the next item that satisfies the start condition.
                    e = n - 1;
                    if (!w.Sliding)
                        for (int j = s + 1; j < n; j++)
                        {
                            c.Scope = BindCondition(baseScope, w.Start, items, j);
                            if (Atomics.EffectiveBooleanValue(Eval(w.Start.When, c))) { e = j - 1; break; }
                        }
                }

                var window = new IItem[e - s + 1];
                for (int k = s; k <= e; k++) window[k - s] = items[k];
                ISequence wseq = Seq.Of(window);
                CheckType(wseq, w.Type, c);
                // Bind the window variable beneath the start/end variables so that all of them are visible downstream.
                c.Scope = RebindOnTop(baseScope, w, wseq, items, s, e);
                Run(i + 1);
                s = w.Sliding || e < s ? s + 1 : e + 1;
            }
        }

        private VarScope? RebindOnTop(VarScope? baseScope, WindowClause w, ISequence window, ISequence items, int s, int e)
        {
            var scope = new VarScope(w.Var, window, baseScope);
            scope = BindCondition(scope, w.Start, items, s);
            if (w.End is { } end) scope = BindCondition(scope, end, items, e);
            return scope;
        }

        // ------------------------------------------------------------------ group by

        private static ISequence? Lookup(VarScope? scope, QName name)
        {
            for (var s = scope; s != null; s = s.Parent)
                if (s.Name == name) return s.Value;
            return null;
        }

        private XPathCollation? ResolveCollation(string? uri)
        {
            if (uri == null) return c.Static.NonCodepointDefaultCollation;
            var k = c.Static.Collations.TryResolve(uri, c.Static.BaseUri)
                ?? throw new XPathDynamicException("XQST0076", $"Unsupported collation \"{uri}\"");
            return k is CodepointCollation ? null : k;
        }

        private sealed class Group(VarScope? first)
        {
            public readonly VarScope? First = first;
            public readonly List<VarScope?> Members = [];
            public IAtomicValue?[] Keys = [];
        }

        private List<VarScope?> GroupBy(GroupByClause g, int clauseIndex, List<VarScope?> tuples)
        {
            var specs = g.Specs;
            // A grouping variable that is bound again by a later spec shadows the earlier one, which then no longer takes part in the grouping (QT3 group-013, group-016).
            if (specs.Length > 1 && specs.Where((s, i) => specs.Skip(i + 1).Any(t => t.Var == s.Var)).Any())
                specs = specs.Where((s, i) => !specs.Skip(i + 1).Any(t => t.Var == s.Var)).ToArray();
            var maps = new AtomicMap<int>[specs.Length];
            var ids = new int[specs.Length];
            for (int k = 0; k < specs.Length; k++)
                maps[k] = new AtomicMap<int>(ResolveCollation(specs[k].Collation) ?? CodepointCollation.Instance, nanEqualsNan: true);

            var groups = new Dictionary<string, Group>();
            var ordered = new List<Group>();
            var keyBuf = new System.Text.StringBuilder();
            foreach (var t in tuples)
            {
                c.Scope = t;
                var keys = new IAtomicValue?[specs.Length];
                keyBuf.Clear();
                for (int k = 0; k < specs.Length; k++)
                {
                    ref readonly var sp = ref specs[k];
                    var raw = sp.Value != null ? Eval(sp.Value, c) : Lookup(t, sp.Var) ?? Seq.Empty;
                    var atoms = Atomics.Atomize(raw);
                    if (atoms.Length > 1) throw new XPathDynamicException("XPTY0004", "A grouping key must be a single atomic value or empty");
                    if (sp.Type != null)
                    {
                        ISequence typed = atoms.Length == 0 ? Seq.Empty : atoms[0];
                        if (!Matches(typed, sp.Type, c.Schema)) throw new XPathDynamicException("XPTY0004", "The grouping key does not match the declared type");
                    }
                    int id;
                    if (atoms.Length == 0) { id = -1; keys[k] = null; }
                    else
                    {
                        keys[k] = atoms[0];
                        int next = ids[k];
                        id = maps[k].GetOrAdd(atoms[0], () => next, out bool added);
                        if (added) ids[k]++;
                    }
                    keyBuf.Append(id).Append(',');
                }
                var key = keyBuf.ToString();
                if (!groups.TryGetValue(key, out var grp))
                {
                    grp = new Group(t) { Keys = keys };
                    groups[key] = grp;
                    ordered.Add(grp);
                }
                grp.Members.Add(t);
            }

            // Variables of the preceding clauses, in binding order; those that are not grouping variables are rebound to the concatenation.
            var names = new List<QName>();
            for (int i = 0; i < clauseIndex; i++) CollectVars(_clauses[i], names);
            var grouping = new HashSet<QName>(specs.Select(s => s.Var));
            var rebound = names.Where(n => !grouping.Contains(n)).Distinct().ToList();

            var result = new List<VarScope?>(ordered.Count);
            foreach (var grp in ordered)
            {
                VarScope? scope = _initialScope;
                foreach (var name in rebound)
                {
                    var b = new Seq.Builder();
                    foreach (var m in grp.Members)
                        if (Lookup(m, name) is { } v) b.AddRange(v);
                    scope = new VarScope(name, b.ToSequence(), scope);
                }
                for (int k = 0; k < specs.Length; k++)
                    scope = new VarScope(specs[k].Var, grp.Keys[k] is { } kv ? (ISequence)kv : Seq.Empty, scope);
                result.Add(scope);
            }
            return result;
        }

        private VarScope? _initialScope = c.Scope;

        private static void CollectVars(FlworClause cl, List<QName> names)
        {
            switch (cl)
            {
                case ForClause fc:
                    names.Add(fc.Var);
                    if (fc.PositionVar is { } p) names.Add(p);
                    break;
                case LetClause lc: names.Add(lc.Var); break;
                case CountClause cc: names.Add(cc.Var); break;
                case GroupByClause gc: foreach (var s in gc.Specs) names.Add(s.Var); break;
                case WindowClause w:
                    names.Add(w.Var);
                    AddCondVars(w.Start, names);
                    if (w.End is { } e) AddCondVars(e, names);
                    break;
            }
        }

        private static void AddCondVars(in WindowCondition w, List<QName> names)
        {
            if (w.Current is { } a) names.Add(a);
            if (w.Position is { } b) names.Add(b);
            if (w.Previous is { } p) names.Add(p);
            if (w.Next is { } n) names.Add(n);
        }

        // ------------------------------------------------------------------ order by

        private List<VarScope?> OrderBy(OrderByClause o, List<VarScope?> tuples)
        {
            int n = tuples.Count, m = o.Specs.Length;
            var colls = new XPathCollation?[m];
            for (int k = 0; k < m; k++) colls[k] = ResolveCollation(o.Specs[k].Collation);
            if (n < 2)
            {
                // Keys are still evaluated for their errors (XPTY0004).
                foreach (var t in tuples) { c.Scope = t; for (int k = 0; k < m; k++) OrderKey(o.Specs[k]); }
                return tuples;
            }
            var keys = new IAtomicValue?[n][];
            for (int i = 0; i < n; i++)
            {
                c.Scope = tuples[i];
                keys[i] = new IAtomicValue?[m];
                for (int k = 0; k < m; k++) keys[i][k] = OrderKey(o.Specs[k]);
            }
            var idx = new int[n];
            for (int i = 0; i < n; i++) idx[i] = i;
            var tmp = new int[n];
            MergeSort(idx, tmp, 0, n, (x, y) => CompareTuples(o, keys[x], keys[y], colls));
            var result = new List<VarScope?>(n);
            for (int i = 0; i < n; i++) result.Add(tuples[idx[i]]);
            return result;
        }

        private IAtomicValue? OrderKey(in OrderSpec spec)
        {
            var atoms = Atomics.Atomize(Eval(spec.Key, c));
            if (atoms.Length > 1) throw new XPathDynamicException("XPTY0004", "An order by key must be a single atomic value or empty");
            if (atoms.Length == 0) return null;
            var v = atoms[0];
            return v is XsUntypedAtomic ? XsString.Of(v.StringValue) : v;
        }

        private static bool IsNaNValue(IAtomicValue v) => v is XsDouble { Value: double d } && double.IsNaN(d) || v is XsFloat { Value: float f } && float.IsNaN(f);

        private static int CompareTuples(OrderByClause o, IAtomicValue?[] x, IAtomicValue?[] y, XPathCollation?[] colls)
        {
            for (int k = 0; k < x.Length; k++)
            {
                var spec = o.Specs[k];
                bool greatest = spec.EmptyGreatest ?? false;
                int cmp = CompareKey(x[k], y[k], greatest, colls[k]);
                if (cmp != 0) return spec.Descending ? -cmp : cmp;
            }
            return 0;
        }

        private static int Rank(IAtomicValue? v, bool greatest) =>
            v == null ? (greatest ? 2 : -2) : IsNaNValue(v) ? (greatest ? 1 : -1) : 0;

        private static int CompareKey(IAtomicValue? a, IAtomicValue? b, bool greatest, XPathCollation? coll)
        {
            int ra = Rank(a, greatest), rb = Rank(b, greatest);
            if (ra != 0 || rb != 0) return ra.CompareTo(rb);
            return Atomics.Compare(a!, b!, coll);
        }

        private static void MergeSort(int[] idx, int[] tmp, int lo, int hi, Func<int, int, int> cmp)
        {
            if (hi - lo < 2) return;
            int mid = (lo + hi) / 2;
            MergeSort(idx, tmp, lo, mid, cmp);
            MergeSort(idx, tmp, mid, hi, cmp);
            int l = lo, r = mid, o = lo;
            while (l < mid && r < hi)
                tmp[o++] = cmp(idx[r], idx[l]) < 0 ? idx[r++] : idx[l++];
            while (l < mid) tmp[o++] = idx[l++];
            while (r < hi) tmp[o++] = idx[r++];
            Array.Copy(tmp, lo, idx, lo, hi - lo);
        }
    }
}
