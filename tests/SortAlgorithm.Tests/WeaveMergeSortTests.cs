using SortAlgorithm.Algorithms;
using SortAlgorithm.Contexts;
using TUnit.Assertions.Enums;

namespace SortAlgorithm.Tests;

[InheritsTests]
public class WeaveMergeSortTests : SortTestsBase
{
    protected override void Sort<T, TContext>(Span<T> span, TContext context)
        => WeaveMergeSort.Sort(span, context);

    // O(n^2) algorithm: keep data-driven inputs small.
    protected override int MaxOrderTestSize => 512;

    // The weave moves elements even when the input is sorted, by shifting and never by exchanging.
    protected override CountExpectation SortedInputWrites => CountExpectation.NonZero;
    protected override CountExpectation SortedInputSwaps => CountExpectation.Zero;

    /// <summary>Every permutation of up to seven elements, which covers even and odd lengths of both halves.</summary>
    [Test]
    public async Task SortsEveryPermutationTest()
    {
        var failures = new List<string>();
        for (var n = 0; n <= 7; n++)
        {
            foreach (var permutation in Permutations([.. Enumerable.Range(0, n)], 0))
            {
                var array = permutation.ToArray();
                WeaveMergeSort.Sort(array.AsSpan());
                if (!array.SequenceEqual(Enumerable.Range(0, n))) failures.Add(string.Join(",", permutation));
            }
        }

        await Assert.That(failures).IsEmpty();
    }

    /// <summary>
    /// The last weave on sorted input has the sorted halves in front of it, so the array right after it shows the order of the weave:
    /// the right half first, and for an odd length the right half last as well.
    /// </summary>
    [Test]
    [Arguments(2, new[] { 1, 0 })]
    [Arguments(3, new[] { 1, 0, 2 })]
    [Arguments(7, new[] { 3, 0, 4, 1, 5, 2, 6 })]
    [Arguments(8, new[] { 4, 0, 5, 1, 6, 2, 7, 3 })]
    public async Task WeaveAlternatesStartingWithTheRightHalfTest(int n, int[] expected)
    {
        var array = Enumerable.Range(0, n).ToArray();
        int[] woven = [];
        var context = new VisualizationContext(onPhase: (phase, first, last, _) =>
        {
            if (phase == SortPhase.WeaveMergeInsertionSort && first == 0 && last == n - 1) woven = [.. array];
        });

        WeaveMergeSort.Sort(array.AsSpan(), context);

        await Assert.That(woven).IsEquivalentTo(expected, CollectionOrdering.Matching);
        await Assert.That(array).IsEquivalentTo(Enumerable.Range(0, n).ToArray(), CollectionOrdering.Matching);
    }

    [Test]
    public async Task EqualElementsChangePlacesTest()
    {
        var array = new[] { new StabilityTestItem(1, 0), new StabilityTestItem(1, 1) };

        WeaveMergeSort.Sort(array.AsSpan(), new StatisticsContext());

        await Assert.That(array.Select(x => x.OriginalIndex).ToArray()).IsEquivalentTo([1, 0], CollectionOrdering.Matching);
    }

    [Test]
    public async Task CustomComparerTest()
    {
        var array = TestHelpers.ShuffledRange(101, 42);

        WeaveMergeSort.Sort(array.AsSpan(), Comparer<int>.Create((a, b) => b.CompareTo(a)), new StatisticsContext());

        await Assert.That(array).IsEquivalentTo(Enumerable.Range(0, 101).Reverse().ToArray(), CollectionOrdering.Matching);
    }

    [Test]
    public async Task PhasesDescribeBothHalvesTest()
    {
        var phases = new List<(SortPhase, int, int, int)>();
        var context = new VisualizationContext(onPhase: (phase, p1, p2, p3) =>
        {
            if (phase.IsScopePhase()) phases.Add((phase, p1, p2, p3));
        });

        WeaveMergeSort.Sort(new[] { 3, 1, 2 }.AsSpan(), context);

        await Assert.That(phases).IsEquivalentTo(
            [
                (SortPhase.WeaveMergeWeave, 1, 1, 2), (SortPhase.WeaveMergeInsertionSort, 1, 2, 0),
                (SortPhase.WeaveMergeWeave, 0, 0, 2), (SortPhase.WeaveMergeInsertionSort, 0, 2, 0),
            ],
            CollectionOrdering.Matching);
    }

    /// <summary>
    /// Equal elements make every insertion stop at its first comparison, so what is left is the weave alone.
    /// It costs m(m+3)/2 writes and as many reads for a left half of m elements, whatever the values are.
    /// </summary>
    [Test]
    [Arguments(2)]
    [Arguments(10)]
    [Arguments(33)]
    [Arguments(100)]
    [Arguments(256)]
    public async Task TheoreticalValuesEqualElementsTest(int n)
    {
        var stats = new StatisticsContext();
        WeaveMergeSort.Sort(new int[n].AsSpan(), stats);

        var weave = SumOverRanges(n, m => m * (m + 3) / 2);
        // An insertion sort that moves nothing compares each element after the first with its predecessor and reads both.
        var insertions = SumOverRanges(n, length => length - 1, ofLeftHalf: false);

        await Assert.That(stats.CompareCount).IsEqualTo(insertions);
        await Assert.That(stats.IndexReadCount).IsEqualTo(weave + 2 * insertions);
        await Assert.That(stats.IndexWriteCount).IsEqualTo(weave);
        await Assert.That(stats.SwapCount).IsEqualTo(0UL);
    }

    /// <summary>
    /// Sorted input leaves m(m+1)/2 inversions behind each weave. Every inversion costs the insertion sort one comparison and one
    /// shift, and each of the m left elements that has to move costs one more write to put it down.
    /// </summary>
    [Test]
    [Arguments(2)]
    [Arguments(10)]
    [Arguments(33)]
    [Arguments(100)]
    [Arguments(256)]
    public async Task TheoreticalValuesSortedTest(int n)
    {
        var stats = new StatisticsContext();
        WeaveMergeSort.Sort(Enumerable.Range(0, n).ToArray().AsSpan(), stats);

        var weave = SumOverRanges(n, m => m * (m + 3) / 2);
        var insertionWrites = SumOverRanges(n, m => m * (m + 1) / 2 + m);

        await Assert.That(stats.IndexWriteCount).IsEqualTo(weave + insertionWrites);
        await Assert.That(stats.SwapCount).IsEqualTo(0UL);
    }

    /// <summary>
    /// Comparisons beyond the minimum, which is what equal elements cost (n log n), are the inversions the weaves leave behind. When n
    /// grows by four they grow about eight times (n√n) for random input and sixteen times (n²) for sorted and reverse-sorted input.
    /// Random input is averaged, because a single permutation can be far from the mean.
    /// </summary>
    [Test]
    public async Task InversionGrowthTest()
    {
        static ulong Inversions(int[] values)
        {
            var stats = new StatisticsContext();
            WeaveMergeSort.Sort(values.AsSpan(), stats);
            return stats.CompareCount - SumOverRanges(values.Length, length => length - 1, ofLeftHalf: false);
        }
        static double Growth(Func<int, int, int[]> input, int samples = 1)
        {
            double Average(int n) => Enumerable.Range(0, samples).Average(seed => (double)Inversions(input(n, seed)));
            return Average(4096) / Average(1024);
        }

        await Assert.That(Inversions(new int[1024])).IsEqualTo(0UL);
        await Assert.That(Growth(TestHelpers.ShuffledRange, samples: 32)).IsBetween(7.0, 9.0);
        await Assert.That(Growth((n, _) => [.. Enumerable.Range(0, n)])).IsBetween(15.0, 16.5);
        await Assert.That(Growth((n, _) => [.. Enumerable.Range(0, n).Reverse()])).IsBetween(15.0, 16.5);
    }

    /// <summary>Adds up a cost over every range the recursion visits, given the length of the range or of its left half.</summary>
    private static ulong SumOverRanges(int n, Func<int, int> cost, bool ofLeftHalf = true)
        => n <= 1 ? 0 : (ulong)cost(ofLeftHalf ? n / 2 : n) + SumOverRanges(n / 2, cost, ofLeftHalf) + SumOverRanges(n - n / 2, cost, ofLeftHalf);

    private static IEnumerable<int[]> Permutations(int[] values, int fixedCount)
    {
        if (fixedCount >= values.Length - 1)
        {
            yield return values.ToArray();
            yield break;
        }
        for (var i = fixedCount; i < values.Length; i++)
        {
            (values[fixedCount], values[i]) = (values[i], values[fixedCount]);
            foreach (var permutation in Permutations(values, fixedCount + 1)) yield return permutation;
            (values[fixedCount], values[i]) = (values[i], values[fixedCount]);
        }
    }
}
