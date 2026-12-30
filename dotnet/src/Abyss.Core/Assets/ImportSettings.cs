using System.Runtime.InteropServices;

namespace Abyss.Core;

/// <summary>What to do about the axes a model file was authored in.</summary>
/// <remarks>
/// glTF is +Z forward; this engine, following Bevy, is -Z forward.
/// </remarks>
public enum ImportAxes : uint
{
    /// <summary>Leave the file's axes alone, which is what this engine has always done.</summary>
    AsFile = 0,

    /// <summary>Turn the geometry into the engine's convention as it is read.</summary>
    Convert = 1,
}

/// <summary>What the numbers in an image file mean.</summary>
/// <remarks>
/// A base color holds colors encoded for an eye; a normal, roughness or mask map holds numbers a shader
/// computes with. No image format records which, and reading one as the other is the common mistake.
/// </remarks>
public enum ImportColor : uint
{
    /// <summary>Let the format decide, which is sRGB for everything the engine cannot tell.</summary>
    AsFormat = 0,

    /// <summary>Color somebody chose: the bytes are sRGB-encoded and the hardware decodes them.</summary>
    Srgb = 1,

    /// <summary>Numbers a shader reads: the bytes are the values, untouched.</summary>
    Linear = 2,
}

/// <summary>How a texture is sampled when a pixel covers more or fewer than one texel.</summary>
public enum ImportFilter : uint
{
    /// <summary>Nothing said, which is <see cref="Bilinear"/>.</summary>
    Default = 0,

    /// <summary>The nearest texel and the nearest mipmap: what pixel art wants and smoothing destroys.</summary>
    Point = 1,

    /// <summary>Blended between texels, and the nearest mipmap.</summary>
    Bilinear = 2,

    /// <summary>Blended between texels and between mipmaps.</summary>
    Trilinear = 3,
}

/// <summary>What a texture does outside its own edges.</summary>
public enum ImportWrap : uint
{
    /// <summary>Nothing said, which is <see cref="Repeat"/>.</summary>
    Default = 0,

    /// <summary>The edge texel goes on for ever.</summary>
    Clamp = 1,

    /// <summary>The texture tiles.</summary>
    Repeat = 2,

    /// <summary>The texture tiles, flipped every other time.</summary>
    Mirror = 3,
}

/// <summary>Whether an imported texture has a mipmap chain.</summary>
public enum ImportMipmaps : uint
{
    /// <summary>Nothing said, which is <see cref="On"/>.</summary>
    Default = 0,

    /// <summary>Every level down to one texel.</summary>
    On = 1,

    /// <summary>The texture as it is and nothing smaller: a sprite's or an interface's, drawn at its size.</summary>
    Off = 2,
}

/// <summary>How each mipmap is made from the one above it.</summary>
public enum ImportMipFilter : uint
{
    /// <summary>Nothing said, which is <see cref="Box"/>.</summary>
    Default = 0,

    /// <summary>The average of each two by two: soft, and what most textures want.</summary>
    Box = 1,

    /// <summary>A Kaiser-windowed sinc: sharper as it shrinks, at a little ringing.</summary>
    Kaiser = 2,
}

/// <summary>What a texture is for, which decides how its numbers are read and what it is imported as.</summary>
public enum ImportTextureType : uint
{
    /// <summary>A picture: color as its sRGB setting says.</summary>
    Default = 0,

    /// <summary>A normal map: numbers, whatever its sRGB setting says.</summary>
    NormalMap = 1,

    /// <summary>A sprite or an interface's picture: color, drawn at its size, so no mipmaps and clamped as it starts.</summary>
    Sprite = 2,

    /// <summary>One channel, its red, as numbers, a byte a texel: a mask, a height, a roughness.</summary>
    SingleChannel = 3,

    /// <summary>
    /// A sky: the six faces of a cube texture, cut from a panorama twice as wide as it is tall, a cross
    /// of faces or a strip of six, and kept as light brighter than white where the file holds it.
    /// </summary>
    Cubemap = 4,
}

/// <summary>Whether a texture is flat or a volume.</summary>
public enum ImportShape : uint
{
    /// <summary>A 2D texture.</summary>
    Flat = 0,

    /// <summary>
    /// A 3D texture: its slices laid out in its image in a grid of <see cref="ImportSettings.Columns"/> by
    /// <see cref="ImportSettings.Rows"/>, left to right and then top to bottom, the first at the top left.
    /// Imported as it is, neither scaled, compressed nor given mipmaps; its Texture Type Default or Single
    /// Channel.
    /// </summary>
    Volume = 1,
}

/// <summary>Whether an imported texture is block-compressed, and how well.</summary>
/// <remarks>
/// Kept on the GPU in 4x4 texel blocks of fixed size, decoded as sampled: a quarter or an eighth of the
/// memory, at some detail. The format follows from its type and whether it has alpha.
/// </remarks>
public enum ImportCompression : uint
{
    /// <summary>Nothing said, which is <see cref="NormalQuality"/>.</summary>
    Default = 0,

    /// <summary>Every texel as it was made, four bytes each, or one for a single channel.</summary>
    Uncompressed = 1,

    /// <summary>The smallest format for the texture: on a desktop the one <see cref="NormalQuality"/> picks, and on a phone ASTC 8x8.</summary>
    LowQuality = 2,

    /// <summary>BC1 for color, BC3 with alpha, BC5 for a normal map, BC4 for a single channel; on a phone ASTC 6x6, or 4x4 for a normal map, a sprite and a texture drawn by its nearest texel.</summary>
    NormalQuality = 3,

    /// <summary>BC7 for color, with alpha or without: BC3's memory, nearer the picture; on a phone ASTC 4x4.</summary>
    HighQuality = 4,
}

/// <summary>How big each number of an imported mesh's index buffer is: its Index Format.</summary>
public enum ImportIndexFormat : uint
{
    /// <summary>Two bytes where every vertex can be named in them, 65,535 vertices or fewer, and four where not.</summary>
    Auto = 0,

    /// <summary>Two bytes, for every mesh they can name every vertex of; four for a mesh they cannot.</summary>
    UInt16 = 1,

    /// <summary>Four bytes, whatever the mesh.</summary>
    UInt32 = 2,
}

/// <summary>Where an imported mesh's normals come from: its Normals.</summary>
public enum ImportNormals : uint
{
    /// <summary>Nothing said, which is <see cref="Import"/>.</summary>
    Default = 0,

    /// <summary>The file's, or calculated as <see cref="Calculate"/> calculates them for a mesh that has none.</summary>
    Import = 1,

    /// <summary>Calculated, whatever the file has: smooth across an edge whose faces meet flatter than the smoothing angle.</summary>
    Calculate = 2,

    /// <summary>None: a mesh drawn unlit needs none.</summary>
    None = 3,
}

/// <summary>Where an imported mesh's blend shapes' turns of its normals come from: its Blend Shape Normals.</summary>
public enum ImportShapeNormals : uint
{
    /// <summary>Nothing said, which is <see cref="Import"/>.</summary>
    Default = 0,

    /// <summary>The file's, or calculated as <see cref="Calculate"/> calculates them for a shape the file gives none, or where the mesh's own normals are calculated.</summary>
    Import = 1,

    /// <summary>Calculated from where each shape moves the vertices, whatever the file has.</summary>
    Calculate = 2,

    /// <summary>None: a shape moves the vertices and is lit as the mesh is.</summary>
    None = 3,
}

/// <summary>Where an imported mesh's tangents come from: its Tangents.</summary>
public enum ImportTangents : uint
{
    /// <summary>Nothing said, which is <see cref="Import"/>.</summary>
    Default = 0,

    /// <summary>The file's, or calculated by MikkTSpace for a mesh that has none.</summary>
    Import = 1,

    /// <summary>Calculated by MikkTSpace, whatever the file has.</summary>
    Calculate = 2,

    /// <summary>None: sixteen bytes a vertex fewer, for a mesh nothing normal-mapped is drawn on.</summary>
    None = 3,
}

/// <summary>
/// How one file should be imported, as twenty-five numbers.
/// </summary>
/// <remarks>
/// <para>
/// These belong to the file, not to whoever loads it: a glTF is +Z forward, and a PNG may hold a color
/// or a number a shader reads without saying which. Each has one answer for every load, by a game,
/// the editor or a scene years later, so it is stored beside the file.
/// </para>
/// <para>
/// Zero means "not set" in every field; <see cref="NothingSaid"/> is a file nobody configured. For a
/// model that means the file's scale, the index size each mesh needs, its own normals and tangents
/// (generated where missing), and 60 degrees for calculated normals. For an image: box-filtered
/// mipmaps, at most <see cref="DefaultMaxSize"/>, bilinear, tiling, compressed at normal quality. The
/// engine fills these in, so a sidecar holds only what was chosen.
/// </para>
/// <para>
/// It matches the engine's <c>ImportSettings</c>: twenty-five <c>uint</c>s in this order, a hundred
/// bytes, passed by value as a <see cref="MaterialSpec"/> is, since Bevy's loader settings are Rust
/// types of options and strings C# cannot write.
/// </para>
/// </remarks>
/// <param name="Axes">How to handle a model's axes. Models only.</param>
/// <param name="Color">What an image's values mean. Images only.</param>
/// <param name="Filter">How an image is sampled. Images only.</param>
/// <param name="Wrap">What an image does past its left and right edges, and a 3D texture past its first and last slices; past its top and bottom too, unless <paramref name="WrapV"/> says otherwise. Images only.</param>
/// <param name="Mipmaps">Whether an imported image has mipmaps. Images only.</param>
/// <param name="MipFilter">How each mipmap is made. Images only.</param>
/// <param name="MaxSize">The longest side an imported image may have, a power of two from 32 to 8192, or zero for <see cref="DefaultMaxSize"/>. Images only.</param>
/// <param name="Aniso">How many samples a slanted surface may take, 1 to 16, or zero for one. Images only.</param>
/// <param name="TextureType">What an image is for. Images only.</param>
/// <param name="Compression">Whether an imported image is block-compressed, and at what quality. Images only.</param>
/// <param name="Scale">The Scale Factor applied to a model's positions, as the bits of a positive <c>float</c>, or zero for one; see <see cref="ScaleFactor"/>. Models only.</param>
/// <param name="IndexFormat">The size of each index in an imported mesh's index buffer. Models only.</param>
/// <param name="Normals">Where an imported mesh's normals come from. Models only.</param>
/// <param name="SmoothingAngle">The Smoothing Angle for calculated normals, as whole degrees plus one so that zero means 60 degrees; see <see cref="SmoothingDegrees"/>. Models only.</param>
/// <param name="Tangents">Where an imported mesh's tangents come from. Models only.</param>
/// <param name="PreserveHierarchy">Whether a model's prefab keeps its own root, named after the file, above the file's single top node (one) or makes that node its root (zero); see <see cref="KeepsHierarchy"/>. Models only, read by the prefab, not the mesh import.</param>
/// <param name="BlendShapes">Whether a model's blend shapes (glTF morph targets) are imported (zero or one) or left out (two); see <see cref="ImportsBlendShapes"/>. Models only.</param>
/// <param name="BlendShapeNormals">Where the normal offsets of a model's blend shapes come from. Models only.</param>
/// <param name="CastShadows">Whether a model's meshes cast shadows (zero or one) or not (<see cref="Off"/>); see <see cref="CastsShadows"/>. Models only, read by the prefab, not the mesh import.</param>
/// <param name="ReceiveShadows">Whether shadows fall on a model's meshes (zero or one) or not (<see cref="Off"/>); see <see cref="ReceivesShadows"/>. Models only, read by the prefab, not the mesh import.</param>
/// <param name="ImportCameras">Whether a model's cameras are imported (zero or one) or left out (<see cref="Off"/>); see <see cref="ImportsCameras"/>. Models only.</param>
/// <param name="Shape">Whether an image is imported flat or as a 3D texture. Images only.</param>
/// <param name="Columns">How many slices across a 3D texture's image holds, 1 to <see cref="MostSlicesAcross"/>, or zero for one. Images only.</param>
/// <param name="Rows">How many rows of slices a 3D texture's image holds, 1 to <see cref="MostSlicesAcross"/>, or zero for one. Images only.</param>
/// <param name="WrapV">What an image does past its top and bottom edges, or <see cref="ImportWrap.Default"/> for what <paramref name="Wrap"/> says. Images only.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct ImportSettings(
    ImportAxes Axes,
    ImportColor Color,
    ImportFilter Filter,
    ImportWrap Wrap,
    ImportMipmaps Mipmaps = ImportMipmaps.Default,
    ImportMipFilter MipFilter = ImportMipFilter.Default,
    uint MaxSize = 0,
    uint Aniso = 0,
    ImportTextureType TextureType = ImportTextureType.Default,
    ImportCompression Compression = ImportCompression.Default,
    uint Scale = 0,
    ImportIndexFormat IndexFormat = ImportIndexFormat.Auto,
    ImportNormals Normals = ImportNormals.Default,
    uint SmoothingAngle = 0,
    ImportTangents Tangents = ImportTangents.Default,
    uint PreserveHierarchy = 0,
    uint BlendShapes = 0,
    ImportShapeNormals BlendShapeNormals = ImportShapeNormals.Default,
    uint CastShadows = 0,
    uint ReceiveShadows = 0,
    uint ImportCameras = 0,
    ImportShape Shape = ImportShape.Flat,
    uint Columns = 0,
    uint Rows = 0,
    ImportWrap WrapV = ImportWrap.Default)
{
    /// <summary>What <see cref="CastShadows"/>, <see cref="ReceiveShadows"/> and <see cref="ImportCameras"/> hold when they are off.</summary>
    public const uint Off = 2;

    /// <summary>What <see cref="BlendShapes"/> holds for a model whose blend shapes are left out.</summary>
    public const uint LeaveOutBlendShapes = 2;

    /// <summary>The longest side an image is imported at when nothing was said.</summary>
    public const uint DefaultMaxSize = 2048;

    /// <summary>The most columns, or rows, of slices a 3D texture's image may hold.</summary>
    public const uint MostSlicesAcross = 256;

    /// <summary>The angle normals are smoothed up to when nothing was said.</summary>
    public const uint DefaultSmoothingDegrees = 60;

    /// <summary>What a model's positions are multiplied by, what was not said filled in.</summary>
    public float ScaleFactor => Scale == 0 ? 1f : BitConverter.UInt32BitsToSingle(Scale);

    /// <summary>The angle, in whole degrees, normals are smoothed up to, what was not said filled in.</summary>
    public uint SmoothingDegrees => SmoothingAngle == 0 ? DefaultSmoothingDegrees : SmoothingAngle - 1;

    /// <summary>A Scale Factor as <see cref="Scale"/> holds it: one is nothing said.</summary>
    public static uint ScaleOf(float factor) => factor == 1f ? 0 : BitConverter.SingleToUInt32Bits(factor);

    /// <summary>A Smoothing Angle in whole degrees as <see cref="SmoothingAngle"/> holds it: 60 degrees is nothing said.</summary>
    public static uint SmoothingOf(uint degrees) => degrees == DefaultSmoothingDegrees ? 0 : degrees + 1;

    /// <summary>The Max Sizes a texture can be imported at, smallest first.</summary>
    public static IReadOnlyList<uint> MaxSizes { get; } = [32, 64, 128, 256, 512, 1024, 2048, 4096, 8192];

    /// <summary>The settings of a file nobody has configured.</summary>
    public static ImportSettings NothingSaid => default;

    /// <summary>Whether these settings say anything at all.</summary>
    public bool SaysNothing => this == default;

    /// <summary>Whether a model's prefab keeps a root of its own above the one node at the top of its file.</summary>
    public bool KeepsHierarchy => PreserveHierarchy != 0;

    /// <summary>Whether a model's meshes' blend shapes are imported: unless they are left out.</summary>
    public bool ImportsBlendShapes => BlendShapes != LeaveOutBlendShapes;

    /// <summary>Whether a model's meshes cast shadows: unless Cast Shadows is off, which its prefab says.</summary>
    public bool CastsShadows => CastShadows != Off;

    /// <summary>Whether shadows fall on a model's meshes: unless Receive Shadows is off, which its prefab says.</summary>
    public bool ReceivesShadows => ReceiveShadows != Off;

    /// <summary>Whether a model's cameras are imported: unless they are left out.</summary>
    public bool ImportsCameras => ImportCameras != Off;

    /// <summary>Whether anything here has anything to do with a model.</summary>
    public bool TouchesModels => MeshSettings() != default || KeepsHierarchy || !CastsShadows || !ReceivesShadows;

    /// <summary>Whether anything here has anything to do with an image.</summary>
    public bool TouchesImages => this with
    {
        Axes = ImportAxes.AsFile,
        Scale = 0,
        IndexFormat = ImportIndexFormat.Auto,
        Normals = ImportNormals.Default,
        SmoothingAngle = 0,
        Tangents = ImportTangents.Default,
        PreserveHierarchy = 0,
        BlendShapes = 0,
        BlendShapeNormals = ImportShapeNormals.Default,
        CastShadows = 0,
        ReceiveShadows = 0,
        ImportCameras = 0,
    } != default;

    /// <summary>
    /// The settings that change a model's imported meshes, defaults spelled out, so two that differ only
    /// in how they say it are one import.
    /// </summary>
    /// <remarks>
    /// The angle counts unless normals are left out: a mesh whose file has none gets them calculated with it.
    /// </remarks>
    public ImportSettings MeshSettings() => new(
        Axes,
        default,
        default,
        default,
        Scale: ScaleOf(ScaleFactor),
        IndexFormat: IndexFormat,
        Normals: Normals == ImportNormals.Import ? ImportNormals.Default : Normals,
        SmoothingAngle: Normals == ImportNormals.None ? 0 : SmoothingOf(SmoothingDegrees),
        Tangents: Tangents == ImportTangents.Import ? ImportTangents.Default : Tangents,
        BlendShapes: ImportsBlendShapes ? 0 : LeaveOutBlendShapes,
        BlendShapeNormals: !ImportsBlendShapes || Normals == ImportNormals.None || BlendShapeNormals == ImportShapeNormals.Import ? ImportShapeNormals.Default : BlendShapeNormals,
        ImportCameras: ImportsCameras ? 0 : Off);

    /// <summary>Whether an imported image's colors are sRGB-encoded: everything but numbers.</summary>
    /// <remarks>A normal map and a single channel are numbers whatever their color setting says.</remarks>
    public bool Srgb => Color != ImportColor.Linear && TextureType is not (ImportTextureType.NormalMap or ImportTextureType.SingleChannel);

    /// <summary>Whether an imported image has its mipmaps.</summary>
    public bool HasMipmaps => Mipmaps != ImportMipmaps.Off;

    /// <summary>The longest side an imported image may have, what was not said filled in.</summary>
    public uint LongestSide => MaxSize == 0 ? DefaultMaxSize : MaxSize;

    /// <summary>Whether an imported image is block-compressed.</summary>
    public bool IsCompressed => Compression != ImportCompression.Uncompressed;

    /// <summary>Whether an image is imported as a 3D texture.</summary>
    public bool IsVolume => Shape == ImportShape.Volume;

    /// <summary>How many slices across a 3D texture's image holds, what was not said filled in.</summary>
    public uint SlicesAcross => Math.Max(Columns, 1);

    /// <summary>How many rows of slices a 3D texture's image holds, what was not said filled in.</summary>
    public uint SliceRows => Math.Max(Rows, 1);

    /// <summary>
    /// The settings that change an imported image's pixels, so two that differ only in filtering share
    /// one import, drawn two ways.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>The wraps count while there are mipmaps, since each level is made wrapping at its edges as the texture does, so a tiling texture's smaller levels still tile; down is said only where it differs from across.</item>
    /// <item>Normal map counts once compressed (two channels, where linear color has three), and compression only where it picks a different format: low quality is currently normal quality, and high quality is BC7 for color only.</item>
    /// <item>A cubemap's are its own: always RGB9E5 whatever its compression, and sampled across face edges whatever its wrap.</item>
    /// <item>A 3D texture's are its grid, its type and whether it is sRGB: it is never scaled, compressed or given mipmaps.</item>
    /// </list>
    /// </remarks>
    public ImportSettings PixelSettings()
    {
        if (IsVolume)
        {
            return new(
                ImportAxes.AsFile,
                Srgb ? ImportColor.AsFormat : ImportColor.Linear,
                ImportFilter.Default,
                ImportWrap.Default,
                TextureType: TextureType == ImportTextureType.SingleChannel ? ImportTextureType.SingleChannel : ImportTextureType.Default,
                Shape: ImportShape.Volume,
                Columns: SlicesAcross,
                Rows: SliceRows);
        }

        bool cube = TextureType == ImportTextureType.Cubemap;
        ImportTextureType type = TextureType switch
        {
            ImportTextureType.SingleChannel => ImportTextureType.SingleChannel,
            ImportTextureType.Cubemap => ImportTextureType.Cubemap,
            ImportTextureType.NormalMap when IsCompressed => ImportTextureType.NormalMap,
            _ => ImportTextureType.Default,
        };
        ImportCompression compression = Compression switch
        {
            _ when cube => ImportCompression.Default,
            ImportCompression.Uncompressed => ImportCompression.Uncompressed,
            ImportCompression.HighQuality when type == ImportTextureType.Default => ImportCompression.HighQuality,
            _ => ImportCompression.Default,
        };

        ImportWrap across = Wrap is ImportWrap.Clamp or ImportWrap.Mirror ? Wrap : ImportWrap.Repeat;
        ImportWrap down = WrapV is ImportWrap.Clamp or ImportWrap.Repeat or ImportWrap.Mirror ? WrapV : across;
        bool wraps = !cube && HasMipmaps;

        return new(
            ImportAxes.AsFile,
            Srgb ? ImportColor.AsFormat : ImportColor.Linear,
            ImportFilter.Default,
            wraps && across != ImportWrap.Repeat ? across : ImportWrap.Default,
            HasMipmaps ? ImportMipmaps.Default : ImportMipmaps.Off,
            MipFilter == ImportMipFilter.Kaiser ? ImportMipFilter.Kaiser : ImportMipFilter.Default,
            LongestSide == DefaultMaxSize ? 0 : LongestSide,
            0,
            type,
            compression,
            WrapV: wraps && down != across ? down : ImportWrap.Default);
    }

    /// <summary>
    /// The settings that change an imported image's pixels on the GPUs <paramref name="target"/> names:
    /// a desktop's as <see cref="PixelSettings()"/> says; on a phone's those, and what picks the ASTC
    /// block it takes besides - its compression at every quality, and whether it is a sprite or a
    /// normal map, or is drawn by its nearest texel, each of which keeps its size at normal quality.
    /// </summary>
    /// <param name="target">What it is imported for.</param>
    public ImportSettings PixelSettings(ImportTarget target)
    {
        ImportSettings pixels = PixelSettings();
        if (target.Gpu == ImportGpu.Desktop || TextureType == ImportTextureType.Cubemap || IsVolume)
        {
            // A cubemap is the same RGB9E5 on a phone's GPU, and a 3D texture as uncompressed: ASTC's
            // block never picks either.
            return pixels;
        }

        return pixels with
        {
            Filter = Filter == ImportFilter.Point ? ImportFilter.Point : ImportFilter.Default,
            TextureType = TextureType is ImportTextureType.Sprite or ImportTextureType.NormalMap or ImportTextureType.SingleChannel ? TextureType : ImportTextureType.Default,
            Compression = Compression == ImportCompression.NormalQuality ? ImportCompression.Default : Compression,
        };
    }
}
