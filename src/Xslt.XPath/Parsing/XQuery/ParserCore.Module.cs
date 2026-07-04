using Xslt.XPath.Ast;

namespace Xslt.XPath.Parsing;

internal sealed partial class ParserCore
{
    /// <summary>Parses a main module (prolog and body) or a library module. Package XQ1 replaces this stub.</summary>
    public ModuleAst ParseModule() =>
        throw new XPathStaticException("XPST0003", "XQuery modules are not implemented yet (package XQ1)", _cur.Start);
}
