namespace Xslt.XPath.Evaluation;

/// <summary>
/// The XPath language level an expression is compiled under (docs/architecture.md, "Language versions and function modules").
/// It is part of the compiled expression; <see cref="StaticContext.Default"/> and every existing caller stay on
/// <see cref="XPath20"/>, which is strictly XPath 2.0.
/// </summary>
public enum XPathLanguageVersion
{
    /// <summary>XPath 2.0.</summary>
    XPath20 = 20,
    /// <summary>XPath 3.0.</summary>
    XPath30 = 30,
    /// <summary>XPath 3.1.</summary>
    XPath31 = 31,
    /// <summary>
    /// XQuery 3.1 (package XQ0): a strict superset of <see cref="XPath31"/> (it compares as <c>&gt;= XPath31</c>, so every 3.1 behaviour
    /// switch applies). It additionally enables the <c>LanguageFeatures.XQuery*</c> flags; the XPath levels never see them.
    /// </summary>
    XQuery31 = 131,
}

/// <summary>
/// Syntax and semantics switches derived once from <see cref="XPathLanguageVersion"/> by <see cref="LanguageFeatureTable"/>.
/// The parser and the static checker test these flags; they never compare versions themselves.
/// Flags for constructs that later work packages add are declared here already (nothing consults them yet),
/// so the table is complete from the start.
/// </summary>
[Flags]
internal enum LanguageFeatures : long
{
    None = 0,
    /// <summary><c>a || b</c> (string concatenation).</summary>
    StringConcat = 1L << 0,
    /// <summary><c>a ! b</c> (simple map operator).</summary>
    SimpleMap = 1L << 1,
    /// <summary><c>let $x := e return r</c>.</summary>
    LetExpression = 1L << 2,
    /// <summary><c>Q{uri}local</c> braced URI literals.</summary>
    BracedUriLiteral = 1L << 3,
    /// <summary><c>name#arity</c> named function references.</summary>
    NamedFunctionRef = 1L << 4,
    /// <summary><c>function($x) { ... }</c> inline functions and the <c>function(...)</c> sequence types.</summary>
    InlineFunction = 1L << 5,
    /// <summary><c>f(?, 1)</c> argument placeholders.</summary>
    PartialApplication = 1L << 6,
    /// <summary><c>switch (e) case ... return ... default return ...</c>.</summary>
    SwitchExpression = 1L << 7,
    /// <summary>Dynamic function calls <c>$f(args)</c>.</summary>
    DynamicFunctionCall = 1L << 8,
    /// <summary>XPath 3.0 numeric literal forms (hexadecimal and binary).</summary>
    ExtendedNumericLiterals = 1L << 9,
    /// <summary><c>map { k: v }</c> constructors and <c>map(*)</c> types (3.1).</summary>
    MapConstructor = 1L << 10,
    /// <summary><c>[ ... ]</c> and <c>array { ... }</c> constructors and <c>array(*)</c> types (3.1).</summary>
    ArrayConstructor = 1L << 11,
    /// <summary><c>e?key</c> lookup and unary <c>?key</c> (3.1).</summary>
    Lookup = 1L << 12,
    /// <summary><c>e =&gt; f(args)</c> arrow operator (3.1).</summary>
    ArrowOperator = 1L << 13,
    /// <summary>The 3.x function library (modules registered with a minimum version).</summary>
    Library30 = 1L << 14,
    /// <summary>XQuery expression forms that extend <c>ExprSingle</c>/<c>PrimaryExpr</c> (FLWOR, <c>typeswitch</c>, <c>try</c>, constructors, ...). Parser extension point <c>TryParseXQueryExprSingle</c>.</summary>
    XQueryExpressions = 1L << 15,
    /// <summary>XQuery prolog and library modules (<c>ParseModule</c>).</summary>
    XQueryProlog = 1L << 16,
    /// <summary>XQuery lexical differences: predefined entity and character references in string literals, pragma token <c>(#</c>.</summary>
    XQueryLexical = 1L << 17,
}

/// <summary>The feature table: one row per language version, each a superset of the previous one.</summary>
internal static class LanguageFeatureTable
{
    private const LanguageFeatures F20 = LanguageFeatures.None;

    private const LanguageFeatures F30 = F20
        | LanguageFeatures.StringConcat | LanguageFeatures.SimpleMap | LanguageFeatures.LetExpression
        | LanguageFeatures.BracedUriLiteral | LanguageFeatures.NamedFunctionRef | LanguageFeatures.InlineFunction
        | LanguageFeatures.PartialApplication | LanguageFeatures.SwitchExpression | LanguageFeatures.DynamicFunctionCall
        | LanguageFeatures.ExtendedNumericLiterals | LanguageFeatures.Library30;

    private const LanguageFeatures F31 = F30
        | LanguageFeatures.MapConstructor | LanguageFeatures.ArrayConstructor | LanguageFeatures.Lookup
        | LanguageFeatures.ArrowOperator;

    private const LanguageFeatures FQ31 = F31
        | LanguageFeatures.XQueryExpressions | LanguageFeatures.XQueryProlog | LanguageFeatures.XQueryLexical;

    public static LanguageFeatures For(XPathLanguageVersion version) => version switch
    {
        XPathLanguageVersion.XPath20 => F20,
        XPathLanguageVersion.XPath30 => F30,
        XPathLanguageVersion.XPath31 => F31,
        XPathLanguageVersion.XQuery31 => FQ31,
        _ => throw new ArgumentOutOfRangeException(nameof(version), version, "unknown XPath language version"),
    };
}
