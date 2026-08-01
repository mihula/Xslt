using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath.Serialization31;

namespace Xslt.XQuery.Tests;

/// <summary>Package XQ5: direct constructors together with prolog settings (boundary-space, namespaces, copy-namespaces).</summary>
public class XQ5DirectConstructorTests
{
    private static string Run(string query)
    {
        var r = new XQueryCompiler().Compile(query).Evaluate(null, null);
        return string.Join("", Enumerable.Range(0, r.Count).Select(i => r[i] is INode n ? Serializer31.Serialize(n, new SerializationParameters()) : r[i].StringValue));
    }

    [Theory]
    [InlineData("declare boundary-space preserve; <a>  <b/>  </a>", "<a>  <b/>  </a>")]
    [InlineData("declare boundary-space strip; <a>  <b/>  </a>", "<a><b/></a>")]
    [InlineData("declare boundary-space preserve; <a> </a>", "<a> </a>")]
    [InlineData("declare boundary-space preserve; <a>{1} {2}</a>", "<a>1 2</a>")]
    [InlineData("declare namespace p='u'; namespace-uri(<p:b/>)", "u")]
    [InlineData("declare namespace p='u'; <a xmlns:p='v'>{namespace-uri(<p:x/>)}</a>/string()", "v")]
    [InlineData("declare default element namespace 'd'; <a xmlns='e'>{namespace-uri(<b/>)}</a>/string()", "e")]
    [InlineData("declare default element namespace 'd'; namespace-uri(<a/>)", "d")]
    [InlineData("<a xmlns:p='u'><b/></a>/b/in-scope-prefixes(.)[. = 'p']", "p")]
    [InlineData("declare copy-namespaces preserve, no-inherit; <a xmlns:p='u'><b/></a>/b/in-scope-prefixes(.)[. = 'p']", "p")]
    [InlineData("<a xmlns:p='u'>{<b/>}</a>/b/in-scope-prefixes(.)[. = 'p']", "p")]
    [InlineData("<a xmlns:p='u'>{element b {()}}</a>/b/in-scope-prefixes(.)[. = 'p']", "p")]
    public void WithPrologSettings(string q, string expected) => Assert.Equal(expected, Run(q));
}
