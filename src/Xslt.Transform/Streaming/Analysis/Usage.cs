namespace Xslt.Transform.Streaming.Analysis;

/// <summary>XSLT 3.0 section 19.3: how a construct uses the nodes supplied in one of its operand roles. Only relevant when the operand contains nodes.</summary>
internal enum Usage
{
    /// <summary>Reads the subtree rooted at each supplied node (atomization, string value, copying, deep-equal).</summary>
    Absorption,
    /// <summary>Accesses only properties available without reading the subtree (name(), base-uri(), exists(), count(), instance of).</summary>
    Inspection,
    /// <summary>May return the supplied nodes as part of its result, in document order (filter base, sequence, head()).</summary>
    Transmission,
    /// <summary>May navigate freely from the supplied nodes, reorder them or retain them: streamed nodes here make the construct free-ranging.</summary>
    Navigation,
}
