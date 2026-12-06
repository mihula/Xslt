using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Xslt.XPath;

namespace Xslt;

// Typed delegate overloads, so a lambda with implicit parameter types can be registered (Function<string, string>(ns, "f", s => s + "!")).
// Each one is the Delegate overload with the same analysis; the .NET signature is the XPath signature. They have lower overload priority: a lambda with
// explicit parameter types (or defaults, params) keeps binding to the Delegate overload and its natural delegate type; these catch the implicit-typed lambdas.
public sealed partial class ExtensionFunctionSetBuilder
{
    /// <summary>Registers a typed function with 0 parameter(s): see <see cref="Function(string, string, Delegate, Action{ExtensionFunctionOptions}?)"/>.</summary>
    /// <param name="namespaceUri">The namespace URI of the function.</param>
    /// <param name="name">The local name of the function (an NCName).</param>
    /// <param name="function">The delegate that implements the function.</param>
    /// <param name="configure">Sets the options of the function, or <c>null</c> for the defaults.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The namespace is empty, reserved or outside the allow-list, the name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.</exception>
    [OverloadResolutionPriority(-1)]
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionFunctionSetBuilder Function<TResult>(string namespaceUri, string name, Func<TResult> function, Action<ExtensionFunctionOptions>? configure = null) =>
        Function(namespaceUri, name, (Delegate)function, configure);

    /// <summary>Registers a typed function with 1 parameter(s): see <see cref="Function(string, string, Delegate, Action{ExtensionFunctionOptions}?)"/>.</summary>
    /// <param name="namespaceUri">The namespace URI of the function.</param>
    /// <param name="name">The local name of the function (an NCName).</param>
    /// <param name="function">The delegate that implements the function.</param>
    /// <param name="configure">Sets the options of the function, or <c>null</c> for the defaults.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The namespace is empty, reserved or outside the allow-list, the name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.</exception>
    [OverloadResolutionPriority(-1)]
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionFunctionSetBuilder Function<T1, TResult>(string namespaceUri, string name, Func<T1, TResult> function, Action<ExtensionFunctionOptions>? configure = null) =>
        Function(namespaceUri, name, (Delegate)function, configure);

    /// <summary>Registers a typed function with 2 parameter(s): see <see cref="Function(string, string, Delegate, Action{ExtensionFunctionOptions}?)"/>.</summary>
    /// <param name="namespaceUri">The namespace URI of the function.</param>
    /// <param name="name">The local name of the function (an NCName).</param>
    /// <param name="function">The delegate that implements the function.</param>
    /// <param name="configure">Sets the options of the function, or <c>null</c> for the defaults.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The namespace is empty, reserved or outside the allow-list, the name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.</exception>
    [OverloadResolutionPriority(-1)]
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionFunctionSetBuilder Function<T1, T2, TResult>(string namespaceUri, string name, Func<T1, T2, TResult> function, Action<ExtensionFunctionOptions>? configure = null) =>
        Function(namespaceUri, name, (Delegate)function, configure);

    /// <summary>Registers a typed function with 3 parameter(s): see <see cref="Function(string, string, Delegate, Action{ExtensionFunctionOptions}?)"/>.</summary>
    /// <param name="namespaceUri">The namespace URI of the function.</param>
    /// <param name="name">The local name of the function (an NCName).</param>
    /// <param name="function">The delegate that implements the function.</param>
    /// <param name="configure">Sets the options of the function, or <c>null</c> for the defaults.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The namespace is empty, reserved or outside the allow-list, the name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.</exception>
    [OverloadResolutionPriority(-1)]
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionFunctionSetBuilder Function<T1, T2, T3, TResult>(string namespaceUri, string name, Func<T1, T2, T3, TResult> function, Action<ExtensionFunctionOptions>? configure = null) =>
        Function(namespaceUri, name, (Delegate)function, configure);

    /// <summary>Registers a typed function with 4 parameter(s): see <see cref="Function(string, string, Delegate, Action{ExtensionFunctionOptions}?)"/>.</summary>
    /// <param name="namespaceUri">The namespace URI of the function.</param>
    /// <param name="name">The local name of the function (an NCName).</param>
    /// <param name="function">The delegate that implements the function.</param>
    /// <param name="configure">Sets the options of the function, or <c>null</c> for the defaults.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The namespace is empty, reserved or outside the allow-list, the name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.</exception>
    [OverloadResolutionPriority(-1)]
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionFunctionSetBuilder Function<T1, T2, T3, T4, TResult>(string namespaceUri, string name, Func<T1, T2, T3, T4, TResult> function, Action<ExtensionFunctionOptions>? configure = null) =>
        Function(namespaceUri, name, (Delegate)function, configure);

    /// <summary>Registers a typed function with 5 parameter(s): see <see cref="Function(string, string, Delegate, Action{ExtensionFunctionOptions}?)"/>.</summary>
    /// <param name="namespaceUri">The namespace URI of the function.</param>
    /// <param name="name">The local name of the function (an NCName).</param>
    /// <param name="function">The delegate that implements the function.</param>
    /// <param name="configure">Sets the options of the function, or <c>null</c> for the defaults.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The namespace is empty, reserved or outside the allow-list, the name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.</exception>
    [OverloadResolutionPriority(-1)]
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionFunctionSetBuilder Function<T1, T2, T3, T4, T5, TResult>(string namespaceUri, string name, Func<T1, T2, T3, T4, T5, TResult> function, Action<ExtensionFunctionOptions>? configure = null) =>
        Function(namespaceUri, name, (Delegate)function, configure);

    /// <summary>Registers a typed function with 6 parameter(s): see <see cref="Function(string, string, Delegate, Action{ExtensionFunctionOptions}?)"/>.</summary>
    /// <param name="namespaceUri">The namespace URI of the function.</param>
    /// <param name="name">The local name of the function (an NCName).</param>
    /// <param name="function">The delegate that implements the function.</param>
    /// <param name="configure">Sets the options of the function, or <c>null</c> for the defaults.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The namespace is empty, reserved or outside the allow-list, the name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.</exception>
    [OverloadResolutionPriority(-1)]
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionFunctionSetBuilder Function<T1, T2, T3, T4, T5, T6, TResult>(string namespaceUri, string name, Func<T1, T2, T3, T4, T5, T6, TResult> function, Action<ExtensionFunctionOptions>? configure = null) =>
        Function(namespaceUri, name, (Delegate)function, configure);

    /// <summary>Registers a typed function with 7 parameter(s): see <see cref="Function(string, string, Delegate, Action{ExtensionFunctionOptions}?)"/>.</summary>
    /// <param name="namespaceUri">The namespace URI of the function.</param>
    /// <param name="name">The local name of the function (an NCName).</param>
    /// <param name="function">The delegate that implements the function.</param>
    /// <param name="configure">Sets the options of the function, or <c>null</c> for the defaults.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The namespace is empty, reserved or outside the allow-list, the name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.</exception>
    [OverloadResolutionPriority(-1)]
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionFunctionSetBuilder Function<T1, T2, T3, T4, T5, T6, T7, TResult>(string namespaceUri, string name, Func<T1, T2, T3, T4, T5, T6, T7, TResult> function, Action<ExtensionFunctionOptions>? configure = null) =>
        Function(namespaceUri, name, (Delegate)function, configure);

    /// <summary>Registers a typed function with 8 parameter(s): see <see cref="Function(string, string, Delegate, Action{ExtensionFunctionOptions}?)"/>.</summary>
    /// <param name="namespaceUri">The namespace URI of the function.</param>
    /// <param name="name">The local name of the function (an NCName).</param>
    /// <param name="function">The delegate that implements the function.</param>
    /// <param name="configure">Sets the options of the function, or <c>null</c> for the defaults.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The namespace is empty, reserved or outside the allow-list, the name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.</exception>
    [OverloadResolutionPriority(-1)]
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionFunctionSetBuilder Function<T1, T2, T3, T4, T5, T6, T7, T8, TResult>(string namespaceUri, string name, Func<T1, T2, T3, T4, T5, T6, T7, T8, TResult> function, Action<ExtensionFunctionOptions>? configure = null) =>
        Function(namespaceUri, name, (Delegate)function, configure);

}

public sealed partial class ExtensionNamespaceBuilder
{
    /// <summary>See <see cref="ExtensionFunctionSetBuilder.Function{TResult}"/>.</summary>
    /// <param name="name">The local name of the function (an NCName).</param>
    /// <param name="function">The delegate that implements the function.</param>
    /// <param name="configure">Sets the options of the function, or <c>null</c> for the defaults.</param>
    /// <returns>This namespace builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.</exception>
    [OverloadResolutionPriority(-1)]
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionNamespaceBuilder Function<TResult>(string name, Func<TResult> function, Action<ExtensionFunctionOptions>? configure = null)
    {
        _owner.AddDelegate(_namespace, name, function, configure);
        return this;
    }

    /// <summary>See <see cref="ExtensionFunctionSetBuilder.Function{T1, TResult}"/>.</summary>
    /// <param name="name">The local name of the function (an NCName).</param>
    /// <param name="function">The delegate that implements the function.</param>
    /// <param name="configure">Sets the options of the function, or <c>null</c> for the defaults.</param>
    /// <returns>This namespace builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.</exception>
    [OverloadResolutionPriority(-1)]
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionNamespaceBuilder Function<T1, TResult>(string name, Func<T1, TResult> function, Action<ExtensionFunctionOptions>? configure = null)
    {
        _owner.AddDelegate(_namespace, name, function, configure);
        return this;
    }

    /// <summary>See <see cref="ExtensionFunctionSetBuilder.Function{T1, T2, TResult}"/>.</summary>
    /// <param name="name">The local name of the function (an NCName).</param>
    /// <param name="function">The delegate that implements the function.</param>
    /// <param name="configure">Sets the options of the function, or <c>null</c> for the defaults.</param>
    /// <returns>This namespace builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.</exception>
    [OverloadResolutionPriority(-1)]
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionNamespaceBuilder Function<T1, T2, TResult>(string name, Func<T1, T2, TResult> function, Action<ExtensionFunctionOptions>? configure = null)
    {
        _owner.AddDelegate(_namespace, name, function, configure);
        return this;
    }

    /// <summary>See <see cref="ExtensionFunctionSetBuilder.Function{T1, T2, T3, TResult}"/>.</summary>
    /// <param name="name">The local name of the function (an NCName).</param>
    /// <param name="function">The delegate that implements the function.</param>
    /// <param name="configure">Sets the options of the function, or <c>null</c> for the defaults.</param>
    /// <returns>This namespace builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.</exception>
    [OverloadResolutionPriority(-1)]
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionNamespaceBuilder Function<T1, T2, T3, TResult>(string name, Func<T1, T2, T3, TResult> function, Action<ExtensionFunctionOptions>? configure = null)
    {
        _owner.AddDelegate(_namespace, name, function, configure);
        return this;
    }

    /// <summary>See <see cref="ExtensionFunctionSetBuilder.Function{T1, T2, T3, T4, TResult}"/>.</summary>
    /// <param name="name">The local name of the function (an NCName).</param>
    /// <param name="function">The delegate that implements the function.</param>
    /// <param name="configure">Sets the options of the function, or <c>null</c> for the defaults.</param>
    /// <returns>This namespace builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.</exception>
    [OverloadResolutionPriority(-1)]
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionNamespaceBuilder Function<T1, T2, T3, T4, TResult>(string name, Func<T1, T2, T3, T4, TResult> function, Action<ExtensionFunctionOptions>? configure = null)
    {
        _owner.AddDelegate(_namespace, name, function, configure);
        return this;
    }

    /// <summary>See <see cref="ExtensionFunctionSetBuilder.Function{T1, T2, T3, T4, T5, TResult}"/>.</summary>
    /// <param name="name">The local name of the function (an NCName).</param>
    /// <param name="function">The delegate that implements the function.</param>
    /// <param name="configure">Sets the options of the function, or <c>null</c> for the defaults.</param>
    /// <returns>This namespace builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.</exception>
    [OverloadResolutionPriority(-1)]
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionNamespaceBuilder Function<T1, T2, T3, T4, T5, TResult>(string name, Func<T1, T2, T3, T4, T5, TResult> function, Action<ExtensionFunctionOptions>? configure = null)
    {
        _owner.AddDelegate(_namespace, name, function, configure);
        return this;
    }

    /// <summary>See <see cref="ExtensionFunctionSetBuilder.Function{T1, T2, T3, T4, T5, T6, TResult}"/>.</summary>
    /// <param name="name">The local name of the function (an NCName).</param>
    /// <param name="function">The delegate that implements the function.</param>
    /// <param name="configure">Sets the options of the function, or <c>null</c> for the defaults.</param>
    /// <returns>This namespace builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.</exception>
    [OverloadResolutionPriority(-1)]
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionNamespaceBuilder Function<T1, T2, T3, T4, T5, T6, TResult>(string name, Func<T1, T2, T3, T4, T5, T6, TResult> function, Action<ExtensionFunctionOptions>? configure = null)
    {
        _owner.AddDelegate(_namespace, name, function, configure);
        return this;
    }

    /// <summary>See <see cref="ExtensionFunctionSetBuilder.Function{T1, T2, T3, T4, T5, T6, T7, TResult}"/>.</summary>
    /// <param name="name">The local name of the function (an NCName).</param>
    /// <param name="function">The delegate that implements the function.</param>
    /// <param name="configure">Sets the options of the function, or <c>null</c> for the defaults.</param>
    /// <returns>This namespace builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.</exception>
    [OverloadResolutionPriority(-1)]
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionNamespaceBuilder Function<T1, T2, T3, T4, T5, T6, T7, TResult>(string name, Func<T1, T2, T3, T4, T5, T6, T7, TResult> function, Action<ExtensionFunctionOptions>? configure = null)
    {
        _owner.AddDelegate(_namespace, name, function, configure);
        return this;
    }

    /// <summary>See <see cref="ExtensionFunctionSetBuilder.Function{T1, T2, T3, T4, T5, T6, T7, T8, TResult}"/>.</summary>
    /// <param name="name">The local name of the function (an NCName).</param>
    /// <param name="function">The delegate that implements the function.</param>
    /// <param name="configure">Sets the options of the function, or <c>null</c> for the defaults.</param>
    /// <returns>This namespace builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.</exception>
    [OverloadResolutionPriority(-1)]
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionNamespaceBuilder Function<T1, T2, T3, T4, T5, T6, T7, T8, TResult>(string name, Func<T1, T2, T3, T4, T5, T6, T7, T8, TResult> function, Action<ExtensionFunctionOptions>? configure = null)
    {
        _owner.AddDelegate(_namespace, name, function, configure);
        return this;
    }

}
