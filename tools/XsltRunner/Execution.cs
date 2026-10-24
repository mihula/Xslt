using System.Collections.Concurrent;
using System.Text;
using System.Xml;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

namespace XsltRunner;

public enum Status
{
    Pass, Fail, Skip, Crash, Timeout,
    /// <summary>Bucket H (expects a streamability error) while the analysis is incomplete: neither a failure nor a regression, never put into a baseline. See <see cref="StreamingBucket.IsExpectedFail"/>.</summary>
    ExpectedFail,
}

/// <param name="Expected">For failures: the failing assertion kind (or "error:CODE").</param>
/// <param name="Actual">For failures: "error:CODE", "value", "not-implemented", "crash: Type: message" or "timeout".</param>
/// <param name="Bucket">Schema level only (SC7, <c>--schema</c>): the bucket the test belongs to (F, SA, SB, ...); empty otherwise.</param>
public sealed record TestResult(string Set, string Test, Status Status, string Detail = "", string Expected = "", string Actual = "", string SchemaClass = "", string Bucket = "")
{
    public string Key => Set + "/" + Test;
}

/// <summary>The test cannot be set up (missing file, unsupported environment feature): reported as a skip with the reason.</summary>
public sealed class EnvError(string message) : Exception(message);

public sealed class TestExecutor(IXsltEngine engine, SupportTable support, int timeoutMs)
{
    /// <summary>SC7 (<c>--schema</c>): builds the schema sets of environments and validates <c>validation="strict|lax"</c> sources. Null (the default) keeps the pre-schema behaviour.</summary>
    public SchemaEnvironments? Schema { get; init; }

    /// <summary>P6.2-A4: also run the streamability analysis for tests outside bucket H (measures false rejections on bucket G).</summary>
    public bool StreamabilityAll { get; init; }

    /// <summary>T9: run every bucket G test a second time with StreamingExecution and compare (see <see cref="StreamingDifferential"/>).</summary>
    public bool Differential { get; init; }

    /// <summary>T9: the comparisons of the differential gate (filled while <see cref="Differential"/> is on).</summary>
    public ConcurrentBag<StreamingComparison> Comparisons { get; } = [];

    private readonly ConcurrentDictionary<string, Lazy<XdmDocument>> _docs = new(StringComparer.OrdinalIgnoreCase);
    private readonly AssertionEvaluator _evaluator = new(support.Level >= Applicability.Level30);
    private int _abandoned;
    private readonly bool _envInit = SetEnvironmentLanguage(support.Level >= Applicability.Level30);
    private static bool s_envXPath31;
    private static bool SetEnvironmentLanguage(bool xpath31) => s_envXPath31 = xpath31;

    /// <summary>Number of timed-out worker threads that are still (probably) spinning in the background.</summary>
    public int AbandonedThreads => _abandoned;

    private const int StackBytes = 16 * 1024 * 1024;

    public TestResult Run(TestSet set, TestCase tc)
    {
        var skip = SkipReason(set, tc);
        if (skip != null) return new(set.Name, tc.Name, Status.Skip, skip);

        var bucket = StreamingBucket.Classify(set, tc, support.Level, support.Schema);
        TestResult? result = null;
        Action? deferred = null;   // T9: the streamed run of the differential gate, run in its own worker with its own time limit
        var th = new Thread(() => result = Guard(set, tc, bucket, a => deferred = a), StackBytes) { IsBackground = true, Name = "xslt:" + tc.Name };
        th.Start();
        // The catalog tests (misc/catalog) read every stylesheet of the whole suite (some 7000 documents): they get a longer limit.
        int limit = set.Name == "catalog" ? Math.Max(timeoutMs, 120_000) : timeoutMs;
        if (!th.Join(limit))
        {
            Interlocked.Increment(ref _abandoned);
            return MarkExpectedFail(bucket, new(set.Name, tc.Name, Status.Timeout, $"no result after {limit} ms", tc.Result?.Kind ?? "", "timeout"));
        }
        if (deferred != null)
        {
            var th2 = new Thread(() => deferred(), StackBytes) { IsBackground = true, Name = "xslt-streamed:" + tc.Name };
            th2.Start();
            if (!th2.Join(limit))
            {
                Interlocked.Increment(ref _abandoned);
                Comparisons.Add(new StreamingComparison(set.Name, tc.Name, DifferentialKind.Different, [$"streamed run: no result after {limit} ms"], false));
            }
        }
        return MarkExpectedFail(bucket, result ?? new(set.Name, tc.Name, Status.Crash, "worker produced no result", "", "crash: no result"));
    }

    /// <summary>An H test the analysis does not get right yet is "expected fail until P6", not a failure (see <see cref="StreamingBucket.IsExpectedFail"/>).</summary>
    private static TestResult MarkExpectedFail(Bucket bucket, TestResult r) =>
        StreamingBucket.IsExpectedFail(bucket, r.Status) ? r with { Status = Status.ExpectedFail, Detail = "expected-fail until P6 (" + r.Status + "): " + r.Detail } : r;

    /// <summary>The reason a test is not run (a bucket other than the runnable one, optional dependency, no assertion), or null.</summary>
    public string? SkipReason(TestSet set, TestCase tc)
    {
        var merged = Applicability.Merge(set, tc).ToList();
        var (_, excl) = Applicability.Classify(merged, support.Level, support.Schema);
        var bucket = StreamingBucket.Classify(set, tc, support.Level, support.Schema);
        if (!StreamingBucket.IsRunnable(bucket, support.Level)) return Applicability.BucketReason(bucket, excl);
        var dep = Applicability.RuntimeSkipReason(merged, support);
        if (dep != null) return dep;
        if (tc.Result == null) return "no result assertion";
        return null;
    }

    private TestResult Guard(TestSet set, TestCase tc, Bucket bucket, Action<Action> defer)
    {
        try { return RunCore(set, tc, bucket, defer); }
        catch (EnvError ex) { return new(set.Name, tc.Name, Status.Skip, "env: " + ex.Message); }
        catch (Exception ex) { return Crash(set, tc, ex, "harness"); }
    }

    private static TestResult Crash(TestSet set, TestCase tc, Exception ex, string where)
    {
        var msg = ex.Message.Split('\n')[0].Trim();
        if (msg.Length > 120) msg = msg[..120];
        return new(set.Name, tc.Name, Status.Crash, $"{where}: {ex.GetType().Name}: {ex.Message}\n{string.Join(" <- ", (ex.StackTrace ?? "").Split('\n').Take(6).Select(l => l.Trim()))}",
            tc.Result?.Kind ?? "", $"crash: {ex.GetType().Name}: {msg}");
    }

    private XsltEnvironment? ResolveEnv(TestSet set, TestCase tc)
    {
        if (tc.InlineEnv != null) return tc.InlineEnv;
        if (tc.EnvRef == null) return null;
        if (set.Environments.TryGetValue(tc.EnvRef, out var e)) return e;
        throw new EnvError($"environment '{tc.EnvRef}' not found");
    }

    // ------------------------------------------------------------------ documents

    /// <summary>Inline <c>content</c> is part of the catalog, so its base URI is that of the test-set file (backwards-041 asserts it).</summary>
    private static string InlineBaseUri(XsltEnvironment env) =>
        env.SetFile.Length > 0 ? new Uri(Path.GetFullPath(env.SetFile)).AbsoluteUri : DirUri(env.BaseDir) + "inline-source.xml";

    private static string DirUri(string dir) => new Uri(Path.GetFullPath(dir).TrimEnd('\\', '/') + Path.DirectorySeparatorChar).AbsoluteUri;

    private XdmDocument LoadFile(string path)
    {
        try
        {
            return _docs.GetOrAdd(path, p => new Lazy<XdmDocument>(() =>
            {
                return SourceLoader.Load(File.ReadAllBytes(p), new Uri(p).AbsoluteUri);
            })).Value;
        }
        catch (Exception ex) when (ex is IOException or XmlException or UnauthorizedAccessException)
        {
            throw new EnvError($"cannot load '{Path.GetFileName(path)}': {ex.Message}");
        }
    }

    /// <summary>
    /// The node a source stands for: the document node of its file or inline content, the element a <c>file="doc.xml#id"</c> reference
    /// names (an <c>xml:id</c> or <c>id</c> attribute; used for collection members), or the document a <c>select</c> expression yields.
    /// </summary>
    private INode LoadSource(XsltEnvironment env, EnvSource s)
    {
        var node = LoadSourceUnvalidated(env, s);
        return Schema != null && s.Validation is "strict" or "lax" ? Schema.Validate(env, s, node) : node;
    }

    private INode LoadSourceUnvalidated(XsltEnvironment env, EnvSource s)
    {
        if (s.Content != null)
        {
            var key = "inline:" + env.SetFile + "|" + s.Content;
            try
            {
                return _docs.GetOrAdd(key, _ => new Lazy<XdmDocument>(() =>
                {
                    return SourceLoader.LoadText(s.Content, InlineBaseUri(env));
                })).Value.Root;
            }
            catch (XmlException ex) { throw new EnvError("inline source is not well-formed: " + ex.Message); }
        }
        if (s.File == null)
        {
            if (s.Select == null) throw new EnvError("source without file or content");
            var sel = EvalSelect(s.Select, s.Namespaces);
            if (sel.Count == 1 && sel[0] is INode { Kind: NodeKind.Document } d) return d;
            throw new EnvError("source select did not yield a single document node");
        }
        var file = s.File;
        var hash = file.IndexOf('#');
        var root = LoadFile(Path.GetFullPath(Path.Combine(env.BaseDir, (hash < 0 ? file : file[..hash]).Replace('/', Path.DirectorySeparatorChar)))).Root;
        if (hash < 0) return root;
        var id = file[(hash + 1)..].Replace("'", "''");
        var found = EvalSelect($"descendant::*[@xml:id = '{id}' or @id = '{id}']", new Dictionary<string, string> { ["xml"] = "http://www.w3.org/XML/1998/namespace" }, root);
        if (found.Count >= 1 && found[0] is INode element) return element;
        throw new EnvError($"no element with id '{id}' in '{file}'");
    }

    // ------------------------------------------------------------------ request construction

    private static ISequence EvalSelect(string xpath, IReadOnlyDictionary<string, string> namespaces, INode? context = null, string? baseDir = null)
    {
        var b = StaticContext.CreateBuilder();
        if (s_envXPath31) b.LanguageVersion(XPathLanguageVersion.XPath31);   // level 30: environment expressions are XPath 3.1 (parse-xml, maps, ...)
        if (baseDir != null) b.BaseUri(new Uri(Path.GetFullPath(baseDir).TrimEnd('\\', '/') + Path.DirectorySeparatorChar).AbsoluteUri);
        foreach (var (p, u) in namespaces) b.AddNamespace(p, u);
        try { return XPathExpression.Compile(xpath, b.Build()).Evaluate(new DynamicContext(context)); }
        catch (XPathErrorException ex) { throw new EnvError($"environment expression '{xpath}' failed: {ex.ErrorCode}: {ex.Message}"); }
    }

    private ISequence ParamValue(XsltEnvironment? env, string baseDir, EnvParam p)
    {
        if (p.SourceAttr != null)
            return LoadFile(Path.GetFullPath(Path.Combine(baseDir, p.SourceAttr.Replace('/', Path.DirectorySeparatorChar)))).Root;
        if (p.Select != null && p.As != null && System.Text.RegularExpressions.Regex.IsMatch(p.As.Trim(), @"^[A-Za-z]+:[A-Za-z]+[?*+]?$"))
        {
            // An atomic type of the catalog's `as` converts the value of select: (select) cast as the type, item by item.
            string t = p.As.Trim().TrimEnd('?', '*', '+');
            return EvalSelect("for $v in (" + p.Select + ") return $v cast as " + t, p.Namespaces);
        }
        return p.Select == null ? Seq.Empty : EvalSelect(p.Select, p.Namespaces);
    }

    private TransformRequest BuildRequest(TestSet set, TestCase tc, XsltEnvironment? env, List<string> messages, List<(Uri, OutputDocument)> resultDocs)
    {
        if (support.Level < Applicability.Level30 && (tc.HasPackage || env is { HasPackage: true })) throw new EnvError("packages are not supported");
        // XSLT 3.0 packages: a package of role principal is the stylesheet; the others are the libraries that xsl:use-package finds by name and version.
        var packages = new List<(PackageRef Package, string Dir)>();
        if (env != null) foreach (var p in env.Packages) packages.Add((p, env.BaseDir));
        foreach (var p in tc.Packages) packages.Add((p, set.Dir));
        // An environment's <schema> is what a schema-aware processor imports. It is not an obstacle here: a test that really needs schema
        // awareness has the schema_aware dependency (bucket B, never run), the stylesheet of a test that expects a basic processor to
        // reject xsl:import-schema or @type (schema_aware satisfied="false": import-schema-191, type-0303) must be run, and the others
        // (xpath-default-namespace-0501/0502) do not use the schema at all.

        // ---- stylesheet
        // A source with defines-stylesheet="true" is itself the principal stylesheet module: its xml-stylesheet processing instruction
        // names the embedded xsl:stylesheet (href="#id"), which is passed to the engine as source.xml#id. A <stylesheet role="secondary">
        // of such an environment is only a module that the embedded one includes or imports (resolved against the source's own URI).
        var sheets = tc.Stylesheets.Count > 0 ? tc.Stylesheets : env?.Stylesheets ?? [];
        var embedded = tc.Stylesheets.Count == 0 ? env?.Sources.FirstOrDefault(s => s.DefinesStylesheet && s.File != null) : null;
        var principalPackage = packages.FirstOrDefault(x => x.Package.Role == "principal");
        var principal = principalPackage.Package != null ? new StylesheetRef { File = principalPackage.Package.File, Role = "principal" }
            : embedded != null ? new StylesheetRef { File = embedded.File, Role = "principal" }
            : sheets.FirstOrDefault(s => s.Role == "principal") ?? sheets.FirstOrDefault(s => s.Role != "secondary") ?? sheets.FirstOrDefault();
        if (principal?.File == null)
            throw new EnvError(env?.Sources.Any(s => s.DefinesStylesheet) == true ? "stylesheet embedded in an inline source (unsupported)" : "no stylesheet");
        var sheetPath = Path.GetFullPath(Path.Combine(principalPackage.Package != null ? principalPackage.Dir : embedded != null ? env!.BaseDir : set.Dir, principal.File.Replace('/', Path.DirectorySeparatorChar)));
        byte[] bytes;
        try { bytes = File.ReadAllBytes(sheetPath); }
        catch (IOException ex) { throw new EnvError("cannot read stylesheet: " + ex.Message); }
        var sheetUri = new Uri(sheetPath);
        if (embedded != null)
        {
            var id = EmbeddedStylesheet.FindFragment(bytes);
            if (id != null) sheetUri = new UriBuilder(sheetUri) { Fragment = id }.Uri;
        }

        var outFile = tc.Output?.File;
        // file="#absent": the transformation has no base output URI (fn:current-output-uri() is empty).
        Uri? baseOut = outFile == "#absent" ? null : new Uri(outFile != null ? Path.GetFullPath(Path.Combine(set.Dir, outFile.Replace('/', Path.DirectorySeparatorChar))) : Path.Combine(set.Dir, "result.xml"));
        var req = new TransformRequest { StylesheetUri = sheetUri, Stylesheet = bytes, BaseOutputUri = baseOut };
        foreach (var (pkg, dir) in packages)
        {
            if (pkg.Role == "principal" || pkg.File == null) continue;
            var path = Path.GetFullPath(Path.Combine(dir, pkg.File.Replace('/', Path.DirectorySeparatorChar)));
            byte[] pkgBytes;
            try { pkgBytes = File.ReadAllBytes(path); }
            catch (IOException ex) { throw new EnvError("cannot read package: " + ex.Message); }
            // Without a uri / package-version in the catalog the package says it itself (name and package-version of its xsl:package element).
            var (rootName, rootVersion) = EmbeddedStylesheet.PackageIdentity(pkgBytes);
            // What the package says about itself decides; the catalog attributes are the fallback (override-f-024 lists version 1.0.0 for a package that declares 0.0.1).
            req.Packages.Add(new PackageResource(rootName ?? pkg.Name ?? "", rootVersion ?? pkg.Version ?? "1", new Uri(path), pkgBytes));
        }
        if (Schema != null && env != null && Schema.ForStylesheet(env) is { } importedSchemas) req.SchemaSet = importedSchemas;
        req.SchemaAware = Schema != null;
        req.FailOnMultipleMatch = Applicability.Merge(set, tc).Any(d => d is { Type: "on-multiple-match", Value: "error" });

        // ---- environment: sources, resources, collections
        var docsByUri = new Dictionary<string, INode>(StringComparer.Ordinal);
        var resourcesByUri = new Dictionary<string, EnvResource>(StringComparer.Ordinal);
        Dictionary<string, ISequence>? collections = null;
        var paramList = new List<EnvParam>();
        if (XQueryMode.Enabled) XQueryMode.SetResources(null);   // XQ8
        if (env != null)
        {
            var baseUri = new Uri(DirUri(env.BaseDir));
            foreach (var s in env.Sources)
            {
                if (s.Streaming && support.Level < Applicability.Level30) throw new EnvError("streaming source (unsupported)");
                if (s.Validation is "strict" or "lax" && Schema == null) throw new EnvError("validated source (unsupported)");
                if (s.XInclude) throw new EnvError("xinclude source (unsupported)");
                INode doc;
                try { doc = LoadSource(env, s); }
                catch (EnvError) when (s.Uri != null && s.Role.Length == 0) { continue; } // doc() of a broken document reports the error itself
                if (s.Uri != null) docsByUri[new Uri(baseUri, s.Uri).AbsoluteUri] = doc;
                if (s.Role == ".")
                {
                    req.InitialContextItem = null;
                    // With a file (or content) select narrows the document; without one it already produced the document (LoadSource).
                    if (s.Select != null && (s.File != null || s.Content != null))
                    {
                        var sel = EvalSelect(s.Select, s.Namespaces, doc);
                        if (sel.Count == 1 && sel[0] is INode sn) req.InitialContextItem = sn;
                        else throw new EnvError("source select did not yield a single node");
                    }
                    else req.InitialContextItem = doc;
                }
                else if (s.Role.StartsWith('$')) req.Parameters[new QName("", s.Role[1..])] = doc;
            }
            if (env.ContextItemSelect != null)
            {
                var v = EvalSelect(env.ContextItemSelect, env.ContextItemNamespaces);
                if (v.Count == 1) req.InitialContextItem = v[0];   // a node, or (XSLT 3.0) any other item
            }
            foreach (var r in env.Resources.Where(r => r.Uri != null && r.File != null)) resourcesByUri[new Uri(baseUri, r.Uri!).AbsoluteUri] = r;
            if (XQueryMode.Enabled) XQueryMode.SetResources(env.Resources.Where(r => r.Uri != null && r.File != null).ToDictionary(r => new Uri(baseUri, r.Uri!).AbsoluteUri, r => Path.Combine(env.BaseDir, r.File!)));   // XQ8
            if (env.Collections.Count > 0)
            {
                collections = new Dictionary<string, ISequence>(StringComparer.Ordinal);
                foreach (var col in env.Collections)
                {
                    var members = col.Sources.Count > 0
                        ? col.Sources.Select(s => (IItem)LoadSource(env, s)).ToArray()
                        : env.Sources.Where(s => s.Uri != null && s.Role.Length == 0).Select(s => (IItem)LoadSource(env, s)).ToArray();
                    // collection() receives an absolute URI; the catalog gives it relative to the environment (the default collection has none).
                    collections[col.Uri.Length == 0 ? "" : new Uri(baseUri, col.Uri).AbsoluteUri] = new ArraySequence(members);
                }
            }
            paramList.AddRange(env.Params);
        }
        foreach (var p in tc.Params)
        {
            paramList.RemoveAll(x => x.Name == p.Name && x.Static == p.Static);
            paramList.Add(p);
        }
        paramList.AddRange(ParamShims.Extra(set.Name, tc.Name, paramList).ToList());
        foreach (var p in paramList)
        {
            var v = ParamValue(env, env?.BaseDir ?? set.Dir, p);
            if (p.Static) req.StaticParameters[p.Name] = v; else req.Parameters[p.Name] = v;
        }

        // ---- initial template / mode
        if (tc.InitialTemplate != null)
        {
            req.InitialTemplate = tc.InitialTemplate.Name ?? new QName(Catalog.XsltNs, "initial-template", "xsl");
            AddInitialParams(req, tc.InitialTemplate.Params, set.Dir);
        }
        if (tc.InitialFunction != null)
        {
            req.InitialFunction = tc.InitialFunction.Name;
            foreach (var p in tc.InitialFunction.Params) req.InitialFunctionArguments.Add(ParamValue(null, set.Dir, p));
        }
        if (tc.InitialMode != null)
        {
            req.InitialMode = tc.InitialMode.Name;
            if (tc.InitialMode.Select != null) req.InitialMatchSelection = EvalSelect(tc.InitialMode.Select, tc.InitialMode.Namespaces, null, set.Dir);
            AddInitialParams(req, tc.InitialMode.Params, set.Dir);
        }

        if (tc.Output is { Tree: false }) req.RawResult = true;
        if (Applicability.Merge(set, tc).Any(d => d is { Name: "enable_assertions", Satisfied: false })) req.DisableAssertions = true;
        if (Applicability.Merge(set, tc).Any(d => d is { Name: "dynamic_evaluation", Satisfied: false })) req.DisableDynamicEvaluation = true;
        if (Applicability.Merge(set, tc).Any(d => d is { Name: "package_version_resolution", Satisfied: true, Value: "lowest_version" })) req.PackageVersionLowest = true;

        // ---- resolvers and capture
        req.DocumentResolver = abs => ResolveDocument(docsByUri, abs);
        req.StreamResolver = abs => OpenSourceStream(docsByUri, abs);
        req.UnparsedTextResolver = uri => OpenResource(resourcesByUri, env?.BaseDir ?? set.Dir, uri);
        if (collections != null) req.CollectionResolver = uri => collections.GetValueOrDefault(uri ?? "");
        req.MessageHandler = m => { lock (messages) messages.Add(m); };
        req.ResultDocumentHandler = (u, d) => { lock (resultDocs) resultDocs.Add((u, d)); };
        return req;
    }

    private void AddInitialParams(TransformRequest req, List<EnvParam> ps, string dir)
    {
        foreach (var p in ps)
        {
            var v = ParamValue(null, dir, p);
            if (p.Tunnel) req.TunnelParameters[p.Name] = v; else req.TemplateParameters[p.Name] = v;
        }
    }

    /// <summary>T3: the streamed run reads a document the environment does not declare straight from its file (the same file <see cref="ResolveDocument"/> loads); a declared one (inline content, select) is loaded as before.</summary>
    private static Stream? OpenSourceStream(Dictionary<string, INode> declared, string abs)
    {
        if (declared.ContainsKey(abs)) return null;
        if (Uri.TryCreate(abs, UriKind.Absolute, out var u) && u.IsFile && File.Exists(u.LocalPath))
        {
            try { return new FileStream(u.LocalPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16); } catch (IOException) { return null; }
        }
        return null;
    }

    private INode? ResolveDocument(Dictionary<string, INode> declared, string abs)
    {
        if (declared.TryGetValue(abs, out var d)) return d;
        if (Uri.TryCreate(abs, UriKind.Absolute, out var u) && u.IsFile && File.Exists(u.LocalPath))
        {
            try { return LoadFile(u.LocalPath).Root; } catch (EnvError) { return null; }
        }
        return null;
    }

    private static TextReader OpenResource(Dictionary<string, EnvResource> declared, string dir, Uri uri)
    {
        string? path = null;
        Encoding enc = Encoding.UTF8;
        if (declared.TryGetValue(uri.AbsoluteUri, out var r))
        {
            path = Path.GetFullPath(Path.Combine(dir, r.File!.Replace('/', Path.DirectorySeparatorChar)));
            if (r.Encoding != null) enc = Encoding.GetEncoding(r.Encoding);
        }
        else if (uri.IsFile) path = uri.LocalPath;
        if (path == null || !File.Exists(path)) throw new FileNotFoundException("resource not found: " + uri);
        // The suite stores its text resources with LF; a checkout with core.autocrlf (the Windows default) turns them into CRLF, which
        // the expected results (parsed from the catalog, so LF) do not contain. Undo that here, once, at the data boundary.
        using var reader = new StreamReader(path, enc, true);
        return new StringReader(reader.ReadToEnd().Replace("\r\n", "\n"));
    }

    // ------------------------------------------------------------------ run

    /// <summary>
    /// T9: the differential gate. Bucket G tests run a second time with <c>StreamingExecution</c> on; the serialized results, error codes and messages of both runs
    /// are compared and recorded in <see cref="Comparisons"/>. This never changes the status of the test (the in-memory verdict stands), so a difference can neither be a
    /// regression nor enter a baseline.
    /// </summary>
    private void PrepareStreamed(TestSet set, TestCase tc, XsltEnvironment? env, ActualResult inMemory, Action<Action> defer)
    {
        RunFingerprint first;
        try { first = RunFingerprint.From(inMemory); }
        catch (Exception ex)
        {
            Comparisons.Add(new StreamingComparison(set.Name, tc.Name, DifferentialKind.Different, ["differential harness failure: " + ex.GetType().Name + ": " + ex.Message], false));
            return;
        }
        defer(() => CompareStreamed(set, tc, env, first));
    }

    private void CompareStreamed(TestSet set, TestCase tc, XsltEnvironment? env, RunFingerprint first)
    {
        try
        {
            var messages = new List<string>();
            var warnings = new List<string>();
            var resultDocs = new List<(Uri, OutputDocument)>();
            var req = BuildRequest(set, tc, env, messages, resultDocs);
            req.WarningHandler = w => { lock (warnings) warnings.Add(w); };
            req.StreamabilityAnalysis = false;
            req.StreamingExecution = true;
            StreamingRunInfo? info = null;
            req.StreamingStatsHandler = i => info = i;

            RunFingerprint second;
            try
            {
                var output = engine.Run(req);
                second = RunFingerprint.From(new ActualResult { RawRequested = req.RawResult, Output = output, Messages = messages.ToArray(), Warnings = warnings.ToArray(), ResultDocuments = resultDocs.ToArray(), BaseOutputUri = req.BaseOutputUri });
            }
            catch (EngineErrorException ex)
            {
                second = RunFingerprint.From(new ActualResult { ErrorCode = ex.Code, ErrorMessage = ex.Message, Messages = messages.ToArray(), Warnings = warnings.ToArray(), ResultDocuments = resultDocs.ToArray(), BaseOutputUri = req.BaseOutputUri });
            }
            catch (EngineNotImplementedException ex) { second = RunFingerprint.Crashed(ex); }
            catch (Exception ex) { second = RunFingerprint.Crashed(ex); }
            var (kind, diffs) = StreamingDifferential.Compare(first, second);
            Comparisons.Add(new StreamingComparison(set.Name, tc.Name, kind, diffs, info?.Streamed ?? false, info?.RefusedReasons));
        }
        catch (Exception ex)
        {
            Comparisons.Add(new StreamingComparison(set.Name, tc.Name, DifferentialKind.Different, ["differential harness failure: " + ex.GetType().Name + ": " + ex.Message], false));
        }
    }

    private TestResult RunCore(TestSet set, TestCase tc, Bucket bucket, Action<Action> defer)
    {
        var env = ResolveEnv(set, tc);
        var messages = new List<string>();
        var warnings = new List<string>();
        var resultDocs = new List<(Uri, OutputDocument)>();
        var req = BuildRequest(set, tc, env, messages, resultDocs);
        req.WarningHandler = w => { lock (warnings) warnings.Add(w); };
        req.StreamabilityAnalysis = bucket == Bucket.H || StreamabilityAll;   // P6.2: the streamability analysis runs for the tests that expect its error

        ActualResult actual;
        try
        {
            var output = engine.Run(req);
            actual = new ActualResult { Schema = req.SchemaSet, RawRequested = req.RawResult, Output = output, Messages = messages.ToArray(), Warnings = warnings.ToArray(), ResultDocuments = resultDocs.ToArray(), BaseOutputUri = req.BaseOutputUri };
        }
        catch (EngineNotImplementedException ex)
        {
            return new(set.Name, tc.Name, Status.Fail, ex.Message, tc.Result!.Kind, "not-implemented");
        }
        catch (EngineErrorException ex)
        {
            actual = new ActualResult { ErrorCode = ex.Code, ErrorMessage = ex.Message, Messages = messages.ToArray(), Warnings = warnings.ToArray(), ResultDocuments = resultDocs.ToArray(), BaseOutputUri = req.BaseOutputUri };
        }
        catch (Exception ex) { return Crash(set, tc, ex, "engine"); }

        if (Differential && bucket == Bucket.G && support.Level >= Applicability.Level30) PrepareStreamed(set, tc, env, actual, defer);

        AssertOutcome o;
        try { o = _evaluator.Evaluate(tc.Result!, actual); }
        catch (Exception ex) { return Crash(set, tc, ex, "engine(assert)"); }

        var actualKind = actual.IsError ? "error:" + actual.ErrorCode : "value";
        return o.Verdict switch
        {
            Verdict.Pass => new(set.Name, tc.Name, Status.Pass),
            Verdict.Unsupported => new(set.Name, tc.Name, Status.Skip, "unsupported-assert: " + o.Kind + (o.Detail.Length > 0 ? " (" + o.Detail + ")" : "")),
            _ => new(set.Name, tc.Name, Status.Fail, o.Detail, o.Kind, actualKind),
        };
    }
}
