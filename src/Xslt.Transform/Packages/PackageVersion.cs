using System.Globalization;

namespace Xslt.Transform.Packages;

/// <summary>A package version number (XSLT 3.0 section 3.6.1): integers and an optional NCName, ordered by the rules of the specification.</summary>
internal sealed class PackageVersion : IComparable<PackageVersion>
{
    /// <summary>The components with trailing zero integers removed (an integer is a <see cref="long"/>, a name a string).</summary>
    private readonly object[] _parts;

    public string Text { get; }

    private PackageVersion(string text, object[] parts) { Text = text; _parts = parts; }

    /// <summary>The version number a package has when it declares none.</summary>
    public static PackageVersion One { get; } = Parse("1")!;

    /// <summary>Parses <c>NumericPart ( "-" NamePart )?</c>; null when the text does not conform. Surrounding whitespace is ignored.</summary>
    public static PackageVersion? Parse(string text)
    {
        string t = text.Trim();
        if (t.Length == 0) return null;
        string numeric = t, name = "";
        int dash = t.IndexOf('-');
        bool hasName = false;
        if (dash >= 0) { numeric = t[..dash]; name = t[(dash + 1)..]; hasName = true; }
        var parts = new List<object>();
        foreach (var piece in numeric.Split('.'))
        {
            if (piece.Length == 0 || !piece.All(char.IsAsciiDigit) || !long.TryParse(piece, NumberStyles.None, CultureInfo.InvariantCulture, out long n)) return null;
            parts.Add(n);
        }
        // Trailing zero integers are dropped, also when a name follows them: 2.0-rc1 has the components 2 and rc1.
        while (parts.Count > 0 && parts[^1] is 0L) parts.RemoveAt(parts.Count - 1);
        if (hasName)
        {
            if (!IsNCName(name)) return null;
            parts.Add(name);
        }
        return new PackageVersion(t, parts.ToArray());
    }

    /// <summary>An NCName by the rules of XML 1.0 fifth edition (the name part of a version admits characters such as U+2FE8 that .NET's fourth edition check refuses).</summary>
    private static bool IsNCName(string name)
    {
        bool first = true;
        foreach (var rune in name.EnumerateRunes())
        {
            int c = rune.Value;
            bool start = c is >= 'A' and <= 'Z' or '_' or >= 'a' and <= 'z' or >= 0xC0 and <= 0xD6 or >= 0xD8 and <= 0xF6 or >= 0xF8 and <= 0x2FF or >= 0x370 and <= 0x37D
                or >= 0x37F and <= 0x1FFF or 0x200C or 0x200D or >= 0x2070 and <= 0x218F or >= 0x2C00 and <= 0x2FEF or >= 0x3001 and <= 0xD7FF
                or >= 0xF900 and <= 0xFDCF or >= 0xFDF0 and <= 0xFFFD or >= 0x10000 and <= 0xEFFFF;
            bool other = c is '-' or '.' or >= '0' and <= '9' or 0xB7 or >= 0x300 and <= 0x36F or >= 0x203F and <= 0x2040;
            if (!(start || (!first && other))) return false;
            first = false;
        }
        return !first;
    }

    public int CompareTo(PackageVersion? other)
    {
        if (other == null) return 1;
        int n = Math.Min(_parts.Length, other._parts.Length);
        for (int i = 0; i < n; i++)
        {
            int c = CompareComponent(_parts[i], other._parts[i]);
            if (c != 0) return c;
        }
        if (_parts.Length == other._parts.Length) return 0;
        // The longer version is greater when its next component is an integer, smaller when it is a name (2.0 > 2.0-rc1).
        return _parts.Length < other._parts.Length
            ? (other._parts[n] is long ? -1 : 1)
            : (_parts[n] is long ? 1 : -1);
    }

    private static int CompareComponent(object a, object b) => (a, b) switch
    {
        (long x, long y) => x.CompareTo(y),
        (string x, string y) => string.CompareOrdinal(x, y),
        (long, string) => 1,   // a name comes before an integer
        _ => -1,
    };

    /// <summary>True when the leading components of this version are those of <paramref name="prefix"/> (1.3.* matches 1.3, 1.3.5 and 1.3-beta).</summary>
    public bool StartsWith(PackageVersion prefix)
    {
        if (_parts.Length < prefix._parts.Length) return false;
        for (int i = 0; i < prefix._parts.Length; i++)
            if (CompareComponent(_parts[i], prefix._parts[i]) != 0) return false;
        return true;
    }

    /// <summary>This version cut to the first <paramref name="length"/> components (for the upper bound of a <c>to 5.*</c> range).</summary>
    private PackageVersion Truncate(int length) => _parts.Length <= length ? this : new PackageVersion(Text, _parts[..length]);

    public override string ToString() => Text;

    /// <summary>A version range as written in <c>xsl:use-package/@package-version</c>.</summary>
    public sealed class Range
    {
        private readonly List<Func<PackageVersion, bool>> _alternatives = [];

        public static Range? Parse(string? text)
        {
            if (text == null) return new Range { _alternatives = { _ => true } };
            string t = text.Trim();
            if (t == "*") return new Range { _alternatives = { _ => true } };
            var range = new Range();
            foreach (var piece in t.Split(','))
            {
                var alt = ParseOne(piece.Trim());
                if (alt == null) return null;
                range._alternatives.Add(alt);
            }
            return range._alternatives.Count == 0 ? null : range;
        }

        private static Func<PackageVersion, bool>? ParseOne(string s)
        {
            if (s.Length == 0) return null;
            if (s.StartsWith("to ", StringComparison.Ordinal))
            {
                var upper = Bound(s[3..].Trim());
                return upper == null ? null : v => upper.Value.Allows(v);
            }
            int to = s.IndexOf(" to ", StringComparison.Ordinal);
            if (to >= 0)
            {
                var from = PackageVersion.Parse(s[..to]);
                var upper = Bound(s[(to + 4)..].Trim());
                return from == null || upper == null ? null : v => v.CompareTo(from) >= 0 && upper.Value.Allows(v);
            }
            if (s.EndsWith(".*", StringComparison.Ordinal))
            {
                var prefix = PackageVersion.Parse(s[..^2]);
                return prefix == null ? null : v => v.StartsWith(prefix);
            }
            if (s.EndsWith('+'))
            {
                var from = PackageVersion.Parse(s[..^1]);
                return from == null ? null : v => v.CompareTo(from) >= 0;
            }
            // A bare version in a range matches that version only (and its equivalents, such as 1 and 1.0).
            var exact = PackageVersion.Parse(s);
            return exact == null ? null : v => v.CompareTo(exact) == 0;
        }

        private readonly record struct UpperBound(PackageVersion Version, bool Prefix)
        {
            public bool Allows(PackageVersion v) => Prefix ? v.Truncate(Version._parts.Length).CompareTo(Version) <= 0 : v.CompareTo(Version) <= 0;
        }

        private static UpperBound? Bound(string s)
        {
            bool prefix = s.EndsWith(".*", StringComparison.Ordinal);
            var v = PackageVersion.Parse(prefix ? s[..^2] : s);
            return v == null ? null : new UpperBound(v, prefix);
        }

        public bool Matches(PackageVersion v) => _alternatives.Any(a => a(v));
    }
}
