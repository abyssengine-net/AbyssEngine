using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Native;
using Abyss.Tooling;

namespace Abyss.Editor.ViewModels;

/// <summary>One pack a build made: where it is, the group it is the pack of, and what it holds.</summary>
/// <param name="File">The pack, its whole path.</param>
/// <param name="Group">The group it is the pack of: <see cref="AssetAddress.DefaultGroup"/> for the main pack.</param>
/// <param name="Written">What it holds, and how many bytes.</param>
/// <param name="Assets">How many assets it holds, scenes among them.</param>
/// <param name="Scenes">How many of them are scenes.</param>
public sealed record PackMade(string File, string Group, PackWritten Written, int Assets, int Scenes)
{
    /// <summary>What it holds, by path under the asset root.</summary>
    public IReadOnlySet<string> Held { get; init; } = new HashSet<string>();

    /// <summary>
    /// The engine's modules what its scenes and prefabs hold needs, every instance in them included
    /// (<see cref="EngineModules.OfScene"/>).
    /// </summary>
    public IReadOnlySet<string> Modules { get; init; } = new HashSet<string>();

    /// <summary>Whether it is an add-on: built into the add-ons' folder, and not shipped with the game.</summary>
    public bool AddOn { get; init; }

    /// <summary>The identity its stamp gives it, new with each build (<see cref="PackStamp.Pack"/>).</summary>
    public AssetGuid Id { get; init; }

    /// <summary>How its entries are compressed: as <see cref="PackBuilder.CodecFor(TexturePlatform, BuildOptimization, bool)"/> says.</summary>
    public PackCodec Codec { get; init; } = PackCodec.Lz4;
}

/// <summary>What building the packs made: the main pack, every pack, and what could not go into them.</summary>
/// <param name="File">The main pack, its whole path.</param>
/// <param name="Written">What it holds; null where it was not made.</param>
/// <param name="Notes">What could not go into them, or why they were not made, in words.</param>
public sealed record PackBuilt(string File, PackWritten? Written, IReadOnlyList<string> Notes)
{
    /// <summary>Every pack made, the main one first.</summary>
    public IReadOnlyList<PackMade> Packs { get; init; } = [];

    /// <summary>Each file in no group that more than one pack needs, and the packs it was copied into.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Copied { get; init; } = new Dictionary<string, IReadOnlyList<string>>();

    /// <summary>The files no pack holds: nothing reaches them, and they are not addressable.</summary>
    public IReadOnlyList<string> LeftOut { get; init; } = [];

    /// <summary>The packs an earlier build made beside them, taken away.</summary>
    public IReadOnlyList<string> Removed { get; init; } = [];

    /// <summary>The folder the add-ons were built into, with their <c>catalog.json</c>: beside the game's, as <see cref="PackBuilder.AddOnsBeside"/> says.</summary>
    public string AddOns { get; init; } = string.Empty;
}

/// <summary>A scene a build packs though Build Settings does not tick it, and why; see <see cref="PackBuilder.ScenesReached"/>.</summary>
/// <param name="Path">The scene, under the assets.</param>
/// <param name="From">The file that names it, under the assets; null for one its group holds, as addressable.</param>
/// <param name="Group">The group whose pack holds it; null for the game's own pack.</param>
public sealed record ReachedScene(string Path, string? From, string? Group);

/// <summary>
/// Writes a project's packs, for a build and for Window > Addressables > Build Packs: what the
/// build's scenes reach, every UI document (game code may show one by its class) and every
/// addressable asset, in the engine's own formats, into the files a built game reads instead of the
/// folders.
/// </summary>
/// <remarks>
/// <para>
/// What goes in, by path: each image as its import, with its import settings; each model's meshes
/// as their import, with the images it carries; each material file, packed, with every file it names
/// by identity; each game shader as its layout and every variant compiled so far (no WGSL); each
/// scene, prefab and UI document as its column image, with its prefab instances built in and any
/// model material it names made its own; and each stylesheet a document or the theme names, with
/// its imports and the fonts its <c>@font-face</c> rules name. Anything else under the assets is left
/// out, and logged. Last come the build settings (<c>settings/build.json</c>, each scene at its
/// current path), which a game playing from the pack reads first.
/// </para>
/// <para>
/// Imports are brought up to date first: it requests every image and model whose import is not
/// current, and starts once nothing is importing and no shader is compiling, then reads the cache.
/// A variant nobody has drawn is not compiled, so it is not in the pack and draws magenta there, as
/// with Use Compiled Shaders.
/// </para>
/// <para>
/// It runs in the background, a piece at a time on the engine thread where a piece needs the game's
/// world (packing a material, a shader's layout, a scene's image laid out as the game lays out its
/// components) and off it otherwise. The pack is written next to its destination and moved there
/// whole, so a failure leaves the previous pack intact. The status bar shows progress.
/// </para>
/// <para>Interface thread, except for the build itself; results reach the interface at <see cref="Pump"/>.</para>
/// </remarks>
public sealed partial class PackBuilder
{
    private const string Source = "pack";

    private readonly IEngineGateway _engine;
    private readonly ProjectViewModel _project;
    private readonly TextureImports _textures;
    private readonly ModelImports _models;
    private readonly ShaderVariants _variants;
    private string? _waiting;
    private string? _file;
    private string _addOnsWaiting = string.Empty;
    private bool _clean;
    private bool _cleaning;
    private IReadOnlyList<ShaderTarget> _targeting = [ShaderTarget.Native];
    private IReadOnlyList<ShaderTarget> _targets = [ShaderTarget.Native];
    private TexturePlatform _platformWaiting;
    private TexturePlatform _platform;
    private BuildOverrides _overridesWaiting = BuildOverrides.None;
    private BuildOverrides _overrides = BuildOverrides.None;
    private readonly Dictionary<ShaderTarget, ShaderCompiler> _compilers = [];
    private Task<PackBuilt>? _running;
    private int _total;
    private int _done;
    private int _stop;
    private string? _current;

    /// <param name="engine">Where the game's world packs what needs it.</param>
    /// <param name="project">The project packed.</param>
    /// <param name="textures">Its images' imports.</param>
    /// <param name="models">Its models' imports.</param>
    /// <param name="variants">Its shaders' compiled variants.</param>
    public PackBuilder(IEngineGateway engine, ProjectViewModel project, TextureImports textures, ModelImports models, ShaderVariants variants)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(textures);
        ArgumentNullException.ThrowIfNull(models);
        ArgumentNullException.ThrowIfNull(variants);

        _engine = engine;
        _project = project;
        _textures = textures;
        _models = models;
        _variants = variants;
    }

    /// <summary>What the last build made, once it has landed; null before.</summary>
    public PackBuilt? Last { get; internal set; }

    /// <summary>Whether a pack is being built, or waits for its imports.</summary>
    public bool Busy => _waiting is not null || _running is not null;

    /// <summary>
    /// What the status bar says while a pack is built - <c>Building pack 12 of 40 · scenes/orbit.scene</c> -
    /// and null while none is.
    /// </summary>
    public string? Status => _waiting is not null
        ? "Building pack · waiting for imports"
        : _running is null
            ? null
            : $"Building pack {Math.Min(Volatile.Read(ref _done) + 1, _total)} of {_total} · {Volatile.Read(ref _current)}";

    /// <summary>How far along it is, from nothing to all of it.</summary>
    public float Progress => _total == 0 ? 0f : Volatile.Read(ref _done) / (float)_total;

    /// <summary>Raised on the interface thread when a build lands, with what it made.</summary>
    public event Action<PackBuilt>? Built;

    /// <summary>
    /// The folder a build's add-ons go into, beside the folder the game is built into and not in it -
    /// <c>builds/win64-addons</c> beside <c>builds/win64</c> - so what ships never holds them.
    /// </summary>
    /// <param name="folder">The folder the game is built into.</param>
    public static string AddOnsBeside(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);

        string whole = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        return Path.Combine(Path.GetDirectoryName(whole) ?? whole, Path.GetFileName(whole) + "-addons");
    }

    /// <summary>
    /// Starts building the packs (the main one at <paramref name="file"/>, each other group's beside it),
    /// bringing their imports up to date first; does nothing while a build is running.
    /// </summary>
    /// <param name="file">The main pack's full path: <c>.../game.abypack</c>.</param>
    /// <param name="clean">
    /// Whether to delete packs an earlier build left beside it, which a game playing from there would
    /// also mount: right for the game's own builds folder, wrong for a folder a person chose.
    /// </param>
    /// <param name="targets">
    /// The GPUs the game's shaders run on where it plays: a desktop's, whose variants the editor
    /// collected and compiled; or, in a browser, WebGPU and WebGL2, whose variants are derived from those
    /// and compiled during the build. Null for a desktop's.
    /// </param>
    /// <param name="addOns">
    /// The folder for the add-ons and their <c>catalog.json</c>; null for the one beside the main pack's
    /// folder (<see cref="AddOnsBeside"/>).
    /// </param>
    /// <param name="textures">
    /// Which tab of each texture's Inspector sets its import where the game plays: on Android every
    /// texture, a model's too, is imported for phone GPUs, and elsewhere each whose tab overrides
    /// Default, when the build starts and its cache lacks it (<see cref="PlatformTextures"/>). Null for a
    /// desktop's, packing the editor's own imports.
    /// </param>
    /// <param name="overrides">What the build overrides beyond the Player settings it packs: its Version; none unless given.</param>
    public void Start(string file, bool clean = false, IReadOnlyList<ShaderTarget>? targets = null, string? addOns = null, TexturePlatform textures = TexturePlatform.Desktop, BuildOverrides? overrides = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);

        if (Busy)
        {
            return;
        }

        _waiting = file;
        _addOnsWaiting = addOns ?? AddOnsBeside(Path.GetDirectoryName(Path.GetFullPath(file))!);
        _cleaning = clean;
        _targeting = targets is { Count: > 0 } ? [.. targets] : [ShaderTarget.Native];
        _platformWaiting = textures;
        _overridesWaiting = overrides ?? BuildOverrides.None;
        _textures.Sync();
        _models.Sync();
        _project.Clips?.Sync();
    }

    /// <summary>Starts the build once its imports are current, and takes what it made once it has landed: every frame.</summary>
    public void Pump()
    {
        if (_waiting is { } file && !_textures.Busy && !_models.Busy && !_variants.Busy && _project.Clips?.Busy != true)
        {
            _waiting = null;
            _file = file;
            _clean = _cleaning;
            _targets = _targeting;
            _platform = _platformWaiting;
            _overrides = _overridesWaiting;
            bool clean = _clean;
            string addOns = _addOnsWaiting;
            Plan plan = Gather(_overrides);
            if (plan.Refused.Count > 0)
            {
                // Each would load a file other than the one asked for, so no pack is made of them.
                Land(new PackBuilt(file, null, plan.Refused));
            }
            else
            {
                _total = plan.Pieces;
                Volatile.Write(ref _done, 0);
                Volatile.Write(ref _stop, 0);
                _running = Task.Run(() => Build(file, addOns, plan, clean));
            }
        }

        if (_running is { IsCompleted: true } running)
        {
            _running = null;
            PackBuilt built = running.IsCompletedSuccessfully
                ? running.Result
                : new PackBuilt(_file!, null, [Volatile.Read(ref _stop) == 1 ? Stopped : running.Exception?.InnerException?.Message ?? Stopped]);
            Land(built);
        }
    }

    /// <summary>
    /// Stops the pack's build under way at its next piece, or the one still waiting for its imports at once: it lands
    /// as <see cref="Stopped"/>, no pack made. Nothing where no build is.
    /// </summary>
    public void Stop()
    {
        if (_waiting is { } file)
        {
            _waiting = null;
            Land(new PackBuilt(file, null, [Stopped]));
            return;
        }

        if (_running is not null)
        {
            Volatile.Write(ref _stop, 1);
        }
    }

    /// <summary>What a build stopped before its end says.</summary>
    public const string Stopped = "the pack's build was stopped";

    private void Land(PackBuilt built)
    {
        Last = built;
        Say(built);
        Built?.Invoke(built);
    }

    /// <summary>
    /// Waits for the build under way, or for the one waiting to start once what it waits on is no
    /// longer busy, and takes what it made: what a test does in place of frames.
    /// </summary>
    public void Finish()
    {
        Wait();
        Pump();

        // The build Pump just started, which a frame would take once it lands.
        Wait();
        Pump();
    }

    /// <summary>Waits for the build under way, if one is.</summary>
    private void Wait()
    {
        try
        {
            _running?.Wait();
        }
        catch (AggregateException)
        {
            // Said by Pump, as any build that fails is.
        }
    }

    /// <summary>Writes what a build made to the log: the pack's size, and what did not go into it.</summary>
    private static void Say(PackBuilt built)
    {
        if (built.Written is not { } written)
        {
            // A build stopped is the person's own doing, no fault.
            Log.Write(built.Notes is [Stopped] ? LogSeverity.Info : LogSeverity.Error, Source, $"{built.File} was not made: {string.Join("; ", built.Notes)}");
            return;
        }

        Log.Write(
            LogSeverity.Info,
            Source,
            $"built {built.File}: {written.Entries:N0} entries, {Sizes(written)}{Compressed(built.Packs.FirstOrDefault())}");
        foreach (PackMade pack in built.Packs.Skip(1))
        {
            Log.Write(
                LogSeverity.Info,
                Source,
                $"built {pack.File}, {pack.Group}'s{(pack.AddOn ? ", an add-on" : string.Empty)}: {pack.Written.Entries:N0} entries, {Sizes(pack.Written)}{Compressed(pack)}");
        }

        foreach (string note in built.Notes)
        {
            Log.Write(LogSeverity.Warning, Source, note);
        }
    }

    /// <summary>
    /// A pack's size, then its entries' before compression, each in the unit that suits it: a small
    /// game's pack is some kilobytes, which megabytes to one place would write as 0.0.
    /// </summary>
    private static string Sizes(PackWritten written) =>
        $"{ImportViewModel.Bytes((ulong)written.Stored)} of {ImportViewModel.Bytes((ulong)written.Length)}";

    /// <summary>What a pack's entries were compressed with, as the log says it after its size.</summary>
    private static string Compressed(PackMade? pack) => pack?.Codec switch
    {
        PackCodec.Lz4 => ", LZ4",
        PackCodec.Zstd => ", Zstd",
        _ => string.Empty,
    };

    /// <summary>
    /// How a pack's entries are compressed: with Zstd, about half the size and read about a tenth as fast, where the pack
    /// is downloaded - every add-on, and each pack of a game for the web - or the game is optimized for size; with LZ4
    /// otherwise, which a phone reads at more than a gigabyte a second.
    /// </summary>
    /// <param name="platform">What the build is for, as its textures are imported.</param>
    /// <param name="optimize">Player's Optimize For, as the build's profile makes it.</param>
    /// <param name="addOn">Whether the pack is an add-on, which a game downloads.</param>
    public static PackCodec CodecFor(TexturePlatform platform, BuildOptimization optimize, bool addOn) =>
        addOn || platform == TexturePlatform.Web || optimize == BuildOptimization.Size ? PackCodec.Zstd : PackCodec.Lz4;

    /// <summary>How a pack of <paramref name="plan"/>'s build is compressed; see <see cref="CodecFor(TexturePlatform, BuildOptimization, bool)"/>.</summary>
    private static PackCodec CodecFor(Plan plan, bool addOn) =>
        CodecFor(plan.Platform, plan.Player?.Optimize ?? BuildOptimization.Speed, addOn);

    /// <summary>
    /// The project's settings the game's and its packages' code declare, each a page of Project
    /// Settings: what the pack carries of them is their files, where the project has them.
    /// </summary>
    public Func<IReadOnlyList<SettingsType>> Declared { get; set; } = static () => [];

    /// <summary>
    /// The kinds of data asset the game's and its packages' code declare: what the pack carries of a
    /// data asset is its struct's bytes, packed by its kind's field table.
    /// </summary>
    public Func<IReadOnlyList<DataAssetType>> DataAssetTypes { get; set; } = static () => [];

    /// <summary>What a build packs, read on the interface thread, where the project and its imports are kept: its profile's scenes, and Player as it makes it.</summary>
    private Plan Gather(BuildOverrides overrides)
    {
        AssetDatabase database = _project.Database;
        AssetDatabase shaders = _project.ShaderDatabase;
        var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Each image as the platform's tab says it is imported there, and the import of its own it
        // takes where that differs from the editor's, made as the build starts.
        List<Image> images = [];
        foreach (string path in _project.Images)
        {
            listed.Add(path);
            TexturePlatforms platforms = database.PlatformsOf(path);
            ImportSettings said = database.SettingsOf(path);
            images.Add(new Image(path, database.IdOf(path), platforms.Apply(said, _platform), _textures.ArtifactOf(path), _textures.ProblemOf(path), _textures.SheetOf(path))
            {
                Own = PlatformTextures.Needs(_platform, said, platforms) ? new PlatformImport(database.OnDisk(path), platforms.TargetFor(_platform), _textures.PackedOf(path)) : null,
            });
        }

        List<Model> models = [];
        foreach (string path in _project.ModelFiles)
        {
            listed.Add(path);
            models.Add(new Model(
                path,
                database.IdOf(path),
                _models.ArtifactOf(path),
                _models.ProblemOf(path),
                database.MaterialsOf(path).Materials.ToDictionary(pair => pair.Key, pair => database.Resolve(pair.Value.Guid, pair.Value.Path) ?? pair.Value.Path, StringComparer.Ordinal),
                _models.BakesOf(path))
            {
                Source = TexturePlatforms.IsPhone(_platform) && Carries(_models.ArtifactOf(path)) ? database.OnDisk(path) : null,
                Root = database.Located(path).Root,
                Packed = _models.Imported(path)?.Packed,
            });
        }

        List<(string Path, AssetGuid Id)> materials = [];
        foreach (string path in _project.Materials)
        {
            listed.Add(path);
            materials.Add((path, database.IdOf(path)));
        }

        List<(string Path, AssetGuid Id)> controllers = [];
        foreach (string path in _project.Controllers)
        {
            listed.Add(path);
            controllers.Add((path, database.IdOf(path)));
        }

        List<(string Path, AssetGuid Id)> animationClips = [];
        foreach (string path in _project.AnimationClips)
        {
            listed.Add(path);
            animationClips.Add((path, database.IdOf(path)));
        }

        List<(string Path, AssetGuid Id)> styleSheets = [];
        foreach (string path in _project.StyleSheets)
        {
            listed.Add(path);
            styleSheets.Add((path, database.IdOf(path)));
        }

        List<(string Path, AssetGuid Id)> fonts = [];
        Dictionary<string, string> importedFonts = new(StringComparer.OrdinalIgnoreCase);
        foreach (string path in _project.Fonts)
        {
            listed.Add(path);
            fonts.Add((path, database.IdOf(path)));

            // A file an importer made a font of is packed as that font, under its own path.
            if (_project.Files?.FontOf(path) is { } made)
            {
                importedFonts[path] = made;
            }
        }

        // Each file an importer made images, sounds, meshes or materials of, each image as an image
        // file is, named file#label: the platform's own import of it made from the PNG the editor
        // keeps it as; and each sound, mesh and material as the editor keeps it, under an identity of
        // its label's.
        List<ImportedFile> importedFiles = [];
        foreach (string path in _project.ImportedImages.Union(_project.ImportedSounds, StringComparer.OrdinalIgnoreCase).Union(_project.ImportedModels, StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
        {
            listed.Add(path);
            AssetGuid id = database.IdOf(path);
            IReadOnlyList<ImportedImageFile> pictures = _project.Files?.ImagesOf(path) ?? [];
            List<Image> made = [];
            foreach (ImportedImageFile picture in pictures)
            {
                ImportSettings kept = picture.Info.Settings;
                bool there = File.Exists(picture.Artifact);
                made.Add(new Image($"{path}#{picture.Label}", AssetGuid.OfPart(id, picture.Label), kept, there ? picture.Artifact : null, there ? null : "its import is not there", kept.TextureType == ImportTextureType.Sprite ? picture.Info.SheetJson : null)
                {
                    Own = PlatformTextures.Needs(_platform, kept, TexturePlatforms.None) ? new PlatformImport(picture.Source, TexturePlatforms.None.TargetFor(_platform), null) : null,
                });
            }

            importedFiles.Add(new ImportedFile(path, id, made, pictures is [{ Own: true }, ..])
            {
                Sounds = [.. (_project.Files?.SoundsOf(path) ?? []).Select(sound => new ImportedSoundPart($"{path}#{sound.Label}", AssetGuid.OfPart(id, sound.Label), sound.Artifact, sound.Info.Settings, sound.Own))],
                ModelParts = _project.Files?.ModelPartsOf(path) ?? [],
            });
        }

        List<(string Path, AssetGuid Id)> renderTextures = [];
        foreach (string path in _project.RenderTextures)
        {
            listed.Add(path);
            renderTextures.Add((path, database.IdOf(path)));
        }

        List<(string Path, AssetGuid Id)> videos = [];
        foreach (string path in _project.Videos)
        {
            listed.Add(path);
            videos.Add((path, database.IdOf(path)));
        }

        List<Clip> clips = [];
        foreach (string path in _project.AudioClips)
        {
            listed.Add(path);
            bool imports = database.AudioOf(path).Encoding.Imports;
            clips.Add(new Clip(path, database.IdOf(path), imports, _project.Clips?.ArtifactOf(path), _project.Clips?.ProblemOf(path)));
        }

        List<Shader> programs = [];
        foreach (string path in _project.Shaders)
        {
            List<CompiledFor> compiled = [];
            foreach (ShaderTarget target in _targets)
            {
                // What the target asks for where the editor's GPU asked for each variant the game
                // lists, compiled as the pack is written, so a build needs nothing compiled before
                // it: a desktop's GPU, a phone's or a browser's, each worked out by rule (see
                // ShaderCompiler.VariantsFor). Each once, in the cache beside the editor's own.
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (CachedVariant variant in _variants.Cache.Of(path))
                {
                    foreach (string asked in ShaderCompiler.VariantsFor(target, variant.Switches))
                    {
                        if (seen.Add(asked))
                        {
                            compiled.Add(new CompiledFor(asked, _variants.Cache.ArtifactOf(path, asked, target), target));
                        }
                    }
                }
            }

            programs.Add(new Shader(path, shaders.IdOf(path), compiled));
        }

        List<(string Path, AssetGuid Id, bool Prefab)> scenes = [];
        var skipped = new List<string>();
        IReadOnlyList<DataAssetType> kinds = DataAssetTypes();
        List<DataAssetFileRead> data = [];
        List<string> dataProblems = [];
        foreach ((string path, AssetGuid id) in database.Files.OrderBy(file => file.Path, StringComparer.OrdinalIgnoreCase))
        {
            if (path.EndsWith(SceneFile.SceneExtension, StringComparison.OrdinalIgnoreCase))
            {
                scenes.Add((path, id, false));
            }
            else if (path.EndsWith(SceneFile.PrefabExtension, StringComparison.OrdinalIgnoreCase))
            {
                scenes.Add((path, id, true));
            }

            // A UI document is shown as a prefab's instance is made, so it is packed as one.
            else if (UiDocumentFiles.Is(path))
            {
                scenes.Add((path, id, true));
            }

            // A data asset as its struct's bytes, where its kind is one the game's code declares.
            else if (DataAssetFile.Is(path))
            {
                Data(path, id);
            }
            // A license goes into the notices beside the game rather than a pack, and a string table's
            // strings into the packs a language at a time, so neither is one left out.
            else if (!listed.Contains(path) && !database.TextImportOf(path).IsLicense && !path.EndsWith(StringTable.Extension, StringComparison.OrdinalIgnoreCase))
            {
                skipped.Add(path);
            }
        }

        // Each data asset an importer made of a file, named file#label with an identity of its label's,
        // read as a file of one is; the file's own path standing for its first, as the editor has it.
        foreach (string path in _project.ImportedData)
        {
            AssetGuid file = database.IdOf(path);
            foreach (ImportedDataFile made in _project.Files?.DataOf(path) ?? [])
            {
                string named = $"{path}#{made.Label}";
                if (kinds.FirstOrDefault(kind => kind.Name == made.Type) is not { } kind)
                {
                    dataProblems.Add($"{named} is a {made.Type}, which no script of the game's declares, so it is not packed");
                    continue;
                }

                try
                {
                    (byte[] bytes, IReadOnlyList<string> problems) = DataAssetFile.Read(kind, File.ReadAllText(made.Artifact), named, database.IdOf);
                    dataProblems.AddRange(problems);
                    data.Add(new DataAssetFileRead(named, AssetGuid.OfPart(file, made.Label), kind, bytes) { Own = made.Own ? (path, file) : null });
                }
                catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
                {
                    dataProblems.Add($"{named} could not be read, so it is not packed: {refused.Message}");
                }
            }
        }

        // Each data asset read here, where the project is, as its kind is now; one of a kind no
        // script declares, or that cannot be read, is left out, and why is said.
        void Data(string path, AssetGuid id)
        {
            try
            {
                string text = File.ReadAllText(database.OnDisk(path));
                string? named = DataAssetFile.TypeOf(text);
                if (named is null || kinds.FirstOrDefault(kind => kind.Name == named) is not { } kind)
                {
                    dataProblems.Add($"{path} is a {named ?? "kind it does not say"}, which no script of the game's declares, so it is not packed");
                    return;
                }

                (byte[] bytes, IReadOnlyList<string> problems) = DataAssetFile.Read(kind, text, path, database.IdOf);
                dataProblems.AddRange(problems);
                data.Add(new DataAssetFileRead(path, id, kind, bytes));
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                dataProblems.Add($"{path} could not be read, so it is not packed: {refused.Message}");
            }
        }

        // The build's settings, each scene named where it is now, and Player, its icon so; read here,
        // where the project is.
        BuildSettings? settings = null;
        PlayerSettings? player = null;
        string? unread = null;
        string home = _project.Home;
        if (home.Length > 0)
        {
            try
            {
                settings = File.Exists(BuildSettings.FileIn(home)) ? BuildSettings.Read(home).For(overrides.Profile).Resolved(database) : null;
                player = overrides.PlayerOf(home, database);
            }
            catch (Exception refused) when (refused is FormatException or IOException)
            {
                unread = refused.Message;
            }
        }

        // Its mix, where it has one.
        AudioMix? mix = null;
        string? unmixed = null;
        if (home.Length > 0 && File.Exists(AudioMix.FileIn(home)))
        {
            try
            {
                mix = AudioMix.Read(home);
            }
            catch (Exception refused) when (refused is FormatException or IOException)
            {
                unmixed = refused.Message;
            }
        }

        // Its sorting layers, where it has them.
        SortingLayers? sorting = null;
        string? unsorted = null;
        if (home.Length > 0 && File.Exists(SortingLayers.FileIn(home)))
        {
            try
            {
                sorting = SortingLayers.Read(home);
            }
            catch (Exception refused) when (refused is FormatException or IOException)
            {
                unsorted = refused.Message;
            }
        }

        // Its interface's theme and reference resolution, where it has them.
        UiSettings? ui = null;
        string? unthemed = null;
        if (home.Length > 0 && File.Exists(UiSettings.FileIn(home)))
        {
            try
            {
                ui = UiSettings.Read(home);
            }
            catch (Exception refused) when (refused is FormatException or IOException)
            {
                unthemed = refused.Message;
            }
        }

        // Its layers' names, where it names any.
        LayerSettings? layers = null;
        string? unlayered = null;
        if (home.Length > 0 && File.Exists(LayerSettings.FileIn(home)))
        {
            try
            {
                layers = LayerSettings.Read(home);
            }
            catch (Exception refused) when (refused is FormatException or IOException)
            {
                unlayered = refused.Message;
            }
        }

        // Its clock, where it says one.
        TimeSettings? time = null;
        string? untimed = null;
        if (home.Length > 0 && File.Exists(TimeSettings.FileIn(home)))
        {
            try
            {
                time = TimeSettings.Read(home);
            }
            catch (Exception refused) when (refused is FormatException or IOException)
            {
                untimed = refused.Message;
            }
        }

        // Where it downloads its add-ons from, where it says.
        AddOnSettings? downloads = null;
        string? undownloaded = null;
        if (home.Length > 0 && File.Exists(AddOnSettings.FileIn(home)))
        {
            try
            {
                downloads = AddOnSettings.Read(home);
            }
            catch (Exception refused) when (refused is FormatException or IOException)
            {
                undownloaded = refused.Message;
            }
        }

        // Its languages, where it says any, and each one's strings of every table, packed apart: the
        // tables of an add-on group's apart from the rest, below, once the groups are known.
        LocalizationSettings? localization = null;
        string? unlocalized = null;
        List<(string Language, byte[] Strings)> strings = [];
        List<GroupStrings> addOnStrings = [];
        List<(string Path, AssetGuid Id, StringTable Strings)> tables = [];
        List<string> unstrung = [];
        if (home.Length > 0 && File.Exists(LocalizationSettings.FileIn(home)))
        {
            try
            {
                localization = LocalizationSettings.Read(home);
            }
            catch (Exception refused) when (refused is FormatException or IOException)
            {
                unlocalized = refused.Message;
            }
        }

        if (localization is { Localized: true })
        {
            foreach (string path in _project.StringTables)
            {
                try
                {
                    tables.Add((path, database.IdOf(path), StringTable.Parse(File.ReadAllText(Path.Combine(home, "assets", path.Replace('/', Path.DirectorySeparatorChar))))));
                }
                catch (Exception refused) when (refused is FormatException or IOException)
                {
                    unstrung.Add($"{path} could not be read, so a game playing from the pack has none of its strings: {refused.Message}");
                }
            }
        }

        // Its localized assets, each file named where it is now; one that cannot be read, or names a
        // file the project does not have or a language the game does not, said as the build goes.
        List<string> localizedProblems = [];
        foreach ((string path, _) in database.Files.Where(file => LocalizedAsset.Is(file.Path)))
        {
            listed.Add(path);
        }

        List<(string Path, AssetGuid Id, LocalizedAsset Asset)> localized = LocalizedAsset.AllIn(database, localizedProblems);
        foreach ((string path, _, LocalizedAsset asset) in localized)
        {
            IEnumerable<(string? Language, LocalizedFile File)> files = asset.Languages.Select(pair => ((string?)pair.Key, pair.Value)).Prepend((null, asset.Default));
            foreach ((string? language, LocalizedFile file) in files)
            {
                string named = language is null ? "as its default" : $"for {Language.Of(language).EnglishName} ({language})";
                if (asset.WhyNot(file.Path) is { } why)
                {
                    localizedProblems.Add($"{path} names {file.Path} {named}, which it cannot show: {why}");
                }
                else if (!database.IdOf(file.Path).Known && !File.Exists(database.OnDisk(file.Path)))
                {
                    localizedProblems.Add($"{path} names {file.Path} {named}, which is not in the project");
                }
                else if (language is not null && localization is { Localized: true } && !localization.Languages.Contains(language))
                {
                    localizedProblems.Add($"{path} names {file.Path} {named}, which is not one of the game's languages");
                }
            }
        }

        // Its input actions, where it has them.
        InputActions? input = null;
        string? unbound = null;
        if (home.Length > 0 && File.Exists(InputActions.FileIn(home)))
        {
            try
            {
                input = InputActions.Read(home);
            }
            catch (Exception refused) when (refused is FormatException or IOException)
            {
                unbound = refused.Message;
            }
        }

        // The groups, each a pack, and the group of each addressable file, its own or its folder's.
        IReadOnlyList<string> groups;
        HashSet<string> addOns = [];
        string? ungrouped = null;
        try
        {
            groups = AddressableSettings.GroupsOf(home, database);
            if (home.Length > 0)
            {
                addOns = AddressableSettings.Read(home).AddOns;
            }
        }
        catch (Exception refused) when (refused is FormatException or IOException)
        {
            groups = [AssetAddress.DefaultGroup, .. database.Groups.Where(group => group != AssetAddress.DefaultGroup)];
            ungrouped = refused.Message;
        }

        // The game's identity, which every pack is stamped with; none where the editor gave it none. And
        // its online project, which the game hosts through the engine's relay as.
        AssetGuid game = AssetGuid.None;
        try
        {
            ProjectStamp? stamp = home.Length > 0 ? ProjectStamp.Read(home) : null;
            game = stamp?.Game ?? AssetGuid.None;
            if (settings is not null)
            {
                settings.OnlineProject = stamp?.OnlineProject;
            }
        }
        catch (Exception refused) when (refused is FormatException or IOException)
        {
            // The editor writes it again as the project opens; the packs are stamped with none.
        }

        var grouped = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string path, AssetAddress address) in database.Addresses)
        {
            grouped[path] = address.Group;
        }

        // The strings of the tables that ship, every language's in the main pack; and of each add-on
        // group's, a pack for each language that has any of them, which a player downloads alone.
        if (localization is { Localized: true })
        {
            string? AddOnOf(string path) => grouped.TryGetValue(path, out string? group) && addOns.Contains(group) ? group : null;
            var shipped = tables.Where(table => AddOnOf(table.Path) is null).Select(table => (table.Id, table.Strings)).ToList();
            strings.AddRange(localization.Languages.Select(language => (language, StringTable.Pack(language, shipped))));
            foreach (IGrouping<string, (string Path, AssetGuid Id, StringTable Strings)> group in tables.Where(table => AddOnOf(table.Path) is not null).GroupBy(table => AddOnOf(table.Path)!, StringComparer.Ordinal))
            {
                foreach (string language in localization.Languages)
                {
                    byte[] packed = StringTable.Pack(language, group.Select(table => (table.Id, table.Strings)));
                    if (System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(packed) > 0)
                    {
                        addOnStrings.Add(new GroupStrings(group.Key, language, packed, [.. group.Select(table => table.Path)]));
                    }
                }
            }
        }

        // What each file is found by in a built game, read here with the rest, and what an importer
        // made that has an identity of its own; each pack lists what it holds of it.
        AssetCatalog catalog = AssetCatalog.Of(database, database.Files.Select(file => file.Path)
            .Concat(data.Where(asset => asset.Own is not null || asset.Path.Contains('#')).Select(asset => asset.Path))
            .Concat(importedFiles.SelectMany(file => file.Sounds).Select(sound => sound.Path))
            .Concat(importedFiles.SelectMany(file => file.ModelParts
                .Where(part => part.Kind is ImportedKind.Clip or ImportedKind.Prefab)
                .Select(part => $"{file.Path}#{part.Label}"))));
        IReadOnlyList<string> misaddressed = AddressRefusals.Of(database);

        // The settings code declares, each as its file says where the project has one and it can be
        // read: one that cannot is left out, and the game plays with what they start as.
        List<(string Path, string Text)> declared = [];
        List<string> undeclared = [];
        foreach (SettingsType type in Declared().OrderBy(type => type.PathName, StringComparer.Ordinal))
        {
            string file = type.FileIn(_project.Home);
            try
            {
                if (_project.Home.Length == 0 || !File.Exists(file))
                {
                    continue;
                }

                string text = File.ReadAllText(file);
                if (ProjectSettingsFile.ProblemsOf(type, text) is [var problem, ..])
                {
                    undeclared.Add($"{type.PathName} could not be read, so a game playing from the pack has {type.Title} as they start: {problem}");
                    continue;
                }

                declared.Add((type.PathName, text));
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                undeclared.Add($"{type.PathName} could not be read, so a game playing from the pack has {type.Title} as they start: {refused.Message}");
            }
        }

        return new Plan(database, images, models, materials, programs, scenes, skipped, settings, unread, player, catalog, misaddressed)
        {
            Platform = _platform,
            Imports = _platform == TexturePlatform.Desktop ? null : _textures.For(_platform),
            Declared = declared,
            DeclaredProblems = undeclared,
            DataAssets = data,
            DataProblems = dataProblems,
            Clips = clips,
            Controllers = controllers,
            AnimationClips = animationClips,
            Mix = mix,
            MixProblem = unmixed,
            Sorting = sorting,
            SortingProblem = unsorted,
            Input = input,
            InputProblem = unbound,
            StyleSheets = styleSheets,
            Fonts = fonts,
            ImportedFonts = importedFonts,
            ImportedFiles = importedFiles,
            RenderTextures = renderTextures,
            Videos = videos,
            Ui = ui,
            UiProblem = unthemed,
            Time = time,
            TimeProblem = untimed,
            Downloads = downloads,
            DownloadsProblem = undownloaded,
            Localization = localization,
            LocalizationProblem = unlocalized,
            Strings = strings,
            AddOnStrings = addOnStrings,
            StringsProblems = unstrung,
            Localized = localized,
            LocalizedProblems = localizedProblems,
            Layers = layers,
            LayersProblem = unlayered,
            Groups = groups,
            PackNames = AddressableSettings.PackNames(groups),
            Grouped = grouped,
            GroupsProblem = ungrouped,
            AddOns = addOns,
            Game = game,
        };
    }

    /// <summary>
    /// Writes the packs - the main one at <paramref name="file"/>, each other group's beside it, each
    /// add-on into <paramref name="addOns"/> - off the interface thread, each piece that needs the
    /// game's world on the engine's.
    /// </summary>
    private async Task<PackBuilt> Build(string file, string addOns, Plan plan, bool clean)
    {
        var notes = new List<string>();
        if (plan.GroupsProblem is { } why)
        {
            notes.Add($"{AddressableSettings.PathName} could not be read, so only the groups the files name are built: {why}");
        }

        int imported = plan.Images.Count(image => image.Own is not null) + plan.Models.Count(model => model.Source is not null && model.Artifact is not null)
            + plan.ImportedFiles.Sum(file => file.Images.Count(image => image.Own is not null));
        Volatile.Write(ref _total, plan.Pieces + imported);
        if (imported > 0)
        {
            plan = await ImportForPlatform(plan, notes).ConfigureAwait(false);
        }

        Layout layout = Lay(plan, notes);
        Volatile.Write(ref _total, layout.Pieces + imported);

        // A compiler of the variants worked out for each target, made where the world is and used
        // here, one variant at a time; see Gather.
        foreach (ShaderTarget target in plan.Shaders.SelectMany(shader => shader.Variants).Select(variant => variant.Target).Distinct())
        {
            _compilers[target] = await OnEngine(world => world.ShaderCompiler(target)).ConfigureAwait(false);
        }

        string folder = Path.GetDirectoryName(Path.GetFullPath(file))!;
        Directory.CreateDirectory(folder);
        var made = new List<PackMade>();
        var held = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<AddOn> listed = [];
        AddOnSettings downloads = plan.Downloads ?? new AddOnSettings();
        string version = plan.Player?.Version ?? PlayerSettings.DefaultVersion;
        string listedAs = Path.Combine(addOns, downloads.ListFor(version));
        try
        {
            // Every other pack first, so the main one, written last, lists each add-on as it was
            // written: its length and its SHA-256, which a game checks a file it is given against.
            // An add-on written, hashed and named on the host with its hash where the settings say -
            // a name no other build of it has, so a host's cache never gives an old one for a new one -
            // and listed.
            async Task List(PackMade one, string at, string file, AddOn named)
            {
                Step($"{file} SHA-256");
                string sha256;
                await using (FileStream read = File.OpenRead(at))
                {
                    sha256 = Convert.ToHexStringLower(await System.Security.Cryptography.SHA256.HashDataAsync(read).ConfigureAwait(false));
                }

                string? hosted = null;
                if (downloads.HashedNames)
                {
                    hosted = $"{Path.GetFileNameWithoutExtension(file)}_{sha256[..16]}{Path.GetExtension(file)}";
                    File.Move(at, Path.Combine(addOns, hosted), overwrite: true);
                    made[^1] = one with { File = Path.GetFullPath(Path.Combine(addOns, hosted)) };
                }

                listed.Add(named with { Size = one.Written.Stored, Sha256 = sha256, Pack = one.Id, Hosted = hosted });
            }

            foreach (PackLayout pack in layout.Packs.Where(pack => !pack.Main))
            {
                bool addOn = plan.AddOns.Contains(pack.Group);
                if (addOn)
                {
                    Directory.CreateDirectory(addOns);

                    // A group of string tables and localized assets alone is its languages' packs,
                    // and no pack of its own.
                    if (pack.Files.Count == 0 && layout.Languages.Exists(language => language.Group == pack.Group))
                    {
                        continue;
                    }
                }

                string at = Path.Combine(addOn ? addOns : folder, pack.File);
                PackMade one = await Write(at, pack, plan, layout, notes, AddOnList.Empty, CodecFor(plan, addOn)).ConfigureAwait(false) with { AddOn = addOn };
                made.Add(one);
                held.UnionWith(one.Held);
                if (addOn)
                {
                    await List(one, at, pack.File, new AddOn(pack.Group, pack.File, 0, string.Empty) { Catalog = plan.Catalog.Holding(new HashSet<string>(one.Held.Where(plan.Grouped.ContainsKey), StringComparer.OrdinalIgnoreCase)) }).ConfigureAwait(false);
                }
            }

            // Each add-on group's pack of a language: its strings of it and the file each of its
            // localized assets shows in it, an add-on of its own.
            foreach (PackLayout language in layout.Languages)
            {
                Directory.CreateDirectory(addOns);
                string at = Path.Combine(addOns, language.File);
                PackMade one = await Write(at, language, plan, layout, notes, AddOnList.Empty, CodecFor(plan, addOn: true)).ConfigureAwait(false) with { AddOn = true };
                made.Add(one);
                held.UnionWith(one.Held);
                var asked = new HashSet<string>(one.Held.Where(plan.Grouped.ContainsKey), StringComparer.OrdinalIgnoreCase);
                await List(one, at, language.File, new AddOn(AddOn.NameOf(language.Group, language.Language!), language.File, 0, string.Empty) { Language = language.Language, Group = language.Group, Catalog = plan.Catalog.Holding(asked) }).ConfigureAwait(false);
            }

            // The tables that ship are in the main pack, as strings.
            held.UnionWith(plan.Grouped.Keys.Where(path => path.EndsWith(StringTable.Extension, StringComparison.OrdinalIgnoreCase) && plan.Strings.Count > 0));

            var list = new AddOnList(plan.Game, listed) { Built = DateTimeOffset.UtcNow };
            PackMade main = await Write(Path.GetFullPath(file), layout.Packs.Single(pack => pack.Main), plan, layout, notes, list, CodecFor(plan, addOn: false)).ConfigureAwait(false);
            made.Insert(0, main);
            held.UnionWith(main.Held);
            if (listed.Count > 0)
            {
                await File.WriteAllTextAsync(listedAs, list.ToJson()).ConfigureAwait(false);
            }
        }
        finally
        {
            foreach (ShaderCompiler compiler in _compilers.Values)
            {
                compiler.Dispose();
            }

            _compilers.Clear();
        }

        foreach (CatalogEntry entry in plan.Catalog.Entries.Where(entry => entry.Address is not null && !held.Contains(entry.Path)))
        {
            notes.Add($"{entry.Path} is addressable and in no pack, so a game cannot load '{entry.Address!.Address}'");
        }

        foreach ((string path, IReadOnlyList<string> packs) in layout.Copied)
        {
            notes.Add($"{path} is in no group and {packs.Count} packs need it, so it is in each: {string.Join(", ", packs)}; give it a group to keep one copy");
        }

        if (layout.LeftOut.Count > 0)
        {
            const int Named = 5;
            string named = string.Join(", ", layout.LeftOut.Take(Named));
            notes.Add(layout.LeftOut.Count <= Named
                ? $"left out, as nothing reaches them and they are not addressable: {named}"
                : $"left out, as nothing reaches them and they are not addressable: {named} and {layout.LeftOut.Count - Named:N0} more");
        }

        // What an earlier build left beside these, which a game playing from here would mount too;
        // and among the add-ons, what would be uploaded with them.
        List<string> removed = [];
        var written = new HashSet<string>(made.Select(pack => pack.File), StringComparer.OrdinalIgnoreCase);
        foreach (string other in Directory.EnumerateFiles(folder, "*" + Pack.Extension).Order(StringComparer.OrdinalIgnoreCase))
        {
            if (written.Contains(Path.GetFullPath(other)))
            {
                continue;
            }

            if (!clean)
            {
                notes.Add($"{Path.GetFileName(other)} is beside the pack and was not made by this build: a game playing from there mounts it too");
                continue;
            }

            try
            {
                File.Delete(other);
                removed.Add(Path.GetFileName(other));
                notes.Add($"{Path.GetFileName(other)} was taken away: an earlier build made it, and this one has no group it is the pack of");
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                notes.Add($"{Path.GetFileName(other)}, which an earlier build made, could not be taken away, so a game playing from there mounts it too: {refused.Message}");
            }
        }

        if (Directory.Exists(addOns))
        {
            IEnumerable<string> stale = Directory.EnumerateFiles(addOns, "*" + Pack.Extension)
                .Where(other => !written.Contains(Path.GetFullPath(other)))
                .Concat(Directory.EnumerateFiles(addOns, "*.json").Where(other => listed.Count == 0 || !string.Equals(Path.GetFullPath(other), Path.GetFullPath(listedAs), StringComparison.OrdinalIgnoreCase)))
                .Order(StringComparer.OrdinalIgnoreCase);
            foreach (string other in stale)
            {
                string named = $"{Path.GetFileName(addOns)}/{Path.GetFileName(other)}";
                if (!clean)
                {
                    notes.Add($"{named} is among the add-ons and was not made by this build");
                    continue;
                }

                try
                {
                    File.Delete(other);
                    removed.Add(named);
                    notes.Add(!other.EndsWith(Pack.Extension, StringComparison.OrdinalIgnoreCase)
                        ? listed.Count > 0
                            ? $"{named} was taken away: an earlier build made it, and this one lists its add-ons in {Path.GetFileName(listedAs)}"
                            : $"{named} was taken away: an earlier build made it, and this one has no add-ons"
                        : $"{named} was taken away: an earlier build made it, and this one has no add-on it is");
                }
                catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
                {
                    notes.Add($"{named}, which an earlier build made, could not be taken away: {refused.Message}");
                }
            }
        }

        return new PackBuilt(Path.GetFullPath(file), made[0].Written, notes)
        {
            Packs = made,
            Copied = layout.Copied,
            LeftOut = layout.LeftOut,
            Removed = removed,
            AddOns = Path.GetFullPath(addOns),
        };
    }

    /// <summary>
    /// The scenes a build would pack past those Build Settings ticks, each with why - the file that
    /// names it, or the group that holds it - as a build lays its packs: the plan read now, on the
    /// interface thread, and walked on another. The game's own pack's first, each pack's by path.
    /// </summary>
    /// <param name="profile">The profile built, whose own scenes it packs where it has them; none for the game's.</param>
    public Task<IReadOnlyList<ReachedScene>> ScenesReached(BuildProfile? profile = null)
    {
        Plan plan = Gather(BuildOverrides.None with { Profile = profile });
        return Task.Run(() =>
        {
            var reached = new Dictionary<string, ReachedScene>(StringComparer.OrdinalIgnoreCase);
            Lay(plan, [], reached);
            return (IReadOnlyList<ReachedScene>)[
                .. reached.Values
                    .OrderBy(scene => scene.Group is not null)
                    .ThenBy(scene => scene.Group, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(scene => scene.Path, StringComparer.OrdinalIgnoreCase),
            ];
        });
    }

    /// <summary>
    /// What each pack holds: the main one the build's scenes - every one, where there are no build
    /// settings - and the default group's addressable files; each other group its own; and with each,
    /// what it reaches that is in no group. What another group holds is in that group's pack alone.
    /// </summary>
    /// <param name="plan">What the build packs.</param>
    /// <param name="notes">What it says of the packs as it lays them.</param>
    /// <param name="why">
    /// Where given, each scene packed but not ticked in Build Settings, and why: the first file met
    /// that names it - the game's own pack's before another's - or none where its group holds it.
    /// </param>
    private static Layout Lay(Plan plan, List<string> notes, Dictionary<string, ReachedScene>? why = null)
    {
        AssetDatabase database = plan.Database;
        var kinds = new Dictionary<string, AssetKind>(StringComparer.OrdinalIgnoreCase);
        foreach (Image image in plan.Images)
        {
            kinds[image.Path] = AssetKind.Image;
        }

        foreach (Model model in plan.Models)
        {
            kinds[model.Path] = AssetKind.Model;
        }

        foreach ((string path, _) in plan.Materials)
        {
            kinds[path] = AssetKind.Material;
        }

        foreach (Clip clip in plan.Clips)
        {
            kinds[clip.Path] = AssetKind.Audio;
        }

        foreach ((string path, _) in plan.Controllers)
        {
            kinds[path] = AssetKind.Controller;
        }

        foreach ((string path, _) in plan.AnimationClips)
        {
            kinds[path] = AssetKind.AnimationClip;
        }

        foreach ((string path, _) in plan.StyleSheets)
        {
            kinds[path] = AssetKind.StyleSheet;
        }

        foreach ((string path, _) in plan.Fonts)
        {
            kinds[path] = AssetKind.Font;
        }

        foreach (ImportedFile file in plan.ImportedFiles)
        {
            kinds[file.Path] = AssetKind.Imported;
        }

        foreach ((string path, _) in plan.RenderTextures)
        {
            kinds[path] = AssetKind.RenderTexture;
        }

        foreach ((string path, _) in plan.Videos)
        {
            kinds[path] = AssetKind.Video;
        }

        var localized = new Dictionary<string, LocalizedAsset>(StringComparer.OrdinalIgnoreCase);
        foreach ((string path, _, LocalizedAsset asset) in plan.Localized)
        {
            kinds[path] = AssetKind.Localized;
            localized[path] = asset;
        }

        // A localized asset of an add-on group, in a game with languages, is in the group's pack of
        // each language, with the file that language shows, and not in the group's own.
        bool Apart(string path) =>
            plan.Localization is { Localized: true } && localized.ContainsKey(path) && GroupOf(path) is { } group && plan.AddOns.Contains(group);

        foreach ((string path, _, bool prefab) in plan.Scenes)
        {
            kinds[path] = prefab ? AssetKind.Prefab : AssetKind.Scene;
        }

        var data = plan.DataAssets.ToDictionary(asset => asset.Path, StringComparer.OrdinalIgnoreCase);
        var imports = plan.ImportedFiles.ToDictionary(file => file.Path, StringComparer.OrdinalIgnoreCase);
        foreach (DataAssetFileRead asset in plan.DataAssets)
        {
            kinds[asset.Path] = AssetKind.Data;
        }

        var texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var needs = new Dictionary<string, (List<string> Files, List<string> Shaders)>(StringComparer.OrdinalIgnoreCase);
        var shaderPaths = new HashSet<string>(plan.Shaders.Select(shader => shader.Path), StringComparer.OrdinalIgnoreCase);
        var models = plan.Models.ToDictionary(model => model.Path, model => model.Artifact, StringComparer.OrdinalIgnoreCase);

        (List<string> Files, List<string> Shaders) Needs(string path)
        {
            if (needs.TryGetValue(path, out (List<string> Files, List<string> Shaders) known))
            {
                return known;
            }

            (List<string> Files, List<string> Shaders) found = ([], []);
            needs[path] = found;
            try
            {
                switch (kinds[path])
                {
                    case AssetKind.Scene or AssetKind.Prefab:
                        string text = File.ReadAllText(database.OnDisk(path));
                        texts[path] = text;
                        SceneDocument document = SceneJson.Parse(text);
                        found.Files.AddRange(SceneReferences.Reached(document, database));

                        // A file of a package's own kind it names is packed as it is.
                        foreach (string named in SceneReferences.FilesNamed(document, database))
                        {
                            kinds.TryAdd(named, AssetKind.File);
                        }

                        break;
                    case AssetKind.Material:
                        (IEnumerable<string> images, string? shader) = SceneReferences.Named(File.ReadAllText(database.OnDisk(path)), database);
                        found.Files.AddRange(images);
                        if (shader is not null && shaderPaths.Contains(shader))
                        {
                            found.Shaders.Add(shader);
                        }

                        break;
                    // What each material an importer made of it names, as a material file's does; the
                    // images each clip shows, as a clip file's; and what each prefab is drawn with
                    // and instances, as a prefab file's. What it made itself is packed with it.
                    case AssetKind.Imported when imports.TryGetValue(path, out ImportedFile? made):
                        foreach (ImportedModelPart part in made.ModelParts.Where(part => File.Exists(part.Artifact)))
                        {
                            switch (part.Kind)
                            {
                                case ImportedKind.Material:
                                    (IEnumerable<string> named, string? running) = SceneReferences.Named(File.ReadAllText(part.Artifact), database);
                                    found.Files.AddRange(named.Select(AssetDatabase.Source));
                                    if (running is not null && shaderPaths.Contains(running))
                                    {
                                        found.Shaders.Add(running);
                                    }

                                    break;
                                case ImportedKind.Clip:
                                    foreach (ClipFrame frame in AnimationClipDocument.Parse(File.ReadAllText(part.Artifact)).Frames)
                                    {
                                        if (database.Resolve(frame.Guid, frame.Image) is { } image)
                                        {
                                            found.Files.Add(AssetDatabase.Source(image));
                                        }
                                    }

                                    break;
                                case ImportedKind.Prefab:
                                    SceneDocument prefab = SceneJson.Parse(File.ReadAllText(part.Artifact));
                                    found.Files.AddRange(SceneReferences.Reached(prefab, database).Select(AssetDatabase.Source));
                                    foreach (string kept in SceneReferences.FilesNamed(prefab, database))
                                    {
                                        kinds.TryAdd(kept, AssetKind.File);
                                    }

                                    break;
                            }
                        }

                        found.Files.RemoveAll(file => string.Equals(file, path, StringComparison.OrdinalIgnoreCase));
                        break;
                    // The model of each clip its states play, and their blend spaces, whose clips are packed
                    // with it; or the clip file.
                    case AssetKind.Controller:
                        ControllerDocument controller = ControllerDocument.Parse(File.ReadAllText(database.OnDisk(path)));
                        IEnumerable<(string Clip, AssetGuid Model)> clips = controller.Layers
                            .SelectMany(layer => layer.States)
                            .SelectMany(state => (state.Blend?.Points.Select(point => (point.Clip, point.Model)) ?? []).Prepend((state.Clip, state.Model)));
                        foreach ((string clip, AssetGuid id) in clips)
                        {
                            int at = clip.IndexOf('#', StringComparison.Ordinal);
                            if (at > 0 && database.Resolve(id, clip[..at]) is { } model)
                            {
                                found.Files.Add(model);
                            }
                            else if (AnimationClipFiles.Is(clip) && database.Resolve(id, clip) is { } file)
                            {
                                found.Files.Add(file);
                            }
                        }

                        break;

                    // The sheets it imports and the fonts its @font-face rules name, which the asset
                    // server reads as it reads this one, the images its rules name, which the
                    // engine reads as their imports, and the sounds they play, which the engine
                    // plays by their paths: each from the sheet's folder, or from the root after a
                    // slash, as bevy_flair finds them.
                    case AssetKind.StyleSheet:
                        string css = File.ReadAllText(database.OnDisk(path));
                        found.Files.AddRange(SceneReferences.Imported(css).Select(written => StyleSheetFiles.Resolved(path, written)));
                        found.Files.AddRange(FontFiles.NamedIn(css).Select(written => StyleSheetFiles.Resolved(path, written)));
                        found.Files.AddRange(StyleSheetFiles.ImagesNamedIn(css).Select(written => StyleSheetFiles.Resolved(path, written)));
                        found.Files.AddRange(StyleSheetFiles.SoundsNamedIn(css).Select(written => StyleSheetFiles.Resolved(path, written)));
                        break;

                    // Every file it shows, where it is packed whole.
                    case AssetKind.Localized when !Apart(path):
                        LocalizedAsset shows = localized[path];
                        found.Files.AddRange(shows.Languages.Values.Prepend(shows.Default).Select(file => Normal(file.Path)));
                        break;

                    // The image each of its frames shows.
                    case AssetKind.AnimationClip:
                        AnimationClipDocument animation = AnimationClipDocument.Parse(File.ReadAllText(database.OnDisk(path)));
                        foreach (ClipFrame frame in animation.Frames)
                        {
                            if (database.Resolve(frame.Guid, frame.Image) is { } image)
                            {
                                found.Files.Add(image);
                            }
                        }

                        break;
                    // What each of its references names: a prefab, a sound, another data asset.
                    case AssetKind.Data when data.TryGetValue(path, out DataAssetFileRead? asset):
                        foreach (ComponentField field in asset.Type.Fields)
                        {
                            if (field is { Kind: FieldKind.U64, Count: 2 }
                                && asset.Type.Hints.FirstOrDefault(hint => hint.Field == field.Name && hint.Asset != FieldAsset.None) is { } hinted
                                && new PrefabRef(
                                    BitConverter.ToUInt64(asset.Bytes, field.Offset),
                                    BitConverter.ToUInt64(asset.Bytes, field.Offset + 8)) is { IsNone: false } named
                                && database.PathOf(named.Id) is { } reached)
                            {
                                if (hinted.Asset == FieldAsset.File)
                                {
                                    kinds.TryAdd(reached, AssetKind.File);
                                }

                                found.Files.Add(reached);
                            }
                        }

                        break;
                    case AssetKind.Model when models.GetValueOrDefault(path) is string artifact && File.Exists(ModelImporter.DescriptionOf(artifact)):
                        string beside = Path.GetDirectoryName(path)?.Replace('\\', '/') ?? string.Empty;
                        foreach (ModelTexture texture in ModelDescription.Read(ModelImporter.DescriptionOf(artifact)).WithImagesFound(path, database).Textures)
                        {
                            if (texture.File is { } image)
                            {
                                found.Files.Add(Normal(beside.Length == 0 ? image : $"{beside}/{image}"));
                            }
                        }

                        // And each material file one of its materials is drawn as, which its prefab names.
                        foreach (RemappedMaterial remapped in database.MaterialsOf(path).Materials.Values)
                        {
                            if (database.Resolve(remapped.Guid, remapped.Path) is { } material)
                            {
                                found.Files.Add(material);
                            }
                        }

                        break;
                }
            }
            catch (Exception refused) when (refused is SceneFormatException or System.Text.Json.JsonException or IOException or InvalidOperationException or KeyNotFoundException or FormatException)
            {
                // Said as the file is written, where it is not read either.
            }

            return found;
        }

        string? GroupOf(string path) => plan.Grouped.TryGetValue(path, out string? group) ? group : null;

        IReadOnlyList<string> buildScenes = plan.Settings is { } settings
            ? [.. settings.Scenes.Where(scene => scene.Enabled).Select(scene => scene.Path).Where(kinds.ContainsKey)]
            : [.. plan.Scenes.Where(scene => !scene.Prefab).Select(scene => scene.Path)];
        var inMain = new HashSet<string>(buildScenes, StringComparer.OrdinalIgnoreCase);

        // Why a scene is packed: what names it is worth more than its group, and the game's own pack
        // than another, as that is the one a game playing has.
        void Packs(string scene, string? from, string group)
        {
            if (why is null || !kinds.TryGetValue(scene, out AssetKind kind) || kind != AssetKind.Scene)
            {
                return;
            }

            string? pack = group == AssetAddress.DefaultGroup ? null : group;
            if (!why.TryGetValue(scene, out ReachedScene? known)
                || (known.From is null && from is not null)
                || (from is not null && known.Group is not null && pack is null))
            {
                why[scene] = new ReachedScene(scene, from, pack);
            }
        }

        var packs = new List<PackLayout>();
        foreach (string group in plan.Groups)
        {
            bool main = group == AssetAddress.DefaultGroup;
            var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var shaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var queue = new Queue<string>();

            if (main)
            {
                foreach (string scene in buildScenes)
                {
                    queue.Enqueue(scene);
                }

                // And the interface's theme, which styles every document.
                if (plan.Ui is { Theme: { } theme } ui && database.Resolve(ui.ThemeId, theme) is { } themed)
                {
                    queue.Enqueue(Normal(themed));
                }

                // And every UI document a group does not hold, as one it holds is with that group,
                // the default's below: the game's code shows any of them by its class, which the build
                // writes for each and registers, and the engine loads each as the game starts so that
                // it is shown at once (GameUi.Register), whatever reaches it.
                foreach ((string path, _, bool prefab) in plan.Scenes)
                {
                    if (prefab && UiDocumentFiles.Is(path) && GroupOf(path) is null)
                    {
                        queue.Enqueue(path);
                    }
                }

                // And every data asset a group does not hold: the game's code and its settings name
                // them, which nothing here follows.
                foreach (DataAssetFileRead asset in plan.DataAssets)
                {
                    if (GroupOf(asset.Path) is null)
                    {
                        queue.Enqueue(asset.Path);
                    }
                }
            }

            foreach ((string path, string held) in plan.Grouped)
            {
                if (held != group || !kinds.ContainsKey(path) || Apart(path))
                {
                    continue;
                }

                if (!main && inMain.Contains(path))
                {
                    notes.Add($"{path} is in the build's scenes, so it is in the main pack and not in {group}'s");
                    continue;
                }

                Packs(path, null, group);
                queue.Enqueue(path);
            }

            while (queue.TryDequeue(out string? path))
            {
                if (!kinds.ContainsKey(path) || !files.Add(path))
                {
                    continue;
                }

                (List<string> reached, List<string> used) = Needs(path);
                shaders.UnionWith(used);
                foreach (string next in reached)
                {
                    // What another group holds is in that group's pack, with what it needs: an
                    // add-on's only once the game has attached it.
                    if (GroupOf(next) is { } other && other != group && !(main && inMain.Contains(next)))
                    {
                        if (plan.AddOns.Contains(other))
                        {
                            notes.Add($"{path} needs {next}, which is in the add-on {other}: a game playing from {plan.PackNames[group]} finds it only once {other} is attached");
                        }

                        Packs(next, path, other);
                        continue;
                    }

                    // A localized asset of an add-on group's is in its packs of each language.
                    if (Apart(next))
                    {
                        continue;
                    }

                    Packs(next, path, group);
                    queue.Enqueue(next);
                }
            }

            if (main)
            {
                // A game's shaders all ship with it: what draws can name any of them.
                shaders.UnionWith(shaderPaths);
            }

            packs.Add(new PackLayout(group, plan.PackNames[group], main, files, shaders));
        }

        // What is ticked is in the build by the list, not reached.
        if (why is not null)
        {
            foreach (string ticked in inMain)
            {
                why.Remove(ticked);
            }
        }

        // The main pack first, whatever order the groups are listed in.
        packs.Sort((first, second) => second.Main.CompareTo(first.Main));

        var copied = new SortedDictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in packs.SelectMany(pack => pack.Files).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            List<string> holding = [.. packs.Where(pack => pack.Files.Contains(path)).Select(pack => pack.File)];
            if (holding.Count > 1)
            {
                copied[path] = holding;
            }
        }

        // Each add-on group's packs of a language: its strings of the language, and each of its
        // localized assets with the file the language shows - its own, the one it falls back to, or
        // the default - so a player downloads only their language's.
        var languages = new List<PackLayout>();
        if (plan.Localization is { Localized: true } localization)
        {
            foreach (string group in plan.Groups.Where(plan.AddOns.Contains))
            {
                List<string> docs = [.. localized.Keys.Where(path => Apart(path) && GroupOf(path) == group).Order(StringComparer.OrdinalIgnoreCase)];
                string packName = plan.PackNames[group];
                foreach (string language in localization.Languages)
                {
                    GroupStrings? strings = plan.AddOnStrings.Find(each => each.Group == group && each.Language == language);
                    if (docs.Count == 0 && strings is null)
                    {
                        continue;
                    }

                    var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (string doc in docs)
                    {
                        files.Add(doc);
                        string shown = Normal(localized[doc].FileFor(language, localization.Default, _ => true));
                        if (!kinds.ContainsKey(shown))
                        {
                            continue;
                        }

                        if (GroupOf(shown) is { } other && other != group)
                        {
                            notes.Add($"{doc} shows {shown} in {Language.Of(language).EnglishName}, which is in {other}: a game playing in it finds it only where {other}'s pack is");
                            continue;
                        }

                        files.Add(shown);
                    }

                    string file = $"{Path.GetFileNameWithoutExtension(packName)}-{language.ToLowerInvariant()}{Path.GetExtension(packName)}";
                    languages.Add(new PackLayout(group, file, false, files, []) { Language = language, Strings = strings });
                }
            }
        }

        var packed = new HashSet<string>(packs.SelectMany(pack => pack.Files).Concat(languages.SelectMany(pack => pack.Files)), StringComparer.OrdinalIgnoreCase);
        // What is addressable and in no pack is said apart, as what a game cannot load.
        List<string> leftOut = [.. kinds.Keys.Concat(plan.Skipped).Where(path => !packed.Contains(path) && !plan.Grouped.ContainsKey(path)).Order(StringComparer.OrdinalIgnoreCase)];

        var imported = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Model model in plan.Models)
        {
            if (model.Artifact is string artifact)
            {
                imported[model.Path] = artifact;
            }
        }

        HashSet<string> named = [.. kinds.Where(pair => pair.Value == AssetKind.File).Select(pair => pair.Key)];
        return new Layout(packs, texts, imported, copied, leftOut) { Files = named, Languages = languages };
    }

    internal static string Normal(string path) => path.Replace('\\', '/');

    /// <summary>Whether a model's import carries a texture of its own inside it, which a phone takes imported for it.</summary>
    private static bool Carries(string? artifact)
    {
        if (artifact is null)
        {
            return false;
        }

        try
        {
            return ModelDescription.Read(ModelImporter.DescriptionOf(artifact)).Textures.Any(texture => texture.File is null && texture.Problem is null);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>
    /// The platform's own imports of what it takes otherwise than the editor draws it, made current
    /// before anything is packed, as many at once as half the processor's cores, as the editor's own
    /// imports run: each texture whose platform's tab says so, or every one for a phone, and for a
    /// phone each model's own textures. What cannot be imported is left out of the pack and said, as
    /// a texture the editor could not import is.
    /// </summary>
    private async Task<Plan> ImportForPlatform(Plan plan, List<string> notes)
    {
        if (plan.Imports is not { Root.Length: > 0 } cache)
        {
            notes.Add($"the cache folder {PlatformTextures.FolderOf(plan.Platform)} could not be opened, so no texture is imported for {TexturePlatforms.Shown(plan.Platform)}: {plan.Imports?.Problem}");
            return plan with
            {
                Images = [.. plan.Images.Select(image => image.Own is null ? image : image with { Artifact = null, Problem = plan.Imports?.Problem ?? "no cache" })],
                Models = [.. plan.Models.Select(model => model with { Source = null })],
                ImportedFiles = [.. plan.ImportedFiles.Select(file => file with { Images = [.. file.Images.Select(image => image.Own is null ? image : image with { Artifact = null, Problem = plan.Imports?.Problem ?? "no cache" })] })],
            };
        }

        Image[] images = [.. plan.Images];
        ImportedFile[] importedFiles = [.. plan.ImportedFiles];
        Model[] models = [.. plan.Models];
        var gate = new Lock();
        var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) };
        string named = plan.Platform.ToString();

        await Parallel.ForEachAsync(Enumerable.Range(0, images.Length).Where(at => images[at].Own is not null), options, (at, _) =>
        {
            Image image = images[at];
            Step($"{image.Path} for {named}");
            try
            {
                cache.Import(image.Id, image.Path, image.Own!.Source, image.Settings, image.Own.Target, image.Own.Packed);
                images[at] = image with { Artifact = cache.ArtifactOf(image.Id), Problem = null };
            }
            catch (Exception error) when (error is Abyss.Native.AbyssException or IOException or UnauthorizedAccessException)
            {
                images[at] = image with { Artifact = null, Problem = $"it could not be imported for {named}: {error.Message}" };
            }

            return ValueTask.CompletedTask;
        }).ConfigureAwait(false);

        await Parallel.ForEachAsync(Enumerable.Range(0, importedFiles.Length), options, (at, _) =>
        {
            ImportedFile file = importedFiles[at];
            Image[] made = [.. file.Images];
            for (int each = 0; each < made.Length; each++)
            {
                Image image = made[each];
                if (image.Own is null)
                {
                    continue;
                }

                Step($"{image.Path} for {named}");
                try
                {
                    cache.Import(image.Id, image.Path, image.Own.Source, image.Settings, image.Own.Target, null);
                    made[each] = image with { Artifact = cache.ArtifactOf(image.Id), Problem = null };
                }
                catch (Exception error) when (error is Abyss.Native.AbyssException or IOException or UnauthorizedAccessException)
                {
                    made[each] = image with { Artifact = null, Problem = $"it could not be imported for {named}: {error.Message}" };
                }
            }

            importedFiles[at] = file with { Images = made };
            return ValueTask.CompletedTask;
        }).ConfigureAwait(false);

        await Parallel.ForEachAsync(Enumerable.Range(0, models.Length).Where(at => models[at].Source is not null && models[at].Artifact is not null), options, (at, _) =>
        {
            Model model = models[at];
            Step($"{model.Path} for {named}");
            try
            {
                models[at] = model with { Textures = cache.ImportModelTextures(model.Id, model.Source!, model.Root, model.Packed) };
            }
            catch (Exception error) when (error is Abyss.Native.AbyssException or IOException or UnauthorizedAccessException)
            {
                lock (gate)
                {
                    notes.Add($"{model.Path}'s textures could not be imported for {named}, so a material drawn with one draws without it: {error.Message}");
                }

                models[at] = model with { Source = null };
            }

            return ValueTask.CompletedTask;
        }).ConfigureAwait(false);

        if (cache.Problem is { } problem)
        {
            notes.Add(problem);
        }

        return plan with { Images = [.. images], Models = [.. models], ImportedFiles = [.. importedFiles] };
    }

    /// <summary>Writes one pack: what <paramref name="pack"/> holds, in the engine's forms, its catalog last; the main one the build's settings too.</summary>
    private async Task<PackMade> Write(string file, PackLayout pack, Plan plan, Layout layout, List<string> notes, AddOnList addOns, PackCodec codec)
    {
        string part = file + ".part";
        var held = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var modules = new HashSet<string>(StringComparer.Ordinal);
        var parts = new ModelParts(layout.Imported);
        int scenes = 0;

        PackWritten written;
        var stamp = new AssetGuid(Guid.NewGuid());
        PackWriter writer = PackWriter.Create(part, codec);
        try
        {
            using (writer)
            {
                foreach (Image image in plan.Images.Where(image => pack.Files.Contains(image.Path)))
                {
                    Step(image.Path);
                    if (image.Artifact is not string artifact)
                    {
                        notes.Add($"{image.Path} is not imported{(image.Problem is null ? string.Empty : $" ({image.Problem})")}, so it is not in {pack.File}");
                        continue;
                    }

                    writer.AddImage(image.Id, 0, image.Path, image.Settings, File.ReadAllBytes(artifact));
                    held.Add(image.Path);

                    // Its slices beside it, as the editor gives them to the world.
                    if (image.Sheet is { } sheet)
                    {
                        writer.Add(image.Id, 1, PackEntryKind.SpriteSheet, image.Path + SheetSuffix, System.Text.Encoding.UTF8.GetBytes(sheet));
                    }

                    // A cubemap's light beside it, under the names the world reads it by.
                    if (image.Settings.TextureType == ImportTextureType.Cubemap)
                    {
                        IReadOnlyList<string> lights = TextureImporter.LightMapsOf(artifact);
                        for (int at = 0; at < lights.Count; at++)
                        {
                            if (File.Exists(lights[at]))
                            {
                                writer.AddImage(image.Id, (uint)(2 + at), image.Path + TextureImporter.LightSuffixes[at], image.Settings, File.ReadAllBytes(lights[at]));
                            }
                            else
                            {
                                notes.Add($"{image.Path} has no light imported beside it, so the sky lights nothing in {pack.File}");
                                break;
                            }
                        }
                    }
                }

                // Each image an importer made of a file, named file#label, its slices beside it; the
                // file's own path standing for its first, as the editor has it.
                foreach (ImportedFile imported in plan.ImportedFiles.Where(made => pack.Files.Contains(made.Path)))
                {
                    Step(imported.Path);
                    for (int at = 0; at < imported.Images.Count; at++)
                    {
                        Image image = imported.Images[at];
                        if (image.Artifact is not string artifact)
                        {
                            notes.Add($"{image.Path} is not imported{(image.Problem is null ? string.Empty : $" ({image.Problem})")}, so it is not in {pack.File}");
                            continue;
                        }

                        uint entry = (uint)(1 + (2 * at));
                        writer.AddImage(imported.Id, entry, image.Path, image.Settings, File.ReadAllBytes(artifact));
                        if (image.Sheet is { } sheet)
                        {
                            writer.Add(imported.Id, entry + 1, PackEntryKind.SpriteSheet, image.Path + SheetSuffix, System.Text.Encoding.UTF8.GetBytes(sheet));
                        }

                        if (at == 0 && imported.OwnIsImage)
                        {
                            writer.AddAlias(imported.Id, 0, imported.Path, image.Path);
                            if (image.Sheet is not null)
                            {
                                writer.AddAlias(imported.Id, (uint)(1 + (2 * imported.Images.Count)), imported.Path + SheetSuffix, image.Path + SheetSuffix);
                            }
                        }
                    }

                    // Each mesh, material, clip and prefab as the editor keeps it, a material and a clip
                    // packed as the engine reads one of their files and a prefab as a prefab file's
                    // image, under an identity of its own; a scene names each by its path.
                    foreach (ImportedModelPart made in imported.ModelParts)
                    {
                        string name = $"{imported.Path}#{made.Label}";
                        if (!File.Exists(made.Artifact))
                        {
                            notes.Add($"{name} is not imported, so it is not in {pack.File}");
                            continue;
                        }

                        try
                        {
                            AssetGuid partId = AssetGuid.OfPart(imported.Id, made.Label);
                            switch (made.Kind)
                            {
                                case ImportedKind.Mesh:
                                    writer.Add(partId, 0, PackEntryKind.Mesh, name, await File.ReadAllBytesAsync(made.Artifact).ConfigureAwait(false));
                                    break;
                                case ImportedKind.Material:
                                    writer.Add(partId, 0, PackEntryKind.Material, name, await OnEngine(world => world.PackMaterial(name)).ConfigureAwait(false));
                                    break;
                                case ImportedKind.Clip:
                                    writer.Add(partId, 0, PackEntryKind.AnimationClip, name, await OnEngine(world => world.PackAnimationClip(name)).ConfigureAwait(false));
                                    held.Add(name);
                                    break;
                                case ImportedKind.Prefab:
                                    SceneDocument document = SceneJson.Parse(await File.ReadAllTextAsync(made.Artifact).ConfigureAwait(false));
                                    var said = new List<string>();
                                    byte[] image = await OnEngine(world =>
                                    {
                                        using var output = new MemoryStream();
                                        SceneImage.Write(world, document, new PrefabFolder(plan.Database), output, packed =>
                                        {
                                            modules.UnionWith(EngineModules.OfScene(packed));
                                            Packing(packed, plan.Database, layout.Imported, said, parts, name);
                                        });
                                        return output.ToArray();
                                    }).ConfigureAwait(false);
                                    writer.Add(partId, 0, PackEntryKind.Prefab, name, image, [.. document.Assets.Select(asset => asset.Guid).Where(guid => guid.Known).Distinct()]);
                                    held.Add(name);
                                    notes.AddRange(said.Distinct().Select(note => $"{name}: {note}"));
                                    break;
                            }

                            if (made.Own)
                            {
                                writer.AddAlias(imported.Id, 0, imported.Path, name);
                            }
                        }
                        catch (Exception refused) when (refused is AbyssException or IOException or UnauthorizedAccessException or SceneFormatException or System.Text.Json.JsonException)
                        {
                            notes.Add($"{name} could not be packed, so it is not in {pack.File}: {refused.Message}");
                        }
                    }

                    // Each sound as the editor keeps it, played as its import said, under an identity
                    // of its own, which a sound's slot names it by.
                    foreach (ImportedSoundPart sound in imported.Sounds)
                    {
                        if (!File.Exists(sound.Artifact))
                        {
                            notes.Add($"{sound.Path} is not imported, so it is not in {pack.File}");
                            continue;
                        }

                        writer.AddAudio(sound.Id, sound.Path, sound.Settings, await File.ReadAllBytesAsync(sound.Artifact).ConfigureAwait(false));
                        held.Add(sound.Path);
                        if (sound.Own)
                        {
                            writer.AddAlias(imported.Id, 0, imported.Path, sound.Path);
                        }
                    }

                    held.Add(imported.Path);
                }

                foreach (Model model in plan.Models.Where(model => pack.Files.Contains(model.Path)))
                {
                    Step(model.Path);
                    if (model.Artifact is not string artifact)
                    {
                        notes.Add($"{model.Path} is not imported{(model.Problem is null ? string.Empty : $" ({model.Problem})")}, so it is not in {pack.File}");
                        continue;
                    }

                    writer.Add(model.Id, 0, PackEntryKind.Mesh, model.Path, File.ReadAllBytes(artifact));
                    held.Add(model.Path);

                    // Each image the model carries, under the label its meshes' materials name it by:
                    // as the platform's GPUs take it where the build imported them for its platform.
                    ModelDescription description = ModelDescription.Read(ModelImporter.DescriptionOf(artifact));
                    for (int at = 0; at < description.Textures.Count; at++)
                    {
                        ModelTexture texture = description.Textures[at];
                        if (texture.File is null && texture.Problem is null)
                        {
                            string carried = ModelImporter.TextureOf(model.Textures ?? artifact, at);
                            if (TexturePlatforms.IsPhone(plan.Platform) && (model.Textures is null || !File.Exists(carried)))
                            {
                                notes.Add($"{model.Path}#{texture.Label} is not imported for {TexturePlatforms.Shown(plan.Platform)}, so it is not in {pack.File}");
                                continue;
                            }

                            writer.AddImage(model.Id, (uint)at + 1, $"{model.Path}#{texture.Label}", texture.Settings, File.ReadAllBytes(carried));
                        }
                    }

                    // And its prefab, written as a scene's image is, for a game to make instances of
                    // with LoadPrefab: a scene's instances of it are written out in the scene.
                    string prefabFile = ModelImporter.PrefabOf(artifact);
                    if (File.Exists(prefabFile))
                    {
                        try
                        {
                            SceneDocument document = SceneJson.Parse(await File.ReadAllTextAsync(prefabFile).ConfigureAwait(false));
                            var said = new List<string>();
                            byte[] image = await OnEngine(world =>
                            {
                                using var output = new MemoryStream();
                                SceneImage.Write(world, document, PrefabSource.None, output, packed =>
                                {
                                    modules.UnionWith(EngineModules.OfScene(packed));
                                    Packing(packed, plan.Database, layout.Imported, said, parts, model.Path);
                                });
                                return output.ToArray();
                            }).ConfigureAwait(false);

                            writer.Add(model.Id, (uint)description.Textures.Count + 1, PackEntryKind.Prefab, model.Path + Pack.ModelPrefabLabel, image);
                            notes.AddRange(said.Distinct().Select(note => $"{model.Path}: {note}"));
                        }
                        catch (Exception refused) when (refused is SceneFormatException or System.Text.Json.JsonException or IOException or AbyssException)
                        {
                            notes.Add($"{model.Path}'s prefab could not be read, so a game cannot make instances of it: {refused.Message}");
                        }
                    }

                    // And its skins and clips, which its skinned meshes are drawn with and a game
                    // plays, read as its import is.
                    string animation = ModelImporter.AnimationOf(artifact);
                    if (File.Exists(animation))
                    {
                        writer.Add(model.Id, (uint)description.Textures.Count + 2, PackEntryKind.Animation, model.Path + Pack.ModelAnimationLabel, await File.ReadAllBytesAsync(animation).ConfigureAwait(false));
                    }

                    // And its description, which a load of one of its own materials by its key reads
                    // as the editor reads the cache's; and each material its Materials section gives
                    // a file of the project's, that file packed under the model's own name for it, as
                    // the model's prefab draws it.
                    writer.Add(model.Id, (uint)description.Textures.Count + 3, PackEntryKind.ModelDescription, model.Path + Pack.ModelDescriptionLabel, await File.ReadAllBytesAsync(ModelImporter.DescriptionOf(artifact)).ConfigureAwait(false));
                    for (int at = 0; at < description.Materials.Count; at++)
                    {
                        ModelMaterial material = description.Materials[at];
                        if (!model.Remapped.TryGetValue(ModelPrefab.NameOf(material), out string? drawnAs))
                        {
                            continue;
                        }

                        try
                        {
                            byte[] packed = await OnEngine(world => world.PackMaterial(drawnAs)).ConfigureAwait(false);
                            writer.Add(model.Id, (uint)(description.Textures.Count + 4 + at), PackEntryKind.Material, $"{model.Path}#{material.Label}", packed);
                        }
                        catch (Exception refused) when (refused is AbyssException or IOException)
                        {
                            notes.Add($"{drawnAs}, which {model.Path}'s {ModelPrefab.NameOf(material)} is drawn as, could not be packed in its place: {refused.Message}");
                        }
                    }

                    // And what packages baked of its meshes as it was imported, each baker's a part
                    // after its materials, which a game reads rather than working it out as it starts.
                    for (int at = 0; at < model.Bakes.Count; at++)
                    {
                        (string baker, string baked) = model.Bakes[at];
                        try
                        {
                            writer.Add(model.Id, (uint)(description.Textures.Count + 4 + description.Materials.Count + at), PackEntryKind.Baked, model.Path + Pack.ModelBakedLabel + baker, await File.ReadAllBytesAsync(baked).ConfigureAwait(false));
                        }
                        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
                        {
                            notes.Add($"what {baker} baked of {model.Path} could not be read, so a game works it out as it starts: {refused.Message}");
                        }
                    }
                }

                foreach ((string path, AssetGuid id) in plan.Materials.Where(material => pack.Files.Contains(material.Path)))
                {
                    Step(path);
                    try
                    {
                        foreach (string texture in MaterialTextures(await File.ReadAllTextAsync(plan.Database.OnDisk(path)).ConfigureAwait(false), plan.Database))
                        {
                            parts.Check(path, texture, SceneAssetKind.Image);
                        }

                        byte[] packed = await OnEngine(world => world.PackMaterial(path)).ConfigureAwait(false);
                        writer.Add(id, 0, PackEntryKind.Material, path, packed);
                        held.Add(path);
                    }
                    catch (Exception refused) when (refused is AbyssException or IOException)
                    {
                        notes.Add($"{path} could not be packed, so it is not in {pack.File}: {refused.Message}");
                    }
                }

                // Each animator controller as the engine reads it, each clip named where its model
                // is now.
                foreach ((string path, AssetGuid id) in plan.Controllers.Where(controller => pack.Files.Contains(controller.Path)))
                {
                    Step(path);
                    try
                    {
                        byte[] packed = await OnEngine(world => world.PackController(path)).ConfigureAwait(false);
                        writer.Add(id, 0, PackEntryKind.Controller, path, packed);
                        held.Add(path);
                    }
                    catch (Exception refused) when (refused is AbyssException or IOException)
                    {
                        notes.Add($"{path} could not be packed, so it is not in {pack.File}: {refused.Message}");
                    }
                }

                // Each data asset as its struct's bytes and the field table they were written by,
                // which a game reads without parsing its text.
                foreach (DataAssetFileRead asset in plan.DataAssets.Where(asset => pack.Files.Contains(asset.Path)))
                {
                    Step(asset.Path);
                    writer.Add(asset.Id, 0, PackEntryKind.DataAsset, asset.Path, DataAssetBinary.Write(asset.Type, asset.Bytes));
                    held.Add(asset.Path);
                    if (asset.Own is var (own, owner))
                    {
                        writer.AddAlias(owner, 0, own, asset.Path);
                        held.Add(own);
                    }
                }

                // Each stylesheet as it is: the engine's asset server reads it out of the pack as it
                // would the file.
                foreach ((string path, AssetGuid id) in plan.StyleSheets.Where(sheet => pack.Files.Contains(sheet.Path)))
                {
                    Step(path);
                    try
                    {
                        byte[] css = await File.ReadAllBytesAsync(plan.Database.OnDisk(path)).ConfigureAwait(false);
                        writer.Add(id, 0, PackEntryKind.StyleSheet, path, css);
                        held.Add(path);
                    }
                    catch (Exception refused) when (refused is AbyssException or IOException or UnauthorizedAccessException)
                    {
                        notes.Add($"{path} could not be packed, so it is not in {pack.File}: {refused.Message}");
                    }
                }

                // Each file of a package's own kind a scene names, as it is: the package reads it back
                // through World.ReadFile.
                foreach (string path in layout.Files.Where(pack.Files.Contains).Order(StringComparer.OrdinalIgnoreCase))
                {
                    Step(path);
                    try
                    {
                        byte[] bytes = await File.ReadAllBytesAsync(plan.Database.OnDisk(path)).ConfigureAwait(false);
                        writer.Add(plan.Database.IdOf(path), 0, PackEntryKind.File, path, bytes);
                        held.Add(path);
                    }
                    catch (Exception refused) when (refused is AbyssException or IOException or UnauthorizedAccessException)
                    {
                        notes.Add($"{path} could not be packed, so it is not in {pack.File}: {refused.Message}");
                    }
                }

                // Each font a sheet names as it is, or as its import made it: Bevy's own loader, or
                // the engine's for a kind of file an importer reads, reads it out of the pack as it
                // would the file.
                foreach ((string path, AssetGuid id) in plan.Fonts.Where(font => pack.Files.Contains(font.Path)))
                {
                    Step(path);
                    try
                    {
                        string made = plan.ImportedFonts.GetValueOrDefault(path) ?? plan.Database.OnDisk(path);
                        byte[] font = await File.ReadAllBytesAsync(made).ConfigureAwait(false);
                        writer.Add(id, 0, PackEntryKind.Font, path, font);
                        held.Add(path);
                    }
                    catch (Exception refused) when (refused is AbyssException or IOException or UnauthorizedAccessException)
                    {
                        notes.Add($"{path} could not be packed, so it is not in {pack.File}: {refused.Message}");
                    }
                }

                // Each render texture's file as it is: its size and how it is drawn, which the engine
                // makes its picture by.
                foreach ((string path, AssetGuid id) in plan.RenderTextures.Where(texture => pack.Files.Contains(texture.Path)))
                {
                    Step(path);
                    try
                    {
                        byte[] texture = await File.ReadAllBytesAsync(plan.Database.OnDisk(path)).ConfigureAwait(false);
                        writer.Add(id, 0, PackEntryKind.RenderTexture, path, texture);
                        held.Add(path);
                    }
                    catch (Exception refused) when (refused is AbyssException or IOException or UnauthorizedAccessException)
                    {
                        notes.Add($"{path} could not be packed, so it is not in {pack.File}: {refused.Message}");
                    }
                }

                // Each video as it is, never compressed, copied in by the engine a piece at a time: the
                // platform's decoder reads it from where it is in the pack, never whole.
                foreach ((string path, AssetGuid id) in plan.Videos.Where(video => pack.Files.Contains(video.Path)))
                {
                    Step(path);
                    try
                    {
                        writer.AddFile(id, 0, PackEntryKind.Video, path, plan.Database.OnDisk(path));
                        held.Add(path);
                    }
                    catch (AbyssException refused)
                    {
                        notes.Add($"{path} could not be packed, so it is not in {pack.File}: {refused.Message}");
                    }
                }

                // Each clip file as the engine reads it, each frame's image named where it is now.
                foreach ((string path, AssetGuid id) in plan.AnimationClips.Where(clip => pack.Files.Contains(clip.Path)))
                {
                    Step(path);
                    try
                    {
                        byte[] packed = await OnEngine(world => world.PackAnimationClip(path)).ConfigureAwait(false);
                        writer.Add(id, 0, PackEntryKind.AnimationClip, path, packed);
                        held.Add(path);
                    }
                    catch (Exception refused) when (refused is AbyssException or IOException)
                    {
                        notes.Add($"{path} could not be packed, so it is not in {pack.File}: {refused.Message}");
                    }
                }

                // Each sound clip as its file encodes it, or as it was imported - Vorbis, ADPCM or
                // PCM - with the settings it is played with.
                foreach (Clip clip in plan.Clips.Where(clip => pack.Files.Contains(clip.Path)))
                {
                    string path = clip.Path;
                    Step(path);
                    string? from = clip.Imports ? clip.Artifact : plan.Database.OnDisk(path);
                    if (from is null)
                    {
                        notes.Add($"{path} is not imported{(clip.Problem is null ? string.Empty : $" ({clip.Problem})")}, so it is not in {pack.File}");
                        continue;
                    }

                    try
                    {
                        byte[] sound = await File.ReadAllBytesAsync(from).ConfigureAwait(false);
                        writer.AddAudio(clip.Id, path, plan.Database.AudioOf(path).Settings, sound);
                        held.Add(path);
                    }
                    catch (Exception refused) when (refused is AbyssException or IOException or UnauthorizedAccessException)
                    {
                        notes.Add($"{path} could not be packed, so it is not in {pack.File}: {refused.Message}");
                    }
                }

                foreach (Shader shader in plan.Shaders.Where(shader => pack.Shaders.Contains(shader.Path)))
                {
                    string name = PackagePath.ShaderNamed(shader.Path);
                    Step(name);
                    try
                    {
                        byte[] described = await OnEngine(world => world.PackedShaderLayout(world.LoadShader(shader.Path))).ConfigureAwait(false);
                        writer.Add(shader.Id, 0, PackEntryKind.Shader, name, described);
                    }
                    catch (AbyssException refused)
                    {
                        notes.Add($"{name} could not be read, so it is not in {pack.File}: {refused.Message}");
                        continue;
                    }

                    if (shader.Variants.Count == 0 && pack.Main)
                    {
                        notes.Add($"{name} has no variants in {ShaderVariantList.PathName}, so what runs it draws magenta: draw it in the editor first");
                    }

                    for (int at = 0; at < shader.Variants.Count; at++)
                    {
                        (string switches, string artifact, ShaderTarget target) = shader.Variants[at];
                        if (_compilers.TryGetValue(target, out ShaderCompiler? compiler))
                        {
                            try
                            {
                                compiler.Compile(shader.Path, switches, artifact);
                            }
                            catch (AbyssException refused)
                            {
                                notes.Add($"{name} could not be compiled as {switches}, so what draws it so draws magenta: {refused.Message}");
                                continue;
                            }
                        }

                        writer.AddVariant(shader.Id, (uint)at + 1, $"{name}#{at + 1}", target, switches, File.ReadAllBytes(artifact));
                    }
                }

                var prefabs = new PrefabFolder(plan.Database);
                foreach ((string path, AssetGuid id, bool prefab) in plan.Scenes.Where(scene => pack.Files.Contains(scene.Path)))
                {
                    Step(path);
                    try
                    {
                        string text = layout.Texts.TryGetValue(path, out string? kept) ? kept : await File.ReadAllTextAsync(plan.Database.OnDisk(path)).ConfigureAwait(false);
                        SceneDocument document = SceneJson.Parse(text);
                        var said = new List<string>();
                        (byte[] image, SceneImageWritten made) = await OnEngine(world =>
                        {
                            using var output = new MemoryStream();
                            // What the scene needs of the engine as it is written out, every instance in it.
                            SceneImageWritten written = SceneImage.Write(world, document, prefabs, output, packed =>
                            {
                                modules.UnionWith(EngineModules.OfScene(packed));
                                Packing(packed, plan.Database, layout.Imported, said, parts, path);
                            });
                            return (output.ToArray(), written);
                        }).ConfigureAwait(false);

                        AssetGuid[] needs = [.. document.Assets.Select(asset => asset.Guid).Where(guid => guid.Known).Distinct()];
                        writer.Add(id, 0, prefab ? PackEntryKind.Prefab : PackEntryKind.Scene, path, image, needs);
                        held.Add(path);
                        scenes += prefab ? 0 : 1;
                        notes.AddRange(said.Concat(made.Notes).Distinct().Select(note => $"{path}: {note}"));
                    }
                    catch (Exception refused) when (refused is SceneFormatException or System.Text.Json.JsonException or IOException or AbyssException)
                    {
                        // A scene a pack holds is one the game opens or another scene reaches: a game
                        // without it would fail where it opens it, so no pack is made.
                        throw new InvalidDataException($"{path} could not be read: {refused.Message}", refused);
                    }
                }

                // A game would draw nothing where a scene, a prefab or a material names a part of a
                // model by a label the model no longer has, so no pack is made: each is said.
                if (parts.Missing.Count > 0)
                {
                    throw new InvalidDataException($"a model does not have what is named of it, renamed or taken away in its file since: {string.Join("; ", parts.Missing)}");
                }

                // Each localized asset as JSON naming its files where they are now: what the engine
                // reads its default from, and C# the file each language shows.
                foreach ((string path, AssetGuid id, LocalizedAsset asset) in plan.Localized.Where(doc => pack.Files.Contains(doc.Path)))
                {
                    Step(path);
                    writer.Add(id, 0, PackEntryKind.Localized, path, System.Text.Encoding.UTF8.GetBytes(asset.ToJson(ids: false)));
                    held.Add(path);
                }

                // A language's strings of an add-on group's tables, as the main pack holds a language's.
                if (pack.Strings is { } strings)
                {
                    string name = Localization.PackedName(strings.Language);
                    Step($"{pack.File} {name}");
                    writer.Add(AssetGuid.None, StringsPart, PackEntryKind.Strings, name, strings.Strings);
                    held.UnionWith(strings.Tables);
                }

                // The catalog of what it holds: each asset's path and identity, which a prefab a
                // component names is found by, and the address and labels of each addressable one.
                Step($"{pack.File} catalog");
                writer.Add(AssetGuid.None, 2, PackEntryKind.Catalog, AssetCatalog.PathName, System.Text.Encoding.UTF8.GetBytes(plan.Catalog.Holding(held).ToJson()));

                // Whose it is: the game's, which no other game attaches, and this build's of its group.
                writer.Add(AssetGuid.None, StampPart, PackEntryKind.Settings, PackStamp.Name, new PackStamp(plan.Game, stamp, pack.Language is { } language ? AddOn.NameOf(pack.Group, language) : pack.Group).ToBytes());

                if (pack.Main)
                {
                    Settle(writer, plan, held, notes);

                    // And the add-ons its build made apart, which the game attaches once it has them.
                    if (addOns.AddOns.Count > 0)
                    {
                        writer.Add(AssetGuid.None, AddOnsPart, PackEntryKind.Settings, AddOnList.PackedName, System.Text.Encoding.UTF8.GetBytes(addOns.ToJson()));
                    }
                }

                written = writer.Finish();
            }
        }
        catch
        {
            // The one before stays as it was, and nothing half-made is left beside it.
            File.Delete(part);
            throw;
        }

        File.Move(part, file, overwrite: true);
        return new PackMade(Path.GetFullPath(file), pack.Group, written, held.Count, scenes) { Held = held, Modules = modules, Id = stamp, Codec = codec };
    }

    /// <summary>One language's strings of an add-on group's string tables, packed as the engine reads them, and the tables they are of.</summary>
    private sealed record GroupStrings(string Group, string Language, byte[] Strings, IReadOnlyList<string> Tables);

    /// <summary>The first part a language's strings take under the identity no asset has, past every settings file's.</summary>
    private const uint StringsPart = 1000;

    /// <summary>The part a pack's stamp takes under the identity no asset has.</summary>
    private const uint StampPart = 990;

    /// <summary>The part the main pack's list of add-ons takes under the identity no asset has.</summary>
    private const uint AddOnsPart = 991;

    /// <summary>The part where the game downloads its add-ons from takes under the identity no asset has.</summary>
    private const uint DownloadsPart = 992;

    /// <summary>The main pack's settings: the build's, under the one identity no asset has, and Player's beside them.</summary>
    private void Settle(PackWriter writer, Plan plan, HashSet<string> held, List<string> notes)
    {
        // The build's settings last, under the one identity no asset has: what a game playing from
        // the pack reads first, for its name, its window and the scene it opens.
        if (plan.Settings is { } settings)
        {
            Step(BuildSettings.PathName);
            writer.Add(AssetGuid.None, 0, PackEntryKind.Settings, BuildSettings.PathName, System.Text.Encoding.UTF8.GetBytes(settings.ToJson()));

            if (settings.FirstScene is null)
            {
                notes.Add($"{BuildSettings.PathName} names no scene ticked, so a game playing from the pack opens none");
            }

            foreach (BuildScene scene in settings.Scenes.Where(scene => scene.Enabled && !held.Contains(scene.Path)))
            {
                notes.Add($"{scene.Path} is in the build but not in the pack, so a game playing from it cannot open it");
            }
        }
        else
        {
            notes.Add(plan.SettingsProblem is { } why
                ? $"{BuildSettings.PathName} could not be read, so a game playing from the pack opens no scene: {why}"
                : $"the game has no {BuildSettings.PathName}, so a game playing from the pack opens no scene");
        }

        // Player beside them: the game's name, its window and its icon, which a game playing from the
        // pack opens its window with.
        if (plan.Player is { } player)
        {
            Step(PlayerSettings.PathName);
            writer.Add(AssetGuid.None, 1, PackEntryKind.Settings, PlayerSettings.PathName, System.Text.Encoding.UTF8.GetBytes(player.ToJson()));
        }

        // And its mix, the buses its sounds play on, where it has one: a game with none plays on Master.
        if (plan.Mix is { } mix)
        {
            Step(AudioMix.PathName);
            writer.Add(AssetGuid.None, 3, PackEntryKind.Settings, AudioMix.PathName, System.Text.Encoding.UTF8.GetBytes(mix.ToJson()));
        }
        else if (plan.MixProblem is { } why)
        {
            notes.Add($"{AudioMix.PathName} could not be read, so a game playing from the pack plays every sound on Master: {why}");
        }

        // And its sorting layers, where it has them: a game with none draws every sprite on Default.
        if (plan.Sorting is { } sorting)
        {
            Step(SortingLayers.PathName);
            writer.Add(AssetGuid.None, 4, PackEntryKind.Settings, SortingLayers.PathName, System.Text.Encoding.UTF8.GetBytes(sorting.ToJson()));
        }
        else if (plan.SortingProblem is { } unsorted)
        {
            notes.Add($"{SortingLayers.PathName} could not be read, so a game playing from the pack draws every sprite on Default: {unsorted}");
        }

        // And its input actions, where it has them: a game with none has the default ones.
        if (plan.Input is { } input)
        {
            Step(InputActions.PathName);
            writer.Add(AssetGuid.None, 5, PackEntryKind.Settings, InputActions.PathName, System.Text.Encoding.UTF8.GetBytes(input.ToJson()));
        }
        else if (plan.InputProblem is { } unbound)
        {
            notes.Add($"{InputActions.PathName} could not be read, so a game playing from the pack has the default input actions: {unbound}");
        }

        // And its interface's settings, where it has them: a game with none has no theme, laid out
        // for 1920 by 1080.
        if (plan.Ui is { } ui)
        {
            Step(UiSettings.PathName);
            writer.Add(AssetGuid.None, 6, PackEntryKind.Settings, UiSettings.PathName, System.Text.Encoding.UTF8.GetBytes(ui.ToJson()));
        }
        else if (plan.UiProblem is { } unthemed)
        {
            notes.Add($"{UiSettings.PathName} could not be read, so a game playing from the pack has no theme: {unthemed}");
        }

        // And its clock, where it says one: a game with none takes sixty fixed steps a second.
        if (plan.Time is { } time)
        {
            Step(TimeSettings.PathName);
            writer.Add(AssetGuid.None, 7, PackEntryKind.Settings, TimeSettings.PathName, System.Text.Encoding.UTF8.GetBytes(time.ToJson()));
        }
        else if (plan.TimeProblem is { } untimed)
        {
            notes.Add($"{TimeSettings.PathName} could not be read, so a game playing from the pack takes sixty fixed steps a second: {untimed}");
        }

        // And where it downloads its add-ons from, where it says: a game with none downloads nothing.
        if (plan.Downloads is { } downloads)
        {
            Step(AddOnSettings.PathName);
            writer.Add(AssetGuid.None, DownloadsPart, PackEntryKind.Settings, AddOnSettings.PathName, System.Text.Encoding.UTF8.GetBytes(downloads.ToJson()));
            if (downloads.WhyNot(plan.Player?.Version ?? PlayerSettings.DefaultVersion) is { } why)
            {
                notes.Add($"{AddOnSettings.PathName} cannot be gone by, so a game playing from the pack downloads no add-on: {why}");
            }
        }
        else if (plan.DownloadsProblem is { } undownloaded)
        {
            notes.Add($"{AddOnSettings.PathName} could not be read, so a game playing from the pack downloads no add-on: {undownloaded}");
        }

        // And its layers' names, where it names any: a game with none has Default alone named.
        if (plan.Layers is { } layers)
        {
            Step(LayerSettings.PathName);
            writer.Add(AssetGuid.None, 8, PackEntryKind.Settings, LayerSettings.PathName, System.Text.Encoding.UTF8.GetBytes(layers.ToJson()));
        }
        else if (plan.LayersProblem is { } unlayered)
        {
            notes.Add($"{LayerSettings.PathName} could not be read, so a game playing from the pack has no layers named but Default: {unlayered}");
        }

        // And its languages, where it says any, and after them each language's strings apart, from
        // part 1000: a game without any is not localized.
        if (plan.Localization is { } localization)
        {
            Step(LocalizationSettings.PathName);
            writer.Add(AssetGuid.None, 9, PackEntryKind.Settings, LocalizationSettings.PathName, System.Text.Encoding.UTF8.GetBytes(localization.ToJson()));
            uint each = StringsPart;
            foreach ((string language, byte[] packed) in plan.Strings)
            {
                string name = Localization.PackedName(language);
                Step(name);
                writer.Add(AssetGuid.None, each++, PackEntryKind.Strings, name, packed);
            }
        }
        else if (plan.LocalizationProblem is { } unlocalized)
        {
            notes.Add($"{LocalizationSettings.PathName} could not be read, so a game playing from the pack is not localized: {unlocalized}");
        }

        notes.AddRange(plan.StringsProblems);
        notes.AddRange(plan.LocalizedProblems);

        // And the settings its code declares, from part 10 in the order of their files, each as its
        // file says: a game without one has what they start as.
        uint part = 10;
        foreach ((string path, string text) in plan.Declared)
        {
            Step(path);
            writer.Add(AssetGuid.None, part++, PackEntryKind.Settings, path, System.Text.Encoding.UTF8.GetBytes(text));
        }

        notes.AddRange(plan.DeclaredProblems);
        notes.AddRange(plan.DataProblems);
    }

    /// <summary>
    /// What a pack does to a scene once its prefab instances are built into it: every asset named by
    /// the path it is at now, as the pack names it, and a model's material made the scene's own, its
    /// images the ones the model carries - a built game has no glTF to read one out of.
    /// </summary>
    private static void Packing(SceneDocument document, AssetDatabase database, Dictionary<string, string> imported, List<string> notes, ModelParts parts, string referrer)
    {
        // A field naming a prefab holds the identity its file has now, which the pack's catalog
        // finds it by.
        document.ResolveReferences(database);

        List<SceneAsset> assets = [.. document.Assets];
        document.Assets.Clear();
        var surfaces = new List<(SceneAsset Asset, string Model, string Label, string Artifact)>();

        foreach (SceneAsset asset in assets)
        {
            string? path = asset.Path is null ? null : database.Resolve(asset.Guid, asset.Path) ?? asset.Path;
            if (path is not null && asset.Kind is SceneAssetKind.Mesh or SceneAssetKind.Material or SceneAssetKind.Image)
            {
                parts.Check(referrer, path, asset.Kind);
            }

            if (asset.Kind == SceneAssetKind.Material
                && path is not null
                && AssetDatabase.Label(path) is string label
                && imported.TryGetValue(AssetDatabase.Source(path), out string? artifact))
            {
                surfaces.Add((asset, AssetDatabase.Source(path), label, artifact));
                continue;
            }

            document.Assets.Add(new SceneAsset { Name = asset.Name, Kind = asset.Kind, Path = path, Guid = asset.Guid, Material = asset.Material });
        }

        // After the rest, so the images they add take keys none of the scene's has.
        foreach ((SceneAsset asset, string model, string label, string artifact) in surfaces)
        {
            ModelDescription description = ModelDescription.Read(ModelImporter.DescriptionOf(artifact)).WithImagesFound(model, database);
            // None for a label the model lacks, which refuses the build.
            SceneMaterial? surface = ModelPrefab.Surface(description, model, database.IdOf(model), label, database.IdOf, document, notes);
            document.Assets.Add(new SceneAsset { Name = asset.Name, Kind = SceneAssetKind.Material, Material = surface ?? new SceneMaterial() });
        }
    }

    /// <summary>
    /// The images a material file's text names, each by its path now: by the identity the file
    /// gives it where the project knows that, else by the path beside it. None for text that is no
    /// material file, which its packing says.
    /// </summary>
    private static List<string> MaterialTextures(string json, AssetDatabase database)
    {
        var textures = new List<string>();
        try
        {
            using var read = System.Text.Json.JsonDocument.Parse(json);
            System.Text.Json.JsonElement root = read.RootElement;
            if (root.ValueKind != System.Text.Json.JsonValueKind.Object
                || !root.TryGetProperty("textures", out System.Text.Json.JsonElement slots)
                || slots.ValueKind != System.Text.Json.JsonValueKind.Object)
            {
                return textures;
            }

            root.TryGetProperty("ids", out System.Text.Json.JsonElement ids);
            foreach (System.Text.Json.JsonProperty slot in slots.EnumerateObject())
            {
                if (slot.Value.ValueKind != System.Text.Json.JsonValueKind.String || slot.Value.GetString() is not { Length: > 0 } written)
                {
                    continue;
                }

                AssetGuid id = ids.ValueKind == System.Text.Json.JsonValueKind.Object
                    && ids.TryGetProperty(slot.Name, out System.Text.Json.JsonElement named)
                    && named.ValueKind == System.Text.Json.JsonValueKind.String
                    ? AssetGuid.Parse(named.GetString())
                    : AssetGuid.None;
                textures.Add(database.Resolve(id, written) ?? written);
            }
        }
        catch (System.Text.Json.JsonException)
        {
            // Said where it is packed.
        }

        return textures;
    }

    /// <summary>
    /// The labels each imported model's meshes, materials and textures have, read from its import
    /// once a build, and each part a scene, a prefab or a material names that its model does not
    /// have.
    /// </summary>
    /// <remarks>
    /// A part is known by the names the model's file gives it, <c>Meshes/Frame</c>, so one
    /// renamed or taken away in the modeling program since is missing under the label it was named
    /// by: a game would draw nothing there, as its code refuses a key it lost.
    /// </remarks>
    private sealed class ModelParts(Dictionary<string, string> imported)
    {
        private readonly Dictionary<string, ModelDescription?> _read = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Each part named that its model does not have, with what names it, in the order found.</summary>
        public List<string> Missing { get; } = [];

        /// <summary>
        /// Notes <paramref name="path"/>, which <paramref name="referrer"/> names as a mesh, a material
        /// or an image, where it is a part of an imported model the model has none of by that label.
        /// </summary>
        public void Check(string referrer, string path, SceneAssetKind kind)
        {
            string model = AssetDatabase.Source(path);
            if (AssetDatabase.Label(path) is not { } label || !imported.TryGetValue(model, out string? artifact))
            {
                return;
            }

            if (!_read.TryGetValue(artifact, out ModelDescription? described))
            {
                described = Described(artifact);
                _read[artifact] = described;
            }

            bool has = described is null || kind switch
            {
                SceneAssetKind.Mesh => described.Meshes.Any(mesh => mesh.Primitives.Any(part => part.Label == label)),
                SceneAssetKind.Material => described.Materials.Any(material => material.Label == label),
                _ => described.Textures.Any(texture => texture.Label == label),
            };
            string said = $"{referrer} names {path}";
            if (!has && !Missing.Contains(said))
            {
                Missing.Add(said);
            }
        }

        /// <summary>What a model's import says of it; null for one that says nothing readable, whose import says why.</summary>
        private static ModelDescription? Described(string artifact)
        {
            try
            {
                return ModelDescription.Read(ModelImporter.DescriptionOf(artifact));
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException or AbyssException)
            {
                return null;
            }
        }
    }

    /// <summary>Told each piece a build reaches, on the build's thread, before it is packed: where a test stops a build in its middle.</summary>
    internal Action<string>? Stepping { get; set; }

    /// <summary>Notes the piece a build is on, and counts the one before it done; where the build was stopped, goes no further.</summary>
    /// <exception cref="OperationCanceledException">The build was stopped.</exception>
    private void Step(string piece)
    {
        Stepping?.Invoke(piece);
        if (Volatile.Read(ref _stop) == 1)
        {
            throw new OperationCanceledException(Stopped);
        }

        if (Volatile.Read(ref _current) is not null)
        {
            Interlocked.Increment(ref _done);
        }

        Volatile.Write(ref _current, piece);
    }

    /// <summary>Runs <paramref name="work"/> on the engine thread, and gives what it gave.</summary>
    private Task<T> OnEngine<T>(Func<World, T> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _engine.Post(world =>
        {
            try
            {
                done.SetResult(work(world));
            }
            catch (Exception failed)
            {
                done.SetException(failed);
            }
        });

        return done.Task;
    }

    private sealed record Image(string Path, AssetGuid Id, ImportSettings Settings, string? Artifact, string? Problem, string? Sheet)
    {
        /// <summary>The import of its own the platform takes, made as the build starts; null where it takes the editor's.</summary>
        public PlatformImport? Own { get; init; }
    }

    /// <summary>What an image is imported for on the platform the build is for, where that differs from the editor's import.</summary>
    /// <param name="Source">Its source, its whole path.</param>
    /// <param name="Target">What it is imported for there.</param>
    /// <param name="Packed">A packed texture's channels as they resolved as the build started, which it is made from; null for any other image.</param>
    private sealed record PlatformImport(string Source, ImportTarget Target, IReadOnlyList<PackedChannel>? Packed);

    /// <summary>
    /// A file an importer made images of: each image as an image file is held, named <c>file#label</c>
    /// and given an identity of its label's (<see cref="AssetGuid.OfPart"/>), and whether the file's own path names
    /// its first, the first thing the import made.
    /// </summary>
    private sealed record ImportedFile(string Path, AssetGuid Id, IReadOnlyList<Image> Images, bool OwnIsImage)
    {
        /// <summary>The sounds the importer made of it, in order.</summary>
        public IReadOnlyList<ImportedSoundPart> Sounds { get; init; } = [];

        /// <summary>The meshes and materials the importer made of it, in order.</summary>
        public IReadOnlyList<ImportedModelPart> ModelParts { get; init; } = [];
    }

    /// <summary>A sound an importer made of a file, as a pack holds it: named <c>file#label</c>, with an identity of its label's.</summary>
    /// <param name="Path">What it is named: <c>sfx/bank.sfx#Jump</c>.</param>
    /// <param name="Id">Its identity (<see cref="AssetGuid.OfPart"/>).</param>
    /// <param name="Artifact">Where the editor keeps it, as it is played.</param>
    /// <param name="Settings">How it is played.</param>
    /// <param name="Own">Whether it is the first thing the import made, which the file's own path stands for.</param>
    private sealed record ImportedSoundPart(string Path, AssetGuid Id, string Artifact, AudioSettings Settings, bool Own);

    /// <summary>What follows an image's path in the name of its slices' entry: <c>abyss_core::sprite::sheet::PACKED</c>.</summary>
    internal const string SheetSuffix = "#slices";

    private sealed record Model(string Path, AssetGuid Id, string? Artifact, string? Problem, IReadOnlyDictionary<string, string> Remapped, IReadOnlyList<(string Baker, string File)> Bakes)
    {
        /// <summary>Its source, its whole path, where the platform takes its textures imported for it, a phone's; null where it takes the editor's.</summary>
        public string? Source { get; init; }

        /// <summary>Where the platform's imports of its textures are, beside where a mesh would be; null where they are the editor's.</summary>
        public string? Textures { get; init; }

        /// <summary>The asset root it is under, its whole path, where an image its maps are packed from is found by its name.</summary>
        public string? Root { get; init; }

        /// <summary>The images the editor's import packed its maps from, by their paths under <see cref="Root"/>; null for none.</summary>
        public IReadOnlyList<CachedBeside>? Packed { get; init; }
    }

    /// <summary>A sound clip, and the import made of it where it is imported.</summary>
    /// <param name="Path">The clip, by its path under the asset root.</param>
    /// <param name="Id">Its identity.</param>
    /// <param name="Imports">Whether its settings ask for an import: Vorbis, ADPCM or PCM.</param>
    /// <param name="Artifact">The import, its whole path; null where there is none.</param>
    /// <param name="Problem">Why it could not be imported, the last time it was tried.</param>
    private sealed record Clip(string Path, AssetGuid Id, bool Imports, string? Artifact, string? Problem);

    /// <summary>A game's shader and the variants packed of it.</summary>
    /// <param name="Path">The shader, by its path in its <c>shaders</c> folder.</param>
    /// <param name="Id">Its identity.</param>
    /// <param name="Variants">Each variant: its switches, its compiled file, and the target it is compiled for as the pack is written.</param>
    private sealed record Shader(string Path, AssetGuid Id, List<CompiledFor> Variants);

    /// <summary>One variant of a shader in a pack: its switches, where it is compiled to, and the target it is compiled for as the pack is written, worked out rather than collected; none for one the editor collected and compiled.</summary>
    private sealed record CompiledFor(string Switches, string Artifact, ShaderTarget Target);

    /// <summary>A data asset as the build read it: its path, its identity, its kind and its bytes.</summary>
    private sealed record DataAssetFileRead(string Path, AssetGuid Id, DataAssetType Type, byte[] Bytes)
    {
        /// <summary>The file an importer made it of first, by its path and identity, whose own path stands for it; null for any other.</summary>
        public (string Path, AssetGuid Id)? Own { get; init; }
    }

    private enum AssetKind
    {
        Data,
        Image,
        Model,
        Material,
        Scene,
        Prefab,
        Audio,
        Controller,
        AnimationClip,
        StyleSheet,
        Font,

        /// <summary>A file a package's or the game's importer made images of, packed as the images.</summary>
        Imported,

        /// <summary>A localized asset, packed with the files it shows; see <see cref="LocalizedAsset"/>.</summary>
        Localized,

        /// <summary>A file of a package's own kind a reference names, packed as it is.</summary>
        File,

        /// <summary>A render texture's file, packed as it is: what the engine makes its picture by.</summary>
        RenderTexture,

        /// <summary>A video, in its pack as it is, which the platform's decoder reads from where it is there.</summary>
        Video,
    }

    /// <summary>What one pack is to hold: its group, its file's name, whether it is the main one, its files under the asset root and its shaders.</summary>
    private sealed record PackLayout(string Group, string File, bool Main, HashSet<string> Files, HashSet<string> Shaders)
    {
        /// <summary>The language an add-on group's pack is of, its strings and the file each of its localized assets shows in it; null for a group's own pack.</summary>
        public string? Language { get; init; }

        /// <summary>The language's strings of the group's string tables, and the tables; null for none.</summary>
        public GroupStrings? Strings { get; init; }
    }

    /// <summary>What every pack is to hold, the main one first, with what was read working it out.</summary>
    private sealed record Layout(
        List<PackLayout> Packs,
        Dictionary<string, string> Texts,
        Dictionary<string, string> Imported,
        IReadOnlyDictionary<string, IReadOnlyList<string>> Copied,
        IReadOnlyList<string> LeftOut)
    {
        public int Pieces => Packs.Concat(Languages).Sum(pack => pack.Files.Count + pack.Shaders.Count + 1) + 2;

        /// <summary>The files of a package's own kind a scene names, each packed as it is.</summary>
        public IReadOnlySet<string> Files { get; init; } = new HashSet<string>();

        /// <summary>Each add-on group's packs of a language, each an add-on of its own: its strings of it, and its localized assets with the file each shows in it.</summary>
        public List<PackLayout> Languages { get; init; } = [];
    }

    private sealed record Plan(
        AssetDatabase Database,
        List<Image> Images,
        List<Model> Models,
        List<(string Path, AssetGuid Id)> Materials,
        List<Shader> Shaders,
        List<(string Path, AssetGuid Id, bool Prefab)> Scenes,
        List<string> Skipped,
        BuildSettings? Settings,
        string? SettingsProblem,
        PlayerSettings? Player,
        AssetCatalog Catalog,
        IReadOnlyList<string> Refused)
    {
        public int Pieces => Images.Count + Models.Count + Materials.Count + Clips.Count + Controllers.Count + AnimationClips.Count + Shaders.Count + Scenes.Count + 1 + (Settings is null ? 0 : 1) + (Player is null ? 0 : 1) + (Mix is null ? 0 : 1) + (Sorting is null ? 0 : 1) + (Input is null ? 0 : 1) + StyleSheets.Count + Fonts.Count + RenderTextures.Count + Videos.Count + (Ui is null ? 0 : 1) + (Time is null ? 0 : 1) + (Downloads is null ? 0 : 1) + (Layers is null ? 0 : 1) + (Localization is null ? 0 : 1) + Strings.Count + Declared.Count + DataAssets.Count;

        /// <summary>Every animator controller, by its path and identity.</summary>
        public List<(string Path, AssetGuid Id)> Controllers { get; init; } = [];

        /// <summary>Which tab of each texture's Inspector says how it is imported where the game plays.</summary>
        public TexturePlatform Platform { get; init; }

        /// <summary>The platform's own imports, where it takes any: its cache, which the inspector shares.</summary>
        public PlatformTextures? Imports { get; init; }

        /// <summary>Every clip file, by its path and identity.</summary>
        public List<(string Path, AssetGuid Id)> AnimationClips { get; init; } = [];

        /// <summary>The game's mix, where it has a <c>settings/audio.json</c> that could be read; null otherwise.</summary>
        public AudioMix? Mix { get; init; }

        /// <summary>Why the game's mix could not be read, or null.</summary>
        public string? MixProblem { get; init; }

        /// <summary>The game's sorting layers, where it has a <c>settings/sorting.json</c> that could be read; null otherwise.</summary>
        public SortingLayers? Sorting { get; init; }

        /// <summary>Why the game's sorting layers could not be read, or null.</summary>
        public string? SortingProblem { get; init; }

        /// <summary>The game's input actions, where it has a <c>settings/input.json</c> that could be read; null otherwise.</summary>
        public InputActions? Input { get; init; }

        /// <summary>Why the game's input actions could not be read, or null.</summary>
        public string? InputProblem { get; init; }

        /// <summary>Every stylesheet, by its path and identity.</summary>
        public List<(string Path, AssetGuid Id)> StyleSheets { get; init; } = [];

        /// <summary>Every font, by its path and identity.</summary>
        public List<(string Path, AssetGuid Id)> Fonts { get; init; } = [];

        /// <summary>The font each file an importer made one of was made into, its whole path, by the file's path.</summary>
        public Dictionary<string, string> ImportedFonts { get; init; } = [];

        /// <summary>The files an importer made images of, and the images.</summary>
        public List<ImportedFile> ImportedFiles { get; init; } = [];

        /// <summary>Every render texture, by its path and identity.</summary>
        public List<(string Path, AssetGuid Id)> RenderTextures { get; init; } = [];

        /// <summary>Every video, by its path and identity.</summary>
        public List<(string Path, AssetGuid Id)> Videos { get; init; } = [];

        /// <summary>The game's interface's settings, where it has a <c>settings/ui.json</c> that could be read; null otherwise.</summary>
        public UiSettings? Ui { get; init; }

        /// <summary>Why the game's interface's settings could not be read, or null.</summary>
        public string? UiProblem { get; init; }

        /// <summary>The game's clock, where it has a <c>settings/time.json</c> that could be read; null otherwise.</summary>
        public TimeSettings? Time { get; init; }

        /// <summary>Why the game's clock could not be read, or null.</summary>
        public string? TimeProblem { get; init; }

        /// <summary>Where the game downloads its add-ons from, where it has a <c>settings/addons.json</c> that could be read; null otherwise.</summary>
        public AddOnSettings? Downloads { get; init; }

        /// <summary>Why the game's Add-ons settings could not be read, or null.</summary>
        public string? DownloadsProblem { get; init; }

        /// <summary>The game's layers' names, where it has a <c>settings/layers.json</c> that could be read; null otherwise.</summary>
        public LayerSettings? Layers { get; init; }

        /// <summary>Why the game's layers could not be read, or null.</summary>
        public string? LayersProblem { get; init; }

        /// <summary>The game's languages, where it has a <c>settings/localization.json</c> that could be read; null otherwise.</summary>
        public LocalizationSettings? Localization { get; init; }

        /// <summary>Why the game's languages could not be read, or null.</summary>
        public string? LocalizationProblem { get; init; }

        /// <summary>Each of the game's languages' strings of every table that ships, packed as the engine reads them; none where it is not localized.</summary>
        public List<(string Language, byte[] Strings)> Strings { get; init; } = [];

        /// <summary>The strings of each add-on group's tables, a language at a time: each its own add-on, as a player downloads only theirs.</summary>
        public List<GroupStrings> AddOnStrings { get; init; } = [];

        /// <summary>Why string tables could not be read, each said as the build goes.</summary>
        public List<string> StringsProblems { get; init; } = [];

        /// <summary>Every localized asset of the project, by its path and identity, its files named where they are now.</summary>
        public List<(string Path, AssetGuid Id, LocalizedAsset Asset)> Localized { get; init; } = [];

        /// <summary>What a localized asset cannot show, or one that cannot be read, each said as the build goes.</summary>
        public List<string> LocalizedProblems { get; init; } = [];

        /// <summary>The settings the game's and its packages' code declare, each by its file's path and as its file says, in the order of their paths.</summary>
        public List<(string Path, string Text)> Declared { get; init; } = [];

        /// <summary>Why the files of settings code declares could not be read, each said as the build goes.</summary>
        public List<string> DeclaredProblems { get; init; } = [];

        /// <summary>Every data asset of a kind the game's code declares, read: its path, identity, kind and bytes.</summary>
        public List<DataAssetFileRead> DataAssets { get; init; } = [];

        /// <summary>What could not be read of the data assets, each said as the build goes.</summary>
        public List<string> DataProblems { get; init; } = [];

        /// <summary>Every sound clip, by its path and identity, and its import.</summary>
        public List<Clip> Clips { get; init; } = [];

        /// <summary>Every group, <see cref="AssetAddress.DefaultGroup"/> first.</summary>
        public IReadOnlyList<string> Groups { get; init; } = [AssetAddress.DefaultGroup];

        /// <summary>The pack each group is built into.</summary>
        public IReadOnlyDictionary<string, string> PackNames { get; init; } = new Dictionary<string, string>();

        /// <summary>The group of each addressable file, its own or its folder's, by path.</summary>
        public IReadOnlyDictionary<string, string> Grouped { get; init; } = new Dictionary<string, string>();

        /// <summary>Why the game's groups could not be read, or null.</summary>
        public string? GroupsProblem { get; init; }

        /// <summary>The groups built into add-ons, each into the add-ons' folder.</summary>
        public IReadOnlySet<string> AddOns { get; init; } = new HashSet<string>();

        /// <summary>The game's identity, which every pack is stamped with.</summary>
        public AssetGuid Game { get; init; }
    }
}
