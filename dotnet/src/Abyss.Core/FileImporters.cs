using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// Marks a class as the editor's importer of the files whose extension is <see cref="Extension"/>: a
/// <see cref="FileImporter"/> or <see cref="FileImporter{TSettings}"/> in a game's or a package's code,
/// which the editor runs as such a file is added or changed, or its settings are, and whose
/// <see cref="ImportContext"/> makes what the file is to the game.
/// </summary>
/// <remarks>
/// The editor's alone: a built game never makes one, and reads what its imports made.
/// </remarks>
/// <code>
/// [Imports(".fnt", Version = 1)]
/// public sealed class BitmapFontImporter : FileImporter&lt;BitmapFontSettings&gt;
/// {
///     public override void Import(ImportContext context, in BitmapFontSettings settings) { ... }
/// }
/// </code>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ImportsAttribute : Attribute
{
    /// <summary>An importer of the files whose extension is <paramref name="extension"/>.</summary>
    /// <param name="extension">The extension, with its dot: <c>.fnt</c>.</param>
    public ImportsAttribute(string extension) => Extension = extension;

    /// <summary>The extension of the files it imports, with its dot: <c>.fnt</c>.</summary>
    public string Extension { get; }

    /// <summary>What it imports as: raising it imports every such file again, as a fix to the importer should.</summary>
    public int Version { get; set; } = 1;

    /// <summary>What the Inspector calls it; its class's name in words where none is given.</summary>
    public string? Title { get; set; }
}

/// <summary>
/// Marks a struct as a <see cref="FileImporter{TSettings}"/>'s settings: a file's are kept in its
/// sidecar, and its Inspector shows each field as a row, as a component's.
/// </summary>
/// <remarks>
/// <b>Plain values</b>, as a component's are; what its fields' initializers say where a file says nothing,
/// and a field renamed found by <see cref="FormerlySerializedAsAttribute"/>.
/// </remarks>
[AttributeUsage(AttributeTargets.Struct, Inherited = false)]
public sealed class ImportSettingsAttribute : Attribute;

/// <summary>
/// The editor's importer of a kind of file, marked <see cref="ImportsAttribute"/>, with no settings;
/// one with settings is a <see cref="FileImporter{TSettings}"/>.
/// </summary>
public abstract class FileImporter
{
    /// <summary>For an importer to derive from.</summary>
    protected FileImporter()
    {
    }

    /// <summary>
    /// Makes what the file <paramref name="context"/> is of is to the game: a font with
    /// <see cref="ImportContext.AddFont"/>. Run on a thread of its own, never two of one file at once;
    /// what it throws is said in the editor's logs and the file's Inspector.
    /// </summary>
    public abstract void Import(ImportContext context);

    /// <summary>Its settings' struct, or null for none.</summary>
    internal virtual Type? SettingsType => null;

    /// <summary>Imports with the settings whose bytes are <paramref name="settings"/>.</summary>
    internal virtual void Run(ImportContext context, ReadOnlySpan<byte> settings) => Import(context);

    /// <summary>Draws the settings whose bytes are <paramref name="settings"/>; whether they changed.</summary>
    internal virtual bool Draw(EditorUi ui, Span<byte> settings) => false;
}

/// <summary>
/// The editor's importer of a kind of file, marked <see cref="ImportsAttribute"/>, with settings of
/// its own for each file - <typeparamref name="TSettings"/>, marked
/// <see cref="ImportSettingsAttribute"/> - kept in the file's sidecar and shown in its Inspector.
/// </summary>
/// <typeparam name="TSettings">Its settings.</typeparam>
public abstract class FileImporter<TSettings> : FileImporter
    where TSettings : unmanaged
{
    /// <summary>Imports with the settings as they start, their fields' initializers.</summary>
    public sealed override void Import(ImportContext context) => Import(context, new TSettings());

    /// <summary>
    /// Makes what the file <paramref name="context"/> is of is to the game, as <paramref name="settings"/>
    /// say: a font with <see cref="ImportContext.AddFont"/>. Run on a thread of its own, never two of
    /// one file at once; what it throws is said in the editor's logs and the file's Inspector.
    /// </summary>
    public abstract void Import(ImportContext context, in TSettings settings);

    /// <summary>
    /// Draws a file's settings in its Inspector, Apply importing the file again as they say: each field
    /// a row, as a component's, unless an importer draws them its own way with <paramref name="ui"/>.
    /// </summary>
    /// <returns>Whether they were changed this frame.</returns>
    public virtual bool DrawSettings(EditorUi ui, ref TSettings settings)
    {
        ArgumentNullException.ThrowIfNull(ui);
        return ui.Fields(ref settings);
    }

    /// <inheritdoc/>
    internal override Type SettingsType => typeof(TSettings);

    /// <inheritdoc/>
    internal override void Run(ImportContext context, ReadOnlySpan<byte> settings) =>
        Import(context, MemoryMarshal.Read<TSettings>(settings));

    /// <inheritdoc/>
    internal override bool Draw(EditorUi ui, Span<byte> settings) =>
        DrawSettings(ui, ref MemoryMarshal.AsRef<TSettings>(settings));
}

/// <summary>
/// What an importer is given of the file it imports, and what it makes of it: where the file is, what
/// it reads beside it, and the assets it makes, each under a label of the file's (<c>font.fnt#Font</c>).
/// The first it makes is the file's own: what the file's path names, and the kind of its key.
/// </summary>
public sealed partial class ImportContext
{
    private readonly List<string> _reads = [];
    private readonly List<(string Label, ImportedKind Kind, object Made)> _made = [];
    private readonly List<string> _warnings = [];

    /// <summary>The file <paramref name="path"/>, on the disk at <paramref name="fullPath"/>.</summary>
    internal ImportContext(string path, string fullPath)
    {
        Path = path;
        FullPath = fullPath;
    }

    /// <summary>The file's path, as the project names its assets: <c>fonts/Titans.fnt</c>.</summary>
    public string Path { get; }

    /// <summary>The file's whole path on the disk.</summary>
    public string FullPath { get; }

    /// <summary>The file's name without its extension: <c>Titans</c>.</summary>
    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);

    /// <summary>The file's text, as UTF-8.</summary>
    public string ReadText() => File.ReadAllText(FullPath);

    /// <summary>The file's bytes.</summary>
    public byte[] ReadBytes() => File.ReadAllBytes(FullPath);

    /// <summary>
    /// The picture file at <paramref name="fullPath"/> - a PNG, JPEG, TGA, BMP or WebP - as an image of
    /// its pixels, for <see cref="AddImage"/>: the file imported (<see cref="FullPath"/>), or one beside
    /// it through <see cref="Beside"/>, so a change to it imports the file again.
    /// </summary>
    /// <exception cref="AbyssException">It cannot be read, or is no picture.</exception>
    public ImportedImage ReadImage(string fullPath) => ImportedImage.Read(fullPath);

    /// <summary>
    /// The whole path of the file <paramref name="relative"/> names beside the one imported - a bitmap
    /// font's page, <c>Titans_0.png</c> - which the import reads: a change to it, or its being made
    /// where it is missing, imports the file again.
    /// </summary>
    /// <param name="relative">Its path from the imported file's folder.</param>
    public string Beside(string relative)
    {
        ArgumentException.ThrowIfNullOrEmpty(relative);
        string folder = System.IO.Path.GetDirectoryName(FullPath) ?? string.Empty;
        string full = System.IO.Path.GetFullPath(System.IO.Path.Combine(folder, relative));
        if (!_reads.Contains(full, StringComparer.OrdinalIgnoreCase))
        {
            _reads.Add(full);
        }

        return full;
    }

    /// <summary>
    /// Makes a font of <paramref name="font"/>'s letters, named <c>file#label</c>: the file's first is
    /// what a sheet's <c>@font-face</c> naming the file reads, <c>url("/fonts/Titans.fnt")</c>.
    /// </summary>
    /// <param name="label">What it is called among what the file makes: letters, digits, dashes and underscores.</param>
    /// <param name="font">Its letters.</param>
    /// <exception cref="ArgumentException">The label is not one, or the file makes one of that label already.</exception>
    public void AddFont(string label, ImageFont font)
    {
        ArgumentNullException.ThrowIfNull(font);
        Label(label);
        _made.Add((label, ImportedKind.Font, font));
    }

    /// <summary>
    /// Makes an image of <paramref name="image"/>, named <c>file#label</c>: a texture as any image file
    /// is, imported as its settings say, and where it is sliced a sprite sheet whose every slice a
    /// sprite can draw. The file's first is what the file's path names.
    /// </summary>
    /// <param name="label">What it is called among what the file makes: letters, digits, dashes and underscores.</param>
    /// <param name="image">Its pixels, its settings and its slices, as they are when the import ends.</param>
    /// <exception cref="ArgumentException">The label is not one, or the file makes one of that label already.</exception>
    public void AddImage(string label, ImportedImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        Label(label);
        _made.Add((label, ImportedKind.Image, image));
    }

    /// <summary>
    /// Makes a mesh of <paramref name="mesh"/>, named <c>file#label</c>: drawn as a model's mesh is,
    /// with one material, which an entity's Mesh slot takes. The file's first is what the file's path
    /// names.
    /// </summary>
    /// <param name="label">What it is called among what the file makes: letters, digits, dashes and underscores.</param>
    /// <param name="mesh">Its corners, triangles, and what each corner holds, as they are when the import ends.</param>
    /// <exception cref="ArgumentException">The label is not one, or the file makes one of that label already.</exception>
    public void AddMesh(string label, ImportedMeshData mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        Label(label);
        _made.Add((label, ImportedKind.Mesh, mesh));
    }

    /// <summary>
    /// Makes a material of <paramref name="material"/>, named <c>file#label</c>: what a material file
    /// says, which an entity's Material slot takes. The file's first is what the file's path names.
    /// </summary>
    /// <param name="label">What it is called among what the file makes: letters, digits, dashes and underscores.</param>
    /// <param name="material">Its shader, values and textures, as they are when the import ends.</param>
    /// <exception cref="ArgumentException">The label is not one, or the file makes one of that label already.</exception>
    public void AddMaterial(string label, ImportedMaterial material)
    {
        ArgumentNullException.ThrowIfNull(material);
        Label(label);
        _made.Add((label, ImportedKind.Material, material));
    }

    /// <summary>
    /// Makes a sound of <paramref name="sound"/>, named <c>file#label</c>: a clip as any sound file is,
    /// which a sound's slot takes and a game plays; kept and played as its settings say. The file's
    /// first is what the file's path names.
    /// </summary>
    /// <param name="label">What it is called among what the file makes: letters, digits, dashes and underscores.</param>
    /// <param name="sound">Its samples or the file it was read from, and its settings, as they are when the import ends.</param>
    /// <exception cref="ArgumentException">The label is not one, or the file makes one of that label already.</exception>
    public void AddSound(string label, ImportedSound sound)
    {
        ArgumentNullException.ThrowIfNull(sound);
        Label(label);
        _made.Add((label, ImportedKind.Sound, sound));
    }

    /// <summary>
    /// Makes a data asset of <paramref name="data"/>, named <c>file#label</c>: one as a <c>.asset</c>
    /// file of <typeparamref name="T"/> is, which an <see cref="AssetRef{T}"/> slot takes and
    /// <see cref="World.Data{T}(AssetRef{T})"/> reads. The file's first is what the file's path names.
    /// </summary>
    /// <typeparam name="T">The kind of data asset: a struct marked <see cref="DataAssetAttribute"/>; the import fails for any other.</typeparam>
    /// <param name="label">What it is called among what the file makes: letters, digits, dashes and underscores.</param>
    /// <param name="data">Its fields, as they are when it is added.</param>
    /// <exception cref="ArgumentException">The label is not one, or the file makes one of that label already.</exception>
    public void AddData<T>(string label, in T data)
        where T : unmanaged
    {
        Label(label);
        byte[] bytes = new byte[Unsafe.SizeOf<T>()];
        MemoryMarshal.Write(bytes, in data);
        _made.Add((label, ImportedKind.Data, new ImportedData(typeof(T), bytes)));
    }

    /// <summary>
    /// Makes an animation clip of <paramref name="clip"/>, named <c>file#label</c>: what a clip file
    /// says - a sprite's frames, curves on fields, rotations, events and sync markers - played as any
    /// clip is, by an animator's state or from code. The file's first is what the file's path names.
    /// </summary>
    /// <param name="label">What it is called among what the file makes: letters, digits, dashes and underscores.</param>
    /// <param name="clip">The clip, as it is when it is added; a frame of an image this import makes is given by <see cref="Frame"/>.</param>
    /// <exception cref="ArgumentException">The label is not one, or the file makes one of that label already.</exception>
    public void AddClip(string label, AnimationClipDocument clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        Label(label);
        _made.Add((label, ImportedKind.Clip, clip.Copy()));
    }

    /// <summary>
    /// A clip's frame showing an image this import makes, or one of its slices: what
    /// <see cref="AnimationClipDocument.Frames"/> takes.
    /// </summary>
    /// <param name="time">When it is shown from, in seconds from the clip's start.</param>
    /// <param name="image">The image's label.</param>
    /// <param name="slice">The slice's name, as <see cref="ImportedImage.Slice"/> named it; null for the whole image.</param>
    public ClipFrame Frame(float time, string image, string? slice = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(image);
        if (!LabelPattern().IsMatch(image))
        {
            throw new ArgumentException($"'{image}' is no label: letters, digits, dashes and underscores.", nameof(image));
        }

        return new ClipFrame(time, $"{Path}#{image}", AssetGuid.None, slice is null ? null : ImportedImage.IdOf(slice));
    }

    /// <summary>
    /// Makes a prefab of <paramref name="prefab"/>, named <c>file#label</c>: built by the editor as the
    /// import lands, then instanced by a scene and loaded by a game as any prefab is. The file's first
    /// is what the file's path names, so the file dragged into a scene is an instance of it.
    /// </summary>
    /// <param name="label">What it is called among what the file makes: letters, digits, dashes and underscores.</param>
    /// <param name="prefab">Its entities, as they are when the import ends.</param>
    /// <exception cref="ArgumentException">The label is not one, or the file makes one of that label already.</exception>
    public void AddPrefab(string label, ImportedPrefab prefab)
    {
        ArgumentNullException.ThrowIfNull(prefab);
        Label(label);
        _made.Add((label, ImportedKind.Prefab, prefab));
    }

    /// <summary>Says something of the file the import goes on past, in the editor's logs and its Inspector: a page with no letters.</summary>
    public void Warn(string problem)
    {
        ArgumentException.ThrowIfNullOrEmpty(problem);
        _warnings.Add(problem);
    }

    /// <summary>The files read beside it, by their whole paths.</summary>
    internal IReadOnlyList<string> Reads => _reads;

    /// <summary>What it made, in order: each its label, its kind, and what describes it.</summary>
    internal IReadOnlyList<(string Label, ImportedKind Kind, object Made)> Made => _made;

    /// <summary>What was said.</summary>
    internal IReadOnlyList<string> Warnings => _warnings;

    /// <summary>Refuses a label that is none, or one used already.</summary>
    private void Label(string label)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);
        if (!LabelPattern().IsMatch(label))
        {
            throw new ArgumentException($"'{label}' is no label: letters, digits, dashes and underscores.", nameof(label));
        }

        if (_made.Any(made => made.Label == label))
        {
            throw new ArgumentException($"{Path} makes something called {label} already.", nameof(label));
        }
    }

    [GeneratedRegex("^[A-Za-z0-9_-]+$")]
    private static partial Regex LabelPattern();
}

/// <summary>
/// A font made of pictures of its letters, as a bitmap font's importer describes it
/// (<see cref="ImportContext.AddFont"/>): its size, its lines, and each letter's place on a picture.
/// The text it draws is laid out, wrapped, moved and outlined as any font's.
/// </summary>
/// <remarks>
/// <para>
/// A letter whose pixels are all white, its shape in its alpha, is drawn in the text's color, as a
/// font's letters are; one in colors, an icon, is drawn in its own. <see cref="Letter"/>'s
/// <c>tinted</c> says otherwise of one.
/// </para>
/// <para>
/// Its letters are drawn at <see cref="Size"/> as they are, and scaled to any other size, a pixel art
/// font best kept at a whole multiple of it. A picture, and the size, are at most 255 pixels.
/// </para>
/// </remarks>
public sealed class ImageFont
{
    private readonly List<string> _pages = [];
    private readonly List<Pictured> _letters = [];
    private readonly List<(int First, int Second, int Amount)> _kerning = [];

    /// <summary>A font named <paramref name="family"/> whose letters were drawn at <paramref name="size"/> pixels.</summary>
    /// <param name="family">What a sheet's <c>font-family</c> can call it.</param>
    /// <param name="size">The size its letters were drawn at, in pixels: a line of its text at that size; 1 to 255.</param>
    /// <param name="ascent">How far its letters reach above the line they stand on, in its pixels.</param>
    /// <param name="descent">How far below it.</param>
    /// <exception cref="ArgumentOutOfRangeException">The size is not 1 to 255.</exception>
    public ImageFont(string family, int size, int ascent, int descent)
    {
        ArgumentNullException.ThrowIfNull(family);
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size, 255);
        Family = family;
        Size = size;
        Ascent = ascent;
        Descent = descent;
    }

    /// <summary>What a sheet's <c>font-family</c> can call it.</summary>
    public string Family { get; }

    /// <summary>The size its letters were drawn at, in pixels.</summary>
    public int Size { get; }

    /// <summary>How far its letters reach above the line they stand on, in its pixels.</summary>
    public int Ascent { get; }

    /// <summary>How far below it.</summary>
    public int Descent { get; }

    /// <summary>The pixels left between one line's descent and the next line's ascent.</summary>
    public int LineGap { get; set; }

    /// <summary>How many letters it has.</summary>
    public int Count => _letters.Count;

    /// <summary>
    /// The picture at <paramref name="fullPath"/> its letters are on, by its index: what
    /// <see cref="Letter"/> names it by. One named twice is one picture.
    /// </summary>
    /// <param name="fullPath">Its whole path: what <see cref="ImportContext.Beside"/> gives.</param>
    public int Page(string fullPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(fullPath);
        int at = _pages.FindIndex(page => string.Equals(page, fullPath, StringComparison.OrdinalIgnoreCase));
        if (at >= 0)
        {
            return at;
        }

        _pages.Add(fullPath);
        return _pages.Count - 1;
    }

    /// <summary>
    /// A letter: the character it is and where its picture is on a page, in the page's pixels from its
    /// top left. One with no picture, a space, has a width or height of 0. A character given twice is
    /// the first; one a text lays out itself, a control or a line's end, is none.
    /// </summary>
    /// <param name="character">The character, its Unicode number: <c>'A'</c>, or <c>0x1F3AE</c>.</param>
    /// <param name="page">Its page, as <see cref="Page"/> gave it.</param>
    /// <param name="x">Where its picture starts, from the page's left.</param>
    /// <param name="y">Where its picture starts, from the page's top.</param>
    /// <param name="width">How wide its picture is: at most 255.</param>
    /// <param name="height">How tall: at most 255.</param>
    /// <param name="left">How far right of where the letter starts its picture starts.</param>
    /// <param name="top">How far above the line the letter stands on its picture's top is.</param>
    /// <param name="advance">How far after it the next letter starts.</param>
    /// <param name="tinted">Whether the text's color tints it; null for all-white pictures to be.</param>
    /// <exception cref="ArgumentOutOfRangeException">A page it has not, or a size below 0.</exception>
    public void Letter(int character, int page, int x, int y, int width, int height, int left, int top, int advance, bool? tinted = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(character);
        if ((uint)page >= (uint)_pages.Count && width > 0 && height > 0)
        {
            throw new ArgumentOutOfRangeException(nameof(page), $"Page {page} is none of the font's {_pages.Count}: give each with Page first.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        _letters.Add(new Pictured(character, Math.Max(page, 0), x, y, width, height, left, top, advance, tinted));
    }

    /// <summary>How much nearer the letter <paramref name="second"/> stands after <paramref name="first"/>, in pixels: below 0 nearer, above it further.</summary>
    public void Kerning(int first, int second, int amount) => _kerning.Add((first, second, amount));

    /// <summary>What the engine makes the font of, as JSON: <c>abyss_core::asset::image_font::ImageFontSpec</c>.</summary>
    internal string Spec()
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("family", Family);
            writer.WriteNumber("size", Size);
            writer.WriteNumber("ascent", Ascent);
            writer.WriteNumber("descent", Descent);
            writer.WriteNumber("lineGap", LineGap);
            writer.WriteStartArray("pages");
            foreach (string page in _pages)
            {
                writer.WriteStringValue(page);
            }

            writer.WriteEndArray();
            writer.WriteStartArray("letters");
            foreach (Pictured letter in _letters)
            {
                writer.WriteStartObject();
                writer.WriteNumber("character", letter.Character);
                writer.WriteNumber("page", letter.Page);
                writer.WriteNumber("x", letter.X);
                writer.WriteNumber("y", letter.Y);
                writer.WriteNumber("width", letter.Width);
                writer.WriteNumber("height", letter.Height);
                writer.WriteNumber("left", letter.Left);
                writer.WriteNumber("top", letter.Top);
                writer.WriteNumber("advance", letter.Advance);
                if (letter.Tinted is { } tinted)
                {
                    writer.WriteBoolean("tint", tinted);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteStartArray("kerning");
            foreach ((int first, int second, int amount) in _kerning)
            {
                writer.WriteStartArray();
                writer.WriteNumberValue(first);
                writer.WriteNumberValue(second);
                writer.WriteNumberValue(amount);
                writer.WriteEndArray();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>A letter, as <see cref="Letter"/> gives one.</summary>
    private sealed record Pictured(int Character, int Page, int X, int Y, int Width, int Height, int Left, int Top, int Advance, bool? Tinted);
}

/// <summary>A package's or a game's importer of a kind of file, as the editor knows it.</summary>
/// <param name="Name">The importer's class, its full name: what it is known by.</param>
/// <param name="Extension">The extension of the files it imports, lowercase, with its dot: <c>.fnt</c>.</param>
/// <param name="Version">What it imports as; a change imports every such file again.</param>
/// <param name="Title">What the Inspector calls it.</param>
/// <param name="Assembly">The assembly it is in, by its name: the game's, or a package's.</param>
/// <param name="Settings">Its settings' struct, described; null for an importer with none.</param>
public sealed record ImporterInfo(string Name, string Extension, int Version, string Title, string Assembly, SettingsType? Settings);

/// <summary>What the editor asks of an import: the file, its settings, and where what it makes goes.</summary>
/// <param name="Importer">The importer, by its <see cref="ImporterInfo.Name"/>.</param>
/// <param name="Path">The file's path, as the project names its assets.</param>
/// <param name="FullPath">The file's whole path on the disk.</param>
/// <param name="Settings">The bytes of its settings, as long as their struct; empty for an importer with none.</param>
/// <param name="Artifacts">Where what it makes is written: each as <c>stem.label</c> and its kind's extension there.</param>
/// <param name="Stem">What what it makes is named after: its identity.</param>
internal sealed record FileImportJob(string Importer, string Path, string FullPath, byte[] Settings, string Artifacts, string Stem);

/// <summary>The kind of thing an import makes.</summary>
public enum ImportedKind
{
    /// <summary>A font, as <see cref="ImportContext.AddFont"/> makes one.</summary>
    Font,

    /// <summary>An image, as <see cref="ImportContext.AddImage"/> makes one.</summary>
    Image,

    /// <summary>A data asset, as <see cref="ImportContext.AddData{T}"/> makes one.</summary>
    Data,

    /// <summary>A sound, as <see cref="ImportContext.AddSound"/> makes one.</summary>
    Sound,

    /// <summary>A mesh, as <see cref="ImportContext.AddMesh"/> makes one.</summary>
    Mesh,

    /// <summary>A material, as <see cref="ImportContext.AddMaterial"/> makes one.</summary>
    Material,

    /// <summary>An animation clip, as <see cref="ImportContext.AddClip"/> makes one.</summary>
    Clip,

    /// <summary>A prefab, as <see cref="ImportContext.AddPrefab"/> makes one.</summary>
    Prefab,
}

/// <summary>A data asset an importer made: its struct's type and its bytes.</summary>
internal sealed record ImportedData(Type Type, byte[] Bytes);

/// <summary>Something an import made: its label, its kind, and where it is written.</summary>
/// <param name="Label">What it is called among what the file makes.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Artifact">Where it is, its whole path.</param>
internal sealed record ImportedOutput(string Label, ImportedKind Kind, string Artifact)
{
    /// <summary>What an image an import made is kept as before it is imported: a PNG, <c>stem.label.png</c>.</summary>
    public const string SourceExtension = ".png";

    /// <summary>What is kept beside an image an import made: its <see cref="ImportedImageInfo"/>, <c>stem.label.image.json</c>.</summary>
    public const string InfoExtension = ".image.json";

    /// <summary>What is kept beside a sound an import made: its <see cref="ImportedSoundInfo"/>, <c>stem.label.sound.json</c>.</summary>
    public const string SoundInfoExtension = ".sound.json";

    /// <summary>What is kept beside a mesh an import made: its <see cref="ImportedMeshInfo"/>, <c>stem.label.mesh.json</c>.</summary>
    public const string MeshInfoExtension = ".mesh.json";

    /// <summary>The folder of the imports, in a project's cache folder.</summary>
    public const string Folder = "imports";

    /// <summary>
    /// What a thing of <paramref name="kind"/> an import made is kept as, with its dot: <c>.ttf</c>,
    /// <c>.ktx2</c>, <c>.asset</c>, <c>.abymesh</c>, <c>.mat</c>, <c>.anim</c>, <c>.prefab</c>, and
    /// <c>.sound</c> for a sound in whichever format it is kept, which is read by what it holds.
    /// </summary>
    public static string ExtensionOf(ImportedKind kind) => kind switch
    {
        ImportedKind.Font => ".ttf",
        ImportedKind.Image => ".ktx2",
        ImportedKind.Data => DataAssetFile.Extension,
        ImportedKind.Sound => ".sound",
        ImportedKind.Mesh => ".abymesh",
        ImportedKind.Material => MaterialFiles.Extension,
        ImportedKind.Clip => AnimationClipFiles.Extension,
        ImportedKind.Prefab => SceneFile.PrefabExtension,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "no kind an import makes"),
    };

    /// <summary>The folder a file's imports are written to in the cache folder <paramref name="cache"/>, its whole path.</summary>
    public static string FolderOf(string cache, AssetGuid id) => System.IO.Path.Combine(cache, Folder, id.ToString()[..2]);

    /// <summary>
    /// Where what a file's import made under <paramref name="label"/> is in the cache folder
    /// <paramref name="cache"/>, its whole path, whether or not it is there.
    /// </summary>
    public static string ArtifactOf(string cache, AssetGuid id, string label, ImportedKind kind) =>
        System.IO.Path.Combine(FolderOf(cache, id), $"{id}.{label}{ExtensionOf(kind)}");
}

/// <summary>
/// Something an import made, as the file's sidecar keeps it: its label, its kind, an image's slices by
/// their names, in order, and a data asset's kind - what its keys are made of where the file is
/// addressable.
/// </summary>
/// <param name="Label">What it is called among what the file makes.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Slices">An image's slices' names, in order; empty for none, and for anything but an image.</param>
public sealed record MadeAsset(string Label, ImportedKind Kind, IReadOnlyList<string> Slices)
{
    /// <summary>Something of no slices.</summary>
    public MadeAsset(string label, ImportedKind kind)
        : this(label, kind, [])
    {
    }

    /// <summary>A data asset's kind, by its struct's full name: <c>Game.Weapon</c>; null for anything but a data asset.</summary>
    public string? DataType { get; init; }

    /// <inheritdoc/>
    public bool Equals(MadeAsset? other) =>
        other is not null && Label == other.Label && Kind == other.Kind && DataType == other.DataType && Slices.SequenceEqual(other.Slices, StringComparer.Ordinal);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Label, Kind, Slices.Count);
}

/// <summary>What an import came to: what it made, what it read beside the file, what it said, or why it failed.</summary>
/// <param name="Outputs">What it made, in order.</param>
/// <param name="Reads">The files it read beside the one imported, by their whole paths.</param>
/// <param name="Warnings">What it said of the file, going on.</param>
/// <param name="Problem">Why it made nothing: what the importer threw, or the engine refused; null where it worked.</param>
internal sealed record FileImportLanded(IReadOnlyList<ImportedOutput> Outputs, IReadOnlyList<string> Reads, IReadOnlyList<string> Warnings, string? Problem)
{
    /// <summary>
    /// The prefabs it made, by their labels, not written yet: each is built in the editor's world, where
    /// the game's components are, with <see cref="World.WriteImportedPrefab"/>.
    /// </summary>
    public IReadOnlyDictionary<string, ImportedPrefab> Prefabs { get; init; } = new Dictionary<string, ImportedPrefab>();
}

/// <remarks>The importers a schedule's plugins registered; see <see cref="ImportFiles{T}"/>.</remarks>
public sealed partial class Schedule
{
    private readonly List<string> _importers = [];

    /// <summary>
    /// Has the editor import the files <typeparamref name="T"/>'s <see cref="ImportsAttribute"/> names
    /// with it: what the plugin the engine's source generator writes for a game's or a package's
    /// importers calls, for an <see cref="EditorOnlyAttribute"/> plugin's <see cref="IPlugin.Build"/>;
    /// let go of with this schedule.
    /// </summary>
    /// <typeparam name="T">The importer.</typeparam>
    /// <returns>This schedule, for chaining.</returns>
    /// <exception cref="InvalidOperationException">It is not marked <see cref="ImportsAttribute"/>, or its extension is none.</exception>
    public Schedule ImportFiles<T>()
        where T : FileImporter, new()
    {
        ImportsAttribute imports = typeof(T).GetCustomAttribute<ImportsAttribute>(inherit: false)
            ?? throw new InvalidOperationException($"{typeof(T).Name} imports nothing: mark it [Imports(\".ext\")].");
        string extension = imports.Extension.ToLowerInvariant();
        if (!World.IsImportedExtension(extension))
        {
            throw new InvalidOperationException($"{typeof(T).Name} imports '{imports.Extension}', which is no extension: a dot, then letters and digits.");
        }

        var importer = new T();
        string name = typeof(T).FullName ?? typeof(T).Name;
        SettingsType? settings = importer.SettingsType is { } type
            ? World.ImportSettingsTypeOf(type)
                ?? throw new InvalidOperationException($"{type.Name}, {typeof(T).Name}'s settings, is not described: mark it [ImportSettings], and build the game with the engine's source generator.")
            : null;
        var info = new ImporterInfo(name, extension, imports.Version, imports.Title ?? World.Words(typeof(T).Name), typeof(T).Assembly.GetName().Name ?? string.Empty, settings);
        World.Imports(new World.Importer(info, importer, this));
        _importers.Add(name);
        return this;
    }

    /// <summary>Lets go of the importers this schedule registered.</summary>
    private void ForgetImporters()
    {
        foreach (string name in _importers)
        {
            World.ForgetImporter(name, this);
        }

        _importers.Clear();
    }
}

/// <remarks>
/// The importers of files packages and the game declare, which the editor runs; see
/// <see cref="Schedule.ImportFiles{T}"/>.
/// </remarks>
public sealed partial class World
{
    private readonly Lock _importing = new();
    private readonly List<Importer> _importerList = [];
    private readonly Dictionary<string, RegisteredImportSettings> _importSettings = new(StringComparer.Ordinal);
    private int _importersVersion;

    /// <summary>A number that changes as importers are registered and let go of, for the editor to see they have.</summary>
    public int ImportersVersion
    {
        get
        {
            lock (_importing)
            {
                return _importersVersion;
            }
        }
    }

    /// <summary>The importers the plugins registered, in the order they were.</summary>
    public IReadOnlyList<ImporterInfo> Importers()
    {
        lock (_importing)
        {
            return [.. _importerList.Select(importer => importer.Info)];
        }
    }

    /// <summary>
    /// Imports a file as <paramref name="job"/> says, in the background: its importer run, each thing it
    /// made written where the job says; then <paramref name="done"/> told what it came to, on that
    /// thread. An importer no plugin registered fails, saying so.
    /// </summary>
    /// <returns>The import, under way.</returns>
    internal Task ImportFile(FileImportJob job, Action<FileImportLanded> done)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(done);

        Importer? importer;
        lock (_importing)
        {
            importer = _importerList.Find(held => held.Info.Name == job.Importer);
        }

        // The kinds of data asset as they are now, which what it makes is written as, off this thread.
        Dictionary<Type, DataAssetType> kinds = _dataAssets.Values.ToDictionary(held => held.Type, held => held.Described);
        return Browser.OffFrame(() => done(RunImport(importer, job, kinds)));
    }

    /// <summary>
    /// Draws a file's settings for the importer <paramref name="importer"/> with <paramref name="ui"/>,
    /// their bytes <paramref name="settings"/>, which are left as they are after. One that throws is
    /// said in the logs. Engine thread, while the editor's panels are drawn.
    /// </summary>
    /// <returns>Whether they were changed this frame.</returns>
    public bool DrawImportSettings(string importer, EditorUi ui, byte[] settings)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(importer);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(settings);

        Importer? found;
        lock (_importing)
        {
            found = _importerList.Find(held => held.Info.Name == importer);
        }

        if (found?.Info.Settings is not { } type || settings.Length != type.Start.Length)
        {
            return false;
        }

        try
        {
            return found.Run.Draw(ui, settings);
        }
        catch (Exception failed) when (failed is not OutOfMemoryException)
        {
            Log.Write(LogSeverity.Warning, "editor", $"{found.Info.Title}'s settings could not be drawn: {failed.Message}");
            return false;
        }
    }

    /// <summary>
    /// Says the font imported from the project's file <paramref name="path"/> is kept at
    /// <paramref name="artifact"/>: what a sheet's <c>@font-face</c> naming the file reads, read again
    /// where it has been. The editor's, as each import lands.
    /// </summary>
    internal void UseImportedFont(string path, string artifact)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentException.ThrowIfNullOrEmpty(artifact);
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_font_imported(_handle, path, artifact));
    }

    /// <summary>
    /// Says the mesh an import made, loaded by <paramref name="path"/> - <c>rocks.vox#Rock</c>, or the
    /// file's own path for the first thing its import made - is kept in the mesh file
    /// <paramref name="artifact"/> under <paramref name="label"/>: read out of it from now on, and
    /// read again where it is loaded. The editor's, as each import lands.
    /// </summary>
    public void UseImportedMesh(string path, string artifact, string label)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentException.ThrowIfNullOrEmpty(artifact);
        ArgumentException.ThrowIfNullOrEmpty(label);
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_mesh_use_imported(_handle, path, artifact, label));
        }
    }

    /// <summary>
    /// Says the material an import made, loaded by <paramref name="path"/>, is kept as the material
    /// file <paramref name="file"/>: read as it says from now on, and read again where it is loaded.
    /// The editor's, as each import lands.
    /// </summary>
    public void UseImportedMaterial(string path, string file)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentException.ThrowIfNullOrEmpty(file);
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_material_use_imported(_handle, path, file));
        }
    }

    /// <summary>
    /// Says the clip an import made, loaded by <paramref name="path"/> - <c>hero.ase#Walk</c>, or the
    /// file's own path for the first thing its import made - is kept as the clip file
    /// <paramref name="file"/>: read from it from now on, and read again where it is loaded. The
    /// editor's, as each import lands.
    /// </summary>
    public void UseImportedClip(string path, string file)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentException.ThrowIfNullOrEmpty(file);
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_clip_use_imported(_handle, path, file));
        }
    }

    /// <summary>
    /// Builds the prefab the import of <paramref name="path"/> made under <paramref name="label"/> in
    /// this world, where the game's components are registered, and writes it as a prefab's file to
    /// <paramref name="artifact"/>: what <see cref="PrefabFolder"/> reads for <c>path#label</c>. What is
    /// built is taken away again within the call, so no frame sees it. The editor's, as each import
    /// lands, after it has said where the import's meshes, materials and images are. Engine thread.
    /// </summary>
    /// <param name="prefab">The prefab, as the importer described it.</param>
    /// <param name="path">The imported file's path.</param>
    /// <param name="label">The prefab's label.</param>
    /// <param name="artifact">Where its file is written.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    /// <returns>How many entities it has.</returns>
    /// <exception cref="InvalidOperationException">A component it carries is not registered in this world.</exception>
    /// <exception cref="AbyssException">What it is drawn with cannot be loaded, or an image has no slice of a name it gives.</exception>
    public int WriteImportedPrefab(ImportedPrefab prefab, string path, string label, string artifact, AssetDatabase database)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(prefab);
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentException.ThrowIfNullOrEmpty(label);
        ArgumentException.ThrowIfNullOrEmpty(artifact);
        ArgumentNullException.ThrowIfNull(database);

        SceneDocument document = prefab.Build(this, path, database.IdOf(path), label, database);
        Directory.CreateDirectory(Path.GetDirectoryName(artifact) ?? ".");
        using (var stream = new FileStream(artifact, FileMode.Create, FileAccess.Write))
        {
            SceneJson.Write(document, stream);
        }

        return document.Entities.Count;
    }

    /// <summary>
    /// Registers an importer's settings struct: as a component nothing carries, so its fields are
    /// described, shown and kept as a component's are. What the generator behind
    /// <see cref="ImportSettingsAttribute"/> calls; a game's or a package's registration calls that.
    /// </summary>
    /// <remarks>The same struct again is the registration it had.</remarks>
    /// <typeparam name="T">The struct.</typeparam>
    /// <param name="fields">Where its fields are, measured.</param>
    /// <param name="hints">What its fields' attributes say of showing them.</param>
    /// <param name="name">Its full name, which its component is registered by.</param>
    /// <param name="start">What it starts as.</param>
    /// <returns>The struct, as a component of this world.</returns>
    public ComponentType<T> RegisterImportSettings<T>(
        ReadOnlySpan<ComponentFieldSpec> fields,
        ReadOnlySpan<FieldHint> hints,
        string name,
        in T start)
        where T : unmanaged
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (_importSettings.TryGetValue(name, out RegisteredImportSettings? held) && held.Type == typeof(T))
        {
            return new ComponentType<T>(held.Component.Value);
        }

        ComponentType<T> described = RegisterComponent<T>(fields, hints, name, start);
        var type = new SettingsType(
            typeof(T).Name,
            name,
            name,
            LayoutOf(described.Id)?.Fields ?? [],
            HintsOf(described.Id),
            StartOf(described.Id));
        _importSettings[name] = new RegisteredImportSettings(typeof(T), type, described.Id);
        return described;
    }

    /// <summary>Whether <paramref name="component"/> names an importer's settings struct, which no entity carries.</summary>
    internal bool IsImportSettingsComponent(string component) => _importSettings.ContainsKey(component);

    /// <summary><paramref name="type"/> as an importer's settings, described; null where it is none registered here.</summary>
    internal SettingsType? ImportSettingsTypeOf(Type type) =>
        _importSettings.Values.FirstOrDefault(held => held.Type == type)?.Described;

    /// <summary>Whether <paramref name="extension"/>, lowercase, is one an importer can read: a dot, then letters and digits.</summary>
    internal static bool IsImportedExtension(string extension) => ExtensionPattern().IsMatch(extension);

    /// <summary>A class's name in words: <c>Bitmap Font Importer</c> for <c>BitmapFontImporter</c>.</summary>
    internal static string Words(string name) => WordStart().Replace(name, " $1").Trim();

    /// <summary>Registers an importer, in place of one of its name.</summary>
    internal void Imports(Importer importer)
    {
        lock (_importing)
        {
            _importerList.RemoveAll(held => held.Info.Name == importer.Info.Name);
            _importerList.Add(importer);
            _importersVersion++;
        }
    }

    /// <summary>Lets go of an importer, unless another schedule has registered it since.</summary>
    internal void ForgetImporter(string name, Schedule by)
    {
        lock (_importing)
        {
            if (_importerList.RemoveAll(held => held.Info.Name == name && held.By == by) > 0)
            {
                _importersVersion++;
            }
        }
    }

    /// <summary>One import, on a thread of its own: the importer run, then each thing it made written.</summary>
    private static FileImportLanded RunImport(Importer? importer, FileImportJob job, Dictionary<Type, DataAssetType> kinds)
    {
        if (importer is null)
        {
            return new FileImportLanded([], [], [], $"no importer called {job.Importer} is registered: its package may be gone, or its code may not have built");
        }

        var context = new ImportContext(job.Path, job.FullPath);
        try
        {
            importer.Run.Run(context, job.Settings);
            List<ImportedOutput> outputs = [];
            Dictionary<string, ImportedPrefab> prefabs = [];
            Directory.CreateDirectory(job.Artifacts);
            foreach ((string label, ImportedKind kind, object made) in context.Made)
            {
                string stem = Path.Combine(job.Artifacts, $"{job.Stem}.{label}");
                string artifact = stem + ImportedOutput.ExtensionOf(kind);
                switch (made)
                {
                    case ImageFont font:
                        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_image_font_build(font.Spec(), artifact));
                        break;
                    case ImportedImage image:
                        // Kept as a PNG, which a build imports again for each platform as it does any
                        // image file; imported here for this computer's GPUs, as the editor draws it.
                        image.WritePng(stem + ImportedOutput.SourceExtension);
                        ImportedTexture texture = TextureImporter.Import(stem + ImportedOutput.SourceExtension, image.Settings, artifact);
                        File.WriteAllText(stem + ImportedOutput.InfoExtension, new ImportedImageInfo(image.Width, image.Height, image.Settings, image.Sheet, texture).ToJson());
                        break;
                    case ImportedSound sound:
                        sound.Write(artifact);
                        AudioShape shape = AudioImporter.Peaks(artifact, 1).Shape;
                        File.WriteAllText(stem + ImportedOutput.SoundInfoExtension, new ImportedSoundInfo(shape.Frames, shape.SampleRate, shape.Channels, sound.LoadType, sound.Compression).ToJson());
                        break;
                    case ImportedMeshData mesh:
                        mesh.Write(label, artifact);
                        File.WriteAllText(stem + ImportedOutput.MeshInfoExtension, new ImportedMeshInfo(mesh.Positions.Length, mesh.Triangles).ToJson());
                        break;
                    case ImportedMaterial material:
                        File.WriteAllText(artifact, material.ToJson());
                        break;
                    case AnimationClipDocument clip:
                        File.WriteAllText(artifact, clip.Text());
                        break;

                    // Built in the editor's world as the import lands, where the game's components
                    // are: see World.WriteImportedPrefab.
                    case ImportedPrefab prefab:
                        prefabs[label] = prefab;
                        break;
                    case ImportedData data:
                        DataAssetType described = kinds.GetValueOrDefault(data.Type)
                            ?? throw new InvalidOperationException($"{data.Type.Name} is no kind of data asset: mark it [DataAsset], and build the code with the engine's source generator.");
                        File.WriteAllText(artifact, DataAssetFile.Write(described, data.Bytes));
                        break;
                }

                outputs.Add(new ImportedOutput(label, kind, artifact));
            }

            return new FileImportLanded(outputs, [.. context.Reads], [.. context.Warnings], null) { Prefabs = prefabs };
        }
        catch (Exception failed) when (failed is not OutOfMemoryException)
        {
            return new FileImportLanded([], [.. context.Reads], [.. context.Warnings], failed.Message);
        }
    }

    [GeneratedRegex("^\\.[a-z0-9]+$")]
    private static partial Regex ExtensionPattern();

    [GeneratedRegex("(?<=[a-z0-9])([A-Z])")]
    private static partial Regex WordStart();

    /// <summary>An importer, what it runs, and the schedule that registered it.</summary>
    internal sealed record Importer(ImporterInfo Info, FileImporter Run, Schedule By);

    /// <summary>A registered settings struct: its type, its description, and its component.</summary>
    private sealed record RegisteredImportSettings(Type Type, SettingsType Described, ComponentId Component);
}

/// <summary>
/// A file's importer settings as its sidecar keeps them (<see cref="AssetDatabase.ImporterSettingsOf"/>):
/// their fields as a JSON object, as a project's settings file keeps a struct's.
/// </summary>
public static class ImportSettingsFile
{
    /// <summary>
    /// The settings' bytes, made of what a sidecar keeps: what they start as, each field it names
    /// written over them. What cannot be read is said, and left as it starts.
    /// </summary>
    /// <param name="type">The settings' struct, described.</param>
    /// <param name="json">What the sidecar keeps, a JSON object; null for nothing set.</param>
    /// <param name="where">The file, for what is said.</param>
    public static (byte[] Bytes, IReadOnlyList<string> Problems) Read(SettingsType type, string? json, string where)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(where);
        byte[] bytes = (byte[])type.Start.Clone();
        if (json is null)
        {
            return (bytes, []);
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return (bytes, [$"{where}'s import settings are no JSON object, so they are as they start"]);
            }

            List<string> problems = [];
            StructFields.Read(document.RootElement, type.Fields, type.Hints, bytes, where, problems);
            return (bytes, problems);
        }
        catch (JsonException refused)
        {
            return ((byte[])type.Start.Clone(), [$"{where}'s import settings are not JSON, so they are as they start: {refused.Message}"]);
        }
    }

    /// <summary>What a sidecar keeps of settings whose bytes are <paramref name="bytes"/>: every field, as a JSON object; null where they are as they start.</summary>
    /// <param name="type">The settings' struct, described.</param>
    /// <param name="bytes">Their bytes, as long as the struct.</param>
    public static string? Write(SettingsType type, ReadOnlySpan<byte> bytes)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (bytes.SequenceEqual(type.Start))
        {
            return null;
        }

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            StructFields.Write(writer, type.Fields, type.Hints, bytes);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }
}
