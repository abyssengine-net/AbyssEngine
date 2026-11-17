// Writes dotnet/samples/Abyss.CubeGrid's scene, scenes/grid.scene: a light, a camera, and Cube Grid with
// four hundred cubes under it, every fourth a pyramid, each turning at a speed of its own; the scene
// tools/inspect-editor.ps1 drives the editor against. Its build settings name it, and every file it names
// is given its identity first, as the editor gives one, so the scene names each by identity and by path.
//
//     dotnet run tools/make-cube-grid.cs
//
// Run from the repository.

#:project ../dotnet/src/Abyss.Core/Abyss.Core.csproj

using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;

const int Cubes = 400;
const float Spacing = 0.9f;
const string Checker = "textures/checker.png";
const string Pyramid = "models/pyramid.gltf";
const string PyramidMesh = Pyramid + "#Mesh0/Primitive0";
const string PyramidMaterial = Pyramid + "#Material0";
const string Scene = "scenes/grid.scene";

string game = Path.GetFullPath("dotnet/samples/Abyss.CubeGrid");
string assets = Path.Combine(game, "assets");
Vector3 axis = Vector3.Normalize(new Vector3(0.3f, 1f, 0.2f));

var document = new SceneDocument();
AssetDatabase database = AssetDatabase.Open(assets);

document.Assets.Add(new SceneAsset { Name = "Cube", Kind = SceneAssetKind.Mesh });
document.Assets.Add(new SceneAsset { Name = PyramidMesh, Kind = SceneAssetKind.Mesh, Path = PyramidMesh, Guid = database.IdOf(Pyramid) });
document.Assets.Add(new SceneAsset { Name = PyramidMaterial, Kind = SceneAssetKind.Material, Path = PyramidMaterial, Guid = database.IdOf(Pyramid) });
document.Assets.Add(new SceneAsset { Name = Checker, Kind = SceneAssetKind.Image, Path = Checker, Guid = database.IdOf(Checker) });
(float Red, float Green, float Blue)[] palette = [(0.85f, 0.25f, 0.25f), (0.25f, 0.65f, 0.85f), (0.90f, 0.75f, 0.25f)];
for (int color = 0; color < palette.Length; color++)
{
    (float red, float green, float blue) = palette[color];
    document.Assets.Add(new SceneAsset
    {
        Name = $"material{color}",
        Kind = SceneAssetKind.Material,
        Material = new SceneMaterial { Red = red, Green = green, Blue = blue, Texture = Checker },
    });
}

// The light at four, eight, four, looking at the grid; the camera back along +Z far enough to see all of it.
int side = (int)Math.Ceiling(Math.Sqrt(Cubes));
float framed = (side * Spacing * 0.5f / MathF.Tan(0.4f)) + 2f;
document.Entities.Add(Entity("Directional Light", null, new Vector3(4f, 8f, 4f), LookingAt(new Vector3(4f, 8f, 4f), Vector3.Zero), 1f, new SceneComponent { Name = "DirectionalLight" }));
document.Entities.Add(Entity("Main Camera", null, new Vector3(0f, 0f, framed), Quaternion.Identity, 1f, new SceneComponent { Name = "Camera3d" }));

// Visible, as Bevy passes visibility down the hierarchy and warns about every child whose parent has none (B0004).
document.Entities.Add(Entity("Cube Grid", null, Vector3.Zero, Quaternion.Identity, 1f, new SceneComponent { Name = "Visibility" }));
const int Grid = 2;

// A pyramid is its own size; a cube is the engine's, a unit along each side, at seven tenths of it.
var random = new Random(7);
int per = (Cubes + palette.Length - 1) / palette.Length;
for (int i = 0; i < Cubes; i++)
{
    var at = new Vector3(((i % side) - (side / 2f)) * Spacing, ((i / side) - (side / 2f)) * Spacing, (float)((random.NextDouble() - 0.5) * 2.0));
    float speed = 0.4f + (float)(random.NextDouble() * 1.6);
    Quaternion start = Quaternion.CreateFromAxisAngle(axis, (float)(random.NextDouble() * Math.Tau));
    bool modeled = i % 4 == 3;

    document.Entities.Add(Entity(
        null,
        Grid,
        at,
        start,
        modeled ? 1f : 0.7f,
        new SceneComponent { Name = "Abyss.CubeGrid.Spin", Fields = [new SceneField("Speed", [speed])] },
        modeled ? PyramidMesh : "Cube",
        modeled ? PyramidMaterial : $"material{i / per}"));
}

string file = Path.Combine(assets, Scene);
Directory.CreateDirectory(Path.GetDirectoryName(file)!);
File.WriteAllText(file, SceneJson.ToJson(document));

// The scene's own identity, and the build that plays it first.
database = AssetDatabase.Open(assets);
var build = new BuildSettings();
build.Scenes.Add(new BuildScene(Scene, database.IdOf(Scene)));
build.Write(game);

Console.WriteLine($"wrote {file}: {document.Entities.Count} entities");
return 0;

// An entity with its transform as far as it differs from where a load starts one, one more component, and
// what it is drawn with, if anything.
static SceneEntity Entity(string? name, int? parent, Vector3 at, Quaternion turned, float scale, SceneComponent component, string? mesh = null, string? material = null)
{
    List<SceneField> fields = [];
    if (at != Vector3.Zero)
    {
        fields.AddRange([new SceneField("translation.x", [at.X]), new SceneField("translation.y", [at.Y]), new SceneField("translation.z", [at.Z])]);
    }

    if (turned != Quaternion.Identity)
    {
        fields.AddRange([new SceneField("rotation.x", [turned.X]), new SceneField("rotation.y", [turned.Y]), new SceneField("rotation.z", [turned.Z]), new SceneField("rotation.w", [turned.W])]);
    }

    if (scale != 1f)
    {
        fields.AddRange([new SceneField("scale.x", [scale]), new SceneField("scale.y", [scale]), new SceneField("scale.z", [scale])]);
    }

    return new SceneEntity
    {
        Name = name,
        Parent = parent,
        Mesh = mesh,
        Material = material,
        Components = [new SceneComponent { Name = "Transform", Fields = fields }, component],
    };
}

// The rotation that points an entity's forward, its -Z, from the eye at the target with +Y up, as Bevy's
// Transform::looking_at does it.
static Quaternion LookingAt(Vector3 eye, Vector3 target)
{
    Vector3 back = Vector3.Normalize(eye - target);
    Vector3 right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, back));
    Vector3 up = Vector3.Cross(back, right);
    return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(
        right.X, right.Y, right.Z, 0f,
        up.X, up.Y, up.Z, 0f,
        back.X, back.Y, back.Z, 0f,
        0f, 0f, 0f, 1f)));
}
