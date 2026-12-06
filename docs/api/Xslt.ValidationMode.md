# `ValidationMode` enum

Namespace: `Xslt` | Package: `Xslt.Schema` | [API reference](README.md)

```
public enum ValidationMode
```

How the root of a validated tree (or of a subtree) is assessed (XSD Part 1, 5.2; the XSLT `validation` attribute without preserve/strip).

## Members

| Name | Value | Description |
| --- | --- | --- |
| <a id="m-strict"></a>`Strict` | 0 | A declaration (or `xsi:type`) must be found for the root and for every element matched by a strict wildcard. |
| <a id="m-lax"></a>`Lax` | 1 | Elements without a declaration are assessed laxly: their attributes and children are validated when declarations exist. |
| <a id="m-skip"></a>`Skip` | 2 | No assessment at all; the content is passed through without annotations. |
