using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Several images' import settings edited at once: what the Inspector shows when only images are
/// selected in the Project panel.
/// </summary>
/// <remarks>
/// It holds one <see cref="ImportViewModel"/> per file, reading the first and writing all: a setting
/// shows the first file's value, with a dash where another differs (<see cref="Differs"/>), and a
/// change goes to every file with whatever its own setter changes along with it (a Texture Type its
/// mipmaps and wrap). Apply writes every changed file, each reimported or redrawn as on its own, and
/// Revert restores them all. What only one file has (its preview, imported format, Sprite Editor and
/// slices) is not shown.
/// </remarks>
public sealed class ImportsViewModel : SeveralImports, ITextureImportSettings
{
    /// <summary>The images picked, each by its own view model, the first read.</summary>
    /// <exception cref="ArgumentException">Fewer than two, or one that is not an image.</exception>
    public ImportsViewModel(IReadOnlyList<ImportViewModel> files)
        : base(files, file => file.IsImage, "Several images' settings are edited together: two or more, each an image.")
    {
    }

    /// <inheritdoc/>
    public override string Kind => $"{Files.Count} texture importers";

    /// <inheritdoc/>
    public ImportTextureType TextureType
    {
        get => Files[0].TextureType;
        set => Each(file => file.TextureType = value);
    }

    /// <inheritdoc/>
    public bool ShowsShape => Files.All(file => file.ShowsShape);

    /// <inheritdoc/>
    public ImportShape Shape
    {
        get => Files[0].Shape;
        set => Each(file => file.Shape = value);
    }

    /// <inheritdoc/>
    public uint Columns
    {
        get => Files[0].Columns;
        set => Each(file => file.Columns = value);
    }

    /// <inheritdoc/>
    public uint Rows
    {
        get => Files[0].Rows;
        set => Each(file => file.Rows = value);
    }

    /// <inheritdoc/>
    /// <remarks>Every one of them a sprite, of one Texture Type.</remarks>
    public bool ShowsSpriteMode => Files.All(file => file.ShowsSpriteMode);

    /// <inheritdoc/>
    public SpriteMode SpriteMode
    {
        get => Files[0].SpriteMode;
        set => Each(file => file.SpriteMode = value);
    }

    /// <inheritdoc/>
    public float PixelsPerUnit
    {
        get => Files[0].PixelsPerUnit;
        set => Each(file => file.PixelsPerUnit = value);
    }

    /// <inheritdoc/>
    public bool ShowsSrgb => Files.Any(file => file.ShowsSrgb);

    /// <inheritdoc/>
    public bool Srgb
    {
        get => Files[0].Srgb;
        set => Each(file => file.Srgb = value);
    }

    /// <inheritdoc/>
    public bool GenerateMipmaps
    {
        get => Files[0].GenerateMipmaps;
        set => Each(file => file.GenerateMipmaps = value);
    }

    /// <inheritdoc/>
    public ImportMipFilter MipFilter
    {
        get => Files[0].MipFilter;
        set => Each(file => file.MipFilter = value);
    }

    /// <inheritdoc/>
    public ImportFilter Filter
    {
        get => Files[0].Filter;
        set => Each(file => file.Filter = value);
    }

    /// <inheritdoc/>
    public ImportFilter FilterShown => Files[0].FilterShown;

    /// <inheritdoc/>
    public int Aniso
    {
        get => Files[0].Aniso;
        set => Each(file => file.Aniso = value);
    }

    /// <inheritdoc/>
    public ImportWrap Wrap
    {
        get => Files[0].Wrap;
        set => Each(file => file.Wrap = value);
    }

    /// <inheritdoc/>
    public ImportWrap WrapShown => Files[0].WrapShown;

    /// <inheritdoc/>
    public ImportWrap WrapV
    {
        get => Files[0].WrapV;
        set => Each(file => file.WrapV = value);
    }

    /// <inheritdoc/>
    public ImportWrap WrapVShown => Files[0].WrapVShown;

    /// <inheritdoc/>
    public TextureWrapMode WrapMode
    {
        get => Files[0].WrapMode;
        set => Each(file => file.WrapMode = value);
    }

    /// <inheritdoc/>
    public uint MaxSize
    {
        get => Files[0].MaxSize;
        set => Each(file => file.MaxSize = value);
    }

    /// <inheritdoc/>
    public ImportCompression Compression
    {
        get => Files[0].Compression;
        set => Each(file => file.Compression = value);
    }

    /// <inheritdoc/>
    public bool Overridden(TexturePlatform platform) => Files[0].Overridden(platform);

    /// <inheritdoc/>
    public void SetOverridden(TexturePlatform platform, bool on) => Each(file => file.SetOverridden(platform, on));

    /// <inheritdoc/>
    public uint MaxSizeOn(TexturePlatform platform) => Files[0].MaxSizeOn(platform);

    /// <inheritdoc/>
    public void SetMaxSizeOn(TexturePlatform platform, uint size) => Each(file => file.SetMaxSizeOn(platform, size));

    /// <inheritdoc/>
    public ImportCompression CompressionOn(TexturePlatform platform) => Files[0].CompressionOn(platform);

    /// <inheritdoc/>
    public void SetCompressionOn(TexturePlatform platform, ImportCompression compression) => Each(file => file.SetCompressionOn(platform, compression));

    /// <inheritdoc/>
    public ImportFormat FormatOn(TexturePlatform platform) => Files[0].FormatOn(platform);

    /// <inheritdoc/>
    public void SetFormatOn(TexturePlatform platform, ImportFormat format) => Each(file => file.SetFormatOn(platform, format));

    /// <inheritdoc/>
    public bool DiffersOn(TexturePlatform platform, TextureSetting setting) => setting switch
    {
        TextureSetting.Override => Differ(file => file.Overridden(platform)),
        TextureSetting.MaxSize => Differ(file => file.MaxSizeOn(platform)),
        TextureSetting.Compression => Differ(file => file.CompressionOn(platform)),
        TextureSetting.Format => Differ(file => file.FormatOn(platform)),
        _ => false,
    };

    /// <inheritdoc/>
    /// <remarks>By what each shows: a filter or a wrap nothing said is the one it is drawn with.</remarks>
    public bool Differs(TextureSetting setting) => setting switch
    {
        TextureSetting.TextureType => Differ(file => file.TextureType),
        TextureSetting.Shape => Differ(file => file.Shape),
        TextureSetting.Columns => Differ(file => file.Columns),
        TextureSetting.Rows => Differ(file => file.Rows),
        TextureSetting.SpriteMode => Differ(file => file.SpriteMode),
        TextureSetting.PixelsPerUnit => Differ(file => file.PixelsPerUnit),
        TextureSetting.Srgb => Differ(file => file.Srgb),
        TextureSetting.GenerateMipmaps => Differ(file => file.GenerateMipmaps),
        TextureSetting.MipFilter => Differ(file => file.MipFilter),
        TextureSetting.Filter => Differ(file => file.FilterShown),
        TextureSetting.Aniso => Differ(file => file.Aniso),
        TextureSetting.WrapMode => Differ(file => file.WrapMode),
        TextureSetting.WrapU => Differ(file => file.WrapShown),
        TextureSetting.WrapV => Differ(file => file.WrapVShown),
        TextureSetting.MaxSize => Differ(file => file.MaxSize),
        TextureSetting.Compression => Differ(file => file.Compression),
        _ => false,
    };
}
