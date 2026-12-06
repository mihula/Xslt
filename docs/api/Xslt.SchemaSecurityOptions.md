# `SchemaSecurityOptions` class

Namespace: `Xslt` | Package: `Xslt.Schema` | [API reference](README.md)

```
public sealed class SchemaSecurityOptions
```

Security policy of the built-in schema loader. It has the semantics of `SecurityPolicyBuilder` (`Xslt.Transform`): DOCTYPE prohibited by default, local files only below the directory of the referring document (and [`SchemaSecurityOptions.AllowedDirectories`](#m-alloweddirectories)), network off, a denied read is XSEC0001. `Xslt.Schema` cannot reference `Xslt.Transform` (the dependency points the other way), so the host copies its options into this type. A [`XsdSchemaCompiler.Resolver`](Xslt.XsdSchemaCompiler.md#m-resolver) supplied by the host is trusted and not subject to the policy.

## Constructors

<a id="m-schemasecurityoptions"></a>
### `SchemaSecurityOptions()`

```
public SchemaSecurityOptions();
```

## Properties

<a id="m-allownetwork"></a>
### `AllowNetwork`

```
public bool AllowNetwork { get; set; }
```

True to allow loading schema documents over the network; default false.

<a id="m-alloweddirectories"></a>
### `AllowedDirectories`

```
public IList<string> AllowedDirectories { get; }
```

Extra directories (besides the directory of the referring document) from which schema documents may be read.

<a id="m-allowedhosts"></a>
### `AllowedHosts`

```
public IList<string> AllowedHosts { get; }
```

Host allow-list for network reads (exact names or `*.example.org`); with [`SchemaSecurityOptions.AllowNetwork`](#m-allownetwork) and no host nothing is read from the network. Private, loopback and link-local addresses are refused whatever the list says.

<a id="m-dtd"></a>
### `Dtd`

```
public DtdMode Dtd { get; set; }
```

How a DOCTYPE in a schema document is handled; default [`DtdMode.Prohibit`](Xslt.DtdMode.md#m-prohibit). [`DtdMode.ExternalSubset`](Xslt.DtdMode.md#m-externalsubset) is accepted and behaves like [`DtdMode.InternalSubset`](Xslt.DtdMode.md#m-internalsubset): the schema loader never loads external DTD subsets or external entities.

<a id="m-fileaccess"></a>
### `FileAccess`

```
public FileAccessMode FileAccess { get; set; }
```

Which local files may be read; default [`FileAccessMode.BaseRelative`](Xslt.FileAccessMode.md#m-baserelative).

<a id="m-maxcharactersfromentities"></a>
### `MaxCharactersFromEntities`

```
public long MaxCharactersFromEntities { get; set; }
```

Limit on the characters produced by entity expansion when [`SchemaSecurityOptions.Dtd`](#m-dtd) allows the internal subset; default 1,000,000.

<a id="m-permissive"></a>
### `Permissive`

```
public static SchemaSecurityOptions Permissive { get; }
```

Any local file is readable, DOCTYPE internal subsets are processed, the network stays off (trusted input, conformance testing).

<a id="m-redactpaths"></a>
### `RedactPaths`

```
public bool RedactPaths { get; set; }
```

Remove absolute host paths from the messages of access denials and unreadable locations (default true; [`SchemaSecurityOptions.Permissive`](#m-permissive) sets false).

<a id="m-regexmatchtimeout"></a>
### `RegexMatchTimeout`

```
public TimeSpan? RegexMatchTimeout { get; set; }
```

Match time limit of the `pattern` facets of the compiled schema (null, the default: none). A match that exceeds it raises XSEC0006 from the validation. The host copies `SecurityLimits.RegexMatchTimeout` here.

## Methods

<a id="m-clone"></a>
### `Clone()`

```
public SchemaSecurityOptions Clone();
```

Returns an independent copy of these options.

<a id="m-from-securitypolicy"></a>
### `From(SecurityPolicy)`

```
public static SchemaSecurityOptions From(SecurityPolicy policy);
```

The schema loader options that correspond to `policy`, so a host builds one [`SecurityPolicy`](Xslt.SecurityPolicy.md) for the transformation and the schemas it loads. Mapped: [`DtdMode`](Xslt.DtdMode.md) ([`DtdMode.ExternalSubset`](Xslt.DtdMode.md#m-externalsubset) becomes [`DtdMode.InternalSubset`](Xslt.DtdMode.md#m-internalsubset), which is what the loader does with it), `Read.Files` to [`SchemaSecurityOptions.FileAccess`](#m-fileaccess), `Read.BaseDirectories` to [`SchemaSecurityOptions.AllowedDirectories`](#m-alloweddirectories), `Read.AllowsNetwork` to [`SchemaSecurityOptions.AllowNetwork`](#m-allownetwork), `Read.Hosts` to [`SchemaSecurityOptions.AllowedHosts`](#m-allowedhosts), `Redaction.RedactPaths` to [`SchemaSecurityOptions.RedactPaths`](#m-redactpaths), `Limits.MaxEntityCharacters` to [`SchemaSecurityOptions.MaxCharactersFromEntities`](#m-maxcharactersfromentities) (null, unlimited, becomes 0, the value the XML reader reads as no cap) and `Limits.RegexMatchTimeout` to [`SchemaSecurityOptions.RegexMatchTimeout`](#m-regexmatchtimeout). Not mapped, because the schema loader has no equivalent: `Write` (the loader writes nothing), `Features`, every other limit (`MaxDocumentBytes`, `MaxNodes`, `MaxSteps`, `WallClockTimeout`, ...), and the finer `Read` rules (`Ports`, `MaxRedirects`, `MaxBytes`, `Timeout`, `DenyPrivateAddresses`, `FollowCrossHostRedirects`, `Custom`), which keep the loader's own defaults. Note that `Hosts` of the policy are copied only when the policy allows the network (a policy without http or https schemes reads nothing from the network whatever its host list says, and neither does the result).
