using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt;

// Seams the library cannot fulfil alone (docs/architecture.md, "Language versions and function modules"). They hang off DynamicContext, each with a default
// implementation that raises the error the function would raise without the capability. Xslt.XPath never depends on
// Xslt.Transform: the host (the XSLT engine, a test runner) installs implementations.

/// <summary>Reads text resources for <c>fn:unparsed-text</c>, <c>unparsed-text-lines</c>, <c>unparsed-text-available</c> and <c>fn:json-doc</c>.</summary>
public interface IUnparsedTextResolver
{
    /// <summary>Returns the decoded text of the absolute <paramref name="uri"/>; throws <see cref="XPathDynamicException"/> (FOUT1170 and friends) when it cannot be retrieved.</summary>
    string Retrieve(string uri, string? encoding, DynamicContext context);

    /// <summary>
    /// The text of the absolute <paramref name="uri"/> for <c>fn:json-doc</c>: like <see cref="Retrieve"/>, but characters that are not valid in XML are passed through
    /// to the JSON parser (F&amp;O 3.1 14.7.2) instead of being an error. The default is <see cref="Retrieve"/>.
    /// </summary>
    string RetrieveJson(string uri, DynamicContext context) => Retrieve(uri, null, context);
}

/// <summary>Supplies environment variables for <c>fn:environment-variable</c> and <c>fn:available-environment-variables</c>.</summary>
public interface IEnvironmentProvider
{
    /// <summary>The value of the variable, or null when it does not exist.</summary>
    string? GetVariable(string name);
    /// <summary>The names of all available variables.</summary>
    IReadOnlyList<string> VariableNames { get; }
}

