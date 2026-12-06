# `XQueryEngine` class

Namespace: `Xslt` | Package: `Xslt.XQuery` | [API reference](README.md)

```
public static class XQueryEngine
```

Host installation point of the XQuery engine, mirroring `TransformHookRegistry`. `Xslt.Transform` does not reference this project; a host that wants `fn:load-xquery-module` in stylesheets (the XSLT `xquery_invocation` feature) or in XPath expressions calls [`XQueryEngine.Install(IModuleResolver)`](#m-install-imoduleresolver). Without it the function raises FOQM0006.

## Methods

<a id="m-install-imoduleresolver"></a>
### `Install(IModuleResolver)`

```
public static void Install(IModuleResolver? moduleResolver = null);
```

Installs `fn:load-xquery-module` into the XPath library: the process-wide default loader (contexts that have none) and the factory the XSLT engine uses to give every run a loader bound to the run's security policy and execution budget. Calling it again replaces the previous installation.

**Parameters**

- `moduleResolver`: Finds the modules (trusted by the host, outside the security policy). Null: location hints are read as files through the policy of the run.

<a id="m-uninstall"></a>
### `Uninstall()`

```
public static void Uninstall();
```

Removes the installation (the function raises FOQM0006 again).
