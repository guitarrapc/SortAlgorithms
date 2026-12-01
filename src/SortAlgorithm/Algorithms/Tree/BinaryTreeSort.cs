using System.Buffers;
using System.Runtime.CompilerServices;
using SortAlgorithm.Contexts;

namespace SortAlgorithm.Algorithms;

/// <summary>
/// バイナリ検索木(Binary Search Tree, BST)を使用したソートアルゴリズム、二分木ソートとも呼ばれる。
/// バイナリ検索木では、左の子ノードは親ノードより小さく、右の子ノードは親ノードより大きいことが保証される。
/// この特性により、木の中間順序走査 (in-order traversal) を行うことで配列がソートされる。
/// ただし、木が不均衡になると最悪ケースでO(n²)の時間がかかる可能性がある。
/// <br/>
/// A sorting algorithm that uses a binary search tree. In a binary search tree, the left child node is guaranteed to be smaller than the parent node, and the right child node is guaranteed to be larger.
/// This property ensures that performing an in-order traversal of the tree results in a sorted array.
/// However, an unbalanced tree can lead to O(n²) worst-case time complexity.
/// </summary>
/// <remarks>
/// <para><strong>Theoretical Conditions for Correct Binary Tree Sort:</strong></para>
/// <list type="number">
/// <item><description><strong>Binary Search Tree Property:</strong> For every node, all values in the left subtree must be less than the node's value, and all values in the right subtree must be greater than or equal to the node's value.
/// This implementation maintains this invariant during insertion (value &lt; current goes left, value ≥ current goes right).</description></item>
/// <item><description><strong>Complete Tree Construction:</strong> All n elements must be inserted into the BST.
/// Each insertion reads one element from the array (n reads total).</description></item>
/// <item><description><strong>In-Order Traversal:</strong> The tree must be traversed in in-order (left → root → right) to produce sorted output.
/// This traversal visits each node exactly once, writing n elements back to the array.</description></item>
/// <item><description><strong>Comparison Consistency:</strong> The comparison operation must be consistent and transitive.
/// For all elements a, b, c: if a &lt; b and b &lt; c, then a &lt; c.</description></item>
/// </list>
/// <para><strong>Performance Characteristics:</strong></para>
/// <list type="bullet">
/// <item><description>Family      : Tree-based sorting</description></item>
/// <item><description>Stable      : Yes (equal elements are inserted to the right, so in-order traversal returns them in insertion order; see the stability note below)</description></item>
/// <item><description>In-place    : No (Requires O(n) auxiliary space for tree nodes)</description></item>
/// <item><description>Best case   : Θ(n log n) - Balanced tree (e.g., random input or middle-out insertion)</description></item>
/// <item><description>Average case: Θ(n log n) - Tree height is O(log n), each insertion takes O(log n) comparisons</description></item>
/// <item><description>Worst case  : Θ(n²) - Completely unbalanced tree (e.g., sorted or reverse-sorted input forms a linear chain)</description></item>
/// <item><description>Comparisons : Best Θ(n log n), Average Θ(n log n), Worst Θ(n²) - sorted input costs n(n-1)/2, each insertion comparing against every previous element; random input averages ≈1.39 n log₂ n, the expected search path of a random BST being 2 ln n</description></item>
/// <item><description>Swaps       : 0 - No swapping; elements are copied to tree nodes and then back to the array</description></item>
/// <item><description>Index Reads : Θ(n) main + O(comparisons) tree - Each element is read once during tree construction; each comparison reads a tree node; the traversal reads every node again</description></item>
/// <item><description>Index Writes: Θ(2n) elements + Θ(n) structure - Each element is written once to the tree (CreateNode) and once during in-order traversal; every node but the root is linked to its parent exactly once</description></item>
/// <item><description>Space       : O(n) - One struct node per element; allocated via ArrayPool (no per-node GC allocation)</description></item>
/// </list>
/// <para><strong>Implementation Notes:</strong></para>
/// <list type="bullet">
/// <item><description>Uses iterative insertion instead of recursive insertion to reduce call stack overhead</description></item>
/// <item><description>Tree nodes are struct-based and allocated via <see cref="System.Buffers.ArrayPool{T}"/> (arena); Left/Right are integer indices into the arena (-1 = null)</description></item>
/// <item><description><strong>Stability:</strong> a binary search tree says nothing about stability on its own — it is decided entirely by which
/// side equal keys are sent to, which the search-tree property leaves free. This implementation sends them right (value ≥ current).
/// That is sufficient: while descending, an incoming element never skips a node equal to itself. Going left at a node w means the
/// element is smaller than w, so the skipped right subtree holds values ≥ w and therefore strictly larger; going right at w means the
/// skipped left subtree holds values &lt; w ≤ the element, so strictly smaller. Every equal node is therefore met, and the element goes
/// right from each, landing after all of them in in-order. Sending equal keys left instead would reverse them and make the sort unstable.</description></item>
/// <item><description>No tree balancing is performed; for guaranteed O(n log n) performance, consider using AVL or Red-Black tree variants</description></item>
/// </list>
/// <para><strong>History:</strong></para>
/// <para>Floyd's "Algorithm 113: Treesort" (CACM, 1962) is a different algorithm. NIST's Dictionary of Algorithms and Data
/// Structures separates the two. Treesort (1) is this sort (build a binary search tree, then traverse it in order), and NIST
/// gives it no origin. Treesort (2) covers the algorithms Floyd named treesort: NIST lists them as variants of heapsort and
/// cites Algorithm 113 and Algorithm 245 "Treesort 3" (1964). Floyd's work leads to heapsort, not to search-tree sorting.
/// The earliest description of this sort found is Windley (1960). Hibbard (1962) notes, in a footnote added in proof, that
/// Windley "has examined the explicit construction of the tree as a sorting technique".</para>
/// <para><strong>Reference:</strong></para>
/// <para>Wiki: https://en.wikipedia.org/wiki/Tree_sort</para>
/// <para>Windley, P. F. (1960). "Trees, Forests and Rearranging". The Computer Journal 3 (2): 84-88. https://doi.org/10.1093/comjnl/3.2.84</para>
/// <para>Hibbard, T. N. (1962). "Some Combinatorial Properties of Certain Trees With Applications to Searching and Sorting". Journal of the ACM 9 (1): 13-28. https://doi.org/10.1145/321105.321108</para>
/// <para>NIST DADS: https://xlinux.nist.gov/dads/HTML/treesort1.html (this sort), https://xlinux.nist.gov/dads/HTML/treesort2.html (Floyd's treesort)</para>
/// </remarks>
public static class BinaryTreeSort
{
    /// <summary>
    /// Whether this algorithm preserves the relative order of elements that compare equal.
    /// </summary>
    /// <remarks>Verified by BinaryTreeSortTests, which derives from StableSortTestsBase.</remarks>
    public static bool IsStable => true;

    // Buffer identifiers for visualization
    private const int BUFFER_MAIN = 0;       // Main input array
    private const int BUFFER_TREE = 1;       // Tree nodes (auxiliary buffer for arena; tracked in statistics like merge sort's auxiliary buffer)
    private const int NULL_INDEX = -1;       // Represents null reference in arena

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
    /// <param name="span">The span of elements to sort. The elements within this span will be reordered in place.</param>
    /// <param name="context">The sort context that defines the sorting strategy or options to use during the operation. Cannot be null.</param>
    public static void Sort<T, TContext>(Span<T> span, TContext context)
        where T : IComparable<T>
        where TContext : ISortContext
        => Sort(span, new ComparableComparer<T>(), context);

    /// <summary>
    /// Sorts the elements in the specified span using the provided comparer and sort context.
    /// This is the full-control version with explicit TContext type parameter.
    /// </summary>
    public static void Sort<T, TComparer, TContext>(Span<T> span, TComparer comparer, TContext context)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        if (span.Length <= 1) return;

        var arena = ArrayPool<Node<T>>.Shared.Rent(span.Length);
        try
        {
            var arenaSpan = arena.AsSpan(0, span.Length);
            var s = new SortSpan<T, TComparer, TContext>(span, context, comparer, BUFFER_MAIN);
            var rootIndex = NULL_INDEX;
            var nodeCount = 0;

            for (var i = 0; i < s.Length; i++)
            {
                context.OnPhase(SortPhase.TreeSortInsert, i, s.Length - 1);
                context.OnRole(i, BUFFER_MAIN, RoleType.Inserting);
                var value = s.Read(i);
                rootIndex = InsertIterative(arenaSpan, rootIndex, ref nodeCount, i, value, comparer, context);
                context.OnRole(i, BUFFER_MAIN, RoleType.None);
            }

            // Traverse the tree in inorder and write elements back into the array.
            context.OnPhase(SortPhase.TreeSortExtract);
            var writeIndex = 0;
            Inorder(s, arenaSpan, rootIndex, ref writeIndex);
        }
        finally
        {
            ArrayPool<Node<T>>.Shared.Return(arena, clearArray: RuntimeHelpers.IsReferenceOrContainsReferences<Node<T>>());
        }
    }

    /// <summary>
    /// Iterative insertion. Instead of using recursion, it loops to find the child nodes.
    /// Returns the root index (unchanged unless the tree was empty).
    /// </summary>
    private static int InsertIterative<T, TComparer, TContext>(Span<Node<T>> arena, int rootIndex, ref int nodeCount, int itemIndex, T value, TComparer comparer, TContext context)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        // If the tree is empty, create a new root and return.
        if (rootIndex == NULL_INDEX)
        {
            var newRoot = CreateNode(arena, value, ref nodeCount, context);
            context.OnLink(NULL_INDEX, newRoot, BUFFER_TREE, LinkSide.None);
            return newRoot;
        }

        // Iterate left & right node and insert.
        // If there's an existing tree, use 'current' to traverse down the children.
        var current = rootIndex;
        while (true)
        {
            // If the value is smaller than the current node, go left.
            var cmp = CompareWithNode(arena, current, itemIndex, value, comparer, context);
            if (cmp < 0)
            {
                // Read current node's Left pointer to check/navigate
                context.OnIndexRead(current, BUFFER_TREE);
                if (arena[current].Left == NULL_INDEX)
                {
                    // Link new node as left child (structural write to current node)
                    var newIndex = CreateNode(arena, value, ref nodeCount, context);
                    arena[current].Left = newIndex;
                    context.OnIndexWrite(current, BUFFER_TREE);
                    context.OnLink(current, newIndex, BUFFER_TREE, LinkSide.Left);
                    break;
                }
                current = arena[current].Left;
            }
            else
            {
                // Read current node's Right pointer to check/navigate
                context.OnIndexRead(current, BUFFER_TREE);
                if (arena[current].Right == NULL_INDEX)
                {
                    // Link new node as right child (structural write to current node)
                    var newIndex = CreateNode(arena, value, ref nodeCount, context);
                    arena[current].Right = newIndex;
                    context.OnIndexWrite(current, BUFFER_TREE);
                    context.OnLink(current, newIndex, BUFFER_TREE, LinkSide.Right);
                    break;
                }
                current = arena[current].Right;
            }
        }
        return rootIndex;
    }

    /// <summary>
    /// Iterative in-order traversal (left → root → right) using an explicit stack.
    /// Writes sorted elements back into the original span via <paramref name="s"/>.
    /// </summary>
    private static void Inorder<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, Span<Node<T>> arena, int rootIndex, ref int writeIndex)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        if (rootIndex == NULL_INDEX) return;

        // Stack depth bounded by tree height; use stackalloc for small trees, ArrayPool for large
        int[]? rented = null;
        Span<int> stack = s.Length <= 128
            ? stackalloc int[s.Length]
            : (rented = ArrayPool<int>.Shared.Rent(s.Length)).AsSpan(0, s.Length);
        try
        {
            var stackTop = 0;
            var current = rootIndex;

            while (stackTop > 0 || current != NULL_INDEX)
            {
                // Push all left descendants onto the stack
                while (current != NULL_INDEX)
                {
                    stack[stackTop++] = current;
                    s.Context.OnIndexRead(current, BUFFER_TREE); // read Left pointer
                    current = arena[current].Left;
                }

                // Visit the node at the top of the stack
                current = stack[--stackTop];
                s.Context.OnIndexRead(current, BUFFER_TREE); // read Value
                s.Write(writeIndex++, arena[current].Value);

                // Move to the right subtree
                s.Context.OnIndexRead(current, BUFFER_TREE); // read Right pointer
                current = arena[current].Right;
            }
        }
        finally
        {
            if (rented is not null)
                ArrayPool<int>.Shared.Return(rented);
        }
    }

    // Helper methods for node operations (encapsulates visualization tracking)

    /// <summary>
    /// Compares <paramref name="value"/> against the cached value of the node at <paramref name="nodeIndex"/>.
    /// Records both the node access and the comparison for visualization and statistics.
    /// Returns negative if value &lt; node, zero if equal, positive if value &gt; node.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int CompareWithNode<T, TComparer, TContext>(
        Span<Node<T>> arena, int nodeIndex, int itemIndex, T value, TComparer comparer, TContext context)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        context.OnIndexRead(nodeIndex, BUFFER_TREE);
        var cmp = comparer.Compare(value, arena[nodeIndex].Value);
        context.OnCompare(itemIndex, nodeIndex, cmp, BUFFER_MAIN, BUFFER_TREE);
        return cmp;
    }

    /// <summary>
    /// Allocates a new arena node, caches <paramref name="value"/>, and records its creation for visualization.
    /// </summary>
#if !NETWASM
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
    private static int CreateNode<T, TContext>(Span<Node<T>> arena, T value, ref int nodeCount, TContext context)
        where TContext : ISortContext
    {
        var nodeIndex = nodeCount++;
        arena[nodeIndex] = new Node<T>(value);
        context.OnIndexWrite(nodeIndex, BUFFER_TREE, value);
        return nodeIndex;
    }

    /// <summary>
    /// Arena-based node structure for binary tree sort.
    /// </summary>
    /// <remarks>
    /// Struct-based to eliminate GC pressure (allocated via ArrayPool).
    /// Left and Right are indices into the arena array (-1 represents null).
    /// Value caches the T instance directly to avoid span indirection on every comparison.
    /// The node's identity is its position in the arena array, so no separate Id field is needed.
    /// </remarks>
    private struct Node<T>
    {
        public T Value;     // Cached value for direct comparison
        public int Left;    // Index in arena, -1 = null
        public int Right;   // Index in arena, -1 = null

        public Node(T value)
        {
            Value = value;
            Left = NULL_INDEX;
            Right = NULL_INDEX;
        }
    }
}
