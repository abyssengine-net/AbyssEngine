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
public sealed class ImportsViewModel : InspectedFileViewModel, ITextureImportSettings
{
    private readonly IReadOnlyList<ImportViewModel> _files;
    private string _note = string.Empty;

    /// <summary>The images picked, each by its own view model, the first read.</summary>
    /// <exception cref="ArgumentException">Fewer than two, or one that is not an image.</exception>
    public ImportsViewModel(IReadOnlyList<ImportViewModel> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count < 2 || files.Any(file => !file.IsImage))
        {
            throw new ArgumentException("Several images' settings are edited together: two or more, each an image.", nameof(files));
        }

        _files = files;
        Apply = new RelayCommand(() => Save(), () => Changed);
        Revert = new RelayCommand(Restore, () => Changed);
    }

    /// <summary>Each image's own view model, the first read.</summary>
    public IReadOnlyList<ImportViewModel> Files => _files;

    /// <summary>The first image's, as the settings read it.</summary>
    public override string Path => _files[0].Path;

    /// <inheritdoc/>
    public override string Kind => $"{_files.Count} texture importers";

    /// <summary>How many images are edited.</summary>
    public int Count => _files.Count;

    /// <summary>The images' names, as the Project panel shows them, the first <paramref name="most"/> and how many more.</summary>
    public string NamesShown(int most = 6)
    {
        IEnumerable<string> names = _files.Take(most).Select(file => file.ShownName);
        int more = _files.Count - most;
        return more > 0 ? $"{string.Join(", ", names)} and {more} more" : string.Join(", ", names);
    }

    /// <inheritdoc/>
    public ImportTextureType TextureType
    {
        get => _files[0].TextureType;
        set => Each(file => file.TextureType = value);
    }

    /// <inheritdoc/>
    /// <remarks>Every one of them a sprite, of one Texture Type.</remarks>
    public bool ShowsSpriteMode => _files.All(file => file.ShowsSpriteMode);

    /// <inheritdoc/>
    public SpriteMode SpriteMode
    {
        get => _files[0].SpriteMode;
        set => Each(file => file.SpriteMode = value);
    }

    /// <inheritdoc/>
    public float PixelsPerUnit
    {
        get => _files[0].PixelsPerUnit;
        set => Each(file => file.PixelsPerUnit = value);
    }

    /// <inheritdoc/>
    public bool ShowsSrgb => _files.Any(file => file.ShowsSrgb);

    /// <inheritdoc/>
    public bool Srgb
    {
        get => _files[0].Srgb;
        set => Each(file => file.Srgb = value);
    }

    /// <inheritdoc/>
    public bool GenerateMipmaps
    {
        get => _files[0].GenerateMipmaps;
        set => Each(file => file.GenerateMipmaps = value);
    }

    /// <inheritdoc/>
    public ImportMipFilter MipFilter
    {
        get => _files[0].MipFilter;
        set => Each(file => file.MipFilter = value);
    }

    /// <inheritdoc/>
    public ImportFilter Filter
    {
        get => _files[0].Filter;
        set => Each(file => file.Filter = value);
    }

    /// <inheritdoc/>
    public ImportFilter FilterShown => _files[0].FilterShown;

    /// <inheritdoc/>
    public int Aniso
    {
        get => _files[0].Aniso;
        set => Each(file => file.Aniso = value);
    }

    /// <inheritdoc/>
    public ImportWrap Wrap
    {
        get => _files[0].Wrap;
        set => Each(file => file.Wrap = value);
    }

    /// <inheritdoc/>
    public ImportWrap WrapShown => _files[0].WrapShown;

    /// <inheritdoc/>
    public uint MaxSize
    {
        get => _files[0].MaxSize;
        set => Each(file => file.MaxSize = value);
    }

    /// <inheritdoc/>
    public ImportCompression Compression
    {
        get => _files[0].Compression;
        set => Each(file => file.Compression = value);
    }

    /// <inheritdoc/>
    public bool Overridden(TexturePlatform platform) => _files[0].Overridden(platform);

    /// <inheritdoc/>
    public void SetOverridden(TexturePlatform platform, bool on) => Each(file => file.SetOverridden(platform, on));

    /// <inheritdoc/>
    public uint MaxSizeOn(TexturePlatform platform) => _files[0].MaxSizeOn(platform);

    /// <inheritdoc/>
    public void SetMaxSizeOn(TexturePlatform platform, uint size) => Each(file => file.SetMaxSizeOn(platform, size));

    /// <inheritdoc/>
    public ImportCompression CompressionOn(TexturePlatform platform) => _files[0].CompressionOn(platform);

    /// <inheritdoc/>
    public void SetCompressionOn(TexturePlatform platform, ImportCompression compression) => Each(file => file.SetCompressionOn(platform, compression));

    /// <inheritdoc/>
    public ImportFormat FormatOn(TexturePlatform platform) => _files[0].FormatOn(platform);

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

    /// <inheritdoc/>
    public bool Present => _files.All(file => file.Present);

    /// <inheritdoc/>
    public bool Changed => _files.Any(file => file.Changed);

    /// <inheritdoc/>
    public RelayCommand Apply { get; }

    /// <inheritdoc/>
    public RelayCommand Revert { get; }

    /// <inheritdoc/>
    public string Note
    {
        get => _note;
        private set => Set(ref _note, value);
    }

    /// <summary>Whether any of them is importing now.</summary>
    public bool Importing => _files.Any(file => file.Importing);

    /// <summary>Has each image's view model look at its import, as the inspector does a frame at a time.</summary>
    public void Poll()
    {
        foreach (ImportViewModel file in _files)
        {
            file.Poll();
        }
    }

    /// <summary>Writes down every image's settings that changed. The same thing Apply does.</summary>
    /// <returns>How many were written.</returns>
    public int Save()
    {
        List<ImportViewModel> changed = [.. _files.Where(file => file.Changed)];
        List<ImportViewModel> written = [.. changed.Where(file => file.Save())];

        // Why one was not written, where one was not; applied, Apply and Revert gray say it.
        Note = changed.Except(written).FirstOrDefault() is { } failed
            ? $"{written.Count} of {changed.Count} written; {failed.Note}"
            : string.Empty;

        Refresh();
        return written.Count;
    }

    /// <summary>Puts every image's controls back to what its file says. The same thing Revert does.</summary>
    public void Restore()
    {
        foreach (ImportViewModel file in _files)
        {
            file.Restore();
        }

        Note = string.Empty;
        Refresh();
    }

    private bool Differ<T>(Func<ImportViewModel, T> read)
    {
        T first = read(_files[0]);
        return _files.Skip(1).Any(file => !EqualityComparer<T>.Default.Equals(read(file), first));
    }

    private void Each(Action<ImportViewModel> edit)
    {
        foreach (ImportViewModel file in _files)
        {
            edit(file);
        }

        Note = string.Empty;
        Refresh();
    }

    private void Refresh()
    {
        Apply.Revalidate();
        Revert.Revalidate();
        Notify(string.Empty);
    }
}
