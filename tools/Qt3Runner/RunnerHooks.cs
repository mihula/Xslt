using System.Text;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

namespace Qt3Runner;

/// <summary>Host hooks the runner installs on every test's dynamic context (environment variables, text resources, XML parsing).</summary>
internal static class RunnerHooks
{
    public static void Install(DynamicContext dyn, QtEnvironment? env)
    {
        dyn.EnvironmentProvider = new ProcessEnvironment();
        dyn.UnparsedTextResolver = new FileTextResolver(env);
        dyn.XmlParser = new XmlHook();
        // SEC10b: the conformance suites test the functions, not the default policy: they name Permissive (any local file, dynamic code on, no limits) explicitly.
        dyn.Security = Xslt.XPath.Security.SecurityPolicy.Permissive;
        Xslt.Transform.XsltFnTransform.Register(Xslt.XPath.Security.SecurityPolicy.Permissive);
    }

    /// <summary>
    /// The environment the QT3 catalog assumes (fn-environment-variable, fn-available-environment-variables): a processor either exposes no variables or
    /// exactly the test-driver convention QTTEST=42, QTTEST2=other, QTTESTEMPTY="". The runner exposes those three and nothing from the host process,
    /// so results do not depend on the machine the suite runs on.
    /// </summary>
    private sealed class ProcessEnvironment : IEnvironmentProvider
    {
        private static readonly Dictionary<string, string> Vars = new(StringComparer.Ordinal)
        {
            ["QTTEST"] = "42", ["QTTEST2"] = "other", ["QTTESTEMPTY"] = "",
        };
        public string? GetVariable(string name) => Vars.TryGetValue(name, out var v) ? v : null;
        public IReadOnlyList<string> VariableNames => Vars.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
    }

    private sealed class FileTextResolver(QtEnvironment? env) : IUnparsedTextResolver
    {
        /// <summary>True when the (possibly relative) resource URI, resolved against the test-set directory, is <paramref name="uri"/>.</summary>
        private static bool ResolvesTo(QtEnvironment env, string? resourceUri, string uri)
        {
            if (resourceUri == null || Uri.TryCreate(resourceUri, UriKind.Absolute, out _)) return false;
            string dir = env.BaseDir.EndsWith(Path.DirectorySeparatorChar) ? env.BaseDir : env.BaseDir + Path.DirectorySeparatorChar;
            return Uri.TryCreate(new Uri(dir), resourceUri, out var r) && r.AbsoluteUri == uri;
        }

        public string Retrieve(string uri, string? encoding, DynamicContext context) => Read(uri, encoding, false);

        public string RetrieveJson(string uri, DynamicContext context) => Read(uri, null, true);

        private string Read(string uri, string? encoding, bool json)
        {
            string? localPath = null;
            if (env != null && env.Resources.FirstOrDefault(r => r.Uri == uri || ResolvesTo(env, r.Uri, uri)) is { File: not null } res)
            {
                localPath = Path.GetFullPath(Path.Combine(env.BaseDir, res.File.Replace('/', Path.DirectorySeparatorChar)));
                encoding ??= res.Encoding;
            }
            else if (Uri.TryCreate(uri, UriKind.Absolute, out var fu) && fu.IsFile) localPath = fu.LocalPath;
            if (localPath == null) throw new XPathDynamicException("FOUT1170", $"cannot retrieve '{uri}'");
            var u = new Uri(localPath);
            Encoding enc;
            if (encoding == null) enc = new UTF8Encoding(false, true);
            else
            {
                try { enc = Encoding.GetEncoding(encoding, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback); }
                catch (ArgumentException) { throw new XPathDynamicException("FOUT1190", $"unsupported encoding '{encoding}'"); }
            }
            byte[] bytes;
            try { bytes = File.ReadAllBytes(u.LocalPath); }
            catch (IOException) { throw new XPathDynamicException("FOUT1170", $"cannot retrieve '{uri}'"); }
            catch (UnauthorizedAccessException) { throw new XPathDynamicException("FOUT1170", $"cannot retrieve '{uri}'"); }
            string text;
            try
            {
                // a leading byte order mark selects the byte order of UTF-16 (and UTF-16 itself when no encoding was requested)
                if ((encoding == null || enc.CodePage is 1200 or 1201) && bytes.Length >= 2 && ((bytes[0] == 0xFE && bytes[1] == 0xFF) || (bytes[0] == 0xFF && bytes[1] == 0xFE)))
                    enc = new UnicodeEncoding(bytes[0] == 0xFE, true, true);
                text = enc.GetString(bytes);
            }
            catch (DecoderFallbackException) { throw new XPathDynamicException("FOUT1190", $"'{uri}' is not valid in the requested encoding"); }
            if (text.Length > 0 && text[0] == '﻿') text = text[1..];
            if (!json) foreach (char ch in text)
                if (ch < 0x20 && ch is not ('\t' or '\n' or '\r') || ch is '￾' or '￿')
                    throw new XPathDynamicException("FOUT1190", $"'{uri}' contains characters that are not valid XML characters");
            return text;
        }
    }

    private sealed class XmlHook : IXmlParserHook
    {
        public INode ParseXml(string text, string? baseUri, DynamicContext context)
        {
            try
            {
                // external DTD subsets and entities are resolved against the static base URI, which also becomes the base URI of the result
                var settings = new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Parse, XmlResolver = new System.Xml.XmlUrlResolver() };
                using var sr = new StringReader(text);
                using var reader = System.Xml.XmlReader.Create(sr, settings, baseUri ?? "");
                var doc = XdmTreeBuilder.Load(reader, baseUri, new XdmTreeBuilderOptions { AllowDtd = true });
                doc.NoDocumentUri = true;
                return doc.Root;
            }
            catch (System.Xml.XmlException ex) { throw new XPathDynamicException("FODC0006", ex.Message); }
            catch (IOException ex) { throw new XPathDynamicException("FODC0006", ex.Message); }
        }

        public INode ParseXmlFragment(string text, string? baseUri, DynamicContext context)
        {
            try
            {
                // a text declaration (TextDecl: optional version, mandatory encoding, no standalone) at the start of the fragment is allowed and ignored;
                // any other XML declaration is an error
                if (System.Text.RegularExpressions.Regex.IsMatch(text, @"^<\?xml\s"))
                {
                    var decl = System.Text.RegularExpressions.Regex.Match(text,
                        @"^<\?xml(\s+version\s*=\s*(""[^""]*""|'[^']*'))?\s+encoding\s*=\s*(""[A-Za-z][A-Za-z0-9._-]*""|'[A-Za-z][A-Za-z0-9._-]*')\s*\?>");
                    if (!decl.Success) throw new XPathDynamicException("FODC0006", "invalid text declaration in the fragment");
                    text = text[decl.Length..];
                }
                var wrapped = XdmTreeBuilder.Parse("<w>" + text + "</w>").Root;
                var b = new XdmTreeBuilder(baseUri);
                Copy(b, wrapped.Children.First());
                var fragment = b.Complete();
                fragment.NoDocumentUri = true;
                return fragment.Root;
            }
            catch (System.Xml.XmlException ex) { throw new XPathDynamicException("FODC0006", ex.Message); }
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
