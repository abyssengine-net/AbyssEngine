using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// A key for each of a game's addressable assets and a name for each label, written into it from the
/// assets' sidecars: named by the address, through a folder ticked Addressable too, a model's clips on
/// its own key, each of its kind, so a clip given where a prefab goes does not compile.
/// </summary>
public sealed class AddressGeneratorTests
{
    private const string Assets = @"C:\Game\assets";

    private static (string Path, string Text) Sidecar(string relative, string guid, string? rest = null) =>
        ($@"{Assets}\{relative.Replace('/', '\\')}.abyss", $$"""{ "version": 1, "guid": "{{guid}}"{{(rest is null ? "" : ", " + rest)}} }""");

    /// <summary>The sidecars of a game's assets, what each rule meets once.</summary>
    private static readonly (string Path, string Text)[] Project =
    [
        Sidecar("models/pyramid.gltf", "b612f1ee9f5e49a0b04e2e28e9f37485", """ "address": "pyramid" """),
        Sidecar("models/fox/fox.glb", "fba788ef5f244de79da49a4380a06761", """ "clips": ["Run", "Walk", "Address"], "address": "fox", "labels": ["Animals", "big bosses"] """),
        Sidecar("materials/test.mat", "a52619206bb74fffb33e8d44995bc2ae", """ "address": "materials/test.mat" """),
        Sidecar("scenes/moons.scene", "7feed0ff59764b6994f75977bc3666d3", """ "address": "scenes/moons.scene", "group": "Dlc" """),
        Sidecar("icons/coin.png", "11111111111111111111111111111111", """ "address": "icons/coin.png" """),
        Sidecar("icons/coin.mat", "22222222222222222222222222222222", """ "address": "icons/coin.mat" """),
        Sidecar("enemies", "33333333333333333333333333333333", """ "address": "foes", "labels": ["Hostile"] """),
        Sidecar("enemies/goblin.prefab", "44444444444444444444444444444444", """ "address": "its own, unused inside the folder" """),
        Sidecar("enemies/sprites/goblin.png", "55555555555555555555555555555555"),
        Sidecar("levels/levels.scene", "66666666666666666666666666666666", """ "address": "levels/levels.scene" """),
        Sidecar("16.png", "77777777777777777777777777777777", """ "address": "16.png" """),
        Sidecar("a/one.mat", "88888888888888888888888888888888", """ "address": "one" """),
        Sidecar("b/one.mat", "99999999999999999999999999999999", """ "address": "one" """),
        Sidecar("ui/hud.css", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", """ "address": "ui/hud.css" """),
        Sidecar("audio/hit.wav", "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"),
        Sidecar("broken.mat", "cccccccccccccccccccccccccccccccc", """ "address": "a#b" """),
    ];

    /// <summary>
    /// Each addressable asset has a key of its kind, named by its address - a folder of it a class,
    /// the extension left off - through a folder ticked Addressable as the folder's address and the
    /// path inside it, with its labels; a name another file or its class has takes its kind after it,
    /// one starting with a digit an underscore before it, and of two files with one address the first
    /// by path has it. A model's clips are on its key, a clip named as a key's member taking Clip after
    /// it. What nothing loads by a key, and what is not addressable, has none.
    /// </summary>
    [Fact]
    public void EachAddressableAssetHasAKeyNamedByItsAddress()
    {
        const string code = """
            namespace Space.Game;

            public static class Probe
            {
                public static string Keys()
                {
                    global::Abyss.Core.PrefabAddress pyramid = Addresses.Pyramid;
                    global::Abyss.Core.PrefabAddress fox = Addresses.Fox;
                    global::Abyss.Core.ClipAddress walk = Addresses.Fox.Walk;
                    global::Abyss.Core.MaterialAddress coin = Addresses.Icons.Coin;
                    global::Abyss.Core.ImageAddress coinImage = Addresses.Icons.CoinImage;
                    global::Abyss.Core.SceneAddress moons = Addresses.Scenes.Moons;
                    global::Abyss.Core.PrefabAddress goblin = Addresses.Foes.Goblin;
                    global::Abyss.Core.LabelName animals = Labels.Animals;
                    global::Abyss.Core.LabelName bosses = Labels.BigBosses;
                    return string.Join("|", new[]
                    {
                        pyramid.Address, pyramid.Id.ToString(),
                        fox.Address, walk.Address, Addresses.Fox.Run.Address, Addresses.Fox.AddressClip.Address, walk.Id.ToString(),
                        Addresses.Materials.Test.Address, moons.Address,
                        coin.Address, coinImage.Address,
                        goblin.Address, Addresses.Foes.Sprites.Goblin.Address,
                        Addresses.Levels.LevelsScene.Address, Addresses._16.Address, Addresses.One.Id.ToString(),
                        animals.Name, bosses.Name, Labels.Hostile.Name,
                    });
                }
            }
            """;
        (Compilation output, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run(code, Project);

        Assert.Empty(diagnostics);
        Assert.Empty(output.GetDiagnostics().Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning));
        Assert.DoesNotContain("hud", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("hit", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("its own", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("a#b", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("Dlc", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("Hostile2", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("One2", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("b/one.mat", generated, StringComparison.Ordinal);
        Assert.Equal(
            string.Join("|",
                "pyramid", "b612f1ee9f5e49a0b04e2e28e9f37485",
                "fox", "fox#Walk", "fox#Run", "fox#Address", "fba788ef5f244de79da49a4380a06761",
                "materials/test.mat", "scenes/moons.scene",
                "icons/coin.mat", "icons/coin.png",
                "foes/goblin.prefab", "foes/sprites/goblin.png",
                "levels/levels.scene", "16.png", "88888888888888888888888888888888",
                "Animals", "big bosses", "Hostile"),
            Call(output, "Keys"));
    }

    /// <summary>
    /// A localized asset's key is its default's kind, read from its file: a localized image's an
    /// image's, a localized sound's a sound's, named after the file it was made of with Localized after
    /// it where that file has its name; a localized font, or one whose file names nothing, has none.
    /// </summary>
    [Fact]
    public void ALocalizedAssetsKeyIsOfItsDefaultsKind()
    {
        const string code = """
            namespace Space.Game;

            public static class Probe
            {
                public static global::Abyss.Core.ImageAddress Flag => Addresses.Ui.FlagLocalized;

                public static global::Abyss.Core.ImageAddress Plain => Addresses.Ui.Flag;

                public static global::Abyss.Core.AudioAddress Intro => Addresses.Voices.Intro;
            }
            """;
        (string Path, string Text)[] files =
        [
            Sidecar("ui/flag.png", "11111111111111111111111111111111", """ "address": "ui/flag.png" """),
            Sidecar("ui/flag.localized", "22222222222222222222222222222222", """ "address": "ui/flag.localized" """),
            ($@"{Assets}\ui\flag.localized", """{ "abyssLocalized": 1, "default": "ui/flag.png", "languages": { "ru": "ui/flag-ru.png" } }"""),
            Sidecar("voices/intro.localized", "33333333333333333333333333333333", """ "address": "voices/intro.localized" """),
            ($@"{Assets}\voices\intro.localized", """{ "default": "voices/intro.ogg" }"""),
            Sidecar("fonts/body.localized", "44444444444444444444444444444444", """ "address": "fonts/body.localized" """),
            ($@"{Assets}\fonts\body.localized", """{ "default": "fonts/Inter.ttf" }"""),
            Sidecar("broken.localized", "55555555555555555555555555555555", """ "address": "broken.localized" """),
            ($@"{Assets}\broken.localized", "not json"),
        ];
        (Compilation output, string generated, _) = Run(code, files);

        Assert.Empty(output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        Assert.DoesNotContain("Body", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("Broken", generated, StringComparison.Ordinal);
    }

    /// <summary>A key is of its kind: a clip is no prefab, and a key is no string, so neither compiles where the other is taken.</summary>
    [Fact]
    public void AKeyOfOneKindIsNotTakenForAnother()
    {
        const string code = """
            namespace Space.Game;

            public static class Probe
            {
                private static void Prefab(global::Abyss.Core.PrefabAddress prefab) { }

                private static void Text(string address) { }

                public static void Mistakes()
                {
                    Prefab(Addresses.Fox.Walk);
                    Text(Addresses.Pyramid);
                }
            }
            """;
        (Compilation output, _, _) = Run(code, Project);

        Assert.Equal(2, output.GetDiagnostics().Count(diagnostic => diagnostic.Id == "CS1503"));
    }

    /// <summary>A project that is no game is written nothing; a game with no assets, the three classes with nothing in them.</summary>
    [Fact]
    public void AGameWithNothingAddressableHasItsClassesEmpty()
    {
        (_, string none, _) = Run("namespace Space.Game;", Project, isGame: false);
        Assert.Equal(string.Empty, none);

        (Compilation output, string empty, _) = Run("namespace Space.Game;", [], assets: null);
        Assert.Contains("internal static class Addresses", empty, StringComparison.Ordinal);
        Assert.Contains("internal static class Labels", empty, StringComparison.Ordinal);
        Assert.Contains("internal static class Shaders", empty, StringComparison.Ordinal);
        Assert.DoesNotContain("static readonly", empty, StringComparison.Ordinal);
        Assert.Empty(output.GetDiagnostics().Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning));
    }

    private static string Call(Compilation output, string method)
    {
        using var image = new MemoryStream();
        Assert.True(output.Emit(image).Success);
        var context = new System.Runtime.Loader.AssemblyLoadContext("address-generator", isCollectible: true);
        try
        {
            System.Reflection.Assembly game = context.LoadFromStream(new MemoryStream(image.ToArray()));
            return (string)game.GetType("Space.Game.Probe")!.GetMethod(method)!.Invoke(null, null)!;
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>
    /// A package's keys are public, for the code of the game it is in, and in its namespace; a file
    /// whose address is its path in the package, after the package's id, is named by that path, and
    /// loaded by the whole of it.
    /// </summary>
    [Fact]
    public void APackagesKeysArePublicAndNamedByThePathInIt()
    {
        (Compilation output, string generated, _) = Run(
            "namespace Space.Game;",
            [
                Sidecar("materials/stone.mat", "dddddddddddddddddddddddddddddddd", """ "address": "acme.demo://materials/stone.mat", "labels": ["Stones"] """),
                Sidecar("pebble.png", "eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee", """ "address": "pebble" """),
            ],
            isGame: false,
            isPackage: true);

        Assert.DoesNotContain(output.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        Assert.Contains("public static class Addresses", generated, StringComparison.Ordinal);
        Assert.Contains("public static class Materials", generated, StringComparison.Ordinal);
        Assert.Contains("public static readonly global::Abyss.Core.MaterialAddress Stone = new(\"acme.demo://materials/stone.mat\", \"dddddddddddddddddddddddddddddddd\");", generated, StringComparison.Ordinal);
        Assert.Contains("public static readonly global::Abyss.Core.ImageAddress Pebble = new(\"pebble\", \"eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee\");", generated, StringComparison.Ordinal);
        Assert.Contains("public static readonly global::Abyss.Core.LabelName Stones", generated, StringComparison.Ordinal);
        Assert.Contains("The package's addressable assets", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("internal", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("AcmeDemo", generated, StringComparison.Ordinal);
    }

    /// <summary>
    /// Every shader with an identity has a key, addressable or not, since each is packed: named by its
    /// path in the shaders folder, a game's loaded by that path, a package's after the package's id; a
    /// shader elsewhere, and a sidecar with no identity, has none.
    /// </summary>
    [Fact]
    public void EachShaderHasAKeyNamedByItsPath()
    {
        const string Shaders = @"C:\Game\shaders";
        (string Path, string Text)[] shaders =
        [
            ($@"{Shaders}\glow.wgsl.abyss", """{ "version": 1, "guid": "dab96d3d57fc4bf3838c33b700ef6274" }"""),
            ($@"{Shaders}\water\deep.wgsl.abyss", """{ "version": 1, "guid": "d4cff657c44a4706b4bf02c7d0f4f231" }"""),
            ($@"{Shaders}\nameless.wgsl.abyss", """{ "version": 1 }"""),
            ($@"{Shaders}\notes.txt.abyss", """{ "version": 1, "guid": "ffffffffffffffffffffffffffffffff" }"""),
            Sidecar("stray.wgsl", "12121212121212121212121212121212", """ "address": "stray.wgsl" """),
        ];
        const string code = """
            namespace Space.Game;

            public static class Probe
            {
                public static string Keys()
                {
                    global::Abyss.Core.ShaderAddress glow = Shaders.Glow;
                    return string.Join("|", glow.Address, glow.Id.ToString(), Shaders.Water.Deep.Address);
                }
            }
            """;

        (Compilation output, string generated, _) = Run(code, [.. Project, .. shaders], shaders: Shaders);

        Assert.Empty(output.GetDiagnostics().Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning));
        Assert.Equal("glow.wgsl|dab96d3d57fc4bf3838c33b700ef6274|water/deep.wgsl", Call(output, "Keys"));
        Assert.Contains("internal static class Shaders", generated, StringComparison.Ordinal);
        Assert.Equal(2, generated.Split("global::Abyss.Core.ShaderAddress ").Length - 1);
        Assert.DoesNotContain("Nameless", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("Notes", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("Stray", generated, StringComparison.Ordinal);

        (Compilation package, string written, _) = Run(
            "namespace Space.Game;",
            [($@"C:\Game\packages\acme.demo\shaders\noise.wgsl.abyss", """{ "version": 1, "guid": "abababababababababababababababab" }""")],
            isGame: false,
            assets: null,
            isPackage: true,
            shaders: @"C:\Game\packages\acme.demo\shaders");

        Assert.DoesNotContain(package.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        Assert.Contains("public static class Shaders", written, StringComparison.Ordinal);
        Assert.Contains("public static readonly global::Abyss.Core.ShaderAddress Noise = new(\"acme.demo://noise.wgsl\", \"abababababababababababababababab\");", written, StringComparison.Ordinal);
    }

    /// <summary>
    /// A model's blend shapes have keys under <c>BlendShapes</c> on its own, each by its name, a
    /// <c>BlendShapeKey</c> carrying the shape's name, its place on its mesh (-1 where its meshes
    /// differ) and the model's identity; a name made the same word twice, or one a key inherits,
    /// numbered; and a clip is never named what they are under.
    /// </summary>
    [Fact]
    public void AModelsBlendShapesHaveKeysUnderItsOwn()
    {
        const string Shapes = """
            "blendShapes": [
              { "name": "smile", "index": 0 },
              { "name": "brow-up", "index": 1 },
              { "name": "browUp", "index": -1 },
              { "name": "Equals", "index": 3 }
            ]
            """;
        const string code = """
            namespace Space.Game;

            public static class Probe
            {
                public static string Keys()
                {
                    global::Abyss.Core.BlendShapeKey smile = Addresses.Face.BlendShapes.Smile;
                    var face = Addresses.Face.BlendShapes;
                    return string.Join("|", new[]
                    {
                        smile.Name, smile.Index.ToString(), smile.Model,
                        face.BrowUp.Name, face.BrowUp2.Name, face.BrowUp2.Index.ToString(), face.Equals2.Name,
                        Addresses.Face.BlendShapesClip.Address,
                    });
                }
            }
            """;
        (Compilation output, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run(
            code,
            [Sidecar("models/face.glb", "fa000000000000000000000000000001", $$""" "clips": ["BlendShapes"], {{Shapes}}, "address": "face" """)]);

        Assert.Empty(diagnostics);
        Assert.Empty(output.GetDiagnostics().Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning));
        Assert.Equal(
            string.Join("|", "smile", "0", "fa000000000000000000000000000001", "brow-up", "browUp", "-1", "Equals", "face#BlendShapes"),
            Call(output, "Keys"));
        Assert.Contains("/// <summary>smile, a blend shape of face.</summary>", generated, StringComparison.Ordinal);
    }

    /// <summary>
    /// A model's meshes have keys under <c>Meshes</c> on its own, each part's by its label: a mesh
    /// drawn with one material by the mesh's name, each part of one drawn with several by the mesh's
    /// and the material's - the part's own label where it is drawn with the default - and a mesh named
    /// nothing by its label; a name used twice, or one a key inherits, numbered. A model with meshes
    /// and no clips has a type of its own too, and a clip is never named what its meshes are under.
    /// </summary>
    [Fact]
    public void AModelsMeshesHaveKeysUnderItsOwn()
    {
        const string Parts = """
            "meshes": [
              { "label": "Mesh0/Primitive0", "mesh": "Frame", "material": "Stone" },
              { "label": "Mesh1/Primitive0", "mesh": "Body", "material": "Skin" },
              { "label": "Mesh1/Primitive1", "mesh": "Body", "material": "Cloth" },
              { "label": "Mesh2/Primitive0", "material": "Stone" },
              { "label": "Mesh3/Primitive0", "mesh": "Arm" },
              { "label": "Mesh3/Primitive1", "mesh": "Arm", "material": "Skin" },
              { "label": "Mesh4/Primitive0", "mesh": "Frame", "material": "Stone" },
              { "label": "Mesh5/Primitive0", "mesh": "Equals" }
            ]
            """;
        const string code = """
            namespace Space.Game;

            public static class Probe
            {
                public static string Keys()
                {
                    global::Abyss.Core.MeshAddress frame = Addresses.Door.Meshes.Frame;
                    global::Abyss.Core.PrefabAddress pyramid = Addresses.Pyramid;
                    var door = Addresses.Door.Meshes;
                    return string.Join("|", new[]
                    {
                        frame.Address, frame.Id.ToString(),
                        door.BodySkin.Address, door.BodyCloth.Address, door.Mesh2.Address,
                        door.ArmPrimitive0.Address, door.ArmSkin.Address, door.Frame2.Address, door.Equals2.Address,
                        Addresses.Door.MeshesClip.Address, pyramid.Address, Addresses.Pyramid.Meshes.Pyramid.Address,
                    });
                }
            }
            """;
        (Compilation output, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run(
            code,
            [
                Sidecar("models/door.gltf", "d0000000000000000000000000000001", $$""" "clips": ["Meshes"], {{Parts}}, "address": "door" """),
                Sidecar("models/pyramid.gltf", "b612f1ee9f5e49a0b04e2e28e9f37485", """ "meshes": [{ "label": "Mesh0/Primitive0", "mesh": "Pyramid" }], "address": "pyramid" """),
            ]);

        Assert.Empty(diagnostics);
        Assert.Empty(output.GetDiagnostics().Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning));
        Assert.Equal(
            string.Join("|",
                "door#Mesh0/Primitive0", "d0000000000000000000000000000001",
                "door#Mesh1/Primitive0", "door#Mesh1/Primitive1", "door#Mesh2/Primitive0",
                "door#Mesh3/Primitive0", "door#Mesh3/Primitive1", "door#Mesh4/Primitive0", "door#Mesh5/Primitive0",
                "door#Meshes", "pyramid", "pyramid#Mesh0/Primitive0"),
            Call(output, "Keys"));
        Assert.Contains("/// <summary>Body, drawn with Skin: door#Mesh1/Primitive0.</summary>", generated, StringComparison.Ordinal);
        Assert.Contains("/// <summary>A mesh named nothing, drawn with Stone: door#Mesh2/Primitive0.</summary>", generated, StringComparison.Ordinal);

        (Compilation package, string written, _) = Run(
            "namespace Space.Game;",
            [Sidecar("rock.glb", "eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee", """ "meshes": [{ "label": "Mesh0/Primitive0", "mesh": "Rock" }], "address": "acme.demo://rock.glb" """)],
            isGame: false,
            isPackage: true);
        Assert.DoesNotContain(package.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        Assert.Contains("public sealed class MeshKeys", written, StringComparison.Ordinal);
        Assert.Contains("public global::Abyss.Core.MeshAddress Rock { get; } = new(\"acme.demo://rock.glb#Mesh0/Primitive0\", \"eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee\");", written, StringComparison.Ordinal);
    }

    /// <summary>
    /// A model's materials have keys under <c>Materials</c> on its own, each by its label: named by
    /// its name, or by its label where the model names it nothing, a name two have or one a key
    /// inherits numbered; a model with materials alone has a type of its own, and a clip is never
    /// named what its materials are under.
    /// </summary>
    [Fact]
    public void AModelsMaterialsHaveKeysUnderItsOwn()
    {
        const string code = """
            namespace Space.Game;

            public static class Probe
            {
                public static string Keys()
                {
                    global::Abyss.Core.MaterialAddress stone = Addresses.Door.Materials.Stone;
                    var door = Addresses.Door.Materials;
                    return string.Join("|", new[]
                    {
                        stone.Address, stone.Id.ToString(), door.Material1.Address, door.Stone2.Address, door.GetType2.Address,
                        Addresses.Door.MaterialsClip.Address, Addresses.Door.Meshes.Frame.Address, Addresses.Rock.Materials.Granite.Address,
                    });
                }
            }
            """;
        (Compilation output, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run(
            code,
            [
                Sidecar("models/door.gltf", "d0000000000000000000000000000001", """
                    "clips": ["Materials"],
                    "meshes": [{ "label": "Mesh0/Primitive0", "mesh": "Frame", "material": "Stone" }],
                    "materials": [{ "label": "Material0", "name": "Stone" }, { "label": "Material1" }, { "label": "Material2", "name": "Stone" }, { "label": "Material3", "name": "GetType" }],
                    "address": "door"
                    """),
                Sidecar("models/rock.gltf", "d0000000000000000000000000000002", """ "materials": [{ "label": "Material0", "name": "Granite" }], "address": "rock" """),
            ]);

        Assert.Empty(diagnostics);
        Assert.Empty(output.GetDiagnostics().Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning));
        Assert.Equal(
            string.Join("|",
                "door#Material0", "d0000000000000000000000000000001", "door#Material1", "door#Material2", "door#Material3",
                "door#Materials", "door#Mesh0/Primitive0", "rock#Material0"),
            Call(output, "Keys"));
        Assert.Contains("/// <summary>A material named nothing: door#Material1.</summary>", generated, StringComparison.Ordinal);

        (Compilation package, string written, _) = Run(
            "namespace Space.Game;",
            [Sidecar("rock.glb", "eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee", """ "materials": [{ "label": "Material0", "name": "Granite" }], "address": "acme.demo://rock.glb" """)],
            isGame: false,
            isPackage: true);
        Assert.DoesNotContain(package.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        Assert.Contains("public sealed class MaterialKeys", written, StringComparison.Ordinal);
        Assert.Contains("public global::Abyss.Core.MaterialAddress Granite { get; } = new(\"acme.demo://rock.glb#Material0\", \"eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee\");", written, StringComparison.Ordinal);
    }

    /// <summary>
    /// Where a game compiles the keys its build and the editor write to a file, the generator writes
    /// none; the file is the text the generator would have written, and compiles in its place.
    /// </summary>
    [Fact]
    public void KeysWrittenToAFileAreCompiledInPlaceOfTheGenerators()
    {
        const string code = """
            namespace Space.Game;

            public static class Probe
            {
                public static string Keys() => Addresses.Scenes.Moons.Address + "|" + Labels.Animals.Name;
            }
            """;
        (_, string generated, _) = Run(code, Project);
        (Compilation alone, string none, _) = Run(code, Project, written: true);
        Assert.Empty(none);
        Assert.Contains(alone.GetDiagnostics(), diagnostic => diagnostic.Id == "CS0103");

        string file = AddressesSource.Write(Project.Select(found => (found.Path, (string?)found.Text)), Assets, null, "Space.Game", package: false, packageId: null);
        Assert.Equal(generated, file);
        Compilation together = alone.AddSyntaxTrees(CSharpSyntaxTree.ParseText(file, new CSharpParseOptions(LanguageVersion.Latest)));
        Assert.DoesNotContain(together.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        Assert.Equal("scenes/moons.scene|Animals", Call(together, "Keys"));
    }

    /// <summary>
    /// An address is written as Roslyn writes a literal, whatever it holds: quotes, a backslash,
    /// control characters, a separator, a pair of surrogates whole and one alone, a code point not
    /// assigned.
    /// </summary>
    [Fact]
    public void AnAddressIsWrittenAsRoslynWritesALiteral()
    {
        string odd = "odd \"quoted\" " + (char)0x5C + " " + new string([(char)0x09, (char)0x00, (char)0x07, (char)0x2028, (char)0x2029, (char)0xD83D, (char)0xDE00, (char)0xD800, (char)0x78, (char)0x0378, (char)0x7F]);

        // Every character but a plain one escaped, as JSON says: a serializer would put a replacement
        // character where the surrogate stands alone.
        string json = "\"" + string.Concat(odd.Select(c => c is < ' ' or > '~' or '"' or '\\' ? "\\u" + ((int)c).ToString("x4", System.Globalization.CultureInfo.InvariantCulture) : c.ToString())) + "\"";
        string file = AddressesSource.Write(
            [Sidecar("odd.png", "dddddddddddddddddddddddddddddddd", $$""" "address": {{json}} """)],
            Assets,
            null,
            "Space.Game",
            package: false,
            packageId: null);
        Assert.Contains($"new({SymbolDisplay.FormatLiteral(odd, quote: true)}, ", file, StringComparison.Ordinal);
    }

    private static (Compilation Output, string Generated, IReadOnlyList<Diagnostic> Diagnostics) Run(
        string source,
        IReadOnlyList<(string Path, string Text)> files,
        bool isGame = true,
        string? assets = Assets,
        bool isPackage = false,
        string? shaders = null,
        bool written = false)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "AddressGeneratorTests",
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var global = new Dictionary<string, string> { ["build_property.RootNamespace"] = "Space.Game" };
        if (isGame)
        {
            global["build_property.AbyssGame"] = "true";
        }

        if (isPackage)
        {
            global["build_property.AbyssPackage"] = "true";
            global["build_property.AbyssPackageId"] = "acme.demo";
        }

        if (assets is not null)
        {
            global["build_property.AbyssAssets"] = assets;
        }

        if (shaders is not null)
        {
            global["build_property.AbyssShaders"] = shaders;
        }

        if (written)
        {
            global["build_property.AbyssAddressesWritten"] = "true";
        }

        GeneratorDriver driver = CSharpGeneratorDriver
            .Create(
                [new AddressGenerator().AsSourceGenerator()],
                [.. files.Select(file => (AdditionalText)new File(file.Path, file.Text))],
                optionsProvider: new Options(global))
            .RunGeneratorsAndUpdateCompilation(compilation, out Compilation output, out _);
        GeneratorRunResult run = driver.GetRunResult().Results.Single();
        return (output, string.Join("\n", run.GeneratedSources.Select(found => found.SourceText.ToString())), run.Diagnostics);
    }

    private static readonly MetadataReference[] MetadataReferences = BuildReferences();

    private static MetadataReference[] BuildReferences()
    {
        _ = typeof(Abyss.Core.PrefabAddress).Assembly;

        return [.. AppDomain.CurrentDomain
            .GetAssemblies()
            .Where(assembly => !assembly.IsDynamic && assembly.Location.Length > 0)
            .Select(assembly => MetadataReference.CreateFromFile(assembly.Location))];
    }

    private sealed class File(string path, string text) : AdditionalText
    {
        public override string Path { get; } = path;

        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(text);
    }

    private sealed class Options(Dictionary<string, string> global) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Values(global);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => new Values([]);

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => new Values([]);
    }

    private sealed class Values(Dictionary<string, string> values) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value) => values.TryGetValue(key, out value);
    }
}
