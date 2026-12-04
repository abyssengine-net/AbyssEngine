using System.Globalization;
using System.Text.Json;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Pictures of the project's materials for the Project panel's tiles: each material drawn by the
/// engine on a sphere - or one running a sprite's shader on a sprite, which is all it draws - once,
/// and kept as a PNG in the project's cache, which a tile shows as it shows an image
/// (<see cref="ProjectThumbnails"/>). A material is drawn again once its file, an image it names or
/// its shader changes.
/// </summary>
/// <remarks>
/// <para>
/// <b>Kept by identity</b> in <c>cache/thumbnails</c>, <c>b6/b612....png</c>, so a material renamed
/// or moved keeps its picture. Beside each is what it was drawn from, a line: the material file's
/// length and when it was written, then each image's and its shader's. A picture whose line is
/// another is shown while it is drawn again.
/// </para>
/// <para>
/// <b>One at a time</b>, as the engine draws them (<see cref="World.TakeThumbnail"/>), and only those
/// a tile asks for, so a folder never opened draws nothing; one whose images are being imported waits
/// for them. One the engine gives up on is not asked for again until it changes.
/// </para>
/// </remarks>
public sealed class MaterialThumbnails
{
    /// <summary>The folder in the project's cache the pictures are kept in.</summary>
    public const string FolderName = "thumbnails";

    private const string Source = "thumbnails";

    private readonly IEngineGateway _engine;
    private readonly Func<string, bool> _importing;
    private readonly Func<string, ShaderKind?> _drawn;
    private readonly Dictionary<string, Known> _known = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _wanted = [];
    private AssetDatabase? _database;
    private Drawing? _drawing;
    private bool _drawless;

    /// <summary>Makes the pictures of a project, none until it is opened.</summary>
    /// <param name="engine">The engine thread, which draws them.</param>
    /// <param name="importing">Whether an image, by its path under the asset root, is being imported, which a material drawn with it waits for.</param>
    /// <param name="drawn">What the shader of a material file, by its path under the asset root, draws: a sprite's or a UI element's is pictured flat on one (<see cref="MaterialPreview.Flat"/>) rather than on a sphere.</param>
    internal MaterialThumbnails(IEngineGateway engine, Func<string, bool> importing, Func<string, ShaderKind?> drawn)
    {
        _engine = engine;
        _importing = importing;
        _drawn = drawn;
    }

    /// <summary>The folder the pictures are kept in, its whole path; empty before a project is opened.</summary>
    public string Root { get; private set; } = string.Empty;

    /// <summary>Whether a picture is being drawn or waits to be.</summary>
    public bool Busy => _drawing is not null || _wanted.Count > 0;

    /// <summary>Opens the pictures of the project at <paramref name="home"/>, forgetting any other's.</summary>
    /// <param name="home">The project's folder.</param>
    /// <param name="database">Its files.</param>
    public void Open(string home, AssetDatabase database)
    {
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(database);

        Root = Path.Combine(home, TextureCache.FolderName, FolderName);
        _database = database;
        _known.Clear();
        _wanted.Clear();
    }

    /// <summary>
    /// The picture of the material <paramref name="path"/> as a tile shows it: its PNG and which
    /// version of it it is, the last drawn while it is drawn again; or null while none has been drawn,
    /// its tile showing its icon. Asks for it to be drawn where it is not drawn as it is now.
    /// </summary>
    /// <param name="path">The material, by its path under the asset root.</param>
    public (string File, string Version)? PictureOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (_database is null || Root.Length == 0 || !_database.IdOf(path).Known)
        {
            return null;
        }

        Known known = KnownOf(path);
        if (known.Drawn != known.Stamp)
        {
            Want(path, known);
        }

        return known.Drawn is { } drawn && File.Exists(known.File) ? (known.File, drawn) : null;
    }

    /// <summary>Looks again at what each material asked for was drawn from, as the editor does when something on the disk changed.</summary>
    public void Sync()
    {
        foreach ((string path, Known known) in _known.ToArray())
        {
            _known[path] = known with { Stamp = StampOf(path) };
        }
    }

    /// <summary>Looks again at what one material was drawn from, as the editor does when its file is saved: by its inspector or by anything else.</summary>
    /// <param name="path">The material, by its path under the asset root.</param>
    public void Sync(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (_database is not null && _known.TryGetValue(path, out Known? known))
        {
            _known[path] = known with { Stamp = StampOf(path) };
        }
    }

    /// <summary>
    /// Moves the drawing on, on the interface thread every frame: the next material asked for drawn
    /// once nothing is, and one the engine is done with taken back.
    /// </summary>
    public void Pump()
    {
        if (_drawless || _database is not { } database)
        {
            return;
        }

        if (_drawing is { Entity: not 0 } drawing)
        {
            _engine.Post(world => Collect(world, drawing));
            return;
        }

        if (_drawing is not null)
        {
            return;
        }

        int next = _wanted.FindIndex(path => !Waits(path));
        if (next < 0)
        {
            return;
        }

        string path = _wanted[next];
        _wanted.RemoveAt(next);
        Known known = KnownOf(path);
        if (known.Drawn == known.Stamp || known.Refused == known.Stamp)
        {
            return;
        }

        var document = new SceneDocument();
        if (MaterialPreview.Flat(_drawn(path), "Material Thumbnail", path) is { } flat)
        {
            document.Entities.Add(flat);
        }
        else
        {
            document.Assets.Add(new SceneAsset { Name = "Sphere", Kind = SceneAssetKind.Mesh });
            document.Assets.Add(new SceneAsset { Name = "material", Kind = SceneAssetKind.Material, Path = path, Guid = database.IdOf(path) });
            document.Entities.Add(new SceneEntity { Name = "Material Thumbnail", Mesh = "Sphere", Material = "material" });
        }

        var asked = new Drawing(path, known.Stamp, 0);
        _drawing = asked;
        _engine.Post(world => Start(world, document, database, asked, known.File));
    }

    /// <summary>Waits until every picture asked for so far is drawn or given up on, for a world that is stepped meanwhile: for tests.</summary>
    /// <param name="step">Steps the world a frame.</param>
    public void Finish(Action step)
    {
        ArgumentNullException.ThrowIfNull(step);
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);
        while (Busy && !_drawless && DateTime.UtcNow < deadline)
        {
            Pump();
            step();
        }
    }

    /// <summary>The sphere made and handed to the engine to draw, on the engine thread.</summary>
    private void Start(World world, SceneDocument document, AssetDatabase database, Drawing asked, string file)
    {
        if (_drawing != asked)
        {
            return;
        }

        try
        {
            SceneLoad load = SceneFile.Apply(world, document, SceneId.None, database);
            if (load.Entities.Count == 0)
            {
                Refuse(asked);
                return;
            }

            ulong sphere = load.Entities[0];
            try
            {
                world.TakeThumbnail(sphere, file);
            }
            catch (AbyssException)
            {
                Despawn(world, sphere);
                throw;
            }

            _drawing = asked with { Entity = sphere };
        }
        catch (AbyssException refused) when (refused.Status == AbyssStatus.NoRenderer)
        {
            // A world that draws nothing draws no pictures: its tiles keep their icons.
            _drawless = true;
            _drawing = null;
        }
        catch (AbyssException refused)
        {
            Log.Write(LogSeverity.Warning, Source, $"{asked.Path}'s picture is not drawn: {refused.Message}");
            Refuse(asked);
        }
    }

    /// <summary>The engine done with the sphere: taken away, and what it drew written down; on the engine thread.</summary>
    private void Collect(World world, Drawing drawing)
    {
        if (_drawing != drawing || world.FinishedThumbnail() is not { } done)
        {
            return;
        }

        Despawn(world, done.Root);
        _drawing = null;
        if (!done.Written)
        {
            Refuse(drawing);
            return;
        }

        Known known = KnownOf(drawing.Path);
        try
        {
            File.WriteAllText(StampFileOf(known.File), drawing.Stamp);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{drawing.Path}'s picture is drawn again next time: what it was drawn from could not be written down ({error.Message})");
        }

        _known[drawing.Path] = KnownOf(drawing.Path) with { Drawn = drawing.Stamp };
    }

    private static void Despawn(World world, ulong entity)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        commands.Despawn(entity);
        world.Apply(commands);
    }

    /// <summary>A material the engine could not draw, not asked for again until it changes.</summary>
    private void Refuse(Drawing drawing)
    {
        _drawing = null;
        _known[drawing.Path] = KnownOf(drawing.Path) with { Refused = drawing.Stamp };
    }

    private void Want(string path, Known known)
    {
        if (known.Refused != known.Stamp && _drawing?.Path != path && !_wanted.Contains(path, StringComparer.OrdinalIgnoreCase))
        {
            _wanted.Add(path);
        }
    }

    /// <summary>Whether a material waits to be drawn: an image it names is being imported.</summary>
    private bool Waits(string path) => ImagesOf(path).Any(_importing);

    private Known KnownOf(string path)
    {
        if (_known.TryGetValue(path, out Known? known))
        {
            return known;
        }

        string hex = _database!.IdOf(path).ToString();
        string file = Path.Combine(Root, hex[..2], hex + ".png");
        string? drawn = null;
        try
        {
            string stamp = StampFileOf(file);
            drawn = File.Exists(stamp) && File.Exists(file) ? File.ReadAllText(stamp) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A record that cannot be read is no record: the picture is drawn again.
        }

        known = new Known(file, StampOf(path), drawn, null);
        _known[path] = known;
        return known;
    }

    /// <summary>Where the picture of the material <paramref name="path"/> is kept, its whole path.</summary>
    internal string FileOf(string path) => KnownOf(path).File;

    /// <summary>Where what a picture was drawn from is written down, beside it.</summary>
    internal static string StampFileOf(string file) => Path.ChangeExtension(file, ".txt");

    /// <summary>What a material is drawn from, as a line: its file's length and when it was written, then each image's and its shader's.</summary>
    internal string StampOf(string path)
    {
        IEnumerable<string> files = ImagesOf(path).Prepend(path);
        if (ShaderOf(path) is { } shader)
        {
            files = files.Append(shader);
        }

        return string.Join(' ', files.Select(file =>
        {
            var info = new FileInfo(_database!.OnDisk(file));
            return info.Exists
                ? $"{info.Length.ToString(CultureInfo.InvariantCulture)}:{info.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture)}"
                : "-";
        }));
    }

    /// <summary>The images a material file names, by their paths under the asset root as they are now.</summary>
    private List<string> ImagesOf(string path)
    {
        using JsonDocument? material = Read(path);
        if (material is null || !material.RootElement.TryGetProperty("textures", out JsonElement textures) || textures.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        JsonElement ids = material.RootElement.TryGetProperty("ids", out JsonElement said) ? said : default;
        var images = new List<string>();
        foreach (JsonProperty slot in textures.EnumerateObject())
        {
            if (slot.Value.GetString() is not { Length: > 0 } image)
            {
                continue;
            }

            AssetGuid id = ids.ValueKind == JsonValueKind.Object && ids.TryGetProperty(slot.Name, out JsonElement guid) ? AssetGuid.Parse(guid.GetString()) : AssetGuid.None;
            images.Add(_database!.Resolve(id, image) ?? image);
        }

        return images;
    }

    /// <summary>The shader a material file runs, by its path under the asset root; null for the Standard material.</summary>
    private string? ShaderOf(string path)
    {
        try
        {
            (string? shader, AssetGuid id) = MaterialFiles.ShaderOf(File.ReadAllText(_database!.OnDisk(path)));
            return shader is null ? null : _database.Resolve(id, shader) ?? shader;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private JsonDocument? Read(string path)
    {
        try
        {
            return JsonDocument.Parse(File.ReadAllBytes(_database!.OnDisk(path)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>What is known of one material's picture.</summary>
    /// <param name="File">Its PNG, its whole path.</param>
    /// <param name="Stamp">What it is drawn from now.</param>
    /// <param name="Drawn">What the PNG was drawn from, or null where none is.</param>
    /// <param name="Refused">What the engine could not draw it from, or null.</param>
    private sealed record Known(string File, string Stamp, string? Drawn, string? Refused);

    /// <summary>The material being drawn: what it is drawn from, and the sphere the engine draws, once made.</summary>
    private sealed record Drawing(string Path, string Stamp, ulong Entity);
}
