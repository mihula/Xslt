namespace Xslt.XPath.Functions.HigherOrder;

/// <summary>
/// Work package X4: higher-order and sequence functions (<c>fn:for-each</c>, <c>filter</c>, <c>fold-left</c>, <c>fold-right</c>,
/// <c>for-each-pair</c>, <c>sort</c>, <c>apply</c>), the node sequence functions <c>innermost</c>, <c>outermost</c>, <c>head</c>, <c>tail</c>,
/// <c>has-children</c>, <c>path</c>, <c>element-with-id</c>, and the zero-argument <c>node-name</c>. XPath 3.0, or 3.1 where F&amp;O says so;
/// the 2.0 library does not contain any of them. <c>fn:function-lookup</c> stays with <see cref="FunctionItems.FunctionItemFunctionsModule"/>
/// and sees the complete library and the signature table of <see cref="Signatures.FunctionSignaturesModule"/>.
/// </summary>
internal sealed class HigherOrderFunctionsModule : IFunctionModule
{
    public void Register(FunctionRegistry registry)
    {
        HigherOrderFunctions.Register(registry);
        SortFunction.Register(registry);
        NodeSequenceFunctions.Register(registry);
        ListConstructors.Register(registry);
    }
}
