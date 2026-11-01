// Sample (b): XPath and XQuery evaluation from a host, using only the packages: a host extension function, an execution budget and a CancellationToken.
//
// The same C# function (acme:slug) is registered once and used from an XPath expression and from an XQuery. A policy with a step limit stops a runaway expression
// (XSEC0003) and a cancelled token stops another one (XSEC0004). The program exits with a non-zero code when anything differs from what is stated here.
using Xslt.XPath;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Extensions;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XQuery;

const string Ns = "urn:acme:fn";

// The host decides what a query may call: nothing outside this set is available.
ExtensionFunctionSet functions = new ExtensionFunctionSetBuilder()
    .Namespace(Ns, ns => ns.Function("slug", (string s) => s.Trim().ToLowerInvariant().Replace(' ', '-'), o => o.Deterministic()))
    .Build();

XdmDocument doc = XdmTreeBuilder.Parse("<doc><title>Hello Big World</title></doc>");

// ---- XPath: compile once, evaluate against a context item
StaticContext sc = StaticContext.Default.WithNamespace("acme", Ns).WithExtensionFunctions(functions);
XPathExpression slug = XPathExpression.Compile("acme:slug(/doc/title)", sc);
string xpathResult = slug.Evaluate(new DynamicContext(doc.Root)).Single().StringValue;
Console.WriteLine($"XPath  acme:slug(/doc/title) = {xpathResult}");

// ---- XQuery: the same function, bound by a namespace declaration of the query
var queryCompiler = new XQueryCompiler { ExtensionFunctions = functions };
XQueryExecutable query = queryCompiler.Compile("declare namespace acme = 'urn:acme:fn'; acme:slug(string(/doc/title))");
string xqueryResult = query.Evaluate(doc.Root).Single().StringValue;
Console.WriteLine($"XQuery acme:slug(string(/doc/title)) = {xqueryResult}");

// ---- Budget: a policy with a step limit; the expression below would run 10 million iterations
SecurityPolicy tight = SecurityPolicy.Permissive with { Limits = new SecurityLimits { MaxSteps = 10_000 } };
XPathExpression runaway = XPathExpression.Compile("count(for $i in 1 to 10000000 return $i * 2)", sc);
string? stepCode = null;
try { runaway.Evaluate(new DynamicContext(doc.Root) { Security = tight }); }
catch (XPathErrorException e) { stepCode = e.ErrorCode; }
Console.WriteLine($"budget: {stepCode}");

// ---- CancellationToken: the same kind of expression, cancelled from outside after 100 ms (the step limit is set far above what 100 ms can reach)
SecurityPolicy roomy = SecurityPolicy.Permissive with { Limits = new SecurityLimits { MaxSteps = long.MaxValue / 4 } };
XPathExpression endless = XPathExpression.Compile("count(for $i in 1 to 2000000000 return $i)", sc);
string? cancelCode = null;
using (var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100)))
{
    try { endless.Evaluate(new DynamicContext(doc.Root) { Security = roomy }, cts.Token); }
    catch (XPathErrorException e) { cancelCode = e.ErrorCode; }
}
Console.WriteLine($"cancellation: {cancelCode}");

// ---- The same budget and token for an XQuery
var limited = new XQueryCompiler { Security = tight };
XQueryExecutable queryRunaway = limited.Compile("count(for $i in 1 to 10000000 return $i * 2)");
string? xqueryStepCode = null;
try { queryRunaway.Evaluate(doc.Root); }
catch (XPathErrorException e) { xqueryStepCode = e.ErrorCode; }
Console.WriteLine($"XQuery budget: {xqueryStepCode}");

bool ok = xpathResult == "hello-big-world" && xqueryResult == "hello-big-world"
    && stepCode == "XSEC0003" && cancelCode == "XSEC0004" && xqueryStepCode == "XSEC0003";
if (!ok)
{
    Console.Error.WriteLine("FAIL: unexpected result");
    return 1;
}
Console.WriteLine("XPathHost OK");
return 0;
