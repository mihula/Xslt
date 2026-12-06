# `FileAccessMode` enum

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public enum FileAccessMode
```

Which local files may be read or written.

## Members

| Name | Value | Description |
| --- | --- | --- |
| <a id="m-baserelative"></a>`BaseRelative` | 1 | Only below the base directories (see docs/security.md) and the explicitly allowed directories. The default. |
| <a id="m-deny"></a>`Deny` | 0 | No access. |
| <a id="m-unrestricted"></a>`Unrestricted` | 2 | Any local path. |
