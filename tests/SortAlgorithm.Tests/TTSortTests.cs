using SortAlgorithm.Algorithms;
using SortAlgorithm.Contexts;

namespace SortAlgorithm.Tests;

[InheritsTests]
public class TTSortTests : SortTestsBase
{
    protected override void Sort<T, TContext>(Span<T> span, TContext context)
        => TTSort.Sort(span, context);

    // Every comparator writes its minimum and maximum instead of exchanging them, so no input swaps.
    protected override CountExpectation SortedInputSwaps => CountExpectation.Zero;

    /// <summary>
    /// The comparator count and the FNV-1a hash of the comparator sequence that ttsort 0.1.0's NEON int32 backend runs on a permutation of
    /// 0..n-1, printed by sandbox/TTSortReferenceTrace (ttsort's code under a scalar emulation of NEON). The rows cover every branch of the
    /// entry: the small networks, each in-register kernel and its tail variant, the padded lengths, VPM-Sort, the 3q/2 and 7q/4 paths, the
    /// Lang merges with 5 to 8 streams and the large powers of two.
    /// </summary>
    static readonly (int N, long Count, ulong Hash)[] Rows =
    [
        (2, 1, 0x08CD4C29D1E47D34UL),
        (3, 3, 0x392FF4F54A807746UL),
        (5, 9, 0xB7D5734EA80D38D6UL),
        (7, 16, 0x38077C311EA770F6UL),
        (8, 24, 0x92131F943F5BF215UL),
        (12, 46, 0x03B0FC003FE116A8UL),
        (16, 76, 0x0FC93EEBAA894A73UL),
        (20, 100, 0xD5F2EE0577E870CBUL),
        (31, 188, 0xA006E692B5F0229FUL),
        (32, 196, 0x2BD53991FA8F6822UL),
        (40, 320, 0x8D4B24EC752647AAUL),
        (47, 386, 0x471CFF9FB9C21B86UL),
        (48, 359, 0x0FAB98BC52688340UL),
        (50, 385, 0xD988766C16B99031UL),
        (63, 519, 0x153F0D0DF1201FADUL),
        (64, 528, 0xDA776ABD67DAF64DUL),
        (65, 721, 0x3ED5E58C4BF8965FUL),
        (96, 1028, 0x3CAF7AEECBD763FDUL),
        (100, 1134, 0x1B43B8C2607A0F3CUL),
        (128, 1504, 0x49A1C28AA8410397UL),
        (129, 1953, 0xB202C19ED8FAE34CUL),
        (160, 2260, 0xB3018DE9DA03707BUL),
        (192, 2736, 0xF3B15D3DFEC4AD61UL),
        (193, 2795, 0xEDD8F912C03A4380UL),
        (200, 2916, 0x2278E6FE8CE8F5C5UL),
        (255, 3991, 0x3D4BA82FBE20F343UL),
        (256, 4012, 0x8B9CD0675C8E83EBUL),
        (257, 5037, 0xE2B4E5659C417888UL),
        (300, 5546, 0x3D9B30433A9B73E0UL),
        (383, 7092, 0x8FD4BEC45677B71FUL),
        (384, 7116, 0xC724F4F298253155UL),
        (385, 7248, 0x78674CA6E53AC5C3UL),
        (400, 7536, 0xD703AC38DB4A4D74UL),
        (450, 8694, 0xA3BE24F479F2CE1CUL),
        (511, 10212, 0xF2B7702FD03E63C1UL),
        (512, 10236, 0x28E2086C0FFD35E0UL),
        (513, 11374, 0x79BF283C71098B22UL),
        (600, 12992, 0x078616BF507E3DB9UL),
        (700, 16043, 0xB6B9A43FEEBB829EUL),
        (767, 17783, 0x6ED6A88413593EB3UL),
        (768, 17832, 0x2E9DBFE8168BB073UL),
        (769, 17571, 0xEF1D94908ACCF5D8UL),
        (800, 18320, 0x68E8F0821D1AE064UL),
        (1000, 23956, 0xB5FB68A67E6B9DCBUL),
        (1023, 24609, 0x495493CCF6F20ADAUL),
        (1024, 24636, 0x99ED611721761BC7UL),
        (1025, 27990, 0xD965228406074D06UL),
        (1100, 29386, 0xAEADC7C920F9D586UL),
        (1500, 42347, 0xC26D56341793634FUL),
        (2048, 60412, 0x0C1B2F2EFA037B05UL),
        (2049, 65447, 0xF7C05A70BAA718C2UL),
        (3000, 100853, 0x4ABCBFE8CB0C5B55UL),
        (3072, 102456, 0x28D89F0779B3AB42UL),
        (3584, 123956, 0x3687DD34DCA047E3UL),
        (4096, 141052, 0xA43D9AFAF647AD88UL),
        (4097, 155023, 0x94DFA5866C13C362UL),
        (6144, 239352, 0x2BF6EF6041887875UL),
        (7000, 284132, 0x1EDBD5F15F3117B9UL),
        (8192, 335352, 0x78EBCA72F99D1966UL),
        (10000, 439088, 0x63694425A4598F3AUL),
        (16384, 785392, 0xE3B5F4D696231E43UL),
        (32768, 1816544, 0x45DDCFD9BC7AF92BUL),
        (40000, 2328888, 0xB40979E2A71E62EEUL),
        (65536, 4157376, 0xD2CB8E49B5A98964UL),
        (65537, 4331093, 0x5CF967D59EAF465CUL),
        (100000, 6881684, 0x4ADA8B6D58278266UL),
    ];

    [Test]
    [MethodDataSource(nameof(ReferenceRows))]
    public async Task RunsTtsortsComparatorsInItsOrder(int n, long count, ulong hash)
    {
        var x = Permutation(n);
        var recorder = new PairRecorder();
        TTSort.Sort(x.AsSpan(), recorder, NullContext.Default);

        await Assert.That(x).IsEquivalentTo(Enumerable.Range(0, n).ToArray(), TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(recorder.Count).IsEqualTo(count);
        await Assert.That(recorder.Hash).IsEqualTo(hash);
    }

    public static IEnumerable<(int, long, ulong)> ReferenceRows() => Rows.Select(r => (r.N, r.Count, r.Hash));

    [Test]
    public async Task VectorAndObservedPathsAgreeOnIntAndUInt()
    {
        int[] sizes = [.. Enumerable.Range(0, 300), 383, 384, 385, 511, 512, 513, 700, 768, 769, 1023, 1024, 1025, 1500, 3000, 4096, 4097, 9000];
        var random = new Random(7);
        var problems = new List<string>();
        foreach (var n in sizes)
        {
            for (var pattern = 0; pattern < 5; pattern++)
            {
                var source = new int[n];
                for (var i = 0; i < n; i++)
                {
                    source[i] = pattern switch
                    {
                        0 => i,
                        1 => n - i,
                        2 => random.Next(),
                        3 => random.Next(4),
                        _ => (i & 1) == 0 ? int.MinValue : int.MaxValue,
                    };
                }
                var expected = (int[])source.Clone();
                Array.Sort(expected);
                var vector = (int[])source.Clone();
                TTSort.Sort(vector.AsSpan());
                var observed = (int[])source.Clone();
                TTSort.Sort(observed.AsSpan(), new StatisticsContext());
                var unsigned = source.Select(v => (uint)v).ToArray();
                var expectedUnsigned = (uint[])unsigned.Clone();
                Array.Sort(expectedUnsigned);
                TTSort.Sort(unsigned.AsSpan());
                if (!vector.SequenceEqual(expected) || !observed.SequenceEqual(expected) || !unsigned.SequenceEqual(expectedUnsigned))
                {
                    problems.Add($"n = {n}, pattern {pattern}");
                }
            }
        }
        await Assert.That(problems).IsEmpty();
    }

    [Test]
    [Arguments(5)]
    [Arguments(64)]
    [Arguments(250)]
    [Arguments(1000)]
    [Arguments(5000)]
    public async Task SameComparisonsOnEveryInput(int n)
    {
        // A sorting network: sorted, reversed and random inputs run the same comparators.
        var counts = new List<ulong>();
        foreach (var input in new[] { Enumerable.Range(0, n).ToArray(), Enumerable.Range(0, n).Reverse().ToArray(), Permutation(n) })
        {
            var stats = new StatisticsContext();
            TTSort.Sort(input.AsSpan(), stats);
            counts.Add(stats.CompareCount);
        }
        await Assert.That(counts.Distinct().Count()).IsEqualTo(1);
    }

    /// <summary>The permutation of sandbox/TTSortReferenceTrace: Fisher–Yates driven by xorshift64 seeded with 0x9E3779B97F4A7C15 ^ n.</summary>
    static int[] Permutation(int n)
    {
        var x = new int[n];
        for (var i = 0; i < n; i++) x[i] = i;
        var state = 0x9E3779B97F4A7C15UL ^ (ulong)n;
        for (var i = n - 1; i > 0; i--)
        {
            state ^= state << 13;
            state ^= state >> 7;
            state ^= state << 17;
            var j = (int)((uint)(state >> 32) % (uint)(i + 1));
            (x[i], x[j]) = (x[j], x[i]);
        }
        return x;
    }

    /// <summary>Counts comparisons and hashes each compared pair (smaller first, as two little-endian 32-bit values) with FNV-1a 64.</summary>
    sealed class PairRecorder : IComparer<int>
    {
        public ulong Hash = 14695981039346656037UL;
        public long Count;

        public int Compare(int a, int b)
        {
            Mix((uint)Math.Min(a, b));
            Mix((uint)Math.Max(a, b));
            Count++;
            return a.CompareTo(b);
        }

        void Mix(uint v)
        {
            for (var k = 0; k < 4; k++)
            {
                Hash ^= (byte)(v >> (8 * k));
                Hash *= 1099511628211UL;
            }
        }
    }
}
