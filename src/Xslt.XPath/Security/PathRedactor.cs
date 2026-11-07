using System.Text.RegularExpressions;

namespace Xslt.XPath.Security;

/// <summary>
/// SEC9: removes absolute host paths from texts that leave the engine (error messages, xsl:message text) when <see cref="SecurityRedaction.RedactPaths"/> is set.
/// A <c>file:</c> URI, a Windows drive path and a UNC path are replaced by <c>[redacted]/name</c> (the last segment is kept so the message stays useful); a directory the
/// policy was bound to (the roots of an <see cref="AccessScope"/>) is replaced by <c>[redacted]/</c> wherever it appears, which also covers Unix paths without guessing
/// at every slash-separated string (XPath expressions look the same). RT-12: the roots are replaced first, in every spelling a message can carry (as a <c>file:</c> URI with
/// escaped or unescaped characters, native, with forward slashes; case-insensitive), so a directory name with spaces does not leak after its first space.
/// Best effort, text based: a path that is not below a root is cut at its first space. Nothing runs unless the policy asks for it.
/// </summary>
internal static class PathRedactor
{
    /// <summary>The replacement of a redacted directory.</summary>
    public const string Marker = "[redacted]";

    private static readonly Regex Absolute = new(
        @"file:/{1,3}[^\s'""<>]*|(?<![A-Za-z0-9])[A-Za-z]:[\\/][^\s'""<>|*?]*|\\\\[^\s'""<>|*?\\]+\\[^\s'""<>|*?]*",
        RegexOptions.CultureInvariant);

    // A bare POSIX absolute path is redacted only where the text says it is a path: after a marker word ("file", "path", "directory", "open", "read", "find",
    // "retrieve", "load", "access", "denied", ...) and at most a few filler words and quotes. Anything else with slashes in it is an XPath, a QName or a division and
    // stays (the roots of the policy and the paths of the exception are handled separately and replace wherever they occur). The path is atomic and must end at
    // a boundary: "/doc/item[1]", "/a/b(", "/a/@id", "/a/b::c" are expressions, not paths. One segment ("/etc") counts only when it is quoted.
    private static readonly Regex Posix = new(
        @"(?<pre>\b(?:file|files|path|directory|folder|dir|uri|open|opening|read|reading|find|retrieve|load|loading|access|denied|exist|exists|resolve)\b(?:[\s:'""]|\b(?:a|the|to|at|of|from|file|path|directory|part)\b)*)(?<p>(?>(?:/[A-Za-z0-9._~%+\-]+)+)/?)(?!::|[\w\[(@=$*|/])",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeSpan.FromSeconds(2));

    /// <summary>The paths an exception names (<see cref="FileNotFoundException.FileName"/>, <see cref="FileLoadException.FileName"/>, <see cref="System.Xml.XmlException.SourceUri"/>), to be redacted wherever they occur in a text built from it.</summary>
    public static IEnumerable<string> PathsOf(Exception? e)
    {
        for (; e != null; e = e.InnerException)
        {
            string? name = e switch { FileNotFoundException f => f.FileName, FileLoadException l => l.FileName, System.Xml.XmlException x => x.SourceUri, _ => null };
            if (!string.IsNullOrEmpty(name)) yield return name;
        }
    }

    /// <summary>Redacts <paramref name="text"/>; <paramref name="roots"/> are directories (with or without trailing separator) to hide wherever they occur, <paramref name="hostPaths"/> are complete paths or URIs (for example the ones <see cref="PathsOf"/> finds) to hide wherever they occur.</summary>
    public static string Redact(string text, IEnumerable<string>? roots = null, IEnumerable<string>? hostPaths = null)
    {
        if (text.Length == 0) return text;
        var result = text;
        if (hostPaths != null)
            foreach (var path in hostPaths)
            {
                if (path.Length < 2) continue;
                foreach (var form in Spellings(path.TrimEnd('/', '\\')))
                {
                    int cut = Math.Max(form.LastIndexOf('/'), form.LastIndexOf('\\'));
                    string name = cut >= 0 && cut < form.Length - 1 ? form[(cut + 1)..] : "";
                    result = result.Replace(form, Marker + "/" + name, PathGuard.Comparison);
                }
            }
        if (roots != null)
            foreach (var root in roots)
            {
                string trimmed = root.TrimEnd('/', '\\');
                if (trimmed.Length < 2) continue;
                foreach (var form in Spellings(trimmed))
                    result = result.Replace(form + "\\", Marker + "/", PathGuard.Comparison)
                                   .Replace(form + "/", Marker + "/", PathGuard.Comparison);
            }
        result = Posix.Replace(result, m =>
        {
            string path = m.Groups["p"].Value;
            string pre = m.Groups["pre"].Value;
            bool quoted = pre.Length > 0 && pre[^1] is '\'' or '"';
            if (!quoted && path.TrimEnd('/').LastIndexOf('/') == 0) return m.Value;   // one unquoted segment: too likely an XPath step
            int end = path.Length;
            while (end > 0 && path[end - 1] is '.' or ',' or ';') end--;
            string kept = path[..end];
            int cut = kept.LastIndexOf('/');
            string name = cut >= 0 && cut < kept.Length - 1 ? kept[(cut + 1)..] : "";
            return pre + Marker + "/" + name + path[end..];
        });
        return Absolute.Replace(result, m =>
        {
            string v = m.Value;
            int end = v.Length;
            while (end > 0 && v[end - 1] is '.' or ',' or ';' or ':' or ')' or ']') end--;   // sentence punctuation is not part of the path
            string path = v[..end];
            int cut = Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\'));
            string name = cut >= 0 && cut < path.Length - 1 ? path[(cut + 1)..] : "";
            return Marker + "/" + name + v[end..];
        });
    }

    /// <summary>The ways a directory (given without trailing separator) can appear in a text: as a file URI (escaped, unescaped; they contain the others as a tail, so they come first), as given, with forward slashes.</summary>
    private static IEnumerable<string> Spellings(string root)
    {
        string? escaped = null;
        try
        {
            if (Path.IsPathRooted(root) && !root.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                escaped = new Uri(root + Path.DirectorySeparatorChar).AbsoluteUri.TrimEnd('/');
            else if (Uri.TryCreate(root, UriKind.Absolute, out var u) && u.IsFile) escaped = u.AbsoluteUri.TrimEnd('/');
        }
        catch (UriFormatException) { /* not expressible as a URI */ }
        if (escaped != null)
        {
            yield return escaped;
            string unescaped = Uri.UnescapeDataString(escaped);
            if (unescaped != escaped) yield return unescaped;
        }
        yield return root;
        string forward = root.Replace('\\', '/');
        if (forward != root) yield return forward;
    }
}
