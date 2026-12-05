using SortAlgorithm.Contexts;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace SortAlgorithm.Algorithms;


/// <summary>
/// LLVM libc++ std::sort implementation in C#.
/// Implements Introsort algorithm combining quicksort, heapsort, and insertion sort
/// with advanced optimizations including Tukey's ninther, sorting networks, and
/// detection of already-partitioned data.
/// </summary>
/// <remarks>
/// <para><strong>Algorithm Overview:</strong></para>
/// <list type="bullet">
/// <item><description>Introsort: QuickSort with libc++'s heap fallback (__partial_sort: make_heap, then sort_heap with Floyd's sift) at depth limit</description></item>
/// <item><description>Sorting Networks: Optimized 2-5 element sorts (branchless cmov-style variants for primitive types with natural ordering)</description></item>
/// <item><description>Insertion Sort: For small subarrays (< 24 elements)</description></item>
/// <item><description>Tukey's Ninther: Advanced pivot selection for arrays longer than 128</description></item>
/// <item><description>Partition Optimizations: Equal element handling, already-partitioned detection</description></item>
/// <item><description>Bitset Partition: For primitive types with the natural-order comparer (the analog of libc++'s
/// __use_branchless_sort), partitioning uses 64-element blocks whose comparison outcomes are packed into ulong
/// bitsets, with swap positions extracted via TrailingZeroCount + blsr. This is the BlockQuicksort-derived
/// branchless partition libc++ applies to arithmetic types with default comparators; other types and custom
/// comparers use the generic Hoare-style partition.</description></item>
/// </list>
/// <para><strong>Performance Characteristics:</strong></para>
/// <list type="bullet">
/// <item><description>Family      : Hybrid (Partition (base) + Heap + Insertion)</description></item>
/// <item><description>Stable      : No (partitioning and heapsort are unstable)</description></item>
/// <item><description>In-place    : Yes (O(log n) recursion stack, no additional arrays allocated)</description></item>
/// <item><description>Best case   : O(n) - Already sorted with partition detection</description></item>
/// <item><description>Average case: O(n log n) - Typical random data</description></item>
/// <item><description>Worst case  : O(n log n) - Guaranteed by HeapSort fallback</description></item>
/// <item><description>Comparisons : Θ(n log n) average, O(n log n) worst - introsort's quicksort phase bounded by the heapsort fallback</description></item>
/// <item><description>Swaps       : O(n log n) - the partitions exchange misplaced pairs and the sorting networks exchange out-of-order pairs; the heap fallback moves elements through holes and swaps nothing</description></item>
/// <item><description>Index Reads : Θ(n log n) - every partition level reads each element of the range it splits</description></item>
/// <item><description>Index Writes: O(n log n) - each swap writes two positions; pivot placement, the insertion shifts, the branchless networks' unconditional stores and the heap fallback's hole moves add their own writes</description></item>
/// <item><description>Space       : O(log n) - Recursion stack depth</description></item>
/// </list>
/// <para><strong>Comparer contract:</strong></para>
/// <para>The scans of the generic partitions and the unguarded insertion sort stop at elements that earlier comparisons put in their way,
/// which only a consistent comparer guarantees. Element access is unchecked, so those cursors are also checked against their range. The
/// natural order of a primitive type is always consistent, and the checks are compiled out for it. The bitset partition runs only under
/// that order. A comparer that is not a consistent total order can make the sort throw <see cref="InvalidOperationException"/>. Either way
/// the range keeps its elements, in an unspecified order, and nothing outside the range is read or written.</para>
/// <para><strong>History:</strong></para>
/// <para>libc++'s <c>std::sort</c> was not an introsort from the start. The initial import by Howard Hinnant (2010) was a quicksort
/// without a depth limit or a heapsort fallback. The introsort fallback this port follows was added by Nilay Vaish in 2021
/// ("[libc++] Add introsort to avoid O(n^2) behavior"), which is the year the registry gives this variant.</para>
/// <para><strong>Reference:</strong></para>
/// <para>LLVM libc++: https://github.com/llvm/llvm-project/blob/llvmorg-21.1.8/libcxx/include/__algorithm/sort.h</para>
/// <para>libc++ introsort commit: https://github.com/llvm/llvm-project/commit/7f287390d78d301956e8e925a84349fd4408a11e</para>
/// <para>Danila Kutenin: Changing std::sort at Google’s Scale and Beyond https://danlark.org/2022/04/20/changing-stdsort-at-googles-scale-and-beyond/comment-page-1/</para>
/// </remarks>
public static class StdSort
{
    /// <summary>
    /// Whether this algorithm preserves the relative order of elements that compare equal.
    /// </summary>
    /// <remarks>Verified by StdSortTests, which derives from SortTestsBase.</remarks>
    public static bool IsStable => false;

    // Buffer identifiers for visualization
    private const int BUFFER_MAIN = 0;       // Main input array

    // Upper bound for using insertion sort for sorting
    private const int InsertionSortThreshold = 24;
    // Lower bound for using Tukey's ninther technique for median computation
    private const int NINTHER_THRESHOLD = 128;
    // Block size for the bitset partition: one ulong worth of comparison outcomes,
    // matching libc++'s __detail::__block_size (sizeof(uint64_t) * 8)
    private const int BitsetBlockSize = 64;

    /// <summary>
    /// C# analog of libc++'s <c>__use_branchless_sort</c>: true when <typeparamref name="T"/> is a
    /// primitive arithmetic type compared by its natural order (<see cref="IComparableComparer"/> marker).
    /// Selects the bitset partition and the branchless (cmov-style) Sort3/4/5 variants.
    /// For struct comparers both operands of the check are JIT-time constants, so each instantiation
    /// keeps only one of the two code paths.
    /// </summary>
    /// <remarks>
    /// Unlike some NullContext-only kernels, this gate deliberately does not depend on TContext:
    /// the bitset partition keeps its classification state in ulong locals (never in observable element
    /// buffers), and the branchless small sorts' unconditional writes are operations the algorithm
    /// genuinely performs — so the same algorithm runs under observation and its statistics stay
    /// representative of the fast path.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool UseBranchlessSort<T, TComparer>(TComparer comparer)
        where TComparer : IComparer<T>
        => comparer is IComparableComparer
           && (typeof(T) == typeof(byte) || typeof(T) == typeof(sbyte)
            || typeof(T) == typeof(ushort) || typeof(T) == typeof(short)
            || typeof(T) == typeof(uint) || typeof(T) == typeof(int)
            || typeof(T) == typeof(ulong) || typeof(T) == typeof(long)
            || typeof(T) == typeof(nuint) || typeof(T) == typeof(nint)
            || typeof(T) == typeof(float) || typeof(T) == typeof(double)
            || typeof(T) == typeof(Half));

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
    /// Sorts the subrange [first..last) using the provided comparer and context.
    /// This is the full-control version with explicit TContext type parameter.
    /// </summary>
    public static void Sort<T, TComparer, TContext>(Span<T> span, int first, int last, TComparer comparer, TContext context)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        ArgumentOutOfRangeException.ThrowIfNegative(first);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(last, span.Length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(first, last);

        if (last - first <= 1) return;

        var s = new SortSpan<T, TComparer, TContext>(span, context, comparer, BUFFER_MAIN);

        // A natural-order NaN prefix needs no further partitioning.
        var nanEnd = FloatingPointUtils.MoveNaNsToFront(s, first, last);

        if (nanEnd >= last)
        {
            // All values are NaN, already "sorted"
            return;
        }

        SortCore(s, nanEnd, last);
    }

    /// <summary>
    /// Sorts the subrange [first..last) using the provided sort context.
    /// This overload accepts a SortSpan directly for use by other algorithms that already have a SortSpan instance.
    /// </summary>
    /// <typeparam name="T">The type of elements in the span. Must implement <see cref="IComparable{T}"/>.</typeparam>
    /// <typeparam name="TComparer">The type of comparer to use for element comparisons.</typeparam>
    /// <typeparam name="TContext">The type of context for tracking operations.</typeparam>
    /// <param name="s">The SortSpan wrapping the span to sort.</param>
    /// <param name="first">The inclusive start index of the range to sort.</param>
    /// <param name="last">The exclusive end index of the range to sort.</param>
    /// <param name="context">The sort context for tracking statistics and observations.</param>
    internal static void SortCore<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int first, int last)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        if (last - first <= 1) return;

        // Calculate depth limit: 2 * log2(n)
        var len = last - first;
        var depthLimit = 2 * Log2((uint)len);

        IntroSort(s, first, last, depthLimit, leftmost: true);
    }

    /// <summary>
    /// Computes log2 of an unsigned integer (bit width)
    /// </summary>
    private static int Log2(uint n)
    {
        // var log = 0;
        // while (n > 1)
        // {
        //     n >>= 1;
        //     log++;
        // }
        // return log;
        return BitOperations.Log2((uint)n);
    }

    /// <summary>
    /// Ensures s[x] &lt;= s[y] with exactly one comparison and two unconditional writes.
    /// Port of libc++'s <c>__cond_swap</c>: the value selects compile to conditional moves for
    /// primitive types, so no branch depends on the comparison outcome.
    /// Note: equal elements are swapped (not stable), which is unobservable under the natural
    /// ordering of primitives — the same reasoning libc++ uses to gate this on arithmetic types.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void CondSwap<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int x, int y)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        // The out-overload reads both and reports the comparison against x and y; the values come
        // back because the unconditional writes below need them.
        var r = s.IsLessAt(x, y, out var vx, out var vy);
        var tmp = r ? vx : vy;
        s.Write(y, r ? vy : vx);
        s.Write(x, tmp);
    }

    /// <summary>
    /// Orders s[x], s[y], s[z] under the precondition that s[y] &lt;= s[z] already holds.
    /// Port of libc++'s <c>__partially_sorted_swap</c>: two comparisons, unconditional
    /// cmov-style writes. Used as a building block of the branchless Sort3/Sort5 networks.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void PartiallySortedSwap<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int x, int y, int z)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        // The three reads happen up front, as the network requires, and both comparisons then run on
        // the cached values. Neither is reported with an operand location: the second compares a value
        // the conditional selection produced, which is in no buffer at all, and reordering the reads to
        // let the first one use an index-based overload would change the stream to suit the API rather
        // than to describe the algorithm.
        var vx = s.Read(x);
        var vy = s.Read(y);
        var vz = s.Read(z);
        var r1 = s.IsLessThan(vz, vx);
        var tmp = r1 ? vz : vx;
        s.Write(z, r1 ? vx : vz);
        var r2 = s.IsLessThan(tmp, vy);
        s.Write(x, r2 ? vx : vy);
        s.Write(y, r2 ? vy : tmp);
    }

    /// <summary>
    /// Branchless 3-element sort (libc++'s branchless <c>__sort3</c>): a conditional-move
    /// network of one CondSwap and one PartiallySortedSwap, 3 comparisons always.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Sort3Branchless<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int x1, int x2, int x3)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        CondSwap(s, x2, x3);
        PartiallySortedSwap(s, x1, x2, x3);
    }

    /// <summary>
    /// Branchless 4-element sorting network (libc++'s branchless <c>__sort4</c>), 5 comparisons always.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Sort4Branchless<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int x1, int x2, int x3, int x4)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        CondSwap(s, x1, x3);
        CondSwap(s, x2, x4);
        CondSwap(s, x1, x2);
        CondSwap(s, x3, x4);
        CondSwap(s, x2, x3);
    }

    /// <summary>
    /// Branchless 5-element sorting network (libc++'s branchless <c>__sort5</c>), 7 comparisons always.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Sort5Branchless<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int x1, int x2, int x3, int x4, int x5)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        CondSwap(s, x1, x2);
        CondSwap(s, x4, x5);
        PartiallySortedSwap(s, x3, x4, x5);
        CondSwap(s, x2, x5);
        PartiallySortedSwap(s, x1, x3, x4);
        PartiallySortedSwap(s, x2, x3, x4);
    }

    /// <summary>
    /// Sorts 3 elements. Branchy path: stable, 2-3 compares, 0-2 swaps.
    /// Dispatches to the branchless network when <see cref="UseBranchlessSort{T,TComparer}"/> holds,
    /// mirroring libc++'s enable_if overload selection at every call site.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Sort3<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int x, int y, int z)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        if (UseBranchlessSort<T, TComparer>(s.Comparer))
        {
            Sort3Branchless(s, x, y, z);
            return;
        }

        // if x <= y
        if (s.IsGreaterOrEqualAt(y, x))
        {
            // if y <= z: x <= y <= z (already sorted)
            if (s.IsGreaterOrEqualAt(z, y))
                return;

            // x <= y && y > z
            s.Swap(y, z);   // x <= z && y < z
            if (s.IsLessAt(y, x))  // if x > y
                s.Swap(x, y); // x < y && y <= z
            return;
        }

        // x > y
        if (s.IsLessAt(z, y)) // if y > z
        {
            s.Swap(x, z); // z < y < x -> swap x,z -> x < y < z
            return;
        }

        s.Swap(x, y); // x > y && y <= z -> x < y && x <= z
        if (s.IsLessAt(z, y))  // if y > z
            s.Swap(y, z); // x <= y && y < z
    }

    /// <summary>
    /// Sorts 4 elements. Branchy path: stable, 3-6 compares, 0-5 swaps.
    /// Dispatches to the branchless network when <see cref="UseBranchlessSort{T,TComparer}"/> holds.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Sort4<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int x1, int x2, int x3, int x4)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        if (UseBranchlessSort<T, TComparer>(s.Comparer))
        {
            Sort4Branchless(s, x1, x2, x3, x4);
            return;
        }

        Sort3(s, x1, x2, x3);
        if (s.IsLessAt(x4, x3))
        {
            s.Swap(x3, x4);
            if (s.IsLessAt(x3, x2))
            {
                s.Swap(x2, x3);
                if (s.IsLessAt(x2, x1))
                {
                    s.Swap(x1, x2);
                }
            }
        }
    }

    /// <summary>
    /// Sorts 5 elements. Branchy path: stable, 4-10 compares, 0-9 swaps.
    /// Dispatches to the branchless network when <see cref="UseBranchlessSort{T,TComparer}"/> holds.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Sort5<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int x1, int x2, int x3, int x4, int x5)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        if (UseBranchlessSort<T, TComparer>(s.Comparer))
        {
            Sort5Branchless(s, x1, x2, x3, x4, x5);
            return;
        }

        Sort4(s, x1, x2, x3, x4);
        if (s.IsLessAt(x5, x4))
        {
            s.Swap(x4, x5);
            if (s.IsLessAt(x4, x3))
            {
                s.Swap(x3, x4);
                if (s.IsLessAt(x3, x2))
                {
                    s.Swap(x2, x3);
                    if (s.IsLessAt(x2, x1))
                    {
                        s.Swap(x1, x2);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Main Introsort algorithm combining quicksort, heapsort, and insertion sort.
    /// </summary>
    /// <param name="leftmost">
    /// True if sorting the leftmost partition of the original range, false otherwise.
    /// When false, the element at (first - 1) is guaranteed to be a pivot from a previous
    /// partition, serving as a sentinel for unguarded insertion sort.
    /// </param>
    private static void IntroSort<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int first, int last, int depth, bool leftmost)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        while (true)
        {
            var len = last - first;

            // Handle small arrays with specialized sorting networks
            switch (len)
            {
                case 0:
                case 1:
                    return;
                case 2:
                    if (s.IsLessAt(last - 1, first))
                    {
                        s.Swap(first, last - 1);
                    }
                    return;
                case 3:
                    Sort3(s, first, first + 1, last - 1);
                    return;
                case 4:
                    Sort4(s, first, first + 1, first + 2, last - 1);
                    return;
                case 5:
                    Sort5(s, first, first + 1, first + 2, first + 3, last - 1);
                    return;
            }

            // Use insertion sort for small arrays
            if (len < InsertionSortThreshold)
            {
                s.Context.OnPhase(SortPhase.HybridToInsertionSort, first, last - 1, InsertionSortThreshold);
                if (leftmost)
                {
                    // First partition: use guarded insertion sort (with bounds checking)
                    InsertionSort.SortCore(s, first, last);
                }
                else
                {
                    // Right partition after a previous partition:
                    // (first - 1) contains the pivot, which is <= all elements in [first, last)
                    // This pivot serves as a sentinel, so we can use unguarded insertion sort
                    InsertionSortUnguarded(s, first, last);
                }
                return;
            }

            // Fallback to heapsort if recursion depth is too deep
            if (depth == 0)
            {
                s.Context.OnPhase(SortPhase.HybridToHeapSort, first, last - 1);
                PartialSort(s, first, last);
                return;
            }
            depth--;

            // Pivot selection: Tukey's ninther for large arrays, median-of-3 otherwise
            var halfLen = len / 2;
            if (len > NINTHER_THRESHOLD)
            {
                // Ninther: median of medians
                Sort3(s, first, first + halfLen, last - 1);
                Sort3(s, first + 1, first + (halfLen - 1), last - 2);
                Sort3(s, first + 2, first + (halfLen + 1), last - 3);
                Sort3(s, first + (halfLen - 1), first + halfLen, first + (halfLen + 1));
                s.Swap(first, first + halfLen);
            }
            else
            {
                // Median-of-3
                Sort3(s, first + halfLen, first, last - 1);
            }

            // Partition optimization: skip equal elements on left if not leftmost
            // From LLVM libc++:
            // The elements to the left of the current range are already sorted.
            // If the current range is not the leftmost part and the pivot is same as
            // the highest element in the range to the left (at first - 1), then we know
            // that all the elements in [first, pivot] *would be* equal to the pivot,
            // assuming the equal elements are put on the left side when partitioned.
            // This means we do not need to sort the left side of the partition.
            if (!leftmost && s.IsGreaterOrEqualAt(first - 1, first))
            {
                s.Context.OnPhase(SortPhase.QuickSortPartition, first, last - 1, first);
                s.Context.OnRole(first, BUFFER_MAIN, RoleType.Pivot);
                var pivotFirst = first;
                first = PartitionWithEqualsOnLeft(s, first, last);
                s.Context.OnRole(pivotFirst, BUFFER_MAIN, RoleType.None);
                continue;
            }

            // Partition: bitset (BlockQuicksort-style branchless) partition for primitive types with
            // the natural-order comparer, generic Hoare-style partition otherwise.
            // Mirrors libc++'s _UseBitSetPartition template selection; the gate is a JIT-time
            // constant for struct comparers, so only one branch survives per instantiation.
            s.Context.OnPhase(SortPhase.QuickSortPartition, first, last - 1, first);
            s.Context.OnRole(first, BUFFER_MAIN, RoleType.Pivot);
            var (pivotPos, alreadyPartitioned) = UseBranchlessSort<T, TComparer>(s.Comparer)
                ? BitsetPartition(s, first, last)
                : PartitionWithEqualsOnRight(s, first, last);
            s.Context.OnRole(first, BUFFER_MAIN, RoleType.None);

            // Check if already sorted using insertion sort heuristic
            if (alreadyPartitioned)
            {
                var leftSorted = InsertionSortIncomplete(s, first, pivotPos);
                var rightSorted = InsertionSortIncomplete(s, pivotPos + 1, last);

                if (leftSorted && rightSorted)
                    return;
                if (leftSorted)
                {
                    // Left partition is sorted, continue with right partition
                    // pivotPos will be at (first - 1), serving as sentinel
                    first = pivotPos + 1;
                    continue;
                }
                if (rightSorted)
                {
                    // Right partition is sorted, continue with left partition
                    last = pivotPos;
                    continue;
                }
            }

            // Recursively sort left partition, loop on right (tail recursion elimination)
            IntroSort(s, first, pivotPos, depth, leftmost);
            // After partitioning, pivot is at pivotPos. When we continue with the right partition,
            // pivotPos will be at (first - 1), serving as a sentinel for unguarded insertion sort.
            leftmost = false;
            first = pivotPos + 1;
        }
    }

    /// <summary>
    /// Insertion sort without bounds checking (unguarded).
    /// PRECONDITION: Assumes there is an element at position (first - 1) that is less than or equal
    /// to all elements in the range [first, last). This element acts as a sentinel.
    ///
    /// This precondition is satisfied in IntroSort because:
    /// - This method is only called when leftmost=false
    /// - leftmost=false means we are sorting a right partition after a previous partition
    /// - After partition, the pivot is placed at (first - 1)
    /// - By partition invariant, all elements in [first, last) are >= pivot
    /// - Therefore, pivot at (first - 1) serves as the sentinel
    /// </summary>
#if !NETWASM
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
    private static void InsertionSortUnguarded<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int first, int last)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        if (first == last) return;

        for (var i = first + 1; i < last; i++)
        {
            var j = i - 1;
            // The comparisons hand back the elements they read, so each shift writes a value already held.
            if (s.IsLessAt(i, j, out var tmp, out var shifted))
            {
                var k = j;
                j = i;
                do
                {
                    // Only a consistent comparer stops at the sentinel, and element access is unchecked. The natural order of a
                    // primitive type is consistent, so the check folds away for it.
                    if (!s.UsesNaturalPrimitiveOrder && k < first) ThrowHelper.RestoreAndThrowInconsistentComparer(s, j, tmp);
                    s.Write(j, shifted);
                    j = k;
                } while (s.IsValueLessThan(tmp, --k, out shifted));
                s.Write(j, tmp);
            }
        }
    }

    /// <summary>
    /// Attempts insertion sort and returns true if array is already sorted or nearly sorted.
    /// Returns false if too many inversions are found (limit of 8 inversions).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool InsertionSortIncomplete<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int first, int last)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        var len = last - first;
        switch (len)
        {
            case 0:
            case 1:
                return true;
            case 2:
                if (s.IsLessAt(last - 1, first))
                {
                    s.Swap(first, last - 1);
                }
                return true;
            case 3:
                Sort3(s, first, first + 1, last - 1);
                return true;
            case 4:
                Sort4(s, first, first + 1, first + 2, last - 1);
                return true;
            case 5:
                Sort5(s, first, first + 1, first + 2, first + 3, last - 1);
                return true;
        }

        // Try insertion sort with inversion limit
        var j = first + 2;
        Sort3(s, first, first + 1, j);

        const int limit = 8;
        var count = 0;

        for (var i = j + 1; i < last; i++)
        {
            if (s.IsLessAt(i, j, out var tmp, out var shifted))
            {
                var k = j;
                j = i;
                do
                {
                    s.Write(j, shifted);
                    j = k;
                } while (j != first && s.IsValueLessThan(tmp, --k, out shifted));
                s.Write(j, tmp);

                if (++count == limit)
                {
                    return i + 1 == last;
                }
            }
            j = i;
        }
        return true;
    }

    /// <summary>
    /// Builds a bitset of comparison outcomes for one block of elements on the left side.
    /// Bit j is set when the element at (first + j) does NOT belong on the left (element >= pivot).
    /// Port of libc++'s <c>__populate_left_bitset</c>: the bit is built from the comparison result
    /// via <see cref="Unsafe.As{TFrom,TTo}(ref TFrom)"/> (setcc + shift + or), so no branch depends
    /// on the comparison outcome. Returns the bitset by value so the accumulator stays in a register
    /// (a byref parameter forced a load-modify-store roundtrip per element in the measured codegen).
    /// The bitset is internal classification state, never an observable element buffer.
    /// <para>
    /// Not vectorized on purpose: libc++ leaves this loop to the C++ compiler's auto-vectorization
    /// ("Possible vectorization" in the reference), but the RyuJIT disassembly inspected for this
    /// loop is a scalar setcc loop. An explicit Vector256 compare + MoveMask kernel could build the bitset
    /// 8-16 elements at a time, but that would go beyond source correspondence with the reference
    /// implementation, so it is intentionally left as a possible future extension.
    /// </para>
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong PopulateLeftBitset<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int first, T pivot, int size)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        ulong bitset = 0;
        var iter = first;
        for (var j = 0; j < size; j++)
        {
            var r = s.IsElementGreaterOrEqual(iter, pivot);
            bitset |= (ulong)BooleanBits.ToByte(r) << j;
            iter++;
        }
        return bitset;
    }

    /// <summary>
    /// Builds a bitset of comparison outcomes for one block of elements on the right side
    /// (walking down from lm1). Bit j is set when the element at (lm1 - j) does NOT belong on
    /// the right (element &lt; pivot). Port of libc++'s <c>__populate_right_bitset</c>.
    /// Intentionally not vectorized — see <see cref="PopulateLeftBitset"/> for the rationale.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong PopulateRightBitset<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int lm1, T pivot, int size)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        ulong bitset = 0;
        var iter = lm1;
        for (var j = 0; j < size; j++)
        {
            var r = s.IsElementLessThan(iter, pivot);
            bitset |= (ulong)BooleanBits.ToByte(r) << j;
            iter--;
        }
        return bitset;
    }

    /// <summary>
    /// Partitions [first, last) using 64-element blocks whose comparison outcomes are packed into
    /// ulong bitsets, then swaps misplaced pairs extracted via bit scans. Port of libc++'s
    /// <c>__bitset_partition</c> — the BlockQuicksort-derived branchless partition used when
    /// <see cref="UseBranchlessSort{T,TComparer}"/> holds. Elements equal to the pivot end up in the
    /// right partition (same contract as <see cref="PartitionWithEqualsOnRight"/>, which this replaces).
    /// Returns (pivot position, already partitioned flag). Assumes length >= 3 and that pivot
    /// selection has placed the median at <paramref name="first"/>.
    /// </summary>
    private static (int pivotPos, bool alreadyPartitioned) BitsetPartition<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int first, int last)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        var begin = first;  // used for the final pivot placement; not moved around
        var pivot = s.Read(first);

        // Find the first element greater than the pivot.
        if (s.IsValueLessThan(pivot, last - 1))
        {
            // Unguarded: the last element is greater than the pivot and stops the scan.
            do
            {
                first++;
            } while (s.IsValueGreaterOrEqual(pivot, first));
        }
        else
        {
            while (++first < last && s.IsValueGreaterOrEqual(pivot, first))
            {
            }
        }

        // Find the last element less than or equal to the pivot.
        if (first < last)
        {
            // Unguarded: s[begin] holds the pivot value and stops the scan at begin at the latest.
            do
            {
                last--;
            } while (s.IsValueLessThan(pivot, last));
        }

        // If the first element greater than the pivot is at or after the last element less than
        // or equal to the pivot, the range is already partitioned.
        var alreadyPartitioned = first >= last;
        if (!alreadyPartitioned)
        {
            s.Swap(first, last);
            first++;
        }

        // From here on, work on the inclusive range [first, lm1]. All classification state lives
        // in ulong locals so it stays register-allocated (never observable element buffers).
        var lm1 = last - 1;
        ulong leftBitset = 0;
        ulong rightBitset = 0;

        // Reminder: length = lm1 - first + 1.
        while (lm1 - first >= 2 * BitsetBlockSize - 1)
        {
            // Record the comparison outcomes for the elements currently on each side.
            if (leftBitset == 0)
            {
                leftBitset = PopulateLeftBitset(s, first, pivot, BitsetBlockSize);
            }
            if (rightBitset == 0)
            {
                rightBitset = PopulateRightBitset(s, lm1, pivot, BitsetBlockSize);
            }
            // Swap the candidates recorded in the bitsets: extract positions with
            // TrailingZeroCount, consume with blsr (x & (x - 1)). libc++'s __swap_bitmap_pos.
            while (leftBitset != 0 && rightBitset != 0)
            {
                var tzLeft = BitOperations.TrailingZeroCount(leftBitset);
                leftBitset &= leftBitset - 1;
                var tzRight = BitOperations.TrailingZeroCount(rightBitset);
                rightBitset &= rightBitset - 1;
                s.Swap(first + tzLeft, lm1 - tzRight);
            }
            // Only advance a boundary when all its recorded elements were moved.
            first += (leftBitset == 0) ? BitsetBlockSize : 0;
            lm1 -= (rightBitset == 0) ? BitsetBlockSize : 0;
        }

        // Final partial blocks: fewer than a full block remains on at least one side.
        // libc++'s __bitset_partition_partial_blocks.
        {
            var remainingLen = lm1 - first + 1;
            int lSize;
            int rSize;
            if (leftBitset == 0 && rightBitset == 0)
            {
                lSize = remainingLen / 2;
                rSize = remainingLen - lSize;
            }
            else if (leftBitset == 0)
            {
                // The right side still holds a full recorded block.
                lSize = remainingLen - BitsetBlockSize;
                rSize = BitsetBlockSize;
            }
            else
            {
                // rightBitset != 0: the left side still holds a full recorded block.
                lSize = BitsetBlockSize;
                rSize = remainingLen - BitsetBlockSize;
            }

            if (leftBitset == 0)
            {
                leftBitset = PopulateLeftBitset(s, first, pivot, lSize);
            }
            if (rightBitset == 0)
            {
                rightBitset = PopulateRightBitset(s, lm1, pivot, rSize);
            }

            while (leftBitset != 0 && rightBitset != 0)
            {
                var tzLeft = BitOperations.TrailingZeroCount(leftBitset);
                leftBitset &= leftBitset - 1;
                var tzRight = BitOperations.TrailingZeroCount(rightBitset);
                rightBitset &= rightBitset - 1;
                s.Swap(first + tzLeft, lm1 - tzRight);
            }

            first += (leftBitset == 0) ? lSize : 0;
            lm1 -= (rightBitset == 0) ? rSize : 0;
        }

        // At most one bitset is non-empty; move its recorded elements to the boundary, consuming
        // set positions from the high end via LeadingZeroCount so the boundary shrinks inward.
        // libc++'s __swap_bitmap_pos_within.
        if (leftBitset != 0)
        {
            while (leftBitset != 0)
            {
                var highLeft = BitsetBlockSize - 1 - BitOperations.LeadingZeroCount(leftBitset);
                leftBitset &= (1UL << highLeft) - 1;
                var it = first + highLeft;
                if (it != lm1)
                {
                    s.Swap(it, lm1);
                }
                lm1--;
            }
            first = lm1 + 1;
        }
        else if (rightBitset != 0)
        {
            while (rightBitset != 0)
            {
                var highRight = BitsetBlockSize - 1 - BitOperations.LeadingZeroCount(rightBitset);
                rightBitset &= (1UL << highRight) - 1;
                var it = lm1 - highRight;
                if (it != first)
                {
                    s.Swap(it, first);
                }
                first++;
            }
        }

        // Move the pivot to its correct position.
        // Matches LLVM libc++: move(pivotPos to begin), then move(pivot to pivotPos).
        var pivotPos = first - 1;
        if (begin != pivotPos)
        {
            s.Write(begin, s.Read(pivotPos));
        }
        s.Write(pivotPos, pivot);

        return (pivotPos, alreadyPartitioned);
    }

    /// <summary>
    /// Partitions range with equal elements kept to the right of pivot.
    /// Returns (pivot position, already partitioned flag).
    /// </summary>
    private static (int pivotPos, bool alreadyPartitioned) PartitionWithEqualsOnRight<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int first, int last)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        var begin = first;  // Save original position for bounds checking
        var pivot = s.Read(first);
        var checkCursors = !s.UsesNaturalPrimitiveOrder;

        // Find first element >= pivot
        var i = first;
        do
        {
            i++;
        } while (i < last && s.IsElementLessThan(i, pivot));

        // Find last element < pivot
        var j = last - 1;
        if (i < j)
        {
            if (begin == i - 1)
            {
                // Guarded (i < j): the upward scan only advanced once, so no element below i is known
                // to be < pivot and the downward scan needs an explicit bound.
                while (i < j && s.IsElementGreaterOrEqual(j, pivot))
                {
                    j--;
                }
            }
            else
            {
                // The upward scan advanced past at least one element < pivot (at begin + 1), which acts
                // as a natural stopper; the j > begin bound is a redundant safety net.
                while (j > begin && s.IsElementGreaterOrEqual(j, pivot))
                {
                    j--;
                }
            }
        }

        var alreadyPartitioned = i >= j;

        // Partition loop
        while (i < j)
        {
            s.Swap(i, j);

            // After swap, find next elements to swap. With a consistent comparer the swapped pair stops these scans. Element access
            // is unchecked, so the cursors are also checked against the range, except under the natural order of a primitive type.
            do { i++; if (checkCursors && i == last) ThrowHelper.ThrowInconsistentComparer(); } while (s.IsElementLessThan(i, pivot));
            do { j--; if (checkCursors && j < begin) ThrowHelper.ThrowInconsistentComparer(); } while (s.IsElementGreaterOrEqual(j, pivot));
        }

        // Place pivot in correct position
        // Note: Cannot use Swap here because pivot is already saved in local variable.
        // pivotPos contains the value that should be at 'first' position after partition.
        // This matches LLVM libc++ implementation: move(pivotPos to first), then move(pivot to pivotPos).
        var pivotPos = i - 1;
        if (first != pivotPos)
        {
            s.Write(first, s.Read(pivotPos));
        }
        s.Write(pivotPos, pivot);

        return (pivotPos, alreadyPartitioned);
    }

    /// <summary>
    /// Partitions range with equal elements kept to the left of pivot.
    /// Returns the first index of the right partition.
    /// </summary>
    private static int PartitionWithEqualsOnLeft<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int first, int last)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        var begin = first;  // Save original position for bounds checking
        var pivot = s.Read(first);
        var checkCursors = !s.UsesNaturalPrimitiveOrder;

        // Find first element > pivot
        var i = first;
        // From LLVM libc++: probe the last element to decide whether the upward scan needs a bound.
        if (s.IsValueLessThan(pivot, last - 1))
        {
            // Unguarded: with a consistent comparer the element at last - 1 is > pivot and stops the scan. Element access is unchecked,
            // so the cursor is still checked against the range, except under the natural order of a primitive type.
            do
            {
                i++;
                if (checkCursors && i == last) ThrowHelper.ThrowInconsistentComparer();
            } while (s.IsValueGreaterOrEqual(pivot, i));
        }
        else
        {
            // Guarded: no element is known to be > pivot, so the scan may run to the end of the range.
            while (++i < last && s.IsValueGreaterOrEqual(pivot, i))
            {
            }
        }

        // Find last element <= pivot
        var j = last - 1;
        if (i < j)
        {
            // Always guarded because median-of-3 ensures begin <= pivot
            while (j > begin && s.IsValueLessThan(pivot, j))
            {
                j--;
            }
        }

        // Partition loop
        while (i < j)
        {
            s.Swap(i, j);

            // After swap, find next elements to swap. With a consistent comparer the swapped pair stops these scans, and the cursors
            // are checked as above.
            do { i++; if (checkCursors && i == last) ThrowHelper.ThrowInconsistentComparer(); } while (s.IsValueGreaterOrEqual(pivot, i));
            do { j--; if (checkCursors && j < begin) ThrowHelper.ThrowInconsistentComparer(); } while (s.IsValueLessThan(pivot, j));
        }

        // Place pivot in correct position
        // Note: Cannot use Swap here because pivot is already saved in local variable.
        // pivotPos contains the value that should be at 'first' position after partition.
        // This matches LLVM libc++ implementation: move(pivotPos to first), then move(pivot to pivotPos).
        var pivotPos = i - 1;
        if (first != pivotPos)
        {
            s.Write(first, s.Read(pivotPos));
        }
        s.Write(pivotPos, pivot);

        return i;
    }

    /// <summary>
    /// libc++'s heap fallback, <c>__partial_sort(first, last, last)</c>: <c>__make_heap</c> sifts every parent down with a held hole,
    /// then <c>__sort_heap</c> pops each maximum by Floyd's sift (down to a leaf comparing only the children) and a sift up from the leaf.
    /// It runs only after the depth limit, so it is kept out of the partition loop's code.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void PartialSort<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int first, int last)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        var n = last - first;
        if (n > 1)
        {
            for (var start = (n - 2) / 2; start >= 0; start--)
            {
                HeapSiftDown(s, first, n, first + start);
            }
        }

        for (var len = n; len > 1; len--)
        {
            PopHeap(s, first, first + len, len);
        }
    }

    /// <summary>
    /// libc++'s <c>__sift_down</c>: moves the element at <paramref name="start"/> down a max-heap of <paramref name="len"/> elements
    /// at <paramref name="first"/>, holding it while larger children move up into the hole.
    /// </summary>
    private static void HeapSiftDown<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int first, int len, int start)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        var child = start - first;
        if (len < 2 || (len - 2) / 2 < child) return;

        child = 2 * child + 1;
        var childI = first + child;
        if (child + 1 < len)
        {
            var right = RightChildIsLarger(s, childI);
            childI += right;
            child += right;
        }

        if (s.IsLessAt(childI, start, out var childValue, out var top)) return;

        while (true)
        {
            s.Write(start, childValue);
            start = childI;
            if ((len - 2) / 2 < child) break;

            child = 2 * child + 1;
            childI = first + child;
            if (child + 1 < len)
            {
                var right = RightChildIsLarger(s, childI);
                childI += right;
                child += right;
            }

            if (s.IsElementLessThan(childI, top, out childValue)) break;
        }

        s.Write(start, top);
    }

    /// <summary>
    /// libc++'s <c>__pop_heap</c>: moves the maximum of the heap [first, last) to last - 1. The hole left at the root descends to a leaf
    /// along the larger children, takes the last element, and that element sifts up.
    /// </summary>
    private static void PopHeap<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int first, int last, int len)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        if (len <= 1) return;

        var top = s.Read(first);
        var hole = FloydSiftDown(s, first, len);
        last--;
        if (hole == last)
        {
            s.Write(hole, top);
        }
        else
        {
            s.Write(hole, s.Read(last));
            hole++;
            s.Write(last, top);
            HeapSiftUp(s, first, hole, hole - first);
        }
    }

    /// <summary>
    /// libc++'s <c>__floyd_sift_down</c>: moves the hole at the root to a leaf, filling it with the larger child at every level. Returns
    /// the leaf position of the hole.
    /// </summary>
    private static int FloydSiftDown<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int first, int len)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        var hole = first;
        var childI = first;
        var child = 0;
        while (true)
        {
            childI += child + 1;
            child = 2 * child + 1;
            if (child + 1 < len)
            {
                var right = RightChildIsLarger(s, childI);
                childI += right;
                child += right;
            }

            s.Write(hole, s.Read(childI));
            hole = childI;
            if (child > (len - 2) / 2) return hole;
        }
    }

    /// <summary>
    /// 1 when the child at <paramref name="childI"/> is less than its right sibling (libc++'s <c>comp(*child_i, *(child_i + 1))</c>), else 0.
    /// The result is added to the child index instead of branched on, as Rust's heapsort and <see cref="HeapSortBranchless"/> do, because the branch
    /// is mispredicted about half the time. Floating-point types keep the branch: their natural comparison branches on NaN internally.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int RightChildIsLarger<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int childI)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        if (typeof(T) == typeof(float) || typeof(T) == typeof(double) || typeof(T) == typeof(Half))
        {
            if (s.IsLessAt(childI, childI + 1)) return 1;
            return 0;
        }
        return s.IsLessAt(childI, childI + 1) ? 1 : 0;
    }

    /// <summary>
    /// libc++'s <c>__sift_up</c>: moves the element at <paramref name="last"/> - 1 up the heap at <paramref name="first"/>, holding it
    /// while smaller parents move down into the hole.
    /// </summary>
    private static void HeapSiftUp<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int first, int last, int len)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        if (len <= 1) return;

        len = (len - 2) / 2;
        var ptr = first + len;
        last--;
        if (!s.IsLessAt(ptr, last, out var ptrValue, out var t)) return;

        while (true)
        {
            s.Write(last, ptrValue);
            last = ptr;
            if (len == 0) break;

            len = (len - 1) / 2;
            ptr = first + len;
            if (!s.IsElementLessThan(ptr, t, out ptrValue)) break;
        }

        s.Write(last, t);
    }
}
