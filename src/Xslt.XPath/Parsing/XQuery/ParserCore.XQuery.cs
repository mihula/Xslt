using Xslt.XPath.Ast;

namespace Xslt.XPath.Parsing;

// XQuery parser extension points (package XQ0). One stub per area, each in the file of the package that implements it:
//   ParserCore.Module.cs     XQ1  prolog, module declaration, ParseModule
//   ParserCore.Flwor.cs      XQ2  FLWOR
//   ParserCore.Computed.cs   XQ3  computed constructors
//   ParserCore.Misc.cs       XQ4  typeswitch, try/catch, pragma, ordered/unordered, validate, string constructor
//   ParserCore.Direct.cs     XQ5  direct constructors
// A stub returns false ("not my construct") so the XPath grammar proceeds and reports XPST0003 exactly as before.
internal sealed partial class ParserCore
{
    /// <summary>Entry of all XQuery <c>ExprSingle</c> forms: dispatches to the per-area stubs.</summary>
    private bool TryParseXQueryExprSingle(out Expr expr)
    {
        if (TryParseFlwor(out expr)) return true;
        if (TryParseXQueryMisc(out expr)) return true;
        return false;
    }

    /// <summary>Entry of all XQuery <c>PrimaryExpr</c> forms (constructors).</summary>
    private bool TryParseXQueryPrimary(out Expr expr)
    {
        if (TryParseXQueryMiscPrimary(out expr)) return true;
        if (TryParseDirectConstructor(out expr)) return true;
        if (TryParseComputedConstructor(out expr)) return true;
        return false;
    }
}
