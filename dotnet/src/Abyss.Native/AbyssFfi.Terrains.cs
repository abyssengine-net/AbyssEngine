using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Abyss.Native;

public static unsafe partial class AbyssFfi
{
    /// <summary>Writes the height of the ground of the Terrain on <c>entity</c> under <c>x</c>, <c>y</c>, <c>z</c> in the world, its file read first where the world does not hold it yet.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_terrains_height_at(nint world, ulong entity, float x, float y, float z, float* outHeight);

    /// <summary>Writes which way is up from the ground of the Terrain on <c>entity</c> under <c>x</c>, <c>y</c>, <c>z</c> in the world, its X, Y and Z in the world.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_terrains_normal_at(nint world, ulong entity, float x, float y, float z, float* outNormal);

    /// <summary>Writes which of the Terrain on <c>entity</c>'s layers is most there under <c>x</c>, <c>y</c>, <c>z</c> in the world, the first 0.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_terrains_layer_at(nint world, ulong entity, float x, float y, float z, uint* outLayer);

    /// <summary>Writes how many samples a side the Terrain on <c>entity</c> has.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_terrains_resolution(nint world, ulong entity, uint* outResolution);

    /// <summary>Writes where the file of the Terrain on <c>entity</c> made <c>resolution</c> samples a side is, and how many bytes; the world keeps them until its next call that makes a terrain's file or heights.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_terrains_resampled(nint world, ulong entity, uint resolution, byte** outBytes, ulong* outLength);

    /// <summary>Writes where the file of the Terrain on <c>entity</c> with the heights <c>bytes</c> holds in <c>format</c> (0 PNG, 1 raw) in place of its own is, and how many bytes, kept as <see cref="abyss_terrains_resampled"/> keeps them.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_terrains_with_heights(nint world, ulong entity, byte* bytes, ulong length, uint format, byte** outBytes, ulong* outLength);

    /// <summary>Writes where the heights of the Terrain on <c>entity</c> as a file of <c>format</c> (0 PNG, 1 raw) are, and how many bytes, kept as <see cref="abyss_terrains_resampled"/> keeps them.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_terrains_heights(nint world, ulong entity, uint format, byte** outBytes, ulong* outLength);

    /// <summary>Writes where the file of the Terrain on <c>entity</c> with layer <c>layer</c> taken away, its weight given to the rest, is, and how many bytes, kept as <see cref="abyss_terrains_resampled"/> keeps them.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_terrains_without_layer(nint world, ulong entity, uint layer, byte** outBytes, ulong* outLength);

    /// <summary>Keeps <c>bytes</c>, a terrain's file, as what the file whose identity is <c>fileLow</c> and <c>fileHigh</c> holds, newer than any before, so every Terrain naming it is drawn and read as written.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_terrains_hold(nint world, ulong fileLow, ulong fileHigh, byte* bytes, ulong length);
}
