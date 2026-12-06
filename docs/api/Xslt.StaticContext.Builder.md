# `StaticContext.Builder` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class Builder
```

Fluent builder of a [`StaticContext`](Xslt.StaticContext.md).

## Constructors

<a id="m-builder"></a>
### `Builder()`

```
public Builder();
```

## Methods

<a id="m-addextensionfunctions-extensionfunctionset"></a>
### `AddExtensionFunctions(ExtensionFunctionSet)`

```
public StaticContext.Builder AddExtensionFunctions(ExtensionFunctionSet set);
```

Makes the functions of a host extension function set callable (registered with their signatures when the context is built).

**Parameters**

- `set`: The extension function set.

**Returns**

This builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `set` is `null`.

<a id="m-addnamespace-string-string"></a>
### `AddNamespace(string, string)`

```
public StaticContext.Builder AddNamespace(string prefix, string uri);
```

Binds a prefix to a namespace URI.

**Parameters**

- `prefix`: The namespace prefix.
- `uri`: The namespace URI.

**Returns**

This builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `prefix` or `uri` is `null`.

<a id="m-addvariable-qname"></a>
### `AddVariable(QName)`

```
public StaticContext.Builder AddVariable(QName name);
```

Declares an in-scope variable, so that references to it compile; its value is supplied at evaluation.

**Parameters**

- `name`: The expanded name of the variable.

**Returns**

This builder.

<a id="m-addvariable-string"></a>
### `AddVariable(string)`

```
public StaticContext.Builder AddVariable(string localName);
```

Declares an in-scope variable with a name in no namespace.

**Parameters**

- `localName`: The local name of the variable.

**Returns**

This builder.

<a id="m-baseuri-string"></a>
### `BaseUri(string)`

```
public StaticContext.Builder BaseUri(string? uri);
```

Sets the static base URI.

**Parameters**

- `uri`: The static base URI, or `null` for none.

**Returns**

This builder.

<a id="m-build"></a>
### `Build()`

```
public StaticContext Build();
```

Creates the immutable static context.

**Returns**

The static context.

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception): The default collation was set by URI and none of the URIs is a known collation.

<a id="m-collations-collationregistry"></a>
### `Collations(CollationRegistry)`

```
public StaticContext.Builder Collations(CollationRegistry registry);
```

The registry collation URIs are resolved in (default: [`CollationRegistry.Default`](Xslt.CollationRegistry.md#m-default)).

**Parameters**

- `registry`: The collation registry.

**Returns**

This builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `registry` is `null`.

<a id="m-defaultcollation-xpathcollation"></a>
### `DefaultCollation(XPathCollation)`

```
public StaticContext.Builder DefaultCollation(XPathCollation collation);
```

Sets the default collation object directly.

**Parameters**

- `collation`: The collation.

**Returns**

This builder.

<a id="m-defaultcollation-string"></a>
### `DefaultCollation(string)`

```
public StaticContext.Builder DefaultCollation(string uriOrList);
```

Sets the default collation by URI, or by a whitespace-separated list of candidate URIs of which the first supported one wins (relative URIs resolve against the base URI). [`Builder.Build()`](#m-build) throws [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) if none is known.

**Parameters**

- `uriOrList`: A collation URI, or a whitespace-separated list of candidate URIs.

**Returns**

This builder.

<a id="m-defaultelementnamespace-string"></a>
### `DefaultElementNamespace(string)`

```
public StaticContext.Builder DefaultElementNamespace(string uri);
```

Sets the default element and type namespace.

**Parameters**

- `uri`: The namespace URI; the empty string means no namespace.

**Returns**

This builder.

<a id="m-defaultfunctionnamespace-string"></a>
### `DefaultFunctionNamespace(string)`

```
public StaticContext.Builder DefaultFunctionNamespace(string uri);
```

Sets the default function namespace.

**Parameters**

- `uri`: The namespace URI of unprefixed function names.

**Returns**

This builder.

<a id="m-languageversion-xpathlanguageversion"></a>
### `LanguageVersion(XPathLanguageVersion)`

```
public StaticContext.Builder LanguageVersion(XPathLanguageVersion version);
```

Sets the XPath 2.0 rule for `xs:QName()` (see [`StaticContext.StrictQNameConstructor`](Xslt.StaticContext.md#m-strictqnameconstructor)).

**Parameters**

- `version`: The language level.

**Returns**

This builder.

**Exceptions**

- [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception): `version` is not a defined [`XPathLanguageVersion`](Xslt.XPathLanguageVersion.md).

<a id="m-maxexpressiondepth-int"></a>
### `MaxExpressionDepth(int)`

```
public StaticContext.Builder MaxExpressionDepth(int depth);
```

Sets the expression nesting limit (see [`StaticContext.MaxExpressionDepth`](Xslt.StaticContext.md#m-maxexpressiondepth)).

**Parameters**

- `depth`: The maximum expression nesting depth.

**Returns**

This builder.

<a id="m-strictqnameconstructor-bool"></a>
### `StrictQNameConstructor(bool)`

```
public StaticContext.Builder StrictQNameConstructor(bool enabled = true);
```

Sets the XPath 2.0 rule for the constructor function `xs:QName(x)`: a string operand must be a literal (see [`StaticContext.StrictQNameConstructor`](Xslt.StaticContext.md#m-strictqnameconstructor)).

**Parameters**

- `enabled`: `true` to apply the rule.

**Returns**

This builder.

<a id="m-variablenames-ireadonlyset-qname"></a>
### `VariableNames(IReadOnlySet<QName>)`

```
public StaticContext.Builder VariableNames(IReadOnlySet<QName> names);
```

Declares the statically known variables as a ready-made set that is used as is (not copied), so that many contexts can share a persistent set instead of each holding a copy (so a chain of n local variables does not cost n sets of up to n names). Variables added with [`Builder.AddVariable(QName)`](#m-addvariable-qname) are added on top.

**Parameters**

- `names`: The set of variable names; it is used as is, so it must not change afterwards.

**Returns**

This builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `names` is `null`.

<a id="m-withoutpredeclaredprefix-string"></a>
### `WithoutPredeclaredPrefix(string)`

```
public StaticContext.Builder WithoutPredeclaredPrefix(string prefix);
```

Drops the predeclared binding of a prefix (xs, xsi, fn, local) unless it has been rebound, so that only declared prefixes resolve. The XSLT compiler calls `WithoutPredeclaredPrefix("fn")` before adding the stylesheet's in-scope namespaces (unprefixed function names still use the default function namespace).

**Parameters**

- `prefix`: The predeclared prefix to drop.

**Returns**

This builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `prefix` is `null`.

<a id="m-xpath10compatibility-bool"></a>
### `XPath10Compatibility(bool)`

```
public StaticContext.Builder XPath10Compatibility(bool enabled = true);
```

Sets XPath 1.0 compatibility mode (see [`StaticContext.XPath10Compatibility`](Xslt.StaticContext.md#m-xpath10compatibility)).

**Parameters**

- `enabled`: `true` to switch the mode on.

**Returns**

This builder.

<a id="m-xsd11-bool"></a>
### `Xsd11(bool)`

```
public StaticContext.Builder Xsd11(bool enabled = true);
```

Sets the XSD 1.1 rules (see [`StaticContext.Xsd11`](Xslt.StaticContext.md#m-xsd11)).

**Parameters**

- `enabled`: `true` to switch the XSD 1.1 rules on.

**Returns**

This builder.
