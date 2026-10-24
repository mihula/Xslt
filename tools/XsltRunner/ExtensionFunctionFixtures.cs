using Xslt.XPath.Extensions;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace XsltRunner;

/// <summary>
/// EX7: the host extension functions of the runner's fixture mode (<c>--extension-fixtures</c>) and of the extension-function integration tests
/// (the file is linked into <c>tests/Xslt.Transform.Tests</c>). One namespace, <see cref="Namespace"/>, built through attribute discovery of
/// <see cref="Functions"/> (the static methods carry <c>[XPathFunction]</c>) plus two typed delegates. The set is immutable and shared.
/// The runner owns this namespace: it is not one of the vendor namespaces the W3C suite names (the only suite test that needs an extension
/// function, <c>misc/catalog/catalog-010</c>, needs the RELAX NG <c>schema-report</c> function, which these fixtures do not pretend to be).
/// </summary>
public static class ExtensionFunctionFixtures
{
    /// <summary>The namespace of every fixture function.</summary>
    public const string Namespace = "urn:xslt-runner:ext-fixtures";

    private static readonly Lazy<ExtensionFunctionSet> s_set = new(Create);

    /// <summary>The fixture set (built once).</summary>
    public static ExtensionFunctionSet Set => s_set.Value;

    private static ExtensionFunctionSet Create() => new ExtensionFunctionSetBuilder()
        .Type<Functions>()
        .Namespace(Namespace, ns => ns
            .Function("range", (long n) => Enumerable.Range(1, (int)n).Select(i => (long)i))
            .Function("upper", (string s) => s.ToUpperInvariant(), o => o.Deterministic().VisibleInDynamicEvaluation()))
        .Build();

    /// <summary>
    /// The functions as the dependency values of the W3C catalog write them: <c>Q{uri}local#arity</c>, one entry per supported arity.
    /// This is what the fixture mode's value rule of <see cref="SupportTable"/> checks an <c>extension-function</c> dependency against.
    /// </summary>
    public static IReadOnlySet<string> DependencyKeys(ExtensionFunctionSet set)
    {
        var keys = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var f in set.Functions)
        {
            int max = f.MaxArity < 0 ? f.MinArity : f.MaxArity;
            for (int a = f.MinArity; a <= max; a++) keys.Add($"Q{{{f.Namespace}}}{f.LocalName}#{a}");
        }
        return keys;
    }

    /// <summary>Static, stateless functions (no instance, no service). Every function says in its name what it demonstrates.</summary>
    [XPathNamespace(Namespace)]
    public sealed class Functions
    {
        /// <summary>Deterministic, so a call is allowed in <c>use-when</c>; also visible to <c>xsl:evaluate</c>.</summary>
        [XPathFunction("slug", Deterministic = true, VisibleInDynamicEvaluation = true, Description = "lower-case, spaces to hyphens")]
        public static string Slug(string s) => s.Trim().ToLowerInvariant().Replace(' ', '-');

        /// <summary>Exact decimal in, exact decimal out (away from zero, not banker's rounding).</summary>
        [XPathFunction("round-to", Deterministic = true)]
        public static decimal RoundTo(decimal value, int places) => Math.Round(value, places, MidpointRounding.AwayFromZero);

        /// <summary>An optional trailing parameter gives the arities 1 and 2; a sequence parameter is converted to an array.</summary>
        [XPathFunction("join", Deterministic = true)]
        public static string Join(string[] parts, string? separator = null) => string.Join(separator ?? "+", parts);

        /// <summary>A function with a node-free atomic signature that streaming analysis may treat as motionless.</summary>
        [XPathFunction("sum-weights", Deterministic = true, Streamability = ExtensionStreamability.Motionless)]
        public static double SumWeights(IReadOnlyList<double> weights) => weights.Sum();

        /// <summary>Reads the focus through <see cref="ExtensionContext"/>.</summary>
        [XPathFunction("focus")]
        public static string Focus(ExtensionContext context) =>
            context.HasContextItem ? context.ContextItem.StringValue + "@" + context.Position + "/" + context.Size : "none";

        /// <summary>A dictionary result becomes <c>map(xs:string, xs:integer)</c>.</summary>
        [XPathFunction("lengths", Deterministic = true)]
        public static Dictionary<string, long> Lengths(string[] words) =>
            words.Distinct(StringComparer.Ordinal).ToDictionary(w => w, w => (long)w.Length, StringComparer.Ordinal);

        /// <summary>A host exception: becomes XEXT0001 and is catchable by <c>xsl:try</c>.</summary>
        [XPathFunction("fail")]
        public static string Fail(string message) => throw new InvalidOperationException(message);

        /// <summary>A host exception that chooses its W3C-style code: passes through unchanged.</summary>
        [XPathFunction("fail-with-code")]
        public static string FailWithCode(string code) => throw new XPathDynamicException(code, "fixture failure");

        /// <summary>Not visible to dynamically evaluated code (the default).</summary>
        [XPathFunction("hidden-from-evaluate")]
        public static string Hidden(string s) => "hidden:" + s;

        /// <summary>The value of an <c>xs:integer</c> argument that does not fit <c>int</c>: FORG0001 by the mapping.</summary>
        [XPathFunction("to-int")]
        public static int ToInt(int value) => value;
    }
}
