# `ExtensionFunctionSetBuilder` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class ExtensionFunctionSetBuilder
```

Collects host functions and produces an immutable [`ExtensionFunctionSet`](Xslt.ExtensionFunctionSet.md). A builder is not thread-safe; the set it builds is. Rules checked at registration (an [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md) with an [`ExtensionErrorCodes`](Xslt.ExtensionErrorCodes.md) code): the namespace must be non-empty and not reserved, and inside the allow-list when [`ExtensionFunctionSetBuilder.AllowNamespaces(String[])`](#m-allownamespaces-string) was called; a (namespace, name, arity) is registered once; every .NET type in a signature must be mapped; `Task` and `ValueTask` methods are rejected. The engine never creates objects of its own accord: the host passes delegates (bound to host instances) or static methods.

## Constructors

<a id="m-extensionfunctionsetbuilder"></a>
### `ExtensionFunctionSetBuilder()`

```
public ExtensionFunctionSetBuilder();
```

## Properties

<a id="m-reservednamespaces"></a>
### `ReservedNamespaces`

```
public static IReadOnlySet<string> ReservedNamespaces { get; }
```

Namespaces a host can never register functions in: the standard ones and the engine's own (the same reserved set as XTSE0080, plus `err`, `map`, `array`, `local` and EXSLT common).

## Methods

<a id="m-addassembly-assembly-func-type-bool-action-extensionfunctionoptions"></a>
### `AddAssembly(Assembly, Func<Type, bool>, Action<ExtensionFunctionOptions>)`

```
public ExtensionFunctionSetBuilder AddAssembly(Assembly assembly, Func<Type, bool>? filter = null, Action<ExtensionFunctionOptions>? configure = null);
```

The only assembly scan, and it happens only when the host calls it: registers every public type of `assembly` that carries [`XPathNamespaceAttribute`](Xslt.XPathNamespaceAttribute.md) and has [`XPathFunctionAttribute`](Xslt.XPathFunctionAttribute.md) methods (and passes `filter`), as [`ExtensionFunctionSetBuilder.Type(Type, Object, Action<ExtensionFunctionOptions>)`](#m-type-type-object-action-extensionfunctionoptions) does without an instance: static methods work, instance methods need a service provider. Types without the namespace attribute are never touched. A rejected signature fails the whole call and registers nothing. Types are processed in ordinal name order.

**Parameters**

- `assembly`: The assembly to scan.
- `filter`: Selects the types to register, or `null` for all of them.
- `configure`: Sets the options of every registered function after the attribute values, or `null` for none.

**Returns**

This builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `assembly` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): A registration fails; nothing is registered then.

<a id="m-addtypemapper-t-extensiontypemapper-t"></a>
### `AddTypeMapper<T>(ExtensionTypeMapper<T>)`

```
public ExtensionFunctionSetBuilder AddTypeMapper<T>(ExtensionTypeMapper<T?> mapper);
```

Registers a mapper for a .NET type of the host so functions registered **afterwards** can use it as parameter and result type (analysis happens at registration, so register mappers first). The mapper instance is the host's; the engine never creates one.

**Type parameters**

- `T`: The .NET type the mapper converts.

**Parameters**

- `mapper`: The mapper for `T`.

**Returns**

This builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `mapper` is `null`.

<a id="m-allownamespaces-string"></a>
### `AllowNamespaces(string[])`

```
public ExtensionFunctionSetBuilder AllowNamespaces(params string[] namespaceUris);
```

Restricts the namespaces functions may be registered in to exactly these (a host policy on top of the reserved set; a registration outside it is [`ExtensionErrorCodes.NamespaceNotAllowed`](Xslt.ExtensionErrorCodes.md#m-namespacenotallowed)). Without a call every non-reserved namespace is allowed. Calling it again replaces the list.

**Parameters**

- `namespaceUris`: The namespace URIs that are allowed.

**Returns**

This builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `namespaceUris` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): A namespace that already holds registered functions is not in the list.

<a id="m-build"></a>
### `Build()`

```
public ExtensionFunctionSet Build();
```

Produces the immutable set; the builder can be reused (later registrations do not affect sets built earlier).

**Returns**

The immutable set of the registered functions.

**Exceptions**

- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): A function declared [`ExtensionStreamability.Motionless`](Xslt.ExtensionStreamability.md#m-motionless) has a signature that cannot be motionless.

<a id="m-exceptiondetail-extensionexceptiondetail"></a>
### `ExceptionDetail(ExtensionExceptionDetail)`

```
public ExtensionFunctionSetBuilder ExceptionDetail(ExtensionExceptionDetail detail);
```

How much of a host exception reaches the XPath error (default: function name and exception type, no message and no stack trace).

**Parameters**

- `detail`: The level of detail.

**Returns**

This builder.

<a id="m-function-string-string-delegate-action-extensionfunctionoptions"></a>
### `Function(string, string, Delegate, Action<ExtensionFunctionOptions>)`

```
public ExtensionFunctionSetBuilder Function(string namespaceUri, string name, Delegate function, Action<ExtensionFunctionOptions>? configure = null);
```

Registers a typed function: the .NET signature of `function` is the XPath signature. Supported types: [`String`](https://learn.microsoft.com/dotnet/api/system.string), [`Double`](https://learn.microsoft.com/dotnet/api/system.double), [`Int64`](https://learn.microsoft.com/dotnet/api/system.int64), [`Int32`](https://learn.microsoft.com/dotnet/api/system.int32), [`Decimal`](https://learn.microsoft.com/dotnet/api/system.decimal), [`Boolean`](https://learn.microsoft.com/dotnet/api/system.boolean), [`IItem`](Xslt.Xdm.IItem.md), [`ISequence`](Xslt.Xdm.ISequence.md), [`XdmSequence`](Xslt.Xdm.XdmSequence.md), `Nullable<T>` and nullable-annotated `string?` (occurrence `?`), and arrays or sequences (`IEnumerable<T>`, `IReadOnlyList<T>`, `List<T>` ...) of the scalar ones (occurrence `*`). A first parameter of type [`ExtensionContext`](Xslt.ExtensionContext.md) is injected and is not an XPath parameter.

**Parameters**

- `namespaceUri`: The namespace URI of the function.
- `name`: The local name of the function (an NCName).
- `function`: The delegate that implements the function; it is called with the converted arguments.
- `configure`: Sets the options of the function, or `null` for the defaults.

**Returns**

This builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `function` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The namespace is empty, reserved or outside the allow-list, the name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.

<a id="m-function-t1-t2-t3-t4-t5-t6-t7-t8-tresult-string-string-func-t1-t2-t3-t4-t5-t6-t7-t8-tresult-action-extensionfunctionoptions"></a>
### `Function<T1, T2, T3, T4, T5, T6, T7, T8, TResult>(string, string, Func<T1, T2, T3, T4, T5, T6, T7, T8, TResult>, Action<ExtensionFunctionOptions>)`

```
public ExtensionFunctionSetBuilder Function<T1, T2, T3, T4, T5, T6, T7, T8, TResult>(string namespaceUri, string name, Func<T1, T2, T3, T4, T5, T6, T7, T8, TResult> function, Action<ExtensionFunctionOptions>? configure = null);
```

Registers a typed function with 8 parameter(s): see [`ExtensionFunctionSetBuilder.Function(String, String, Delegate, Action<ExtensionFunctionOptions>)`](#m-function-string-string-delegate-action-extensionfunctionoptions).

**Parameters**

- `namespaceUri`: The namespace URI of the function.
- `name`: The local name of the function (an NCName).
- `function`: The delegate that implements the function.
- `configure`: Sets the options of the function, or `null` for the defaults.

**Returns**

This builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `function` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The namespace is empty, reserved or outside the allow-list, the name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.

<a id="m-function-t1-t2-t3-t4-t5-t6-t7-tresult-string-string-func-t1-t2-t3-t4-t5-t6-t7-tresult-action-extensionfunctionoptions"></a>
### `Function<T1, T2, T3, T4, T5, T6, T7, TResult>(string, string, Func<T1, T2, T3, T4, T5, T6, T7, TResult>, Action<ExtensionFunctionOptions>)`

```
public ExtensionFunctionSetBuilder Function<T1, T2, T3, T4, T5, T6, T7, TResult>(string namespaceUri, string name, Func<T1, T2, T3, T4, T5, T6, T7, TResult> function, Action<ExtensionFunctionOptions>? configure = null);
```

Registers a typed function with 7 parameter(s): see [`ExtensionFunctionSetBuilder.Function(String, String, Delegate, Action<ExtensionFunctionOptions>)`](#m-function-string-string-delegate-action-extensionfunctionoptions).

**Parameters**

- `namespaceUri`: The namespace URI of the function.
- `name`: The local name of the function (an NCName).
- `function`: The delegate that implements the function.
- `configure`: Sets the options of the function, or `null` for the defaults.

**Returns**

This builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `function` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The namespace is empty, reserved or outside the allow-list, the name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.

<a id="m-function-t1-t2-t3-t4-t5-t6-tresult-string-string-func-t1-t2-t3-t4-t5-t6-tresult-action-extensionfunctionoptions"></a>
### `Function<T1, T2, T3, T4, T5, T6, TResult>(string, string, Func<T1, T2, T3, T4, T5, T6, TResult>, Action<ExtensionFunctionOptions>)`

```
public ExtensionFunctionSetBuilder Function<T1, T2, T3, T4, T5, T6, TResult>(string namespaceUri, string name, Func<T1, T2, T3, T4, T5, T6, TResult> function, Action<ExtensionFunctionOptions>? configure = null);
```

Registers a typed function with 6 parameter(s): see [`ExtensionFunctionSetBuilder.Function(String, String, Delegate, Action<ExtensionFunctionOptions>)`](#m-function-string-string-delegate-action-extensionfunctionoptions).

**Parameters**

- `namespaceUri`: The namespace URI of the function.
- `name`: The local name of the function (an NCName).
- `function`: The delegate that implements the function.
- `configure`: Sets the options of the function, or `null` for the defaults.

**Returns**

This builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `function` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The namespace is empty, reserved or outside the allow-list, the name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.

<a id="m-function-t1-t2-t3-t4-t5-tresult-string-string-func-t1-t2-t3-t4-t5-tresult-action-extensionfunctionoptions"></a>
### `Function<T1, T2, T3, T4, T5, TResult>(string, string, Func<T1, T2, T3, T4, T5, TResult>, Action<ExtensionFunctionOptions>)`

```
public ExtensionFunctionSetBuilder Function<T1, T2, T3, T4, T5, TResult>(string namespaceUri, string name, Func<T1, T2, T3, T4, T5, TResult> function, Action<ExtensionFunctionOptions>? configure = null);
```

Registers a typed function with 5 parameter(s): see [`ExtensionFunctionSetBuilder.Function(String, String, Delegate, Action<ExtensionFunctionOptions>)`](#m-function-string-string-delegate-action-extensionfunctionoptions).

**Parameters**

- `namespaceUri`: The namespace URI of the function.
- `name`: The local name of the function (an NCName).
- `function`: The delegate that implements the function.
- `configure`: Sets the options of the function, or `null` for the defaults.

**Returns**

This builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `function` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The namespace is empty, reserved or outside the allow-list, the name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.

<a id="m-function-t1-t2-t3-t4-tresult-string-string-func-t1-t2-t3-t4-tresult-action-extensionfunctionoptions"></a>
### `Function<T1, T2, T3, T4, TResult>(string, string, Func<T1, T2, T3, T4, TResult>, Action<ExtensionFunctionOptions>)`

```
public ExtensionFunctionSetBuilder Function<T1, T2, T3, T4, TResult>(string namespaceUri, string name, Func<T1, T2, T3, T4, TResult> function, Action<ExtensionFunctionOptions>? configure = null);
```

Registers a typed function with 4 parameter(s): see [`ExtensionFunctionSetBuilder.Function(String, String, Delegate, Action<ExtensionFunctionOptions>)`](#m-function-string-string-delegate-action-extensionfunctionoptions).

**Parameters**

- `namespaceUri`: The namespace URI of the function.
- `name`: The local name of the function (an NCName).
- `function`: The delegate that implements the function.
- `configure`: Sets the options of the function, or `null` for the defaults.

**Returns**

This builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `function` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The namespace is empty, reserved or outside the allow-list, the name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.

<a id="m-function-t1-t2-t3-tresult-string-string-func-t1-t2-t3-tresult-action-extensionfunctionoptions"></a>
### `Function<T1, T2, T3, TResult>(string, string, Func<T1, T2, T3, TResult>, Action<ExtensionFunctionOptions>)`

```
public ExtensionFunctionSetBuilder Function<T1, T2, T3, TResult>(string namespaceUri, string name, Func<T1?, T2?, T3?, TResult?> function, Action<ExtensionFunctionOptions>? configure = null);
```

Registers a typed function with 3 parameter(s): see [`ExtensionFunctionSetBuilder.Function(String, String, Delegate, Action<ExtensionFunctionOptions>)`](#m-function-string-string-delegate-action-extensionfunctionoptions).

**Parameters**

- `namespaceUri`: The namespace URI of the function.
- `name`: The local name of the function (an NCName).
- `function`: The delegate that implements the function.
- `configure`: Sets the options of the function, or `null` for the defaults.

**Returns**

This builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `function` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The namespace is empty, reserved or outside the allow-list, the name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.

<a id="m-function-t1-t2-tresult-string-string-func-t1-t2-tresult-action-extensionfunctionoptions"></a>
### `Function<T1, T2, TResult>(string, string, Func<T1, T2, TResult>, Action<ExtensionFunctionOptions>)`

```
public ExtensionFunctionSetBuilder Function<T1, T2, TResult>(string namespaceUri, string name, Func<T1?, T2?, TResult?> function, Action<ExtensionFunctionOptions>? configure = null);
```

Registers a typed function with 2 parameter(s): see [`ExtensionFunctionSetBuilder.Function(String, String, Delegate, Action<ExtensionFunctionOptions>)`](#m-function-string-string-delegate-action-extensionfunctionoptions).

**Parameters**

- `namespaceUri`: The namespace URI of the function.
- `name`: The local name of the function (an NCName).
- `function`: The delegate that implements the function.
- `configure`: Sets the options of the function, or `null` for the defaults.

**Returns**

This builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `function` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The namespace is empty, reserved or outside the allow-list, the name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.

<a id="m-function-t1-tresult-string-string-func-t1-tresult-action-extensionfunctionoptions"></a>
### `Function<T1, TResult>(string, string, Func<T1, TResult>, Action<ExtensionFunctionOptions>)`

```
public ExtensionFunctionSetBuilder Function<T1, TResult>(string namespaceUri, string name, Func<T1?, TResult?> function, Action<ExtensionFunctionOptions>? configure = null);
```

Registers a typed function with 1 parameter(s): see [`ExtensionFunctionSetBuilder.Function(String, String, Delegate, Action<ExtensionFunctionOptions>)`](#m-function-string-string-delegate-action-extensionfunctionoptions).

**Parameters**

- `namespaceUri`: The namespace URI of the function.
- `name`: The local name of the function (an NCName).
- `function`: The delegate that implements the function.
- `configure`: Sets the options of the function, or `null` for the defaults.

**Returns**

This builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `function` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The namespace is empty, reserved or outside the allow-list, the name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.

<a id="m-function-tresult-string-string-func-tresult-action-extensionfunctionoptions"></a>
### `Function<TResult>(string, string, Func<TResult>, Action<ExtensionFunctionOptions>)`

```
public ExtensionFunctionSetBuilder Function<TResult>(string namespaceUri, string name, Func<TResult?> function, Action<ExtensionFunctionOptions>? configure = null);
```

Registers a typed function with 0 parameter(s): see [`ExtensionFunctionSetBuilder.Function(String, String, Delegate, Action<ExtensionFunctionOptions>)`](#m-function-string-string-delegate-action-extensionfunctionoptions).

**Parameters**

- `namespaceUri`: The namespace URI of the function.
- `name`: The local name of the function (an NCName).
- `function`: The delegate that implements the function.
- `configure`: Sets the options of the function, or `null` for the defaults.

**Returns**

This builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `function` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The namespace is empty, reserved or outside the allow-list, the name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.

<a id="m-function-string-string-methodinfo-object-action-extensionfunctionoptions"></a>
### `Function(string, string, MethodInfo, object, Action<ExtensionFunctionOptions>)`

```
public ExtensionFunctionSetBuilder Function(string namespaceUri, string name, MethodInfo method, object? target = null, Action<ExtensionFunctionOptions>? configure = null);
```

Registers one method as a function (the .NET signature is the XPath signature, see [`ExtensionFunctionSetBuilder.Function(String, String, Delegate, Action<ExtensionFunctionOptions>)`](#m-function-string-string-delegate-action-extensionfunctionoptions)). A static method takes no `target`; an instance method needs one. Generic methods, `ref`/`out` parameters and `Task` results are rejected ([`ExtensionErrorCodes.UnsupportedType`](Xslt.ExtensionErrorCodes.md#m-unsupportedtype), [`ExtensionErrorCodes.AsyncNotSupported`](Xslt.ExtensionErrorCodes.md#m-asyncnotsupported)).

**Parameters**

- `namespaceUri`: The namespace URI of the function.
- `name`: The local name of the function (an NCName).
- `method`: The method that implements the function.
- `target`: The object an instance method is bound to, or `null` for a static method.
- `configure`: Sets the options of the function, or `null` for the defaults.

**Returns**

This builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `method` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The namespace is empty, reserved or outside the allow-list, the name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.

<a id="m-invokermode-extensioninvokermode"></a>
### `InvokerMode(ExtensionInvokerMode)`

```
public ExtensionFunctionSetBuilder InvokerMode(ExtensionInvokerMode mode);
```

Selects compiled expression trees (default; falls back to reflection where dynamic code is not available) or the reflection invoker.

**Parameters**

- `mode`: The invoker mode.

**Returns**

This builder.

<a id="m-maxvariadicarity-int"></a>
### `MaxVariadicArity(int)`

```
public ExtensionFunctionSetBuilder MaxVariadicArity(int value);
```

The number of arities a `params` function gets typed signatures for (function items, `function-lookup`): arities from the fixed parameter count up to that many more. Calls with more arguments still work, but there is no function item for them. Default 16.

**Parameters**

- `value`: The number of extra arities, from 0 to 255.

**Returns**

This builder.

**Exceptions**

- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception): `value` is less than 0 or greater than 255.

<a id="m-namespace-string-action-extensionnamespacebuilder"></a>
### `Namespace(string, Action<ExtensionNamespaceBuilder>)`

```
public ExtensionFunctionSetBuilder Namespace(string namespaceUri, Action<ExtensionNamespaceBuilder> configure);
```

Registers functions in one namespace (the allow-list unit).

**Parameters**

- `namespaceUri`: The namespace URI.
- `configure`: Registers the functions of the namespace on the [`ExtensionNamespaceBuilder`](Xslt.ExtensionNamespaceBuilder.md) it receives.

**Returns**

This builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `configure` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The namespace is empty, reserved or outside the allow-list, or a registration inside `configure` fails.

<a id="m-services-iserviceprovider"></a>
### `Services(IServiceProvider)`

```
public ExtensionFunctionSetBuilder Services(IServiceProvider? services);
```

The service provider reachable through [`ExtensionContext.Services`](Xslt.ExtensionContext.md#m-services) (the host's own services; a per-transformation scope is supplied by the XSLT integration).

**Parameters**

- `services`: The service provider, or `null` for none.

**Returns**

This builder.

<a id="m-type-t-action-extensionfunctionoptions"></a>
### `Type<T>(Action<ExtensionFunctionOptions>)`

```
public ExtensionFunctionSetBuilder Type<T>(Action<ExtensionFunctionOptions>? configure = null) where T : class;
```

Registers the [`XPathFunctionAttribute`](Xslt.XPathFunctionAttribute.md) methods of `T` in the namespace of its [`XPathNamespaceAttribute`](Xslt.XPathNamespaceAttribute.md). Static methods need nothing. Instance methods get their object from the service provider at call time ([`ExtensionContext.GetService(Type)`](Xslt.ExtensionContext.md#m-getservice-type): the provider of the transformation, else [`ExtensionFunctionSetBuilder.Services(IServiceProvider)`](#m-services-iserviceprovider)); a missing instance fails the call with [`ExtensionErrorCodes.InstanceUnavailable`](Xslt.ExtensionErrorCodes.md#m-instanceunavailable). The engine never constructs `T`. `configure` applies to every function of the type, after the attribute values.

**Type parameters**

- `T`: The type that carries [`XPathNamespaceAttribute`](Xslt.XPathNamespaceAttribute.md) and the [`XPathFunctionAttribute`](Xslt.XPathFunctionAttribute.md) methods.

**Parameters**

- `configure`: Sets the options of every registered function after the attribute values, or `null` for none.

**Returns**

This builder.

**Exceptions**

- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The type has no [`XPathNamespaceAttribute`](Xslt.XPathNamespaceAttribute.md) or no function method, or a registration fails; nothing is registered then.

<a id="m-type-t-t-action-extensionfunctionoptions"></a>
### `Type<T>(T, Action<ExtensionFunctionOptions>)`

```
public ExtensionFunctionSetBuilder Type<T>(T instance, Action<ExtensionFunctionOptions>? configure = null) where T : class;
```

Like [`ExtensionFunctionSetBuilder.Type(Action<ExtensionFunctionOptions>)`](#m-type-t-action-extensionfunctionoptions), with instance methods bound to `instance`: a singleton shared by all transformations, which must be thread-safe (the host owns thread safety).

**Type parameters**

- `T`: The type that carries the attributes.

**Parameters**

- `instance`: The object the instance methods are bound to.
- `configure`: Sets the options of every registered function after the attribute values, or `null` for none.

**Returns**

This builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `instance` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The type has no [`XPathNamespaceAttribute`](Xslt.XPathNamespaceAttribute.md) or no function method, or a registration fails; nothing is registered then.

<a id="m-type-type-object-action-extensionfunctionoptions"></a>
### `Type(Type, object, Action<ExtensionFunctionOptions>)`

```
public ExtensionFunctionSetBuilder Type(Type type, object? instance = null, Action<ExtensionFunctionOptions>? configure = null);
```

Non-generic form of [`ExtensionFunctionSetBuilder.Type(Action<ExtensionFunctionOptions>)`](#m-type-t-action-extensionfunctionoptions) (the only one for a static class); `instance`, when given, binds the instance methods.

**Parameters**

- `type`: The type that carries the attributes.
- `instance`: The object the instance methods are bound to, or `null`.
- `configure`: Sets the options of every registered function after the attribute values, or `null` for none.

**Returns**

This builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `type` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): `instance` is not an instance of `type`, the type is an open generic type or has no [`XPathNamespaceAttribute`](Xslt.XPathNamespaceAttribute.md) or no function method, or a registration fails; nothing is registered then.

<a id="m-type-t-func-iserviceprovider-t-extensionlifetime-action-extensionfunctionoptions"></a>
### `Type<T>(Func<IServiceProvider, T>, ExtensionLifetime, Action<ExtensionFunctionOptions>)`

```
public ExtensionFunctionSetBuilder Type<T>(Func<IServiceProvider?, T> factory, ExtensionLifetime lifetime, Action<ExtensionFunctionOptions>? configure = null) where T : class;
```

Like [`ExtensionFunctionSetBuilder.Type(Action<ExtensionFunctionOptions>)`](#m-type-t-action-extensionfunctionoptions), with instance methods bound to what the host's `factory` returns, obtained with the given `lifetime`. The factory receives the service provider (the set's for a singleton, the transformation's otherwise) and must not return null.

**Type parameters**

- `T`: The type that carries the attributes.

**Parameters**

- `factory`: Returns the object an instance method is called on.
- `lifetime`: How long an object returned by the factory is kept.
- `configure`: Sets the options of every registered function after the attribute values, or `null` for none.

**Returns**

This builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `factory` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The type has no [`XPathNamespaceAttribute`](Xslt.XPathNamespaceAttribute.md) or no function method, or a registration fails; nothing is registered then.
