using System.Xml;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Security;

/// <summary>(Moved to Xslt.XPath by SEC8, shared by XSLT, XPath-only and XQuery.) The built-in loader behind <c>doc()</c>, <c>document()</c> and <c>collection()</c>-free source loading: policy-checked, never returns null.</summary>
internal static class DefaultDocumentLoader
{
    /// <summary>Loads the document at the absolute URI. Throws <c>XSEC0001</c> when denied and <c>FODC0002</c> when it cannot be retrieved or parsed.</summary>
    public static INode Load(string absoluteUri, AccessScope access, ExecutionBudget? budget = null)
    {
        if (!Uri.TryCreate(absoluteUri, UriKind.Absolute, out var uri))
            throw new XPathDynamicException("FODC0002", access.Redact($"The URI '{absoluteUri}' is not absolute and no resolver loaded it"));
        if (access.DenyRead(uri) is { } reason) throw new XPathDynamicException("XSEC0001", access.Redact($"Access denied: {reason}"));
        // The fragment is not part of the resource location.
        var location = uri.Fragment.Length > 0 ? new Uri(uri.GetLeftPart(UriPartial.Query)) : uri;
        try
        {
            using var stream = access.Open(location) ?? throw new XPathDynamicException("FODC0002", access.Redact($"Cannot retrieve the document '{absoluteUri}'"));
            budget ??= access.Budget;   // RT-05: the parse polls the budget of the evaluation (token and deadline)
            using var reader = XmlReader.Create(PollingStream.Wrap(stream, budget), access.ReaderSettings(), location.AbsoluteUri);   // the stream is polled too: one enormous node is a single read of the reader
            long? maxNodes = access.Policy.Limits.MaxNodes;   // SEC12 (F4); MaxDocumentBytes is enforced by AccessScope.Open
            return XdmTreeBuilder.Load(reader, location.AbsoluteUri, maxNodes == null && budget == null ? null : new XdmTreeBuilderOptions { MaxNodes = maxNodes, Budget = budget }).Root;
        }
        catch (AccessDeniedException e) { throw new XPathDynamicException("XSEC0001", access.Redact($"Access denied: {e.Message}")); }
        catch (Exception e) when (e is XmlException or IOException or UnauthorizedAccessException)
        {
            if (AccessDenial.Find(e) is { } denied) throw new XPathDynamicException("XSEC0001", access.Redact($"Access denied: {denied.Message}"));
            throw new XPathDynamicException("FODC0002", access.Redact($"Cannot load the document '{absoluteUri}': {e.Message}", e));
        }
    }
}
