using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Several images' import settings, edited at once: what the inspector shows with more than one
/// image picked in the Project panel and nothing else.
/// </summary>
/// <remarks>
/// <para>
/// <b>A file's view model each</b> (<see cref="ImportViewModel"/>), the first read and every one
/// written: a setting shows the first file's value, and a dash where any other differs
/// (<see cref="Differs"/>); changed, it is changed in every file, each taking what its own setter
/// takes with it — a Texture Type its mipmaps and wrap. Apply writes down every file whose settings
/// changed, each imported again or drawn anew as one alone would be, and Revert puts every one back.
/// </para>
/// <para>
/// What one file alone has — its preview, its format as imported, its Sprite Editor and slices — is
/// not shown for several.
/// </para>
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
        TextureSetting.Wrap => Differ(file => file.WrapShown),
        TextureSetting.MaxSize => Differ(file => file.MaxSize),
        TextureSetting.Compression => Differ(file => file.Compression),
        _ => false,
    };
}
