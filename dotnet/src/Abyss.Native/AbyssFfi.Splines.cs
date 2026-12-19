using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Abyss.Native;

public static unsafe partial class AbyssFfi
{
    /// <summary>Writes where the Spline on <c>entity</c> is <c>distance</c> along, and the way it goes there, in the world: its position's X, Y and Z, then its direction's.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_splines_at(nint world, ulong entity, float distance, void* output);

    /// <summary>Writes how long the Spline on <c>entity</c> is, in the world's units.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_splines_length(nint world, ulong entity, float* outLength);

    /// <summary>Writes how far along the Spline on <c>entity</c> the place on it nearest <c>x</c>, <c>y</c>, <c>z</c> in the world is.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_splines_nearest(nint world, ulong entity, float x, float y, float z, float* outDistance);

    /// <summary>Gives the Spline on <c>entity</c> the <c>count</c> knots at <c>knots</c>, each its position, its mode's number and its In and Out handles.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_splines_set_knots(nint world, ulong entity, void* knots, uint count);

    /// <summary>Writes the knots of the Spline on <c>entity</c>, as many as <c>capacity</c> holds, and how many there are.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_splines_knots(nint world, ulong entity, void* output, uint capacity, uint* outCount);

    /// <summary>Writes the handles each of the <c>count</c> knots at <c>knots</c> is curved by, its mode applied, its In and its Out to a knot, for a spline closed or not.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_splines_handles(void* knots, uint count, uint closed, void* output);

    /// <summary>Writes the points of the path the <c>count</c> knots at <c>knots</c> make, <c>steps</c> to each span, in the knots' space, as many as <c>capacity</c> holds, and how many there are.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_splines_shape(void* knots, uint count, uint closed, uint steps, void* output, uint capacity, uint* outCount);
}
