using System.Text;
using System.Xml;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests;

/// <summary>
/// RT-05: the XML parse polls the budget or token of the evaluation. The tests cancel from inside the work (an endless stream, a counting loop), so they do not depend on timing:
/// without the poll the endless parse never returns.
/// </summary>
public sealed class ParsePollingTests
{
    /// <summary>An endless well-formed document <c>&lt;r&gt;&lt;a/&gt;&lt;a/&gt;...</c> that cancels <paramref name="cts"/> once <paramref name="cancelAfter"/> bytes were read.</summary>
    private sealed class EndlessDocument(CancellationTokenSource cts, long cancelAfter) : Stream
    {
        private static readonly byte[] Head = Encoding.UTF8.GetBytes("<r>"), Unit = Encoding.UTF8.GetBytes("<a/>");
        private long _pos;
        public long Produced => _pos;

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_pos >= cancelAfter && !cts.IsCancellationRequested) cts.Cancel();
            for (int i = 0; i < count; i++, _pos++)
                buffer[offset + i] = _pos < Head.Length ? Head[_pos] : Unit[(_pos - Head.Length) % Unit.Length];
            return count;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _pos; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) { }
        public override void Write(byte[] buffer, int offset, int count) { }
    }

    [Fact]
    public void TreeBuilder_WithABudgetThatIsCancelled_StopsAnEndlessParse()
    {
        using var cts = new CancellationTokenSource();
        var stream = new EndlessDocument(cts, cancelAfter: 1 << 20);
        var budget = ExecutionBudget.Create(null, null, cts.Token)!;
        var e = Assert.Throws<SecurityPolicyException>(() => XdmTreeBuilder.Load(stream, "file:///t/e.xml", new XdmTreeBuilderOptions { Budget = budget }));
        Assert.Equal("XSEC0004", e.ErrorCode);
        Assert.True(stream.Produced < (1 << 20) + (64 << 20), $"{stream.Produced} bytes were read");
    }

    [Fact]
    public void TreeBuilder_WithAnExpiredDeadline_StopsTheParseWithXSEC0003()
    {
        using var never = new CancellationTokenSource();
        var budget = ExecutionBudget.Create(null, TimeSpan.FromMilliseconds(1), never.Token)!;
        Thread.Sleep(20);
        var doc = "<r>" + string.Concat(Enumerable.Repeat("<a/>", 10_000)) + "</r>";
        var e = Assert.Throws<SecurityPolicyException>(() => XdmTreeBuilder.Parse(doc, new XdmTreeBuilderOptions { Budget = budget }));
        Assert.Equal("XSEC0003", e.ErrorCode);
    }

    [Fact]
    public void TreeBuilder_WithoutABudget_ParsesAsBefore()
    {
        var doc = "<r>" + string.Concat(Enumerable.Repeat("<a/>", 10_000)) + "</r>";
        Assert.Equal(10_000, XdmTreeBuilder.Parse(doc).Root.Children.First().Children.Count());
        using var never = new CancellationTokenSource();
        var budget = ExecutionBudget.Create(null, null, never.Token)!;
        Assert.Equal(10_000, XdmTreeBuilder.Parse(doc, new XdmTreeBuilderOptions { Budget = budget }).Root.Children.First().Children.Count());
    }

    [Fact]
    public void PollingReader_StopsWithinTheIntervalOfTheCancel()
    {
        using var cts = new CancellationTokenSource();
        var doc = "<r>" + string.Concat(Enumerable.Repeat("<a/>", 10_000)) + "</r>";
        using var reader = PollingXmlReader.Wrap(XmlReader.Create(new StringReader(doc)), cts.Token);
        int reads = 0;
        var e = Assert.Throws<SecurityPolicyException>(() => { while (reader.Read()) if (++reads == 1000) cts.Cancel(); });
        Assert.Equal("XSEC0004", e.ErrorCode);
        Assert.InRange(reads, 1000, 1000 + PollingXmlReader.Interval);
    }

    [Fact]
    public void Wrap_ReturnsTheReaderItself_WhenThereIsNothingToPoll()
    {
        using var inner = XmlReader.Create(new StringReader("<r/>"));
        Assert.Same(inner, PollingXmlReader.Wrap(inner, CancellationToken.None));
        Assert.Same(inner, PollingXmlReader.Wrap(inner, (ExecutionBudget?)null));
    }

    [Fact]
    public void PollingReader_KeepsTheSettingsOfTheReader()
    {
        using var cts = new CancellationTokenSource();
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, MaxCharactersFromEntities = 1234 };
        using var inner = XmlReader.Create(new StringReader("<r/>"), settings);
        using var wrapped = PollingXmlReader.Wrap(inner, cts.Token);
        Assert.Equal(1234, wrapped.Settings!.MaxCharactersFromEntities);   // XdmTreeBuilder reads the entity cap from it (RT-06)
    }

    [Fact]
    public void LimitChecks_CopyAndReadToEnd_PollTheToken()
    {
        using var cts = new CancellationTokenSource();
        var endless = new EndlessDocument(cts, cancelAfter: 1 << 20);
        Assert.Equal("XSEC0004", Assert.Throws<SecurityPolicyException>(() => LimitChecks.CopyToPolling(endless, new MemoryStream(), cts.Token)).ErrorCode);

        using var cts2 = new CancellationTokenSource();
        using var text = new StreamReader(new EndlessDocument(cts2, cancelAfter: 1 << 20));
        Assert.Equal("XSEC0004", Assert.Throws<SecurityPolicyException>(() => LimitChecks.ReadToEnd(text, cts2.Token)).ErrorCode);

        Assert.Equal("abc", LimitChecks.ReadToEnd(new StringReader("abc"), CancellationToken.None));
        using var live = new CancellationTokenSource();
        Assert.Equal("abc", LimitChecks.ReadToEnd(new StringReader("abc"), live.Token));
    }
}

/// <summary>RT-05 review: the polling wrapper must be transparent for everything the tree builder reads (DTD defaults, ID attributes, entities, CDATA, xml:space, line info), and a budget that cannot stop anything is no wrapper at all.</summary>
public sealed class PollingReaderTransparencyTests
{
    private const string Dtd =
        "<?xml version=\"1.0\"?>\n<!DOCTYPE doc [\n<!ENTITY e \"entity &amp; text\">\n<!ATTLIST item id ID #IMPLIED kind CDATA \"dflt\">\n<!ATTLIST ref to IDREF #IMPLIED>\n]>\n"
        + "<doc xml:space=\"preserve\" xml:lang=\"cs\"><?pi data?><!--c--><item id=\"i1\"> &e; </item><item id=\"i2\" kind=\"x\"><![CDATA[<raw & text>]]></item><ref to=\"i1\"/><ns:a xmlns:ns=\"urn:n\" ns:b=\"1\">é😀</ns:a></doc>";

    private static string Dump(INode n, int depth = 0)
    {
        var sb = new StringBuilder();
        sb.Append(new string(' ', depth)).Append(n.Kind).Append(' ').Append(n.HasName ? n.Name.ToString() : "").Append(" [").Append(n.StringValue).Append("]\n");
        foreach (var a in n.Attributes) sb.Append(new string(' ', depth + 1)).Append("@").Append(a.Name).Append('=').Append(a.StringValue).Append('\n');
        foreach (var c in n.Children) sb.Append(Dump(c, depth + 1));
        return sb.ToString();
    }

    [Fact]
    public void DtdDocument_SameTreeAndSameIdFunction_WithAndWithoutAPollingBudget()
    {
        var plain = XdmTreeBuilder.Parse(Dtd, new XdmTreeBuilderOptions { AllowDtd = true });
        using var never = new CancellationTokenSource();
        var budget = ExecutionBudget.Create(null, null, never.Token)!;
        var polled = XdmTreeBuilder.Parse(Dtd, new XdmTreeBuilderOptions { AllowDtd = true, Budget = budget });
        Assert.Equal(Dump(plain.Root), Dump(polled.Root));
        string q = "string-join((string(id('i1')/@kind), string(id('i2')/@kind), name(id('i1')/../ref/id(@to)[1]), string(count(//@*))), ',')";
        string a = XPathExpression.Compile(q).Evaluate(new DynamicContext { ContextItem = plain.Root })[0].StringValue;
        string b = XPathExpression.Compile(q).Evaluate(new DynamicContext { ContextItem = polled.Root })[0].StringValue;
        Assert.Equal(a, b);
    }

    [Fact]
    public void ErrorsAndLineInfo_AreTheSame_WithTheWrapper()
    {
        string bad = "<doc>\n  <a>\n</doc>";
        var e1 = Assert.Throws<XmlException>(() => XdmTreeBuilder.Parse(bad));
        using var never = new CancellationTokenSource();
        var e2 = Assert.Throws<XmlException>(() => XdmTreeBuilder.Parse(bad, new XdmTreeBuilderOptions { Budget = ExecutionBudget.Create(null, null, never.Token)! }));
        Assert.Equal(e1.Message, e2.Message);
        Assert.Equal((e1.LineNumber, e1.LinePosition), (e2.LineNumber, e2.LinePosition));
    }

    [Fact]
    public void ABudgetThatCannotStopAnything_IsNoWrapper()
    {
        // a policy with MaxNodes (the Restricted preset has one) has a budget without token and deadline: there is nothing to poll, so no wrapper and no delegate per load
        var budget = ExecutionBudget.Create(new SecurityLimits { MaxNodes = 1000 })!;
        Assert.False(budget.Interruptible);
        using var inner = XmlReader.Create(new StringReader("<r/>"));
        Assert.Same(inner, PollingXmlReader.Wrap(inner, budget));
        using var s = new MemoryStream();
        Assert.Same(s, PollingStream.Wrap(s, budget));
        Assert.Same(s, PollingStream.Wrap(s, CancellationToken.None));
    }

    [Fact]
    public void PollingStream_StopsTheReadWithTheToken_AndForwardsEverythingElse()
    {
        using var cts = new CancellationTokenSource();
        using var inner = new MemoryStream([1, 2, 3, 4, 5]);
        using var polled = PollingStream.Wrap(inner, cts.Token);
        Assert.NotSame(inner, polled);
        var buf = new byte[3];
        Assert.Equal(3, polled.Read(buf, 0, 3));
        Assert.Equal(new byte[] { 1, 2, 3 }, buf);
        Assert.Equal(3, polled.Position);
        cts.Cancel();
        Assert.Equal("XSEC0004", Assert.Throws<SecurityPolicyException>(() => polled.Read(buf, 0, 3)).ErrorCode);
        Assert.Equal("XSEC0004", Assert.Throws<SecurityPolicyException>(() => polled.ReadByte()).ErrorCode);
    }
}
