using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Something the hierarchy makes: its name, and the components it starts with.
/// </summary>
/// <remarks>
/// <para>
/// Create Empty makes "Entity". The Light menu makes a Directional, Point and Spot Light, each with
/// Bevy's component and Bevy's defaults, and a Point, Spot and Global Light 2D, which light what 2D
/// cameras draw. A Bevy light shines along its -Z, so the directional light is rotated X -50, Y 30
/// to shine down at a slant, and the spot light X -90 to point straight down (in
/// <see cref="EulerAngles"/> order). Under a parent, a light takes its parent's rotation instead.
/// The directional light casts shadows, which Bevy's lights start without, since a scene with no
/// light is lit by the engine's own, which casts none.
/// </para>
/// <para>
/// The 3D Object menu makes a Cube, Sphere, Capsule, Cylinder, Plane and Quad, each drawn with the
/// engine's mesh of that name (<see cref="World.MeshByName"/>) and a white
/// <c>StandardMaterial</c> of its own, so changing one's surface changes only that one; and a
/// Terrain, flat ground of one layer naming no file until its ground is changed.
/// </para>
/// <para>
/// The Audio menu makes an Audio Source with no clip yet, playing on awake as a 2D sound. The 2D
/// Object menu makes a Sprite drawing nothing yet, and a Square, Circle, Capsule, Triangle and
/// Hexagon, each a sprite of the engine's white image of that shape (<see cref="World.ImageByName"/>),
/// tinted by its Color and seen through a 2D camera. The UI menu makes a UI Document, shown on the
/// screen, and a UI Panel, shown in the world on a 1.6 x 0.9 quad with the UI Document it needs,
/// both naming no document yet. The Spline menu makes a Spline lying on the ground for a 3D game,
/// and a Spline 2D on its entity's XY plane, each three Auto knots.
/// </para>
/// <para>
/// It is made from what a file would say of it (<see cref="Document"/>), so it is marked as the
/// scene's and saved with it like the scene's other entities.
/// </para>
/// </remarks>
public sealed class NewEntity
{
    /// <summary>What a document calls the surface a 3D object is drawn with.</summary>
    private const string Surface = "surface";

    private NewEntity(string name, Quaternion rotation, string? component, bool shadows, string? mesh = null, string? image = null, Vector3 position = default, bool dropped = false, SceneReference? controller = null)
    {
        Name = name;
        Rotation = rotation;
        Component = component;
        Shadows = shadows;
        Mesh = mesh;
        Image = image;
        Position = position;
        Dropped = dropped;
        Controller = controller;
    }

    /// <summary>
    /// A control of a UI document, called <paramref name="name"/>, whose elements are what
    /// <paramref name="template"/> says of it when it is given what it is called, and whose look is
    /// the theme's rules for <paramref name="look"/>; see <see cref="UiControls"/>.
    /// </summary>
    internal static NewEntity Ui(string name, string? look, Func<string, SceneDocument> template, bool dropped = false) =>
        new(name, Quaternion.Identity, null, false, dropped: dropped) { _template = template, Look = look };

    /// <summary>What a UI control's elements are, given what it is called; null for anything else.</summary>
    private Func<string, SceneDocument>? _template;

    /// <summary>
    /// For a control of a UI document, the class the theme styles it by - <c>button</c> - whose rules
    /// it is given the first time one is made; null for anything else. See <see cref="UiControls"/>.
    /// </summary>
    public string? Look { get; private init; }

    /// <summary>Whether it is a control of a UI document, which only a document's hierarchy makes.</summary>
    public bool IsUi => _template is not null;

    /// <summary>An entity with a transform and nothing else: what Create Empty makes.</summary>
    public static NewEntity Empty { get; } = new("Entity", Quaternion.Identity, null, false);

    /// <summary>Bevy's <c>DirectionalLight</c>, turned to shine down at a slant, casting shadows.</summary>
    public static NewEntity DirectionalLight { get; } =
        new("Directional Light", Quaternion.CreateFromYawPitchRoll(Degrees(30f), Degrees(-50f), 0f), "DirectionalLight", true);

    /// <summary>Bevy's <c>PointLight</c>.</summary>
    public static NewEntity PointLight { get; } = new("Point Light", Quaternion.Identity, "PointLight", false);

    /// <summary>Bevy's <c>SpotLight</c>, pointing down.</summary>
    public static NewEntity SpotLight { get; } =
        new("Spot Light", Quaternion.CreateFromYawPitchRoll(0f, Degrees(-90f), 0f), "SpotLight", false);

    /// <summary>The engine's <c>PointLight2D</c>: white, four units round, its shadows hard, lighting what 2D cameras draw.</summary>
    public static NewEntity PointLight2D { get; } = new("Point Light 2D", Quaternion.Identity, "PointLight2D", false);

    /// <summary>
    /// The engine's <c>PointLight2D</c> as a spot, turned to shine down: 90 degrees wide about its
    /// entity's up, whole across the middle 60.
    /// </summary>
    public static NewEntity SpotLight2D { get; } = new("Spot Light 2D", Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI), "PointLight2D", false)
    {
        _fields =
        [
            new SceneField("outer_angle", [90]),
            new SceneField("inner_angle", [60]),
        ],
    };

    /// <summary>The engine's <c>GlobalLight2D</c>: the light everything 2D cameras draw starts in, white, showing it as drawn.</summary>
    public static NewEntity GlobalLight2D { get; } = new("Global Light 2D", Quaternion.Identity, "GlobalLight2D", false);

    /// <summary>The lights, in the order the Light menu lists them: the three 3D lights, then the three 2D.</summary>
    public static IReadOnlyList<NewEntity> Lights { get; } = [DirectionalLight, PointLight, SpotLight, PointLight2D, SpotLight2D, GlobalLight2D];

    /// <summary>A cube one unit along each side.</summary>
    public static NewEntity Cube { get; } = Object("Cube");

    /// <summary>A sphere one unit across.</summary>
    public static NewEntity Sphere { get; } = Object("Sphere");

    /// <summary>A capsule one unit across and two high.</summary>
    public static NewEntity Capsule { get; } = Object("Capsule");

    /// <summary>A cylinder one unit across and two high.</summary>
    public static NewEntity Cylinder { get; } = Object("Cylinder");

    /// <summary>A plane ten units along each side, flat on X and Z.</summary>
    public static NewEntity Plane { get; } = Object("Plane");

    /// <summary>A quad one unit along each side, flat on X and Y.</summary>
    public static NewEntity Quad { get; } = Object("Quad");

    /// <summary>The 3D objects drawn with one of the engine's meshes, in the order the 3D Object menu lists them.</summary>
    public static IReadOnlyList<NewEntity> Objects { get; } = [Cube, Sphere, Capsule, Cylinder, Plane, Quad];

    /// <summary>The engine's <c>Terrain</c>: flat ground 500 units across, of one grassy layer, its middle at the entity.</summary>
    public static NewEntity Terrain { get; } = new(TerrainEditor.Component, Quaternion.Identity, TerrainEditor.Component, false);

    /// <summary>What the 3D Object menu lists: the objects drawn with the engine's meshes, then a Terrain.</summary>
    public static IReadOnlyList<NewEntity> Objects3D { get; } = [.. Objects, Terrain];

    /// <summary>The engine's <c>AudioSource</c>, naming no clip yet.</summary>
    public static NewEntity AudioSource { get; } = new("Audio Source", Quaternion.Identity, "AudioSource", false);

    /// <summary>What the Audio menu lists.</summary>
    public static IReadOnlyList<NewEntity> Audio { get; } = [AudioSource];

    /// <summary>The engine's <c>ParticleEmitter</c>, sending white particles up out of a cone, in 3D.</summary>
    public static NewEntity ParticleEmitter { get; } = new("Particle Emitter", Quaternion.Identity, "ParticleEmitter", false);

    /// <summary>
    /// The engine's <c>ParticleEmitter</c> drawn flat among sprites, sized for a 2D camera ten units
    /// tall: small particles, slower and shorter-lived, from a narrow cone.
    /// </summary>
    public static NewEntity ParticleEmitter2D { get; } = new("Particle Emitter 2D", Quaternion.Identity, "ParticleEmitter", false)
    {
        _fields =
        [
            new SceneField("flat", [1]),
            new SceneField("start_lifetime", [], """{"Constant":3.0}"""),
            new SceneField("start_speed", [], """{"Constant":2.0}"""),
            new SceneField("start_size", [], """{"Constant":0.3}"""),
            new SceneField("shape", [], """{"Cone":{"angle":25.0,"radius":0.3,"thickness":1.0}}"""),
        ],
    };

    /// <summary>
    /// A sub-emitter, made under the emitter that fires it: the engine's <c>ParticleEmitter</c> with a
    /// Sub Emitter module fired at <paramref name="trigger"/>, its particles in the world, starting as
    /// such a one usually does - at a birth a trail left along the particle's way, at a collision a
    /// splash up off what it met, at a death a burst of sparks every way - and drawn flat, smaller,
    /// where <paramref name="flat"/>, as its parent is.
    /// </summary>
    public static NewEntity SubEmitter(SubEmitterTrigger trigger, bool flat)
    {
        double small = flat ? 0.5 : 1.0;
        string fired = $$"""{"trigger":"{{trigger}}","probability":1.0,"inherit_color":false,"inherit_size":false,"inherit_rotation":false,"inherit_lifetime":false,"inherit_velocity":0.0}""";
        (double rate, int burst, double speed, double lifetime, string shape) = trigger switch
        {
            SubEmitterTrigger.Birth => (20.0, 0, 0.0, 1.0, """{"Sphere":{"radius":0.05,"thickness":1.0}}"""),
            SubEmitterTrigger.Collision => (0.0, 8, 2.0, 0.8, """{"Hemisphere":{"radius":0.05,"thickness":1.0}}"""),
            _ => (0.0, 20, 3.0, 1.0, """{"Sphere":{"radius":0.05,"thickness":1.0}}"""),
        };
        string Number(double value) => "{\"Constant\":" + value.ToString("0.0###", System.Globalization.CultureInfo.InvariantCulture) + "}";
        List<SceneField> fields =
        [
            new SceneField("sub_emitter", [], fired),
            new SceneField("duration", [1.0]),
            new SceneField("simulation_space", [], "\"World\""),
            new SceneField("rate_over_time", [], Number(rate)),
            new SceneField("bursts", [], burst == 0 ? "[]" : "[{\"Once\":{\"time\":0.0,\"count\":" + burst + "}}]"),
            new SceneField("start_speed", [], Number(speed * small)),
            new SceneField("start_lifetime", [], Number(lifetime)),
            new SceneField("start_size", [], Number(0.3 * small)),
            new SceneField("shape", [], shape),
        ];
        if (flat)
        {
            fields.Add(new SceneField("flat", [1]));
        }

        return new NewEntity("Sub Emitter", Quaternion.Identity, "ParticleEmitter", false) { _fields = fields };
    }

    /// <summary>The engine's <c>ParticlePlane</c>: a surface ten units across that particles with a Collision module meet.</summary>
    public static NewEntity ParticlePlane { get; } = new("Particle Plane", Quaternion.Identity, "ParticlePlane", false);

    /// <summary>The engine's <c>ParticleForceField</c>: a sphere a unit in radius that moves the particles of emitters with External Forces, doing nothing until it is told what to.</summary>
    public static NewEntity ParticleForceField { get; } = new("Particle Force Field", Quaternion.Identity, "ParticleForceField", false);

    /// <summary>The engine's <c>Trail</c>: a ribbon half a unit wide left behind its entity as it moves, lasting a second, in 3D.</summary>
    public static NewEntity Trail { get; } = new("Trail", Quaternion.Identity, "Trail", false);

    /// <summary>
    /// The engine's <c>Trail</c> drawn flat among sprites, sized for a 2D camera ten units tall: a
    /// narrower ribbon, lasting half a second.
    /// </summary>
    public static NewEntity Trail2D { get; } = new("Trail 2D", Quaternion.Identity, "Trail", false)
    {
        _fields =
        [
            new SceneField("flat", [1]),
            new SceneField("width", [0.25]),
            new SceneField("time", [0.5]),
            new SceneField("minimum_vertex_distance", [0.05]),
        ],
    };

    /// <summary>The engine's <c>Line</c>: two points a unit apart along X, a fifth of a unit wide, solid white, in 3D.</summary>
    public static NewEntity Line { get; } = new("Line", Quaternion.Identity, "Line", false);

    /// <summary>The engine's <c>Line</c> drawn flat among sprites, a tenth of a unit wide.</summary>
    public static NewEntity Line2D { get; } = new("Line 2D", Quaternion.Identity, "Line", false)
    {
        _fields =
        [
            new SceneField("flat", [1]),
            new SceneField("width", [0.1]),
        ],
    };

    /// <summary>
    /// Bevy's <c>FogVolume</c>: a box of fog ten units across, its size its scale, as Bevy's box is a
    /// unit across. Only a camera with Volumetric Fog draws it.
    /// </summary>
    public static NewEntity FogVolume { get; } = new("Fog Volume", Quaternion.Identity, "FogVolume", false) { _scale = new Vector3(10f) };

    /// <summary>What the Effects menu lists.</summary>
    public static IReadOnlyList<NewEntity> Effects { get; } = [ParticleEmitter, ParticleEmitter2D, ParticlePlane, ParticleForceField, Trail, Trail2D, Line, Line2D, FogVolume];

    /// <summary>What its component is written with, where it is not what the engine starts it as; none for most.</summary>
    private IReadOnlyList<SceneField>? _fields;

    /// <summary>
    /// The engine's <c>Spline</c> lying on its entity's XZ plane, the ground in 3D: three Auto knots, from it
    /// four units along X, curving a unit toward -Z between.
    /// </summary>
    public static NewEntity Spline { get; } = new("Spline", Quaternion.Identity, SplineEditor.Component, false)
    {
        _fields =
        [
            new SceneField(SplineEditor.Knots, [], World.SplineKnotsWritten([new SplineKnot(Vector3.Zero), new SplineKnot(new Vector3(2f, 0f, -1f)), new SplineKnot(new Vector3(4f, 0f, 0f))])),
        ],
    };

    /// <summary>The engine's <c>Spline</c> as it starts, on its entity's XY plane for a 2D game: three Auto knots, from it four units along X, arching a unit up between.</summary>
    public static NewEntity Spline2D { get; } = new("Spline 2D", Quaternion.Identity, SplineEditor.Component, false);

    /// <summary>What the Spline menu lists.</summary>
    public static IReadOnlyList<NewEntity> Splines { get; } = [Spline, Spline2D];

    /// <summary>Bevy's <c>Sprite</c>, drawing nothing until it is given an image.</summary>
    public static NewEntity Sprite { get; } = new(SpriteEditor.Component, Quaternion.Identity, SpriteEditor.Component, false);

    /// <summary>The engine's <c>Tilemap</c>: a grid of tiles its tile set's own size, with no tile set until it is given one, painted in the Scene panel.</summary>
    public static NewEntity Tilemap { get; } = new(TilemapEditor.Component, Quaternion.Identity, TilemapEditor.Component, false);

    /// <summary>The 2D objects, in the order the 2D Object menu lists them: a sprite, one of each shape, then a Tilemap.</summary>
    public static IReadOnlyList<NewEntity> Sprites { get; } =
        [Sprite, .. SpriteImageRow.Shapes.Select(shape => new NewEntity(shape, Quaternion.Identity, SpriteEditor.Component, false, image: SpriteImageRow.ValueOf(shape))), Tilemap];

    /// <summary>
    /// A sprite drawing the image file at <paramref name="image"/>, named after it, made at
    /// <paramref name="position"/>: what an image dropped on the Scene panel or the hierarchy makes.
    /// </summary>
    /// <param name="image">The image's path under the asset root.</param>
    /// <param name="position">Where it is made, at the top; under a parent it is put where its parent is.</param>
    public static NewEntity Drawing(string image, Vector3 position = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(image);
        string name = System.IO.Path.GetFileNameWithoutExtension(image);
        return new(name.Length > 0 ? name : SpriteEditor.Component, Quaternion.Identity, SpriteEditor.Component, false, image: SpriteImageRow.ValueOf(image), position: position, dropped: true);
    }

    /// <summary>
    /// A sprite drawing <paramref name="slice"/> of the image file at <paramref name="image"/>, named
    /// after the slice, made at <paramref name="position"/>: what a slice dropped on the Scene panel or
    /// the hierarchy makes.
    /// </summary>
    /// <param name="image">The image's path under the asset root.</param>
    /// <param name="slice">The slice.</param>
    /// <param name="position">Where it is made, at the top; under a parent it is put where its parent is.</param>
    public static NewEntity Drawing(string image, SpriteSlice slice, Vector3 position = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(image);
        string name = slice.Name.Length > 0 ? slice.Name : System.IO.Path.GetFileNameWithoutExtension(image);
        return new(name.Length > 0 ? name : SpriteEditor.Component, Quaternion.Identity, SpriteEditor.Component, false, image: SpriteImageRow.ValueOf(SpriteImageRow.KeyOf(image, slice.Id)), position: position, dropped: true);
    }

    /// <summary>
    /// An instance of the prefab at <paramref name="path"/> - or of a model's, which its import makes -
    /// named after its file, made at <paramref name="position"/>: what a prefab or a model dropped on the
    /// hierarchy or the Scene panel makes, and its Instance in Scene. A reference to the prefab, as a
    /// scene keeps an instance, so the instance follows the prefab as it changes.
    /// </summary>
    /// <param name="path">The prefab or the model, under the asset root.</param>
    /// <param name="guid">Its identity, so the instance still finds it moved.</param>
    /// <param name="position">
    /// Where it is put, where it was let go of over the Scene panel; at the prefab's own place for
    /// nothing, as one dropped on a row of the hierarchy is.
    /// </param>
    /// <param name="rotation">How it is turned, the way the entity a prefab was made of was; unturned for none.</param>
    /// <param name="scale">How it is sized, as the entity a prefab was made of was; as the prefab is for none.</param>
    public static NewEntity Instance(string path, AssetGuid guid, Vector3 position = default, Quaternion? rotation = null, Vector3? scale = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        string name = System.IO.Path.GetFileNameWithoutExtension(path);
        return new(name.Length > 0 ? name : "Prefab", rotation ?? Quaternion.Identity, null, false, position: position, dropped: true)
        {
            _prefab = (path, guid),
            _scale = scale ?? Vector3.One,
        };
    }

    /// <summary>How it is sized: an instance as the entity a prefab was made of was, a Fog Volume by the box it fills; one for anything else.</summary>
    private Vector3 _scale = Vector3.One;

    /// <summary>The prefab an instance is of, by its path under the asset root and its identity; null for anything else.</summary>
    private (string Path, AssetGuid Guid)? _prefab;

    /// <summary>The prefab or model it is an instance of, under the asset root; null for anything else.</summary>
    public string? Prefab => _prefab?.Path;

    /// <summary>
    /// A sprite showing the first frame of what <see cref="SpriteAnimation.Make"/> made, named after
    /// it, with an Animator running the controller it made, which plays them all: what images or
    /// slices dropped together on the Scene panel or the hierarchy make.
    /// </summary>
    /// <param name="made">The clip and controller made, and the first frame.</param>
    /// <param name="position">Where it is made, at the top; under a parent it is put where its parent is.</param>
    public static NewEntity Animated(MadeAnimation made, Vector3 position = default)
    {
        ArgumentNullException.ThrowIfNull(made);
        NewEntity first = made.First.Slice is { } slice ? Drawing(made.First.Image, slice) : Drawing(made.First.Image);
        return new(first.Name, Quaternion.Identity, SpriteEditor.Component, false, image: first.Image, position: position, dropped: true, controller: new SceneReference(FieldAsset.Controller, made.Controller, made.ControllerId));
    }

    /// <summary>Bevy's <c>Camera3d</c>, with Bevy's own projection.</summary>
    public static NewEntity Camera { get; } = new("Camera", Quaternion.Identity, "Camera3d", false);

    /// <summary>
    /// Bevy's <c>Camera2d</c>: orthographic, ten world units from its bottom to its top whatever the
    /// window's size - a Size of 5 - where Bevy starts one a world unit to a pixel.
    /// </summary>
    public static NewEntity Camera2D { get; } = new("Camera 2D", Quaternion.Identity, "Camera2d", false);

    /// <summary>
    /// What a 2D camera the editor makes sees: orthographic, ten world units from its bottom to its top
    /// whatever the window's size, so a sprite of a hundred pixels at a hundred pixels a unit is a tenth
    /// of the view's height; its clipping planes and middle as Bevy starts a 2D one.
    /// </summary>
    public static SceneComponent TwoDProjection() => new()
    {
        Name = "Projection",
        Fields = [new SceneField(string.Empty, [], """{"Orthographic":{"near":-1000.0,"far":1000.0,"viewport_origin":[0.5,0.5],"scaling_mode":{"FixedVertical":{"viewport_height":10.0}},"scale":1.0}}""")],
    };

    /// <summary>
    /// The engine's <c>CameraBounds2D</c>: a box twenty units across and twelve up that a camera
    /// following what is in it shows nothing outside of - a room, or a boss's arena.
    /// </summary>
    public static NewEntity CameraBounds2D { get; } = new("Camera Bounds 2D", Quaternion.Identity, "CameraBounds2D", false);

    /// <summary>
    /// The engine's <c>CameraShot</c> at a player's eyes, turned by the player: a <c>FirstPerson</c> following no
    /// one yet, and a <c>LookControl</c> reading the game's Look action. Made, it is <see cref="Directed"/>.
    /// </summary>
    public static NewEntity FirstPersonShot { get; } = new("First Person Shot", Quaternion.Identity, "CameraShot", false)
    {
        _also = [new SceneComponent { Name = "FirstPerson" }, new SceneComponent { Name = "LookControl" }],
        Directed = true,
    };

    /// <summary>
    /// The engine's <c>CameraShot</c> behind a player, turned by the player and kept out of walls: a <c>ThirdPerson</c>
    /// following no one yet, and a <c>LookControl</c> reading the game's Look action. Made, it is <see cref="Directed"/>.
    /// </summary>
    public static NewEntity ThirdPersonShot { get; } = new("Third Person Shot", Quaternion.Identity, "CameraShot", false)
    {
        _also = [new SceneComponent { Name = "ThirdPerson" }, new SceneComponent { Name = "LookControl" }],
        Directed = true,
    };

    /// <summary>What the Camera menu lists.</summary>
    public static IReadOnlyList<NewEntity> Cameras { get; } = [Camera, Camera2D, CameraBounds2D, FirstPersonShot, ThirdPersonShot];

    /// <summary>The name of the component a camera shows the live camera shot with.</summary>
    public const string CameraDirector = "CameraDirector";

    /// <summary>
    /// Whether it is a camera shot, which a camera shows only with a <see cref="CameraDirector"/>: made, the scene's 3D
    /// cameras with none are given one with it.
    /// </summary>
    public bool Directed { get; private init; }

    /// <summary>The components it carries beside <see cref="Component"/>, as a scene writes them.</summary>
    private IReadOnlyList<SceneComponent> _also = [];

    /// <summary>
    /// The same, its <c>LookControl</c> reading the input action of identity <paramref name="action"/>; itself for
    /// none, or for one with no Look Control.
    /// </summary>
    /// <param name="action">The action, as the game's <c>settings/input.json</c> names it.</param>
    public NewEntity Looking(ulong action)
    {
        int at = _also.ToList().FindIndex(component => component.Name == "LookControl");
        if (action == 0 || at < 0)
        {
            return this;
        }

        List<SceneComponent> also = [.. _also];
        also[at] = new SceneComponent { Name = "LookControl", Fields = [new SceneField("look_action", [FieldValue.Whole(action)])] };
        return new NewEntity(Name, Rotation, Component, Shadows, Mesh, Image, Position, Dropped, Controller)
        {
            _fields = _fields,
            _also = also,
            Directed = Directed,
        };
    }

    /// <summary>The engine's <c>UiDocument</c>, showing on the screen the document it names, none yet.</summary>
    public static NewEntity UiDocument { get; } = new("UI Document", Quaternion.Identity, "UiDocument", false);

    /// <summary>
    /// The engine's <c>UiPanel</c>, showing in the world the document its UI Document names: the
    /// panel brings the UI Document it needs, naming none yet.
    /// </summary>
    public static NewEntity UiPanel { get; } = new("UI Panel", Quaternion.Identity, "UiPanel", false);

    /// <summary>What the UI menu lists.</summary>
    public static IReadOnlyList<NewEntity> Interfaces { get; } = [UiDocument, UiPanel];

    /// <summary>
    /// The menus of what the editor makes, as the Entity menu and the Hierarchy's Create list them after Create
    /// Empty: each menu's name and what it lists, in their order.
    /// </summary>
    public static IReadOnlyList<(string Menu, IReadOnlyList<NewEntity> Items)> Menus { get; } =
    [
        ("3D Object", Objects3D), ("2D Object", Sprites), ("Light", Lights), ("Audio", Audio),
        ("Effects", Effects), ("Spline", Splines), ("UI", Interfaces), ("Camera", Cameras),
    ];

    /// <summary>What it is called when nothing beside it is called that already.</summary>
    public string Name { get; }

    /// <summary>Which way it is turned when it is made at the top; under a parent it is turned as its parent is.</summary>
    public Quaternion Rotation { get; }

    /// <summary>The component it carries beside its transform, by name - a light, an Audio Source - or null.</summary>
    public string? Component { get; }

    /// <summary>Whether its light casts shadows.</summary>
    public bool Shadows { get; }

    /// <summary>The engine's mesh it is drawn with, by the name a scene finds it by, or null.</summary>
    public string? Mesh { get; }

    /// <summary>The image its sprite draws, as the sprite keeps it among its choices, or null for none.</summary>
    public string? Image { get; }

    /// <summary>
    /// Where it is made when it is made at the top and nothing else says: the origin, but for what is
    /// dropped somewhere. What a menu makes at the top is put where the Scene panel looks instead
    /// (<see cref="HierarchyEdits.MadeAt"/>).
    /// </summary>
    public Vector3 Position { get; }

    /// <summary>The controller its Animator runs, for one that plays frames dropped together; null for no Animator.</summary>
    public SceneReference? Controller { get; }

    /// <summary>
    /// Whether it is made of a file dropped somewhere, and named after it: picked as it arrives, and
    /// not given a name to type, as what a menu makes is.
    /// </summary>
    public bool Dropped { get; }

    /// <summary>
    /// What a plugin gives it once it is made - its components, what is under it - for one a
    /// plugin put in the Entity menu (<see cref="Schedule.EntityMenu"/>); null for the editor's own.
    /// Made again by a redo, it is filled again.
    /// </summary>
    public Action<World, ulong>? Fill { get; private init; }

    /// <summary>An entity a plugin's item makes: a transform and its name, then what <paramref name="fill"/> gives it.</summary>
    /// <param name="name">What it is called.</param>
    /// <param name="fill">What the plugin gives it.</param>
    public static NewEntity Filled(string name, Action<World, ulong> fill)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(fill);
        return new NewEntity(name, Quaternion.Identity, null, false) { Fill = fill };
    }

    /// <summary>What a scene file would say of it, called <paramref name="called"/>.</summary>
    /// <param name="called">What it is called.</param>
    /// <param name="atTop">Whether it has no parent, which is the only place it is turned.</param>
    /// <param name="at">
    /// Where it is made: at the top in place of <see cref="Position"/>, under a parent where it is there, which is
    /// otherwise at the parent; null for there.
    /// </param>
    public SceneEntity Written(string called, bool atTop, Vector3? at = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(called);

        List<SceneComponent> components = [new() { Name = "Transform", Fields = atTop ? [.. Turned(at ?? Position), .. Sized()] : [.. Moved(at ?? Vector3.Zero), .. Sized()] }];

        if (Component is string component)
        {
            components.Add(new SceneComponent
            {
                Name = component,
                Fields = Shadows ? [new SceneField("shadow_maps_enabled", [1])]
                    : Image is string image ? [new SceneField(SpriteImageRow.Path, [], image)]
                    : [.. _fields ?? []],
            });

            if (component == "Camera2d")
            {
                components.Add(TwoDProjection());
            }
        }

        components.AddRange(_also);

        if (Controller is { } controller)
        {
            components.Add(new SceneComponent
            {
                Name = "Animator",
                Fields = [SceneField.Referring("controller", FieldAsset.Controller, controller.Guid, controller.Path)],
            });
        }

        return new SceneEntity
        {
            Name = called,
            Mesh = Mesh,
            Material = Mesh is null ? null : Surface,
            Components = components,
        };
    }

    /// <summary>
    /// A scene file holding it alone, called <paramref name="called"/>, with what it is drawn with:
    /// what the editor makes it from.
    /// </summary>
    /// <param name="called">What it is called.</param>
    /// <param name="atTop">Whether it has no parent, which is the only place it is turned.</param>
    /// <param name="at">Where it is made, as <see cref="Written"/> takes it; null for where that says.</param>
    public SceneDocument Document(string called, bool atTop, Vector3? at = null)
    {
        // A control of a UI document is its elements, laid out as it works, with no transform.
        if (_template is { } template)
        {
            return template(called);
        }

        // An instance: the prefab it is of, its root named, and moved where it was let go of - in the
        // prefab open on its own too, under its top entity, which is where the Scene panel's origin is.
        if (_prefab is var (prefab, guid))
        {
            var instance = new SceneDocument();
            instance.Assets.Add(new SceneAsset { Name = "prefab", Kind = SceneAssetKind.Prefab, Path = prefab, Guid = guid });
            var root = new SceneEntity { Name = called, Prefab = "prefab" };
            List<SceneField> placed = [];
            Vector3 position = at ?? Position;
            if (position != Vector3.Zero)
            {
                placed.AddRange([new SceneField("translation.x", [position.X]), new SceneField("translation.y", [position.Y]), new SceneField("translation.z", [position.Z])]);
            }

            if (Rotation != Quaternion.Identity)
            {
                placed.AddRange([new SceneField("rotation.x", [Rotation.X]), new SceneField("rotation.y", [Rotation.Y]), new SceneField("rotation.z", [Rotation.Z]), new SceneField("rotation.w", [Rotation.W])]);
            }

            if (_scale != Vector3.One)
            {
                placed.AddRange([new SceneField("scale.x", [_scale.X]), new SceneField("scale.y", [_scale.Y]), new SceneField("scale.z", [_scale.Z])]);
            }

            if (placed.Count > 0)
            {
                root.Components.Add(new SceneComponent { Name = "Transform", Fields = placed });
            }

            instance.Entities.Add(root);
            return instance;
        }

        var document = new SceneDocument();
        document.Entities.Add(Written(called, atTop, at));

        if (Mesh is string mesh)
        {
            document.Assets.Add(new SceneAsset { Name = mesh, Kind = SceneAssetKind.Mesh });
            document.Assets.Add(new SceneAsset { Name = Surface, Kind = SceneAssetKind.Material, Material = new SceneMaterial() });
        }

        return document;
    }

    /// <summary>
    /// What a scene made in the Project panel starts with: a Main Camera and a Directional Light, so it
    /// is seen and lit when first opened.
    /// </summary>
    /// <remarks>
    /// The camera is Bevy's <c>Camera3d</c> with Bevy's projection, one unit up and ten back along +Z,
    /// looking along its -Z at the origin, and carries the engine's <c>AudioListener</c>. The light is
    /// <see cref="DirectionalLight"/> as the Light menu makes it, three units up so its icon is not
    /// inside what is made at the origin; a directional light's position changes nothing it lights.
    /// </remarks>
    public static SceneDocument NewScene()
    {
        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity
        {
            Name = "Main Camera",
            Components =
            [
                new SceneComponent
                {
                    Name = "Transform",
                    Fields = [new SceneField("translation.y", [1]), new SceneField("translation.z", [10])],
                },
                new SceneComponent { Name = "Camera3d", Fields = [] },
                new SceneComponent { Name = "AudioListener", Fields = [] },
            ],
        });

        SceneEntity light = DirectionalLight.Written(DirectionalLight.Name, atTop: true);
        light.Components[0].Fields.Insert(0, new SceneField("translation.y", [3]));
        document.Entities.Add(light);
        return document;
    }

    /// <summary>
    /// What a scene made from the 2D template starts with: a Main Camera that is Bevy's
    /// <c>Camera2d</c>, at the origin, seeing ten world units from its bottom to its top
    /// (<see cref="TwoDProjection"/>), and sound heard from it. No light: a sprite is drawn as it is.
    /// </summary>
    public static SceneDocument NewScene2D()
    {
        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity
        {
            Name = "Main Camera",
            Components =
            [
                new SceneComponent { Name = "Transform", Fields = [] },
                new SceneComponent { Name = "Camera2d", Fields = [] },
                TwoDProjection(),
                new SceneComponent { Name = "AudioListener", Fields = [] },
            ],
        });
        return document;
    }

    /// <summary>One of the 3D objects, drawn with the engine's mesh of its name.</summary>
    private static NewEntity Object(string name) => new(name, Quaternion.Identity, null, false, name);

    /// <summary>The fields of a transform that differ from where a load starts one: where it is, at <paramref name="position"/>, and how it is turned.</summary>
    private List<SceneField> Turned(Vector3 position)
    {
        List<SceneField> fields = Moved(position);
        if (Rotation != Quaternion.Identity)
        {
            fields.Add(new SceneField("rotation.x", [Rotation.X]));
            fields.Add(new SceneField("rotation.y", [Rotation.Y]));
            fields.Add(new SceneField("rotation.z", [Rotation.Z]));
            fields.Add(new SceneField("rotation.w", [Rotation.W]));
        }

        return fields;
    }

    /// <summary>Where it is, at <paramref name="position"/>, where that is not the origin a load starts it at.</summary>
    private static List<SceneField> Moved(Vector3 position) =>
        position == Vector3.Zero ? [] : [new SceneField("translation.x", [position.X]), new SceneField("translation.y", [position.Y]), new SceneField("translation.z", [position.Z])];

    /// <summary>How it is sized, where it is not as a load starts it: kept under a parent, as it is what it is made as.</summary>
    private List<SceneField> Sized() =>
        _scale == Vector3.One ? [] : [new SceneField("scale.x", [_scale.X]), new SceneField("scale.y", [_scale.Y]), new SceneField("scale.z", [_scale.Z])];

    private static float Degrees(float degrees) => degrees * MathF.PI / 180f;
}
