# `SecurityErrorCodes` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public static class SecurityErrorCodes
```

Error codes of security policy violations. All of them abort the run: `xsl:try`/`xsl:catch` and XQuery `try/catch` never catch them (host extension errors, XEXT0001, stay catchable).

## Methods

<a id="m-issecuritycode-string"></a>
### `IsSecurityCode(string)`

```
public static bool IsSecurityCode(string? code);
```

True for every code of the XSEC family.

## Fields

<a id="m-accessdenied"></a>
### `AccessDenied`

```
public const string AccessDenied = "XSEC0001";
```

Access denied by the policy (file, network, scheme, result document).

<a id="m-budgetexhausted"></a>
### `BudgetExhausted`

```
public const string BudgetExhausted = "XSEC0003";
```

The time or step budget is exhausted.

<a id="m-cancelled"></a>
### `Cancelled`

```
public const string Cancelled = "XSEC0004";
```

The run was cancelled.

<a id="m-featuredisabled"></a>
### `FeatureDisabled`

```
public const string FeatureDisabled = "XSEC0005";
```

A feature that the policy disables was used.

<a id="m-limitexceeded"></a>
### `LimitExceeded`

```
public const string LimitExceeded = "XSEC0002";
```

A size or depth limit was exceeded (depth, nodes, string, sequence, output, entity characters).

<a id="m-regexbudget"></a>
### `RegexBudget`

```
public const string RegexBudget = "XSEC0006";
```

The regular expression budget was exceeded.
