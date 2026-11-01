namespace Xslt.XPath.Extensions;

/// <summary>
/// Declares the XDM type of a parameter or of the return value of a host function when the .NET type alone does not say it: a <c>string</c> that
/// is an <c>xs:anyURI</c>, a <c>byte[]</c> that is <c>xs:hexBinary</c>, an <c>object</c> or <see cref="Xdm.IItem"/> restricted to <c>element()</c>,
/// a <see cref="Xdm.ISequence"/> declared <c>xs:integer*</c>, an <c>IReadOnlyList&lt;T&gt;</c> that is <c>array(*)</c>. The text is a sequence type
/// (<c>xs:anyURI</c>, <c>xs:string?</c>, <c>element()*</c>, <c>map(xs:string, item()*)</c>); the occurrence indicator, when given, must suit the .NET
/// type. An override the .NET type cannot hold, or an unknown type name, is rejected at registration (<see cref="ExtensionErrorCodes.UnsupportedType"/>).
/// Works on lambda parameters too: <c>([XPathType("xs:anyURI")] string u) =&gt; ...</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.ReturnValue, AllowMultiple = false, Inherited = false)]
public sealed class XPathTypeAttribute : Attribute
{
    /// <summary>The sequence type text.</summary>
    public string Type { get; }

    /// <summary>Declares the XPath sequence type (for example <c>xs:string*</c>) of the parameter or return value, overriding the one inferred from the .NET type.</summary>
    public XPathTypeAttribute(string type) => Type = type ?? throw new ArgumentNullException(nameof(type));
}
