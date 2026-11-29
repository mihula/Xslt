using System.Xml;

namespace Xslt.XPath.Security;

/// <summary>
/// RT-05: forwards to an inner reader and, every <see cref="Interval"/> reads, polls an execution budget or a cancellation token, so that parsing a huge or hostile document
/// ends with <c>XSEC0004</c> (cancelled) or <c>XSEC0003</c> (deadline) instead of running to the end. A parse has no tick of its own: the reader is the one place every XML
/// consumer (document loader, <c>fn:parse-xml</c>, the stylesheet and schema loaders) passes through. <see cref="Wrap(XmlReader, ExecutionBudget?)"/> returns the reader itself
/// when there is nothing to poll, so a default-path load neither allocates nor reads one more flag.
/// </summary>
internal sealed class PollingXmlReader : XmlReader, IXmlLineInfo
{
    /// <summary>Reads between two polls (a power of two): a poll is one flag read, and a read of a node is far more expensive.</summary>
    internal const int Interval = 256;

    private readonly XmlReader _inner;
    private readonly Action _poll;
    private int _reads;

    private PollingXmlReader(XmlReader inner, Action poll) { _inner = inner; _poll = poll; }

    /// <summary><paramref name="inner"/> polled through <paramref name="budget"/> (clock and token); <paramref name="inner"/> itself when the budget is null or cannot be stopped (no token, no deadline).</summary>
    public static XmlReader Wrap(XmlReader inner, ExecutionBudget? budget) => budget is { Interruptible: true } ? new PollingXmlReader(inner, budget.Poll) : inner;   // a budget with neither token nor deadline (a policy with MaxNodes only) has nothing to poll: no wrapper, no delegate

    /// <summary><paramref name="inner"/> polled for <paramref name="token"/>; <paramref name="inner"/> itself when the token cannot be cancelled.</summary>
    public static XmlReader Wrap(XmlReader inner, CancellationToken token) =>
        token.CanBeCanceled ? new PollingXmlReader(inner, () => LimitChecks.ThrowIfCancelled(token)) : inner;

    public override bool Read()
    {
        if ((++_reads & (Interval - 1)) == 0) _poll();
        return _inner.Read();
    }

    public override XmlNodeType NodeType => _inner.NodeType;
    public override string Name => _inner.Name;
    public override string LocalName => _inner.LocalName;
    public override string NamespaceURI => _inner.NamespaceURI;
    public override string Prefix => _inner.Prefix;
    public override bool HasValue => _inner.HasValue;
    public override string Value => _inner.Value;
    public override int Depth => _inner.Depth;
    public override string BaseURI => _inner.BaseURI;
    public override bool IsEmptyElement => _inner.IsEmptyElement;
    public override bool IsDefault => _inner.IsDefault;
    public override char QuoteChar => _inner.QuoteChar;
    public override XmlSpace XmlSpace => _inner.XmlSpace;
    public override string XmlLang => _inner.XmlLang;
    public override int AttributeCount => _inner.AttributeCount;
    public override bool EOF => _inner.EOF;
    public override ReadState ReadState => _inner.ReadState;
    public override XmlNameTable NameTable => _inner.NameTable;
    public override XmlReaderSettings? Settings => _inner.Settings;
    public override string? GetAttribute(string name) => _inner.GetAttribute(name);
    public override string? GetAttribute(string name, string? namespaceURI) => _inner.GetAttribute(name, namespaceURI);
    public override string GetAttribute(int i) => _inner.GetAttribute(i);
    public override bool MoveToAttribute(string name) => _inner.MoveToAttribute(name);
    public override bool MoveToAttribute(string name, string? ns) => _inner.MoveToAttribute(name, ns);
    public override void MoveToAttribute(int i) => _inner.MoveToAttribute(i);
    public override bool MoveToFirstAttribute() => _inner.MoveToFirstAttribute();
    public override bool MoveToNextAttribute() => _inner.MoveToNextAttribute();
    public override bool MoveToElement() => _inner.MoveToElement();
    public override bool ReadAttributeValue() => _inner.ReadAttributeValue();
    public override string? LookupNamespace(string prefix) => _inner.LookupNamespace(prefix);
    public override void ResolveEntity() => _inner.ResolveEntity();
    public override void Close() => _inner.Close();

    bool IXmlLineInfo.HasLineInfo() => _inner is IXmlLineInfo li && li.HasLineInfo();
    int IXmlLineInfo.LineNumber => _inner is IXmlLineInfo li ? li.LineNumber : 0;
    int IXmlLineInfo.LinePosition => _inner is IXmlLineInfo li ? li.LinePosition : 0;

    protected override void Dispose(bool disposing)
    {
        if (disposing) _inner.Dispose();
        base.Dispose(disposing);
    }
}
