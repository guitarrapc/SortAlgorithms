using SortAlgorithm.Contexts;
using System.Runtime.CompilerServices;

namespace SortAlgorithm.Algorithms;

/// <summary>
/// 配列から、常に最小の要素をルートにもつヒープ（最小二分ヒープ）を作成します（この時点で不安定）。
/// その後、ルート（最小値）を末尾要素と交換し、ヒープサイズを縮小してヒープ構造を再維持します。
/// これにより降順の配列が得られるため、最後に反転して昇順にします。
/// 本実装は <see cref="HeapSort"/> の向きを逆にした形で、ふるい落としの各段で親と小さいほうの子を交換します。
/// <br/>
/// Builds a min-heap (binary heap) from the array where the root always contains the minimum element (which is inherently unstable).
/// Then, swaps the root (minimum) with the last element, reduces the heap size, and re-establishes the heap property.
/// This produces a descending array, which is then reversed to obtain ascending order.
/// This implementation is <see cref="HeapSort"/> with the order turned around: at every level the sift-down exchanges the node with its smaller child.
/// </summary>
/// <remarks>
/// <para><strong>Theoretical Conditions for Correct MinHeapSort:</strong></para>
/// <list type="number">
/// <item><description><strong>Min-Heap Property Maintenance:</strong> Every parent node must be less than or equal to its children.
/// For array index i, left child is at 2i+1 and right child is at 2i+2. This implementation maintains this property through the iterative swap-based sift-down.</description></item>
/// <item><description><strong>Build Heap Phase:</strong> Floyd's construction sifts down every internal node, from the last one (n/2 - 1) to the root, in O(n) time.</description></item>
/// <item><description><strong>Extract Min Phase:</strong> Repeatedly swaps the root (minimum element) with the last element, reduces the heap size by one, and re-heapifies from the new root.
/// This produces a descending order because the smallest elements are moved to the end first.</description></item>
/// <item><description><strong>Reverse Phase:</strong> After all extractions, the array is in descending order. A simple O(n) reversal converts it to ascending order.</description></item>
/// <item><description><strong>Sift-Down:</strong> Top-down in both phases, as in <see cref="HeapSort"/>. At each level the left child is compared with the node, then the right child with the smaller of those two;
/// the node is swapped with the smaller child if that child is smaller, and the sift stops as soon as the node is not larger than either child.</description></item>
/// </list>
/// <para><strong>Performance Characteristics:</strong></para>
/// <list type="bullet">
/// <item><description>Family      : Heap / Selection</description></item>
/// <item><description>Stable      : No (heap operations do not preserve relative order of equal elements)</description></item>
/// <item><description>In-place    : Yes (O(1) auxiliary space)</description></item>
/// <item><description>Best case   : Θ(n) - when all keys are equal, every sift stops at its first level; with distinct keys the best case is Θ(n log n)</description></item>
/// <item><description>Average case: Θ(n log n) - Build heap O(n) + n-1 extractions with O(log n) heapify each + O(n) reversal</description></item>
/// <item><description>Worst case  : O(n log n) - Guaranteed upper bound regardless of input distribution</description></item>
/// <item><description>Comparisons : ~2n log n - 2 comparisons per level during sift-down (left child check + right child check)</description></item>
/// <item><description>Swaps       : ~n log n - One swap per level during sift-down, plus n-1 root-to-end swaps in extraction and n/2 swaps in the final reversal</description></item>
/// <item><description>Index Reads : Θ(n log n) - every sift-down reads the children at each level it descends</description></item>
/// <item><description>Index Writes: Θ(n log n) - each swap writes two positions, so the writes follow the swap count</description></item>
/// <item><description>Space       : O(1) - the heap occupies the input span itself</description></item>
/// </list>
/// <para><strong>Cache behaviour:</strong> poor locality — the heap's parent/child index arithmetic jumps through memory, so extraction misses cache far more than a sequential algorithm.</para>
/// <para><strong>Difference from <see cref="HeapSort"/>:</strong></para>
/// <list type="bullet">
/// <item><description>Uses min-heap (parent ≤ children) instead of max-heap (parent ≥ children)</description></item>
/// <item><description>Extraction phase produces descending order, requiring a final O(n) reversal step</description></item>
/// <item><description>Total work is O(n log n) + O(n) = O(n log n), same asymptotic complexity as HeapSort</description></item>
/// </list>
/// <para><strong>Implementation Notes:</strong></para>
/// <list type="bullet">
/// <item><description>This is the plain form, as <see cref="HeapSort"/> is: the sift-down exchanges at every level, the smaller child is found with a branch on each comparison,
/// and extraction exchanges the root with the last element before sifting. The techniques that avoid the exchanges and the branch are in <see cref="HeapSortBranchless"/>.</description></item>
/// <item><description>Uses iterative heapify (loop) instead of recursive for stack safety</description></item>
/// <item><description>Builds min-heap then reverses for ascending sort (max-heap directly produces ascending order without reversal)</description></item>
/// <item><description>Does the work of HeapSort plus the final reversal</description></item>
/// </list>
/// <para><strong>Reference:</strong></para>
/// <para>Wiki: https://en.wikipedia.org/wiki/Heapsort</para>
/// <para>Wiki: https://en.wikipedia.org/wiki/Heap_(data_structure)</para>
/// </remarks>
public static class MinHeapSort
{
    /// <summary>
    /// Whether this algorithm preserves the relative order of elements that compare equal.
    /// </summary>
    /// <remarks>Verified by MinHeapSortTests, which derives from SortTestsBase.</remarks>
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
    /// Sorts the subrange [first..last) using the provided comparer and sort context.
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
        SortCore(s, first, last);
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
    internal static void SortCore<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int first, int last)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        var n = last - first;

        // Build min-heap
        s.Context.OnPhase(SortPhase.MinHeapBuild, first, last - 1);
        for (var i = first + n / 2 - 1; i >= first; i--)
        {
            Heapify(s, i, n, first);
        }

        // Extract elements from min-heap (produces descending order)
        var totalExtractions = n - 1;
        for (var i = last - 1; i > first; i--)
        {
            s.Context.OnPhase(SortPhase.MinHeapExtract, last - i, totalExtractions);
            s.Context.OnRole(first, BUFFER_MAIN, RoleType.CurrentMin);

            // Move current root (minimum) to end
            s.Swap(first, i);

            s.Context.OnRole(first, BUFFER_MAIN, RoleType.None);

            // Re-heapify the reduced heap (standard sift-down)
            Heapify(s, first, i - first, first);
        }

        // Reverse the range to convert descending order to ascending order
        s.Context.OnPhase(SortPhase.Reverse, first, last - 1);
        Reverse(s, first, last - 1);
    }

    /// <summary>
    /// Restores the min-heap property for a subtree rooted at the specified index using iterative sift-down.
    /// </summary>
    /// <typeparam name="T">The type of elements in the span.</typeparam>
    /// <typeparam name="TComparer">The type of the comparer.</typeparam>
    /// <typeparam name="TContext">The type of the sort context.</typeparam>
    /// <param name="s">The SortSpan containing the elements and context for tracking operations.</param>
    /// <param name="root">The index of the root node of the subtree to heapify.</param>
    /// <param name="size">The size of the heap (number of elements to consider).</param>
    /// <param name="offset">The starting index offset for the heap within the span.</param>
    /// <remarks>
    /// This method implements the sift-down operation to maintain the min-heap property.
    /// It iteratively compares the parent node with its left and right children, swapping with the smaller child if needed,
    /// and continues down the tree until the heap property is satisfied or a leaf node is reached.
    /// <para>Time Complexity: O(log n) - Worst case traverses from root to leaf (height of the tree).</para>
    /// <para>Space Complexity: O(1) - Uses iteration instead of recursion.</para>
    /// </remarks>
    private static void Heapify<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int root, int size, int offset)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        while (true)
        {
            var smallest = root;
            var left = 2 * (root - offset) + 1 + offset;
            var right = 2 * (root - offset) + 2 + offset;

            // If left child is smaller than root
            if (left < offset + size && s.IsLessAt(left, smallest))
            {
                smallest = left;
            }

            // If right child is smaller than smallest so far
            if (right < offset + size && s.IsLessAt(right, smallest))
            {
                smallest = right;
            }

            // If smallest is not root, swap and heapify the affected sub-tree
            if (smallest != root)
            {
                s.Swap(root, smallest);
                root = smallest;
            }
            else
            {
                break;
            }
        }
    }

    /// <summary>
    /// Reverses the elements in the range [lo..hi] (inclusive) in-place.
    /// Used to convert the descending order produced by min-heap extraction into ascending order.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Reverse<T, TComparer, TContext>(in SortSpan<T, TComparer, TContext> s, int lo, int hi)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        while (lo < hi)
        {
            s.Swap(lo, hi);
            lo++;
            hi--;
        }
    }
}
