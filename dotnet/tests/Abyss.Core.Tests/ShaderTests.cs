using System.Numerics;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// A game's own shaders: read out of its <c>shaders</c> folder, what they take read out of them, and
/// materials that run them, their values set by name.
/// </summary>
public sealed class ShaderTests : IDisposable
{
    private const string Glow =
        """
        import bevy_pbr::render::forward_io::VertexOutput;

        struct Params {
            tint: vec4<f32>,
            @color @default(1, 0.5, 0) glow_color: vec3<f32>,
            @default(2) speed: f32,
            tiling: vec2<f32>,
            @default(3) steps: i32,
            from_world: mat4x4<f32>,
        }

        @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;
        @group(constants::MATERIAL_BIND_GROUP) @binding(1) var noise: texture_2d<f32>;
        @group(constants::MATERIAL_BIND_GROUP) @binding(2) var noise_sampler: sampler;

        @fragment
        fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
            return params.tint;
        }
        """;


    /// <summary>A UI element's shader: what Bevy gives a UI material, and a fill to set.</summary>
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

    private readonly string _root = Path.Combine(Path.GetTempPath(), "abyss-shaders-" + Guid.NewGuid().ToString("N"));

    public ShaderTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "assets"));
        Directory.CreateDirectory(Path.Combine(_root, "shaders"));
        File.WriteAllText(Path.Combine(_root, "shaders", "glow.wgsl"), Glow);
        File.WriteAllText(Path.Combine(_root, "shaders", "fill.wgsl"), Fill);
    }

    /// <summary>
    /// A shader says what it draws by what it imports, outside a comment, as the engine reads it;
    /// and a material running one runs a shader, where one of Bevy's own surface does not.
    /// </summary>
    [Fact]
    public void AShaderSaysWhatItDraws()
    {
        using World world = Project();
        ShaderId fill = world.LoadShader("fill.wgsl");
        ShaderId glow = world.LoadShader("glow.wgsl");

        Assert.Equal(ShaderKind.Ui, world.LayoutOf(fill).Draws);
        Assert.Equal(ShaderKind.Mesh, world.LayoutOf(glow).Draws);
        Assert.Equal(ShaderKind.Ui, ShaderKinds.Of(Fill));
        Assert.Equal(ShaderKind.Mesh, ShaderKinds.Of(Glow));
        Assert.Equal(ShaderKind.Mesh, ShaderKinds.Of("// import bevy_ui_render::ui_vertex_output::UiVertexOutput;\nfn a() {}"));
        Assert.Equal(ShaderKind.Mesh, ShaderKinds.Of("/* import bevy_ui_render::ui_vertex_output /* nested */ still */"));
        Assert.Equal(ShaderKind.Mesh, ShaderKinds.Of("/* a /* b */ import bevy_ui_render::ui_vertex_output */"));
        Assert.Equal(ShaderKind.Ui, ShaderKinds.Of("/* a note */ import bevy_ui_render::ui_vertex_output::UiVertexOutput;"));
        Assert.Equal(ShaderKind.Ui, ShaderKinds.Of("// a note\nimport bevy_ui_render::ui_vertex_output::UiVertexOutput;"));
        Assert.Equal(ShaderKind.Text, ShaderKinds.Of("import abyss::text::{TextVertexOutput, glyph};"));
        Assert.Equal(ShaderKind.Mesh, ShaderKinds.Of("import abyss::textures::noise;"));
        Assert.Equal(ShaderKind.Mesh, ShaderKinds.Of("// import abyss::text::glyph;"));

        Assert.True(world.CreateMaterial(fill).RunsShader);
        Assert.False(world.CreateMaterial(MaterialSpec.Default).RunsShader);
        Assert.Equal(ShaderKind.Ui, world.LayoutOf(world.CreateMaterial(fill)).Draws);
    }

    /// <summary>The shader a material file runs is read from its text, with its identity; none for Bevy's own surface or for what is no material file.</summary>
    [Fact]
    public void AMaterialFileSaysWhichShaderItRuns()
    {
        Assert.Equal(("shaders/fill.wgsl", AssetGuid.None), MaterialFiles.ShaderOf("""{ "abyssMaterial": 1, "shader": "shaders/fill.wgsl" }"""));
        Assert.Equal(
            ("shaders/fill.wgsl", AssetGuid.Parse("6d33cf113bfc4cd183855291b38be3c0")),
            MaterialFiles.ShaderOf("""{ "abyssMaterial": 1, "ids": { "shader": "6d33cf113bfc4cd183855291b38be3c0" }, "shader": "shaders/fill.wgsl" }"""));
        Assert.Null(MaterialFiles.ShaderOf("""{ "abyssMaterial": 1, "shader": "standard" }""").Path);
        Assert.Null(MaterialFiles.ShaderOf("""{ "abyssMaterial": 1 }""").Path);
        Assert.Null(MaterialFiles.ShaderOf("""{ "shader": 3 }""").Path);
        Assert.Null(MaterialFiles.ShaderOf("[1]").Path);
        Assert.Null(MaterialFiles.ShaderOf("{").Path);
        Assert.Equal(AssetGuid.None, MaterialFiles.ShaderOf("""{ "ids": { "shader": 4 }, "shader": "shaders/fill.wgsl" }""").Id);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private World Project() => World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });

    /// <summary>
    /// A shader's key finds its file by its identity where the world is told where that is, though
    /// its address is not the file's any more; by its address where the identity is unknown or none.
    /// </summary>
    [Fact]
    public void AShaderIsLoadedByItsKey()
    {
        using World world = Project();
        AssetGuid id = AssetGuid.Parse("dab96d3d57fc4bf3838c33b700ef6274");
        ShaderId glow = world.LoadShader("glow.wgsl");

        Assert.Equal(glow, world.LoadShader(new ShaderAddress("glow.wgsl", id.ToString())));
        Assert.Equal(glow, new AssetAccess(world).LoadShader(new ShaderAddress("glow.wgsl")));
        Assert.Throws<AbyssException>(() => world.LoadShader(new ShaderAddress("old/glow.wgsl", id.ToString())));

        world.UseAssetIndex([], [("glow.wgsl", id)]);
        Assert.Equal(glow, world.LoadShader(new ShaderAddress("old/glow.wgsl", id.ToString())));
        Assert.Equal(glow, world.LoadShader(ShaderAddress.FromId(id)));
        Assert.Equal(world.LoadShader("fill.wgsl"), world.LoadShader(new ShaderAddress("fill.wgsl", "00000000000000000000000000000001")));
        Assert.Throws<ArgumentNullException>(() => world.LoadShader((ShaderAddress)null!));
    }

    /// <summary>A shader is read from the folder beside the assets, and says what it takes.</summary>
    [Fact]
    public void AShaderSaysWhatItTakes()
    {
        using World world = Project();

        ShaderId shader = world.LoadShader("glow.wgsl");
        ShaderLayout layout = world.LayoutOf(shader);

        Assert.Equal("shader 0", shader.ToString());
        Assert.Equal(shader, world.LoadShader("glow.wgsl"));
        Assert.Equal("glow.wgsl", world.PathOf(shader));
        Assert.Equal(AssetState.Loaded, world.StateOf(shader));

        Assert.Equal(["tint", "glow_color", "speed", "tiling", "steps", "from_world"], layout.Values.Select(value => value.Name));
        Assert.Equal(new ShaderValue("glow_color", 16, FieldKind.F32, 3, true), layout.Value("glow_color"));
        Assert.Equal(new ShaderValue("speed", 28, FieldKind.F32, 1, false), layout.Value("speed"));
        Assert.Equal(FieldKind.I32, layout.Value("steps")!.Kind);
        Assert.Equal(16, layout.Value("from_world")!.Count);
        Assert.Equal(["noise", null, null, null], layout.Textures);
        // Speed sits in the vec3's padding, at 28, so the matrix starts at 48 and ends at 112.
        Assert.Equal(112, layout.Size);
    }

    /// <summary>
    /// A material running a shader starts as the shader says, a color's default as a screen shows it, and is set and
    /// read by name.
    /// </summary>
    [Fact]
    public void AMaterialsValuesAreSetByName()
    {
        using World world = Project();
        ShaderId shader = world.LoadShader("glow.wgsl");

        MaterialId material = world.CreateMaterial(shader);

        Assert.Equal("shader material 0", material.ToString());
        Assert.Equal(shader, world.ShaderOf(material));
        Near(new Color(1f, 0.5f, 0f).ToLinear() with { W = 0f }, world.GetVector(material, "glow_color"));
        Near(new Color(1f, 0.5f, 0f), world.GetColor(material, "glow_color"));
        Assert.Equal(2f, world.GetFloat(material, "speed"));
        Assert.Equal(3, world.GetInt(material, "steps"));
        // A color not named so starts at zero.
        Assert.Equal(Vector4.Zero, world.GetVector(material, "tint"));

        world.SetColor(material, "tint", new Color(0.2f, 0.4f, 0.6f));
        world.SetColor(material, "glow_color", new Color(0f, 1f, 0f, 0.5f));
        world.SetFloat(material, "speed", 5f);
        world.SetVector(material, "tiling", new Vector2(3f, 4f));
        world.SetInt(material, "steps", -7);

        // A color is set as a screen shows it, and the material holds it linear.
        Assert.Equal(new Color(0.2f, 0.4f, 0.6f).ToLinear(), world.GetVector(material, "tint"));
        Near(new Color(0.2f, 0.4f, 0.6f), world.GetColor(material, "tint"));
        // A vec3 takes three, and reads back opaque.
        Assert.Equal(new Vector4(0f, 1f, 0f, 0f), world.GetVector(material, "glow_color"));
        Assert.Equal(new Color(0f, 1f, 0f), world.GetColor(material, "glow_color"));
        Assert.Equal(5f, world.GetFloat(material, "speed"));
        Assert.Equal(new Vector4(3f, 4f, 0f, 0f), world.GetVector(material, "tiling"));
        Assert.Equal(-7, world.GetInt(material, "steps"));
    }

    /// <summary>
    /// A material's values are set and read by the keys the build writes, typed by what each holds: a matrix crosses
    /// as <see cref="World.SetMatrix"/> sends one, another shader's key is refused, a value read as another type is
    /// refused, a texture is given by its key - and none of it makes garbage, so a system may do it every frame.
    /// </summary>
    [Fact]
    public void AMaterialsValuesAreSetByTheirKeys()
    {
        using World world = Project();
        MaterialId material = world.CreateMaterial(world.LoadShader("glow.wgsl"));
        var tint = ShaderParameter<Vector4>.Of("tint");
        var glow = ShaderParameter<Color>.Of("glow_color");
        var speed = ShaderParameter<float>.Of("speed");
        var tiling = ShaderParameter<Vector2>.Of("tiling");
        var steps = ShaderParameter<int>.Of("steps");
        var fromWorld = ShaderParameter<Matrix4x4>.Of("from_world");

        Near(new Color(1f, 0.5f, 0f), world.Get(material, glow));
        Assert.Equal(2f, world.Get(material, speed));
        Assert.Equal(3, world.Get(material, steps));

        world.Set(material, tint, new Vector4(0.2f, 0.4f, 0.6f, 1f));
        world.Set(material, glow, new Color(0f, 1f, 0.25f, 0.5f));
        world.Set(material, speed, 5f);
        world.Set(material, tiling, new Vector2(3f, 4f));
        world.Set(material, steps, -7);
        world.Set(material, fromWorld, Matrix4x4.CreateTranslation(7f, 8f, 9f));

        Assert.Equal(new Vector4(0.2f, 0.4f, 0.6f, 1f), world.Get(material, tint));
        // A vec3 takes a color's three, and reads back opaque.
        Near(new Color(0f, 1f, 0.25f), world.Get(material, glow));
        Assert.Equal(5f, world.GetFloat(material, "speed"));
        Assert.Equal(new Vector2(3f, 4f), world.Get(material, tiling));
        Assert.Equal(-7, world.GetInt(material, "steps"));
        Assert.Equal(Matrix4x4.CreateTranslation(7f, 8f, 9f), world.Get(material, fromWorld));
        Assert.Equal(new Vector4(1f, 0f, 0f, 0f), world.GetVector(material, "from_world"));

        world.SetTexture(material, ShaderTexture.Of("noise"), null);
        Assert.Throws<AbyssException>(() => world.SetTexture(material, ShaderTexture.Of("albedo"), null));
        Assert.Throws<AbyssException>(() => world.Set(material, ShaderParameter<float>.Of("fill"), 1f));
        Assert.Throws<InvalidOperationException>(() => world.Get(material, ShaderParameter<float>.Of("tint")));
        Assert.Throws<NotSupportedException>(() => ShaderParameter<double>.Of("speed"));

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int frame = 0; frame < 200; frame++)
        {
            world.Set(material, speed, frame);
            world.Set(material, glow, new Color(frame, frame, frame));
            world.Set(material, fromWorld, Matrix4x4.CreateScale(frame));
            _ = world.Get(material, tint);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    /// <summary>Asserts two colors the same to within what a trip through linear leaves.</summary>
    private static void Near(Color expected, Color actual) =>
        Near(new Vector4(expected.R, expected.G, expected.B, expected.A), new Vector4(actual.R, actual.G, actual.B, actual.A));

    /// <summary>Asserts two vectors the same to within what a trip through linear leaves.</summary>
    private static void Near(Vector4 expected, Vector4 actual) =>
        Assert.True(Vector4.Distance(expected, actual) < 1e-5f, $"{actual} is not {expected}");

    /// <summary>A matrix crosses as the columns WGSL reads, so it multiplies as .NET's does.</summary>
    [Fact]
    public void AMatrixCrossesAsColumns()
    {
        using World world = Project();
        MaterialId material = world.CreateMaterial(world.LoadShader("glow.wgsl"));

        world.SetMatrix(material, "from_world", Matrix4x4.CreateTranslation(7f, 8f, 9f));

        // .NET keeps a translation in its fourth row, which is WGSL's fourth column: the thirteenth
        // to fifteenth of sixteen numbers either way, since one is the other's transpose.
        Assert.Throws<ArgumentException>(() => world.SetVector(material, "from_world", Vector4.One));

        // So its first four numbers are .NET's first row, the translation's nowhere among them; sent
        // transposed, the seven would be the fourth.
        Assert.Equal(new Vector4(1f, 0f, 0f, 0f), world.GetVector(material, "from_world"));
    }

    /// <summary>What a shader does not take is refused, saying what it does take.</summary>
    [Fact]
    public void WhatAShaderDoesNotTakeIsRefusedByName()
    {
        using World world = Project();
        MaterialId material = world.CreateMaterial(world.LoadShader("glow.wgsl"));

        AbyssException unknown = Assert.Throws<AbyssException>(() => world.SetFloat(material, "brightness", 1f));
        Assert.Contains("glow.wgsl", unknown.Message);
        Assert.Contains("`speed`", unknown.Message);

        Assert.Throws<AbyssException>(() => world.SetFloat(material, "tint", 1f));
        Assert.Throws<AbyssException>(() => world.SetTexture(material, "albedo", null));

        MaterialId standard = world.CreateMaterial(MaterialSpec.Default);
        Assert.Null(world.ShaderOf(standard));
        Assert.Throws<InvalidOperationException>(() => world.LayoutOf(standard));
        Assert.Throws<AbyssException>(() => world.SpecOf(material));

        AbyssException missing = Assert.Throws<AbyssException>(() => world.LoadShader("nowhere.wgsl"));
        Assert.Equal(AbyssStatus.InvalidShader, missing.Status);
    }

    /// <summary>
    /// A shader's material starts opaque and drawn from one side, and is drawn as it is told; Bevy's
    /// own surface says both in its spec, and a mode there is none of is refused.
    /// </summary>
    [Fact]
    public void AShadersMaterialIsToldHowItBlends()
    {
        using World world = Project();
        MaterialId material = world.CreateMaterial(world.LoadShader("glow.wgsl"));
        Assert.Equal(AlphaKind.Opaque, world.AlphaModeOf(material));

        world.SetAlphaMode(material, AlphaKind.Mask);
        Assert.Equal(AlphaKind.Mask, world.AlphaModeOf(material));
        world.SetAlphaMode(material, AlphaKind.Blend);
        Assert.Equal(AlphaKind.Blend, world.AlphaModeOf(material));

        Assert.Throws<AbyssException>(() => world.SetAlphaMode(material, (AlphaKind)99));
        Assert.Equal(AlphaKind.Blend, world.AlphaModeOf(material));

        Assert.False(world.IsDoubleSided(material));
        world.SetDoubleSided(material, true);
        Assert.True(world.IsDoubleSided(material));

        MaterialId standard = world.CreateMaterial(MaterialSpec.Default);
        Assert.Throws<AbyssException>(() => world.SetAlphaMode(standard, AlphaKind.Blend));
        Assert.Throws<AbyssException>(() => world.AlphaModeOf(standard));
        Assert.Throws<AbyssException>(() => world.SetDoubleSided(standard, true));
        Assert.Throws<AbyssException>(() => world.IsDoubleSided(standard));
    }

    /// <summary>A texture is given by the name the shader binds it by.</summary>
    [Fact]
    public void ATextureIsGivenByName()
    {
        using World world = Project();
        MaterialId material = world.CreateMaterial(world.LoadShader("glow.wgsl"));
        ImageId noise = world.CreateImage(1, 1, [128, 128, 128, 255], ImageColor.Linear);

        world.SetTexture(material, "noise", noise);
        world.SetTexture(material, "noise", null);
    }

    /// <summary>
    /// A shader saved and read again keeps every material's values by name, and what the C# side
    /// knew of what it takes is read again too.
    /// </summary>
    [Fact]
    public void AShaderReadAgainKeepsItsMaterialsValues()
    {
        using World world = Project();
        ShaderId shader = world.LoadShader("glow.wgsl");
        MaterialId material = world.CreateMaterial(shader);
        world.SetFloat(material, "speed", 9f);
        Assert.Null(world.LayoutOf(shader).Value("pulse"));

        File.WriteAllText(
            Path.Combine(_root, "shaders", "glow.wgsl"),
            Glow.Replace("@default(2) speed: f32,", "@default(0.25) pulse: f32,\n    speed: f32,", StringComparison.Ordinal));

        Assert.True(world.ReloadShader("glow.wgsl"));
        Assert.False(world.ReloadShader("other.wgsl"));

        Assert.Equal(9f, world.GetFloat(material, "speed"));
        Assert.Equal(0.25f, world.GetFloat(material, "pulse"));
        Assert.NotNull(world.LayoutOf(shader).Value("pulse"));
    }

    /// <summary>
    /// A scene captured with an entity drawn with a shader's material made in code says it came
    /// from no material file, rather than failing the capture.
    /// </summary>
    [Fact]
    public void ASceneSaysAShadersMaterialFromNoFileIsNotSaved()
    {
        using World world = Project();
        MeshId cube = world.MeshByName("Cube")!.Value;
        MaterialId material = world.CreateMaterial(world.LoadShader("glow.wgsl"));
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong entity = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1).Entities[0];
        world.Apply(commands);
        commands.SetMesh(entity, cube, material);
        world.Apply(commands);

        Scenes.SceneCapture captured = Scenes.SceneFile.Capture(world, [entity]);

        Assert.Contains(captured.Notes, note => note.Contains("glow.wgsl", StringComparison.Ordinal) && note.Contains("from no material file", StringComparison.Ordinal));
        Assert.Empty(captured.Document.Assets);
    }

    /// <summary>
    /// A system gives one entity a material running the game's shader, from inside the frame, and
    /// the shader stays while the material does.
    /// </summary>
    [Fact]
    public void ASystemDrawsAnEntityWithTheGamesShader()
    {
        using World world = Project();
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong entity = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1).Entities[0];
        world.Apply(commands);
        MaterialId? given = null;

        using var schedule = new Schedule(world);
        schedule.Add(
            "Glow",
            [world.Transform().Read()],
            context =>
            {
                MaterialId material = context.Assets.CreateMaterial(context.Assets.LoadShader(new ShaderAddress("glow.wgsl")));
                context.Assets.SetFloat(material, "speed", 4f);
                context.Commands.SetMaterial(entity, material);
                context.Assets.Release(material);
                given = material;
            },
            structural: StructuralAccess.None.AndSetMaterial);

        schedule.Run(1f / 60f);
        world.Tick();

        Assert.Equal(0, schedule.FailureCount);
        Assert.Equal(given, world.MaterialOf(entity));
        Assert.Equal(4f, world.GetFloat(given!.Value, "speed"));

        ShaderId shader = world.ShaderOf(given.Value)!.Value;
        world.Release(shader);
        world.Tick();
        // The material still runs it.
        Assert.Equal(AssetState.Loaded, world.StateOf(shader));
    }
}
