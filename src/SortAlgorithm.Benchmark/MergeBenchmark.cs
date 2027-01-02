namespace SortAlgorithm.Benchmark;

[MemoryDiagnoser]
[RankColumn]
public class MergeBenchmark
{
    [Params(256, 1024, 4096, 8192)]
    public int Size { get; set; }

    [Params(DataPattern.Random, DataPattern.SingleElementMoved, DataPattern.Sorted, DataPattern.Reversed, DataPattern.PipeOrgan, DataPattern.ManyDuplicates)]
    public DataPattern Pattern { get; set; }

    private SortBuffers<int> _buffers = default!;

    // Each invocation sorts its own pre-copied buffer, so the copy is not timed (see SortBuffers<T>).
    [GlobalSetup]
    public void Setup()
    {
        _buffers = new SortBuffers<int>(seed => BenchmarkData.GenerateIntArray(Size, Pattern, seed));
    }

    [IterationSetup]
    public void IterationSetup() => _buffers.Reset();

    [Benchmark(Baseline = true)]
    public void MergeSort()
    {
        SortAlgorithm.Algorithms.MergeSort.Sort(_buffers.Next().AsSpan());
    }

    [Benchmark]
    public void PingpongMergeSort()
    {
        SortAlgorithm.Algorithms.PingpongMergeSort.Sort(_buffers.Next().AsSpan());
    }

    [Benchmark]
    public void BottomupMergeSort()
    {
        SortAlgorithm.Algorithms.BottomupMergeSort.Sort(_buffers.Next().AsSpan());
    }

    [Benchmark]
    public void StdStableSort()
    {
        SortAlgorithm.Algorithms.StdStableSort.Sort(_buffers.Next().AsSpan());
    }

    [Benchmark]
    public void RotateMergeSort()
    {
        SortAlgorithm.Algorithms.RotateMergeSort.Sort(_buffers.Next().AsSpan());
    }

    [Benchmark]
    public void RotateMergeSortRecursive()
    {
        SortAlgorithm.Algorithms.RotateMergeSortRecursive.Sort(_buffers.Next().AsSpan());
    }

    [Benchmark]
    public void SymMergeSort()
    {
        SortAlgorithm.Algorithms.SymMergeSort.Sort(_buffers.Next().AsSpan());
    }

    [Benchmark]
    public void WeaveMergeSort()
    {
        SortAlgorithm.Algorithms.WeaveMergeSort.Sort(_buffers.Next().AsSpan());
    }

    [Benchmark]
    public void BlockMergeSort()
    {
        SortAlgorithm.Algorithms.BlockMergeSort.Sort(_buffers.Next().AsSpan());
    }

    [Benchmark]
    public void NaturalMergeSort()
    {
        SortAlgorithm.Algorithms.NaturalMergeSort.Sort(_buffers.Next().AsSpan());
    }

    [Benchmark]
    public void PatienceSort()
    {
        SortAlgorithm.Algorithms.PatienceSort.Sort(_buffers.Next().AsSpan());
    }

    [Benchmark]
    public void DropMergeSort()
    {
        SortAlgorithm.Algorithms.DropMergeSort.Sort(_buffers.Next().AsSpan());
    }

    [Benchmark]
    public void TimSort()
    {
        SortAlgorithm.Algorithms.TimSort.Sort(_buffers.Next().AsSpan());
    }

    [Benchmark]
    public void PowerSort()
    {
        SortAlgorithm.Algorithms.PowerSort.Sort(_buffers.Next().AsSpan());
    }

    [Benchmark]
    public void ShiftSort()
    {
        SortAlgorithm.Algorithms.ShiftSort.Sort(_buffers.Next().AsSpan());
    }

    [Benchmark]
    public void SpinSort()
    {
        SortAlgorithm.Algorithms.SpinSort.Sort(_buffers.Next().AsSpan());
    }

    [Benchmark]
    public void Glidesort()
    {
        SortAlgorithm.Algorithms.Glidesort.Sort(_buffers.Next().AsSpan());
    }

    [Benchmark]
    public void Driftsort()
    {
        SortAlgorithm.Algorithms.Driftsort.Sort(_buffers.Next().AsSpan());
    }

    [Benchmark]
    public void FlatStableSort()
    {
        SortAlgorithm.Algorithms.FlatStableSort.Sort(_buffers.Next().AsSpan());
    }

    [Benchmark]
    public void QuadSort()
    {
        SortAlgorithm.Algorithms.QuadSort.Sort(_buffers.Next().AsSpan());
    }

    [Benchmark]
    public void SimdMergeSort()
    {
        SortAlgorithm.Algorithms.SimdMergeSort.Sort(_buffers.Next().AsSpan());
    }

    // Same call in every benchmark class: a shared reference for comparing results across classes.
    [Benchmark]
    public void DotnetSort()
    {
        _buffers.Next().AsSpan().Sort();
    }
}

/// <summary>
/// Merge sorts whose average or worst case is O(n²), kept to small sizes so the run stays short.
/// Strand sort merges one extracted strand at a time; reverse-sorted input yields n strands.
/// </summary>
[MemoryDiagnoser]
[RankColumn]
public class MergeSlowBenchmark
{
    [Params(256, 1024, 4096)]
    public int Size { get; set; }

    [Params(DataPattern.Random, DataPattern.SingleElementMoved, DataPattern.Sorted, DataPattern.Reversed, DataPattern.PipeOrgan, DataPattern.ManyDuplicates)]
    public DataPattern Pattern { get; set; }

    private SortBuffers<int> _buffers = default!;

    // Each invocation sorts its own pre-copied buffer, so the copy is not timed (see SortBuffers<T>).
    [GlobalSetup]
    public void Setup()
    {
        _buffers = new SortBuffers<int>(seed => BenchmarkData.GenerateIntArray(Size, Pattern, seed));
    }

    [IterationSetup]
    public void IterationSetup() => _buffers.Reset();

    [Benchmark(Baseline = true)]
    public void StrandSort()
    {
        SortAlgorithm.Algorithms.StrandSort.Sort(_buffers.Next().AsSpan());
    }

    // Same call in every benchmark class: a shared reference for comparing results across classes.
    [Benchmark]
    public void DotnetSort()
    {
        _buffers.Next().AsSpan().Sort();
    }
}
