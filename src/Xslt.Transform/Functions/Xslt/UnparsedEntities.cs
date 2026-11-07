using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath.Security;
using Xslt.XPath;

namespace Xslt.Transform.Functions.Defined;

/// <summary>
/// <c>unparsed-entity-uri()</c> and <c>unparsed-entity-public-id()</c>. The XDM tree does not keep DTD information, so the
/// unparsed entity declarations (<c>&lt;!ENTITY name SYSTEM "uri" NDATA type&gt;</c>) of a document are read from the file the
/// document was loaded from (its internal subset and an external DTD subset next to it), once per document. Documents without
/// a file location have no unparsed entities.
/// </summary>
internal static partial class XsltFunctionSet
{
    private sealed record UnparsedEntity(string SystemUri, string? PublicId);

    /// <summary>
    /// Declarations read for a document, per access scope. The scope is the one of the run (a nested run has its own), so the access rules of the run that asks decide what
    /// it sees: a result that one run read under its policy is neither served to a later run of another policy nor does a denied read stand in for a later permitted one.
    /// Both levels are weak, so the entries go with the run or the document.
    /// </summary>
    private static readonly ConditionalWeakTable<AccessScope, ConditionalWeakTable<XdmDocument, Dictionary<string, UnparsedEntity>>> EntityCache = new();

    /// <summary>The DOCTYPE precedes the root element: only this many characters of the document are scanned for declarations (SEC2, F12).</summary>
    private const int MaxDeclarationScanCharacters = 4 * 1024 * 1024;

    private static readonly TimeSpan DeclarationScanTimeout = TimeSpan.FromSeconds(5);

    private static readonly Regex DoctypeRegex = new(
        @"<!DOCTYPE\s+[^\s\[>]+(?:\s+(?:SYSTEM\s+(?<q1>[""'])(?<sys>.*?)\k<q1>|PUBLIC\s+(?<q2>[""'])(?<pub>.*?)\k<q2>\s+(?<q3>[""'])(?<sys2>.*?)\k<q3>))?\s*(?:\[(?<internal>.*?)\]\s*)?>",
        RegexOptions.Singleline | RegexOptions.CultureInvariant, DeclarationScanTimeout);

    private static readonly Regex EntityRegex = new(
        @"<!ENTITY\s+(?<name>[^\s%]+)\s+(?:SYSTEM\s+(?<q1>[""'])(?<sys>.*?)\k<q1>|PUBLIC\s+(?<q2>[""'])(?<pub>.*?)\k<q2>\s+(?<q3>[""'])(?<sys2>.*?)\k<q3>)\s+NDATA\s+[^\s>]+\s*>",
        RegexOptions.Singleline | RegexOptions.CultureInvariant, DeclarationScanTimeout);

    /// <summary>New document nodes made by copying a document node keep the unparsed entities of the document they were copied from.</summary>
    private static readonly ConditionalWeakTable<XdmDocument, XdmDocument> CopiedFrom = new();

    /// <summary>Records that <paramref name="copy"/> is a copy of the document node <paramref name="original"/> (xsl:copy, xsl:copy-of).</summary>
    internal static void InheritUnparsedEntities(XdmDocument copy, INode original)
    {
        if (original is XdmNode xn && !ReferenceEquals(xn.Document, copy))
        {
            CopiedFrom.AddOrUpdate(copy, xn.Document);
            // the base URI of a copied document node is that of the original (it is not a document-uri: the copy was not retrieved from anywhere)
            if (copy.BaseUri == null && xn.BaseUri != null) { copy.BaseUri = xn.BaseUri; copy.NoDocumentUri = true; }
        }
    }

    private static void RegisterUnparsedEntities(FunctionLibrary l)
    {
        l.RegisterFn("unparsed-entity-uri", 1, 1, static (c, a) =>
            XsAnyUri.Of(LookupEntity(c, a[0], "unparsed-entity-uri")?.SystemUri ?? ""));
        l.RegisterFn("unparsed-entity-public-id", 1, 1, static (c, a) =>
            XsString.Of(LookupEntity(c, a[0], "unparsed-entity-public-id")?.PublicId ?? ""));
    }

    /// <summary>XSLT 3.0: the two-argument forms take the node (or the tree root) whose document declares the entity.</summary>
    internal static void RegisterUnparsedEntities30(FunctionLibrary l)
    {
        l.RegisterFn("unparsed-entity-uri", 2, 2, static (c, a) =>
            XsAnyUri.Of(LookupEntity(c, a[0], "unparsed-entity-uri", NodeArg(a[1], "unparsed-entity-uri"))?.SystemUri ?? ""));
        l.RegisterFn("unparsed-entity-public-id", 2, 2, static (c, a) =>
            XsString.Of(LookupEntity(c, a[0], "unparsed-entity-public-id", NodeArg(a[1], "unparsed-entity-public-id"))?.PublicId ?? ""));
    }

    private static INode NodeArg(ISequence arg, string fn) =>
        arg.Count == 1 && arg[0] is INode n ? n : throw TypeError(fn, "the second argument must be a single node");

    private static UnparsedEntity? LookupEntity(DynamicContext c, ISequence nameArg, string fn, INode? explicitNode = null)
    {
        string name = StringArg(nameArg, fn) ?? throw TypeError(fn, "the name must be a string");
        string code = fn == "unparsed-entity-uri" ? "XTDE1370" : "XTDE1380";
        INode node;
        if (explicitNode != null) node = explicitNode;
        else
        {
            if (c.ContextItem == null) throw new XPathDynamicException(code, $"{fn}: the context item is absent");
            if (c.ContextItem is not INode ctx) throw new XPathDynamicException(code, $"{fn}: the context item is not a node");
            node = ctx;
        }
        if (node is not XdmNode xn) return null;
        if (xn.Root.Kind != NodeKind.Document) throw new XPathDynamicException(code, $"{fn}: the root of the tree containing the context node is not a document node");
        var origin = xn.Document;
        while (CopiedFrom.TryGetValue(origin, out var source)) origin = source;
        var access = Holder(c).Run.Access;
        var entities = EntityCache.GetValue(access, static _ => new()).GetValue(origin, doc => LoadEntities(doc.BaseUri, access));
        return entities.TryGetValue(name, out var e) ? e : null;
    }

    private static Dictionary<string, UnparsedEntity> LoadEntities(string? documentUri, global::Xslt.XPath.Security.AccessScope access)
    {
        var result = new Dictionary<string, UnparsedEntity>(StringComparer.Ordinal);
        if (documentUri == null || !Uri.TryCreate(documentUri, UriKind.Absolute, out var docUri) || !docUri.IsFile) return result;
        try
        {
            // The document is re-read through the access policy like every other built-in load (SEC2, F12): a denied file has no unparsed entities.
            string text = ReadDeclarations(docUri, access);
            var m = DoctypeRegex.Match(text);
            if (!m.Success) return result;
            // The first declaration of an entity is binding, and the internal subset is read before the external one.
            Collect(m.Groups["internal"].Value, docUri, result);
            string? dtd = m.Groups["sys"].Success ? m.Groups["sys"].Value : m.Groups["sys2"].Success ? m.Groups["sys2"].Value : null;
            if (dtd != null && access.Policy.Dtd == DtdMode.ExternalSubset && Uri.TryCreate(docUri, dtd, out var dtdUri) && dtdUri.IsFile)
                Collect(ReadDeclarations(dtdUri, access), dtdUri, result);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or global::Xslt.XPath.Security.AccessDeniedException or RegexMatchTimeoutException) { /* unreadable, denied or hostile: no (more) unparsed entities */ }
        return result;
    }

    /// <summary>The first <see cref="MaxDeclarationScanCharacters"/> characters of the file, opened through <paramref name="access"/>; empty when it does not exist.</summary>
    private static string ReadDeclarations(Uri file, global::Xslt.XPath.Security.AccessScope access)
    {
        using var stream = access.Open(file);
        if (stream == null) return "";
        using var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true);
        var text = new System.Text.StringBuilder();
        var chunk = new char[16 * 1024];
        int n;
        while (text.Length < MaxDeclarationScanCharacters && (n = reader.Read(chunk, 0, chunk.Length)) > 0) text.Append(chunk, 0, n);
        return text.ToString();
    }

    private static void Collect(string declarations, Uri declaredIn, Dictionary<string, UnparsedEntity> into)
    {
        foreach (Match m in EntityRegex.Matches(declarations))
        {
            string name = m.Groups["name"].Value;
            if (into.ContainsKey(name)) continue;
            string system = m.Groups["sys"].Success ? m.Groups["sys"].Value : m.Groups["sys2"].Value;
            string? pub = m.Groups["pub"].Success ? m.Groups["pub"].Value : null;
            string resolved = BaseUris.TryResolve(declaredIn.AbsoluteUri, system.Replace('\\', '/')) ?? system;
            into[name] = new UnparsedEntity(resolved, pub);
        }
    }
}
