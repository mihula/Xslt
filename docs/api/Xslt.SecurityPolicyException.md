# `SecurityPolicyException` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class SecurityPolicyException : XPathDynamicException
```

A security policy violation (codes XSEC0001 to XSEC0006, see [`SecurityErrorCodes`](Xslt.SecurityErrorCodes.md)). Not recoverable by `xsl:try`.

Inherits from [`XPathDynamicException`](Xslt.XPathDynamicException.md) > [`XPathErrorException`](Xslt.XPathErrorException.md) > [`Exception`](https://learn.microsoft.com/dotnet/api/system.exception)

## Constructors

<a id="m-securitypolicyexception-string-string"></a>
### `SecurityPolicyException(string, string)`

```
public SecurityPolicyException(string errorCode, string message);
```

Creates the exception for one of the [`SecurityErrorCodes`](Xslt.SecurityErrorCodes.md).

## Methods

<a id="m-budgetexhausted-string"></a>
### `BudgetExhausted(string)`

```
public static SecurityPolicyException BudgetExhausted(string message);
```

XSEC0003.

<a id="m-cancelled-string"></a>
### `Cancelled(string)`

```
public static SecurityPolicyException Cancelled(string message);
```

XSEC0004.

<a id="m-denied-string"></a>
### `Denied(string)`

```
public static SecurityPolicyException Denied(string message);
```

XSEC0001.

<a id="m-featuredisabled-string"></a>
### `FeatureDisabled(string)`

```
public static SecurityPolicyException FeatureDisabled(string message);
```

XSEC0005.

<a id="m-limitexceeded-string"></a>
### `LimitExceeded(string)`

```
public static SecurityPolicyException LimitExceeded(string message);
```

XSEC0002.

<a id="m-regexbudget-string"></a>
### `RegexBudget(string)`

```
public static SecurityPolicyException RegexBudget(string message);
```

XSEC0006.
