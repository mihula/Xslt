# `SecurityFeatures` enum

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
[Flags]
public enum SecurityFeatures
```

Capabilities the policy can switch on or off as a whole. The members [`SecurityFeatures.Network`](#m-network), [`SecurityFeatures.ExternalDtd`](#m-externaldtd) and [`SecurityFeatures.ResultDocumentFiles`](#m-resultdocumentfiles) mirror other settings and are kept consistent by the builder.

## Members

| Name | Value | Description |
| --- | --- | --- |
| <a id="m-dynamicevaluation"></a>`DynamicEvaluation` | 1 | `xsl:evaluate`. |
| <a id="m-environment"></a>`Environment` | 32 | Reserved: the policy carries the flag but the engine does not read it. `fn:environment-variable` is controlled by the host's environment hook, which supplies no variables by default. |
| <a id="m-extensionfunctions"></a>`ExtensionFunctions` | 64 | Reserved: the policy carries the flag but the engine does not read it. Host extension functions are exposed by registering a set (docs/extension-functions.md); no set, or an empty one, exposes nothing. |
| <a id="m-externaldtd"></a>`ExternalDtd` | 8 | External DTD subsets and entities (derived from [`SecurityPolicy.Dtd`](Xslt.SecurityPolicy.md#m-dtd) by the builder). |
| <a id="m-fntransform"></a>`FnTransform` | 2 | `fn:transform`. |
| <a id="m-loadxquerymodule"></a>`LoadXQueryModule` | 128 | `fn:load-xquery-module` (dynamic code: it compiles and runs query text found at run time). Off in [`SecurityPolicy.Restricted`](Xslt.SecurityPolicy.md#m-restricted). |
| <a id="m-network"></a>`Network` | 4 | Network reads (derived from [`UriPolicy.Schemes`](Xslt.UriPolicy.md#m-schemes) by the builder). |
| <a id="m-none"></a>`None` | 0 | Nothing enabled. |
| <a id="m-resultdocumentfiles"></a>`ResultDocumentFiles` | 16 | Writing `xsl:result-document` files (derived from [`SecurityPolicy.Write`](Xslt.SecurityPolicy.md#m-write) by the builder). |
