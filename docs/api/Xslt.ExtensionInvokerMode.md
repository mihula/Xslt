# `ExtensionInvokerMode` enum

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public enum ExtensionInvokerMode
```

How the typed delegate invokers are produced.

## Members

| Name | Value | Description |
| --- | --- | --- |
| <a id="m-compiled"></a>`Compiled` | 0 | Compiled expression trees (the reflection-free hot path); falls back to reflection where dynamic code is not available. |
| <a id="m-reflection"></a>`Reflection` | 1 | Always the reflection invoker (slower; no dynamic code). |
