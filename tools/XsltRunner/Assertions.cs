using System.Text;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace XsltRunner;

public enum Verdict { Pass, Fail, Unsupported }

/// <param name="Kind">For Fail: the failing leaf assertion, e.g. "assert-xml" or "error:XTSE0010". For Unsupported: the unsupported assertion kind.</param>
public readonly record struct AssertOutcome(Verdict Verdict, string Kind = "", string Detail = "")
{
    public static readonly AssertOutcome Pass = new(Verdict.Pass);
}

/// <summary>What the transformation produced: an error code, or output plus the captured messages and secondary result documents.</summary>
public sealed class ActualResult
{
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }
    public OutputDocument? Output { get; init; }
    /// <summary>SC11b (<c>--schema</c>): the schemas of the stylesheet, in scope for the XPath assertions (schema-element tests on the typed result tree).</summary>
    internal Xslt.XPath.Schema.ISchemaContext? Schema { get; init; }
    public IReadOnlyList<(Uri Uri, OutputDocument Doc)> ResultDocuments { get; init; } = [];
    public IReadOnlyList<string> Messages { get; init; } = [];
    /// <summary>The warnings the processor reported (assert-warning).</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
    /// <summary>Base output URI; relative <c>assert-result-document/@uri</c> values are resolved against it.</summary>
    public Uri? BaseOutputUri { get; init; }
    /// <summary>The test asked for the raw result sequence (output tree="no").</summary>
    public bool RawRequested { get; init; }
    public bool IsError => ErrorCode != null;
}

/// <summary>
/// Assertion evaluation, in the order of value: error code, assert-xml, assert-string-value, assert (XPath, evaluated by this repository's XPath engine
/// with $result bound), serialization-matches, assert-serialization, assert-message, assert-serialization-error, assert-result-document and the
/// containers all-of / any-of / not. Kinds that are not handled yield <see cref="Verdict.Unsupported"/> (the test is skipped with a reason, never failed).
/// </summary>
public sealed class AssertionEvaluator
{
    private static readonly QName ResultVar = new("", "result");

    /// <summary>The XPath language level of the assertions: 3.1 when running at XSLT level 30 (the W3C 3.0 tests use ||, ! and other 3.x syntax).</summary>
    public static XPathLanguageVersion Language { get; set; } = XPathLanguageVersion.XPath20;

    private readonly bool _xpath31;

    /// <param name="xpath31">Evaluate the XPath assertions of the catalog under XPath 3.1 (the XSLT 3.0 run); the XSLT 2.0 run keeps XPath 2.0.</param>
    public AssertionEvaluator(bool xpath31 = false) { _xpath31 = xpath31; }

    public AssertOutcome Evaluate(Assertion a, ActualResult actual) => Evaluate(a, actual, actual.Output);

    private AssertOutcome Evaluate(Assertion a, ActualResult actual, OutputDocument? subject)
    {
        try { return EvaluateCore(a, actual, subject); }
        catch (XPathErrorException ex) { return new(Verdict.Fail, a.Kind, $"assertion XPath failed: {ex.ErrorCode}: {ex.Message}"); }
        catch (EngineErrorException ex) { return new(Verdict.Fail, a.Kind, $"serialization failed: {ex.Code}: {ex.Message}"); }
    }

    private AssertOutcome EvaluateCore(Assertion a, ActualResult actual, OutputDocument? subject)
    {
        switch (a.Kind)
        {
            case "all-of":
            {
                AssertOutcome unsupported = default; bool anyUnsupported = false;
                foreach (var c in a.Children)
                {
                    var o = Evaluate(c, actual, subject);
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
                    var o = Evaluate(c, actual, subject);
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
                var o = Evaluate(a.Children[0], actual, subject);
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
                // A serialization error (SE..xxxx) surfaces when the result is serialized: the serializer runs lazily, so run it here.
                if (!actual.IsError && expected.StartsWith("SE", StringComparison.Ordinal) && actual.Output?.Serializer is { } lazy)
                {
                    try { lazy(); }
                    catch (EngineErrorException ex)
                    {
                        return expected == "*" || NormalizeCode(expected) == NormalizeCode(ex.Code) ? AssertOutcome.Pass
                            : new(Verdict.Fail, "error:" + expected, $"expected error {expected}, got {ex.Code}");
                    }
                }
                if (!actual.IsError) return new(Verdict.Fail, "error:" + expected, "expected an error but got a result");
                if (expected == "*" || NormalizeCode(expected) == NormalizeCode(actual.ErrorCode!)) return AssertOutcome.Pass;
                return new(Verdict.Fail, "error:" + expected, $"expected error {expected}, got {actual.ErrorCode}");
            }
            case "assert-serialization-error":
                return SerializationError(a, actual);
        }

        if (actual.IsError) return new(Verdict.Fail, a.Kind, $"expected a result, got error {actual.ErrorCode}: {actual.ErrorMessage}");

        switch (a.Kind)
        {
            case "assert-message": return Message(a, actual);
            case "assert-warning":
                return actual.Warnings.Count > 0 ? AssertOutcome.Pass : new(Verdict.Fail, a.Kind, "no warning was reported");
            case "assert-result-document": return ResultDocument(a, actual);
        }

        if (subject == null) return new(Verdict.Fail, a.Kind, "no result");
        switch (a.Kind)
        {
            case "assert-xml": return AssertXml(a, subject);
            case "assert-string-value":
            {
                if (subject.Tree == null) return new(Verdict.Unsupported, a.Kind, "engine delivered no result tree");
                // The catalog schema declares normalize-space with default "true" for assert-string-value.
                bool norm = !string.Equals(a.Attr("normalize-space"), "false", StringComparison.OrdinalIgnoreCase);
                var got = subject.Tree.StringValue; var exp = a.Text;
                if (norm) { got = NormalizeSpace(got); exp = NormalizeSpace(exp); }
                return got == exp ? AssertOutcome.Pass : new(Verdict.Fail, a.Kind, $"expected '{Trunc(exp)}', got '{Trunc(got)}'");
            }
            case "assert" when subject.Items != null && subject.Tree != null && actual.RawRequested:
            {
                // output tree="no": result-var is the raw result sequence of the initial template or function.
                var rsc = StaticFor(a, [ResultVar], actual.Schema);
                var rctx = new DynamicContext().SetVariable(ResultVar, subject.Items);
                return Atomics.EffectiveBooleanValue(XPathExpression.Compile(a.Text, rsc).Evaluate(rctx)) ? AssertOutcome.Pass : new(Verdict.Fail, a.Kind, "assert is false: " + Trunc(a.Text.Trim()));
            }
            case "assert":
            {
                if (subject.Tree == null) return new(Verdict.Unsupported, a.Kind, "engine delivered no result tree");
                var sc = StaticFor(a, [ResultVar], actual.Schema);
                var expr = XPathExpression.Compile(a.Text, sc);
                var ctx = new DynamicContext(subject.Tree).SetVariable(ResultVar, subject.Tree);
                return Atomics.EffectiveBooleanValue(expr.Evaluate(ctx)) ? AssertOutcome.Pass : new(Verdict.Fail, a.Kind, "assert is false: " + Trunc(a.Text.Trim()));
            }
            case "assert-count" or "assert-type" or "assert-deep-eq" or "assert-empty" or "assert-eq" when subject.Items != null:
            {
                // A sequence result (the initial function): the assertion is evaluated over the items, with $result bound to them.
                string expression = a.Kind switch
                {
                    "assert-count" => "count($result) = " + a.Text,
                    "assert-type" => "$result instance of " + a.Text,
                    "assert-deep-eq" => "deep-equal($result, (" + a.Text + "))",
                    "assert-empty" => "empty($result)",
                    _ => "$result eq (" + a.Text + ")",
                };
                var sc = StaticFor(a, [ResultVar], actual.Schema);
                var ctx = new DynamicContext().SetVariable(ResultVar, subject.Items);
                return Atomics.EffectiveBooleanValue(XPathExpression.Compile(expression, sc).Evaluate(ctx)) ? AssertOutcome.Pass : new(Verdict.Fail, a.Kind, $"{a.Kind} is false: " + Trunc(a.Text.Trim()));
            }
            case "assert-eq":
            {
                // The result (a tree, or a message body) is atomized, so for text-only content this compares its string value
                // with the value of the expression: $result eq (expression).
                if (subject.Tree == null) return new(Verdict.Unsupported, a.Kind, "engine delivered no result tree");
                var sc = StaticFor(a, [ResultVar], actual.Schema);
                var expr = XPathExpression.Compile("$result eq (" + a.Text + ")", sc);
                var ctx = new DynamicContext(subject.Tree).SetVariable(ResultVar, subject.Tree);
                return Atomics.EffectiveBooleanValue(expr.Evaluate(ctx)) ? AssertOutcome.Pass : new(Verdict.Fail, a.Kind, "assert-eq is false: " + Trunc(a.Text.Trim()));
            }
            case "serialization-matches": return SerializationMatches(a, subject);
            case "assert-serialization": return AssertSerialization(a, subject);
            default:
                return new(Verdict.Unsupported, a.Kind, "unsupported assertion kind");
        }
    }

    // ------------------------------------------------------------------ helpers

    private StaticContext StaticFor(Assertion a, IEnumerable<QName> vars, Xslt.XPath.Schema.ISchemaContext? schema = null)
    {
        var b = StaticContext.CreateBuilder().Functions(XmlBaseFunctions.Library).LanguageVersion(_xpath31 ? XPathLanguageVersion.XPath31 : Language);
        foreach (var (p, u) in a.Namespaces) b.AddNamespace(p, u);
        foreach (var v in vars) b.AddVariable(v);
        var built = b.Build();
        return schema == null ? built : built.WithSchema(schema);   // SC11b: assertions on a typed result tree see the schema of the environment
    }

    public static string NormalizeCode(string code)
    {
        int i = code.LastIndexOf(':');
        if (i >= 0) code = code[(i + 1)..];
        i = code.LastIndexOf('}');
        return i >= 0 ? code[(i + 1)..] : code;
    }

    public static string NormalizeSpace(string s) => string.Join(' ', s.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));

    private static string Trunc(string s) => s.Length <= 100 || Environment.GetEnvironmentVariable("XSLTRUNNER_FULL") == "1" ? s : s[..100] + "...";

    private static string ExpectedText(Assertion a)
    {
        var file = a.Attr("file");
        if (file == null) return a.Text;
        return ReadExpectedFile(Path.GetFullPath(Path.Combine(a.BaseDir, file.Replace('/', Path.DirectorySeparatorChar))), a.Attr("encoding"));
    }

    /// <summary>
    /// Reads an expected-result file. The catalog schema says the <c>encoding</c> attribute of assert-serialization "describes the encoding
    /// of the file"; without it the encoding of an XML file is its declaration (UTF-8 otherwise; a byte order mark wins).
    /// Line endings are normalised to LF: the suite stores its files with LF and a checkout with core.autocrlf converts them.
    /// </summary>
    public static string ReadExpectedFile(string path, string? encodingName)
    {
        var bytes = File.ReadAllBytes(path);
        var enc = encodingName != null ? Encoding.GetEncoding(encodingName) : DeclaredEncoding(bytes) ?? new UTF8Encoding(false);
        using var reader = new StreamReader(new MemoryStream(bytes), enc, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd().Replace("\r\n", "\n");
    }

    private static Encoding? DeclaredEncoding(byte[] bytes)
    {
        // The XML declaration is ASCII-compatible in every encoding the suite uses for files (UTF-16 has a byte order mark and wins anyway).
        var head = Encoding.Latin1.GetString(bytes, 0, Math.Min(bytes.Length, 200));
        var m = System.Text.RegularExpressions.Regex.Match(head, @"^\s*<\?xml[^>]*?encoding\s*=\s*[""']([A-Za-z0-9._-]+)[""']");
        if (!m.Success) return null;
        try { return Encoding.GetEncoding(m.Groups[1].Value); } catch (ArgumentException) { return null; }
    }

    // ------------------------------------------------------------------ assert-xml

    private static AssertOutcome AssertXml(Assertion a, OutputDocument subject)
    {
        bool ignorePrefixes = string.Equals(a.Attr("ignore-prefixes"), "true", StringComparison.OrdinalIgnoreCase);
        string actualCanon;
        try
        {
            INode tree = subject.Tree ?? (subject.Serializer != null ? XmlCompare.ParseFragment(subject.Serializer()) : throw new NotSupportedException("no result"));
            actualCanon = XmlCompare.CanonOf(tree, ignorePrefixes);
        }
        catch (NotSupportedException ex) { return new(Verdict.Unsupported, a.Kind, ex.Message); }
        catch (System.Xml.XmlException ex) { return new(Verdict.Fail, a.Kind, "serialized result is not well-formed XML: " + ex.Message); }

        string expectedCanon;
        try
        {
            var expectedText = ExpectedText(a);
            // An expected file is a document: whitespace before and after its document element is not content (inline fragments are exact).
            if (a.Attr("file") != null) expectedText = expectedText.Trim();
            expectedCanon = XmlCompare.CanonOf(XmlCompare.ParseFragment(expectedText), ignorePrefixes);
        }
        catch (Exception ex) when (ex is System.Xml.XmlException or IOException or NotSupportedException)
        {
            return new(Verdict.Unsupported, a.Kind, "expected XML could not be read: " + ex.Message);
        }
        if (actualCanon == expectedCanon) return AssertOutcome.Pass;
        return new(Verdict.Fail, a.Kind, $"expected {Trunc(expectedCanon)}, got {Trunc(actualCanon)}" + FirstDifference(expectedCanon, actualCanon));
    }

    /// <summary>For long values the first 100 characters often agree: say where the two canonical forms first differ.</summary>
    public static string FirstDifference(string expected, string actual)
    {
        if (expected.Length <= 100 && actual.Length <= 100) return "";
        int i = 0;
        while (i < expected.Length && i < actual.Length && expected[i] == actual[i]) i++;
        static string Around(string s, int at) => s.Substring(Math.Max(0, at - 20), Math.Min(s.Length, at + 30) - Math.Max(0, at - 20)).Replace("\n", "\\n").Replace("\r", "\\r");
        return $" [first difference at {i}: expected '{Around(expected, i)}', got '{Around(actual, i)}']";
    }

    // ------------------------------------------------------------------ serialization assertions

    private static AssertOutcome SerializationMatches(Assertion a, OutputDocument subject)
    {
        if (subject.Serializer == null) return new(Verdict.Unsupported, a.Kind, "engine delivered no serializer");
        var text = subject.Serializer();
        // The catalog's regular expressions use the XPath 3.0 syntax (non-capturing groups), which the XPath 2.0 matches() rejects.
        bool matched;
        try { matched = Xslt.XPath.Functions.RegexTranslator.Get(ExpectedText(a), a.Attr("flags") ?? "", allowNonCapturingGroups: true).IsMatch(text); }
        catch (XPathErrorException ex) { return new(Verdict.Fail, a.Kind, $"assertion regex failed: {ex.ErrorCode}: {ex.Message}"); }
        return matched ? AssertOutcome.Pass
            : new(Verdict.Fail, a.Kind, $"serialization does not match /{Trunc(a.Text)}/: {(text.Length <= 400 ? text : text[..400])}");
    }

    private static AssertOutcome AssertSerialization(Assertion a, OutputDocument subject)
    {
        if (subject.Serializer == null) return new(Verdict.Unsupported, a.Kind, "engine delivered no serializer");
        var got = NormalizeSerialization(subject.Serializer());
        var exp = NormalizeSerialization(ExpectedText(a));
        return got == exp ? AssertOutcome.Pass : new(Verdict.Fail, a.Kind, $"expected '{Trunc(exp)}', got '{Trunc(got)}'");
    }

    /// <summary>Line endings unified, surrounding whitespace dropped, byte-order mark removed.</summary>
    public static string NormalizeSerialization(string s) => s.TrimStart('﻿').Replace("\r\n", "\n").Replace('\r', '\n').Trim();

    private static AssertOutcome SerializationError(Assertion a, ActualResult actual)
    {
        var expected = a.Attr("code") ?? "*";
        if (actual.IsError) return new(Verdict.Fail, a.Kind, $"transformation failed with {actual.ErrorCode} instead of succeeding and failing at serialization");
        var ser = actual.Output?.Serializer;
        if (ser == null) return new(Verdict.Unsupported, a.Kind, "engine delivered no serializer");
        try { ser(); }
        catch (EngineErrorException ex)
        {
            return expected == "*" || NormalizeCode(expected) == NormalizeCode(ex.Code) ? AssertOutcome.Pass
                : new(Verdict.Fail, a.Kind, $"expected serialization error {expected}, got {ex.Code}");
        }
        return new(Verdict.Fail, a.Kind, $"expected serialization error {expected} but serialization succeeded");
    }

    // ------------------------------------------------------------------ assert-message / assert-result-document

    private AssertOutcome Message(Assertion a, ActualResult actual)
    {
        if (a.Children.Count != 1) return new(Verdict.Unsupported, a.Kind, "assert-message without single child");
        if (actual.Messages.Count == 0) return new(Verdict.Fail, a.Kind, "no xsl:message output");
        AssertOutcome first = default; bool any = false;
        foreach (var m in actual.Messages)
        {
            INode tree;
            try { tree = XmlCompare.ParseFragment(m); }
            catch (System.Xml.XmlException)
            {
                var b = new Xslt.XPath.Xdm.Nodes.XdmTreeBuilder(); b.Text(m); tree = b.Complete().Root;
            }
            var o = Evaluate(a.Children[0], actual, new OutputDocument(tree, () => m));
            if (o.Verdict == Verdict.Pass) return o;
            if (!any) { first = o; any = true; }
        }
        return first;
    }

    private AssertOutcome ResultDocument(Assertion a, ActualResult actual)
    {
        if (a.Children.Count != 1) return new(Verdict.Unsupported, a.Kind, "assert-result-document without single child");
        var rel = a.Attr("uri") ?? "";
        OutputDocument? found = null;
        foreach (var (uri, doc) in actual.ResultDocuments)
        {
            if (Matches(uri, rel, actual.BaseOutputUri)) { found = doc; break; }
        }
        if (found == null) return new(Verdict.Fail, a.Kind, $"no result document with uri '{rel}' (got {actual.ResultDocuments.Count})");
        return Evaluate(a.Children[0], actual, found);
    }

    public static bool Matches(Uri produced, string relative, Uri? baseUri)
    {
        if (baseUri != null && Uri.TryCreate(baseUri, relative, out var abs) && abs.AbsoluteUri == produced.AbsoluteUri) return true;
        if (Uri.TryCreate(relative, UriKind.Absolute, out var a2) && a2.AbsoluteUri == produced.AbsoluteUri) return true;
        return produced.AbsoluteUri.EndsWith("/" + relative.TrimStart('/'), StringComparison.Ordinal);
    }
}
