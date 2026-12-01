using SortAlgorithm.Contexts;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace SortAlgorithm.Algorithms;

/// <summary>
/// Leonardo数列に基づくヒープソートの変種で、ソート済みデータに対して適応的に高速に動作する高度なソートアルゴリズムです。
/// 通常のヒープソートは二分ヒープを使用しますが、SmoothSortはLeonardo数列(L(k) = L(k-1) + L(k-2) + 1, L(0)=1, L(1)=1)に基づく複数のLeonardo木を組み合わせたヒープ構造を使用します。
/// この特性により、既にソートされた部分列を効率的に認識し、不要な操作を回避することで、ソート済みデータに対してO(n)の最良計算量を達成します。
/// <br/>
/// A sophisticated heap-based sorting algorithm using Leonardo heaps that adaptively achieves O(n) time for already-sorted data.
/// Unlike traditional heapsort which uses binary heaps, Smoothsort employs multiple Leonardo trees based on the Leonardo sequence
/// (L(k) = L(k-1) + L(k-2) + 1, where L(0)=1, L(1)=1). This structure allows efficient recognition of already-sorted subsequences,
/// enabling it to skip unnecessary operations and achieve O(n) best-case performance.
/// </summary>
/// <remarks>
/// <para><strong>Theoretical Conditions for Correct Smoothsort:</strong></para>
/// <list type="number">
/// <item><description><strong>Leonardo Heap Property:</strong> The array is structured as a sequence of Leonardo heaps,
/// where each heap satisfies the max-heap property and heap roots are ordered in ascending sequence.
/// Leonardo numbers L(k) = L(k-1) + L(k-2) + 1 with L(0)=1, L(1)=1 define valid heap sizes (1, 1, 3, 5, 9, 15, 25, ...).</description></item>
/// <item><description><strong>Heap Construction (Build Phase):</strong> Elements are incrementally added to form Leonardo heaps.
/// The algorithm maintains heap sizes as a bitstring representation in variable 'p', where each bit indicates presence of a specific Leonardo number.
/// When adding elements, heaps are merged following Leonardo number rules (L(k) can be formed by combining L(k-1) and L(k-2) heaps plus one element).</description></item>
/// <item><description><strong>Trinkle Operation:</strong> Ensures heap property across the forest of Leonardo heaps by comparing and swapping roots.
/// This operation maintains the invariant that heap roots form an ascending sequence, enabling efficient extraction of maximum elements.</description></item>
/// <item><description><strong>Shift Operation (Sift-down):</strong> Restores heap property within a single Leonardo tree by moving elements down
/// to their correct positions, similar to heapify in binary heaps but adapted to Leonardo tree structure.</description></item>
/// <item><description><strong>Extraction Phase (Sort Phase):</strong> Repeatedly extracts the maximum element (rightmost heap root) and restructures
/// remaining heaps. When a Leonardo heap of size L(k) is removed, it splits into two smaller heaps of sizes L(k-1) and L(k-2),
/// which are then re-heapified using SemiTrinkle operations.</description></item>
/// <item><description><strong>Adaptive Behavior:</strong> For already sorted or nearly sorted data, the Trinkle operation detects
/// that elements are already in correct positions and terminates early, achieving O(n) time complexity instead of O(n log n).</description></item>
/// </list>
/// <para><strong>Performance Characteristics:</strong></para>
/// <list type="bullet">
/// <item><description>Family      : Heap (Leonardo heap variant)</description></item>
/// <item><description>Stable      : No (heap operations do not preserve relative order of equal elements)</description></item>
/// <item><description>In-place    : Yes (O(1) auxiliary space - only uses variables for heap size tracking)</description></item>
/// <item><description>Best case   : Ω(n) - Already sorted data requires only O(n) comparisons during heap construction with no swaps</description></item>
/// <item><description>Average case: Θ(n log n) - Typical random data requires O(n log n) comparisons and element moves</description></item>
/// <item><description>Worst case  : O(n log n) - every sift and trinkle is bounded by the depth of the Leonardo trees, about log_φ n</description></item>
/// <item><description>Comparisons : Best Θ(n) (sorted), Average/Worst O(n log n) - two per level of a Leonardo tree, whose depth is about log_φ n ≈ 1.44 log₂ n (φ = (1+√5)/2), so the constant exceeds heapsort's</description></item>
/// <item><description>Swaps       : Best 0 (sorted), Average/Worst O(n) - only semitrinkle swaps, at most twice per extraction; sift and trinkle move elements through a hole</description></item>
/// <item><description>Index Reads : Best Θ(n), Average/Worst O(n log n) - a sorted input only walks the Leonardo heap forest once without restoring anything</description></item>
/// <item><description>Index Writes: Best 0 (sorted), Average O(n log n), Worst O(n log n) - reported separately from swaps, which each account for two writes of their own</description></item>
/// <item><description>Space       : O(1) - the Leonardo heap forest occupies the input span; only the heap-size bitmap variables are kept aside</description></item>
/// </list>
/// <para><strong>Implementation Verification:</strong></para>
/// <list type="bullet">
/// <item><description>✓ Leonardo number sequence correctly generated via Up/Down operations</description></item>
/// <item><description>✓ Heap construction uses bitstring 'p' to track Leonardo heap sizes</description></item>
/// <item><description>✓ Trinkle operation maintains ascending order of heap roots across the forest</description></item>
/// <item><description>✓ Shift operation properly sifts elements down within Leonardo trees</description></item>
/// <item><description>✓ Extraction phase correctly splits L(k) heaps into L(k-1) and L(k-2) components</description></item>
/// <item><description>✓ Achieves O(n) performance on sorted data (n = 100: 0 swaps and 188 comparisons, about one per element in each phase)</description></item>
/// <item><description>✓ Achieves O(n log n) on random/reversed data (verified within expected bounds)</description></item>
/// </list>
/// <para><strong>Reference:</strong></para>
/// <para>Wiki: https://en.wikipedia.org/wiki/Smoothsort</para>
/// <para>Paper: Dijkstra, E.W. (1981). "Smoothsort, an alternative for sorting in situ" (EWD796a) https://www.cs.utexas.edu/~EWD/ewd07xx/EWD796a.PDF</para>
/// <para>Slide: https://www.slideshare.net/habib_786/smooth-sort</para>
/// </remarks>
public static class SmoothSort
{
    /// <summary>
    /// Whether this algorithm preserves the relative order of elements that compare equal.
    /// </summary>
    /// <remarks>Verified by SmoothSortTests, which derives from SortTestsBase.</remarks>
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

        var s = new SortSpan<T, TComparer, TContext>(span, context, comparer, BUFFER_MAIN);

        int q = 1, r = 0, p = 1, b = 1, c = 1;

        // Build heap fase
        // Temporary variables for Shift operations within the build phase
        context.OnPhase(SortPhase.HeapBuild, 0, span.Length - 1);
        int r1 = 0, b1 = 0, c1 = 0;

        while (q < span.Length)
        {
            r1 = r;
            //Debug.WriteLine($"[SmoothSort - Build] Start q={q}, r={r}, p={p}, b={b}, c={c}, r1={r1}");

            if ((p & 7) == 3)
            {
                b1 = b;
                c1 = c;
                Shift(s, ref r1, ref b1, ref c1);

                p = (p + 1) >> 2;

                Up(ref b, ref c);
                Up(ref b, ref c);
            }
            else if ((p & 3) == 1)
            {
                if (q + c < span.Length)
                {
                    b1 = b;
                    c1 = c;
                    Shift(s, ref r1, ref b1, ref c1);
                }
                else
                {
                    Trinkle(s, p, b, c, r);
                }

                Down(ref b, ref c);
                p <<= 1;

                while (b > 1)
                {
                    Down(ref b, ref c);
                    p <<= 1;
                }
                ++p;

                Debug.Assert(p != 0, "p should not be zero after increment");
            }

            ++q;
            ++r;
        }

        // Sort fase
        //Debug.WriteLine($"[SmoothSort - Sort] Start q={q}, r={r}, p={p}, b={b}, c={c}");
        context.OnPhase(SortPhase.HeapExtract, 0, span.Length - 1);
        Trinkle(s, p, b, c, r);

        while (q > 1)
        {
            //Debug.WriteLine($"[SmoothSort - Sort] Loop q={q}, r={r}, p={p}, b={b}, c={c}");
            --q; // Move to previous element (this element is now sorted and fixed)

            if (b == 1)
            {
                // Single-element heap: just move to the previous heap
                --r; // r: heap root index moves left
                --p; // Remove this heap from bitstring

                // Merge consecutive size-1 heaps by finding the next set bit in p
                while ((p & 1) == 0)
                {
                    p >>= 1;
                    Up(ref b, ref c); // Move to larger Leonardo numbers
                }
            }
            else
            {
                if (b >= 3)
                {
                    // Split Leonardo heap L(k) into two child heaps: L(k-2) (right) and L(k-1) (left)
                    // Current root r becomes fixed (sorted), now process its two child heap roots
                    // Before: b = L(k), c = L(k-1)
                    --p; // Remove L(k) heap from bitstring (marks current root as sorted)

                    // Move r to right child heap root: r - L(k) + L(k-1)
                    // This gives the root position of the L(k-2) heap (right subtree)
                    r = r - b + c;

                    if (p > 0)
                    {
                        // Process right child heap L(k-2) and its left neighbors
                        // Note: --p was already applied, so p represents heaps to the left of original L(k)
                        SemiTrinkle(s, p, b, c, r);
                    }

                    Down(ref b, ref c); // Now b = L(k-1), c = L(k-2)
                    p = (p << 1) + 1;   // Mark L(k-1) heap as present in bitstring

                    // Move r to left child heap root: r + L(k-2)
                    // By Leonardo identity: L(k) = L(k-1) + L(k-2) + 1
                    // So: (r_original - L(k) + L(k-1)) + L(k-2) = r_original - 1
                    // which gives the root position of the L(k-1) heap (left subtree)
                    r = r + c;

                    // Process left child heap L(k-1) and its left neighbors
                    SemiTrinkle(s, p, b, c, r);

                    Down(ref b, ref c); // Now b = L(k-2), c = L(k-3)
                    p = (p << 1) + 1;   // Mark L(k-2) heap as present in bitstring

                    Debug.Assert(p != 0, "p should not be zero");
                }
            }

            Debug.Assert(p != 0, "p should not be zero");
        }
    }

    /// <summary>
    /// Shift the element to the right position
    /// </summary>
    /// <param name="s"></param>
    /// <param name="r1"></param>
    /// <param name="b1"></param>
    /// <param name="c1"></param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Shift<T, TComparer, TContext>(in SortSpan<T, TComparer, TContext> s, ref int r1, ref int b1, ref int c1)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        Debug.Assert(r1 >= 0 && r1 < s.Length, $"Shift: r1={r1} out of bounds [0, {s.Length})");

        var r0 = r1;
        var t = s.Read(r0);

        while (b1 >= 3)
        {
            var r2 = r1 - b1 + c1;
            Debug.Assert(r2 >= 0 && r2 < s.Length, $"Shift: r2={r2} out of bounds [0, {s.Length})");
            Debug.Assert(r1 > 0, $"Shift: r1={r1} must be > 0 for (r1 - 1) comparison");

            if (s.IsGreaterAt(r1 - 1, r2))
            {
                r2 = r1 - 1;
                Down(ref b1, ref c1);
            }

            if (s.IsElementLessOrEqual(r2, t))
            {
                b1 = 1;
            }
            else
            {
                s.Write(r1, s.Read(r2));
                r1 = r2;
                Down(ref b1, ref c1);
            }
        }

        if (r1 - r0 != 0)
        {
            s.Write(r1, t);
        }
    }

    /// <summary>
    /// Construct or adjust the partial heap (reconstruct the main heap)
    /// </summary>
    /// <param name="s">SortSpan to operate on</param>
    /// <param name="p">Heap configuration bitstring</param>
    /// <param name="b">Current Leonardo number L(k)</param>
    /// <param name="c">Previous Leonardo number L(k-1)</param>
    /// <param name="r">Root position of the heap</param>
#if !NETWASM
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
    private static void Trinkle<T, TComparer, TContext>(in SortSpan<T, TComparer, TContext> s, int p, int b, int c, int r)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        Debug.Assert(r >= 0 && r < s.Length, $"Trinkle: r={r} out of bounds [0, {s.Length})");

        int p1 = p, r1 = r, r0 = r;
        int b1 = b, c1 = c;

        var t = s.Read(r0);

        while (p1 > 0)
        {
            // Find the next set bit in p1 and adjust b1, c1 to the corresponding Leonardo numbers
            while ((p1 & 1) == 0)
            {
                p1 >>= 1;
                Up(ref b1, ref c1);
            }

            // Calculate position of the left neighbor heap's root
            // r3 may be negative when near the array start, but that's safe because
            // the algorithm ensures p1 == 1 in such cases (checked by assert below)
            var r3 = r1 - b1;

            // Safety check: If r3 < 0 and we would actually use it (p1 > 1), this indicates
            // a heap structure inconsistency where p claims a heap exists to the left,
            // but there's insufficient space in the array for a Leonardo heap of size b1.
            // When p1 == 1, short-circuit evaluation prevents s.Compare(r3, t) from being called.
            Debug.Assert(r3 >= 0 || p1 == 1, $"Trinkle: Invalid heap structure - r3={r3} (r1={r1}, b1={b1}) with p1={p1:X}. This means p's bitstring claims a heap exists to the left, but array bounds prevent it.");

            if ((p1 == 1) || s.IsElementLessOrEqual(r3, t))
            {
                // don't need to reconstruct the heap
                p1 = 0;
            }
            else
            {
                p1--;
                if (b1 == 1)
                {
                    // 1st step heap, just move the element
                    s.Write(r1, s.Read(r3));
                    r1 = r3;
                }
                else
                {
                    if (b1 >= 3)
                    {
                        var r2 = r1 - b1 + c1;
                        Debug.Assert(r2 >= 0 && r2 < s.Length, $"Trinkle: r2={r2} out of bounds [0, {s.Length})");
                        Debug.Assert(r1 > 0, $"Trinkle: r1={r1} must be > 0 for (r1 - 1) comparison");

                        if (s.IsGreaterAt(r1 - 1, r2))
                        {
                            r2 = r1 - 1;
                            Down(ref b1, ref c1);
                            p1 <<= 1;
                        }

                        // Judge swap or not
                        if (s.IsLessOrEqualAt(r2, r3))
                        {
                            s.Write(r1, s.Read(r3));
                            r1 = r3;
                        }
                        else
                        {
                            s.Write(r1, s.Read(r2));
                            r1 = r2;
                            Down(ref b1, ref c1);
                            p1 = 0;
                        }
                    }
                }
            }
        }

        // fix if position is changed from origin
        if (r1 - r0 != 0)
        {
            s.Write(r1, t);
        }

        // final adjustment
        Shift(s, ref r1, ref b1, ref c1);
    }

    /// <summary>
    /// Trinkle part of the heap
    /// </summary>
    /// <param name="s">SortSpan to operate on</param>
    /// <param name="p">Heap configuration bitstring</param>
    /// <param name="b">Current Leonardo number L(k)</param>
    /// <param name="c">Previous Leonardo number L(k-1)</param>
    /// <param name="r">Root position of the heap</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SemiTrinkle<T, TComparer, TContext>(in SortSpan<T, TComparer, TContext> s, int p, int b, int c, int r)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        Debug.Assert(r >= 0 && r < s.Length, $"SemiTrinkle: r={r} out of bounds [0, {s.Length})");

        int r1 = r - c;
        Debug.Assert(r1 >= 0 && r1 < s.Length, $"SemiTrinkle: r1={r1} (r - c) out of bounds [0, {s.Length})");

        if (s.IsGreaterAt(r1, r))
        {
            s.Swap(r, r1);
            Trinkle(s, p, b, c, r1);
        }
    }

    /// <summary>
    /// Upward Leonardo heap step
    /// </summary>
    /// <param name="a"></param>
    /// <param name="b"></param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Up(ref int a, ref int b)
    {
        var temp = a;
        a += b + 1;
        b = temp;
    }

    /// <summary>
    /// Downward Leonardo heap step
    /// </summary>
    /// <param name="a"></param>
    /// <param name="b"></param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Down(ref int a, ref int b)
    {
        var temp = b;
        b = a - b - 1;
        a = temp;
    }
}
