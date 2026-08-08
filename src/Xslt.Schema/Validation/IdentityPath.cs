using Xslt.XPath.Xdm;

namespace Xslt.Schema.Validation;

/// <summary>
/// The restricted XPath of identity constraints (XSD Part 1, 3.11.6): selector <c>Path ('|' Path)*</c>, field the same with a final attribute step, steps
/// <c>.</c>, <c>name</c>, <c>prefix:name</c>, <c>*</c>, <c>prefix:*</c>, <c>child::</c>, <c>@name</c>, <c>attribute::name</c>, descendant steps through <c>.//</c> (and <c>//</c> inside a path).
/// Unprefixed names have no namespace. Matching works on the stack of element names from the context node, so it runs while the document streams past.
/// </summary>
internal sealed class IdentityPath
{
    private readonly Alternative[] _alternatives;
    private IdentityPath(Alternative[] a) => _alternatives = a;

    private readonly record struct NameTest(bool AnyNamespace, bool AnyLocal, string Namespace, string Local)
    {
        public bool Matches(QName n) => (AnyNamespace || n.Namespace == Namespace) && (AnyLocal || n.Local == Local);
    }

    private sealed record Step(bool AnyDepth, NameTest Test);

    private sealed record Alternative(Step[] Steps, NameTest? Attribute);

    public bool HasAttributeAlternatives => _alternatives.Any(a => a.Attribute != null);
    public bool HasElementAlternatives => _alternatives.Any(a => a.Attribute == null);

    /// <summary>True when an element alternative selects the element that ends the name range <paramref name="names"/>[<paramref name="start"/>..<paramref name="end"/>) (the names below the context node).</summary>
    public bool MatchesElement(IReadOnlyList<QName> names, int start, int end)
    {
        foreach (var a in _alternatives)
            if (a.Attribute == null && Match(a.Steps, 0, names, start, end)) return true;
        return false;
    }

    /// <summary>True when an attribute alternative selects attribute <paramref name="attribute"/> of the element that ends the name range.</summary>
    public bool MatchesAttribute(IReadOnlyList<QName> names, int start, int end, QName attribute)
    {
        foreach (var a in _alternatives)
            if (a.Attribute is { } t && t.Matches(attribute) && Match(a.Steps, 0, names, start, end)) return true;
        return false;
    }

    private static bool Match(Step[] steps, int si, IReadOnlyList<QName> names, int ni, int end)
    {
        if (si == steps.Length) return ni == end;
        var step = steps[si];
        if (!step.AnyDepth) return ni < end && step.Test.Matches(names[ni]) && Match(steps, si + 1, names, ni + 1, end);
        for (int k = ni; k < end; k++)
            if (step.Test.Matches(names[k]) && Match(steps, si + 1, names, k + 1, end)) return true;
        return false;
    }

    /// <summary>Parses a selector (<paramref name="allowAttribute"/> false) or a field. On failure returns null and sets <paramref name="error"/>.</summary>
    public static IdentityPath? TryParse(string text, IReadOnlyDictionary<string, string> namespaces, bool allowAttribute, out string error)
    {
        error = "";
        var alts = new List<Alternative>();
        foreach (var raw in text.Split('|'))
        {
            if (!TryParseAlternative(raw.Trim(), namespaces, allowAttribute, alts, out error)) return null;
        }
        return new IdentityPath([.. alts]);
    }

    private static bool TryParseAlternative(string s, IReadOnlyDictionary<string, string> ns, bool allowAttribute, List<Alternative> into, out string error)
    {
        error = "";
        if (s.Length == 0) { error = "empty path"; return false; }
        var steps = new List<Step>();
        NameTest? attribute = null;
        bool attributeAnyDepth = false;
        bool anyDepth = false;
        int pos = 0;
        if (s.StartsWith(".//", StringComparison.Ordinal)) { anyDepth = true; pos = 3; }
        else if (s.StartsWith("//", StringComparison.Ordinal)) { anyDepth = true; pos = 2; }
        while (true)
        {
            int j = pos;
            while (j < s.Length && s[j] != '/') j++;
            string seg = s[pos..j].Trim();
            pos = j;
            if (attribute != null) { error = "an attribute step must be the last step"; return false; }
            if (seg.Length == 0) { error = "missing step"; return false; }
            if (seg != ".")
            {
                bool isAttr = false;
                if (seg.StartsWith('@')) { isAttr = true; seg = seg[1..].Trim(); }
                else if (seg.StartsWith("attribute::", StringComparison.Ordinal)) { isAttr = true; seg = seg["attribute::".Length..].Trim(); }
                else if (seg.StartsWith("child::", StringComparison.Ordinal)) seg = seg["child::".Length..].Trim();
                if (!TryName(seg, ns, out var test, out error)) return false;
                if (isAttr)
                {
                    if (!allowAttribute) { error = "a selector cannot select attributes"; return false; }
                    attribute = test; attributeAnyDepth = anyDepth;
                }
                else steps.Add(new Step(anyDepth, test));
                anyDepth = false;
            }
            if (pos >= s.Length) break;
            pos++; // '/'
            if (pos < s.Length && s[pos] == '/') { anyDepth = true; pos++; }
            if (pos >= s.Length) { error = "trailing '/'"; return false; }
        }
        if (attribute != null && attributeAnyDepth)
        {
            // x//@a: the attribute of the context element itself or of any descendant element
            into.Add(new Alternative([.. steps], attribute));
            steps.Add(new Step(true, new NameTest(true, true, "", "")));
        }
        into.Add(new Alternative([.. steps], attribute));
        return true;
    }

    private static bool TryName(string seg, IReadOnlyDictionary<string, string> ns, out NameTest test, out string error)
    {
        error = ""; test = default;
        if (seg == "*") { test = new NameTest(true, true, "", ""); return true; }
        int c = seg.IndexOf(':');
        if (c < 0)
        {
            if (!IsNcName(seg)) { error = $"'{seg}' is not a valid name test"; return false; }
            test = new NameTest(false, false, "", seg); return true;
        }
        string prefix = seg[..c], local = seg[(c + 1)..];
        if (!IsNcName(prefix) || (local != "*" && !IsNcName(local))) { error = $"'{seg}' is not a valid name test"; return false; }
        if (!ns.TryGetValue(prefix, out var uri)) { error = $"namespace prefix '{prefix}' is not bound"; return false; }
        test = local == "*" ? new NameTest(false, true, uri, "") : new NameTest(false, false, uri, local);
        return true;
    }

    private static bool IsNcName(string s)
    {
        if (s.Length == 0 || !(char.IsLetter(s[0]) || s[0] == '_')) return false;
        foreach (char ch in s) if (!(char.IsLetterOrDigit(ch) || ch is '_' or '-' or '.')) return false;
        return true;
    }
}
