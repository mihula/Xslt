using System.Text;
using Xslt.Schema.Components;
using Xslt.Schema.SimpleTypes;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.Validation;

/// <summary>
/// Identity constraints (XSD Part 1, 3.11.4) and the ID/IDREF/ENTITY document-level checks (cvc-id, XSD Part 2, 3.3.11), evaluated incrementally on the event stream of
/// <see cref="IIdentityConstraintTracker"/>. Scope: an element whose declaration owns constraints opens a frame with one table per constraint; every element below it
/// that matches a selector becomes a selection whose fields collect values (attribute fields when the attribute is reported, element fields when the element ends);
/// a closing selection adds its key sequence to the frame's table (unique/key duplicates are reported there), a closing frame checks its key references.
/// A keyref whose referenced constraint is owned by an enclosing element is checked when that element closes.
/// </summary>
internal sealed class IdentityConstraintTracker : IIdentityConstraintTracker
{
    private const string XsdNs = "http://www.w3.org/2001/XMLSchema";

    private readonly Func<string, bool>? _isUnparsedEntity;
    private readonly Dictionary<XsdIdentityConstraint, Compiled?> _compiled = [];
    private readonly List<QName> _stack = [];
    private readonly List<Frame> _frames = [];
    private readonly List<Selection> _selections = [];
    private readonly List<(Selection Selection, int Field, int Depth)> _pendingElementFields = [];
    private readonly HashSet<string> _ids = new(StringComparer.Ordinal);
    private readonly List<string> _idRefs = [];

    /// <param name="isUnparsedEntity">Answers whether an unparsed entity of that name is declared; null disables the ENTITY/ENTITIES check.</param>
    public IdentityConstraintTracker(Func<string, bool>? isUnparsedEntity = null) => _isUnparsedEntity = isUnparsedEntity;

    // ------------------------------------------------------------------ compiled constraints

    private sealed class Compiled(IdentityPath selector, IdentityPath[] fields)
    {
        public IdentityPath Selector { get; } = selector;
        public IdentityPath[] Fields { get; } = fields;
    }

    private Compiled? Compile(XsdIdentityConstraint c)
    {
        if (_compiled.TryGetValue(c, out var done)) return done;
        Compiled? result = null;
        var sel = IdentityPath.TryParse(c.Selector, c.Namespaces, false, out var err);
        if (sel == null) (_pending ??= []).Add(Bad(c, c.Selector, err));
        else
        {
            var fields = new List<IdentityPath>();
            foreach (var f in c.Fields)
            {
                var p = IdentityPath.TryParse(f, c.Namespaces, true, out err);
                if (p == null) { (_pending ??= []).Add(Bad(c, f, err)); fields = null; break; }
                fields.Add(p);
            }
            if (fields != null) result = new Compiled(sel, [.. fields]);
        }
        _compiled[c] = result;
        return result;
    }

    private static IdentityError Bad(XsdIdentityConstraint c, string xpath, string why) =>
        new("src-identity-constraint.xpath", SchemaErrors.Format("src-identity-constraint.xpath", c.Name, xpath, why), c.Name);

    // ------------------------------------------------------------------ state

    private sealed class Table
    {
        public readonly List<IAtomicValue[][]> Rows = [];
        private readonly Dictionary<string, List<IAtomicValue[][]>> _buckets = [];

        public bool Contains(IAtomicValue[][] key)
        {
            if (!_buckets.TryGetValue(Bucket(key), out var list)) return false;
            foreach (var k in list) if (Same(k, key)) return true;
            return false;
        }

        public void Add(IAtomicValue[][] key)
        {
            Rows.Add(key);
            if (!_buckets.TryGetValue(Bucket(key), out var list)) _buckets[Bucket(key)] = list = [];
            list.Add(key);
        }
    }

    private sealed class Frame(int depth, XsdElementDecl decl)
    {
        public readonly int Depth = depth;
        public readonly XsdElementDecl Decl = decl;
        public readonly Dictionary<XsdIdentityConstraint, Table> Tables = [];
        /// <summary>Key sequences of keyrefs declared on descendants whose referenced constraint is owned by this frame.</summary>
        public readonly List<(XsdIdentityConstraint KeyRef, List<IAtomicValue[][]> Rows)> Deferred = [];
    }

    private sealed class Selection(Frame frame, XsdIdentityConstraint constraint, Compiled compiled, int depth)
    {
        public readonly Frame Frame = frame;
        public readonly XsdIdentityConstraint Constraint = constraint;
        public readonly Compiled Compiled = compiled;
        public readonly int Depth = depth;
        public readonly IAtomicValue[]?[] Values = new IAtomicValue[]?[compiled.Fields.Length];
        public readonly int[] Matches = new int[compiled.Fields.Length];
        public readonly bool[] Failed = new bool[compiled.Fields.Length];
    }

    // ------------------------------------------------------------------ events

    public void StartElement(QName name, XsdElementDecl? declaration)
    {
        _stack.Add(name);
        int depth = _stack.Count - 1;
        if (declaration is { IdentityConstraints.Count: > 0 })
        {
            var frame = new Frame(depth, declaration);
            foreach (var c in declaration.IdentityConstraints) frame.Tables[c] = new Table();
            _frames.Add(frame);
        }
        // New selections: every open frame, every constraint whose selector matches this element.
        foreach (var f in _frames)
            foreach (var c in f.Decl.IdentityConstraints)
            {
                if (Compile(c) is { } comp && comp.Selector.MatchesElement(_stack, f.Depth + 1, depth + 1))
                    _selections.Add(new Selection(f, c, comp, depth));
            }
        // Element fields of every open selection (the new ones included): the value arrives with EndElement.
        foreach (var s in _selections)
            for (int j = 0; j < s.Compiled.Fields.Length; j++)
            {
                var p = s.Compiled.Fields[j];
                if (p.HasElementAlternatives && p.MatchesElement(_stack, s.Depth + 1, depth + 1))
                {
                    if (++s.Matches[j] > 1 && !s.Failed[j]) { s.Failed[j] = true; (_pending ??= []).Add(MultipleMatch(s.Constraint, j)); }
                    _pendingElementFields.Add((s, j, depth));
                }
            }
    }

    private List<IdentityError>? _pending;

    private static IdentityError MultipleMatch(XsdIdentityConstraint c, int field) =>
        new("cvc-identity-constraint.3", SchemaErrors.Format("cvc-identity-constraint.3", c.Name, $"field {field + 1} matches more than one node"), c.Name);

    public IdentityResult Attribute(QName name, string value, ISchemaType? type)
    {
        List<IdentityError>? errors = TakePending();
        int depth = _stack.Count - 1;
        foreach (var s in _selections)
            for (int j = 0; j < s.Compiled.Fields.Length; j++)
            {
                var p = s.Compiled.Fields[j];
                if (!p.HasAttributeAlternatives || !p.MatchesAttribute(_stack, s.Depth + 1, depth + 1, name)) continue;
                if (++s.Matches[j] > 1)
                {
                    if (!s.Failed[j]) { s.Failed[j] = true; (errors ??= []).Add(MultipleMatch(s.Constraint, j)); }
                    continue;
                }
                s.Values[j] = TypedValue(value, type);
            }
        var kind = Classify(type);
        if (kind != IdentityIdKind.None) CheckIdValue(kind, value, type, ref errors);
        return Result(kind, errors);
    }

    public IdentityResult EndElement(string? simpleContent, ISchemaType? simpleType, bool nilled)
    {
        List<IdentityError>? errors = TakePending();
        int depth = _stack.Count - 1;
        // a. element field values
        for (int i = _pendingElementFields.Count - 1; i >= 0 && _pendingElementFields[i].Depth == depth; i--)
        {
            var (s, j, _) = _pendingElementFields[i];
            _pendingElementFields.RemoveAt(i);
            if (s.Failed[j] || nilled) continue;
            if (simpleContent == null)
            {
                s.Failed[j] = true;
                (errors ??= []).Add(new IdentityError("cvc-identity-constraint.3",
                    SchemaErrors.Format("cvc-identity-constraint.3", s.Constraint.Name, $"field {j + 1} selects an element without simple content"), s.Constraint.Name));
                continue;
            }
            s.Values[j] = TypedValue(simpleContent, simpleType);
        }
        // b. the element as an ID / IDREF / ENTITY
        var kind = IdentityIdKind.None;
        if (!nilled && simpleContent != null && simpleType != null)
        {
            kind = Classify(simpleType);
            if (kind != IdentityIdKind.None) CheckIdValue(kind, simpleContent, simpleType, ref errors);
        }
        // c. selections rooted here
        for (int i = _selections.Count - 1; i >= 0; i--)
        {
            var s = _selections[i];
            if (s.Depth != depth) continue;
            _selections.RemoveAt(i);
            Finish(s, ref errors);
        }
        // d. the frame rooted here
        if (_frames.Count > 0 && _frames[^1].Depth == depth)
        {
            CloseFrame(_frames[^1], ref errors);
            _frames.RemoveAt(_frames.Count - 1);
        }
        _stack.RemoveAt(_stack.Count - 1);
        return Result(kind, errors);
    }

    public IReadOnlyList<IdentityError> EndDocument()
    {
        var errors = new List<IdentityError>();
        if (_pending != null) { errors.AddRange(_pending); _pending = null; }
        foreach (var r in _idRefs)
            if (!_ids.Contains(r)) errors.Add(new IdentityError("cvc-id.1", SchemaErrors.Format("cvc-id.1", r)));
        Reset();
        return errors;
    }

    private void Reset()
    {
        _stack.Clear(); _frames.Clear(); _selections.Clear(); _pendingElementFields.Clear(); _pending = null; _ids.Clear(); _idRefs.Clear();
    }

    // ------------------------------------------------------------------ selections and frames

    private void Finish(Selection s, ref List<IdentityError>? errors)
    {
        var c = s.Constraint;
        var table = s.Frame.Tables[c];
        int missing = Array.FindIndex(s.Values, v => v == null);
        if (missing >= 0)
        {
            // a field without value: not in the qualified node set; for a key that is an error (4.2.1) unless the field already failed (cvc 3)
            if (c.Category == IdentityConstraintCategory.Key && !s.Failed[missing])
                (errors ??= []).Add(new IdentityError("cvc-identity-constraint.4.2.1", SchemaErrors.Format("cvc-identity-constraint.4.2.1", c.Name, missing + 1), c.Name));
            return;
        }
        var key = s.Values!;
        var row = new IAtomicValue[key.Length][];
        for (int i = 0; i < key.Length; i++) row[i] = key[i]!;
        switch (c.Category)
        {
            case IdentityConstraintCategory.Unique:
            case IdentityConstraintCategory.Key:
                if (table.Contains(row))
                {
                    string code = c.Category == IdentityConstraintCategory.Unique ? "cvc-identity-constraint.4.1" : "cvc-identity-constraint.4.2.2";
                    (errors ??= []).Add(new IdentityError(code, SchemaErrors.Format(code, c.Name), c.Name));
                }
                else table.Add(row);
                break;
            default:
                table.Rows.Add(row);
                break;
        }
    }

    private void CloseFrame(Frame f, ref List<IdentityError>? errors)
    {
        foreach (var c in f.Decl.IdentityConstraints)
        {
            if (c.Category != IdentityConstraintCategory.KeyRef || c.Refer == null) continue;
            var rows = f.Tables[c].Rows;
            if (rows.Count == 0) continue;
            if (f.Decl.IdentityConstraints.Contains(c.Refer)) CheckKeyRef(c, rows, f.Tables[c.Refer], ref errors);
            else
            {
                // the referenced key is declared on an enclosing element: check when that element closes
                Frame? owner = null;
                for (int i = _frames.Count - 2; i >= 0; i--) if (_frames[i].Decl.IdentityConstraints.Contains(c.Refer)) { owner = _frames[i]; break; }
                owner?.Deferred.Add((c, rows));
            }
        }
        foreach (var (kr, rows) in f.Deferred) CheckKeyRef(kr, rows, f.Tables[kr.Refer!], ref errors);
    }

    private static void CheckKeyRef(XsdIdentityConstraint keyRef, List<IAtomicValue[][]> rows, Table referenced, ref List<IdentityError>? errors)
    {
        foreach (var row in rows)
            if (!referenced.Contains(row))
                (errors ??= []).Add(new IdentityError("cvc-identity-constraint.4.3", SchemaErrors.Format("cvc-identity-constraint.4.3", keyRef.Name), keyRef.Name));
    }

    // ------------------------------------------------------------------ values

    private static IAtomicValue[] TypedValue(string lexical, ISchemaType? type)
    {
        if (type is { Kind: SchemaTypeKind.Simple })
        {
            var r = XsdSimpleTypes.Validate(type, lexical);
            if (r.IsValid && r.Values.Count > 0) return [.. r.Values];
        }
        return [new XsString(lexical)];
    }

    private static bool Same(IAtomicValue[][] a, IAtomicValue[][] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i].Length != b[i].Length) return false;
            for (int k = 0; k < a[i].Length; k++) if (!ValueSpace.AreEqual(a[i][k], b[i][k])) return false;
        }
        return true;
    }

    /// <summary>Hash bucket of a key sequence: canonical forms where the canonical form decides equality, the primitive type alone where it does not (temporal, duration, binary).</summary>
    private static string Bucket(IAtomicValue[][] key)
    {
        var sb = new StringBuilder();
        foreach (var field in key)
        {
            foreach (var v0 in field)
            {
                var v = XsAnnotated.Unwrap(v0);
                var prim = ValueSpace.Primitive(v.Type);
                sb.Append((int)prim).Append(':');
                switch (prim)
                {
                    case XsType.Duration or XsType.HexBinary or XsType.Base64Binary or XsType.QName: break;
                    default:
                        if (v is XsTemporal or XsDate) break;
                        sb.Append(ValueSpace.Canonical(v));
                        break;
                }
                sb.Append('\u0001');
            }
            sb.Append('\u0002');
        }
        return sb.ToString();
    }

    // ------------------------------------------------------------------ ID / IDREF / ENTITY

    internal static IdentityIdKind Classify(ISchemaType? type)
    {
        for (var t = type; t != null; t = t.BaseType)
        {
            if (t.ItemType is { } item) return Classify(item);
            if (t.Name.Namespace == XsdNs)
                switch (t.Name.Local)
                {
                    case "ID": return IdentityIdKind.Id;
                    case "IDREF" or "IDREFS": return IdentityIdKind.IdRef;
                    case "ENTITY" or "ENTITIES": return IdentityIdKind.Entity;
                }
        }
        return IdentityIdKind.None;
    }

    private void CheckIdValue(IdentityIdKind kind, string value, ISchemaType? type, ref List<IdentityError>? errors)
    {
        // a union is classified by the member type that accepted the value
        if (type is { Variety: SimpleTypeVariety.Union })
        {
            kind = IdentityIdKind.None;
            if (XsdSimpleTypes.Validate(type, value) is { IsValid: true, MemberType: { } member }) kind = Classify(member);
            if (kind == IdentityIdKind.None) return;
        }
        switch (kind)
        {
            case IdentityIdKind.Id:
                string id = Collapse(value);
                if (!_ids.Add(id)) (errors ??= []).Add(new IdentityError("cvc-id.2", SchemaErrors.Format("cvc-id.2", id)));
                break;
            case IdentityIdKind.IdRef:
                foreach (var t in value.Split([' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries)) _idRefs.Add(t);
                break;
            case IdentityIdKind.Entity when _isUnparsedEntity != null:
                foreach (var t in value.Split([' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries))
                    if (!_isUnparsedEntity(t)) (errors ??= []).Add(new IdentityError("cvc-entity.declared", SchemaErrors.Format("cvc-entity.declared", t)));
                break;
        }
    }

    private static string Collapse(string s) => string.Join(' ', s.Split([' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries));

    private List<IdentityError>? TakePending()
    {
        var p = _pending;
        _pending = null;
        return p;
    }

    private static IdentityResult Result(IdentityIdKind kind, List<IdentityError>? errors) =>
        kind == IdentityIdKind.None && errors == null ? IdentityResult.None : new IdentityResult(kind, errors ?? []);
}
