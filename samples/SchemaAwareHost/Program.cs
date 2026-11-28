// Sample (d): opt-in schema awareness in an XSLT host under the default Restricted security policy, using only the packages.
//
// Four runs of one stylesheet (data/report.xsl: xsl:import-schema, strict validation of the source, typed values, xsl:validate):
//  1. the defaults: the processor is not schema-aware, so xsl:import-schema is a static error (XTSE1650);
//  2. EnableSchemaAwareness is switched on, but the schema is in a directory outside the stylesheet's own and the policy is still Restricted: the import is refused (XSEC0001);
//  3. the host names that one directory in Security.AllowedDirectories (every other rule of the Restricted preset stays): the schema is loaded, the values are typed;
//  4. the same executable run on a document that breaks the schema: the strict validation of the source fails (XTTE1510), nothing is output.
// The program exits with a non-zero code when any run does something else.
using Xslt.Transform;
using Xslt.XPath;
using Xslt.XPath.Xdm;

string baseDir = AppContext.BaseDirectory;
string stylesheet = Path.Combine(baseDir, "data", "report.xsl");
string schemaDir = Path.Combine(baseDir, "schemas");

static XsltExecutable Compile(XsltCompilerOptions options, string stylesheet) => new XsltCompiler(options).Compile(new Uri(stylesheet));

static string Run(XsltExecutable executable, string input)
{
    var run = executable.CreateTransformation();   // per-run state; the executable is immutable and may be shared between threads
    using var stream = File.OpenRead(input);
    run.InitialContextItem = XdmTreeBuilder.Load(stream, new Uri(input).AbsoluteUri).Root;
    return run.Transform().Serialize();
}

static bool Expect<TException>(string what, string code, Action action) where TException : XPathErrorException
{
    try { action(); }
    catch (TException e) when (e.ErrorCode == code)
    {
        Console.WriteLine($"{what}: refused as expected ({e.ErrorCode})");
        return true;
    }
    catch (XPathErrorException e)
    {
        Console.Error.WriteLine($"FAIL: {what}: expected {code}, got {e.ErrorCode}: {e.Message}");
        return false;
    }
    Console.Error.WriteLine($"FAIL: {what}: no error, expected {code}");
    return false;
}

string good = Path.Combine(baseDir, "data", "catalog.xml");
string bad = Path.Combine(baseDir, "data", "invalid-catalog.xml");

// 1. Not schema-aware by default: the untyped path stays the zero-cost default and xsl:import-schema is rejected.
if (!Expect<XsltStaticException>("default options", "XTSE1650", () => Compile(new XsltCompilerOptions(), stylesheet))) return 1;

// 2. Schema-aware, default security policy: the schema file is outside the directory of the stylesheet.
var aware = new XsltCompilerOptions { EnableSchemaAwareness = true };
if (!Expect<XPathErrorException>("schema-aware, no schema access root", "XSEC0001", () => Compile(aware, stylesheet))) return 1;

// 3. The host allows exactly the schema directory; the stylesheet and the input stay under the Restricted rules.
var allowed = new XsltCompilerOptions { EnableSchemaAwareness = true };
allowed.Security.AllowedDirectories.Add(schemaDir);
XsltExecutable executable = Compile(allowed, stylesheet);
string report = Run(executable, good).ReplaceLineEndings("\n");
Console.WriteLine(report);

const string expected =
    "AB-001: 2 x 2.5, price is xs:decimal, quantity is xs:positiveInteger, added in 2026 (xs:date)\n" +
    "CD-002: 3 x 4, price is xs:decimal, quantity is xs:positiveInteger, added in 2025 (xs:date)\n" +
    "lines: 2, total: 17.00 (true)";
if (report != expected)
{
    Console.Error.WriteLine("FAIL: unexpected report");
    return 1;
}

// 4. A document that does not match the schema (quantity 0 is not an xs:positiveInteger).
if (!Expect<XPathErrorException>("invalid source document", "XTTE1510", () => Run(executable, bad))) return 1;

Console.WriteLine("SchemaAwareHost OK");
return 0;
