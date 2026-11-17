using System.Globalization;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A clip file picked in the Project panel, as the Inspector shows it: how many frames it has and how
/// long it is, and its Samples and Loop to change, each change written and kept for an undo.
/// </summary>
/// <remarks>Read again whenever the file is written, by an edit here, in the Animation window or elsewhere.</remarks>
public sealed class AnimationClipFileViewModel : InspectedFileViewModel
{
    private readonly string _file;
    private readonly Action<Change>? _edited;
    private DateTime _read;
    private AnimationClipDocument? _document;
    private string? _problem;

    /// <summary>The file at <paramref name="path"/> under the asset folder, read from <paramref name="file"/>.</summary>
    /// <param name="path">Its path under the asset folder.</param>
    /// <param name="file">Where it is on disk.</param>
    /// <param name="edited">What takes an edit made here, for the editor to write; null for none, which leaves it unchangeable.</param>
    public AnimationClipFileViewModel(string path, string file, Action<Change>? edited = null)
    {
        Path = path;
        _file = file;
        _edited = edited;
        Read();
    }

    /// <inheritdoc/>
    public override string Path { get; }

    /// <inheritdoc/>
    public override string Kind => "Animation Clip";

    /// <summary>What it says, or null where it cannot be read.</summary>
    public AnimationClipDocument? Document
    {
        get
        {
            Read();
            return _document;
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

    /// <summary>Whether its Samples and Loop can be changed here.</summary>
    public bool Editable => _edited is not null && Document is not null;

    /// <summary>How many frames it has, as the Inspector says it: <c>16 frames</c>.</summary>
    public string Frames => Document is not { } document ? string.Empty
        : document.Frames.Count == 1 ? "1 frame" : string.Create(CultureInfo.InvariantCulture, $"{document.Frames.Count} frames");

    /// <summary>How long it is, as the Inspector says it: <c>1.33 s</c>.</summary>
    public string Length => Document is not { } document ? string.Empty
        : string.Create(CultureInfo.InvariantCulture, $"{document.Length:0.00} s");

    /// <summary>How many samples a second it has, as the Inspector says it: <c>12</c>.</summary>
    public string Samples => Document is not { } document ? string.Empty
        : document.Samples.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Whether it loops when nothing says otherwise.</summary>
    public bool Loops => Document?.Loop ?? false;

    /// <summary>Sets how many samples a second it has, as one change; its frames keep their times.</summary>
    /// <returns>Whether it changed.</returns>
    public bool SetSamples(float samples) =>
        float.IsFinite(samples) && samples is > 0f and <= AnimationClipFiles.MostSamples
        && Edit("samples", document => document.Samples = MathF.Round(samples * 100f) / 100f);

    /// <summary>Makes it loop, or play once, as one change.</summary>
    /// <returns>Whether it changed.</returns>
    public bool SetLoop(bool loop) => Edit("loop", document => document.Loop = loop);

    /// <summary>Changes a copy of what it says, raising the change, which the editor writes.</summary>
    private bool Edit(string what, Action<AnimationClipDocument> change)
    {
        if (_edited is null || Document is not { } document)
        {
            return false;
        }

        string before = document.Text();
        AnimationClipDocument copy = document.Copy();
        change(copy);
        string after = copy.Text();
        if (after == before)
        {
            return false;
        }

        _document = copy;
        _edited(new AnimationClipFileChange(Path, before, after, $"{System.IO.Path.GetFileNameWithoutExtension(Path)} {what}"));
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

        if (written == _read && (_document is not null || _problem is not null))
        {
            return;
        }

        _read = written;
        try
        {
            _document = AnimationClipDocument.Parse(File.ReadAllText(_file));
            _problem = null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or FormatException)
        {
            _document = null;
            _problem = unread.Message;
        }
    }
}
