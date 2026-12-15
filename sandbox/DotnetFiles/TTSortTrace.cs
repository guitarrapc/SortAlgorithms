#:project ../../src/SortAlgorithm
#:property Configuration=Release

// Prints, per n, the comparator count and the FNV-1a hash of TTSort's comparator sequence in the format of
// sandbox/TTSortReferenceTrace/trace.c: run with the same n range and diff the outputs.
using SortAlgorithm.Algorithms;
using SortAlgorithm.Contexts;

var from = long.Parse(args[0]);
var to = args.Length > 1 ? long.Parse(args[1]) : from;
for (var n = from; n <= to; n++)
{
    var x = new int[n];
    for (var i = 0; i < n; i++) x[i] = i;
    var state = 0x9E3779B97F4A7C15UL ^ (ulong)n;
    for (var i = n - 1; i > 0; i--)
    {
        state ^= state << 13; state ^= state >> 7; state ^= state << 17;
        var j = (long)((uint)(state >> 32) % (uint)(i + 1));
        (x[i], x[j]) = (x[j], x[i]);
    }
    var recorder = new Recorder();
    TTSort.Sort(x.AsSpan(), recorder, NullContext.Default);
    for (var i = 0; i < n; i++) if (x[i] != i) { Console.WriteLine($"UNSORTED n={n} at {i}"); return 1; }
    Console.WriteLine($"{n} {recorder.Count} {recorder.Hash:x16}");
}
return 0;

sealed class Recorder : IComparer<int>
{
    public ulong Hash = 14695981039346656037UL;
    public long Count;

    public int Compare(int a, int b)
    {
        var lo = Math.Min(a, b);
        var hi = Math.Max(a, b);
        Span<int> w = [lo, hi];
        foreach (var by in System.Runtime.InteropServices.MemoryMarshal.AsBytes(w))
        {
            Hash ^= by;
            Hash *= 1099511628211UL;
        }
        Count++;
        return a.CompareTo(b);
    }
}
