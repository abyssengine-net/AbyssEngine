using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A material as a file of its own in the editor: made in the assets, picked and shown as the
/// material the world has, its shader picked and its values and images edited - each saved to the
/// file and undone - and given to entities.
/// </summary>
public sealed class MaterialFileEditingTests : IDisposable
{
    private const string Glow =
        """
        import bevy_pbr::render::forward_io::VertexOutput;

        struct Params {
            @hdr_color glow_color: vec4<f32>,
            @default(2) @range(0.0, 10.0) speed: f32,
            steps: i32,
        }

        @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;
        @group(constants::MATERIAL_BIND_GROUP) @binding(1) var noise: texture_2d<f32>;
        @group(constants::MATERIAL_BIND_GROUP) @binding(2) var noise_sampler: sampler;

        @fragment
        fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
            return params.glow_color;
        }
        """;

    private const string Fill =
        """
        import bevy_ui_render::ui_vertex_output::UiVertexOutput;

        struct Params {
            @default(1) fill: f32,
        }

        @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;

        @fragment
        fn fragment(in: UiVertexOutput) -> @location(0) vec4<f32> {
            return vec4<f32>(params.fill);
        }
        """;

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-material-editing-{Guid.NewGuid():N}");

    public MaterialFileEditingTests()
    {
        Make("Game.csproj", "<Project />");
        Make("assets/materials/Red.mat", """{ "abyssMaterial": 1, "values": { "base_color": [1, 0, 0, 1], "metallic": 0.25, "steps": -2 } }""");
        Make("assets/textures/stone.png", "not really");
        Make("scripts/Wobble.cs", "struct Wobble { }");
        Make("shaders/glow.wgsl", Glow);
    }

    private string Assets => Path.Combine(_game, "assets");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private void Make(string path, string text)
    {
        string full = In(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    private string In(string path) => Path.Combine(_game, path.Replace('/', Path.DirectorySeparatorChar));

    private string Red => File.ReadAllText(In("assets/materials/Red.mat"));

    private World Project() => World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });

    /// <summary>An editor on the game's world, its project browser on the game's folders.</summary>
    private EditorViewModel Editor(World world)
    {
        var editor = new EditorViewModel(new Immediately(world));
        editor.Saver.Root = Assets;
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts", "shaders"]);
        editor.Project.ShadersFolder = "shaders";
        Shown(editor);
        return editor;
    }

    private static void Shown(EditorViewModel editor)
    {
        editor.Refresh();
        editor.Show();
    }

    /// <summary>Picks a file in the project browser and shows the capture that reads it.</summary>
    private static MaterialFileViewModel Picked(EditorViewModel editor, string path)
    {
        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt(path[..path.LastIndexOf('/')])!);
        project.Picked = project.Entries.Single(entry => entry.Path == path);
        Shown(editor);
        return Assert.IsType<MaterialFileViewModel>(editor.Inspector.File);
    }

    /// <summary>An entity drawn with a material, given it as a system's buffer gives it.</summary>
    private static ulong DrawnWith(World world, MaterialId material)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong entity = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1).Entities[0];
        world.Apply(commands);
        commands.SetMesh(entity, world.MeshByName("Cube")!.Value, material);
        world.Apply(commands);
        return entity;
    }

    /// <summary>
    /// A material file is a file of its own kind: loaded, never instanced; the project lists every
    /// one under the assets, and every shader a material can run.
    /// </summary>
    [Fact]
    public void AMaterialFileIsAFileOfItsOwnKind()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world);
        AssetEntryViewModel red = editor.Project.Entries.Single(entry => entry.Path == "assets/materials/Red.mat");

        Assert.Equal(AssetFlavor.Material, red.Flavor);
        Assert.True(red.IsMaterial);
        Assert.True(red.Loadable);
        Assert.False(red.Instanceable);
        Assert.True(red.Usable);
        Assert.False(red.HasAction);
        Assert.Equal(["Material"], red.Kinds);
        Assert.Equal("a material: what it runs is in the inspector, and dropped on an object it draws it", red.Report);

        Assert.Equal(["materials/Red.mat"], editor.Project.Materials);
        Assert.Equal(["glow.wgsl"], editor.Project.Shaders);
    }

    /// <summary>
    /// A material is made anywhere under the assets, white, picked and with its name being typed;
    /// nowhere else, and not with no project.
    /// </summary>
    [Fact]
    public void AMaterialIsMadeUnderTheAssets()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world);
        ProjectViewModel project = editor.Project;

        project.OpenFolder(project.FolderAt("shaders")!);
        Assert.Equal("A material is made in the assets folder", project.Making.WhyNoMaterial);
        Assert.Null(project.Making.NewMaterial());

        project.OpenFolder(project.FolderAt("assets/materials")!);
        Assert.Null(project.Making.WhyNoMaterial);
        FileChange made = project.Making.NewMaterial()!;

        Assert.True(made.Done);
        Assert.Equal("made the material assets/materials/NewMaterial.mat", made.Said);
        Assert.Equal(MaterialFiles.New, File.ReadAllText(In("assets/materials/NewMaterial.mat")));
        Assert.Same(project.Picked, project.Renaming);
        project.EndRename(false);
        Assert.Equal("assets/materials/NewMaterial1.mat", project.Making.NewMaterial()!.To);

        Assert.Equal("No project is open, and a material is made in its assets", new ProjectViewModel().Making.WhyNoMaterial);
    }

    /// <summary>
    /// A material file picked shows the material the world has for it: Bevy's own surface, its
    /// rows, a slider for each share of 0 to 1; and the Shader list, Bevy's own surface first.
    /// </summary>
    [Fact]
    public void AMaterialFilePickedShowsItsMaterial()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world);

        MaterialFileViewModel red = Picked(editor, "assets/materials/Red.mat");

        Assert.Equal("material", red.Kind);
        Assert.Equal("materials/Red.mat", red.AssetPath);
        Assert.Equal(["Standard", "glow.wgsl"], red.Shaders);
        Assert.Equal("Standard", red.Shader);
        Assert.NotNull(red.Material);
        MaterialViewModel material = red.Material;
        Assert.Equal(world.LoadMaterial("materials/Red.mat"), material.Id);
        Assert.True(material.IsFile);
        Assert.Equal(0.25, material.Fields.Single(field => field.Name == "metallic").Values[0].Value, 5);

        // Each share of 0 to 1 a slider; Tiling numbers typed alone.
        foreach (string share in (string[])["metallic", "perceptual_roughness", "reflectance", "alpha_cutoff"])
        {
            Assert.Equal(new FieldRange(0, 1), material.Fields.Single(field => field.Name == share).Values[0].Range);
        }

        Assert.Null(material.Fields.Single(field => field.Name == "tiling").Values[0].Range);
    }

    /// <summary>
    /// A package's shader picked is named in the file as the engine reads one, by its package's path
    /// and its identity, and the material runs it.
    /// </summary>
    [Fact]
    public void APackagesShaderPickedIsRunByTheMaterial()
    {
        Make("packages/acme.demo/package.json", """{ "abyssPackage": 1, "id": "acme.demo", "displayName": "Acme Demo", "version": "1.0.0" }""");
        Make("packages/acme.demo/shaders/stripes.wgsl", Glow);
        using World world = Project();
        GamePackages.PutInto(world, _game);
        EditorViewModel editor = Editor(world);
        MaterialFileViewModel red = Picked(editor, "assets/materials/Red.mat");

        Assert.True(red.PickShader("acme.demo://stripes.wgsl"));
        Shown(editor);

        Assert.Contains("\"shader\": \"acme.demo://shaders/stripes.wgsl\"", Red, StringComparison.Ordinal);
        Assert.Contains($"\"shader\": \"{editor.Project.IdentityOf("acme.demo://shaders/stripes.wgsl")}\"", Red, StringComparison.Ordinal);
        Assert.Null(red.Problem);
        Assert.Equal("acme.demo://stripes.wgsl", red.Shader);
        Assert.Equal("Acme Demo / Stripes", red.ShaderTitle);
        Assert.NotNull(red.Material?.Shaded);
    }

    /// <summary>
    /// A value edited is the world's material at once, saved to the file, and undone in both; a
    /// file that cannot be read is said, with nothing to edit.
    /// </summary>
    [Fact]
    public void AValueEditedIsSavedToTheFileAndUndone()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world);
        MaterialFileViewModel red = Picked(editor, "assets/materials/Red.mat");
        MaterialId id = red.Material!.Id;

        red.Material.Fields.Single(field => field.Name == "metallic").Values[0].Value = 0.75;

        Assert.Equal(0.75f, world.SpecOf(id).Metallic);
        Assert.Contains("\"metallic\": 0.75", Red, StringComparison.Ordinal);
        Assert.Equal("Undo materials/Red.mat metallic", editor.History.UndoName);

        editor.History.Undo.Execute();
        Assert.Equal(0.25f, world.SpecOf(id).Metallic);
        Assert.Contains("\"metallic\": 0.25", Red, StringComparison.Ordinal);

        // Where its textures are laid, along U and V, as two numbers on a line.
        red.Material.Fields.Single(field => field.Name == "tiling").Values[0].Value = 4;
        Assert.Equal((4f, 1f), (world.SpecOf(id).TilingX, world.SpecOf(id).TilingY));
        Assert.Contains("\"tiling\": [4, 1]", Red, StringComparison.Ordinal);

        Make("assets/materials/Broken.mat", "{ nope");
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts", "shaders"]);
        MaterialFileViewModel broken = Picked(editor, "assets/materials/Broken.mat");
        Assert.Null(broken.Material);
        Assert.Contains("`materials/Broken.mat` is not JSON", broken.Problem, StringComparison.Ordinal);
    }

    /// <summary>
    /// A shader saved while a material running it is shown, taking a value less and giving another a
    /// slider: the material's rows are the shader's as it is now, not as it was.
    /// </summary>
    [Fact]
    public void AShaderSavedWhileItsMaterialIsShownGivesItsRowsAsItIsNow()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world);
        MaterialFileViewModel red = Picked(editor, "assets/materials/Red.mat");
        Assert.True(red.PickShader("glow.wgsl"));
        Shown(editor);
        ShadedMaterialViewModel shaded = Assert.IsType<ShadedMaterialViewModel>(red.Material?.Shaded);
        Assert.Null(shaded.Fields.Single(field => field.Name == "steps").Values[0].Range);

        string saved = Glow
            .Replace("@default(2) @range(0.0, 10.0) speed: f32,", string.Empty, StringComparison.Ordinal)
            .Replace("steps: i32,", "@range(0.0, 5.0) steps: i32,", StringComparison.Ordinal);
        File.WriteAllText(In("shaders/glow.wgsl"), saved);
        Assert.True(world.ReloadShader("glow.wgsl"));
        Shown(editor);

        Assert.Equal(["glow_color", "steps"], shaded.Fields.Select(field => field.Name));
        Assert.Equal(new FieldRange(0, 5), shaded.Fields.Single(field => field.Name == "steps").Values[0].Range);
    }

    /// <summary>
    /// A shader picked rewrites the file and reads it again: the material runs it, its rows are the
    /// shader's, an HDR color and a slider where its attributes say, an edit of one is saved by name -
    /// and undone, the file is Bevy's own surface again, keeping what it said.
    /// </summary>
    [Fact]
    public void AShaderPickedRewritesTheFileAndIsUndone()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world);
        MaterialFileViewModel red = Picked(editor, "assets/materials/Red.mat");
        string before = Red;
        Assert.Equal(MaterialFileViewModel.StandardName, red.ShaderTitle);

        Assert.True(red.PickShader("glow.wgsl"));
        Shown(editor);

        Assert.Contains("\"shader\": \"shaders/glow.wgsl\"", Red, StringComparison.Ordinal);
        Assert.Contains("\"metallic\": 0.25", Red, StringComparison.Ordinal);
        Assert.Equal("glow.wgsl", red.Shader);
        Assert.Equal("Glow", red.ShaderTitle);
        Assert.NotNull(red.Material?.Shaded);
        ShadedMaterialViewModel shaded = red.Material.Shaded;
        Assert.Equal(["glow_color", "speed", "steps"], shaded.Fields.Select(field => field.Name));
        Assert.True(Assert.IsType<ColorViewModel>(shaded.ColorOf("glow_color")).Hdr, "@hdr_color");
        Assert.Equal(new FieldRange(0, 10), shaded.Fields.Single(field => field.Name == "speed").Values[0].Range);
        Assert.Null(shaded.Fields.Single(field => field.Name == "steps").Values[0].Range);
        Assert.Equal("noise", Assert.Single(shaded.Textures).Name);

        // What the file said that Bevy's own surface did not take, now the shader's: a negative whole number.
        Assert.Equal(-2, shaded.Fields.Single(field => field.Name == "steps").Values[0].Value);

        shaded.Fields.Single(field => field.Name == "steps").Values[0].Value = -3;
        MaterialId running = red.Material!.Id;
        Assert.Equal(-3, world.GetInt(running, "steps"));
        Assert.Contains("\"steps\": -3", Red, StringComparison.Ordinal);

        // A lane of a color, by where it is in the value.
        shaded.Fields.Single(field => field.Name == "glow_color").Values[1].Value = 0.5;
        Assert.Equal(new System.Numerics.Vector4(1f, 0.5f, 1f, 1f), world.GetVector(running, "glow_color"));

        editor.History.Undo.Execute();
        editor.History.Undo.Execute();
        Assert.Equal(-2, world.GetInt(running, "steps"));
        editor.History.Undo.Execute();
        Shown(editor);

        Assert.Equal(before, Red);
        Assert.Equal("Standard", red.Shader);
        Assert.Null(red.Material?.Shaded);
        Assert.False(red.PickShader("Standard"), "what it runs already");
    }

    /// <summary>
    /// A shader's material's Transparency and Double Sided picked are the world's at once, saved to the
    /// file, shown as picked while the world catches up, and undone in both; opaque and one side are
    /// written as nothing.
    /// </summary>
    [Fact]
    public void ATransparencyPickedIsSavedToTheFileAndUndone()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world);
        MaterialFileViewModel red = Picked(editor, "assets/materials/Red.mat");
        Assert.True(red.PickShader("glow.wgsl"));
        Shown(editor);
        ShadedMaterialViewModel shaded = red.Material!.Shaded!;
        MaterialId running = red.Material.Id;
        Assert.Equal(AlphaKind.Opaque, shaded.Transparency);
        Assert.Contains(AlphaKind.Mask, shaded.TransparencyOptions);

        shaded.Transparency = AlphaKind.Mask;

        Assert.Equal(AlphaKind.Mask, world.AlphaModeOf(running));
        Assert.Contains("\"alpha_mode\": \"mask\"", Red, StringComparison.Ordinal);
        Assert.Equal("Undo materials/Red.mat transparency", editor.History.UndoName);
        Assert.True(shaded.Held);
        Shown(editor);
        Assert.Equal(AlphaKind.Mask, shaded.Transparency);
        Assert.False(shaded.Held);

        editor.History.Undo.Execute();
        Shown(editor);

        Assert.Equal(AlphaKind.Opaque, world.AlphaModeOf(running));
        Assert.DoesNotContain("alpha_mode", Red, StringComparison.Ordinal);
        Assert.Equal(AlphaKind.Opaque, shaded.Transparency);

        // Double Sided the same way, and undone without the transparency it was picked beside.
        shaded.Transparency = AlphaKind.Blend;
        shaded.DoubleSided = true;
        Assert.True(world.IsDoubleSided(running));
        Assert.Contains("\"double_sided\": true", Red, StringComparison.Ordinal);
        Assert.Equal("Undo materials/Red.mat double sided", editor.History.UndoName);
        Shown(editor);
        Assert.True(shaded.DoubleSided);

        editor.History.Undo.Execute();
        Shown(editor);
        Assert.False(world.IsDoubleSided(running));
        Assert.Equal(AlphaKind.Blend, world.AlphaModeOf(running));
        Assert.DoesNotContain("double_sided", Red, StringComparison.Ordinal);
        Assert.Equal((AlphaKind.Blend, false), (shaded.Transparency, shaded.DoubleSided));
    }

    /// <summary>An image picked for a slot is written into the file by its path, read again, and shown.</summary>
    [Fact]
    public void AnImagePickedForASlotIsWrittenByItsPath()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world);
        MaterialFileViewModel red = Picked(editor, "assets/materials/Red.mat");

        Assert.True(red.PickTexture("base_color_texture", "textures/stone.png"));
        Shown(editor);

        Assert.Contains("\"base_color\": \"textures/stone.png\"", Red, StringComparison.Ordinal);
        Assert.Equal("textures/stone.png", red.Material!.Textures.Single(slot => slot.Name == "base_color_texture").Path);

        Assert.True(red.PickTexture("base_color_texture", null));
        Assert.DoesNotContain("textures/stone.png", Red, StringComparison.Ordinal);
    }

    /// <summary>
    /// A pick writes the identity of what it picks beside its path, the file this build's version,
    /// and takes it away with the path: an image's, and a shader's, which the shaders are given as
    /// every asset is.
    /// </summary>
    [Fact]
    public void APickWritesTheIdentityOfWhatItPicks()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world);
        MaterialFileViewModel red = Picked(editor, "assets/materials/Red.mat");
        string stone = editor.Project.Database.IdOf("textures/stone.png").ToString();
        string glow = editor.Project.ShaderDatabase.IdOf("glow.wgsl").ToString();
        Assert.True(File.Exists(In("shaders/glow.wgsl") + AssetDatabase.Sidecar));

        Assert.True(red.PickTexture("base_color_texture", "textures/stone.png"));
        Shown(editor);
        Assert.Contains($"\"base_color\": \"{stone}\"", Red, StringComparison.Ordinal);
        Assert.Contains("\"abyssMaterial\": 1", Red, StringComparison.Ordinal);

        Assert.True(red.PickShader("glow.wgsl"));
        Shown(editor);
        Assert.Contains($"\"shader\": \"{glow}\"", Red, StringComparison.Ordinal);

        Assert.True(red.PickShader(MaterialFileViewModel.StandardName));
        Shown(editor);
        Assert.DoesNotContain(glow, Red, StringComparison.Ordinal);
        Assert.True(red.PickTexture("base_color_texture", null));
        Shown(editor);
        Assert.DoesNotContain(stone, Red, StringComparison.Ordinal);
        Assert.DoesNotContain("\"ids\"", Red, StringComparison.Ordinal);
    }

    /// <summary>
    /// An image a material file names, moved with its sidecar, is still the material's: the file
    /// names it by its identity, and the world is told where that is now when the project is read
    /// again.
    /// </summary>
    [Fact]
    public void AnImageMovedIsStillTheMaterialsByItsIdentity()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world);
        MaterialFileViewModel red = Picked(editor, "assets/materials/Red.mat");
        Assert.True(red.PickTexture("base_color_texture", "textures/stone.png"));
        Shown(editor);

        Directory.CreateDirectory(In("assets/rocks"));
        File.Move(In("assets/textures/stone.png"), In("assets/rocks/granite.png"));
        File.Move(In("assets/textures/stone.png") + AssetDatabase.Sidecar, In("assets/rocks/granite.png") + AssetDatabase.Sidecar);
        Assert.True(editor.Project.Rescan());

        MaterialId material = Assert.IsType<MaterialId>(world.ReloadMaterial("materials/Red.mat"));
        Assert.Equal("rocks/granite.png", world.PathOf(new ImageId(world.SpecOf(material).BaseColorTexture)));
        Assert.Contains("\"base_color\": \"textures/stone.png\"", Red, StringComparison.Ordinal);
    }

    /// <summary>
    /// A color picked and then a slot emptied are two edits, and one undo takes back the slot
    /// alone: the file and the world keep the color.
    /// </summary>
    [Fact]
    public void AnEditThenASlotEmptiedAreUndoneOneAtATime()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world);
        MaterialFileViewModel red = Picked(editor, "assets/materials/Red.mat");
        Assert.True(red.PickTexture("base_color_texture", "textures/stone.png"));
        Shown(editor);
        MaterialId id = red.Material!.Id;

        red.Material.ColorOf("base_color")!.Set(new LinearColor(0, 0, 1, 1));
        Shown(editor);
        Assert.True(red.PickTexture("base_color_texture", null));
        Shown(editor);
        Assert.Equal(Abyss.Core.Assets.None, world.SpecOf(id).BaseColorTexture);

        editor.History.Undo.Execute();
        Shown(editor);

        Assert.Contains("\"base_color\": [0, 0, 1, 1]", Red, StringComparison.Ordinal);
        Assert.Contains("\"base_color\": \"textures/stone.png\"", Red, StringComparison.Ordinal);
        Assert.Equal(0f, world.SpecOf(id).BaseColor.R);
        Assert.NotEqual(Abyss.Core.Assets.None, world.SpecOf(id).BaseColorTexture);
        Assert.Equal(0, red.Material!.ColorOf("base_color")!.Value.R);
    }

    /// <summary>
    /// A material file changed while the game played stays changed after Stop, and so do the
    /// entries that undo it: the first Ctrl+Z after Stop takes back the last change of the file,
    /// rather than one from before Play written over all of them. What was done to the scene while
    /// it played is forgotten.
    /// </summary>
    [Fact]
    public void AFileChangedWhileTheGamePlayedIsUndoneAfterStop()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world);
        MaterialFileViewModel red = Picked(editor, "assets/materials/Red.mat");
        Assert.True(red.PickTexture("base_color_texture", "textures/stone.png"));
        Shown(editor);
        MaterialId id = red.Material!.Id;
        red.Material.Fields.Single(field => field.Name == "metallic").Values[0].Value = 0.5;
        ulong drawn = DrawnWith(world, world.CreateMaterial(MaterialSpec.Default));

        // Play: a color picked, the image taken off, and the file given to an entity.
        History.Bookmark played = editor.History.Mark();
        red.Material.ColorOf("base_color")!.Set(new LinearColor(0, 0, 1, 1));
        Shown(editor);
        Assert.True(red.PickTexture("base_color_texture", null));
        Shown(editor);
        editor.Assign([drawn], "materials/Red.mat");

        // Stop.
        editor.History.ReturnTo(played);
        Assert.Equal(4, editor.History.Count);

        editor.History.Undo.Execute();
        Shown(editor);
        Assert.Contains("\"base_color\": \"textures/stone.png\"", Red, StringComparison.Ordinal);
        Assert.Contains("\"base_color\": [0, 0, 1, 1]", Red, StringComparison.Ordinal);
        Assert.Equal(0f, world.SpecOf(id).BaseColor.R);
        Assert.Equal(0.5f, world.SpecOf(id).Metallic);

        editor.History.Undo.Execute();
        Assert.Contains("\"base_color\": [1, 0, 0, 1]", Red, StringComparison.Ordinal);
        Assert.Contains("\"metallic\": 0.5", Red, StringComparison.Ordinal);
        Assert.Contains("textures/stone.png", Red, StringComparison.Ordinal);
    }

    /// <summary>
    /// An edit of a file's material made before a shader was picked and taken back is undone on
    /// the file's material as it is now, which taking the shader back made another.
    /// </summary>
    [Fact]
    public void AnEditFromBeforeAShaderWasPickedIsUndoneOnTheFileAsItIsNow()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world);
        MaterialFileViewModel red = Picked(editor, "assets/materials/Red.mat");
        MaterialId first = red.Material!.Id;
        red.Material.Fields.Single(field => field.Name == "metallic").Values[0].Value = 0.75;

        Assert.True(red.PickShader("glow.wgsl"));
        Shown(editor);
        editor.History.Undo.Execute();
        Shown(editor);
        MaterialId now = red.Material!.Id;
        Assert.NotEqual(first, now);
        Assert.Equal(0.75f, world.SpecOf(now).Metallic);

        editor.History.Undo.Execute();

        Assert.Equal(0.25f, world.SpecOf(now).Metallic);
        Assert.Contains("\"metallic\": 0.25", Red, StringComparison.Ordinal);

        editor.History.Redo.Execute();
        Assert.Equal(0.75f, world.SpecOf(now).Metallic);
    }

    /// <summary>
    /// A shader's value edited before the file was switched to Bevy's own surface, undone once the
    /// switch is, is undone on the file's material as it is now, as a surface's edit is.
    /// </summary>
    [Fact]
    public void AShaderValueFromBeforeASwitchIsUndoneOnTheFileAsItIsNow()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world);
        MaterialFileViewModel red = Picked(editor, "assets/materials/Red.mat");
        Assert.True(red.PickShader("glow.wgsl"));
        Shown(editor);
        MaterialId first = red.Material!.Id;
        red.Material.Shaded!.Fields.Single(field => field.Name == "steps").Values[0].Value = -3;

        Assert.True(red.PickShader(MaterialFileViewModel.StandardName));
        Shown(editor);
        editor.History.Undo.Execute();
        Shown(editor);
        MaterialId now = red.Material!.Id;
        Assert.NotEqual(first, now);
        Assert.Equal(-3, world.GetInt(now, "steps"));

        editor.History.Undo.Execute();

        Assert.Equal(-2, world.GetInt(now, "steps"));
        Assert.Contains("\"steps\": -2", Red, StringComparison.Ordinal);
    }

    /// <summary>
    /// A material file given to entities draws them with it, an entity with nothing to draw left as
    /// it is; undone, each is drawn with what it had.
    /// </summary>
    [Fact]
    public void AMaterialGivenToEntitiesIsUndone()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world);
        MaterialId white = world.CreateMaterial(MaterialSpec.Default);
        ulong one = DrawnWith(world, white);
        ulong two = DrawnWith(world, white);
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong bare = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1).Entities[0];
        world.Apply(commands);

        editor.Assign([one, two, bare], "materials/Red.mat");

        MaterialId red = world.LoadMaterial("materials/Red.mat");
        Assert.Equal(red, world.MeshOf(one)?.Material);
        Assert.Equal(red, world.MeshOf(two)?.Material);
        Assert.Null(world.MeshOf(bare));
        Assert.Equal("Undo material Red", editor.History.UndoName);

        editor.History.Undo.Execute();
        Assert.Equal(white, world.MeshOf(one)?.Material);
        Assert.Equal(white, world.MeshOf(two)?.Material);

        editor.History.Redo.Execute();
        Assert.Equal(red, world.MeshOf(two)?.Material);
    }

    /// <summary>
    /// A mesh given to entities from the inspector's Mesh slot changes what each is drawn as, what
    /// it is drawn with staying; an entity with no mesh is left as it is; undone, each is drawn as it
    /// was, and the capture names the mesh as a scene does.
    /// </summary>
    [Fact]
    public void AMeshGivenToEntitiesKeepsTheirMaterialAndIsUndone()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world);
        MaterialId white = world.CreateMaterial(MaterialSpec.Default);
        ulong one = DrawnWith(world, white);
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong bare = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1).Entities[0];
        world.Apply(commands);
        MeshId cube = world.MeshByName("Cube")!.Value;
        MeshId sphere = world.MeshByName("Sphere")!.Value;

        editor.SetMesh([one, bare], "Sphere");
        Assert.Equal((sphere, white), world.MeshOf(one));
        Assert.Null(world.MeshCarried(bare));
        Assert.Equal("Undo mesh Sphere", editor.History.UndoName);

        editor.Select(one);
        Shown(editor);
        AssetSlotRow slot = Assert.IsType<AssetSlotRow>(Assert.Single(editor.Inspector.Sections, section => section.Title == "Mesh 3D").Rows?[0]);
        Assert.Equal((AssetSlotKind.Mesh, "Sphere"), (slot.Kind, slot.Key));
        Assert.DoesNotContain("Mesh3d", editor.Inspector.Unshown);

        editor.History.Undo.Execute();
        Assert.Equal((cube, white), world.MeshOf(one));
        editor.History.Redo.Execute();
        Assert.Equal((sphere, white), world.MeshOf(one));
        editor.History.Undo.Execute();
        Assert.Equal((cube, white), world.MeshOf(one));

        // A Mesh 3D from Add Component holds none, and is given one with no material; undone, none.
        ComponentId meshed = world.ComponentByName(MeshEditor.Component)!.Value;
        Assert.True(world.AddComponent(bare, meshed));
        Assert.Equal(default(MeshId), world.MeshCarried(bare));
        editor.SetMesh([bare], "Cube");
        Assert.Equal((cube, (MaterialId?)null), (world.MeshCarried(bare), world.MaterialOf(bare)));
        editor.History.Undo.Execute();
        Assert.Equal(default(MeshId), world.MeshCarried(bare));
    }

    /// <summary>
    /// A material file given to an entity carrying a Mesh Material 3D from Add Component, and no
    /// mesh, gives it the material; undone, it carries the component's default again.
    /// </summary>
    [Fact]
    public void AMaterialGivenToAnEntityWithNoMeshIsUndoneToTheDefault()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world);
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong entity = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1).Entities[0];
        world.Apply(commands);
        ComponentId standard = world.ComponentByName(MeshMaterialEditor.Standard)!.Value;
        Assert.True(world.AddComponent(entity, standard));
        Assert.Null(world.MaterialOf(entity));

        editor.Assign([entity], "materials/Red.mat");
        Assert.Equal(world.LoadMaterial("materials/Red.mat"), world.MaterialOf(entity));
        Assert.Null(world.MeshCarried(entity));

        // Its section's slot names it, mesh or no mesh.
        editor.Select(entity);
        Shown(editor);
        InspectorSection drawn = Assert.Single(editor.Inspector.Sections, section => section.Title == "Mesh Material 3D");
        Assert.Equal("materials/Red.mat", Assert.IsType<AssetSlotRow>(drawn.Rows?[0]).Key);

        editor.History.Undo.Execute();
        Assert.Null(world.MaterialOf(entity));
        Assert.Contains(standard, world.ComponentsOf(entity));
    }

    /// <summary>
    /// A UI element is given a material file running a UI shader, which its Material section's slot
    /// names and lists alone among the project's materials; one of Bevy's own surface is not given
    /// it, and nothing is remembered of it; undone, the element carries no material again. Picked
    /// with a mesh, one of Bevy's own surface draws the mesh alone. A material naming its shader
    /// where it was is listed by the shader's identity.
    /// </summary>
    [Fact]
    public void AUiElementIsGivenAMaterialRunningAUiShader()
    {
        Make("shaders/fill.wgsl", Fill);
        Make("assets/materials/Fill.mat", """{ "abyssMaterial": 1, "shader": "shaders/fill.wgsl" }""");
        Make("assets/materials/Glow.mat", """{ "abyssMaterial": 1, "shader": "shaders/glow.wgsl" }""");
        using World world = Project();
        EditorViewModel editor = Editor(world);
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong element = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1).Entities[0];
        world.Apply(commands);
        Assert.True(world.AddComponent(element, world.ComponentByName("Node")!.Value));
        Shown(editor);

        Assert.Equal(["materials/Fill.mat"], editor.Project.UiMaterials);
        Assert.Equal(["materials/Fill.mat", "materials/Glow.mat", "materials/Red.mat"], editor.Project.Materials);

        editor.Assign([element], "materials/Red.mat");
        Assert.Null(world.MaterialOf(element));
        Assert.Equal(0, editor.History.Count);

        editor.Assign([element], "materials/Fill.mat");
        Assert.Equal(world.LoadMaterial("materials/Fill.mat"), world.MaterialOf(element));
        ComponentId node = world.ComponentByName(UiMaterialEditor.Component)!.Value;
        Assert.Contains(node, world.ComponentsOf(element));

        editor.Select(element);
        Shown(editor);
        InspectorSection drawn = Assert.Single(editor.Inspector.Sections, section => section.Title == "Material");
        AssetSlotRow slot = Assert.IsType<AssetSlotRow>(drawn.Rows?[0]);
        Assert.Equal((AssetSlotKind.UiMaterial, "materials/Fill.mat"), (slot.Kind, slot.Key));

        editor.History.Undo.Execute();
        Assert.Null(world.MaterialOf(element));
        Assert.DoesNotContain(node, world.ComponentsOf(element));

        ulong rock = DrawnWith(world, world.CreateMaterial(MaterialSpec.Default));
        Shown(editor);
        editor.Assign([element, rock], "materials/Red.mat");
        Assert.Equal(world.LoadMaterial("materials/Red.mat"), world.MeshOf(rock)?.Material);
        Assert.Null(world.MaterialOf(element));
        Assert.DoesNotContain(node, world.ComponentsOf(element));

        AssetGuid fill = editor.Project.IdentityOf("shaders/fill.wgsl");
        Assert.True(fill.Known);
        Make("assets/materials/Moved.mat", $$"""{ "abyssMaterial": 1, "ids": { "shader": "{{fill}}" }, "shader": "shaders/old.wgsl" }""");
        editor.Project.Rescan();
        Assert.Equal(["materials/Fill.mat", "materials/Moved.mat"], editor.Project.UiMaterials);
    }

    /// <summary>
    /// A text is given a material file running a text shader in its Material, which draws its letters:
    /// a UI element's slot lists it beside those running a UI shader.
    /// </summary>
    [Fact]
    public void ATextIsGivenAMaterialRunningATextShader()
    {
        Make("shaders/fill.wgsl", Fill);
        Make("shaders/letters.wesl", ShaderTemplates.Text);
        Make("assets/materials/Fill.mat", """{ "abyssMaterial": 1, "shader": "shaders/fill.wgsl" }""");
        Make("assets/materials/Letters.mat", """{ "abyssMaterial": 1, "shader": "shaders/letters.wesl" }""");
        using World world = Project();
        EditorViewModel editor = Editor(world);
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong text = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1).Entities[0];
        world.Apply(commands);
        Assert.True(world.AddComponent(text, world.ComponentByName("Node")!.Value));
        Assert.True(world.AddComponent(text, world.ComponentByName("Text")!.Value));
        Shown(editor);

        Assert.Equal(["materials/Fill.mat", "materials/Letters.mat"], editor.Project.UiMaterials);
        Assert.Equal(ShaderKind.Text, world.LayoutOf(world.LoadMaterial("materials/Letters.mat")).Draws);

        editor.Assign([text], "materials/Letters.mat");
        Assert.Equal(world.LoadMaterial("materials/Letters.mat"), world.MaterialOf(text));
        Assert.Contains(world.ComponentByName(UiMaterialEditor.Component)!.Value, world.ComponentsOf(text));
    }

    /// <summary>
    /// A material file dropped in the Scene panel draws the nearest thing drawn under the pointer
    /// with it, remembered as one dropped on its row is; dropped on nothing, it gives nothing.
    /// </summary>
    [Fact]
    public void AMaterialDroppedInTheSceneDrawsWhatIsUnderIt()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world);
        MaterialId white = world.CreateMaterial(MaterialSpec.Default);
        ulong cube = DrawnWith(world, white);
        world.Tick();
        editor.Scene.Camera.Place(new System.Numerics.Vector3(0f, 0f, 5f), System.Numerics.Quaternion.Identity);
        var size = new System.Numerics.Vector2(200f, 100f);

        editor.SceneActions.AssignInScene(new System.Numerics.Vector2(5f, 5f), size, "materials/Red.mat");
        Shown(editor);
        Assert.Equal(white, world.MeshOf(cube)?.Material);
        Assert.Equal(0, editor.History.Count);

        editor.SceneActions.AssignInScene(size / 2f, size, "materials/Red.mat");
        Shown(editor);

        Assert.Equal(world.LoadMaterial("materials/Red.mat"), world.MeshOf(cube)?.Material);
        Assert.Equal("Undo material Red", editor.History.UndoName);
    }

    /// <summary>
    /// A material file saved by something else is read again; one the editor saved itself is
    /// what the world has already.
    /// </summary>
    [Fact]
    public void AFileSavedElsewhereIsReadAgain()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world);
        MaterialId red = world.LoadMaterial("materials/Red.mat");

        File.WriteAllText(In("assets/materials/Red.mat"), """{ "abyssMaterial": 1, "values": { "metallic": 1 } }""");
        editor.MaterialSaved("materials/Red.mat");

        Assert.Equal(1f, world.SpecOf(red).Metallic);

        // What the editor wrote itself is not read again: the world says it already.
        world.UpdateMaterial(red, world.SpecOf(red) with { Metallic = 0.5f });
        Assert.True(editor.Saver.Save(world, red));
        world.UpdateMaterial(red, world.SpecOf(red) with { Metallic = 0.1f });
        editor.MaterialSaved("materials/Red.mat");
        Assert.Equal(0.1f, world.SpecOf(red).Metallic);
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
