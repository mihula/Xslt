namespace Xslt.XPath.Functions.Maps;

/// <summary>the map:* functions (XPath 3.1), implemented in <see cref="MapFunctions"/>.</summary>
internal sealed class MapFunctionsModule : IFunctionModule
{
    public void Register(FunctionRegistry registry) => MapFunctions.Register(registry);
}
