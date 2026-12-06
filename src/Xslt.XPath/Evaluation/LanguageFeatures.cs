using Xslt.XPath;

namespace Xslt;

/// <summary>
/// The XPath language level an expression is compiled under (docs/architecture.md, "Language versions and function modules").
/// It is part of the compiled expression; <see cref="StaticContext.Default"/> and every existing caller stay on
/// <see cref="XPath20"/>, which is strictly XPath 2.0.
/// </summary>
public enum XPathLanguageVersion
{
    /// <summary>XPath 2.0.</summary>
    XPath20 = 20,
    /// <summary>XPath 3.0.</summary>
    XPath30 = 30,
    /// <summary>XPath 3.1.</summary>
    XPath31 = 31,
    /// <summary>
    /// XQuery 3.1: a strict superset of <see cref="XPath31"/> (it compares as <c>&gt;= XPath31</c>, so every 3.1 behaviour
    /// switch applies). It additionally enables the <c>LanguageFeatures.XQuery*</c> flags; the XPath levels never see them.
    /// </summary>
    XQuery31 = 131,
}

