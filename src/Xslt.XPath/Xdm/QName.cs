namespace Xslt.XPath.Xdm;

/// <summary>Expanded QName. Equality uses namespace URI + local name only (prefix is informational).</summary>
public readonly struct QName : IEquatable<QName>
{
    public string Namespace { get; }   // "" = no namespace
    public string Local { get; }
    public string Prefix { get; }      // "" = none

    public QName(string ns, string local, string prefix = "")
    {
        Namespace = ns ?? ""; Local = local; Prefix = prefix ?? "";
    }

    public bool Equals(QName o) => Local == o.Local && Namespace == o.Namespace;
    public override bool Equals(object? o) => o is QName q && Equals(q);
    public override int GetHashCode() => HashCode.Combine(Namespace, Local);
    public static bool operator ==(QName a, QName b) => a.Equals(b);
    public static bool operator !=(QName a, QName b) => !a.Equals(b);
    public override string ToString() => Prefix.Length > 0 ? $"{Prefix}:{Local}" : Local;
}
