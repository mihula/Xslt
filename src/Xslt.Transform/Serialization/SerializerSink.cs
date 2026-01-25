using System.Text;
using Xslt.Transform.Output;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Serialization;

/// <summary>
/// Streaming minimal serializer: writes the pushed events as XML (or as plain text for method="text"). No indentation,
/// no character maps, no CDATA sections, no DOCTYPE; HTML output rules are not applied.
/// </summary>
internal sealed class SerializerSink : FixupSink
{
    private readonly TextWriter _w;
    private readonly SerializationParameters _p;
    private readonly bool _text;
    private readonly Stack<QName> _open = new();
    private bool _tagOpen;
    private bool _started;

    public SerializerSink(TextWriter writer, SerializationParameters parameters)
    {
        _w = writer; _p = parameters;
        _text = parameters.Method == "text";
    }

    /// <summary>Serializes a node (document: its children) with the given parameters.</summary>
    public static void Serialize(INode node, SerializationParameters parameters, TextWriter writer)
    {
        var sink = new SerializerSink(writer, parameters);
        NodeCopier.Copy(sink, node, true);
        sink.Finish();
    }

    /// <summary>Writes the XML declaration if nothing was written yet (an empty result still gets one).</summary>
    public void Finish() => Begin();

    private void Begin()
    {
        if (_started) return;
        _started = true;
        if (_text || _p.OmitXmlDeclaration) return;
        _w.Put("<?xml version=\"").Put(_p.Version);
        _w.Put("\" encoding=\"").Put(_p.Encoding).Put('"');
        if (_p.Standalone != null) _w.Put(" standalone=\"").Put(_p.Standalone).Put('"');
        _w.Write("?>");
    }

    private void CloseTag()
    {
        if (!_tagOpen) return;
        _w.Write('>');
        _tagOpen = false;
    }

    private static string Qualified(QName n) => n.Prefix.Length > 0 ? n.Prefix + ":" + n.Local : n.Local;

    protected override void EmitStartElement(QName name, IReadOnlyList<(string Prefix, string Uri)> namespaces, IReadOnlyList<(QName Name, string Value)> attributes)
    {
        Begin();
        _open.Push(name);
        if (_text) return;
        CloseTag();
        _w.Put('<').Put(Qualified(name));
        foreach (var (p, u) in namespaces)
        {
            _w.Write(p.Length == 0 ? " xmlns=\"" : " xmlns:" + p + "=\"");
            WriteEscaped(u, true);
            _w.Write('"');
        }
        foreach (var (n, v) in attributes)
        {
            _w.Put(' ').Put(Qualified(n)).Put("=\"");
            WriteEscaped(v, true);
            _w.Write('"');
        }
        _tagOpen = true;
    }

    protected override void EmitEndElement()
    {
        var name = _open.Pop();
        if (_text) return;
        if (_tagOpen) { _w.Write("/>"); _tagOpen = false; }
        else _w.Put("</").Put(Qualified(name)).Put('>');
    }

    protected override void EmitText(string value)
    {
        Begin();
        if (_text) { _w.Write(value); return; }
        CloseTag();
        WriteEscaped(value, false);
    }

    protected override void EmitComment(string value)
    {
        Begin();
        if (_text) return;
        CloseTag();
        _w.Put("<!--").Put(value).Put("-->");
    }

    protected override void EmitProcessingInstruction(string target, string data)
    {
        Begin();
        if (_text) return;
        CloseTag();
        _w.Put("<?").Put(target);
        if (data.Length > 0) _w.Put(' ').Put(data);
        _w.Write("?>");
    }

    private void WriteEscaped(string s, bool attribute)
    {
        int start = 0;
        for (int i = 0; i < s.Length; i++)
        {
            string? rep = s[i] switch
            {
                '&' => "&amp;",
                '<' => "&lt;",
                '>' => "&gt;",
                '"' when attribute => "&quot;",
                '\r' => "&#xD;",
                '\n' when attribute => "&#xA;",
                '\t' when attribute => "&#x9;",
                _ => null,
            };
            if (rep == null) continue;
            _w.Write(s.AsSpan(start, i - start));
            _w.Write(rep);
            start = i + 1;
        }
        _w.Write(s.AsSpan(start));
    }
}

internal static class TextWriterChain
{
    public static TextWriter Put(this TextWriter w, string s) { w.Write(s); return w; }
    public static TextWriter Put(this TextWriter w, char c) { w.Write(c); return w; }
}
