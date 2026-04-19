using Xslt.Transform.Compilation;
using Xslt.Transform.Runtime;
using Xslt.XPath.Evaluation;

namespace Xslt.Transform.Packages;

/// <summary>Identifies one package instance of a stylesheet; every compiled component records the handle of the package that contains its declaration.</summary>
internal sealed class PackageHandle(string? name)
{
    public string? Name { get; } = name;
    /// <summary>The position of the package's runtime in <see cref="RunState.PackageRuntimes"/> (the used packages first, the top-level package last).</summary>
    public int Index { get; set; }
}

/// <summary>The run-time state of one package: its model and its global variables.</summary>
internal sealed class PackageRuntime(StylesheetModel model, DynamicContext globalContext)
{
    public StylesheetModel Model { get; } = model;
    public DynamicContext GlobalContext { get; } = globalContext;
}

/// <summary>Restores the model and global context of the calling package when the code of a component of another package has finished.</summary>
internal readonly struct PackageScope(RunState run, StylesheetModel model, DynamicContext globalContext) : IDisposable
{
    public void Dispose()
    {
        if (run == null) return;
        run.Model = model;
        run.GlobalContext = globalContext;
    }
}
