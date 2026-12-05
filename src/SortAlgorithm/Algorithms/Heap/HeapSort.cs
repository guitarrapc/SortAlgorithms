using SortAlgorithm.Contexts;
using System.Runtime.CompilerServices;

namespace SortAlgorithm.Algorithms;

/// <summary>
/// 配列から、常に最大の要素をルートにもつヒープ（二分ヒープ）を作成します（この時点で不安定）。
/// その後、ルート要素を末尾要素と交換し、ヒープサイズを縮小してヒープ構造を再維持します。これを繰り返すことで、ヒープの最大値が常にルートに保たれ、ソート済み配列に追加されることで自然とソートが行われます。
/// 本実装は、ふるい落としの各段で親と大きいほうの子を交換する、ごく一般的なHeapSortです。値を脇に置いて子を持ち上げる形と、分岐しない子の選択は <see cref="HeapSortBranchless"/> にあります。
/// <br/>
/// Builds a heap (binary heap) from the array where the root always contains the maximum element (which is inherently unstable).
/// Then, swaps the root (maximum) with the last element, reduces the heap size, and re-establishes the heap property. Repeating this process produces a sorted array.
/// This implementation is the plain form: at every level the sift-down exchanges the node with its larger child. Holding the sifted value aside while children move up,
/// and choosing the larger child without a branch, are in <see cref="HeapSortBranchless"/>.
/// </summary>
/// <remarks>
/// <para><strong>Theoretical Conditions for Correct Heapsort:</strong></para>
/// <list type="number">
/// <item><description><strong>Heap Property Maintenance:</strong> For a max-heap, every parent node must be greater than or equal to its children.
/// For array index i, left child is at 2i+1 and right child is at 2i+2. This implementation correctly maintains this property through the iterative swap-based sift-down.</description></item>
/// <item><description><strong>Build Heap Phase:</strong> The initial heap construction starts from the last non-leaf node (n/2 - 1) and heapifies downward to index 0.
/// Uses the standard top-down sift-down at each node: compare root with both children, swap with the larger child if needed, and repeat until the heap property is satisfied.
/// This bottom-up traversal runs in O(n) time, which is more efficient than the naive O(n log n) top-down construction.</description></item>
/// <item><description><strong>Extract Max Phase:</strong> Repeatedly swaps the root (maximum element) with the last element, reduces the heap size by one, and re-heapifies from the new root.
/// This phase performs n-1 extractions, each requiring O(log n) heapify operations, totaling O(n log n).</description></item>
/// <item><description><strong>Standard Heapify:</strong> Uses the textbook swap-based iterative sift-down.
/// Compares the root with its left and right children, identifies the largest, swaps root with that child if needed, and continues downward until the heap property is satisfied or a leaf is reached.
/// Each level requires 2 comparisons (left vs. current largest, right vs. current largest), giving approximately 2 log n comparisons per call.</description></item>
/// </list>
/// <para><strong>Performance Characteristics:</strong></para>
/// <list type="bullet">
/// <item><description>Family      : Heap / Selection</description></item>
/// <item><description>Stable      : No (heap operations do not preserve relative order of equal elements)</description></item>
/// <item><description>In-place    : Yes (O(1) auxiliary space)</description></item>
/// <item><description>Best case   : Θ(n) - when all keys are equal, every sift stops at its first level; with distinct keys the best case is Θ(n log n)</description></item>
/// <item><description>Average case: Θ(n log n) - Build heap O(n) + n-1 extractions with O(log n) heapify each</description></item>
/// <item><description>Worst case  : O(n log n) - Guaranteed upper bound regardless of input distribution</description></item>
/// <item><description>Comparisons : ~2n log n - 2 comparisons per level during sift-down (left child check + right child check)</description></item>
/// <item><description>Swaps       : ~n log n - One swap per level during sift-down, plus n-1 root-to-end swaps in extraction</description></item>
/// <item><description>Index Reads : Θ(n log n) - every sift-down reads the children at each level it descends</description></item>
/// <item><description>Index Writes: Θ(n log n) - each swap writes two positions, so the writes follow the swap count</description></item>
/// <item><description>Space       : O(1) - the heap occupies the input span itself</description></item>
/// </list>
/// <para><strong>Cache behaviour:</strong> poor locality — the heap's parent/child index arithmetic jumps through memory, so extraction misses cache far more than a sequential algorithm.</para>
/// <para><strong>Why "Heap / Selection" Family?:</strong></para>
/// <para>
/// HeapSort belongs to the Selection sort family. Like Selection Sort, it repeatedly
/// selects the maximum element and places it at the end of the sorted portion.
/// The key difference is the selection mechanism:
/// </para>
/// <list type="bullet">
/// <item><description>Selection Sort: Linear search O(n) to find maximum</description></item>
/// <item><description>Heap Sort: Heap structure O(log n) to extract maximum</description></item>
/// </list>
/// <para>
/// Thus, HeapSort is essentially an optimized Selection Sort using a heap data structure,
/// improving time complexity from O(n²) to O(n log n).
/// </para>
/// <para><strong>Implementation Notes:</strong></para>
/// <list type="bullet">
/// <item><description>This is the plain form, kept free of the techniques that <see cref="HeapSortBranchless"/> adds: the sift-down exchanges at every level,
/// the larger child is found with a branch on each comparison, and extraction exchanges the root with the last element before sifting.</description></item>
/// <item><description>Uses iterative heapify (loop) instead of recursive for stack safety</description></item>
/// <item><description>Builds max-heap for ascending sort (min-heap would produce descending order)</description></item>
/// <item><description>Its poor cache locality makes it slower than partitioning sorts once the array outgrows the cache. The hybrid sorts that fall back to
/// a heapsort (<see cref="IntroSort"/>, <see cref="PDQSort"/>) use <see cref="HeapSortBranchless"/>.</description></item>
/// </list>
/// <para><strong>History:</strong></para>
/// <para>Tree selection (<see cref="TournamentSort"/>) came first: Friend described it in 1956, and Williams published heapsort
/// in 1964. Knuth, TAOCP Vol. 3 (2nd ed.) §5.2.3, pp. 143-145, introduces heapsort as the way to remove the -∞ "holes"
/// that tree selection leaves behind, and the separate output area it needs. On p. 144 he credits J. W. J. Williams
/// (CACM 7 (1964), 347-348) with the discovery. That order is how Knuth explains it. No record shows that Williams started
/// from tree selection. So heapsort borrows the idea of selecting the winner with a tree; it is not a direct descendant
/// of tournament sort.</para>
/// <para><strong>Reference:</strong></para>
/// <para>Wiki: https://en.wikipedia.org/wiki/Heapsort</para>
/// </remarks>
public static class HeapSort
{
    /// <summary>
    /// Whether this algorithm preserves the relative order of elements that compare equal.
    /// </summary>
    /// <remarks>Verified by HeapSortTests, which derives from SortTestsBase.</remarks>
    public static bool IsStable => false;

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

        // Build heap.
        // Index-valued phase parameters and roles use the span's own coordinates, matching what
        // Read/Write/Compare/Swap report. HeapExtract's parameters are step counts, not indices.
        s.Context.OnPhase(SortPhase.HeapBuild, s.Offset + first, s.Offset + last - 1);
        for (var i = first + n / 2 - 1; i >= first; i--)
        {
            Heapify(s, i, n, first);
        }

        // Extract elements from heap
        var totalExtractions = n - 1;
        for (var i = last - 1; i > first; i--)
        {
            s.Context.OnPhase(SortPhase.HeapExtract, last - i, totalExtractions);
            s.Context.OnRole(s.Offset + first, s.BufferId, RoleType.CurrentMax);

            // Move current root to end
            s.Swap(first, i);

            s.Context.OnRole(s.Offset + first, s.BufferId, RoleType.None);

            // Re-heapify the reduced heap (standard sift-down)
            Heapify(s, first, i - first, first);
        }
    }

    /// <summary>
    /// Restores the heap property for a subtree rooted at the specified index using iterative sift-down.
    /// </summary>
    /// <typeparam name="T">The type of elements in the span. Must implement <see cref="IComparable{T}"/>.</typeparam>
    /// <param name="s">The SortSpan containing the elements and context for tracking operations.</param>
    /// <param name="root">The index of the root node of the subtree to heapify.</param>
    /// <param name="size">The size of the heap (number of elements to consider).</param>
    /// <param name="offset">The starting index offset for the heap within the span.</param>
    /// <remarks>
    /// This method implements the sift-down operation to maintain the max-heap property.
    /// It iteratively compares the parent node with its left and right children, swapping with the larger child if needed,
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
            var largest = root;
            var left = 2 * (root - offset) + 1 + offset;
            var right = 2 * (root - offset) + 2 + offset;

            // If left child is larger than root
            if (left < offset + size && s.IsGreaterAt(left, largest))
            {
                largest = left;
            }

            // If right child is larger than largest so far
            if (right < offset + size && s.IsGreaterAt(right, largest))
            {
                largest = right;
            }

            // If largest is not root, swap and heapify the affected sub-tree
            if (largest != root)
            {
                s.Swap(root, largest);
                root = largest;
            }
            else
            {
                break;
            }
        }
    }
}
