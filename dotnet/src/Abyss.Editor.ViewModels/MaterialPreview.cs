using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>What a material's preview shows it on.</summary>
public enum PreviewShape
{
    /// <summary>A ball, which shows a surface from every side at once.</summary>
    Sphere,

    /// <summary>A box, flat sides and sharp edges.</summary>
    Cube,

    /// <summary>A cylinder, round one way and straight the other.</summary>
    Cylinder,

    /// <summary>A capsule, a cylinder with rounded ends.</summary>
    Capsule,

    /// <summary>A flat square facing the camera, which shows a texture as it is.</summary>
    Plane,
}

/// <summary>
/// The material a material file's Inspector previews, or an importer's: one of the engine's shapes
/// drawn with it, in the engine's preview, turned by dragging; and an importer's mesh, drawn with the
/// engine's own material.
/// </summary>
/// <remarks>
/// <para>
/// The shape is one entity in no scene, drawn with the world's own material loaded from the file -
/// the one the Inspector edits - so a value changed shows at once; it is handed to the engine's
/// preview as a model's instance is (<see cref="World.AdoptPreview"/>), sharing it with the model
/// preview (<see cref="PreviewStage"/>). It is built again when the shape or the material's shader
/// changes, as another shader is another material in the world, and let go of when the Inspector
/// shows something else.
/// </para>
/// <para>
/// The shape is the person's, kept in their preferences (<see cref="EditorPreferences.PreviewShape"/>),
/// so every material is shown on the one last picked. A plane is the engine's quad turned to face the
/// camera, whose back is not drawn.
/// </para>
/// <para>
/// A material running a sprite's shader draws nothing but a sprite, so it is shown on one instead,
/// whatever the shape: the engine's white square (<see cref="Sprite"/>), which the engine's preview
/// draws with a 2D camera of its own, seen from in front and not turned. One running a UI shader
/// draws nothing but a UI element, so it is shown on a square one (<see cref="Element"/>), which the
/// engine's preview draws over its picture, as large as the sprite.
/// </para>
/// <para>
/// What an importer made is built again each time its file is imported again, as the file it is read
/// from is another.
/// </para>
/// </remarks>
public sealed class MaterialPreview
{
    private const string Source = "preview";

    /// <summary>Where the camera starts round a shape: to the side and above, so a cube shows three faces.</summary>
    private const float DefaultYaw = 25f;

    /// <summary>And above.</summary>
    private const float DefaultPitch = 20f;

    private readonly IEngineGateway _engine;
    private readonly Func<EditorPreferences> _preferences;
    private readonly Func<AssetDatabase> _database;
    private readonly Func<string, ShaderKind?> _drawing;

    // Touched only by work posted to the engine.
    private ulong _entity;
    private MaterialId? _plain;

    private Showing? _shown;

    internal MaterialPreview(IEngineGateway engine, PreviewStage stage, Func<EditorPreferences> preferences, Func<AssetDatabase> database, Func<string, ShaderKind?> drawing)
    {
        _engine = engine;
        Stage = stage;
        _preferences = preferences;
        _database = database;
        _drawing = drawing;
    }

    /// <summary>
    /// Whether the material shown runs a sprite's or a UI element's shader, and is shown flat on a
    /// sprite or an element, which no shape or light changes.
    /// </summary>
    public bool ShowsFlat { get; private set; }

    /// <summary>Whether what is shown is an importer's mesh, which no shape changes.</summary>
    public bool ShowsMesh => _shown?.Mesh == true;

    /// <summary>The engine's preview, which a model's Inspector shares, and its light.</summary>
    public PreviewStage Stage { get; }

    /// <summary>Every shape a material can be shown on, in the order the Inspector offers them.</summary>
    public static IReadOnlyList<PreviewShape> Shapes { get; } = Enum.GetValues<PreviewShape>();

    /// <summary>What a material is shown on.</summary>
    public PreviewShape Shape => _preferences().PreviewShape;

    /// <summary>The material shown, by its path under the asset root; null for none.</summary>
    public string? Shown => _shown?.Path;

    /// <summary>The shown shape's entity once it is built, or zero. Engine thread only.</summary>
    internal ulong Instance => _entity;

    /// <summary>Degrees round the shape the camera is, from in front.</summary>
    public float Yaw { get; private set; } = DefaultYaw;

    /// <summary>Degrees above it.</summary>
    public float Pitch { get; private set; } = DefaultPitch;

    /// <summary>How many times as far as it takes to see all of it.</summary>
    public float Zoom { get; private set; } = 1f;

    /// <summary>Puts the camera back where it starts, framing the shape afresh.</summary>
    public void ResetView()
    {
        (Yaw, Pitch, Zoom) = (DefaultYaw, DefaultPitch, 1f);
        Send();
        _engine.Post(world => world.ReframePreview(Stage.Preview));
    }

    /// <summary>Shows every material on <paramref name="shape"/> from now on, remembered in the person's preferences.</summary>
    public void SetShape(PreviewShape shape)
    {
        if (shape == Shape)
        {
            return;
        }

        try
        {
            _preferences().SetPreviewShape(shape);
        }
        catch (IOException unwritten)
        {
            Log.Write(LogSeverity.Warning, Source, $"the preview's shape is not remembered: {unwritten.Message}");
        }
    }

    /// <summary>
    /// Shows the material <paramref name="file"/> is the inspector of, once a frame while its picture
    /// is drawn: built anew where the material, its shader or the shape is another than shown; null,
    /// or a file not read yet or that cannot be, lets go of what was shown.
    /// </summary>
    /// <param name="file">The material file's inspector, or null.</param>
    public void Follow(MaterialFileViewModel? file)
    {
        if (file is not { Problem: null, Material: not null })
        {
            Release();
            return;
        }

        Show(new Showing(file.AssetPath, file.Shader, Shape, Mesh: false, Version: 0));
    }

    /// <summary>
    /// Shows a material an importer made, once a frame while its picture is drawn, as
    /// <see cref="Follow(MaterialFileViewModel?)"/> shows a material file's.
    /// </summary>
    /// <param name="material">The material, as the world loads it: <c>art/rocks.vox#Moss</c>.</param>
    /// <param name="shader">The shader it runs, by its path in its shaders folder; null for the standard material.</param>
    /// <param name="version">Which import of its file it is: changed, it is built again.</param>
    public void FollowImported(string material, string? shader, int version)
    {
        ArgumentNullException.ThrowIfNull(material);
        Show(new Showing(material, shader ?? MaterialFiles.Standard, Shape, Mesh: false, version));
    }

    /// <summary>
    /// Shows a mesh an importer made, once a frame while its picture is drawn, drawn with the engine's
    /// own material.
    /// </summary>
    /// <param name="mesh">The mesh, as the world loads it: <c>art/rocks.vox#Boulder</c>.</param>
    /// <param name="version">Which import of its file it is: changed, it is built again.</param>
    public void FollowMesh(string mesh, int version)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        Show(new Showing(mesh, string.Empty, PreviewShape.Sphere, Mesh: true, version));
    }

    /// <summary>Builds <paramref name="wanted"/> where it is another than shown.</summary>
    private void Show(Showing wanted)
    {
        if (_shown != wanted)
        {
            Build(wanted);
        }
    }

    /// <summary>Lets go of the material shown, if there is one.</summary>
    public void Release()
    {
        if (_shown is null)
        {
            return;
        }

        _shown = null;
        ShowsFlat = false;
        LetGo();
    }

    /// <summary>
    /// Turns the camera round the shape by a drag of <paramref name="across"/> and
    /// <paramref name="down"/> pixels, as a model's preview turns.
    /// </summary>
    /// <param name="across">Pixels to the right.</param>
    /// <param name="down">Pixels down.</param>
    public void Orbit(float across, float down)
    {
        if (!float.IsFinite(across) || !float.IsFinite(down))
        {
            return;
        }

        Yaw = ((Yaw + (across * 0.5f)) % 360f + 360f) % 360f;
        Pitch = Math.Clamp(Pitch + (down * 0.5f), -89f, 89f);
        Send();
    }

    /// <summary>Moves the camera in, for a wheel turned away, or out, by <paramref name="notches"/>.</summary>
    /// <param name="notches">How far the wheel turned: positive away from the person.</param>
    public void ZoomBy(float notches)
    {
        if (!float.IsFinite(notches) || notches == 0f)
        {
            return;
        }

        Zoom = Math.Clamp(Zoom * MathF.Pow(0.9f, notches), 0.2f, 5f);
        Send();
    }

    private void Send()
    {
        (float yaw, float pitch, float zoom) = (Yaw, Pitch, Zoom);
        _engine.Post(world => world.OrbitPreview(Stage.Preview, yaw, pitch, zoom));
    }

    /// <summary>The engine's mesh a shape is drawn with, by the name a scene gives it.</summary>
    private static string MeshOf(PreviewShape shape) => shape == PreviewShape.Plane ? "Quad" : shape.ToString();

    /// <summary>
    /// A sprite called <paramref name="name"/> drawn with the material file at <paramref name="material"/>
    /// under the asset root: the engine's white square a unit across, flat as what a sprite's shader
    /// draws on, where a circle read as a sphere. What a material running a sprite's shader is
    /// previewed and pictured on.
    /// </summary>
    internal static SceneEntity Sprite(string name, string material)
    {
        var sprite = new SceneEntity { Name = name };
        sprite.Components.Add(new SceneComponent { Name = SpriteEditor.Component, Fields = [new SceneField(SpriteImageRow.Path, [], SpriteImageRow.ValueOf("Square"))] });
        sprite.Components.Add(new SceneComponent { Name = SpriteEditor.SizeComponent, Fields = [new SceneField(SpriteSizeRow.Path, [], "[1.0,1.0]")] });
        string drawn = new System.Text.Json.Nodes.JsonObject { ["material"] = material }.ToJsonString();
        sprite.Components.Add(new SceneComponent { Name = SpriteEditor.MaterialComponent, Fields = [new SceneField(SpriteMaterialRow.Path, [], drawn)] });
        return sprite;
    }

    /// <summary>
    /// A UI element called <paramref name="name"/> drawn with the material file at
    /// <paramref name="material"/> under the asset root, as a UI shader draws on nothing else: what a
    /// material running one is previewed and pictured on. The engine makes it a square in the middle
    /// of the picture as it draws it.
    /// </summary>
    internal static SceneEntity Element(string name, string material)
    {
        var element = new SceneEntity { Name = name };
        element.Components.Add(new SceneComponent { Name = "Node" });
        string drawn = new System.Text.Json.Nodes.JsonObject { ["material"] = material }.ToJsonString();
        element.Components.Add(new SceneComponent { Name = UiMaterialEditor.Component, Fields = [new SceneField("material", [], drawn)] });
        return element;
    }

    /// <summary>
    /// A UI text called <paramref name="name"/>, <c>Aa</c>, whose letters the material file at
    /// <paramref name="material"/> under the asset root draws: what a material running a text's shader
    /// is previewed and pictured on. The engine sizes its letters to the picture as it draws it.
    /// </summary>
    internal static SceneEntity Letters(string name, string material)
    {
        SceneEntity text = Element(name, material);
        text.Components.Add(new SceneComponent { Name = "Text", Fields = [new SceneField("0", [], "\"Aa\"")] });
        return text;
    }

    /// <summary>
    /// What a material running a shader that draws <paramref name="drawn"/> is previewed and pictured on
    /// flat, called <paramref name="name"/>: a sprite (<see cref="Sprite"/>), a UI element
    /// (<see cref="Element"/>) or a UI text (<see cref="Letters"/>); null for a mesh's shader, and for a
    /// material whose shader is not known, which are shown on a shape.
    /// </summary>
    internal static SceneEntity? Flat(ShaderKind? drawn, string name, string material) => drawn switch
    {
        ShaderKind.Sprite => Sprite(name, material),
        ShaderKind.Ui => Element(name, material),
        ShaderKind.Text => Letters(name, material),
        _ => null,
    };

    /// <summary>Builds the shape afresh with the material, or the mesh, letting go of the one before.</summary>
    private void Build(Showing wanted)
    {
        if (_shown is not null)
        {
            LetGo();
        }

        _shown = wanted;
        AssetDatabase database = _database();
        var document = new SceneDocument();
        SceneEntity? flat = wanted.Mesh ? null : Flat(_drawing(wanted.Path), "Material Preview", wanted.Path);
        ShowsFlat = flat is not null;
        if (flat is not null)
        {
            document.Entities.Add(flat);
        }
        else if (wanted.Mesh)
        {
            document.Assets.Add(new SceneAsset { Name = "mesh", Kind = SceneAssetKind.Mesh, Path = wanted.Path, Guid = database.IdOf(wanted.Path) });
            document.Entities.Add(new SceneEntity { Name = "Mesh Preview", Mesh = "mesh" });
        }
        else
        {
            string mesh = MeshOf(wanted.Shape);
            document.Assets.Add(new SceneAsset { Name = mesh, Kind = SceneAssetKind.Mesh });
            document.Assets.Add(new SceneAsset { Name = "material", Kind = SceneAssetKind.Material, Path = wanted.Path, Guid = database.IdOf(wanted.Path) });
            var shape = new SceneEntity { Name = "Material Preview", Mesh = mesh, Material = "material" };

            // The quad faces +Z, and the preview looks at a thing from its -Z side: turned half round.
            if (wanted.Shape == PreviewShape.Plane)
            {
                shape.Components.Add(new SceneComponent { Name = "Transform", Fields = [new SceneField("rotation.y", [1f]), new SceneField("rotation.w", [0f])] });
            }

            document.Entities.Add(shape);
        }
        (float yaw, float pitch, float zoom) = (Yaw, Pitch, Zoom);
        bool lit = Stage.Lit;
        _engine.Post(world =>
        {
            SceneLoad load;
            try
            {
                load = SceneFile.Apply(world, document, SceneId.None, database);
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, Source, $"{wanted.Path} is not shown: {refused.Message}");
                return;
            }

            if (load.Entities.Count == 0)
            {
                return;
            }

            _entity = load.Entities[0];

            // A mesh given no material is not drawn: an importer's is drawn white, as Bevy's own
            // default material is, made for it and let go of with it.
            if (wanted.Mesh)
            {
                _plain = world.CreateMaterial(MaterialSpec.Default);
                CommandBuffer painted = world.CreateCommandBuffer();
                painted.SetMaterial(_entity, _plain.Value);
                world.Apply(painted);
            }

            world.AdoptPreview(Stage.Preview, _entity);
            Stage.Holder = this;
            world.OrbitPreview(Stage.Preview, yaw, pitch, zoom);
            world.LightPreview(Stage.Preview, lit);
        });
    }

    /// <summary>Despawns the shape, and takes it off the preview while the preview still shows it.</summary>
    private void LetGo() =>
        _engine.Post(world =>
        {
            if (_entity != 0)
            {
                CommandBuffer commands = world.CreateCommandBuffer();
                commands.Despawn(_entity);
                world.Apply(commands);
                _entity = 0;
            }

            if (_plain is { } plain)
            {
                world.Release(plain);
                _plain = null;
            }

            if (Stage.Holder == this)
            {
                world.AdoptPreview(Stage.Preview, 0);
                Stage.Holder = null;
            }
        });

    /// <summary>
    /// What is shown: a material, on a shape, its shader telling it apart from the same file running
    /// another; or a mesh, which <paramref name="Mesh"/> says; <paramref name="Version"/> the import of
    /// the file an importer made it of, zero for a material file.
    /// </summary>
    private readonly record struct Showing(string Path, string Shader, PreviewShape Shape, bool Mesh, int Version);
}
