using SortAlgorithm.Algorithms;
using SortAlgorithm.Contexts;
using SortAlgorithm.Utils;
using TUnit.Assertions.Enums;

namespace SortAlgorithm.Tests;

[InheritsTests]
public class QuickSortTests : SortTestsBase
{
    protected override void Sort<T, TContext>(Span<T> span, TContext context)
        => QuickSort.Sort(span, context);

    // On sorted input both scans stop on the middle element, which the partition then exchanges with itself.
    protected override CountExpectation SortedInputWrites => CountExpectation.NonZero;
    protected override CountExpectation SortedInputSwaps => CountExpectation.NonZero;

    [Test]
    public async Task RangeSortTest()
    {
        var stats = new StatisticsContext();
        var array = new[] { 5, 3, 8, 1, 9, 2, 7, 4, 6 };

        // Sort only the range [2, 6) -> indices 2, 3, 4, 5
        QuickSort.Sort(array.AsSpan(), 2, 6, stats);

        // Expected: first 2 elements unchanged, middle 4 sorted, last 3 unchanged
        await Assert.That(array).IsEquivalentTo([5, 3, 1, 2, 8, 9, 7, 4, 6], CollectionOrdering.Matching);
    }

    [Test]
    public async Task RangeSortFullArrayTest()
    {
        var stats = new StatisticsContext();
        var array = new[] { 5, 3, 8, 1, 9, 2, 7, 4, 6 };

        // Sort the entire array using range API
        QuickSort.Sort(array.AsSpan(), 0, array.Length, stats);

        await Assert.That(array).IsEquivalentTo([1, 2, 3, 4, 5, 6, 7, 8, 9], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(10)]
    [Arguments(20)]
    [Arguments(50)]
    [Arguments(100)]
    [Arguments(1000)]
    [Arguments(1024)]
    public async Task TheoreticalValuesSortedTest(int n)
    {
        var stats = new StatisticsContext();
        var sorted = Enumerable.Range(0, n).ToArray();
        QuickSort.Sort(sorted.AsSpan(), stats);

        // The middle element of a sorted range is its median, so every partition splits the range evenly (the best case).
        var (compares, swaps) = SortedCounts(n);
        await Assert.That(stats.CompareCount).IsEqualTo(compares);
        await Assert.That(stats.SwapCount).IsEqualTo(swaps);
        await Assert.That(stats.IndexWriteCount).IsEqualTo(swaps * 2);
        await Assert.That(stats.IndexReadCount).IsGreaterThanOrEqualTo(stats.CompareCount);
    }

    [Test]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(10)]
    [Arguments(20)]
    [Arguments(50)]
    [Arguments(100)]
    [Arguments(1000)]
    [Arguments(1024)]
    public async Task TheoreticalValuesReversedTest(int n)
    {
        var stats = new StatisticsContext();
        var reversed = Enumerable.Range(0, n).Reverse().ToArray();
        QuickSort.Sort(reversed.AsSpan(), stats);

        // The first partition exchanges every pair mirrored about the middle, which sorts the range and splits it evenly.
        var (compares, swaps) = ReversedCounts(n);
        await Assert.That(stats.CompareCount).IsEqualTo(compares);
        await Assert.That(stats.SwapCount).IsEqualTo(swaps);
        await Assert.That(stats.IndexWriteCount).IsEqualTo(swaps * 2);
        await Assert.That(stats.IndexReadCount).IsGreaterThanOrEqualTo(stats.CompareCount);
    }

    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(5)]
    [Arguments(10)]
    public async Task BestCaseClosedFormTest(int k)
    {
        // With n = 2^k - 1, every range splits around its middle element into two halves of 2^(k-1) - 1, so sorted and reversed
        // input both take (k - 1)·2^k = (n + 1)(log₂(n + 1) - 1) comparisons. Sorted input exchanges only the middle element
        // with itself, once per range of two or more elements; reversed input also exchanges every mirrored pair at the first level.
        var n = (1 << k) - 1;
        var expectedCompares = (ulong)(k - 1) << k;

        var sortedStats = new StatisticsContext();
        QuickSort.Sort(Enumerable.Range(0, n).ToArray().AsSpan(), sortedStats);
        await Assert.That(sortedStats.CompareCount).IsEqualTo(expectedCompares);
        await Assert.That(sortedStats.SwapCount).IsEqualTo((ulong)(n - 1) / 2);

        var reversedStats = new StatisticsContext();
        QuickSort.Sort(Enumerable.Range(0, n).Reverse().ToArray().AsSpan(), reversedStats);
        await Assert.That(reversedStats.CompareCount).IsEqualTo(expectedCompares);
        await Assert.That(reversedStats.SwapCount).IsEqualTo((ulong)(n - 1));
    }

    [Test]
    [Arguments("PipeOrgan", 100)]
    [Arguments("PipeOrgan", 400)]
    [Arguments("PipeOrgan", 1600)]
    [Arguments("QuickSortAdversary", 100)]
    [Arguments("QuickSortAdversary", 400)]
    [Arguments("QuickSortAdversary", 1600)]
    public async Task WorstCaseQuadraticTest(string pattern, int n)
    {
        var input = pattern switch
        {
            "PipeOrgan" => ArrayPatterns.GeneratePipeOrgan(n),
            "QuickSortAdversary" => ArrayPatterns.GenerateQuickSortAdversary(n),
            _ => throw new ArgumentOutOfRangeException(nameof(pattern), pattern, null),
        };
        var expected = input.Order().ToArray();
        var stats = new StatisticsContext();
        QuickSort.Sort(input.AsSpan(), stats);

        // These inputs keep putting the smallest or largest key of a range at its middle position, so each partition splits off
        // only a few elements and the comparisons add up to about n²/4. The bound n²/5 is above the average case, about
        // 1.39·n·log₂ n comparisons, at every size here.
        await Assert.That(input).IsEquivalentTo(expected, CollectionOrdering.Matching);
        await Assert.That(stats.CompareCount).IsGreaterThanOrEqualTo((ulong)n * (ulong)n / 5);
        await Assert.That(stats.IndexWriteCount).IsEqualTo(stats.SwapCount * 2);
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
        QuickSort.Sort(random.AsSpan(), stats);

        // QuickSort with Hoare partition on random data: average case O(n log n)
        // - Middle element as pivot provides decent balance on average
        // - Partitioning divides array into approximately two halves
        //
        // Expected behavior:
        // - Comparisons: O(n log n) average
        //   Approximately 2n ln n ≈ 1.39n log₂ n comparisons
        // - Swaps: O(n log n) average
        //   Approximately n ln n / 3 swaps
        //   Hoare partition performs fewer swaps than Lomuto partition
        var minCompares = (ulong)(n);
        var maxCompares = (ulong)(n * n); // Worst case (very rare with random data)

        var minSwaps = 0UL; // Best case: already sorted by chance
        var maxSwaps = (ulong)(n * Math.Log(n, 2) * 2); // Average with overhead

        await Assert.That(stats.CompareCount).IsBetween(minCompares, maxCompares);
        await Assert.That(stats.SwapCount).IsBetween(minSwaps, maxSwaps);

        // IndexReads: At least one per comparison
        var minIndexReads = stats.CompareCount;
        await Assert.That(stats.IndexReadCount >= minIndexReads).IsTrue().Because($"IndexReadCount ({stats.IndexReadCount}) should be >= {minIndexReads}");

        // IndexWrites: Each swap writes 2 elements
        var expectedWrites = stats.SwapCount * 2;
        await Assert.That(stats.IndexWriteCount).IsEqualTo(expectedWrites);
    }

    [Test]
    [Arguments(5)]
    [Arguments(10)]
    [Arguments(20)]
    [Arguments(1000)]
    [Arguments(1023)]
    public async Task TheoreticalValuesSameElementsTest(int n)
    {
        var stats = new StatisticsContext();
        var sameValues = Enumerable.Repeat(42, n).ToArray();
        QuickSort.Sort(sameValues.AsSpan(), stats);

        // Equal keys stop both scans at every element, so the partition exchanges every pair (a weakness that 3-way partitioning
        // avoids), but the range splits in half and the run stays O(n log n) instead of degrading to O(n²).
        var (compares, swaps) = EqualCounts(n);
        await Assert.That(stats.CompareCount).IsEqualTo(compares);
        await Assert.That(stats.SwapCount).IsEqualTo(swaps);
        await Assert.That(stats.IndexWriteCount).IsEqualTo(swaps * 2);
        await Assert.That(stats.IndexReadCount).IsGreaterThanOrEqualTo(stats.CompareCount);
        await Assert.That(sameValues.All(v => v == 42)).IsTrue();
    }

    [Test]
    [Arguments(1)]
    [Arguments(4)]
    [Arguments(10)]
    public async Task SameElementsClosedFormTest(int k)
    {
        // With n = 2^k equal keys, each of the k levels compares every element once and exchanges n/2 pairs:
        // n·log₂ n comparisons and (n/2)·log₂ n swaps.
        var n = 1 << k;
        var stats = new StatisticsContext();
        QuickSort.Sort(Enumerable.Repeat(42, n).ToArray().AsSpan(), stats);

        await Assert.That(stats.CompareCount).IsEqualTo((ulong)n * (ulong)k);
        await Assert.That(stats.SwapCount).IsEqualTo((ulong)n / 2 * (ulong)k);
    }

    // Exact counts of Wirth's partition with the middle element as pivot, for inputs whose every partition depends only on the
    // size of its range. Each returns (comparisons, swaps) for a range of m elements; every swap writes two elements.

    // Sorted: the middle element is the median, so both scans stop on it after m + 1 comparisons, it is exchanged with itself,
    // and the range splits around it into ⌊(m - 1)/2⌋ and ⌈(m - 1)/2⌉ sorted elements.
    static (ulong Compares, ulong Swaps) SortedCounts(int m)
        => m <= 1 ? (0, 0) : Add((ulong)m + 1, 1, SortedCounts((m - 1) / 2), SortedCounts(m - 1 - (m - 1) / 2));

    // Reversed: each pair mirrored about the middle costs two comparisons and is exchanged (the middle element with itself when
    // m is odd). That sorts the range, which splits into two sorted halves of ⌊m/2⌋.
    static (ulong Compares, ulong Swaps) ReversedCounts(int m)
        => m <= 1 ? (0, 0) : Add((ulong)(m + (m & 1)), (ulong)(m + 1) / 2, SortedCounts(m / 2), SortedCounts(m / 2));

    // All equal: every comparison stops its scan, so the pairs are exchanged as for reversed input, and both halves are all equal.
    static (ulong Compares, ulong Swaps) EqualCounts(int m)
        => m <= 1 ? (0, 0) : Add((ulong)(m + (m & 1)), (ulong)(m + 1) / 2, EqualCounts(m / 2), EqualCounts(m / 2));

    static (ulong Compares, ulong Swaps) Add(ulong compares, ulong swaps, (ulong Compares, ulong Swaps) left, (ulong Compares, ulong Swaps) right)
        => (compares + left.Compares + right.Compares, swaps + left.Swaps + right.Swaps);
}
