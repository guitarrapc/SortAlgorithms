using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

using SortAlgorithm.Contexts;

namespace SortAlgorithm.Algorithms;

/// <summary>
/// ttsort（Totomanov, 2026）の 128 ビット SIMD の比較器網で並べ替えます。配列を 4 列の行とみなして各列を縦に整列し、行どうしの比較器と列のマージを経て
/// 転置で行の順に戻す VPM-Sort を、2 の冪の長さの核にします。それ以外の長さは、2 の冪の部分を逆順に整列した残りと合わせて Lang 式のマージで
/// つなぐか、上限を番兵で埋めた 2 の冪の長さとして整列します。どの入力でも同じ比較器を同じ順に実行します。
/// <br/>
/// ttsort (Totomanov, 2026) sorting network for 128-bit SIMD. Its core for power-of-two lengths is VPM-Sort: the array is read as rows of four
/// columns, each column is sorted vertically, rows are compared with their mirror rows and the columns merged, and a transpose writes the
/// result back in row order. Other lengths sort a power-of-two part descending and the rest ascending and join them with Lang-style merges, or
/// sort as a power of two padded with values above every element. Every input runs the same comparators in the same order.
/// </summary>
/// <remarks>
/// <para><strong>Theoretical Conditions for Correct ttsort:</strong></para>
/// <list type="number">
/// <item><description><strong>Same Network as ttsort:</strong> The comparators, their order and the lane permutations between them are those of
/// ttsort's ARM64 NEON backend for 32-bit integers (src/ttsort_neon.c with src/ttsort_vpm.inc and src/ttsort_merge.inc, version 0.1.0, built
/// with its default stack budget). ttsort states Lean 4 proofs of its networks for all sizes and checks its compiled NEON code for int32 against
/// them at n = 256, 512 and 1024. The network here is checked against ttsort's own code, run under a scalar emulation of NEON, comparator by
/// comparator.</description></item>
/// <item><description><strong>Descending Parts:</strong> ttsort sorts some parts descending by complementing 32-bit integers before and after an
/// ascending kernel. This implementation runs the same kernel with each comparator's outputs exchanged, which leaves every element where
/// ttsort leaves it and works for every element type.</description></item>
/// <item><description><strong>Padding:</strong> Where ttsort pads with <see cref="int.MaxValue"/>, padding here stands for a value above every
/// element. A comparator between an element and padding moves the element to the lower output without comparing, so padding never reaches the
/// first n positions.</description></item>
/// </list>
/// <para><strong>Performance Characteristics:</strong></para>
/// <list type="bullet">
/// <item><description>Family      : Network Sort / Merge</description></item>
/// <item><description>Stable      : No (comparators join distant positions; equal keys may change order)</description></item>
/// <item><description>In-place    : No (buffers of at most 4096 and 1024 elements, independent of n; O(log n) recursion stack)</description></item>
/// <item><description>Best case   : Θ(n log² n) - the network runs the same comparators on every input</description></item>
/// <item><description>Average case: Θ(n log² n) - the same comparators as the best case</description></item>
/// <item><description>Worst case  : Θ(n log² n) - the same comparators as the best case</description></item>
/// <item><description>Comparisons : Θ(n log² n) - one per comparator between two elements; comparators with padding compare nothing</description></item>
/// <item><description>Swaps       : 0 - comparators write their minimum and maximum instead of exchanging</description></item>
/// <item><description>Index Reads : Θ(n log² n) - every kernel loads its rows, works in registers and stores them</description></item>
/// <item><description>Index Writes: Θ(n log² n) - every kernel stores each row it loaded</description></item>
/// <item><description>Space       : O(log n) - the recursion stack, beside a transpose buffer of at most 4096 elements and a padded copy of 1024</description></item>
/// </list>
/// <para><strong>Implementation Notes:</strong></para>
/// <para>Unobserved <c>int</c> and <c>uint</c> in their natural order run the network on <see cref="Vector128{T}"/>, padding with the type's
/// maximum. Every other type, comparer and context runs the same network on four values held one by one and announces each element read,
/// write and comparison; the values a kernel holds between its loads and its stores are compared as held values. Buffer 1 is VPM-Sort's
/// transpose buffer and buffer 2 the padded copy; reads and writes of padding are not announced.</para>
/// <para><strong>Reference:</strong></para>
/// <para>A. Totomanov, ttsort: https://github.com/sortforge/ttsort</para>
/// <para>H. W. Lang, "Bitonic sorting network for n not a power of 2", 1998: https://hwlang.de/algorithmen/sortieren/bitonic/oddn.htm</para>
/// </remarks>
public static class TTSort
{
    /// <summary>
    /// Whether this algorithm preserves the relative order of elements that compare equal.
    /// </summary>
    /// <remarks>Verified by TTSortTests, which derives from SortTestsBase.</remarks>
    public static bool IsStable => false;

    // Buffer identifiers for visualization
    private const int BUFFER_MAIN = 0;       // Main input array
    private const int BUFFER_TRANSPOSE = 1;  // VPM-Sort's transpose buffer
    private const int BUFFER_PADDED = 2;     // Padded copy for lengths ttsort pads to a power of two

    const int TransposeCapacity = 4096;
    const int PaddedCapacity = 1024;

    /// <summary>
    /// Sorts the elements in the specified span in ascending order using the default comparer.
    /// Uses NullContext for zero-overhead fast path.
    /// </summary>
    /// <typeparam name="T">The type of elements in the span. Must implement <see cref="IComparable{T}"/>.</typeparam>
    /// <param name="span">The span of elements to sort in place.</param>
    public static void Sort<T>(Span<T> span) where T : IComparable<T>
        => Sort(span, new ComparableComparer<T>(), NullContext.Default);

    /// <summary>
    /// Sorts the elements in the specified span using the provided sort context.
    /// </summary>
    /// <typeparam name="T">The type of elements in the span. Must implement <see cref="IComparable{T}"/>.</typeparam>
    /// <typeparam name="TContext">The type of the sort context.</typeparam>
    /// <param name="span">The span of elements to sort. The elements within this span will be reordered in place.</param>
    /// <param name="context">The sort context that defines the sorting strategy or options to use during the operation. Cannot be null.</param>
    public static void Sort<T, TContext>(Span<T> span, TContext context)
        where T : IComparable<T>
        where TContext : ISortContext
        => Sort(span, new ComparableComparer<T>(), context);

    /// <summary>
    /// Sorts the elements in the specified span using the provided comparer and sort context.
    /// </summary>
    /// <typeparam name="T">The type of elements in the span.</typeparam>
    /// <typeparam name="TComparer">The type of the comparer</typeparam>
    /// <typeparam name="TContext">The type of the sort context.</typeparam>
    /// <param name="span">The span of elements to sort. The elements within this span will be reordered in place.</param>
    /// <param name="comparer">The comparer to use for element comparisons.</param>
    /// <param name="context">The sort context that defines the sorting strategy or options to use during the operation. Cannot be null.</param>
    public static void Sort<T, TComparer, TContext>(Span<T> span, TComparer comparer, TContext context)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        var n = span.Length;
        if (n <= 1) return;

        var s = new SortSpan<T, TComparer, TContext>(span, context, comparer, BUFFER_MAIN);

        // Sizes ttsort's own stack buffers would have for this n: VPM-Sort transposes at most 4096 elements, and the padded lengths are at
        // most 1024. Both are needed only from n = 193, the first padded length.
        var transposeLength = n >= 193 ? Math.Min(TransposeCapacity, (int)BitOperations.RoundUpToPowerOf2((uint)n)) : 0;
        var paddedLength = n >= 193 ? PaddedCapacity : 0;
        var transpose = transposeLength > 0 ? ArrayPool<T>.Shared.Rent(transposeLength) : [];
        var padded = paddedLength > 0 ? ArrayPool<T>.Shared.Rent(paddedLength) : [];
        try
        {
            var t = new SortSpan<T, TComparer, TContext>(transpose.AsSpan(0, transposeLength), context, comparer, BUFFER_TRANSPOSE);
            var p = new SortSpan<T, TComparer, TContext>(padded.AsSpan(0, paddedLength), context, comparer, BUFFER_PADDED);
            if (typeof(TContext) == typeof(NullContext) && IsVectorizable<T, TComparer>() && Vector128.IsHardwareAccelerated)
            {
                TTSortNetwork<T, TComparer, TContext, TTSortVectorLanes<T, TComparer, TContext>, Vector128<T>>.Sort(
                    new(s, []), 0, n, new(t, []), new(p, []));
                return;
            }

            var transposePad = transposeLength > 0 ? ArrayPool<bool>.Shared.Rent(transposeLength) : [];
            var paddedPad = paddedLength > 0 ? ArrayPool<bool>.Shared.Rent(paddedLength) : [];
            try
            {
                TTSortNetwork<T, TComparer, TContext, TTSortQuadLanes<T, TComparer, TContext>, TTSortQuad<T>>.Sort(
                    new(s, []), 0, n, new(t, transposePad.AsSpan(0, transposeLength)), new(p, paddedPad.AsSpan(0, paddedLength)));
            }
            finally
            {
                if (transposePad.Length > 0) ArrayPool<bool>.Shared.Return(transposePad);
                if (paddedPad.Length > 0) ArrayPool<bool>.Shared.Return(paddedPad);
            }
        }
        finally
        {
            if (transpose.Length > 0) ArrayPool<T>.Shared.Return(transpose, RuntimeHelpers.IsReferenceOrContainsReferences<T>());
            if (padded.Length > 0) ArrayPool<T>.Shared.Return(padded, RuntimeHelpers.IsReferenceOrContainsReferences<T>());
        }
    }

    /// <summary>
    /// Whether the vector path can run on <typeparamref name="T"/>: <c>int</c> or <c>uint</c> ordered by its natural order.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsVectorizable<T, TComparer>()
        => typeof(TComparer).IsValueType && default(TComparer) is IComparableComparer &&
            (typeof(T) == typeof(int) || typeof(T) == typeof(uint));
}
