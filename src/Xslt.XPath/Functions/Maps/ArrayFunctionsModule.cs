namespace Xslt.XPath.Functions.Maps;

/// <summary>the array:* functions (XPath 3.1), implemented in <see cref="ArrayFunctions"/>.</summary>
internal sealed class ArrayFunctionsModule : IFunctionModule
{
    public void Register(FunctionRegistry registry) => ArrayFunctions.Register(registry);
}
