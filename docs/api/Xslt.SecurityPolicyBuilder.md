# `SecurityPolicyBuilder` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class SecurityPolicyBuilder
```

Mutable builder of the immutable [`SecurityPolicy`](Xslt.SecurityPolicy.md), shared by XSLT, XQuery and schema loading: XML parsing limits, which resources the built-in loaders may read and where `xsl:result-document` may write. [`SecurityPolicyBuilder.Build()`](#m-build) freezes it, [`SecurityPolicyBuilder.ToBuilder()`](#m-tobuilder) and [`SecurityPolicyBuilder.From(SecurityPolicy)`](#m-from-securitypolicy) go back. An empty builder is **not** secure: the property defaults of `new SecurityPolicyBuilder()` equal [`SecurityPolicy.Legacy`](Xslt.SecurityPolicy.md#m-legacy) (the unrestricted behaviour of a host without a policy). Start from [`SecurityPolicyBuilder.Restricted`](#m-restricted) (`SecurityPolicyBuilder.Restricted`) for untrusted input; `XsltCompilerOptions.Security` itself starts from `Restricted`; see docs/security.md.

**Footgun:** `new XsltCompilerOptions { Security = new SecurityPolicyBuilder { AllowNetwork = true } }` replaces the `Restricted` default by an empty (Legacy) builder with one tweak: no limits, no redaction, `xsl:evaluate`, `fn:transform` and result-document files on. Assigning a new builder means taking over every setting; begin with [`SecurityPolicyBuilder.Restricted`](#m-restricted) instead.

Resolvers and handlers supplied by the host are trusted.

## Constructors

<a id="m-securitypolicybuilder"></a>
### `SecurityPolicyBuilder()`

```
public SecurityPolicyBuilder();
```

## Properties

<a id="m-allownetwork"></a>
### `AllowNetwork`

```
public bool AllowNetwork { get; set; }
```

Permit `http:`/`https:` reads by the built-in loaders (default false).

<a id="m-alloweddirectories"></a>
### `AllowedDirectories`

```
public IList<string> AllowedDirectories { get; }
```

Additional directories readable under [`FileAccessMode.BaseRelative`](Xslt.FileAccessMode.md#m-baserelative).

<a id="m-allowedoutputdirectories"></a>
### `AllowedOutputDirectories`

```
public IList<string> AllowedOutputDirectories { get; }
```

Additional directories writable under [`FileAccessMode.BaseRelative`](Xslt.FileAccessMode.md#m-baserelative).

<a id="m-dtd"></a>
### `Dtd`

```
public DtdMode Dtd { get; set; }
```

DOCTYPE handling for every XML input (default [`DtdMode.InternalSubset`](Xslt.DtdMode.md#m-internalsubset)).

<a id="m-features"></a>
### `Features`

```
public SecurityFeatures Features { get; set; }
```

Enabled capabilities (default: dynamic evaluation and `fn:transform` on). `Network`, `ExternalDtd` and `ResultDocumentFiles` are derived by [`SecurityPolicyBuilder.Build()`](#m-build).

<a id="m-fileaccess"></a>
### `FileAccess`

```
public FileAccessMode FileAccess { get; set; }
```

Read access to local files (default [`FileAccessMode.BaseRelative`](Xslt.FileAccessMode.md#m-baserelative)).

<a id="m-legacy"></a>
### `Legacy`

```
public static SecurityPolicyBuilder Legacy { get; }
```

The preset [`SecurityPolicy.Legacy`](Xslt.SecurityPolicy.md#m-legacy) as a builder: the behaviour of an unrestricted host (files below the base directories for reading and writing, no limits, dynamic evaluation and `fn:transform` on).

<a id="m-limits"></a>
### `Limits`

```
public SecurityLimits Limits { get; set; }
```

Resource limits carried into the policy ([`SecurityLimits.MaxEntityCharacters`](Xslt.SecurityLimits.md#m-maxentitycharacters) is also mirrored by [`SecurityPolicyBuilder.MaxCharactersFromEntities`](#m-maxcharactersfromentities); the other limits are set on this value and enforced as described on [`SecurityLimits`](Xslt.SecurityLimits.md)).

<a id="m-maxcharactersfromentities"></a>
### `MaxCharactersFromEntities`

```
public long MaxCharactersFromEntities { get; set; }
```

Maximum number of characters one document may get from entity expansion (default 1 000 000; 0 = unlimited).

<a id="m-permissive"></a>
### `Permissive`

```
public static SecurityPolicyBuilder Permissive { get; }
```

The preset [`SecurityPolicy.Permissive`](Xslt.SecurityPolicy.md#m-permissive) as a builder: everything local is allowed, DTDs with external subsets are loaded; the network stays off. For trusted inputs and conformance testing.

<a id="m-readrules"></a>
### `ReadRules`

```
public UriPolicy ReadRules { get; set; }
```

The remaining read rules of the policy (hosts, ports, private-address block, redirects, `MaxBytes`, `Timeout`, `Custom`). `Files`, `Schemes` and `BaseDirectories` of the value are ignored: [`SecurityPolicyBuilder.Build()`](#m-build) takes them from the builder properties above. Network reads need `Hosts`.

<a id="m-redaction"></a>
### `Redaction`

```
public SecurityRedaction Redaction { get; set; }
```

Message redaction.

<a id="m-restricted"></a>
### `Restricted`

```
public static SecurityPolicyBuilder Restricted { get; }
```

The preset [`SecurityPolicy.Restricted`](Xslt.SecurityPolicy.md#m-restricted) as a builder: the secure preset for untrusted stylesheets and documents (the default of `XsltCompilerOptions.Security`).

<a id="m-resultdocumentaccess"></a>
### `ResultDocumentAccess`

```
public FileAccessMode ResultDocumentAccess { get; set; }
```

Where `xsl:result-document` may write local files when no result-document handler is set (default [`FileAccessMode.BaseRelative`](Xslt.FileAccessMode.md#m-baserelative)).

<a id="m-writerules"></a>
### `WriteRules`

```
public UriPolicy WriteRules { get; set; }
```

The remaining write rules of the policy (`Overwrite`, `Custom`); `Files` and `BaseDirectories` are taken from the builder properties.

## Methods

<a id="m-build"></a>
### `Build()`

```
public SecurityPolicy Build();
```

Freezes the current settings into an immutable policy.

<a id="m-clone"></a>
### `Clone()`

```
public SecurityPolicyBuilder Clone();
```

An independent copy (kept for compatibility; see [`SecurityPolicyBuilder.ToBuilder()`](#m-tobuilder)).

<a id="m-from-securitypolicy"></a>
### `From(SecurityPolicy)`

```
public static SecurityPolicyBuilder From(SecurityPolicy policy);
```

A builder initialised from `policy`.

**Parameters**

- `policy`: The policy whose settings the builder starts with.

**Returns**

A new builder.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `policy` is `null`.

<a id="m-tobuilder"></a>
### `ToBuilder()`

```
public SecurityPolicyBuilder ToBuilder();
```

An independent builder with the same settings (alias of [`SecurityPolicyBuilder.Clone()`](#m-clone)).
