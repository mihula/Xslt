using System.Collections.Concurrent;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

namespace Qt3Runner;

public enum Status { Pass, Fail, Skip, Crash, Timeout }

/// <param name="Expected">For failures: the failing assertion kind (or "error:CODE"). </param>
/// <param name="Actual">For failures: "error:CODE", "value", "crash: Type: message" or "timeout".</param>
/// <param name="Bucket">XQuery level only (see <see cref="XQueryLevel"/>): Q, Q-accidental, R, S, M, L or X; empty at the XPath levels.</param>
public sealed record TestResult(string Set, string Test, Status Status, string Detail = "", string Expected = "", string Actual = "", string Bucket = "", string SchemaClass = "")
{
    public string Key => Set + "/" + Test;
}

public sealed class EnvError(string message) : Exception(message);

public sealed class TestExecutor(Catalog catalog, SupportTable support, int timeoutMs, IQueryEngine? engine = null)
{
    private readonly IQueryEngine _engine = engine ?? new ExpressionEngine();

    /// <summary>SC7 (<c>--schema</c>): builds the schema sets of environments and validates <c>validation="strict|lax"</c> sources. Null (the default) keeps the pre-schema behaviour: such tests are skipped.</summary>
    public SchemaEnvironments? Schema { get; init; }

    private readonly ConcurrentDictionary<string, Lazy<XdmDocument>> _docs = new(StringComparer.OrdinalIgnoreCase);
    private int _abandoned;

    /// <summary>Number of timed-out worker threads that are still (probably) spinning in the background.</summary>
    public int AbandonedThreads => _abandoned;

    private const int StackBytes = 64 * 1024 * 1024;

    public TestResult Run(TestSet set, TestCase tc)
    {
        var skip = Applicability.SkipReason(set, tc, support);
        if (skip != null) return new(set.Name, tc.Name, Status.Skip, skip);

        TestResult? result = null;
        var th = new Thread(() => result = Guard(set, tc), StackBytes) { IsBackground = true, Name = "qt3:" + tc.Name };
        th.Start();
        if (!th.Join(timeoutMs))
        {
            Interlocked.Increment(ref _abandoned);
            return new(set.Name, tc.Name, Status.Timeout, $"no result after {timeoutMs} ms", "", "timeout");
        }
        return result ?? new(set.Name, tc.Name, Status.Crash, "worker produced no result", "", "crash: no result");
    }

    private TestResult Guard(TestSet set, TestCase tc)
    {
        try { return RunCore(set, tc); }
        catch (EnvError ex) { return new(set.Name, tc.Name, Status.Skip, "env: " + ex.Message); }
        catch (Exception ex) { return Crash(set, tc, ex, "harness"); }
    }

    private static TestResult Crash(TestSet set, TestCase tc, Exception ex, string where)
    {
        var msg = ex.Message.Split('\n')[0].Trim();
        if (msg.Length > 120) msg = msg[..120];
        return new(set.Name, tc.Name, Status.Crash, $"{where}: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}",
            tc.Result?.Kind ?? "", $"crash: {ex.GetType().Name}: {msg}");
    }

    private QtEnvironment? ResolveEnv(TestSet set, TestCase tc)
    {
        if (tc.InlineEnv != null) return tc.InlineEnv;
        if (tc.EnvRef == null) return null;
        if (set.Environments.TryGetValue(tc.EnvRef, out var e) || catalog.Environments.TryGetValue(tc.EnvRef, out e)) return e;
        throw new EnvError($"environment '{tc.EnvRef}' not found");
    }

    private XdmDocument LoadDoc(QtEnvironment env, EnvSource src)
    {
        if (src.File == null) throw new EnvError("source without file");
        var path = Path.GetFullPath(Path.Combine(env.BaseDir, src.File.Replace('/', Path.DirectorySeparatorChar)));
        try
        {
            // A source declared with an absolute uri is that document's URI (its base URI and document-uri), wherever the file lives.
            string? declared = src.Uri != null && Uri.TryCreate(src.Uri, UriKind.Absolute, out var du) && !du.IsFile ? src.Uri : null;
            return _docs.GetOrAdd(declared == null ? path : path + "|" + declared, p => new Lazy<XdmDocument>(() =>
            {
                using var fs = File.OpenRead(path);
                return XdmTreeBuilder.Load(fs, declared ?? new Uri(path).AbsoluteUri, new XdmTreeBuilderOptions { AllowDtd = true });
            })).Value;
        }
        catch (Exception ex) when (ex is IOException or System.Xml.XmlException or UnauthorizedAccessException)
        {
            // Lazy caches the exception: a broken source fails consistently for all tests using it.
            throw new EnvError($"cannot load source '{src.File}': {ex.Message}");
        }
    }

    /// <summary>The document node of a source; at the schema level a source with <c>validation="strict|lax"</c> is the validated, annotated copy.</summary>
    private XdmNode LoadNode(QtEnvironment env, EnvSource s, Xslt.Schema.XsdSchemaSet? schemaSet)
    {
        var root = LoadDoc(env, s).Root;
        return Schema != null && s.Validation is "strict" or "lax" ? Schema.Validate(env, s, root, schemaSet) : root;
    }

    private TestResult RunCore(TestSet set, TestCase tc)
    {
        var env = ResolveEnv(set, tc);
        var schemaSet = env != null && Schema != null ? Schema.For(env) : null;
        // SC11c: a test of the schema classes without an environment schema still runs in a schema-aware context (built-in types only): validate expressions,
        // import schema of a built-in namespace, xsi:type.
        if (schemaSet == null && Schema != null && (SchemaClasses.Of(catalog, set, tc) is "import" or "validate" or "typed" || SchemaEnvironments.UsesSchemaSyntax(tc.Test))) schemaSet = Schema.Implicit(tc.Test);

        // ---- static context + dynamic context from the environment
        var sb = StaticContext.CreateBuilder().LanguageVersion(support.LanguageVersion).Xsd11(support.LanguageVersion >= XPathLanguageVersion.XPath31);
        var varNames = new HashSet<QName>();
        IItem? contextItem = null;
        bool explicitFocus = false;
        var vars = new List<(QName, ISequence)>();
        if (env != null)
        {
            if (env.HasSchema && Schema == null) throw new EnvError("environment imports a schema (unsupported)");
            if (env.Collations.Any(c => c.IsDefault && c.Uri != DynamicContext.CodepointCollation))
                throw new EnvError("environment sets a non-codepoint default collation (unsupported)");
            if (env.Collations.Any(c => c.Uri == CaseblindCollation.UriValue))
                sb.Collations(new CollationRegistry().Register(CaseblindCollation.Instance));
            foreach (var (prefix, uri) in env.Namespaces)
            {
                if (prefix.Length == 0) sb.DefaultElementNamespace(uri); else sb.AddNamespace(prefix, uri);
            }
            if (env.StaticBaseUri != null && env.StaticBaseUri != "#UNDEFINED") sb.BaseUri(env.StaticBaseUri);
            foreach (var s in env.Sources)
            {
                if (s.Validation is "strict" or "lax" && Schema == null) throw new EnvError("validated source (unsupported)");
                XdmNode doc;
                try { doc = LoadNode(env, s, schemaSet); }
                catch (EnvError) when (s.Uri != null)
                {
                    // A document that is reachable by URI but not well-formed must surface as FODC0002 from fn:doc (fn-doc-27/28),
                    // not as an environment failure; the resolver below leaves it out.
                    continue;
                }
                if (s.Role == "." && !(s.ImplicitRole && explicitFocus)) { contextItem = doc; explicitFocus |= !s.ImplicitRole; }
                else if (s.Role.StartsWith('$')) vars.Add((new QName("", s.Role[1..]), doc));
            }
        }
        // At 3.x levels a test without a static base URI resolves relative URIs against its test-set file (fn:unparsed-text, fn:json-doc, ...).
        if (support.LanguageVersion != XPathLanguageVersion.XPath20 && env?.StaticBaseUri == null && !string.IsNullOrEmpty(set.FilePath))
            sb.BaseUri(new Uri(set.FilePath).AbsoluteUri);
        foreach (var (q, _) in vars) { varNames.Add(q); sb.AddVariable(q); }

        // params and context-item select are evaluated with the environment's namespaces but no variables/focus
        var staticNoVars = sb.Build();
        if (schemaSet != null) staticNoVars = staticNoVars.WithSchema(schemaSet);
        if (env != null)
        {
            foreach (var p in env.Params)
            {
                if (p.Select == null) continue;
                var q = p.Namespace.Length > 0 ? new QName(p.Namespace, p.Name[(p.Name.IndexOf(':') + 1)..]) : new QName("", p.Name);
                var v = Evaluate(p.Select, staticNoVars, new DynamicContext());
                vars.Add((q, v)); varNames.Add(q); sb.AddVariable(q);
            }
            if (env.ContextItemSelect != null)
            {
                var v = Evaluate(env.ContextItemSelect, staticNoVars, new DynamicContext());
                if (v.Count == 1) contextItem = v[0];
            }
        }
        var sc = sb.Build();
        if (schemaSet != null) sc = sc.WithSchema(schemaSet);
        var assertSc = sc; // assertions always run under the standard rules
        if (support.XQueryLevel)
        {
            // Assertion expressions are XPath 3.1. A test whose spec names no XQuery version is an XPath test (the lexical rules differ: XQuery
            // resolves entity references in string literals), so its query is compiled as XPath 3.1 even at the XQuery level.
            assertSc = assertSc.WithLanguageVersion(XPathLanguageVersion.XPath31);
            if (!XQueryLevel.NamesXQuery(set, tc)) sc = sc.WithLanguageVersion(XPathLanguageVersion.XPath31);
        }
        if (support.UsesCompatibilityMode(set, tc)) sc = sc.WithXPath10Compatibility();

        var dyn = new DynamicContext(contextItem);
        RunnerHooks.Install(dyn, env);
        if (env != null && env.Sources.Any(x => x.Uri != null))
        {
            // fn:doc/fn:doc-available: documents declared with a uri attribute (absolute, or relative to the static base URI)
            var byUri = new Dictionary<string, INode>(StringComparer.Ordinal);
            foreach (var s in env.Sources.Where(x => x.Uri != null && x.File != null))
            {
                try { byUri[s.Uri!] = LoadNode(env, s, schemaSet); }
                catch (EnvError) { /* not well-formed: fn:doc reports FODC0002 */ }
            }
            dyn.DocumentResolver = abs => byUri.TryGetValue(abs, out var d) ? d
                : byUri.FirstOrDefault(kv => !Uri.IsWellFormedUriString(kv.Key, UriKind.Absolute) && abs.EndsWith("/" + kv.Key, StringComparison.Ordinal)).Value;
        }
        if (env != null && env.Collections.Count > 0)
        {
            // fn:collection: environment `collection` elements (uri "" = default collection); items come from source files or a query.
            var cols = new Dictionary<string, ISequence>(StringComparer.Ordinal);
            foreach (var col in env.Collections)
            {
                if (Schema == null && col.Sources.Any(s => s.Validation is "strict" or "lax")) throw new EnvError("validated collection source (unsupported)");
                ISequence items = col.Query != null
                    ? Evaluate(col.Query, staticNoVars, new DynamicContext())
                    : new ArraySequence(col.Sources.Select(s => (IItem)LoadNode(env, s, schemaSet)).ToArray());
                cols[col.Uri] = items;
            }
            dyn.CollectionResolver = uri => cols.TryGetValue(uri ?? "", out var s) ? s : null;
            // the documents of a collection are also reachable through fn:doc(document-uri($doc)): same instance, so node identity holds
            var byFile = new Dictionary<string, INode>(StringComparer.Ordinal);
            foreach (var src in env.Collections.SelectMany(cl => cl.Sources).Where(x => x.File != null))
                byFile[new Uri(Path.GetFullPath(Path.Combine(env.BaseDir, src.File!.Replace('/', Path.DirectorySeparatorChar)))).AbsoluteUri] = LoadNode(env, src, schemaSet);
            var previous = dyn.DocumentResolver;
            dyn.DocumentResolver = abs => previous?.Invoke(abs) ?? (byFile.TryGetValue(abs, out var d) ? d : null);
        }
        // SEC10b: with the default access rules the built-in loader denies the network (XSEC0001), but the suite expects "cannot be retrieved" (FODC0002, doc-available false) for a remote URI no environment
        // source provides. The host resolver is trusted and asked first, so the runner answers that way itself.
        var sourceResolver = dyn.DocumentResolver;
        dyn.DocumentResolver = abs => sourceResolver?.Invoke(abs)
            ?? (Uri.TryCreate(abs, UriKind.Absolute, out var remote) && !remote.IsFile ? throw new XPathDynamicException("FODC0002", $"fn:doc: cannot retrieve \"{abs}\"") : null);
        foreach (var (q, v) in vars) dyn.SetVariable(q, v);

        string? text = tc.Test;
        if (text == null && tc.TestFile != null)
        {
            try { text = File.ReadAllText(tc.TestFile); }
            catch (IOException ex) { throw new EnvError("cannot read test file: " + ex.Message); }
            if (!support.XQueryLevel && support.XQueryProlog.IsMatch(text)) return new(set.Name, tc.Name, Status.Skip, "xquery-prolog");
        }
        if (text == null) throw new EnvError("no test expression");

        // ---- compile + evaluate
        ActualResult actual;
        using var decimalFormats = Xslt.XPath.Functions.Formatting.DecimalFormatScope.Use(env?.DecimalFormats ?? []);
        try { actual = _engine.Run(text, sc, dyn, tc); }
        catch (Exception ex) { return Crash(set, tc, ex, "engine"); }

        // ---- assertions
        var evaluator = new AssertionEvaluator(assertSc, dyn, varNames);
        AssertOutcome o;
        try { o = evaluator.Evaluate(tc.Result!, actual); }
        catch (Exception ex) { return Crash(set, tc, ex, "engine(assert)"); }

        var actualKind = actual.IsError ? "error:" + actual.ErrorCode : "value";
        return o.Verdict switch
        {
            Verdict.Pass => new(set.Name, tc.Name, Status.Pass),
            Verdict.Unsupported => new(set.Name, tc.Name, Status.Skip, "unsupported-assert: " + o.Kind),
            _ => new(set.Name, tc.Name, Status.Fail, o.Detail, o.Kind, actualKind),
        };
    }

    private static XdmSequence Evaluate(string xpath, StaticContext sc, DynamicContext dyn)
    {
        try { return XPathExpression.Compile(xpath, sc).Evaluate(dyn); }
        catch (XPathStaticException ex) { throw new EnvError($"environment expression '{xpath}' failed: {ex.Message}"); }
        catch (XPathDynamicException ex) { throw new EnvError($"environment expression '{xpath}' failed: {ex.Message}"); }
    }
}

/// <summary>The catalog collation <c>http://www.w3.org/2010/09/qt-fots-catalog/collation/caseblind</c>: strings compare case-insensitively (otherwise by codepoint).</summary>
internal sealed class CaseblindCollation : XPathCollation
{
    public const string UriValue = "http://www.w3.org/2010/09/qt-fots-catalog/collation/caseblind";
    public static readonly CaseblindCollation Instance = new();
    public override string Uri => UriValue;
    public override string Key(string s) => s.ToLowerInvariant();
    public override int Compare(string a, string b) => Xslt.XPath.Xdm.Atomics.CodepointCompare(Key(a), Key(b));
}
