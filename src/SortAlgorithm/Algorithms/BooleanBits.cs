using System.Runtime.CompilerServices;

namespace SortAlgorithm.Algorithms;

internal static class BooleanBits
{
    /// <summary>
    /// 1 for <see langword="true"/> and 0 for <see langword="false"/>, without a branch.
    /// </summary>
    /// <remarks>
    /// NetWasm keeps a variable whose address is taken in memory, so it gets the form that takes no address. The other form is kept for
    /// RyuJIT, where the address-free form made Quadsort slower.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte ToByte(bool value)
#if NETWASM
        => Unsafe.BitCast<bool, byte>(value);
#else
        => Unsafe.As<bool, byte>(ref value);
#endif
}
