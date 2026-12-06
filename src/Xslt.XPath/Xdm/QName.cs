using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Xdm;

/// <summary>Expanded QName. Equality uses namespace URI + local name only (prefix is informational).</summary>
public readonly struct QName : IEquatable<QName>
{
    /// <summary>The namespace URI; empty for no namespace.</summary>
    public string Namespace { get; }   // "" = no namespace
    /// <summary>The local name.</summary>
    public string Local { get; }
    /// <summary>The prefix as written; empty when none. It does not take part in equality.</summary>
    public string Prefix { get; }      // "" = none

    /// <summary>Creates a name from namespace URI, local name and (optionally) prefix.</summary>
    public QName(string ns, string local, string prefix = "")
    {
        Namespace = ns ?? ""; Local = local; Prefix = prefix ?? "";
    }

    /// <summary>Names are equal when namespace URI and local name are equal; the prefix is ignored.</summary>
    public bool Equals(QName o) => Local == o.Local && Namespace == o.Namespace;
    /// <inheritdoc/>
    public override bool Equals(object? o) => o is QName q && Equals(q);
    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Namespace, Local);
    /// <summary>Equality as in <see cref="Equals(QName)"/>.</summary>
    public static bool operator ==(QName a, QName b) => a.Equals(b);
    /// <summary>Negation of <c>==</c>.</summary>
    public static bool operator !=(QName a, QName b) => !a.Equals(b);
    /// <inheritdoc/>
    public override string ToString() => Prefix.Length > 0 ? $"{Prefix}:{Local}" : Local;
}
