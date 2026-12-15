using System.Runtime.CompilerServices;

using SortAlgorithm.Contexts;

namespace SortAlgorithm.Algorithms;

/// <summary>
/// The comparator network of ttsort's 128-bit NEON backend for 32-bit integers (src/ttsort_neon.c, src/ttsort_vpm.inc and
/// src/ttsort_merge.inc, v0.1.0), written once against <see cref="ITTSortLanes{T, TComparer, TContext, TVec}"/>. Each method carries the
/// name of the ttsort function it follows. Where ttsort sorts descending by complementing 32-bit integers before and after an ascending
/// network, this code exchanges each comparator's outputs instead, which runs the same comparators for every element type.
/// </summary>
internal static class TTSortNetwork<T, TComparer, TContext, TLanes, TVec>
    where TComparer : IComparer<T>
    where TContext : ISortContext
    where TLanes : struct, ITTSortLanes<T, TComparer, TContext, TVec>
{
    // ---------------------------------------------------------------------------------------------------------------------------------
    // Lane helpers
    // ---------------------------------------------------------------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static TVec L(in TTSortMemory<T, TComparer, TContext> m, int i) => TLanes.Load(m, i);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void St(in TTSortMemory<T, TComparer, TContext> m, int i, TVec v) => TLanes.Store(m, i, v);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void MM(in TTSortMemory<T, TComparer, TContext> m, ref TVec a, ref TVec b) => TLanes.MinMax(m, ref a, ref b);

    /// <summary>The comparators of <see cref="MM"/>, with the outputs exchanged when <paramref name="down"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void MMd(in TTSortMemory<T, TComparer, TContext> m, ref TVec a, ref TVec b, bool down)
    {
        if (down) TLanes.MinMax(m, ref b, ref a);
        else TLanes.MinMax(m, ref a, ref b);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)] static TVec Rev64(TVec v) => TLanes.Pick(v, v, 1, 0, 3, 2);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] static TVec Rev4(TVec v) => TLanes.Pick(v, v, 3, 2, 1, 0);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] static TVec Ext1(TVec a, TVec b) => TLanes.Pick(a, b, 1, 2, 3, 4);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] static TVec Ext2(TVec a, TVec b) => TLanes.Pick(a, b, 2, 3, 4, 5);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] static TVec Ext3(TVec a, TVec b) => TLanes.Pick(a, b, 3, 4, 5, 6);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] static TVec Trn1(TVec a, TVec b) => TLanes.Pick(a, b, 0, 4, 2, 6);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] static TVec Trn2(TVec a, TVec b) => TLanes.Pick(a, b, 1, 5, 3, 7);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] static TVec Zip1(TVec a, TVec b) => TLanes.Pick(a, b, 0, 4, 1, 5);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] static TVec Zip2(TVec a, TVec b) => TLanes.Pick(a, b, 2, 6, 3, 7);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] static TVec Zip1x64(TVec a, TVec b) => TLanes.Pick(a, b, 0, 1, 4, 5);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] static TVec Zip2x64(TVec a, TVec b) => TLanes.Pick(a, b, 2, 3, 6, 7);

    /// <summary><paramref name="dst"/> with lane <paramref name="dstLane"/> replaced by lane <paramref name="srcLane"/> of <paramref name="src"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static TVec SetLane(TVec src, int srcLane, TVec dst, int dstLane)
        => TLanes.Pick(dst, src,
            dstLane == 0 ? 4 + srcLane : 0,
            dstLane == 1 ? 4 + srcLane : 1,
            dstLane == 2 ? 4 + srcLane : 2,
            dstLane == 3 ? 4 + srcLane : 3);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void Transpose4(ref TVec r0, ref TVec r1, ref TVec r2, ref TVec r3)
    {
        var t0 = Trn1(r0, r1);
        var t1 = Trn2(r0, r1);
        var t2 = Trn1(r2, r3);
        var t3 = Trn2(r2, r3);
        r0 = Zip1x64(t0, t2);
        r1 = Zip1x64(t1, t3);
        r2 = Zip2x64(t0, t2);
        r3 = Zip2x64(t1, t3);
    }

    /// <summary>ttn32_V_4_reg.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static TVec V4Reg(in TTSortMemory<T, TComparer, TContext> m, TVec v) => TLanes.Adjacent(m, TLanes.Halves(m, v));

    /// <summary>ttn32_sort_4_reg.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static TVec Sort4Reg(in TTSortMemory<T, TComparer, TContext> m, TVec v) => V4Reg(m, TLanes.AdjacentOpposite(m, v));

    /// <summary>ttn32_r1.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void R1(in TTSortMemory<T, TComparer, TContext> m, ref TVec vk, ref TVec vm)
    {
        var lo = vk;
        var hi = Rev64(vm);
        MM(m, ref lo, ref hi);
        vk = Trn1(lo, Rev64(hi));
        vm = Rev64(Trn1(hi, Rev64(lo)));
    }

    /// <summary>ttn32_r2.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void R2(in TTSortMemory<T, TComparer, TContext> m, ref TVec vk, ref TVec vm)
    {
        var lo = vk;
        var hi = Rev4(vm);
        MM(m, ref lo, ref hi);
        var nk = TLanes.Pick(lo, hi, 0, 1, 6, 7);
        var nm = Rev4(TLanes.Pick(hi, lo, 0, 1, 6, 7));
        vk = TLanes.Adjacent(m, nk);
        vm = TLanes.Adjacent(m, nm);
    }

    /// <summary>TTN32_V_FINISH_PAIR.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void FinishPair(in TTSortMemory<T, TComparer, TContext> m, ref TVec a, ref TVec b, bool down)
    {
        var t0 = Zip1x64(a, b);
        var t1 = Zip2x64(a, b);
        MMd(m, ref t0, ref t1, down);
        var u0 = Trn1(t0, t1);
        var u1 = Trn2(t0, t1);
        MMd(m, ref u0, ref u1, down);
        a = Zip1(u0, u1);
        b = Zip2(u0, u1);
    }

    /// <summary>ttn32_load_tail: the lanes base + k below n, padding in the others.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static TVec LoadTail(in TTSortMemory<T, TComparer, TContext> m, int x, int b, int n)
        => TLanes.LoadPrefix(m, x + b, Math.Clamp(n - b, 0, 4));

    /// <summary>ttn32_store_tail: writes the lanes base + k below n.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void StoreTail(in TTSortMemory<T, TComparer, TContext> m, int x, int b, int n, TVec v)
        => TLanes.StorePrefix(m, x + b, Math.Clamp(n - b, 0, 4), v);

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Entry (ttsort_neon_int32)
    // ---------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// ttsort_neon_int32: sorts the <paramref name="n"/> elements of <paramref name="m"/> from <paramref name="x"/> ascending.
    /// <paramref name="tmp"/> holds at least min(4096, the power of two ≥ n) elements when n ≥ 256, and <paramref name="pad"/> 1024 when n ≥ 193.
    /// </summary>
    public static void Sort(in TTSortMemory<T, TComparer, TContext> m, int x, int n,
        in TTSortMemory<T, TComparer, TContext> tmp, in TTSortMemory<T, TComparer, TContext> pad)
    {
        if (n <= 1) return;
        if ((n & (n - 1)) == 0)
        {
            switch (n)
            {
                case 2: SortSmall(m, x, 2); return;
                case 4: St(m, x, Sort4Reg(m, L(m, x))); return;
                case 8: Sort8(m, x, false); return;
                case 16: Sort16(m, x, false); return;
                case 32: Sort32(m, x, false); return;
                case 64: Sort64(m, x, false); return;
                default: SortPow2(m, x, n, false, tmp); return;
            }
        }
        if (n <= 7) { SortSmall(m, x, n); return; }
        if (n < 16) { Sort8To16(m, x, n); return; }
        if (n < 32) { Sort16To32(m, x, n); return; }
        if (n >= 48 && n < 64) { Sort32To64(m, x, n); return; }
        if (n >= 193 && n < 256) { SortPad(m, x, n, 256, tmp, pad); return; }
        if (n >= 385 && n < 512) { SortPad(m, x, n, 512, tmp, pad); return; }
        if (n >= 769 && n < 1024) { SortPad(m, x, n, 1024, tmp, pad); return; }

        var q = 32;
        while (q < n - q) q <<= 1;
        if (n == q + (q >> 1))
        {
            Sort3Q2(m, x, q, tmp);
            return;
        }
        if (n >= 512 && n <= q + (q >> 1) + (q >> 2))
        {
            var mid = (q >> 1) + (q >> 2);
            var r = q >> 3;
            SortPow2(m, x, 4 * r, false, tmp);
            SortPow2(m, x + 4 * r, 2 * r, true, tmp);
            ThreeStage6Down(m, x, r);
            for (var i = 0; i < 6; i++) VPow2(m, x + i * r, r, true);
            Sort(m, x + mid, n - mid, tmp, pad);
        }
        else
        {
            SortPow2(m, x, q, true, tmp);
            Sort(m, x + q, n - q, tmp, pad);
        }
        VSort(m, x, q, n);
        return;
    }

    /// <summary>TTSORT_DEF_SMALL (ttsort_sort_small32): the optimal networks for n ≤ 7.</summary>
    static void SortSmall(in TTSortMemory<T, TComparer, TContext> m, int x, int n)
    {
        var s = m.S;
        switch (n)
        {
            case <= 1:
                return;
            case 2:
                C(s, x, 0, 1);
                return;
            case 3:
                C(s, x, 1, 2); C(s, x, 0, 2); C(s, x, 0, 1);
                return;
            case 4:
                C(s, x, 0, 1); C(s, x, 2, 3);
                C(s, x, 0, 2); C(s, x, 1, 3); C(s, x, 1, 2);
                return;
            case 5:
                C(s, x, 0, 1); C(s, x, 3, 4); C(s, x, 2, 4);
                C(s, x, 2, 3); C(s, x, 1, 4); C(s, x, 0, 3);
                C(s, x, 0, 2); C(s, x, 1, 3); C(s, x, 1, 2);
                return;
            case 6:
                C(s, x, 1, 2); C(s, x, 4, 5); C(s, x, 0, 2);
                C(s, x, 3, 5); C(s, x, 0, 1); C(s, x, 3, 4);
                C(s, x, 2, 5); C(s, x, 0, 3); C(s, x, 1, 4);
                C(s, x, 2, 4); C(s, x, 1, 3); C(s, x, 2, 3);
                return;
            default:
                C(s, x, 1, 2); C(s, x, 3, 4); C(s, x, 5, 6);
                C(s, x, 0, 2); C(s, x, 3, 5); C(s, x, 4, 6);
                C(s, x, 0, 1); C(s, x, 4, 5); C(s, x, 2, 6);
                C(s, x, 0, 4); C(s, x, 1, 5); C(s, x, 0, 3);
                C(s, x, 2, 5); C(s, x, 1, 3); C(s, x, 2, 4);
                C(s, x, 2, 3);
                return;
        }
    }

    /// <summary>ttsort_ct_minmax32 on two elements: the minimum to <paramref name="a"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void C(in SortSpan<T, TComparer, TContext> s, int x, int a, int b) => BranchlessComparator.Ascending(s, x + a, x + b);

    // ---------------------------------------------------------------------------------------------------------------------------------
    // In-register sorts (ttn32_sort_8 … ttn32_sort_32to64)
    // ---------------------------------------------------------------------------------------------------------------------------------

    /// <summary>ttn32_sort_8.</summary>
    static void Sort8(in TTSortMemory<T, TComparer, TContext> m, int x, bool down)
    {
        var v0 = L(m, x);
        var v1 = L(m, x + 4);
        MM(m, ref v0, ref v1);
        R1(m, ref v0, ref v1); MM(m, ref v0, ref v1);
        R2(m, ref v0, ref v1); MM(m, ref v0, ref v1);
        var o0 = Zip1(v0, v1);
        var o1 = Zip2(v0, v1);
        if (!down) { St(m, x, o0); St(m, x + 4, o1); }
        else { St(m, x, Rev4(o1)); St(m, x + 4, Rev4(o0)); }
    }

    /// <summary>The network of ttn32_sort_16 and ttn32_sort_8to16 on four vectors.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void Sort16Core(in TTSortMemory<T, TComparer, TContext> m, ref TVec v0, ref TVec v1, ref TVec v2, ref TVec v3, bool down)
    {
        MMd(m, ref v0, ref v1, down); MMd(m, ref v2, ref v3, down); MMd(m, ref v0, ref v2, down); MMd(m, ref v1, ref v3, down); MMd(m, ref v1, ref v2, down);
        v2 = Rev64(v2); v3 = Rev64(v3);
        MMd(m, ref v1, ref v2, down); MMd(m, ref v0, ref v3, down);
        v0 = Rev64(v0); v3 = Rev64(v3);
        MMd(m, ref v1, ref v0, down); MMd(m, ref v2, ref v3, down);
        var a0 = Trn1(v1, v0); var a1 = Trn2(v1, v0);
        var a2 = Trn1(v2, v3); var a3 = Trn2(v2, v3);
        MMd(m, ref a0, ref a1, down); MMd(m, ref a2, ref a3, down);
        a3 = Rev4(a3); a1 = Rev4(a1);
        MMd(m, ref a0, ref a3, down); MMd(m, ref a2, ref a1, down);
        MMd(m, ref a0, ref a2, down); MMd(m, ref a3, ref a1, down);
        var b0 = Trn1(a0, a2); var b1 = Trn2(a0, a2);
        var b2 = Trn1(a3, a1); var b3 = Trn2(a3, a1);
        MMd(m, ref b0, ref b1, down); MMd(m, ref b2, ref b3, down);
        var c0 = Zip1x64(b0, b1); var c1 = Zip2x64(b0, b1);
        var c2 = Zip1x64(b2, b3); var c3 = Zip2x64(b2, b3);
        MMd(m, ref c0, ref c1, down); MMd(m, ref c2, ref c3, down);
        v0 = Trn1(c0, c1); v1 = Trn2(c0, c1);
        v2 = Trn1(c2, c3); v3 = Trn2(c2, c3);
    }

    /// <summary>ttn32_sort_16.</summary>
    static void Sort16(in TTSortMemory<T, TComparer, TContext> m, int x, bool down)
    {
        var v0 = L(m, x); var v1 = L(m, x + 4); var v2 = L(m, x + 8); var v3 = L(m, x + 12);
        Sort16Core(m, ref v0, ref v1, ref v2, ref v3, down);
        St(m, x, v0); St(m, x + 4, v1); St(m, x + 8, v2); St(m, x + 12, v3);
    }

    /// <summary>ttn32_sort_8to16.</summary>
    static void Sort8To16(in TTSortMemory<T, TComparer, TContext> m, int x, int n)
    {
        var v0 = L(m, x); var v1 = L(m, x + 4);
        var v2 = LoadTail(m, x, 8, n); var v3 = LoadTail(m, x, 12, n);
        Sort16Core(m, ref v0, ref v1, ref v2, ref v3, false);
        StoreTail(m, x, 12, n, v3); StoreTail(m, x, 8, n, v2);
        St(m, x + 4, v1); St(m, x, v0);
    }

    /// <summary>The network of ttn32_sort_32 and ttn32_sort_16to32 on eight vectors, up to the last comparators.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void Sort32Core(in TTSortMemory<T, TComparer, TContext> m,
        ref TVec v0, ref TVec v1, ref TVec v2, ref TVec v3, ref TVec v4, ref TVec v5, ref TVec v6, ref TVec v7,
        out TVec eh0, out TVec od0, out TVec e1_0, out TVec od1, out TVec e1_1, out TVec od2, out TVec e1_2, out TVec od3, out TVec e1_3,
        bool down)
    {
        MMd(m, ref v0, ref v2, down); MMd(m, ref v1, ref v3, down); MMd(m, ref v4, ref v6, down); MMd(m, ref v5, ref v7, down);
        MMd(m, ref v0, ref v4, down); MMd(m, ref v1, ref v5, down); MMd(m, ref v2, ref v6, down); MMd(m, ref v3, ref v7, down);
        MMd(m, ref v0, ref v1, down); MMd(m, ref v2, ref v3, down); MMd(m, ref v4, ref v5, down); MMd(m, ref v6, ref v7, down);
        MMd(m, ref v2, ref v4, down); MMd(m, ref v3, ref v5, down); MMd(m, ref v1, ref v4, down); MMd(m, ref v3, ref v6, down);
        MMd(m, ref v1, ref v2, down); MMd(m, ref v3, ref v4, down); MMd(m, ref v5, ref v6, down);
        Transpose4(ref v0, ref v1, ref v2, ref v3);
        Transpose4(ref v4, ref v5, ref v6, ref v7);
        MMd(m, ref v0, ref v1, down); MMd(m, ref v2, ref v3, down); MMd(m, ref v0, ref v2, down); MMd(m, ref v1, ref v3, down);
        MMd(m, ref v1, ref v2, down); MMd(m, ref v4, ref v5, down); MMd(m, ref v6, ref v7, down); MMd(m, ref v4, ref v6, down);
        MMd(m, ref v5, ref v7, down); MMd(m, ref v5, ref v6, down); MMd(m, ref v2, ref v4, down); MMd(m, ref v3, ref v5, down);
        MMd(m, ref v1, ref v2, down); MMd(m, ref v3, ref v4, down); MMd(m, ref v5, ref v6, down);
        eh0 = Zip1x64(v0, v1); var oh0 = Zip2x64(v0, v1);
        var eh1 = Zip1x64(v2, v3); var oh1 = Zip2x64(v2, v3);
        var eh2 = Zip1x64(v4, v5); var oh2 = Zip2x64(v4, v5);
        var eh3 = Zip1x64(v6, v7); var oh3 = Zip2x64(v6, v7);
        MMd(m, ref oh0, ref eh1, down); MMd(m, ref oh1, ref eh2, down); MMd(m, ref oh2, ref eh3, down);
        var es0 = Ext2(eh0, eh1); MMd(m, ref oh0, ref es0, down);
        var es1 = Ext2(eh1, eh2); MMd(m, ref oh1, ref es1, down);
        var es2 = Ext2(eh2, eh3); MMd(m, ref oh2, ref es2, down);
        var es3 = Zip2x64(eh3, oh3); MMd(m, ref oh3, ref es3, down);
        var ev0 = Trn1(oh0, es0); od0 = Trn2(oh0, es0);
        var ev1 = Trn1(oh1, es1); od1 = Trn2(oh1, es1);
        var ev2 = Trn1(oh2, es2); od2 = Trn2(oh2, es2);
        var ev3 = Trn1(oh3, es3); od3 = Trn2(oh3, es3);
        od3 = SetLane(eh0, 1, od3, 3);
        var e3_0 = Ext2(ev0, ev1); MMd(m, ref od0, ref e3_0, down);
        var e3_1 = Ext2(ev1, ev2); MMd(m, ref od1, ref e3_1, down);
        var e3_2 = Ext2(ev2, ev3); MMd(m, ref od2, ref e3_2, down);
        var e3_3 = SetLane(ev3, 2, od3, 0);
        e3_3 = SetLane(ev0, 1, e3_3, 3);
        MMd(m, ref od3, ref e3_3, down);
        e1_0 = Ext3(e3_3, e3_0); MMd(m, ref od0, ref e1_0, down);
        e1_1 = Ext3(e3_0, e3_1); MMd(m, ref od1, ref e1_1, down);
        e1_2 = Ext3(e3_1, e3_2); MMd(m, ref od2, ref e1_2, down);
        e1_3 = Ext3(e3_2, e3_3);
        e1_3 = SetLane(od3, 2, e1_3, 2);
        e1_3 = SetLane(ev0, 0, e1_3, 3);
        MMd(m, ref od3, ref e1_3, down);
    }

    /// <summary>ttn32_sort_32.</summary>
    static void Sort32(in TTSortMemory<T, TComparer, TContext> m, int x, bool down)
    {
        var v0 = L(m, x); var v1 = L(m, x + 4); var v2 = L(m, x + 8); var v3 = L(m, x + 12);
        var v4 = L(m, x + 16); var v5 = L(m, x + 20); var v6 = L(m, x + 24); var v7 = L(m, x + 28);
        Sort32Core(m, ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            out var eh0, out var od0, out var e1_0, out var od1, out var e1_1, out var od2, out var e1_2, out var od3, out var e1_3, down);
        TLanes.StoreLane(m, x, eh0, 0); TLanes.StoreLane(m, x + 1, od3, 3); TLanes.StoreLane(m, x + 2, e1_3, 3);
        St(m, x + 3, Zip1(od0, e1_0)); St(m, x + 7, Zip2(od0, e1_0));
        St(m, x + 11, Zip1(od1, e1_1)); St(m, x + 15, Zip2(od1, e1_1));
        St(m, x + 19, Zip1(od2, e1_2)); St(m, x + 23, Zip2(od2, e1_2));
        St(m, x + 27, Zip1(od3, e1_3)); TLanes.StoreLane(m, x + 31, od3, 2);
    }

    /// <summary>ttn32_sort_16to32.</summary>
    static void Sort16To32(in TTSortMemory<T, TComparer, TContext> m, int x, int n)
    {
        var v0 = L(m, x); var v1 = L(m, x + 4); var v2 = L(m, x + 8); var v3 = L(m, x + 12);
        var v4 = LoadTail(m, x, 16, n); var v5 = LoadTail(m, x, 20, n);
        var v6 = LoadTail(m, x, 24, n); var v7 = LoadTail(m, x, 28, n);
        Sort32Core(m, ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7,
            out var eh0, out var od0, out var e1_0, out var od1, out var e1_1, out var od2, out var e1_2, out var od3, out var e1_3, false);
        var s0 = Zip1(od0, e1_0); var s1 = Zip2(od0, e1_0);
        var s2 = Zip1(od1, e1_1); var s3 = Zip2(od1, e1_1);
        var s4 = Zip1(od2, e1_2); var s5 = Zip2(od2, e1_2);
        var s6 = Zip1(od3, e1_3);
        var o0 = SetLane(od3, 3, eh0, 1);
        o0 = SetLane(e1_3, 3, o0, 2);
        o0 = SetLane(s0, 0, o0, 3);
        var o1 = Ext1(s0, s1);
        var o2 = Ext1(s1, s2);
        var o3 = Ext1(s2, s3);
        var o4 = Ext1(s3, s4);
        var o5 = Ext1(s4, s5);
        var o6 = Ext1(s5, s6);
        var o7 = Ext1(s6, Ext2(od3, od3));
        StoreTail(m, x, 28, n, o7);
        StoreTail(m, x, 24, n, o6);
        StoreTail(m, x, 20, n, o5);
        StoreTail(m, x, 16, n, o4);
        St(m, x + 12, o3);
        St(m, x + 8, o2);
        St(m, x + 4, o1);
        St(m, x, o0);
    }

    /// <summary>
    /// The 60 comparators on 16 vectors that ttn32_sort_64 applies to its columns and ttsort's vs16 (the 16-register version for targets
    /// with 32 vector registers) applies to whole vectors.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void Net16(in TTSortMemory<T, TComparer, TContext> m,
        ref TVec v0, ref TVec v1, ref TVec v2, ref TVec v3, ref TVec v4, ref TVec v5, ref TVec v6, ref TVec v7, ref TVec v8, ref TVec v9, ref TVec v10, ref TVec v11, ref TVec v12, ref TVec v13, ref TVec v14, ref TVec v15, bool down)
    {
        MMd(m, ref v0, ref v13, down); MMd(m, ref v1, ref v12, down); MMd(m, ref v2, ref v15, down); MMd(m, ref v3, ref v14, down);
        MMd(m, ref v4, ref v8, down); MMd(m, ref v5, ref v6, down); MMd(m, ref v7, ref v11, down); MMd(m, ref v9, ref v10, down);
        MMd(m, ref v0, ref v5, down); MMd(m, ref v1, ref v7, down); MMd(m, ref v2, ref v9, down); MMd(m, ref v3, ref v4, down);
        MMd(m, ref v6, ref v13, down); MMd(m, ref v8, ref v14, down); MMd(m, ref v10, ref v15, down); MMd(m, ref v11, ref v12, down);
        MMd(m, ref v0, ref v1, down); MMd(m, ref v2, ref v3, down); MMd(m, ref v4, ref v5, down); MMd(m, ref v6, ref v8, down);
        MMd(m, ref v7, ref v9, down); MMd(m, ref v10, ref v11, down); MMd(m, ref v12, ref v13, down); MMd(m, ref v14, ref v15, down);
        MMd(m, ref v0, ref v2, down); MMd(m, ref v1, ref v3, down); MMd(m, ref v4, ref v10, down); MMd(m, ref v5, ref v11, down);
        MMd(m, ref v6, ref v7, down); MMd(m, ref v8, ref v9, down); MMd(m, ref v12, ref v14, down); MMd(m, ref v13, ref v15, down);
        MMd(m, ref v1, ref v2, down); MMd(m, ref v3, ref v12, down); MMd(m, ref v4, ref v6, down); MMd(m, ref v5, ref v7, down);
        MMd(m, ref v8, ref v10, down); MMd(m, ref v9, ref v11, down); MMd(m, ref v13, ref v14, down); MMd(m, ref v1, ref v4, down);
        MMd(m, ref v2, ref v6, down); MMd(m, ref v5, ref v8, down); MMd(m, ref v7, ref v10, down); MMd(m, ref v9, ref v13, down);
        MMd(m, ref v11, ref v14, down); MMd(m, ref v2, ref v4, down); MMd(m, ref v3, ref v6, down); MMd(m, ref v9, ref v12, down);
        MMd(m, ref v11, ref v13, down); MMd(m, ref v3, ref v5, down); MMd(m, ref v6, ref v8, down); MMd(m, ref v7, ref v9, down);
        MMd(m, ref v10, ref v12, down); MMd(m, ref v3, ref v4, down); MMd(m, ref v5, ref v6, down); MMd(m, ref v7, ref v8, down);
        MMd(m, ref v9, ref v10, down); MMd(m, ref v11, ref v12, down); MMd(m, ref v6, ref v7, down); MMd(m, ref v8, ref v9, down);
    }

    /// <summary>The network of ttn32_sort_64 and ttn32_sort_32to64 on sixteen vectors, up to the last comparators.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void Sort64Core(in TTSortMemory<T, TComparer, TContext> m,
        ref TVec v0, ref TVec v1, ref TVec v2, ref TVec v3, ref TVec v4, ref TVec v5, ref TVec v6, ref TVec v7, ref TVec v8, ref TVec v9, ref TVec v10, ref TVec v11, ref TVec v12, ref TVec v13, ref TVec v14, ref TVec v15,
        out TVec eh0, out TVec od0, out TVec e1_0, out TVec od1, out TVec e1_1, out TVec od2, out TVec e1_2, out TVec od3, out TVec e1_3, out TVec od4, out TVec e1_4, out TVec od5, out TVec e1_5, out TVec od6, out TVec e1_6, out TVec od7, out TVec e1_7,
        bool down)
    {
        Net16(m, ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7, ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15, down);
        Transpose4(ref v0, ref v1, ref v2, ref v3);
        Transpose4(ref v4, ref v5, ref v6, ref v7);
        Transpose4(ref v8, ref v9, ref v10, ref v11);
        Transpose4(ref v12, ref v13, ref v14, ref v15);
        MMd(m, ref v0, ref v1, down); MMd(m, ref v2, ref v3, down); MMd(m, ref v0, ref v2, down); MMd(m, ref v1, ref v3, down);
        MMd(m, ref v4, ref v5, down); MMd(m, ref v6, ref v7, down); MMd(m, ref v4, ref v6, down); MMd(m, ref v5, ref v7, down);
        MMd(m, ref v8, ref v9, down); MMd(m, ref v10, ref v11, down); MMd(m, ref v8, ref v10, down); MMd(m, ref v9, ref v11, down);
        MMd(m, ref v12, ref v13, down); MMd(m, ref v14, ref v15, down); MMd(m, ref v12, ref v14, down); MMd(m, ref v13, ref v15, down);
        MMd(m, ref v9, ref v10, down); MMd(m, ref v1, ref v2, down); MMd(m, ref v13, ref v14, down); MMd(m, ref v3, ref v12, down);
        MMd(m, ref v11, ref v14, down); MMd(m, ref v7, ref v13, down); MMd(m, ref v1, ref v4, down); MMd(m, ref v2, ref v8, down);
        MMd(m, ref v5, ref v6, down); MMd(m, ref v6, ref v9, down); MMd(m, ref v2, ref v4, down); MMd(m, ref v3, ref v8, down);
        MMd(m, ref v5, ref v12, down); MMd(m, ref v7, ref v12, down); MMd(m, ref v6, ref v8, down); MMd(m, ref v8, ref v10, down);
        MMd(m, ref v3, ref v5, down); MMd(m, ref v7, ref v9, down); MMd(m, ref v11, ref v13, down); MMd(m, ref v10, ref v12, down);
        MMd(m, ref v3, ref v4, down); MMd(m, ref v5, ref v6, down); MMd(m, ref v9, ref v10, down); MMd(m, ref v11, ref v12, down);
        MMd(m, ref v7, ref v8, down);
        eh0 = Zip1x64(v0, v1); var oh0 = Zip2x64(v0, v1);
        var eh1 = Zip1x64(v2, v3); var oh1 = Zip2x64(v2, v3);
        var eh2 = Zip1x64(v4, v5); var oh2 = Zip2x64(v4, v5);
        var eh3 = Zip1x64(v6, v7); var oh3 = Zip2x64(v6, v7);
        var eh4 = Zip1x64(v8, v9); var oh4 = Zip2x64(v8, v9);
        var eh5 = Zip1x64(v10, v11); var oh5 = Zip2x64(v10, v11);
        var eh6 = Zip1x64(v12, v13); var oh6 = Zip2x64(v12, v13);
        var eh7 = Zip1x64(v14, v15); var oh7 = Zip2x64(v14, v15);
        MMd(m, ref oh0, ref eh1, down); MMd(m, ref oh1, ref eh2, down); MMd(m, ref oh2, ref eh3, down); MMd(m, ref oh3, ref eh4, down); MMd(m, ref oh4, ref eh5, down); MMd(m, ref oh5, ref eh6, down); MMd(m, ref oh6, ref eh7, down);
        var es0 = Ext2(eh0, eh1); MMd(m, ref oh0, ref es0, down);
        var es1 = Ext2(eh1, eh2); MMd(m, ref oh1, ref es1, down);
        var es2 = Ext2(eh2, eh3); MMd(m, ref oh2, ref es2, down);
        var es3 = Ext2(eh3, eh4); MMd(m, ref oh3, ref es3, down);
        var es4 = Ext2(eh4, eh5); MMd(m, ref oh4, ref es4, down);
        var es5 = Ext2(eh5, eh6); MMd(m, ref oh5, ref es5, down);
        var es6 = Ext2(eh6, eh7); MMd(m, ref oh6, ref es6, down);
        var es7 = Zip2x64(eh7, oh7); MMd(m, ref oh7, ref es7, down);
        var ev0 = Trn1(oh0, es0); od0 = Trn2(oh0, es0);
        var ev1 = Trn1(oh1, es1); od1 = Trn2(oh1, es1);
        var ev2 = Trn1(oh2, es2); od2 = Trn2(oh2, es2);
        var ev3 = Trn1(oh3, es3); od3 = Trn2(oh3, es3);
        var ev4 = Trn1(oh4, es4); od4 = Trn2(oh4, es4);
        var ev5 = Trn1(oh5, es5); od5 = Trn2(oh5, es5);
        var ev6 = Trn1(oh6, es6); od6 = Trn2(oh6, es6);
        var ev7 = Trn1(oh7, es7); od7 = Trn2(oh7, es7);
        od7 = SetLane(eh0, 1, od7, 3);
        var e3_0 = Ext2(ev0, ev1); MMd(m, ref od0, ref e3_0, down);
        var e3_1 = Ext2(ev1, ev2); MMd(m, ref od1, ref e3_1, down);
        var e3_2 = Ext2(ev2, ev3); MMd(m, ref od2, ref e3_2, down);
        var e3_3 = Ext2(ev3, ev4); MMd(m, ref od3, ref e3_3, down);
        var e3_4 = Ext2(ev4, ev5); MMd(m, ref od4, ref e3_4, down);
        var e3_5 = Ext2(ev5, ev6); MMd(m, ref od5, ref e3_5, down);
        var e3_6 = Ext2(ev6, ev7); MMd(m, ref od6, ref e3_6, down);
        var e3_7 = SetLane(ev7, 2, od7, 0);
        e3_7 = SetLane(ev0, 1, e3_7, 3);
        MMd(m, ref od7, ref e3_7, down);
        e1_0 = Ext3(e3_7, e3_0); MMd(m, ref od0, ref e1_0, down);
        e1_1 = Ext3(e3_0, e3_1); MMd(m, ref od1, ref e1_1, down);
        e1_2 = Ext3(e3_1, e3_2); MMd(m, ref od2, ref e1_2, down);
        e1_3 = Ext3(e3_2, e3_3); MMd(m, ref od3, ref e1_3, down);
        e1_4 = Ext3(e3_3, e3_4); MMd(m, ref od4, ref e1_4, down);
        e1_5 = Ext3(e3_4, e3_5); MMd(m, ref od5, ref e1_5, down);
        e1_6 = Ext3(e3_5, e3_6); MMd(m, ref od6, ref e1_6, down);
        e1_7 = Ext3(e3_6, e3_7);
        e1_7 = SetLane(od7, 2, e1_7, 2);
        e1_7 = SetLane(ev0, 0, e1_7, 3);
        MMd(m, ref od7, ref e1_7, down);
    }

    /// <summary>ttn32_sort_64.</summary>
    static void Sort64(in TTSortMemory<T, TComparer, TContext> m, int x, bool down)
    {
        var v0 = L(m, x + 0); var v1 = L(m, x + 4); var v2 = L(m, x + 8); var v3 = L(m, x + 12);
        var v4 = L(m, x + 16); var v5 = L(m, x + 20); var v6 = L(m, x + 24); var v7 = L(m, x + 28);
        var v8 = L(m, x + 32); var v9 = L(m, x + 36); var v10 = L(m, x + 40); var v11 = L(m, x + 44);
        var v12 = L(m, x + 48); var v13 = L(m, x + 52); var v14 = L(m, x + 56); var v15 = L(m, x + 60);
        Sort64Core(m, ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7, ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            out var eh0, out var od0, out var e1_0, out var od1, out var e1_1, out var od2, out var e1_2, out var od3, out var e1_3, out var od4, out var e1_4, out var od5, out var e1_5, out var od6, out var e1_6, out var od7, out var e1_7, down);
        TLanes.StoreLane(m, x, eh0, 0); TLanes.StoreLane(m, x + 1, od7, 3); TLanes.StoreLane(m, x + 2, e1_7, 3);
        St(m, x + 3, Zip1(od0, e1_0)); St(m, x + 7, Zip2(od0, e1_0));
        St(m, x + 11, Zip1(od1, e1_1)); St(m, x + 15, Zip2(od1, e1_1));
        St(m, x + 19, Zip1(od2, e1_2)); St(m, x + 23, Zip2(od2, e1_2));
        St(m, x + 27, Zip1(od3, e1_3)); St(m, x + 31, Zip2(od3, e1_3));
        St(m, x + 35, Zip1(od4, e1_4)); St(m, x + 39, Zip2(od4, e1_4));
        St(m, x + 43, Zip1(od5, e1_5)); St(m, x + 47, Zip2(od5, e1_5));
        St(m, x + 51, Zip1(od6, e1_6)); St(m, x + 55, Zip2(od6, e1_6));
        St(m, x + 59, Zip1(od7, e1_7)); TLanes.StoreLane(m, x + 63, od7, 2);
    }

    /// <summary>ttn32_sort_32to64.</summary>
    static void Sort32To64(in TTSortMemory<T, TComparer, TContext> m, int x, int n)
    {
        var v0 = L(m, x + 0); var v1 = L(m, x + 4); var v2 = L(m, x + 8); var v3 = L(m, x + 12);
        var v4 = L(m, x + 16); var v5 = L(m, x + 20); var v6 = L(m, x + 24); var v7 = L(m, x + 28);
        var v8 = LoadTail(m, x, 32, n); var v9 = LoadTail(m, x, 36, n); var v10 = LoadTail(m, x, 40, n); var v11 = LoadTail(m, x, 44, n);
        var v12 = LoadTail(m, x, 48, n); var v13 = LoadTail(m, x, 52, n); var v14 = LoadTail(m, x, 56, n); var v15 = LoadTail(m, x, 60, n);
        Sort64Core(m, ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7, ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15,
            out var eh0, out var od0, out var e1_0, out var od1, out var e1_1, out var od2, out var e1_2, out var od3, out var e1_3, out var od4, out var e1_4, out var od5, out var e1_5, out var od6, out var e1_6, out var od7, out var e1_7, false);
        var s0 = Zip1(od0, e1_0); var s1 = Zip2(od0, e1_0);
        var s2 = Zip1(od1, e1_1); var s3 = Zip2(od1, e1_1);
        var s4 = Zip1(od2, e1_2); var s5 = Zip2(od2, e1_2);
        var s6 = Zip1(od3, e1_3); var s7 = Zip2(od3, e1_3);
        var s8 = Zip1(od4, e1_4); var s9 = Zip2(od4, e1_4);
        var s10 = Zip1(od5, e1_5); var s11 = Zip2(od5, e1_5);
        var s12 = Zip1(od6, e1_6); var s13 = Zip2(od6, e1_6);
        var s14 = Zip1(od7, e1_7);
        var o0 = SetLane(od7, 3, eh0, 1);
        o0 = SetLane(e1_7, 3, o0, 2);
        o0 = SetLane(s0, 0, o0, 3);
        var o1 = Ext1(s0, s1);
        var o2 = Ext1(s1, s2);
        var o3 = Ext1(s2, s3);
        var o4 = Ext1(s3, s4);
        var o5 = Ext1(s4, s5);
        var o6 = Ext1(s5, s6);
        var o7 = Ext1(s6, s7);
        var o8 = Ext1(s7, s8);
        var o9 = Ext1(s8, s9);
        var o10 = Ext1(s9, s10);
        var o11 = Ext1(s10, s11);
        var o12 = Ext1(s11, s12);
        var o13 = Ext1(s12, s13);
        var o14 = Ext1(s13, s14);
        var o15 = Ext1(s14, Ext2(od7, od7));
        StoreTail(m, x, 60, n, o15);
        StoreTail(m, x, 56, n, o14);
        StoreTail(m, x, 52, n, o13);
        StoreTail(m, x, 48, n, o12);
        StoreTail(m, x, 44, n, o11);
        StoreTail(m, x, 40, n, o10);
        StoreTail(m, x, 36, n, o9);
        StoreTail(m, x, 32, n, o8);
        St(m, x + 28, o7);
        St(m, x + 24, o6);
        St(m, x + 20, o5);
        St(m, x + 16, o4);
        St(m, x + 12, o3);
        St(m, x + 8, o2);
        St(m, x + 4, o1);
        St(m, x + 0, o0);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // In-register merges of bitonic inputs (ttn32_V_8 … ttn32_V_32to64)
    // ---------------------------------------------------------------------------------------------------------------------------------

    /// <summary>ttn32_V_8.</summary>
    static void V8(in TTSortMemory<T, TComparer, TContext> m, int x, bool down)
    {
        var v0 = L(m, x);
        var v1 = L(m, x + 4);
        MMd(m, ref v0, ref v1, down);
        FinishPair(m, ref v0, ref v1, down);
        St(m, x, v0); St(m, x + 4, v1);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void V16Core(in TTSortMemory<T, TComparer, TContext> m, ref TVec v0, ref TVec v1, ref TVec v2, ref TVec v3, bool down)
    {
        MMd(m, ref v0, ref v2, down); MMd(m, ref v1, ref v3, down);
        MMd(m, ref v0, ref v1, down); MMd(m, ref v2, ref v3, down);
        FinishPair(m, ref v0, ref v1, down);
        FinishPair(m, ref v2, ref v3, down);
    }

    /// <summary>ttn32_V_16.</summary>
    static void V16(in TTSortMemory<T, TComparer, TContext> m, int x, bool down)
    {
        var v0 = L(m, x); var v1 = L(m, x + 4); var v2 = L(m, x + 8); var v3 = L(m, x + 12);
        V16Core(m, ref v0, ref v1, ref v2, ref v3, down);
        St(m, x, v0); St(m, x + 4, v1); St(m, x + 8, v2); St(m, x + 12, v3);
    }

    /// <summary>ttn32_V_8to16.</summary>
    static void V8To16(in TTSortMemory<T, TComparer, TContext> m, int x, int n)
    {
        var v0 = L(m, x); var v1 = L(m, x + 4);
        var v2 = LoadTail(m, x, 8, n); var v3 = LoadTail(m, x, 12, n);
        V16Core(m, ref v0, ref v1, ref v2, ref v3, false);
        StoreTail(m, x, 12, n, v3); StoreTail(m, x, 8, n, v2);
        St(m, x + 4, v1); St(m, x, v0);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void V32Core(in TTSortMemory<T, TComparer, TContext> m,
        ref TVec v0, ref TVec v1, ref TVec v2, ref TVec v3, ref TVec v4, ref TVec v5, ref TVec v6, ref TVec v7, bool down)
    {
        MMd(m, ref v0, ref v4, down); MMd(m, ref v1, ref v5, down); MMd(m, ref v2, ref v6, down); MMd(m, ref v3, ref v7, down);
        MMd(m, ref v0, ref v2, down); MMd(m, ref v1, ref v3, down); MMd(m, ref v4, ref v6, down); MMd(m, ref v5, ref v7, down);
        MMd(m, ref v0, ref v1, down); MMd(m, ref v2, ref v3, down); MMd(m, ref v4, ref v5, down); MMd(m, ref v6, ref v7, down);
        FinishPair(m, ref v0, ref v1, down);
        FinishPair(m, ref v2, ref v3, down);
        FinishPair(m, ref v4, ref v5, down);
        FinishPair(m, ref v6, ref v7, down);
    }

    /// <summary>ttn32_V_32.</summary>
    static void V32(in TTSortMemory<T, TComparer, TContext> m, int x, bool down)
    {
        var v0 = L(m, x); var v1 = L(m, x + 4); var v2 = L(m, x + 8); var v3 = L(m, x + 12);
        var v4 = L(m, x + 16); var v5 = L(m, x + 20); var v6 = L(m, x + 24); var v7 = L(m, x + 28);
        V32Core(m, ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7, down);
        St(m, x, v0); St(m, x + 4, v1); St(m, x + 8, v2); St(m, x + 12, v3);
        St(m, x + 16, v4); St(m, x + 20, v5); St(m, x + 24, v6); St(m, x + 28, v7);
    }

    /// <summary>ttn32_V_16to32.</summary>
    static void V16To32(in TTSortMemory<T, TComparer, TContext> m, int x, int n)
    {
        var v0 = L(m, x); var v1 = L(m, x + 4); var v2 = L(m, x + 8); var v3 = L(m, x + 12);
        var v4 = LoadTail(m, x, 16, n); var v5 = LoadTail(m, x, 20, n); var v6 = LoadTail(m, x, 24, n); var v7 = LoadTail(m, x, 28, n);
        V32Core(m, ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7, false);
        StoreTail(m, x, 28, n, v7); StoreTail(m, x, 24, n, v6); StoreTail(m, x, 20, n, v5); StoreTail(m, x, 16, n, v4);
        St(m, x + 12, v3); St(m, x + 8, v2); St(m, x + 4, v1); St(m, x, v0);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void V64Core(in TTSortMemory<T, TComparer, TContext> m,
        ref TVec v0, ref TVec v1, ref TVec v2, ref TVec v3, ref TVec v4, ref TVec v5, ref TVec v6, ref TVec v7,
        ref TVec v8, ref TVec v9, ref TVec v10, ref TVec v11, ref TVec v12, ref TVec v13, ref TVec v14, ref TVec v15, bool down)
    {
        MMd(m, ref v0, ref v8, down); MMd(m, ref v1, ref v9, down); MMd(m, ref v2, ref v10, down); MMd(m, ref v3, ref v11, down);
        MMd(m, ref v4, ref v12, down); MMd(m, ref v5, ref v13, down); MMd(m, ref v6, ref v14, down); MMd(m, ref v7, ref v15, down);
        MMd(m, ref v0, ref v4, down); MMd(m, ref v1, ref v5, down); MMd(m, ref v2, ref v6, down); MMd(m, ref v3, ref v7, down);
        MMd(m, ref v8, ref v12, down); MMd(m, ref v9, ref v13, down); MMd(m, ref v10, ref v14, down); MMd(m, ref v11, ref v15, down);
        MMd(m, ref v0, ref v2, down); MMd(m, ref v1, ref v3, down); MMd(m, ref v4, ref v6, down); MMd(m, ref v5, ref v7, down);
        MMd(m, ref v8, ref v10, down); MMd(m, ref v9, ref v11, down); MMd(m, ref v12, ref v14, down); MMd(m, ref v13, ref v15, down);
        MMd(m, ref v0, ref v1, down); MMd(m, ref v2, ref v3, down); MMd(m, ref v4, ref v5, down); MMd(m, ref v6, ref v7, down);
        MMd(m, ref v8, ref v9, down); MMd(m, ref v10, ref v11, down); MMd(m, ref v12, ref v13, down); MMd(m, ref v14, ref v15, down);
        FinishPair(m, ref v0, ref v1, down);
        FinishPair(m, ref v2, ref v3, down);
        FinishPair(m, ref v4, ref v5, down);
        FinishPair(m, ref v6, ref v7, down);
        FinishPair(m, ref v8, ref v9, down);
        FinishPair(m, ref v10, ref v11, down);
        FinishPair(m, ref v12, ref v13, down);
        FinishPair(m, ref v14, ref v15, down);
    }

    /// <summary>ttn32_V_64.</summary>
    static void V64(in TTSortMemory<T, TComparer, TContext> m, int x, bool down)
    {
        var v0 = L(m, x); var v1 = L(m, x + 4); var v2 = L(m, x + 8); var v3 = L(m, x + 12);
        var v4 = L(m, x + 16); var v5 = L(m, x + 20); var v6 = L(m, x + 24); var v7 = L(m, x + 28);
        var v8 = L(m, x + 32); var v9 = L(m, x + 36); var v10 = L(m, x + 40); var v11 = L(m, x + 44);
        var v12 = L(m, x + 48); var v13 = L(m, x + 52); var v14 = L(m, x + 56); var v15 = L(m, x + 60);
        V64Core(m, ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7, ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15, down);
        St(m, x, v0); St(m, x + 4, v1); St(m, x + 8, v2); St(m, x + 12, v3);
        St(m, x + 16, v4); St(m, x + 20, v5); St(m, x + 24, v6); St(m, x + 28, v7);
        St(m, x + 32, v8); St(m, x + 36, v9); St(m, x + 40, v10); St(m, x + 44, v11);
        St(m, x + 48, v12); St(m, x + 52, v13); St(m, x + 56, v14); St(m, x + 60, v15);
    }

    /// <summary>ttn32_V_32to64.</summary>
    static void V32To64(in TTSortMemory<T, TComparer, TContext> m, int x, int n)
    {
        var v0 = L(m, x); var v1 = L(m, x + 4); var v2 = L(m, x + 8); var v3 = L(m, x + 12);
        var v4 = L(m, x + 16); var v5 = L(m, x + 20); var v6 = L(m, x + 24); var v7 = L(m, x + 28);
        var v8 = LoadTail(m, x, 32, n); var v9 = LoadTail(m, x, 36, n); var v10 = LoadTail(m, x, 40, n); var v11 = LoadTail(m, x, 44, n);
        var v12 = LoadTail(m, x, 48, n); var v13 = LoadTail(m, x, 52, n); var v14 = LoadTail(m, x, 56, n); var v15 = LoadTail(m, x, 60, n);
        V64Core(m, ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7, ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15, false);
        StoreTail(m, x, 60, n, v15); StoreTail(m, x, 56, n, v14); StoreTail(m, x, 52, n, v13); StoreTail(m, x, 48, n, v12);
        StoreTail(m, x, 44, n, v11); StoreTail(m, x, 40, n, v10); StoreTail(m, x, 36, n, v9); StoreTail(m, x, 32, n, v8);
        St(m, x + 28, v7); St(m, x + 24, v6); St(m, x + 20, v5); St(m, x + 16, v4);
        St(m, x + 12, v3); St(m, x + 8, v2); St(m, x + 4, v1); St(m, x, v0);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Powers of two (ttn32_V_pow2, ttn32_sort_pow2) and the paths for other lengths
    // ---------------------------------------------------------------------------------------------------------------------------------

    /// <summary>ttn32_V_pow2: merges the bitonic sequence of <paramref name="n"/> elements at <paramref name="x"/>.</summary>
    static void VPow2(in TTSortMemory<T, TComparer, TContext> m, int x, int n, bool down)
    {
        if (n <= 1) return;
        switch (n)
        {
            case 2:
                if (!down) C(m.S, x, 0, 1); else C(m.S, x, 1, 0);
                return;
            case 4:
                {
                    var v = V4Reg(m, L(m, x));
                    if (down) v = Rev4(v);
                    St(m, x, v);
                    return;
                }
            case 8: V8(m, x, down); return;
            case 16: V16(m, x, down); return;
            case 32: V32(m, x, down); return;
            case 64: V64(m, x, down); return;
            case 128:
                if (!down) ThreeStageUp(m, x, 16, 16, 8); else ThreeStage8Down(m, x, 16);
                for (var i = 0; i < 8; i++) V16(m, x + 16 * i, down);
                return;
            case 256:
                TwoStage4(m, x, 64, down);
                for (var i = 0; i < 4; i++) V64(m, x + 64 * i, down);
                return;
        }
        if (n >= 32768)
        {
            var q = n >> 2;
            TwoStage4(m, x, q, down);
            for (var i = 0; i < 4; i++) VPow2(m, x + q * i, q, down);
            return;
        }
        var p = n >> 3;
        if (!down) ThreeStageUp(m, x, p, p, 8); else ThreeStage8Down(m, x, p);
        for (var i = 0; i < 8; i++) VPow2(m, x + p * i, p, down);
    }

    /// <summary>ttn32_sort_pow2: sorts the <paramref name="n"/> elements at <paramref name="x"/>, n a power of two.</summary>
    static void SortPow2(in TTSortMemory<T, TComparer, TContext> m, int x, int n, bool down, in TTSortMemory<T, TComparer, TContext> tmp)
    {
        if (n <= 1) return;
        switch (n)
        {
            case 2:
                if (!down) C(m.S, x, 0, 1); else C(m.S, x, 1, 0);
                return;
            case 4:
                {
                    var v = Sort4Reg(m, L(m, x));
                    if (down) v = Rev4(v);
                    St(m, x, v);
                    return;
                }
            case 8: Sort8(m, x, down); return;
            case 16: Sort16(m, x, down); return;
            case 32: Sort32(m, x, down); return;
            case 64: Sort64(m, x, down); return;
            case 128:
                Sort64(m, x, !down);
                Sort64(m, x + 64, down);
                VPow2(m, x, 128, down);
                return;
        }
        if (n <= 4096)
        {
            VpmFinishBuf(m, x, tmp, n >> 2, down);
            return;
        }
        var h = n >> 1;
        SortPow2(m, x, h, !down, tmp);
        SortPow2(m, x + h, h, down, tmp);
        VPow2(m, x, n, down);
    }

    /// <summary>ttn32_sort_3q2: sorts 6r elements, r = q / 4.</summary>
    static void Sort3Q2(in TTSortMemory<T, TComparer, TContext> m, int x, int q, in TTSortMemory<T, TComparer, TContext> tmp)
    {
        var r = q >> 2;
        SortPow2(m, x, 4 * r, true, tmp);
        SortPow2(m, x + 4 * r, 2 * r, false, tmp);
        ThreeStageUp(m, x, r, r, 6);
        for (var i = 0; i < 6; i++) VPow2(m, x + i * r, r, false);
    }

    /// <summary>ttn32_sort_pad: sorts n elements as the first n of <paramref name="cap"/>, the rest padding.</summary>
    static void SortPad(in TTSortMemory<T, TComparer, TContext> m, int x, int n, int cap,
        in TTSortMemory<T, TComparer, TContext> tmp, in TTSortMemory<T, TComparer, TContext> pad)
    {
        // ttn32_pad_in
        for (var i = 0; i < cap; i += 4)
        {
            St(pad, i, TLanes.LoadPrefix(m, x + i, Math.Clamp(n - i, 0, 4)));
        }
        SortPow2(pad, 0, cap, false, tmp);
        // ttn32_pad_out
        for (var i = 0; i < n; i += 4)
        {
            TLanes.StorePrefix(m, x + i, Math.Min(n - i, 4), L(pad, i));
        }
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // VPM-Sort (ttsort_vpm.inc with VPM_REGS_32, ttn32_vpm_finish_buf)
    // ---------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// ttn32_vpm_finish_buf: sorts the 4M elements at <paramref name="x"/>. The M rows of four lanes are sorted column by column, then
    /// two rounds of comparators between rows k and M - 1 - k and merges of the columns, then a transpose writes the result row by row.
    /// </summary>
    static void VpmFinishBuf(in TTSortMemory<T, TComparer, TContext> m, int x, in TTSortMemory<T, TComparer, TContext> tmp, int rows, bool down)
    {
        VpmVSort(m, x, rows);
        for (var k = 0; k < (rows >> 1); k++)
        {
            var vk = L(m, x + 4 * k);
            var vm = L(m, x + 4 * (rows - 1 - k));
            R1(m, ref vk, ref vm);
            St(m, x + 4 * k, vk);
            St(m, x + 4 * (rows - 1 - k), vm);
        }
        VMergeUp(m, x, rows);
        for (var k = 0; k < (rows >> 1); k++)
        {
            var vk = L(m, x + 4 * k);
            var vm = L(m, x + 4 * (rows - 1 - k));
            R2(m, ref vk, ref vm);
            St(tmp, 4 * k, vk);
            St(tmp, 4 * (rows - 1 - k), vm);
        }
        VMergeUp(tmp, 0, rows);
        for (var r = 0; r < rows; r += 4)
        {
            var r0 = L(tmp, 4 * r);
            var r1 = L(tmp, 4 * (r + 1));
            var r2 = L(tmp, 4 * (r + 2));
            var r3 = L(tmp, 4 * (r + 3));
            Transpose4(ref r0, ref r1, ref r2, ref r3);
            if (!down)
            {
                St(m, x + r, r0); St(m, x + rows + r, r1); St(m, x + 2 * rows + r, r2); St(m, x + 3 * rows + r, r3);
            }
            else
            {
                var dr = rows - 4 - r;
                St(m, x + 3 * rows + dr, Rev4(r0)); St(m, x + 2 * rows + dr, Rev4(r1));
                St(m, x + rows + dr, Rev4(r2)); St(m, x + dr, Rev4(r3));
            }
        }
    }

    /// <summary>vpm_vsort: sorts each of the four columns of the <paramref name="rows"/> rows at <paramref name="x"/>.</summary>
    static void VpmVSort(in TTSortMemory<T, TComparer, TContext> m, int x, int rows)
    {
        if (rows == 8) { Vs8(m, x); return; }
        if (rows == 16) { Vs16(m, x); return; }
        var q = rows >> 2;
        VpmVSort(m, x, q);
        VpmVSort(m, x + 4 * q, q);
        VpmVSort(m, x + 8 * q, q);
        VpmVSort(m, x + 12 * q, q);
        VpmMerge4(m, x, q, 1);
    }

    /// <summary>vs8: the 19-comparator sort of 8 rows.</summary>
    static void Vs8(in TTSortMemory<T, TComparer, TContext> m, int x)
    {
        var v0 = L(m, x); var v1 = L(m, x + 4); var v2 = L(m, x + 8); var v3 = L(m, x + 12);
        var v4 = L(m, x + 16); var v5 = L(m, x + 20); var v6 = L(m, x + 24); var v7 = L(m, x + 28);
        MM(m, ref v0, ref v2); MM(m, ref v1, ref v3); MM(m, ref v4, ref v6); MM(m, ref v5, ref v7);
        MM(m, ref v0, ref v4); MM(m, ref v1, ref v5); MM(m, ref v2, ref v6); MM(m, ref v3, ref v7);
        MM(m, ref v0, ref v1); MM(m, ref v2, ref v3); MM(m, ref v4, ref v5); MM(m, ref v6, ref v7);
        MM(m, ref v2, ref v4); MM(m, ref v3, ref v5); MM(m, ref v1, ref v4); MM(m, ref v3, ref v6);
        MM(m, ref v1, ref v2); MM(m, ref v3, ref v4); MM(m, ref v5, ref v6);
        St(m, x, v0); St(m, x + 4, v1); St(m, x + 8, v2); St(m, x + 12, v3);
        St(m, x + 16, v4); St(m, x + 20, v5); St(m, x + 24, v6); St(m, x + 28, v7);
    }

    /// <summary>vs16 (16-register version): the 60-comparator sort of 16 rows.</summary>
    static void Vs16(in TTSortMemory<T, TComparer, TContext> m, int x)
    {
        var v0 = L(m, x); var v1 = L(m, x + 4); var v2 = L(m, x + 8); var v3 = L(m, x + 12);
        var v4 = L(m, x + 16); var v5 = L(m, x + 20); var v6 = L(m, x + 24); var v7 = L(m, x + 28);
        var v8 = L(m, x + 32); var v9 = L(m, x + 36); var v10 = L(m, x + 40); var v11 = L(m, x + 44);
        var v12 = L(m, x + 48); var v13 = L(m, x + 52); var v14 = L(m, x + 56); var v15 = L(m, x + 60);
        Net16(m, ref v0, ref v1, ref v2, ref v3, ref v4, ref v5, ref v6, ref v7, ref v8, ref v9, ref v10, ref v11, ref v12, ref v13, ref v14, ref v15, false);
        St(m, x, v0); St(m, x + 4, v1); St(m, x + 8, v2); St(m, x + 12, v3);
        St(m, x + 16, v4); St(m, x + 20, v5); St(m, x + 24, v6); St(m, x + 28, v7);
        St(m, x + 32, v8); St(m, x + 36, v9); St(m, x + 40, v10); St(m, x + 44, v11);
        St(m, x + 48, v12); St(m, x + 52, v13); St(m, x + 56, v14); St(m, x + 60, v15);
    }

    /// <summary>vpm_merge4: merges four sorted column runs of <paramref name="q"/> rows, rows <paramref name="stride"/> apart.</summary>
    static void VpmMerge4(in TTSortMemory<T, TComparer, TContext> m, int x, int q, int stride)
    {
        if (q == 2) { Vm42(m, x, stride); return; }
        if (q == 4) { Vm44(m, x, stride); return; }
        VpmMerge4(m, x, q >> 2, stride << 2);
        Vf44Reg(m, x, q, stride);
    }

    /// <summary>vm4_2: merges four sorted runs of two rows.</summary>
    static void Vm42(in TTSortMemory<T, TComparer, TContext> m, int x, int stride)
    {
        var s = stride * 4;
        for (var t = 0; t < s; t += 4)
        {
            var p = x + t;
            var v0 = L(m, p); var v1 = L(m, p + 2 * s); var v2 = L(m, p + 4 * s); var v3 = L(m, p + 6 * s);
            var v4 = L(m, p + s); var v5 = L(m, p + 3 * s); var v6 = L(m, p + 5 * s); var v7 = L(m, p + 7 * s);
            MM(m, ref v0, ref v1); MM(m, ref v2, ref v3); MM(m, ref v0, ref v2); MM(m, ref v1, ref v3);
            MM(m, ref v1, ref v2); MM(m, ref v4, ref v5); MM(m, ref v6, ref v7); MM(m, ref v4, ref v6);
            MM(m, ref v5, ref v7); MM(m, ref v5, ref v6); MM(m, ref v2, ref v4); MM(m, ref v3, ref v5);
            MM(m, ref v1, ref v2); MM(m, ref v3, ref v4); MM(m, ref v5, ref v6);
            St(m, p, v0); St(m, p + s, v1); St(m, p + 2 * s, v2); St(m, p + 3 * s, v3);
            St(m, p + 4 * s, v4); St(m, p + 5 * s, v5); St(m, p + 6 * s, v6); St(m, p + 7 * s, v7);
        }
    }

    /// <summary>vm4_4: the 41-comparator merge of four sorted runs of four rows, in ttsort's order.</summary>
    static void Vm44(in TTSortMemory<T, TComparer, TContext> m, int x, int stride)
    {
        var s = stride * 4;
        for (var t = 0; t < s; t += 4)
        {
            var p = x + t;
            var r0 = L(m, p); var r1 = L(m, p + 4 * s); MM(m, ref r0, ref r1);
            var r2 = L(m, p + 8 * s); var r3 = L(m, p + 12 * s); MM(m, ref r2, ref r3);
            MM(m, ref r0, ref r2); St(m, p, r0); MM(m, ref r1, ref r3); MM(m, ref r1, ref r2);
            var r4 = L(m, p + s); var r5 = L(m, p + 5 * s); MM(m, ref r4, ref r5);
            var r6 = L(m, p + 9 * s); var r7 = L(m, p + 13 * s); MM(m, ref r6, ref r7);
            MM(m, ref r4, ref r6); MM(m, ref r1, ref r4); St(m, p + s, r1);
            MM(m, ref r5, ref r7); MM(m, ref r5, ref r6);
            var r8 = L(m, p + 2 * s); var r9 = L(m, p + 6 * s); MM(m, ref r8, ref r9);
            var r10 = L(m, p + 10 * s); var r11 = L(m, p + 14 * s); MM(m, ref r10, ref r11);
            MM(m, ref r8, ref r10); MM(m, ref r9, ref r11); MM(m, ref r9, ref r10);
            MM(m, ref r2, ref r8); MM(m, ref r2, ref r4); St(m, p + 2 * s, r2); MM(m, ref r6, ref r9);
            var r12 = L(m, p + 3 * s); r0 = L(m, p + 7 * s); MM(m, ref r12, ref r0);
            r1 = L(m, p + 11 * s); r2 = L(m, p + 15 * s); MM(m, ref r1, ref r2);
            MM(m, ref r0, ref r2); St(m, p + 15 * s, r2); MM(m, ref r12, ref r1);
            MM(m, ref r0, ref r1); MM(m, ref r11, ref r1); St(m, p + 14 * s, r1);
            MM(m, ref r3, ref r12); MM(m, ref r7, ref r0); MM(m, ref r11, ref r0); St(m, p + 13 * s, r0);
            MM(m, ref r3, ref r8); MM(m, ref r5, ref r12); MM(m, ref r7, ref r12); MM(m, ref r6, ref r8);
            MM(m, ref r8, ref r10); MM(m, ref r3, ref r5); MM(m, ref r3, ref r4);
            St(m, p + 3 * s, r3); St(m, p + 4 * s, r4);
            MM(m, ref r5, ref r6); St(m, p + 5 * s, r5); St(m, p + 6 * s, r6);
            MM(m, ref r7, ref r9); MM(m, ref r7, ref r8); St(m, p + 7 * s, r7); St(m, p + 8 * s, r8);
            MM(m, ref r10, ref r12); MM(m, ref r9, ref r10); St(m, p + 9 * s, r9); St(m, p + 10 * s, r10);
            MM(m, ref r11, ref r12); St(m, p + 11 * s, r11); St(m, p + 12 * s, r12);
        }
    }

    /// <summary>vf4_4_reg: the depth-4 periodic cleanup after a 4-way merge, streamed over <paramref name="q"/> blocks of four rows.</summary>
    static void Vf44Reg(in TTSortMemory<T, TComparer, TContext> m, int x, int q, int stride)
    {
        var s = stride * 4;
        for (var t = 0; t < s; t += 4)
        {
            var p = x + t;
            var r0 = L(m, p); var r1 = L(m, p + s);
            var r2 = L(m, p + 2 * s); var r4 = L(m, p + 4 * s);
            var r5 = L(m, p + 5 * s); var r8 = L(m, p + 8 * s);
            MM(m, ref r2, ref r8);
            MM(m, ref r1, ref r4);
            MM(m, ref r2, ref r4);
            MM(m, ref r1, ref r2);
            St(m, p, r0);
            St(m, p + s, r1);
            St(m, p + 2 * s, r2);
            r0 = r4; r4 = r8; r1 = r5;
            for (var b = 1; b <= q - 3; b++)
            {
                var pq = p + 4 * b * s;
                var w8 = L(m, pq + 8 * s);
                var w5 = L(m, pq + 5 * s);
                var w2 = L(m, pq + 2 * s);
                var wm1 = L(m, pq - s);
                MM(m, ref w2, ref w8); MM(m, ref wm1, ref w5);
                MM(m, ref r1, ref r4); MM(m, ref wm1, ref w2);
                MM(m, ref w2, ref r4); MM(m, ref wm1, ref r1);
                MM(m, ref r1, ref w2); MM(m, ref wm1, ref r0);
                St(m, pq - s, wm1);
                St(m, pq, r0);
                St(m, pq + s, r1);
                St(m, pq + 2 * s, w2);
                r0 = r4; r4 = w8; r1 = w5;
            }
            {
                var pq = p + 4 * (q - 2) * s;
                var w5 = L(m, pq + 5 * s);
                var w2 = L(m, pq + 2 * s);
                var wm1 = L(m, pq - s);
                MM(m, ref wm1, ref w5);
                MM(m, ref r1, ref r4); MM(m, ref wm1, ref w2);
                MM(m, ref w2, ref r4); MM(m, ref wm1, ref r1);
                MM(m, ref r1, ref w2); MM(m, ref wm1, ref r0);
                St(m, pq - s, wm1);
                St(m, pq, r0);
                St(m, pq + s, r1);
                St(m, pq + 2 * s, w2);
                r0 = r4; r1 = w5;
            }
            {
                var pq = p + 4 * (q - 1) * s;
                var w2 = L(m, pq + 2 * s);
                var wm1 = L(m, pq - s);
                MM(m, ref wm1, ref w2);
                MM(m, ref wm1, ref r1);
                MM(m, ref r1, ref w2); MM(m, ref wm1, ref r0);
                St(m, pq - s, wm1);
                St(m, pq, r0);
                St(m, pq + s, r1);
                St(m, pq + 2 * s, w2);
            }
        }
    }

    /// <summary>vmerge_8: merges the bitonic columns of 8 rows.</summary>
    static void VMerge8(in TTSortMemory<T, TComparer, TContext> m, int x)
    {
        var x0 = L(m, x); var x1 = L(m, x + 4); var x2 = L(m, x + 8); var x3 = L(m, x + 12);
        var x4 = L(m, x + 16); var x5 = L(m, x + 20); var x6 = L(m, x + 24); var x7 = L(m, x + 28);
        MM(m, ref x0, ref x4); MM(m, ref x1, ref x5); MM(m, ref x2, ref x6); MM(m, ref x3, ref x7);
        MM(m, ref x0, ref x2); MM(m, ref x1, ref x3); MM(m, ref x4, ref x6); MM(m, ref x5, ref x7);
        MM(m, ref x0, ref x1); MM(m, ref x2, ref x3); MM(m, ref x4, ref x5); MM(m, ref x6, ref x7);
        St(m, x, x0); St(m, x + 4, x1); St(m, x + 8, x2); St(m, x + 12, x3);
        St(m, x + 16, x4); St(m, x + 20, x5); St(m, x + 24, x6); St(m, x + 28, x7);
    }

    /// <summary>vmerge_16 (16-register version): merges the bitonic columns of 16 rows.</summary>
    static void VMerge16(in TTSortMemory<T, TComparer, TContext> m, int x) => VMerge16Stride(m, x, 4);

    /// <summary>The four stages of vmerge_16 on 16 rows <paramref name="stride"/> elements apart (vmerge_up's M == 256 pass uses 64).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void VMerge16Stride(in TTSortMemory<T, TComparer, TContext> m, int x, int stride)
    {
        var x0 = L(m, x); var x1 = L(m, x + stride); var x2 = L(m, x + 2 * stride); var x3 = L(m, x + 3 * stride);
        var x4 = L(m, x + 4 * stride); var x5 = L(m, x + 5 * stride); var x6 = L(m, x + 6 * stride); var x7 = L(m, x + 7 * stride);
        var x8 = L(m, x + 8 * stride); var x9 = L(m, x + 9 * stride); var x10 = L(m, x + 10 * stride); var x11 = L(m, x + 11 * stride);
        var x12 = L(m, x + 12 * stride); var x13 = L(m, x + 13 * stride); var x14 = L(m, x + 14 * stride); var x15 = L(m, x + 15 * stride);
        MM(m, ref x0, ref x8); MM(m, ref x1, ref x9); MM(m, ref x2, ref x10); MM(m, ref x3, ref x11);
        MM(m, ref x4, ref x12); MM(m, ref x5, ref x13); MM(m, ref x6, ref x14); MM(m, ref x7, ref x15);
        MM(m, ref x0, ref x4); MM(m, ref x1, ref x5); MM(m, ref x2, ref x6); MM(m, ref x3, ref x7);
        MM(m, ref x8, ref x12); MM(m, ref x9, ref x13); MM(m, ref x10, ref x14); MM(m, ref x11, ref x15);
        MM(m, ref x0, ref x2); MM(m, ref x1, ref x3); MM(m, ref x4, ref x6); MM(m, ref x5, ref x7);
        MM(m, ref x8, ref x10); MM(m, ref x9, ref x11); MM(m, ref x12, ref x14); MM(m, ref x13, ref x15);
        MM(m, ref x0, ref x1); MM(m, ref x2, ref x3); MM(m, ref x4, ref x5); MM(m, ref x6, ref x7);
        MM(m, ref x8, ref x9); MM(m, ref x10, ref x11); MM(m, ref x12, ref x13); MM(m, ref x14, ref x15);
        St(m, x, x0); St(m, x + stride, x1); St(m, x + 2 * stride, x2); St(m, x + 3 * stride, x3);
        St(m, x + 4 * stride, x4); St(m, x + 5 * stride, x5); St(m, x + 6 * stride, x6); St(m, x + 7 * stride, x7);
        St(m, x + 8 * stride, x8); St(m, x + 9 * stride, x9); St(m, x + 10 * stride, x10); St(m, x + 11 * stride, x11);
        St(m, x + 12 * stride, x12); St(m, x + 13 * stride, x13); St(m, x + 14 * stride, x14); St(m, x + 15 * stride, x15);
    }

    /// <summary>vmerge_up (16-register version): merges the bitonic columns of <paramref name="rows"/> rows ascending.</summary>
    static void VMergeUp(in TTSortMemory<T, TComparer, TContext> m, int x, int rows)
    {
        const int S16 = 16 * 4;
        switch (rows)
        {
            case 8:
                VMerge8(m, x);
                return;
            case 16:
                VMerge16(m, x);
                return;
            case 32:
                for (var i = 0; i < S16; i += 4)
                {
                    var a = L(m, x + i);
                    var b = L(m, x + S16 + i);
                    MM(m, ref a, ref b);
                    St(m, x + i, a); St(m, x + S16 + i, b);
                }
                VMerge16(m, x); VMerge16(m, x + S16);
                return;
            case 64:
                for (var i = 0; i < S16; i += 4)
                {
                    var a0 = L(m, x + i); var a1 = L(m, x + S16 + i);
                    var a2 = L(m, x + 2 * S16 + i); var a3 = L(m, x + 3 * S16 + i);
                    MM(m, ref a0, ref a2); MM(m, ref a1, ref a3); MM(m, ref a0, ref a1); MM(m, ref a2, ref a3);
                    St(m, x + i, a0); St(m, x + S16 + i, a1);
                    St(m, x + 2 * S16 + i, a2); St(m, x + 3 * S16 + i, a3);
                }
                for (var i = 0; i < 4; i++) VMerge16(m, x + S16 * i);
                return;
            case 256:
                for (var i = 0; i < S16; i += 4) VMerge16Stride(m, x + i, S16);
                for (var i = 0; i < 16; i++) VMerge16(m, x + S16 * i);
                return;
        }
        if (rows >= 1024)
        {
            var qr = rows >> 2;
            var q = qr * 4;
            for (var i = 0; i < q; i += 4)
            {
                var a0 = L(m, x + i); var a1 = L(m, x + q + i);
                var a2 = L(m, x + 2 * q + i); var a3 = L(m, x + 3 * q + i);
                MM(m, ref a0, ref a2); MM(m, ref a1, ref a3); MM(m, ref a0, ref a1); MM(m, ref a2, ref a3);
                St(m, x + i, a0); St(m, x + q + i, a1);
                St(m, x + 2 * q + i, a2); St(m, x + 3 * q + i, a3);
            }
            for (var i = 0; i < 4; i++) VMergeUp(m, x + q * i, qr);
            return;
        }
        var pr = rows >> 3;
        var p = pr * 4;
        for (var i = 0; i < p; i += 4)
        {
            var x0 = L(m, x + i); var x1 = L(m, x + p + i);
            var x2 = L(m, x + 2 * p + i); var x3 = L(m, x + 3 * p + i);
            var x4 = L(m, x + 4 * p + i); var x5 = L(m, x + 5 * p + i);
            var x6 = L(m, x + 6 * p + i); var x7 = L(m, x + 7 * p + i);
            MM(m, ref x0, ref x4); MM(m, ref x1, ref x5); MM(m, ref x2, ref x6); MM(m, ref x3, ref x7);
            MM(m, ref x0, ref x2); MM(m, ref x1, ref x3); MM(m, ref x4, ref x6); MM(m, ref x5, ref x7);
            MM(m, ref x0, ref x1); MM(m, ref x2, ref x3); MM(m, ref x4, ref x5); MM(m, ref x6, ref x7);
            St(m, x + i, x0); St(m, x + p + i, x1);
            St(m, x + 2 * p + i, x2); St(m, x + 3 * p + i, x3);
            St(m, x + 4 * p + i, x4); St(m, x + 5 * p + i, x5);
            St(m, x + 6 * p + i, x6); St(m, x + 7 * p + i, x7);
        }
        for (var i = 0; i < 8; i++) VMergeUp(m, x + p * i, pr);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Merges for any length (ttsort_merge.inc)
    // ---------------------------------------------------------------------------------------------------------------------------------

    /// <summary>LM_3STAGE_CORE for <paramref name="k"/> streams (4 to 8).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void ThreeStageCore(in TTSortMemory<T, TComparer, TContext> m, int k,
        ref TVec x0, ref TVec x1, ref TVec x2, ref TVec x3, ref TVec x4, ref TVec x5, ref TVec x6, ref TVec x7)
    {
        if (k > 4) MM(m, ref x0, ref x4);
        if (k > 5) MM(m, ref x1, ref x5);
        if (k > 6) MM(m, ref x2, ref x6);
        if (k > 7) MM(m, ref x3, ref x7);
        MM(m, ref x0, ref x2); MM(m, ref x1, ref x3);
        if (k > 6) MM(m, ref x4, ref x6);
        if (k > 7) MM(m, ref x5, ref x7);
        MM(m, ref x0, ref x1); MM(m, ref x2, ref x3);
        if (k > 5) MM(m, ref x4, ref x5);
        if (k > 7) MM(m, ref x6, ref x7);
    }

    /// <summary>3stage_K_up: the first three stages of an ascending merge on <paramref name="k"/> streams <paramref name="p"/> apart, for the first <paramref name="n"/> elements of each.</summary>
    static void ThreeStageUp(in TTSortMemory<T, TComparer, TContext> m, int x, int p, int n, int k)
    {
        for (var i = 0; i < n; i += 4)
        {
            var x0 = L(m, x + i); var x1 = L(m, x + p + i); var x2 = L(m, x + 2 * p + i); var x3 = L(m, x + 3 * p + i);
            var x4 = k > 4 ? L(m, x + 4 * p + i) : x0;
            var x5 = k > 5 ? L(m, x + 5 * p + i) : x0;
            var x6 = k > 6 ? L(m, x + 6 * p + i) : x0;
            var x7 = k > 7 ? L(m, x + 7 * p + i) : x0;
            ThreeStageCore(m, k, ref x0, ref x1, ref x2, ref x3, ref x4, ref x5, ref x6, ref x7);
            St(m, x + i, x0); St(m, x + p + i, x1); St(m, x + 2 * p + i, x2); St(m, x + 3 * p + i, x3);
            if (k > 4) St(m, x + 4 * p + i, x4);
            if (k > 5) St(m, x + 5 * p + i, x5);
            if (k > 6) St(m, x + 6 * p + i, x6);
            if (k > 7) St(m, x + 7 * p + i, x7);
        }
    }

    /// <summary>3stage_bdy_K: the vector at offset <paramref name="b"/>, where the last of <paramref name="k"/> streams holds only <paramref name="rem"/> elements.</summary>
    static void ThreeStageBoundary(in TTSortMemory<T, TComparer, TContext> m, int x, int p, int b, int rem, int k)
    {
        var x0 = L(m, x + b); var x1 = L(m, x + p + b); var x2 = L(m, x + 2 * p + b); var x3 = L(m, x + 3 * p + b);
        var x4 = k == 5 ? TLanes.LoadPrefix(m, x + 4 * p + b, rem) : L(m, x + 4 * p + b);
        var x5 = k == 6 ? TLanes.LoadPrefix(m, x + 5 * p + b, rem) : k > 6 ? L(m, x + 5 * p + b) : x0;
        var x6 = k == 7 ? TLanes.LoadPrefix(m, x + 6 * p + b, rem) : k > 7 ? L(m, x + 6 * p + b) : x0;
        var x7 = k == 8 ? TLanes.LoadPrefix(m, x + 7 * p + b, rem) : x0;
        ThreeStageCore(m, k, ref x0, ref x1, ref x2, ref x3, ref x4, ref x5, ref x6, ref x7);
        St(m, x + b, x0); St(m, x + p + b, x1); St(m, x + 2 * p + b, x2); St(m, x + 3 * p + b, x3);
        if (k > 5) St(m, x + 4 * p + b, x4);
        if (k > 6) St(m, x + 5 * p + b, x5);
        if (k > 7) St(m, x + 6 * p + b, x6);
        switch (k)
        {
            case 5: TLanes.StorePrefix(m, x + 4 * p + b, rem, x4); break;
            case 6: TLanes.StorePrefix(m, x + 5 * p + b, rem, x5); break;
            case 7: TLanes.StorePrefix(m, x + 6 * p + b, rem, x6); break;
            default: TLanes.StorePrefix(m, x + 7 * p + b, rem, x7); break;
        }
    }

    /// <summary>3stage_8_down.</summary>
    static void ThreeStage8Down(in TTSortMemory<T, TComparer, TContext> m, int x, int p)
    {
        for (var i = 0; i < p; i += 4)
        {
            var x0 = L(m, x + i); var x1 = L(m, x + p + i); var x2 = L(m, x + 2 * p + i); var x3 = L(m, x + 3 * p + i);
            var x4 = L(m, x + 4 * p + i); var x5 = L(m, x + 5 * p + i); var x6 = L(m, x + 6 * p + i); var x7 = L(m, x + 7 * p + i);
            MM(m, ref x4, ref x0); MM(m, ref x5, ref x1); MM(m, ref x6, ref x2); MM(m, ref x7, ref x3);
            MM(m, ref x2, ref x0); MM(m, ref x3, ref x1); MM(m, ref x6, ref x4); MM(m, ref x7, ref x5);
            MM(m, ref x1, ref x0); MM(m, ref x3, ref x2); MM(m, ref x5, ref x4); MM(m, ref x7, ref x6);
            St(m, x + i, x0); St(m, x + p + i, x1); St(m, x + 2 * p + i, x2); St(m, x + 3 * p + i, x3);
            St(m, x + 4 * p + i, x4); St(m, x + 5 * p + i, x5); St(m, x + 6 * p + i, x6); St(m, x + 7 * p + i, x7);
        }
    }

    /// <summary>3stage_6_down.</summary>
    static void ThreeStage6Down(in TTSortMemory<T, TComparer, TContext> m, int x, int p)
    {
        for (var i = 0; i < p; i += 4)
        {
            var x0 = L(m, x + i); var x1 = L(m, x + p + i); var x2 = L(m, x + 2 * p + i);
            var x3 = L(m, x + 3 * p + i); var x4 = L(m, x + 4 * p + i); var x5 = L(m, x + 5 * p + i);
            MM(m, ref x4, ref x0); MM(m, ref x5, ref x1);
            MM(m, ref x2, ref x0); MM(m, ref x3, ref x1);
            MM(m, ref x1, ref x0); MM(m, ref x3, ref x2); MM(m, ref x5, ref x4);
            St(m, x + i, x0); St(m, x + p + i, x1); St(m, x + 2 * p + i, x2);
            St(m, x + 3 * p + i, x3); St(m, x + 4 * p + i, x4); St(m, x + 5 * p + i, x5);
        }
    }

    /// <summary>2stage_4.</summary>
    static void TwoStage4(in TTSortMemory<T, TComparer, TContext> m, int x, int p, bool down)
    {
        for (var i = 0; i < p; i += 4)
        {
            var x0 = L(m, x + i); var x1 = L(m, x + p + i); var x2 = L(m, x + 2 * p + i); var x3 = L(m, x + 3 * p + i);
            if (!down)
            {
                MM(m, ref x0, ref x2); MM(m, ref x1, ref x3); MM(m, ref x0, ref x1); MM(m, ref x2, ref x3);
            }
            else
            {
                MM(m, ref x2, ref x0); MM(m, ref x3, ref x1); MM(m, ref x1, ref x0); MM(m, ref x3, ref x2);
            }
            St(m, x + i, x0); St(m, x + p + i, x1); St(m, x + 2 * p + i, x2); St(m, x + 3 * p + i, x3);
        }
    }

    /// <summary>
    /// V_sort: merges the <paramref name="n"/> elements at <paramref name="x"/>, whose first <paramref name="q"/> (a power of two, q &lt; n ≤ 2q)
    /// are sorted descending and the rest ascending.
    /// </summary>
    static void VSort(in TTSortMemory<T, TComparer, TContext> m, int x, int q, int n)
    {
        while (n > 1)
        {
            if (n == q << 1) { VPow2(m, x, n, false); return; }
            if (q == 8) { V8To16(m, x, n); return; }
            if (q == 16) { V16To32(m, x, n); return; }
            if (q == 32) { V32To64(m, x, n); return; }
            if (q >= 64)
            {
                var p = q >> 2;
                if (7 * p < n) Step(m, x, p, n - 7 * p, 8);
                else if (6 * p < n) Step(m, x, p, n - 6 * p, 7);
                else if (5 * p < n) Step(m, x, p, n - 5 * p, 6);
                else Step(m, x, p, n - 4 * p, 5);
                while (n >= p)
                {
                    VPow2(m, x, p, false);
                    x += p;
                    n -= p;
                }
                if (n <= 1) return;
                while (q >= n) q >>= 1;
                continue;
            }
            var d = n - q;
            var i = 0;
            for (; i + 4 <= d; i += 4)
            {
                var a = L(m, x + i);
                var b = L(m, x + q + i);
                MM(m, ref a, ref b);
                St(m, x + i, a); St(m, x + q + i, b);
            }
            for (; i < d; i++) C(m.S, x, i, q + i);
            VPow2(m, x, q, false);
            x += q;
            n = d;
            while (q >= n && q > 1) q >>= 1;
        }
    }

    /// <summary>LM_STEP: the first three stages on <paramref name="k"/> streams, the last holding <paramref name="r"/> elements.</summary>
    static void Step(in TTSortMemory<T, TComparer, TContext> m, int x, int p, int r, int k)
    {
        var b = r & ~3;
        var rem = r - b;
        var hi = b + (rem != 0 ? 4 : 0);
        if (b > 0) ThreeStageUp(m, x, p, b, k);
        if (hi < p) ThreeStageUp(m, x + hi, p, p - hi, k - 1);
        if (rem != 0) ThreeStageBoundary(m, x, p, b, rem, k);
    }
}
