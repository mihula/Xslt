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

    /// <summary>Redacts <paramref name="text"/>; <paramref name="roots"/> are directories (with or without trailing separator) to hide wherever they occur.</summary>
    public static string Redact(string text, IEnumerable<string>? roots = null)
    {
        if (text.Length == 0) return text;
        var result = text;
        if (roots != null)
            foreach (var root in roots)
            {
                string trimmed = root.TrimEnd('/', '\\');
                if (trimmed.Length < 2) continue;
                foreach (var form in Spellings(trimmed))
                    result = result.Replace(form + "\\", Marker + "/", StringComparison.OrdinalIgnoreCase)
                                   .Replace(form + "/", Marker + "/", StringComparison.OrdinalIgnoreCase);
            }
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
