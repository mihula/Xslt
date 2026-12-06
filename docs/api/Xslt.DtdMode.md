# `DtdMode` enum

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public enum DtdMode
```

How a DOCTYPE in a stylesheet, source or `document()` input is handled.

## Members

| Name | Value | Description |
| --- | --- | --- |
| <a id="m-prohibit"></a>`Prohibit` | 0 | A DOCTYPE is an error. |
| <a id="m-internalsubset"></a>`InternalSubset` | 1 | The internal subset is processed (entities, ID attributes); external DTD subsets and external entities are never loaded. The default. |
| <a id="m-externalsubset"></a>`ExternalSubset` | 2 | External DTD subsets and external entities are loaded, subject to the file and network policy. |
