using Xslt.XPath.Parsing;
using Xslt.XPath.Security;
using Xslt.XPath;

namespace Xslt.XQuery;

/// <summary>The text of one query module and where it came from (its location is the base URI for its own relative location hints and its identity in the module cache).</summary>
public sealed class XQueryModuleSource(string text, string? location)
{
    /// <summary>The module text.</summary>
    public string Text { get; } = text ?? throw new ArgumentNullException(nameof(text));

    /// <summary>The absolute URI the text was read from, or null when the host has none.</summary>
    public string? Location { get; } = location;
}

/// <summary>
/// Finds the modules of an <c>import module</c> declaration (package XQ6). The resolver a host sets on <see cref="XQueryCompiler.ModuleResolver"/> is trusted:
/// it is not subject to the security policy (like <c>DocumentResolver</c>), and it decides what the location hints mean.
/// </summary>
public interface IModuleResolver
{
    /// <summary>
    /// Returns the modules for the target namespace <paramref name="namespaceUri"/> and the location hints exactly as written in the import (possibly relative,
    /// to be resolved against <paramref name="baseUri"/>, the static base URI of the importing module). An empty list means "not found" (XQST0059).
    /// May throw <see cref="XPathStaticException"/> to report another static error.
    /// </summary>
    IReadOnlyList<XQueryModuleSource> Resolve(string namespaceUri, IReadOnlyList<string> locationHints, string? baseUri);
}

/// <summary>A resolver over registered texts: by target namespace and, when the import has location hints, by the location the module was registered under.</summary>
public sealed class InMemoryModuleResolver : IModuleResolver
{
    private readonly List<(string Namespace, string? Location, XQueryModuleSource Source)> _modules = [];

    /// <summary>Registers <paramref name="text"/> as a module of <paramref name="namespaceUri"/>; <paramref name="location"/> (an absolute URI) is matched against location hints and becomes the module's base URI.</summary>
    public InMemoryModuleResolver Add(string namespaceUri, string text, string? location = null)
    {
        _modules.Add((namespaceUri, location, new XQueryModuleSource(text, location)));
        return this;
    }

    /// <inheritdoc />
    public IReadOnlyList<XQueryModuleSource> Resolve(string namespaceUri, IReadOnlyList<string> locationHints, string? baseUri)
    {
        var forNamespace = _modules.Where(m => m.Namespace == namespaceUri).ToList();
        if (locationHints.Count == 0) return forNamespace.Select(m => m.Source).ToList();
        var result = new List<XQueryModuleSource>();
        foreach (var hint in locationHints)
        {
            string abs = FileModuleResolver.Absolute(hint, baseUri) ?? hint;
            foreach (var m in forNamespace)
                if (m.Location != null && (m.Location == hint || m.Location == abs) && !result.Contains(m.Source)) result.Add(m.Source);
        }
        // Hints that match no registered location: the registered modules of the namespace stand in (a hint is only a hint).
        return result.Count > 0 ? result : forNamespace.Select(m => m.Source).ToList();
    }
}

/// <summary>
/// The default loader: reads the location hints as files (and, if the policy enables it, http/https resources) through the <see cref="SecurityPolicy"/> of the
/// compiler, relative hints against the base URI of the importing module. Without hints nothing can be located. A denied access is <c>XSEC0001</c>
/// (non-catchable); a hint that cannot be read is skipped, and an import left with no module is XQST0059.
/// <para>What may be read is fixed when the resolver is made, never by the base URI of the importing module: a <c>declare base-uri</c> or a location hint only resolves relative hints.
/// The engine's own instances (a compiler or <c>fn:load-xquery-module</c> without a host resolver) read below the roots of the compilation or run (the base URI the host gave the
/// compiler, or the roots of the caller) and the directories of the policy. An instance a host creates itself reads below the directory of the base URI it was given (if any)
/// and the directories of the policy.</para>
/// </summary>
public sealed class FileModuleResolver : IModuleResolver
{
    private readonly AccessScope _scope;

    /// <summary>A resolver that reads only what the policy itself allows (its <c>Read.BaseDirectories</c>; everything with unrestricted file access).</summary>
    public FileModuleResolver(SecurityPolicy policy) : this(policy, (AccessScope?)null) { }

    /// <summary>A resolver that may also read below the directory of <paramref name="baseUri"/> (a location the host trusts, typically the URI of the main module).</summary>
    public FileModuleResolver(SecurityPolicy policy, string? baseUri) : this(policy, new AccessScope(policy ?? throw new ArgumentNullException(nameof(policy)), [baseUri])) { }

    /// <summary>The resolver of one compilation or run: every hint is read under <paramref name="scope"/> (roots that no location hint and no declared base URI can move); null: the policy's own directories.</summary>
    internal FileModuleResolver(SecurityPolicy policy, AccessScope? scope) =>
        _scope = scope ?? new AccessScope(policy ?? throw new ArgumentNullException(nameof(policy)), []);

    /// <inheritdoc />
    public IReadOnlyList<XQueryModuleSource> Resolve(string namespaceUri, IReadOnlyList<string> locationHints, string? baseUri)
    {
        var result = new List<XQueryModuleSource>();
        var scope = _scope;
        foreach (var hint in locationHints)
        {
            if (Absolute(hint, baseUri) is not { } abs || !Uri.TryCreate(abs, UriKind.Absolute, out var uri)) continue;
            Stream? stream;
            try { stream = scope.Open(uri); }
            catch (AccessDeniedException e) { throw new XPathStaticException("XSEC0001", $"Access denied: importing the module '{namespaceUri}' from '{abs}': {e.Message}"); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (AccessDenial.Find(e) is { } denied) throw new XPathStaticException("XSEC0001", $"Access denied: {denied.Message}");
                continue;
            }
            if (stream == null) continue;
            using (stream)
            {
                using var reader = new StreamReader(stream, System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                result.Add(new XQueryModuleSource(reader.ReadToEnd(), uri.AbsoluteUri));
            }
        }
        return result;
    }

    internal static string? Absolute(string hint, string? baseUri)
    {
        if (Uri.TryCreate(hint, UriKind.Absolute, out var a) && a.Scheme.Length > 1) return a.AbsoluteUri;
        if (baseUri != null && Uri.TryCreate(baseUri, UriKind.Absolute, out var b) && Uri.TryCreate(b, hint, out var r)) return r.AbsoluteUri;
        return null;
    }
}
