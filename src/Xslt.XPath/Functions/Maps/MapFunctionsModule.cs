namespace Xslt.XPath.Functions.Maps;

/// <summary>Work package X3: the map:* functions (XPath 3.1), implemented in <see cref="MapFunctions"/>.</summary>
internal sealed class MapFunctionsModule : IFunctionModule
{
    public void Register(FunctionRegistry registry) => MapFunctions.Register(registry);
}
