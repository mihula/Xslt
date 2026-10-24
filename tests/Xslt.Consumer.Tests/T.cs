using Xslt.Transform;
using System.Text;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath.Serialization31;

namespace Xslt.Consumer.Tests;

/// <summary>Helper over the public API only: compile and run a stylesheet given as text.</summary>
internal static class T
{
    public static string Out(string xsl, string xml = "<doc/>", Action<XsltTransformation>? setup = null, XsltCompilerOptions? options = null)
    {
        var t = new XsltCompiler(options).Compile(new Uri("file:///test/main.xsl"), new MemoryStream(Encoding.UTF8.GetBytes(xsl))).CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse(xml).Root;
        setup?.Invoke(t);
        var r = t.Transform();
        return r.Serialize(new SerializationParameters { OmitXmlDeclaration = true });
    }
}
