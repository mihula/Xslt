# `XsltProcessorVersion` enum

Namespace: `Xslt` | Package: `Xslt.Transform` | [API reference](README.md)

```
public enum XsltProcessorVersion
```

The XSLT version whose rules the processor follows, selected with [`XsltCompilerOptions.ProcessorVersion`](Xslt.XsltCompilerOptions.md#m-processorversion). It decides (1) which XSLT elements and attributes exist, and (2) where XSLT 2.0 and 3.0 behaviour differs.

## Members

| Name | Value | Description |
| --- | --- | --- |
| <a id="m-xslt30"></a>`Xslt30` | 0 | The default: the engine follows XSLT 3.0 wherever that is a superset of working 2.0 stylesheets (see xslt-architecture.md): parameters and required parameters of the initial template, an initial mode together with an initial template, `required="yes"` on function parameters, `xs:QName()` on a run-time string, `generate-id()` in static expressions. The XSLT 3.0 element and attribute table applies, whatever the `version` attribute of the stylesheet says (a `version="2.0"` stylesheet may use 3.0 constructs). |
| <a id="m-xslt20"></a>`Xslt20` | 1 | Strict XSLT 2.0 (the mode of the XSLT 2.0 conformance run): an XSLT 3.0-only element is XTSE0010, a 3.0-only attribute XTSE0090, `element-available` says no for 3.0 elements, and the behaviour switches that 3.0 changed follow 2.0. XPath 3.x syntax is still parsed in this mode because the XPath parser has no 2.0-only language level. |
