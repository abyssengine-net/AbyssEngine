using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Abyss.Core;

/// <summary>
/// The id of a mesh the engine created, which a caller holds instead of a handle.
/// </summary>
/// <remarks>
/// <para>
/// A Bevy <c>Handle&lt;Mesh&gt;</c> is reference-counted and unloads the asset when the last one drops, so
/// the engine keeps the handle and hands back a number, which can go anywhere: a command buffer, a
/// component, a save file.
/// </para>
/// <para>
/// <b>The world keeps what it gave an id to until <see cref="World.Release(MeshId)"/></b>, and after that
/// while anything else holds it (an entity drawn with it, a material using an image). Once nothing does
/// it goes, and the id is refused as released. An id is never given out twice.
/// </para>
/// <para>
/// <c>default</c> is no mesh: every id says its kind in its top byte, and no kind is zero.
/// </para>
/// </remarks>
/// <param name="Value">The engine's id: its kind in the top byte, its number among that kind below.</param>
public readonly record struct MeshId(ulong Value)
{
    /// <summary>The id as a person reads it: <c>mesh 3</c>.</summary>
    public override string ToString() => Assets.Describe(Value);
}

/// <summary>The id of a material the engine created. See <see cref="MeshId"/>.</summary>
/// <param name="Value">The engine's id.</param>
public readonly record struct MaterialId(ulong Value)
{
    /// <summary>Whether it runs a game's shader, rather than Bevy's own surface: the only kind a UI element is drawn with.</summary>
    public bool RunsShader => (Value >> 56) == 4;

    /// <summary>The id as a person reads it: <c>material 3</c>.</summary>
    public override string ToString() => Assets.Describe(Value);
}

/// <summary>The id of an image the engine loaded or made. See <see cref="MeshId"/>.</summary>
/// <remarks>
/// One read from disk exists before the file is read: <see cref="World.StateOf(ImageId)"/> says whether
/// anything is in it yet. One made from pixels, with <see cref="World.CreateImage"/>, is there at once.
/// </remarks>
/// <param name="Value">The engine's id.</param>
public readonly record struct ImageId(ulong Value)
{
    /// <summary>The id as a person reads it: <c>image 3</c>.</summary>
    public override string ToString() => Assets.Describe(Value);
}

/// <summary>How far along an asset's load is: one read from disk is not finished when it is asked for.</summary>
public enum AssetState : uint
{
    /// <summary>Nothing is on its way, which for a created asset is normal.</summary>
    NotLoaded = 0,

    /// <summary>Asked for, not arrived.</summary>
    Loading = 1,

    /// <summary>The bytes are in the world.</summary>
    Loaded = 2,

    /// <summary>The file was missing, unreadable, or not what it claimed to be.</summary>
    Failed = 3,

    /// <summary>
    /// Let go of, and nothing held it any more, so it has gone and its id names nothing: what a game
    /// streaming a level out waits for.
    /// </summary>
    Unloaded = 4,

    /// <summary>
    /// Its file is not there — deleted while it was loaded, or gone before a scene named it — and
    /// what stands for it is drawn in its place, magenta, until the file is back; see
    /// <see cref="World.MissingMaterial"/>.
    /// </summary>
    Missing = 5,
}

/// <summary>What the numbers in an image made from pixels are.</summary>
/// <remarks>
/// A color is stored as a screen shows it, sRGB, and the GPU makes it linear as it reads; a normal map or
/// mask is numbers, which that would bend. A file says which; pixels made in code do not, so the call does.
/// </remarks>
public enum ImageColor : uint
{
    /// <summary>Colors somebody sees: a picture, a base color, an emissive color.</summary>
    Srgb = 0,

    /// <summary>Numbers that are not colors: a normal map, roughness, a mask.</summary>
    Linear = 1,
}

/// <summary>
/// How an image made from pixels is drawn, which a file's import settings say for it: its filter,
/// its wrap and how many mipmaps it has, made of its pixels — what an atlas of pixel art needs,
/// <c>new ImageSampling { Filter = ImportFilter.Point, MipLevels = 5 }</c>. See
/// <see cref="World.SetImageSampling(ImageId, ImageSampling)"/>.
/// </summary>
public readonly record struct ImageSampling
{
    /// <summary>Drawn as an image made from pixels starts: blended, tiled, no mipmaps.</summary>
    public ImageSampling()
    {
    }

    /// <summary>How a pixel covering more or fewer than a texel is colored; <see cref="ImportFilter.Point"/> for pixel art.</summary>
    public ImportFilter Filter { get; init; }

    /// <summary>What it is outside its own edges.</summary>
    public ImportWrap Wrap { get; init; }

    /// <summary>How many samples a slanted surface may take of it, 1 to 16; more need a blended filter.</summary>
    public int Anisotropy { get; init; } = 1;

    /// <summary>
    /// How many levels it has, its own counted: 1 for no mipmaps, 0 for every level down to one
    /// texel, and more than it has for every level. An atlas stops at the level its tiles are one
    /// texel wide, so tiles do not run into each other: 5 for tiles of 16.
    /// </summary>
    public int MipLevels { get; init; } = 1;
}

/// <summary>An image's pixels: its first level, four bytes a texel, row by row from the top left.</summary>
/// <param name="Width">Texels across.</param>
/// <param name="Height">Texels down.</param>
/// <param name="Rgba">Red, green, blue and alpha of each, <c>Width × Height × 4</c> bytes.</param>
public sealed record ImagePixels(int Width, int Height, byte[] Rgba)
{
    /// <summary>The four bytes of the texel <paramref name="x"/> across and <paramref name="y"/> down.</summary>
    public ReadOnlySpan<byte> At(int x, int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(x, Width);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Height);
        return Rgba.AsSpan(((y * Width) + x) * 4, 4);
    }
}

/// <summary>Values shared by every kind of asset id.</summary>
public static class Assets
{
    /// <summary>The id that means "no asset", for a field that may be empty.</summary>
    /// <remarks>
    /// Zero, as no kind is zero, so a zeroed <see cref="MaterialSpec"/> names no textures rather than the first
    /// image made.
    /// </remarks>
    public const ulong None = 0;

    /// <summary>
    /// The widest and tallest image <see cref="World.CreateImage"/> makes: WebGPU's guaranteed
    /// limit, which every GPU the engine runs on draws.
    /// </summary>
    public const int LargestImage = 8192;

    /// <summary>An id as a person reads it — <c>material 3</c> — rather than the number it is.</summary>
    /// <param name="id">Any asset id.</param>
    public static string Describe(ulong id) => (id >> 56) switch
    {
        1 => $"mesh {id & SerialMask}",
        2 => $"material {id & SerialMask}",
        3 => $"image {id & SerialMask}",
        4 => $"shader material {id & SerialMask}",
        5 => $"shader {id & SerialMask}",
        6 => $"prefab {id & SerialMask}",
        7 => $"clip {id & SerialMask}",
        8 => $"sound clip {id & SerialMask}",
        _ => id == None ? "no asset" : $"0x{id:x}, which is not an asset id",
    };

    private const ulong SerialMask = (1UL << 56) - 1;
}

/// <summary>Which of Bevy's transparency rules a surface is drawn under.</summary>
/// <remarks>
/// The engine's own numbers, not Bevy's <c>AlphaMode</c>, whose discriminants are not promised and one of
/// whose cases carries a threshold; that is <see cref="MaterialSpec.AlphaCutoff"/>. Matched one for one
/// against the engine's Rust enum.
/// </remarks>
public enum AlphaKind : uint
{
    /// <summary>Fully opaque, whatever the alpha channel says.</summary>
    Opaque = 0,

    /// <summary>
    /// Fully opaque or fully invisible, decided against <see cref="MaterialSpec.AlphaCutoff"/>.
    /// </summary>
    Mask = 1,

    /// <summary>Ordinary alpha blending.</summary>
    Blend = 2,

    /// <summary>Blending, with the color channels already multiplied by alpha.</summary>
    Premultiplied = 3,

    /// <summary>Coverage proportional to alpha, which needs multisampling to mean anything.</summary>
    AlphaToCoverage = 4,

    /// <summary>Added to what is behind it, the way light is.</summary>
    Add = 5,

    /// <summary>Multiplied into what is behind it, the way a pigment is.</summary>
    Multiply = 6,
}

/// <summary>
/// One editable number in a <see cref="MaterialSpec"/>, at the offset the compiler chose.
/// </summary>
/// <remarks>
/// Shaped as a <see cref="ComponentField"/>, so the Inspector draws materials and components with one
/// piece of code. The flags, the transparency rule and the texture slots are not here: none is a number
/// typed, so what shows them names them, which one material type can afford.
/// </remarks>
/// <param name="Name">The field's name in the engine, so it can be grepped for.</param>
/// <param name="Offset">Byte offset from the start of the spec.</param>
/// <param name="Kind">What kind of value it holds.</param>
/// <param name="Count">How many of them sit there: one for a scalar, four for a color.</param>
public readonly record struct MaterialField(string Name, int Offset, FieldKind Kind, int Count)
{
    /// <summary>Total size of the field in bytes.</summary>
    public int Size => Kind.SizeOf() * Count;
}

/// <summary>
/// How a surface should look, in the part of PBR the engine can write down.
/// </summary>
/// <remarks>
/// <para>
/// Only numbers and asset ids, so a file holds a material in full; wide enough for what a glTF material
/// says: two colors, the metal and roughness scalars, the transparency rule and five texture slots.
/// Clearcoat, transmission, index of refraction, anisotropy and UV transforms are left out until a file
/// can round-trip them.
/// </para>
/// <para>
/// Start from <see cref="Default"/>, not <c>default</c>, which is black and fully transparent.
/// </para>
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public struct MaterialSpec
{
    /// <summary>Linear red, 0..1.</summary>
    public float Red;

    /// <summary>Linear green, 0..1.</summary>
    public float Green;

    /// <summary>Linear blue, 0..1.</summary>
    public float Blue;

    /// <summary>Alpha, 0..1.</summary>
    public float Alpha;

    /// <summary>Linear red the surface emits regardless of lighting.</summary>
    public float EmissiveRed;

    /// <summary>Linear green the surface emits regardless of lighting.</summary>
    public float EmissiveGreen;

    /// <summary>Linear blue the surface emits regardless of lighting.</summary>
    public float EmissiveBlue;

    /// <summary>Emissive alpha, which Bevy carries and does not blend with.</summary>
    public float EmissiveAlpha;

    /// <summary>0 for a dielectric, 1 for a metal.</summary>
    public float Metallic;

    /// <summary>0 for a mirror, 1 for chalk.</summary>
    public float PerceptualRoughness;

    /// <summary>
    /// How much light a non-metal reflects head on. Bevy's default of 0.5 is about 4%.
    /// </summary>
    public float Reflectance;

    /// <summary>
    /// The threshold <see cref="AlphaKind.Mask"/> compares against; ignored by every other rule.
    /// </summary>
    public float AlphaCutoff;

    /// <summary>How many times every texture repeats across the mesh along U, in both its UV sets; 1 lays it once.</summary>
    public float TilingX;

    /// <summary>How many times every texture repeats across the mesh along V, in both its UV sets; 1 lays it once.</summary>
    public float TilingY;

    /// <summary>How far every texture is moved along U after tiling, in whole textures.</summary>
    public float OffsetX;

    /// <summary>How far every texture is moved along V after tiling, in whole textures.</summary>
    public float OffsetY;

    /// <summary>
    /// Non-zero to ignore lighting entirely, which is how a scene with no light is still visible.
    /// </summary>
    public uint Unlit;

    /// <summary>Non-zero to draw both faces of every triangle rather than culling the back one.</summary>
    public uint DoubleSided;

    /// <summary>
    /// Non-zero if the normal map's green channel points the other way, as some exporters write it.
    /// </summary>
    public uint FlipNormalMapY;

    /// <summary>Which <see cref="AlphaKind"/> this surface is drawn under.</summary>
    public uint AlphaMode;

    /// <summary>An image id to tint by, or <see cref="Assets.None"/>.</summary>
    /// <remarks>
    /// A texture still loading is fine here, as in every slot: the material holds the handle and Bevy draws a
    /// fallback until the bytes arrive, so a scene assembled on its first frame is right once the file lands.
    /// </remarks>
    public ulong BaseColorTexture;

    /// <summary>An image id whose colors are emitted, multiplied by the emissive color.</summary>
    public ulong EmissiveTexture;

    /// <summary>An image id holding roughness in green and metalness in blue, as glTF packs them.</summary>
    public ulong MetallicRoughnessTexture;

    /// <summary>An image id holding tangent-space normals.</summary>
    public ulong NormalMapTexture;

    /// <summary>An image id whose red channel darkens ambient light, as glTF bakes it.</summary>
    public ulong OcclusionTexture;

    /// <summary>White, dielectric, fairly rough — Bevy's own default material.</summary>
    public static MaterialSpec Default => new()
    {
        Red = 1f,
        Green = 1f,
        Blue = 1f,
        Alpha = 1f,
        EmissiveRed = 0f,
        EmissiveGreen = 0f,
        EmissiveBlue = 0f,
        EmissiveAlpha = 1f,
        Metallic = 0f,
        PerceptualRoughness = 0.5f,
        Reflectance = 0.5f,
        AlphaCutoff = 0.5f,
        TilingX = 1f,
        TilingY = 1f,
        OffsetX = 0f,
        OffsetY = 0f,
        Unlit = 0,
        DoubleSided = 0,
        FlipNormalMapY = 0,
        AlphaMode = (uint)AlphaKind.Opaque,
        BaseColorTexture = Assets.None,
        EmissiveTexture = Assets.None,
        MetallicRoughnessTexture = Assets.None,
        NormalMapTexture = Assets.None,
        OcclusionTexture = Assets.None,
    };

    /// <summary>Where every number a person can edit sits, measured, not written down.</summary>
    /// <remarks>
    /// Each offset is the distance from a real instance to its field, so it is what this build's compiler
    /// chose. The struct is <see cref="LayoutKind.Sequential"/> against a <c>#[repr(C)]</c> twin, and the size
    /// is asserted on both sides, so a field added to one alone fails a test.
    /// </remarks>
    public static IReadOnlyList<MaterialField> Fields { get; } = Measure();

    /// <summary>Which transparency rule this surface is drawn under.</summary>
    public AlphaKind Transparency
    {
        readonly get => (AlphaKind)AlphaMode;
        set => AlphaMode = (uint)value;
    }

    /// <summary>One element of one field, as a number.</summary>
    /// <param name="field">Which field, from <see cref="Fields"/>.</param>
    /// <param name="element">Which of its values: 0 for a scalar, 0..3 for a color.</param>
    public readonly double Read(MaterialField field, int element)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(element);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(element, field.Count);

        MaterialSpec copy = this;
        Span<byte> bytes = MemoryMarshal.AsBytes(new Span<MaterialSpec>(ref copy));
        int stride = field.Kind.SizeOf();

        return field.Kind.Decode(bytes.Slice(field.Offset + (element * stride), stride)).Number;
    }

    /// <summary>The same material with one number, at one offset, changed.</summary>
    /// <remarks>
    /// A copy, as a spec is what crosses to the engine and a half-applied one is no surface anybody meant. An
    /// offset and a kind, the same values a component edit carries.
    /// </remarks>
    /// <param name="offset">Byte offset from the start of the spec.</param>
    /// <param name="kind">What kind of value sits there.</param>
    /// <param name="value">The number to store.</param>
    /// <exception cref="ArgumentOutOfRangeException">The range is not inside the spec.</exception>
    public readonly MaterialSpec With(int offset, FieldKind kind, double value)
    {
        MaterialSpec copy = this;
        Span<byte> bytes = MemoryMarshal.AsBytes(new Span<MaterialSpec>(ref copy));

        kind.Encode(value, bytes.Slice(offset, kind.SizeOf()));
        return copy;
    }

    /// <summary>Whether two specs describe the same surface, byte for byte.</summary>
    /// <remarks>
    /// Bytes, which is what crosses and cannot fall behind a new field. An editor compares what it wrote
    /// against what came back, so a float rounded on the way is a different surface.
    /// </remarks>
    /// <param name="other">The spec to compare against.</param>
    public readonly bool Matches(MaterialSpec other)
    {
        MaterialSpec mine = this;
        return MemoryMarshal.AsBytes(new Span<MaterialSpec>(ref mine))
            .SequenceEqual(MemoryMarshal.AsBytes(new Span<MaterialSpec>(ref other)));
    }

    private static MaterialField[] Measure()
    {
        MaterialSpec spec = default;

        static int At<T>(ref MaterialSpec spec, ref T field)
            where T : unmanaged => (int)Unsafe.ByteOffset(
                ref Unsafe.As<MaterialSpec, byte>(ref spec),
                ref Unsafe.As<T, byte>(ref field));

        // The four channels of a color are one row with four boxes, which is how a vector is
        // shown everywhere else in the inspector — and the engine stores them as `[f32; 4]`, so
        // one field of four is what the other side says they are too.
        return
        [
            new MaterialField("base_color", At(ref spec, ref spec.Red), FieldKind.F32, 4),
            new MaterialField("emissive", At(ref spec, ref spec.EmissiveRed), FieldKind.F32, 4),
            new MaterialField("metallic", At(ref spec, ref spec.Metallic), FieldKind.F32, 1),
            new MaterialField(
                "perceptual_roughness",
                At(ref spec, ref spec.PerceptualRoughness),
                FieldKind.F32,
                1),
            new MaterialField("reflectance", At(ref spec, ref spec.Reflectance), FieldKind.F32, 1),
            new MaterialField("alpha_cutoff", At(ref spec, ref spec.AlphaCutoff), FieldKind.F32, 1),
            new MaterialField("tiling", At(ref spec, ref spec.TilingX), FieldKind.F32, 2),
            new MaterialField("offset", At(ref spec, ref spec.OffsetX), FieldKind.F32, 2),
        ];
    }

    /// <summary>The same material with an image on it.</summary>
    public readonly MaterialSpec WithTexture(ulong image)
    {
        MaterialSpec spec = this;
        spec.BaseColorTexture = image;
        return spec;
    }

    /// <summary>The same material in a different color.</summary>
    public static MaterialSpec Colored(float red, float green, float blue, float alpha = 1f)
    {
        MaterialSpec spec = Default;
        spec.Red = red;
        spec.Green = green;
        spec.Blue = blue;
        spec.Alpha = alpha;
        return spec;
    }
}

/// <summary>
/// The vertex data of a mesh, as spans over the caller's own memory, crossing in one call.
/// </summary>
/// <remarks>
/// <see cref="Normals"/>, <see cref="Uvs"/> and the colors may be empty; <see cref="Positions"/> may not,
/// and every non-empty attribute must be as long. The engine checks, as otherwise wgpu panics frames
/// later naming nothing of the caller's.
/// </remarks>
public readonly ref struct MeshData
{
    /// <summary>One position per vertex, as x, y, z triples.</summary>
    public required ReadOnlySpan<float> Positions { get; init; }

    /// <summary>One normal per vertex, as x, y, z triples, or empty.</summary>
    public ReadOnlySpan<float> Normals { get; init; }

    /// <summary>One texture coordinate per vertex, as u, v pairs, or empty.</summary>
    public ReadOnlySpan<float> Uvs { get; init; }

    /// <summary>
    /// One color per vertex, as r, g, b, a quadruples from 0 to 1, linear, or empty: what a block
    /// world's corner shading and light levels are. Every material multiplies its color by them, as
    /// one does an imported model's. Given here or as <see cref="Colors32"/>, not both.
    /// </summary>
    public ReadOnlySpan<float> Colors { get; init; }

    /// <summary>
    /// One color per vertex in four bytes, red first in memory — <c>0xAABBGGRR</c> as a number — each
    /// from 0 to 255, linear, or empty: a quarter of <see cref="Colors"/>' size for a game that keeps
    /// them so. The engine makes them floats, which is what the GPU is given. Given here or as
    /// <see cref="Colors"/>, not both.
    /// </summary>
    public ReadOnlySpan<uint> Colors32 { get; init; }

    /// <summary>Triangle indices, three per triangle.</summary>
    public required ReadOnlySpan<uint> Indices { get; init; }
}

/// <summary>
/// A mesh's corners and the triangles between them, as the engine holds the mesh: what a collider
/// of it is made of. See <see cref="World.MeshGeometry"/>.
/// </summary>
/// <param name="Positions">Each corner, in the mesh's own space.</param>
/// <param name="Indices">Each triangle's three corners, as indices into <paramref name="Positions"/>, three a triangle.</param>
public sealed record MeshGeometry(System.Numerics.Vector3[] Positions, uint[] Indices)
{
    /// <summary>How many triangles there are.</summary>
    public int Triangles => Indices.Length / 3;
}
