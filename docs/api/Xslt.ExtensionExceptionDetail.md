# `ExtensionExceptionDetail` enum

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public enum ExtensionExceptionDetail
```

How much of a host exception is copied into the XPath error raised for it ([`ExtensionErrorCodes.HostFailure`](Xslt.ExtensionErrorCodes.md#m-hostfailure)).

## Members

| Name | Value | Description |
| --- | --- | --- |
| <a id="m-type"></a>`Type` | 0 | Function name and exception type name only (default): no message, no stack trace. |
| <a id="m-typeandmessage"></a>`TypeAndMessage` | 1 | Adds the exception message. |
| <a id="m-full"></a>`Full` | 2 | Adds `ToString()` (stack trace): a debugging aid only. |
