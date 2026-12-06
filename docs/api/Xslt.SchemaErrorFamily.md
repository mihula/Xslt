# `SchemaErrorFamily` enum

Namespace: `Xslt` | Package: `Xslt.Schema` | [API reference](README.md)

```
public enum SchemaErrorFamily
```

Code space of a [`SchemaErrorInfo`](Xslt.SchemaErrorInfo.md).

## Members

| Name | Value | Description |
| --- | --- | --- |
| <a id="m-instancevalidity"></a>`InstanceValidity` | 0 | Instance validity rule of XSD Part 1 or 2 (`cvc-*`); string ids, no W3C code space exists. |
| <a id="m-schemaconstruction"></a>`SchemaConstruction` | 1 | Schema construction rule (`src-*`, `cos-*`, `e-props-correct`, `a-props-correct`). |
| <a id="m-security"></a>`Security` | 4 | Security: a denied schema load (XSEC0001). |
| <a id="m-xpath"></a>`XPath` | 3 | XPath or F&O error whose decision now involves the schema (XPST0008, XPST0051, XPTY0004, FORG0001, FOTY0012, ...). |
| <a id="m-xslt"></a>`Xslt` | 2 | XSLT static or dynamic error that depends on schema awareness (XTSE15xx/16xx, XTTE15xx, ...). |
