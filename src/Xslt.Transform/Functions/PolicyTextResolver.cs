using Xslt.XPath.Evaluation;

namespace Xslt.Transform.Functions;

/// <summary>
/// Text resources for the XPath library's <c>fn:json-doc</c> inside a transformation: the same policy-checked, per-run cached read as <c>unparsed-text</c>
/// (the transformation's <c>UnparsedTextResolver</c> when set, else the access policy), so that json-doc cannot bypass the file and network policy (SEC2, F1).
/// </summary>
internal sealed class PolicyTextResolver : IUnparsedTextResolver
{
    public static readonly PolicyTextResolver Instance = new();

    public string Retrieve(string uri, string? encoding, DynamicContext context) => Defined.XsltFunctionSet.ReadUnparsedText(context, uri, encoding, "json-doc");

    public string RetrieveJson(string uri, DynamicContext context) => Defined.XsltFunctionSet.ReadUnparsedText(context, uri, null, "json-doc");
}
