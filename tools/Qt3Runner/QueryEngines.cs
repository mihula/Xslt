using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Qt3Runner;

/// <summary>
/// The engine seam of the runner (like IXsltEngine in XsltRunner): compiles and evaluates the test text. Compilation and evaluation errors
/// are reported through <see cref="ActualResult.ErrorCode"/>; any other exception is an engine crash and propagates.
/// </summary>
public interface IQueryEngine
{
    string Name { get; }
    ActualResult Run(string text, StaticContext sc, DynamicContext dyn, TestCase tc);
}

/// <summary>Today's path: <c>XPathExpression.Compile</c> at the level of the static context (XPath 2.0/3.0/3.1, or XQuery31 for the expression subset).</summary>
public sealed class ExpressionEngine : IQueryEngine
{
    public string Name => "expression";

    public ActualResult Run(string text, StaticContext sc, DynamicContext dyn, TestCase tc)
    {
        try
        {
            var expr = XPathExpression.Compile(text, sc);
            return new ActualResult { Sequence = expr.Evaluate(dyn) };
        }
        catch (XPathStaticException ex) { return new ActualResult { ErrorCode = ex.ErrorCode, ErrorMessage = ex.Message }; }
        catch (XPathDynamicException ex) { return new ActualResult { ErrorCode = ex.ErrorCode, ErrorMessage = ex.Message }; }
    }
}

/// <summary>Adapter onto <c>Xslt.XQuery.XQueryCompiler</c> (<c>--engine xquery</c>). Module registry (the catalog's module elements) since XQ6; output-option mapping comes with XQ7.</summary>
public sealed class XQueryEngineAdapter : IQueryEngine
{
    public string Name => "xquery";

    public ActualResult Run(string text, StaticContext sc, DynamicContext dyn, TestCase tc)
    {
        try
        {
            // A test compiled at XPath level (see TestExecutor: tests that name no XQuery version) takes the expression path.
            if (sc.LanguageVersion != XPathLanguageVersion.XQuery31) return new ExpressionEngine().Run(text, sc, dyn, tc);
            var compiler = new Xslt.XQuery.XQueryCompiler { StaticContext = sc };
            if (tc.Modules.Count > 0)
            {
                // The catalog's <module> elements are the host's module registry (trusted, outside the security policy).
                var resolver = new Xslt.XQuery.InMemoryModuleResolver();
                foreach (var (uri, file, location) in tc.Modules)
                    if (File.Exists(file)) resolver.Add(uri, File.ReadAllText(file), location ?? new Uri(file).AbsoluteUri);
                compiler.ModuleResolver = resolver;
            }
            var exe = compiler.Compile(text);
            var seq = exe.Evaluate(dyn);
            // XQ7: serialization is the executable's own (output declarations, parameter document, the shared serializer).
            var serCtx = new Xslt.XQuery.XQueryContext { DocumentResolver = dyn.DocumentResolver, CollectionResolver = dyn.CollectionResolver, Security = Xslt.XPath.Security.SecurityPolicy.Permissive };
            return new ActualResult { Sequence = seq, Serializer = r => exe.Serialize(r, (XdmMap?)null, serCtx) };
        }
        catch (XPathStaticException ex) { return new ActualResult { ErrorCode = ex.ErrorCode, ErrorMessage = ex.Message }; }
        catch (XPathDynamicException ex) { return new ActualResult { ErrorCode = ex.ErrorCode, ErrorMessage = ex.Message }; }
    }
}
