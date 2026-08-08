using System.Xml;

namespace Xslt.Transform.Compilation;

/// <summary>
/// SEC3: forwards to an inner reader and stops with XSEC0002 when an element is nested deeper than the limit. Checking while the tree is built
/// matters: building a very deep tree is itself slow (minutes at 100 000 levels) and the compiler recurses over the result.
/// </summary>
internal sealed class DepthLimitingReader(XmlReader inner, int limit) : XmlReader, IXmlLineInfo
{
    public override bool Read()
    {
        bool r = inner.Read();
        if (r && inner.NodeType == XmlNodeType.Element && inner.Depth >= limit)
            throw new XsltStaticException("XSEC0002", $"The stylesheet module is nested too deeply (limit {limit} elements); depth limit exceeded");
        return r;
    }

    public override XmlNodeType NodeType => inner.NodeType;
    public override string Name => inner.Name;
    public override string LocalName => inner.LocalName;
    public override string NamespaceURI => inner.NamespaceURI;
    public override string Prefix => inner.Prefix;
    public override bool HasValue => inner.HasValue;
    public override string Value => inner.Value;
    public override int Depth => inner.Depth;
    public override string BaseURI => inner.BaseURI;
    public override bool IsEmptyElement => inner.IsEmptyElement;
    public override bool IsDefault => inner.IsDefault;
    public override char QuoteChar => inner.QuoteChar;
    public override XmlSpace XmlSpace => inner.XmlSpace;
    public override string XmlLang => inner.XmlLang;
    public override int AttributeCount => inner.AttributeCount;
    public override bool EOF => inner.EOF;
    public override ReadState ReadState => inner.ReadState;
    public override XmlNameTable NameTable => inner.NameTable;
    public override string? GetAttribute(string name) => inner.GetAttribute(name);
    public override string? GetAttribute(string name, string? namespaceURI) => inner.GetAttribute(name, namespaceURI);
    public override string GetAttribute(int i) => inner.GetAttribute(i);
    public override bool MoveToAttribute(string name) => inner.MoveToAttribute(name);
    public override bool MoveToAttribute(string name, string? ns) => inner.MoveToAttribute(name, ns);
    public override void MoveToAttribute(int i) => inner.MoveToAttribute(i);
    public override bool MoveToFirstAttribute() => inner.MoveToFirstAttribute();
    public override bool MoveToNextAttribute() => inner.MoveToNextAttribute();
    public override bool MoveToElement() => inner.MoveToElement();
    public override bool ReadAttributeValue() => inner.ReadAttributeValue();
    public override string? LookupNamespace(string prefix) => inner.LookupNamespace(prefix);
    public override void ResolveEntity() => inner.ResolveEntity();
    public override void Close() => inner.Close();

    bool IXmlLineInfo.HasLineInfo() => inner is IXmlLineInfo li && li.HasLineInfo();
    int IXmlLineInfo.LineNumber => inner is IXmlLineInfo li ? li.LineNumber : 0;
    int IXmlLineInfo.LinePosition => inner is IXmlLineInfo li ? li.LinePosition : 0;

    protected override void Dispose(bool disposing)
    {
        if (disposing) inner.Dispose();
        base.Dispose(disposing);
    }
}
