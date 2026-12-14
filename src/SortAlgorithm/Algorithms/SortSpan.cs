using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using SortAlgorithm.Contexts;

namespace SortAlgorithm.Algorithms;

/// <summary>
/// A wrapper around Span&lt;T&gt; that tracks sorting operations through ISortContext.
/// Supports buffer identification for visualization purposes.
/// Uses a generic TComparer for comparison operations, enabling JIT devirtualization when a struct comparer is used.
/// Uses a generic TContext to enable zero-overhead optimization when NullContext is used (JIT eliminates all tracking code).
/// </summary>
/// <typeparam name="T">The type of elements in the span</typeparam>
/// <typeparam name="TComparer">The type of comparer to use for element comparisons</typeparam>
/// <typeparam name="TContext">The type of context for tracking operations (use NullContext for zero-overhead fast path)</typeparam>
internal readonly ref struct SortSpan<T, TComparer, TContext>
    where TComparer : IComparer<T>
    where TContext : ISortContext
{
    private readonly Span<T> _span;
    private readonly ref T _ref;
    private readonly TContext _context;
    private readonly TComparer _comparer;
    private readonly int _bufferId;
    private readonly int _offset;

    /// <summary>
    /// Initializes a new instance of SortSpan with the specified span, context, and comparer.
    /// </summary>
    /// <param name="span">The span to wrap</param>
    /// <param name="context">The context for tracking operations</param>
    /// <param name="comparer">The comparer to use for element comparisons</param>
    /// <param name="bufferId">Buffer identifier (0 = main array, 1+ = auxiliary buffers). Default is 0.</param>
    /// <param name="offset">Absolute offset in the original buffer for context-reported indices. Default is 0.</param>
    public SortSpan(Span<T> span, TContext context, TComparer comparer, int bufferId, int offset = 0)
    {
        _span = span;
        _ref = ref MemoryMarshal.GetReference(span);
        _context = context;
        _comparer = comparer;
        _bufferId = bufferId;
        _offset = offset;
    }

    public int Length => _span.Length;

    /// <summary>
    /// Gets the absolute offset of this span in the original buffer.
    /// Used by algorithms to compute absolute indices for OnPhase/OnRole calls.
    /// </summary>
    public int Offset => _offset;

    /// <summary>
    /// Gets the buffer identifier for this span.
    /// </summary>
    public int BufferId => _bufferId;

    /// <summary>
    /// Gets the comparer used by this SortSpan.
    /// </summary>
    public TComparer Comparer => _comparer;

    /// <summary>
    /// Gets the comparer used by this SortSpan.
    /// </summary>
    public TContext Context => _context;

#if NETWASM
    /// <summary>
    /// Whether a primitive type is compared by its natural order, which the comparisons below do without the comparer. It stands for
    /// <c>_comparer is IComparableComparer</c>, whose result only a primitive type uses. NetWasm copies the comparer to a stack frame of its
    /// own for that test, and in a loop it entered and left the frame at every comparison. A test of the types alone needs no copy.
    /// <see cref="NumberComparer{T}"/> orders the integer types the same way.
    /// A helper outside this type that chooses a form for a primitive type per element reads it too, in place of the comparer.
    /// </summary>
    internal static bool IsNaturalPrimitive
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            if (typeof(T) == typeof(byte)) return typeof(TComparer) == typeof(ComparableComparer<byte>) || typeof(TComparer) == typeof(NumberComparer<byte>);
            if (typeof(T) == typeof(sbyte)) return typeof(TComparer) == typeof(ComparableComparer<sbyte>) || typeof(TComparer) == typeof(NumberComparer<sbyte>);
            if (typeof(T) == typeof(ushort)) return typeof(TComparer) == typeof(ComparableComparer<ushort>) || typeof(TComparer) == typeof(NumberComparer<ushort>);
            if (typeof(T) == typeof(short)) return typeof(TComparer) == typeof(ComparableComparer<short>) || typeof(TComparer) == typeof(NumberComparer<short>);
            if (typeof(T) == typeof(uint)) return typeof(TComparer) == typeof(ComparableComparer<uint>) || typeof(TComparer) == typeof(NumberComparer<uint>);
            if (typeof(T) == typeof(int)) return typeof(TComparer) == typeof(ComparableComparer<int>) || typeof(TComparer) == typeof(NumberComparer<int>);
            if (typeof(T) == typeof(ulong)) return typeof(TComparer) == typeof(ComparableComparer<ulong>) || typeof(TComparer) == typeof(NumberComparer<ulong>);
            if (typeof(T) == typeof(long)) return typeof(TComparer) == typeof(ComparableComparer<long>) || typeof(TComparer) == typeof(NumberComparer<long>);
            if (typeof(T) == typeof(nuint)) return typeof(TComparer) == typeof(ComparableComparer<nuint>) || typeof(TComparer) == typeof(NumberComparer<nuint>);
            if (typeof(T) == typeof(nint)) return typeof(TComparer) == typeof(ComparableComparer<nint>) || typeof(TComparer) == typeof(NumberComparer<nint>);
            if (typeof(T) == typeof(float)) return typeof(TComparer) == typeof(ComparableComparer<float>);
            if (typeof(T) == typeof(double)) return typeof(TComparer) == typeof(ComparableComparer<double>);
            if (typeof(T) == typeof(Half)) return typeof(TComparer) == typeof(ComparableComparer<Half>);
            return false;
        }
    }

    /// <summary>
    /// The comparer's result for an unobserved comparison. In NetWasm 0.17 the IL of <c>int.CompareTo(int)</c> returns -1, 1, and 0 from
    /// two branches, and NetWasm leaves it a call at many sites, where 0.16 inlined it. A call there also keeps the compared value in
    /// memory. For the 32- and 64-bit integer types this computes the same -1, 0, or 1 that their <c>CompareTo</c> returns. The other
    /// types keep the comparer: the 8- and 16-bit types return the difference, and the floating-point types order NaN.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    int CompareUnobserved(T a, T b)
    {
        if (IsNaturalPrimitive)
        {
            if (typeof(T) == typeof(int))
            {
                var x = Unsafe.BitCast<T, int>(a);
                var y = Unsafe.BitCast<T, int>(b);
                return (x > y ? 1 : 0) - (x < y ? 1 : 0);
            }
            if (typeof(T) == typeof(uint))
            {
                var x = Unsafe.BitCast<T, uint>(a);
                var y = Unsafe.BitCast<T, uint>(b);
                return (x > y ? 1 : 0) - (x < y ? 1 : 0);
            }
            if (typeof(T) == typeof(long))
            {
                var x = Unsafe.BitCast<T, long>(a);
                var y = Unsafe.BitCast<T, long>(b);
                return (x > y ? 1 : 0) - (x < y ? 1 : 0);
            }
            if (typeof(T) == typeof(ulong))
            {
                var x = Unsafe.BitCast<T, ulong>(a);
                var y = Unsafe.BitCast<T, ulong>(b);
                return (x > y ? 1 : 0) - (x < y ? 1 : 0);
            }
        }
        return _comparer.Compare(a, b);
    }
#endif

    /// <summary>
    /// Whether comparisons use the natural order of one of the primitive types that this span compares directly. That order is a
    /// consistent total order. The JIT folds the value to a constant for each instantiation.
    /// </summary>
    public bool UsesNaturalPrimitiveOrder
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => typeof(TComparer).IsValueType && default(TComparer) is IComparableComparer &&
            (typeof(T) == typeof(byte) || typeof(T) == typeof(sbyte) || typeof(T) == typeof(ushort) || typeof(T) == typeof(short) ||
             typeof(T) == typeof(uint) || typeof(T) == typeof(int) || typeof(T) == typeof(ulong) || typeof(T) == typeof(long) ||
             typeof(T) == typeof(nuint) || typeof(T) == typeof(nint) || typeof(T) == typeof(float) || typeof(T) == typeof(double) ||
             typeof(T) == typeof(Half));
    }

    /// <summary>
    /// Exposes the underlying span without any operation tracking.
    /// Only for NullContext-gated fast paths (e.g. SIMD kernels) where no observer exists.
    /// The getter enforces the contract: any access with an observing <typeparamref name="TContext"/>
    /// throws, so element operations can never be silently lost. The typeof check is a JIT
    /// constant per instantiation — for NullContext the guard folds away entirely.
    /// </summary>
    internal Span<T> RawSpan
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            if (typeof(TContext) != typeof(NullContext))
            {
                ThrowRawSpanRequiresNullContext();
            }
            return _span;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowRawSpanRequiresNullContext()
        => throw new InvalidOperationException(
            $"{nameof(RawSpan)} bypasses operation tracking and may only be used when TContext is {nameof(NullContext)}; " +
            "an observing context would silently lose element operations.");

    /// <summary>
    /// Announces a read of the <paramref name="count"/> elements from index <paramref name="i"/>, in index order, and returns a
    /// reference to the first of them. A vector load reads its lanes through this reference, so it must read exactly these elements.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ref T ReadBlock(int i, int count)
    {
        if (typeof(TContext) != typeof(NullContext))
        {
            for (var k = 0; k < count; k++)
            {
                _context.OnIndexRead(_offset + i + k, _bufferId);
            }
        }
#if DEBUG
        return ref _span.Slice(i, count)[0];
#else
        return ref Unsafe.Add(ref _ref, (nint)(uint)i);
#endif
    }

    /// <summary>
    /// Announces <paramref name="count"/> comparisons that one vector instruction performed, lane by lane in index order: the element at
    /// <c>i + k</c> against a value held in a register. Bit k of <paramref name="less"/> or <paramref name="greater"/> is set when the element
    /// at <c>i + k</c> is less or greater than its operand; neither bit means equal.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void ReportLaneCompares(int i, int count, ulong less, ulong greater)
    {
        if (typeof(TContext) != typeof(NullContext))
        {
            for (var k = 0; k < count; k++)
            {
                _context.OnCompare(_offset + i + k, -1, LaneResult(less, greater, k), _bufferId, -1);
            }
        }
    }

    /// <summary>
    /// Announces <paramref name="count"/> comparisons that one vector instruction performed, lane by lane in index order: the element at
    /// <c>i + k</c> against the element at <c>j + k</c>. The masks are read as in <see cref="ReportLaneCompares(int, int, ulong, ulong)"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void ReportLaneCompares(int i, int j, int count, ulong less, ulong greater)
    {
        if (typeof(TContext) != typeof(NullContext))
        {
            for (var k = 0; k < count; k++)
            {
                _context.OnCompare(_offset + i + k, _offset + j + k, LaneResult(less, greater, k), _bufferId, _bufferId);
            }
        }
    }

    /// <summary>
    /// Announces <paramref name="count"/> comparisons that one vector instruction performed between two values held in registers, in lane
    /// order. The masks are read as in <see cref="ReportLaneCompares(int, int, ulong, ulong)"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void ReportHeldLaneCompares(int count, ulong less, ulong greater)
    {
        if (typeof(TContext) != typeof(NullContext))
        {
            for (var k = 0; k < count; k++)
            {
                _context.OnCompare(-1, -1, LaneResult(less, greater, k), -1, -1);
            }
        }
    }

    /// <summary>
    /// Announces the comparisons one vector instruction performed between two values held in registers, one for each lane whose bit is
    /// set in <paramref name="lanes"/>, in lane order. A comparator network compares each pair of lanes once although the instruction
    /// computes both orders, so the lanes name one member of each pair. The masks are read as in
    /// <see cref="ReportLaneCompares(int, int, ulong, ulong)"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void ReportSelectedHeldLaneCompares(ulong lanes, ulong less, ulong greater)
    {
        if (typeof(TContext) != typeof(NullContext))
        {
            while (lanes != 0)
            {
                var k = System.Numerics.BitOperations.TrailingZeroCount(lanes);
                _context.OnCompare(-1, -1, LaneResult(less, greater, k), -1, -1);
                lanes &= lanes - 1;
            }
        }
    }

    /// <summary>
    /// Returns a reference to the element at index <paramref name="i"/> without announcing anything, for a vector store. Every element
    /// such a store writes must then be announced with <see cref="ReportWrittenBlock"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ref T BlockRef(int i)
    {
#if DEBUG
        return ref _span[i];
#else
        return ref Unsafe.Add(ref _ref, (nint)(uint)i);
#endif
    }

    /// <summary>
    /// Announces the writes of the <paramref name="count"/> elements from index <paramref name="i"/>, in index order, that a vector store
    /// through <see cref="BlockRef"/> has just performed. Each announcement carries the value the store left at that index.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void ReportWrittenBlock(int i, int count)
    {
        if (typeof(TContext) != typeof(NullContext))
        {
            for (var k = 0; k < count; k++)
            {
                _context.OnIndexWrite(_offset + i + k, _bufferId, _span[i + k]);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int LaneResult(ulong less, ulong greater, int lane)
        => (int)((greater >> lane) & 1) - (int)((less >> lane) & 1);

    /// <summary>
    /// Retrieves the element at the specified zero-based index. (Equivalent to span[i].)
    /// </summary>
    /// <param name="i">The zero-based index of the element to retrieve. Must be within the bounds of the collection.</param>
    /// <returns>The element of type T at the specified index.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T Read(int i)
    {
        // JIT optimizes this away when TContext is NullContext (Dead Code Elimination)
        if (typeof(TContext) != typeof(NullContext))
        {
            ReportRead(_context, _offset + i, _bufferId);
        }
#if DEBUG
        return _span[i]; // TEMP: bounds check for debugging OOB
#elif NETWASM
        return Load((nint)(uint)i);
#else
        // (nint)(uint) zero-extends the index (non-negative by contract).
        // Unsafe.Add(ref, int) sign-extends, emitting a movsxd per access; the unsigned cast
        // lets the JIT reuse the implicitly zero-extended 32-bit register in the address mode.
        return Unsafe.Add(ref _ref, (nint)(uint)i);
#endif
    }

    /// <summary>
    /// Sets the element at the specified index to the given value. (Equivalent to span[i] = value.)
    /// </summary>
    /// <param name="i">The zero-based index of the element to set.</param>
    /// <param name="value">The value to assign to the element at the specified index.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Write(int i, T value)
    {
        // JIT optimizes this away when TContext is NullContext (Dead Code Elimination)
        if (typeof(TContext) != typeof(NullContext))
        {
            ReportWrite(_context, _offset + i, _bufferId, value);
        }
#if DEBUG
        _span[i] = value; // TEMP: bounds check for debugging OOB
#elif NETWASM
        Store((nint)(uint)i, value);
#else
        Unsafe.Add(ref _ref, (nint)(uint)i) = value;
#endif
    }

    /// <summary>
    /// Reads the element at a native-sized index and announces it as <see cref="Read(int)"/> does.
    /// </summary>
    /// <remarks>
    /// The <see cref="int"/> overload zero-extends its index, so the JIT cannot fold a constant offset such as <c>i + 3</c> into the
    /// address. An unrolled loop that keeps its cursor in <see cref="nint"/> gets one address mode per element instead.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T Read(nint i)
    {
        if (typeof(TContext) != typeof(NullContext))
        {
            ReportRead(_context, _offset + (int)i, _bufferId);
        }
#if NETWASM && !DEBUG
        return Load(i);
#else
        return ReadUnobserved(i);
#endif
    }

    /// <summary>
    /// Writes the element at a native-sized index and announces it as <see cref="Write(int, T)"/> does.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Write(nint i, T value)
    {
        if (typeof(TContext) != typeof(NullContext))
        {
            ReportWrite(_context, _offset + (int)i, _bufferId, value);
        }
#if DEBUG
        _span[(int)i] = value;
#elif NETWASM
        Store(i, value);
#else
        Unsafe.Add(ref _ref, i) = value;
#endif
    }

    /// <summary>
    /// Compares the elements at the specified indices and returns an integer that indicates their relative order. (Equivalent to comparer.Compare(span[i], span[j]).)
    /// </summary>
    /// <param name="i">The index of the first element to compare.</param>
    /// <param name="j">The index of the second element to compare.</param>
    /// <returns>A signed integer that indicates the relative order of the elements: less than zero if the element at index i is
    /// less than the element at index j; zero if they are equal; greater than zero if the element at index i is greater
    /// than the element at index j.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Compare(int i, int j)
    {
        // JIT optimizes this entire path when TContext is NullContext
        if (typeof(TContext) != typeof(NullContext))
        {
            var a = Read(i);
            var b = Read(j);
            var result = _comparer.Compare(a, b);
            _context.OnCompare(_offset + i, _offset + j, result, _bufferId, _bufferId);
            return result;
        }
        else
        {
#if DEBUG
            // TEMP: bounds check for debugging OOB
            return _comparer.Compare(_span[i], _span[j]);
#else
            // Fast path: bounds-check-free access without tracking
#if NETWASM
            return CompareUnobserved(Unsafe.Add(ref _ref, (nint)(uint)i), Unsafe.Add(ref _ref, (nint)(uint)j));
#else
            return _comparer.Compare(Unsafe.Add(ref _ref, (nint)(uint)i), Unsafe.Add(ref _ref, (nint)(uint)j));
#endif
#endif
        }
    }

    /// <summary>
    /// Compares the element at the specified index with a given value. (Equivalent to comparer.Compare(span[i], value).)
    /// </summary>
    /// <param name="i">The index of the element to compare.</param>
    /// <param name="value">The value to compare against.</param>
    /// <returns>A signed integer that indicates the relative order: less than zero if the element at index i is
    /// less than value; zero if they are equal; greater than zero if the element at index i is greater than value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Compare(int i, T value)
    {
        // JIT optimizes this entire path when TContext is NullContext
        if (typeof(TContext) != typeof(NullContext))
        {
            var a = Read(i);
            var result = _comparer.Compare(a, value);
            _context.OnCompare(_offset + i, -1, result, _bufferId, -1);
            return result;
        }
        else
        {
#if DEBUG
            // TEMP: bounds check for debugging OOB
            return _comparer.Compare(_span[i], value);
#else
            // Fast path: bounds-check-free access without tracking
#if NETWASM
            return CompareUnobserved(Unsafe.Add(ref _ref, (nint)(uint)i), value);
#else
            return _comparer.Compare(Unsafe.Add(ref _ref, (nint)(uint)i), value);
#endif
#endif
        }
    }

    /// <summary>
    /// Compares the element at the specified index with a given value, handing back the element that was read.
    /// (Equivalent to comparer.Compare(span[i], value).)
    /// </summary>
    /// <param name="i">The index of the element to compare.</param>
    /// <param name="value">The value to compare against.</param>
    /// <param name="element">The element that was read.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Compare(int i, T value, out T element)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareElement(i, value, out element);
        element = ReadUnobserved(i);
#if NETWASM
        return CompareUnobserved(element, value);
#else
        return _comparer.Compare(element, value);
#endif
    }

    /// <summary>
    /// Compares a given value with the element at the specified index. (Equivalent to comparer.Compare(value, span[i]).)
    /// </summary>
    /// <param name="value">The value to compare.</param>
    /// <param name="i">The index of the element to compare against.</param>
    /// <returns>A signed integer that indicates the relative order: less than zero if value is
    /// less than the element at index i; zero if they are equal; greater than zero if value is greater than the element at index i.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Compare(T value, int i)
    {
        // JIT optimizes this entire path when TContext is NullContext
        if (typeof(TContext) != typeof(NullContext))
        {
            var b = Read(i);
            var result = _comparer.Compare(value, b);
            _context.OnCompare(-1, _offset + i, result, -1, _bufferId);
            return result;
        }
        else
        {
#if DEBUG
            // TEMP: bounds check for debugging OOB
            return _comparer.Compare(value, _span[i]);
#else
            // Fast path: bounds-check-free access without tracking
#if NETWASM
            return CompareUnobserved(value, Unsafe.Add(ref _ref, (nint)(uint)i));
#else
            return _comparer.Compare(value, Unsafe.Add(ref _ref, (nint)(uint)i));
#endif
#endif
        }
    }

    /// <summary>
    /// Compares two values directly (not from the span). (Equivalent to comparer.Compare(a, b).)
    /// </summary>
    /// <param name="a">The first value to compare.</param>
    /// <param name="b">The second value to compare.</param>
    /// <returns>A signed integer that indicates the relative order: less than zero if a is
    /// less than b; zero if they are equal; greater than zero if a is greater than b.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Compare(T a, T b)
    {
        // JIT optimizes this entire path when TContext is NullContext
        if (typeof(TContext) != typeof(NullContext))
        {
            var result = _comparer.Compare(a, b);
            ReportHeldCompare(_context, result);
            return result;
        }
        else
        {
            // Fast path: direct comparison without tracking
#if NETWASM
            return CompareUnobserved(a, b);
#else
            return _comparer.Compare(a, b);
#endif
        }
    }

    /// <summary>
    /// Returns true if <paramref name="a"/> is strictly less than <paramref name="b"/>.
    /// For <see cref="ComparableComparer{T}"/> with primitive <typeparamref name="T"/> and <see cref="NullContext"/>,
    /// uses a direct comparison; floating-point predicates retain CompareTo ordering for NaN.
    /// For non-primitive types or instrumented contexts, delegates to the comparer.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsLessThan(T a, T b)
    {
        if (typeof(TContext) != typeof(NullContext))
        {
            var result = _comparer.Compare(a, b);
            ReportHeldCompare(_context, result);
            return result < 0;
        }
#if DEBUG
        return _comparer.Compare(a, b) < 0;
#else
        // For value type TComparer the JIT constant-folds this 'is' check at specialization time:
        // true when TComparer is ComparableComparer<T>, false otherwise — no runtime overhead.
        // The guard is required so that custom comparers (e.g. reverse order) are never bypassed.
#if NETWASM
        if (IsNaturalPrimitive)
#else
        if (_comparer is IComparableComparer)
#endif
        {
            if (typeof(T) == typeof(byte)) return Unsafe.BitCast<T, byte>(a) < Unsafe.BitCast<T, byte>(b);
            if (typeof(T) == typeof(sbyte)) return Unsafe.BitCast<T, sbyte>(a) < Unsafe.BitCast<T, sbyte>(b);
            if (typeof(T) == typeof(ushort)) return Unsafe.BitCast<T, ushort>(a) < Unsafe.BitCast<T, ushort>(b);
            if (typeof(T) == typeof(short)) return Unsafe.BitCast<T, short>(a) < Unsafe.BitCast<T, short>(b);
            if (typeof(T) == typeof(uint)) return Unsafe.BitCast<T, uint>(a) < Unsafe.BitCast<T, uint>(b);
            if (typeof(T) == typeof(int)) return Unsafe.BitCast<T, int>(a) < Unsafe.BitCast<T, int>(b);
            if (typeof(T) == typeof(ulong)) return Unsafe.BitCast<T, ulong>(a) < Unsafe.BitCast<T, ulong>(b);
            if (typeof(T) == typeof(long)) return Unsafe.BitCast<T, long>(a) < Unsafe.BitCast<T, long>(b);
            if (typeof(T) == typeof(nuint)) return Unsafe.BitCast<T, nuint>(a) < Unsafe.BitCast<T, nuint>(b);
            if (typeof(T) == typeof(nint)) return Unsafe.BitCast<T, nint>(a) < Unsafe.BitCast<T, nint>(b);
            if (typeof(T) == typeof(float)) return Unsafe.BitCast<T, float>(a) < Unsafe.BitCast<T, float>(b) || float.IsNaN(Unsafe.BitCast<T, float>(a)) && !float.IsNaN(Unsafe.BitCast<T, float>(b));
            if (typeof(T) == typeof(double)) return Unsafe.BitCast<T, double>(a) < Unsafe.BitCast<T, double>(b) || double.IsNaN(Unsafe.BitCast<T, double>(a)) && !double.IsNaN(Unsafe.BitCast<T, double>(b));
            if (typeof(T) == typeof(Half)) return Unsafe.BitCast<T, Half>(a) < Unsafe.BitCast<T, Half>(b) || Half.IsNaN(Unsafe.BitCast<T, Half>(a)) && !Half.IsNaN(Unsafe.BitCast<T, Half>(b));
        }
        return _comparer.Compare(a, b) < 0;
#endif
    }

    /// <summary>
    /// Returns true if <paramref name="a"/> is less than or equal to <paramref name="b"/>.
    /// For <see cref="ComparableComparer{T}"/> with primitive <typeparamref name="T"/> and <see cref="NullContext"/>,
    /// uses a direct comparison; floating-point predicates retain CompareTo ordering for NaN.
    /// For non-primitive types or instrumented contexts, delegates to the comparer.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsLessOrEqual(T a, T b)
    {
        if (typeof(TContext) != typeof(NullContext))
        {
            var result = _comparer.Compare(a, b);
            ReportHeldCompare(_context, result);
            return result <= 0;
        }
#if DEBUG
        return _comparer.Compare(a, b) <= 0;
#else
        // For value type TComparer the JIT constant-folds this 'is' check at specialization time:
        // true when TComparer is ComparableComparer<T>, false otherwise — no runtime overhead.
        // The guard is required so that custom comparers (e.g. reverse order) are never bypassed.
#if NETWASM
        if (IsNaturalPrimitive)
#else
        if (_comparer is IComparableComparer)
#endif
        {
            if (typeof(T) == typeof(byte)) return Unsafe.BitCast<T, byte>(a) <= Unsafe.BitCast<T, byte>(b);
            if (typeof(T) == typeof(sbyte)) return Unsafe.BitCast<T, sbyte>(a) <= Unsafe.BitCast<T, sbyte>(b);
            if (typeof(T) == typeof(ushort)) return Unsafe.BitCast<T, ushort>(a) <= Unsafe.BitCast<T, ushort>(b);
            if (typeof(T) == typeof(short)) return Unsafe.BitCast<T, short>(a) <= Unsafe.BitCast<T, short>(b);
            if (typeof(T) == typeof(uint)) return Unsafe.BitCast<T, uint>(a) <= Unsafe.BitCast<T, uint>(b);
            if (typeof(T) == typeof(int)) return Unsafe.BitCast<T, int>(a) <= Unsafe.BitCast<T, int>(b);
            if (typeof(T) == typeof(ulong)) return Unsafe.BitCast<T, ulong>(a) <= Unsafe.BitCast<T, ulong>(b);
            if (typeof(T) == typeof(long)) return Unsafe.BitCast<T, long>(a) <= Unsafe.BitCast<T, long>(b);
            if (typeof(T) == typeof(nuint)) return Unsafe.BitCast<T, nuint>(a) <= Unsafe.BitCast<T, nuint>(b);
            if (typeof(T) == typeof(nint)) return Unsafe.BitCast<T, nint>(a) <= Unsafe.BitCast<T, nint>(b);
            if (typeof(T) == typeof(float)) return Unsafe.BitCast<T, float>(a) <= Unsafe.BitCast<T, float>(b) || float.IsNaN(Unsafe.BitCast<T, float>(a));
            if (typeof(T) == typeof(double)) return Unsafe.BitCast<T, double>(a) <= Unsafe.BitCast<T, double>(b) || double.IsNaN(Unsafe.BitCast<T, double>(a));
            if (typeof(T) == typeof(Half)) return Unsafe.BitCast<T, Half>(a) <= Unsafe.BitCast<T, Half>(b) || Half.IsNaN(Unsafe.BitCast<T, Half>(a));
        }
        return _comparer.Compare(a, b) <= 0;
#endif
    }

    /// <summary>
    /// Returns true if <paramref name="a"/> is strictly greater than <paramref name="b"/>.
    /// Equivalent to <c>Compare(a, b) &gt; 0</c> and logically identical to <c>!IsLessOrEqual(a, b)</c>,
    /// but provided for readability at call sites that naturally express "greater than" semantics.
    /// For <see cref="ComparableComparer{T}"/> with primitive <typeparamref name="T"/> and <see cref="NullContext"/>,
    /// uses a direct comparison; floating-point predicates retain CompareTo ordering for NaN.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsGreaterThan(T a, T b)
    {
        if (typeof(TContext) != typeof(NullContext))
        {
            var result = _comparer.Compare(a, b);
            ReportHeldCompare(_context, result);
            return result > 0;
        }
#if DEBUG
        return _comparer.Compare(a, b) > 0; // TEMP: bounds check for debugging OOB
#else
#if NETWASM
        if (IsNaturalPrimitive)
#else
        if (_comparer is IComparableComparer)
#endif
        {
            if (typeof(T) == typeof(byte)) return Unsafe.BitCast<T, byte>(a) > Unsafe.BitCast<T, byte>(b);
            if (typeof(T) == typeof(sbyte)) return Unsafe.BitCast<T, sbyte>(a) > Unsafe.BitCast<T, sbyte>(b);
            if (typeof(T) == typeof(ushort)) return Unsafe.BitCast<T, ushort>(a) > Unsafe.BitCast<T, ushort>(b);
            if (typeof(T) == typeof(short)) return Unsafe.BitCast<T, short>(a) > Unsafe.BitCast<T, short>(b);
            if (typeof(T) == typeof(uint)) return Unsafe.BitCast<T, uint>(a) > Unsafe.BitCast<T, uint>(b);
            if (typeof(T) == typeof(int)) return Unsafe.BitCast<T, int>(a) > Unsafe.BitCast<T, int>(b);
            if (typeof(T) == typeof(ulong)) return Unsafe.BitCast<T, ulong>(a) > Unsafe.BitCast<T, ulong>(b);
            if (typeof(T) == typeof(long)) return Unsafe.BitCast<T, long>(a) > Unsafe.BitCast<T, long>(b);
            if (typeof(T) == typeof(nuint)) return Unsafe.BitCast<T, nuint>(a) > Unsafe.BitCast<T, nuint>(b);
            if (typeof(T) == typeof(nint)) return Unsafe.BitCast<T, nint>(a) > Unsafe.BitCast<T, nint>(b);
            if (typeof(T) == typeof(float)) return Unsafe.BitCast<T, float>(a) > Unsafe.BitCast<T, float>(b) || float.IsNaN(Unsafe.BitCast<T, float>(b)) && !float.IsNaN(Unsafe.BitCast<T, float>(a));
            if (typeof(T) == typeof(double)) return Unsafe.BitCast<T, double>(a) > Unsafe.BitCast<T, double>(b) || double.IsNaN(Unsafe.BitCast<T, double>(b)) && !double.IsNaN(Unsafe.BitCast<T, double>(a));
            if (typeof(T) == typeof(Half)) return Unsafe.BitCast<T, Half>(a) > Unsafe.BitCast<T, Half>(b) || Half.IsNaN(Unsafe.BitCast<T, Half>(b)) && !Half.IsNaN(Unsafe.BitCast<T, Half>(a));
        }
        return _comparer.Compare(a, b) > 0;
#endif
    }

    /// <summary>
    /// Returns true if <paramref name="a"/> is greater than or equal to <paramref name="b"/>.
    /// Equivalent to <c>Compare(a, b) &gt;= 0</c> and logically identical to <c>!IsLessThan(a, b)</c>,
    /// but provided for readability at call sites that naturally express "greater or equal" semantics.
    /// For <see cref="ComparableComparer{T}"/> with primitive <typeparamref name="T"/> and <see cref="NullContext"/>,
    /// uses a direct comparison; floating-point predicates retain CompareTo ordering for NaN.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsGreaterOrEqual(T a, T b)
    {
        if (typeof(TContext) != typeof(NullContext))
        {
            var result = _comparer.Compare(a, b);
            ReportHeldCompare(_context, result);
            return result >= 0;
        }
#if DEBUG
        return _comparer.Compare(a, b) >= 0; // TEMP: bounds check for debugging OOB
#else
#if NETWASM
        if (IsNaturalPrimitive)
#else
        if (_comparer is IComparableComparer)
#endif
        {
            if (typeof(T) == typeof(byte)) return Unsafe.BitCast<T, byte>(a) >= Unsafe.BitCast<T, byte>(b);
            if (typeof(T) == typeof(sbyte)) return Unsafe.BitCast<T, sbyte>(a) >= Unsafe.BitCast<T, sbyte>(b);
            if (typeof(T) == typeof(ushort)) return Unsafe.BitCast<T, ushort>(a) >= Unsafe.BitCast<T, ushort>(b);
            if (typeof(T) == typeof(short)) return Unsafe.BitCast<T, short>(a) >= Unsafe.BitCast<T, short>(b);
            if (typeof(T) == typeof(uint)) return Unsafe.BitCast<T, uint>(a) >= Unsafe.BitCast<T, uint>(b);
            if (typeof(T) == typeof(int)) return Unsafe.BitCast<T, int>(a) >= Unsafe.BitCast<T, int>(b);
            if (typeof(T) == typeof(ulong)) return Unsafe.BitCast<T, ulong>(a) >= Unsafe.BitCast<T, ulong>(b);
            if (typeof(T) == typeof(long)) return Unsafe.BitCast<T, long>(a) >= Unsafe.BitCast<T, long>(b);
            if (typeof(T) == typeof(nuint)) return Unsafe.BitCast<T, nuint>(a) >= Unsafe.BitCast<T, nuint>(b);
            if (typeof(T) == typeof(nint)) return Unsafe.BitCast<T, nint>(a) >= Unsafe.BitCast<T, nint>(b);
            if (typeof(T) == typeof(float)) return Unsafe.BitCast<T, float>(a) >= Unsafe.BitCast<T, float>(b) || float.IsNaN(Unsafe.BitCast<T, float>(b));
            if (typeof(T) == typeof(double)) return Unsafe.BitCast<T, double>(a) >= Unsafe.BitCast<T, double>(b) || double.IsNaN(Unsafe.BitCast<T, double>(b));
            if (typeof(T) == typeof(Half)) return Unsafe.BitCast<T, Half>(a) >= Unsafe.BitCast<T, Half>(b) || Half.IsNaN(Unsafe.BitCast<T, Half>(b));
        }
        return _comparer.Compare(a, b) >= 0;
#endif
    }

#if NETWASM
    // NetWasm checks a reference for null before it reads or writes through it, and unaligned accesses have no check. The base of a span
    // with an element to access is never null. The comparisons that hand their elements back keep the checked read: the unaligned one
    // made NetWasm hold those elements in memory. Standard .NET has no such check and must not pay for another inlining level.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private T Load(nint i)
        => RuntimeHelpers.IsReferenceOrContainsReferences<T>()
            ? Unsafe.Add(ref _ref, i)
            : Unsafe.ReadUnaligned<T>(ref Unsafe.As<T, byte>(ref Unsafe.Add(ref _ref, i)));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Store(nint i, T value)
    {
        if (RuntimeHelpers.IsReferenceOrContainsReferences<T>())
        {
            Unsafe.Add(ref _ref, i) = value;
        }
        else
        {
            Unsafe.WriteUnaligned(ref Unsafe.As<T, byte>(ref Unsafe.Add(ref _ref, i)), value);
        }
    }
#endif

    // Announcements of an observed operation. Only instantiations with an observing context call them. NetWasm expands a call on
    // the context into every context type at each call site, so there they stay calls and the code exists once.
    // They take values, not the span: a call that receives the span keeps it in memory.
#if NETWASM
    private const MethodImplOptions ReportInlining = MethodImplOptions.NoInlining;
#else
    private const MethodImplOptions ReportInlining = MethodImplOptions.AggressiveInlining;
#endif

    [MethodImpl(ReportInlining)]
    private static void ReportRead(TContext context, int index, int bufferId)
        => context.OnIndexRead(index, bufferId);

    [MethodImpl(ReportInlining)]
    private static void ReportWrite(TContext context, int index, int bufferId, T value)
        => context.OnIndexWrite(index, bufferId, value);

    [MethodImpl(ReportInlining)]
    private static void ReportSwap(TContext context, int i, int j, int bufferId)
        => context.OnSwap(i, j, bufferId);

    [MethodImpl(ReportInlining)]
    private static void ReportHeldCompare(TContext context, int result)
        => context.OnCompare(-1, -1, result, -1, -1);

    // ------------------------------------------------------------------
    // Located comparisons.
    //
    // Every overload below answers the same question — how do two operands order — and differs only in
    // where each operand lives. Which reads happen, and which locations the comparison can name, follow
    // from the operand shape alone, so each shape announces itself once, in one Report* helper, and the
    // public overloads are the four orderings over it. Repeating the index and buffer arithmetic per
    // operator is what lets one of them drift, which is the failure this whole surface exists to avoid.
    //
    // The NullContext path never reaches a Report* helper: it reads directly and delegates to the
    // value-based overloads, which hold the primitive specialization. That keeps the specialization in
    // one place per operator rather than one per overload.
    //
    // Naming:
    //   Is<op>At        both operands are indices of this span
    //   IsElement<op>   the left operand is an index of this span, the right is a value
    //   IsValue<op>     the left operand is a value, the right is an index of this span
    //   Is<op>Across    both operands are indices, of this span and another
    // An `out` parameter means the span performs the read and hands the value back, for callers that
    // need it afterwards; the reported location is then the span's own and cannot be wrong.
    // ------------------------------------------------------------------

    /// <summary>Reads without announcing anything. Only for the NullContext path.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private T ReadUnobserved(int i)
    {
#if DEBUG
        return _span[i]; // TEMP: bounds check for debugging OOB
#else
        return Unsafe.Add(ref _ref, (nint)(uint)i);
#endif
    }

    /// <summary>Reads at a native-sized index without announcing anything. Only for the NullContext path.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private T ReadUnobserved(nint i)
    {
#if DEBUG
        return _span[(int)i];
#else
        return Unsafe.Add(ref _ref, i);
#endif
    }

    // Standard .NET keeps its own heuristics for the four helpers below: forcing them inline regressed the measured SortVivo API.
    /// <summary>Announces the reads and the comparison for two indices of this span.</summary>
#if NETWASM
    [MethodImpl(MethodImplOptions.NoInlining)]
#endif
    private int ReportCompareAt(int i, int j, out T ai, out T aj)
    {
        ai = _span[i];
        aj = _span[j];
        var result = _comparer.Compare(ai, aj);
        _context.OnIndexRead(_offset + i, _bufferId);
        _context.OnIndexRead(_offset + j, _bufferId);
        _context.OnCompare(_offset + i, _offset + j, result, _bufferId, _bufferId);
        return result;
    }

    /// <summary>
    /// Announces the read and the comparison for an element of this span against a value that is not
    /// in any buffer, which is reported as -1.
    /// </summary>
#if NETWASM
    [MethodImpl(MethodImplOptions.NoInlining)]
#endif
    private int ReportCompareElement(int i, T value, out T element)
    {
        element = _span[i];
        var result = _comparer.Compare(element, value);
        _context.OnIndexRead(_offset + i, _bufferId);
        _context.OnCompare(_offset + i, -1, result, _bufferId, -1);
        return result;
    }

    /// <summary>
    /// As <see cref="ReportCompareElement"/> with the operands the other way round, so a consumer sees
    /// the same sign the algorithm did.
    /// </summary>
#if NETWASM
    [MethodImpl(MethodImplOptions.NoInlining)]
#endif
    private int ReportCompareValue(T value, int j, out T element)
    {
        element = _span[j];
        var result = _comparer.Compare(value, element);
        _context.OnIndexRead(_offset + j, _bufferId);
        _context.OnCompare(-1, _offset + j, result, -1, _bufferId);
        return result;
    }

    /// <summary>
    /// Announces the reads and the comparison for one index of this span and one of another. Both
    /// operands keep their own buffer identity, which is what an index alone cannot express.
    /// </summary>
#if NETWASM
    [MethodImpl(MethodImplOptions.NoInlining)]
#endif
    private int ReportCompareAcross(int i, SortSpan<T, TComparer, TContext> other, int j, out T ai, out T bj)
    {
        ai = _span[i];
        bj = other._span[j];
        var result = _comparer.Compare(ai, bj);
        _context.OnIndexRead(_offset + i, _bufferId);
        _context.OnIndexRead(other._offset + j, other._bufferId);
        _context.OnCompare(_offset + i, other._offset + j, result, _bufferId, other._bufferId);
        return result;
    }

    /// <summary>
    /// Returns true if the element at index <paramref name="i"/> is strictly less than the element at index <paramref name="j"/>.
    /// Named "At" to disambiguate from the value-based <see cref="IsLessThan"/> overload when <typeparamref name="T"/> is <c>int</c>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsLessAt(int i, int j)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareAt(i, j, out _, out _) < 0;
        return IsLessThan(ReadUnobserved(i), ReadUnobserved(j));
    }

    /// <summary>
    /// Returns true if the element at index <paramref name="i"/> is less than or equal to the element at index <paramref name="j"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsLessOrEqualAt(int i, int j)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareAt(i, j, out _, out _) <= 0;
        return IsLessOrEqual(ReadUnobserved(i), ReadUnobserved(j));
    }

    /// <summary>
    /// Returns true if the element at index <paramref name="i"/> is strictly greater than the element at index <paramref name="j"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsGreaterAt(int i, int j)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareAt(i, j, out _, out _) > 0;
        return IsGreaterThan(ReadUnobserved(i), ReadUnobserved(j));
    }

    /// <summary>
    /// Returns true if the element at index <paramref name="i"/> is greater than or equal to the element at index <paramref name="j"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsGreaterOrEqualAt(int i, int j)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareAt(i, j, out _, out _) >= 0;
        return IsGreaterOrEqual(ReadUnobserved(i), ReadUnobserved(j));
    }

    /// <summary>
    /// Returns true if the element at index <paramref name="i"/> is strictly less than the element at
    /// index <paramref name="j"/>, handing back both elements.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsLessAt(int i, int j, out T ai, out T aj)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareAt(i, j, out ai, out aj) < 0;
        ai = ReadUnobserved(i);
        aj = ReadUnobserved(j);
        return IsLessThan(ai, aj);
    }

    /// <summary>
    /// Returns true if the element at index <paramref name="i"/> is strictly greater than the element at
    /// index <paramref name="j"/>, handing back both elements.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsGreaterAt(int i, int j, out T ai, out T aj)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareAt(i, j, out ai, out aj) > 0;
        ai = ReadUnobserved(i);
        aj = ReadUnobserved(j);
        return IsGreaterThan(ai, aj);
    }

    /// <summary>
    /// Returns true if the element at index <paramref name="i"/> is strictly less than <paramref name="value"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsElementLessThan(int i, T value)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareElement(i, value, out _) < 0;
        return IsLessThan(ReadUnobserved(i), value);
    }

    /// <summary>
    /// Returns true if the element at index <paramref name="i"/> is less than or equal to <paramref name="value"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsElementLessOrEqual(int i, T value)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareElement(i, value, out _) <= 0;
        return IsLessOrEqual(ReadUnobserved(i), value);
    }

    /// <summary>
    /// Returns true if the element at index <paramref name="i"/> is strictly greater than <paramref name="value"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsElementGreaterThan(int i, T value)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareElement(i, value, out _) > 0;
        return IsGreaterThan(ReadUnobserved(i), value);
    }

    /// <summary>
    /// Returns true if the element at index <paramref name="i"/> is greater than or equal to <paramref name="value"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsElementGreaterOrEqual(int i, T value)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareElement(i, value, out _) >= 0;
        return IsGreaterOrEqual(ReadUnobserved(i), value);
    }

    /// <summary>
    /// <see cref="IsElementLessThan(int, T)"/> at a native-sized index, for the reason given on <see cref="Read(nint)"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsElementLessThan(nint i, T value)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareElement((int)i, value, out _) < 0;
        return IsLessThan(ReadUnobserved(i), value);
    }

    /// <summary>
    /// <see cref="IsElementGreaterOrEqual(int, T)"/> at a native-sized index, for the reason given on <see cref="Read(nint)"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsElementGreaterOrEqual(nint i, T value)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareElement((int)i, value, out _) >= 0;
        return IsGreaterOrEqual(ReadUnobserved(i), value);
    }

    /// <summary>
    /// Returns true if the element at index <paramref name="i"/> is strictly less than <paramref name="value"/>,
    /// handing back the element that was read.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsElementLessThan(int i, T value, out T element)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareElement(i, value, out element) < 0;
        element = ReadUnobserved(i);
        return IsLessThan(element, value);
    }

    /// <summary>
    /// Returns true if the element at index <paramref name="i"/> is strictly greater than <paramref name="value"/>,
    /// handing back the element that was read.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsElementGreaterThan(int i, T value, out T element)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareElement(i, value, out element) > 0;
        element = ReadUnobserved(i);
        return IsGreaterThan(element, value);
    }

    /// <summary>
    /// Returns true if <paramref name="value"/> is strictly less than the element at index <paramref name="j"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsValueLessThan(T value, int j)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareValue(value, j, out _) < 0;
        return IsLessThan(value, ReadUnobserved(j));
    }

    /// <summary>
    /// Returns true if <paramref name="value"/> is strictly less than the element at index <paramref name="j"/>,
    /// handing back the element that was read.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsValueLessThan(T value, int j, out T element)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareValue(value, j, out element) < 0;
        element = ReadUnobserved(j);
        return IsLessThan(value, element);
    }

    /// <summary>
    /// Returns true if <paramref name="value"/> is less than or equal to the element at index <paramref name="j"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsValueLessOrEqual(T value, int j)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareValue(value, j, out _) <= 0;
        return IsLessOrEqual(value, ReadUnobserved(j));
    }

    /// <summary>
    /// Returns true if <paramref name="value"/> is strictly greater than the element at index <paramref name="j"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsValueGreaterThan(T value, int j)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareValue(value, j, out _) > 0;
        return IsGreaterThan(value, ReadUnobserved(j));
    }

    /// <summary>
    /// Returns true if <paramref name="value"/> is strictly greater than the element at index <paramref name="j"/>, which is read and
    /// returned through <paramref name="element"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsValueGreaterThan(T value, int j, out T element)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareValue(value, j, out element) > 0;
        element = ReadUnobserved(j);
        return IsGreaterThan(value, element);
    }

    /// <summary>
    /// Returns true if <paramref name="value"/> is greater than or equal to the element at index <paramref name="j"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsValueGreaterOrEqual(T value, int j)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareValue(value, j, out _) >= 0;
        return IsGreaterOrEqual(value, ReadUnobserved(j));
    }

    /// <summary>
    /// Returns true if the element at index <paramref name="i"/> of this span is strictly less than the
    /// element at index <paramref name="j"/> of <paramref name="other"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsLessAcross(int i, SortSpan<T, TComparer, TContext> other, int j)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareAcross(i, other, j, out _, out _) < 0;
        return IsLessThan(ReadUnobserved(i), other.ReadUnobserved(j));
    }

    /// <summary>
    /// Returns true if the element at index <paramref name="i"/> of this span is less than or equal to the
    /// element at index <paramref name="j"/> of <paramref name="other"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsLessOrEqualAcross(int i, SortSpan<T, TComparer, TContext> other, int j)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareAcross(i, other, j, out _, out _) <= 0;
        return IsLessOrEqual(ReadUnobserved(i), other.ReadUnobserved(j));
    }

    /// <summary>
    /// Returns true if the element at index <paramref name="i"/> of this span is strictly greater than the
    /// element at index <paramref name="j"/> of <paramref name="other"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsGreaterAcross(int i, SortSpan<T, TComparer, TContext> other, int j)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareAcross(i, other, j, out _, out _) > 0;
        return IsGreaterThan(ReadUnobserved(i), other.ReadUnobserved(j));
    }

    /// <summary>
    /// Returns true if the element at index <paramref name="i"/> of this span is greater than or equal to
    /// the element at index <paramref name="j"/> of <paramref name="other"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsGreaterOrEqualAcross(int i, SortSpan<T, TComparer, TContext> other, int j)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareAcross(i, other, j, out _, out _) >= 0;
        return IsGreaterOrEqual(ReadUnobserved(i), other.ReadUnobserved(j));
    }

    /// <summary>
    /// Returns true if the element at index <paramref name="i"/> of this span is less than or equal to the
    /// element at index <paramref name="j"/> of <paramref name="other"/>, handing back both elements.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsLessOrEqualAcross(int i, SortSpan<T, TComparer, TContext> other, int j, out T ai, out T bj)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareAcross(i, other, j, out ai, out bj) <= 0;
        ai = ReadUnobserved(i);
        bj = other.ReadUnobserved(j);
        return IsLessOrEqual(ai, bj);
    }

    /// <summary>
    /// Returns true if the element at index <paramref name="i"/> of this span is greater than or equal to
    /// the element at index <paramref name="j"/> of <paramref name="other"/>, handing back both elements.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsGreaterOrEqualAcross(int i, SortSpan<T, TComparer, TContext> other, int j, out T ai, out T bj)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareAcross(i, other, j, out ai, out bj) >= 0;
        ai = ReadUnobserved(i);
        bj = other.ReadUnobserved(j);
        return IsGreaterOrEqual(ai, bj);
    }

    /// <summary>
    /// Returns true if the element at index <paramref name="i"/> of this span is strictly less than the
    /// element at index <paramref name="j"/> of <paramref name="other"/>, handing back both elements.
    /// A merge loop that writes back whichever operand won needs the value it just compared; taking it from
    /// here keeps the write off a second <see cref="Read"/>, which would announce the same element twice.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsLessAcross(int i, SortSpan<T, TComparer, TContext> other, int j, out T ai, out T bj)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareAcross(i, other, j, out ai, out bj) < 0;
        ai = ReadUnobserved(i);
        bj = other.ReadUnobserved(j);
        return IsLessThan(ai, bj);
    }

    /// <summary>
    /// Returns true if the element at index <paramref name="i"/> of this span is strictly greater than the
    /// element at index <paramref name="j"/> of <paramref name="other"/>, handing back both elements.
    /// A merge loop that writes back whichever operand won needs the value it just compared; taking it from
    /// here keeps the write off a second <see cref="Read"/>, which would announce the same element twice.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsGreaterAcross(int i, SortSpan<T, TComparer, TContext> other, int j, out T ai, out T bj)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareAcross(i, other, j, out ai, out bj) > 0;
        ai = ReadUnobserved(i);
        bj = other.ReadUnobserved(j);
        return IsGreaterThan(ai, bj);
    }

    /// <summary>
    /// Exchanges the values at the specified indices within the collection. (Equivalent to swapping span[i] and span[j].)
    /// </summary>
    /// <remarks>This method notifies the underlying context of the swap operation before updating the values.
    /// Both indices must refer to valid elements within the collection.</remarks>
    /// <param name="i">The index of the first element to swap.</param>
    /// <param name="j">The index of the second element to swap.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Swap(int i, int j)
    {
        // JIT optimizes this away when TContext is NullContext (Dead Code Elimination)
        if (typeof(TContext) != typeof(NullContext))
        {
            ReportSwap(_context, _offset + i, _offset + j, _bufferId);
        }
#if DEBUG
        (_span[i], _span[j]) = (_span[j], _span[i]);
#else
        ref T si = ref Unsafe.Add(ref _ref, (nint)(uint)i);
        ref T sj = ref Unsafe.Add(ref _ref, (nint)(uint)j);
        (si, sj) = (sj, si);
#endif
    }

    /// <summary>
    /// <see cref="Swap(int, int)"/> at native-sized indices, for the reason given on <see cref="Read(nint)"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Swap(nint i, nint j)
    {
        if (typeof(TContext) != typeof(NullContext))
        {
            ReportSwap(_context, _offset + (int)i, _offset + (int)j, _bufferId);
        }
#if DEBUG
        (_span[(int)i], _span[(int)j]) = (_span[(int)j], _span[(int)i]);
#else
        ref T si = ref Unsafe.Add(ref _ref, i);
        ref T sj = ref Unsafe.Add(ref _ref, j);
        (si, sj) = (sj, si);
#endif
    }

    /// <summary>
    /// Copies a range of elements from this span to another SortSpan. (Equivalent to source.Slice(sourceIndex, length).CopyTo(destination.Slice(destinationIndex)).)
    /// </summary>
    /// <param name="sourceIndex">The starting index in the source span.</param>
    /// <param name="destination">The destination SortSpan to copy to.</param>
    /// <param name="destinationIndex">The starting index in the destination span.</param>
    /// <param name="length">The number of elements to copy.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void CopyTo(int sourceIndex, SortSpan<T, TComparer, TContext> destination, int destinationIndex, int length)
    {
        // JIT optimizes this away when TContext is NullContext (Dead Code Elimination)
        if (typeof(TContext) != typeof(NullContext))
        {
            // 値はソース範囲のスパンをそのまま渡す。object?[] を組むと 1 コピーにつき
            // 配列 1 本 + 要素数ぶんのボックス化が発生していた。
            _context.OnRangeCopy<T>(_offset + sourceIndex, destination._offset + destinationIndex, length, _bufferId, destination.BufferId, _span.Slice(sourceIndex, length));
        }
        _span.Slice(sourceIndex, length).CopyTo(destination._span.Slice(destinationIndex, length));
    }

    /// <summary>
    /// Returns a new SortSpan that wraps a slice of this span with a different buffer identifier.
    /// </summary>
    /// <param name="start">The starting index of the slice.</param>
    /// <param name="length">The number of elements in the slice.</param>
    /// <param name="bufferId">The buffer identifier for the new SortSpan.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public SortSpan<T, TComparer, TContext> Slice(int start, int length, int bufferId)
        => new SortSpan<T, TComparer, TContext>(_span.Slice(start, length), _context, _comparer, bufferId, _offset + start);

    /// <summary>
    /// Copies a range of elements from this span to a regular Span. (Equivalent to source.Slice(sourceIndex, length).CopyTo(destination.Slice(destinationIndex)).)
    /// </summary>
    /// <param name="sourceIndex">The starting index in the source span.</param>
    /// <param name="destination">The destination Span to copy to.</param>
    /// <param name="destinationIndex">The starting index in the destination span.</param>
    /// <param name="length">The number of elements to copy.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void CopyTo(int sourceIndex, Span<T> destination, int destinationIndex, int length)
    {
        // JIT optimizes this away when TContext is NullContext (Dead Code Elimination)
        if (typeof(TContext) != typeof(NullContext))
        {
            _context.OnRangeCopy<T>(_offset + sourceIndex, destinationIndex, length, _bufferId, -1, _span.Slice(sourceIndex, length));
        }
        _span.Slice(sourceIndex, length).CopyTo(destination.Slice(destinationIndex, length));
    }
    /// <summary>Classifies a cached value for the unobserved natural floating-point comparison path.</summary>
    /// <remarks>After clearing the sign bit, NaN encodings exceed positive infinity.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsNaturalFloatingNaN(T value)
    {
#if NETWASM
        if (typeof(TContext) == typeof(NullContext) && IsNaturalPrimitive)
#else
        if (typeof(TContext) == typeof(NullContext) && _comparer is IComparableComparer)
#endif
        {
            if (typeof(T) == typeof(float)) return (Unsafe.BitCast<T, uint>(value) & 0x7fff_ffffU) > 0x7f80_0000U;
            if (typeof(T) == typeof(double)) return (Unsafe.BitCast<T, ulong>(value) & 0x7fff_ffff_ffff_ffffUL) > 0x7ff0_0000_0000_0000UL;
            if (typeof(T) == typeof(Half)) return (Unsafe.BitCast<T, ushort>(value) & 0x7fff) > 0x7c00;
        }
        return false;
    }

    /// <summary>
    /// Compares with a cached value whose NaN state was prepared by IsNaturalFloatingNaN.
    /// Other comparers and observing contexts retain their ordinary comparison and callbacks.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsElementGreaterThanWithNaNState(int i, T value, bool valueIsNaN, out T element)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareElement(i, value, out element) > 0;
        element = ReadUnobserved(i);
#if NETWASM
        if (IsNaturalPrimitive)
#else
        if (_comparer is IComparableComparer)
#endif
        {
            if (typeof(T) == typeof(float)) return valueIsNaN
                ? !float.IsNaN(Unsafe.BitCast<T, float>(element))
                : Unsafe.BitCast<T, float>(element) > Unsafe.BitCast<T, float>(value);
            if (typeof(T) == typeof(double)) return valueIsNaN
                ? !double.IsNaN(Unsafe.BitCast<T, double>(element))
                : Unsafe.BitCast<T, double>(element) > Unsafe.BitCast<T, double>(value);
            if (typeof(T) == typeof(Half)) return valueIsNaN
                ? !Half.IsNaN(Unsafe.BitCast<T, Half>(element))
                : Unsafe.BitCast<T, Half>(element) > Unsafe.BitCast<T, Half>(value);
        }
        return IsGreaterThan(element, value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsElementLessOrEqual(int i, T value, out T element)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareElement(i, value, out element) <= 0;
        element = ReadUnobserved(i);
        return IsLessOrEqual(element, value);
    }

    /// <summary>Uses a cached NaN classification while preserving other comparison paths.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsElementLessThanWithNaNState(int i, T value, bool valueIsNaN)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareElement(i, value, out _) < 0;
        var element = ReadUnobserved(i);
#if NETWASM
        if (IsNaturalPrimitive)
#else
        if (_comparer is IComparableComparer)
#endif
        {
            if (typeof(T) == typeof(float)) return valueIsNaN ? false : !(Unsafe.BitCast<T, float>(element) >= Unsafe.BitCast<T, float>(value));
            if (typeof(T) == typeof(double)) return valueIsNaN ? false : !(Unsafe.BitCast<T, double>(element) >= Unsafe.BitCast<T, double>(value));
            if (typeof(T) == typeof(Half)) return valueIsNaN ? false : !(Unsafe.BitCast<T, Half>(element) >= Unsafe.BitCast<T, Half>(value));
        }
        return IsLessThan(element, value);
    }

    /// <summary>Uses a cached NaN classification while preserving other comparison paths.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsElementLessOrEqualWithNaNState(int i, T value, bool valueIsNaN)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareElement(i, value, out _) <= 0;
        var element = ReadUnobserved(i);
#if NETWASM
        if (IsNaturalPrimitive)
#else
        if (_comparer is IComparableComparer)
#endif
        {
            if (typeof(T) == typeof(float)) return valueIsNaN ? float.IsNaN(Unsafe.BitCast<T, float>(element)) : !(Unsafe.BitCast<T, float>(element) > Unsafe.BitCast<T, float>(value));
            if (typeof(T) == typeof(double)) return valueIsNaN ? double.IsNaN(Unsafe.BitCast<T, double>(element)) : !(Unsafe.BitCast<T, double>(element) > Unsafe.BitCast<T, double>(value));
            if (typeof(T) == typeof(Half)) return valueIsNaN ? Half.IsNaN(Unsafe.BitCast<T, Half>(element)) : !(Unsafe.BitCast<T, Half>(element) > Unsafe.BitCast<T, Half>(value));
        }
        return IsLessOrEqual(element, value);
    }

    /// <summary>Uses a cached NaN classification while preserving other comparison paths.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsValueLessThanWithNaNState(T value, int i, bool valueIsNaN)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareValue(value, i, out _) < 0;
        var element = ReadUnobserved(i);
#if NETWASM
        if (IsNaturalPrimitive)
#else
        if (_comparer is IComparableComparer)
#endif
        {
            if (typeof(T) == typeof(float)) return valueIsNaN ? !float.IsNaN(Unsafe.BitCast<T, float>(element)) : Unsafe.BitCast<T, float>(value) < Unsafe.BitCast<T, float>(element);
            if (typeof(T) == typeof(double)) return valueIsNaN ? !double.IsNaN(Unsafe.BitCast<T, double>(element)) : Unsafe.BitCast<T, double>(value) < Unsafe.BitCast<T, double>(element);
            if (typeof(T) == typeof(Half)) return valueIsNaN ? !Half.IsNaN(Unsafe.BitCast<T, Half>(element)) : Unsafe.BitCast<T, Half>(value) < Unsafe.BitCast<T, Half>(element);
        }
        return IsLessThan(value, element);
    }

    /// <summary>Uses a cached NaN classification while preserving other comparison paths.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsValueLessOrEqualWithNaNState(T value, int i, bool valueIsNaN)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareValue(value, i, out _) <= 0;
        var element = ReadUnobserved(i);
#if NETWASM
        if (IsNaturalPrimitive)
#else
        if (_comparer is IComparableComparer)
#endif
        {
            if (typeof(T) == typeof(float)) return valueIsNaN ? true : Unsafe.BitCast<T, float>(value) <= Unsafe.BitCast<T, float>(element);
            if (typeof(T) == typeof(double)) return valueIsNaN ? true : Unsafe.BitCast<T, double>(value) <= Unsafe.BitCast<T, double>(element);
            if (typeof(T) == typeof(Half)) return valueIsNaN ? true : Unsafe.BitCast<T, Half>(value) <= Unsafe.BitCast<T, Half>(element);
        }
        return IsLessOrEqual(value, element);
    }

    /// <summary>Uses a cached NaN classification while preserving other comparison paths.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsValueGreaterThanWithNaNState(T value, int i, bool valueIsNaN)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareValue(value, i, out _) > 0;
        var element = ReadUnobserved(i);
#if NETWASM
        if (IsNaturalPrimitive)
#else
        if (_comparer is IComparableComparer)
#endif
        {
            if (typeof(T) == typeof(float)) return valueIsNaN ? false : !(Unsafe.BitCast<T, float>(value) <= Unsafe.BitCast<T, float>(element));
            if (typeof(T) == typeof(double)) return valueIsNaN ? false : !(Unsafe.BitCast<T, double>(value) <= Unsafe.BitCast<T, double>(element));
            if (typeof(T) == typeof(Half)) return valueIsNaN ? false : !(Unsafe.BitCast<T, Half>(value) <= Unsafe.BitCast<T, Half>(element));
        }
        return IsGreaterThan(value, element);
    }

    /// <summary>Uses a cached NaN classification while preserving other comparison paths.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsValueGreaterOrEqualWithNaNState(T value, int i, bool valueIsNaN)
    {
        if (typeof(TContext) != typeof(NullContext)) return ReportCompareValue(value, i, out _) >= 0;
        var element = ReadUnobserved(i);
#if NETWASM
        if (IsNaturalPrimitive)
#else
        if (_comparer is IComparableComparer)
#endif
        {
            if (typeof(T) == typeof(float)) return valueIsNaN ? float.IsNaN(Unsafe.BitCast<T, float>(element)) : !(Unsafe.BitCast<T, float>(value) < Unsafe.BitCast<T, float>(element));
            if (typeof(T) == typeof(double)) return valueIsNaN ? double.IsNaN(Unsafe.BitCast<T, double>(element)) : !(Unsafe.BitCast<T, double>(value) < Unsafe.BitCast<T, double>(element));
            if (typeof(T) == typeof(Half)) return valueIsNaN ? Half.IsNaN(Unsafe.BitCast<T, Half>(element)) : !(Unsafe.BitCast<T, Half>(value) < Unsafe.BitCast<T, Half>(element));
        }
        return IsGreaterOrEqual(value, element);
    }

    /// <summary>Runs an invariant-key loop with a natural-order specialization when available.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void WithPreparedKey<TLoop>(T key, ref TLoop loop)
        where TLoop : struct, IPreparedKeyLoop<T, TComparer, TContext>
    {
#if NETWASM
        if (typeof(TContext) != typeof(NullContext) || !IsNaturalPrimitive ||
#else
        if (typeof(TContext) != typeof(NullContext) || _comparer is not IComparableComparer ||
#endif
            !KeyPreparation<T>.Enabled(TLoop.Kind))
            loop.Run<ComparerKeyOrder>(this, key);
        else if (IsPreparedKeyNaN(key, TLoop.Kind))
            loop.Run<NaNKeyOrder>(this, key);
        else
            loop.Run<NonNaNKeyOrder>(this, key);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsElementLessThan<TOrder>(int i, T key) where TOrder : struct, IKeyOrder
        => typeof(TOrder) == typeof(ComparerKeyOrder) ? IsElementLessThan(i, key)
            : IsElementLessThanWithNaNState(i, key, typeof(TOrder) == typeof(NaNKeyOrder));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsValueLessThan<TOrder>(T key, int i) where TOrder : struct, IKeyOrder
        => typeof(TOrder) == typeof(ComparerKeyOrder) ? IsValueLessThan(key, i)
            : IsValueLessThanWithNaNState(key, i, typeof(TOrder) == typeof(NaNKeyOrder));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsElementLessOrEqual<TOrder>(int i, T key) where TOrder : struct, IKeyOrder
        => typeof(TOrder) == typeof(ComparerKeyOrder) ? IsElementLessOrEqual(i, key)
            : IsElementLessOrEqualWithNaNState(i, key, typeof(TOrder) == typeof(NaNKeyOrder));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static bool IsPreparedKeyNaN(T key, PreparedKeyKind kind)
    {
        if (kind == PreparedKeyKind.BinarySearch && typeof(T) == typeof(float))
            return float.IsNaN(Unsafe.BitCast<T, float>(key));

        // An ordered self-comparison is false only for NaN.
        if (typeof(T) == typeof(float))
        {
            var value = Unsafe.BitCast<T, float>(key);
            var copy = value;
            return !(value >= copy);
        }
        if (typeof(T) == typeof(double))
        {
            var value = Unsafe.BitCast<T, double>(key);
            var copy = value;
            return !(value >= copy);
        }
        if (typeof(T) == typeof(Half)) return Half.IsNaN(Unsafe.BitCast<T, Half>(key));
        return false;
    }
}
