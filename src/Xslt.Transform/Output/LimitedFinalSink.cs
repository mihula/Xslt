using Xslt.Transform.Serialization;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Output;

/// <summary>
/// SEC5: a final result sink that enforces <c>SecurityLimits.MaxOutputCharacters</c>. It counts the characters of the text, attribute values,
/// comments and processing instruction data that reach the result, plus an approximation of the markup (an element counts twice its local name and 5 for
/// the tags, an attribute its name and value and 4, a namespace its prefix and URI and 8), so that empty elements cannot be used to bypass the limit, and throws XSEC0002 as soon as the limit
/// is passed, before the event is forwarded. It is only created when the policy sets the limit (<see cref="FinalSinks.Limit"/>), so the default
/// path has no wrapper and no counter. R2: the count is per run (one <see cref="OutputCounter"/> shared by the principal result and every <c>xsl:result-document</c>);
/// a nested <c>fn:transform</c> run has its own. RT-10: when a character map is in effect, the characters it replaces count at their replacement length
/// (an upper bound: the map applies to text and attribute values), so a map cannot multiply the output past the limit.
/// </summary>
internal sealed class LimitedFinalSink(IFinalResultSink inner, OutputCounter counter, IReadOnlyDictionary<int, string>? map = null) : IFinalResultSink
{
    private readonly IReadOnlyDictionary<int, string>? _map = map is { Count: > 0 } ? map : null;

    public bool HasContent => inner.HasContent;
    public XdmResult Complete(SerializationParameters parameters) { var r = inner.Complete(parameters); r.SerializedLimit = counter.Max; return r; }

    public void ElementType(Xslt.XPath.Schema.ISchemaType type, bool nilled) => inner.ElementType(type, nilled);
    public void TypedAttribute(QName name, string value, Xslt.XPath.Schema.ISchemaType type) { Count(name.Local.Length + Mapped(value) + 4); inner.TypedAttribute(name, value, type); }

    private void Count(long n) => counter.Add(n);

    /// <summary>The length of <paramref name="value"/> after the character map (RT-10); its plain length without one.</summary>
    private long Mapped(string value)
    {
        if (_map == null) return value.Length;
        long n = 0;
        for (int i = 0; i < value.Length; i++)
        {
            int cp = value[i], width = 1;
            if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1])) { cp = char.ConvertToUtf32(value[i], value[i + 1]); width = 2; i++; }
            n += _map.TryGetValue(cp, out var replacement) ? replacement.Length : width;
        }
        return n;
    }

    public void StartElement(QName name) { Count(2L * name.Local.Length + name.Prefix.Length + 5); inner.StartElement(name); }
    public void Attribute(QName name, string value) { Count(name.Local.Length + Mapped(value) + 4); inner.Attribute(name, value); }
    public void Namespace(string prefix, string uri) { Count(prefix.Length + uri.Length + 8); inner.Namespace(prefix, uri); }
    public void NoInheritNamespaces() => inner.NoInheritNamespaces();
    public void EndElement() => inner.EndElement();
    public void Text(string value) { Count(Mapped(value)); inner.Text(value); }
    public void RawText(string value) { Count(value.Length); inner.RawText(value); }
    public void Comment(string value) { Count(value.Length + 7); inner.Comment(value); }
    public void ProcessingInstruction(string target, string data) { Count(target.Length + data.Length + 5); inner.ProcessingInstruction(target, data); }

    public void Item(IItem item)
    {
        // A node is copied as a whole: its string value (the text it contains) is what counts. Maps, arrays and functions have no text form here.
        if (item is IAtomicValue atom) Count(Mapped(atom.StringValue));
        else if (item is INode node) Count(Mapped(node.StringValue) + 8L);   // 8 for the markup of a node that has no text
        inner.Item(item);
    }
}

/// <summary>R2: the output character counter of one run, shared by every final result of the run (<c>MaxOutputCharacters</c> is a limit per run, not per result document).</summary>
internal sealed class OutputCounter(long max)
{
    private long _count;

    /// <summary>The limit (<c>MaxOutputCharacters</c>).</summary>
    public long Max => max;

    public void Add(long n)
    {
        _count += n;
        if (_count > max) throw SecurityPolicyException.LimitExceeded($"The output exceeds the limit of {max} characters (MaxOutputCharacters)");
    }
}

/// <summary>
/// SECREV2-3: a writer that throws XSEC0002 once more than <c>max</c> characters have been written to it. <see cref="LimitedFinalSink"/> counts the tree, which is blind to what the serializer
/// adds (indentation is quadratic in the depth of a tree, entity escapes multiply a character); this counts the text that is produced. Only created for a result of a run with <c>MaxOutputCharacters</c>.
/// </summary>
internal sealed class LimitedTextWriter(TextWriter inner, long max) : TextWriter
{
    private long _count;

    public override System.Text.Encoding Encoding => inner.Encoding;

    private void Add(long n)
    {
        _count += n;
        if (_count > max) throw SecurityPolicyException.LimitExceeded($"The serialized output exceeds the limit of {max} characters (MaxOutputCharacters)");
    }

    public override void Write(char value) { Add(1); inner.Write(value); }
    public override void Write(char[] buffer, int index, int count) { Add(count); inner.Write(buffer, index, count); }
    public override void Write(ReadOnlySpan<char> buffer) { Add(buffer.Length); inner.Write(buffer); }
    public override void Write(string? value) { if (value != null) { Add(value.Length); inner.Write(value); } }
    public override void Flush() => inner.Flush();
}
