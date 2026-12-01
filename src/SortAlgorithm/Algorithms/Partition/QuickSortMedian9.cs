using SortAlgorithm.Contexts;
using System.Runtime.CompilerServices;

namespace SortAlgorithm.Algorithms;

/// <summary>
/// 配列から9個の要素をサンプリングして中央値の中央値を求め、それをピボットとする分割統治法のソートアルゴリズムです。
/// Median-of-3よりも優れたピボット選択により、偏ったデータや最悪ケースに対してより堅牢な性能を実現します。
/// <br/>
/// A divide-and-conquer sorting algorithm using median-of-medians (median-of-9) pivot selection for improved robustness against adversarial inputs.
/// </summary>
/// <remarks>
/// <para><strong>Theoretical Conditions for Correct QuickSort with Median-of-9 Pivot Selection:</strong></para>
/// <list type="number">
/// <item><description><strong>Median-of-9 Pivot Selection (Median of Medians) with Adaptive Fallback:</strong> The pivot value is selected using a two-level median computation for large arrays:
/// <list type="bullet">
/// <item><description><strong>For arrays &gt;= 64 elements:</strong> Use full median-of-9 sampling</description></item>
/// <item><description>Sample 9 elements from evenly distributed positions across the array range [left, right]</description></item>
/// <item><description>Positions: left, left+m/8, left+m/4, left+m/2-m/8, left+m/2, left+m/2+m/8, right-m/4, right-m/8, right (where m = right - left)</description></item>
/// <item><description>Divide the 9 samples into 3 groups of 3 elements each</description></item>
/// <item><description>Compute the median of each group using 2-3 comparisons (9 comparisons total for all groups)</description></item>
/// <item><description>Compute the median of the three medians using 2-3 additional comparisons</description></item>
/// <item><description>Total overhead: 11-12 comparisons per partition call</description></item>
/// <item><description><strong>For arrays &lt; 64 elements:</strong> Fall back to median-of-3 to avoid sampling degeneration</description></item>
/// <item><description>Rationale: When m/8 becomes 0 (small arrays), median-of-9 samples duplicate indices, wasting comparisons without improving pivot quality</description></item>
/// <item><description>Example: For 32 elements, m8=2 is still useful; for 16 elements, m8=1 causes overlap; for 8 elements, m8=0 causes severe duplication</description></item>
/// <item><description>Threshold 64 ensures m8 ≥ 4, maintaining well-distributed sampling across all 9 positions</description></item>
/// </list>
/// This sampling strategy reduces worst-case probability from O(1/n³) (median-of-3) to approximately O(1/n⁹) for large arrays,
/// and provides improved pivot quality for challenging input patterns such as sorted, reverse-sorted, mountain-shaped, and adversarially-crafted arrays.
/// The median-of-medians approach increases the likelihood that the pivot is close to the true median, helping to produce more balanced partitions.</description></item>
/// <item><description><strong>Pivot Stays In Place:</strong> Only the pivot VALUE is used; the sampled element is never relocated.
/// Relocating the pivot (e.g. swapping it to the right end before partitioning) breaks sorted runs: the displaced element
/// forces the partition to rotate the &gt; pivot region, which degrades later pivot sampling on sorted and nearly-sorted input.</description></item>
/// <item><description><strong>Hoare Bidirectional Partition:</strong> Two pointers scan toward each other:
/// <list type="bullet">
/// <item><description>i moves forward while array[i] &lt; pivot; j moves backward while pivot &lt; array[j]</description></item>
/// <item><description>When both stop and i ≤ j, array[i] and array[j] are exchanged and both pointers advance</description></item>
/// <item><description>The scans terminate because the pivot value is present in the range, providing a stopper for both directions</description></item>
/// <item><description>Elements already on the correct side are never moved, so sorted runs survive partitioning intact</description></item>
/// </list>
/// After partitioning, no element in [left, j] exceeds the pivot value and no element in [i, right] is below it (j &lt; i).</description></item>
/// <item><description><strong>Termination Guarantee:</strong> The algorithm terminates for all inputs because:
/// <list type="bullet">
/// <item><description>Progress property: Each crossing scan performs at least one pointer advance, and both subranges [left, j] and [i, right] are strictly smaller than [left, right]</description></item>
/// <item><description>Base case reached: The loop condition (left &lt; right) ensures termination when the range contains ≤ 1 element</description></item>
/// <item><description>Expected recursion depth: O(log n) with median-of-9 pivot selection (comparable to median-of-3)</description></item>
/// <item><description>Tail recursion optimization: The implementation recursively processes only the smaller partition and loops on the larger one, ensuring O(log n) stack depth even in adversarial cases</description></item>
/// </list>
/// The Hoare partition scheme guarantees progress even on arrays with many duplicate elements
/// (equal elements stop both scans and are exchanged, which keeps the split balanced).</description></item>
/// </list>
/// <para><strong>Performance Characteristics:</strong></para>
/// <list type="bullet">
/// <item><description>Family      : Partitioning (Divide and Conquer)</description></item>
/// <item><description>Stable      : No (partitioning does not preserve relative order of equal elements)</description></item>
/// <item><description>In-place    : Yes (O(log n) auxiliary space for recursion stack, O(1) for partitioning)</description></item>
/// <item><description>Best case   : Θ(n log n) - Sorted input partitions perfectly with zero effective swaps</description></item>
/// <item><description>Average case: Θ(n log n) - Tukey's ninther lowers the leading constant below median-of-3's (12/7) n ln n ≈ 1.19 n log₂ n</description></item>
/// <item><description>Worst case  : O(n²) - Occurs when partitioning is maximally unbalanced (probability &lt; 1/n⁹, extremely unlikely)</description></item>
/// <item><description>Comparisons : Θ(n log n) average, O(n²) worst - one comparison per element per partition, plus up to 12 per partition of 64 or more elements for the ninther and up to 3 below that</description></item>
/// <item><description>Swaps       : Θ(n log n) average, O(n) best - the partition exchanges misplaced pairs; on sorted input the scans meet on the pivot, one swap of it with itself per partition</description></item>
/// <item><description>Index Reads : Θ(n log n) average, O(n²) worst - every partition level reads each element of the range it splits, plus the nine samples per pivot choice</description></item>
/// <item><description>Index Writes: Θ(n log n) average, O(n²) worst - each swap writes two positions, so the writes follow the swap count</description></item>
/// <item><description>Space       : O(log n) - recursion stack only; partitioning itself is O(1)</description></item>
/// </list>
/// <para><strong>Partition scheme:</strong> Hoare bidirectional partition with a median-of-9 pivot value.
/// Equal keys split evenly, so duplicate-heavy input stays O(n log n); use <see cref="QuickSort3way"/> for the Θ(n log k) duplicate-specialized variant.</para>
/// <para><strong>Comparer contract:</strong></para>
/// <para>The Hoare scans stop at the pivot value and at the pairs already swapped, which only a consistent comparer guarantees. Element
/// access is unchecked, so the cursors are also checked against the range. The natural order of a primitive type is always consistent, and
/// the checks are compiled out for it. A comparer that is not a consistent total order can make the sort throw
/// <see cref="InvalidOperationException"/>. Either way the range keeps its elements, in an unspecified order, and nothing outside the range
/// is read or written.</para>
/// <para><strong>Reference:</strong></para>
/// <para>Wiki: https://en.wikipedia.org/wiki/Quicksort</para>
/// </remarks>
public static class QuickSortMedian9
{
    /// <summary>
    /// Whether this algorithm preserves the relative order of elements that compare equal.
    /// </summary>
    /// <remarks>Verified by QuickSortMedian9Tests, which derives from SortTestsBase.</remarks>
    public static bool IsStable => false;

    // Buffer identifiers for visualization
    private const int BUFFER_MAIN = 0;       // Main input array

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
    /// <typeparam name="T">The type of elements in the span.</typeparam>
    /// <typeparam name="TComparer">The type of comparer to use for element comparisons.</typeparam>
    /// <typeparam name="TContext">The type of context for tracking operations.</typeparam>
    /// <param name="span">The span containing elements to sort.</param>
    /// <param name="first">The inclusive start index of the range to sort.</param>
    /// <param name="last">The exclusive end index of the range to sort.</param>
    /// <param name="comparer">The comparer to use for element comparisons.</param>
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
        SortCore(s, first, last - 1);
    }

    /// <summary>
    /// Sorts the subrange [left..right] (both inclusive) using the provided sort context.
    /// This overload accepts a SortSpan directly for use by other algorithms that already have a SortSpan instance.
    /// Uses tail recursion optimization to limit stack depth to O(log n) by recursing only on smaller partition.
    /// </summary>
    /// <typeparam name="T">The type of elements in the span.</typeparam>
    /// <typeparam name="TComparer">The type of comparer to use for element comparisons.</typeparam>
    /// <typeparam name="TContext">The type of context for tracking operations.</typeparam>
    /// <param name="s">The SortSpan wrapping the span to sort.</param>
    /// <param name="left">The inclusive start index of the range to sort.</param>
    /// <param name="right">The inclusive end index of the range to sort.</param>
    internal static void SortCore<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int left, int right)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        while (left < right)
        {
            // Phase 1. Select pivot using median-of-9 or median-of-3 strategy
            // For small ranges (< 64 elements), median-of-9 sampling degrades due to m8 becoming 0,
            // causing duplicate index sampling and wasted comparisons. Fall back to median-of-3.
            int pivotIndex;
            var rangeSize = right - left + 1;

            if (rangeSize < 64)
            {
                // Small range: use median-of-3 to avoid sampling degeneration
                var mid = left + (right - left) / 2;
                pivotIndex = MedianOf3Index(s, left, mid, right);
            }
            else
            {
                // Large range: use full median-of-9 for superior pivot quality
                pivotIndex = MedianOf9Index(s, left, right);
            }

            // Use the pivot VALUE without relocating the element.
            // Moving the pivot (e.g. to the right end) breaks sorted runs: the displaced element turns the
            // > pivot region into a rotated pattern that degrades later pivot sampling on sorted / nearly-sorted input.
            s.Context.OnPhase(SortPhase.QuickSortPartition, left, right, pivotIndex);
            s.Context.OnRole(pivotIndex, BUFFER_MAIN, RoleType.Pivot);
            var pivot = s.Read(pivotIndex);

            // Phase 2. Hoare bidirectional partition.
            // Scans stop at elements on the wrong side and exchange them; elements already in place are
            // never moved, so sorted runs survive partitioning (zero effective swaps on sorted input).
            // The pivot value is present in the range, which guarantees both inner scans terminate inside it with a consistent comparer.
            // Element access is unchecked, so the cursors are also checked against the range. The natural order of a primitive type is
            // consistent, so the checks fold away for it.
            var i = left;
            var j = right;
            var checkCursors = !s.UsesNaturalPrimitiveOrder;

            while (i <= j)
            {
                // Move i forward while elements are less than pivot
                while (s.IsElementLessThan(i, pivot))
                {
                    i++;
                    if (checkCursors && i > right) ThrowHelper.ThrowInconsistentComparer();
                }

                // Move j backward while elements are greater than pivot
                while (s.IsValueLessThan(pivot, j))
                {
                    j--;
                    if (checkCursors && j < left) ThrowHelper.ThrowInconsistentComparer();
                }

                // Swap if pointers haven't crossed
                if (i <= j)
                {
                    s.Swap(i, j);
                    i++;
                    j--;
                }
            }

            s.Context.OnRole(pivotIndex, BUFFER_MAIN, RoleType.None);

            // After partitioning: no element in [left, j] is greater than the pivot value,
            // and no element in [i, right] is less than the pivot value (j < i).
            // Phase 3. Tail recursion optimization: recurse on smaller partition, loop on the larger one.
            // This bounds the call-stack depth to O(log n) even on adversarial inputs.
            var leftSize = j - left + 1;
            var rightSize = right - i + 1;

            if (leftSize < rightSize)
            {
                // Recurse on smaller left partition
                if (left < j)
                {
                    SortCore(s, left, j);
                }
                // Tail recursion: continue loop with right partition
                left = i;
            }
            else
            {
                // Recurse on smaller right partition
                if (i < right)
                {
                    SortCore(s, i, right);
                }
                // Tail recursion: continue loop with left partition
                right = j;
            }
        }
    }

    /// <summary>
    /// Returns the median index among three elements at specified indices.
    /// This method performs exactly 2-3 comparisons to determine the median index.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int MedianOf3Index<T, TComparer, TContext>(in SortSpan<T, TComparer, TContext> s, int lowIdx, int midIdx, int highIdx)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        // Use SortSpan.Compare to track statistics
        var cmpLowMid = s.Compare(lowIdx, midIdx);

        if (cmpLowMid > 0) // low > mid
        {
            var cmpMidHigh = s.Compare(midIdx, highIdx);
            if (cmpMidHigh > 0) // low > mid > high
            {
                return midIdx; // mid is median
            }
            else // low > mid, mid <= high
            {
                var cmpLowHigh = s.Compare(lowIdx, highIdx);
                return cmpLowHigh > 0 ? highIdx : lowIdx;
            }
        }
        else // low <= mid
        {
            var cmpMidHigh = s.Compare(midIdx, highIdx);
            if (cmpMidHigh > 0) // low <= mid, mid > high
            {
                var cmpLowHigh = s.Compare(lowIdx, highIdx);
                return cmpLowHigh > 0 ? lowIdx : highIdx;
            }
            else // low <= mid <= high
            {
                return midIdx; // mid is median
            }
        }
    }

    /// <summary>
    /// Returns the median index among nine sampled elements from the array.
    /// This method samples elements at evenly distributed positions and computes
    /// the median of medians to select a high-quality pivot.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int MedianOf9Index<T, TComparer, TContext>(in SortSpan<T, TComparer, TContext> s, int low, int high)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        // Sample 9 indices at evenly distributed positions (divide range into 8 equal steps)
        var step = (high - low) / 8;
        var i1 = low;
        var i2 = low + step;
        var i3 = low + step * 2;
        var i4 = low + step * 3;
        var i5 = low + step * 4;
        var i6 = low + step * 5;
        var i7 = low + step * 6;
        var i8 = low + step * 7;
        var i9 = high;

        // Compute median index of three groups
        var median1Idx = MedianOf3Index(s, i1, i2, i3);
        var median2Idx = MedianOf3Index(s, i4, i5, i6);
        var median3Idx = MedianOf3Index(s, i7, i8, i9);

        // Return median index of the three median indices
        return MedianOf3Index(s, median1Idx, median2Idx, median3Idx);
    }
}
