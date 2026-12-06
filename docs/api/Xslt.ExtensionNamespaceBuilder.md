# `ExtensionNamespaceBuilder` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class ExtensionNamespaceBuilder
```

Registers functions inside one namespace block of [`ExtensionFunctionSetBuilder.Namespace(String, Action<ExtensionNamespaceBuilder>)`](Xslt.ExtensionFunctionSetBuilder.md#m-namespace-string-action-extensionnamespacebuilder).

## Properties

<a id="m-namespaceuri"></a>
### `NamespaceUri`

```
public string NamespaceUri { get; }
```

The namespace URI of this block.

## Methods

<a id="m-function-string-delegate-action-extensionfunctionoptions"></a>
### `Function(string, Delegate, Action<ExtensionFunctionOptions>)`

```
public ExtensionNamespaceBuilder Function(string name, Delegate function, Action<ExtensionFunctionOptions>? configure = null);
```

See `ExtensionFunctionSetBuilder.Function`.

**Parameters**

- `name`: The local name of the function (an NCName).
- `function`: The delegate that implements the function.
- `configure`: Sets the options of the function, or `null` for the defaults.

**Returns**

This namespace builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `function` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.

<a id="m-function-t1-t2-t3-t4-t5-t6-t7-t8-tresult-string-func-t1-t2-t3-t4-t5-t6-t7-t8-tresult-action-extensionfunctionoptions"></a>
### `Function<T1, T2, T3, T4, T5, T6, T7, T8, TResult>(string, Func<T1, T2, T3, T4, T5, T6, T7, T8, TResult>, Action<ExtensionFunctionOptions>)`

```
public ExtensionNamespaceBuilder Function<T1, T2, T3, T4, T5, T6, T7, T8, TResult>(string name, Func<T1, T2, T3, T4, T5, T6, T7, T8, TResult> function, Action<ExtensionFunctionOptions>? configure = null);
```

See [``` ExtensionFunctionSetBuilder.Function(String, String, Func<``0, ``1, ``2, ``3, ``4, ``5, ``6, ``7, ``8>, Action<ExtensionFunctionOptions>) ```](Xslt.ExtensionFunctionSetBuilder.md#m-function-t1-t2-t3-t4-t5-t6-t7-t8-tresult-string-string-func-t1-t2-t3-t4-t5-t6-t7-t8-tresult-action-extensionfunctionoptions).

**Parameters**

- `name`: The local name of the function (an NCName).
- `function`: The delegate that implements the function.
- `configure`: Sets the options of the function, or `null` for the defaults.

**Returns**

This namespace builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `function` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.

<a id="m-function-t1-t2-t3-t4-t5-t6-t7-tresult-string-func-t1-t2-t3-t4-t5-t6-t7-tresult-action-extensionfunctionoptions"></a>
### `Function<T1, T2, T3, T4, T5, T6, T7, TResult>(string, Func<T1, T2, T3, T4, T5, T6, T7, TResult>, Action<ExtensionFunctionOptions>)`

```
public ExtensionNamespaceBuilder Function<T1, T2, T3, T4, T5, T6, T7, TResult>(string name, Func<T1, T2, T3, T4, T5, T6, T7, TResult> function, Action<ExtensionFunctionOptions>? configure = null);
```

See [``` ExtensionFunctionSetBuilder.Function(String, String, Func<``0, ``1, ``2, ``3, ``4, ``5, ``6, ``7>, Action<ExtensionFunctionOptions>) ```](Xslt.ExtensionFunctionSetBuilder.md#m-function-t1-t2-t3-t4-t5-t6-t7-tresult-string-string-func-t1-t2-t3-t4-t5-t6-t7-tresult-action-extensionfunctionoptions).

**Parameters**

- `name`: The local name of the function (an NCName).
- `function`: The delegate that implements the function.
- `configure`: Sets the options of the function, or `null` for the defaults.

**Returns**

This namespace builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `function` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.

<a id="m-function-t1-t2-t3-t4-t5-t6-tresult-string-func-t1-t2-t3-t4-t5-t6-tresult-action-extensionfunctionoptions"></a>
### `Function<T1, T2, T3, T4, T5, T6, TResult>(string, Func<T1, T2, T3, T4, T5, T6, TResult>, Action<ExtensionFunctionOptions>)`

```
public ExtensionNamespaceBuilder Function<T1, T2, T3, T4, T5, T6, TResult>(string name, Func<T1, T2, T3, T4, T5, T6, TResult> function, Action<ExtensionFunctionOptions>? configure = null);
```

See [``` ExtensionFunctionSetBuilder.Function(String, String, Func<``0, ``1, ``2, ``3, ``4, ``5, ``6>, Action<ExtensionFunctionOptions>) ```](Xslt.ExtensionFunctionSetBuilder.md#m-function-t1-t2-t3-t4-t5-t6-tresult-string-string-func-t1-t2-t3-t4-t5-t6-tresult-action-extensionfunctionoptions).

**Parameters**

- `name`: The local name of the function (an NCName).
- `function`: The delegate that implements the function.
- `configure`: Sets the options of the function, or `null` for the defaults.

**Returns**

This namespace builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `function` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.

<a id="m-function-t1-t2-t3-t4-t5-tresult-string-func-t1-t2-t3-t4-t5-tresult-action-extensionfunctionoptions"></a>
### `Function<T1, T2, T3, T4, T5, TResult>(string, Func<T1, T2, T3, T4, T5, TResult>, Action<ExtensionFunctionOptions>)`

```
public ExtensionNamespaceBuilder Function<T1, T2, T3, T4, T5, TResult>(string name, Func<T1, T2, T3, T4, T5, TResult> function, Action<ExtensionFunctionOptions>? configure = null);
```

See [``` ExtensionFunctionSetBuilder.Function(String, String, Func<``0, ``1, ``2, ``3, ``4, ``5>, Action<ExtensionFunctionOptions>) ```](Xslt.ExtensionFunctionSetBuilder.md#m-function-t1-t2-t3-t4-t5-tresult-string-string-func-t1-t2-t3-t4-t5-tresult-action-extensionfunctionoptions).

**Parameters**

- `name`: The local name of the function (an NCName).
- `function`: The delegate that implements the function.
- `configure`: Sets the options of the function, or `null` for the defaults.

**Returns**

This namespace builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `function` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.

<a id="m-function-t1-t2-t3-t4-tresult-string-func-t1-t2-t3-t4-tresult-action-extensionfunctionoptions"></a>
### `Function<T1, T2, T3, T4, TResult>(string, Func<T1, T2, T3, T4, TResult>, Action<ExtensionFunctionOptions>)`

```
public ExtensionNamespaceBuilder Function<T1, T2, T3, T4, TResult>(string name, Func<T1, T2, T3, T4, TResult> function, Action<ExtensionFunctionOptions>? configure = null);
```

See [``` ExtensionFunctionSetBuilder.Function(String, String, Func<``0, ``1, ``2, ``3, ``4>, Action<ExtensionFunctionOptions>) ```](Xslt.ExtensionFunctionSetBuilder.md#m-function-t1-t2-t3-t4-tresult-string-string-func-t1-t2-t3-t4-tresult-action-extensionfunctionoptions).

**Parameters**

- `name`: The local name of the function (an NCName).
- `function`: The delegate that implements the function.
- `configure`: Sets the options of the function, or `null` for the defaults.

**Returns**

This namespace builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `function` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.

<a id="m-function-t1-t2-t3-tresult-string-func-t1-t2-t3-tresult-action-extensionfunctionoptions"></a>
### `Function<T1, T2, T3, TResult>(string, Func<T1, T2, T3, TResult>, Action<ExtensionFunctionOptions>)`

```
public ExtensionNamespaceBuilder Function<T1, T2, T3, TResult>(string name, Func<T1, T2, T3, TResult> function, Action<ExtensionFunctionOptions>? configure = null);
```

See [``` ExtensionFunctionSetBuilder.Function(String, String, Func<``0, ``1, ``2, ``3>, Action<ExtensionFunctionOptions>) ```](Xslt.ExtensionFunctionSetBuilder.md#m-function-t1-t2-t3-tresult-string-string-func-t1-t2-t3-tresult-action-extensionfunctionoptions).

**Parameters**

- `name`: The local name of the function (an NCName).
- `function`: The delegate that implements the function.
- `configure`: Sets the options of the function, or `null` for the defaults.

**Returns**

This namespace builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `function` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.

<a id="m-function-t1-t2-tresult-string-func-t1-t2-tresult-action-extensionfunctionoptions"></a>
### `Function<T1, T2, TResult>(string, Func<T1, T2, TResult>, Action<ExtensionFunctionOptions>)`

```
public ExtensionNamespaceBuilder Function<T1, T2, TResult>(string name, Func<T1?, T2?, TResult?> function, Action<ExtensionFunctionOptions>? configure = null);
```

See [``` ExtensionFunctionSetBuilder.Function(String, String, Func<``0, ``1, ``2>, Action<ExtensionFunctionOptions>) ```](Xslt.ExtensionFunctionSetBuilder.md#m-function-t1-t2-tresult-string-string-func-t1-t2-tresult-action-extensionfunctionoptions).

**Parameters**

- `name`: The local name of the function (an NCName).
- `function`: The delegate that implements the function.
- `configure`: Sets the options of the function, or `null` for the defaults.

**Returns**

This namespace builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `function` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.

<a id="m-function-t1-tresult-string-func-t1-tresult-action-extensionfunctionoptions"></a>
### `Function<T1, TResult>(string, Func<T1, TResult>, Action<ExtensionFunctionOptions>)`

```
public ExtensionNamespaceBuilder Function<T1, TResult>(string name, Func<T1?, TResult?> function, Action<ExtensionFunctionOptions>? configure = null);
```

See [``` ExtensionFunctionSetBuilder.Function(String, String, Func<``0, ``1>, Action<ExtensionFunctionOptions>) ```](Xslt.ExtensionFunctionSetBuilder.md#m-function-t1-tresult-string-string-func-t1-tresult-action-extensionfunctionoptions).

**Parameters**

- `name`: The local name of the function (an NCName).
- `function`: The delegate that implements the function.
- `configure`: Sets the options of the function, or `null` for the defaults.

**Returns**

This namespace builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `function` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.

<a id="m-function-tresult-string-func-tresult-action-extensionfunctionoptions"></a>
### `Function<TResult>(string, Func<TResult>, Action<ExtensionFunctionOptions>)`

```
public ExtensionNamespaceBuilder Function<TResult>(string name, Func<TResult?> function, Action<ExtensionFunctionOptions>? configure = null);
```

See [``` ExtensionFunctionSetBuilder.Function(String, String, Func<``0>, Action<ExtensionFunctionOptions>) ```](Xslt.ExtensionFunctionSetBuilder.md#m-function-tresult-string-string-func-tresult-action-extensionfunctionoptions).

**Parameters**

- `name`: The local name of the function (an NCName).
- `function`: The delegate that implements the function.
- `configure`: Sets the options of the function, or `null` for the defaults.

**Returns**

This namespace builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `function` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.

<a id="m-function-string-methodinfo-object-action-extensionfunctionoptions"></a>
### `Function(string, MethodInfo, object, Action<ExtensionFunctionOptions>)`

```
public ExtensionNamespaceBuilder Function(string name, MethodInfo method, object? target = null, Action<ExtensionFunctionOptions>? configure = null);
```

See [`ExtensionFunctionSetBuilder.Function(String, String, MethodInfo, Object, Action<ExtensionFunctionOptions>)`](Xslt.ExtensionFunctionSetBuilder.md#m-function-string-string-methodinfo-object-action-extensionfunctionoptions).

**Parameters**

- `name`: The local name of the function (an NCName).
- `method`: The method that implements the function.
- `target`: The object an instance method is bound to, or `null` for a static method.
- `configure`: Sets the options of the function, or `null` for the defaults.

**Returns**

This namespace builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `method` is `null`.
- [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md): The name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.
