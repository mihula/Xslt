# `SecurityPolicy` record

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed record SecurityPolicy : IEquatable<SecurityPolicy>
```

Immutable security policy shared by XPath, XQuery and XSLT: DTD handling, what the built-in loaders may read and write, resource limits, feature switches and message redaction. Build one with `SecurityPolicyBuilder.Build()` or take a preset: [`SecurityPolicy.Restricted`](#m-restricted) (secure), [`SecurityPolicy.Permissive`](#m-permissive) (trusted input, conformance runners) and [`SecurityPolicy.Legacy`](#m-legacy) (the unrestricted behaviour of a host without a policy). See docs/security.md.

Implements [`IEquatable<SecurityPolicy>`](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

## Constructors

<a id="m-securitypolicy"></a>
### `SecurityPolicy()`

```
public SecurityPolicy();
```

## Properties

<a id="m-dtd"></a>
### `Dtd`

```
public DtdMode Dtd { get; init; }
```

DOCTYPE handling for every XML input.

<a id="m-features"></a>
### `Features`

```
public SecurityFeatures Features { get; init; }
```

Enabled capabilities.

<a id="m-legacy"></a>
### `Legacy`

```
public static SecurityPolicy Legacy { get; }
```

The unrestricted behaviour of a host without a policy (the defaults of `new SecurityPolicyBuilder()`): internal DTD subset, files below the base directories for reading and writing, no network, no limits except the 1 000 000 entity characters, dynamic evaluation on.

<a id="m-limits"></a>
### `Limits`

```
public SecurityLimits Limits { get; init; }
```

Resource limits.

<a id="m-permissive"></a>
### `Permissive`

```
public static SecurityPolicy Permissive { get; }
```

Trusted input and conformance testing: external DTD subsets, any local file for reading and writing, dynamic evaluation on, no limits except the entity cap; the network stays off.

<a id="m-read"></a>
### `Read`

```
public UriPolicy Read { get; init; }
```

Rules for reading.

<a id="m-redaction"></a>
### `Redaction`

```
public SecurityRedaction Redaction { get; init; }
```

Message redaction.

<a id="m-restricted"></a>
### `Restricted`

```
public static SecurityPolicy Restricted { get; }
```

Secure preset for untrusted stylesheets and documents: internal DTD subset, reads below the base directories without network, no result-document files, `xsl:evaluate` and `fn:transform` off, limits set, paths redacted.

<a id="m-write"></a>
### `Write`

```
public UriPolicy Write { get; init; }
```

Rules for writing result documents.

## Methods

<a id="m-narrowedby-securitypolicy"></a>
### `NarrowedBy(SecurityPolicy)`

```
public SecurityPolicy NarrowedBy(SecurityPolicy other);
```

The intersection of this policy and `other`: the result allows only what both allow (the more restrictive file mode, the smaller limit, the features both enable, the intersection of schemes, hosts, ports and directories, path redaction if either asks). A nested run (`fn:transform`) uses the policy of its caller narrowed by anything it brings of its own, so it can never widen it. Returns `this` when `other` is the same object.

**Parameters**

- `other`: The policy to intersect with.

**Returns**

The intersection of the two policies.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `other` is `null`.
