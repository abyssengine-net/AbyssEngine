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
    }

    /// <summary>The image it is a slice of.</summary>
    public AssetEntryViewModel Image { get; }

    /// <summary>The slice.</summary>
    public Abyss.Core.SpriteSlice Slice { get; }

    /// <inheritdoc/>
    public override bool IsFolder => false;

    /// <inheritdoc/>
    public override string Report => $"{Name}, a slice of {Image.Name}, {Slice.Width} by {Slice.Height}";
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
public sealed class ModelPartViewModel : ProjectItemViewModel
{
    internal ModelPartViewModel(AssetEntryViewModel model, ModelPartKind kind, string key, string name)
        : base($"{model.Path}#{kind}:{key}", name)
    {
        Model = model;
        Kind = kind;
        Key = key;
    }

    /// <summary>The model it is a part of.</summary>
    public AssetEntryViewModel Model { get; }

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
    public string? Reference => Model.AssetPath is { } model && Kind != ModelPartKind.Skeleton ? $"{model}#{Key}" : null;

    /// <inheritdoc/>
    public override bool IsFolder => false;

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
