using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The Project panel's Create menu: new folders, scripts, shaders, scenes, materials and the rest
/// made from their templates in the open folder, prefabs and variants, data assets, web scripts and
/// crates, each with why it cannot be made where it cannot.
/// </summary>
public sealed class ProjectMaking
{
    private readonly ProjectViewModel _project;

    internal ProjectMaking(ProjectViewModel project) => _project = project;

    /// <summary>Why no script can be made in the open folder, or null where one can.</summary>
    /// <remarks>
    /// Only in a game's <c>scripts</c>: its C# is kept apart from what the engine loads, and a
    /// script is not moved from one to the other either (<see cref="ProjectViewModel.CanMove(ProjectItemViewModel, FolderViewModel)"/>).
    /// </remarks>
    public string? WhyNoScript => _project.Scripts is not { } scripts || _project.Home.Length == 0
        ? "No game is open, and a script is made in a game's scripts"
        : !_project.TakesScripts(_project.Open)
            ? $"A script is made in the {scripts.Folder} folder, beside the assets"
            : null;

    /// <summary>Why no shader can be made in the open folder, or null where one can.</summary>
    /// <remarks>Only in a game's <c>shaders</c>, which is the folder the engine reads shaders from.</remarks>
    public string? WhyNoShader => _project.ShadersFolder is not { } shaders || _project.Home.Length == 0
        ? "No game is open, and a shader is made in a game's shaders"
        : !_project.TakesShaders(_project.Open)
            ? $"A shader is made in the {shaders} folder, beside the assets"
            : null;

    /// <summary>Why no script of the page can be made, or null where one can.</summary>
    /// <remarks>
    /// The game's, in its <c>web</c> folder, or the package's shown, in the package's, which a web
    /// build puts in a folder of the package's id: each made with its folder where it is not there.
    /// </remarks>
    public string? WhyNoWebScript => _project.Home.Length == 0 || !_project.Beside.Contains(ProjectViewModel.WebFolder)
        ? "No game is open, and a script of its page is made in its web folder"
        : null;

    /// <summary>The <c>web</c> folder of what is shown, the game or the package, as the panel names it.</summary>
    private string WebFolderShown => _project.ShownBase.Length == 0 ? ProjectViewModel.WebFolder : $"{_project.ShownBase}/{ProjectViewModel.WebFolder}";

    /// <summary>
    /// Makes a script of the page, as the Create menu's Web Script does: in the folder of the
    /// <c>web</c> of what is shown, the game or the package, that is open, or in that <c>web</c>
    /// itself, made where it is not there, which is then opened; then picks it and starts typing its
    /// name, the name of the class whose <c>[JSImport]</c> methods call it (see
    /// <see cref="WebScriptTemplate"/>).
    /// </summary>
    /// <returns>What happened, or null where none can be made; see <see cref="WhyNoWebScript"/>.</returns>
    public FileChange? NewWebScript()
    {
        if (WhyNoWebScript is not null)
        {
            return null;
        }

        _project.Search = string.Empty;

        string folder = ProjectViewModel.BaseOf(_project.Open.Path) == _project.ShownBase && ProjectViewModel.KindOf(_project.Open.Path).Equals(ProjectViewModel.WebFolder, StringComparison.OrdinalIgnoreCase) ? _project.Open.Path : WebFolderShown;
        string made = string.Empty;
        string? why;
        try
        {
            Directory.CreateDirectory(_project.OnDisk(folder));
            why = AssetFiles.MakeFile(_project.Home, folder, AssetFiles.NewWebScriptName, ".js", WebScriptTemplate.Text, out made);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            why = error.Message;
        }

        string said = why is null
            ? $"made the script of the page {ProjectViewModel.Where(made)}"
            : $"no script of the page was made in {ProjectViewModel.Where(folder)}: {why}";

        FileChange change = _project.Finish(new FileChange(FileChangeKind.Made, folder, made, said, why is null), null);
        if (change.Done)
        {
            if (!_project.IsLocked && FolderWithPath(_project.Tree, folder) is { } shown && !ReferenceEquals(shown, _project.Open))
            {
                _project.Browse(shown);
            }

            if (_project.At(made) is { } file)
            {
                _project.Pick([file], made);
                _project.BeginRename(_project.Picked);
            }
        }

        return change;
    }

    /// <summary>The <c>rust</c> folder of what is shown, the game or the package, as the panel names it.</summary>
    private string CrateFolder => _project.ShownBase.Length == 0 ? PackagePath.Rust : $"{_project.ShownBase}/{PackagePath.Rust}";

    /// <summary>Why no crate can be made for what is shown, the game or the package picked above the tree, or null where one can.</summary>
    /// <remarks>A game's Rust, and a package's, is one crate in its <c>rust</c> folder, which the build links into the game's library.</remarks>
    public string? WhyNoCrate => _project.Home.Length == 0 || !_project.Beside.Contains(PackagePath.Rust)
        ? "No game is open, and a crate is made in a game's rust folder or a package's"
        : File.Exists(_project.OnDisk($"{CrateFolder}/Cargo.toml"))
            ? $"{_project.ShowingName} has a crate already, in {CrateFolder}"
            : null;

    /// <summary>
    /// Makes the crate of what is shown, the game or the package picked above the tree, as the
    /// Create menu's Rust Crate does: its manifest and a library with one plugin, named after it
    /// (see <see cref="RustCrateTemplate"/>); and picks its library, which then opens in the code
    /// editor as any Rust does. The build links it into the game's library at once.
    /// </summary>
    /// <returns>What happened, or null where no crate can be made; see <see cref="WhyNoCrate"/>.</returns>
    public FileChange? NewCrate()
    {
        if (WhyNoCrate is not null)
        {
            return null;
        }

        _project.Search = string.Empty;

        string folder = CrateFolder;
        string crate = RustCrateTemplate.NameFor(_project.Showing ?? Path.GetFileName(_project.Home));
        string manifest = $"{folder}/Cargo.toml";
        string library = $"{folder}/src/lib.rs";
        string? why = null;
        try
        {
            // The library first: one there already stops it with nothing written, the manifest after
            // it being what makes the folder a crate.
            Directory.CreateDirectory(_project.OnDisk($"{folder}/src"));
            foreach ((string path, string text) in (ReadOnlySpan<(string, string)>)[(library, RustCrateTemplate.Library(crate)), (manifest, RustCrateTemplate.Manifest(crate))])
            {
                using var file = new FileStream(_project.OnDisk(path), FileMode.CreateNew, FileAccess.Write);
                using var writer = new StreamWriter(file);
                writer.Write(text);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            why = File.Exists(_project.OnDisk(library)) ? $"{library} is there already" : error.Message;
        }

        string said = why is null
            ? $"made the crate {crate} in {ProjectViewModel.Where(folder)}"
            : $"no crate was made in {ProjectViewModel.Where(folder)}: {why}";

        return _project.Finish(new FileChange(FileChangeKind.Made, folder, library, said, why is null), why is null ? library : null);
    }

    /// <summary>Why no material can be made in the open folder, or null where one can.</summary>
    /// <remarks>Only under the assets, which is where the engine loads a material from.</remarks>
    public string? WhyNoMaterial => WhyNotInAssets("a material");

    /// <summary>Why no noise texture can be made in the open folder, or null where one can: as for a material, in the assets.</summary>
    public string? WhyNoNoise => WhyNotInAssets("a noise texture");

    /// <summary>Why no packed texture can be made in the open folder, or null where one can: as for a material, in the assets.</summary>
    public string? WhyNoPackedTexture => WhyNotInAssets("a packed texture");

    /// <summary>
    /// Why <paramref name="images"/> cannot be packed into a packed texture in the open folder, or null
    /// where they can: one to four images a channel may read, in the assets.
    /// </summary>
    /// <param name="images">What is picked, by path under the asset root.</param>
    public string? WhyNotPacked(IReadOnlyList<string> images)
    {
        ArgumentNullException.ThrowIfNull(images);
        return images.Count is < 1 or > 4 ? "A packed texture has four channels: pick one to four images"
            : images.FirstOrDefault(image => !PackedTextureFile.Readable(image, _project.Database)) is { } odd
                ? $"{System.IO.Path.GetFileName(odd)} can't be packed: a channel reads a flat image, not a noise texture, a packed texture or a cubemap"
            : WhyNoPackedTexture;
    }

    /// <summary>Why no animator controller can be made in the open folder, or null where one can.</summary>
    /// <remarks>Only under the assets, which is where an Animator's controller is read from.</remarks>
    public string? WhyNoController => WhyNotInAssets("an animator controller");

    /// <summary>Why no render texture can be made in the open folder, or null where one can.</summary>
    /// <remarks>Only under the assets, which is where a camera's Target Texture and a material read one from.</remarks>
    public string? WhyNoRenderTexture => WhyNotInAssets("a render texture");

    /// <summary>Why no UI document can be made in the open folder, or null where one can.</summary>
    /// <remarks>Only under the assets, which is where a UI Document's document is read from.</remarks>
    public string? WhyNoUiDocument => WhyNotInAssets("a UI document");

    /// <summary>Why no string table can be made in the open folder, or null where one can.</summary>
    /// <remarks>Only under the assets, which is where a game's strings are read from.</remarks>
    public string? WhyNoStringTable => WhyNotInAssets("a string table");

    /// <summary>Why no stylesheet can be made in the open folder, or null where one can.</summary>
    /// <remarks>Only under the assets, which is where a document's stylesheets are read from.</remarks>
    public string? WhyNoStyleSheet => WhyNotInAssets("a stylesheet");

    /// <summary>Why no clip file can be made in the open folder, or null where one can.</summary>
    /// <remarks>Only under the assets, which is where a clip is read from.</remarks>
    public string? WhyNoAnimationClip => WhyNotInAssets("an animation clip");

    /// <summary>Why no scene can be made in the open folder, or null where one can.</summary>
    /// <remarks>Only under the assets, which is where a scene is opened and built from.</remarks>
    public string? WhyNoScene => WhyNotInAssets("a scene");

    /// <summary>Why <paramref name="what"/> cannot be made in the open folder, or null where it can: only under the assets of an open project.</summary>
    private string? WhyNotInAssets(string what) => _project.Home.Length == 0
        ? $"No project is open, and {what} is made in its assets"
        : !_project.TakesMaterials(_project.Open)
            ? $"{char.ToUpperInvariant(what[0])}{what[1..]} is made in the {_project.AssetsName} folder"
            : null;

    /// <summary>
    /// Makes a prefab in <paramref name="into"/> holding <paramref name="text"/>, called
    /// <paramref name="name"/> - numbered where that is taken - and picks it: what an entity dragged
    /// from the hierarchy onto a folder makes.
    /// </summary>
    /// <returns>
    /// What happened, said as every change is, and the prefab under the asset root where it was made;
    /// null where no prefab is made in that folder, see <see cref="ProjectViewModel.TakesPrefabs"/>.
    /// </returns>
    public (FileChange Change, string? Prefab)? NewPrefab(FolderViewModel into, string name, string text)
    {
        ArgumentNullException.ThrowIfNull(into);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(text);
        if (!_project.TakesPrefabs(into))
        {
            return null;
        }

        string? why = AssetFiles.MakeFile(_project.Home, into.Path, name, Abyss.Core.Scenes.SceneFile.PrefabExtension, text, out string made);
        string said = why is null
            ? $"made the prefab {ProjectViewModel.Where(made)}"
            : $"no prefab was made in {ProjectViewModel.Where(into.Path)}: {why}";

        FileChange change = _project.Finish(new FileChange(FileChangeKind.Made, into.Path, made, said, why is null), made);
        return (change, change.Done ? _project.AssetPathOf(made) : null);
    }

    /// <summary>
    /// Why no variant of <paramref name="entry"/> can be made beside it, or null where one can: it is a
    /// prefab or a model, with an identity to be named by, in a folder under the assets.
    /// </summary>
    public string? WhyNoVariant(AssetEntryViewModel entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return !entry.Instanceable || entry.AssetPath is not { } path ? $"{entry.Name} is not a prefab or a model, which a variant is made of"
            : !_project.Database.IdOf(path).Known ? $"{entry.Name} has no identity yet for a variant to name it by"
            : _project.FolderAt(entry.Folder) is not { } folder || !_project.TakesPrefabs(folder) ? "A prefab is made in a folder under the assets"
            : null;
    }

    /// <summary>
    /// Makes a variant of the prefab or model <paramref name="entry"/> beside it, picks it, and starts
    /// typing its name: <c>Chest Variant.prefab</c>, an instance of it that changes nothing yet, which
    /// follows it from then on.
    /// </summary>
    /// <returns>What happened, or null where no variant of it can be made; see <see cref="WhyNoVariant"/>.</returns>
    public FileChange? NewVariant(AssetEntryViewModel entry)
    {
        if (WhyNoVariant(entry) is not null)
        {
            return null;
        }

        _project.Search = string.Empty;
        string basis = entry.AssetPath!;
        string? why = AssetFiles.MakeFile(
            _project.Home,
            entry.Folder,
            $"{Path.GetFileNameWithoutExtension(entry.Name)} Variant",
            Abyss.Core.Scenes.SceneFile.PrefabExtension,
            Abyss.Core.Scenes.SceneJson.ToJson(Abyss.Core.Scenes.PrefabMaking.NewVariant(_project.Database.IdOf(basis), basis)),
            out string made);
        string said = why is null
            ? $"made the prefab variant {ProjectViewModel.Where(made)}, of {entry.Name}"
            : $"no variant of {entry.Name} was made in {ProjectViewModel.Where(entry.Folder)}: {why}";

        FileChange change = _project.Finish(new FileChange(FileChangeKind.Made, entry.Folder, made, said, why is null), made);
        if (change.Done)
        {
            _project.BeginRename(_project.Picked);
        }

        return change;
    }

    /// <summary>Why no data asset can be made in the open folder, or null where one can.</summary>
    /// <remarks>Only under the assets, which is where a game reads one from.</remarks>
    public string? WhyNoDataAsset => WhyNotInAssets("a data asset");

    /// <summary>
    /// Makes a data asset of <paramref name="type"/> in the open folder, what one starts as, called
    /// after its kind - <c>NewPhysicsMaterial2D</c> - numbered where that is taken, and renames it at
    /// once, as Create's other files are.
    /// </summary>
    public FileChange? NewDataAsset(DataAssetType type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (WhyNoDataAsset is not null)
        {
            return null;
        }

        _project.Search = string.Empty;
        string named = "New" + new string([.. type.Title.Where(char.IsLetterOrDigit)]);
        string? why = AssetFiles.MakeFile(_project.Home, _project.Open.Path, named, DataAssetFile.Extension, DataAssetFile.New(type), out string made);
        string said = why is null
            ? $"made the {type.Title} {ProjectViewModel.Where(made)}"
            : $"no {type.Title} was made in {ProjectViewModel.Where(_project.Open.Path)}: {why}";

        FileChange change = _project.Finish(new FileChange(FileChangeKind.Made, _project.Open.Path, made, said, why is null), made);
        if (change.Done)
        {
            _project.BeginRename(_project.Picked);
        }

        return change;
    }

    /// <summary>
    /// Makes a folder in the open folder, picks it, and starts typing its name, as the + button's
    /// Folder does.
    /// </summary>
    /// <returns>What happened, or null with no project to make one in.</returns>
    /// <remarks>
    /// Made with a name, <see cref="AssetFiles.NewFolderName"/>, and numbered as a copy is, so it
    /// is there to see while it is named; a search ends, so it is where it can be.
    /// </remarks>
    public FileChange? NewFolder()
    {
        if (_project.Home.Length == 0)
        {
            return null;
        }

        _project.Search = string.Empty;

        string? why = AssetFiles.MakeFolder(_project.Home, _project.Open.Path, out string made);
        string said = why is null
            ? $"made the folder {ProjectViewModel.Where(made)}"
            : $"no folder was made in {ProjectViewModel.Where(_project.Open.Path)}: {why}";

        FileChange change = _project.Finish(new FileChange(FileChangeKind.Made, _project.Open.Path, made, said, why is null), made);
        if (change.Done)
        {
            _project.BeginRename(_project.Picked);
        }

        return change;
    }

    /// <summary>
    /// Makes a script in the open folder, picks it, and starts typing its name, as the + button's
    /// C# Script does: a C# file holding what <see cref="ScriptTemplate.Text"/> writes, named as the file is.
    /// </summary>
    /// <returns>What happened, or null where no script can be made; see <see cref="WhyNoScript"/>.</returns>
    /// <remarks>
    /// Made with a name, <see cref="AssetFiles.NewScriptName"/>, as a folder is, so it is there to
    /// see while it is named. The name typed renames the file, and a file renamed renames the
    /// component it is named after, in the game's code and its scenes, which is the editor's to do.
    /// </remarks>
    public FileChange? NewScript() => _project.Scripts is not { } scripts ? null : MakeInOpen(WhyNoScript, "script", () =>
    {
        string space = _project.NamespaceOf(_project.Open.Path);
        string? why = AssetFiles.MakeScript(_project.Home, _project.Open.Path, _project.ScriptsFolderOf(_project.Open.Path), name => scripts.Text(space, name), out string made);
        return (why, made);
    });

    /// <summary>
    /// Makes a shader in the open folder, picks it, and starts typing its name, as the Create menu's
    /// Shader > Lit, Unlit, UI, Text and Sprite do.
    /// </summary>
    /// <param name="template">
    /// Lit by the scene's lights as Bevy's own surfaces are, from <see cref="ShaderTemplates.Lit"/>; its
    /// color as it is, from <see cref="ShaderTemplates.Unlit"/>; a UI element's, from
    /// <see cref="ShaderTemplates.Ui"/>; a UI text's letters', from <see cref="ShaderTemplates.Text"/>;
    /// or a sprite's, from <see cref="ShaderTemplates.Sprite"/>.
    /// </param>
    /// <returns>What happened, or null where no shader can be made; see <see cref="WhyNoShader"/>.</returns>
    public FileChange? NewShader(ShaderTemplate template) => MakeInOpen(WhyNoShader, "shader", () => Write(
        template switch
        {
            ShaderTemplate.Lit => AssetFiles.NewLitShaderName,
            ShaderTemplate.Ui => AssetFiles.NewUiShaderName,
            ShaderTemplate.Sprite => AssetFiles.NewSpriteShaderName,
            ShaderTemplate.Text => AssetFiles.NewTextShaderName,
            _ => AssetFiles.NewUnlitShaderName,
        },
        ShaderFiles.Extension,
        template switch
        {
            ShaderTemplate.Lit => ShaderTemplates.Lit,
            ShaderTemplate.Ui => ShaderTemplates.Ui,
            ShaderTemplate.Sprite => ShaderTemplates.Sprite,
            ShaderTemplate.Text => ShaderTemplates.Text,
            _ => ShaderTemplates.Unlit,
        }));

    /// <summary>
    /// Makes a scene in the open folder, picks it, and starts typing its name, as the Create menu's
    /// Scene does: a Main Camera and a Directional Light; see <see cref="NewEntity.NewScene"/>.
    /// </summary>
    /// <returns>What happened, or null where no scene can be made; see <see cref="WhyNoScene"/>.</returns>
    /// <remarks>It is made, not opened: the scene that is open stays open, as a material made stays where it is.</remarks>
    public FileChange? NewScene() => MakeInOpen(WhyNoScene, "scene", () =>
        Write(AssetFiles.NewSceneName, Abyss.Core.Scenes.SceneFile.SceneExtension, Abyss.Core.Scenes.SceneJson.ToJson(NewEntity.NewScene())));

    /// <summary>
    /// Makes a material in the open folder, picks it, and starts typing its name, as the Create
    /// menu's Material does: Bevy's own surface, white, until its shader and values are chosen in
    /// the inspector.
    /// </summary>
    /// <returns>What happened, or null where no material can be made; see <see cref="WhyNoMaterial"/>.</returns>
    public FileChange? NewMaterial() => MakeInOpen(WhyNoMaterial, "material", () =>
        Write(AssetFiles.NewMaterialName, Abyss.Core.MaterialFiles.Extension, Abyss.Core.MaterialFiles.New));

    /// <summary>
    /// Makes a noise texture in the open folder, picks it, and starts typing its name, as the Create
    /// menu's Noise Texture does: Perlin fBm, 256 texels square, imported as one channel, which its
    /// texels are; its Texture Shape makes it 3D.
    /// </summary>
    /// <returns>What happened, or null where none can be made; see <see cref="WhyNoNoise"/>.</returns>
    public FileChange? NewNoise() => MakeInOpen(WhyNoNoise, "noise texture", () =>
    {
        (string? why, string made) = Write(AssetFiles.NewNoiseName, NoiseFile.Extension, NoiseFile.New);

        // One channel before the project reads it again, which imports it.
        if (why is null && _project.AssetPathOf(made) is { } asset)
        {
            _project.Database.Refresh();
            _project.Database.Set(asset, _project.Database.SettingsOf(asset) with { TextureType = ImportTextureType.SingleChannel });
        }

        return (why, made);
    });

    /// <summary>
    /// Makes a packed texture in the open folder, picks it, and starts typing its name, as the Create
    /// menu's Packed Texture does: a metallic-roughness texture of ones, which a material's numbers then
    /// say alone, imported as numbers.
    /// </summary>
    /// <returns>What happened, or null where none can be made; see <see cref="WhyNoPackedTexture"/>.</returns>
    public FileChange? NewPackedTexture() => MakeInOpen(WhyNoPackedTexture, "packed texture", () =>
        AsNumbers(Write(AssetFiles.NewPackedTextureName, PackedTextureFile.Extension, PackedTextureFile.New)));

    /// <summary>
    /// Makes a packed texture of <paramref name="images"/> in the open folder, each in the channel its
    /// name says it is for (see <see cref="PackedTextureFile.Guessed"/>), named after them, picks it, and
    /// starts typing its name, as a picked image's Pack Textures does.
    /// </summary>
    /// <param name="images">What is picked, by path under the asset root.</param>
    /// <returns>What happened, or null where they cannot be packed; see <see cref="WhyNotPacked"/>.</returns>
    public FileChange? PackTextures(IReadOnlyList<string> images)
    {
        ArgumentNullException.ThrowIfNull(images);

        AssetDatabase database = _project.Database;
        PackedTextureFile packed = PackedTextureFile.Guessed([.. images.Select(image => (image, database.IdOf(image)))]);
        string name = PackedTextureFile.NameOf([.. images.Select(System.IO.Path.GetFileNameWithoutExtension).OfType<string>()], packed.Layout)
            ?? AssetFiles.NewPackedTextureName;
        return MakeInOpen(WhyNotPacked(images), "packed texture", () => AsNumbers(Write(name, PackedTextureFile.Extension, packed.ToJson())));
    }

    /// <summary>Has a texture just written be imported as numbers, before the project reads it again, which imports it.</summary>
    private (string? Why, string Made) AsNumbers((string? Why, string Made) written)
    {
        if (written.Why is null && _project.AssetPathOf(written.Made) is { } asset)
        {
            _project.Database.Refresh();
            _project.Database.Set(asset, _project.Database.SettingsOf(asset) with { Color = ImportColor.Linear });
        }

        return written;
    }

    /// <summary>
    /// Makes an animator controller in the open folder, picks it, and starts typing its name, as the
    /// Create menu's Animator Controller does: one layer, Base, with no states yet.
    /// </summary>
    /// <returns>What happened, or null where none can be made; see <see cref="WhyNoController"/>.</returns>
    public FileChange? NewController() => MakeInOpen(WhyNoController, "animator controller", () =>
        Write(AssetFiles.NewControllerName, ControllerFiles.Extension, ControllerFiles.New));

    /// <summary>
    /// Makes a render texture in the open folder, 512 by 512 pixels, picks it, and starts typing its
    /// name, as the Create menu's Render Texture does.
    /// </summary>
    /// <returns>What happened, or null where none can be made; see <see cref="WhyNoRenderTexture"/>.</returns>
    public FileChange? NewRenderTexture() => MakeInOpen(WhyNoRenderTexture, "render texture", () =>
        Write(AssetFiles.NewRenderTextureName, RenderTextureFile.Extension, new RenderTextureFile().ToJson()));

    /// <summary>
    /// Makes a stylesheet in the open folder, picks it, and starts typing its name, as the Create
    /// menu's Style Sheet does: a rule for each kind of thing a sheet says, to change.
    /// </summary>
    /// <returns>What happened, or null where none can be made; see <see cref="WhyNoStyleSheet"/>.</returns>
    public FileChange? NewStyleSheet() => MakeInOpen(WhyNoStyleSheet, "stylesheet", () =>
        Write(AssetFiles.NewStyleSheetName, StyleSheetFiles.Extension, StyleSheetFiles.New()));

    /// <summary>
    /// Makes a localized asset beside the image, the sound or the font <paramref name="entry"/> is,
    /// named as it is, with it as its default and no language's file yet, and picks it: what its menu's
    /// Create Localized Asset does.
    /// </summary>
    /// <returns>What happened, or null for a file that is no image, sound or font under the assets.</returns>
    public FileChange? NewLocalizedAsset(AssetEntryViewModel entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (_project.Home.Length == 0 || entry.AssetPath is not { } source || ProjectViewModel.PackageOf(entry.Path) is not null || LocalizedAsset.KindOf(source) is null || LocalizedAsset.Is(source))
        {
            return null;
        }

        _project.Search = string.Empty;
        var asset = new LocalizedAsset(new LocalizedFile(source, _project.Database.IdOf(source)));
        string? why = AssetFiles.MakeFile(_project.Home, entry.Folder, System.IO.Path.GetFileNameWithoutExtension(entry.Path), LocalizedAsset.Extension, asset.ToJson(), out string made);
        string said = why is null
            ? $"made the localized asset {ProjectViewModel.Where(made)}, showing {entry.Name} in every language until one is given its own"
            : $"no localized asset was made beside {entry.Name}: {why}";

        return _project.Finish(new FileChange(FileChangeKind.Made, entry.Folder, made, said, why is null), made);
    }

    /// <summary>
    /// Makes a string table in the open folder, picks it, and starts typing its name, as the Create
    /// menu's String Table does: no entries yet, to add in the Localization window.
    /// </summary>
    /// <returns>What happened, or null where none can be made; see <see cref="WhyNoStringTable"/>.</returns>
    public FileChange? NewStringTable() => MakeInOpen(WhyNoStringTable, "string table", () =>
        Write(AssetFiles.NewStringTableName, StringTable.Extension, StringTable.New()));

    /// <summary>
    /// Makes a UI document in the open folder, picks it, and starts typing its name, as the Create
    /// menu's UI Document does: a screen-filling column holding a title and a Play button, its class
    /// named for the file, and renamed with it as its name is typed; and a stylesheet of its name
    /// beside it holding its look, which goes with it as it is renamed.
    /// </summary>
    /// <returns>What happened, or null where none can be made; see <see cref="WhyNoUiDocument"/>.</returns>
    public FileChange? NewUiDocument() => MakeInOpen(WhyNoUiDocument, "UI document", () =>
    {
        (string? why, string made) = Write(
            AssetFiles.NewUiDocumentName,
            UiDocumentFiles.Extension,
            UiDocumentFiles.New(AssetFiles.NewUiDocumentName + UiDocumentFiles.Extension));

        // Numbered where the folder has one of that name already, and its class with it; and its
        // look in a sheet of its name beside it, which it names.
        if (why is null)
        {
            _project.Reclass(made, _ => UiDocumentFiles.ClassFor(made));
            _project.Restyle(made);
        }

        return (why, made);
    });

    /// <summary>
    /// Makes a clip file in the open folder, picks it, and starts typing its name, as the Create
    /// menu's Animation Clip does: nothing on it yet, twelve samples a second, looping.
    /// </summary>
    /// <returns>What happened, or null where none can be made; see <see cref="WhyNoAnimationClip"/>.</returns>
    public FileChange? NewAnimationClip() => MakeInOpen(WhyNoAnimationClip, "animation clip", () =>
        Write(AssetFiles.NewAnimationClipName, AnimationClipFiles.Extension, AnimationClipFiles.New));

    /// <summary>
    /// Makes a file in the open folder, picks it and starts typing its name, as the Create menu's items do;
    /// null where <paramref name="whyNot"/> says none can be made there.
    /// </summary>
    /// <param name="whyNot">Why none can be made in the open folder, or null.</param>
    /// <param name="what">What it is, as the log says it: "material".</param>
    /// <param name="make">Writes it: why it could not be, or null, and where it was made.</param>
    private FileChange? MakeInOpen(string? whyNot, string what, Func<(string? Why, string Made)> make)
    {
        if (whyNot is not null)
        {
            return null;
        }

        _project.Search = string.Empty;
        (string? why, string made) = make();
        string said = why is null
            ? $"made the {what} {ProjectViewModel.Where(made)}"
            : $"no {what} was made in {ProjectViewModel.Where(_project.Open.Path)}: {why}";

        FileChange change = _project.Finish(new FileChange(FileChangeKind.Made, _project.Open.Path, made, said, why is null), made);
        if (change.Done)
        {
            _project.BeginRename(_project.Picked);
        }

        return change;
    }

    /// <summary>Writes <paramref name="text"/> to a file in the open folder named <paramref name="name"/>, numbered where that is taken.</summary>
    private (string? Why, string Made) Write(string name, string extension, string text)
    {
        string? why = AssetFiles.MakeFile(_project.Home, _project.Open.Path, name, extension, text, out string made);
        return (why, made);
    }

    /// <summary>The folder under <paramref name="folder"/> whose path is <paramref name="path"/>, a package's shown among them; null where there is none.</summary>
    private static FolderViewModel? FolderWithPath(FolderViewModel folder, string path)
    {
        foreach (FolderViewModel inner in folder.Folders)
        {
            if (inner.Path.Equals(path, StringComparison.OrdinalIgnoreCase))
            {
                return inner;
            }

            if (path.StartsWith(inner.Path + "/", StringComparison.OrdinalIgnoreCase) && FolderWithPath(inner, path) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
