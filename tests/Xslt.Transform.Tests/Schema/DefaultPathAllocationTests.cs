using System.Text;
using Xunit.Abstractions;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Tests.Schema;

/// <summary>
/// Cost principle: a stylesheet compiled without <see cref="XsltCompilerOptions.EnableSchemaAwareness"/> compiles and runs without any schema-validation overhead.
/// The budgets are the allocated bytes of one run measured without any schema support, so any new allocation on the
/// default path (a wrapper sink, a decorator instruction, a field) fails here. The stylesheet uses every instruction that has a schema-aware variant.
/// </summary>
public class DefaultPathAllocationTests(ITestOutputHelper output)
{
    private const string Sheet = """
        <xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
          <xsl:template match="/">
            <xsl:variable name="root" select="/"/>
            <out xsl:validation="strip">
              <xsl:for-each select="1 to 20">
                <xsl:element name="e" validation="strip"><xsl:attribute name="n" validation="strip" select="."/><xsl:copy-of select="$root/doc/item[1]" validation="strip"/></xsl:element>
              </xsl:for-each>
              <xsl:variable name="v"><a><b/></a></xsl:variable>
              <xsl:variable name="d" as="document-node()"><xsl:document validation="strip"><d><xsl:sequence select="$v/a"/></d></xsl:document></xsl:variable>
              <xsl:sequence select="$d"/>
              <xsl:for-each select="/doc/item"><xsl:copy><xsl:copy-of select="@*"/></xsl:copy></xsl:for-each>
              <lit a="1" b="{count(/doc/item)}"><xsl:copy-of select="/doc"/></lit>
            </out>
          </xsl:template>
        </xsl:stylesheet>
        """;

    private const string Xml = "<doc><item id='1'>a</item><item id='2'>b</item></doc>";

    private static long Bytes(Action action)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [Fact]
    public void The_default_path_allocates_nothing_for_schema_awareness()
    {
        var options = new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30 };
        var source = XdmTreeBuilder.Parse(Xml).Root;
        XsltExecutable exe = T.Compile(Sheet, options);
        string Run()
        {
            var t = exe.CreateTransformation();
            t.InitialContextItem = source;
            return t.Transform().Serialize();
        }
        for (int i = 0; i < 5; i++) { Run(); T.Compile(Sheet, options); }   // warm up: JIT, caches
        long run = long.MaxValue, compile = long.MaxValue;
        for (int i = 0; i < 7; i++)
        {
            run = Math.Min(run, Bytes(() => Run()));
            compile = Math.Min(compile, Bytes(() => T.Compile(Sheet, options)));
        }
        output.WriteLine($"run={run} compile={compile}");
        Assert.True(run <= RunBudget, $"run allocated {run} bytes, budget {RunBudget}");
        Assert.True(compile <= CompileBudget, $"compile allocated {compile} bytes, budget {CompileBudget}");
    }

    private const long RunBudget = 24416;
    private const long CompileBudget = 186568;
}
