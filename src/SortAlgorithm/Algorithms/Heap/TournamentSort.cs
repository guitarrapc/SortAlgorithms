using SortAlgorithm.Contexts;
using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace SortAlgorithm.Algorithms;

/// <summary>
/// 入力配列からトーナメントツリー（勝者木）を構築し、最小値を繰り返し取り出して出力領域へ順に書き出すことで昇順ソートを行います。
/// ヒープソートと同じ選択系ソートファミリーですが、ヒープの代わりに勝者木（外部ソートで使われる木構造）を用います。
/// <br/>
/// Builds a tournament tree (winner tree) from the input array, then repeatedly extracts the minimum element into an output area to produce an ascending sort.
/// This is the same Selection-family as HeapSort, but uses a winner tree — the structure found in external sort merge phases — instead of a heap.
/// </summary>
/// <remarks>
/// <para><strong>Theoretical Conditions for Correct Tournament Sort:</strong></para>
/// <list type="number">
/// <item><description><strong>Tournament Tree Structure:</strong> A complete binary tree with <c>size</c> leaves (next power of two ≥ n).
/// Each leaf stores the original span index of one element. Each internal node stores the index of the winner (smaller element) of its two children.
/// Padding leaves beyond n are set to <c>int.MaxValue</c> (sentinel for "no element").</description></item>
/// <item><description><strong>Build Phase:</strong> Bottom-up construction starting from the last internal node down to the root.
/// Each internal node is set to the winner of its two children. Total cost: O(n).</description></item>
/// <item><description><strong>Extract Phase:</strong> The root always holds the index of the current global minimum.
/// The minimum is written to the next position of the output area, its leaf is replaced with the sentinel,
/// and the tournament is replayed along that one leaf-to-root path in O(log n).</description></item>
/// <item><description><strong>Output Area:</strong> Tree selection writes its output to an area separate from the input
/// (Knuth, TAOCP Vol. 3, §5.2.3), and the sorted output is copied back at the end. The input elements never move while they compete.
/// Sorting in place instead would have to move a still-competing element into the winner's slot, which changes a second leaf
/// and doubles the replays; removing that output area is what heapsort was introduced for.</description></item>
/// <item><description><strong>Stability:</strong> A tie goes to the left contestant, and the leaves of a left subtree hold earlier elements,
/// so among equal keys the earliest one always wins first.</description></item>
/// </list>
/// <para><strong>Performance Characteristics:</strong></para>
/// <list type="bullet">
/// <item><description>Family      : Heap / Selection</description></item>
/// <item><description>Stable      : Yes (a tie goes to the left contestant, which holds the earlier element)</description></item>
/// <item><description>In-place    : No (O(n) output area in addition to the O(n) winner tree)</description></item>
/// <item><description>Best case   : Θ(n log n) - every extraction replays a leaf-to-root path</description></item>
/// <item><description>Average case: Θ(n log n)</description></item>
/// <item><description>Worst case  : Θ(n log n)</description></item>
/// <item><description>Comparisons : ~n log n - at most n - 1 to build, then at most log₂ size per extraction; a comparison is skipped when one contestant is the sentinel</description></item>
/// <item><description>Swaps       : 0 - winners are written to the output area and copied back</description></item>
/// <item><description>Index Reads : Θ(n log n) - each comparison reads both contestants, plus one read per winner and n for the copy back</description></item>
/// <item><description>Index Writes: Θ(n log n) - each replay rewrites the winner tree at every level it climbs, plus n output writes and n copied back</description></item>
/// <item><description>Space       : O(n) - integer winner tree and output area, both rented from ArrayPool</description></item>
/// </list>
/// <para><strong>Cache behaviour:</strong> poor — replaying a path jumps through non-sequential memory in the winner tree.</para>
/// <para><strong>Difference from HeapSort:</strong></para>
/// <list type="bullet">
/// <item><description>Uses an explicit winner tree (separate int[] array) and an output area instead of the in-place max-heap.</description></item>
/// <item><description>Extracts the minimum each round (ascending sort) rather than the maximum.</description></item>
/// <item><description>Requires O(n) auxiliary memory; HeapSort is fully in-place (O(1) aux).</description></item>
/// <item><description>Replay cost is at most <c>log2(size)</c> comparisons per extraction vs. ~2 log n for sift-down.</description></item>
/// <item><description>Stable, because a tie in a winner tree can be resolved by position; a heap's sift moves equal keys past each other.</description></item>
/// <item><description>Historically used as the merge-phase structure in external sorting (tape/disk merge).</description></item>
/// </list>
/// <para><strong>Implementation Notes:</strong></para>
/// <list type="bullet">
/// <item><description>Buffer 1 is the winner tree, whose entries are element indices; buffer 2 is the output area.</description></item>
/// <item><description>The last winner needs no replay: once it is written, the tree is empty.</description></item>
/// </list>
/// <para><strong>Reference:</strong></para>
/// <para>Wiki: https://en.wikipedia.org/wiki/Tournament_sort</para>
/// </remarks>
public static class TournamentSort
{
    /// <summary>
    /// Whether this algorithm preserves the relative order of elements that compare equal.
    /// </summary>
    /// <remarks>Verified by TournamentSortTests, which derives from StableSortTestsBase.</remarks>
    public static bool IsStable => true;

    // Buffer identifiers for visualization
    private const int BUFFER_MAIN = 0;       // Main input array
    private const int BUFFER_TREE = 1;       // Winner tree (stores span indices, not values)
    private const int BUFFER_OUTPUT = 2;     // Output area the winners are written to in order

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

        // size = next power of two >= n (tree leaf count; pads to a full binary tree)
        var size = (int)BitOperations.RoundUpToPowerOf2((uint)n);
        var treeSize = size << 1; // 2 * size; tree is 1-indexed, tree[0] unused

        const int Sentinel = int.MaxValue; // "no element" / infinity marker

        int[]? rentedTree = null;
        T[]? rentedOutput = null;
        try
        {
            var tree = (rentedTree = ArrayPool<int>.Shared.Rent(treeSize)).AsSpan(0, treeSize);
            rentedOutput = ArrayPool<T>.Shared.Rent(n);
            var output = new SortSpan<T, TComparer, TContext>(rentedOutput.AsSpan(0, n), s.Context, s.Comparer, BUFFER_OUTPUT);

            // Build
            s.Context.OnPhase(SortPhase.TournamentBuild, n, size);

            // Leaves: tree[size + i] = i (span-relative index) for i in [0, n),
            //         tree[size + i] = Sentinel for i in [n, size).
            for (var i = 0; i < n; i++)
                WriteTree(s, tree, size + i, i);
            for (var i = n; i < size; i++)
                WriteTree(s, tree, size + i, Sentinel);

            // Internal nodes built bottom-up (index size-1 down to 1).
            for (var i = size - 1; i >= 1; i--)
                WriteTree(s, tree, i, TournamentWinner(s, first, tree[i << 1], tree[(i << 1) | 1], Sentinel));

            // Extract
            // Each round writes the winner to the output area, retires its leaf and replays that one path.
            for (var k = 0; k < n; k++)
            {
                s.Context.OnPhase(SortPhase.TournamentExtract, k + 1, n);

                var winner = tree[1]; // root = index of current global minimum
                s.Context.OnRole(first + winner, BUFFER_MAIN, RoleType.CurrentMin);
                output.Write(k, s.Read(first + winner));
                s.Context.OnRole(first + winner, BUFFER_MAIN, RoleType.None);

                // The last winner leaves the tree empty, so there is nothing left to replay.
                if (k == n - 1) break;

                WriteTree(s, tree, size + winner, Sentinel);
                ReplayPath(s, first, tree, size + winner, Sentinel);
            }

            // The output area holds the sorted sequence; copy it back over the input range.
            output.CopyTo(0, s, first, n);
        }
        finally
        {
            if (rentedTree != null)
                ArrayPool<int>.Shared.Return(rentedTree);
            if (rentedOutput != null)
                ArrayPool<T>.Shared.Return(rentedOutput, clearArray: RuntimeHelpers.IsReferenceOrContainsReferences<T>());
        }
    }

    /// <summary>
    /// Returns the index of the winner (smaller element) between two tournament contestants.
    /// Returns the non-sentinel index when one contestant is exhausted. A tie goes to <paramref name="a"/>,
    /// the left contestant, which is what makes the sort stable.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int TournamentWinner<T, TComparer, TContext>(in SortSpan<T, TComparer, TContext> s, int first, int a, int b, int sentinel)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        if (a == sentinel) return b;
        if (b == sentinel) return a;
        return s.IsLessOrEqualAt(first + a, first + b) ? a : b;
    }

    /// <summary>
    /// Replays the tournament from a changed leaf up to the root,
    /// recomputing each internal node along the path.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ReplayPath<T, TComparer, TContext>(in SortSpan<T, TComparer, TContext> s, int first, Span<int> tree, int leaf, int sentinel)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        for (var node = leaf >> 1; node >= 1; node >>= 1)
        {
            WriteTree(s, tree, node, TournamentWinner(s, first, tree[node << 1], tree[(node << 1) | 1], sentinel));
        }
    }

    /// <summary>
    /// Writes a value to the winner tree and notifies the context (for visualization tracking).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteTree<T, TComparer, TContext>(in SortSpan<T, TComparer, TContext> s, Span<int> tree, int index, int value)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        tree[index] = value;
        s.Context.OnIndexWrite(index, BUFFER_TREE, value);
    }
}
