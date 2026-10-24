using Xslt.XPath.Ast;
using Xslt.XPath.Functions;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

/// <summary>
/// The XPath 1.0 compatibility rules (XPath 2.0 "backwards compatible behavior"), applied by the evaluator when
/// <see cref="StaticContext.XPath10Compatibility"/> is on: function argument conversion, general comparison,
/// and arithmetic / unary operand conversion.
/// </summary>
internal static class XPath10Compat
{
    // ------------------------------------------------------------------ number()

    internal static readonly XsDouble NaN = new(double.NaN);

    /// <summary>fn:number for one atomic value: casts to xs:double, NaN when the cast fails.</summary>
    internal static IAtomicValue Number(IAtomicValue a)
    {
        if (a is XsDouble) return a;
        try { return Atomics.Cast(a, XsType.Double); }
        catch (XPathDynamicException) { return NaN; }
    }

    /// <summary>
    /// Operand of arithmetic or unary +/- (XPath 2.0 3.4): the empty sequence becomes NaN, only the first item of a longer sequence is
    /// used, and booleans, strings, untyped values and every numeric value (xs:decimal including xs:integer, xs:float) go through
    /// fn:number, i.e. become xs:double. xs:double itself and other types (dates, durations, ...) are kept.
    /// </summary>
    internal static IAtomicValue ArithmeticOperand(ISequence s)
    {
        if (s.Count == 0) return NaN;
        var a = Atomics.AtomizeItem(s[0]);
        return a is XsString or XsBoolean or XsUntypedAtomic || (a is not XsDouble && AtomicTypes.IsNumeric(a)) ? Number(a) : a;
    }

    // ------------------------------------------------------------------ function arguments

    // Parameter kinds, one letter per parameter ('-' = leave as is; missing letters = leave as is):
    //   A  single item or optional single item: only the first item is used
    //   S  xs:string?: first item; a non-string value goes through fn:string
    //   s  xs:string: like S, and the empty sequence becomes ""
    //   N  numeric?: first item; a non-numeric value goes through fn:number;
    //      the empty sequence becomes NaN (QT3 xpath-compat-0302, attr/version-021)
    //   D  xs:double: like N
    private static readonly Dictionary<string, string> FnSignatures = new(StringComparer.Ordinal)
    {
        ["string"] = "A", ["number"] = "A", ["data"] = "-",
        ["string-length"] = "S", ["normalize-space"] = "S", ["upper-case"] = "S", ["lower-case"] = "S",
        ["substring"] = "sDD", ["substring-before"] = "SSs", ["substring-after"] = "SSs",
        ["contains"] = "SSs", ["starts-with"] = "SSs", ["ends-with"] = "SSs",
        ["translate"] = "Sss", ["compare"] = "SSs", ["codepoint-equal"] = "SS",
        ["string-to-codepoints"] = "S", ["matches"] = "Sss", ["replace"] = "Ssss", ["tokenize"] = "Sss",
        ["string-join"] = "-s", ["normalize-unicode"] = "Ss",
        ["encode-for-uri"] = "S", ["iri-to-uri"] = "S", ["escape-html-uri"] = "S",
        ["doc"] = "S", ["doc-available"] = "S", ["resolve-uri"] = "SS",
        ["round"] = "N", ["floor"] = "N", ["ceiling"] = "N", ["abs"] = "N", ["round-half-to-even"] = "NA",
        ["subsequence"] = "-DD", ["insert-before"] = "-A", ["remove"] = "-A",
        ["distinct-values"] = "-s",
        ["name"] = "A", ["local-name"] = "A", ["namespace-uri"] = "A", ["node-name"] = "A", ["root"] = "A",
        ["base-uri"] = "A", ["document-uri"] = "A", ["nilled"] = "A", ["lang"] = "SA", ["id"] = "-A", ["idref"] = "-A",
        ["index-of"] = "-As", ["sum"] = "-A", ["min"] = "-s", ["max"] = "-s", ["deep-equal"] = "--s",
        ["collection"] = "S", ["trace"] = "-s", ["error"] = "As",
        // date, time and duration functions: every parameter is xs:...? (single item or optional single item)
        ["dateTime"] = "AA",
        ["years-from-duration"] = "A", ["months-from-duration"] = "A", ["days-from-duration"] = "A",
        ["hours-from-duration"] = "A", ["minutes-from-duration"] = "A", ["seconds-from-duration"] = "A",
        ["year-from-dateTime"] = "A", ["month-from-dateTime"] = "A", ["day-from-dateTime"] = "A", ["hours-from-dateTime"] = "A",
        ["minutes-from-dateTime"] = "A", ["seconds-from-dateTime"] = "A", ["timezone-from-dateTime"] = "A",
        ["year-from-date"] = "A", ["month-from-date"] = "A", ["day-from-date"] = "A", ["timezone-from-date"] = "A",
        ["hours-from-time"] = "A", ["minutes-from-time"] = "A", ["seconds-from-time"] = "A", ["timezone-from-time"] = "A",
        ["adjust-dateTime-to-timezone"] = "AA", ["adjust-date-to-timezone"] = "AA", ["adjust-time-to-timezone"] = "AA",
        // QName and namespace functions
        ["QName"] = "Ss", ["resolve-QName"] = "SA", ["prefix-from-QName"] = "A", ["local-name-from-QName"] = "A",
        ["namespace-uri-from-QName"] = "A", ["namespace-uri-for-prefix"] = "SA", ["in-scope-prefixes"] = "A",
    };

    /// <summary>Converts the evaluated arguments of a call in place according to the compatibility function-conversion rules.</summary>
    internal static void ConvertArguments(QName name, ISequence[] args)
    {
        if (name.Namespace == FunctionLibrary.XsNamespace)
        {
            if (args.Length == 1) args[0] = ConvertArg('A', args[0]);
            return;
        }
        if (name.Namespace != FunctionLibrary.FnNamespace) return;
        if (name.Local == "concat")
        {
            for (int i = 0; i < args.Length; i++) args[i] = ConvertArg('A', args[i]);
            return;
        }
        if (!FnSignatures.TryGetValue(name.Local, out var sig)) return;
        for (int i = 0; i < args.Length && i < sig.Length; i++) args[i] = ConvertArg(sig[i], args[i]);
    }

    /// <summary>The first-item rule: a sequence of several items is replaced by its first item.</summary>
    internal static ISequence FirstItem(ISequence s) => s.Count > 1 ? s[0] : s;

    private static ISequence ConvertArg(char kind, ISequence arg)
    {
        if (kind == '-') return arg;
        int n = arg.Count;
        switch (kind)
        {
            case 'A':
                return n > 1 ? arg[0] : arg;
            case 'S' or 's':
                {
                    if (n == 0) return kind == 's' ? XsString.Empty : arg;
                    var item = arg[0];
                    if (item is INode) return item;
                    var a = (IAtomicValue)item;
                    return a is XsString or XsUntypedAtomic or XsAnyUri ? item : XsString.Of(a.StringValue);
                }
            default: // 'N' or 'D'
                {
                    if (n == 0) return NaN;
                    var a = Atomics.AtomizeItem(arg[0]);
                    return AtomicTypes.IsNumeric(a) ? a : Number(a);
                }
        }
    }

    // ------------------------------------------------------------------ general comparison

    private static BinaryOp ToValueOp(BinaryOp op) => op switch
    {
        BinaryOp.GenEq => BinaryOp.ValEq,
        BinaryOp.GenNe => BinaryOp.ValNe,
        BinaryOp.GenLt => BinaryOp.ValLt,
        BinaryOp.GenLe => BinaryOp.ValLe,
        BinaryOp.GenGt => BinaryOp.ValGt,
        _ => BinaryOp.ValGe,
    };

    private static bool IsSingleBoolean(ISequence s) => s.Count == 1 && s[0] is XsBoolean;

    private static bool IsRelational(BinaryOp valueOp) => valueOp is BinaryOp.ValLt or BinaryOp.ValLe or BinaryOp.ValGt or BinaryOp.ValGe;

    /// <summary>
    /// General comparison with XPath 1.0 compatibility mode true (XPath 2.0 3.5.2): a single atomic xs:boolean operand converts the
    /// other operand to its effective boolean value; otherwise the operands are atomized and every pair is compared with
    /// fn:number applied to both items for the relational operators, or when either item is numeric, and with the ordinary
    /// XPath 2.0 general comparison rules in all other cases (so xs:string against xs:boolean is still XPTY0004).
    /// </summary>
    internal static bool GeneralCompare(BinaryOp op, ISequence a, ISequence b, XPathCollation? collation = null, Security.ExecutionBudget? budget = null)
    {
        var vop = ToValueOp(op);
        if (IsSingleBoolean(a) || IsSingleBoolean(b))
            return Atomics.ValueCompare(vop, XsBoolean.Of(Atomics.EffectiveBooleanValue(a)), XsBoolean.Of(Atomics.EffectiveBooleanValue(b)));
        int na = a.Count, nb = b.Count;
        if (na == 0 || nb == 0) return false;
        var bAtoms = new IAtomicValue[nb];
        for (int j = 0; j < nb; j++) bAtoms[j] = Atomics.AtomizeItem(b[j]);
        for (int i = 0; i < na; i++)
        {
            budget?.Tick(nb);   // SECREV2-1 (limits only)
            var x = Atomics.AtomizeItem(a[i]);
            for (int j = 0; j < nb; j++)
                if (Pair(vop, x, bAtoms[j], collation)) return true;
        }
        return false;
    }

    private static bool Pair(BinaryOp vop, IAtomicValue x, IAtomicValue y, XPathCollation? collation)
    {
        // Rule 3: the relational operators convert every item with fn:number, whatever its type.
        // Magnitude rule 1: a numeric operand makes both sides xs:double (fn:number).
        if (IsRelational(vop) || AtomicTypes.IsNumeric(x) || AtomicTypes.IsNumeric(y))
            return Atomics.ValueCompare(vop, Number(x), Number(y));
        // Everything else (strings, booleans inside longer sequences, QNames, dates, ...) follows the XPath 2.0 general comparison rules.
        return Atomics.GeneralPair(vop, x, y, collation);
    }
}
