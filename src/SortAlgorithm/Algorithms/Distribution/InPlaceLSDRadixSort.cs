using SortAlgorithm.Contexts;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace SortAlgorithm.Algorithms;

/// <summary>
/// 10 進数基数のインプレース LSD 基数ソート。補助バッファを使わない、安定な LSD 基数ソートです。
/// 最下位桁から最上位桁へ 1 桁ずつパスを進めます。各パスでは配列の先頭を桁 0 のバケット、末尾を桁 1〜9 のバケットとし、
/// 先頭から未処理の要素を 1 つずつ見て、桁が 0 ならその場に残し、そうでなければ間の要素を 1 つずつ詰めて自分の桁のバケットの末尾へ運びます。
/// 符号付き整数は符号ビット反転により、負数も含めて正しくソートされます。
/// <br/>
/// In-Place LSD Radix Sort with radix 10: a stable LSD radix sort that needs no auxiliary buffer.
/// Digits are processed from the least significant to the most significant. In each pass the front of the array is the bucket for digit 0
/// and the back holds the buckets for digits 1 to 9, in order. The unprocessed elements between them are taken one at a time from the front:
/// an element whose digit is 0 stays where it is, and any other element is carried to the end of its digit's bucket while every element
/// it passes moves one position toward the front.
/// Signed integers are handled via sign-bit flipping to maintain correct ordering including negative values.
/// </summary>
/// <remarks>
/// <para><strong>Theoretical Conditions for Correct In-Place LSD Radix Sort (Base-10):</strong></para>
/// <list type="number">
/// <item><description><strong>Order-Preserving Key Mapping:</strong> Elements are mapped to fixed-width unsigned keys through
/// <see cref="IRadixKeySelector{T}"/>. Signed integers flip the sign bit, floating-point values use the IEEE 754 bit transform
/// (-0 and +0 tie), and key-selector overloads extract an int key from arbitrary elements. Keys are then normalized by the minimum
/// key, which preserves their order.</description></item>
/// <item><description><strong>Digit Extraction:</strong> For digit position d, digit = ((key − minKey) / 10^d) mod 10.
/// A digit is an integer derived from the key; testing it is never a call to the comparer.</description></item>
/// <item><description><strong>LSD Processing Order with a Stable Pass:</strong> Digits are processed from d = 0 upward, and each pass
/// sorts by its digit stably. After pass d the sequence is ordered by digits d..0, because a stable pass keeps the order the earlier
/// passes established among elements that share digit d.</description></item>
/// <item><description><strong>Pass Layout:</strong> During a pass the array is [bucket 0 | unprocessed | bucket 1 | bucket 2 | … | bucket 9].
/// Bucket 0 grows from the front and starts empty at index 0; buckets 1 to 9 start empty at the back. Each is tracked by the index of
/// its last element (end[k] for digit k + 1, all starting at n − 1), and bucket 9 always ends at n − 1.</description></item>
/// <item><description><strong>One Step:</strong> Let pos be the first unprocessed index and k the digit of the element there.
/// If k = 0, bucket 0 grows by one and pos advances. Otherwise the element is lifted out, the elements in [pos + 1, end[k − 1]]
/// — the rest of the unprocessed region and buckets 1 to k — each move one position toward the front, and the lifted element is
/// written into the freed slot end[k − 1], which is now the last slot of bucket k. Buckets 1 to k − 1 moved one position toward the
/// front, so their ends decrease by one; bucket k gains the slot, and buckets k + 1 to 9 do not move. The unprocessed region
/// shrinks by one and pos stays, so after n steps every element has been placed.</description></item>
/// <item><description><strong>Stability of the Pass:</strong> Elements are taken in their current order. One whose digit is 0 is
/// appended to bucket 0 by staying put, and any other is appended to the end of its own bucket; a shift moves a contiguous block by one
/// position and keeps the order inside it. Equal digits therefore leave a pass in the order they entered it.</description></item>
/// <item><description><strong>Digit Count from the Key Range:</strong> The number of passes is the number of decimal digits of
/// (max − min). Normalizing by the minimum keeps this small when the keys sit far from zero, as the sign-flipped keys of signed
/// values do.</description></item>
/// <item><description><strong>Identity Passes Are Skippable:</strong> If every element shares the same digit d, the pass puts every
/// element into one bucket in the order it already has, so it is the identity and can be skipped without changing the result. When
/// that digit is 0 the pass would move nothing anyway, but when it is not, every step carries one element past all the others, which
/// costs Θ(n²) to reproduce the input.</description></item>
/// </list>
/// <para><strong>Performance Characteristics:</strong></para>
/// <list type="bullet">
/// <item><description>Family      : Distribution (Radix Sort, LSD variant; each digit is distributed inside the input by shifting)</description></item>
/// <item><description>Stable      : Yes (an element is appended to the end of its digit's bucket, and a shift keeps the order inside the block it moves)</description></item>
/// <item><description>In-place    : Yes (no auxiliary element buffer; nine bucket end indices)</description></item>
/// <item><description>Best case   : Θ(n) - all keys equal: the range scan finds range 0 and no pass runs. With a non-zero range a pass in which m elements have a digit other than 0 shifts at least m(m − 1) / 2 elements, since each of them is carried past every unprocessed element behind it; a pass is Θ(n) only when m is O(√n)</description></item>
/// <item><description>Average case: Θ(d × n²) - a digit is not 0 for about nine elements in ten, and each of those carries itself past the Θ(n) unprocessed elements behind it</description></item>
/// <item><description>Worst case  : O(d × n²) - each of the n steps of a pass shifts fewer than n elements</description></item>
/// <item><description>Comparisons : 0 (Non-comparison sort: digits are integers derived from the keys, and testing one never calls the comparer)</description></item>
/// <item><description>Swaps       : 0 - an element moves by a one-position shift of the block it passes and one write into the freed slot; nothing is exchanged</description></item>
/// <item><description>Index Reads : Best Θ(n), Average Θ(d × n²), Worst O(d × n²) - up to 2 × n (range scan, then the scan that finds uniform digits, which stops once every digit has been seen to differ) + n per executed pass (each element's digit) + one per shifted element</description></item>
/// <item><description>Index Writes: Best 0, Average Θ(d × n²), Worst O(d × n²) - one per shifted element + one per element written into its bucket</description></item>
/// <item><description>Space       : O(1) - nine bucket end indices and the first element's digits (at most 20); no auxiliary element buffer</description></item>
/// <item><description>Digit Passes: d = number of decimal digits of (max − min); a pass whose digit every element shares is skipped</description></item>
/// </list>
/// <para><strong>Where This Sits Among the LSD Radix Sorts:</strong></para>
/// <para><see cref="RadixLSD10Sort"/> runs the same passes in the same order with the same digits, but distributes each pass into a second
/// array of n elements and costs Θ(n) per pass. This sort keeps every bucket inside the input instead, and pays for it by moving an element
/// past everything between it and its bucket, Θ(n) per element. <see cref="RotateLSDRadixSort"/> also needs no buffer, but sorts each digit
/// with a rotation merge sort and costs Θ(n log n) per pass.</para>
/// <para><strong>Implementation Notes:</strong></para>
/// <list type="bullet">
/// <item><description><strong>Shift instead of adjacent swaps:</strong> The reference carries the element to its bucket with a run of
/// adjacent swaps. Lifting it out, shifting the block by one and writing it into the freed slot leaves the array in the same state with
/// one write per position crossed instead of a swap. Under <c>NullContext</c> the shift is a single overlapping block move (memmove);
/// under an observing context it stays element by element, so a visualization still renders it one element at a time. Both perform the
/// same element reads and writes.</description></item>
/// <item><description><strong>Pass count:</strong> The reference derives the pass count from the largest value and does not normalize by
/// the minimum; this one uses the decimal digit count of (max − min), as <see cref="RadixLSD10Sort"/> does, which also makes negative keys
/// sort correctly.</description></item>
/// <item><description><strong>Identity passes:</strong> The reference runs every pass. The uniform digits are found in one scan before the
/// first pass, which divides each key by 10 repeatedly and so reads each element once for all digits.</description></item>
/// <item><description><strong>No move when already in place:</strong> When the freed slot is the element's own position (nothing lies
/// between it and the end of its bucket), the element is not written. The reference's run of swaps is empty in that case too.</description></item>
/// </list>
/// <para><strong>Supported Key Mappings (via <see cref="IRadixKeySelector{T}"/>):</strong></para>
/// <list type="bullet">
/// <item><description><strong>Integers:</strong> byte, sbyte, short, ushort, int, uint, long, ulong, nint, nuint (up to 64-bit); Int128/UInt128/BigInteger are rejected (64-bit key ceiling, see <see cref="RadixLSD10Sort"/>)</description></item>
/// <item><description><strong>Floating point:</strong> Half, float, double via IEEE 754 bit transform (all NaN values sort first, matching <see cref="IComparable{T}"/> semantics; <c>-0.0</c> and <c>+0.0</c> are a tie and keep their input order, this sort being stable)</description></item>
/// <item><description><strong>Key selector:</strong> arbitrary element types via an extracted <c>int</c> key; equal keys retain input order, making stability observable</description></item>
/// </list>
/// <para><strong>History:</strong></para>
/// <para>The earliest published code found for this form is w0rthy's Array Visualizer: its first commit (2014-05-17) already runs
/// "Radix LSD In-Place Sort" with radix 10, keeping the same nine bucket ends and moving an element by a run of adjacent swaps. The ArrayV
/// sorting visualizer publishes the same procedure as "In-Place LSD Radix Sort", in a source file that carries the notice
/// "Copyright (c) 2019 w0rthy" under the MIT License. That records where the code is published, not who first described the method.</para>
/// <para><strong>Reference:</strong></para>
/// <para>w0rthy, "Array Visualizer", first commit 7ebc461c (2014-05-17), inPlaceRadixLSDSort: https://github.com/w0rthy/ArrayVisualizer/blob/7ebc461c/src/ArrayVisualizer.java</para>
/// <para>"In-Place LSD Radix Sort", ArrayV (MIT License, Copyright (c) 2019 w0rthy): https://github.com/Gaming32/ArrayV/blob/main/src/main/java/io/github/arrayv/sorts/distribute/InPlaceLSDRadixSort.java</para>
/// <para>Wiki: https://en.wikipedia.org/wiki/Radix_sort#Least_significant_digit</para>
/// </remarks>
public static class InPlaceLSDRadixSort
{
    /// <summary>
    /// Whether this algorithm preserves the relative order of elements that compare equal.
    /// </summary>
    /// <remarks>See the stability note in this type's summary.</remarks>
    public static bool IsStable => true;

    private const int RadixBase = 10;       // Decimal base

    // Decimal digits of ulong.MaxValue, the widest key range a pass count can be derived from.
    private const int MaxDigits = 20;

    // Buffer identifiers for visualization
    private const int BUFFER_MAIN = 0;       // Main input array (in-place operations only)

    /// <summary>
    /// Sorts the elements in the specified span.
    /// Uses NullContext for zero-overhead fast path.
    /// </summary>
    /// <typeparam name="T"> The type of elements to sort. Must be a binary integer type (up to 64-bit).</typeparam>
    /// <param name="span"> The span of elements to sort.</param>
    public static void Sort<T>(Span<T> span) where T : IBinaryInteger<T>
        => Sort(span, NullContext.Default);

    /// <summary>
    /// Sorts the elements in the specified span.
    /// </summary>
    /// <typeparam name="T"> The type of elements to sort. Must be a binary integer type (up to 64-bit).</typeparam>
    /// <typeparam name="TContext">The type of context for tracking operations.</typeparam>
    /// <param name="span"> The span of elements to sort.</param>
    /// <param name="context">The sort context that defines the sorting strategy or options to use during the operation.</param>
    /// <exception cref="NotSupportedException">
    /// Thrown when <typeparamref name="T"/> is a 128-bit type (<see cref="Int128"/> or <see cref="UInt128"/>).
    /// This implementation only supports integer types up to 64-bit.
    /// </exception>
    public static void Sort<T, TContext>(Span<T> span, TContext context)
        where T : IBinaryInteger<T>
        where TContext : ISortContext
        => SortCore(span, default(BinaryIntegerRadixKey<T>), new ComparableComparer<T>(), context);

    /// <summary>
    /// Sorts the elements in the specified span by an integer key extracted with <paramref name="keySelector"/>.
    /// Elements with equal keys retain their relative input order (stable).
    /// Uses NullContext for zero-overhead fast path.
    /// </summary>
    /// <typeparam name="T">The type of elements to sort.</typeparam>
    /// <param name="span">The span of elements to sort.</param>
    /// <param name="keySelector">Extracts the integer sort key from an element. Must be pure and consistent per element.</param>
    public static void SortBy<T>(Span<T> span, Func<T, int> keySelector)
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        var selector = new FuncRadixKeySelector<T>(keySelector);
        SortCore(span, selector, new RadixKeyComparer<T, FuncRadixKeySelector<T>>(selector), NullContext.Default);
    }

    /// <summary>
    /// Sorts the elements in the specified span by an integer key extracted with <paramref name="keySelector"/>.
    /// Elements with equal keys retain their relative input order (stable).
    /// </summary>
    /// <typeparam name="T">The type of elements to sort.</typeparam>
    /// <typeparam name="TContext">The type of context for tracking operations.</typeparam>
    /// <param name="span">The span of elements to sort.</param>
    /// <param name="keySelector">Extracts the integer sort key from an element. Must be pure and consistent per element.</param>
    /// <param name="context">The sort context that defines the sorting strategy or options to use during the operation.</param>
    public static void SortBy<T, TContext>(Span<T> span, Func<T, int> keySelector, TContext context)
        where TContext : ISortContext
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        var selector = new FuncRadixKeySelector<T>(keySelector);
        SortCore(span, selector, new RadixKeyComparer<T, FuncRadixKeySelector<T>>(selector), context);
    }

    /// <summary>
    /// Sorts the elements in the specified span by keys produced with a custom
    /// <see cref="IRadixKeySelector{T}"/> implementation (full-control overload, up to 64-bit keys).
    /// Implement the selector as a readonly struct for JIT devirtualization and inlining.
    /// Elements with equal keys retain their relative input order (stable).
    /// Uses NullContext for zero-overhead fast path.
    /// </summary>
    /// <typeparam name="T">The type of elements to sort.</typeparam>
    /// <typeparam name="TRadixKey">The radix key selector type. Must be a struct implementing <see cref="IRadixKeySelector{T}"/>.</typeparam>
    /// <param name="span">The span of elements to sort.</param>
    /// <param name="radixKey">Maps an element to its order-preserving unsigned key.</param>
    public static void SortBy<T, TRadixKey>(Span<T> span, TRadixKey radixKey)
        where TRadixKey : struct, IRadixKeySelector<T>
        => SortCore(span, radixKey, new RadixKeyComparer<T, TRadixKey>(radixKey), NullContext.Default);

    /// <inheritdoc cref="SortBy{T, TRadixKey}(Span{T}, TRadixKey)"/>
    /// <typeparam name="TContext">The type of context for tracking operations.</typeparam>
    /// <param name="context">The sort context that defines the sorting strategy or options to use during the operation.</param>
    public static void SortBy<T, TRadixKey, TContext>(Span<T> span, TRadixKey radixKey, TContext context)
        where TRadixKey : struct, IRadixKeySelector<T>
        where TContext : ISortContext
        => SortCore(span, radixKey, new RadixKeyComparer<T, TRadixKey>(radixKey), context);

    /// <summary>
    /// Sorts <see cref="Half"/> values via the IEEE 754 bit transform.
    /// All NaN values sort first, matching <see cref="IComparable{T}"/> semantics.
    /// </summary>
    public static void Sort(Span<Half> span)
        => SortCore(span, default(HalfRadixKey), new ComparableComparer<Half>(), NullContext.Default);

    /// <inheritdoc cref="Sort(Span{Half})"/>
    public static void Sort<TContext>(Span<Half> span, TContext context) where TContext : ISortContext
        => SortCore(span, default(HalfRadixKey), new ComparableComparer<Half>(), context);

    /// <summary>
    /// Sorts <see cref="float"/> values via the IEEE 754 bit transform.
    /// All NaN values sort first, matching <see cref="IComparable{T}"/> semantics.
    /// </summary>
    public static void Sort(Span<float> span)
        => SortCore(span, default(SingleRadixKey), new ComparableComparer<float>(), NullContext.Default);

    /// <inheritdoc cref="Sort(Span{float})"/>
    public static void Sort<TContext>(Span<float> span, TContext context) where TContext : ISortContext
        => SortCore(span, default(SingleRadixKey), new ComparableComparer<float>(), context);

    /// <summary>
    /// Sorts <see cref="double"/> values via the IEEE 754 bit transform.
    /// All NaN values sort first, matching <see cref="IComparable{T}"/> semantics.
    /// </summary>
    public static void Sort(Span<double> span)
        => SortCore(span, default(DoubleRadixKey), new ComparableComparer<double>(), NullContext.Default);

    /// <inheritdoc cref="Sort(Span{double})"/>
    public static void Sort<TContext>(Span<double> span, TContext context) where TContext : ISortContext
        => SortCore(span, default(DoubleRadixKey), new ComparableComparer<double>(), context);

    private static void SortCore<T, TRadixKey, TComparer, TContext>(Span<T> span, TRadixKey radixKey, TComparer comparer, TContext context)
        where TRadixKey : struct, IRadixKeySelector<T>
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        if (span.Length <= 1) return;
        RadixKeyGuard.ValidateKeyBits<T, TRadixKey>();

        var s = new SortSpan<T, TComparer, TContext>(span, context, comparer, BUFFER_MAIN);

        // Announce the scans: they read every element and move none, and without the announcement a
        // consumer would see those reads under whatever phase was current before the sort started.
        s.Context.OnPhase(SortPhase.KeyRangeScan);

        var minKey = ulong.MaxValue;
        var maxKey = ulong.MinValue;
        for (var i = 0; i < s.Length; i++)
        {
            var key = radixKey.GetKey(s.Read(i));
            if (key < minKey) minKey = key;
            if (key > maxKey) maxKey = key;
        }

        // Every key equal: there is no digit to sort by.
        var range = maxKey - minKey;
        if (range == 0) return;

        ReadOnlySpan<ulong> pow10 = [
            1UL,
            10UL,
            100UL,
            1_000UL,
            10_000UL,
            100_000UL,
            1_000_000UL,
            10_000_000UL,
            100_000_000UL,
            1_000_000_000UL,
            10_000_000_000UL,
            100_000_000_000UL,
            1_000_000_000_000UL,
            10_000_000_000_000UL,
            100_000_000_000_000UL,
            1_000_000_000_000_000UL,
            10_000_000_000_000_000UL,
            100_000_000_000_000_000UL,
            1_000_000_000_000_000_000UL,
            10_000_000_000_000_000_000UL,
        ];

        var digitCount = GetDigitCount(range, pow10);

        // Find the digits every element shares. A pass over such a digit is the identity, and when the shared
        // digit is not 0 it would still carry every element past all the others, so it is worth one scan to
        // know beforehand. Each key is peeled with a running /= 10, a division by a constant.
        Span<int> firstDigits = stackalloc int[MaxDigits];
        var first = radixKey.GetKey(s.Read(0)) - minKey;
        for (var d = 0; d < digitCount; d++)
        {
            firstDigits[d] = (int)(first % RadixBase);
            first /= RadixBase;
        }

        // Bit d set: digit d differs between at least two elements, so pass d has work to do.
        var mixedDigits = 0;
        var allMixed = (1 << digitCount) - 1;
        for (var i = 1; i < s.Length && mixedDigits != allMixed; i++)
        {
            var quotient = radixKey.GetKey(s.Read(i)) - minKey;
            for (var d = 0; d < digitCount; d++)
            {
                if ((int)(quotient % RadixBase) != firstDigits[d]) mixedDigits |= 1 << d;
                quotient /= RadixBase;
            }
        }

        // end[k] is the index of the last element of the bucket for digit k + 1.
        Span<int> bucketEnds = stackalloc int[RadixBase - 1];
        // The ends an observer was last told of (BucketEnd roles), so each change reports only what moved.
        Span<int> reportedEnds = stackalloc int[RadixBase - 1];
        var reported = false;

        for (var d = 0; d < digitCount; d++)
        {
            s.Context.OnPhase(SortPhase.RadixPass, d, digitCount);
            if ((mixedDigits & (1 << d)) == 0) continue;

            DistributePass(s, radixKey, minKey, pow10[d], bucketEnds, reportedEnds, ref reported);
        }

        if (typeof(TContext) != typeof(NullContext) && reported)
            ClearBucketEnds(s.Context, reportedEnds);
    }

    /// <summary>
    /// Stably distributes the whole span by the digit selected by <paramref name="divisor"/>, inside the span:
    /// bucket 0 grows from the front, buckets 1 to 9 sit at the back in order, and an element whose digit is not 0
    /// is carried to the end of its bucket while the block it passes shifts one position toward the front.
    /// </summary>
    private static void DistributePass<T, TRadixKey, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, TRadixKey radixKey, ulong minKey, ulong divisor, Span<int> bucketEnds, Span<int> reportedEnds, ref bool reported)
        where TRadixKey : struct, IRadixKeySelector<T>
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        var length = s.Length;
        bucketEnds.Fill(length - 1);
        if (typeof(TContext) != typeof(NullContext))
            ReportBucketEnds(s.Context, bucketEnds, reportedEnds, ref reported);

        var pos = 0;
        for (var step = 0; step < length; step++)
        {
            var value = s.Read(pos);
            var digit = (int)(((radixKey.GetKey(value) - minKey) / divisor) % RadixBase);

            if (digit == 0)
            {
                // Bucket 0 is everything before pos: the element joins it by staying put.
                pos++;
                continue;
            }

            var dest = bucketEnds[digit - 1];
            if (dest != pos)
            {
                ShiftTowardFront(s, pos, dest);
                s.Write(dest, value);
            }

            // Buckets 1 .. digit-1 lie inside the shifted block and moved one position toward the front.
            for (var k = 0; k < digit - 1; k++)
                bucketEnds[k]--;

            if (typeof(TContext) != typeof(NullContext) && digit > 1)
                ReportBucketEnds(s.Context, bucketEnds, reportedEnds, ref reported);
        }
    }

    /// <summary>
    /// Tells the observer where the bucket ends now are, as <see cref="RoleType.BucketEnd"/> roles: an end that left
    /// its position is cleared there unless another end still sits on it, and a position newly holding an end is
    /// marked once, however many ends share it. These are the positions ArrayV highlights during this sort; its
    /// sound plays the values under them.
    /// </summary>
    private static void ReportBucketEnds<TContext>(TContext context, ReadOnlySpan<int> ends, Span<int> reportedEnds, ref bool reported)
        where TContext : ISortContext
    {
        if (reported)
        {
            for (var i = 0; i < reportedEnds.Length; i++)
            {
                var old = reportedEnds[i];
                if (!ends.Contains(old) && !reportedEnds[..i].Contains(old))
                    context.OnRole(old, BUFFER_MAIN, RoleType.None);
            }
        }

        for (var i = 0; i < ends.Length; i++)
        {
            var end = ends[i];
            if ((!reported || !reportedEnds.Contains(end)) && !ends[..i].Contains(end))
                context.OnRole(end, BUFFER_MAIN, RoleType.BucketEnd);
        }

        ends.CopyTo(reportedEnds);
        reported = true;
    }

    /// <summary>Clears every reported bucket end once the sort is done.</summary>
    private static void ClearBucketEnds<TContext>(TContext context, ReadOnlySpan<int> reportedEnds)
        where TContext : ISortContext
    {
        for (var i = 0; i < reportedEnds.Length; i++)
        {
            if (!reportedEnds[..i].Contains(reportedEnds[i]))
                context.OnRole(reportedEnds[i], BUFFER_MAIN, RoleType.None);
        }
    }

    /// <summary>
    /// Moves the elements in [<paramref name="from"/> + 1, <paramref name="to"/>] one position toward the front,
    /// into [<paramref name="from"/>, <paramref name="to"/> − 1]. The element at <paramref name="from"/> is overwritten.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ShiftTowardFront<T, TComparer, TContext>(SortSpan<T, TComparer, TContext> s, int from, int to)
        where TComparer : IComparer<T>
        where TContext : ISortContext
    {
        // The typeof check is a JIT constant per instantiation, so exactly one arm survives.
        if (typeof(TContext) == typeof(NullContext))
        {
            // No observer: one overlapping block move. SortSpan.CopyTo forwards to Span<T>.CopyTo, a memmove that
            // handles the overlap, with the same element reads and writes as the loop below.
            s.CopyTo(from + 1, s, from, to - from);
        }
        else
        {
            // An observing context: one read and one write per shifted element, so a visualization renders the
            // shift element by element.
            for (var j = from; j < to; j++)
                s.Write(j, s.Read(j + 1));
        }
    }

    /// <summary>
    /// Returns the number of decimal digits needed to represent <paramref name="value"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetDigitCount(ulong value, ReadOnlySpan<ulong> pow10)
    {
        // value < 10^d -> d digits; pow10 holds 10^0 .. 10^19.
        for (var d = 1; d < pow10.Length; d++)
            if (value < pow10[d]) return d;

        return MaxDigits; // 10^20 > ulong.MaxValue
    }
}
