# `XPathLanguageVersion` enum

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public enum XPathLanguageVersion
```

The XPath language level an expression is compiled under (docs/architecture.md, "Language versions and function modules"). It is part of the compiled expression; [`StaticContext.Default`](Xslt.StaticContext.md#m-default) and every existing caller stay on [`XPathLanguageVersion.XPath20`](#m-xpath20), which is strictly XPath 2.0.

## Members

| Name | Value | Description |
| --- | --- | --- |
| <a id="m-xpath20"></a>`XPath20` | 20 | XPath 2.0. |
| <a id="m-xpath30"></a>`XPath30` | 30 | XPath 3.0. |
| <a id="m-xpath31"></a>`XPath31` | 31 | XPath 3.1. |
| <a id="m-xquery31"></a>`XQuery31` | 131 | XQuery 3.1: a strict superset of [`XPathLanguageVersion.XPath31`](#m-xpath31) (it compares as `>= XPath31`, so every 3.1 behaviour switch applies). It additionally enables the `LanguageFeatures.XQuery*` flags; the XPath levels never see them. |
