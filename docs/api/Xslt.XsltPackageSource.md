# `XsltPackageSource` record

Namespace: `Xslt` | Package: `Xslt.Transform` | [API reference](README.md)

```
public sealed record XsltPackageSource : IEquatable<XsltPackageSource>
```

A package that [`XsltCompilerOptions.PackageResolver`](Xslt.XsltCompilerOptions.md#m-packageresolver) offers to an `xsl:use-package` declaration (XSLT 3.0).

Implements [`IEquatable<XsltPackageSource>`](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

## Constructors

<a id="m-xsltpackagesource-string-string-uri-func-stream"></a>
### `XsltPackageSource(string, string, Uri, Func<Stream>)`

```
public XsltPackageSource(string Name, string? Version, Uri BaseUri, Func<Stream> Open);
```

A package that [`XsltCompilerOptions.PackageResolver`](Xslt.XsltCompilerOptions.md#m-packageresolver) offers to an `xsl:use-package` declaration (XSLT 3.0).

**Parameters**

- `Name`: The package name: the `name` attribute of its `xsl:package` element.
- `Version`: The package version (`package-version`, `1` when absent); the compiler picks the highest version that matches the declaration.
- `BaseUri`: The base URI of the package source, against which its `xsl:include` and `xsl:import` are resolved.
- `Open`: Opens the package source. It is called once for every `xsl:use-package` that uses the package, because every use is compiled on its own (so that two users can override it differently).

## Properties

<a id="m-baseuri"></a>
### `BaseUri`

```
public Uri BaseUri { get; init; }
```

The base URI of the package source, against which its `xsl:include` and `xsl:import` are resolved.

<a id="m-name"></a>
### `Name`

```
public string Name { get; init; }
```

The package name: the `name` attribute of its `xsl:package` element.

<a id="m-open"></a>
### `Open`

```
public Func<Stream> Open { get; init; }
```

Opens the package source. It is called once for every `xsl:use-package` that uses the package, because every use is compiled on its own (so that two users can override it differently).

<a id="m-version"></a>
### `Version`

```
public string? Version { get; init; }
```

The package version (`package-version`, `1` when absent); the compiler picks the highest version that matches the declaration.
