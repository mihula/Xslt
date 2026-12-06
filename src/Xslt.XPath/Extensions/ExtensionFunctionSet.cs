using System.Collections.ObjectModel;
using System.Text;
using Xslt.XPath.Extensions.Invoker;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt;

/// <summary>
/// The host functions a host exposes to XPath, XSLT and XQuery code: immutable and safe to share between threads and transformations. Build it
/// with <see cref="ExtensionFunctionSetBuilder"/>; give it to a <see cref="StaticContext"/> (<c>AddExtensionFunctions</c> /
/// <c>WithExtensionFunctions</c>) or to a compiler option. Functions are registered into a <see cref="FunctionLibrary"/> together with their
/// signatures, so a call, <c>function-lookup</c>, <c>function-arity</c> and <c>function-available</c> see them like any other function.
/// </summary>
public sealed class ExtensionFunctionSet
{
    private readonly ExtensionFunctionDescriptor[] _functions;
    private readonly Dictionary<QName, ExtensionFunctionDescriptor[]> _byName;
    private readonly string[] _namespaces;
    private readonly ExtensionFunctionAdapter[] _adapters;

    internal ExtensionFunctionSet(ExtensionFunctionDescriptor[] functions, ExtensionFunctionAdapter[] adapters, IServiceProvider? services, ExtensionExceptionDetail detail,
        IEnumerable<string> namespaces)
    {
        _functions = functions; _adapters = adapters; Services = services; ExceptionDetail = detail;
        _byName = functions.GroupBy(f => f.Name).ToDictionary(g => g.Key, g => g.ToArray());
        _namespaces = [.. namespaces.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        Functions = new ReadOnlyCollection<ExtensionFunctionDescriptor>(_functions);
        Namespaces = new ReadOnlyCollection<string>(_namespaces);
    }

    /// <summary>A set without functions.</summary>
    public static ExtensionFunctionSet Empty { get; } = new ExtensionFunctionSetBuilder().Build();

    /// <summary>All registered functions, ordered by namespace, local name and arity.</summary>
    public IReadOnlyList<ExtensionFunctionDescriptor> Functions { get; }

    /// <summary>The allow-listed namespaces: exactly the namespaces the host registered functions or namespace blocks in.</summary>
    public IReadOnlyList<string> Namespaces { get; }

    /// <summary>The service provider the host supplied, if any (reachable through <see cref="ExtensionContext.Services"/>).</summary>
    public IServiceProvider? Services { get; }

    /// <summary>What an error raised for a host exception contains.</summary>
    public ExtensionExceptionDetail ExceptionDetail { get; }

    /// <summary>True when the host registered the namespace (the allow-list test).</summary>
    /// <param name="namespaceUri">The namespace URI.</param>
    /// <returns><c>true</c> when functions are registered in the namespace.</returns>
    public bool IsNamespaceAllowed(string namespaceUri) => Array.BinarySearch(_namespaces, namespaceUri, StringComparer.Ordinal) >= 0;

    /// <summary>True when a function with this name is registered for the arity.</summary>
    /// <param name="name">The expanded name of the function.</param>
    /// <param name="arity">The number of arguments.</param>
    /// <returns><c>true</c> when a registered function covers the name and arity.</returns>
    public bool Contains(QName name, int arity) => TryGetDescriptor(name, arity, out _);

    /// <summary>The descriptor covering the name and arity.</summary>
    /// <param name="name">The expanded name of the function.</param>
    /// <param name="arity">The number of arguments.</param>
    /// <param name="descriptor">Receives the descriptor, or <c>null</c> when none covers the name and arity.</param>
    /// <returns><c>true</c> when a descriptor was found.</returns>
    public bool TryGetDescriptor(QName name, int arity, out ExtensionFunctionDescriptor descriptor)
    {
        if (_byName.TryGetValue(name, out var list))
            foreach (var d in list)
                if (d.Covers(arity)) { descriptor = d; return true; }
        descriptor = null!;
        return false;
    }

    /// <summary>
    /// Builds every invoker now (otherwise each is built on its first call), so the first call pays no expression-tree compile or JIT. Large sets are compiled on
    /// several threads (each function compiles independently and exactly once); the call returns when all are ready. Safe to call repeatedly and concurrently.
    /// </summary>
    public void Warmup()
    {
        if (_adapters.Length < 8) { foreach (var a in _adapters) a.Warmup(); return; }
        try { Parallel.ForEach(_adapters, a => a.Warmup()); }
        catch (AggregateException e) when (e.InnerExceptions.Count > 0)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerExceptions[0]).Throw();
        }
    }

    /// <summary>
    /// Registers the functions and their signatures in <paramref name="library"/> (a private, modifiable library such as a clone of a standard
    /// one). A later registration of the same name and arity replaces an earlier one.
    /// </summary>
    internal void RegisterInto(FunctionLibrary library)
    {
        ArgumentNullException.ThrowIfNull(library);
        foreach (var f in _functions)
        {
            library.Register(f.Name, f.MinArity, f.MaxArity, f.Function);
            foreach (var (arity, sig) in f.Signatures) library.RegisterSignature(f.Name, arity, sig);
        }
    }

    /// <summary>Registers the signatures only (a library rebuilt for another language version keeps the host functions but not their signatures).</summary>
    internal void RegisterSignaturesInto(FunctionLibrary library)
    {
        foreach (var f in _functions)
            foreach (var (arity, sig) in f.Signatures) library.RegisterSignature(f.Name, arity, sig);
    }

    private ExtensionFunctionSet? _dynamicSubset;
    private bool _dynamicSubsetBuilt;

    /// <summary>
    /// The part of the set that dynamically evaluated code may call (the functions flagged <c>VisibleInDynamicEvaluation</c>), as <c>xsl:evaluate</c> sees it. Null when no function is
    /// visible, this set when all are. Built once; used by <c>fn:load-xquery-module</c> to decide what a loaded module inherits.
    /// </summary>
    internal ExtensionFunctionSet? DynamicSubset()
    {
        if (_dynamicSubsetBuilt) return _dynamicSubset;
        lock (_adapters)
        {
            if (_dynamicSubsetBuilt) return _dynamicSubset;
            var idx = Enumerable.Range(0, _functions.Length).Where(i => _functions[i].VisibleInDynamicEvaluation).ToArray();
            _dynamicSubset = idx.Length == 0 ? null : idx.Length == _functions.Length ? this
                : new ExtensionFunctionSet(idx.Select(i => _functions[i]).ToArray(), idx.Select(i => _adapters[i]).ToArray(), Services, ExceptionDetail, idx.Select(i => _functions[i].Namespace));
            _dynamicSubsetBuilt = true;
            return _dynamicSubset;
        }
    }

    /// <summary>A deterministic text listing of the set for audit and golden tests: one line per function, sorted.</summary>
    public string Describe()
    {
        var sb = new StringBuilder();
        foreach (var f in _functions)
        {
            sb.Append("Q{").Append(f.Namespace).Append('}').Append(f.LocalName);
            if (f.ParameterTypes != null) sb.Append('(').Append(string.Join(", ", f.ParameterTypes)).Append(") as ").Append(f.ReturnType);
            else sb.Append('#').Append(f.MinArity).Append(f.MaxArity == f.MinArity ? "" : f.MaxArity < 0 ? "..*" : ".." + f.MaxArity).Append(" (raw)");
            var flags = new List<string>();
            if (f.Deterministic) flags.Add("deterministic");
            if (f.UsesContext) flags.Add("context");
            if (f.ParameterTypes != null && f.MinArity != f.MaxArity) flags.Add("arity " + f.MinArity + ".." + (f.MaxArity < 0 ? "*" : f.MaxArity));
            if (f.VisibleInDynamicEvaluation) flags.Add("dynamic");
            if (f.AvailableInUseWhen) flags.Add("use-when");
            if (f.Streamability == ExtensionStreamability.Motionless) flags.Add("motionless");
            if (flags.Count > 0) sb.Append(" [").Append(string.Join(", ", flags)).Append(']');
            if (f.Description != null) sb.Append(" - ").Append(f.Description);
            sb.Append('\n');
        }
        return sb.ToString();
    }
}
