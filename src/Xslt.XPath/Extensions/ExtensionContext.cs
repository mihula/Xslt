using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Extensions;

/// <summary>
/// What a host function may read of the evaluation: the focus and a few dynamic context values. A function receives it when its first
/// parameter is declared as <see cref="ExtensionContext"/>; such a function depends on the focus. The type wraps the engine's dynamic
/// context so the engine can evolve; it must not be kept after the call.
/// </summary>
public sealed class ExtensionContext
{
    private readonly DynamicContext _context;

    internal ExtensionContext(DynamicContext context, QName functionName, IServiceProvider? services)
    {
        _context = context; FunctionName = functionName; Services = services;
    }

    /// <summary>The context item; throws XPDY0002 when it is absent.</summary>
    public IItem ContextItem => _context.ContextItem ?? throw new XPathException("XPDY0002", "The context item is absent");
    /// <summary>True when a context item exists.</summary>
    public bool HasContextItem => _context.ContextItem != null;
    /// <summary>The context position; throws XPDY0002 when the context item is absent.</summary>
    public int Position => _context.ContextItem != null ? _context.Position : throw new XPathException("XPDY0002", "The context item is absent");
    /// <summary>The context size; throws XPDY0002 when the context item is absent.</summary>
    public int Size => _context.ContextItem != null ? _context.Size : throw new XPathException("XPDY0002", "The context item is absent");
    /// <summary>The static base URI, or null.</summary>
    public string? StaticBaseUri => _context.Static.BaseUri;
    /// <summary>The current date and time (stable during one evaluation).</summary>
    public DateTimeOffset CurrentDateTime => _context.CurrentDateTime;
    /// <summary>The implicit timezone in minutes from UTC.</summary>
    public int ImplicitTimezoneMinutes => _context.ImplicitTimezoneMinutes;
    /// <summary>The service provider of the function set (the per-transformation provider is added by the XSLT integration), or null.</summary>
    public IServiceProvider? Services { get; }
    /// <summary>The expanded name of the function being called.</summary>
    public QName FunctionName { get; }
}
