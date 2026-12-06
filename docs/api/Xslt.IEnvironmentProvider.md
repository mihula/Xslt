# `IEnvironmentProvider` interface

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public interface IEnvironmentProvider
```

Supplies environment variables for `fn:environment-variable` and `fn:available-environment-variables`.

## Properties

<a id="m-variablenames"></a>
### `VariableNames`

```
public abstract IReadOnlyList<string> VariableNames { get; }
```

The names of all available variables.

## Methods

<a id="m-getvariable-string"></a>
### `GetVariable(string)`

```
public abstract string? GetVariable(string name);
```

The value of the variable, or null when it does not exist.
