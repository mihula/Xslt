using Xslt.XPath.Ast;

namespace Xslt.Transform.Streaming.Analysis;

/// <summary>How the table classifies a function name and arity.</summary>
internal enum FunctionClass
{
    /// <summary>Not a built-in of the XPath function namespaces (an extension or stylesheet function, or an unknown name): the analysis cannot say.</summary>
    NotBuiltIn,
    /// <summary>The usages are listed in the table (19.8.9: the exceptions to "absorption for every argument").</summary>
    Explicit,
    /// <summary>A built-in (or constructor) function without an entry: absorption for every argument.</summary>
    DefaultAbsorption,
}

/// <summary>The implicit operand a short call form adds: <c>.</c> (the context item) or <c>/</c> (the root of the context node's tree).</summary>
internal enum ImplicitArgument { None, ContextItem, Root }

/// <summary>
/// The function usage table of XSLT 3.0 section 19.8.9 and the Appendix (docs/streaming-analysis.md, 1.5), as data keyed by namespace, local
/// name and arity. Usage per argument: A absorption, I inspection, T transmission, N navigation. Anything not listed is absorption for every
/// argument (all constructor functions, <c>abs</c>, <c>concat</c>, <c>string</c>, <c>sum</c>, <c>copy-of</c>, <c>snapshot</c>, <c>trace/1</c>, ...).
/// Functions with rules of their own (current, last, position, root, fold-left, for-each, accumulator-*, ...) are listed in <see cref="HasSpecialRule"/>.
/// </summary>
internal static class FunctionStreamabilityTable
{
    public const string Fn = "http://www.w3.org/2005/xpath-functions";
    public const string Math = "http://www.w3.org/2005/xpath-functions/math";
    public const string Map = "http://www.w3.org/2005/xpath-functions/map";
    public const string Array = "http://www.w3.org/2005/xpath-functions/array";
    public const string Xs = "http://www.w3.org/2001/XMLSchema";

    private static readonly Dictionary<(string Ns, string Local, int Arity), Usage[]> Entries = [];
    private static readonly Dictionary<(string Local, int Arity), (int FullArity, ImplicitArgument Kind)> Implicit = [];

    /// <summary>The built-in functions whose result has at most one item (the crawling-to-striding rule of 19.8.1).</summary>
    public static readonly IReadOnlySet<string> ResultAtMostOne = new HashSet<string> { "head", "exactly-one", "zero-or-one" };

    /// <summary>Transmission functions: the static type of the result is the union of the types of their transmission arguments.</summary>
    public static readonly IReadOnlySet<string> Transmitting = new HashSet<string>
    { "head", "tail", "remove", "subsequence", "unordered", "zero-or-one", "one-or-more", "exactly-one", "trace", "insert-before", "outermost" };

    private static readonly HashSet<string> Special = new()
    {
        "current", "last", "position", "root", "fold-left", "for-each", "for-each-pair", "outermost",
        "accumulator-before", "accumulator-after", "current-group", "current-grouping-key", "current-merge-group", "current-merge-key",
    };

    /// <summary>True for the functions of the fn namespace that have a rule of their own in 19.8.9.</summary>
    public static bool HasSpecialRule(string ns, string local) => ns == Fn && Special.Contains(local);

    static FunctionStreamabilityTable()
    {
        // Inspection of one argument.
        foreach (var f in new[] { "base-uri", "boolean", "count", "document-uri", "empty", "exists", "generate-id", "has-children", "in-scope-prefixes",
                     "local-name", "name", "namespace-uri", "nilled", "node-name", "not", "transform" })
            Sig(Fn, f, "I");

        // Mixed usages.
        Sig(Fn, "apply", "A I");
        Sig(Fn, "document", "A I");
        Sig(Fn, "lang", "A I");
        Sig(Fn, "namespace-uri-for-prefix", "A I");
        Sig(Fn, "resolve-QName", "A I");
        Sig(Fn, "unparsed-entity-public-id", "A I");
        Sig(Fn, "unparsed-entity-uri", "A I");
        Sig(Fn, "json-doc", "A I");
        Sig(Fn, "json-to-xml", "A I");
        Sig(Fn, "parse-json", "A I");
        Sig(Fn, "xml-to-json", "A I");
        Sig(Fn, "load-xquery-module", "A I");
        Sig(Fn, "sort", "N"); Sig(Fn, "sort", "N A"); Sig(Fn, "sort", "N A I");
        Sig(Fn, "filter", "N I");
        Sig(Fn, "fold-left", "N A I");
        Sig(Fn, "fold-right", "N A I");
        Sig(Fn, "for-each", "N I");
        Sig(Fn, "for-each-pair", "N N I");
        Sig(Fn, "path", "N");
        Sig(Fn, "id", "A N");
        Sig(Fn, "idref", "A N");
        Sig(Fn, "element-with-id", "A N");
        Sig(Fn, "key", "A A N");
        Sig(Fn, "error", "A A N");
        Sig(Fn, "reverse", "N");
        Sig(Fn, "innermost", "N");

        // Transmission.
        foreach (var f in new[] { "head", "tail", "unordered", "zero-or-one", "one-or-more", "exactly-one", "outermost" }) Sig(Fn, f, "T");
        Sig(Fn, "remove", "T A");
        Sig(Fn, "subsequence", "T A"); Sig(Fn, "subsequence", "T A A");
        Sig(Fn, "trace", "T A");
        Sig(Fn, "insert-before", "T A T");

        // Arrays and maps: the array or map operand is inspected.
        Sig(Array, "append", "I N"); Sig(Array, "filter", "I I"); Sig(Array, "flatten", "A"); Sig(Array, "fold-left", "I N I");
        Sig(Array, "fold-right", "I N I"); Sig(Array, "for-each", "I I"); Sig(Array, "for-each-pair", "I I I"); Sig(Array, "get", "I A");
        Sig(Array, "head", "I"); Sig(Array, "insert-before", "I A N"); Sig(Array, "join", "I"); Sig(Array, "put", "I A N");
        Sig(Array, "remove", "I A"); Sig(Array, "reverse", "I"); Sig(Array, "size", "I");
        Sig(Array, "sort", "I"); Sig(Array, "sort", "I A"); Sig(Array, "sort", "I A I");
        Sig(Array, "subarray", "I A"); Sig(Array, "subarray", "I A A"); Sig(Array, "tail", "I");
        Sig(Map, "contains", "I A"); Sig(Map, "entry", "A N"); Sig(Map, "find", "I A"); Sig(Map, "for-each", "I I"); Sig(Map, "get", "I A");
        Sig(Map, "keys", "I"); Sig(Map, "merge", "I"); Sig(Map, "merge", "I I"); Sig(Map, "put", "I A N"); Sig(Map, "remove", "I A"); Sig(Map, "size", "I");

        // Short forms that add the context item (or its root) as the last operand: f(x) is f(x, .), key(x, y) is key(x, y, /).
        foreach (var f in new[] { "base-uri", "data", "document-uri", "generate-id", "has-children", "local-name", "name", "namespace-uri", "nilled",
                     "node-name", "normalize-space", "number", "path", "root", "string", "string-length" })
            Implicit[(f, 0)] = (1, ImplicitArgument.ContextItem);
        Implicit[("id", 1)] = (2, ImplicitArgument.ContextItem);
        Implicit[("idref", 1)] = (2, ImplicitArgument.ContextItem);
        Implicit[("element-with-id", 1)] = (2, ImplicitArgument.ContextItem);
        Implicit[("lang", 1)] = (2, ImplicitArgument.ContextItem);
        Implicit[("key", 2)] = (3, ImplicitArgument.Root);
        Implicit[("unparsed-entity-uri", 1)] = (2, ImplicitArgument.Root);
        Implicit[("unparsed-entity-public-id", 1)] = (2, ImplicitArgument.Root);
        // fn:error() and its short forms also add the context item in the specification; the analysis does not (a doubtful case is accepted).
    }

    private static void Sig(string ns, string local, string usages)
    {
        var u = usages.Split(' ').Select(s => s switch
        {
            "A" => Usage.Absorption, "I" => Usage.Inspection, "T" => Usage.Transmission, "N" => Usage.Navigation,
            _ => throw new FormatException(s),
        }).ToArray();
        Entries[(ns, local, u.Length)] = u;
    }

    /// <summary>The classification of a function name and arity (a short form that adds an implicit operand is classified by its full form).</summary>
    public static FunctionClass Classify(string ns, string local, int arity)
    {
        if (Entries.ContainsKey((ns, local, arity))) return FunctionClass.Explicit;
        if (Implicit.TryGetValue((local, arity), out var imp) && ns == Fn && Entries.ContainsKey((ns, local, imp.FullArity))) return FunctionClass.Explicit;
        if (ns == Fn || ns == Math) return FunctionClass.DefaultAbsorption;
        if (ns == Xs && arity == 1) return FunctionClass.DefaultAbsorption;
        return FunctionClass.NotBuiltIn;
    }

    /// <summary>The usage of each argument of the call as written, or null if the function is not a built-in. Beyond the listed arguments (concat) the usage is absorption.</summary>
    public static Usage[]? ArgumentUsages(string ns, string local, int arity)
    {
        if (Entries.TryGetValue((ns, local, arity), out var u)) return u;
        if (Implicit.TryGetValue((local, arity), out var imp) && ns == Fn && Entries.TryGetValue((ns, local, imp.FullArity), out var full)) return full;
        return Classify(ns, local, arity) == FunctionClass.NotBuiltIn ? null : Enumerable.Repeat(Usage.Absorption, arity).ToArray();
    }

    /// <summary>The implicit operand a short form adds, with the arity of the full form; null when the call has all its operands.</summary>
    public static (int FullArity, ImplicitArgument Kind)? ImplicitOperand(string ns, string local, int arity) =>
        ns == Fn && Implicit.TryGetValue((local, arity), out var imp) && Entries.ContainsKey((ns, local, imp.FullArity)) ? imp
        : ns == Fn && Implicit.TryGetValue((local, arity), out imp) ? (imp.FullArity, imp.Kind) : null;

    /// <summary>True for the XPath functions whose one-argument form is applied to the context item when called with no argument (a "focus-dependent" function with the zero-argument form).</summary>
    public static bool IsFocusDependent(string ns, string local, int arity) =>
        ns == Fn && ((Implicit.ContainsKey((local, arity)) && local != "error") || (arity == 0 && (local is "position" or "last")));

    /// <summary>The names the table lists explicitly (for coverage tests).</summary>
    public static IEnumerable<(string Ns, string Local, int Arity)> ExplicitEntries => Entries.Keys;
}
