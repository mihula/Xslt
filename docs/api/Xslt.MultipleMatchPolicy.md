# `MultipleMatchPolicy` enum

Namespace: `Xslt` | Package: `Xslt.Transform` | [API reference](README.md)

```
public enum MultipleMatchPolicy
```

What to do when two template rules of equal import precedence and priority match the same node (XSLT 2.0 section 6.4).

## Members

| Name | Value | Description |
| --- | --- | --- |
| <a id="m-fail"></a>`Fail` | 1 | Raise the dynamic error XTRE0540. |
| <a id="m-uselast"></a>`UseLast` | 0 | Recover by choosing the rule that occurs last in the stylesheet (the default; XSLT 3.0 also uses it for a mode that does not say otherwise). Modes that declare `on-multiple-match="fail"` still fail. |
