using System.Xml;
using System.Xml.Linq;

namespace Xslt.Transform.Compilation;

/// <summary>
/// The lexical prefix of an element or attribute name as written in the stylesheet. <see cref="XName"/> only keeps the namespace, so
/// when several prefixes (or the default namespace) map to one URI the written prefix is otherwise lost; literal result elements
/// need it because the serialized result keeps the prefix the stylesheet author used.
/// </summary>
internal sealed record WrittenPrefix(string Prefix)
{
    /// <summary>Re-reads the stylesheet text and annotates every element and attribute of <paramref name="doc"/> with its written prefix.</summary>
    public static void Annotate(XDocument doc, XmlReader reader)
    {
        var elementPrefixes = new List<string>();
        var attributePrefixes = new List<List<string>>();
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element) continue;
            elementPrefixes.Add(reader.Prefix);
            var attrs = new List<string>();
            if (reader.HasAttributes)
            {
                while (reader.MoveToNextAttribute())
                {
                    if (reader.Prefix == "xmlns" || (reader.Prefix.Length == 0 && reader.LocalName == "xmlns")) continue;
                    attrs.Add(reader.Prefix);
                }
                reader.MoveToElement();
            }
            attributePrefixes.Add(attrs);
        }
        int i = 0;
        foreach (var el in doc.Descendants())
        {
            if (i >= elementPrefixes.Count) return;
            el.AddAnnotation(new WrittenPrefix(elementPrefixes[i]));
            int k = 0;
            foreach (var a in el.Attributes())
            {
                if (a.IsNamespaceDeclaration) continue;
                if (k < attributePrefixes[i].Count) a.AddAnnotation(new WrittenPrefix(attributePrefixes[i][k]));
                k++;
            }
            i++;
        }
    }
}
