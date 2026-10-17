using System.Text;
using System.Xml.Linq;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

namespace Qt3Runner;

/// <summary>An assertion tree node from a test-case result element.</summary>
public sealed class Assertion
{
    public string Kind { get; init; } = "";
    public string Text { get; init; } = "";
    public Dictionary<string, string> Attrs { get; } = new(StringComparer.Ordinal);
    public List<Assertion> Children { get; } = [];
    public string BaseDir { get; init; } = "";

    public string? Attr(string name) => Attrs.GetValueOrDefault(name);

    public static Assertion Parse(XElement e, string baseDir)
    {
        var a = new Assertion { Kind = e.Name.LocalName, Text = e.Value, BaseDir = baseDir };
        foreach (var at in e.Attributes()) a.Attrs[at.Name.LocalName] = at.Value;
        foreach (var c in e.Elements()) a.Children.Add(Parse(c, baseDir));
        return a;
    }
}

public enum Verdict { Pass, Fail, Unsupported }

/// <param name="Kind">For Fail: the failing leaf assertion, e.g. "assert-eq" or "error:XPST0003". For Unsupported: the unsupported assertion kind.</param>
public readonly record struct AssertOutcome(Verdict Verdict, string Kind = "", string Detail = "")
{
    public static readonly AssertOutcome Pass = new(Verdict.Pass);
}

/// <summary>What the test produced: either a result sequence or an error code.</summary>
public sealed class ActualResult
{
    public XdmSequence Sequence { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }
    /// <summary>Serialization parameters the query itself declares (<c>declare option output:*</c>); null = Serialization 3.1 defaults.</summary>
    public Xslt.XPath.Serialization31.SerializationParameters? SerializationParameters { get; init; }
    /// <summary>The engine's own query-output serializer (XQ7: the query's output declarations and parameter document); null for engines without one.</summary>
    public Func<XdmSequence, string>? Serializer { get; init; }
    public bool IsError => ErrorCode != null;
}

/// <summary>
/// Assertion evaluation. The harness' OWN logic is limited to: error-code matching, count, string-value joining, effective boolean value
/// of boolean assertions, the XML canonicalizer for assert-xml, and combinators (all-of/any-of/not). Everything else
/// (assert-eq, assert-deep-eq, assert, assert-type, assert-permutation pairing) is evaluated BY THE ENGINE UNDER TEST with
/// $result bound, so engine bugs can influence those verdicts.
/// </summary>
public sealed class AssertionEvaluator(StaticContext baseStatic, DynamicContext baseDynamic, IReadOnlySet<QName> envVars)
{
    private static readonly QName ResultVar = new("", "result");

    public AssertOutcome Evaluate(Assertion a, ActualResult actual)
    {
        try { return EvaluateCore(a, actual); }
        catch (XPathDynamicException ex) { return new(Verdict.Fail, a.Kind, $"assertion XPath failed: {ex.Message}"); }
        catch (XPathStaticException ex) { return new(Verdict.Fail, a.Kind, $"assertion XPath failed to compile: {ex.Message}"); }
    }

    private AssertOutcome EvaluateCore(Assertion a, ActualResult actual)
    {
        switch (a.Kind)
        {
            case "all-of":
            {
                AssertOutcome unsupported = default; bool anyUnsupported = false;
                foreach (var c in a.Children)
                {
                    var o = Evaluate(c, actual);
                    if (o.Verdict == Verdict.Fail) return o;
                    if (o.Verdict == Verdict.Unsupported && !anyUnsupported) { unsupported = o; anyUnsupported = true; }
                }
                return anyUnsupported ? unsupported : AssertOutcome.Pass;
            }
            case "any-of":
            {
                AssertOutcome firstFail = default; bool anyFail = false; AssertOutcome unsupported = default; bool anyUnsupported = false;
                foreach (var c in a.Children)
                {
                    var o = Evaluate(c, actual);
                    if (o.Verdict == Verdict.Pass) return o;
                    if (o.Verdict == Verdict.Fail && !anyFail) { firstFail = o; anyFail = true; }
                    if (o.Verdict == Verdict.Unsupported && !anyUnsupported) { unsupported = o; anyUnsupported = true; }
                }
                if (anyUnsupported) return unsupported;
                return anyFail ? firstFail : new(Verdict.Fail, "any-of", "no alternatives");
            }
            case "not":
            {
                if (a.Children.Count != 1) return new(Verdict.Unsupported, "not", "not without single child");
                var o = Evaluate(a.Children[0], actual);
                return o.Verdict switch
                {
                    Verdict.Pass => new(Verdict.Fail, "not:" + a.Children[0].Kind, "negated assertion held"),
                    Verdict.Fail => AssertOutcome.Pass,
                    _ => o,
                };
            }
            case "error":
            {
                var expected = a.Attr("code") ?? "*";
                if (!actual.IsError) return new(Verdict.Fail, "error:" + expected, "expected an error but got a result");
                if (expected == "*" || NormalizeCode(expected) == NormalizeCode(actual.ErrorCode!)) return AssertOutcome.Pass;
                return new(Verdict.Fail, "error:" + expected, $"expected error {expected}, got {actual.ErrorCode}");
            }
            case "assert-serialization-error":
                return SerializationError(a, actual);
        }

        if (actual.IsError) return new(Verdict.Fail, a.Kind, $"expected a result, got error {actual.ErrorCode}: {actual.ErrorMessage}");
        var result = actual.Sequence;

        switch (a.Kind)
        {
            case "assert-true":
                return IsSingleBoolean(result, true) ? AssertOutcome.Pass : new(Verdict.Fail, a.Kind, "result is not xs:boolean true: " + Describe(result));
            case "assert-false":
                return IsSingleBoolean(result, false) ? AssertOutcome.Pass : new(Verdict.Fail, a.Kind, "result is not xs:boolean false: " + Describe(result));
            case "assert-empty":
                return result.IsEmpty ? AssertOutcome.Pass : new(Verdict.Fail, a.Kind, "result is not empty: " + Describe(result));
            case "assert-count":
            {
                int n = int.Parse(a.Text.Trim());
                return result.Count == n ? AssertOutcome.Pass : new(Verdict.Fail, a.Kind, $"expected count {n}, got {result.Count}");
            }
            case "assert-string-value":
            {
                bool norm = string.Equals(a.Attr("normalize-space"), "true", StringComparison.OrdinalIgnoreCase);
                var got = StringValue(result); var exp = a.Text;
                if (norm) { got = NormalizeSpace(got); exp = NormalizeSpace(exp); }
                return got == exp ? AssertOutcome.Pass : new(Verdict.Fail, a.Kind, $"expected '{Trunc(exp)}', got '{Trunc(got)}'");
            }
            case "assert-eq":
                return XPathBool(a, $"$result eq ({a.Text})", result);
            case "assert-deep-eq":
                return XPathBool(a, $"fn:deep-equal($result, ({a.Text}))", result);
            case "assert":
                return XPathBool(a, a.Text, result);
            case "assert-type":
                return XPathBool(a, $"$result instance of {a.Text}", result);
            case "assert-permutation":
                return Permutation(a, result);
            case "assert-xml":
                return AssertXml(a, result);
            case "serialization-matches":
            case "assert-serialization":
                return Serialization(a, result, actual);
            default:
                return new(Verdict.Unsupported, a.Kind, "unknown assertion element");
        }
    }

    private static string NormalizeCode(string code)
    {
        int i = code.LastIndexOf(':');
        if (i >= 0) code = code[(i + 1)..];
        i = code.LastIndexOf('}');
        return i >= 0 ? code[(i + 1)..] : code;
    }

    private static bool IsSingleBoolean(XdmSequence s, bool value) =>
        s.Count == 1 && s[0] is IAtomicValue { Type: XsType.Boolean } b && b.StringValue == (value ? "true" : "false");

    public static string StringValue(ISequence s)
    {
        var sb = new StringBuilder();
        bool first = true;
        foreach (var i in s) { if (!first) sb.Append(' '); first = false; sb.Append(i.StringValue); }
        return sb.ToString();
    }

    public static string NormalizeSpace(string s) => string.Join(' ', s.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));

    private static string Trunc(string s) => s.Length <= 80 ? s : s[..80] + "...";

    private static string Describe(XdmSequence s)
    {
        var sb = new StringBuilder();
        int n = 0;
        foreach (var i in s)
        {
            if (n++ > 0) sb.Append(", ");
            if (n > 5) { sb.Append("..."); break; }
            sb.Append(i is IAtomicValue av ? $"{av.Type}({i.StringValue})" : i is XdmFunctionItem fi ? $"function(arity {fi.Arity}, {(fi is XdmArray ar ? "array size " + ar.Size : "item")})" : $"node({Trunc(i.StringValue)})");
        }
        return Trunc(sb.ToString());
    }

    // A single result item is also the context item of the assertion expression when the environment has none (module tests assert with /result/...).
    private DynamicContext WithResult(XdmSequence result)
    {
        var d = baseDynamic.WithVariable(ResultVar, result);
        return result.Count == 1 && d.ContextItem == null ? d.WithFocus(result[0], 1, 1) : d;
    }

    private StaticContext AssertStatic()
    {
        var names = new HashSet<QName>(envVars) { ResultVar };
        return baseStatic.WithVariables(names);
    }

    private AssertOutcome XPathBool(Assertion a, string xpath, XdmSequence result)
    {
        var expr = XPathExpression.Compile(xpath, AssertStatic());
        var v = expr.Evaluate(WithResult(result));
        return Atomics.EffectiveBooleanValue(v) ? AssertOutcome.Pass : new(Verdict.Fail, a.Kind, $"{a.Kind} false for result {Describe(result)}");
    }

    private AssertOutcome Permutation(Assertion a, XdmSequence result)
    {
        var sc = AssertStatic().WithVariables([ResultVar, new QName("", "a"), new QName("", "b")]);
        var expected = XPathExpression.Compile($"({a.Text})", AssertStatic()).Evaluate(WithResult(result));
        if (expected.Count != result.Count) return new(Verdict.Fail, a.Kind, $"expected {expected.Count} items, got {result.Count}");
        var eq = XPathExpression.Compile("fn:deep-equal($a, $b)", sc);
        var used = new bool[expected.Count];
        foreach (var item in result)
        {
            bool found = false;
            for (int j = 0; j < expected.Count && !found; j++)
            {
                if (used[j]) continue;
                var ctx = baseDynamic.WithVariable(new QName("", "a"), item).WithVariable(new QName("", "b"), expected[j]);
                if (Atomics.EffectiveBooleanValue(eq.Evaluate(ctx))) { used[j] = true; found = true; }
            }
            if (!found) return new(Verdict.Fail, a.Kind, "item not in expected permutation: " + Describe(XdmSequence.Of(item)));
        }
        return AssertOutcome.Pass;
    }

    // ------------------------------------------------------------------ serialization assertions

    private static readonly QName SerVar = new("", "ser"), PatVar = new("", "pat"), FlagsVar = new("", "flg");

    /// <summary>Serializes with the query's declared parameters (default: Serialization 3.1 defaults). Throws the engine's serialization error.</summary>
    private static string Serialize(XdmSequence result, ActualResult actual) =>
        actual.Serializer != null ? actual.Serializer(result) :
        Xslt.XPath.Serialization31.Serializer31.Serialize(result, actual.SerializationParameters ?? new Xslt.XPath.Serialization31.SerializationParameters());

    private static string ExpectedText(Assertion a)
    {
        var file = a.Attr("file");
        return file != null ? File.ReadAllText(Path.GetFullPath(Path.Combine(a.BaseDir, file))) : a.Text;
    }

    /// <summary>serialization-matches: the serialized result matches the regular expression (matched by the engine's own fn:matches); assert-serialization: it equals the expected text.</summary>
    private AssertOutcome Serialization(Assertion a, XdmSequence result, ActualResult actual)
    {
        string ser;
        try { ser = Serialize(result, actual); }
        catch (XPathDynamicException ex) { return new(Verdict.Fail, a.Kind, $"serialization failed: {ex.ErrorCode}: {ex.Message}"); }
        catch (XPathStaticException ex) { return new(Verdict.Fail, a.Kind, $"serialization failed: {ex.ErrorCode}: {ex.Message}"); }
        string expected = ExpectedText(a);
        if (a.Kind == "assert-serialization")
        {
            bool norm = string.Equals(a.Attr("normalize-space"), "true", StringComparison.OrdinalIgnoreCase);
            var g = norm ? NormalizeSpace(ser) : ser; var e = norm ? NormalizeSpace(expected) : expected;
            return g == e ? AssertOutcome.Pass : new(Verdict.Fail, a.Kind, $"expected '{Trunc(e)}', got '{Trunc(g)}'");
        }
        var names = new HashSet<QName>(envVars) { SerVar, PatVar, FlagsVar };
        var expr = XPathExpression.Compile("fn:matches($ser, $pat, $flg)", baseStatic.WithVariables(names));
        var dyn = baseDynamic.WithVariable(SerVar, XsString.Of(ser)).WithVariable(PatVar, XsString.Of(expected)).WithVariable(FlagsVar, XsString.Of(a.Attr("flags") ?? ""));
        return Atomics.EffectiveBooleanValue(expr.Evaluate(dyn)) ? AssertOutcome.Pass
            : new(Verdict.Fail, a.Kind, $"serialization '{Trunc(ser)}' does not match /{Trunc(expected)}/");
    }

    /// <summary>
    /// assert-serialization-error: serializing the result raises the expected error. An error the query itself raises with the expected
    /// code also counts (the engine may detect an invalid <c>output:*</c> declaration before serialization).
    /// </summary>
    private AssertOutcome SerializationError(Assertion a, ActualResult actual)
    {
        var expected = a.Attr("code") ?? "*";
        string? got;
        if (actual.IsError) got = actual.ErrorCode;
        else
        {
            try { Serialize(actual.Sequence, actual); return new(Verdict.Fail, a.Kind + ":" + expected, "expected a serialization error but serialization succeeded"); }
            catch (XPathDynamicException ex) { got = ex.ErrorCode; }
            catch (XPathStaticException ex) { got = ex.ErrorCode; }
        }
        return expected == "*" || NormalizeCode(expected) == NormalizeCode(got!) ? AssertOutcome.Pass
            : new(Verdict.Fail, a.Kind + ":" + expected, $"expected serialization error {expected}, got {got}");
    }

    // ------------------------------------------------------------------ assert-xml (harness-side canonical comparison)

    private AssertOutcome AssertXml(Assertion a, XdmSequence result)
    {
        string actualCanon;
        try { actualCanon = CanonSequence(result); }
        catch (NotSupportedException ex) { return new(Verdict.Unsupported, a.Kind, ex.Message); }

        string expectedCanon;
        try
        {
            // The expected XML is a fragment (zero or more top-level nodes), so wrap it in a root element, files included.
            var file = a.Attr("file");
            string frag = file != null ? File.ReadAllText(Path.GetFullPath(Path.Combine(a.BaseDir, file))) : a.Text;
            frag = System.Text.RegularExpressions.Regex.Replace(frag, @"^\s*<\?xml[^>]*\?>", "");
            var doc = XdmTreeBuilder.Parse("<root>" + frag + "</root>", new() { AllowDtd = true });
            var sb = new StringBuilder();
            INode top = doc.Root.Children.First(); // the wrapper <root>
            // Whitespace around the top-level nodes of the expected fragment (CDATA formatting) is not significant.
            bool hasNonText = top.Children.Any(c => c.Kind != NodeKind.Text);
            foreach (var c in top.Children)
                if (!(hasNonText && c.Kind == NodeKind.Text && string.IsNullOrWhiteSpace(c.StringValue))) Canon(c, sb);
            expectedCanon = sb.ToString();
        }
        catch (Exception ex) when (ex is System.Xml.XmlException or IOException or NotSupportedException)
        {
            return new(Verdict.Unsupported, a.Kind, "expected XML could not be parsed: " + ex.Message);
        }
        return actualCanon == expectedCanon ? AssertOutcome.Pass
            : new(Verdict.Fail, a.Kind, $"expected {Trunc(expectedCanon)}, got {Trunc(actualCanon)}");
    }

    public static string CanonSequence(XdmSequence s)
    {
        var sb = new StringBuilder();
        bool prevAtomic = false;
        foreach (var item in s)
        {
            if (item is INode n) { Canon(n, sb); prevAtomic = false; }
            else
            {
                if (prevAtomic) sb.Append(' ');
                AppendText(sb, item.StringValue);
                prevAtomic = true;
            }
        }
        return sb.ToString();
    }

    /// <summary>Canonical form: expanded names, sorted attributes, no namespace declarations, escaped text.</summary>
    public static void Canon(INode n, StringBuilder sb)
    {
        switch (n.Kind)
        {
            case NodeKind.Document:
                foreach (var c in n.Children) Canon(c, sb);
                break;
            case NodeKind.Element:
                sb.Append('<').Append(Expanded(n.Name));
                foreach (var at in n.Attributes.OrderBy(x => Expanded(x.Name), StringComparer.Ordinal))
                {
                    sb.Append(' ').Append(Expanded(at.Name)).Append("=\"");
                    AppendText(sb, at.StringValue);
                    sb.Append('"');
                }
                sb.Append('>');
                foreach (var c in n.Children) Canon(c, sb);
                sb.Append("</").Append(Expanded(n.Name)).Append('>');
                break;
            case NodeKind.Text: AppendText(sb, n.StringValue); break;
            case NodeKind.Comment: sb.Append("<!--").Append(n.StringValue).Append("-->"); break;
            case NodeKind.ProcessingInstruction: sb.Append("<?").Append(n.Name.Local).Append(' ').Append(n.StringValue).Append("?>"); break;
            default: throw new NotSupportedException($"cannot serialize a {n.Kind} node");
        }
    }

    private static string Expanded(QName q) => q.Namespace.Length == 0 ? q.Local : "{" + q.Namespace + "}" + q.Local;

    private static void AppendText(StringBuilder sb, string s)
    {
        foreach (var ch in s)
            sb.Append(ch switch { '&' => "&amp;", '<' => "&lt;", '>' => "&gt;", '"' => "&quot;", '\r' => "&#13;", _ => ch.ToString() });
    }
}
