# `XPathExpression` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XPathExpression
```

An XPath expression parsed and statically checked once. The instance is immutable and may be evaluated concurrently, provided each thread uses its own [`DynamicContext`](Xslt.DynamicContext.md).

## Properties

<a id="m-source"></a>
### `Source`

```
public string Source { get; }
```

The XPath text this expression was compiled from.

<a id="m-staticcontext"></a>
### `StaticContext`

```
public StaticContext StaticContext { get; }
```

The static context the expression was compiled under (namespaces, functions, declared variables).

## Methods

<a id="m-compile-string-staticcontext"></a>
### `Compile(string, StaticContext)`

```
public static XPathExpression Compile(string xpath, StaticContext? sc = null);
```

Parses and statically checks `xpath` against `sc` (default: `StaticContext.Default`). Throws [`XPathStaticException`](Xslt.XPathStaticException.md) with XPST0003 (syntax), XPST0017 (unknown function or arity), XPST0081 (undeclared namespace prefix) or XPST0008 (undeclared variable; only checked when the static context declares its variables via `WithVariables`/`AddVariable`). Note that [`XPathStaticException`](Xslt.XPathStaticException.md) does not derive from [`XPathDynamicException`](Xslt.XPathDynamicException.md).

**Parameters**

- `xpath`: The XPath expression text.
- `sc`: The static context, or `null` for `StaticContext.Default`.

**Returns**

The compiled expression.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `xpath` is `null`.
- [`XPathStaticException`](Xslt.XPathStaticException.md): The expression has a syntax or static error.

<a id="m-compile-string-staticcontext-cancellationtoken"></a>
### `Compile(string, StaticContext, CancellationToken)`

```
public static XPathExpression Compile(string xpath, StaticContext? sc, CancellationToken token);
```

As [`XPathExpression.Compile(String, StaticContext)`](#m-compile-string-staticcontext), with a cancellation token: a cancelled `token` stops the compilation with [`SecurityPolicyException`](Xslt.SecurityPolicyException.md) (`XSEC0004`), checked before parsing, every 256 tokens while parsing, and before the static check. Parsing is also bounded by the expression depth limit of the static context.

**Parameters**

- `xpath`: The XPath expression text.
- `sc`: The static context, or `null` for `StaticContext.Default`.
- `token`: Cancels the compilation.

**Returns**

The compiled expression.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `xpath` is `null`.
- [`XPathStaticException`](Xslt.XPathStaticException.md): The expression has a syntax or static error.
- [`SecurityPolicyException`](Xslt.SecurityPolicyException.md): The token was cancelled (`XSEC0004`).

<a id="m-evaluate-dynamiccontext"></a>
### `Evaluate(DynamicContext)`

```
public XdmSequence Evaluate(DynamicContext ctx);
```

Evaluates against `ctx`. A context without its own static settings runs under this expression's static context.

**Parameters**

- `ctx`: The dynamic context: focus, variables, resolvers and policy.

**Returns**

The value of the expression.

**Exceptions**

- [`XPathDynamicException`](Xslt.XPathDynamicException.md): A dynamic error occurred.

<a id="m-evaluate-iitem"></a>
### `Evaluate(IItem)`

```
public XdmSequence Evaluate(IItem? contextItem);
```

Convenience: evaluates with `contextItem` as focus.

**Parameters**

- `contextItem`: The context item, or `null` for none.

**Returns**

The value of the expression.

**Exceptions**

- [`XPathDynamicException`](Xslt.XPathDynamicException.md): A dynamic error occurred.

<a id="m-evaluate-dynamiccontext-cancellationtoken"></a>
### `Evaluate(DynamicContext, CancellationToken)`

```
public XdmSequence Evaluate(DynamicContext ctx, CancellationToken token);
```

As [`XPathExpression.Evaluate(DynamicContext)`](#m-evaluate-dynamiccontext), with an execution budget `token` cancels the evaluation (`XSEC0004`), and a policy on the context that sets `MaxSteps`, `WallClockTimeout` or `MaxRecursionDepth` bounds it (`XSEC0003`); a context that already has a budget (it belongs to a run) keeps it. Each call gets its own budget. An expression that reads resources (`fn:doc` and the like) runs under the context's policy, or without one under the default access rules (files below the directory of the static base URI, no network), with one document cache for the evaluation. The context itself is not changed.

**Parameters**

- `ctx`: The dynamic context: focus, variables, resolvers and policy.
- `token`: Cancels the evaluation.

**Returns**

The value of the expression.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `ctx` is `null`.
- [`XPathDynamicException`](Xslt.XPathDynamicException.md): A dynamic error occurred.
- [`SecurityPolicyException`](Xslt.SecurityPolicyException.md): The token was cancelled (`XSEC0004`) or a limit of the policy was exceeded (`XSEC0003`).

<a id="m-evaluate-iitem-cancellationtoken"></a>
### `Evaluate(IItem, CancellationToken)`

```
public XdmSequence Evaluate(IItem? contextItem, CancellationToken token);
```

Convenience: evaluates with `contextItem` as focus and a cancellation `token`.

**Parameters**

- `contextItem`: The context item, or `null` for none.
- `token`: Cancels the evaluation.

**Returns**

The value of the expression.

**Exceptions**

- [`XPathDynamicException`](Xslt.XPathDynamicException.md): A dynamic error occurred.
- [`SecurityPolicyException`](Xslt.SecurityPolicyException.md): The token was cancelled (`XSEC0004`) or a limit of the policy was exceeded (`XSEC0003`).

<a id="m-evaluate-iitem-securitypolicy-cancellationtoken"></a>
### `Evaluate(IItem, SecurityPolicy, CancellationToken)`

```
public XdmSequence Evaluate(IItem? contextItem, SecurityPolicy policy, CancellationToken token = default);
```

Convenience: evaluates with `contextItem` as focus under `policy` (limits such as `MaxSteps` and the access rules of resource functions) and, optionally, a cancellation `token`; the same as `Evaluate(new DynamicContext(contextItem) { Security = policy }, token)`.

**Parameters**

- `contextItem`: The context item, or `null` for none.
- `policy`: The security policy of this evaluation.
- `token`: Cancels the evaluation.

**Returns**

The value of the expression.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `policy` is `null`.
- [`XPathDynamicException`](Xslt.XPathDynamicException.md): A dynamic error occurred.
- [`SecurityPolicyException`](Xslt.SecurityPolicyException.md): The token was cancelled (`XSEC0004`) or a limit of the policy was exceeded (`XSEC0003`).

<a id="m-tostring"></a>
### `ToString()`

```
public override string ToString();
```

The source text of the expression.
