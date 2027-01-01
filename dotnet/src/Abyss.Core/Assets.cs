using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// The id of a mesh the engine created, which a caller holds instead of a handle.
/// </summary>
/// <remarks>
/// A Bevy <c>Handle&lt;Mesh&gt;</c> is reference-counted and unloads the asset when the last one drops, so
/// the engine keeps the handle and returns a number that can go anywhere: a command buffer, a
/// component, a save file. The world keeps the asset until <see cref="World.Release(MeshId)"/>, and
/// after that while anything else holds it (an entity drawn with it, a material using an image); then
/// it goes and the id is refused as released. An id is never reused. <c>default</c> is no mesh: every
/// id encodes its kind in its top byte, and no kind is zero.
/// </remarks>
/// <param name="Value">The engine's id: its kind in the top byte, its number within that kind below.</param>
[ProcessLocal]
public readonly record struct MeshId(ulong Value)
{
    /// <summary>The id as a person reads it: <c>mesh 3</c>.</summary>
    public override string ToString() => Assets.Describe(Value);
}

/// <summary>The id of a material the engine created. See <see cref="MeshId"/>.</summary>
/// <param name="Value">The engine's id.</param>
[ProcessLocal]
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
[ProcessLocal]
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
    /// Its file is not there - deleted while it was loaded, or gone before a scene named it - and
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
/// its wrap and how many mipmaps it has, made of its pixels - what an atlas of pixel art needs,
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
/// <param name="Rgba">Red, green, blue and alpha of each, <c>Width * Height * 4</c> bytes.</param>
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

    /// <summary>An id as a person reads it - <c>material 3</c> - rather than the number it is.</summary>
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

/// <summary>Which of Bevy's alpha modes a surface is drawn under: how it is drawn over what is behind it.</summary>
/// <remarks>
/// The engine's own numbers, not those of Bevy's own <c>AlphaMode</c>, whose discriminants are not promised
/// and one of whose cases carries a threshold; that is <see cref="MaterialSpec.AlphaCutoff"/>. Matched one for one
/// against the engine's Rust enum.
/// </remarks>
public enum AlphaMode : uint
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
/// piece of code. The switches, the alpha mode and the texture slots are not here: none is a number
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

    /// <summary>
    /// The two ends an editor's slider for it goes between, as a shader value's <c>@range</c> and a
    /// field's <c>[Range]</c> say; null for a number typed alone.
    /// </summary>
    public FieldRange? Range { get; init; }
}

/// <summary>
/// How a surface should look, in the part of PBR the engine can write down.
/// </summary>
/// <remarks>
/// <para>
/// Only numbers, switches and asset ids, so a file holds a material in full; wide enough for what a glTF material
/// says: two colors, the metal and roughness scalars, the alpha mode, five texture slots, where
/// they are laid and by which of a mesh's two UV sets. Clearcoat, transmission, index of refraction,
/// anisotropy and turned UVs are left out until a file can round-trip them.
/// </para>
/// <para>
/// Start from <see cref="Default"/>, not <c>default</c>, which is black and fully transparent.
/// </para>
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public struct MaterialSpec
{
    /// <summary>Its color, its alpha how opaque it is.</summary>
    public Color BaseColor;

    /// <summary>
    /// The light it gives whatever lights it, past 1 for brighter; black for none. Its alpha Bevy carries and does
    /// not blend with.
    /// </summary>
    public Color Emissive;

    /// <summary>0 for a dielectric, 1 for a metal.</summary>
    public float Metallic;

    /// <summary>0 for a mirror, 1 for chalk.</summary>
    public float PerceptualRoughness;

    /// <summary>
    /// How much light a non-metal reflects head on. Bevy's default of 0.5 is about 4%.
    /// </summary>
    public float Reflectance;

    /// <summary>
    /// The threshold <see cref="AlphaMode.Mask"/> compares against; ignored by every other mode.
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
    /// Whether to ignore lighting entirely, which is how a scene with no light is still visible.
    /// </summary>
    public bool Unlit;

    /// <summary>Whether to draw both faces of every triangle rather than culling the back one.</summary>
    public bool DoubleSided;

    /// <summary>
    /// Whether the normal map's green channel points the other way, as some exporters write it.
    /// </summary>
    public bool FlipNormalMapY;

    /// <summary>
    /// Whether to multiply its color by the vertex colors of a mesh drawn with it, where the mesh has them - a block world's
    /// corner shading, a model painted per corner. A model's material has it where the model's meshes have colors.
    /// </summary>
    public bool VertexColors;

    /// <summary>How this surface is drawn over what is behind it.</summary>
    public AlphaMode AlphaMode;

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

    /// <summary>The texture slots laid by the mesh's second UV set rather than its first; a mesh with no second set lays them by its first.</summary>
    /// <remarks>
    /// The last field: the four bytes after it are padding, which Rust need not write when it hands a spec back, so
    /// <see cref="Matches"/> compares up to its end.
    /// </remarks>
    public StandardTextures Uv1Textures;

    /// <summary>
    /// How many of a spec's bytes are its fields', from the start up to the end of <see cref="Uv1Textures"/>.
    /// </summary>
    private static readonly int Held = EndOfFields();

    /// <summary>White, dielectric, fairly rough - Bevy's own default material.</summary>
    public static MaterialSpec Default => new()
    {
        BaseColor = Color.White,
        Emissive = Color.Black,
        Metallic = 0f,
        PerceptualRoughness = 0.5f,
        Reflectance = 0.5f,
        AlphaCutoff = 0.5f,
        TilingX = 1f,
        TilingY = 1f,
        OffsetX = 0f,
        OffsetY = 0f,
        Unlit = false,
        DoubleSided = false,
        FlipNormalMapY = false,
        VertexColors = false,
        AlphaMode = AlphaMode.Opaque,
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
    /// against what came back, so a float rounded on the way is a different surface. The padding after the
    /// last field is left out, as a spec Rust wrote may hold anything there.
    /// </remarks>
    /// <param name="other">The spec to compare against.</param>
    public readonly bool Matches(MaterialSpec other)
    {
        MaterialSpec mine = this;
        return MemoryMarshal.AsBytes(new Span<MaterialSpec>(ref mine))[..Held]
            .SequenceEqual(MemoryMarshal.AsBytes(new Span<MaterialSpec>(ref other))[..Held]);
    }

    private static int At<T>(ref MaterialSpec spec, ref T field)
        where T : unmanaged => (int)Unsafe.ByteOffset(
            ref Unsafe.As<MaterialSpec, byte>(ref spec),
            ref Unsafe.As<T, byte>(ref field));

    private static int EndOfFields()
    {
        MaterialSpec spec = default;
        return At(ref spec, ref spec.Uv1Textures) + Unsafe.SizeOf<StandardTextures>();
    }

    private static MaterialField[] Measure()
    {
        MaterialSpec spec = default;

        // The four channels of a color are one row with four boxes, which is how a vector is
        // shown everywhere else in the inspector - and the engine stores them as `[f32; 4]`, so
        // one field of four is what the other side says they are too.
        //
        // Metallic, roughness, reflectance and the cutoff are each a share of 0 to 1, as Bevy's
        // surface reads them (bevy_pbr 0.20.1, `src/pbr_material.rs`), so each is a slider.
        var share = new FieldRange(0, 1);
        return
        [
            new MaterialField("base_color", At(ref spec, ref spec.BaseColor.R), FieldKind.F32, 4),
            new MaterialField("emissive", At(ref spec, ref spec.Emissive.R), FieldKind.F32, 4),
            new MaterialField("metallic", At(ref spec, ref spec.Metallic), FieldKind.F32, 1) { Range = share },
            new MaterialField(
                "perceptual_roughness",
                At(ref spec, ref spec.PerceptualRoughness),
                FieldKind.F32,
                1)
            {
                Range = share,
            },
            new MaterialField("reflectance", At(ref spec, ref spec.Reflectance), FieldKind.F32, 1) { Range = share },
            new MaterialField("alpha_cutoff", At(ref spec, ref spec.AlphaCutoff), FieldKind.F32, 1) { Range = share },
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

    /// <summary>The <see cref="Default"/> material in <paramref name="color"/>.</summary>
    public static MaterialSpec Colored(Color color)
    {
        MaterialSpec spec = Default;
        spec.BaseColor = color;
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
    /// world's corner shading and light levels are. A material with <see cref="MaterialSpec.VertexColors"/>
    /// multiplies its color by them, and a shader reads them as it likes. Given here or as
    /// <see cref="Colors32"/>, not both.
    /// </summary>
    public ReadOnlySpan<float> Colors { get; init; }

    /// <summary>
    /// One color per vertex in four bytes, red first in memory - <c>0xAABBGGRR</c> as a number - each
    /// from 0 to 255, linear, or empty: given to the GPU so, a quarter of <see cref="Colors"/>' size,
    /// and read by a shader as four floats all the same. Given here or as <see cref="Colors"/>, not
    /// both.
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

public sealed unsafe partial class World
{
    /// <summary>Starts loading an image from a file, relative to the asset root.</summary>
    /// <remarks>
    /// Returns before the file is read: the id is usable at once, Bevy draws a fallback until the bytes
    /// arrive, and <see cref="StateOf(ImageId)"/> says how far it is. The same path gives the same id and
    /// loads once. A path leaving the asset root is refused, as a game may load a name a player typed.
    /// </remarks>
    /// <param name="path">Relative to the asset root, with <c>/</c> or <c>\</c> separators.</param>
    /// <exception cref="AbyssException">
    /// Assets are not enabled, or the path would escape the asset root.
    /// </exception>
    public ImageId LoadImage(string path) => LoadImage(path, ImportSettings.NothingSaid);

    /// <summary>
    /// Starts loading an image by its key - <c>Addresses.Icons.Coin</c> - found by its identity
    /// wherever it is, then by its address, and read as its file says: a sprite's pixels per unit and
    /// filtering, as a scene that names it has them.
    /// </summary>
    /// <param name="image">The key the build wrote for an addressable image.</param>
    public ImageId LoadImage(ImageAddress image)
    {
        string path = PathOf(image);
        return LoadImage(path, SettingsOf(path));
    }

    /// <summary>
    /// Starts loading an image, read as its own file says (<see cref="ImportSettings"/>, kept beside the
    /// file): its color rule, filtering and wrap mode, the file's facts, never a call's, as Bevy loads a
    /// path once. <see cref="ImportSettings.NothingSaid"/> loads it as <see cref="LoadImage(string)"/> does.
    /// </summary>
    /// <param name="path">Relative to the asset root.</param>
    /// <param name="settings">How the file says it should be read.</param>
    /// <exception cref="AbyssException">
    /// Assets are not enabled, the path would escape the asset root, or a setting is one this
    /// build does not name.
    /// </exception>
    public ImageId LoadImage(string path, ImportSettings settings)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);
        path = Reachable(path);

        ulong id;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_asset_load_image(_handle, path, Said(&settings), &id));
        }

        return new ImageId(id);
    }

    /// <summary>The pointer a load passes for its settings: null when the file said nothing, as the engine reads an all-zero struct.</summary>
    private static void* Said(ImportSettings* settings) =>
        settings->SaysNothing ? null : settings;

    /// <summary>Starts loading a mesh from a file and returns the id that will name it.</summary>
    /// <remarks>
    /// The path names a primitive, as an entity is drawn with one: <c>models/pyramid.gltf#Meshes/Pyramid</c>.
    /// What comes back is an ordinary mesh, as <see cref="CreateMesh"/> makes; the file's nodes do not become
    /// entities. Returns before the mesh is read, from its model's import, never its source: one asked for
    /// before <see cref="UseImportedModel"/> waits for it. <see cref="StateOf(MeshId)"/> says how far it is.
    /// </remarks>
    /// <param name="path">A path under the asset root, with a sub-asset label.</param>
    /// <exception cref="AbyssException">
    /// Assets are not enabled, or the path would leave the asset root.
    /// </exception>
    public MeshId LoadMesh(string path) => LoadMesh(path, ImportSettings.NothingSaid);

    /// <summary>
    /// Starts loading a part of a model's mesh by its key - <c>Addresses.Models.Door.Meshes.Frame</c> -
    /// its model found by its identity wherever it is, then by its address; see <see cref="LoadMesh(string)"/>.
    /// </summary>
    /// <param name="mesh">The key the build wrote for a mesh of an addressable model.</param>
    public MeshId LoadMesh(MeshAddress mesh)
    {
        string path = PathOf(mesh);
        return LoadMesh(path, SettingsOf(path));
    }

    /// <summary>
    /// Starts loading a mesh as <see cref="LoadMesh(string)"/> does; its settings are its model import's
    /// (<see cref="ModelImporter.Import"/>), so they are only checked.
    /// </summary>
    /// <param name="path">A path under the asset root, with a sub-asset label.</param>
    /// <param name="settings">How the file says it should be read.</param>
    /// <exception cref="AbyssException">
    /// Assets are not enabled, the path would leave the asset root, or a setting is one this build
    /// does not name.
    /// </exception>
    public MeshId LoadMesh(string path, ImportSettings settings)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);
        path = Reachable(path);

        ulong id;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_asset_load_mesh(_handle, path, Said(&settings), &id));
        }

        return new MeshId(id);
    }

    /// <summary>Starts loading a material from a file, relative to the asset root.</summary>
    /// <remarks>
    /// The path names a material in a model, <c>models/pyramid.gltf#Materials/Stone</c>, described as its import
    /// describes it, so <see cref="SpecOf"/> describes it as a created one. Returns at once: the surface
    /// is Bevy's default white until the import lands (<see cref="StateOf(MaterialId)"/>), and
    /// <see cref="SpecOf"/> refuses one that has not.
    /// </remarks>
    /// <param name="path">Where the material is, relative to the asset root, with its label.</param>
    /// <returns>The id the material will be known by.</returns>
    public MaterialId LoadMaterial(string path) =>
        LoadMaterial(path, ImportSettings.NothingSaid);

    /// <summary>
    /// Starts loading a material by its key - a material file's, <c>Addresses.Materials.Stone</c>, or
    /// a model's, <c>Addresses.Models.Door.Materials.Wood</c> - found by its identity wherever it is,
    /// then by its address. A model's is what its prefab draws it as: the material file its Materials
    /// section gives it, where it gives one, which a built game's pack holds in its place.
    /// </summary>
    /// <param name="material">The key the build wrote for an addressable material, or a material of an addressable model.</param>
    public MaterialId LoadMaterial(MaterialAddress material)
    {
        string path = MaterialPathOf(material);
        return LoadMaterial(path, SettingsOf(path));
    }

    /// <summary>How the file at <paramref name="path"/> says it is read, as the project's sidecars say: what a load by key passes, as a scene's load does.</summary>
    private ImportSettings SettingsOf(string path) => SceneLoader.Database.SettingsOf(path);

    /// <summary>The file a material's key loads: its own, or, for a model's material its Materials section gives a material file of the project's, that file.</summary>
    internal string MaterialPathOf(MaterialAddress material)
    {
        string path = PathOf(material);
        int hash = path.IndexOf('#', StringComparison.Ordinal);
        if (hash <= 0)
        {
            return path;
        }

        // By the name the Materials section calls it by, which its sidecar keeps beside its label.
        AssetDatabase database = SceneLoader.Database;
        string model = path[..hash];
        string label = path[(hash + 1)..];
        return database.MaterialSlotsOf(model).FirstOrDefault(slot => slot.Label == label) is { } slot
            && database.MaterialsOf(model).Of(ModelLabels.MaterialName(slot.Name, slot.Label)) is { } remapped
            ? database.Resolve(remapped.Guid, remapped.Path) ?? remapped.Path
            : path;
    }

    /// <summary>
    /// Starts loading a material as <see cref="LoadMaterial(string)"/> does; no setting a file carries
    /// changes a material.
    /// </summary>
    /// <param name="path">Where the material is, relative to the asset root, with its label.</param>
    /// <param name="settings">How the file says it should be read.</param>
    /// <returns>The id the material will be known by.</returns>
    public MaterialId LoadMaterial(string path, ImportSettings settings)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);
        path = Reachable(path);

        ulong id;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_asset_load_material(_handle, path, Said(&settings), &id));
        }

        return new MaterialId(id);
    }

    /// <summary>How far along an image's load is.</summary>
    public AssetState StateOf(ImageId image) => StateOf(image.Value);

    /// <summary>
    /// How far along a mesh's load is, or <see cref="AssetState.NotLoaded"/> for one that was
    /// built rather than loaded.
    /// </summary>
    public AssetState StateOf(MeshId mesh) => StateOf(mesh.Value);

    /// <summary>
    /// How far along a material's description is loading, or <see cref="AssetState.NotLoaded"/> for one
    /// created from a <see cref="MaterialSpec"/>; the material itself exists and draws from the start.
    /// </summary>
    public AssetState StateOf(MaterialId material) => StateOf(material.Value);

    /// <summary>What file an image id was loaded from.</summary>
    public string PathOf(ImageId image) => PathOf(image.Value);

    /// <summary>
    /// What file a mesh was loaded from, or empty for one built from vertex data, which a scene can only
    /// name and its maker supply again.
    /// </summary>
    public string PathOf(MeshId mesh) => PathOf(mesh.Value);

    /// <summary>
    /// What file a material was loaded from, which a scene writes it as, or empty for one created from a
    /// <see cref="MaterialSpec"/>, which a scene writes as its numbers.
    /// </summary>
    public string PathOf(MaterialId material) => PathOf(material.Value);

    /// <summary>How far along any asset's load is, by its id whatever its kind.</summary>
    internal AssetState StateOfAsset(ulong asset) => StateOf(asset);

    /// <summary>Gives back one load of each asset a build or a prefab held; one gone already, Stop having put the world back, is passed over.</summary>
    internal void ReleaseHeld(IEnumerable<ulong> assets)
    {
        foreach (ulong asset in assets)
        {
            try
            {
                Release(asset);
            }
            catch (AbyssException)
            {
                // Let go of already: what Stop put back no longer counts this load.
            }
        }
    }

    private AssetState StateOf(ulong asset)
    {
        ThrowIfDisposed();

        uint state;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_asset_state(_handle, asset, &state));
        }

        return (AssetState)state;
    }

    private string PathOf(ulong asset)
    {
        ThrowIfDisposed();

        uint needed;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_asset_path(_handle, asset, null, 0, &needed));
        }

        if (needed <= 1)
        {
            return string.Empty;
        }

        Span<byte> bytes = needed <= 256 ? stackalloc byte[(int)needed] : new byte[needed];
        fixed (byte* buffer = bytes)
        {
            lock (_assets)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_asset_path(_handle, asset, buffer, needed, &needed));
            }
        }

        // The engine reports the bytes needed including the terminator; the string is what is
        // before it.
        return Encoding.UTF8.GetString(bytes[..(int)(needed - 1)]);
    }

    /// <summary>
    /// Creates a mesh from vertex data, crossing as spans in one call, and returns the id that names it.
    /// Checked here, where an error names the caller, not frames later inside wgpu.
    /// </summary>
    /// <exception cref="AbyssException">
    /// Assets are not enabled, or the vertex data cannot describe a mesh.
    /// </exception>
    public MeshId CreateMesh(in MeshData data)
    {
        ThrowIfDisposed();

        if (data.Positions.IsEmpty || data.Positions.Length % 3 != 0)
        {
            throw new ArgumentException(
                "Positions must be a whole number of x, y, z triples, and a mesh needs at least " +
                "one vertex.",
                nameof(data));
        }

        if (data.Normals.Length % 3 != 0 || data.Uvs.Length % 2 != 0 || data.Colors.Length % 4 != 0)
        {
            throw new ArgumentException(
                "Normals must be whole x, y, z triples, texture coordinates whole u, v pairs and colors whole r, g, b, a quadruples.",
                nameof(data));
        }

        ulong id;

        // Each attribute's count goes across with it: one vertex count for all would make a short
        // normals array an out-of-bounds read of managed memory, not an error.
        fixed (float* positions = data.Positions)
        fixed (float* normals = data.Normals)
        fixed (float* uvs = data.Uvs)
        fixed (float* colors = data.Colors)
        fixed (uint* colors32 = data.Colors32)
        fixed (uint* indices = data.Indices)
        {
            lock (_assets)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_mesh_create(
                        _handle,
                        positions,
                        (uint)(data.Positions.Length / 3),
                        normals,
                        (uint)(data.Normals.Length / 3),
                        uvs,
                        (uint)(data.Uvs.Length / 2),
                        colors,
                        (uint)(data.Colors.Length / 4),
                        colors32,
                        (uint)data.Colors32.Length,
                        indices,
                        (uint)data.Indices.Length,
                        &id));
            }
        }

        return new MeshId(id);
    }

    /// <summary>
    /// Replaces a mesh made by code with other vertex data, whole, under the same <see cref="MeshId"/>:
    /// every entity drawing it draws the new data from the next frame, its bounds worked out again, and
    /// a Mesh Collider 3D of it is made again at the next physics step. Any thread.
    /// <see cref="MeshRevision"/> counts the replacements.
    /// </summary>
    /// <exception cref="ArgumentException">The vertex data is not whole triples or pairs.</exception>
    /// <exception cref="AbyssException">
    /// The vertex data cannot describe a mesh, <paramref name="mesh"/> names none, or it is read from
    /// a file or is one of the engine's own shapes, which only a mesh of one's own replaces.
    /// </exception>
    public void UpdateMesh(MeshId mesh, in MeshData data)
    {
        ThrowIfDisposed();

        if (data.Positions.IsEmpty || data.Positions.Length % 3 != 0)
        {
            throw new ArgumentException(
                "Positions must be a whole number of x, y, z triples, and a mesh needs at least " +
                "one vertex.",
                nameof(data));
        }

        if (data.Normals.Length % 3 != 0 || data.Uvs.Length % 2 != 0 || data.Colors.Length % 4 != 0)
        {
            throw new ArgumentException(
                "Normals must be whole x, y, z triples, texture coordinates whole u, v pairs and colors whole r, g, b, a quadruples.",
                nameof(data));
        }

        // Each attribute's own count crosses with it, as CreateMesh's does.
        fixed (float* positions = data.Positions)
        fixed (float* normals = data.Normals)
        fixed (float* uvs = data.Uvs)
        fixed (float* colors = data.Colors)
        fixed (uint* colors32 = data.Colors32)
        fixed (uint* indices = data.Indices)
        {
            lock (_assets)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_mesh_update(
                        _handle,
                        mesh.Value,
                        positions,
                        (uint)(data.Positions.Length / 3),
                        normals,
                        (uint)(data.Normals.Length / 3),
                        uvs,
                        (uint)(data.Uvs.Length / 2),
                        colors,
                        (uint)(data.Colors.Length / 4),
                        colors32,
                        (uint)data.Colors32.Length,
                        indices,
                        (uint)data.Indices.Length));
            }
        }
    }

    /// <summary>
    /// How many times <paramref name="mesh"/>'s data has been replaced (<see cref="UpdateMesh"/>)
    /// since it was made: 0 for one never replaced, and for an id that names no mesh. Something made of
    /// a mesh at one revision - a collider's shape - is of another mesh at the next. Any thread.
    /// </summary>
    public uint MeshRevision(MeshId mesh)
    {
        ThrowIfDisposed();

        uint revision;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_mesh_revision(_handle, mesh.Value, &revision));
        }

        return revision;
    }

    /// <summary>Creates a material and returns the id that names it.</summary>
    /// <remarks>
    /// Start from <see cref="MaterialSpec.Default"/>, not <c>default</c>: a zeroed material is
    /// black and fully transparent.
    /// </remarks>
    public MaterialId CreateMaterial(MaterialSpec spec)
    {
        ThrowIfDisposed();

        ulong id;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_material_create(_handle, &spec, &id));
        }

        return new MaterialId(id);
    }

    /// <summary>
    /// What mesh and material an entity is drawn with, or <c>null</c> if it has none, or one the engine
    /// did not create, such as a plugin's, which has no id here.
    /// </summary>
    public (MeshId Mesh, MaterialId Material)? MeshOf(ulong entity)
    {
        ThrowIfDisposed();

        ulong mesh;
        ulong material;
        uint found;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_mesh(_handle, entity, &mesh, &material, &found));
        }

        return found == 0 ? null : (new MeshId(mesh), new MaterialId(material));
    }

    /// <summary>
    /// What a material was created from, as it was described: the caller's intent, kept by the engine,
    /// not whatever a system changed the material to since.
    /// </summary>
    /// <exception cref="AbyssException">No material has that id.</exception>
    public MaterialSpec SpecOf(MaterialId material)
    {
        ThrowIfDisposed();

        MaterialSpec spec;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_material_spec(_handle, material.Value, &spec));
        }

        return spec;
    }

    /// <summary>Changes a material that already exists, for everything drawn with it at once, as they share it.</summary>
    /// <remarks>
    /// The whole spec crosses in one call: start from <see cref="SpecOf"/> and change what you mean to.
    /// A material read from a file stops being the file's: <see cref="PathOf(MaterialId)"/> answers empty,
    /// so a scene records the numbers, and a load still waiting is canceled so it cannot undo the edit.
    /// </remarks>
    /// <param name="material">Which material.</param>
    /// <param name="spec">What it should be from now on.</param>
    /// <exception cref="AbyssException">
    /// No material has that id, the spec names a texture that does not exist, or its
    /// <see cref="MaterialSpec.AlphaMode"/> is not a mode this build names.
    /// </exception>
    public void UpdateMaterial(MaterialId material, MaterialSpec spec)
    {
        ThrowIfDisposed();

        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_material_update(_handle, material.Value, &spec));
        }
    }

    /// <summary>
    /// Makes a material that starts as a copy of another, sharing its textures, so one entity can look
    /// different: every entity drawn with a material shares it, so <see cref="UpdateMaterial"/> changes
    /// them all. A copy of a file's material keeps the file's path until it is changed.
    /// </summary>
    /// <remarks>
    /// <code>
    /// MaterialId shared = context.Assets.MaterialOf(cube)!.Value;
    /// MaterialId mine = context.Assets.CopyMaterial(shared);
    /// context.Assets.UpdateMaterial(mine, context.Assets.SpecOf(mine) with { BaseColor = new Color(1f, 0.2f, 0.2f) });
    /// context.Commands.SetMaterial(cube, mine);
    /// context.Assets.Release(mine);   // the cube keeps it, and it goes when the cube does
    /// </code>
    /// </remarks>
    /// <param name="material">The material to copy.</param>
    /// <returns>The copy's id.</returns>
    /// <exception cref="AbyssException">No material has that id, or it was released and is gone.</exception>
    public MaterialId CopyMaterial(MaterialId material)
    {
        ThrowIfDisposed();

        ulong copy;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_material_copy(_handle, material.Value, &copy));
        }

        return new MaterialId(copy);
    }

    /// <summary>
    /// What mesh an entity carries, material or no material, or <c>null</c> if it carries no
    /// <c>Mesh3d</c>: <c>default</c>, 0, for one holding a mesh the engine did not make, or none -
    /// as one added from Add Component holds.
    /// </summary>
    public MeshId? MeshCarried(ulong entity)
    {
        ThrowIfDisposed();

        ulong mesh;
        uint found;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_mesh_carried(_handle, entity, &mesh, &found));
        }

        return found == 0 ? null : new MeshId(mesh);
    }

    /// <summary>
    /// A mesh's corners and its triangles, three indices into them each, as the engine holds it,
    /// imported or made: what a collider of it is made of. <c>null</c> for a mesh not loaded yet, not
    /// drawn as a list of triangles, or whose data went to the renderer alone.
    /// </summary>
    /// <exception cref="AbyssException">The id names no mesh.</exception>
    public MeshGeometry? MeshGeometry(MeshId mesh)
    {
        ThrowIfDisposed();

        lock (_assets)
        {
            uint written;
            uint positionsTotal;
            uint indicesTotal;
            uint found;
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_mesh_geometry(_handle, mesh.Value, null, 0, &written, &positionsTotal, null, 0, &written, &indicesTotal, &found));
            if (found == 0)
            {
                return null;
            }

            var positions = new System.Numerics.Vector3[positionsTotal];
            uint[] indices = new uint[indicesTotal];
            fixed (System.Numerics.Vector3* corners = positions)
            {
                fixed (uint* triangles = indices)
                {
                    AbyssFfi.ThrowIfFailed(
                        AbyssFfi.abyss_mesh_geometry(_handle, mesh.Value, (float*)corners, positionsTotal, &written, &positionsTotal, triangles, indicesTotal, &written, &indicesTotal, &found));
                }
            }

            return new MeshGeometry(positions, indices);
        }
    }

    /// <summary>
    /// What material an entity is drawn with, mesh or no mesh, or <c>null</c> if it has none or one the
    /// engine did not make; see <see cref="MeshOf"/>.
    /// </summary>
    public MaterialId? MaterialOf(ulong entity)
    {
        ThrowIfDisposed();

        ulong material;
        uint found;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_material(_handle, entity, &material, &found));
        }

        return found == 0 ? null : new MaterialId(material);
    }

    /// <summary>
    /// Makes a render texture with no file: a picture a camera draws into, given to it with
    /// <see cref="WorldCameras.SetTexture"/>, which a material, a UI image or a sprite shows as it shows
    /// any image - a picture-in-picture, a split screen, a portrait. Empty until a camera draws into it.
    /// A <c>.rtex</c> file makes one the editor can name in a material and a camera's Target Texture.
    /// </summary>
    /// <param name="width">Pixels across, 1 to <see cref="Assets.LargestImage"/>.</param>
    /// <param name="height">Pixels down, 1 to <see cref="Assets.LargestImage"/>.</param>
    /// <param name="hdr">Whether it holds colors brighter than white, 16 bits a channel; 8 bits a channel in sRGB otherwise.</param>
    /// <param name="mipmaps">Whether it has mipmaps, made again from each picture its cameras draw, so it is smooth where it is shown small or far away; 16 bits a channel then.</param>
    /// <exception cref="AbyssException">A side is zero or larger than <see cref="Assets.LargestImage"/>.</exception>
    public ImageId CreateRenderTexture(int width, int height, bool hdr = false, bool mipmaps = false)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);

        ulong image;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_render_texture_create(_handle, (uint)width, (uint)height, hdr ? 1u : 0u, mipmaps ? 1u : 0u, &image));
        }

        return new ImageId(image);
    }

    /// <summary>Reads a render texture's <c>.rtex</c> file again, its picture made again in place for everything showing it.</summary>
    /// <remarks>What the editor does when it saves one. One nothing has loaded yet is left to be read when something does.</remarks>
    /// <param name="path">Relative to the asset root.</param>
    /// <exception cref="AbyssException">The path is not a render texture's, or it cannot be read; the picture made before is kept.</exception>
    public void ReloadRenderTexture(string path)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);

        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_render_texture_reload(_handle, path));
        }
    }

    /// <summary>
    /// Makes an image from 8-bit RGBA pixels, row by row from the top left: a picture a game draws itself,
    /// an ordinary image a material can take, changed in place by <see cref="UpdateImage"/>. The pixels are
    /// copied.
    /// </summary>
    /// <param name="width">Pixels across, 1 to <see cref="Assets.LargestImage"/>.</param>
    /// <param name="height">Pixels down, 1 to <see cref="Assets.LargestImage"/>.</param>
    /// <param name="rgba">Four bytes a pixel: red, green, blue, alpha.</param>
    /// <param name="color">Whether the numbers are colors somebody sees or data.</param>
    /// <exception cref="AbyssException">
    /// The pixels are not four bytes for each of <paramref name="width"/> by
    /// <paramref name="height"/>, or a side is zero or larger than <see cref="Assets.LargestImage"/>.
    /// </exception>
    public ImageId CreateImage(int width, int height, ReadOnlySpan<byte> rgba, ImageColor color = ImageColor.Srgb)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);

        ulong image;
        fixed (byte* pixels = rgba)
        {
            lock (_assets)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_image_create(
                        _handle,
                        (uint)width,
                        (uint)height,
                        pixels,
                        (ulong)rgba.Length,
                        (uint)color,
                        &image));
            }
        }

        return new ImageId(image);
    }

    /// <summary>
    /// Gives an image new 8-bit RGBA pixels, in place, for every material using it. The size may change;
    /// its color space and how it is drawn (<see cref="SetImageSampling"/>) stay, mipmaps made again. An
    /// image read from a file stops being the file's: <see cref="PathOf(ImageId)"/> answers empty.
    /// </summary>
    /// <exception cref="AbyssException">
    /// The pixels are not a whole image of that size, no image has that id, or it is a file still
    /// being read, whose bytes would land on top of these a frame later.
    /// </exception>
    public void UpdateImage(ImageId image, int width, int height, ReadOnlySpan<byte> rgba)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);

        fixed (byte* pixels = rgba)
        {
            lock (_assets)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_image_update(
                        _handle,
                        image.Value,
                        (uint)width,
                        (uint)height,
                        pixels,
                        (ulong)rgba.Length));
            }
        }
    }

    /// <summary>
    /// Tells an image made from pixels how to be drawn: its filter and wrap, and mipmaps made of its
    /// pixels - each the average of the two by two above it, in light, weighted by how much shows,
    /// so a cut-out's clear texels do not darken its edges. Kept for every pixels
    /// <see cref="UpdateImage"/> gives it after, its mipmaps made of them again; an image made from
    /// pixels starts blended, tiled and with no mipmaps.
    /// </summary>
    /// <exception cref="AbyssException">
    /// No image has that id, it is a file still being read, it was read from a file (whose import
    /// settings say how it is drawn), or the filter, wrap or anisotropy is none there is.
    /// </exception>
    public void SetImageSampling(ImageId image, ImageSampling sampling)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfNegative(sampling.MipLevels, nameof(sampling));
        ArgumentOutOfRangeException.ThrowIfNegative(sampling.Anisotropy, nameof(sampling));

        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_image_set_sampling(
                    _handle,
                    image.Value,
                    (uint)sampling.Filter,
                    (uint)sampling.Wrap,
                    (uint)sampling.Anisotropy,
                    (uint)sampling.MipLevels));
        }
    }

    /// <summary>
    /// An image's pixels, its first level, four bytes a texel: a texture a game composes into
    /// another, or reads a map out of. A compressed import is decoded from its blocks, so what is
    /// read is what is drawn, in the editor and in a built game alike - import a texture
    /// Uncompressed to read the very pixels it was painted with. One channel reads as its red.
    /// </summary>
    /// <exception cref="AbyssException">
    /// No image has that id, or it is still being read - await
    /// <see cref="GameCode.Loaded(ImageId)"/> first.
    /// </exception>
    public ImagePixels PixelsOf(ImageId image)
    {
        ThrowIfDisposed();

        lock (_assets)
        {
            uint needed;
            uint width;
            uint height;
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_image_pixels(_handle, image.Value, null, 0, &needed, &width, &height));

            byte[] rgba = new byte[needed];
            fixed (byte* output = rgba)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_image_pixels(_handle, image.Value, output, needed, &needed, &width, &height));
            }

            return new ImagePixels((int)width, (int)height, rgba);
        }
    }

    /// <summary>
    /// Lets go of a mesh: the world stops keeping it, and it goes as the frame ends once nothing is drawn
    /// with it, after which its id is refused and <see cref="StateOf(MeshId)"/> says
    /// <see cref="AssetState.Unloaded"/>. So a level lets go of what it loaded, and what another draws stays.
    /// </summary>
    /// <exception cref="AbyssException">It was let go of already, or the world never gave out that id.</exception>
    public void Release(MeshId mesh) => Release(mesh.Value);

    /// <summary>
    /// Lets go of a material, which stays while anything is drawn with it (<see cref="Release(MeshId)"/>):
    /// a copy put on an entity and let go of at once goes with the entity. See <see cref="CopyMaterial"/>.
    /// </summary>
    /// <exception cref="AbyssException">It was let go of already, or the world never gave out that id.</exception>
    public void Release(MaterialId material) => Release(material.Value);

    /// <summary>Lets go of an image: it stays while a material uses it. See <see cref="Release(MeshId)"/>.</summary>
    /// <exception cref="AbyssException">It was let go of already, or the world never gave out that id.</exception>
    public void Release(ImageId image) => Release(image.Value);

    private void Release(ulong asset)
    {
        ThrowIfDisposed();

        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_asset_release(_handle, asset));
        }
    }

    /// <summary>
    /// Gives a mesh a name, by which a scene refers to it from outside this process: a mesh made by code
    /// is in no file and its id means nothing elsewhere, so whoever assembles the world supplies it by name.
    /// </summary>
    /// <exception cref="AbyssException">
    /// No mesh has that id, or the name is empty, or it is one of the engine's own primitives' names -
    /// <c>Cube</c>, <c>Sphere</c>, <c>Capsule</c>, <c>Cylinder</c>, <c>Plane</c>, <c>Quad</c> - which a
    /// scene finds the engine's by (<see cref="MeshByName"/>).
    /// </exception>
    public void NameMesh(string name, MeshId mesh)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(name);

        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_mesh_set_name(_handle, name, mesh.Value));
        }
    }

    /// <summary>
    /// The mesh a name refers to, or <c>null</c>, which a scene's load reports. The engine's primitives,
    /// <c>Cube</c>, <c>Sphere</c>, <c>Capsule</c>, <c>Cylinder</c>, <c>Plane</c> and <c>Quad</c>, are always
    /// given in a world with assets, so a scene naming one opens anywhere.
    /// </summary>
    public MeshId? MeshByName(string name)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(name);

        ulong mesh;
        uint found;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_mesh_by_name(_handle, name, &mesh, &found));
        }

        return found == 0 ? null : new MeshId(mesh);
    }

    /// <summary>What a mesh is called, or <c>null</c> if nothing named it.</summary>
    public string? NameOfMesh(MeshId mesh)
    {
        ThrowIfDisposed();

        uint needed;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_mesh_name(_handle, mesh.Value, null, 0, &needed));
        }

        if (needed <= 1)
        {
            return null;
        }

        Span<byte> bytes = needed <= 256 ? stackalloc byte[(int)needed] : new byte[needed];
        fixed (byte* buffer = bytes)
        {
            lock (_assets)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_mesh_name(_handle, mesh.Value, buffer, needed, &needed));
            }
        }

        return Encoding.UTF8.GetString(bytes[..(int)(needed - 1)]);
    }

    /// <summary>
    /// The image of one of the engine's shapes, <c>Square</c>, <c>Circle</c>, <c>Capsule</c>, <c>Triangle</c>
    /// or <c>Hexagon</c>, white and 128 pixels across, made when first asked for; <c>null</c> for any other name.
    /// </summary>
    public ImageId? ImageByName(string name)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(name);

        ulong image;
        uint found;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_image_by_name(_handle, name, &image, &found));
        }

        return found == 0 ? null : new ImageId(image);
    }

    /// <summary>What an image is called - the name of the engine's shape it is - or <c>null</c>.</summary>
    public string? NameOfImage(ImageId image)
    {
        ThrowIfDisposed();

        uint needed;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_image_name(_handle, image.Value, null, 0, &needed));
        }

        if (needed <= 1)
        {
            return null;
        }

        Span<byte> bytes = needed <= 256 ? stackalloc byte[(int)needed] : new byte[needed];
        fixed (byte* buffer = bytes)
        {
            lock (_assets)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_image_name(_handle, image.Value, buffer, needed, &needed));
            }
        }

        return Encoding.UTF8.GetString(bytes[..(int)(needed - 1)]);
    }

    /// <summary>
    /// What image an entity's sprite draws, or <c>null</c> if it carries no <c>Sprite</c>:
    /// <c>default</c>, 0, for none, and for one the engine did not make or read.
    /// </summary>
    public ImageId? SpriteImage(ulong entity)
    {
        ThrowIfDisposed();

        ulong image;
        uint found;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_sprite_image(_handle, entity, &image, &found));
        }

        return found == 0 ? null : new ImageId(image);
    }

    /// <summary>
    /// The size an entity's sprite takes from its image, in world units, whatever size it is given -
    /// the pixels of its rectangle of the image, its cell of an atlas, or the whole image, over the
    /// image's Pixels Per Unit; zero for an image not read yet - or <c>null</c> if it carries no
    /// <c>Sprite</c>.
    /// </summary>
    public System.Numerics.Vector2? SpriteSize(ulong entity)
    {
        ThrowIfDisposed();

        float* size = stackalloc float[2];
        uint found;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_sprite_size(_handle, entity, size, &found));
        }

        return found == 0 ? null : new System.Numerics.Vector2(size[0], size[1]);
    }

    /// <summary>
    /// Has an entity's sprite draw <paramref name="image"/>, <c>default</c> for none, giving it a
    /// <c>Sprite</c> if it carries none; the sprite's color, size and the rest stay. False where the
    /// entity is gone.
    /// </summary>
    public bool SetSpriteImage(ulong entity, ImageId image)
    {
        ThrowIfDisposed();

        uint found;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_set_sprite_image(_handle, entity, image.Value, &found));
        }

        return found != 0;
    }
}
