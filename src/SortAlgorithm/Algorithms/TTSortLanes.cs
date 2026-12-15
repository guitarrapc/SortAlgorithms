using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

using SortAlgorithm.Contexts;

namespace SortAlgorithm.Algorithms;

/// <summary>
/// A region of elements that <see cref="TTSort"/>'s network reads and writes: the elements, and for an auxiliary buffer one flag per element
/// that marks padding. Padding stands for a value above every element, as ttsort's 32-bit integer kernels pad with <see cref="int.MaxValue"/>.
/// The input never holds padding, so its flags are empty.
/// </summary>
internal readonly ref struct TTSortMemory<T, TComparer, TContext>
    where TComparer : IComparer<T>
    where TContext : ISortContext
{
    public readonly SortSpan<T, TComparer, TContext> S;
    public readonly Span<bool> Pad;

    public TTSortMemory(SortSpan<T, TComparer, TContext> s, Span<bool> pad)
    {
        S = s;
        Pad = pad;
    }
}

/// <summary>
/// The operations of ttsort's 128-bit NEON kernels on a vector of four lanes, implemented once on <see cref="Vector128{T}"/> and once on
/// four values held one by one (<see cref="TTSortQuad{T}"/>). The kernels in <see cref="TTSort"/> are written once against this interface, so
/// both implementations run the same comparators in the same order.
/// </summary>
internal interface ITTSortLanes<T, TComparer, TContext, TVec>
    where TComparer : IComparer<T>
    where TContext : ISortContext
{
    static abstract TVec Load(in TTSortMemory<T, TComparer, TContext> m, int i);
    static abstract void Store(in TTSortMemory<T, TComparer, TContext> m, int i, TVec v);
    /// <summary>Writes lane <paramref name="lane"/> of <paramref name="v"/> to element <paramref name="i"/>.</summary>
    static abstract void StoreLane(in TTSortMemory<T, TComparer, TContext> m, int i, TVec v, int lane);
    /// <summary>Lanes 0 to <paramref name="count"/> - 1 from the elements at <paramref name="i"/>, padding in the others.</summary>
    static abstract TVec LoadPrefix(in TTSortMemory<T, TComparer, TContext> m, int i, int count);
    /// <summary>Writes lanes 0 to <paramref name="count"/> - 1 to the elements at <paramref name="i"/>.</summary>
    static abstract void StorePrefix(in TTSortMemory<T, TComparer, TContext> m, int i, int count, TVec v);
    /// <summary>Padding in every lane.</summary>
    static abstract TVec Padding { get; }
    /// <summary>Four comparators, lane by lane: the minimum to <paramref name="a"/> and the maximum to <paramref name="b"/>.</summary>
    static abstract void MinMax(in TTSortMemory<T, TComparer, TContext> m, ref TVec a, ref TVec b);
    /// <summary>
    /// A vector of four lanes picked from the eight lanes of <paramref name="a"/> and <paramref name="b"/>: index 0 to 3 is a lane of
    /// <paramref name="a"/>, 4 to 7 a lane of <paramref name="b"/>.
    /// </summary>
    static abstract TVec Pick(TVec a, TVec b, int i0, int i1, int i2, int i3);
    /// <summary>The comparators (0, 2) and (1, 3) within one vector, the minimum to the lower lane.</summary>
    static abstract TVec Halves(in TTSortMemory<T, TComparer, TContext> m, TVec v);
    /// <summary>The comparators (0, 1) and (2, 3) within one vector, the minimum to the lower lane.</summary>
    static abstract TVec Adjacent(in TTSortMemory<T, TComparer, TContext> m, TVec v);
    /// <summary>The comparators (0, 1), minimum to lane 0, and (2, 3), minimum to lane 3, within one vector.</summary>
    static abstract TVec AdjacentOpposite(in TTSortMemory<T, TComparer, TContext> m, TVec v);
}

/// <summary>
/// ttsort's NEON operations on <see cref="Vector128{T}"/> for <c>int</c> and <c>uint</c> in their natural order, padded with the type's
/// maximum. Nothing is observed: <see cref="TTSort"/> runs this only with <see cref="NullContext"/>.
/// </summary>
internal readonly struct TTSortVectorLanes<T, TComparer, TContext> : ITTSortLanes<T, TComparer, TContext, Vector128<T>>
    where TComparer : IComparer<T>
    where TContext : ISortContext
{
    public static Vector128<T> Padding
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => typeof(T) == typeof(int) ? Vector128.Create(int.MaxValue).As<int, T>() : Vector128.Create(uint.MaxValue).As<uint, T>();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Load(in TTSortMemory<T, TComparer, TContext> m, int i) => Vector128.LoadUnsafe(ref m.S.BlockRef(i));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Store(in TTSortMemory<T, TComparer, TContext> m, int i, Vector128<T> v) => v.StoreUnsafe(ref m.S.BlockRef(i));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void StoreLane(in TTSortMemory<T, TComparer, TContext> m, int i, Vector128<T> v, int lane) => m.S.BlockRef(i) = v.GetElement(lane);

    public static Vector128<T> LoadPrefix(in TTSortMemory<T, TComparer, TContext> m, int i, int count)
    {
        if (count >= 4) return Load(m, i);
        var v = Padding;
        for (var k = 0; k < count; k++) v = v.WithElement(k, m.S.BlockRef(i + k));
        return v;
    }

    public static void StorePrefix(in TTSortMemory<T, TComparer, TContext> m, int i, int count, Vector128<T> v)
    {
        if (count >= 4)
        {
            Store(m, i, v);
            return;
        }
        for (var k = 0; k < count; k++) m.S.BlockRef(i + k) = v.GetElement(k);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void MinMax(in TTSortMemory<T, TComparer, TContext> m, ref Vector128<T> a, ref Vector128<T> b)
    {
        var lo = Vector128.Min(a, b);
        b = Vector128.Max(a, b);
        a = lo;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Pick(Vector128<T> a, Vector128<T> b, int i0, int i1, int i2, int i3)
    {
        var ai = a.AsInt32();
        var bi = b.AsInt32();
        if (i0 < 4 && i1 < 4 && i2 < 4 && i3 < 4) return Vector128.Shuffle(ai, Vector128.Create(i0, i1, i2, i3)).As<int, T>();
        if (i0 >= 4 && i1 >= 4 && i2 >= 4 && i3 >= 4) return Vector128.Shuffle(bi, Vector128.Create(i0 & 3, i1 & 3, i2 & 3, i3 & 3)).As<int, T>();
        var fromB = Vector128.Create(i0 >= 4 ? -1 : 0, i1 >= 4 ? -1 : 0, i2 >= 4 ? -1 : 0, i3 >= 4 ? -1 : 0);
        var indices = Vector128.Create(i0 & 3, i1 & 3, i2 & 3, i3 & 3);
        return Vector128.ConditionalSelect(fromB, Vector128.Shuffle(bi, indices), Vector128.Shuffle(ai, indices)).As<int, T>();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Halves(in TTSortMemory<T, TComparer, TContext> m, Vector128<T> v)
    {
        var p = Pick(v, v, 2, 3, 0, 1);
        return Pick(Vector128.Min(v, p), Vector128.Max(v, p), 0, 1, 6, 7);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> Adjacent(in TTSortMemory<T, TComparer, TContext> m, Vector128<T> v)
    {
        var p = Pick(v, v, 1, 0, 3, 2);
        return Pick(Vector128.Min(v, p), Vector128.Max(v, p), 0, 5, 2, 7);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<T> AdjacentOpposite(in TTSortMemory<T, TComparer, TContext> m, Vector128<T> v)
    {
        var p = Pick(v, v, 1, 0, 3, 2);
        return Pick(Vector128.Min(v, p), Vector128.Max(v, p), 0, 4, 6, 2);
    }
}

/// <summary>Four values held one by one, each either an element or padding (bit k of <see cref="PadMask"/>).</summary>
internal struct TTSortQuad<T>
{
    public T E0, E1, E2, E3;
    public int PadMask;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly T Get(int lane) => lane switch { 0 => E0, 1 => E1, 2 => E2, _ => E3 };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Set(int lane, T value, bool pad)
    {
        switch (lane)
        {
            case 0: E0 = value; break;
            case 1: E1 = value; break;
            case 2: E2 = value; break;
            default: E3 = value; break;
        }
        PadMask = pad ? PadMask | (1 << lane) : PadMask & ~(1 << lane);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool IsPad(int lane) => ((PadMask >> lane) & 1) != 0;
}

/// <summary>
/// ttsort's NEON operations on four values held one by one, for every type, comparer and context. Each comparator between two elements is one
/// comparison of held values; a comparator with padding compares nothing, since padding is above every element. A vector instruction that
/// compares a vector with a permutation of itself computes each pair twice; here each pair is compared once.
/// </summary>
internal readonly struct TTSortQuadLanes<T, TComparer, TContext> : ITTSortLanes<T, TComparer, TContext, TTSortQuad<T>>
    where TComparer : IComparer<T>
    where TContext : ISortContext
{
    public static TTSortQuad<T> Padding => new() { PadMask = 0b1111 };

    public static TTSortQuad<T> Load(in TTSortMemory<T, TComparer, TContext> m, int i) => LoadPrefix(m, i, 4);

    public static void Store(in TTSortMemory<T, TComparer, TContext> m, int i, TTSortQuad<T> v) => StorePrefix(m, i, 4, v);

    public static void StoreLane(in TTSortMemory<T, TComparer, TContext> m, int i, TTSortQuad<T> v, int lane) => StoreOne(m, i, v, lane);

    public static TTSortQuad<T> LoadPrefix(in TTSortMemory<T, TComparer, TContext> m, int i, int count)
    {
        var v = Padding;
        for (var k = 0; k < 4 && k < count; k++)
        {
            if (m.Pad.Length != 0 && m.Pad[i + k]) continue;
            v.Set(k, m.S.Read(i + k), pad: false);
        }
        return v;
    }

    public static void StorePrefix(in TTSortMemory<T, TComparer, TContext> m, int i, int count, TTSortQuad<T> v)
    {
        for (var k = 0; k < 4 && k < count; k++) StoreOne(m, i + k, v, k);
    }

    static void StoreOne(in TTSortMemory<T, TComparer, TContext> m, int i, TTSortQuad<T> v, int lane)
    {
        if (v.IsPad(lane))
        {
            m.Pad[i] = true;
            return;
        }
        if (m.Pad.Length != 0) m.Pad[i] = false;
        m.S.Write(i, v.Get(lane));
    }

    public static void MinMax(in TTSortMemory<T, TComparer, TContext> m, ref TTSortQuad<T> a, ref TTSortQuad<T> b)
    {
        for (var k = 0; k < 4; k++) Exchange(m, ref a, k, ref b, k);
    }

    public static TTSortQuad<T> Pick(TTSortQuad<T> a, TTSortQuad<T> b, int i0, int i1, int i2, int i3)
    {
        var r = default(TTSortQuad<T>);
        Take(ref r, 0, a, b, i0);
        Take(ref r, 1, a, b, i1);
        Take(ref r, 2, a, b, i2);
        Take(ref r, 3, a, b, i3);
        return r;
    }

    public static TTSortQuad<T> Halves(in TTSortMemory<T, TComparer, TContext> m, TTSortQuad<T> v)
    {
        Exchange(m, ref v, 0, 2);
        Exchange(m, ref v, 1, 3);
        return v;
    }

    public static TTSortQuad<T> Adjacent(in TTSortMemory<T, TComparer, TContext> m, TTSortQuad<T> v)
    {
        Exchange(m, ref v, 0, 1);
        Exchange(m, ref v, 2, 3);
        return v;
    }

    public static TTSortQuad<T> AdjacentOpposite(in TTSortMemory<T, TComparer, TContext> m, TTSortQuad<T> v)
    {
        Exchange(m, ref v, 0, 1);
        Exchange(m, ref v, 3, 2);
        return v;
    }

    static void Take(ref TTSortQuad<T> r, int lane, in TTSortQuad<T> a, in TTSortQuad<T> b, int index)
    {
        if (index < 4) r.Set(lane, a.Get(index), a.IsPad(index));
        else r.Set(lane, b.Get(index - 4), b.IsPad(index - 4));
    }

    /// <summary>The comparator between lanes <paramref name="lo"/> and <paramref name="hi"/> of one quad, the minimum to <paramref name="lo"/>.</summary>
    static void Exchange(in TTSortMemory<T, TComparer, TContext> m, ref TTSortQuad<T> v, int lo, int hi)
    {
        var a = v;
        var b = v;
        Exchange(m, ref a, lo, ref b, hi);
        v.Set(lo, a.Get(lo), a.IsPad(lo));
        v.Set(hi, b.Get(hi), b.IsPad(hi));
    }

    /// <summary>The comparator between lane <paramref name="la"/> of <paramref name="a"/> and lane <paramref name="lb"/> of <paramref name="b"/>, the minimum to <paramref name="a"/>.</summary>
    static void Exchange(in TTSortMemory<T, TComparer, TContext> m, ref TTSortQuad<T> a, int la, ref TTSortQuad<T> b, int lb)
    {
        var padA = a.IsPad(la);
        var padB = b.IsPad(lb);
        if (padB) return;
        var x = a.Get(la);
        var y = b.Get(lb);
        if (padA || m.S.IsGreaterThan(x, y))
        {
            a.Set(la, y, pad: false);
            b.Set(lb, x, padA);
        }
    }
}
