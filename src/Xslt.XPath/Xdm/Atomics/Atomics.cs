using System.Globalization;
using System.Numerics;
using Xslt.XPath.Ast;

namespace Xslt.XPath.Xdm;

/// <summary>Atomization, EBV, casting, arithmetic and comparison over atomic values (XPath 2.0 / F&amp;O).</summary>
internal static partial class Atomics
{
    /// <summary>
    /// Implicit timezone (minutes from UTC) applied to timezone-less date/time values when comparing (F&amp;O 10.4).
    /// Defaults to 0 (UTC); the dynamic context may override it.
    /// </summary>
    public static int ImplicitTimezoneMinutes { get; set; }

    // ---------------------------------------------------------------- atomization

    /// <summary>Atomizes one item (node -> TypedValue).</summary>
    public static IAtomicValue AtomizeItem(IItem item) => item switch
    {
        // A label (XsAnnotated, schema-aware processing only) is dropped: operators and functions work on the built-in value.
        IAtomicValue a => a is Schema.XsAnnotated x ? x.Value : a,
        INode n => n.TypedValue is var tv && tv is Schema.XsAnnotated x ? x.Value : tv,
        XdmArray arr => AtomizeSingleArray(arr),
        XdmFunctionItem => throw new XPathDynamicException("FOTY0013", "A function item cannot be atomized"),
        _ => throw new XPathDynamicException("XPTY0004", "Item cannot be atomized"),
    };

    /// <summary>An array that atomizes to exactly one value (a caller that needs one atomic value per item); other arrays are XPTY0004.</summary>
    private static IAtomicValue AtomizeSingleArray(XdmArray arr)
    {
        var b = new Seq.Builder();
        arr.AtomizeInto(ref b);
        var s = b.ToSequence();
        if (s.Count != 1) throw new XPathDynamicException("XPTY0004", "An array that atomizes to " + s.Count + " values was found where a single atomic value is required");
        return (IAtomicValue)s[0];
    }

    /// <summary>
    /// Appends the typed value of a node to <paramref name="b"/>: one value for an untyped node (what <see cref="INode.TypedValue"/> returns), and, once
    /// schema-aware atomization lands, several for list types and none for empty content. Used by callers that accept a sequence of atomic values per node.
    /// </summary>
    public static void AtomizeInto(INode node, ref Seq.Builder b)
    {
        if (node is Nodes.XdmNode { Document.Annotations: not null } xn && Nodes.TypedAtomization.IsAnnotated(xn)) Nodes.TypedAtomization.Append(xn, ref b);
        else b.Add(node.TypedValue);
    }

    /// <summary>True for an element or attribute of a schema-annotated tree: its typed value can be several values (a list type) or none (nilled, empty content), so a caller that needs "one value per item" must use <see cref="AtomizeInto"/>.</summary>
    internal static bool IsTyped(IItem item) => item is Nodes.XdmNode { Document.Annotations: not null } xn && Nodes.TypedAtomization.IsAnnotated(xn);

    public static IAtomicValue[] Atomize(ISequence seq)
    {
        int n = seq.Count;
        if (n == 0) return [];
        for (int i = 0; i < n; i++)
        {
            var item = seq[i];   // one indexer call per item (a lazy range creates the item in the indexer)
            if (item is XdmArray || IsTyped(item)) return AtomizeWithArrays(seq, keepLabels: false);
        }
        var r = new IAtomicValue[n];
        for (int i = 0; i < n; i++) r[i] = AtomizeItem(seq[i]);
        return r;
    }

    /// <summary>
    /// Arrays and schema-annotated nodes atomize to zero or more values. <paramref name="keepLabels"/> keeps the schema type labels
    /// (<see cref="Schema.XsAnnotated"/>) of typed values; otherwise they are unwrapped to the built-in values the operators work on.
    /// </summary>
    private static IAtomicValue[] AtomizeWithArrays(ISequence seq, bool keepLabels)
    {
        var b = new Seq.Builder();
        for (int i = 0; i < seq.Count; i++)
        {
            var item = seq[i];
            if (item is XdmArray arr) arr.AtomizeInto(ref b);
            else if (IsTyped(item)) AtomizeInto((INode)item, ref b);
            else if (keepLabels && item is IAtomicValue) b.Add(item);
            else b.Add(AtomizeItem(item));
        }
        var s = b.ToSequence();
        var r = new IAtomicValue[s.Count];
        for (int i = 0; i < r.Length; i++) r[i] = keepLabels ? (IAtomicValue)s[i] : Schema.XsAnnotated.Unwrap((IAtomicValue)s[i]);
        return r;
    }

    /// <summary>
    /// <c>fn:data</c> and function conversion: like <see cref="AtomizeToSequence"/> but a typed value keeps its schema type label
    /// (<see cref="Schema.XsAnnotated"/>), so a later <c>instance of</c> can test it. Identical to <see cref="AtomizeToSequence"/> for untyped input.
    /// </summary>
    public static ISequence AtomizeToSequenceTyped(ISequence seq)
    {
        int n = seq.Count;
        // Same single pass with early exit as AtomizeToSequence for untyped input; a typed node or an array means the label-keeping path.
        for (int i = 0; i < n; i++)
        {
            var item = seq[i];
            if (item is not IAtomicValue)
                return item is XdmArray || IsTyped(item) || ContainsTypedFrom(seq, i + 1) ? new ArraySequence(AtomizeWithArrays(seq, keepLabels: true)) : new ArraySequence(Atomize(seq));
        }
        return seq;
    }

    /// <summary>True when the sequence holds an array or an element or attribute of a schema-annotated tree (they atomize to zero or more values, so the caller must use <see cref="AtomizeToSequence"/>).</summary>
    public static bool ContainsArray(ISequence s)
    {
        for (int i = 0; i < s.Count; i++)
        {
            var item = s[i];
            if (item is XdmArray || IsTyped(item)) return true;
        }
        return false;
    }

    private static bool ContainsTypedFrom(ISequence s, int start)
    {
        for (int i = start; i < s.Count; i++)
        {
            var item = s[i];
            if (item is XdmArray || IsTyped(item)) return true;
        }
        return false;
    }

    /// <summary>Atomizes to a sequence; returns the input unchanged (no allocation) when it already holds only atomics.</summary>
    public static ISequence AtomizeToSequence(ISequence seq)
    {
        int n = seq.Count;
        bool allAtomic = true;
        for (int i = 0; i < n; i++)
        {
            var item = seq[i];
            if (item is not IAtomicValue || item is Schema.XsAnnotated) { allAtomic = false; break; }   // a labelled value is rebuilt without its label
        }
        if (allAtomic) return seq;
        return new ArraySequence(Atomize(seq));
    }

    // ---------------------------------------------------------------- EBV

    public static bool EffectiveBooleanValue(ISequence seq)
    {
        int n = seq.Count;
        if (n == 0) return false;
        var first = seq[0];
        if (first is INode) return true;
        if (n > 1) throw new XPathDynamicException("FORG0006", "Effective boolean value of a sequence of more than one atomic item");
        switch (first)
        {
            case XsBoolean b: return b.Value;
            case XsString s: return s.Value.Length > 0;
            case XsUntypedAtomic u: return u.Value.Length > 0;
            case XsAnyUri u: return u.Value.Length > 0;
            case XsInteger i: return i.Value != 0;
            case XsBigInteger: return true;
            case XsDecimal d: return d.Sign != 0;
            case XsDouble d: return !(d.Value == 0 || double.IsNaN(d.Value));
            case XsFloat f: return !(f.Value == 0 || float.IsNaN(f.Value));
            case Schema.XsAnnotated labelled: return EffectiveBooleanValue(labelled.Value);
            default: throw new XPathDynamicException("FORG0006", "Effective boolean value not defined for this item type");
        }
    }

    // ---------------------------------------------------------------- casting

    public static bool TryCast(IAtomicValue v, XsType target, out IAtomicValue? result)
    {
        try { result = Cast(v, target); return true; }
        catch (XPathDynamicException) { result = null; return false; }
    }

    public static bool IsCastable(IAtomicValue v, XsType target) => TryCast(v, target, out _);

    public static IAtomicValue Cast(IAtomicValue v, XsType target)
    {
        if (v.Type == target) return v;
        if (CastExtra(v, target) is { } extra) return extra;
        switch (target)
        {
            case XsType.String: return XsString.Of(v.StringValue);
            case XsType.UntypedAtomic: return new XsUntypedAtomic(v.StringValue);
            case XsType.AnyUri:
                if (v is XsString or XsUntypedAtomic) return new XsAnyUri(Collapse(v.StringValue));
                throw BadCast(v, target);
            case XsType.QName:
                if (v is XsString or XsUntypedAtomic) return CastToQName(v.StringValue);
                throw BadCast(v, target);
            case var dt when IsDateTimeFamily(dt): return CastDateTime(v, target);
            case XsType.Boolean: return CastToBoolean(v);
            case XsType.Integer: return CastToInteger(v);
            case XsType.Decimal: return CastToDecimal(v);
            case XsType.Double: return CastToDouble(v);
            case XsType.Float: return CastToFloat(v);
            default: throw BadCast(v, target);
        }
    }

    private static XPathDynamicException BadCast(IAtomicValue v, XsType target) =>
        new("XPTY0004", $"Cannot cast {v.Type} to {target}");

    private static XPathDynamicException BadLexical(string s, XsType target) =>
        new("FORG0001", $"Invalid value \"{s}\" for cast to {target}");

    private static string Collapse(string s)
    {
        int a = 0, b = s.Length;
        while (a < b && IsWs(s[a])) a++;
        while (b > a && IsWs(s[b - 1])) b--;
        if (a == 0 && b == s.Length && s.IndexOfAny(['\t', '\n', '\r']) < 0 && !s.Contains("  ")) return s;
        var parts = s.Substring(a, b - a).Split([' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', parts);
    }

    private static bool IsWs(char c) => c == ' ' || c == '\t' || c == '\n' || c == '\r';

    private static string Trim(string s)
    {
        int a = 0, b = s.Length;
        while (a < b && IsWs(s[a])) a++;
        while (b > a && IsWs(s[b - 1])) b--;
        return a == 0 && b == s.Length ? s : s.Substring(a, b - a);
    }

    private static XsQName CastToQName(string s)
    {
        s = Trim(s);
        int c = s.IndexOf(':');
        if (c < 0) { if (!IsNCName(s)) throw BadLexical(s, XsType.QName); return new XsQName(new QName("", s)); }
        // No static namespace context available here.
        if (!IsNCName(s.Substring(0, c)) || !IsNCName(s.Substring(c + 1))) throw BadLexical(s, XsType.QName);
        throw new XPathDynamicException("FONS0004", $"No namespace binding for prefix \"{s.Substring(0, c)}\"");
    }

    /// <summary>Cast of an untyped value to xs:QName with the in-scope namespaces of the expression (general comparison, XPath 2.0 3.5.2).</summary>
    private static XsQName CastToQName(string s, Parsing.StaticNamespaces ns)
    {
        s = Trim(s);
        int c = s.IndexOf(':');
        if (c < 0)
        {
            if (!IsNCName(s)) throw BadLexical(s, XsType.QName);
            return new XsQName(new QName(ns.DefaultElementNamespace ?? "", s));
        }
        string prefix = s.Substring(0, c);
        if (!IsNCName(prefix) || !IsNCName(s.Substring(c + 1))) throw BadLexical(s, XsType.QName);
        if (!ns.TryResolve(prefix, out var uri))
            throw new XPathDynamicException("FONS0004", $"No namespace binding for prefix \"{prefix}\"");
        return new XsQName(new QName(uri, s.Substring(c + 1), prefix));
    }

    private static bool IsNCName(string s)
    {
        if (s.Length == 0) return false;
        try { System.Xml.XmlConvert.VerifyNCName(s); return true; }
        catch (System.Xml.XmlException) { return false; }
    }

    private static IAtomicValue CastToBoolean(IAtomicValue v)
    {
        switch (v)
        {
            case XsString or XsUntypedAtomic:
                var s = Trim(v.StringValue);
                if (s == "true" || s == "1") return XsBoolean.True;
                if (s == "false" || s == "0") return XsBoolean.False;
                throw BadLexical(s, XsType.Boolean);
            case XsInteger i: return XsBoolean.Of(i.Value != 0);
            case XsDecimal d: return XsBoolean.Of(d.Sign != 0);
            case XsDouble d: return XsBoolean.Of(!(d.Value == 0 || double.IsNaN(d.Value)));
            case XsFloat f: return XsBoolean.Of(!(f.Value == 0 || float.IsNaN(f.Value)));
            default: throw BadCast(v, XsType.Boolean);
        }
    }

    private static IAtomicValue CastToInteger(IAtomicValue v)
    {
        switch (v)
        {
            case XsString or XsUntypedAtomic:
                var s = Trim(v.StringValue);
                if (IsIntegerLexical(s))
                    return long.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long l)
                        ? XsInteger.Of(l)
                        : MakeInteger(BigInteger.Parse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture), XsType.Integer);
                throw BadLexical(s, XsType.Integer);
            case XsBoolean b: return XsInteger.Of(b.Value ? 1 : 0);
            case XsDecimal d:
                {
                    if (!d.IsBig)
                    {
                        var t = decimal.Truncate(d.Value);
                        if (t >= long.MinValue && t <= long.MaxValue) return XsInteger.Of((long)t);
                    }
                    return MakeInteger(DecimalMath.Truncate(d), XsType.Integer);
                }
            case XsDouble d: return DoubleToInteger(d.Value);
            case XsFloat f: return DoubleToInteger(f.Value);
            default: throw BadCast(v, XsType.Integer);
        }
    }

    private static IAtomicValue DoubleToInteger(double d)
    {
        if (double.IsNaN(d) || double.IsInfinity(d)) throw new XPathDynamicException("FOCA0002", "Cannot cast NaN or INF to xs:integer");
        double t = Math.Truncate(d);
        if (t < -9.2233720368547758E18 || t >= 9.2233720368547758E18) throw new XPathDynamicException("FOCA0003", "Value out of range for xs:integer");
        return XsInteger.Of((long)t);
    }

    private static bool IsIntegerLexical(string s)
    {
        int i = 0;
        if (s.Length > 0 && (s[0] == '+' || s[0] == '-')) i = 1;
        if (i >= s.Length) return false;
        for (; i < s.Length; i++) if (s[i] < '0' || s[i] > '9') return false;
        return true;
    }

    private static IAtomicValue CastToDecimal(IAtomicValue v)
    {
        switch (v)
        {
            case XsString or XsUntypedAtomic:
                var s = Trim(v.StringValue);
                if (IsDecimalLexical(s)) return DecimalMath.Parse(s);
                throw BadLexical(s, XsType.Decimal);
            case XsBoolean b: return new XsDecimal(b.Value ? 1m : 0m);
            case XsInteger i: return new XsDecimal(i.Value);
            case XsBigInteger bi: return XsDecimal.FromScaled(bi.Value, 0);
            case XsDouble x: return DoubleToDecimal(x.Value, x.StringValue);
            case XsFloat f: return DoubleToDecimal(f.Value, f.StringValue);
            default: throw BadCast(v, XsType.Decimal);
        }
    }

    private static IAtomicValue DoubleToDecimal(double d, string text)
    {
        if (double.IsNaN(d) || double.IsInfinity(d)) throw new XPathDynamicException("FOCA0002", "Cannot cast NaN or INF to xs:decimal");
        if (d == 0) return new XsDecimal(0m);
        if (Math.Abs(d) >= 7.9228162514264338E28) throw new XPathDynamicException("FOCA0001", "Value out of range for xs:decimal");
        // The shortest round-trip representation gives the "expected" decimal (0.1 -> 0.1).
        string r = (text.Contains('E') ? d.ToString("R", CultureInfo.InvariantCulture) : text);
        if (decimal.TryParse(r, NumberStyles.Float, CultureInfo.InvariantCulture, out var res)) return new XsDecimal(res);
        throw new XPathDynamicException("FOCA0001", "Value out of range for xs:decimal");
    }

    private static bool IsDecimalLexical(string s)
    {
        int i = 0, digits = 0;
        if (s.Length > 0 && (s[0] == '+' || s[0] == '-')) i = 1;
        bool dot = false;
        for (; i < s.Length; i++)
        {
            char c = s[i];
            if (c >= '0' && c <= '9') digits++;
            else if (c == '.' && !dot) dot = true;
            else return false;
        }
        return digits > 0;
    }

    private static bool TryParseDouble(string s, out double d)
    {
        s = Trim(s);
        d = 0;
        if (s == "INF") { d = double.PositiveInfinity; return true; }
        if (s == "-INF") { d = double.NegativeInfinity; return true; }
        if (s == "NaN") { d = double.NaN; return true; }
        int i = 0, digits = 0;
        if (s.Length > 0 && (s[0] == '+' || s[0] == '-')) i = 1;
        bool dot = false;
        for (; i < s.Length; i++)
        {
            char c = s[i];
            if (c >= '0' && c <= '9') digits++;
            else if (c == '.' && !dot) dot = true;
            else break;
        }
        if (digits == 0) return false;
        if (i < s.Length)
        {
            if (s[i] != 'e' && s[i] != 'E') return false;
            i++;
            if (i < s.Length && (s[i] == '+' || s[i] == '-')) i++;
            int ed = 0;
            for (; i < s.Length; i++)
            {
                if (s[i] < '0' || s[i] > '9') return false;
                ed++;
            }
            if (ed == 0) return false;
        }
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d);
    }

    private static IAtomicValue CastToDouble(IAtomicValue v)
    {
        switch (v)
        {
            case XsString or XsUntypedAtomic:
                if (TryParseDouble(v.StringValue, out double d)) return new XsDouble(d);
                throw BadLexical(v.StringValue, XsType.Double);
            case XsBoolean b: return new XsDouble(b.Value ? 1 : 0);
            case XsInteger i: return new XsDouble(i.Value);
            case XsDecimal m: return new XsDouble(m.ToDouble());
            case XsFloat f: return new XsDouble(f.Value);
            default: throw BadCast(v, XsType.Double);
        }
    }

    private static IAtomicValue CastToFloat(IAtomicValue v)
    {
        switch (v)
        {
            case XsString or XsUntypedAtomic:
                if (TryParseDouble(v.StringValue, out double d))
                {
                    return new XsFloat(float.Parse(Trim(v.StringValue) switch { "INF" => "Infinity", "-INF" => "-Infinity", var t => t },
                        NumberStyles.Float, CultureInfo.InvariantCulture));
                }
                throw BadLexical(v.StringValue, XsType.Float);
            case XsBoolean b: return new XsFloat(b.Value ? 1 : 0);
            case XsInteger i: return new XsFloat(i.Value);
            case XsDecimal m: return new XsFloat((float)m.ToDouble());
            case XsDouble x: return new XsFloat((float)x.Value);
            default: throw BadCast(v, XsType.Float);
        }
    }

    // ---------------------------------------------------------------- numeric helpers

    private static bool IsNumeric(IAtomicValue v) => IsIntegerFamily(v.Type) || v.Type is XsType.Decimal or XsType.Float or XsType.Double;

    private static int Rank(IAtomicValue v) => v is XsInteger ? 0 : v.Type switch
    {
        XsType.Decimal => 1, XsType.Float => 2, XsType.Double => 3,
        _ when IsIntegerFamily(v.Type) => 1, // XsBigInteger: handled as decimal
        _ => -1,
    };

    /// <summary>The value as System.Decimal when it is an integer or a decimal that fits (the fast path of decimal arithmetic).</summary>
    private static bool TryGetSmall(IAtomicValue v, out decimal d)
    {
        switch (v)
        {
            case XsInteger i: d = i.Value; return true;
            case XsDecimal { IsBig: false } x: d = x.Value; return true;
            default: d = 0; return false;
        }
    }

    private static double ToDouble(IAtomicValue v) => v switch
    {
        XsInteger i => i.Value,
        XsDecimal d => d.ToDouble(),
        XsFloat f => f.Value,
        XsDouble d => d.Value,
        XsBigInteger b => (double)b.Value,
        _ => throw new InvalidOperationException(),
    };

    private static float ToFloat(IAtomicValue v) => v switch
    {
        XsInteger i => i.Value,
        XsDecimal d => (float)d.ToDouble(),
        XsFloat f => f.Value,
        XsBigInteger b => (float)b.Value,
        _ => throw new InvalidOperationException(),
    };

    // ---------------------------------------------------------------- arithmetic

    private static IAtomicValue PrepArith(IAtomicValue v)
    {
        if (v is XsUntypedAtomic u)
        {
            if (TryParseDouble(u.Value, out double d)) return new XsDouble(d);
            throw BadLexical(u.Value, XsType.Double);
        }
        if (!IsNumeric(v)) throw new XPathDynamicException("XPTY0004", $"Arithmetic is not defined for {v.Type}");
        return v;
    }

    public static IAtomicValue Negate(IAtomicValue a)
    {
        a = PrepArith(a);
        switch (a)
        {
            case XsInteger i:
                if (i.Value == long.MinValue) return MakeInteger(-(BigInteger)i.Value, XsType.Integer);
                return XsInteger.Of(-i.Value);
            case XsBigInteger bi: return MakeInteger(-bi.Value, XsType.Integer);
            case XsDecimal d: return DecimalMath.Negate(d);
            case XsFloat f: return new XsFloat(-f.Value);
            default: return new XsDouble(-((XsDouble)a).Value);
        }
    }

    internal static IAtomicValue Arithmetic(BinaryOp op, IAtomicValue a, IAtomicValue b)
    {
        if (op is not (BinaryOp.Add or BinaryOp.Sub or BinaryOp.Mul or BinaryOp.Div or BinaryOp.IDiv or BinaryOp.Mod))
            throw new ArgumentException("Not an arithmetic operator", nameof(op));
        if (IsDateTimeFamily(a.Type) || IsDateTimeFamily(b.Type)) return DtArithmetic(op, a, b);
        a = PrepArith(a);
        b = PrepArith(b);
        if (a is XsBigInteger || b is XsBigInteger)
        {
            if (IsIntegerFamily(a.Type) && IsIntegerFamily(b.Type)) return BigIntegerOp(op, ToBig(a), ToBig(b));
        }
        switch (Math.Max(Rank(a), Rank(b)))
        {
            case 0: return IntegerOp(op, ((XsInteger)a).Value, ((XsInteger)b).Value);
            case 1:
                return TryGetSmall(a, out var dx) && TryGetSmall(b, out var dy)
                    ? DecimalOp(op, dx, dy)
                    : DecimalMath.Op(op, DecimalMath.FromInteger(a), DecimalMath.FromInteger(b));
            case 2: return FloatOp(op, ToFloat(a), ToFloat(b));
            default: return DoubleOp(op, ToDouble(a), ToDouble(b));
        }
    }

    private static XPathDynamicException Overflow() => new("FOAR0002", "Numeric overflow");
    private static XPathDynamicException DivZero() => new("FOAR0001", "Division by zero");

    private static IAtomicValue IntegerOp(BinaryOp op, long x, long y)
    {
        try
        {
            switch (op)
            {
                case BinaryOp.Add: return XsInteger.Of(checked(x + y));
                case BinaryOp.Sub: return XsInteger.Of(checked(x - y));
                case BinaryOp.Mul: return XsInteger.Of(checked(x * y));
                case BinaryOp.Div:
                    if (y == 0) throw DivZero();
                    return new XsDecimal((decimal)x / y);
                case BinaryOp.IDiv:
                    if (y == 0) throw DivZero();
                    if (x == long.MinValue && y == -1) return BigIntegerOp(op, x, y);
                    return XsInteger.Of(x / y);
                default:
                    if (y == 0) throw DivZero();
                    if (y == -1) return XsInteger.Of(0);
                    return XsInteger.Of(x % y);
            }
        }
        catch (OverflowException) { return BigIntegerOp(op, x, y); }
    }

    /// <summary>
    /// Decimal arithmetic on operands that fit System.Decimal. System.Decimal rounds silently when a result needs more than 28 digits,
    /// so +, - and * stay on the fast path only where the result is provably exact; everything else is computed exactly (and may
    /// leave the System.Decimal range, see <see cref="DecimalMath"/>).
    /// </summary>
    private static IAtomicValue DecimalOp(BinaryOp op, decimal x, decimal y)
    {
        switch (op)
        {
            case BinaryOp.Add when ExactAddSub(x, y): return new XsDecimal(x + y);
            case BinaryOp.Sub when ExactAddSub(x, y): return new XsDecimal(x - y);
            case BinaryOp.Mul when ExactMul(x, y): return new XsDecimal(x * y);
            case BinaryOp.Div:
                if (y == 0) throw DivZero();
                try { return new XsDecimal(x / y); }
                catch (OverflowException) { break; }
            case BinaryOp.Mod:
                if (y == 0) throw DivZero();
                return new XsDecimal(x % y);
        }
        return DecimalMath.Op(op, new XsDecimal(x), new XsDecimal(y));
    }

    private static int Scale(Span<int> bits) => (bits[3] >> 16) & 0xFF;

    // Both mantissas below 2^64 and scales within 9 of each other: the aligned sum is below 2^95, so System.Decimal adds exactly.
    private static bool ExactAddSub(decimal x, decimal y)
    {
        Span<int> a = stackalloc int[4], b = stackalloc int[4];
        decimal.GetBits(x, a);
        decimal.GetBits(y, b);
        return a[2] == 0 && b[2] == 0 && Math.Abs(Scale(a) - Scale(b)) <= 9;
    }

    // Both mantissas below 2^64 (the product fits 128 bits), the product below 2^96 and the scale at most 28: exact.
    private static bool ExactMul(decimal x, decimal y)
    {
        Span<int> a = stackalloc int[4], b = stackalloc int[4];
        decimal.GetBits(x, a);
        decimal.GetBits(y, b);
        if (a[2] != 0 || b[2] != 0 || Scale(a) + Scale(b) > 28) return false;
        UInt128 ma = ((ulong)(uint)a[1] << 32) | (uint)a[0], mb = ((ulong)(uint)b[1] << 32) | (uint)b[0];
        return ma * mb < (UInt128.One << 96);
    }

    private static IAtomicValue DoubleOp(BinaryOp op, double x, double y) => op switch
    {
        BinaryOp.Add => new XsDouble(x + y),
        BinaryOp.Sub => new XsDouble(x - y),
        BinaryOp.Mul => new XsDouble(x * y),
        BinaryOp.Div => new XsDouble(x / y),
        BinaryOp.IDiv => FloatingIDiv(x, y),
        _ => new XsDouble(x % y),
    };

    private static IAtomicValue FloatOp(BinaryOp op, float x, float y) => op switch
    {
        BinaryOp.Add => new XsFloat(x + y),
        BinaryOp.Sub => new XsFloat(x - y),
        BinaryOp.Mul => new XsFloat(x * y),
        BinaryOp.Div => new XsFloat(x / y),
        BinaryOp.IDiv => FloatingIDiv(x, y),
        _ => new XsFloat(x % y),
    };

    private static IAtomicValue FloatingIDiv(double x, double y)
    {
        if (y == 0) throw DivZero();
        if (double.IsNaN(x) || double.IsNaN(y) || double.IsInfinity(x)) throw Overflow();
        if (double.IsInfinity(y)) return XsInteger.Of(0);
        double q = Math.Truncate(x / y);
        if (double.IsInfinity(q) || q < -9.2233720368547758E18 || q >= 9.2233720368547758E18) throw Overflow();
        return XsInteger.Of((long)q);
    }

    // ---------------------------------------------------------------- comparison

    private enum Cat { Numeric, Str, Bool, QName, Date, Other }

    private static Cat Category(IAtomicValue v) => IsIntegerFamily(v.Type) ? Cat.Numeric : v.Type switch
    {
        XsType.Decimal or XsType.Float or XsType.Double => Cat.Numeric,
        XsType.AnyUri or XsType.UntypedAtomic => Cat.Str,
        _ when IsStringFamily(v.Type) => Cat.Str,
        XsType.Boolean => Cat.Bool,
        XsType.QName => Cat.QName,
        XsType.Date => Cat.Date,
        _ => Cat.Other,
    };

    /// <summary>Ordinal comparison by Unicode code point (not UTF-16 code unit).</summary>
    public static int CodepointCompare(string a, string b)
    {
        int n = Math.Min(a.Length, b.Length);
        for (int i = 0; i < n; i++)
        {
            char x = a[i], y = b[i];
            if (x != y) return Fix(x) < Fix(y) ? -1 : 1;
        }
        return a.Length.CompareTo(b.Length) switch { < 0 => -1, > 0 => 1, _ => 0 };
        static int Fix(char c) => c >= 0xE000 ? c - 0x800 : c >= 0xD800 ? c + 0x2000 : c;
    }

    /// <summary>Compares two numerics; unordered = true when NaN is involved.</summary>
    private static int NumCompare(IAtomicValue a, IAtomicValue b, out bool unordered)
    {
        unordered = false;
        if ((a is XsBigInteger || b is XsBigInteger) && IsIntegerFamily(a.Type) && IsIntegerFamily(b.Type))
            return ToBig(a).CompareTo(ToBig(b));
        switch (Math.Max(Rank(a), Rank(b)))
        {
            case 0: return ((XsInteger)a).Value.CompareTo(((XsInteger)b).Value);
            case 1:
                return TryGetSmall(a, out var dx) && TryGetSmall(b, out var dy)
                    ? dx.CompareTo(dy)
                    : DecimalMath.Compare(DecimalMath.FromInteger(a), DecimalMath.FromInteger(b));
            case 2:
                {
                    float x = ToFloat(a), y = ToFloat(b);
                    if (float.IsNaN(x) || float.IsNaN(y)) { unordered = true; return 0; }
                    return x < y ? -1 : x > y ? 1 : 0;
                }
            default:
                {
                    double x = ToDouble(a), y = ToDouble(b);
                    if (double.IsNaN(x) || double.IsNaN(y)) { unordered = true; return 0; }
                    return x < y ? -1 : x > y ? 1 : 0;
                }
        }
    }

    private static bool Apply(BinaryOp op, int c, bool unordered) => op switch
    {
        BinaryOp.ValEq => !unordered && c == 0,
        BinaryOp.ValNe => unordered || c != 0,
        BinaryOp.ValLt => !unordered && c < 0,
        BinaryOp.ValLe => !unordered && c <= 0,
        BinaryOp.ValGt => !unordered && c > 0,
        BinaryOp.ValGe => !unordered && c >= 0,
        _ => throw new ArgumentException("Not a value comparison operator", nameof(op)),
    };

    /// <summary>
    /// Value comparison (<c>eq ne lt le gt ge</c>). Strings (and anyURI/untypedAtomic compared as strings) are compared with
    /// <paramref name="collation"/>, the codepoint collation when null.
    /// </summary>
    internal static bool ValueCompare(BinaryOp op, IAtomicValue a, IAtomicValue b, Evaluation.XPathCollation? collation = null, bool binaryOrdering = false)
    {
        if (op < BinaryOp.ValEq || op > BinaryOp.ValGe) throw new ArgumentException("Not a value comparison operator", nameof(op));
        if (IsDateTimeFamily(a.Type) || IsDateTimeFamily(b.Type)) return DtValueCompare(op, a, b);
        if (a is XsBinary || b is XsBinary) return BinaryCompare(op, a, b, binaryOrdering);
        var ca = Category(a);
        var cb = Category(b);
        if (ca != cb || ca == Cat.Other)
            throw new XPathDynamicException("XPTY0004", $"Cannot compare {a.Type} with {b.Type}");
        switch (ca)
        {
            case Cat.Numeric:
                int c = NumCompare(a, b, out bool un);
                return Apply(op, c, un);
            case Cat.Str:
                return collation == null ? Apply(op, CodepointCompare(a.StringValue, b.StringValue), false)
                    : op == BinaryOp.ValEq ? collation.Equal(a.StringValue, b.StringValue)
                    : op == BinaryOp.ValNe ? !collation.Equal(a.StringValue, b.StringValue)
                    : Apply(op, collation.Compare(a.StringValue, b.StringValue), false);
            case Cat.Bool:
                return Apply(op, ((XsBoolean)a).Value.CompareTo(((XsBoolean)b).Value), false);
            case Cat.Date:
                return Apply(op, DateCompare((XsDate)a, (XsDate)b), false);
            default:
                if (op != BinaryOp.ValEq && op != BinaryOp.ValNe)
                    throw new XPathDynamicException("XPTY0004", "xs:QName supports only eq and ne");
                bool eq = ((XsQName)a).Value == ((XsQName)b).Value;
                return op == BinaryOp.ValEq ? eq : !eq;
        }
    }

    private static BinaryOp ToValueOp(BinaryOp op) => op switch
    {
        BinaryOp.GenEq => BinaryOp.ValEq,
        BinaryOp.GenNe => BinaryOp.ValNe,
        BinaryOp.GenLt => BinaryOp.ValLt,
        BinaryOp.GenLe => BinaryOp.ValLe,
        BinaryOp.GenGt => BinaryOp.ValGt,
        BinaryOp.GenGe => BinaryOp.ValGe,
        _ => throw new ArgumentException("Not a general comparison operator", nameof(op)),
    };

    internal static bool GeneralCompare(BinaryOp op, ISequence a, ISequence b, Evaluation.XPathCollation? collation = null, bool aIsStable = false, bool bIsStable = false, Parsing.StaticNamespaces? namespaces = null, bool binaryOrdering = false, Security.ExecutionBudget? budget = null)
    {
        var vop = ToValueOp(op);
        if (ContainsArray(a)) { a = AtomizeToSequence(a); aIsStable = false; }
        if (ContainsArray(b)) { b = AtomizeToSequence(b); bIsStable = false; }
        int na = a.Count, nb = b.Count;
        if (na == 0 || nb == 0) return false;
        if (op == BinaryOp.GenEq && (na >= AtomIndex.MinLength || nb >= AtomIndex.MinLength)
            && TryIndexedEquals(a, na, b, nb, collation, aIsStable, bIsStable, out bool eq)) return eq;
        if (nb == 1)
        {
            var single = AtomizeItem(b[0]);
            for (int i = 0; i < na; i++)
                if (GeneralPair(vop, AtomizeItem(a[i]), single, collation, namespaces, binaryOrdering)) return true;
            return false;
        }
        if (na == 1)
        {
            // Not materialised: a large right operand is scanned lazily and the scan stops at the first hit.
            var x = AtomizeItem(a[0]);
            for (int j = 0; j < nb; j++)
                if (GeneralPair(vop, x, AtomizeItem(b[j]), collation, namespaces, binaryOrdering)) return true;
            return false;
        }
        var bAtoms = Atomize(b);
        for (int i = 0; i < na; i++)
        {
            budget?.Tick(bAtoms.Length);   // SECREV2-1: the pair loop is quadratic; charge one row of pairs and poll the clock (limits only)
            var x = AtomizeItem(a[i]);
            for (int j = 0; j < bAtoms.Length; j++)
                if (GeneralPair(vop, x, bAtoms[j], collation, namespaces, binaryOrdering)) return true;
        }
        return false;
    }

    /// <summary>
    /// <c>a = b</c> answered from a hash index (or the bounds of a range) instead of pairwise. Applies only when the values on both
    /// sides are all integers or all string-like (see <see cref="AtomIndex"/>), where no type error can occur and equality is hash
    /// equality; returns false (and the caller scans pairwise) otherwise.
    /// </summary>
    private static bool TryIndexedEquals(ISequence a, int na, ISequence b, int nb, Evaluation.XPathCollation? collation, bool aIsStable, bool bIsStable, out bool result)
    {
        result = false;
        bool bigIsB = nb >= na;
        var big = bigIsB ? b : a;
        var small = bigIsB ? a : b;
        int nsmall = bigIsB ? na : nb;
        if (big is Evaluation.RangeSequence rs)
        {
            for (int i = 0; i < nsmall; i++)
                if (small[i] is not XsInteger) return false;
            for (int i = 0; i < nsmall; i++)
            {
                long v = ((XsInteger)small[i]).Value;
                // Unsigned distance from the start: correct even when v - Start would overflow a signed long.
                if (v >= rs.Start && unchecked((ulong)(v - rs.Start)) < (ulong)rs.Count) { result = true; return true; }
            }
            return true;
        }
        var idx = AtomIndex.For(big, bigIsB ? bIsStable : aIsStable, immediate: nsmall >= AtomIndex.MinLength);
        if (idx == null) return false;
        if (idx.IsStrings && collation != null) return false;
        int shape = idx.IsIntegers ? 1 : 2;
        if (nsmall == 1)
        {
            var p = AtomizeItem(small[0]);
            if (AtomIndex.ShapeOf(p) != shape) return false;
            result = shape == 1 ? idx.Contains(((XsInteger)p).Value) : idx.Contains(p.StringValue);
            return true;
        }
        var probes = new IAtomicValue[nsmall];
        for (int i = 0; i < nsmall; i++)
        {
            var p = AtomizeItem(small[i]);
            if (AtomIndex.ShapeOf(p) != shape) return false;
            probes[i] = p;
        }
        foreach (var p in probes)
            if (shape == 1 ? idx.Contains(((XsInteger)p).Value) : idx.Contains(p.StringValue)) { result = true; return true; }
        return true;
    }

    /// <summary>One pair of a general comparison: apply the XPath 2.0 untypedAtomic conversion rules, then value-compare.</summary>
    internal static bool GeneralPair(BinaryOp valueOp, IAtomicValue x, IAtomicValue y, Evaluation.XPathCollation? collation = null, Parsing.StaticNamespaces? namespaces = null, bool binaryOrdering = false)
    {
        // Fast paths for the overwhelmingly common pairs (no untypedAtomic conversion, no promotion, nothing that can raise).
        if (x is XsInteger xi && y is XsInteger yi)
        {
            long l = xi.Value, r = yi.Value;
            switch (valueOp)
            {
                case BinaryOp.ValEq: return l == r;
                case BinaryOp.ValNe: return l != r;
                case BinaryOp.ValLt: return l < r;
                case BinaryOp.ValLe: return l <= r;
                case BinaryOp.ValGt: return l > r;
                case BinaryOp.ValGe: return l >= r;
            }
        }
        else if (collation == null && x is XsString xs && y is XsString ys)
        {
            if (valueOp == BinaryOp.ValEq) return string.Equals(xs.Value, ys.Value, StringComparison.Ordinal);
            if (valueOp == BinaryOp.ValNe) return !string.Equals(xs.Value, ys.Value, StringComparison.Ordinal);
        }
        bool ux = x is XsUntypedAtomic, uy = y is XsUntypedAtomic;
        if (ux && !uy) x = ConvertUntyped((XsUntypedAtomic)x, y, namespaces);
        else if (uy && !ux) y = ConvertUntyped((XsUntypedAtomic)y, x, namespaces);
        // untyped vs untyped: both compared as strings (ValueCompare treats untyped as string).
        return ValueCompare(valueOp, x, y, collation, binaryOrdering);
    }

    private static IAtomicValue ConvertUntyped(XsUntypedAtomic u, IAtomicValue other, Parsing.StaticNamespaces? namespaces = null) => other is XsBinary ? Cast(u, other.Type) : Category(other) switch
    {
        Cat.Numeric => Cast(u, XsType.Double),
        Cat.Str => new XsString(u.Value),
        Cat.Bool => Cast(u, XsType.Boolean),
        Cat.QName => namespaces != null ? CastToQName(u.Value, namespaces) : Cast(u, XsType.QName),
        Cat.Date => Cast(u, XsType.Date),
        Cat.Other when IsDateTimeFamily(other.Type) => Cast(u, other.Type),
        _ => throw new XPathDynamicException("XPTY0004", $"Cannot compare xs:untypedAtomic with {other.Type}"),
    };

    /// <summary>Total order for order by / min / max. NaN sorts before every other number (and equals NaN). Strings by code point.</summary>
    public static int Compare(IAtomicValue a, IAtomicValue b, Evaluation.XPathCollation? collation = null)
    {
        if (IsDateTimeFamily(a.Type) || IsDateTimeFamily(b.Type)) return DtCompare(a, b);
        if (a is XsBinary ba && b is XsBinary bb && ba.Type == bb.Type) return Math.Sign(ba.Bytes.SequenceCompareTo(bb.Bytes));
        var ca = Category(a);
        var cb = Category(b);
        if (ca != cb || ca == Cat.Other || ca == Cat.QName)
            throw new XPathDynamicException("XPTY0004", $"Cannot order {a.Type} with {b.Type}");
        switch (ca)
        {
            case Cat.Numeric:
                int c = NumCompare(a, b, out bool un);
                if (!un) return c;
                bool na = IsNaN(a), nb = IsNaN(b);
                return na && nb ? 0 : na ? -1 : 1;
            case Cat.Str:
                return collation == null ? CodepointCompare(a.StringValue, b.StringValue) : collation.Compare(a.StringValue, b.StringValue);
            case Cat.Date:
                return DateCompare((XsDate)a, (XsDate)b);
            default:
                return ((XsBoolean)a).Value.CompareTo(((XsBoolean)b).Value);
        }
    }

    /// <summary>xs:date ordering by start-of-day instant; timezone-less values use <see cref="ImplicitTimezoneMinutes"/>.</summary>
    private static int DateCompare(XsDate a, XsDate b)
    {
        int tz = ImplicitTimezoneMinutes;
        return a.ToUtcMinutes(tz).CompareTo(b.ToUtcMinutes(tz));
    }

    private static bool IsNaN(IAtomicValue v) => v switch
    {
        XsDouble d => double.IsNaN(d.Value),
        XsFloat f => float.IsNaN(f.Value),
        _ => false,
    };
}
