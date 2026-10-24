using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Functions;

/// <summary>Boolean, numeric, aggregate, sequence, node and diagnostic functions of XPath 2.0 / F&amp;O.</summary>
internal static class CoreFunctions
{
    public static void Register(FunctionLibrary l)
    {
        // ---- boolean
        l.RegisterFn("true", 0, 0, static (_, _) => XsBoolean.True);
        l.RegisterFn("false", 0, 0, static (_, _) => XsBoolean.False);
        l.RegisterFn("boolean", 1, 1, static (_, a) => XsBoolean.Of(Atomics.EffectiveBooleanValue(a[0])));
        l.RegisterFn("not", 1, 1, static (_, a) => XsBoolean.Of(!Atomics.EffectiveBooleanValue(a[0])));

        // ---- focus
        l.RegisterFn("position", 0, 0, static (c, _) => { Conv.ContextItem(c); return XsInteger.Of(c.Position); });
        l.RegisterFn("last", 0, 0, static (c, _) => { Conv.ContextItem(c); return XsInteger.Of(c.Size); });

        // ---- string(), number(), data()
        l.RegisterFn("string", 0, 1, static (c, a) =>
        {
            if (a.Length == 0) return XsString.Of(Conv.ContextItem(c).StringValue);
            var s = a[0];
            if (s.Count == 0) return XsString.Empty;
            if (s.Count > 1) throw Conv.TypeError("fn:string", "a sequence of more than one item is not allowed as the argument");
            return XsString.Of(s[0].StringValue);
        });
        l.RegisterFn("number", 0, 1, static (c, a) => Number(a.Length == 0 ? Conv.ContextItem(c) : a[0]));
        l.RegisterFn("data", 1, 1, static (_, a) => Atomics.AtomizeToSequenceTyped(a[0]));

        // ---- sequences: cardinality
        l.RegisterFn("count", 1, 1, static (_, a) => XsInteger.Of(a[0].Count));
        l.RegisterFn("empty", 1, 1, static (_, a) => XsBoolean.Of(a[0].Count == 0));
        l.RegisterFn("exists", 1, 1, static (_, a) => XsBoolean.Of(a[0].Count != 0));
        l.RegisterFn("zero-or-one", 1, 1, static (_, a) =>
            a[0].Count <= 1 ? a[0] : throw new XPathDynamicException("FORG0003", "fn:zero-or-one called with a sequence containing more than one item"));
        l.RegisterFn("one-or-more", 1, 1, static (_, a) =>
            a[0].Count >= 1 ? a[0] : throw new XPathDynamicException("FORG0004", "fn:one-or-more called with a sequence containing no items"));
        l.RegisterFn("exactly-one", 1, 1, static (_, a) =>
            a[0].Count == 1 ? a[0] : throw new XPathDynamicException("FORG0005", "fn:exactly-one called with a sequence containing zero or more than one item"));
        l.RegisterFn("unordered", 1, 1, static (_, a) => a[0]);

        // ---- sequences: manipulation
        l.RegisterFn("reverse", 1, 1, static (_, a) => Reverse(a[0]));
        l.RegisterFn("subsequence", 2, 3, static (_, a) => Subsequence(a));
        l.RegisterFn("insert-before", 3, 3, static (_, a) => InsertBefore(a));
        l.RegisterFn("remove", 2, 2, static (_, a) => Remove(a));
        l.RegisterFn("index-of", 2, 3, static (_, a) => IndexOf(a));
        l.RegisterFn("distinct-values", 1, 2, static (_, a) => DistinctValues(a[0]));
        l.RegisterFn("deep-equal", 2, 3, static (_, a) => XsBoolean.Of(DeepEqualSeq(a[0], a[1])));

        // ---- aggregates
        l.RegisterFn("sum", 1, 2, static (_, a) => Sum(a));
        l.RegisterFn("avg", 1, 1, static (_, a) => Avg(a[0]));
        l.RegisterFn("min", 1, 2, static (c, a) => MinMax(a[0], false, c.Static.LanguageVersion >= XPathLanguageVersion.XPath31));
        l.RegisterFn("max", 1, 2, static (c, a) => MinMax(a[0], true, c.Static.LanguageVersion >= XPathLanguageVersion.XPath31));

        // ---- numeric
        l.RegisterFn("abs", 1, 1, static (_, a) => Abs(a[0]));
        l.RegisterFn("ceiling", 1, 1, static (_, a) => Ceiling(a[0]));
        l.RegisterFn("floor", 1, 1, static (_, a) => Floor(a[0]));
        l.RegisterFn("round", 1, 1, static (_, a) => Round(a[0]));
        l.RegisterFn("round-half-to-even", 1, 2, static (_, a) => RoundHalfToEven(a));

        // ---- nodes
        l.RegisterFn("name", 0, 1, static (c, a) =>
        {
            var n = Conv.NodeOrContext(c, a, "fn:name");
            return n == null || !n.HasName ? XsString.Empty : XsString.Of(NodeName(n));
        });
        l.RegisterFn("local-name", 0, 1, static (c, a) =>
        {
            var n = Conv.NodeOrContext(c, a, "fn:local-name");
            return n == null || !n.HasName ? XsString.Empty : XsString.Of(n.Name.Local);
        });
        l.RegisterFn("namespace-uri", 0, 1, static (c, a) =>
        {
            var n = Conv.NodeOrContext(c, a, "fn:namespace-uri");
            return n == null || !n.HasName ? XsAnyUri.Of("") : XsAnyUri.Of(n.Name.Namespace);
        });
        l.RegisterFn("node-name", 1, 1, static (c, a) =>
        {
            var n = Conv.NodeOrContext(c, a, "fn:node-name");
            return n == null || !n.HasName ? Seq.Empty : XsQName.Of(n.Name);
        });
        l.RegisterFn("root", 0, 1, static (c, a) =>
        {
            var n = Conv.NodeOrContext(c, a, "fn:root");
            if (n == null) return Seq.Empty;
            while (n.Parent != null) n = n.Parent;
            return n;
        });
        l.RegisterFn("base-uri", 0, 1, static (c, a) =>
        {
            var n = Conv.NodeOrContext(c, a, "fn:base-uri");
            string? uri = n == null ? null : EffectiveBaseUri(n);
            return uri == null ? Seq.Empty : XsAnyUri.Of(uri);
        });
        l.RegisterFn("id", 1, 2, static (c, a) => Id(c, a));
        l.RegisterFn("idref", 1, 2, static (c, a) => IdRef(c, a));
        l.RegisterFn("nilled", 1, 1, static (_, a) =>
        {
            // Only a schema-validated element can be nilled (xsi:nil on a nillable declaration). Non-element nodes yield the empty sequence (F&O 14.1.8).
            if (a[0].Count == 0) return Seq.Empty;
            if (a[0].Count > 1 || a[0][0] is not INode n) throw Conv.TypeError("fn:nilled", "expected a single node");
            return n.Kind == NodeKind.Element ? XsBoolean.Of(n is Xdm.Nodes.XdmNode { IsNilled: true }) : Seq.Empty;
        });
        l.RegisterFn("lang", 1, 2, static (c, a) => Lang(c, a));

        // ---- diagnostics
        l.RegisterFn("trace", 2, 2, static (c, a) =>
        {
            c.TraceHandler?.Invoke(Conv.StringOrEmpty(a[1], "fn:trace"), a[0]);
            return a[0];
        });
        l.RegisterFn("error", 0, 3, static (c, a) => throw RaiseError(a, c.Static.LanguageVersion >= XPathLanguageVersion.XPath31));
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>The base URI of a node: the document's, adjusted by <c>xml:base</c> attributes on the element and its ancestors (RFC 3986 resolution).</summary>
    internal static string? EffectiveBaseUri(INode n)
    {
        if (n.Kind is not (NodeKind.Element or NodeKind.Document))
        {
            if (n.Parent is { } p) return EffectiveBaseUri(p);
            return n is XdmNode xn ? xn.BaseUri : null;
        }
        string? parentBase = n.Parent is { } pp ? EffectiveBaseUri(pp) : (n as XdmNode)?.BaseUri;
        if (n.Kind != NodeKind.Element) return parentBase;
        foreach (var a in n.Attributes)
        {
            if (a.Name.Local != "base" || a.Name.Namespace != "http://www.w3.org/XML/1998/namespace") continue;
            string v = a.StringValue.Trim();
            if (Uri.TryCreate(v, UriKind.Absolute, out _)) return v;
            if (parentBase != null && Uri.TryCreate(parentBase, UriKind.Absolute, out var b) && Uri.TryCreate(b, v, out var r)) return r.OriginalString;
            return v;
        }
        return parentBase;
    }

    internal static string NodeName(INode n) => n.Kind == NodeKind.ProcessingInstruction ? n.Name.Local : n.Name.ToString();

    private static ISequence Number(ISequence arg)
    {
        int n = arg.Count;
        if (n == 0) return new XsDouble(double.NaN);
        if (n > 1) throw Conv.TypeError("fn:number", "a sequence of more than one item is not allowed as the argument");
        var a = Atomics.AtomizeItem(arg[0]);
        if (a is XsDouble) return a;
        try { return Atomics.Cast(a, XsType.Double); }
        catch (XPathDynamicException) { return new XsDouble(double.NaN); }
    }

    private static ISequence Reverse(ISequence s)
    {
        int n = s.Count;
        if (n < 2) return s;
        var arr = new IItem[n];
        for (int i = 0; i < n; i++) arr[n - 1 - i] = s[i];
        return new ArraySequence(arr);
    }

    /// <summary>fn:round semantic on double: round half towards +infinity, keeps -0.</summary>
    internal static double RoundHalfUp(double x)
    {
        if (double.IsNaN(x) || double.IsInfinity(x) || x == 0 || Math.Abs(x) >= 4503599627370496.0) return x;
        double r = Math.Floor(x);
        double res = x - r >= 0.5 ? r + 1 : r;
        if (res == 0 && x < 0) return -0.0;
        return res;
    }

    private static ISequence Subsequence(ISequence[] a)
    {
        var src = a[0];
        double start = Conv.DoubleReq(a[1], "fn:subsequence");
        double len = a.Length > 2 ? Conv.DoubleReq(a[2], "fn:subsequence") : double.PositiveInfinity;
        double s = RoundHalfUp(start);
        double end = a.Length > 2 ? s + RoundHalfUp(len) : double.PositiveInfinity;
        if (double.IsNaN(s) || double.IsNaN(end)) return Seq.Empty;
        int n = src.Count;
        var b = new Seq.Builder();
        for (int i = 0; i < n; i++)
        {
            double p = i + 1;
            if (p >= s && p < end) b.Add(src[i]);
        }
        return b.ToSequence();
    }

    private static ISequence InsertBefore(ISequence[] a)
    {
        var target = a[0];
        long pos = Conv.IntegerReq(a[1], "fn:insert-before");
        var ins = a[2];
        int n = target.Count;
        if (ins.Count == 0) return target;
        if (pos < 1) pos = 1;
        if (pos > n) pos = n + 1;
        var b = new Seq.Builder();
        for (int i = 0; i < n; i++)
        {
            if (i + 1 == pos) b.AddRange(ins);
            b.Add(target[i]);
        }
        if (pos == n + 1) b.AddRange(ins);
        return b.ToSequence();
    }

    private static ISequence Remove(ISequence[] a)
    {
        var target = a[0];
        long pos = Conv.IntegerReq(a[1], "fn:remove");
        int n = target.Count;
        if (pos < 1 || pos > n) return target;
        var b = new Seq.Builder();
        for (int i = 0; i < n; i++)
            if (i + 1 != pos) b.Add(target[i]);
        return b.ToSequence();
    }

    // ---- equality helpers (eq semantics where incomparable types are simply unequal)

    private static bool IsStrLike(IAtomicValue v) => Atomics.IsStringFamily(v.Type) || v.Type is XsType.UntypedAtomic or XsType.AnyUri;

    private static bool IsNaN(IAtomicValue v) => v is XsDouble { Value: double d } && double.IsNaN(d) || v is XsFloat { Value: float f } && float.IsNaN(f);

    internal static bool AtomicEq(IAtomicValue a, IAtomicValue b, bool nanEqual)
    {
        if (AtomicTypes.IsNumeric(a))
        {
            if (!AtomicTypes.IsNumeric(b)) return false;
            if (IsNaN(a) || IsNaN(b)) return nanEqual && IsNaN(a) && IsNaN(b);
            return Atomics.ValueCompare(BinaryOp.ValEq, a, b);
        }
        if (IsStrLike(a)) return IsStrLike(b) && string.Equals(a.StringValue, b.StringValue, StringComparison.Ordinal);
        if (a is XsBoolean x) return b is XsBoolean y && x.Value == y.Value;
        if (a is XsQName q) return b is XsQName r && q.Value == r.Value;
        if (Atomics.IsDateTimeFamily(a.Type)) return Atomics.IsDateTimeFamily(b.Type) && Atomics.DateTimeEquals(a, b);
        if (a is XsBinary ba) return b is XsBinary bb && ba.ValueEquals(bb);
        return false;
    }

    private sealed class AtomEqualityComparer : IEqualityComparer<IAtomicValue>
    {
        public static readonly AtomEqualityComparer Instance = new();
        public bool Equals(IAtomicValue? x, IAtomicValue? y) => AtomicEq(x!, y!, true);
        public int GetHashCode(IAtomicValue v)
        {
            if (AtomicTypes.IsNumeric(v))
            {
                if (IsNaN(v)) return 1;
                // equal values of different numeric types (decimal vs float vs double) must hash alike: use the coarsest (float) form
                float d = (float)Conv.ToDouble(v);
                return d == 0 ? 0 : d.GetHashCode();
            }
            if (IsStrLike(v)) return v.StringValue.GetHashCode();
            if (v is XsBoolean b) return b.Value ? 2 : 3;
            if (Atomics.IsDateTimeFamily(v.Type)) return Atomics.DateTimeHash(v);
            if (v is XsQName q) return HashCode.Combine(q.Value.Namespace, q.Value.Local);   // equality ignores the prefix
            return v.StringValue.GetHashCode();
        }
    }

    private static ISequence IndexOf(ISequence[] a)
    {
        var seq = Atomics.AtomizeToSequence(a[0]);
        var search = a[1];
        if (search.Count != 1) throw Conv.TypeError("fn:index-of", "the search value must be a single atomic value");
        var s = Atomics.AtomizeItem(search[0]);
        var b = new Seq.Builder();
        for (int i = 0; i < seq.Count; i++)
            if (AtomicEq((IAtomicValue)seq[i], s, false)) b.Add(XsInteger.Of(i + 1));
        return b.ToSequence();
    }

    private static ISequence DistinctValues(ISequence arg)
    {
        var seq = Atomics.AtomizeToSequence(arg);
        int n = seq.Count;
        if (n < 2) return seq;
        var seen = new HashSet<IAtomicValue>(AtomEqualityComparer.Instance);
        var b = new Seq.Builder();
        for (int i = 0; i < n; i++)
        {
            var v = (IAtomicValue)seq[i];
            if (seen.Add(v)) b.Add(v);
        }
        return b.ToSequence();
    }

    // ---- deep-equal

    private static bool DeepEqualSeq(ISequence a, ISequence b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
            if (!DeepEqualItem(a[i], b[i])) return false;
        return true;
    }

    /// <summary>fn:deep-equal on two maps: the same keys (op:same-key) and deep-equal values.</summary>
    internal static bool MapsEqual(XdmMap a, XdmMap b, Func<ISequence, ISequence, bool> valuesEqual)
    {
        if (a.Size != b.Size) return false;
        foreach (var e in a.Entries)
            if (!b.TryGet(e.Key, out var other) || !valuesEqual(e.Value, other)) return false;
        return true;
    }

    /// <summary>fn:deep-equal on two arrays: the same size and deep-equal members in order.</summary>
    internal static bool ArraysEqual(XdmArray a, XdmArray b, Func<ISequence, ISequence, bool> membersEqual)
    {
        if (a.Size != b.Size) return false;
        for (int i = 0; i < a.Size; i++)
            if (!membersEqual(a.Members[i], b.Members[i])) return false;
        return true;
    }

    private static bool DeepEqualItem(IItem x, IItem y)
    {
        if (x is XdmMap or XdmArray) StackGuard.Check();
        if (x is INode nx)
            return y is INode ny && DeepEqualNode(nx, ny);
        if (y is INode) return false;
        if (x is XdmMap mx) return y is XdmMap my && MapsEqual(mx, my, DeepEqualSeq);
        if (x is XdmArray ax) return y is XdmArray ay && ArraysEqual(ax, ay, DeepEqualSeq);
        if (y is XdmMap or XdmArray) return false;
        if (x is XdmFunctionItem || y is XdmFunctionItem) throw new XPathDynamicException("FOTY0015", "A function item has no typed value and cannot be compared with fn:deep-equal");
        return AtomicEq(Xslt.XPath.Schema.XsAnnotated.Unwrap((IAtomicValue)x), Xslt.XPath.Schema.XsAnnotated.Unwrap((IAtomicValue)y), true);   // a schema type label does not take part in the comparison
    }

    private static List<INode> SignificantChildren(INode n)
    {
        var l = new List<INode>();
        foreach (var c in n.Children)
            if (c.Kind is not (NodeKind.Comment or NodeKind.ProcessingInstruction)) l.Add(c);
        return l;
    }

    private static bool DeepEqualNode(INode x, INode y)
    {
        if (x.Kind != y.Kind) return false;
        switch (x.Kind)
        {
            case NodeKind.Text or NodeKind.Comment:
                return x.StringValue == y.StringValue;
            case NodeKind.ProcessingInstruction:
                return x.Name == y.Name && x.StringValue == y.StringValue;
            case NodeKind.Attribute:
                return x.Name == y.Name && x.StringValue == y.StringValue;
            case NodeKind.Document:
                return DeepEqualChildren(x, y);
            case NodeKind.Element:
                {
                    if (x.Name != y.Name) return false;
                    var ax = x.Attributes.ToList();
                    var ay = y.Attributes.ToList();
                    if (ax.Count != ay.Count) return false;
                    foreach (var at in ax)
                    {
                        bool found = false;
                        foreach (var bt in ay)
                            if (bt.Name == at.Name) { found = bt.StringValue == at.StringValue; break; }
                        if (!found) return false;
                    }
                    return TypedContentEqual(x, y) ?? DeepEqualChildren(x, y);
                }
            case NodeKind.Namespace:
                // Erratum FO.E42: namespace nodes are deep-equal when prefix (the node name) and URI (the string value) are equal.
                return x.Name.Local == y.Name.Local && x.StringValue == y.StringValue;
            default:
                return x.IsSameNode(y);
        }
    }

    /// <summary>
    /// SC11c: two elements that both carry a type annotation are compared by content kind: simple content (a simple type or a complex type with simple content) by the typed values
    /// (incomparable types are not equal), element-only, mixed and empty content by the children, and elements of different content kinds are never equal. Null when either element is untyped
    /// (the children decide, as before).
    /// </summary>
    private static bool? TypedContentEqual(INode x, INode y)
    {
        if (x is not XdmNode { Document.Annotations: not null } xn || y is not XdmNode { Document.Annotations: not null } yn) return null;
        if (xn.TypeAnnotation is not { } tx || yn.TypeAnnotation is not { } ty) return null;
        var kx = ContentKindOf(tx);
        if (kx != ContentKindOf(ty)) return false;
        if (kx != Xslt.XPath.Schema.ComplexContentKind.Simple) return null;
        if (xn.IsNilled || yn.IsNilled) return xn.IsNilled == yn.IsNilled;
        try
        {
            var vx = Atomics.AtomizeToSequence(xn);
            var vy = Atomics.AtomizeToSequence(yn);
            if (vx.Count != vy.Count) return false;
            for (int i = 0; i < vx.Count; i++)
                if (!AtomicEq((IAtomicValue)vx[i], (IAtomicValue)vy[i], true)) return false;
            return true;
        }
        catch (XPathDynamicException) { return false; }
    }

    private static Xslt.XPath.Schema.ComplexContentKind ContentKindOf(Xslt.XPath.Schema.ISchemaType t) =>
        t.Kind == Xslt.XPath.Schema.SchemaTypeKind.Simple ? Xslt.XPath.Schema.ComplexContentKind.Simple : t.ContentKind;

    private static bool DeepEqualChildren(INode x, INode y)
    {
        var cx = SignificantChildren(x);
        var cy = SignificantChildren(y);
        if (cx.Count != cy.Count) return false;
        for (int i = 0; i < cx.Count; i++)
            if (!DeepEqualNode(cx[i], cy[i])) return false;
        return true;
    }

    // ---- aggregates

    private static IAtomicValue[] NumericItems(ISequence arg, string fn)
    {
        var atoms = Atomics.Atomize(arg);
        for (int i = 0; i < atoms.Length; i++)
        {
            var v = atoms[i];
            if (v is XsUntypedAtomic) atoms[i] = Atomics.Cast(v, XsType.Double);
            else if (!AtomicTypes.IsNumeric(v) && v.Type is not (XsType.YearMonthDuration or XsType.DayTimeDuration))
                throw new XPathDynamicException("FORG0006", $"{fn}: invalid argument type {v.Type}");
        }
        return atoms;
    }

    private static IAtomicValue AggAdd(IAtomicValue x, IAtomicValue y, string fn)
    {
        try { return Atomics.Arithmetic(BinaryOp.Add, x, y); }
        catch (XPathDynamicException e) when (e.ErrorCode == "XPTY0004") { throw new XPathDynamicException("FORG0006", $"{fn}: values are not mutually addable"); }
    }

    private static ISequence Sum(ISequence[] a)
    {
        var items = NumericItems(a[0], "fn:sum");
        if (items.Length == 0)
            return a.Length > 1 ? a[1] : XsInteger.Of(0);
        var acc = items[0];
        for (int i = 1; i < items.Length; i++) acc = AggAdd(acc, items[i], "fn:sum");
        return acc;
    }

    private static ISequence Avg(ISequence arg)
    {
        var items = NumericItems(arg, "fn:avg");
        if (items.Length == 0) return Seq.Empty;
        var acc = items[0];
        for (int i = 1; i < items.Length; i++) acc = AggAdd(acc, items[i], "fn:avg");
        return Atomics.Arithmetic(BinaryOp.Div, acc, XsInteger.Of(items.Length));
    }

    private static int Rank(IAtomicValue v) => v.Type switch
    {
        XsType.Integer => 0, XsType.Decimal => 1, XsType.Float => 2, XsType.Double => 3, _ => -1,
    };

    private static ISequence MinMax(ISequence arg, bool max, bool binaryOrdering)
    {
        string fn = max ? "fn:max" : "fn:min";
        var atoms = Atomics.Atomize(arg);
        if (atoms.Length == 0) return Seq.Empty;
        for (int i = 0; i < atoms.Length; i++)
            if (atoms[i] is XsUntypedAtomic) atoms[i] = Atomics.Cast(atoms[i], XsType.Double);
        foreach (var t in atoms)
            if (Atomics.IsDateTimeFamily(t.Type) && t.Type is not (XsType.Date or XsType.DateTime or XsType.Time or XsType.YearMonthDuration or XsType.DayTimeDuration))
                throw new XPathDynamicException("FORG0006", $"{fn}: {t.Type} values are not ordered");
        if (atoms[0] is XsQName || (atoms[0] is XsBinary && !binaryOrdering)) throw new XPathDynamicException("FORG0006", $"{fn}: values of type {atoms[0].Type} are not ordered");
        bool numeric = AtomicTypes.IsNumeric(atoms[0]);
        int topRank = 0;
        var commonInt = atoms[0].Type;
        bool nan = false;
        var best = atoms[0];
        for (int i = 0; i < atoms.Length; i++)
        {
            var v = atoms[i];
            if (AtomicTypes.IsNumeric(v) != numeric) throw new XPathDynamicException("FORG0006", $"{fn}: values are not mutually comparable");
            if (numeric)
            {
                topRank = Math.Max(topRank, Rank(v));
                if (Atomics.IsIntegerFamily(v.Type) && Atomics.IsIntegerFamily(commonInt)) commonInt = Atomics.CommonIntegerType(commonInt, v.Type);
                if (IsNaN(v)) { nan = true; continue; }
            }
            if (i == 0 || (numeric && IsNaN(best))) { best = v; continue; }
            int cmp;
            try { cmp = Atomics.Compare(v, best); }
            catch (XPathDynamicException) { throw new XPathDynamicException("FORG0006", $"{fn}: values are not mutually comparable"); }
            if (max ? cmp > 0 : cmp < 0) best = v;
        }
        if (!numeric) return best is XsAnyUri u && atoms.Any(x => x is not XsAnyUri) ? XsString.Of(u.Value) : best;
        // 3.1: when every value is an xs:integer (or a subtype) the selected item keeps its own type
        if (topRank == 0 && !nan && binaryOrdering) return best;
        var target = topRank switch { 0 => commonInt, 1 => XsType.Decimal, 2 => XsType.Float, _ => XsType.Double };
        if (nan) return target == XsType.Float ? new XsFloat(float.NaN) : new XsDouble(double.NaN);
        return Atomics.Cast(best, target);
    }

    // ---- numeric functions

    private static ISequence Abs(ISequence arg)
    {
        var v = Conv.NumericOpt(arg, "fn:abs");
        switch (v)
        {
            case null: return Seq.Empty;
            case XsInteger i:
                if (i.Value == long.MinValue) throw new XPathDynamicException("FOAR0002", "Integer overflow in fn:abs");
                return i.Value >= 0 ? i : XsInteger.Of(-i.Value);
            case XsBigInteger bi: return bi.Value.Sign >= 0 ? bi : Atomics.MakeInteger(-bi.Value, XsType.Integer);
            case XsDecimal d: return d.Sign >= 0 ? d : DecimalMath.Negate(d);
            case XsFloat f: return new XsFloat(Math.Abs(f.Value));
            default: return new XsDouble(Math.Abs(((XsDouble)v).Value));
        }
    }

    private static ISequence Ceiling(ISequence arg)
    {
        var v = Conv.NumericOpt(arg, "fn:ceiling");
        return v switch
        {
            null => Seq.Empty,
            XsInteger or XsBigInteger => v,
            XsDecimal d => d.IsBig ? DecimalMath.Round(d, 0, DecimalMath.Mode.Ceiling) : new XsDecimal(Math.Ceiling(d.Value)),
            XsFloat f => new XsFloat(MathF.Ceiling(f.Value)),
            _ => new XsDouble(Math.Ceiling(((XsDouble)v).Value)),
        };
    }

    private static ISequence Floor(ISequence arg)
    {
        var v = Conv.NumericOpt(arg, "fn:floor");
        return v switch
        {
            null => Seq.Empty,
            XsInteger or XsBigInteger => v,
            XsDecimal d => d.IsBig ? DecimalMath.Round(d, 0, DecimalMath.Mode.Floor) : new XsDecimal(Math.Floor(d.Value)),
            XsFloat f => new XsFloat(MathF.Floor(f.Value)),
            _ => new XsDouble(Math.Floor(((XsDouble)v).Value)),
        };
    }

    private static ISequence Round(ISequence arg)
    {
        var v = Conv.NumericOpt(arg, "fn:round");
        switch (v)
        {
            case null: return Seq.Empty;
            case XsInteger or XsBigInteger: return v;
            case XsDecimal { IsBig: true } big: return DecimalMath.Round(big, 0, DecimalMath.Mode.HalfUp);
            case XsDecimal d:
                {
                    decimal r = Math.Floor(d.Value);
                    return new XsDecimal(d.Value - r >= 0.5m ? r + 1 : r);
                }
            case XsFloat f: return new XsFloat((float)RoundHalfUp(f.Value));
            default: return new XsDouble(RoundHalfUp(((XsDouble)v).Value));
        }
    }

    private static ISequence RoundHalfToEven(ISequence[] a)
    {
        var v = Conv.NumericOpt(a[0], "fn:round-half-to-even");
        if (v == null) return Seq.Empty;
        long prec = a.Length > 1 ? Conv.IntegerReq(a[1], "fn:round-half-to-even") : 0;
        switch (v)
        {
            case XsInteger i:
                if (prec >= 0) return v;
                return XsInteger.Of((long)EvenDecimal(i.Value, prec));
            case XsBigInteger bi:
                if (prec >= 0) return v;
                return Atomics.MakeInteger(DecimalMath.Truncate(DecimalMath.Round(XsDecimal.FromScaled(bi.Value, 0), (int)Math.Clamp(prec, -100000, 0), DecimalMath.Mode.HalfEven)), XsType.Integer);
            case XsDecimal d:
                if (d.IsBig) return DecimalMath.Round(d, (int)Math.Clamp(prec, -100000, 100000), DecimalMath.Mode.HalfEven);
                return prec is >= -28 and <= 28 ? new XsDecimal(EvenDecimal(d.Value, prec)) : DecimalMath.Round(d, (int)Math.Clamp(prec, -100000, 100000), DecimalMath.Mode.HalfEven);
            case XsFloat f: return new XsFloat((float)EvenDouble(f.Value, prec));
            default: return new XsDouble(EvenDouble(((XsDouble)v).Value, prec));
        }
    }

    private static decimal EvenDecimal(decimal x, long prec)
    {
        if (prec >= 0)
            return prec > 28 ? x : Math.Round(x, (int)prec, MidpointRounding.ToEven);
        if (-prec > 28) return 0m;
        decimal scale = 1m;
        for (long i = 0; i < -prec; i++) scale *= 10m;
        return Math.Round(x / scale, 0, MidpointRounding.ToEven) * scale;
    }

    private static double EvenDouble(double x, long prec)
    {
        if (double.IsNaN(x) || double.IsInfinity(x) || x == 0) return x;
        if (prec > 300) return x;
        if (prec < -300) return x < 0 ? -0.0 : 0.0;
        // Rounds the exact binary value (as xs:decimal would see it), not its floating-point product with 10^prec.
        long bits = BitConverter.DoubleToInt64Bits(x);
        int exp = (int)((bits >> 52) & 0x7FF);
        long frac = bits & 0xFFFFFFFFFFFFFL;
        long mant = exp == 0 ? frac : frac | (1L << 52);
        int e2 = (exp == 0 ? 1 : exp) - 1075;
        var num = new System.Numerics.BigInteger(mant);
        var den = System.Numerics.BigInteger.One;
        if (e2 >= 0) num <<= e2; else den <<= -e2;
        var ten = System.Numerics.BigInteger.Pow(10, (int)Math.Abs(prec));
        if (prec >= 0) num *= ten; else den *= ten;
        var q = System.Numerics.BigInteger.DivRem(num, den, out var rem);
        int cmp = (rem * 2).CompareTo(den);
        if (cmp > 0 || (cmp == 0 && !q.IsEven)) q += 1;
        if (q.IsZero) return x < 0 ? -0.0 : 0.0;
        double r = double.Parse($"{(x < 0 ? "-" : "")}{q}E{-prec}", System.Globalization.CultureInfo.InvariantCulture);
        if (double.IsInfinity(r) || double.IsNaN(r)) return x;
        return r;
    }

    // ---- id / lang

    /// <summary>Common argument handling of fn:id / fn:idref: the requested ID tokens and the document root of the target node (null when no tokens).</summary>
    private static (HashSet<string> Ids, INode? Root) IdArguments(DynamicContext c, ISequence[] a, string fn, bool tokenize = true)
    {
        INode? node;
        if (a.Length > 1)
        {
            if (a[1].Count != 1 || a[1][0] is not INode n1) throw Conv.TypeError(fn, "the second argument must be a single node");
            node = n1;
        }
        else node = Conv.ContextItem(c) as INode ?? throw Conv.TypeError(fn, "the context item is not a node");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in Conv.Strings(a[0], fn))
        {
            // F&O 3.0 fn:idref takes each string as one IDREF; fn:id and the 2.0 idref split it at whitespace
            if (!tokenize) { if (s.Length > 0) ids.Add(s); }
            else foreach (var t in s.Split([' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries)) ids.Add(t);
        }
        if (ids.Count == 0) return (ids, null);
        var root = node;
        while (root.Parent != null) root = root.Parent;
        if (root.Kind != NodeKind.Document) throw new XPathDynamicException("FODC0001", $"{fn}: the node is not in a tree rooted at a document node");
        return (ids, root);
    }

    /// <summary>
    /// fn:id. An attribute is an ID when a DTD declares it as type ID, or (no schema or DTD type information is kept
    /// otherwise) when it is xml:id or an unprefixed attribute named "id".
    /// </summary>
    private static bool IsNcName(string s)
    {
        try { System.Xml.XmlConvert.VerifyNCName(s); return true; }
        catch (System.Xml.XmlException) { return false; }
    }

    internal static ISequence ElementWithId(DynamicContext c, ISequence[] a) => Id(c, a, elementWithId: true);

    /// <summary>fn:id; with <paramref name="elementWithId"/> (fn:element-with-id) an element whose typed value is xs:ID is represented by its parent element.</summary>
    private static ISequence Id(DynamicContext c, ISequence[] a, bool elementWithId = false)
    {
        var (ids, root) = IdArguments(c, a, elementWithId ? "fn:element-with-id" : "fn:id");
        if (root == null) return Seq.Empty;
        var res = new List<INode>();
        // a schema-validated tree has exact is-id properties: the name-based fallback (xml:id, "id") only applies to untyped trees
        bool typed = root is XdmNode { Document.HasTypeAnnotations: true };
        foreach (var e in NodeAxes.Descendant(root))
        {
            if (e.Kind != NodeKind.Element) continue;
            // an element whose typed value is xs:ID (schema validation; the mark survives input-type-annotations="strip")
            if (e is XdmNode xe && xe.Document.IdAttributes?.Contains(xe.Index) == true && ids.Remove(e.StringValue.Trim())) { res.Add(elementWithId && e.Parent is { Kind: NodeKind.Element } ep ? ep : e); continue; }
            foreach (var at in e.Attributes)
            {
                bool isId = (at is XdmNode xa && xa.Document.IdAttributes?.Contains(xa.Index) == true)
                    || (!typed && at.Name.Local == "id" && (at.Name.Namespace.Length == 0 || at.Name.Namespace == "http://www.w3.org/XML/1998/namespace"));
                // an xml:id value that is not an NCName is not an ID (xml:id 1.0 section 4: an error condition, here recovered)
                if (isId && at.Name.Local == "id" && at.Name.Namespace.Length > 0 && !IsNcName(at.StringValue.Trim())) isId = false;
                if (isId && ids.Remove(at.StringValue.Trim())) { res.Add(e); break; }
            }
        }
        if (elementWithId && res.Count > 1) XPathEvaluator.SortDistinct(res);   // a parent can be found after its other children
        return XPathEvaluator.NodesToSequence(res);
    }

    /// <summary>
    /// fn:idref: attribute nodes whose DTD-declared type is IDREF or IDREFS and which reference one of the requested IDs.
    /// Documents without DTD type information (including every document built without <c>AllowDtd</c>) have no IDREF nodes.
    /// </summary>
    private static ISequence IdRef(DynamicContext c, ISequence[] a)
    {
        var (ids, root) = IdArguments(c, a, "fn:idref", tokenize: c.Static.LanguageVersion < XPathLanguageVersion.XPath30);
        if (root is not XdmNode { Document: var doc } || doc.IdRefAttributes is not { } refs) return Seq.Empty;
        var res = new List<INode>();
        foreach (var idx in refs.Order())
        {
            var at = doc.GetNode(idx);
            foreach (var t in at.StringValue.Split([' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries))
                if (ids.Contains(t)) { res.Add(at); break; }
        }
        return XPathEvaluator.NodesToSequence(res);
    }

    private static ISequence Lang(DynamicContext c, ISequence[] a)
    {
        string test = Conv.StringOrEmpty(a[0], "fn:lang");
        INode? node;
        if (a.Length > 1)
        {
            if (a[1].Count != 1 || a[1][0] is not INode n1) throw Conv.TypeError("fn:lang", "the second argument must be a single node");
            node = n1;
        }
        else node = Conv.ContextItem(c) as INode ?? throw Conv.TypeError("fn:lang", "the context item is not a node");
        for (INode? n = node; n != null; n = n.Parent)
        {
            if (n.Kind != NodeKind.Element) continue;
            foreach (var at in n.Attributes)
            {
                if (at.Name.Local == "lang" && at.Name.Namespace == "http://www.w3.org/XML/1998/namespace")
                {
                    string v = at.StringValue.Trim();
                    bool match = v.Equals(test, StringComparison.OrdinalIgnoreCase)
                        || (v.Length > test.Length && v[test.Length] == '-' && v.StartsWith(test, StringComparison.OrdinalIgnoreCase));
                    return XsBoolean.Of(match);
                }
            }
        }
        return XsBoolean.False;
    }

    // ---- fn:error

    private static XPathDynamicException RaiseError(ISequence[] a, bool optionalCode)
    {
        string code = "FOER0000";
        QName? codeName = null;
        // 2.0: fn:error#1 takes a required xs:QName; only #2 and #3 declare xs:QName?. From 3.1 the code is optional in every arity.
        if (a.Length == 1 && a[0].Count == 0 && !optionalCode) return Conv.TypeError("fn:error", "the error code must not be the empty sequence");
        if (a.Length > 0 && a[0].Count > 0)
        {
            var v = Atomics.AtomizeItem(a[0][0]);
            if (v is not XsQName q) throw Conv.TypeError("fn:error", "the error code must be an xs:QName");
            code = q.Value.Local;
            codeName = q.Value;
        }
        string desc = a.Length > 1 ? Conv.StringOrEmpty(a[1], "fn:error") : "Error raised by fn:error()";
        return new XPathDynamicException(code, desc) { ErrorName = codeName ?? new QName(XPathErrorException.ErrNamespace, code, "err"), Value = a.Length > 2 ? a[2] : null };
    }
}
