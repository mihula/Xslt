# `UriPolicy` record

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed record UriPolicy : IEquatable<UriPolicy>
```

Rules for reading or writing resources by URI. Immutable; `with` creates a modified copy. Every setting is enforced by the built-in loaders (see docs/security.md).

Implements [`IEquatable<UriPolicy>`](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

## Constructors

<a id="m-uripolicy"></a>
### `UriPolicy()`

```
public UriPolicy();
```

## Properties

<a id="m-allowsnetwork"></a>
### `AllowsNetwork`

```
public bool AllowsNetwork { get; }
```

True when [`UriPolicy.Schemes`](#m-schemes) contains `http` or `https`.

<a id="m-basedirectories"></a>
### `BaseDirectories`

```
public IReadOnlyList<string> BaseDirectories { get; init; }
```

Extra directories accessible under [`FileAccessMode.BaseRelative`](Xslt.FileAccessMode.md#m-baserelative).

<a id="m-custom"></a>
### `Custom`

```
public Func<Uri, bool>? Custom { get; init; }
```

Optional extra rule evaluated last; returning false denies. It can only narrow the other rules.

<a id="m-denyprivateaddresses"></a>
### `DenyPrivateAddresses`

```
public bool DenyPrivateAddresses { get; init; }
```

Block loopback, link-local, private, multicast and metadata addresses; checked after DNS resolution on the address actually connected. Set false for intranet or local test servers.

<a id="m-files"></a>
### `Files`

```
public FileAccessMode Files { get; init; }
```

Local file access mode.

<a id="m-followcrosshostredirects"></a>
### `FollowCrossHostRedirects`

```
public bool FollowCrossHostRedirects { get; init; }
```

Allow a redirect to another host (it must pass the host allow-list as well). Default false: same host only.

<a id="m-hosts"></a>
### `Hosts`

```
public IReadOnlyList<string> Hosts { get; init; }
```

Allowed hosts for network access, exact or `*.suffix` (`*.example.com` matches subdomains, not `example.com`). Empty: no host is allowed, so enabling the network schemes alone reads nothing.

<a id="m-maxbytes"></a>
### `MaxBytes`

```
public long MaxBytes { get; init; }
```

Maximum bytes read from one network resource.

<a id="m-maxredirects"></a>
### `MaxRedirects`

```
public int MaxRedirects { get; init; }
```

Maximum redirect hops, 0 = none; every hop is checked against the rules again.

<a id="m-overwrite"></a>
### `Overwrite`

```
public bool Overwrite { get; init; }
```

Writing only: replace an existing file. Default true; [`SecurityPolicy.Restricted`](Xslt.SecurityPolicy.md#m-restricted) sets false (an existing file is never overwritten).

<a id="m-ports"></a>
### `Ports`

```
public IReadOnlyList<int> Ports { get; init; }
```

Allowed ports for network access; empty means the scheme default only.

<a id="m-schemes"></a>
### `Schemes`

```
public IReadOnlyList<string> Schemes { get; init; }
```

Schemes the built-in loaders may handle (default `file`; `http`/`https` mean network access).

<a id="m-timeout"></a>
### `Timeout`

```
public TimeSpan Timeout { get; init; }
```

Timeout of one network read, including redirects and the body.

## Methods

<a id="m-equals-uripolicy"></a>
### `Equals(UriPolicy)`

```
public bool Equals(UriPolicy? other);
```

Value equality: two policies built separately with the same settings are equal. The lists ([`UriPolicy.Schemes`](#m-schemes), [`UriPolicy.Hosts`](#m-hosts), [`UriPolicy.Ports`](#m-ports), [`UriPolicy.BaseDirectories`](#m-basedirectories)) compare element by element in order (host and directory names exactly as written), [`UriPolicy.Custom`](#m-custom) by delegate equality (the same method and target); the record's generated equality would compare the list objects by reference.

<a id="m-gethashcode"></a>
### `GetHashCode()`

```
public override int GetHashCode();
```

Value equality: two policies built separately with the same settings are equal. The lists ([`UriPolicy.Schemes`](#m-schemes), [`UriPolicy.Hosts`](#m-hosts), [`UriPolicy.Ports`](#m-ports), [`UriPolicy.BaseDirectories`](#m-basedirectories)) compare element by element in order (host and directory names exactly as written), [`UriPolicy.Custom`](#m-custom) by delegate equality (the same method and target); the record's generated equality would compare the list objects by reference.
