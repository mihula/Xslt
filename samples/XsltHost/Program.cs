// Sample (a): an XSLT transformation of a file from a host, using only the packages.
//
// The processor's default security policy is Restricted: files are readable only below the directory of the stylesheet and of the initial document, there is no
// network, no xsl:evaluate and no fn:transform. The stylesheet reads a price list from a sibling directory, so the first run is refused (XSEC0001) and the second
// run, where the host names that one directory, works. The program exits with a non-zero code when either run does something else.
using Xslt.Transform;
using Xslt.XPath;
using Xslt.XPath.Xdm.Nodes;

string baseDir = AppContext.BaseDirectory;
string stylesheet = Path.Combine(baseDir, "data", "report.xsl");
string input = Path.Combine(baseDir, "data", "orders.xml");
string lookupDir = Path.Combine(baseDir, "lookup");

static string Run(XsltCompilerOptions options, string stylesheet, string input)
{
    var executable = new XsltCompiler(options).Compile(new Uri(stylesheet));
    var run = executable.CreateTransformation();   // per-run state; the executable is immutable and may be shared between threads
    using var stream = File.OpenRead(input);
    run.InitialContextItem = XdmTreeBuilder.Load(stream, new Uri(input).AbsoluteUri).Root;
    return run.Transform().Serialize();
}

// 1. The defaults: the price list is outside the allowed directories.
try
{
    Run(new XsltCompilerOptions(), stylesheet, input);
    Console.Error.WriteLine("FAIL: the default policy read a file outside the stylesheet directory");
    return 1;
}
catch (XPathErrorException e) when (e.ErrorCode == "XSEC0001")
{
    Console.WriteLine($"default policy: refused as expected ({e.ErrorCode})");
}

// 2. The host allows exactly that directory and nothing else; every other rule of the Restricted preset stays.
var options = new XsltCompilerOptions();
options.Security.AllowedDirectories.Add(lookupDir);
string report = Run(options, stylesheet, input).ReplaceLineEndings("\n");
Console.WriteLine(report);

const string expected = "A1: 2 x 2.50 = 5.00\nB2: 3 x 4.00 = 12.00\ntotal: 17.00";
if (report != expected)
{
    Console.Error.WriteLine("FAIL: unexpected report");
    return 1;
}
Console.WriteLine("XsltHost OK");
return 0;
