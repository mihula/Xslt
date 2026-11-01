// Sample (c): schema-aware validation and streaming from a host, using only the packages.
//
//  1. compile an XSD once (XsdSchemaCompiler) into an immutable, thread-safe schema set;
//  2. validate a document from a stream (no tree is built) and report the errors of an invalid one;
//  3. validate and read a large generated document as a stream, with bounded memory (StreamingCursor.Select);
//  4. run a schema-aware XSLT transformation with the same schema set (typed values, xsl:copy-of validation="strict").
// The program exits with a non-zero code when anything differs from what is stated here.
using System.Globalization;
using System.Text;
using Xslt.Schema;
using Xslt.Schema.Loading;
using Xslt.Schema.Validation;
using Xslt.Transform;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath.Xdm.Streaming;

string baseDir = AppContext.BaseDirectory;
string dataDir = Path.Combine(baseDir, "data");

// 1. Compile the schema.
var compiler = new XsdSchemaCompiler();
compiler.Load(new Uri(Path.Combine(dataDir, "orders.xsd")));
XsdSchemaSet schemas = compiler.Compile().GetSchemaOrThrow();   // throws SchemaCompilationException with every diagnostic when the schema has errors
var validator = new XsdValidator(schemas);

// 2. Validate documents from files.
ValidationResult Validate(string file)
{
    using var stream = File.OpenRead(file);
    return validator.Validate(stream, new Uri(file).AbsoluteUri);
}

ValidationResult good = Validate(Path.Combine(dataDir, "orders.xml"));
ValidationResult bad = Validate(Path.Combine(dataDir, "invalid-orders.xml"));
Console.WriteLine($"orders.xml: {good.Validity}, {good.Errors.Count} error(s)");
Console.WriteLine($"invalid-orders.xml: {bad.Validity}, {bad.Errors.Count} error(s)");
foreach (var e in bad.Errors) Console.WriteLine($"  {e.Path}: {e.Code}");

// 3. A large document, validated and summed as a stream.
string big = Path.Combine(Path.GetTempPath(), "schemahost-" + Guid.NewGuid().ToString("N") + ".xml");
const int Orders = 100_000;
try
{
    using (var w = new StreamWriter(big, false, new UTF8Encoding(false)))
    {
        w.Write("<orders>");
        for (int i = 0; i < Orders; i++) w.Write($"<order id=\"o{i}\" status=\"{(i % 2 == 0 ? "open" : "shipped")}\"><total>{i % 100}.25</total></order>");
        w.Write("</orders>");
    }
    var bigResult = Validate(big);
    decimal sum = 0;
    int count = 0;
    using (var stream = File.OpenRead(big))
    using (var cursor = StreamingCursor.Create(stream))
        foreach (var _ in cursor.Select("/orders/order/total"))   // the cursor sits on the selected element: its text is read through the cursor, not the node handle
        {
            sum += decimal.Parse(cursor.ConsumeStringValue(), CultureInfo.InvariantCulture);
            count++;
        }
    Console.WriteLine($"large document ({new FileInfo(big).Length / 1024} KB): {bigResult.Validity}, {count} totals, sum {sum.ToString(CultureInfo.InvariantCulture)}");
    if (bigResult.Validity != Validity.Valid || count != Orders || sum != 100_000 * 0.25m + 1000 * (99 * 100 / 2)) { Console.Error.WriteLine("FAIL: large document"); return 1; }
}
finally { File.Delete(big); }

// 4. Schema-aware XSLT with the same schema set.
var options = new XsltCompilerOptions { SchemaAware = true, SchemaSet = schemas };
var executable = new XsltCompiler(options).Compile(new Uri(Path.Combine(dataDir, "typed.xsl")));
var run = executable.CreateTransformation();
string inputFile = Path.Combine(dataDir, "orders.xml");
using (var input = File.OpenRead(inputFile))
    run.InitialContextItem = XdmTreeBuilder.Load(input, new Uri(inputFile).AbsoluteUri).Root;
string typed = run.Transform().Serialize();
Console.WriteLine(typed);

bool ok = good.Validity == Validity.Valid && good.IsValid
    && bad.Validity == Validity.Invalid && bad.Errors.Count >= 2
    && typed == "typed: true, sum: 114.5";
if (!ok)
{
    Console.Error.WriteLine("FAIL: unexpected result");
    return 1;
}
Console.WriteLine("SchemaHost OK");
return 0;
