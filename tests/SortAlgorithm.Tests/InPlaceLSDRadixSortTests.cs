using SortAlgorithm.Algorithms;
using SortAlgorithm.Contexts;
using TUnit.Assertions.Enums;

namespace SortAlgorithm.Tests;

[InheritsTests]
public class InPlaceLSDRadixSortTests : IntegerSortTestsBase
{
    protected override void Sort<T, TContext>(Span<T> span, TContext context)
        => InPlaceLSDRadixSort.Sort(span, context);

    // Distribution sort: digits are tested as integers, never through the comparer. Sorted input [1, n] is not ordered
    // by its lowest decimal digit (it cycles 1, 2, ..., 9, 0), so the first pass has to move elements. Elements move by
    // shifting and writing, never by exchange.
    protected override CountExpectation SortedInputCompares => CountExpectation.Zero;
    protected override CountExpectation SortedInputWrites => CountExpectation.NonZero;
    protected override CountExpectation SortedInputSwaps => CountExpectation.Zero;

    // The KeySelector overload carries satellite data, which makes stability observable:
    // these are the canonical stability tests, driven through SortBy(span, keySelector, context).

    [Test]
    [MethodDataSource(typeof(MockStabilityData), nameof(MockStabilityData.Generate))]
    public async Task StabilityTest(StabilityTestItem[] items)
    {
        var stats = new StatisticsContext();

        InPlaceLSDRadixSort.SortBy(items.AsSpan(), x => x.Value, stats);

        await Assert.That(items.Select(x => x.Value).ToArray()).IsEquivalentTo(MockStabilityData.Sorted, CollectionOrdering.Matching);

        var value1Indices = items.Where(x => x.Value == 1).Select(x => x.OriginalIndex).ToArray();
        var value2Indices = items.Where(x => x.Value == 2).Select(x => x.OriginalIndex).ToArray();
        var value3Indices = items.Where(x => x.Value == 3).Select(x => x.OriginalIndex).ToArray();

        await Assert.That(value1Indices).IsEquivalentTo(MockStabilityData.Sorted1, CollectionOrdering.Matching);
        await Assert.That(value2Indices).IsEquivalentTo(MockStabilityData.Sorted2, CollectionOrdering.Matching);
        await Assert.That(value3Indices).IsEquivalentTo(MockStabilityData.Sorted3, CollectionOrdering.Matching);
    }

    [Test]
    [MethodDataSource(typeof(MockStabilityWithIdData), nameof(MockStabilityWithIdData.Generate))]
    public async Task StabilityTestWithComplex(StabilityTestItemWithId[] items)
    {
        var stats = new StatisticsContext();

        InPlaceLSDRadixSort.SortBy(items.AsSpan(), x => x.Key, stats);

        for (var i = 0; i < items.Length; i++)
        {
            await Assert.That(items[i].Key).IsEqualTo(MockStabilityWithIdData.Sorted[i].Key);
            await Assert.That(items[i].Id).IsEqualTo(MockStabilityWithIdData.Sorted[i].Id);
        }
    }

    [Test]
    [MethodDataSource(typeof(MockStabilityAllEqualsData), nameof(MockStabilityAllEqualsData.Generate))]
    public async Task StabilityTestWithAllEqual(StabilityTestItem[] items)
    {
        var stats = new StatisticsContext();

        InPlaceLSDRadixSort.SortBy(items.AsSpan(), x => x.Value, stats);

        foreach (var item in items) await Assert.That(item.Value).IsEqualTo(1);
        await Assert.That(items.Select(x => x.OriginalIndex).ToArray()).IsEquivalentTo(MockStabilityAllEqualsData.Sorted, CollectionOrdering.Matching);
    }

    [Test]
    public async Task KeySelectorNegativeKeysTest()
    {
        var records = new (int Key, string Name)[] { (3, "c"), (-5, "a"), (0, "b"), (-5, "a2"), (3, "c2"), (int.MinValue, "min"), (int.MaxValue, "max") };
        InPlaceLSDRadixSort.SortBy(records.AsSpan(), x => x.Key);

        await Assert.That(records.Select(x => x.Key).ToArray())
            .IsEquivalentTo([int.MinValue, -5, -5, 0, 3, 3, int.MaxValue], CollectionOrdering.Matching);
        await Assert.That(records.Select(x => x.Name).ToArray())
            .IsEquivalentTo(["min", "a", "a2", "b", "c", "c2", "max"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task KeySelectorLargeInputTest()
    {
        // Many duplicates across several digit passes: every pass has to keep the order the previous ones built.
        // No context, so every shift is the block move.
        var random = new Random(42);
        var records = Enumerable.Range(0, 1000).Select(i => (Key: random.Next(-10000, 10000), Index: i)).ToArray();
        var expected = records.OrderBy(x => x.Key).ThenBy(x => x.Index).ToArray();

        InPlaceLSDRadixSort.SortBy(records.AsSpan(), x => x.Key);

        await Assert.That(records).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    [Test]
    public async Task ExhaustiveSmallInputsAreSortedStablyTest()
    {
        // Every sequence up to a small length over a small alphabet, with each element's position as satellite data.
        // Alphabet 10 is one digit, so each sequence takes a single pass and puts every digit at every position,
        // including the last element landing in its own slot (no move). Alphabet 100 adds a second pass, which only
        // sorts correctly if the first one was stable. Both the unobserved instantiation (no context) and an observing
        // one are run.
        var failures = new List<string>();
        CheckAllSequences(alphabet: 10, maxLength: 5, failures);
        CheckAllSequences(alphabet: 100, maxLength: 3, failures);

        await Assert.That(failures).IsEmpty();
    }

    private static void CheckAllSequences(int alphabet, int maxLength, List<string> failures)
    {
        for (var length = 0; length <= maxLength; length++)
        {
            var count = (int)Math.Pow(alphabet, length);
            var keys = new int[length];
            for (var code = 0; code < count; code++)
            {
                var c = code;
                for (var i = 0; i < length; i++)
                {
                    keys[i] = c % alphabet;
                    c /= alphabet;
                }

                var expected = keys.Select((key, index) => (Key: key, Index: index)).OrderBy(x => x.Key).ThenBy(x => x.Index).ToArray();

                var fast = keys.Select((key, index) => (Key: key, Index: index)).ToArray();
                InPlaceLSDRadixSort.SortBy(fast.AsSpan(), x => x.Key);

                var observed = keys.Select((key, index) => (Key: key, Index: index)).ToArray();
                InPlaceLSDRadixSort.SortBy(observed.AsSpan(), x => x.Key, new StatisticsContext());

                if ((!fast.SequenceEqual(expected) || !observed.SequenceEqual(expected)) && failures.Count < 10)
                {
                    failures.Add($"[{string.Join(", ", keys)}] -> [{string.Join(", ", fast)}] / [{string.Join(", ", observed)}]");
                }
            }
        }
    }

    // Full-control overload: a user-defined struct selector with a 64-bit key,
    // beyond the 32-bit limit of the Func<T, int> convenience overload. 20 decimal digits: every pass the sort can run.
    private readonly struct LongKeyRadixSelector : IRadixKeySelector<(long Key, int Index)>
    {
        public static int KeyBits => 64;
        public ulong GetKey((long Key, int Index) value) => (ulong)value.Key ^ 0x8000_0000_0000_0000;
    }

    [Test]
    public async Task CustomRadixKeySelectorTest()
    {
        var random = new Random(42);
        var records = Enumerable.Range(0, 1000).Select(i => (Key: random.NextInt64(long.MinValue, long.MaxValue), Index: i)).ToArray();
        records[0].Key = long.MinValue;
        records[1].Key = long.MaxValue;
        var expected = records.OrderBy(x => x.Key).ThenBy(x => x.Index).ToArray();

        InPlaceLSDRadixSort.SortBy(records.AsSpan(), default(LongKeyRadixSelector));

        await Assert.That(records).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    private readonly struct TooWideRadixSelector : IRadixKeySelector<int>
    {
        public static int KeyBits => 128;
        public ulong GetKey(int value) => (ulong)value;
    }

    [Test]
    public async Task CustomSelectorKeyBitsOutOfRangeThrowsTest()
    {
        var array = new[] { 3, 1, 2 };
        Assert.Throws<NotSupportedException>(() => InPlaceLSDRadixSort.SortBy(array.AsSpan(), default(TooWideRadixSelector)));
    }

    [Test]
    [MethodDataSource(typeof(MockNanRandomData), nameof(MockNanRandomData.GenerateHalf))]
    public async Task SortHalfResultOrderTest(IInputSample<Half> inputSample)
    {
        var stats = new StatisticsContext();
        var array = inputSample.Samples.ToArray();

        InPlaceLSDRadixSort.Sort(array.AsSpan(), stats);

        Array.Sort(inputSample.Samples);
        await Assert.That(array).IsEquivalentTo(inputSample.Samples, CollectionOrdering.Matching);
    }

    [Test]
    [MethodDataSource(typeof(MockNanRandomData), nameof(MockNanRandomData.GenerateFloat))]
    public async Task SortFloatResultOrderTest(IInputSample<float> inputSample)
    {
        var stats = new StatisticsContext();
        var array = inputSample.Samples.ToArray();

        InPlaceLSDRadixSort.Sort(array.AsSpan(), stats);

        Array.Sort(inputSample.Samples);
        await Assert.That(array).IsEquivalentTo(inputSample.Samples, CollectionOrdering.Matching);
    }

    [Test]
    [MethodDataSource(typeof(MockNanRandomData), nameof(MockNanRandomData.GenerateDouble))]
    public async Task SortDoubleResultOrderTest(IInputSample<double> inputSample)
    {
        var stats = new StatisticsContext();
        var array = inputSample.Samples.ToArray();

        InPlaceLSDRadixSort.Sort(array.AsSpan(), stats);

        Array.Sort(inputSample.Samples);
        await Assert.That(array).IsEquivalentTo(inputSample.Samples, CollectionOrdering.Matching);
    }

    // ── Operation counts ────────────────────────────────────────────────────────────────────────────

    [Test]
    public async Task TheoreticalValuesTwoElementsTest()
    {
        // Traced by hand. Keys normalize to [0, 1]: one decimal digit, one pass, and it is not uniform.
        // Reversed [1, 0]: 2 reads for the range scan, 2 for the uniform-digit scan. In the pass, pos = 0 holds digit 1;
        // bucket 1 ends at index 1, so the element at 1 shifts to 0 (1 read, 1 write) and the 1 is written to index 1.
        // Then pos = 0 holds digit 0 and stays. Each of the two steps read its element once.
        var reversed = new[] { 1, 0 };
        var stats = new StatisticsContext();
        InPlaceLSDRadixSort.Sort(reversed.AsSpan(), stats);

        await Assert.That(reversed).IsEquivalentTo([0, 1], CollectionOrdering.Matching);
        await Assert.That(stats.IndexReadCount).IsEqualTo(2UL + 2UL + 2UL + 1UL); // range scan + uniform scan + steps + one shift
        await Assert.That(stats.IndexWriteCount).IsEqualTo(2UL);                   // one shift + one placement
        await Assert.That(stats.SwapCount).IsEqualTo(0UL);
        await Assert.That(stats.CompareCount).IsEqualTo(0UL);

        // Sorted [0, 1]: the 0 stays, and the 1 is at pos = 1, which is already the end of bucket 1: nothing moves.
        var sorted = new[] { 0, 1 };
        stats = new StatisticsContext();
        InPlaceLSDRadixSort.Sort(sorted.AsSpan(), stats);

        await Assert.That(sorted).IsEquivalentTo([0, 1], CollectionOrdering.Matching);
        await Assert.That(stats.IndexReadCount).IsEqualTo(2UL + 2UL + 2UL);
        await Assert.That(stats.IndexWriteCount).IsEqualTo(0UL);
        await Assert.That(stats.SwapCount).IsEqualTo(0UL);
        await Assert.That(stats.CompareCount).IsEqualTo(0UL);
    }

    [Test]
    public async Task TheoreticalValuesFourElementsTest()
    {
        // Traced by hand: [3, 1, 0, 2], one pass; the ends of buckets 1, 2, 3 all start at index 3.
        //   pos 0 = 3: bucket 3 ends at 3; shift [1, 0, 2] (3), write 3  -> [1, 0, 2, 3]; buckets 1, 2 now end at 2
        //   pos 0 = 1: bucket 1 ends at 2; shift [0, 2] (2), write 1     -> [0, 2, 1, 3]
        //   pos 0 = 0: stays, pos = 1
        //   pos 1 = 2: bucket 2 ends at 2; shift [1] (1), write 2        -> [0, 1, 2, 3]; bucket 1 now ends at 1
        // Reads: 4 (range scan) + 2 (uniform scan: the second element already differs) + 4 (steps) + 6 (shifts).
        var array = new[] { 3, 1, 0, 2 };
        var stats = new StatisticsContext();
        InPlaceLSDRadixSort.Sort(array.AsSpan(), stats);

        await Assert.That(array).IsEquivalentTo([0, 1, 2, 3], CollectionOrdering.Matching);
        await Assert.That(stats.IndexWriteCount).IsEqualTo(6UL + 3UL);
        await Assert.That(stats.IndexReadCount).IsEqualTo(4UL + 2UL + 4UL + 6UL);
        await Assert.That(stats.SwapCount).IsEqualTo(0UL);
    }

    [Test]
    [Arguments(10)]
    [Arguments(20)]
    [Arguments(50)]
    [Arguments(100)]
    public async Task TheoreticalValuesSortedTest(int n)
    {
        var values = Enumerable.Range(0, n).ToArray();
        await AssertMatchesReference(values);
    }

    [Test]
    [Arguments(10)]
    [Arguments(20)]
    [Arguments(50)]
    [Arguments(100)]
    public async Task TheoreticalValuesReversedTest(int n)
    {
        var values = Enumerable.Range(0, n).Reverse().ToArray();
        await AssertMatchesReference(values);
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
        var values = TestHelpers.ShuffledRange(n, seed);
        await AssertMatchesReference(values);
    }

    [Test]
    [Arguments(100, 42, 10)]         // range 990        -> 3 digits, digit 0 uniform -> 2 passes run
    [Arguments(100, 42, 1_000)]      // range 99,000     -> 5 digits, digits 0-2 uniform -> 2 passes run
    [Arguments(100, 42, 7)]          // range 693        -> 3 digits, none uniform
    public async Task TheoreticalValuesWideRangeTest(int n, int seed, int stride)
    {
        var values = TestHelpers.ShuffledRangeScaled(n, seed, stride);
        await AssertMatchesReference(values);
    }

    [Test]
    [Arguments(64, 42)]
    [Arguments(100, 1234)]
    public async Task TheoreticalValuesSharedDigitPassesMoveNothingTest(int n, int seed)
    {
        // Values in [0, 10) take one pass. The same values times 10 plus 5 take two: the lowest digit is 5 for every
        // element, a pass that would carry every element past all the others to reproduce the input. It is skipped,
        // so both sorts write exactly the same, and the scaled one reads at most n more (its uniform-digit scan cannot
        // stop early, because digit 0 never differs) plus one more RadixPass announcement and nothing else.
        var random = new Random(seed);
        var small = Enumerable.Range(0, n).Select(_ => random.Next(10)).ToArray();
        var scaled = small.Select(v => v * 10 + 5).ToArray();

        var smallStats = new StatisticsContext();
        var scaledStats = new StatisticsContext();
        InPlaceLSDRadixSort.Sort(small.AsSpan(), smallStats);
        InPlaceLSDRadixSort.Sort(scaled.AsSpan(), scaledStats);

        await Assert.That(small).IsEquivalentTo(small.OrderBy(x => x), CollectionOrdering.Matching);
        await Assert.That(scaled).IsEquivalentTo(small.Select(v => v * 10 + 5), CollectionOrdering.Matching);

        await Assert.That(smallStats.IndexWriteCount).IsGreaterThan(0UL);
        await Assert.That(scaledStats.IndexWriteCount).IsEqualTo(smallStats.IndexWriteCount);
        await Assert.That(scaledStats.IndexReadCount - smallStats.IndexReadCount).IsLessThanOrEqualTo((ulong)n);
    }

    [Test]
    public async Task TheoreticalValuesAllEqualTest()
    {
        // Range 0: the range scan is the whole sort.
        var values = Enumerable.Repeat(7, 50).ToArray();
        var stats = new StatisticsContext();
        InPlaceLSDRadixSort.Sort(values.AsSpan(), stats);

        await Assert.That(stats.IndexReadCount).IsEqualTo(50UL);
        await Assert.That(stats.IndexWriteCount).IsEqualTo(0UL);
        await Assert.That(stats.SwapCount).IsEqualTo(0UL);
        await Assert.That(stats.CompareCount).IsEqualTo(0UL);
    }

    [Test]
    [Arguments(200, 42)]
    [Arguments(500, 1234)]
    public async Task TheoreticalValuesRandomIsQuadraticTest(int n, int seed)
    {
        // A random digit is not 0 for about nine elements in ten, and each of those is carried past every unprocessed
        // element behind it, so one pass shifts at least m(m − 1) / 2 elements for the m that move.
        var values = TestHelpers.ShuffledRange(n, seed);
        var lowDigitNonZero = values.Count(v => v % 10 != 0);

        var stats = new StatisticsContext();
        InPlaceLSDRadixSort.Sort(values.AsSpan(), stats);

        await Assert.That(stats.IndexWriteCount).IsGreaterThanOrEqualTo((ulong)(lowDigitNonZero * (lowDigitNonZero - 1) / 2));
    }

    /// <summary>
    /// Sorts <paramref name="values"/> and checks every count against <see cref="ReferenceModel"/>, the published
    /// algorithm with its run of adjacent swaps: the swaps it makes are the elements this implementation shifts, and its
    /// non-empty swap runs are the elements this implementation writes into their slots.
    /// </summary>
    private static async Task AssertMatchesReference(int[] values)
    {
        var n = values.Length;
        var (expectedOrder, shifted, placed) = ReferenceModel(values);
        var (digitCount, executedPasses, scanReads) = ScanShape(values);

        var stats = new StatisticsContext();
        InPlaceLSDRadixSort.Sort(values.AsSpan(), stats);

        await Assert.That(values).IsEquivalentTo(values.OrderBy(x => x), CollectionOrdering.Matching);
        await Assert.That(values).IsEquivalentTo(expectedOrder, CollectionOrdering.Matching);
        await Assert.That(stats.CompareCount).IsEqualTo(0UL);
        await Assert.That(stats.SwapCount).IsEqualTo(0UL);
        await Assert.That(stats.IndexWriteCount).IsEqualTo((ulong)(shifted + placed));
        await Assert.That(stats.IndexReadCount).IsEqualTo((ulong)(n + scanReads + executedPasses * n + shifted));
        await Assert.That(digitCount).IsGreaterThanOrEqualTo(executedPasses);
    }

    /// <summary>
    /// The published algorithm on normalized int keys: per pass, bucket ends all start at n − 1, an element whose digit
    /// is 0 stays, and any other one walks to the end of its bucket by adjacent swaps (ArrayV's multiSwap), after which
    /// the ends of the buckets below it decrease by one. Passes whose digit every element shares are left out, as this
    /// implementation skips them. Returns the final order, the total number of adjacent swaps, and how many elements
    /// were moved by a non-empty run of them.
    /// </summary>
    private static (int[] Result, long Swaps, long Moves) ReferenceModel(int[] input)
    {
        var a = input.ToArray();
        var n = a.Length;
        long swaps = 0, moves = 0;
        if (n <= 1) return (a, 0, 0);

        var min = a.Min(v => (long)v);
        var range = a.Max(v => (long)v) - min;
        if (range == 0) return (a, 0, 0);

        var divisor = 1L;
        while (divisor <= range)
        {
            var d = divisor;
            if (a.Select(v => (v - min) / d % 10).Distinct().Count() > 1)
            {
                var ends = Enumerable.Repeat(n - 1, 9).ToArray();
                var pos = 0;
                for (var step = 0; step < n; step++)
                {
                    var digit = (int)((a[pos] - min) / d % 10);
                    if (digit == 0)
                    {
                        pos++;
                        continue;
                    }

                    var to = ends[digit - 1];
                    if (to > pos) moves++;
                    for (var i = pos; i < to; i++)
                    {
                        (a[i], a[i + 1]) = (a[i + 1], a[i]);
                        swaps++;
                    }
                    for (var j = digit - 1; j > 0; j--) ends[j - 1]--;
                }
            }

            if (divisor > long.MaxValue / 10) break;
            divisor *= 10;
        }

        return (a, swaps, moves);
    }

    /// <summary>
    /// The pass count, how many of those passes have a digit that differs between elements, and how many reads the
    /// uniform-digit scan makes: the first element, then each following one until every digit has been seen to differ.
    /// </summary>
    private static (int DigitCount, int ExecutedPasses, int ScanReads) ScanShape(int[] values)
    {
        var min = values.Min(v => (long)v);
        var range = values.Max(v => (long)v) - min;
        var digitCount = range.ToString().Length;

        var mixed = new bool[digitCount];
        var reads = 1;
        for (var i = 1; i < values.Length && mixed.Any(m => !m); i++)
        {
            reads++;
            var d = 1L;
            for (var k = 0; k < digitCount; k++, d *= 10)
            {
                if ((values[i] - min) / d % 10 != (values[0] - min) / d % 10) mixed[k] = true;
            }
        }

        return (digitCount, mixed.Count(m => m), reads);
    }

    // ── Observation ─────────────────────────────────────────────────────────────────────────────────

    [Test]
    public async Task EveryOperationIsAnInPlaceReadOrWriteTest()
    {
        // In place means the main span is the only storage: every read, write and copy names buffer 0, and nothing is
        // exchanged. A move is one range copy that shifts its block one position toward the front, followed by the
        // write of the carried element into the freed slot at the block's end.
        var values = TestHelpers.ShuffledRangeScaled(200, 42, 37);
        var buffers = new HashSet<int>();
        var swaps = 0;
        var copies = new List<(int Source, int Destination, int Length)>();
        var badCopies = new List<string>();
        var lastWrite = -1;

        InPlaceLSDRadixSort.Sort(values.AsSpan(), new VisualizationContext(
            onSwap: (_, _, _) => swaps++,
            onIndexRead: (_, buffer) => buffers.Add(buffer),
            onIndexWrite: (index, buffer, _) =>
            {
                buffers.Add(buffer);
                if (copies.Count > 0 && lastWrite == -2)
                {
                    var copy = copies[^1];
                    if (index != copy.Destination + copy.Length) badCopies.Add($"write {index} after {copy}");
                }
                lastWrite = index;
            },
            onRangeCopy: (source, destination, length, sourceBuffer, destinationBuffer, _) =>
            {
                buffers.Add(sourceBuffer);
                buffers.Add(destinationBuffer);
                copies.Add((source, destination, length));
                if (source != destination + 1 || length <= 0) badCopies.Add($"{(source, destination, length)}");
                lastWrite = -2;
            }));

        await Assert.That(values).IsEquivalentTo(values.OrderBy(x => x), CollectionOrdering.Matching);
        await Assert.That(buffers).IsEquivalentTo([0]);
        await Assert.That(swaps).IsEqualTo(0);
        await Assert.That(copies).IsNotEmpty();
        await Assert.That(badCopies).IsEmpty();
    }

    [Test]
    [Arguments(1, 0)]            // too short to sort: nothing is marked
    [Arguments(30, 1)]           // random, one pass
    [Arguments(200, 7)]          // random, three passes, ends that meet and part
    [Arguments(200, 0)]          // reversed: the widest shifts
    public async Task BucketEndRolesFollowTheReferenceMarkersTest(int n, int seed)
    {
        // ArrayV highlights the nine bucket ends during this sort (Highlights.markArray(j + 1, vregs[j])). The sort
        // reports them as BucketEnd roles, one per occupied position. Seen at every read and phase, the marked
        // positions must step through the same sets as the reference's ends, and none may remain at the end.
        var values = seed == 0
            ? Enumerable.Range(0, n).Reverse().ToArray()
            : TestHelpers.ShuffledRangeScaled(n, seed, 1);
        var expected = ReferenceEndSets(values);

        var marked = new SortedSet<int>();
        var seen = new List<int[]> { Array.Empty<int>() };
        void Snapshot()
        {
            if (!seen[^1].SequenceEqual(marked)) seen.Add(marked.ToArray());
        }
        var roles = new List<RoleType>();

        InPlaceLSDRadixSort.Sort(values.AsSpan(), new VisualizationContext(
            onIndexRead: (_, _) => Snapshot(),
            onPhase: (_, _, _, _) => Snapshot(),
            onRole: (index, buffer, role) =>
            {
                roles.Add(role);
                if (role == RoleType.None) marked.Remove(index);
                else marked.Add(index);
            }));
        Snapshot();

        await Assert.That(values).IsEquivalentTo(values.OrderBy(x => x), CollectionOrdering.Matching);
        await Assert.That(roles.Distinct().Except([RoleType.None, RoleType.BucketEnd])).IsEmpty();
        await Assert.That(seen.Select(set => string.Join(",", set)).ToArray())
            .IsEquivalentTo(expected.Select(set => string.Join(",", set)).ToArray(), CollectionOrdering.Matching);
    }

    /// <summary>
    /// The distinct positions of the reference's nine bucket ends, at the start of every executed pass and after every
    /// step, with repeats in a row dropped: empty before the first pass and after the last.
    /// </summary>
    private static List<int[]> ReferenceEndSets(int[] input)
    {
        var sets = new List<int[]> { Array.Empty<int>() };
        void Add(IEnumerable<int> ends)
        {
            var set = ends.Distinct().Order().ToArray();
            if (!sets[^1].SequenceEqual(set)) sets.Add(set);
        }

        var a = input.ToArray();
        var n = a.Length;
        if (n > 1)
        {
            var min = a.Min(v => (long)v);
            var range = a.Max(v => (long)v) - min;
            for (var divisor = 1L; range > 0 && divisor <= range; divisor *= 10)
            {
                var d = divisor;
                if (a.Select(v => (v - min) / d % 10).Distinct().Count() <= 1) continue;

                var ends = Enumerable.Repeat(n - 1, 9).ToArray();
                Add(ends);
                var pos = 0;
                for (var step = 0; step < n; step++)
                {
                    var digit = (int)((a[pos] - min) / d % 10);
                    if (digit == 0)
                    {
                        pos++;
                        continue;
                    }

                    var to = ends[digit - 1];
                    for (var i = pos; i < to; i++) (a[i], a[i + 1]) = (a[i + 1], a[i]);
                    for (var j = digit - 1; j > 0; j--) ends[j - 1]--;
                    Add(ends);
                }
            }
        }

        Add([]);
        return sets;
    }

    [Test]
    [Arguments(100, 1)]          // [-50, 50): straddles zero, range 99 -> 2 passes, not the 10 the key width would give
    [Arguments(100, 1_000)]      // range 99,000 -> 5 passes, the lowest three of them skipped but still announced
    public async Task PassCountFollowsKeyRangeTest(int n, int stride)
    {
        var values = Enumerable.Range(-n / 2, n).Select(v => v * stride).ToArray();
        new Random(42).Shuffle(values);

        var phases = new List<(SortPhase Phase, int Digit, int Total)>();
        InPlaceLSDRadixSort.Sort(values.AsSpan(), new VisualizationContext(
            onPhase: (phase, p1, p2, _) => phases.Add((phase, p1, p2))));

        var digitCount = ((long)(n - 1) * stride).ToString().Length;

        await Assert.That(values).IsEquivalentTo(values.OrderBy(x => x), CollectionOrdering.Matching);
        await Assert.That(phases[0].Phase).IsEqualTo(SortPhase.KeyRangeScan);
        await Assert.That(phases.Skip(1).ToArray()).IsEquivalentTo(
            Enumerable.Range(0, digitCount).Select(d => (SortPhase.RadixPass, d, digitCount)).ToArray(),
            CollectionOrdering.Matching);
    }
}
