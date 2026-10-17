using Xslt.Transform.Runtime;
using Xslt.Transform.Text;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Functions.Defined;

/// <summary>
/// Gives functions access to the state of the run they are evaluated in: the transformation (resolvers), plus per-run caches.
/// Bound as a reserved variable like the current item, so the XPath function delegates can reach it through the dynamic context.
/// </summary>
internal sealed class RunStateHolder(RunState run) : ISequence
{
    void ISequence.Seal() { }
    public static readonly QName VariableName = new("urn:xslt-transform:internal", "run-state");

    public RunState Run { get; } = run;
    /// <summary>unparsed-text() results by (absolute URI, encoding): the function is deterministic within a run.</summary>
    public Dictionary<(string Uri, string Encoding), string> UnparsedTextCache { get; } = [];

    public int Count => 0;
    public IItem this[int index] => throw new ArgumentOutOfRangeException(nameof(index));
    public IEnumerator<IItem> GetEnumerator() { yield break; }
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>
/// The XSLT-defined functions owned by the text and IO work package (B5): <c>regex-group</c>, <c>document</c>,
/// <c>base-uri</c>, <c>system-property</c>, <c>generate-id</c>, <c>unparsed-text*</c>, <c>element-available</c>,
/// <c>function-available</c> and <c>type-available</c>. Called once from <c>XsltFunctions.Register</c>.
/// </summary>
internal static partial class XsltFunctionSet
{
    public static void Register(FunctionLibrary l)
    {
        l.RegisterFn("regex-group", 1, 1, static (c, a) => RegexGroup(c, a[0]));
        RegisterDocument(l);
        RegisterBaseUri(l);
        RegisterDocumentUri(l);
        RegisterSystem(l);
        RegisterUnparsedText(l);
        RegisterUnparsedEntities(l);
    }

    // ---------------------------------------------------------------- shared argument helpers

    internal static XPathDynamicException TypeError(string fn, string message) => new("XPTY0004", $"{fn}: {message}");

    /// <summary>A single xs:string, xs:untypedAtomic or xs:anyURI (or the empty sequence, as null).</summary>
    internal static string? StringArg(ISequence arg, string fn)
    {
        if (arg.Count == 0) return null;
        if (arg.Count > 1) throw TypeError(fn, "a single string is required but a sequence was supplied");
        return AtomicString(arg[0], fn);
    }

    internal static string AtomicString(IItem item, string fn)
    {
        var v = Atomics.AtomizeItem(item);
        if (v is XsString or XsUntypedAtomic or XsAnyUri) return v.StringValue;
        throw TypeError(fn, $"expected a string but found {v.Type}");
    }

    internal static RunStateHolder Holder(DynamicContext c) =>
        c.TryGetVariable(RunStateHolder.VariableName, out var seq) && seq is RunStateHolder h
            ? h
            : throw new XPathDynamicException("XTDE1360", "This function is only available while a transformation is running");

    /// <summary>Calls another function of the library in force (so that a replacement registered by a later layer is used).</summary>
    internal static ISequence CallLibrary(DynamicContext c, string local, params ISequence[] args)
    {
        if (!c.Functions.TryGet(new QName(FunctionLibrary.FnNamespace, local), args.Length, out var f))
            throw new XPathDynamicException("XPST0017", $"Unknown function fn:{local}#{args.Length}");
        return f(c, args);
    }

    /// <summary>
    /// Resolves a lexical QName argument of an XSLT function (<c>system-property</c>, <c>function-available</c>, ...) with the
    /// namespaces in scope at the call: a prefix is looked up, an unprefixed name gets <paramref name="defaultNamespace"/>,
    /// and <c>Q{uri}local</c> is accepted. Returns null when the name is not a valid QName or its prefix is not declared.
    /// </summary>
    internal static QName? ResolveName(DynamicContext c, string lexical, string defaultNamespace)
    {
        string s = lexical.Trim(' ', '\t', '\r', '\n');
        if (s.StartsWith("Q{", StringComparison.Ordinal))
        {
            int close = s.IndexOf('}');
            if (close < 0) return null;
            string uri = s[2..close], local = s[(close + 1)..];
            return IsNcName(local) ? new QName(uri, local) : null;
        }
        int colon = s.IndexOf(':');
        if (colon < 0) return IsNcName(s) ? new QName(defaultNamespace, s) : null;
        string prefix = s[..colon], name = s[(colon + 1)..];
        if (!IsNcName(prefix) || !IsNcName(name)) return null;
        if (prefix == "xml") return new QName("http://www.w3.org/XML/1998/namespace", name, prefix);
        if (c.Namespaces is { } ns && ns.TryResolve(prefix, out var u) && u.Length > 0) return new QName(u, name, prefix);
        return null;
    }

    internal static bool IsNcName(string s)
    {
        if (s.Length == 0) return false;
        try { System.Xml.XmlConvert.VerifyNCName(s); return true; }
        catch (System.Xml.XmlException) { return false; }
    }

    // ---------------------------------------------------------------- regex-group

    private static ISequence RegexGroup(DynamicContext c, ISequence arg)
    {
        if (arg.Count != 1) throw TypeError("regex-group", "requires a single xs:integer argument");
        var v = Atomics.AtomizeItem(arg[0]);
        if (v is XsUntypedAtomic) v = Atomics.Cast(v, XsType.Integer);
        if (v is not XsInteger n) throw TypeError("regex-group", "requires an xs:integer argument");
        if (!c.TryGetVariable(RegexGroupHolder.VariableName, out var seq) || seq is not RegexGroupHolder { Match: { } m })
            return XsString.Empty;
        if (n.Value < 0 || n.Value >= m.Groups.Count) return XsString.Empty;
        var g = m.Groups[(int)n.Value];
        return g.Success ? XsString.Of(g.Value) : XsString.Empty;
    }
}
