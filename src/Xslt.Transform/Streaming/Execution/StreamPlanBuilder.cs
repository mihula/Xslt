using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Instructions;
using Xslt.Transform.Runtime;
using Xslt.Transform.Streaming.Analysis;
using Xslt.XPath.Ast;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm.Streaming;
using Path = Xslt.XPath.Ast.Path;

namespace Xslt.Transform.Streaming.Execution;

/// <summary>
/// Recognises, on the compiled instructions of one <c>xsl:source-document</c>, the two shapes of docs/streaming-execution.md that the
/// executor runs: grounded-consuming <c>value-of</c>/<c>copy-of</c> over a path the cursor can drive (shape 1) and <c>for-each</c> over a
/// striding path whose body runs per window (shape 2). The builder is deliberately stricter than the analysis: whatever it does not
/// list is refused with a reason, and a refused instruction runs in memory exactly as before.
/// </summary>
internal static class StreamPlanBuilder
{
    private static readonly string[] AllowedAttributes = ["href", "streamable", "version", "use-when"];
    private static readonly string[] Aggregates = ["count", "exists", "empty", "sum", "avg", "min", "max"];

    /// <summary>Builds the plan, or returns null and the refusal <paramref name="reason"/>.</summary>
    public static StreamPlan? Build(XElement sd, StylesheetModel model, out string reason)
    {
        reason = "";
        if (sd.Name != XsltNs.Xsl + "source-document") return Refuse(out reason, "not-source-document");
        if (!(sd.Attribute("streamable")?.Value.Trim() is "yes" or "true" or "1")) return Refuse(out reason, "not-declared-streamable");
        var status = model.Streamability.Get(sd);
        if (status != StreamabilityStatus.Accepted) return Refuse(out reason, status == StreamabilityStatus.Rejected ? "analysis-rejected" : "analysis-not-analysed");
        if (model.Whitespace is { StripsEverywhere: false }) return Refuse(out reason, "strip-space-rules");
        foreach (var a in sd.Attributes())
        {
            if (a.IsNamespaceDeclaration) continue;
            if (a.Name.Namespace == XNamespace.None && Array.IndexOf(AllowedAttributes, a.Name.LocalName) >= 0) continue;
            if (a.Name.LocalName is "use-accumulators" && a.Value.Trim().Length == 0) continue;
            if (a.Name.LocalName is "expand-text" && a.Value.Trim() is "no" or "false" or "0") continue;
            return Refuse(out reason, "source-document-attribute:" + a.Name.LocalName);
        }
        var items = new Dictionary<Instruction, PlanItem>(ReferenceEqualityComparer.Instance);
        string? why = Walk(sd, items);
        if (why != null) return Refuse(out reason, why);
        if (items.Count == 0) return Refuse(out reason, "nothing-to-stream");
        return new StreamPlan(items) { StripWhitespace = model.Whitespace != null };
    }

    private static StreamPlan? Refuse(out string reason, string why) { reason = why; return null; }

    /// <summary>Walks the content of the body: literal result elements and text stay, value-of/copy-of/for-each are recognised, everything else is refused.</summary>
    private static string? Walk(XElement parent, Dictionary<Instruction, PlanItem> items)
    {
        foreach (var node in parent.Nodes())
        {
            if (node is XText t)
            {
                if (t.Value.Contains('{') || t.Value.Contains('}')) return "text-value-template";
                continue;
            }
            if (node is not XElement e) continue;
            if (e.Name.Namespace == XsltNs.Xsl)
            {
                switch (e.Name.LocalName)
                {
                    case "text":
                        if (e.Value.Contains('{') || e.Value.Contains('}')) return "text-value-template";
                        break;
                    case "value-of": { var why = ValueOf(e, items); if (why != null) return why; break; }
                    case "copy-of": { var why = CopyOf(e, items); if (why != null) return why; break; }
                    case "for-each": { var why = ForEach(e, items); if (why != null) return why; break; }
                    default: return "instruction:xsl:" + e.Name.LocalName;
                }
                continue;
            }
            // A literal result element: constant name and attributes only (nothing may read the context item), content recursively.
            foreach (var a in e.Attributes())
            {
                if (a.IsNamespaceDeclaration) continue;
                if (a.Name.Namespace == XsltNs.Xsl) return "literal-result-xsl-attribute";
                if (a.Value.Contains('{') || a.Value.Contains('}')) return "literal-result-avt";
            }
            var inner = Walk(e, items);
            if (inner != null) return inner;
        }
        return null;
    }

    private static string? ValueOf(XElement e, Dictionary<Instruction, PlanItem> items)
    {
        if (StreamLinks.Find(e) is not ValueOfInstruction vo) return "not-linked";
        if (vo.Select == null || vo.HasSeparatorOrBody) return "value-of-form";
        switch (vo.Select.Ast)
        {
            case Path p:
                if (!Drivable(p, out var why)) return why;
                if (!Peers(p)) return "select-not-peers";
                items[vo] = new PlanItem(PlanKind.ValueOfPath, p);
                return null;
            case FunctionCall { Name.Namespace: FunctionLibrary.FnNamespace, Args: [Path arg] } call when Array.IndexOf(Aggregates, call.Name.Local) >= 0:
                if (!Drivable(arg, out why)) return why;
                // count/exists/empty only count nodes; the others read each value, which needs peers (nested elements would be read twice or skipped).
                if (call.Name.Local is not ("count" or "exists" or "empty") && !Peers(arg)) return "select-not-peers";
                items[vo] = new PlanItem(PlanKind.ValueOfAggregate, arg, call.Name.Local);
                return null;
            default:
                return "value-of-expression";
        }
    }

    private static string? CopyOf(XElement e, Dictionary<Instruction, PlanItem> items)
    {
        if (StreamLinks.Find(e) is not CopyOfInstruction co) return "not-linked";
        if (co.CopiesAccumulators) return "copy-accumulators";
        if (e.Attribute("type") != null || e.Attribute("validation") != null) return "copy-of-validation";
        if (co.Select.Ast is not Path p) return "copy-of-expression";
        if (!Drivable(p, out var why)) return why;
        if (!ChildElements(p)) return "copy-of-not-child-elements";
        items[co] = new PlanItem(PlanKind.CopyOf, p);
        return null;
    }

    private static string? ForEach(XElement e, Dictionary<Instruction, PlanItem> items)
    {
        if (StreamLinks.Find(e) is not ForEachInstruction fe) return "not-linked";
        if (fe.HasSorter) return "for-each-sort";
        if (fe.Select.Ast is not Path p) return "for-each-expression";
        if (!Drivable(p, out var why)) return why;
        if (!ChildElements(p)) return "for-each-select-not-striding";
        return WindowBody.Scan(e) ?? Add(items, fe, new PlanItem(PlanKind.ForEach, p));
    }

    private static string? Add(Dictionary<Instruction, PlanItem> items, Instruction i, PlanItem item) { items[i] = item; return null; }

    // ------------------------------------------------------------------ paths

    private static bool Drivable(Path p, out string reason)
    {
        reason = "";
        if (p.Steps.Length == 0) { reason = "empty-path"; return false; }
        if (!StreamSelect.CanDrive(p, out var why)) { reason = "cursor-cannot-drive"; _ = why; return false; }
        return true;
    }

    /// <summary>Every step is a child step with an element name test: the selected nodes are peers (none contains another) and are elements.</summary>
    private static bool ChildElements(Path p)
    {
        foreach (var ps in p.Steps)
        {
            if (ps.AxisStep is not { } s || s.Axis != Axis.Child) return false;
            if (s.Test.Kind is not (NodeTestKind.Name or NodeTestKind.Wildcard or NodeTestKind.NsWildcard or NodeTestKind.PrefixWildcard)) return false;
        }
        return true;
    }

    /// <summary>The selection holds peers whose string value can be read once: child elements, or attributes (which never nest).</summary>
    private static bool Peers(Path p)
    {
        if (ChildElements(p)) return true;
        var last = p.Steps[^1].AxisStep;
        return last is { Axis: Axis.Attribute, Test.Kind: NodeTestKind.Name or NodeTestKind.Wildcard or NodeTestKind.NsWildcard or NodeTestKind.PrefixWildcard };
    }
}

/// <summary>
/// The textual guard for the body of a streamed <c>for-each</c>: the body runs on a window (the selected element, its subtree and a skeleton of
/// its ancestors), so whatever depends on the rest of the document, on node identity across windows or on code the builder cannot see
/// (templates, stylesheet functions) is refused. Deliberately conservative: a false refusal only costs the streamed run.
/// </summary>
internal static partial class WindowBody
{
    private static readonly string[] RefusedInstructions =
        ["apply-templates", "call-template", "next-match", "apply-imports", "number", "result-document", "evaluate", "stream", "source-document", "fork", "merge"];

    [GeneratedRegex(@"\blast\s*\(|preceding|following|generate-id|\sis\s|<<|>>|\broot\s*\(|Q\{|\b(id|idref|key|element-with-id|unparsed-entity-uri|unparsed-entity-public-id|base-uri|document-uri|static-base-uri|resolve-uri|accumulator-before|accumulator-after|current-group|current-grouping-key|current-merge-group|current-merge-key|snapshot|path|function-lookup|transform|stream)\s*\(", RegexOptions.CultureInvariant)]
    private static partial Regex Forbidden();

    // an unrecognised prefix before ( is a stylesheet function; a '/' that starts an expression or follows an operator is a rooted path
    [GeneratedRegex(@"(?<![\w.-])(?!(?:fn|xs|math|map|array)\b)[A-Za-z_][\w.-]*:[A-Za-z_][\w.-]*\s*\(|(^|[\s(,\[=<>!|+])/", RegexOptions.CultureInvariant)]
    private static partial Regex UserCallOrRootedPath();

    /// <summary>Null when the body is acceptable, else the refusal reason.</summary>
    public static string? Scan(XElement forEach)
    {
        foreach (var d in forEach.DescendantsAndSelf())
        {
            if (d.Name.Namespace == XsltNs.Xsl && d != forEach && Array.IndexOf(RefusedInstructions, d.Name.LocalName) >= 0) return "window-body:xsl:" + d.Name.LocalName;
            foreach (var a in d.Attributes())
            {
                if (a.IsNamespaceDeclaration) continue;
                if (d == forEach && a.Name.LocalName == "select") continue;   // evaluated from the document node by the cursor (checked as a path)
                if (a.Name.LocalName is "copy-accumulators" or "use-accumulators") return "window-body:accumulators";
                if (Forbidden().IsMatch(a.Value)) return "window-body:" + Forbidden().Match(a.Value).Value.Trim();
                if (UserCallOrRootedPath().IsMatch(a.Value)) return "window-body:user-function-or-rooted-path";
            }
            foreach (var t in d.Nodes().OfType<XText>())
            {
                if (!t.Value.Contains('{')) continue;
                if (Forbidden().IsMatch(t.Value)) return "window-body:" + Forbidden().Match(t.Value).Value.Trim();
                if (UserCallOrRootedPath().IsMatch(t.Value)) return "window-body:user-function-or-rooted-path";
            }
        }
        return null;
    }
}
