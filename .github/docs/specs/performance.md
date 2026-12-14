# Performance Specification

This document states the performance guarantees of SortAlgorithm and the evidence that each kind of performance claim needs. The [README](../../../README.md#benchmark) and the benchmark site publish the benchmark results; [benchmark_results.md](benchmark_results.md) defines what they show.

## Unobserved Sorting And `NullContext`

The ordinary overloads sort with `NullContext`, a value type. With `NullContext`, no observation callback runs and no counter changes. `NullContext` does not guarantee the same code size or instruction layout on every .NET or JIT version. Check a claim about generated code against the disassembly of the closed `NullContext` instantiation, not against the source.

This guarantee depends on closed-generic specialization. For this reason, `TContext` and `TComparer` stay generic through `SortSpan<T, TComparer, TContext>` and every helper below it.

- The JIT compiles a separate instantiation for the value type `NullContext`. In that instantiation, `typeof(TContext) != typeof(NullContext)` is a constant `false`. Dead-code elimination then removes the callback, its arguments, and the counter work.
- A concrete `TComparer` lets the JIT specialize a value-type comparer and call it without boxing or interface dispatch.
- If a hot helper takes `ISortContext` or `IComparer<T>` instead, interface dispatch returns and both benefits are lost.

[architecture.md](architecture.md) records the design decision.

## Statistics Ownership And Counting

A `StatisticsContext` has one owner during a sort. Sorting is synchronous, so the counters use plain increments, not `Interlocked`. With one owner, atomic updates add cost and no correctness. Do not share one instance between sorts that run at the same time. An algorithm that adds internal parallelism must not reuse the caller's context silently.

Swaps and range copies update the aggregate counters directly. They do not replay per-element callbacks. One logical swap counts 1 swap, 2 reads, and 2 writes. A range copy of n elements counts n reads and n writes. A change to the counter implementation must keep these values.

## Natural-Order Primitive Fast Path

Under natural ordering, `SortSpan` compares 13 primitive types directly: `byte`, `sbyte`, `ushort`, `short`, `uint`, `int`, `ulong`, `long`, `nuint`, `nint`, `float`, `double`, and `Half`. It uses this path only when the comparer is the internal natural comparer of the library. It never bypasses a caller's comparer, because a `typeof(T)` test alone also matches a reverse or domain-specific order.

The direct comparison must return the same result as the comparer. For `float`, `double`, and `Half`:

- NaN sorts before every number.
- Two NaNs compare equal.
- Negative zero and positive zero compare equal.

Relational operators alone do not give this order.

## Allocation And Memory Contract

- Hot loops that process elements do not allocate on the heap per element.
- A bufferless algorithm stays bufferless. It can use only bounded stack or call metadata that the algorithm documents.
- An algorithm that needs generic auxiliary storage normally rents it from `ArrayPool<T>`. Pool misses and pool internals can allocate, so this is not a zero-allocation guarantee.
- When an algorithm returns a rented array that holds references, it clears the array if keeping the references would be unsafe.
- Module-level `SkipLocalsInit` makes explicit initialization a correctness requirement. A histogram buffer that increments existing values has the highest risk. Clear it before use.
- `stackalloc` cannot allocate a generic `T` in general, because `T` can contain references. Metadata buffers and generic element buffers therefore use different storage.

An allocation claim names the algorithm, overload, element type, input size and pattern, runtime, and benchmark configuration.

## Required Evidence

| Claim | Required evidence |
|---|---|
| Faster/slower or crossover point | BenchmarkDotNet across relevant sizes and patterns |
| Allocation reduction | `MemoryDiagnoser` allocated-byte results |
| Callback or generic branch removed | Disassembly of the closed `NullContext` specialization |
| `setcc`, `cmov`, bounds-check removal, unroll, instruction selection | `DisassemblyDiagnoser` output for the relevant hot method |
| Algorithmic complexity or stability | Implementation reasoning and focused tests. A microbenchmark is not enough. |

## Vector Code

The library uses vector instructions only in these two forms:

- **A class of its own.** Vector code gets its own class in two cases. In the first case, the algorithm has a vectorized definition, as `SimdQuickSort` does. In the second case, the vector form changes which reads and comparisons a scalar algorithm makes. The vector code then goes in a `*Simd` class next to the scalar class, and the scalar class stays scalar. The vector class runs the same vector code with or without an observer. It reports lane operations as [observation.md](observation.md) specifies. Its observed counts can therefore depend on the vector width that the machine accelerates.
- **A kernel inside an existing class.** A vector kernel can do one step of a scalar algorithm only when all of these conditions are true:
  - No observer watches the sort (the context is `NullContext`).
  - The key is a primitive type in its natural order.
  - The hardware supports the instructions.

  The kernel must produce the same order as the scalar step. An observed sort always runs the scalar step, so its events describe what the unobserved sort did.

Every vector path checks `IsHardwareAccelerated` or the `IsSupported` property of the instruction set. When the check fails, a non-vector path produces the same result. Use x86-specific intrinsics only behind such a check.

## NetWasm

SortVivo compiles the library sources with the NetWasm SDK, which defines `NETWASM`. NetWasm removes less abstraction than RyuJIT, so a form that costs nothing in RyuJIT can dominate a sort there. The rules below are for code on the unobserved path. Each is neutral in RyuJIT unless it says otherwise.

- **Pass `SortSpan` by `in` to a helper that is inlined into a loop.** By value, NetWasm copies the structure at every call, also after it inlines the helper. A helper that measures slower in RyuJIT keeps the by-value parameter. In Quadsort only the head and tail steps and `BranchlessSwap` take the span by `in`.
- **Do not take the address of a local on a hot path.** NetWasm keeps that local in memory. Use `Unsafe.BitCast` to reinterpret a value. `BooleanBits.ToByte` turns a `bool` into 0 or 1; it keeps the by-address form for RyuJIT, where the other form made Quadsort slower.
- **Give a vector operation constant lane permutations and masks.** WebAssembly permutes lanes by a constant in one instruction and computes a permutation that is not constant. Where `PackedSimd` is supported, exchanging halves and shifting 64-bit lanes are faster still, because a constant permutation loads its indices.
- **Compute a vector network on locals.** A stage inside a vector takes and returns the vector by value, and a network writes its results through `ref` or `out` once, at its end. NetWasm keeps a vector passed by reference in memory through every stage.
- **Leave a loop through its condition or through one kind of exit.** NetWasm compiles some loops that break from several places, or that leave nested loops with `goto`, into a dispatch loop over state numbers.
- **Access an element without a null check.** Since 0.16, NetWasm checks a reference for null at every read and write. Under `NETWASM`, `SortSpan.Read` and `SortSpan.Write` use unaligned accesses, which have no check. The comparisons that hand their elements back do not: the unaligned read made NetWasm hold those elements in memory.
- **Test the comparer by its type, not by its value.** `_comparer is IComparableComparer` makes NetWasm copy the comparer to a stack frame of its own, and in a loop it entered and left that frame at every comparison. Under `NETWASM`, `SortSpan` tests the types of the element and of the comparer (`IsNaturalPrimitive`). Only primitive types use the result, so it means the same. The number comparer of the distribution sorts orders integers the same way and counts too; without it their code grew and Counting sort became slower. Over 104 sorts of 1,024 random elements this took 0.95 times the time in the geometric mean: Heapsort 0.56, Bitonic sort 0.60, Quadsort 0.76, Insertion sort about 0.25 in all.
- **Do not pass the comparer by value to a helper that runs per element.** NetWasm copies the argument at every call, also when the helper is inlined and only asks for the comparer's type. A helper outside `SortSpan` takes the span by `in` and, under `NETWASM`, reads `IsNaturalPrimitive`. `BranchlessComparator` and the two selections of Ipnsort (`MinMaxLocal`, `MergeSelect`) do so. Standard .NET builds keep the `is` test there.
- **Keep a large core a call when it measures faster.** NetWasm inlines what RyuJIT is told to inline. `CircleSortCore`, `SmoothSort.Trinkle`, `StdSort.InsertionSortUnguarded`, `BinaryTreeSort.CreateNode`, and the pivot choice of `DestswapStableQuickSort` stay calls under `NETWASM` (4 to 17% faster).
- **Compare the 32- and 64-bit integers without `CompareTo`.** In NetWasm 0.17 the IL of `int.CompareTo(int)` returns -1, 1, and 0 from two branches, and NetWasm leaves it a call at many more sites than 0.16 did, also on the unobserved path. Each call also keeps the compared value in memory. Under `NETWASM`, the unobserved `Compare` overloads of `SortSpan` compute the same -1, 0, or 1 for `int`, `uint`, `long`, and `ulong` in their natural order. Other types and comparers keep the comparer: the 8- and 16-bit types return a difference, and the floating-point types order NaN. Fun-Sort, whose binary search compares at every step, took twice the time under 0.17 without this.
- **Keep an observed operation a call.** A call on the context is expanded into every context type at each call site. Under `NETWASM`, the reporting helpers of `SortSpan` are therefore not inlined, so their code exists once. This makes the engine smaller and leaves the unobserved path unchanged. Standard .NET builds inline them or keep the compiler's heuristics.

`NETWASM` changes only inlining hints and the form of a conversion, of an element access, or of an integer comparison. It does not change comparison results, callback order, buffer identities, or bounds checks. A precompiled standard .NET assembly does not get these forms. Do not define `NETWASM` for the standard .NET browser runtime to force them. Check these rules again after a NetWasm or .NET upgrade.

Lessons learned:

- Replacing `_comparer is IComparableComparer` with `default(TComparer) is IComparableComparer` looks equivalent and is not: RyuJIT then chose other branch forms, and Ternary heapsort and Natural merge sort became much slower. NetWasm gained nothing from it.
- `NetWasmManagedInliningHints=IgnoreAggressive` was the faster setting with NetWasm 0.14. With 0.16 it leaves one-line accessors of `SortSpan` as calls, and `Auto` is the faster setting.
- An optimization for NetWasm must not add a level of inlining to `SortSpan` in RyuJIT. A shared `Load` helper made the 128-bit path of `BitonicSortAnyLengthSimd` much slower natively, because other helpers no longer fitted the inlining budget. Writing the networks of `SimdMergeSort` out in the merges did the same to its 512-bit path. Measure every vector width.
- The counters of the radix sorts keep the null check that NetWasm 0.16 adds to a span of `stackalloc` memory. Unaligned counters were slower than the check, and pointers would remove the bounds check from the native build too. American flag, Radsort, MSD radix, Bucket, and Spreadsort are therefore still slower than with 0.14. Check again after a NetWasm upgrade.
- A change to how a step is carried out is checked by comparing the whole operation stream with the previous source: every public sort, several key types and comparers, and each vector width.
- With the x86-only tiers removed, the remaining gap of Driftsort to native was its partition helper, not the missing AVX-512 tier.
- Under RyuJIT, the order of two conditions that both fold can still matter. Testing the element type before the comparer in `IsElementGreaterThanWithNaNState` made `PDQSort` of 64 doubles take twice the time natively. The type test of the comparer is therefore under `NETWASM` only.
- Merge sort, Ping-pong merge sort, Bottom-up merge sort, and Natural merge sort became 5 to 10% slower under NetWasm with that test. Real copies of the spans, `in` parameters, and a merge that stays a call did not bring it back.
- The test suite also passes with `NETWASM` defined for a native build, which runs the NetWasm forms of `SortSpan` on every type and comparer.
- With K ≤ 4, `SimdMergeSort` computes the choice of the next unit with masks instead of a branch. Under NetWasm random keys of 1,024 to 16,384 elements then took 0.80 to 0.94 times the time in all runs but one (natively at 128 bits 0.62 to 0.91), and keys in order, which the branch predictor had learned, up to 1.4 times, most with one element moved. The masked choice is kept: it makes the same comparisons, and a merge network does not adapt to order, so the speed of ordered input came from the predictor and not from the algorithm.
- Compare two versions of a sort inside one engine and one page, alternating them round by round. The same source of `SimdMergeSort` took from 284 to 495 µs for 16,384 random keys in different builds of the engine, and the ratio between two versions in one build still moved by about 10% from run to run.
- The paper's two-register form of the stages inside the vectors of `SimdMergeSort` (Chhugani et al., Figure 3) was tried for four lanes and two, with lower halves joined by `Vector128.Create(v.GetLower(), w.GetLower())` and even lanes by `Vector128.Narrow` of the 64-bit lanes. NetWasm emits each of these as one permutation of two vectors, and the network alone took 0.6 times the time. The sort did not become faster in NetWasm, and natively with SSE alone it became 1.3 to 4.5 times slower. The single-vector form is kept.
- A race that sorts one input repeatedly lets the branch predictor learn it. Branchy sorts then rank above branchless ones that beat them on fresh inputs. `SortBuffers` gives every invocation its own seed for this reason.
- `WithPreparedKey` takes its loop by reference, so NetWasm keeps the loop structure in memory. In Quicksort it also entered and left a frame for the loop at every partition, and the loop moved its cursors in its fields, so every scan step loaded and stored them: 1,024 random keys took about twice the time of Heapsort under NetWasm and 1.5 times natively. Moving the cursors to locals inside the loop gained about a tenth; the frames at every partition stayed. Quicksort now partitions in a static helper on locals and goes through `WithPreparedKey` only for the floating-point keys it prepares. Under NetWasm it took 0.70 to 0.79 times the time for 64 to 16,384 random keys, natively 0.95 to 0.97, and the observed operations are unchanged.
- Binary insertion sort, Sample sort, and Cycle sort passed their loops the same way, and now take the same form. Under NetWasm each call had written the loop and a copy of the `SortSpan` to memory, and Binary insertion sort's search had also loaded and stored its bounds at every step. Binary insertion sort took 0.53 to 0.82 times the time for 16 to 1,024 random keys, and Timsort, which extends its runs with it, 0.76 to 0.90 for 64 to 16,384. Sample sort, whose loop already copied its cursors to locals, took 0.86 to 0.98 for 64 to 16,384. Cycle sort, which calls its loop once per placement for a linear count, took 0.89 to 0.97 for 64 to 1,024 in three of four runs; one run measured 1.01 at 256. Natively the four took 0.94 to 1.03 times the time, and the observed operations are unchanged. Passing the `SortSpan` to Cycle sort's count by value instead of by `in` was not faster under NetWasm.
- On a machine running other work, BenchmarkDotNet, which measures one version after the other, put the ratio of the two Cycle sorts above between 0.80 and 1.42 for the same 64 keys; pinning the job to one logical processor did not help. Alternating the versions round by round in one process and taking the median kept every ratio within 0.94 to 1.03.
- `BranchlessComparator` asked `UseVectorSelect(s.Comparer)` at every comparator. Under NetWasm the type test alone gained nothing there (1.00), because the comparer was still an argument. With the span passed by `in` as well, the three `*Branchless` networks took 0.79 to 0.96 times the time for 64 to 16,384 random keys in 43 of 45 measurements (median 0.88; the other two measured 0.64 and 1.04). Ipnsort, whose `MinMaxLocal` and `MergeSelect` got the same test, took 0.79 to 0.95 (median 0.88), with the largest gain at 64 and 100 keys. Sorts that were not changed measured 0.93 to 1.13 in the same pages. `BitonicSortAnyLengthSimd` uses the comparator only for the elements that do not fill a vector and stayed inside that range (0.94 to 1.07, also at 100 to 10,000 keys). Natively the machine code of these sorts is identical before and after for six key types. Only an unobserved sort reaches these helpers, so the observed operations are unchanged.
- The same test was tried and not kept in Driftsort's `MergeSelect` and in StdSort's `UseBranchlessSort`. Driftsort showed no difference. StdSort became slower under NetWasm in 14 of 15 measurements, up to 1.12 times the time; the cause is not known. A gain at one site does not predict the next, so measure each site.
- Random keys hide what NetWasm costs. For 1,024 random keys the introsort that .NET's `Span<int>.Sort` runs took the same time under NetWasm as natively (0.99 times), because branch mispredictions bound it. Code that its instruction count bounds took more: the branchless Bitonic sort 1.65 times the native time before the change above, BlockQuickSort 1.71, and that introsort 1.20 on keys in order. One comparator of a branchless network is 13 instructions natively. In V8's code for NetWasm's output it was about 31 with the comparer passed by value and is about 20 without. A branchless sort therefore ranks lower against that introsort under NetWasm than natively, and the comparer test above removes only a part of the difference.
- A heapsort that chooses the larger child without a branch beats a plain Quicksort while the array fits in the cache, and the cause is branch misprediction, not a defect in either. Natively, for 1,024 random keys with a fresh input on every sort, `QuickSort` took 27.6 ns per element and that heapsort 21.6; with one input repeated, which the predictor learns, they took 7.5 and 17.7. Quicksort overtook it between 65,536 and 262,144 keys on a processor with 1 MB of second-level cache per core. The same heapsort with a branch on the child comparison took 30.2, and the form that exchanges at every level 41.5.
- `HeapSort` is therefore the exchange form, as `QuickSort` is the plain Quicksort, and the branch-free form is `HeapSortBranchless` (2026-12-05). Before that date `HeapSort` named the branch-free form and `HeapSortNonOptimized` the exchange form. The hybrid sorts keep the branch-free form as their fallback, so their operations did not change. `MinHeapSort` is `HeapSort` with the order turned around, so it became the exchange form on the same date; there is no branch-free min-heap sort. `BottomupHeapSort` and `TernaryHeapSort` hold the sifted value aside, and the first of them chooses the child without a branch, so they are not variations on `HeapSort`'s code.
- Under NetWasm the branch on the child comparison costs nothing: `if (greater) child++` is emitted as a `select`. For 1,024 random keys the heapsort with that branch took 21.2 ns per element, and the one that adds the comparison result to the index (`child + (greater ? 1 : 0)`) 24.3. The form that is branch-free natively is the slower one there.

## Non-goals

- Identical machine code across .NET versions, JIT modes, architectures, or NativeAOT
- A zero-allocation promise for every algorithm and context
- A `StatisticsContext` that is safe for concurrent shared mutation
- Removal of Debug bounds checks
- Bypassing a caller's comparer
- Replacing a BCL primitive only because a lower-level API exists
- Branchless execution where the branch predictor is faster
