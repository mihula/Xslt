using System.Buffers;
using System.Collections;
using System.Runtime.CompilerServices;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Xdm;

/// <summary>
/// High-performance value-type XDM sequence. Representation: empty (default), a single item, or a slice
/// (array + offset + length, length >= 2). Always flat. No allocation for 0 or 1 items; slicing is O(1) and shares the array.
/// </summary>
[CollectionBuilder(typeof(XdmSequence), nameof(Create))]
public readonly struct XdmSequence : ISequence, IEquatable<XdmSequence>
{
    void ISequence.Seal() { }
    private readonly IItem? _single;   // set only when exactly one item and _array == null
    private readonly IItem[]? _array;  // set only for slices with _length >= 2
    private readonly int _offset;
    private readonly int _length;

    /// <summary>The empty sequence (same as <c>default</c> and <c>[]</c>).</summary>
    public static XdmSequence Empty => default;

    private XdmSequence(IItem single) { _single = single; _array = null; _offset = 0; _length = 1; }

    private XdmSequence(IItem[] array, int offset, int length)
    {
        _single = null; _array = array; _offset = offset; _length = length;
    }

    /// <summary>Normalizing slice constructor: shrinks to the empty/single representation when possible.</summary>
    private static XdmSequence Slice(IItem[] array, int offset, int length) => length switch
    {
        0 => default,
        1 => new XdmSequence(array[offset]),
        _ => new XdmSequence(array, offset, length),
    };

    // ------------------------------------------------------------ factories

    /// <summary>A one-item sequence (no allocation).</summary>
    /// <param name="item">The item.</param>
    /// <returns>A sequence that holds <paramref name="item"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is <c>null</c>.</exception>
    public static XdmSequence Of(IItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new XdmSequence(item);
    }

    /// <summary>Copies the items into a new exact-size array (0/1 items do not allocate).</summary>
    /// <param name="items">The items to copy.</param>
    /// <returns>A sequence with the items in the same order.</returns>
    public static XdmSequence Create(ReadOnlySpan<IItem> items)
    {
        switch (items.Length)
        {
            case 0: return default;
            case 1: return new XdmSequence(items[0]);
            default: return new XdmSequence(items.ToArray(), 0, items.Length);
        }
    }

    /// <summary>Wraps (does not copy) the array; the caller must not mutate it afterwards.</summary>
    /// <param name="items">The array to wrap.</param>
    /// <returns>A sequence over the array.</returns>
    public static XdmSequence FromArray(IItem[] items) => Slice(items, 0, items.Length);

    /// <summary>Converts any <see cref="ISequence"/> (same as <see cref="XdmSequenceExtensions.ToXdm"/>).</summary>
    /// <param name="sequence">The sequence to convert.</param>
    /// <returns>The same items as an <see cref="XdmSequence"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sequence"/> is <c>null</c>.</exception>
    public static XdmSequence From(ISequence sequence)
    {
        ArgumentNullException.ThrowIfNull(sequence);
        return sequence.ToXdm();
    }

    /// <summary>C# forbids user-defined conversions from interfaces, so the implicit conversion is defined from
    /// <see cref="ItemBase"/> (all built-in items derive from it); for an <see cref="IItem"/> use <see cref="Of"/> or ToXdm().</summary>
    /// <param name="item">The item.</param>
    /// <returns>A one-item sequence.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is <c>null</c>.</exception>
    public static implicit operator XdmSequence(ItemBase item) => Of(item);

    // ------------------------------------------------------------ queries

    /// <summary>Number of items.</summary>
    public int Count => _array != null ? _length : _single != null ? 1 : 0;
    /// <summary>The backing array when this sequence spans all of it (a stable identity for caches), otherwise null.</summary>
    internal IItem[]? FullArray => _array != null && _offset == 0 && _length == _array.Length ? _array : null;
    /// <summary>True for the empty sequence.</summary>
    public bool IsEmpty => _array == null && _single == null;

    /// <summary>The item at the 0-based <paramref name="index"/>; throws <see cref="ArgumentOutOfRangeException"/> when out of range.</summary>
    public IItem this[int index]
    {
        get
        {
            if (_array != null)
            {
                if ((uint)index >= (uint)_length) throw new ArgumentOutOfRangeException(nameof(index));
                return _array[_offset + index];
            }
            if (index != 0 || _single == null) throw new ArgumentOutOfRangeException(nameof(index));
            return _single;
        }
    }

    /// <summary>First item; throws on an empty sequence.</summary>
    public IItem First => IsEmpty ? throw new InvalidOperationException("Sequence is empty") : this[0];

    /// <summary>Gets the first item; returns false when the sequence is empty.</summary>
    /// <param name="item">Receives the first item; <c>null</c> when the sequence is empty.</param>
    /// <returns><c>true</c> when the sequence is not empty.</returns>
    public bool TryGetFirst(out IItem item)
    {
        if (IsEmpty) { item = null!; return false; }
        item = this[0];
        return true;
    }

    /// <summary>True when the sequence holds exactly one item.</summary>
    /// <param name="item">Receives the item; <c>null</c> unless the sequence holds exactly one item.</param>
    /// <returns><c>true</c> when the sequence holds exactly one item.</returns>
    public bool TryGetSingle(out IItem item)
    {
        if (Count == 1) { item = this[0]; return true; }
        item = null!;
        return false;
    }

    /// <summary>The first item, or null for the empty sequence.</summary>
    public IItem? FirstOrDefault() => IsEmpty ? null : this[0];

    /// <summary>The only item; throws <see cref="InvalidOperationException"/> unless the sequence holds exactly one item.</summary>
    public IItem Single() => Count == 1 ? this[0] : throw new InvalidOperationException($"The sequence holds {Count} items, not exactly one");

    /// <summary>The string value of the only item (<c>Single().StringValue</c>); throws <see cref="InvalidOperationException"/> unless the sequence holds exactly one item.</summary>
    public string SingleString() => Single().StringValue;

    /// <summary>The string values of the items joined with <paramref name="separator"/> (default one space); empty for the empty sequence. Not the XPath <c>fn:string</c>.</summary>
    /// <param name="separator">The text between the string values.</param>
    /// <returns>The joined string values.</returns>
    public string ToStringValue(string separator = " ")
    {
        int n = Count;
        if (n == 0) return "";
        if (n == 1) return this[0].StringValue;
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < n; i++) { if (i > 0) sb.Append(separator); sb.Append(this[i].StringValue); }
        return sb.ToString();
    }

    // ------------------------------------------------------------ operations

    /// <summary>O(1) slice sharing the backing array. Out-of-range requests are clamped.</summary>
    /// <param name="start">The 0-based index of the first item; a negative value shortens the length by its amount and starts at 0.</param>
    /// <param name="length">The number of items.</param>
    /// <returns>The items in range, or the empty sequence.</returns>
    public XdmSequence Subsequence(int start, int length)
    {
        int n = Count;
        if (start < 0) { length += start; start = 0; }
        if (start >= n || length <= 0) return default;
        if (length > n - start) length = n - start;
        if (start == 0 && length == n) return this;
        return Slice(_array!, _offset + start, length); // a single item always hits the full-range case above
    }

    /// <summary>The items from the 0-based <paramref name="start"/> to the end.</summary>
    /// <param name="start">The 0-based index of the first item.</param>
    /// <returns>The items from <paramref name="start"/> to the end, or the empty sequence.</returns>
    public XdmSequence Subsequence(int start) => Subsequence(start, Count - start);

    /// <summary>Flat concatenation. Returns an operand unchanged when the other is empty; otherwise allocates one exact-size array.</summary>
    /// <param name="other">The sequence to append.</param>
    /// <returns>The items of this sequence followed by those of <paramref name="other"/>.</returns>
    public XdmSequence Concat(XdmSequence other)
    {
        if (other.IsEmpty) return this;
        if (IsEmpty) return other;
        int a = Count, b = other.Count;
        var arr = new IItem[a + b];
        CopyTo(arr, 0);
        other.CopyTo(arr, a);
        return new XdmSequence(arr, 0, a + b);
    }

    /// <summary>The items of this sequence followed by those of <paramref name="other"/>.</summary>
    /// <param name="other">The sequence to append.</param>
    /// <returns>The items of this sequence followed by those of <paramref name="other"/>.</returns>
    public XdmSequence Concat(ISequence other) => Concat(other.ToXdm());

    /// <summary>Copies the items into the array starting at <paramref name="index"/>.</summary>
    /// <param name="destination">The array that receives the items.</param>
    /// <param name="index">The 0-based index in <paramref name="destination"/> of the first copied item.</param>
    public void CopyTo(IItem[] destination, int index)
    {
        if (_array != null) Array.Copy(_array, _offset, destination, index, _length);
        else if (_single != null) destination[index] = _single;
    }

    /// <summary>Copies the items into a new array.</summary>
    public IItem[] ToArray()
    {
        int n = Count;
        if (n == 0) return [];
        var arr = new IItem[n];
        CopyTo(arr, 0);
        return arr;
    }

    /// <summary>Converts to the classic ISequence representation (Seq.Empty / the item itself / ArraySequence).</summary>
    public ISequence ToSequence()
    {
        if (_array != null)
        {
            if (_offset == 0 && _length == _array.Length) return new ArraySequence(_array);
            return new ArraySequence(ToArray());
        }
        return _single ?? Seq.Empty;
    }

    // ------------------------------------------------------------ enumeration

    /// <summary>Returns the allocation-free enumerator of the items.</summary>
    public Enumerator GetEnumerator() => new(this);

    IEnumerator<IItem> IEnumerable<IItem>.GetEnumerator() => IsEmpty ? EmptyEnumerator.Instance : new BoxedEnumerator(this);
    IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable<IItem>)this).GetEnumerator();

    /// <summary>Allocation-free enumerator of an <see cref="XdmSequence"/>.</summary>
    public struct Enumerator
    {
        private readonly IItem? _single;
        private readonly IItem[]? _array;
        private int _pos;
        private readonly int _end;

        internal Enumerator(in XdmSequence s)
        {
            _single = s._single;
            _array = s._array;
            if (s._array != null) { _pos = s._offset - 1; _end = s._offset + s._length; }
            else { _pos = -1; _end = s._single != null ? 1 : 0; }
        }

        /// <summary>The current item.</summary>
        public readonly IItem Current => _array != null ? _array[_pos] : _single!;

        /// <summary>Advances to the next item; false at the end.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool MoveNext() => ++_pos < _end;
    }

    private sealed class BoxedEnumerator(XdmSequence s) : IEnumerator<IItem>
    {
        private Enumerator _e = s.GetEnumerator();
        public IItem Current => _e.Current;
        object IEnumerator.Current => _e.Current;
        public bool MoveNext() => _e.MoveNext();
        public void Reset() => _e = s.GetEnumerator();
        public void Dispose() { }
    }

    private sealed class EmptyEnumerator : IEnumerator<IItem>
    {
        public static readonly EmptyEnumerator Instance = new();
        public IItem Current => throw new InvalidOperationException();
        object IEnumerator.Current => throw new InvalidOperationException();
        public bool MoveNext() => false;
        public void Reset() { }
        public void Dispose() { }
    }

    // ------------------------------------------------------------ equality (item-wise reference equality)

    /// <summary>True when both sequences are the same value (same array and range, or the same single item).</summary>
    /// <param name="other">The sequence to compare with.</param>
    /// <returns><c>true</c> when both have the same number of items and every pair is the same item instance.</returns>
    public bool Equals(XdmSequence other)
    {
        int n = Count;
        if (n != other.Count) return false;
        for (int i = 0; i < n; i++)
            if (!ReferenceEquals(this[i], other[i])) return false;
        return true;
    }

    /// <summary>True when <paramref name="obj"/> is an <see cref="XdmSequence"/> equal to this one (see <see cref="Equals(XdmSequence)"/>).</summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><c>true</c> when the objects are equal.</returns>
    public override bool Equals(object? obj) => obj is XdmSequence o && Equals(o);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var h = new HashCode();
        for (int i = 0, n = Count; i < n; i++) h.Add(RuntimeHelpers.GetHashCode(this[i]));
        return h.ToHashCode();
    }

    /// <summary>Equality as in <see cref="Equals(XdmSequence)"/>; it is not the XPath <c>=</c> comparison.</summary>
    /// <param name="a">The first sequence.</param>
    /// <param name="b">The second sequence.</param>
    /// <returns><c>true</c> when the sequences are equal.</returns>
    public static bool operator ==(XdmSequence a, XdmSequence b) => a.Equals(b);
    /// <summary>Negation of <c>==</c>.</summary>
    /// <param name="a">The first sequence.</param>
    /// <param name="b">The second sequence.</param>
    /// <returns><c>true</c> when the sequences are not equal.</returns>
    public static bool operator !=(XdmSequence a, XdmSequence b) => !a.Equals(b);

    // ------------------------------------------------------------ builder

    /// <summary>
    /// Mutable flattening builder. Use as a local (never copy it). Temporary growth uses ArrayPool&lt;IItem&gt;;
    /// <see cref="ToSequence"/> produces an exact-size array and returns the pooled buffer.
    /// </summary>
    public struct Builder
    {
        private IItem[]? _buf;     // rented
        private IItem? _single;    // used while _count == 1 and no buffer rented
        private int _count;

        /// <summary>The number of items added so far.</summary>
        public readonly int Count => _count;

        /// <summary>Appends one item.</summary>
        /// <param name="item">The item to append.</param>
        /// <exception cref="ArgumentNullException"><paramref name="item"/> is <c>null</c>.</exception>
        public void Add(IItem item)
        {
            ArgumentNullException.ThrowIfNull(item);
            if (_count == 0 && _buf == null) { _single = item; _count = 1; return; }
            Reserve(1);
            _buf![_count++] = item;
        }

        /// <summary>Appends all items of a sequence.</summary>
        /// <param name="s">The sequence whose items are appended.</param>
        public void AddRange(XdmSequence s)
        {
            int n = s.Count;
            if (n == 0) return;
            if (n == 1) { Add(s[0]); return; }
            Reserve(n);
            s.CopyTo(_buf!, _count);
            _count += n;
        }

        /// <summary>Adds an item (as a singleton) or flattens a sequence.</summary>
        /// <param name="s">The item or sequence to add.</param>
        public void Add(ISequence s)
        {
            switch (s)
            {
                case IItem item: Add(item); return;
                case XdmSequence x: AddRange(x); return;
                case ArraySequence a:
                    {
                        var arr = a.Items;
                        if (arr.Length == 0) return;
                        Reserve(arr.Length);
                        Array.Copy(arr, 0, _buf!, _count, arr.Length);
                        _count += arr.Length;
                        return;
                    }
                default:
                    foreach (var i in s) Add(i);
                    return;
            }
        }

        /// <summary>Appends all items of a span.</summary>
        /// <param name="items">The items to append.</param>
        public void AddRange(ReadOnlySpan<IItem> items)
        {
            foreach (var i in items) Add(i);
        }

        // Ensures a rented buffer with room for n more items (moving a pending single into it).
        private void Reserve(int n)
        {
            if (_buf == null)
            {
                _buf = ArrayPool<IItem>.Shared.Rent(Math.Max(8, _count + n));
                if (_count == 1) { _buf[0] = _single!; _single = null; }
                return;
            }
            if (_count + n > _buf.Length)
            {
                var nb = ArrayPool<IItem>.Shared.Rent(Math.Max(_count + n, _buf.Length * 2));
                Array.Copy(_buf, nb, _count);
                ArrayPool<IItem>.Shared.Return(_buf, clearArray: true);
                _buf = nb;
            }
        }

        /// <summary>Produces the sequence and resets the builder (releasing the pooled buffer).</summary>
        public XdmSequence ToSequence()
        {
            XdmSequence r;
            switch (_count)
            {
                case 0: r = default; break;
                case 1: r = new XdmSequence(_buf != null ? _buf[0] : _single!); break;
                default: r = new XdmSequence(_buf.AsSpan(0, _count).ToArray(), 0, _count); break;
            }
            Clear();
            return r;
        }

        /// <summary>Discards the content and returns any pooled buffer.</summary>
        public void Clear()
        {
            if (_buf != null) { ArrayPool<IItem>.Shared.Return(_buf, clearArray: true); _buf = null; }
            _single = null;
            _count = 0;
        }
    }
}

/// <summary>Conversions to <see cref="XdmSequence"/>.</summary>
public static class XdmSequenceExtensions
{
    /// <summary>Converts any ISequence to XdmSequence; cheap (no copy) for XdmSequence, items, ArraySequence and the empty sequence.</summary>
    public static XdmSequence ToXdm(this ISequence sequence)
    {
        switch (sequence)
        {
            case XdmSequence x: return x;
            case IItem item: return XdmSequence.Of(item);
            case ArraySequence a: return XdmSequence.FromArray(a.Items);
            default:
                if (sequence.Count == 0) return default;
                var b = new XdmSequence.Builder();
                b.Add(sequence);
                return b.ToSequence();
        }
    }
}
