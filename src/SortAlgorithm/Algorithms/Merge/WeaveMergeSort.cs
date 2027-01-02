using SortAlgorithm.Contexts;

namespace SortAlgorithm.Algorithms;

/// <summary>
/// Weave Merge Sortは、ソート済みの左右の半分を比較せずに1つおきに織り交ぜ（右の半分の先頭が先）、織り交ぜた範囲を挿入ソートで仕上げるソートです。
/// 両方の半分の値が同じように散らばっていれば、織り交ぜた時点で各要素は最終位置の近くにあり、挿入ソートの仕事は少なくなります。
/// 織り交ぜは配列の中で行うため、補助配列を使いません。
/// <br/>
/// Weave Merge Sort interleaves two sorted halves alternately without comparing anything, starting with the first element of the
/// right half, and then finishes the woven range with insertion sort.
/// When the values of both halves are spread alike, weaving leaves every element near its final position, so little is left for the
/// insertion sort. The weave happens inside the array, so no auxiliary array is needed.
/// </summary>
/// <remarks>
/// <para>This is not Merge Insertion Sort (Ford-Johnson), which pairs elements to minimize comparisons; see <see cref="MergeInsertionSort"/>.</para>
/// <para><strong>Theoretical Conditions for Correct Weave Merge Sort:</strong></para>
/// <list type="number">
/// <item><description><strong>Divide Step:</strong> The range is split into a left half of ⌊n/2⌋ elements and a right half of ⌈n/2⌉ elements,
/// and both are sorted recursively. A range of at most one element is already sorted.</description></item>
/// <item><description><strong>Weave (In-Shuffle):</strong> Halves L0 L1 L2 and R0 R1 R2 become R0 L0 R1 L1 R2 L2. The elements of the right half
/// are taken from left to right, and each one is moved down to its slot while the elements in between shift one position up.
/// When the length is odd, the right half has one more element, so the range starts and ends with an element of the right half and
/// the two halves alternate throughout.</description></item>
/// <item><description><strong>Insertion Sort:</strong> The weave is a fixed permutation that never looks at the values, so correctness
/// rests on the insertion sort of the whole range that follows it.</description></item>
/// </list>
/// <para><strong>Performance Characteristics:</strong></para>
/// <list type="bullet">
/// <item><description>Family      : Hybrid (Merge + Insertion)</description></item>
/// <item><description>Stable      : No (the weave puts an element of the right half in front of an equal one of the left half)</description></item>
/// <item><description>In-place    : Yes (no auxiliary array; the recursion needs an O(log n) stack)</description></item>
/// <item><description>Best case   : O(n²) - The weave moves about n²/8 elements for a range of n whatever the values are, and T(n) = 2T(n/2) + O(n²) is O(n²)</description></item>
/// <item><description>Average case: O(n²) - The weaves dominate; the insertion sorts add O(n√n) on random input</description></item>
/// <item><description>Worst case  : O(n²) - An insertion sort of a range of n is at most quadratic as well, and the recurrence does not change</description></item>
/// <item><description>Comparisons : Best O(n log n), Average O(n√n), Worst O(n²) - Only the insertion sorts compare. Best is a weave that is already in order at every level, such as equal elements; sorted and reverse-sorted input are both quadratic, because the weave interleaves halves that do not overlap</description></item>
/// <item><description>Swaps       : 0 - Both the weave and the insertion sort hold one element and shift the others</description></item>
/// <item><description>Index Reads : O(n²) - The weave reads every element it shifts, for any input</description></item>
/// <item><description>Index Writes: O(n²) - The weave writes every element it shifts, for any input</description></item>
/// <item><description>Space       : O(log n) - Recursion stack; the elements stay in the array except for the one being moved</description></item>
/// </list>
/// <para><strong>Implementation note – operation counts of the weave:</strong></para>
/// <para>With m = ⌊n/2⌋ elements in the left half, the weave takes m elements out of the right half. Each of them moves m, m-1, ..., 1 positions,
/// so the weave costs m(m+3)/2 writes and as many reads, and no comparisons. On sorted input with distinct values the woven range has
/// m(m+1)/2 inversions, all of which the insertion sort has to undo.</para>
/// <para><strong>Implementation note – relation to Shellsort:</strong></para>
/// <para>After the weave, the elements at even offsets are sorted and so are those at odd offsets. The insertion sort therefore does the work of
/// the last pass (gap 1) of a Shellsort with power-of-two gaps, which is where the O(n√n) for random input comes from.</para>
/// <para><strong>History:</strong></para>
/// <para>No paper was found. The Sorting Algorithms Wiki names w0rthy as the author and gives no year and no source for it. The same page
/// credits aphitorite with two later variants, from October and December 2020, that weave in O(n log n) and O(n); this class implements the
/// original. In-place merging that starts from a perfect shuffle had been published earlier by Ellis and Markov (2000) and by Dalkılıç,
/// Acar and Tokatlı (2011); they finish the merge with rotations, and no source was found that derives this sort from them.</para>
/// <para>This implementation is written from the prose description on the wiki page. It is not a port of any existing source.</para>
/// <para><strong>Reference:</strong></para>
/// <para>Wiki: https://sortingalgos.miraheze.org/wiki/Weave_Merge_sort</para>
/// <para>Related: John Ellis and Minko Markov, "In situ, stable merging by way of the perfect shuffle", The Computer Journal 43(1):40–53 (2000) https://webhome.cs.uvic.ca/~jellis/shufflemerge.html</para>
/// </remarks>
public static class WeaveMergeSort
{
    /// <summary>
    /// Whether this algorithm preserves the relative order of elements that compare equal.
    /// </summary>
    /// <remarks>Verified by WeaveMergeSortTests, which pins a pair of equal elements that changes places.</remarks>
    public static bool IsStable => false;

    // Buffer identifiers for visualization
    private const int BUFFER_MAIN = 0;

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
    /// <typeparam name="TContext">The type of context for tracking operations.</typeparam>
    /// <param name="span">The span of elements to sort in place.</param>
    /// <param name="context">The sort context for tracking operations. Cannot be null.</param>
    public static void Sort<T, TContext>(Span<T> span, TContext context)
        where T : IComparable<T>
        where TContext : ISortContext
        => Sort(span, new ComparableComparer<T>(), context);

    /// <summary>
    /// Sorts the elements in the specified span using the provided comparer and sort context.
    /// This is the full-control version with explicit TComparer and TContext type parameters.
    /// </summary>
    /// <typeparam name="T">The type of elements in the span.</typeparam>
    /// <typeparam name="TComparer">The type of comparer to use for element comparisons.</typeparam>
    /// <typeparam name="TContext">The type of context for tracking operations.</typeparam>
    /// <param name="span">The span of elements to sort in place.</param>
    /// <param name="comparer">The comparer to use for element comparisons.</param>
    /// <param name="context">The sort context for tracking operations. Cannot be null.</param>
    public static void Sort<T, TComparer, TContext>(Span<T> span, TComparer comparer, TContext context)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        if (span.Length <= 1) return;

        var s = new SortSpan<T, TComparer, TContext>(span, context, comparer, BUFFER_MAIN);
        SortCore(s, 0, span.Length);
    }

    /// <summary>
    /// Sorts [first..last): sorts both halves, weaves them, and insertion-sorts the woven range.
    /// </summary>
    /// <param name="s">The SortSpan wrapping the span to sort.</param>
    /// <param name="first">The inclusive start index of the range.</param>
    /// <param name="last">The exclusive end index of the range.</param>
    private static void SortCore<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int first, int last)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        if (last - first <= 1) return;

        // Rounding down gives the right half the extra element of an odd length.
        var mid = first + (last - first) / 2;
        SortCore(s, first, mid);
        SortCore(s, mid, last);

        s.Context.OnPhase(SortPhase.WeaveMergeWeave, first, mid - 1, last - 1);
        Weave(s, first, mid);

        s.Context.OnPhase(SortPhase.WeaveMergeInsertionSort, first, last - 1);
        InsertionSort.SortCore(s, first, last);
    }

    /// <summary>
    /// Interleaves [first..mid) and the right half that starts at mid: R0 L0 R1 L1 and so on.
    /// </summary>
    /// <remarks>
    /// The k-th element taken from the right half belongs at first + 2k. The elements between that slot and its own position are
    /// exactly the left elements that are not woven yet, so shifting them one position up keeps their order. The loop ends when
    /// none is left; the extra right element of an odd length is then already in place.
    /// </remarks>
    /// <param name="s">The SortSpan wrapping the span to sort.</param>
    /// <param name="first">The inclusive start index of the left half.</param>
    /// <param name="mid">The inclusive start index of the right half.</param>
    private static void Weave<T, TComparer, TContext>(in SortSpan<T, TComparer, TContext> s, int first, int mid)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        var target = first;
        for (var source = mid; target < source; source++)
        {
            var held = s.Read(source);
            for (var i = source; i > target; i--)
            {
                s.Write(i, s.Read(i - 1));
            }
            s.Write(target, held);
            target += 2;
        }
    }
}
