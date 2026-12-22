using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Abyss.Native;

/// <summary>A step of a brush's stroke on a terrain, as the engine reads it. Layout must match <c>abyss_ffi::AbyssTerrainBrush</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct NativeTerrainBrush
{
    /// <summary>Where it goes from, in the world.</summary>
    public Vector3 From;

    /// <summary>Where it goes to, in the world.</summary>
    public Vector3 To;

    /// <summary>How far it reaches from its middle, in the world's units.</summary>
    public float Radius;

    /// <summary>How hard it works, 0 to 1.</summary>
    public float Strength;

    /// <summary>How much of its radius it fades over toward its edge, 0 to 1.</summary>
    public float Falloff;

    /// <summary>Set Height's height, in the terrain's own units above its lowest ground.</summary>
    public float Height;

    /// <summary>The layer Paint paints, the first 0.</summary>
    public uint Layer;

    /// <summary>How many seconds the step takes.</summary>
    public float Seconds;
}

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

    /// <summary>Writes the version of the ground of the Terrain on <c>entity</c>: never 0, it changes only as the terrain's heights, its size or the file it names do.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_terrains_ground_version(nint world, ulong entity, ulong* outVersion);

    /// <summary>Writes the ground of the Terrain on <c>entity</c>: its version, its samples a side, its size, and where its heights are, row by row from its corner toward -X and -Z; the world keeps them until its next call that reads a terrain's ground.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_terrains_ground(nint world, ulong entity, ulong* outVersion, uint* outResolution, float* outSize, ushort** outHeights);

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

    /// <summary>Writes where a ray from <c>ox</c>, <c>oy</c>, <c>oz</c> going <c>dx</c>, <c>dy</c>, <c>dz</c> first meets the ground of the Terrain on <c>entity</c> to <c>outPoint</c>, in the world, and 1 to <c>outHit</c>; 0 to <c>outHit</c> where it misses.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_terrains_ray_hit(nint world, ulong entity, float ox, float oy, float oz, float dx, float dy, float dz, float* outPoint, uint* outHit);

    /// <summary>Begins a stroke of the brush <c>tool</c> on the Terrain on <c>entity</c> - 0 Raise, 1 Lower, 2 Smooth, 3 Flatten, 4 Set Height, 5 Paint - which names a file of its own.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_terrains_stroke_begin(nint world, ulong entity, uint tool);

    /// <summary>Moves the stroke under way on the Terrain on <c>entity</c> as <c>brush</c> says.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_terrains_stroke(nint world, ulong entity, NativeTerrainBrush* brush);

    /// <summary>Ends the stroke under way on the Terrain on <c>entity</c>, writing where what it changed is and how many bytes, kept as <see cref="abyss_terrains_resampled"/> keeps them: the rectangle it changed as it was, then as it is, each a little-endian 64-bit length and its bytes, then the whole file; none where it changed nothing.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_terrains_stroke_end(nint world, ulong entity, byte** outBytes, ulong* outLength);

    /// <summary>Ends the stroke under way on the Terrain on <c>entity</c>, putting what it changed back as it was.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_terrains_stroke_cancel(nint world, ulong entity);

    /// <summary>Puts <c>bytes</c>, a rectangle a stroke changed, into the terrain the file whose identity is <c>fileLow</c> and <c>fileHigh</c> holds, writing where the whole file as it then is is and how many bytes, kept as <see cref="abyss_terrains_resampled"/> keeps them.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_terrains_with_region(nint world, ulong fileLow, ulong fileHigh, byte* bytes, ulong length, byte** outBytes, ulong* outLength);
}
