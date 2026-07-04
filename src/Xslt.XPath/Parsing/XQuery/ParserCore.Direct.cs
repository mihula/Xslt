using Xslt.XPath.Ast;

namespace Xslt.XPath.Parsing;

internal sealed partial class ParserCore
{
    /// <summary>Package XQ5 replaces this stub (direct element, comment and PI constructors; uses <c>XPathLexer.Seek</c>).</summary>
    private bool TryParseDirectConstructor(out Expr expr)
    {
        expr = null!;
        return false;
    }
}
