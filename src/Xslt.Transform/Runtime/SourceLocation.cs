using System.Xml;
using System.Xml.Linq;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Runtime;

/// <summary>
/// Where an instruction stands in its stylesheet module: the module URI and the line and column of its start tag. When a dynamic error
/// leaves an instruction the innermost instruction with a known position is recorded in the exception's <see cref="Exception.Data"/>
/// (see <see cref="Annotate"/>); <c>xsl:catch</c> reads it back for <c>$err:module</c>, <c>$err:line-number</c> and <c>$err:column-number</c>.
/// </summary>
internal readonly record struct SourceLocation(string? Module, int Line, int Column)
{
    private const string DataKey = "xslt-transform:source-location";

    public static SourceLocation Of(XElement el)
    {
        if (el is not IXmlLineInfo { } info || !info.HasLineInfo()) return default;
        return new(el.Document?.BaseUri is { Length: > 0 } u ? u : el.BaseUri, info.LineNumber, info.LinePosition);
    }

    /// <summary>The location recorded for <paramref name="error"/>, or the unknown location.</summary>
    public static SourceLocation Of(Exception error) => error.Data[DataKey] is SourceLocation l ? l : default;

    /// <summary>Records the instruction as the place of the error unless a more deeply nested instruction already did; always false, so it works as an exception filter.</summary>
    public static bool Annotate(Exception error, Instruction instruction)
    {
        if (instruction.Location.Line > 0 && error.Data[DataKey] == null) error.Data[DataKey] = instruction.Location;
        return false;
    }
}
