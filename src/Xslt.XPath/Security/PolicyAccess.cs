using System.Text;

using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Security;

/// <summary>
/// The security state of one evaluation (SEC8): the policy plus the caches of the documents and texts the built-in loaders read under it. It lives in a side table
/// of <see cref="DynamicContext"/> (no field, so contexts without a policy do not grow) and is shared by the copies of the context, so the caches are per run:
/// a new state, and with it an empty cache, starts whenever a host sets <see cref="DynamicContext.Security"/>. Nothing is static, so nothing leaks between runs or tenants.
/// </summary>
internal class SecurityState(SecurityPolicy policy, bool carry, bool xsltRun = false)
{
    /// <summary>True for the state an XSLT run attaches (the run applies the policy in its own loaders; <c>doc-available</c> keeps answering false for a denied document there).</summary>
    public bool XsltRun { get; } = xsltRun;
    public SecurityPolicy Policy { get; } = policy;
    /// <summary>SEC9: the execution budget of the XSLT run that owns this state, ticked by the evaluator at function-call and path-step boundaries; null without a limit.</summary>
    public ExecutionBudget? Budget { get; init; }
    /// <summary>True when copies of the context keep this state (set by the host: access rules must hold in every copy); the XSLT run sets it only for limits (see <see cref="SecurityLimits.HasEvaluationLimits"/>).</summary>
    public bool Carry { get; } = carry;
    public Dictionary<string, INode>? Documents { get; set; }
    public Dictionary<(string Uri, string Encoding), string>? Texts { get; set; }
}

/// <summary>
/// The state of an evaluation whose readable roots are fixed by its host and not by the static base URI of the expression that reads: an XQuery run (the base URI the host gave
/// the compiler; a <c>declare base-uri</c> of the query does not move the roots), a static expression of a stylesheet (the module, not an <c>xml:base</c>), and anything that runs
/// inside another run (the roots of that run). A subclass, so that the state of an XSLT run does not grow; the scope is built on the first read.
/// </summary>
internal sealed class RootedSecurityState(SecurityPolicy policy, string? rootBaseUri, AccessScope? inherited) : SecurityState(policy, carry: true)
{
    private AccessScope? _scope = inherited?.Under(policy);
    public AccessScope Scope => _scope ??= new AccessScope(Policy, [rootBaseUri]);
}

/// <summary>
/// How <c>fn:doc</c>, <c>fn:doc-available</c>, <c>fn:unparsed-text*</c> and <c>fn:json-doc</c> reach the file system and the network in XPath-only and XQuery use.
/// With a policy on the context (<see cref="DynamicContext.Security"/>) every read goes through <see cref="AccessScope"/>; a host <c>DocumentResolver</c> or
/// <c>UnparsedTextResolver</c> stays trusted and is asked first.
/// </summary>
internal static class PolicyAccess
{
    /// <summary>
    /// THE SWITCH (SEC10 flips it). False: a context without a policy keeps the behaviour before SEC8 (<c>doc()</c> and <c>json-doc()</c> read any local file; <c>unparsed-text*</c> need a resolver).
    /// True: such a context is treated as if it carried <see cref="SecurityPolicy.Legacy"/>: local files only below the directory of the static base URI, no network, XSEC0001 otherwise.
    /// </summary>
    internal static readonly bool PolicyRequiredWithoutHost = false;

    /// <summary>The policy in force: the context's, else <see cref="SecurityPolicy.Legacy"/> when <see cref="PolicyRequiredWithoutHost"/>, else null (legacy behaviour).</summary>
    public static SecurityPolicy? Effective(DynamicContext c) => c.SecurityState?.Policy ?? (PolicyRequiredWithoutHost ? SecurityPolicy.Legacy : null);

    private static SecurityState StateFor(DynamicContext c, SecurityPolicy policy) => c.SecurityState ?? c.EnsureSecurityState(policy);

    /// <summary>
    /// The access scope of a read in the context <paramref name="c"/> under <paramref name="policy"/>: the roots its host fixed (<see cref="RootedSecurityState"/>), else the directory of
    /// the static base URI. The second form is for XPath expressions a host evaluates itself: there the static base URI is the host's, an XPath expression cannot change it.
    /// </summary>
    internal static AccessScope ScopeFor(DynamicContext c, SecurityPolicy policy) =>
        c.SecurityState is RootedSecurityState rooted ? rooted.Scope.Under(policy) : new(policy, [c.Static.BaseUri]);

    /// <summary>Loads (or returns the cached) document <paramref name="abs"/> under <paramref name="policy"/>; XSEC0001 when denied, FODC0002 when it cannot be loaded.</summary>
    public static INode LoadDocument(DynamicContext c, SecurityPolicy policy, string abs)
    {
        var state = StateFor(c, policy);
        if (state.Documents != null && state.Documents.TryGetValue(abs, out var hit)) return hit;
        var doc = DefaultDocumentLoader.Load(abs, ScopeFor(c, policy));
        (state.Documents ??= [])[abs] = doc;
        return doc;
    }

    /// <summary>
    /// Reads the text resource <paramref name="uri"/> under the policy of the context (UTF-8 unless a byte order mark or <paramref name="encodingName"/> says otherwise). Returns false when
    /// there is no policy (the caller keeps its legacy behaviour). FOUT1170 when it cannot be read, FOUT1190 for decoding errors and unsupported encodings, XSEC0001 when denied.
    /// </summary>
    public static bool TryReadText(DynamicContext c, string uri, string? encodingName, string fn, bool xmlCharsOnly, out string text)
    {
        text = "";
        if (Effective(c) is not { } policy) return false;
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var u)) throw new XPathException("FOUT1170", ScopeFor(c, policy).Redact($"{fn}: invalid URI '{uri}'"));
        Encoding? encoding = null;
        if (encodingName != null)
        {
            try { encoding = Encoding.GetEncoding(encodingName.Trim(), EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback); }
            catch (ArgumentException) { throw new XPathException("FOUT1190", $"{fn}: unsupported encoding '{encodingName}'"); }
        }
        var state = StateFor(c, policy);
        var key = (u.AbsoluteUri, encodingName ?? "");
        if (state.Texts != null && state.Texts.TryGetValue(key, out var cached)) { text = cached; return true; }
        var scope = ScopeFor(c, policy);
        try
        {
            using var stream = scope.Open(u) ?? throw new XPathException("FOUT1170", scope.Redact($"{fn}: cannot retrieve '{uri}'"));
            var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            text = Decode(bytes.ToArray(), encoding);
        }
        catch (AccessDeniedException e) { throw new XPathException("XSEC0001", scope.Redact($"{fn}: access denied: {e.Message}")); }
        catch (DecoderFallbackException) { throw new XPathException("FOUT1190", scope.Redact($"{fn}: '{uri}' cannot be decoded")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            if (AccessDenial.Find(e) is { } denied) throw new XPathException("XSEC0001", scope.Redact($"{fn}: access denied: {denied.Message}"));
            throw new XPathException("FOUT1170", scope.Redact($"{fn}: cannot read '{uri}': {e.Message}"));
        }
        if (text.Length > 0 && text[0] == '﻿') text = text[1..];
        if (xmlCharsOnly && !AllXmlChars(text)) throw new XPathException("FOUT1190", scope.Redact($"{fn}: '{uri}' contains characters that are not valid in XML"));
        (state.Texts ??= [])[key] = text;
        return true;
    }

    private static bool AllXmlChars(string s)
    {
        for (int i = 0; i < s.Length; i++)
        {
            char ch = s[i];
            if (ch is '\t' or '\n' or '\r' || (ch >= 0x20 && ch <= 0xD7FF) || (ch >= 0xE000 && ch <= 0xFFFD)) continue;
            if (char.IsHighSurrogate(ch) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { i++; continue; }
            return false;
        }
        return true;
    }

    private static string Decode(byte[] bytes, Encoding? encoding)
    {
        if (encoding == null)
        {
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF) encoding = new UnicodeEncoding(true, true, true);
            else if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) encoding = new UnicodeEncoding(false, true, true);
            else encoding = new UTF8Encoding(false, true);
        }
        return encoding.GetString(bytes);
    }
}
