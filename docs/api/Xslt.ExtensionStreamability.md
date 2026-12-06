# `ExtensionStreamability` enum

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public enum ExtensionStreamability
```

The streamability a host declares for an extension function. It only informs the streamability analysis of the XSLT compiler, which itself is off by default; it never changes what a function computes.

## Members

| Name | Value | Description |
| --- | --- | --- |
| <a id="m-motionless"></a>`Motionless` | 1 | The function only reads its (atomic) arguments: it is analysed like a built-in function that absorbs its operands, with a grounded and motionless result. Every parameter must be of an atomic type (registration check); a raw function needs a signature for that check. A streamed node passed as argument is atomized by the call conversion, which is why it is allowed. A function that declares an [`ExtensionContext`](Xslt.ExtensionContext.md) is only classified where the focus is grounded. |
| <a id="m-unclassified"></a>`Unclassified` | 0 | Nothing is declared (the default): the analysis cannot say anything about a call (Unknown), so a stylesheet using the function is accepted but a streaming execution of the surrounding construct falls back to the in-memory path. |
