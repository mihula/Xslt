namespace Xslt.XPath.Functions.Maps;

/// <summary>Work package X3: the array:* functions (XPath 3.1), implemented in <see cref="ArrayFunctions"/>.</summary>
internal sealed class ArrayFunctionsModule : IFunctionModule
{
    public void Register(FunctionRegistry registry) => ArrayFunctions.Register(registry);
}
