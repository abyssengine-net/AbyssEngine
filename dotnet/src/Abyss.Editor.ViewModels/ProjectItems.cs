namespace Abyss.Editor.ViewModels;

/// <summary>Something the project browser shows: a folder, or a file in one.</summary>
public abstract class ProjectItemViewModel
{
    private protected ProjectItemViewModel(string path, string name)
    {
        Path = path;
        Name = name;
    }

    /// <summary>
    /// Its path from the project's folder with forward slashes, starting with its top-level folder:
    /// <c>assets/models/pyramid.gltf</c> or <c>scripts/Wobble.cs</c>.
    /// </summary>
    /// <remarks>
    /// Starting at the top-level folder means files in different top-level folders never collide; the
    /// engine's asset path is the part under <c>assets</c> (<see cref="AssetEntryViewModel.AssetPath"/>).
    /// Forward slashes are what the engine resolves and what a saved scene records, so a project reads
    /// the same on every machine. The project folder itself, above the top-level folders, is empty.
    /// </remarks>
    public string Path { get; }

    /// <summary>Its own name: the file's, or the folder's.</summary>
    public string Name { get; }

    /// <summary>
    /// What the browser calls it: a folder's name, and a file's without its extension -
    /// <c>pyramid</c> for <c>pyramid.gltf</c> - which its icon and its color say, and pointing at it
    /// spells out. A name that is all extension, as <c>.gitignore</c> is, is shown whole.
    /// </summary>
    public string Shown => IsFolder || System.IO.Path.GetFileNameWithoutExtension(Name) is not { Length: > 0 } stem ? Name : stem;

    /// <summary>What a file's name has after <see cref="Shown"/>: its extension, <c>.gltf</c>; empty for a folder.</summary>
    public string Extension => Name[Shown.Length..];

    /// <summary>Whether it is a folder, which opens, rather than a file, which loads.</summary>
    public abstract bool IsFolder { get; }

    /// <summary>What the bottom of the browser says about it, in words.</summary>
    public abstract string Report { get; }
}

/// <summary>
/// A slice of an image cut into sprites, shown beside its image once the image is opened in the
/// Project panel: dragged onto the Scene panel, the hierarchy or a sprite's Image slot, it makes a
/// sprite drawing it, or has one draw it. Not a file: it is renamed, moved and taken away in the
/// Sprite Editor, never as one.
/// </summary>
public sealed class SliceEntryViewModel : ProjectItemViewModel
{
    internal SliceEntryViewModel(AssetEntryViewModel image, Abyss.Core.SpriteSlice slice)
        : base($"{image.Path}#{slice.IdText}", slice.Name)
    {
        Image = image;
        Slice = slice;
        ImagePath = image.AssetPath;
    }

    /// <summary>A slice of an image an importer made of <paramref name="file"/>, the one it labels <paramref name="label"/>.</summary>
    internal SliceEntryViewModel(AssetEntryViewModel file, string label, Abyss.Core.SpriteSlice slice)
        : base($"{file.Path}#{label}#{slice.IdText}", slice.Name)
    {
        Image = file;
        Slice = slice;
        Label = label;
        ImagePath = file.AssetPath is { } asset ? $"{asset}#{label}" : null;
    }

    /// <summary>The file it is a slice of: the image, or the file an importer made its image of.</summary>
    public AssetEntryViewModel Image { get; }

    /// <summary>The slice.</summary>
    public Abyss.Core.SpriteSlice Slice { get; }

    /// <summary>The label of the image an importer made it of, among what it made of <see cref="Image"/>; null for a slice of an image file.</summary>
    public string? Label { get; }

    /// <summary>
    /// What a sprite names its image by: the image's path under the assets, <c>sprites/hero.png</c>, or
    /// the part of a file an importer made, <c>sprites/hero.ase#Sheet</c>; null for a file outside them.
    /// </summary>
    public string? ImagePath { get; }

    /// <summary>Whether its image is one an importer made, which the importer cuts, not the Sprite Editor.</summary>
    public bool Imported => Label is not null;

    /// <inheritdoc/>
    public override bool IsFolder => false;

    /// <inheritdoc/>
    public override string Report => $"{Name}, a slice of {(Label is { } label ? $"{Image.Name}#{label}" : Image.Name)}, {Slice.Width} by {Slice.Height}";
}

/// <summary>
/// Something of a file shown beside it once it is opened in the Project panel, as an image's slices
/// are: a part of a model's file (<see cref="ModelPartViewModel"/>), or what an importer made of a
/// file (<see cref="ImportedPartViewModel"/>). Not a file: the file is renamed, moved and taken away,
/// never what is in it.
/// </summary>
public abstract class FilePartViewModel : ProjectItemViewModel
{
    private protected FilePartViewModel(AssetEntryViewModel file, string path, string name)
        : base(path, name)
    {
        File = file;
    }

    /// <summary>The file it is of.</summary>
    public AssetEntryViewModel File { get; }

    /// <summary>What a slot names it by, its file's path under the assets and its key; null for what no slot takes, or a file outside the assets.</summary>
    public abstract string? Reference { get; }

    /// <inheritdoc/>
    public override bool IsFolder => false;
}

/// <summary>
/// What a package's or the game's importer made of a file - an image, a font - shown beside the file
/// once it is opened in the Project panel, an image's slices after it. Picked, the file's Inspector
/// shows it; an image dragged onto a sprite's or an interface's slot is the image it draws.
/// </summary>
public sealed class ImportedPartViewModel : FilePartViewModel
{
    internal ImportedPartViewModel(AssetEntryViewModel file, string label, Abyss.Core.ImportedKind kind, Abyss.Core.ImportedImageInfo? image)
        : base(file, $"{file.Path}#{label}", label)
    {
        Label = label;
        Kind = kind;
        Picture = image;
    }

    /// <summary>What the import calls it among what it made: <c>Sheet</c>.</summary>
    public string Label { get; }

    /// <summary>What it is.</summary>
    public Abyss.Core.ImportedKind Kind { get; }

    /// <summary>An image's size, settings and slices, as its import kept them; null for anything else, or one not kept.</summary>
    public Abyss.Core.ImportedImageInfo? Picture { get; }

    /// <summary>A data asset's kind, by its struct's full name, <c>Game.Weapon</c>; null for anything else, or one not kept.</summary>
    public string? DataType { get; init; }

    /// <summary>A sound's length, rate, channels and settings, as its import kept them; null for anything else, or one not kept.</summary>
    public Abyss.Core.ImportedSoundInfo? Sound { get; init; }

    /// <summary>A mesh's corners and triangles, as its import kept them; null for anything else, or one not kept.</summary>
    public Abyss.Core.ImportedMeshInfo? Mesh { get; init; }

    /// <summary>A clip, as its import kept it; null for anything else, or one not kept.</summary>
    public Abyss.Core.AnimationClipDocument? Clip { get; init; }

    /// <summary>How many entities a prefab has, as its import built it; null for anything else, or one not built.</summary>
    public int? Entities { get; init; }

    /// <summary>What a slot names it by: <c>sprites/hero.ase#Sheet</c>.</summary>
    public override string? Reference => File.AssetPath is { } file ? $"{file}#{Label}" : null;

    /// <inheritdoc/>
    public override string Report => Picture is { } image
        ? $"{Name}, an image of {File.Name}, {image.Width} by {image.Height}"
        : Kind == Abyss.Core.ImportedKind.Data ? $"{Name}, a data asset of {File.Name}"
        : Sound is { } sound ? $"{Name}, a sound of {File.Name}, {sound.Length.TotalSeconds:0.##} seconds"
        : Mesh is { } mesh ? $"{Name}, a mesh of {File.Name}, {mesh.Triangles} triangles"
        : Clip is { } clip ? $"{Name}, a clip of {File.Name}, {clip.Length:0.##} seconds"
        : Entities is { } entities ? $"{Name}, a prefab of {File.Name}, {entities} {(entities == 1 ? "entity" : "entities")}"
        : $"{Name}, a {Kind.ToString().ToLowerInvariant()} of {File.Name}";
}

/// <summary>What part of a model's file a <see cref="ModelPartViewModel"/> is.</summary>
public enum ModelPartKind
{
    /// <summary>A mesh it draws: a primitive of one, drawn with one material.</summary>
    Mesh,

    /// <summary>A material its meshes are drawn with, as the file has it.</summary>
    Material,

    /// <summary>A clip it plays.</summary>
    Clip,

    /// <summary>Its skeleton: the tree of bones its clips move and its skins bend by.</summary>
    Skeleton,
}

/// <summary>
/// A part of a model's file - a mesh, a material, a clip or its skeleton - shown beside the model
/// once it is opened in the Project panel, as an image's slices are. Picked, the model's Inspector
/// shows it; a clip dragged onto a controller's state is the clip it plays, a mesh onto a Mesh 3D's
/// slot the mesh it draws. Not a file: the model is renamed, moved and taken away, never its parts.
/// </summary>
public sealed class ModelPartViewModel : FilePartViewModel
{
    internal ModelPartViewModel(AssetEntryViewModel model, ModelPartKind kind, string key, string name)
        : base(model, $"{model.Path}#{kind}:{key}", name)
    {
        Kind = kind;
        Key = key;
    }

    /// <summary>The model it is a part of.</summary>
    public AssetEntryViewModel Model => File;

    /// <summary>What part it is.</summary>
    public ModelPartKind Kind { get; }

    /// <summary>
    /// What the model knows it by: a mesh's label, <c>Mesh0/Primitive0</c>, a material's,
    /// <c>Material0</c>, a clip's name; empty for the skeleton.
    /// </summary>
    public string Key { get; }

    /// <summary>
    /// What a slot names it by, the model's path under the assets and its key: <c>models/fox.glb#Walk</c>
    /// for a clip, <c>models/fox.glb#Mesh0/Primitive0</c> for a mesh, <c>models/fox.glb#Material0</c> for a
    /// material; null for the skeleton, which no slot takes, or a model outside the assets.
    /// </summary>
    public override string? Reference => Model.AssetPath is { } model && Kind != ModelPartKind.Skeleton ? $"{model}#{Key}" : null;

    /// <inheritdoc/>
    public override string Report => $"{Name}, {Kind switch
    {
        ModelPartKind.Mesh => "a mesh",
        ModelPartKind.Material => "a material",
        ModelPartKind.Clip => "a clip",
        _ => "the skeleton",
    }} of {Model.Name}";
}

/// <summary>A folder of the project, and what is in it.</summary>
/// <remarks>
/// <b>Folders are read from the disk, not worked out from the files.</b> A folder somebody has
/// just made is empty, and a folder all the same; one worked out from the paths of the files in
/// it would not exist until something was put there.
/// </remarks>
public sealed class FolderViewModel : ProjectItemViewModel
{
    private readonly List<FolderViewModel> _folders = [];
    private readonly List<AssetEntryViewModel> _files = [];
    private bool _expanded;

    internal FolderViewModel(string path, string name, FolderViewModel? parent)
        : base(path, name)
    {
        Parent = parent;
        Depth = parent is null ? 0 : parent.Depth + 1;
    }

    /// <summary>The folder this one is in, or null for the project's own, which holds the top-level folders.</summary>
    public FolderViewModel? Parent { get; }

    /// <summary>How many folders down from the project's own it is: one for a top-level folder.</summary>
    public int Depth { get; }

    /// <summary>
    /// Whether it is one of the project's top-level folders, <c>assets</c> or <c>scripts</c>, which
    /// the tree starts with and which are not moved, renamed or deleted from the browser.
    /// </summary>
    public bool IsTop => Parent is { Parent: null };

    /// <summary>The folders in it, by name.</summary>
    public IReadOnlyList<FolderViewModel> Folders => _folders;

    /// <summary>The files in it, by name.</summary>
    public IReadOnlyList<AssetEntryViewModel> Files => _files;

    /// <summary>Whether the tree shows the folders in it.</summary>
    /// <remarks>Meaningless, and harmless, for a folder with no folders in it.</remarks>
    public bool IsExpanded
    {
        get => _expanded;
        set => _expanded = value;
    }

    /// <inheritdoc/>
    public override bool IsFolder => true;

    /// <inheritdoc/>
    public override string Report => (_folders.Count, _files.Count) switch
    {
        (0, 0) => "an empty folder",
        (var folders, var files) => $"a folder: {Count(folders, "folder")}, {Count(files, "file")}",
    };

    /// <summary>Whether <paramref name="other"/> is this folder or one inside it, however deep.</summary>
    public bool Holds(FolderViewModel other)
    {
        ArgumentNullException.ThrowIfNull(other);

        for (FolderViewModel? at = other; at is not null; at = at.Parent)
        {
            if (ReferenceEquals(at, this))
            {
                return true;
            }
        }

        return false;
    }

    internal void Add(FolderViewModel folder) => _folders.Add(folder);

    internal void Add(AssetEntryViewModel file) => _files.Add(file);

    /// <summary>Puts what is in it in name order, as the browser shows it.</summary>
    internal void Sort()
    {
        _folders.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
        _files.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
    }

    private static string Count(int count, string what) => count == 1 ? $"1 {what}" : $"{count} {what}s";
}
