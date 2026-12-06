# `SecurityRedaction` record

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed record SecurityRedaction : IEquatable<SecurityRedaction>
```

What error messages may reveal.

Implements [`IEquatable<SecurityRedaction>`](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

## Constructors

<a id="m-securityredaction"></a>
### `SecurityRedaction()`

```
public SecurityRedaction();
```

## Properties

<a id="m-redactpaths"></a>
### `RedactPaths`

```
public bool RedactPaths { get; init; }
```

Replace absolute host paths in error messages, warnings and `xsl:message` text that leave the engine (see docs/security.md).
