using SortAlgorithm.Algorithms;
using SortAlgorithm.Contexts;
using TUnit.Assertions.Enums;

namespace SortAlgorithm.Tests;

[InheritsTests]
public class MinHeapSortTests : SortTestsBase
{
    protected override void Sort<T, TContext>(Span<T> span, TContext context)
        => MinHeapSort.Sort(span, context);

    // Sift-down writes elements even for sorted input; the final reversal step performs swaps.
    protected override CountExpectation SortedInputWrites => CountExpectation.NonZero;
    protected override CountExpectation SortedInputSwaps => CountExpectation.NonZero;

    [Test]
    public async Task RangeSortTest()
    {
        var stats = new StatisticsContext();
        var array = new[] { 5, 3, 8, 1, 9, 2, 7, 4, 6 };

        // Sort only the range [2, 6) -> indices 2, 3, 4, 5
        MinHeapSort.Sort(array.AsSpan(), 2, 6, stats);

        // Expected: first 2 elements unchanged, middle 4 sorted, last 3 unchanged
        await Assert.That(array).IsEquivalentTo([5, 3, 1, 2, 8, 9, 7, 4, 6], CollectionOrdering.Matching);
    }

    [Test]
    public async Task RangeSortFullArrayTest()
    {
        var stats = new StatisticsContext();
        var array = new[] { 5, 3, 8, 1, 9, 2, 7, 4, 6 };

        // Sort the entire array using range API
        MinHeapSort.Sort(array.AsSpan(), 0, array.Length, stats);

        await Assert.That(array).IsEquivalentTo([1, 2, 3, 4, 5, 6, 7, 8, 9], CollectionOrdering.Matching);
    }

    [Test]
    public async Task RangeSortSingleElementTest()
    {
        var stats = new StatisticsContext();
        var array = new[] { 5, 3, 8, 1, 9 };

        // Sort a single element range [2, 3)
        MinHeapSort.Sort(array.AsSpan(), 2, 3, stats);

        // Array should be unchanged (single element is already sorted)
        await Assert.That(array).IsEquivalentTo([5, 3, 8, 1, 9], CollectionOrdering.Matching);
    }

    [Test]
    public async Task RangeSortBeginningTest()
    {
        var stats = new StatisticsContext();
        var array = new[] { 9, 7, 5, 3, 1, 2, 4, 6, 8 };

        // Sort only the first 5 elements [0, 5)
        MinHeapSort.Sort(array.AsSpan(), 0, 5, stats);

        // Expected: first 5 sorted, last 4 unchanged
        await Assert.That(array).IsEquivalentTo([1, 3, 5, 7, 9, 2, 4, 6, 8], CollectionOrdering.Matching);
    }

    [Test]
    public async Task RangeSortEndTest()
    {
        var stats = new StatisticsContext();
        var array = new[] { 1, 3, 5, 7, 9, 8, 6, 4, 2 };

        // Sort only the last 4 elements [5, 9)
        MinHeapSort.Sort(array.AsSpan(), 5, 9, stats);

        // Expected: first 5 unchanged, last 4 sorted
        await Assert.That(array).IsEquivalentTo([1, 3, 5, 7, 9, 2, 4, 6, 8], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments(10)]
    [Arguments(20)]
    [Arguments(50)]
    [Arguments(100)]
    public async Task TheoreticalValuesSortedTest(int n)
    {
        var stats = new StatisticsContext();
        var sorted = Enumerable.Range(0, n).ToArray();
        MinHeapSort.Sort(sorted.AsSpan(), stats);

        // MinHeapSort characteristics:
        // Build min-heap phase: O(n) comparisons
        // Extract phase: (n-1) extractions, each requiring O(log n) heapify
        // Reverse phase: n/2 swaps
        //
        // SwapCount: one per level of every sift-down, one per extraction, and n/2 from the reversal

        var logN = Math.Log(n + 1, 2);
        var minCompares = (ulong)(n * logN * 0.5);
        var maxCompares = (ulong)(n * logN * 2.5 + n);

        // The heap phases swap as HeapSort does; the reversal adds n/2 (floor)
        var minSwaps = (ulong)(n * logN * 0.4) + (ulong)(n / 2);
        var maxSwaps = (ulong)(n * logN * 1.5) + (ulong)(n / 2);

        // Each comparison reads 2 elements
        var minIndexReads = minCompares * 2;

        await Assert.That(stats.CompareCount).IsBetween(minCompares, maxCompares);
        await Assert.That(stats.SwapCount).IsBetween(minSwaps, maxSwaps);
        // Every write is one half of a swap
        await Assert.That(stats.IndexWriteCount).IsEqualTo(stats.SwapCount * 2);
        await Assert.That(stats.IndexReadCount >= minIndexReads).IsTrue().Because($"IndexReadCount ({stats.IndexReadCount}) should be >= {minIndexReads}");
    }

    [Test]
    [Arguments(10)]
    [Arguments(20)]
    [Arguments(50)]
    [Arguments(100)]
    public async Task TheoreticalValuesReversedTest(int n)
    {
        var stats = new StatisticsContext();
        var reversed = Enumerable.Range(0, n).Reverse().ToArray();
        MinHeapSort.Sort(reversed.AsSpan(), stats);

        var logN = Math.Log(n + 1, 2);
        var minCompares = (ulong)(n * logN * 0.5);
        var maxCompares = (ulong)(n * logN * 2.5 + n);

        // The heap phases swap as HeapSort does; the reversal adds n/2 (floor)
        var minSwaps = (ulong)(n * logN * 0.4) + (ulong)(n / 2);
        var maxSwaps = (ulong)(n * logN * 1.5) + (ulong)(n / 2);

        // Each comparison reads 2 elements
        var minIndexReads = minCompares * 2;

        await Assert.That(stats.CompareCount).IsBetween(minCompares, maxCompares);
        await Assert.That(stats.SwapCount).IsBetween(minSwaps, maxSwaps);
        // Every write is one half of a swap
        await Assert.That(stats.IndexWriteCount).IsEqualTo(stats.SwapCount * 2);
        await Assert.That(stats.IndexReadCount >= minIndexReads).IsTrue().Because($"IndexReadCount ({stats.IndexReadCount}) should be >= {minIndexReads}");
    }

    [Test]
    [Arguments(10, 42)]
    [Arguments(10, 1234)]
    [Arguments(20, 42)]
    [Arguments(20, 1234)]
    [Arguments(50, 42)]
    [Arguments(50, 1234)]
    [Arguments(100, 42)]
    [Arguments(100, 1234)]
    public async Task TheoreticalValuesRandomTest(int n, int seed)
    {
        var stats = new StatisticsContext();
        var random = TestHelpers.ShuffledRange(n, seed);
        MinHeapSort.Sort(random.AsSpan(), stats);

        var logN = Math.Log(n + 1, 2);
        var minCompares = (ulong)(n * logN * 0.5);
        var maxCompares = (ulong)(n * logN * 2.5 + n);

        // The heap phases swap as HeapSort does; the reversal adds n/2 (floor)
        var minSwaps = (ulong)(n * logN * 0.4) + (ulong)(n / 2);
        var maxSwaps = (ulong)(n * logN * 1.5) + (ulong)(n / 2);

        // Each comparison reads 2 elements
        var minIndexReads = minCompares * 2;

        await Assert.That(stats.CompareCount).IsBetween(minCompares, maxCompares);
        await Assert.That(stats.SwapCount).IsBetween(minSwaps, maxSwaps);
        // Every write is one half of a swap
        await Assert.That(stats.IndexWriteCount).IsEqualTo(stats.SwapCount * 2);
        await Assert.That(stats.IndexReadCount >= minIndexReads).IsTrue().Because($"IndexReadCount ({stats.IndexReadCount}) should be >= {minIndexReads}");
    }

    [Test]
    [Arguments(10)]
    [Arguments(20)]
    [Arguments(50)]
    [Arguments(100)]
    public async Task TheoreticalValuesAllEqualTest(int n)
    {
        var stats = new StatisticsContext();
        var equal = new int[n];
        MinHeapSort.Sort(equal.AsSpan(), stats);

        // With equal keys every top-down sift stops at its first level, so the heap phases are linear.
        // Build: two comparisons per internal node, one fewer when the last node has only a left child: n - 1.
        // Extraction: two per heap of three or more elements and one for the heap of two: 2n - 5.
        // Swaps: one per extraction (the root with the last element; no sift swaps) plus the reversal's n/2.
        await Assert.That(stats.CompareCount).IsEqualTo((ulong)(3 * n - 6));
        await Assert.That(stats.SwapCount).IsEqualTo((ulong)(n - 1 + n / 2));
        await Assert.That(stats.IndexWriteCount).IsEqualTo((ulong)(2 * (n - 1) + 2 * (n / 2)));
    }

    [Test]
    [Arguments(10)]
    [Arguments(100)]
    public async Task BuildLeavesHeapOrderedNodesInPlace(int n)
    {
        // Ascending input is already a min-heap, so the build moves nothing.
        // Descending input puts every internal node above its children, so the build has to move them.
        await Assert.That(BuildWrites(Enumerable.Range(0, n).ToArray())).IsEqualTo(0);
        await Assert.That(BuildWrites(Enumerable.Range(0, n).Reverse().ToArray())).IsGreaterThan(0);
    }

    static int BuildWrites(int[] array)
    {
        var inBuild = false;
        var writes = 0;
        MinHeapSort.Sort(array.AsSpan(), new VisualizationContext(
            onSwap: (_, _, _) => { if (inBuild) writes += 2; },
            onIndexWrite: (_, _, _) => { if (inBuild) writes++; },
            onPhase: (phase, _, _, _) => inBuild = phase == SortPhase.MinHeapBuild));
        return writes;
    }
}
