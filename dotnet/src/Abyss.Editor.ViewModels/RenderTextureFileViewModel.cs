using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A render texture picked in the Project panel, as the Inspector shows it: its size - so many pixels,
/// or a share of the screen - whether it holds HDR colors and how it is sampled, each change written
/// and kept for an undo, and the engine's picture made again as it now says.
/// </summary>
/// <remarks>Read again whenever the file is written, by an edit here or elsewhere.</remarks>
public sealed class RenderTextureFileViewModel : InspectedFileViewModel
{
    /// <summary>The smallest share of the screen a render texture is sized by.</summary>
    public const float LeastScale = 0.05f;

    /// <summary>The largest share of the screen a render texture is sized by: twice across and down, drawn sharper than the screen.</summary>
    public const float MostScale = 2f;

    private readonly string _file;
    private readonly Action<Change>? _edited;
    private DateTime _read;
    private RenderTextureFile? _texture;
    private string? _problem;

    /// <summary>The render texture at <paramref name="path"/> under the asset folder, read from <paramref name="file"/>.</summary>
    /// <param name="path">Its path under the asset folder.</param>
    /// <param name="file">Where it is on disk.</param>
    /// <param name="edited">What takes an edit made here, for the editor to write; null for none, which leaves it unchangeable.</param>
    public RenderTextureFileViewModel(string path, string file, Action<Change>? edited = null)
    {
        Path = path;
        _file = file;
        _edited = edited;
        Read();
    }

    /// <inheritdoc/>
    public override string Path { get; }

    /// <inheritdoc/>
    public override string Kind => "Render Texture";

    /// <summary>What it says, or null where it cannot be read.</summary>
    public RenderTextureFile? Texture
    {
        get
        {
            Read();
            return _texture;
        }
    }

    /// <summary>Why it cannot be read, or null where it can.</summary>
    public string? Problem
    {
        get
        {
            Read();
            return _problem;
        }
    }

    /// <summary>Whether it can be changed here.</summary>
    public bool Editable => _edited is not null && Texture is not null;

    /// <summary>Sizes it so many pixels, or by the screen, as one change.</summary>
    /// <returns>Whether it changed.</returns>
    public bool SetSize(RenderTextureSize size) => Edit("size", texture => texture with { Size = size });

    /// <summary>Sets how many pixels across it is, 1 to <see cref="RenderTextureFile.Largest"/>, as one change.</summary>
    /// <returns>Whether it changed.</returns>
    public bool SetWidth(int width) =>
        width is >= 1 and <= RenderTextureFile.Largest && Edit("width", texture => texture with { Width = width });

    /// <summary>Sets how many pixels down it is, 1 to <see cref="RenderTextureFile.Largest"/>, as one change.</summary>
    /// <returns>Whether it changed.</returns>
    public bool SetHeight(int height) =>
        height is >= 1 and <= RenderTextureFile.Largest && Edit("height", texture => texture with { Height = height });

    /// <summary>Sets what share of the screen it is, <see cref="LeastScale"/> to <see cref="MostScale"/>, as one change.</summary>
    /// <returns>Whether it changed.</returns>
    public bool SetScale(float scale) =>
        float.IsFinite(scale) && scale is >= LeastScale and <= MostScale
        && Edit("scale", texture => texture with { Scale = MathF.Round(scale * 1000f) / 1000f });

    /// <summary>Has it hold HDR colors, or not, as one change.</summary>
    /// <returns>Whether it changed.</returns>
    public bool SetHdr(bool hdr) => Edit("HDR", texture => texture with { Hdr = hdr });

    /// <summary>Gives it mipmaps, or none, as one change.</summary>
    /// <returns>Whether it changed.</returns>
    public bool SetMipmaps(bool mipmaps) => Edit("mipmaps", texture => texture with { Mipmaps = mipmaps });

    /// <summary>Sets how it is sampled, as one change.</summary>
    /// <returns>Whether it changed.</returns>
    public bool SetFilter(RenderTextureFilter filter) => Edit("filter", texture => texture with { Filter = filter });

    /// <summary>Changes what it says, raising the change, which the editor writes.</summary>
    private bool Edit(string what, Func<RenderTextureFile, RenderTextureFile> change)
    {
        if (_edited is null || Texture is not { } texture)
        {
            return false;
        }

        RenderTextureFile changed = change(texture);
        string before = texture.ToJson();
        string after = changed.ToJson();
        if (after == before)
        {
            return false;
        }

        _texture = changed;
        _edited(new RenderTextureFileChange(Path, before, after, $"{ShownName} {what}"));
        return true;
    }

    /// <summary>Reads the file where it has been written since it was read last.</summary>
    private void Read()
    {
        DateTime written;
        try
        {
            written = File.GetLastWriteTimeUtc(_file);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or ArgumentException)
        {
            written = DateTime.MinValue;
        }

        if (written == _read && (_texture is not null || _problem is not null))
        {
            return;
        }

        _read = written;
        try
        {
            _texture = RenderTextureFile.Parse(File.ReadAllText(_file));
            _problem = null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or FormatException)
        {
            _texture = null;
            _problem = unread.Message;
        }
    }
}
