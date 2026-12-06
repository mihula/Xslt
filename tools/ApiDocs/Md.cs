using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ApiDocs;

/// <summary>Where a documentation id lives inside the reference: a page file and an optional anchor.</summary>
internal sealed record Target(string File, string? Anchor);

/// <summary>Renders the XML documentation elements as Markdown; cref ids resolve to links inside the reference, the others to plain code.</summary>
internal sealed class Md
{
    readonly Dictionary<string, Target> links;
    /// <summary>The file being written; links to the same file carry the anchor only.</summary>
    public string CurrentFile = "";

    public Md(Dictionary<string, Target> links) { this.links = links; }

    // ---- text helpers ----

    static readonly Regex Ws = new(@"\s+", RegexOptions.Compiled);

    public static string Escape(string s)
    {
        var sb = new StringBuilder(s.Length + 8);
        foreach (char c in s)
        {
            if (c is '\\' or '`' or '*' or '_' or '[' or ']' or '<' or '>' or '|') sb.Append('\\');
            sb.Append(c);
        }
        return sb.ToString();
    }

    public static string Code(string s)
    {
        s = Ws.Replace(s, " ").Trim();
        if (s.Length == 0) return "";
        if (!s.Contains('`')) return "`" + s + "`";
        string fence = s.Contains("``") ? "```" : "``";
        return fence + " " + s + " " + fence;
    }

    static readonly Regex Qualified = new(@"[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)+", RegexOptions.Compiled);
    static readonly Regex Arity = new(@"`+\d+", RegexOptions.Compiled);

    /// <summary>A short display text for a cref id: the simple name, "Type.Member", "Type.Method()".</summary>
    public static string Display(string cref)
    {
        int colon = cref.IndexOf(':');
        char kind = colon > 0 ? cref[0] : '!';
        string id = colon >= 0 ? cref[(colon + 1)..] : cref;
        bool method = kind == 'M';
        int paren = id.IndexOf('(');
        string args = "";
        if (paren >= 0)
        {
            int close = id.LastIndexOf(')');
            args = ParamDisplay(id[(paren + 1)..(close > paren ? close : id.Length)]);
            id = id[..paren];
        }
        id = id.Replace("#ctor", "ctor").Replace("#cctor", "cctor");
        id = id.Replace('{', '<').Replace('}', '>');
        id = Arity.Replace(id, "");
        if (kind == 'T')
        {
            string s = Qualified.Replace(id, m => m.Value[(m.Value.LastIndexOf('.') + 1)..]);
            return s;
        }
        // member: keep the last two segments (Type.Member)
        var parts = id.Split('.');
        string disp = parts.Length >= 2 ? parts[^2] + "." + parts[^1] : id;
        if (parts.Length >= 2 && parts[^1] == "ctor") disp = parts[^2] + "(" + args + ")";
        else if (method) disp += "(" + args + ")";
        return disp;
    }

    /// <summary>The parameter types of a cref id as short C# names: "System.Uri,System.Collections.Generic.List{System.String}" becomes "Uri, List&lt;String&gt;".</summary>
    static string ParamDisplay(string ids)
    {
        ids = ids.Replace('{', '<').Replace('}', '>');
        var parts = new List<string>();
        int depth = 0, start = 0;
        for (int i = 0; i < ids.Length; i++)
        {
            if (ids[i] == '<') depth++;
            else if (ids[i] == '>') depth--;
            else if (ids[i] == ',' && depth == 0) { parts.Add(ids[start..i]); start = i + 1; }
        }
        if (ids.Length > 0) parts.Add(ids[start..]);
        return string.Join(", ", parts.Select(p =>
        {
            string s = p.Trim();
            if (Regex.IsMatch(s, @"^`+\d+$")) return "T";
            s = Qualified.Replace(s, m => m.Value[(m.Value.LastIndexOf('.') + 1)..]);
            return s.Replace("@", "").Replace(",", ", ");
        }));
    }

    string Link(string text, Target t) =>
        "[" + text + "](" + (t.File == CurrentFile ? "" : t.File) + (t.Anchor != null ? "#" + t.Anchor : "") + ")";

    /// <summary>Markdown for a cref: a link into the reference, a link to the Microsoft documentation for a System type, or plain code.</summary>
    public string Cref(string cref, string? text = null)
    {
        string shown = text != null ? Code(text) : Code(Display(cref));
        if (links.TryGetValue(cref, out var t))
        {
            // The link text is code, the link is around it.
            return Link(shown, t);
        }
        if (cref.StartsWith("T:System.", StringComparison.Ordinal) || cref.StartsWith("T:Microsoft.", StringComparison.Ordinal))
        {
            string name = cref[2..];
            if (name.Contains('{') || name.Contains('[')) return shown;
            string url = "https://learn.microsoft.com/dotnet/api/" + name.ToLowerInvariant().Replace('`', '-');
            return "[" + shown + "](" + url + ")";
        }
        // A member of a reference type whose own page exists: link the page.
        if (cref.Length > 2 && cref[1] == ':' && cref[0] != 'T')
        {
            string id = cref[2..];
            int paren = id.IndexOf('(');
            if (paren >= 0) id = id[..paren];
            int dot = id.LastIndexOf('.');
            if (dot > 0 && links.TryGetValue("T:" + id[..dot], out var tt)) return Link(shown, new Target(tt.File, null));
        }
        return shown;
    }

    // ---- inline ----

    public string Inline(XElement parent) => Ws.Replace(InlineNodes(parent.Nodes()), " ").Trim();

    string InlineNodes(IEnumerable<XNode> nodes)
    {
        var sb = new StringBuilder();
        foreach (var n in nodes) InlineNode(n, sb);
        return sb.ToString();
    }

    void InlineNode(XNode n, StringBuilder sb)
    {
        switch (n)
        {
            case XText t:
                sb.Append(Escape(Ws.Replace(t.Value, " ")));
                break;
            case XElement e:
                switch (e.Name.LocalName)
                {
                    case "c":
                    case "tt":
                        sb.Append(Code(e.Value));
                        break;
                    case "see":
                    case "seealso":
                        sb.Append(See(e));
                        break;
                    case "paramref":
                    case "typeparamref":
                        sb.Append(Code((string?)e.Attribute("name") ?? ""));
                        break;
                    case "br":
                        sb.Append("<br>");
                        break;
                    case "b":
                    case "strong":
                        sb.Append("**").Append(Ws.Replace(InlineNodes(e.Nodes()), " ").Trim()).Append("**");
                        break;
                    case "i":
                    case "em":
                        sb.Append('*').Append(Ws.Replace(InlineNodes(e.Nodes()), " ").Trim()).Append('*');
                        break;
                    case "inheritdoc":
                        break;
                    default:
                        foreach (var c in e.Nodes()) InlineNode(c, sb);
                        break;
                }
                break;
        }
    }

    string See(XElement e)
    {
        string? cref = (string?)e.Attribute("cref");
        string? lang = (string?)e.Attribute("langword");
        string? href = (string?)e.Attribute("href");
        string content = e.Nodes().Any() ? Ws.Replace(e.Value, " ").Trim() : "";
        if (lang != null) return Code(lang);
        if (href != null) return "[" + Escape(content.Length > 0 ? content : href) + "](" + href + ")";
        if (cref != null) return Cref(cref, content.Length > 0 ? content : null);
        return Code(content);
    }

    // ---- blocks ----

    /// <summary>The element's content as Markdown blocks (paragraphs, fenced code, lists) separated by blank lines.</summary>
    public string Blocks(XElement parent)
    {
        var blocks = new List<string>();
        var buf = new StringBuilder();
        void Flush()
        {
            string s = Ws.Replace(buf.ToString(), " ").Trim();
            if (s.Length > 0) blocks.Add(s);
            buf.Clear();
        }
        foreach (var n in parent.Nodes())
        {
            if (n is XElement e)
            {
                switch (e.Name.LocalName)
                {
                    case "para":
                        Flush();
                        var inner = Blocks(e);
                        if (inner.Length > 0) blocks.Add(inner);
                        continue;
                    case "code":
                        Flush();
                        blocks.Add(Fence(e.Value));
                        continue;
                    case "list":
                        Flush();
                        blocks.Add(List(e));
                        continue;
                    case "remarks":
                    case "example":
                    case "summary":
                    case "returns":
                    case "value":
                        Flush();
                        var inn = Blocks(e);
                        if (inn.Length > 0) blocks.Add(inn);
                        continue;
                    case "inheritdoc":
                        continue;
                }
            }
            InlineNode(n, buf);
        }
        Flush();
        return string.Join("\n\n", blocks);
    }

    static string Fence(string code)
    {
        var lines = code.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(l => l.TrimEnd()).ToList();
        while (lines.Count > 0 && lines[0].Length == 0) lines.RemoveAt(0);
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        int indent = lines.Where(l => l.Length > 0).Select(l => l.Length - l.TrimStart().Length).DefaultIfEmpty(0).Min();
        string body = string.Join("\n", lines.Select(l => l.Length >= indent ? l[indent..] : l));
        string fence = "```";
        while (body.Contains(fence)) fence += "`";
        return fence + "\n" + body + "\n" + fence;
    }

    string List(XElement list)
    {
        bool numbered = (string?)list.Attribute("type") == "number";
        var sb = new StringBuilder();
        int i = 1;
        foreach (var item in list.Elements("item"))
        {
            var term = item.Element("term");
            var desc = item.Element("description");
            string text;
            if (term != null && desc != null) text = "**" + Inline(term) + "**: " + Inline(desc);
            else if (desc != null) text = Inline(desc);
            else if (term != null) text = Inline(term);
            else text = Inline(item);
            if (sb.Length > 0) sb.Append('\n');
            sb.Append(numbered ? (i++) + ". " : "- ").Append(text);
        }
        return sb.ToString();
    }

    /// <summary>The first sentence of the element as one line of inline Markdown (for index tables).</summary>
    public string FirstSentence(XElement? e)
    {
        if (e == null) return "";
        string s = Inline(e).Replace("<br>", " ");
        int depthCode = 0, depthLink = 0;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '`') depthCode ^= 1;
            else if (depthCode == 0 && c == '[') depthLink++;
            else if (depthCode == 0 && c == ']') depthLink--;
            else if (depthCode == 0 && depthLink <= 0 && c == '.' && (i + 1 == s.Length || s[i + 1] == ' ') && i > 0 && !IsAbbreviation(s, i))
                return s[..(i + 1)];
        }
        return s;
    }

    static bool IsAbbreviation(string s, int dot)
    {
        // "e.g." and "i.e." do not end a sentence.
        return dot >= 3 && (s[(dot - 3)..(dot + 1)] is "e.g." or "i.e.");
    }

    static readonly Regex BarNotEscaped = new(@"(?<!\\)\|", RegexOptions.Compiled);

    public static string Cell(string s) => BarNotEscaped.Replace(s, "\\|").Replace("\n", " ");
}
