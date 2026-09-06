using System.Text;
using Xslt.Transform;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath.Xdm.Streaming;

namespace Xslt.Consumer.Tests;

/// <summary>
/// The C# samples of README.md, the nuget READMEs, docs/features.md, docs/streaming.md and docs/xdm.md, compiled against the public surface only
/// (this assembly has no InternalsVisibleTo grant) and run. Each test says which block of which document it mirrors; <see cref="DocSamplesCoverageTests"/>
/// fails when a document changes or a block has no test. A sample that cannot compile for a consumer is kept as a comment in a Skip'd test whose reason names the finding.
/// Console output of the samples is captured and compared with what the document shows.
/// </summary>
public class GuideSamplesTests
{
    private static readonly object ConsoleLock = new();

    private static string Capture(Action sample)
    {
        lock (ConsoleLock)
        {
            var original = Console.Out;
            var sw = new StringWriter { NewLine = "\n" };
            Console.SetOut(sw);
            try { sample(); }
            finally { Console.SetOut(original); }
            return sw.ToString();
        }
    }

    private const string LibraryXml = """
        <library>
          <book id="b1" year="1999"><title>Sequences</title><price>12.50</price></book>
          <book id="b2" year="2008"><title>Streams</title><price>30</price></book>
          <book id="b3" year="2015"><title>Trees</title><price>7.25</price></book>
        </library>
        """;

    private const string OrdersXml = """
        <orders>
          <order id="o1" status="open"><total>10.50</total><note>first</note></order>
          <order id="o2" status="shipped"><total>99</total></order>
          <order id="o3" status="open"><total>5</total></order>
        </orders>
        """;

    // ------------------------------------------------------------------------------------------------ README.md

    [Fact, DocSample("README.md", 1)]
    public void Readme_XPathQuickStart()
    {
        var output = Capture(() =>
        {
            // --- README.md block 1
            const string xml = """
                <library>
                  <book id="b1" year="1999"><title>Sequences</title><price>12.50</price></book>
                  <book id="b2" year="2008"><title>Streams</title><price>30</price></book>
                  <book id="b3" year="2015"><title>Trees</title><price>7.25</price></book>
                </library>
                """;

            XdmDocument doc = XdmTreeBuilder.Parse(xml);

            // Compile and evaluate with the document node as context item.
            XdmSequence titles = XPathExpression.Compile("/library/book/title/string()").Evaluate(doc.Root);
            foreach (IItem item in titles)
                Console.WriteLine(item.StringValue);
            // --- end
        });
        Assert.Equal("Sequences\nStreams\nTrees\n", output);
    }

    [Fact, DocSample("README.md", 2)]
    public void Readme_RunAStylesheet()
    {
        XdmDocument doc = XdmTreeBuilder.Parse(LibraryXml);   // "doc: the document from the XPath example above"
        var output = Capture(() =>
        {
            // --- README.md block 2
            const string xsl = """
                <xsl:stylesheet version="2.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
                  <xsl:output method="text"/>
                  <xsl:template match="/">
                    <xsl:for-each select="library/book">
                      <xsl:sort select="price" data-type="number"/>
                      <xsl:value-of select="concat(title, ': ', format-number(price, '0.00'), '&#10;')"/>
                    </xsl:for-each>
                  </xsl:template>
                </xsl:stylesheet>
                """;

            var executable = new XsltCompiler().Compile(
                new Uri("file:///stylesheet.xsl"), new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xsl)));
            var run = executable.CreateTransformation();   // per-run state; the executable is shared and thread-safe
            run.InitialContextItem = doc.Root;             // doc: the document from the XPath example above
            Console.Write(run.Transform().Serialize());
            // --- end
        });
        Assert.Equal("Trees: 7.25\nSequences: 12.50\nStreams: 30.00\n", output);
    }

    [Fact, DocSample("README.md", 3)]
    public void Readme_CompileOnceEvaluateMany()
    {
        XdmDocument doc = XdmTreeBuilder.Parse(LibraryXml);
        var output = Capture(() =>
        {
            // --- README.md block 3
            var total = XPathExpression.Compile("sum(/library/book/price)");
            Console.WriteLine(total.Evaluate(doc.Root).First.StringValue);   // 49.75
            // --- end
        });
        Assert.Equal("49.75\n", output);
    }

    [Fact, DocSample("README.md", 4)]
    public void Readme_Variables()
    {
        XdmDocument doc = XdmTreeBuilder.Parse(LibraryXml);
        var output = Capture(() =>
        {
            // --- README.md block 4
            var sc = StaticContext.Default.WithVariableNames("minYear");
            var recent = XPathExpression.Compile("/library/book[@year >= $minYear]/@id", sc);

            var ctx = new DynamicContext(doc.Root).SetVariable(new QName("", "minYear"), XsInteger.Of(2000));
            XdmSequence ids = recent.Evaluate(ctx);
            Console.WriteLine($"{ids.Count} ids: " + string.Join(", ", ids.Select(i => i.StringValue)));
            // 2 ids: b2, b3
            // --- end
        });
        Assert.Equal("2 ids: b2, b3\n", output);
    }

    [Fact, DocSample("README.md", 5)]
    public void Readme_ReadingResults()
    {
        XdmDocument doc = XdmTreeBuilder.Parse(LibraryXml);
        var output = Capture(() =>
        {
            // --- README.md block 5
            XdmSequence r = XPathExpression.Compile("(1, 2.5, 'x', //book[1])").Evaluate(doc.Root);
            foreach (IItem i in r)
                Console.WriteLine(i switch
                {
                    IAtomicValue a => $"atomic {a.Type}: {a.StringValue}",
                    INode n => $"node {n.Kind}: {n.Name}",
                    _ => "?"
                });
            if (r[0] is XsInteger xi) Console.WriteLine(xi.Value + 1);
            // --- end
        });
        Assert.Equal("atomic Integer: 1\natomic Decimal: 2.5\natomic String: x\nnode Element: book\n2\n", output);
    }

    // ------------------------------------------------------------------------------------------------ package READMEs

    [Fact, DocSample("src/Xslt.Transform/README.nuget.md", 1)]
    public void TransformNuGetReadme_QuickExample()
    {
        var output = Capture(() =>
        {
            // --- src/Xslt.Transform/README.nuget.md block 1
            XdmDocument doc = XdmTreeBuilder.Parse("<library><book><title>Trees</title><price>7.25</price></book></library>");

            const string xsl = """
                <xsl:stylesheet version="2.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
                  <xsl:output method="text"/>
                  <xsl:template match="/">
                    <xsl:for-each select="library/book">
                      <xsl:sort select="price" data-type="number"/>
                      <xsl:value-of select="concat(title, ': ', format-number(price, '0.00'), '&#10;')"/>
                    </xsl:for-each>
                  </xsl:template>
                </xsl:stylesheet>
                """;

            var executable = new XsltCompiler().Compile(
                new Uri("file:///stylesheet.xsl"), new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xsl)));
            var run = executable.CreateTransformation();   // per-run state; the executable is shared and thread-safe
            run.InitialContextItem = doc.Root;
            Console.Write(run.Transform().Serialize());
            // --- end
        });
        Assert.Equal("Trees: 7.25\n", output);
    }

    [Fact, DocSample("src/Xslt.XPath/README.nuget.md", 1)]
    public void XPathNuGetReadme_QuickExample()
    {
        var output = Capture(() =>
        {
            // --- src/Xslt.XPath/README.nuget.md block 1
            const string xml = """
                <library>
                  <book id="b1" year="1999"><title>Sequences</title><price>12.50</price></book>
                  <book id="b2" year="2008"><title>Streams</title><price>30</price></book>
                  <book id="b3" year="2015"><title>Trees</title><price>7.25</price></book>
                </library>
                """;

            XdmDocument doc = XdmTreeBuilder.Parse(xml);

            XdmSequence titles = XPathExpression.Compile("/library/book/title/string()").Evaluate(doc.Root);
            foreach (IItem item in titles)
                Console.WriteLine(item.StringValue);   // Sequences, Streams, Trees
            // --- end
        });
        Assert.Equal("Sequences\nStreams\nTrees\n", output);
    }

    // ------------------------------------------------------------------------------------------------ docs/features.md

    [Fact, DocSample("docs/features.md", 1)]
    public void Features_MapsAndArraysInXPath31()
    {
        // --- docs/features.md block 1
        var sc = StaticContext.Default.WithLanguageVersion(XPathLanguageVersion.XPath31);
        var expr = XPathExpression.Compile(
            "let $m := map{'a': 1, 'b': [2, 3]} return ($m?b?2, array:size($m?b))", sc);   // compile once
        XdmSequence r = expr.Evaluate(XdmTreeBuilder.Parse("<a/>").Root);                  // 3, 2
        // --- end
        Assert.Equal("3 2", string.Join(" ", r.Select(i => i.StringValue)));
    }

    [Fact, DocSample("docs/features.md", 2)]
    public void Features_DateFormattingExpressions()
    {
        var sc = StaticContext.Default.WithLanguageVersion(XPathLanguageVersion.XPath31);
        var context = XdmTreeBuilder.Parse("<a/>").Root;
        // --- docs/features.md block 2 (the block is two string literals; they are evaluated here)
        var e1 = "format-date(xs:date('2024-03-05'), '[D1] [MNn] [Y]')";   // 5 March 2024
        var e2 = "adjust-dateTime-to-timezone(xs:dateTime('2024-03-05T10:00:00Z'), xs:dayTimeDuration('PT2H'))";   // 2024-03-05T12:00:00+02:00
        // --- end
        Assert.Equal("5 March 2024", XPathExpression.Compile(e1, sc).Evaluate(context).First.StringValue);
        Assert.Equal("2024-03-05T12:00:00+02:00", XPathExpression.Compile(e2, sc).Evaluate(context).First.StringValue);
    }

    [Fact, DocSample("docs/features.md", 3)]
    public void Features_CompileOnceRunManyWithParameter()
    {
        const string xml = "<doc/>";
        var stylesheetStream = new MemoryStream(Encoding.UTF8.GetBytes(
            "<xsl:stylesheet version='2.0' xmlns:xsl='http://www.w3.org/1999/XSL/Transform'><xsl:param name='min'/><xsl:output method='text'/>" +
            "<xsl:template match='/'><xsl:value-of select='$min + 1'/></xsl:template></xsl:stylesheet>"));
        // --- docs/features.md block 3
        var executable = new XsltCompiler().Compile(new Uri("file:///s.xsl"), stylesheetStream);   // once
        var run = executable.CreateTransformation();                                               // per run
        run.InitialContextItem = XdmTreeBuilder.Parse(xml).Root;
        run.Parameters[new QName("", "min")] = XsInteger.Of(8);                                    // stylesheet parameter
        string text = run.Transform().Serialize();
        // --- end
        Assert.Equal("9", text);
    }

    [Fact, DocSample("docs/features.md", 4)]
    public void Features_SecurityOptions()
    {
        // --- docs/features.md block 4
        var options = new XsltCompilerOptions { AllowDynamicEvaluation = false };
        options.Security.FileAccess = FileAccessMode.Deny;
        options.Security.Dtd = DtdMode.Prohibit;
        // doc('x.xml') in a stylesheet compiled with these options fails with XSEC0001
        // --- end
        var xsl = "<xsl:stylesheet version='2.0' xmlns:xsl='http://www.w3.org/1999/XSL/Transform'><xsl:template match='/'><xsl:value-of select=\"doc('x.xml')\"/></xsl:template></xsl:stylesheet>";
        var t = new XsltCompiler(options).Compile(new Uri("file:///s.xsl"), new MemoryStream(Encoding.UTF8.GetBytes(xsl))).CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        var e = Assert.ThrowsAny<XPathErrorException>(() => t.Transform());
        Assert.Equal("XSEC0001", e.ErrorCode);
    }

    // ------------------------------------------------------------------------------------------------ docs/streaming.md

    [Fact, DocSample("docs/streaming.md", 1)]
    public void Streaming_CursorWalk()
    {
        var output = Capture(() =>
        {
            // --- docs/streaming.md block 1
            const string xml = """
                <orders>
                  <order id="o1" status="open"><total>10.50</total><note>first</note></order>
                  <order id="o2" status="shipped"><total>99</total></order>
                  <order id="o3" status="open"><total>5</total></order>
                </orders>
                """;

            using (var c = StreamingCursor.FromString(xml))
            {
                while (c.MoveNext())
                {
                    if (c.CurrentKind == NodeKind.Element && c.MatchesName("", "order"))
                        Console.WriteLine($"order {c.GetAttribute("id")} depth={c.Depth} pos={c.ElementPosition}");
                }
            }
            // --- end
        });
        Assert.Equal("order o1 depth=2 pos=1\norder o2 depth=2 pos=2\norder o3 depth=2 pos=3\n", output);
    }

    [Fact, DocSample("docs/streaming.md", 2)]
    public void Streaming_ConsumeStringValue()
    {
        string xml = OrdersXml;
        var output = Capture(() =>
        {
            // --- docs/streaming.md block 2
            using (var c = StreamingCursor.FromString(xml))
            {
                while (c.MoveNext())
                    if (c.CurrentKind == NodeKind.Element && c.MatchesName("", "total"))
                        Console.WriteLine(c.ConsumeStringValue());
            }
            // --- end
        });
        Assert.Equal("10.50\n99\n5\n", output);
    }

    [Fact, DocSample("docs/streaming.md", 5)]
    public void Streaming_HandleValidity()
    {
        string xml = OrdersXml;
        var output = Capture(() =>
        {
            // --- docs/streaming.md block 5
            using (var c = StreamingCursor.FromString(xml, new StreamingOptions { StripWhitespace = true }))
            {
                c.MoveNext(); c.MoveNext(); // document, orders
                c.MoveNext();               // order o1
                var order = c.Current;
                Console.WriteLine(order.IsAlive);   // True
                c.Skip();
                try { _ = order.Name; } catch (XPathException e) { Console.WriteLine(e.ErrorCode + " " + e.Message); }
            }
            // --- end
        });
        Assert.StartsWith("True\n", output);
        Assert.Contains("\n", output[5..]);   // the second line is the error code and message of the stale handle
    }

    [Fact, DocSample("docs/streaming.md", 6)]
    public void Streaming_SubtreeMaterialize()
    {
        string xml = OrdersXml;
        var output = Capture(() =>
        {
            // --- docs/streaming.md block 6
            using (var c = StreamingCursor.FromString(xml, new StreamingOptions { SubtreeBuffering = true }))
            {
                while (c.MoveNext())
                {
                    if (c.CurrentKind == NodeKind.Element && c.MatchesName("", "order") && c.GetAttribute("id") == "o1")
                    {
                        XdmDocument frag = c.Current.Materialize();
                        var r = Xslt.XPath.Evaluation.XPathExpression
                            .Compile("order/total * 2, order/note/preceding-sibling::total/string()").Evaluate(frag.Root);
                        Console.WriteLine(string.Join(", ", r.Select(i => i.StringValue)));
                        break;
                    }
                }
            }
            // --- end
        });
        Assert.Equal("21, 10.50\n", output);
    }

    // docs/streaming.md blocks 3 and 4 use Xslt.XPath.Ast, XPathParser.Parse, StreamStep, NodeTest, AttributeFilter, which are internal: see the skipped tests.

    // --- docs/streaming.md block 3 (FINDING API1-F2; comment because it cannot compile for a consumer)
    //   using Xslt.XPath.Ast; using Xslt.XPath.Parsing; using Path = Xslt.XPath.Ast.Path;
    //   var sel = StreamSelect.FromPath(c, (Path)XPathParser.Parse("//order[@status='open']/@id"));
    // --- end
    [Fact(Skip = "FINDING API1-F2: docs/streaming.md block 3 (line ~77) uses Xslt.XPath.Ast.Path and XPathParser.Parse, internal since R2d; StreamSelect.FromPath and its constructor are internal too, so the public class StreamSelect (Current, MoveNext, AsEnumerable) cannot be created by a consumer at all; XPathParser is a public static class without public members.")]
    [DocSample("docs/streaming.md", 3)]
    public void Streaming_StreamSelectFromPath_DoesNotCompileForConsumers() { }

    // --- docs/streaming.md block 4 (FINDING API1-F3; comment because it cannot compile for a consumer)
    //   var sel = new StreamSelect(c, [ new StreamStep(Axis.Child, new NodeTest(NodeTestKind.Name, new QName("", "orders"))), ... [new AttributeFilter("", "status", "shipped")] ]);
    // --- end
    [Fact(Skip = "FINDING API1-F3: docs/streaming.md block 4 (line ~97) builds a StreamSelect from StreamStep, Axis, NodeTest, NodeTestKind and AttributeFilter, internal since R2d.")]
    [DocSample("docs/streaming.md", 4)]
    public void Streaming_StreamSelectFromSteps_DoesNotCompileForConsumers() { }

    // ------------------------------------------------------------------------------------------------ docs/xdm.md

    [Fact, DocSample("docs/xdm.md", 1)]
    public void Xdm_SequenceBasics()
    {
        var output = Capture(() =>
        {
            // --- docs/xdm.md block 1
            XdmSequence empty = [];
            XdmSequence one = XsInteger.Of(7);                       // implicit from ItemBase
            XdmSequence three = [XsInteger.Of(1), XsInteger.Of(2), XsInteger.Of(3)];
            XdmSequence flat = [XsString.Of("a"), ..three, XsBoolean.True];   // spread flattens
            Console.WriteLine($"{empty.Count} {one.Count} {three.Count} {flat.Count}");
            Console.WriteLine(string.Join(",", flat.Select(i => i.StringValue)));
            XdmSequence tail = flat.Subsequence(2);                  // O(1), shares the backing array
            Console.WriteLine(tail.Count + " " + tail[0].StringValue);
            Console.WriteLine(flat.Concat(tail).Count);
            Console.WriteLine(one.TryGetSingle(out var single) ? single.StringValue : "none");
            foreach (IItem it in three) Console.Write(it.StringValue + ";");   // struct enumerator, no boxing
            // --- end
        });
        Assert.Equal("0 1 3 5\na,1,2,3,true\n3 2\n8\n7\n1;2;3;", output);
    }

    [Fact, DocSample("docs/xdm.md", 2)]
    public void Xdm_SequenceBuilder()
    {
        XdmSequence three = [XsInteger.Of(1), XsInteger.Of(2), XsInteger.Of(3)];
        XdmSequence flat = [XsString.Of("a"), ..three, XsBoolean.True];
        var output = Capture(() =>
        {
            // --- docs/xdm.md block 2
            var b = new XdmSequence.Builder();
            b.Add(XsString.Of("x"));
            b.Add(three);              // ISequence overload (boxes the struct); flattens
            b.AddRange(flat);          // XdmSequence overload, no boxing
            Console.WriteLine(b.Count);        // 9
            XdmSequence built = b.ToSequence();
            Console.WriteLine(built.Count);    // 9
            // --- end
        });
        Assert.Equal("9\n9\n", output);
    }

    [Fact, DocSample("docs/xdm.md", 3)]
    public void Xdm_LegacyISequence()
    {
        XdmSequence three = [XsInteger.Of(1), XsInteger.Of(2), XsInteger.Of(3)];
        var output = Capture(() =>
        {
            // --- docs/xdm.md block 3
            ISequence legacy = three.ToSequence();
            Console.WriteLine(legacy.GetType().Name + " " + legacy.ToXdm().Count);   // ArraySequence 3
            Console.WriteLine(Seq.Of(XsInteger.Of(1)).GetType().Name);               // XsInteger
            IItem item1 = XsInteger.Of(5);
            ISequence asSeq = item1;
            Console.WriteLine($"{asSeq.Count} {ReferenceEquals(asSeq[0], item1)}");  // 1 True
            // --- end
        });
        Assert.Equal("ArraySequence 3\nXsInteger\n1 True\n", output);
    }

    [Fact, DocSample("docs/xdm.md", 4)]
    public void Xdm_AtomicValues()
    {
        var output = Capture(() =>
        {
            // --- docs/xdm.md block 4
            Console.WriteLine(ReferenceEquals(XsInteger.Of(5), XsInteger.Of(5)) + " " + ReferenceEquals(XsInteger.Of(5000), XsInteger.Of(5000)));
            Console.WriteLine(new XsDecimal(2.50m).StringValue + " " + new XsDouble(1e21).StringValue + " " + new XsDouble(0.1).StringValue + " " + new XsDouble(double.PositiveInfinity).StringValue + " " + new XsFloat(1.5f).StringValue);
            // --- end
        });
        Assert.StartsWith("True False\n2.5 ", output);
    }

    [Fact, DocSample("docs/xdm.md", 5)]
    public void Xdm_Casting()
    {
        var output = Capture(() =>
        {
            // --- docs/xdm.md block 5
            Console.WriteLine(Atomics.Cast(XsString.Of(" 42 "), XsType.Integer).StringValue);   // 42 (whitespace trimmed)
            Console.WriteLine(Atomics.Cast(new XsDouble(3.9), XsType.Integer).StringValue);     // 3 (truncates)
            Console.WriteLine(Atomics.Cast(XsString.Of("true"), XsType.Boolean).StringValue);   // true
            Console.WriteLine(Atomics.IsCastable(XsString.Of("abc"), XsType.Integer));          // False
            try { Atomics.Cast(XsString.Of("abc"), XsType.Integer); } catch (XPathException e) { Console.WriteLine(e.ErrorCode + " | " + e.Message); }
            try { Atomics.Cast(XsBoolean.True, XsType.AnyUri); } catch (XPathException e) { Console.WriteLine(e.ErrorCode + " | " + e.Message); }
            // --- end
        });
        Assert.StartsWith("42\n3\ntrue\nFalse\nFORG0001 | ", output);
    }

    // --- docs/xdm.md block 6 (FINDING API1-F4; comment because it cannot compile for a consumer)
    //   Atomics.Arithmetic(BinaryOp.Div, ...), Atomics.ValueCompare(BinaryOp.ValEq, ...), Atomics.GeneralCompare(BinaryOp.GenEq, ...)
    // --- end
    [Fact(Skip = "FINDING API1-F4: docs/xdm.md block 6 (line ~159) calls Atomics.Arithmetic, Atomics.ValueCompare and Atomics.GeneralCompare with Xslt.XPath.Ast.BinaryOp; the methods and the enum are internal since R2d. The section documents operators that a consumer can no longer reach.")]
    [DocSample("docs/xdm.md", 6)]
    public void Xdm_AtomicOperators_DoNotCompileForConsumers() { }

    // --- docs/xdm.md block 9 (FINDING API1-F5): the sample also calls NodeAxes.Select(node, Axis.Following) and NodeAxes.IsReverse(Axis.Preceding);
    // NodeAxes.Select/IsReverse and the Axis enum are internal since R2d. The part that compiles is run below.
    [Fact(Skip = "FINDING API1-F5: docs/xdm.md block 9 (line ~230) uses NodeAxes.Select/NodeAxes.IsReverse with Xslt.XPath.Ast.Axis, internal since R2d. The rest of the block is run by Xdm_NodeNavigation_PublicPartOfTheSample.")]
    [DocSample("docs/xdm.md", 9)]
    public void Xdm_NodeAxes_DoNotCompileForConsumers() { }

    [Fact]
    public void Xdm_NodeNavigation_PublicPartOfTheSample()
    {
        var output = Capture(() =>
        {
            // --- docs/xdm.md block 9, without the NodeAxes/Axis lines
            XdmDocument doc = XdmTreeBuilder.Parse("<r xmlns:p='urn:p'><a id='1'>x</a><a id='2'>y<!--c--></a><p:b/></r>");
            XdmNode root = doc.Root;
            Console.WriteLine($"{root.Kind} nodes={doc.NodeCount}");
            XdmNode r = (XdmNode)root.Children.First();
            Console.WriteLine($"{r.Name} ns-decls={string.Join(",", r.InScopeNamespaces().Select(p => p.prefix))}");
            foreach (INode a in r.Children) Console.WriteLine($"{a.Kind} {a.Name} '{a.StringValue}' attrs={a.Attributes.Count()}");
            var second = (XdmNode)r.Children.ElementAt(1);
            Console.WriteLine(string.Join(",", second.PrecedingSiblings().Select(n => n.Name.Local)));
            Console.WriteLine(second.TypedValue.Type + " " + second.TypedValue.StringValue);
            Console.WriteLine(second.Equals(doc.GetNode(second.Index)) + " " + second.CompareDocumentOrder(r));
            // --- end
        });
        Assert.StartsWith("Document nodes=", output);
        Assert.Contains("\na\n", output);
    }

    [Fact, DocSample("docs/xdm.md", 7)]
    public void Xdm_DateValues()
    {
        var output = Capture(() =>
        {
            // --- docs/xdm.md block 7
            var d = XsDate.Parse("2024-02-29+01:00");
            Console.WriteLine($"{d.Year}-{d.Month}-{d.Day} tz={d.TimezoneMinutes} {d.StringValue}");
            // --- end
        });
        Assert.Equal("2024-2-29 tz=60 2024-02-29+01:00\n", output);
    }

    [Fact, DocSample("docs/xdm.md", 8)]
    public void Xdm_TreeBuilder()
    {
        var output = Capture(() =>
        {
            // --- docs/xdm.md block 8
            var b = new XdmTreeBuilder("urn:base");
            b.StartElement(new QName("", "list"));
            b.Attribute(new QName("", "n"), "2");
            b.StartElement(new QName("", "i")); b.Text("one"); b.EndElement();
            b.StartElement(new QName("", "i")); b.Text("two"); b.EndElement();
            b.EndElement();
            XdmDocument built = b.Complete();
            Console.WriteLine(XPathExpression.Compile("string-join(/list/i, '+')").Evaluate(built.Root).First.StringValue + " " + built.BaseUri);
            // one+two urn:base

            var ws = "<a> <b/> </a>";
            Console.WriteLine(XdmTreeBuilder.Parse(ws).NodeCount + " " + XdmTreeBuilder.Parse(ws, new XdmTreeBuilderOptions { StripWhitespace = true }).NodeCount);
            // 5 3
            // --- end
        });
        Assert.Equal("one+two urn:base\n5 3\n", output);
    }
}
