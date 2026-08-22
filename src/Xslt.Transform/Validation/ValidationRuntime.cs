using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Validation;

/// <summary>
/// SC9: run-time validation of constructed nodes (XSLT 3.0 section 24.4): shape checks, budget tick, delivery of validated nodes with their
/// annotations to a sink. The validator itself is reached through <see cref="SchemaBridge"/> only, so nothing here loads <c>Xslt.Schema</c>
/// before a validating instruction runs.
/// </summary>
internal static class ValidationRuntime
{
    private const string XsNamespace = "http://www.w3.org/2001/XMLSchema";

    /// <summary>Validates a constructed element (the root of its own tree) and returns the annotated copy.</summary>
    public static XdmNode ValidateElement(ExecContext ctx, XdmNode element, ValidationSpec spec)
    {
        ctx.Run.Budget?.Tick();
        return SchemaBridge.ValidateElement(ctx.Run.Model.SchemaSet, element, spec.Kind, spec.Type);
    }

    /// <summary>
    /// Validates a document node: exactly one element child, no text children (XTTE1550), then the element as in <see cref="ValidateElement"/> plus the
    /// document-level constraints (ID/IDREF, identity constraints: XTTE1555). Returns the annotated document node.
    /// </summary>
    public static XdmNode ValidateDocument(ExecContext ctx, XdmNode document, ValidationSpec spec, bool resultDocument = false)
    {
        CheckDocumentShape(document);
        ctx.Run.Budget?.Tick();
        return SchemaBridge.ValidateDocument(ctx.Run.Model.SchemaSet, document, spec.Kind, spec.Type, resultDocument);
    }

    /// <summary>XTTE1550: the children of a document node being validated must be exactly one element, no text nodes, and any number of comments and processing instructions.</summary>
    public static void CheckDocumentShape(XdmNode document)
    {
        int elements = 0;
        foreach (var c in document.Children)
        {
            if (c.Kind == NodeKind.Element) elements++;
            else if (c.Kind == NodeKind.Text) throw new XsltDynamicException("XTTE1550", "A document node being validated has a text node child");
        }
        if (elements != 1) throw new XsltDynamicException("XTTE1550", $"A document node being validated must have exactly one element child, not {elements}");
    }

    /// <summary>Validates one attribute (xsl:attribute, xsl:copy, xsl:copy-of); returns the type annotation, or null when nothing was assessed (lax without a declaration).</summary>
    public static ISchemaType? ValidateAttribute(ExecContext ctx, QName name, string value, ValidationSpec spec)
    {
        ctx.Run.Budget?.Tick();
        return SchemaBridge.ValidateAttribute(ctx.Run.Model.SchemaSet, name, value, spec.Kind, spec.Type);
    }

    /// <summary>Delivers a validated (annotated) element or document node to a sink: events with the annotations (a sink that keeps none just builds the nodes).</summary>
    public static void Deliver(IResultSink output, XdmNode validated)
    {
        if (output is SequenceSink seq && validated.Kind == NodeKind.Element) seq.LastCompleted = null;
        NodeCopier.Copy(output, validated, true, preserve: true);
    }

    /// <summary>True when a value of the type depends on the namespace context: derived from xs:QName or xs:NOTATION, or a list or union of such (XTTE0950, XTTE1545).</summary>
    public static bool IsNamespaceSensitive(ISchemaType? type, int depth = 0)
    {
        if (type == null || depth > 16) return false;
        for (var t = type; t != null; t = t.BaseType)
        {
            if (t.Name.Namespace == XsNamespace && t.Name.Local is "QName" or "NOTATION") return true;
            if (t.ItemType != null && IsNamespaceSensitive(t.ItemType, depth + 1)) return true;
            foreach (var m in t.MemberTypes) if (IsNamespaceSensitive(m, depth + 1)) return true;
            if (t.SimpleContentType is { } sc && !ReferenceEquals(sc, t) && IsNamespaceSensitive(sc, depth + 1)) return true;
        }
        return false;
    }
}
