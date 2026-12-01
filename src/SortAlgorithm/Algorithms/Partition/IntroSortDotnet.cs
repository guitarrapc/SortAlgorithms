using SortAlgorithm.Contexts;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace SortAlgorithm.Algorithms;

/// <summary>
/// A port of the introsort in dotnet runtime's ArraySortHelper, following its generic-comparer path
/// (ArraySortHelperForTComparer, which Span.Sort uses with a struct comparer) line for line.
/// <br/>
/// A hybrid sorting algorithm that combines QuickSort, HeapSort, and InsertionSort.
/// It primarily uses QuickSort, but switches to InsertionSort for small arrays and HeapSort when recursion depth becomes too deep,
/// avoiding QuickSort's worst-case O(n²) and guaranteeing O(n log n) in all cases.
/// </summary>
/// <remarks>
/// <para><strong>Key Differences from IntroSort:</strong></para>
/// <list type="bullet">
/// <item><description><strong>Simpler pivot selection:</strong> Uses simple median-of-3 (lo, mid, hi) instead of quartile-based or Ninther</description></item>
/// <item><description><strong>Two-cursor partition:</strong> The median-of-3 pivot is parked at hi - 1 and the Hoare/Sedgewick scans meet between lo and hi - 1; the pivot is then placed in its final position and excluded from recursion</description></item>
/// <item><description><strong>No extra optimizations:</strong> No swap counting, no nearly-sorted detection, no duplicate detection</description></item>
/// <item><description><strong>JIT-friendly:</strong> Smaller code size, marked with NoInlining for recursive method</description></item>
/// </list>
/// <para><strong>Performance Characteristics:</strong></para>
/// <list type="bullet">
/// <item><description>Family      : Hybrid (Partition (base) + Heap + Insertion)</description></item>
/// <item><description>Stable      : No (QuickSort and HeapSort are unstable; element order is not preserved for equal values)</description></item>
/// <item><description>In-place    : Yes (O(log n) auxiliary space for recursion stack, no additional arrays allocated)</description></item>
/// <item><description>Best case   : Θ(n log n) - Occurs when QuickSort consistently creates balanced partitions and InsertionSort handles small subarrays efficiently</description></item>
/// <item><description>Average case: Θ(n log n) - median-of-3 pivots split near the median on average</description></item>
/// <item><description>Worst case  : O(n log n) - Guaranteed by HeapSort fallback when recursion depth exceeds 2(⌊log₂(n)⌋ + 1)</description></item>
/// <item><description>Comparisons : Θ(n log n) average, O(n log n) worst - each partition compares every element of its range with the pivot, about (12/7) n ln n ≈ 1.19 n log₂ n on distinct keys before the insertion-sort leaves; bounded by the HeapSort fallback</description></item>
/// <item><description>Swaps       : Θ(n log n) average, O(n) best - the partition exchanges misplaced pairs and parks and places the pivot; the HeapSort fallback swaps each extracted maximum and moves the rest through a hole</description></item>
/// <item><description>Index Reads : Θ(n log n) - every partition level reads each element of the range it splits</description></item>
/// <item><description>Index Writes: Θ(n log n) average - each swap writes two positions, the insertion-sort leaves write the elements they shift, and the HeapSort fallback writes through its sift hole</description></item>
/// <item><description>Space       : O(log n) - recursion stack only, no additional arrays allocated</description></item>
/// </list>
/// <para><strong>Comparer contract:</strong></para>
/// <para>The partition scans stop at the pivot and at the median-of-3 ends, which only a consistent comparer guarantees. Element access is
/// unchecked, so the cursors are also checked against the partition. The reference gets the same protection from bounds-checked span
/// access. The natural order of a primitive type is always consistent, and the checks are compiled out for it. A comparer that is not a
/// consistent total order can make the sort throw <see cref="InvalidOperationException"/>. Either way the range keeps its elements, in an
/// unspecified order, and nothing outside the range is read or written.</para>
/// <para><strong>History:</strong></para>
/// <para>The algorithm is Musser's introsort (1997). .NET adopted it in .NET Framework 4.5 (2012): "Beginning in .NET Framework 4.5",
/// the sort algorithm "has changed (to be an introspective sort instead of a quick sort)".</para>
/// <para><strong>Reference:</strong></para>
/// <para>dotnet runtime: https://github.com/dotnet/runtime/blob/main/src/libraries/System.Private.CoreLib/src/System/Collections/Generic/ArraySortHelper.cs</para>
/// <para>.NET compatibility note: https://github.com/microsoft/dotnet/blob/main/Documentation/compatibility/list_sort-algorithm-changed.md</para>
/// </remarks>
public static class IntroSortDotnet
{
    /// <summary>
    /// Whether this algorithm preserves the relative order of elements that compare equal.
    /// </summary>
    /// <remarks>Verified by IntroSortDotnetTests, which derives from SortTestsBase.</remarks>
    public static bool IsStable => false;

    // Buffer identifiers for visualization
    private const int BUFFER_MAIN = 0;       // Main input array

    // Follow dotnet runtime threshold
    private const int IntrosortSizeThreshold = 16;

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
    /// <typeparam name="TContext">The type of the sort context.</typeparam>
    /// <param name="span">The span containing elements to sort.</param>
    /// <param name="first">The inclusive start index of the range to sort.</param>
    /// <param name="last">The exclusive end index of the range to sort.</param>
    /// <param name="comparer">The comparer to use for element comparisons.</param>
    /// <param name="context">The sort context that tracks statistics and provides sorting operations.</param>
    public static void Sort<T, TComparer, TContext>(Span<T> span, int first, int last, TComparer comparer, TContext context)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        ArgumentOutOfRangeException.ThrowIfNegative(first);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(last, span.Length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(first, last);

        if (last - first <= 1) return;

        var s = new SortSpan<T, TComparer, TContext>(span, context, comparer, BUFFER_MAIN);
        var depthLimit = 2 * (BitOperations.Log2((uint)(last - first)) + 1);
        IntroSortInternal(s, first, last, depthLimit);
    }

    /// <summary>
    /// Internal IntroSort implementation. This is marked with NoInlining to prevent
    /// the JIT from inlining recursive calls into itself, which would hurt performance.
    /// </summary>
    /// <remarks>
    /// From dotnet runtime comments:
    /// "IntroSort is recursive; block it from being inlined into itself as this is currently not profitable."
    ///
    /// The runtime slices each partition to a 0-based span; this port passes an offset into one SortSpan instead, so the indices it
    /// reports stay those of the caller's span.
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void IntroSortInternal<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int left, int right, int depthLimit)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        int partitionSize = right - left;
        while (partitionSize > 1)
        {
            // Small arrays: use InsertionSort
            if (partitionSize <= IntrosortSizeThreshold)
            {
                s.Context.OnPhase(SortPhase.HybridToInsertionSort, left, left + partitionSize - 1, IntrosortSizeThreshold);
                if (partitionSize == 2)
                {
                    SwapIfGreater(s, left, left + 1);
                    return;
                }

                if (partitionSize == 3)
                {
                    SwapIfGreater(s, left, left + 1);
                    SwapIfGreater(s, left, left + 2);
                    SwapIfGreater(s, left + 1, left + 2);
                    return;
                }

                InsertionSortInternal(s, left, partitionSize);
                return;
            }

            // Max depth reached: switch to HeapSort to guarantee O(n log n)
            if (depthLimit == 0)
            {
                s.Context.OnPhase(SortPhase.HybridToHeapSort, left, left + partitionSize - 1);
                HeapSortInternal(s, left, partitionSize);
                return;
            }
            depthLimit--;

            // Partition and get pivot position (returns position relative to left)
            int p = PickPivotAndPartition(s, left, partitionSize);

            // Recursively sort right partition, loop on left (tail recursion elimination)
            // Note: pivot at position (left + p) is already in final position, exclude from recursion
            IntroSortInternal(s, left + p + 1, left + partitionSize, depthLimit);
            partitionSize = p;
        }
    }

    /// <summary>
    /// Swaps elements at indices i and j if element at i is greater than element at j.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SwapIfGreater<T, TComparer, TContext>(in SortSpan<T, TComparer, TContext> s, int i, int j)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        if (s.IsGreaterAt(i, j))
        {
            s.Swap(i, j);
        }
    }

    /// <summary>
    /// Picks a pivot using median-of-3 and partitions the range.
    /// This follows dotnet runtime's implementation exactly:
    /// - Works with a partition of size 'partitionSize' starting at 'offset'
    /// - Sorts lo(0), mid, hi using SwapIfGreater (median-of-3)
    /// - Moves pivot (mid) to position hi-1
    /// - Partitions using two-pointer scan from both ends
    /// - Places pivot in final position
    /// - Returns the final pivot position RELATIVE to offset (0-based within partition)
    /// </summary>
    private static int PickPivotAndPartition<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int offset, int partitionSize)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        // All operations are relative to offset, but we work with indices as if 0-based
        int hi = partitionSize - 1;
        int middle = hi >> 1;

        // Sort lo, mid and hi appropriately, then pick mid as the pivot.
        // This is the dotnet runtime's median-of-3 implementation.
        // Indices are adjusted by offset to access actual array positions
        SwapIfGreater(s, offset + 0, offset + middle);    // swap the low with the mid point
        SwapIfGreater(s, offset + 0, offset + hi);        // swap the low with the high
        SwapIfGreater(s, offset + middle, offset + hi);   // swap the middle with the high

        // Select the middle value as the pivot, and move it to be just before the last element.
        T pivot = s.Read(offset + middle);
        s.Swap(offset + middle, offset + hi - 1);
        s.Context.OnPhase(SortPhase.QuickSortPartition, offset, offset + hi, offset + hi - 1);
        s.Context.OnRole(offset + hi - 1, BUFFER_MAIN, RoleType.Pivot);

        // We already partitioned lo and hi and put the pivot in hi - 1.
        // And we pre-increment & decrement below.
        int left = 0;
        int right = hi - 1;

        // Only a consistent comparer stops the scans at the pivot and the median-of-3 ends, and element access is unchecked, so the
        // cursors are also checked against the partition. The natural order of a primitive type is consistent, so the checks fold away.
        var checkCursors = !s.UsesNaturalPrimitiveOrder;

        // Walk the left and right pointers, swapping elements as necessary, until they cross.
        while (left < right)
        {
            do { left++; if (checkCursors && left > hi) ThrowHelper.ThrowInconsistentComparer(); } while (s.IsElementLessThan(offset + left, pivot));
            do { right--; if (checkCursors && right < 0) ThrowHelper.ThrowInconsistentComparer(); } while (s.IsValueLessThan(pivot, offset + right));

            if (left >= right)
                break;

            s.Swap(offset + left, offset + right);
        }

        // Put pivot in the right location.
        s.Context.OnRole(offset + hi - 1, BUFFER_MAIN, RoleType.None);
        if (left != hi - 1)
        {
            s.Swap(offset + left, offset + hi - 1);
        }

        // Return position relative to offset (0-based within partition)
        return left;
    }

    /// <summary>
    /// InsertionSort implementation following dotnet runtime's approach.
    /// Works with a partition starting at 'offset' with size 'partitionSize'.
    /// Uses 0-based indexing within the partition.
    /// </summary>
    /// <remarks>
    /// This is a direct port of dotnet runtime's InsertionSort but adapted for SortSpan.
    /// Unlike the shared InsertionSort.SortCore, this version:
    /// - Uses 0-based indexing within partition (matches dotnet runtime)
    /// - Always writes the final value (no j != i-1 optimization)
    /// - Simpler loop structure for better JIT optimization
    /// </remarks>
    private static void InsertionSortInternal<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int offset, int partitionSize)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        for (int i = 0; i < partitionSize - 1; i++)
        {
            T t = s.Read(offset + i + 1);

            int j = i;
            while (j >= 0 && s.IsValueLessThan(t, offset + j, out var shifted))
            {
                s.Write(offset + j + 1, shifted);
                j--;
            }

            s.Write(offset + j + 1, t);
        }
    }

    /// <summary>
    /// HeapSort implementation following dotnet runtime's approach.
    /// Works with a partition starting at 'offset' with size 'partitionSize'.
    /// Uses 1-based heap indexing (parent: i/2, left child: 2*i, right child: 2*i+1).
    /// </summary>
    /// <remarks>
    /// This is a direct port of dotnet runtime's HeapSort but adapted for SortSpan.
    /// Key differences from shared HeapSort:
    /// - Uses 1-based heap indexing (simpler parent/child calculations)
    /// - No Floyd's algorithm (uses standard sift-down for both build and extract)
    /// - Simpler implementation optimized for JIT
    /// </remarks>
    private static void HeapSortInternal<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int offset, int partitionSize)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        int n = partitionSize;

        // Build heap (heapify from bottom to top)
        for (int i = n >> 1; i >= 1; i--)
        {
            DownHeap(s, offset, i, n);
        }

        // Extract elements from heap one by one
        for (int i = n; i > 1; i--)
        {
            s.Swap(offset + 0, offset + i - 1);
            DownHeap(s, offset, 1, i - 1);
        }
    }

    /// <summary>
    /// Restores the heap property for a subtree using sift-down operation.
    /// Uses 1-based heap indexing where:
    /// - Parent of node i is at i/2
    /// - Left child of node i is at 2*i
    /// - Right child of node i is at 2*i+1
    /// </summary>
    /// <param name="s">The SortSpan to operate on</param>
    /// <param name="offset">Starting position of the heap in the span</param>
    /// <param name="i">1-based index of the node to sift down</param>
    /// <param name="n">Size of the heap (1-based)</param>
    private static void DownHeap<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int offset, int i, int n)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        // Store the value to sift down
        T d = s.Read(offset + i - 1);

        // Continue while node has at least a left child
        while (i <= n >> 1)
        {
            int child = 2 * i;  // Left child

            // If right child exists and is greater than left child, use right child
            if (child < n && s.IsLessAt(offset + child - 1, offset + child))
            {
                child++;
            }

            // If current value is greater than or equal to the larger child, we're done
            if (s.IsValueGreaterOrEqual(d, offset + child - 1))
                break;

            // Move the larger child up
            s.Write(offset + i - 1, s.Read(offset + child - 1));
            i = child;
        }

        // Place the value in its final position
        s.Write(offset + i - 1, d);
    }
}
