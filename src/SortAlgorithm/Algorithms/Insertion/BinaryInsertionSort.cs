using SortAlgorithm.Contexts;
using System.Runtime.CompilerServices;

namespace SortAlgorithm.Algorithms;

/// <summary>
/// 挿入位置を二分探索で決定することで、通常の挿入ソートの比較回数を O(n log n) に削減した安定ソートアルゴリズムです。
/// ただし、要素のシフト操作は依然として O(n^2) であるため、全体の時間計算量は O(n^2) となります。
/// <br/>
/// Uses binary search to determine the insertion position, reducing comparison count to O(n log n) compared to traditional insertion sort.
/// However, element shifting remains O(n^2), so overall time complexity is still O(n^2). Stable sort algorithm.
/// </summary>
/// <remarks>
/// <para><strong>Theoretical Conditions for Correct Binary Insertion Sort:</strong></para>
/// <list type="number">
/// <item><description><strong>Binary Search for Insertion Position:</strong> For each element at position i (from 1 to n-1),
/// perform binary search in the sorted range [0..i) to find the correct insertion position.
/// The search must maintain stability by placing equal elements after existing ones (using &lt;= comparison).</description></item>
/// <item><description><strong>Stable Insertion:</strong> When inserting element at position pos, shift all elements in range [pos..i-1]
/// one position to the right, then place the element at position pos. This preserves the relative order of equal elements.</description></item>
/// <item><description><strong>Empty Shift for Elements Already in Place:</strong> If binary search returns pos == i, the element is already
/// in the correct position, so nothing is shifted or written. The search that found pos still costs about log₂ i comparisons,
/// so this alone does not make sorted input linear.</description></item>
/// </list>
/// <para><strong>Performance Characteristics:</strong></para>
/// <list type="bullet">
/// <item><description>Family      : Insertion</description></item>
/// <item><description>Stable      : Yes (binary search uses &lt;= to preserve order of equal elements)</description></item>
/// <item><description>In-place    : Yes (O(1) auxiliary space, only temp variable for element being inserted)</description></item>
/// <item><description>Best case   : O(n log n) - Already sorted input moves nothing, but every element is still binary-searched: Σ(i=1 to n-1) ⌊log₂(i+1)⌋ comparisons</description></item>
/// <item><description>Average case: O(n²) - Comparisons: O(n log n), Shifts: O(n²) dominate overall complexity</description></item>
/// <item><description>Worst case  : O(n²) - Reverse sorted array, maximum shifts for each element</description></item>
/// <item><description>Comparisons : O(n log n) - the search over the i sorted elements costs ⌊log₂(i+1)⌋ or ⌈log₂(i+1)⌉ comparisons; sorted input takes the lower count for every element and reverse-sorted input the upper one, about n log₂ n in all</description></item>
/// <item><description>Swaps       : 0 - insertion shifts elements one position and drops the held value into the gap; nothing is exchanged</description></item>
/// <item><description>Index Reads : O(n²) - one per element for the held value, one per comparison, and one per shifted element, up to n(n-1)/2 of them on reverse-sorted input</description></item>
/// <item><description>Index Writes: O(n²) - an element that moves shifts up to i elements and is then written into the gap: n(n-1)/2 + (n - 1) on reverse-sorted input</description></item>
/// <item><description>Space       : O(1) - only the temp variable holding the element being inserted</description></item>
/// </list>
/// <para><strong>Comparison with Standard Insertion Sort:</strong></para>
/// <list type="bullet">
/// <item><description>Insertion Sort: O(n²) comparisons, O(n²) writes - Linear search for insertion position</description></item>
/// <item><description>Binary Insertion Sort: O(n log n) comparisons, O(n²) writes - Binary search reduces comparisons but not writes</description></item>
/// <item><description>Practical benefit: More significant when comparisons are expensive (e.g., string comparison, complex objects)</description></item>
/// </list>
/// <para><strong>Implementation Notes:</strong></para>
/// <list type="bullet">
/// <item><description>Shift strategy: Under <c>NullContext</c> a shift of at least 32 elements becomes a single overlapping
/// block move (memmove); shorter shifts, and every shift under an observing context, stay element-by-element so the
/// shift remains visible one element at a time. Both perform the same number of element reads and writes.</description></item>
/// <item><description>Why the threshold: measured on int arrays, an unconditional block move was much faster for
/// shift-heavy patterns at n=1024, but slower for <c>TimSort</c>, which only ever calls this sort on ranges of
/// minRun (32-64) where shifts average roughly minRun/4. Gating on the shift length keeps the large-input win without
/// the short-shift regression.</description></item>
/// </list>
/// <para><strong>History:</strong></para>
/// <para>Like straight insertion, it goes back to John Mauchly's 1946 Moore School lecture, the first published discussion of
/// computer sorting, where Knuth (TAOCP Vol. 3, p. 82) says insertion sorting "was mentioned". That is a first mention, not a
/// claim of invention.</para>
/// <para><strong>Reference:</strong></para>
/// <para>Wiki: https://en.wikipedia.org/wiki/Insertion_sort</para>
/// </remarks>
public static class BinaryInsertionSort
{
    /// <summary>
    /// Whether this algorithm preserves the relative order of elements that compare equal.
    /// </summary>
    /// <remarks>Verified by BinaryInsertionSortTests, which derives from StableSortTestsBase.</remarks>
    public static bool IsStable => true;

    // Buffer identifiers for visualization
    private const int BUFFER_MAIN = 0;       // Main input array

    // Minimum shift length that goes through a block move instead of the element-wise loop.
    // Below this, Buffer.Memmove's call overhead plus the two Span.Slice bounds checks cost more
    // than simply copying the elements one at a time. See the Implementation Notes on this type
    // for the measurement this value came from.
    private const int ShiftBlockMoveThreshold = 32;

    /// <summary>
    /// Sorts the elements in the specified span in ascending order using the default comparer.
    /// Uses NullContext for zero-overhead fast path.
    /// </summary>
    /// <typeparam name="T">The type of elements in the span. Must implement <see cref="IComparable{T}"/>.</typeparam>
    /// <param name="span">The span of elements to sort in place.</param>
    public static void Sort<T>(Span<T> span) where T : IComparable<T>
        => Sort(span, 0, span.Length, new ComparableComparer<T>(), NullContext.Default);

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
        => Sort(span, 0, span.Length, new ComparableComparer<T>(), context);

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
        => Sort(span, 0, span.Length, comparer, context);

    /// <summary>
    /// Sorts the subrange [first..last) using the provided comparer and sort context.
    /// </summary>
    /// <typeparam name="T">The type of elements in the span. Must implement <see cref="IComparable{T}"/>.</typeparam>
    /// <typeparam name="TContext">The type of the sort context.</typeparam>
    /// <param name="span">The span of elements to sort. The elements within this span will be reordered in place.</param>
    /// <param name="first">The inclusive start index of the range to sort.</param>
    /// <param name="last">The exclusive end index of the range to sort.</param>
    /// <param name="context">The sort context that defines the sorting strategy or options to use during the operation. Cannot be null.</param>
    public static void Sort<T, TContext>(Span<T> span, int first, int last, TContext context)
        where T : IComparable<T>
        where TContext : ISortContext
        => Sort(span, first, last, new ComparableComparer<T>(), context);

    /// <summary>
    /// Sorts the subrange [first..last) using the provided comparer and sort context.
    /// This is the full-control version with explicit TContext type parameter.
    /// </summary>
    /// <typeparam name="T">The type of elements in the span.</typeparam>
    /// <typeparam name="TComparer">The type of comparer to use for element comparisons.</typeparam>
    /// <typeparam name="TContext">The type of context for tracking operations.</typeparam>
    /// <param name="span">The span containing elements to sort.</param>
    /// <param name="first">The inclusive start index of the range to sort.</param>
    /// <param name="last">The exclusive end index of the range to sort.</param>
    /// <param name="comparer">The comparer used to compare elements.</param>
    /// <param name="context">The sort context for tracking statistics and observations.</param>
    public static void Sort<T, TComparer, TContext>(Span<T> span, int first, int last, TComparer comparer, TContext context)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        ArgumentOutOfRangeException.ThrowIfNegative(first);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(last, span.Length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(first, last);

        if (last - first <= 1) return;

        var s = new SortSpan<T, TComparer, TContext>(span, context, comparer, BUFFER_MAIN);
        SortCore(s, first, last, first);
    }

    /// <summary>
    /// Sorts the subrange [first..last) using the provided sort context.
    /// Elements in [first..start) are assumed to already be sorted.
    /// This is useful for hybrid algorithms that pre-sort a portion of the array.
    /// </summary>
    /// <typeparam name="T">The type of elements in the span.</typeparam>
    /// <typeparam name="TComparer">The type of comparer to use for element comparisons.</typeparam>
    /// <typeparam name="TContext">The type of context for tracking operations.</typeparam>
    /// <param name="s">The SortSpan wrapping the span to sort.</param>
    /// <param name="first">The inclusive start index of the sorted range.</param>
    /// <param name="last">The exclusive end index of the range to sort.</param>
    /// <param name="start">The position from which to start inserting elements. Elements before this are already sorted.</param>
    internal static void SortCore<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int first, int last, int start)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        // If 'start' equals 'first', move it forward to begin insertion from the next element
        if (start == first)
            start++;

        // Read/Write/Compare report through the span they were given, so a caller that hands this core
        // a slice already gets its own Offset and BufferId on every element operation. Phases and roles
        // must use the same coordinates; a raw index or a hard-coded BUFFER_MAIN would name a different
        // element. TimSort passes the whole span today, which makes the two agree only by coincidence.
        for (var i = start; i < last; i++)
        {
            s.Context.OnPhase(SortPhase.BinaryInsertionPass, s.Offset + i, s.Offset + first, s.Offset + last - 1);
            s.Context.OnRole(s.Offset + i, s.BufferId, RoleType.RightPointer);

            var tmp = s.Read(i);

            // Find the insertion position using binary search in the sorted range [first..i)
            var pos = BinarySearch(s, tmp, first, i);

            // Only perform shift and write if the element needs to move
            // Optimization: if pos == i, element is already in correct position
            if (pos != i)
            {
                // Shift elements [pos..i-1] one position to the right to make room.
                // The typeof check is a JIT constant per instantiation, so exactly one arm survives.
                if (typeof(TContext) == typeof(NullContext) && i - pos >= ShiftBlockMoveThreshold)
                {
                    // No observer and a long enough run: shift as a single overlapping block move.
                    // SortSpan.CopyTo forwards to Span<T>.CopyTo, which is a memmove and handles the
                    // overlap. Element counts are unchanged (length reads + length writes); only the
                    // per-element granularity is lost, which no consumer can see under NullContext.
                    s.CopyTo(pos, s, pos + 1, i - pos);
                }
                else
                {
                    // Short shift, or an observing context. The loop keeps one read and one write per
                    // shifted element, so a visualization still renders the shift element by element.
                    for (var j = i - 1; j >= pos; j--)
                    {
                        s.Write(j + 1, s.Read(j));
                    }
                }

                // Insert the element at its correct position
                s.Write(pos, tmp);
            }
            s.Context.OnRole(s.Offset + i, s.BufferId, RoleType.None);
        }
    }

    /// <summary>
    /// Performs a stable binary search in the sorted range [first..index) to find the insertion point for the given value.
    /// Returns the position where the value should be inserted to maintain sort order and stability.
    /// </summary>
    /// <typeparam name="T">The type of elements being compared.</typeparam>
    /// <typeparam name="TComparer">The type of comparer to use for element comparisons.</typeparam>
    /// <typeparam name="TContext">The type of context for tracking operations.</typeparam>
    /// <param name="s">The SortSpan containing the elements to search.</param>
    /// <param name="tmp">The value to find the insertion position for.</param>
    /// <param name="first">The inclusive start index of the sorted range to search.</param>
    /// <param name="index">The exclusive end index of the sorted range to search.</param>
    /// <returns>The index where the value should be inserted. If equal elements exist, returns position after them (stable).</returns>
    /// <remarks>
    /// Uses the condition `s.Compare(mid, tmp) &lt;= 0` to ensure stability:
    /// When the element at mid equals tmp, we continue searching to the right (left = mid + 1),
    /// ensuring that tmp is inserted after all equal elements, preserving their original order.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int BinarySearch<T, TComparer, TContext>(in SortSpan<T, TComparer, TContext> s, T tmp, int first, int index)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        // Only a float key is prepared (its NaN state is tested once per search). Every other type compares through the comparer
        // order, which WithPreparedKey would choose anyway, so it searches directly: WithPreparedKey takes the loop by reference,
        // and NetWasm then keeps the loop's bounds in memory and loads and stores them at every step.
        if (!KeyPreparation<T>.Enabled(PreparedKeyKind.BinarySearch))
            return Search<T, TComparer, TContext, ComparerKeyOrder>(s, tmp, first, index);

        var search = new BinarySearchLoop<T, TComparer, TContext> { Left = first, Right = index };
        s.WithPreparedKey(tmp, ref search);
        return search.Left;
    }

    /// <summary>
    /// Returns the first index in [<paramref name="left"/>..<paramref name="right"/>) whose element is greater than
    /// <paramref name="key"/>, or <paramref name="right"/> if there is none. The bounds are locals: NetWasm keeps a variable whose
    /// address is taken in memory.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static int Search<T, TComparer, TContext, TOrder>(in SortSpan<T, TComparer, TContext> s, T key, int left, int right)
        where TComparer : IComparer<T>
        where TContext : ISortContext
        where TOrder : struct, IKeyOrder
    {
        while (left < right)
        {
            var mid = GetMidpoint(left, right);
            if (s.IsElementLessOrEqual<TOrder>(mid, key))
            {
                left = mid + 1;
            }
            else
            {
                right = mid;
            }
        }
        return left;
    }

    /// <summary>Returns the midpoint of two nonnegative indices.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int GetMidpoint(int left, int right)
    {
        // The unsigned sum fits even when the signed sum would overflow.
        return (int)(((uint)left + (uint)right) >> 1);
    }

    struct BinarySearchLoop<T, TComparer, TContext> : IPreparedKeyLoop<T, TComparer, TContext>
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        public static PreparedKeyKind Kind => PreparedKeyKind.BinarySearch;
        public int Left;
        public int Right;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Run<TOrder>(SortSpan<T, TComparer, TContext> s, T key)
            where TOrder : struct, IKeyOrder
            => Left = Search<T, TComparer, TContext, TOrder>(s, key, Left, Right);
    }
}
