using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text;
using Xslt.XPath.Extensions.Discovery;
using Xslt.XPath.Extensions.Invoker;
using Xslt.XPath;

namespace Xslt;

// Method and type registration. Everything here is opt-in and lazy: reflection happens only when the host calls one of these members;
// Build() and the default path never see it. The engine never creates objects: instances are passed in, supplied by a host factory, or
// looked up in a service provider the host owns.
public sealed partial class ExtensionFunctionSetBuilder
{
    /// <summary>
    /// Registers one method as a function (the .NET signature is the XPath signature, see <see cref="Function(string, string, Delegate, Action{ExtensionFunctionOptions}?)"/>).
    /// A static method takes no <paramref name="target"/>; an instance method needs one. Generic methods, <c>ref</c>/<c>out</c> parameters and
    /// <c>Task</c> results are rejected (<see cref="ExtensionErrorCodes.UnsupportedType"/>, <see cref="ExtensionErrorCodes.AsyncNotSupported"/>).
    /// </summary>
    /// <param name="namespaceUri">The namespace URI of the function.</param>
    /// <param name="name">The local name of the function (an NCName).</param>
    /// <param name="method">The method that implements the function.</param>
    /// <param name="target">The object an instance method is bound to, or <c>null</c> for a static method.</param>
    /// <param name="configure">Sets the options of the function, or <c>null</c> for the defaults.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="method"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The namespace is empty, reserved or outside the allow-list, the name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.</exception>
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionFunctionSetBuilder Function(string namespaceUri, string name, MethodInfo method, object? target = null, Action<ExtensionFunctionOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(method);
        return AddMethod(namespaceUri, name, method, target, null, configure, null);
    }

    /// <summary>
    /// Registers the <see cref="XPathFunctionAttribute"/> methods of <typeparamref name="T"/> in the namespace of its <see cref="XPathNamespaceAttribute"/>.
    /// Static methods need nothing. Instance methods get their object from the service provider at call time (<see cref="ExtensionContext.GetService(System.Type)"/>:
    /// the provider of the transformation, else <see cref="Services"/>); a missing instance fails the call with <see cref="ExtensionErrorCodes.InstanceUnavailable"/>.
    /// The engine never constructs <typeparamref name="T"/>. <paramref name="configure"/> applies to every function of the type, after the attribute values.
    /// </summary>
    /// <typeparam name="T">The type that carries <see cref="XPathNamespaceAttribute"/> and the <see cref="XPathFunctionAttribute"/> methods.</typeparam>
    /// <param name="configure">Sets the options of every registered function after the attribute values, or <c>null</c> for none.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ExtensionRegistrationException">The type has no <see cref="XPathNamespaceAttribute"/> or no function method, or a registration fails; nothing is registered then.</exception>
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionFunctionSetBuilder Type<T>(Action<ExtensionFunctionOptions>? configure = null) where T : class =>
        RegisterType(typeof(T), null, null, configure);

    /// <summary>
    /// Like <see cref="Type{T}(Action{ExtensionFunctionOptions}?)"/>, with instance methods bound to <paramref name="instance"/>: a singleton shared by all
    /// transformations, which must be thread-safe (the host owns thread safety).
    /// </summary>
    /// <typeparam name="T">The type that carries the attributes.</typeparam>
    /// <param name="instance">The object the instance methods are bound to.</param>
    /// <param name="configure">Sets the options of every registered function after the attribute values, or <c>null</c> for none.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="instance"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The type has no <see cref="XPathNamespaceAttribute"/> or no function method, or a registration fails; nothing is registered then.</exception>
    [System.Runtime.CompilerServices.OverloadResolutionPriority(-1)]   // Type(typeof(X)) binds to the non-generic overload
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionFunctionSetBuilder Type<T>(T instance, Action<ExtensionFunctionOptions>? configure = null) where T : class
    {
        ArgumentNullException.ThrowIfNull(instance);
        return RegisterType(typeof(T), instance, null, configure);
    }

    /// <summary>
    /// Like <see cref="Type{T}(Action{ExtensionFunctionOptions}?)"/>, with instance methods bound to what the host's <paramref name="factory"/> returns,
    /// obtained with the given <paramref name="lifetime"/>. The factory receives the service provider (the set's for a singleton, the transformation's
    /// otherwise) and must not return null.
    /// </summary>
    /// <typeparam name="T">The type that carries the attributes.</typeparam>
    /// <param name="factory">Returns the object an instance method is called on.</param>
    /// <param name="lifetime">How long an object returned by the factory is kept.</param>
    /// <param name="configure">Sets the options of every registered function after the attribute values, or <c>null</c> for none.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="factory"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The type has no <see cref="XPathNamespaceAttribute"/> or no function method, or a registration fails; nothing is registered then.</exception>
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionFunctionSetBuilder Type<T>(Func<IServiceProvider?, T> factory, ExtensionLifetime lifetime, Action<ExtensionFunctionOptions>? configure = null) where T : class
    {
        ArgumentNullException.ThrowIfNull(factory);
        return RegisterType(typeof(T), null, InstanceSources.FromFactory(sp => factory(sp), lifetime, typeof(T)), configure);
    }

    /// <summary>
    /// Non-generic form of <see cref="Type{T}(Action{ExtensionFunctionOptions}?)"/> (the only one for a static class); <paramref name="instance"/>, when given, binds
    /// the instance methods.
    /// </summary>
    /// <param name="type">The type that carries the attributes.</param>
    /// <param name="instance">The object the instance methods are bound to, or <c>null</c>.</param>
    /// <param name="configure">Sets the options of every registered function after the attribute values, or <c>null</c> for none.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException"><paramref name="instance"/> is not an instance of <paramref name="type"/>, the type is an open generic type or has no <see cref="XPathNamespaceAttribute"/> or no function method, or a registration fails; nothing is registered then.</exception>
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionFunctionSetBuilder Type(System.Type type, object? instance = null, Action<ExtensionFunctionOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (instance != null && !type.IsInstanceOfType(instance)) throw new ExtensionRegistrationException(ExtensionErrorCodes.InvalidRegistration, $"The instance is not a {type.FullName}");
        return RegisterType(type, instance, null, configure);
    }

    /// <summary>
    /// The only assembly scan, and it happens only when the host calls it: registers every public type of <paramref name="assembly"/> that carries
    /// <see cref="XPathNamespaceAttribute"/> and has <see cref="XPathFunctionAttribute"/> methods (and passes <paramref name="filter"/>), as
    /// <see cref="Type(System.Type, object?, Action{ExtensionFunctionOptions}?)"/> does without an instance: static methods work, instance methods need a service provider.
    /// Types without the namespace attribute are never touched. A rejected signature fails the whole call and registers nothing. Types are processed in ordinal name order.
    /// </summary>
    /// <param name="assembly">The assembly to scan.</param>
    /// <param name="filter">Selects the types to register, or <c>null</c> for all of them.</param>
    /// <param name="configure">Sets the options of every registered function after the attribute values, or <c>null</c> for none.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="assembly"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">A registration fails; nothing is registered then.</exception>
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionFunctionSetBuilder AddAssembly(Assembly assembly, Func<System.Type, bool>? filter = null, Action<ExtensionFunctionOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        System.Type[] types;
        try { types = assembly.GetTypes(); }
        catch (ReflectionTypeLoadException e) { types = [.. e.Types.Where(t => t != null)!]; }
        Array.Sort(types, (a, b) => string.CompareOrdinal(a.FullName, b.FullName));
        Atomic(() =>
        {
            foreach (var t in types)
            {
                if (!t.IsVisible || t.IsGenericTypeDefinition || t.IsValueType || t.IsEnum || t.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false)) continue;
                if (t.GetCustomAttribute<XPathNamespaceAttribute>(false) == null) continue;
                if (filter != null && !filter(t)) continue;
                if (ExtensionDiscovery.Find(t).Count == 0) continue;
                RegisterType(t, null, null, configure);
            }
        });
        return this;
    }

    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    internal ExtensionFunctionSetBuilder AddMethod(string ns, string name, MethodInfo method, object? target, Func<ExtensionContext, object>? source,
        Action<ExtensionFunctionOptions>? configure, XPathFunctionAttribute? attribute)
    {
        string display = Validate(ns, name);
        var options = Configure(attribute == null ? configure : o => { ExtensionDiscovery.Apply(attribute, o); configure?.Invoke(o); });
        var plan = DelegatePlan.Analyze(method, target, source, display, _mappers, options.ReturnTypeText);
        Add(new Pending(ns, name, plan.MinArity, plan.MaxArity, plan, null, null, options, plan.ResultCheck));
        return this;
    }

    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    private ExtensionFunctionSetBuilder RegisterType(System.Type type, object? instance, Func<ExtensionContext, object>? source, Action<ExtensionFunctionOptions>? configure)
    {
        string who = type.FullName ?? type.Name;
        if (type.ContainsGenericParameters) throw new ExtensionRegistrationException(ExtensionErrorCodes.UnsupportedType, $"{who}: an open generic type cannot be registered");
        var ns = type.GetCustomAttribute<XPathNamespaceAttribute>(false)
            ?? throw new ExtensionRegistrationException(ExtensionErrorCodes.InvalidRegistration, $"{who} has no [XPathNamespace] attribute");
        var methods = ExtensionDiscovery.Find(type);
        if (methods.Count == 0) throw new ExtensionRegistrationException(ExtensionErrorCodes.InvalidRegistration, $"{who} has no public method with [XPathFunction]");
        Func<ExtensionContext, object>? provided = null;
        Atomic(() =>
        {
            foreach (var (m, a) in methods)
            {
                string name = a.Name ?? ExtensionDiscovery.KebabCase(m.Name);
                if (m.IsStatic) { AddMethod(ns.NamespaceUri, name, m, null, null, configure, a); continue; }
                if (instance != null) { AddMethod(ns.NamespaceUri, name, m, instance, null, configure, a); continue; }
                if (type.IsValueType) throw new ExtensionRegistrationException(ExtensionErrorCodes.InvalidRegistration, $"{who}.{m.Name}: instance methods of a value type need an explicit instance");
                AddMethod(ns.NamespaceUri, name, m, null, source ?? (provided ??= InstanceSources.FromProvider(type)), configure, a);
            }
        });
        return this;
    }

    /// <summary>Runs a multi-function registration all or nothing.</summary>
    private void Atomic(Action action)
    {
        int count = _pending.Count;
        var namespaces = new HashSet<string>(_namespaces, StringComparer.Ordinal);
        try { action(); }
        catch
        {
            for (int i = count; i < _pending.Count; i++) _byName[(_pending[i].Namespace, _pending[i].Local)].Remove(_pending[i]);
            _pending.RemoveRange(count, _pending.Count - count);
            _namespaces.Clear();
            _namespaces.UnionWith(namespaces);
            throw;
        }
    }
}

public sealed partial class ExtensionNamespaceBuilder
{
    /// <summary>See <see cref="ExtensionFunctionSetBuilder.Function(string, string, MethodInfo, object?, Action{ExtensionFunctionOptions}?)"/>.</summary>
    /// <param name="name">The local name of the function (an NCName).</param>
    /// <param name="method">The method that implements the function.</param>
    /// <param name="target">The object an instance method is bound to, or <c>null</c> for a static method.</param>
    /// <param name="configure">Sets the options of the function, or <c>null</c> for the defaults.</param>
    /// <returns>This namespace builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="method"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.</exception>
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionNamespaceBuilder Function(string name, MethodInfo method, object? target = null, Action<ExtensionFunctionOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(method);
        _owner.AddMethod(_namespace, name, method, target, null, configure, null);
        return this;
    }
}
