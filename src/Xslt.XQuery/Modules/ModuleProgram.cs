using System.Collections.Concurrent;
using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath;

namespace Xslt.XQuery;

/// <summary>A parsed library module kept by the compiler (immutable, shared by all programs that import the same location).</summary>
internal sealed record ParsedModule(string Raw, string Source, ModuleAst Ast, StaticNamespaces Namespaces);

/// <summary>
/// The modules of one compiled query (package XQ6): the main module and every library module it imports, directly or not. Built in phases: load (parse,
/// resolve imports through the <see cref="IModuleResolver"/>, graph with cycles allowed), link (function libraries and variable tables, visibility), check
/// (static analysis of every declaration and body). Immutable afterwards.
/// </summary>
internal sealed class ModuleProgram
{
    public QueryModule Main { get; private set; } = null!;
    public List<QueryModule> Modules { get; } = [];

    private readonly StaticContext _host;
    private readonly IModuleResolver? _resolver;
    private readonly ConcurrentDictionary<string, ParsedModule> _cache;
    private readonly Dictionary<string, QueryModule> _byKey = [];
    private CancellationToken _token;   // RT-05: polled between the modules of the import chain and handed to their parser

    /// <summary>Most modules a chain of imports may nest (each loads the next while the first is still being loaded): a deeper chain is XSEC0002, not a stack overflow.</summary>
    private const int MaxImportDepth = 500;

    private ModuleProgram(StaticContext host, IModuleResolver? resolver, ConcurrentDictionary<string, ParsedModule> cache)
    {
        _host = host;
        _resolver = resolver;
        _cache = cache;
    }

    public static QueryModule Compile(string source, ModuleAst ast, StaticContext host, StaticNamespaces ns, IModuleResolver? resolver, ConcurrentDictionary<string, ParsedModule> cache, out ModuleProgram program, string? location = null, string? selfKey = null, CancellationToken token = default)
    {
        program = new ModuleProgram(host, resolver, cache) { _token = token };
        return program.Build(source, ast, ns, location, selfKey);
    }

    private QueryModule Build(string source, ModuleAst ast, StaticNamespaces ns, string? location, string? selfKey)
    {
        Main = QueryModule.Prepare(source, ast, _host, ns, location);
        if (selfKey != null) _byKey[selfKey] = Main;   // a library compiled on its own (XQ8): its own import of itself, or a cycle back to it, finds this module instead of loading a copy
        Modules.Add(Main);
        LoadImports(Main, 0);
        if (ast.Version == "1.0") CheckNoCycles();   // XQuery 3.0 allows circular imports; 1.0 does not (XQST0093)
        foreach (var m in Modules)
        {
            var imported = new List<QueryModule>();
            var namespaces = m.Ast.Declarations.OfType<ModuleImport>().Select(i => i.Uri).ToHashSet(StringComparer.Ordinal);
            foreach (var other in Modules)
                if (other.TargetNamespace != null && namespaces.Contains(other.TargetNamespace)) imported.Add(other);
            m.Link(imported);
        }
        foreach (var m in Modules) m.Check();
        return Main;
    }

    private void LoadImports(QueryModule module, int depth)
    {
        if (depth > MaxImportDepth || (depth & 7) == 0 && !System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw new XPathStaticException("XSEC0002", $"The chain of module imports is nested too deeply (limit {MaxImportDepth}); depth limit exceeded");
        foreach (var imp in module.Ast.Declarations.OfType<ModuleImport>())
        {
            XPath.Security.LimitChecks.ThrowIfCancelled(_token);   // RT-05: a long import chain is cancellable between modules
            var sources = ResolveImport(imp, module);
            foreach (var src in sources)
            {
                string key = src.Location ?? "text:" + src.Text;
                if (!_byKey.TryGetValue(key, out var loaded))
                {
                    var parsed = Parse(src, key);
                    if (!parsed.Ast.IsLibrary) throw new XPathStaticException("XQST0059", $"The module found for '{imp.Uri}' is not a library module");
                    // The AST is shared by the programs that import the same location; the QueryModule (with its static state) is not.
                    loaded = QueryModule.Prepare(parsed.Source, parsed.Ast, _host, parsed.Namespaces.Clone(), src.Location);
                    _byKey[key] = loaded;
                    Modules.Add(loaded);
                    if (loaded.TargetNamespace != imp.Uri)
                        throw new XPathStaticException("XQST0059", $"The module found for '{imp.Uri}' has the target namespace '{loaded.TargetNamespace}'");
                    LoadImports(loaded, depth + 1);
                }
                else if (loaded.TargetNamespace != imp.Uri)
                    throw new XPathStaticException("XQST0059", $"The module found for '{imp.Uri}' has the target namespace '{loaded.TargetNamespace}'");
                if (!module.DirectImports.Contains(loaded)) module.DirectImports.Add(loaded);
            }
        }
    }

    private IReadOnlyList<XQueryModuleSource> ResolveImport(ModuleImport imp, QueryModule importer)
    {
        if (_resolver == null)
            throw new XPathStaticException("XQST0059", $"The module '{imp.Uri}' cannot be found: no module resolver is set and no security policy enables loading by location hint");
        var sources = _resolver.Resolve(imp.Uri, imp.LocationHints, importer.Static.BaseUri);
        if (sources == null || sources.Count == 0)
            throw new XPathStaticException("XQST0059", $"The module '{imp.Uri}' cannot be found" + (imp.LocationHints.Length > 0 ? $" at {string.Join(", ", imp.LocationHints)}" : ""));
        return sources;
    }

    private ParsedModule Parse(XQueryModuleSource src, string key)
    {
        if (src.Location != null && _cache.TryGetValue(key, out var hit) && hit.Raw == src.Text) return hit;
        var text = src.Text.Replace("\r\n", "\n").Replace('\r', '\n');   // XML end-of-line handling
        var ns = _host.Namespaces.Clone();
        var parsed = new ParsedModule(src.Text, text, XQueryParser.ParseModule(text, ns, _host.Schema, _token), ns);
        if (src.Location != null) _cache[key] = parsed;
        return parsed;
    }

    /// <summary>XQST0093: a module that (transitively) imports itself.</summary>
    private void CheckNoCycles()
    {
        var state = new Dictionary<QueryModule, int>();   // 1 = on the stack, 2 = done
        void Visit(QueryModule m)
        {
            state[m] = 1;
            foreach (var n in m.DirectImports)
            {
                if (state.TryGetValue(n, out var s))
                {
                    if (s == 1) throw new XPathStaticException("XQST0093", $"The module import graph contains a cycle through the namespace '{n.TargetNamespace}'");
                }
                else Visit(n);
            }
            state[m] = 2;
        }
        Visit(Main);
    }
}
