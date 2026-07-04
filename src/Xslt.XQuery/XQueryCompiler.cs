using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

namespace Xslt.XQuery;

/// <summary>
/// Compiles XQuery 3.1 queries (package XQ0: shell). Today only prolog-free queries compile (through the XPath front end at
/// <see cref="XPathLanguageVersion.XQuery31"/>); anything the grammar does not know yet raises XPST0003 exactly as the XPath parser does.
/// Packages XQ1 (prolog, <c>QueryModule</c>) and XQ6 (modules) fill this class in.
/// </summary>
public sealed class XQueryCompiler
{
    /// <summary>The static context the query body is compiled under (namespaces, base URI, collations, declared external variables).</summary>
    public StaticContext StaticContext { get; set; } = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XQuery31).Build();

    /// <summary>Compiles <paramref name="query"/>. Throws <see cref="XPathStaticException"/> (XPST0003 for unsupported syntax).</summary>
    public XQueryExecutable Compile(string query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var sc = StaticContext.LanguageVersion == XPathLanguageVersion.XQuery31 ? StaticContext : StaticContext.WithLanguageVersion(XPathLanguageVersion.XQuery31);
        return new XQueryExecutable(XPathExpression.Compile(query, sc));
    }
}

/// <summary>A compiled query; immutable, evaluated with one <see cref="DynamicContext"/> per thread.</summary>
public sealed class XQueryExecutable
{
    private readonly XPathExpression _body;

    internal XQueryExecutable(XPathExpression body) { _body = body; }

    /// <summary>Always false (XQuery Update is out of scope).</summary>
    public bool IsUpdating => false;

    /// <summary>Evaluates the query. Dynamic errors surface as <see cref="XPathException"/>.</summary>
    public XdmSequence Evaluate(DynamicContext context) => _body.Evaluate(context);
}
