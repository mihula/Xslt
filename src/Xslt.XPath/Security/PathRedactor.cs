using System.Text.RegularExpressions;

namespace Xslt.XPath.Security;

/// <summary>
/// SEC9: removes absolute host paths from texts that leave the engine (error messages, xsl:message text) when <see cref="SecurityRedaction.RedactPaths"/> is set.
/// A <c>file:</c> URI, a Windows drive path and a UNC path are replaced by <c>[redacted]/name</c> (the last segment is kept so the message stays useful); a directory the
/// policy was bound to (the roots of an <see cref="AccessScope"/>) is replaced by <c>[redacted]/</c> wherever it appears, which also covers Unix paths without guessing
/// at every slash-separated string (XPath expressions look the same). Best effort, text based: a path with spaces is cut at the first space.
/// Nothing runs unless the policy asks for it.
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
        var result = Absolute.Replace(text, m =>
        {
            string v = m.Value;
            int end = v.Length;
            while (end > 0 && v[end - 1] is '.' or ',' or ';' or ':' or ')' or ']') end--;   // sentence punctuation is not part of the path
            string path = v[..end];
            int cut = Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\'));
            string name = cut >= 0 && cut < path.Length - 1 ? path[(cut + 1)..] : "";
            return Marker + "/" + name + v[end..];
        });
        if (roots != null)
            foreach (var root in roots)
            {
                string trimmed = root.TrimEnd('/', '\\');
                if (trimmed.Length < 2) continue;
                result = result.Replace(trimmed + "\\", Marker + "/", StringComparison.OrdinalIgnoreCase)
                               .Replace(trimmed + "/", Marker + "/", StringComparison.OrdinalIgnoreCase);
            }
        return result;
    }
}
