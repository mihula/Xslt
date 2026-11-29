using Xslt.Transform.Compilation;
using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;
using Xslt.XPath.Schema;
using Xslt.XPath;

namespace Xslt.Transform.Variables;

/// <summary>
/// A sequence type from an <c>as</c> attribute, with the function conversion rules of XPath 2.0 section 3.1.5 applied to a supplied
/// value: atomization, casting of <c>xs:untypedAtomic</c>, numeric and URI promotion and (in XPath 1.0 compatibility mode) the
/// first-item and string/number conversions. The matching itself is delegated to the XPath engine: the type is compiled as the
/// right-hand side of an <c>instance of</c> expression, so the XSLT layer needs no type machinery of its own.
/// </summary>
internal sealed class SeqType
{

    private readonly string _text;
    private readonly XPathExpression _matcher;
    private readonly XPathExpression? _itemMatcher;
    private readonly XPathExpression? _cast;
    private readonly SequenceType _type;
    private readonly bool _compat;
    private bool _v30;   // XSLT 3.0 mode: the coercion rules of XPath 3.1 apply to function types and arrays (S4, Maps/SeqTypeCoercion.cs)

    /// <summary>The declared type as written.</summary>
    public string Text => _text;

    /// <summary>The parsed XPath sequence type (S4: the signature of a stylesheet function item).</summary>
    internal SequenceType Parsed => _type;

    private SeqType(string text, XPathExpression matcher, XPathExpression? itemMatcher, XPathExpression? cast, SequenceType type, bool compat)
    {
        _text = text; _matcher = matcher; _itemMatcher = itemMatcher; _cast = cast; _type = type; _compat = compat;
    }

    /// <summary>Parses an <c>as</c> attribute; syntax and unknown-type errors surface as static errors (XPST0003, XPST0051, XPST0081).</summary>
    public static SeqType Compile(CompileContext cc, string text, Scope scope, bool compat)
    {
        string t = text.Trim();
        var sc = scope.Static.WithVariables([new QName("", "v")]);
        XPathExpression matcher;
        try { matcher = XPathExpression.Compile("$v instance of " + t, RenameVariable(sc), cc.Options.CompileBudget); }   // RT-05
        catch (XPathStaticException e) { throw XsltStaticException.FromXPath(e); }
        if (matcher.Ast is not InstanceOf io) throw new XsltStaticException("XTSE0020", $"'{text}' is not a valid sequence type");
        var type = io.Type;

        XPathExpression? itemMatcher = null, cast = null;
        if (type.AtomicType is { } name && !type.IsEmptySequence && !type.IsAnyItem)
        {
            string itemType = t.Length > 0 && t[^1] is '?' or '*' or '+' ? t[..^1].TrimEnd() : t;
            itemMatcher = XPathExpression.Compile("$v instance of " + itemType, RenameVariable(sc), cc.Options.CompileBudget);
            if (!IsAnyAtomic(name))
            {
                try { cast = XPathExpression.Compile("$v cast as " + itemType, RenameVariable(sc), cc.Options.CompileBudget); }
                catch (XPathStaticException) { cast = null; } // abstract or non-castable target: no conversion possible
            }
        }
        return new SeqType(t, matcher, itemMatcher, cast, type, compat) { _v30 = cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30 };
    }

    // The expression text uses the variable name "v" in no namespace; bind that name instead of the reserved one.
    private static StaticContext RenameVariable(StaticContext sc) => sc.WithVariables([new QName("", "v")]);

    private static bool IsAnyAtomic(QName n) => n.Namespace == "http://www.w3.org/2001/XMLSchema" && n.Local == "anyAtomicType";

    private bool IsTrivial => _type.IsAnyItem && _type.Occurrence == '*';

    private static bool Test(XPathExpression e, ISequence value)
    {
        var dc = new DynamicContext();
        dc.SetVariable(new QName("", "v"), value);
        return Atomics.EffectiveBooleanValue(e.Evaluate(dc));
    }

    public bool Matches(ISequence value) => IsTrivial || Test(_matcher, value);

    /// <summary>
    /// Converts <paramref name="value"/> to this type with the function conversion rules and returns it; throws a dynamic error with
    /// <paramref name="errorCode"/> (XTTE0570, XTTE0590, XTTE0780, XTTE0790, XTTE0505) when it cannot be converted.
    /// </summary>
    public ISequence Convert(ISequence value, string errorCode, string what)
    {
        if (IsTrivial) return value;
        if (Test(_matcher, value)) return value;
        if (_v30)
        {
            if (_type.Function != null) return Maps.SeqTypeCoercion.CoerceFunctions(_type, value, errorCode, what);
            value = Maps.SeqTypeCoercion.AtomizeArrays(_type, value);
            if (Test(_matcher, value)) return value;
        }
        var converted = value;
        if (_itemMatcher != null) converted = ConvertAtomic(value, errorCode, what);
        if (!Test(_matcher, converted))
            throw new XsltDynamicException(errorCode, $"{what} does not match the required type {_text}");
        return converted;
    }

    private ISequence ConvertAtomic(ISequence value, string errorCode, string what)
    {
        if (_compat) value = CompatReduce(value);
        var b = new Seq.Builder();
        foreach (var item in value)
        {
            if (item is not (IAtomicValue or INode)) throw new XsltDynamicException(errorCode, $"{what} contains an item that cannot be atomized");
            if (Atomics.IsTyped(item))
            {
                // SC8: a node of a schema-annotated tree: its typed values (several for a list type, none when nilled) keep their type labels.
                var typed = Atomics.AtomizeToSequenceTyped(Seq.Of(item));
                for (int k = 0; k < typed.Count; k++) b.Add(ConvertItem((IAtomicValue)typed[k], errorCode, what));
                continue;
            }
            var a = item as IAtomicValue ?? Atomics.AtomizeItem(item);
            b.Add(ConvertItem(a, errorCode, what));
        }
        return b.ToSequence();
    }

    private IAtomicValue ConvertItem(IAtomicValue a, string errorCode, string what)
    {
        if (Test(_itemMatcher!, a)) return a;
        var target = _type.AtomicType!.Value;
        bool xs = target.Namespace == "http://www.w3.org/2001/XMLSchema";
        if (_compat)
        {
            var c = CompatConvert(a, xs ? target.Local : "");
            if (c != null && Test(_itemMatcher!, c)) return c;
        }
        if (a is XsUntypedAtomic) return CastOrFail(a, errorCode, what);
        if (xs)
        {
            var u = XsAnnotated.Unwrap(a);   // SC11b: a labelled value is promoted like its underlying value
            bool numericSource = u is XsInteger or XsDecimal or XsFloat;
            if (numericSource && (target.Local == "double" || (target.Local == "float" && u is not XsFloat))) return CastOrFail(u, errorCode, what);
            if (u is XsAnyUri && target.Local == "string") return CastOrFail(u, errorCode, what);
        }
        return a;
    }

    private IAtomicValue CastOrFail(IAtomicValue a, string errorCode, string what)
    {
        if (_cast == null) return a;
        try
        {
            var dc = new DynamicContext();
            dc.SetVariable(new QName("", "v"), a);
            var r = _cast.Evaluate(dc);
            return r.Count == 1 && r[0] is IAtomicValue v ? v : a;
        }
        catch (XPathDynamicException e)
        {
            throw new XsltDynamicException(errorCode, $"{what} cannot be converted to {_text}: {e.Message}");
        }
    }

    // ---- XPath 1.0 compatibility (backwards compatible behavior of the function conversion rules) ----

    private ISequence CompatReduce(ISequence value)
    {
        // The expected type allows at most one item: only the first item of a longer sequence is used.
        if ((_type.Occurrence is ' ' or '?') && value.Count > 1) return value[0];
        return value;
    }

    private static IAtomicValue? CompatConvert(IAtomicValue a, string targetLocal)
    {
        try
        {
            switch (targetLocal)
            {
                case "string": return XsString.Of(a.StringValue);
                case "double":
                    return a is XsDouble ? a : Atomics.Cast(a, XsType.Double);
                case "boolean":
                    return XsBoolean.Of(Atomics.EffectiveBooleanValue(Seq.Of(a)));
            }
        }
        catch (XPathDynamicException)
        {
            return targetLocal == "double" ? new XsDouble(double.NaN) : null;
        }
        return null;
    }
}
