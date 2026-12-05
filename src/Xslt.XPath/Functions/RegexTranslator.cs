using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Xslt.XPath.Functions;

/// <summary>
/// Translates XPath 2.0 (XML Schema flavoured, F&amp;O 7.6.1) regular expressions to System.Text.RegularExpressions.
/// The pattern is parsed with a real recursive-descent parser that validates the grammar (FORX0002), so constructs
/// the XSD grammar rejects (unescaped <c>{ } ]</c>, bad quantifiers, back-references to groups that do not exist or
/// are not closed yet, a stray <c>-</c> in a character class, reversed ranges, unknown escapes or categories)
/// are errors instead of being passed through to .NET.
/// <para>
/// Matching is by code point: <c>.</c>, negated classes and astral (non-BMP) literals and ranges are expanded to
/// UTF-16 surrogate-pair alternatives. Limitation: .NET has no Unicode categories for astral characters, so
/// <c>\p{..}</c> never matches a non-BMP character (it is treated as "not in any category").
/// Flags: <c>s</c>/<c>m</c>/<c>x</c> are implemented here; <c>i</c> is applied per literal and per range
/// (<c>(?i:..)</c>), never to <c>\p{..}</c> categories, as the specification requires (<c>\p{Lu}</c> with <c>i</c> does not match "m").
/// </para>
/// </summary>
internal static class RegexTranslator
{
    private static readonly ConcurrentDictionary<(string, string, bool, bool, bool, bool, long), Regex> Cache = new();
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Regex, int[]> GroupParentTable = new();

    /// <summary>
    /// Translates and compiles <paramref name="pattern"/> (cached). <paramref name="allowNonCapturingGroups"/> enables the
    /// XPath 3.0 <c>(?:...)</c> group, which is a syntax error (FORX0002) in XPath 2.0 and XSLT 2.0.
    /// </summary>
    public static Regex Get(string pattern, string flags, bool allowNonCapturingGroups = false) => Get(pattern, flags, allowNonCapturingGroups, false);

    /// <summary>The XPath 3.0/3.1 syntax: non-capturing groups and the <c>q</c> flag (literal pattern) are accepted.</summary>
    public static Regex Get(string pattern, string flags, XPathLanguageVersion version, bool xsd11 = false) =>
        Get(pattern, flags, version >= XPathLanguageVersion.XPath30, version >= XPathLanguageVersion.XPath30, version >= XPathLanguageVersion.XPath30, xsd11 && version >= XPathLanguageVersion.XPath31);

    /// <summary>As <see cref="Get(string,string,bool)"/>; <paramref name="allowQFlag"/> accepts the XPath 3.0 <c>q</c> flag.</summary>
    public static Regex Get(string pattern, string flags, bool allowNonCapturingGroups, bool allowQFlag) =>
        Get(pattern, flags, allowNonCapturingGroups, allowQFlag, false);

    /// <summary>
    /// As above; <paramref name="strictXsd10"/> applies the XSD 1.0 character class grammar strictly (the 3.x level: F&amp;O 3.1 names XSD 1.0 as
    /// the base syntax), so a <c>-</c> inside a class is only literal when first or last (<c>[a-d-b-c]</c> is an error). The 2.0 level keeps
    /// the established lenient reading of a hyphen directly before another range (<c>[a-c-1-4]</c>), which XSD 1.1 permits.
    /// </summary>
    public static Regex Get(string pattern, string flags, bool allowNonCapturingGroups, bool allowQFlag, bool strictXsd10, bool xsd11 = false, TimeSpan? matchTimeout = null, Security.ExecutionBudget? budget = null)
    {
        long ticks = matchTimeout is { } t && t > TimeSpan.Zero ? t.Ticks : 0;
        var key = (pattern, flags, allowNonCapturingGroups, allowQFlag, strictXsd10, xsd11, ticks);
        if (Cache.TryGetValue(key, out var rx)) return rx;
        rx = Build(pattern, flags, allowNonCapturingGroups, allowQFlag, strictXsd10, xsd11, ticks > 0 ? new TimeSpan(ticks) : Regex.InfiniteMatchTimeout, budget);   // RT-05: the translation polls the budget
        // RT-05 review: the cache is bounded by the size of what it holds, not only by the number of entries (512 regexes of the largest accepted size would be gigabytes)
        if (Cache.Count > 512 || Volatile.Read(ref _cachedCharacters) > MaxCachedCharacters) { Cache.Clear(); Interlocked.Exchange(ref _cachedCharacters, 0); }
        Cache[key] = rx;
        Interlocked.Add(ref _cachedCharacters, rx.ToString().Length);
        return rx;
    }

    /// <summary>The translated characters held by <see cref="Cache"/>, counted beside it (design note, process.md 3: the cache is process-wide, so the bound cannot live on a per-run object).</summary>
    private static long _cachedCharacters;
    private static long MaxCachedCharacters = 1L << 23;   // 8.4 million characters, about 250 MB (F5: measured, the workloads peak at under 1 million, see docs/security-redteam.md); not const: RegexCacheBoundReviewTests lower it by reflection, so that the eviction is tested with kilobytes, not with a gigabyte of regexes

    /// <summary>The limits of the translator (see <c>Parser.MaxCost</c>), for the tests.</summary>
    internal const long MaxCost = Parser.MaxCost, MaxClassCost = Parser.MaxClassCost;

    /// <summary>RT-05 review: the <c>q</c> flag escapes the pattern and builds it directly; every escaped character (a space, a dot, a bracket) is a node, and nodes times characters is the cost (the same term as in the translator: 57 000 times "a b" took 4.2 s) (see <c>Parser.MaxCost</c>).</summary>
    private static void CheckLiteralCost(string pattern)
    {
        long escaped = 0;
        foreach (char c in pattern)
            if (c is '\\' or '*' or '+' or '?' or '|' or '{' or '[' or '(' or ')' or '^' or '$' or '.' or '#' or ' ' or '\t' or '\n' or '\r' or '\f') escaped++;
        if (pattern.Length / 8 + (escaped > 0 ? (2 * escaped + 1) * pattern.Length / 256 : 0) > Parser.MaxCost)   // nodes (the escapes and the runs between them) times characters
            throw new XPathDynamicException("XSEC0002", $"The regular expression is too complex once translated (estimated construction cost above {Parser.MaxCost}; engine limit exceeded)");
    }

    /// <summary>
    /// As the version overload, with a match time limit (<c>SecurityLimits.RegexMatchTimeout</c>; null = none). A match that exceeds it throws
    /// <see cref="RegexMatchTimeoutException"/>, which the XPath/XSLT callers map to XSEC0006. Regexes with different limits are cached separately.
    /// </summary>
    public static Regex Get(string pattern, string flags, XPathLanguageVersion version, bool xsd11, TimeSpan? matchTimeout, Security.ExecutionBudget? budget = null) =>
        Get(pattern, flags, version >= XPathLanguageVersion.XPath30, version >= XPathLanguageVersion.XPath30, version >= XPathLanguageVersion.XPath30, xsd11 && version >= XPathLanguageVersion.XPath31, matchTimeout, budget);

    /// <summary>The 2.0 syntax with a match time limit.</summary>
    public static Regex Get(string pattern, string flags, TimeSpan? matchTimeout, Security.ExecutionBudget? budget = null) => Get(pattern, flags, false, false, false, false, matchTimeout, budget);

    /// <summary>
    /// For a regex built by this class: element g is the number of the capturing group that directly encloses group g (0 = top level);
    /// null when the regex is a literal (<c>q</c> flag) or was not built here. Used by fn:analyze-string to nest fn:group elements.
    /// </summary>
    public static int[]? GroupParents(Regex rx) => GroupParentTable.TryGetValue(rx, out var g) ? g : null;

    private static Regex Build(string pattern, string flags, bool allowNonCapturingGroups, bool allowQFlag, bool strictXsd10, bool xsd11, TimeSpan timeout, Security.ExecutionBudget? budget)
    {
        bool dotAll = false, multi = false, ignoreWs = false, ci = false, literal = false;
        foreach (char f in flags)
        {
            switch (f)
            {
                case 's': dotAll = true; break;
                case 'm': multi = true; break;
                case 'i': ci = true; break;
                case 'x': ignoreWs = true; break;
                case 'q' when allowQFlag: literal = true; break;
                default: throw new XPathDynamicException("FORX0001", $"Invalid regular expression flag '{f}'");
            }
        }
        // XPath 3.0 flag q: the pattern is a literal string; s, m and x have no effect, i still applies.
        if (literal)
        {
            CheckLiteralCost(pattern);
            return new Regex(Regex.Escape(pattern), ci ? RegexOptions.CultureInvariant | RegexOptions.IgnoreCase : RegexOptions.CultureInvariant, timeout);
        }
        if (ignoreWs) pattern = StripWhitespace(pattern);
        var parser = new Parser(pattern, dotAll, multi, ci, allowNonCapturingGroups, strictXsd10, xsd11, budget);
        string translated = parser.Run();
        try
        {
            var rx = new Regex(translated, RegexOptions.CultureInvariant, timeout);
            GroupParentTable.AddOrUpdate(rx, parser.GroupParents());
            return rx;
        }
        catch (ArgumentException ex) { throw new XPathDynamicException("FORX0002", $"Invalid regular expression \"{pattern}\": {ex.Message}"); }
    }

    /// <summary>Flag x: whitespace outside character classes is removed before the pattern is parsed (also between a backslash and its character).</summary>
    private static string StripWhitespace(string p)
    {
        var sb = new StringBuilder(p.Length);
        int depth = 0;
        for (int i = 0; i < p.Length; i++)
        {
            char c = p[i];
            if (c == '\\')
            {
                sb.Append(c);
                int j = i + 1;
                if (depth == 0) while (j < p.Length && IsWs(p[j])) j++;
                if (j < p.Length) sb.Append(p[j]);
                i = j;
                continue;
            }
            if (c == '[') depth++;
            else if (c == ']' && depth > 0) depth--;
            else if (depth == 0 && IsWs(c)) continue;
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static bool IsWs(char c) => c == ' ' || c == '\t' || c == '\n' || c == '\r';

    // \i and \c: the XSD / XPath 2.0 definition refers to the initial and subsequent name characters of XML 1.0 up to the Fourth
    // Edition (Appendix B: Letter | '_' | ':', plus Digit, '.', '-', CombiningChar, Extender). System.Xml implements exactly those
    // tables (XmlConvert.IsStartNCNameChar / IsNCNameChar), so the class is derived from them once (BMP only: the Fourth Edition
    // has no supplementary characters). A \p{L}-style approximation accepted every letter of the current Unicode version.
    private static readonly Lazy<string> NameStartLazy = new(() => BuildNameClass(static c => c == ':' || System.Xml.XmlConvert.IsStartNCNameChar(c)));
    private static readonly Lazy<string> NameCharLazy = new(() => BuildNameClass(static c => c == ':' || System.Xml.XmlConvert.IsNCNameChar(c)));
    private static string NameStart => NameStartLazy.Value;
    private static string NameChar => NameCharLazy.Value;

    private static string BuildNameClass(Func<char, bool> pred)
    {
        var sb = new StringBuilder();
        for (int c = 0; c <= 0xFFFF; c++)
        {
            if (c is >= 0xD800 and <= 0xDFFF || !pred((char)c)) continue;
            int hi = c;
            while (hi < 0xFFFF && !(hi + 1 is >= 0xD800 and <= 0xDFFF) && pred((char)(hi + 1))) hi++;
            sb.Append("\\u").Append(c.ToString("X4"));
            if (hi > c) sb.Append("-\\u").Append(hi.ToString("X4"));
            c = hi;
        }
        return sb.ToString();
    }
    private const string Space = @"\x20\t\n\r";
    private const string AnyCodePoint = @"(?:[^\uD800-\uDFFF]|[\uD800-\uDBFF][\uDC00-\uDFFF])";

    private static readonly HashSet<string> Categories =
    [
        "L", "Lu", "Ll", "Lt", "Lm", "Lo", "M", "Mn", "Mc", "Me", "N", "Nd", "Nl", "No",
        "P", "Pc", "Pd", "Ps", "Pe", "Pi", "Pf", "Po", "Z", "Zs", "Zl", "Zp",
        "S", "Sm", "Sc", "Sk", "So", "C", "Cc", "Cf", "Co", "Cn",
    ];

    /// <summary>
    /// Unicode data for code points above U+FFFF, which .NET regular expressions cannot see (they work on UTF-16 code units):
    /// categories are scanned once from <see cref="CharUnicodeInfo"/> (the runtime's Unicode version), blocks come from a table.
    /// </summary>
    private static class UnicodeData
    {
        private const int AstralStart = 0x10000, AstralEnd = 0x10FFFF;
        private static readonly ConcurrentDictionary<string, List<(int Lo, int Hi)>> CategoryCache = new();

        // The astral blocks of the XML Schema block list; IsPrivateUse is E000-F8FF plus the two supplementary private use planes.
        private static readonly Dictionary<string, (int Lo, int Hi)[]> Blocks = new()
        {
            ["IsOldItalic"] = [(0x10300, 0x1032F)],
            ["IsGothic"] = [(0x10330, 0x1034F)],
            ["IsDeseret"] = [(0x10400, 0x1044F)],
            ["IsByzantineMusicalSymbols"] = [(0x1D000, 0x1D0FF)],
            ["IsMusicalSymbols"] = [(0x1D100, 0x1D1FF)],
            ["IsMathematicalAlphanumericSymbols"] = [(0x1D400, 0x1D7FF)],
            ["IsCJKUnifiedIdeographsExtensionB"] = [(0x20000, 0x2A6DF)],
            ["IsCJKCompatibilityIdeographsSupplement"] = [(0x2F800, 0x2FA1F)],
            ["IsTags"] = [(0xE0000, 0xE007F)],
            ["IsPrivateUse"] = [(0xF0000, 0xFFFFD), (0x100000, 0x10FFFD)],
            // Unicode block names of the F&O 3.x level (XSD 1.1 block list); the 2.0 level rejects them (see ParseEscape).
            ["IsSupplementaryPrivateUseArea-A"] = [(0xF0000, 0xFFFFD)],
            ["IsSupplementaryPrivateUseArea-B"] = [(0x100000, 0x10FFFD)],
            ["IsEmoticons"] = [(0x1F600, 0x1F64F)],   // blocks added after the XSD 1.0 list (F&O 3.1 uses the current Unicode block names)
            // Unicode 9.0 blocks (the unicode-90 sets of the W3C XSLT suite); astral only, accepted at every language level.
            ["IsBhaiksuki"] = [(0x11C00, 0x11C6F)],
            ["IsMarchen"] = [(0x11C70, 0x11CBF)],
            ["IsTangut"] = [(0x17000, 0x187FF)],
            ["IsAdlam"] = [(0x1E900, 0x1E95F)],
        };

        private static readonly HashSet<string> AstralOnly = ["IsOldItalic", "IsGothic", "IsDeseret", "IsByzantineMusicalSymbols",
            "IsMusicalSymbols", "IsMathematicalAlphanumericSymbols", "IsCJKUnifiedIdeographsExtensionB",
            "IsCJKCompatibilityIdeographsSupplement", "IsTags", "IsSupplementaryPrivateUseArea-A", "IsSupplementaryPrivateUseArea-B", "IsEmoticons",
            "IsBhaiksuki", "IsMarchen", "IsTangut", "IsAdlam"];

        public static bool IsAstralOnlyBlock(string name) => AstralOnly.Contains(name);

        public static List<(int Lo, int Hi)> AstralBlock(string name) => Blocks.TryGetValue(name, out var r) ? [.. r] : [];

        public static List<(int Lo, int Hi)> AstralCategory(string name) =>
            [.. CategoryRanges(name).Where(r => r.Hi >= AstralStart).Select(r => (Math.Max(r.Lo, AstralStart), r.Hi))];

        /// <summary>The BMP part of a category as the body of a .NET character class (surrogate code units left out); empty when there is none.</summary>
        public static string BmpFragment(string name) => BmpCache.GetOrAdd(name, static n =>
        {
            var sb = new StringBuilder();
            foreach (var (lo, hi) in CategoryRanges(n))
            {
                if (lo > 0xFFFF) break;
                int h = Math.Min(hi, 0xFFFF);
                if (lo < 0xD800) Append(sb, lo, Math.Min(h, 0xD7FF));
                if (h >= 0xE000) Append(sb, Math.Max(lo, 0xE000), h);
            }
            return sb.ToString();
        });

        private static void Append(StringBuilder sb, int lo, int hi)
        {
            sb.Append("\\u").Append(lo.ToString("X4"));
            if (hi > lo) sb.Append("-\\u").Append(hi.ToString("X4"));
        }

        private static readonly ConcurrentDictionary<string, string> BmpCache = new();

        /// <summary>
        /// The code point ranges of a general category (one- or two-letter name) from the pinned Unicode 9.0 tables
        /// (<see cref="UnicodeCategoryData"/>), not from the runtime, whose Unicode version is newer than the one the XSLT
        /// test suites assume. One-letter names are the union of their subcategories.
        /// </summary>
        public static List<(int Lo, int Hi)> CategoryRanges(string name) => CategoryCache.GetOrAdd(name, static n =>
        {
            var all = new List<(int Lo, int Hi)>();
            foreach (var (k, v) in UnicodeCategoryData.Ranges)
            {
                if (n.Length == 1 ? k[0] != n[0] : k != n) continue;
                foreach (var part in v.Split(','))
                {
                    int dash = part.IndexOf('-');
                    all.Add(dash < 0 ? (Convert.ToInt32(part, 16), Convert.ToInt32(part, 16))
                                     : (Convert.ToInt32(part[..dash], 16), Convert.ToInt32(part[(dash + 1)..], 16)));
                }
            }
            all.Sort();
            var merged = new List<(int Lo, int Hi)>();
            foreach (var r in all)
                if (merged.Count > 0 && r.Lo <= merged[^1].Hi + 1) merged[^1] = (merged[^1].Lo, Math.Max(merged[^1].Hi, r.Hi));
                else merged.Add(r);
            return merged;
        });

        public static List<(int Lo, int Hi)> ComplementAstral(List<(int Lo, int Hi)> ranges)
        {
            var sorted = ranges.OrderBy(r => r.Lo).ToList();
            var result = new List<(int, int)>();
            int next = AstralStart;
            foreach (var (lo, hi) in sorted)
            {
                if (lo > next) result.Add((next, lo - 1));
                next = Math.Max(next, hi + 1);
            }
            if (next <= AstralEnd) result.Add((next, AstralEnd));
            return result;
        }

    }

    private sealed class CharClass
    {
        public bool Negated;
        public readonly List<(int Lo, int Hi)> Bmp = [];     // never contains surrogate code units
        public readonly List<(int Lo, int Hi)> Astral = [];
        public readonly List<string> Frags = [];              // fragments valid inside a .NET character class
        public readonly List<string> Alts = [];               // stand-alone single-code-point matchers
        public CharClass? Subtract;
        /// <summary>RT-05 review: about how many characters the multi-character escapes added so far (<c>\p{L}</c> is about 7 500) take once translated; <c>ParseClass</c> stops at the cap (a class is one atom, so the check after each piece comes too late).</summary>
        public long Weight;
        /// <summary>RT-05 review (R4): the astral blocks (1 024 code points each) the class expands; the translator spends about 0.5 ms per 1 024 of them (see <c>MaxCost</c>).</summary>
        public long Blocks;

        public void AddRange(int lo, int hi)
        {
            if (hi >= 0x10000) Blocks += ((hi - 0x10000) >> 10) - ((Math.Max(lo, 0x10000) - 0x10000) >> 10) + 1;
            if (lo <= 0xFFFF)
            {
                int bh = Math.Min(hi, 0xFFFF);
                if (lo < 0xD800) Bmp.Add((lo, Math.Min(bh, 0xD7FF)));
                if (bh >= 0xE000) Bmp.Add((Math.Max(lo, 0xE000), bh));
            }
            if (hi >= 0x10000) Astral.Add((Math.Max(lo, 0x10000), hi));
        }
    }

    private sealed class Parser(string p, bool dotAll, bool multi, bool ci, bool allowNonCapturing, bool strictXsd10, bool xsd11 = false, Security.ExecutionBudget? budget = null)
    {
        private int _i;
        private int _groupsOpened;
        private readonly HashSet<int> _closed = [];
        private readonly List<int> _parents = [0];
        private readonly Stack<int> _open = new();

        public int[] GroupParents() => [.. _parents];
        private readonly StringBuilder _sb = new(p.Length + 16);

        private static XPathDynamicException Fail(string msg) => new("FORX0002", "Invalid regular expression: " + msg);

        public string Run()
        {
            ParseRegExp();
            if (_i < p.Length) throw Fail("unmatched ')'");
            return _sb.ToString();
        }

        // SEC13 (SEC11-F2): the grammar recurses once per group (and per class subtraction); a hostile pattern of 100 000 or 3 000 000 groups overflowed the stack.
        // Nesting beyond MaxNesting (far above anything a real pattern uses) or an exhausted stack is the engine limit XSEC0002.
        private const int MaxNesting = 500;
        private int _depth;

        /// <summary>
        /// RT-05 review (R4): the translation is bounded by an estimated cost, not by its length. The .NET <c>Regex</c> constructor cannot be interrupted, so the work it will do has to be bounded before it is called, and
        /// length is a poor measure of that work: <c>\w</c> repeated 1 000 times is 13 million characters and builds in 0.25 s, while 67 000 repetitions of a single escaped character (a few hundred thousand
        /// characters) take 1.2 s, because the constructor is quadratic in the number of adjacent literal nodes of a concatenation, and in the number of branches of an alternation. A raw length cap of 2^19
        /// refused 41 repetitions of <c>\w</c> and still let the quadratic families through (1.7 to 6 s). The unit of the cost is one translated character, about 60 ns of translation and construction
        /// (Release, .NET 10, one core of a 24-core desktop); <see cref="MaxCost"/> 20 million is therefore about 1.2 s (the slowest accepted pattern measured 1.5 s). The terms, each measured by building the translated pattern with <c>new Regex</c>
        /// (the table is in docs/security.md, "Regular expressions under a token or a deadline"):
        /// every translated character 1; every astral block (1 024 code points) that a class expands, <see cref="BlockCost"/> 8 (the translator needs about 0.5 ms for a negated escape such as <c>\S</c> or <c>\P{L}</c> whatever its length);
        /// a capturing group <see cref="GroupCost"/> 30; an alternation branch <see cref="BranchCost"/> 50 plus its index / 100 (quadratic: 64 000 random words, 1.1 s); a case-insensitive letter <see cref="CaseLiteralCost"/> 12;
        /// and for the adjacent literal nodes of one concatenation (an escaped character, a one-character class, an astral character, a non-capturing group; a run of plain characters is one node) the number of
        /// nodes times the number of literal characters they hold / 256 (quadratic: 67 000 escapes, 1.2 s; 38 000 times a word of eight letters and an escaped dot, 5.4 s). Counted quantifiers (<c>a{1000000}</c>, <c>.{1,5000}</c>), nested counted groups and group nesting cost nothing: they build in
        /// microseconds. Literal characters are translated as themselves unless they are metacharacters, so ordinary text with spaces and punctuation is one linear run (as <c>a</c> always was), not one node per character.
        /// RT-05 independent review (RT-05-R7): three terms were missing and let patterns of 4 s to hours through: an exactly counted single-character literal (a{1} to a{64}, <see cref="MaxUnrolledCount"/>) is a literal node of n characters (.NET writes it out and folds it); the loops of one concatenation (also inside its groups) cost loops squared / 2^<see cref="LoopShift"/> (adjacent loops that can be empty are quadratic, about 1.5 ns a pair); a class atom costs <see cref="ClassCost"/>, a case-insensitive class with a range <see cref="CaseClassCost"/> plus width / 2^<see cref="CaseRangeShift"/> (negated: plus <see cref="NegatedCaseClassCost"/>).
        /// </summary>
        internal const long MaxCost = 20_000_000;

        /// <summary>RT-05 review: the limit of one character class (and its subtractions together), in the same unit. A class is read member by member before anything is emitted, so this is what bounds the memory a hostile class takes (60 000 <c>\p{L}</c>: 3.5 GB before the first check); about 460 <c>\p{L}</c> fit.</summary>
        internal const long MaxClassCost = 1L << 22;

        private const int BlockCost = 8, GroupCost = 30, BranchCost = 50, CaseLiteralCost = 12, MaxNodeWeight = 32, MaxUnrolledCount = 64, LoopShift = 5, CaseRangeShift = 4, ClassCost = 100, CaseClassCost = 40, NegatedCaseClassCost = 200, LoopCost = 4, MultiAnchorCost = 60, AnchorCost = 3;

        private static XPathDynamicException TooLong() =>
            new("XSEC0002", $"The regular expression is too complex once translated (estimated construction cost above {MaxCost}; engine limit exceeded)");

        private long _cost;
        private int _lastLen;
        private int _nodes;       // literal nodes of the concatenation being read (see MaxCost)
        private long _literal;    // the literal characters those nodes hold
        private long _quadCharged;
        private long _groupLoops;   // the loops that the group just read hands to the concatenation around it (see CountLoops)
        private long _branchLoops;  // the loops of the branch just read
        private long _loops;        // greedy and lazy loops that can match nothing (*, ?, {0,n}) in the concatenation being read, those of its non-alternating groups included (see LoopShift)
        private long _loopCharged;
        private bool _prevRaw;    // the previous piece of this concatenation was a plain character that the next one extends
        private enum AtomKind { Other, Raw, Node, Group }   // Group: a non-capturing group, which .NET folds into the concatenation around it
        private AtomKind _kind;
        private int _nodeWeight;

        private void Charge(long units)
        {
            if ((_cost += units) > MaxCost) throw TooLong();
        }

        /// <summary>Charges the characters translated since the last call, one unit each.</summary>
        private void ChargeText()
        {
            int length = _sb.Length;
            Charge(length - _lastLen);
            _lastLen = length;
        }

        /// <summary>Counts a literal node of the concatenation (a new node when <paramref name="newNode"/>) of <paramref name="characters"/> characters, and charges the growth of nodes x characters / 256.</summary>
        private void CountLiteral(bool newNode, int characters)
        {
            if (newNode) _nodes++;
            _literal += characters;
            long charged = (_nodes * _literal) >> 8;
            Charge(charged - _quadCharged);
            _quadCharged = charged;
        }

        private int _polls;

        /// <summary>RT-05: every 32nd piece or class member polls the budget (a cancelled token or an expired deadline ends the translation); no budget, one null test.</summary>
        private void Poll()
        {
            if (budget != null && (++_polls & 31) == 0) budget.Poll();
        }

        private void Enter()
        {
            if (++_depth > MaxNesting || !System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
                throw new XPathDynamicException("XSEC0002", "The regular expression is nested too deeply (depth limit exceeded)");
        }

        private void ParseRegExp()
        {
            Enter();
            ParseBranch();
            int branches = 1;
            long firstLoops = _branchLoops;
            while (_i < p.Length && p[_i] == '|')
            {
                _sb.Append('|');
                _i++;
                Charge(BranchCost + ++branches / 100);
                ParseBranch();
            }
            _groupLoops = branches == 1 ? firstLoops : 0;   // the branches of an alternation are separate concatenations to the constructor: the group is one node
            _depth--;
        }

        private void ParseBranch()
        {
            int outerNodes = _nodes;
            long outerLiteral = _literal, outerCharged = _quadCharged, outerLoops = _loops, outerLoopCharged = _loopCharged;
            bool outerRaw = _prevRaw;
            _nodes = 0; _literal = 0; _quadCharged = 0; _loops = 0; _loopCharged = 0;
            _prevRaw = false;
            while (_i < p.Length && p[_i] != '|' && p[_i] != ')') ParsePiece();
            _branchLoops = _loops;
            _nodes = outerNodes; _literal = outerLiteral; _quadCharged = outerCharged; _loops = outerLoops; _loopCharged = outerLoopCharged;
            _prevRaw = outerRaw;
        }

        private void ParsePiece()
        {
            _kind = AtomKind.Other;
            _groupLoops = 0;
            ParseAtom();
            long innerLoops = _groupLoops;
            var kind = _kind;
            int weight = _nodeWeight;
            ChargeText();
            Poll();
            bool quantified = false;
            int exact = -1, min = 1;   // the count of {n} and {n,n}; the minimum of the quantifier
            if (_i < p.Length)
            {
                char q = p[_i];
                if (q == '*' || q == '+' || q == '?') { _sb.Append(q); _i++; quantified = true; min = q == '+' ? 1 : 0; }
                else if (q == '{') { exact = ParseQuantity(out min); quantified = true; }
                if (quantified && _i < p.Length && p[_i] == '?') { _sb.Append('?'); _i++; } // reluctant
            }
            // RT-05 independent review: .NET writes a{n} (n up to 64) out as a string of n characters and folds it into the literal nodes around it, so an exactly counted literal is a node of n characters (a{1}, a{2}, \.{3}, a{64} repeated: 4 s per 20 000)
            bool unrolled = quantified && exact is >= 1 and <= MaxUnrolledCount && kind is AtomKind.Raw or AtomKind.Node;   // a group with an exact count is a loop (and is counted as one below)
            // the literal nodes of one concatenation: a run of plain characters is one node, and a quantified piece is a loop, not a literal
            if (kind == AtomKind.Raw)
            {
                if (!quantified) { CountLiteral(!_prevRaw, 1); _prevRaw = true; }
                else { if (unrolled) CountLiteral(true, exact); _prevRaw = false; }
            }
            else
            {
                if (kind == AtomKind.Node && unrolled) CountLiteral(true, weight * exact);
                else if (kind is AtomKind.Node or AtomKind.Group && !quantified) CountLiteral(true, weight);
                _prevRaw = false;
            }
            // RT-05 independent review: the loops that can match nothing (*, ?, {0,n}) of one concatenation, those inside its groups too (an alternation is one node: its branches are concatenations of their own): such a loop followed by anything is quadratic in the constructor (a*b*, a?b?, a*b+, a+b*, (a*)(b*), (?:a|b)*c*, [ab]*[cd]*)
            // (a*b*c*, 34 000 times: 16 s; (a*)(b*), 50 000 times: 14 s), about 1.5 ns a pair; a+b+ and the other loops whose minimum is 1 or more are linear and not counted here
            if (quantified) Charge(LoopCost);   // RT-05 independent review: a loop node costs the constructor about 0.35 microseconds beside its characters (a+b+ 5 million times: 3.5 s, 740 MB)
            long loops = innerLoops + (quantified && min == 0 ? 1 : 0);
            if (loops > 0) CountLoops(loops);
        }

        /// <summary>Counts <paramref name="count"/> loops in the concatenation being read and charges the growth of loops squared / 2^<see cref="LoopShift"/>.</summary>
        private void CountLoops(long count)
        {
            _loops += count;
            long charged = (_loops * _loops) >> LoopShift;
            Charge(charged - _loopCharged);
            _loopCharged = charged;
        }

        /// <summary>Reads <c>{n}</c>, <c>{n,}</c> or <c>{n,m}</c>; returns the count when the quantifier is exact ({n} or {n,n}), else -1.</summary>
        private int ParseQuantity(out int min)
        {
            int close = p.IndexOf('}', _i);
            if (close < 0) throw Fail("unterminated quantifier");
            string body = p.Substring(_i + 1, close - _i - 1);
            int comma = body.IndexOf(',');
            string a = comma < 0 ? body : body[..comma];
            string b = comma < 0 ? body : body[(comma + 1)..];
            if (!IsDigits(a) || !int.TryParse(a, NumberStyles.None, CultureInfo.InvariantCulture, out min)) throw Fail("invalid quantifier");
            int exact = comma < 0 ? min : -1;
            if (comma >= 0 && b.Length > 0)
            {
                if (!IsDigits(b) || !int.TryParse(b, NumberStyles.None, CultureInfo.InvariantCulture, out int max)) throw Fail("invalid quantifier");
                if (max < min) throw Fail("quantifier maximum is smaller than the minimum");
                if (max == min) exact = min;
            }
            _sb.Append('{').Append(body).Append('}');
            _i = close + 1;
            return exact;
        }

        private static bool IsDigits(string s)
        {
            if (s.Length == 0) return false;
            foreach (char c in s) if (c < '0' || c > '9') return false;
            return true;
        }

        private void ParseAtom()
        {
            char c = p[_i];
            switch (c)
            {
                case '(':
                {
                    _i++;
                    int number = 0;
                    int groupStart = _sb.Length;
                    if (_i < p.Length && p[_i] == '?')
                    {
                        if (allowNonCapturing && _i + 1 < p.Length && p[_i + 1] == ':') { _sb.Append("(?:"); _i += 2; }
                        else throw Fail("unsupported (? construct (non-capturing groups are an XPath 3.0 feature)");
                    }
                    else { number = ++_groupsOpened; _sb.Append('('); _parents.Add(_open.Count > 0 ? _open.Peek() : 0); Charge(GroupCost); }
                    if (number > 0) _open.Push(number);
                    ParseRegExp();
                    if (_i >= p.Length || p[_i] != ')') throw Fail("unmatched '('");
                    _i++;
                    _sb.Append(')');
                    if (number > 0) { _closed.Add(number); _open.Pop(); _kind = AtomKind.Other; }
                    else { _kind = AtomKind.Group; _nodeWeight = Math.Clamp(_sb.Length - groupStart - 4, 1, MaxNodeWeight); }   // .NET folds the content of (?:...) into the concatenation around it
                    return;
                }
                case '[':
                {
                    var cls = ParseClass(0);
                    _sb.Append(EmitClass(cls));
                    Charge(BlockCost * cls.Blocks);
                    Charge(ClassCost);   // RT-05 independent review: a class is a set, a lookahead or an alternation to the constructor, 6 to 24 microseconds each whatever its length ([^a-z-[b]], [^a-z] under i)
                    if (ci && CaseFoldedWidth(cls) is var width and > 0) Charge(CaseClassCost + (cls.Negated ? NegatedCaseClassCost : 0) + (width >> CaseRangeShift));   // .NET folds the case of every code point of a range when it builds the set, about 4 ns each (U+0100-U+FFEF: 0.25 ms, 100 000 of them: 25 s)
                    if (IsSingleCharacter(cls)) { _kind = AtomKind.Node; _nodeWeight = 1; }   // .NET reduces [x] to a literal
                    return;
                }
                case '\\':
                    ParseEscapeOutsideClass();
                    return;
                case '.':
                    _i++;
                    _sb.Append(dotAll ? AnyCodePoint : @"(?:[^\n\r\uD800-\uDFFF]|[\uD800-\uDBFF][\uDC00-\uDFFF])");
                    return;
                case '^':
                    _i++;
                    Charge(multi ? MultiAnchorCost : AnchorCost);   // RT-05 independent review: the multiline anchors are lookbehinds and lookaheads to the constructor, about 3.5 microseconds each (^$ 690 000 times under the m flag: 4.9 s); a plain anchor 0.3 microseconds
                    _sb.Append(multi ? @"(?:\A|(?<=\n)(?!\z))" : @"\A");
                    return;
                case '$':
                    _i++;
                    Charge(multi ? MultiAnchorCost : AnchorCost);
                    _sb.Append(multi ? @"(?=\n|\z)" : @"\z");
                    return;
                case '*': case '+': case '?': case '{':
                    throw Fail($"quantifier '{c}' has nothing to repeat");
                case '}': case ']':
                    throw Fail($"'{c}' must be escaped");
                default:
                    EmitLiteral(ReadCodePoint());
                    return;
            }
        }

        private int ReadCodePoint()
        {
            char c = p[_i];
            if (char.IsHighSurrogate(c) && _i + 1 < p.Length && char.IsLowSurrogate(p[_i + 1]))
            {
                int cp = char.ConvertToUtf32(c, p[_i + 1]);
                _i += 2;
                return cp;
            }
            _i++;
            return c;
        }

        private static string Hex(int c) => "\\u" + c.ToString("X4", CultureInfo.InvariantCulture);

        /// <summary>
        /// RT-05 review (R4): a literal is emitted as itself unless it is a metacharacter, a control character or half of a surrogate pair. It used to be <c>\uXXXX</c> for everything but ASCII letters and digits, and
        /// .NET builds one node per escape and folds adjacent literal nodes in quadratic time (67 000 spaces: 1.2 s, as a plain run: 3 ms). The characters are the same ones to the engine, so matching is unchanged.
        /// </summary>
        private static bool NeedsEscape(char c) =>
            c < 0x20 || c == 0x7F || (c >= 0xD800 && c <= 0xDFFF) || c is '\\' or '*' or '+' or '?' or '|' or '{' or '}' or '[' or ']' or '(' or ')' or '^' or '$' or '.' or '#';

        private void AppendHex(int c) => _sb.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));

        private void AppendLiteralChar(char c)
        {
            if (NeedsEscape(c)) AppendHex(c);
            else _sb.Append(c);
        }

        private void EmitLiteral(int cp)
        {
            bool cased = cp <= 0xFFFF && (char.ToUpperInvariant((char)cp) != (char)cp || char.ToLowerInvariant((char)cp) != (char)cp);
            if (ci && cased)
            {
                _sb.Append("(?i:");
                AppendLiteralChar((char)cp);
                _sb.Append(')');
                Charge(CaseLiteralCost);
                _kind = AtomKind.Other;   // a group of its own: builds in linear time
                return;
            }
            if (cp > 0xFFFF)
            {
                _sb.Append("(?:").Append(char.ConvertFromUtf32(cp)).Append(')');
                _kind = AtomKind.Node; _nodeWeight = 2;
                return;
            }
            char c = (char)cp;
            if (NeedsEscape(c)) { AppendHex(c); _kind = AtomKind.Node; _nodeWeight = 1; }
            else { _sb.Append(c); _kind = AtomKind.Raw; }
        }

        // ---------------------------------------------------------------- escapes

        /// <summary>Parses the escape at <c>p[_i] == '\\'</c>. Returns a literal code point, or null with the multi-character escape added to <paramref name="cls"/>.</summary>
        private int? ParseEscape(CharClass cls, bool inClass)
        {
            if (++_i >= p.Length) throw Fail("pattern ends with a backslash");
            char e = p[_i++];
            switch (e)
            {
                case 'n': return '\n';
                case 'r': return '\r';
                case 't': return '\t';
                case '\\': case '|': case '.': case '-': case '^': case '?': case '*': case '+':
                case '{': case '}': case '(': case ')': case '[': case ']': case '$':
                    return e;
                case 's': cls.Frags.Add(Space); cls.Weight += Space.Length; return null;
                case 'S': AddNegatedBmp(cls, Space); return null;
                case 'i': cls.Frags.Add(NameStart); cls.Weight += NameStart.Length; return null;
                case 'I': AddNegatedBmp(cls, NameStart); return null;
                case 'c': cls.Frags.Add(NameChar); cls.Weight += NameChar.Length; return null;
                case 'C': AddNegatedBmp(cls, NameChar); return null;
                case 'd': AddProperty(cls, "Nd", false); return null;
                case 'D': AddProperty(cls, "Nd", true); return null;
                case 'w': foreach (var cat in WordCategories) AddProperty(cls, cat, false); return null;
                case 'W': foreach (var cat in NonWordCategories) AddProperty(cls, cat, false); return null;
                case 'p':
                case 'P':
                {
                    if (_i >= p.Length || p[_i] != '{') throw Fail("malformed \\p escape");
                    int close = p.IndexOf('}', _i);
                    if (close < 0) throw Fail("malformed \\p escape");
                    string name = p.Substring(_i + 1, close - _i - 1);
                    if (!Categories.Contains(name) && !(name.StartsWith("Is", StringComparison.Ordinal) && name.Length > 2 && IsBlockName(name)))
                        throw Fail($"unknown category or block '{name}'");
                    if (!strictXsd10 && (name.StartsWith("IsSupplementaryPrivateUseArea-", StringComparison.Ordinal) || name == "IsEmoticons")) throw Fail($"unknown category or block '{name}'");
                    AddProperty(cls, name, e == 'P');
                    _i = close + 1;
                    return null;
                }
                default:
                    throw Fail($"invalid escape \\{e}");
            }
        }

        private static bool IsBlockName(string name)
        {
            foreach (char c in name) if (!char.IsAsciiLetterOrDigit(c) && c != '-') return false;
            return true; // the name itself is validated when .NET compiles the pattern
        }

        private void ParseEscapeOutsideClass()
        {
            if (_i + 1 < p.Length && p[_i + 1] >= '1' && p[_i + 1] <= '9')
            {
                // Back-reference (F&O errata FO.E24): the longest digit sequence whose value does not exceed the number of
                // groups opened so far; the group must exist and be closed already.
                int n = p[_i + 1] - '0';
                int j = _i + 2;
                if (n > _groupsOpened) throw Fail($"back-reference \\{n} to a group that does not exist");
                while (j < p.Length && p[j] >= '0' && p[j] <= '9' && n * 10 + (p[j] - '0') <= _groupsOpened) n = n * 10 + (p[j++] - '0');
                if (!_closed.Contains(n)) throw Fail($"back-reference \\{n} to a group that is not closed");
                _sb.Append(ci ? $"(?i:\\k<{n}>)" : $"(?:\\k<{n}>)");
                _i = j;
                return;
            }
            var cls = new CharClass();
            int? lit = ParseEscape(cls, false);
            if (lit != null) EmitLiteral(lit.Value);
            else { _sb.Append(EmitClass(cls)); Charge(BlockCost * cls.Blocks); }
        }

        /// <summary>The BMP code points the ranges of the class and of its subtractions cover (before a negation).</summary>
        private static long CaseFoldedWidth(CharClass? cls)
        {
            long width = 0;
            for (; cls != null; cls = cls.Subtract)
                foreach (var (lo, hi) in cls.Bmp) width += hi - lo + 1;
            return width;
        }

        private static bool IsSingleCharacter(CharClass cls) =>
            !cls.Negated && cls.Subtract == null && cls.Alts.Count == 0 && cls.Frags.Count == 0 && cls.Astral.Count == 0 && cls.Bmp.Count == 1 && cls.Bmp[0].Lo == cls.Bmp[0].Hi;

        // ---------------------------------------------------------------- character classes

        /// <summary>Parses <c>[...]</c> at <c>p[_i] == '['</c> including an optional <c>-[subtraction]</c>.</summary>
        private CharClass ParseClass(long carried)
        {
            _i++; // [
            var cls = new CharClass();
            if (_i < p.Length && p[_i] == '^') { cls.Negated = true; _i++; }
            bool first = true;
            while (true)
            {
                Poll();
                if (carried + cls.Weight + BlockCost * cls.Blocks > MaxClassCost) throw TooLong();   // RT-05 review: a class is one atom; its members were all expanded before the check of the piece, and the enclosing classes of a subtraction count
                if (_i >= p.Length) throw Fail("unterminated character class");
                char c = p[_i];
                if (c == ']')
                {
                    if (first) throw Fail("empty character class");
                    _i++;
                    return cls;
                }
                if (c == '[') throw Fail("'[' must be escaped inside a character class");
                if (c == '-')
                {
                    char next = _i + 1 < p.Length ? p[_i + 1] : '\0';
                    if (next == '[')
                    {
                        if (first) throw Fail("a character class subtraction needs a positive group before it");
                        _i++;
                        Enter();
                        cls.Subtract = ParseClass(carried + cls.Weight + BlockCost * cls.Blocks);
                        cls.Weight += cls.Subtract.Weight; cls.Blocks += cls.Subtract.Blocks;
                        _depth--;
                        if (_i >= p.Length || p[_i] != ']') throw Fail("a character class subtraction must end the class");
                        _i++;
                        return cls;
                    }
                    // A '-' in the middle of a group is a literal only when a range follows it ("[a-c-1-4]"); "[0-9-.]" stays an error.
                    // XSD 1.1 (the 3.1 level) lets '-' be a literal anywhere in a group.
                    if (!xsd11 && !first && next != ']' && !(!strictXsd10 && _i + 3 < p.Length && p[_i + 2] == '-' && p[_i + 3] != ']'))
                        throw Fail("'-' must be escaped unless first or last in a character class");
                    _i++;
                    cls.AddRange('-', '-');
                    first = false;
                    continue;
                }
                int? lo = c == '\\' ? ParseEscape(cls, true) : ReadCodePoint();
                first = false;
                if (lo == null) continue;
                if (_i + 1 < p.Length && p[_i] == '-' && p[_i + 1] != ']' && p[_i + 1] != '[')
                {
                    _i++;
                    int? hi = p[_i] == '\\' ? ParseEscape(new CharClass(), true) : p[_i] == '-' ? throw Fail("invalid range") : ReadCodePoint();
                    if (hi == null) throw Fail("a range endpoint cannot be a multi-character escape");
                    if (hi < lo) throw Fail("character range is in reverse order");
                    cls.AddRange(lo.Value, hi.Value);
                }
                else cls.AddRange(lo.Value, lo.Value);
            }
        }

        private static void AppendBmp(StringBuilder sb, List<(int Lo, int Hi)> ranges)
        {
            foreach (var (lo, hi) in ranges)
            {
                sb.Append(Hex(lo));
                if (hi != lo) sb.Append('-').Append(Hex(hi));
            }
        }

        private string EmitClass(CharClass cls)
        {
            bool simple = cls.Alts.Count == 0 && cls.Astral.Count == 0 && cls.Subtract == null && !(ci && cls.Bmp.Count > 0);
            if (simple)
            {
                var body = new StringBuilder();
                AppendBmp(body, cls.Bmp);
                foreach (var f in cls.Frags) body.Append(f);
                if (!cls.Negated) return "[" + body + "]";
                return "(?:[^" + body + @"\uD800-\uDFFF]|[\uD800-\uDBFF][\uDC00-\uDFFF])";
            }

            var alts = new List<string>();
            if (cls.Bmp.Count > 0)
            {
                var body = new StringBuilder();
                AppendBmp(body, cls.Bmp);
                alts.Add(ci ? "(?i:[" + body + "])" : "[" + body + "]");
            }
            if (cls.Frags.Count > 0) alts.Add("[" + string.Concat(cls.Frags) + "]");
            AddAstral(alts, cls.Astral);
            alts.AddRange(cls.Alts);
            string pos = alts.Count == 0 ? "(?!)" : "(?:" + string.Join('|', alts) + ")";
            string sub = cls.Subtract != null ? "(?!" + EmitClass(cls.Subtract) + ")" : "";
            // The subtraction applies to the (possibly negated) group: [^cde-[ag]] is "not c, d or e, and not a or g".
            if (cls.Negated) return "(?:" + sub + "(?!" + pos + ")" + AnyCodePoint + ")";
            return sub.Length > 0 ? "(?:" + sub + pos + ")" : pos;
        }

        /// <summary>
        /// Adds alternatives matching the given astral code point ranges as surrogate pairs. Ranges are split per high surrogate;
        /// consecutive high surrogates with the same set of low surrogates share one alternative.
        /// </summary>
        private static void AddAstral(List<string> alts, List<(int Lo, int Hi)> ranges)
        {
            if (ranges.Count == 0) return;
            var byHigh = new SortedDictionary<int, List<(int, int)>>();
            foreach (var (lo, hi) in ranges)
            {
                for (int cp = lo; cp <= hi;)
                {
                    int block = (cp - 0x10000) >> 10;
                    int end = Math.Min(hi, 0x10000 + ((block + 1) << 10) - 1);
                    if (!byHigh.TryGetValue(0xD800 + block, out var lows)) byHigh[0xD800 + block] = lows = [];
                    lows.Add((0xDC00 + ((cp - 0x10000) & 0x3FF), 0xDC00 + ((end - 0x10000) & 0x3FF)));
                    cp = end + 1;
                }
            }
            int runStart = -1, runEnd = -1;
            string? runKey = null;
            void Flush()
            {
                if (runKey == null) return;
                alts.Add((runStart == runEnd ? Hex(runStart) : $"[{Hex(runStart)}-{Hex(runEnd)}]") + runKey);
                runKey = null;
            }
            foreach (var (high, lows) in byHigh)
            {
                lows.Sort();
                var sb = new StringBuilder("[");
                int curLo = lows[0].Item1, curHi = lows[0].Item2;
                foreach (var (l, h) in lows.Skip(1))
                {
                    if (l <= curHi + 1) curHi = Math.Max(curHi, h);
                    else { sb.Append(Hex(curLo)).Append('-').Append(Hex(curHi)); curLo = l; curHi = h; }
                }
                sb.Append(Hex(curLo)).Append('-').Append(Hex(curHi)).Append(']');
                string key = sb.ToString();
                if (runKey == key && high == runEnd + 1) runEnd = high;
                else { Flush(); runStart = runEnd = high; runKey = key; }
            }
            Flush();
        }

        // ---------------------------------------------------------------- properties (categories and blocks)

        private static readonly string[] WordCategories = ["L", "M", "N", "S"];
        private static readonly string[] NonWordCategories = ["P", "Z", "C"];

        /// <summary>The complement of a BMP escape such as \S: every other BMP code unit except surrogates, plus all astral code points.</summary>
        private static void AddNegatedBmp(CharClass cls, string bmpFragment)
        {
            cls.Alts.Add($"[^{bmpFragment}\\uD800-\\uDFFF]");
            cls.Astral.Add((0x10000, 0x10FFFF));
            cls.Weight += bmpFragment.Length + 16;
            cls.Blocks += 1024;
        }

        /// <summary>The astral blocks (1 024 code points each) that the ranges touch.</summary>
        private static long BlocksOf(List<(int Lo, int Hi)> astral)
        {
            long blocks = 0;
            foreach (var (lo, hi) in astral) blocks += ((hi - 0x10000) >> 10) - ((lo - 0x10000) >> 10) + 1;
            return blocks;
        }

        /// <summary>
        /// Adds <c>\p{name}</c> (or <c>\P{name}</c> when <paramref name="negate"/>) to a class. The BMP part uses the .NET
        /// property; the astral part comes from <see cref="UnicodeData"/> because .NET regexes only see UTF-16 code units.
        /// </summary>
        private static void AddProperty(CharClass cls, string name, bool negate)
        {
            bool block = name.StartsWith("Is", StringComparison.Ordinal) && name.Length > 2;
            List<(int Lo, int Hi)> astral = block ? UnicodeData.AstralBlock(name) : UnicodeData.AstralCategory(name);
            // Blocks use the .NET property inside the class; categories use the explicit Unicode 9.0 ranges.
            string? bmp = block ? (UnicodeData.IsAstralOnlyBlock(name) ? null : $"\\p{{{name}}}") : UnicodeData.BmpFragment(name);
            if (bmp is { Length: 0 }) bmp = null;
            if (!negate)
            {
                if (bmp != null) cls.Frags.Add(bmp);
                else if (astral.Count == 0) cls.Alts.Add("(?!)"); // matches nothing a string can contain (e.g. \p{Cs})
                cls.Astral.AddRange(astral);
                cls.Weight += (bmp?.Length ?? 0) + 16L * astral.Count;
                cls.Blocks += BlocksOf(astral);
            }
            else
            {
                cls.Alts.Add(bmp == null ? @"[^\uD800-\uDFFF]" : $"[^{bmp}\\uD800-\\uDFFF]");
                var complement = UnicodeData.ComplementAstral(astral);
                cls.Astral.AddRange(complement);
                cls.Weight += (bmp?.Length ?? 0) + 16L * astral.Count + 20;
                cls.Blocks += BlocksOf(complement);
            }
        }
    }
}
