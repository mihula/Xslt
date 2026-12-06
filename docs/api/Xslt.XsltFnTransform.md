# `XsltFnTransform` class

Namespace: `Xslt` | Package: `Xslt.Transform` | [API reference](README.md)

```
public static class XsltFnTransform
```

Lets a host (a test runner, an application using only the XPath library) switch on `fn:transform` for every XPath evaluation in the process.

## Methods

<a id="m-register"></a>
### `Register()`

```
public static void Register();
```

Registers the XSLT engine as the process-wide `fn:transform` implementation (idempotent). An XPath or XQuery evaluation that carries no security policy is then bound by [`SecurityPolicy.Restricted`](Xslt.SecurityPolicy.md#m-restricted), which keeps `fn:transform` switched off (`XSEC0005`): the function works only where the host gave the evaluation a policy that allows it (`DynamicContext.Security`, `XQueryCompiler.Security`) or registered one with [`XsltFnTransform.Register(SecurityPolicy)`](#m-register-securitypolicy).

<a id="m-register-securitypolicy"></a>
### `Register(SecurityPolicy)`

```
public static void Register(SecurityPolicy policy);
```

Registers the XSLT engine as the process-wide `fn:transform` implementation and names the policy of an XPath or XQuery evaluation that carries none (replaces an earlier registration). `SecurityPolicy.Permissive` or `SecurityPolicy.Legacy` switch `fn:transform` on for such evaluations; an evaluation with its own policy keeps it.
