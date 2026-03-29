using System.Text;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Qt3Runner;

/// <summary>Host hooks the runner installs on every test's dynamic context (environment variables, text resources, XML parsing).</summary>
internal static class RunnerHooks
{
    public static void Install(DynamicContext dyn)
    {
        dyn.EnvironmentProvider = new ProcessEnvironment();
        dyn.UnparsedTextResolver = new FileTextResolver();
        dyn.XmlParser = new XmlHook();
    }

    private sealed class ProcessEnvironment : IEnvironmentProvider
    {
        public string? GetVariable(string name) => Environment.GetEnvironmentVariable(name);
        public IReadOnlyList<string> VariableNames =>
            Environment.GetEnvironmentVariables().Keys.Cast<string>().OrderBy(k => k, StringComparer.Ordinal).ToList();
    }

    private sealed class FileTextResolver : IUnparsedTextResolver
    {
        public string Retrieve(string uri, string? encoding, DynamicContext context)
        {
            if (!Uri.TryCreate(uri, UriKind.Absolute, out var u) || !u.IsFile)
                throw new XPathException("FOUT1170", $"cannot retrieve '{uri}'");
            Encoding enc;
            if (encoding == null) enc = new UTF8Encoding(false, true);
            else
            {
                try { enc = Encoding.GetEncoding(encoding, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback); }
                catch (ArgumentException) { throw new XPathException("FOUT1190", $"unsupported encoding '{encoding}'"); }
            }
            byte[] bytes;
            try { bytes = File.ReadAllBytes(u.LocalPath); }
            catch (IOException) { throw new XPathException("FOUT1170", $"cannot retrieve '{uri}'"); }
            catch (UnauthorizedAccessException) { throw new XPathException("FOUT1170", $"cannot retrieve '{uri}'"); }
            string text;
            try
            {
                // a leading byte order mark selects UTF-8/UTF-16 when no encoding was requested
                if (encoding == null && bytes.Length >= 2 && ((bytes[0] == 0xFE && bytes[1] == 0xFF) || (bytes[0] == 0xFF && bytes[1] == 0xFE)))
                    enc = new UnicodeEncoding(bytes[0] == 0xFE, true, true);
                text = enc.GetString(bytes);
            }
            catch (DecoderFallbackException) { throw new XPathException("FOUT1190", $"'{uri}' is not valid in the requested encoding"); }
            if (text.Length > 0 && text[0] == '﻿') text = text[1..];
            foreach (char ch in text)
                if (ch < 0x20 && ch is not ('\t' or '\n' or '\r') || ch is '￾' or '￿')
                    throw new XPathException("FOUT1190", $"'{uri}' contains characters that are not valid XML characters");
            return text;
        }
    }

    private sealed class XmlHook : IXmlParserHook
    {
        public INode ParseXml(string text, string? baseUri, DynamicContext context)
        {
            try { return XdmTreeBuilder.Parse(text).Root; }
            catch (System.Xml.XmlException ex) { throw new XPathException("FODC0006", ex.Message); }
        }

        public INode ParseXmlFragment(string text, string? baseUri, DynamicContext context)
        {
            try
            {
                var wrapped = XdmTreeBuilder.Parse("<w>" + text + "</w>").Root;
                var b = new XdmTreeBuilder(baseUri);
                Copy(b, wrapped.Children.First());
                return b.Complete().Root;
            }
            catch (System.Xml.XmlException ex) { throw new XPathException("FODC0006", ex.Message); }
        }

        private static void Copy(XdmTreeBuilder b, INode wrapper)
        {
            foreach (var n in wrapper.Children) CopyNode(b, n);
        }

        private static void CopyNode(XdmTreeBuilder b, INode n)
        {
            switch (n.Kind)
            {
                case NodeKind.Element:
                    b.StartElement(n.Name);
                    foreach (var a in n.Attributes) b.Attribute(a.Name, a.StringValue);
                    foreach (var c in n.Children) CopyNode(b, c);
                    b.EndElement();
                    break;
                case NodeKind.Text: b.Text(n.StringValue); break;
                case NodeKind.Comment: b.Comment(n.StringValue); break;
                case NodeKind.ProcessingInstruction: b.ProcessingInstruction(n.Name.Local, n.StringValue); break;
            }
        }
    }
}
