using Xslt.XPath;

namespace Xslt;

/// <summary>
/// Declares the namespace URI of the extension functions of a class. Required by <see cref="ExtensionFunctionSetBuilder.Type{T}(Action{ExtensionFunctionOptions}?)"/>
/// and the only way <see cref="ExtensionFunctionSetBuilder.AddAssembly"/> recognises a class: a type without it is never registered.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
public sealed class XPathNamespaceAttribute : Attribute
{
    /// <summary>The namespace URI (non-empty, not reserved).</summary>
    public string NamespaceUri { get; }

    /// <summary>Declares the namespace URI of the extension functions of the type.</summary>
    public XPathNamespaceAttribute(string namespaceUri) => NamespaceUri = namespaceUri ?? throw new ArgumentNullException(nameof(namespaceUri));
}

/// <summary>
/// Marks a public method as an extension function. Only methods carrying it are ever registered. The method name defaults to the kebab-case of the
/// .NET name (<c>ConcatAll</c> becomes <c>concat-all</c>). Optional (default-valued) and <see cref="XPathOptionalAttribute"/> parameters and
/// <c>params</c> arrays produce a range of arities. Generic, <c>ref</c>/<c>out</c>, and <c>Task</c>-returning methods are rejected at registration.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class XPathFunctionAttribute : Attribute
{
    /// <summary>Marks a method as an extension function named after the method in kebab-case (<c>ConcatAll</c> becomes <c>concat-all</c>).</summary>
    public XPathFunctionAttribute() { }

    /// <summary>Marks a method as an extension function with an explicit local name.</summary>
    public XPathFunctionAttribute(string name) => Name = name ?? throw new ArgumentNullException(nameof(name));

    /// <summary>The local name; null derives it from the method name.</summary>
    public string? Name { get; }
    /// <summary>See <see cref="ExtensionFunctionOptions.Deterministic"/>.</summary>
    public bool Deterministic { get; set; }
    /// <summary>See <see cref="ExtensionFunctionOptions.VisibleInDynamicEvaluation"/>.</summary>
    public bool VisibleInDynamicEvaluation { get; set; }
    /// <summary>See <see cref="ExtensionFunctionOptions.Trusted"/>.</summary>
    public bool Trusted { get; set; }
    /// <summary>See <see cref="ExtensionFunctionOptions.Streamability"/>.</summary>
    public ExtensionStreamability Streamability { get; set; }
    /// <summary>See <see cref="ExtensionFunctionOptions.Description"/>.</summary>
    public string? Description { get; set; }
}

/// <summary>
/// Marks a nullable parameter (<c>string?</c>, <c>Nullable&lt;T&gt;</c>) without a C# default value as optional: the function is also callable
/// without it (and without any parameter after it, which must be optional too), and the parameter is then <c>null</c>. Works on lambda parameters.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter, AllowMultiple = false, Inherited = false)]
public sealed class XPathOptionalAttribute : Attribute;

/// <summary>How the instance of a type registered with a host factory (<see cref="ExtensionFunctionSetBuilder.Type{T}(Func{IServiceProvider?, T}, ExtensionLifetime, Action{ExtensionFunctionOptions}?)"/>) is obtained. The engine only calls the host's factory; it never creates objects itself.</summary>
public enum ExtensionLifetime
{
    /// <summary>The factory runs once, on first use, with the provider of the function set; the instance is shared by all transformations and must be thread-safe.</summary>
    Singleton,
    /// <summary>The factory runs once per transformation (the instance is kept for the run); outside a transformation (plain XPath) it behaves as <see cref="PerCall"/>.</summary>
    PerTransformation,
    /// <summary>The factory runs for every call.</summary>
    PerCall,
}
