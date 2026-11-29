using Xslt.XPath.Ast;

namespace Xslt.XPath.Parsing;

/// <summary>Public entry of the XQuery front end (package XQ0 seam): <see cref="XPathParser"/> for expressions, this class for modules.</summary>
internal static class XQueryParser
{
    /// <summary>Parses a main or library module. Today every input raises XPST0003 ("not implemented"); package XQ1 supplies the prolog.</summary>
    internal static ModuleAst ParseModule(string query, StaticNamespaces? ns = null, Xslt.XPath.Schema.ISchemaContext? schema = null, CancellationToken token = default) =>
        new ParserCore(query ?? throw new ArgumentNullException(nameof(query)), ns ?? new StaticNamespaces(),
            LanguageFeatureTable.For(XPathLanguageVersion.XQuery31))
        {
            SchemaContext = schema is { IsSchemaAware: true } ? schema : null,
            Budget = Xslt.XPath.Security.ExecutionBudget.Create(null, null, token),
        }.ParseModule();
}
