# `StreamabilityVerdict` enum

Namespace: `Xslt` | Package: `Xslt.Transform` | [API reference](README.md)

```
public enum StreamabilityVerdict
```

The streamability verdict of one construct of a stylesheet (XSLT 3.0 section 19).

## Members

| Name | Value | Description |
| --- | --- | --- |
| <a id="m-accepted"></a>`Accepted` | 1 | The analysis found no violation of the streamability rules. |
| <a id="m-notanalysed"></a>`NotAnalysed` | 0 | The analysis did not look at the construct or could not decide: it is not executed streamed. |
| <a id="m-rejected"></a>`Rejected` | 2 | The analysis found at least one violation (a nested construct's violation rejects the enclosing ones too). |
