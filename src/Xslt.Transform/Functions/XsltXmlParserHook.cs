using System.Text.RegularExpressions;
using System.Xml;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Functions;

/// <summary>
/// <c>fn:parse-xml</c> and <c>fn:parse-xml-fragment</c> for stylesheets (the XPath library has no parser of its own): a document with its internal DTD
/// subset, external entities and DTDs never loaded. The result has a base URI (the static base URI) but no document URI.
/// </summary>
internal sealed class XsltXmlParserHook : IXmlParserHook
{
    /// <summary>Makes the parser available to every <see cref="DynamicContext"/> without an explicit one (idempotent).</summary>
    public static void RegisterDefault() => XmlParserHookRegistry.Default ??= new XsltXmlParserHook();

    /// <summary>The access scope of the running transformation; RT-01: outside a run (a static expression of a compilation, an XPath-only or XQuery host) the policy of the context applies; null without any policy.</summary>
    private static global::Xslt.XPath.Security.AccessScope? AccessOf(DynamicContext context)
    {
        var access = context.TryGetVariable(Defined.RunStateHolder.VariableName, out var seq) && seq is Defined.RunStateHolder h ? h.Run.Access : null;
        if (access == null && context.Security is { } contextPolicy) access = new global::Xslt.XPath.Security.AccessScope(contextPolicy, []);
        return access;
    }

    /// <summary>RT-05: the budget of the evaluation (a run, a compilation's static expression, an XPath or XQuery entry point with a token or limit), which the parse polls; null without one.</summary>
    private static global::Xslt.XPath.Security.ExecutionBudget? BudgetOf(DynamicContext context, global::Xslt.XPath.Security.AccessScope? access) => context.Limits?.Budget ?? access?.Budget;

    /// <summary>The size limits that apply to the text itself: <c>MaxDocumentBytes</c> (SEC12) and, RT-11, <c>MaxStringLength</c> (a string longer than the limit already got past it).</summary>
    private static void CheckText(global::Xslt.XPath.SecurityLimits? limits, string text)
    {
        if (limits == null) return;
        if (limits.MaxDocumentBytes is { } maxBytes && System.Text.Encoding.UTF8.GetByteCount(text) > maxBytes)
            throw global::Xslt.XPath.SecurityPolicyException.LimitExceeded($"The XML text exceeds {maxBytes} bytes (MaxDocumentBytes)");
        if (limits.MaxStringLength is { } maxChars && text.Length > maxChars)
            throw global::Xslt.XPath.SecurityPolicyException.LimitExceeded($"The XML text exceeds {maxChars} characters (MaxStringLength)");
    }

    public INode ParseXml(string text, string? baseUri, DynamicContext context)
    {
        try
        {
            // The DTD policy and the entity expansion limit of the running transformation apply (SEC2, F9); a string has no external resources to load.
            var access = AccessOf(context);
            var settings = access?.ReaderSettings() ?? new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = null };
            settings.XmlResolver = null;
            var limits = access?.Policy.Limits;   // SEC12 (F4)
            CheckText(limits, text);
            using var sr = new StringReader(text);
            using var reader = XmlReader.Create(sr, settings, baseUri ?? "");
            var doc = XdmTreeBuilder.Load(reader, baseUri, new XdmTreeBuilderOptions { AllowDtd = settings.DtdProcessing != DtdProcessing.Prohibit, MaxNodes = limits?.MaxNodes, Budget = BudgetOf(context, access) });
            doc.NoDocumentUri = true;
            return doc.Root;
        }
        catch (XmlException ex) { throw new XPathDynamicException("FODC0006", ex.Message); }
    }

    public INode ParseXmlFragment(string text, string? baseUri, DynamicContext context)
    {
        try
        {
            // a text declaration (optional version, mandatory encoding) at the start is allowed and ignored; any other XML declaration is an error
            if (Regex.IsMatch(text, @"^<\?xml\s"))
            {
                var decl = Regex.Match(text, @"^<\?xml(\s+version\s*=\s*(""[^""]*""|'[^']*'))?\s+encoding\s*=\s*(""[A-Za-z][A-Za-z0-9._-]*""|'[A-Za-z][A-Za-z0-9._-]*')\s*\?>");
                if (!decl.Success) throw new XPathDynamicException("FODC0006", "invalid text declaration in the fragment");
                text = text[decl.Length..];
            }
            // RT-11: the same limits as parse-xml (the wrapper element is one more node); a fragment cannot declare entities, so only the text and the node count can grow.
            var limits = AccessOf(context)?.Policy.Limits;
            CheckText(limits, text);
            var budget = BudgetOf(context, null);
            long? maxNodes = limits?.MaxNodes;
            var wrapped = XdmTreeBuilder.Parse("<w>" + text + "</w>", maxNodes == null && budget == null ? null : new XdmTreeBuilderOptions { MaxNodes = maxNodes + 1, Budget = budget }).Root;
            var b = new XdmTreeBuilder(baseUri);
            foreach (var n in wrapped.Children.First().Children) Copy(b, n);
            var fragment = b.Complete();
            fragment.NoDocumentUri = true;
            return fragment.Root;
        }
        catch (XmlException ex) { throw new XPathDynamicException("FODC0006", ex.Message); }
    }

    private static void Copy(XdmTreeBuilder b, INode n)
    {
        switch (n.Kind)
        {
            case NodeKind.Element:
                b.StartElement(n.Name);
                foreach (var a in n.Attributes) b.Attribute(a.Name, a.StringValue);
                foreach (var c in n.Children) Copy(b, c);
                b.EndElement();
                break;
            case NodeKind.Text: b.Text(n.StringValue); break;
            case NodeKind.Comment: b.Comment(n.StringValue); break;
            case NodeKind.ProcessingInstruction: b.ProcessingInstruction(n.Name.Local, n.StringValue); break;
        }
    }
}
