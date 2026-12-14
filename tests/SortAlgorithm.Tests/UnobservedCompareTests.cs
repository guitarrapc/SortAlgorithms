using SortAlgorithm.Algorithms;
using SortAlgorithm.Contexts;
using System.Numerics;

namespace SortAlgorithm.Tests;

/// <summary>
/// Every comparison overload of an unobserved <see cref="SortSpan{T, TComparer, TContext}"/> returns exactly what the comparer returns.
/// Under <c>NETWASM</c> the 32- and 64-bit integer types compare without the comparer, and the other types keep it, so both classes are
/// covered here, and a comparer that is not the natural order must never be bypassed.
/// </summary>
public class UnobservedCompareTests
{
    [Test]
    public void IntegerTypesCompareWithoutTheComparerAsTheComparerWould()
    {
        Verify<int>(default);
        Verify<uint>(default);
        Verify<long>(default);
        Verify<ulong>(default);
        Verify<nint>(default);
        Verify<nuint>(default);
    }

    [Test]
    public void NarrowIntegerTypesKeepTheComparersDifference()
    {
        Verify<byte>(default);
        Verify<sbyte>(default);
        Verify<short>(default);
        Verify<ushort>(default);
    }

    [Test]
    public void ComparersThatAreNotTheNaturalOrderAreNotBypassed()
    {
        VerifyWith<int, Descending<int>>(default);
        VerifyWith<long, Descending<long>>(default);
        VerifyWith<int, Comparer<int>>(Comparer<int>.Default);
        VerifyWith<int, NumberComparer<int>>(default);
        VerifyWith<ulong, NumberComparer<ulong>>(default);
    }

    [Test]
    public void FloatingPointTypesKeepTheComparersNaNOrder()
    {
        VerifyValues<float, ComparableComparer<float>>(default, [float.NaN, float.NegativeInfinity, -1f, -0f, 0f, 1f, float.PositiveInfinity]);
        VerifyValues<double, ComparableComparer<double>>(default, [double.NaN, double.NegativeInfinity, -1d, -0d, 0d, 1d, double.PositiveInfinity]);
    }

    readonly struct Descending<T> : IComparer<T> where T : IComparable<T>
    {
        public int Compare(T? x, T? y) => y!.CompareTo(x!);
    }

    static void Verify<T>(ComparableComparer<T> comparer) where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
        => VerifyWith<T, ComparableComparer<T>>(comparer);

    static void VerifyWith<T, TComparer>(TComparer comparer)
        where T : struct, IBinaryInteger<T>, IMinMaxValue<T>
        where TComparer : IComparer<T>
        => VerifyValues(comparer, [T.MinValue, T.MinValue + T.One, T.Zero - T.One, T.Zero, T.One, T.MaxValue - T.One, T.MaxValue]);

    static void VerifyValues<T, TComparer>(TComparer comparer, T[] values) where TComparer : IComparer<T>
    {
        foreach (var a in values)
        foreach (var b in values)
        {
            var expected = comparer.Compare(a, b);
            T[] pair = [a, b];
            var s = new SortSpan<T, TComparer, NullContext>(pair, NullContext.Default, comparer, 0);
            Check(s.Compare(0, 1), "Compare(int, int)");
            Check(s.Compare(0, b), "Compare(int, T)");
            Check(s.Compare(0, b, out var element), "Compare(int, T, out T)");
            if (!EqualityComparer<T>.Default.Equals(element, a))
                throw new InvalidOperationException($"{typeof(T).Name}/{typeof(TComparer).Name}: Compare(int, T, out T) handed back {element}, not {a}");
            Check(s.Compare(a, 1), "Compare(T, int)");
            Check(s.Compare(a, b), "Compare(T, T)");

            void Check(int actual, string overload)
            {
                if (actual != expected)
                    throw new InvalidOperationException($"{typeof(T).Name}/{typeof(TComparer).Name} {overload}({a}, {b}) returned {actual}, the comparer {expected}");
            }
        }
    }
}
