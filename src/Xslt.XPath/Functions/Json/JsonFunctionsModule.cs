using Xslt.XPath.Evaluation;

namespace Xslt.XPath.Functions.Json;

/// <summary>
/// Work package X6: <c>fn:parse-json</c>, <c>fn:json-doc</c>, <c>fn:json-to-xml</c>, <c>fn:xml-to-json</c> and <c>fn:serialize</c>, all since XPath 3.1
/// (the 2.0 library does not know them and reports XPST0017). <c>fn:serialize</c> goes through <c>DynamicContext.Serializer</c> and falls back to the
/// standalone <see cref="Serialization31.Serializer31"/> when the host installs none.
/// </summary>
internal sealed class JsonFunctionsModule : IFunctionModule
{
    public void Register(FunctionRegistry r)
    {
        const XPathLanguageVersion V31 = XPathLanguageVersion.XPath31;
        r.RegisterFn("parse-json", 1, 2, static (c, a) => JsonFunctions.ParseJson(c, a), V31);
        r.RegisterFn("json-doc", 1, 2, static (c, a) => JsonFunctions.JsonDoc(c, a), V31);
        r.RegisterFn("json-to-xml", 1, 2, static (c, a) => JsonFunctions.JsonToXml(c, a), V31);
        r.RegisterFn("xml-to-json", 1, 2, static (c, a) => JsonFunctions.XmlToJson(c, a), V31);
        r.RegisterFn("serialize", 1, 2, static (c, a) => JsonFunctions.Serialize(c, a), V31);
    }
}
