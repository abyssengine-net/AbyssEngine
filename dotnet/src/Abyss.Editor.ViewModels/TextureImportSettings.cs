using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>A texture's Wrap Mode: one wrap both ways, or each way its own.</summary>
public enum TextureWrapMode
{
    /// <summary>It tiles both ways.</summary>
    Repeat,

    /// <summary>Its edge texels go on for ever both ways.</summary>
    Clamp,

    /// <summary>It tiles both ways, flipped every other time.</summary>
    Mirror,

    /// <summary>Across as its U says, and down as its V says.</summary>
    PerAxis,
}

/// <summary>One of a texture's import settings, as the inspector asks whether files picked together differ in it.</summary>
public enum TextureSetting
{
    /// <summary>Texture Type.</summary>
    TextureType,

    /// <summary>Texture Shape.</summary>
    Shape,

    /// <summary>A 3D texture's Columns.</summary>
    Columns,

    /// <summary>A 3D texture's Rows.</summary>
    Rows,

    /// <summary>Sprite Mode.</summary>
    SpriteMode,

    /// <summary>Pixels Per Unit.</summary>
    PixelsPerUnit,

    /// <summary>sRGB (Color Texture).</summary>
    Srgb,

    /// <summary>Generate Mipmaps.</summary>
    GenerateMipmaps,

    /// <summary>Mipmap Filtering.</summary>
    MipFilter,

    /// <summary>Filter Mode.</summary>
    Filter,

    /// <summary>Aniso Level.</summary>
    Aniso,

    /// <summary>Wrap Mode.</summary>
    WrapMode,

    /// <summary>Wrap Mode's U, under Per Axis.</summary>
    WrapU,

    /// <summary>Wrap Mode's V, under Per Axis.</summary>
    WrapV,

    /// <summary>Max Size.</summary>
    MaxSize,

    /// <summary>Compression.</summary>
    Compression,

    /// <summary>A platform's Override switch.</summary>
    Override,

    /// <summary>A phone's Format.</summary>
    Format,
}

/// <summary>
/// A texture's import settings as the inspector edits them: one file's (<see cref="ImportViewModel"/>),
/// or several files' at once (<see cref="ImportsViewModel"/>), which may differ in any of them.
/// </summary>
/// <remarks>
/// Read, a setting is the first file's; written, it is every file's. Apply writes down every file
/// whose settings changed, and Revert puts every one back.
/// </remarks>
public interface ITextureImportSettings : IImportSettings
{
    /// <summary>What the texture is for; changed, it takes the settings that type starts with.</summary>
    ImportTextureType TextureType { get; set; }

    /// <summary>Whether Texture Shape means anything: an image of the Default or Single Channel type, every one of them.</summary>
    bool ShowsShape { get; }

    /// <summary>Whether the image is a flat texture or a 3D texture; changed to 3D, its grid is read from the image where it can be.</summary>
    ImportShape Shape { get; set; }

    /// <summary>How many slices across a 3D texture's image holds, 1 to <see cref="ImportSettings.MostSlicesAcross"/>.</summary>
    uint Columns { get; set; }

    /// <summary>How many rows of slices a 3D texture's image holds, 1 to <see cref="ImportSettings.MostSlicesAcross"/>.</summary>
    uint Rows { get; set; }

    /// <summary>Whether Sprite Mode means anything: an image of the Sprite type, every one of them.</summary>
    bool ShowsSpriteMode { get; }

    /// <summary>How the image is drawn as sprites: whole, or cut into slices.</summary>
    SpriteMode SpriteMode { get; set; }

    /// <summary>How many of the image's pixels make one world unit as a sprite draws it.</summary>
    float PixelsPerUnit { get; set; }

    /// <summary>Whether sRGB means anything for this texture's type, for one of them at least.</summary>
    bool ShowsSrgb { get; }

    /// <summary>Whether the image is color, sRGB-encoded, rather than numbers.</summary>
    bool Srgb { get; set; }

    /// <summary>Whether the image is imported with its mipmaps.</summary>
    bool GenerateMipmaps { get; set; }

    /// <summary>How each mipmap is made.</summary>
    ImportMipFilter MipFilter { get; set; }

    /// <summary>How the image is sampled, as written.</summary>
    ImportFilter Filter { get; set; }

    /// <summary>How the image is sampled, what nothing said shown as what it is.</summary>
    ImportFilter FilterShown { get; }

    /// <summary>How many samples a slanted surface may take of it, 1 to 16.</summary>
    int Aniso { get; set; }

    /// <summary>What the image does past its left and right edges, as written.</summary>
    ImportWrap Wrap { get; set; }

    /// <summary>What the image does past its left and right edges, what nothing said shown as what it is.</summary>
    ImportWrap WrapShown { get; }

    /// <summary>What the image does past its top and bottom edges, as written: nothing said is what <see cref="Wrap"/> says.</summary>
    ImportWrap WrapV { get; set; }

    /// <summary>What the image does past its top and bottom edges, what nothing said shown as what it is.</summary>
    ImportWrap WrapVShown { get; }

    /// <summary>Wrap Mode: one wrap both ways, or Per Axis, each way its own.</summary>
    TextureWrapMode WrapMode { get; set; }

    /// <summary>The longest side it is imported at.</summary>
    uint MaxSize { get; set; }

    /// <summary>Whether it is block-compressed and how well.</summary>
    ImportCompression Compression { get; set; }

    /// <summary>Whether the files edited together differ in <paramref name="setting"/>; never for one file.</summary>
    bool Differs(TextureSetting setting);

    /// <summary>Whether <paramref name="platform"/>'s tab overrides the Default's Max Size and Compression: its switch.</summary>
    bool Overridden(TexturePlatform platform);

    /// <summary>Turns <paramref name="platform"/>'s switch on, its tab starting from what the Default says, or off.</summary>
    void SetOverridden(TexturePlatform platform, bool on);

    /// <summary>The longest side it is imported at on <paramref name="platform"/>: its tab's, or the Default's where its switch is off.</summary>
    uint MaxSizeOn(TexturePlatform platform);

    /// <summary>Sets <paramref name="platform"/>'s Max Size; nothing where its switch is off.</summary>
    void SetMaxSizeOn(TexturePlatform platform, uint size);

    /// <summary>Whether it is block-compressed and how well on <paramref name="platform"/>: its tab's, or the Default's where its switch is off.</summary>
    ImportCompression CompressionOn(TexturePlatform platform);

    /// <summary>Sets <paramref name="platform"/>'s Compression; nothing where its switch is off.</summary>
    void SetCompressionOn(TexturePlatform platform, ImportCompression compression);

    /// <summary>The ASTC block it takes on <paramref name="platform"/>, a phone's: its tab's Format, or Automatic.</summary>
    ImportFormat FormatOn(TexturePlatform platform);

    /// <summary>Sets a phone's Format; nothing elsewhere, or where its switch is off.</summary>
    void SetFormatOn(TexturePlatform platform, ImportFormat format);

    /// <summary>Whether the files edited together differ in <paramref name="setting"/> on <paramref name="platform"/>'s tab; never for one file.</summary>
    bool DiffersOn(TexturePlatform platform, TextureSetting setting);
}
