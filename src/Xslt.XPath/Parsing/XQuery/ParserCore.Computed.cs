using Xslt.XPath.Ast;

namespace Xslt.XPath.Parsing;

internal sealed partial class ParserCore
{
    /// <summary>Package XQ3 replaces this stub (computed element, attribute, document, text, comment, PI and namespace constructors).</summary>
    private bool TryParseComputedConstructor(out Expr expr)
    {
        expr = null!;
        return false;
    }
}
