using Xslt.XPath.Xdm;

namespace Xslt.Transform.Serialization;

/// <summary>
/// Serialization parameters from <c>xsl:output</c> (the unnamed output definition). The minimal serializer applies
/// <see cref="Method"/> (xml and text; html/xhtml currently fall back to xml), <see cref="OmitXmlDeclaration"/>, <see cref="Encoding"/>
/// (label only), <see cref="Standalone"/> and <see cref="Version"/>. The remaining parameters are recorded for the serialization package.
/// </summary>
public sealed record SerializationParameters
{
    public string Method { get; init; } = "xml";
    public bool OmitXmlDeclaration { get; init; }
    public bool Indent { get; init; }
    public string Encoding { get; init; } = "UTF-8";
    public string? Standalone { get; init; }
    public string Version { get; init; } = "1.0";
    public string? MediaType { get; init; }
    public string? DoctypePublic { get; init; }
    public string? DoctypeSystem { get; init; }
    public IReadOnlyList<QName> CdataSectionElements { get; init; } = [];

    public static SerializationParameters Default { get; } = new();
}
