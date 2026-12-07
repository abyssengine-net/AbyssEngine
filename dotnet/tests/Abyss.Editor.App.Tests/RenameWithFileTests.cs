using System.Runtime.InteropServices;
using System.Text;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// A component renamed by renaming its file in the Project panel (<see cref="ComponentRenames"/>):
/// what a file declares, which renames it asks for, its struct renamed throughout the game's C#
/// by Roslyn, and its scenes rewritten.
/// </summary>
public sealed class RenameWithFileTests : IDisposable
{
    /// <summary>The component's file, as the sample's is, after the panel renamed it Bobbing.cs.</summary>
    private const string Component = """
        using System.Runtime.InteropServices;
        using Abyss.Core;

        namespace Game;

        /// <summary>Bobs; see <see cref="Wobble"/>.</summary>
        [AbyssComponent]
        [StructLayout(LayoutKind.Sequential)]
        public partial struct Wobble
        {
            public float Height;
        }

        /// <summary>What moves it.</summary>
        public static class Wobbling
        {
            public static string Name(ComponentType<Wobble> wobble) => "Wobble";
        }

        /// <summary>Something else, with a member that only reads the same.</summary>
        public sealed class Toy
        {
            public int Wobble() => 1;
        }

        """;

    /// <summary>What registers it, as the sample's Program.cs does.</summary>
    private const string Registers = """
        using Abyss.Core;

        namespace Game;

        internal static class Program
        {
            private static void Main()
            {
                using World world = World.Create();

                // Wobble, in a comment, keeps its name.
                ComponentType<Wobble> wobble = Wobble.Register(world);
                string said = nameof(Wobble);
            }
        }

        """;

    private static readonly ComponentFieldSpec[] Height = [new("Height", 0, FieldKind.F32, 1)];

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-rename-{Guid.NewGuid():N}");

    public RenameWithFileTests() => Directory.CreateDirectory(_game);

    public void Dispose() => Directory.Delete(_game, recursive: true);

    /// <summary>
    /// A file declares each struct marked <c>[AbyssComponent]</c>, however the attribute is
    /// written, with the name the attribute gives it; not a struct unmarked or marked otherwise,
    /// and not a class.
    /// </summary>
    [Fact]
    public void AFileDeclaresItsMarkedStructs()
    {
        Assert.Equal([new DeclaredComponent("Wobble", "Game.Wobble")], ComponentRenames.Declared(Component));

        const string several = """
            [Abyss.Core.AbyssComponentAttribute] public partial struct Spin { public float Speed; }
            [AbyssComponent(Name = "Lift")] partial struct Bob { }
            public struct Plain { }
            [StructLayout(LayoutKind.Sequential)] public struct Laid { }
            [AbyssComponent] public partial class NotAStruct { }
            public static class Outer { [global::Abyss.Core.AbyssComponent] public partial struct Inner { } }
            [AbyssComponent(Name = "")] partial struct Unnamed { }
            """;

        Assert.Equal(
            [new("Spin", "Spin"), new("Bob", "Lift"), new("Inner", "Outer.Inner"), new DeclaredComponent("Unnamed", "Unnamed")],
            ComponentRenames.Declared(several));

        Assert.Empty(ComponentRenames.Declared(Registers));
    }

    /// <summary>
    /// A file named as its one component asks for it to be renamed with it: its struct and what a
    /// scene calls it, and the name asked about is the one it had.
    /// </summary>
    [Fact]
    public void AFileNamedAsItsComponentRenamesIt()
    {
        List<(string, string)> asked = [];
        ComponentRenamePlan? plan = ComponentRenames.Plan("scripts/Wobble.cs", "scripts/Bobbing.cs", Component, (was, now) =>
        {
            asked.Add((was, now));
            return null;
        });

        Assert.Equal(new ComponentRenamePlan("scripts/Bobbing.cs", new("Wobble", "Game.Wobble"), new("Bobbing", "Game.Bobbing"), null), plan);
        Assert.Equal([("Game.Wobble", "Game.Bobbing")], asked);
    }

    /// <summary>
    /// A component a scene calls by the name its attribute gives it keeps that name: only its
    /// struct is renamed, and nothing is asked about the name.
    /// </summary>
    [Fact]
    public void ANameTheAttributeGivesIsKept()
    {
        const string named = "[AbyssComponent(Name = \"Bob\")] public partial struct Wobble { }";

        ComponentRenamePlan? plan = ComponentRenames.Plan("Wobble.cs", "Bobbing.cs", named, (_, _) => throw new InvalidOperationException("not asked"));

        Assert.Equal(new ComponentRenamePlan("Bobbing.cs", new("Wobble", "Bob"), new("Bobbing", "Bob"), null), plan);
    }

    /// <summary>
    /// Nothing is asked of a file that is not C# before and after, or that declares no component and
    /// no type named after it.
    /// </summary>
    [Fact]
    public void NothingIsAskedOfAFileWithNoComponent()
    {
        Assert.Null(ComponentRenames.Plan("Wobble.cs", "Wobble.txt", Component, (_, _) => null));
        Assert.Null(ComponentRenames.Plan("Wobble.txt", "Wobble.cs", Component, (_, _) => null));
        Assert.Null(ComponentRenames.Plan("Main.cs", "Start.cs", Registers, (_, _) => null));
        Assert.NotNull(ComponentRenames.Plan("Wobble.CS", "Bobbing.Cs", Component, (_, _) => null));
    }

    /// <summary>
    /// A component keeps its name, and says why, when its file declares two or more, when it is not
    /// named as its file, when the new name cannot be a struct's, and when another component has it.
    /// </summary>
    [Fact]
    public void AComponentKeepsItsNameAndSaysWhy()
    {
        const string two = "[AbyssComponent] partial struct Wobble { } [AbyssComponent(Name = \"Lift\")] partial struct Spin { }";
        Assert.Equal(
            "Bobbing.cs declares 2 components, Wobble and Lift, so none is renamed with it: only a file declaring one component renames it",
            ComponentRenames.Plan("Wobble.cs", "Bobbing.cs", two, (_, _) => null)?.Why);

        Assert.Equal(
            "Game.Wobble, the component in Bobbing.cs, keeps its name: a component is renamed with its file only when they are named alike",
            ComponentRenames.Plan("Bob.cs", "Bobbing.cs", Component, (_, _) => null)?.Why);

        Assert.Equal(
            "Game.Wobble keeps its name: 'my bob' cannot be a struct's name",
            ComponentRenames.Plan("Wobble.cs", "my bob.cs", Component, (_, _) => null)?.Why);
        Assert.Equal(
            "Game.Wobble keeps its name: 'class' cannot be a struct's name",
            ComponentRenames.Plan("Wobble.cs", "class.cs", Component, (_, _) => null)?.Why);

        static string? Orbit(string was, string now) => now == "Game.Orbit" ? "a component is called Game.Orbit already" : null;
        Assert.Equal(
            "Game.Wobble keeps its name: a component is called Game.Orbit already",
            ComponentRenames.Plan("Wobble.cs", "Orbit.cs", Component, Orbit)?.Why);
        Assert.Null(ComponentRenames.Plan("Wobble.cs", "Spin.cs", Component, Orbit)?.Why);
    }

    /// <summary>
    /// A file declaring no component renames the type named after it, which no scene names, wherever
    /// the game means it; not a partial one, which another file or the source generator declares too,
    /// as a UI document's class is, nor one inside another type; and not to a name no type can have.
    /// </summary>
    [Fact]
    public async Task ATypeNamedAsItsFileIsRenamedWithIt()
    {
        ComponentRenamePlan plan = ComponentRenames.Plan("Program.cs", "Main.cs", Registers, (_, _) => null)!;
        Assert.False(plan.Component);
        Assert.Null(plan.Why);
        Assert.Equal((new DeclaredComponent("Program", "Game.Program"), new DeclaredComponent("Main", "Game.Main")), (plan.Was, plan.Now));
        Assert.Equal("Game.Program keeps its name: 'class' cannot be a type's name", ComponentRenames.Plan("Program.cs", "class.cs", Registers, (_, _) => null)?.Why);
        Assert.Null(ComponentRenames.Plan("Menu.cs", "Pause.cs", "namespace Game; public partial class Menu { }", (_, _) => null));
        Assert.Null(ComponentRenames.Plan("Inner.cs", "Outer.cs", "class Holder { class Inner { } }", (_, _) => null));

        string bag = Script("scripts/Bag.cs", "namespace Game;\n\npublic class Inventory\n{\n    public static Inventory Made() => new();\n}\n");
        string user = Script("scripts/User.cs", "namespace Game;\n\nclass User { Inventory held = Inventory.Made(); }\n");

        ComponentRenamed renamed = await Rename("Inventory.cs", bag);

        Assert.Null(renamed.Why);
        Assert.Equal([bag, user], renamed.Scripts);
        Assert.Equal("namespace Game;\n\npublic class Bag\n{\n    public static Bag Made() => new();\n}\n", File.ReadAllText(bag));
        Assert.Equal("namespace Game;\n\nclass User { Bag held = Bag.Made(); }\n", File.ReadAllText(user));
    }

    /// <summary>
    /// What a new script names after its component is renamed with it wherever the game means it - the
    /// class holding its system, the system's method and what it calls the component, each call of what
    /// the source generator adds the system with, and the plugin, the assembly's attribute's too - so the
    /// file is as a script made with the new name; a call of another class's method reading the same is
    /// left, and so is a type the developer named otherwise, with what it holds.
    /// </summary>
    [Fact]
    public async Task WhatAScriptNamesAfterItsComponentIsRenamedWithIt()
    {
        string lift = Script("scripts/Lift.cs", CSharpScript.Text("Game", "Mover", NewScriptKind.ComponentSystemAndPlugin));
        string other = Script("scripts/Other.cs", """
            namespace Game;

            static class Other
            {
                static void Build(Abyss.Core.Schedule schedule)
                {
                    MoverSystem.AddUpdateMover(schedule, schedule.World.Transform(), schedule.World.Component<Mover>());
                    Elsewhere.AddUpdateMover();
                    _ = new MoverPlugin();
                }
            }

            static class Elsewhere
            {
                public static void AddUpdateMover() { }
            }

            """);

        ComponentRenamed renamed = await Rename("Mover.cs", lift);

        Assert.Null(renamed.Why);
        Assert.Equal(CSharpScript.Text("Game", "Lift", NewScriptKind.ComponentSystemAndPlugin), File.ReadAllText(lift));
        string said = File.ReadAllText(other);
        Assert.Contains("LiftSystem.AddUpdateLift(schedule, schedule.World.Transform(), schedule.World.Component<Lift>());", said, StringComparison.Ordinal);
        Assert.Contains("Elsewhere.AddUpdateMover();", said, StringComparison.Ordinal);
        Assert.Contains("_ = new LiftPlugin();", said, StringComparison.Ordinal);

        // A system the developer named otherwise keeps its name, and its method and adder theirs.
        string spin = Script("scripts/Turn.cs", CSharpScript.Text("Game", "Spin", NewScriptKind.ComponentSystemAndPlugin).Replace("SpinSystem", "Turning", StringComparison.Ordinal));
        Assert.Null((await Rename("Spin.cs", spin)).Why);
        string turned = File.ReadAllText(spin);
        Assert.Contains("public static partial class Turning", turned, StringComparison.Ordinal);
        Assert.Contains("private static void UpdateSpin(ref Transform transform, in Turn spin, in SystemContext context)", turned, StringComparison.Ordinal);
        Assert.Contains("Turning.AddUpdateSpin(schedule, world.Transform(), world.Component<Turn>());", turned, StringComparison.Ordinal);
        Assert.Contains("public sealed class TurnPlugin : IPlugin", turned, StringComparison.Ordinal);
    }

    /// <summary>
    /// A rename whose plugin would take a name another of the game's types has is not made, the
    /// component's included, and says the first error it would bring.
    /// </summary>
    [Fact]
    public async Task ARenameWhosePluginsNameIsTakenIsNotMade()
    {
        string made = CSharpScript.Text("Game", "Mover", NewScriptKind.ComponentSystemAndPlugin);
        string lift = Script("scripts/Lift.cs", made);
        Script("scripts/Taken.cs", "namespace Game;\n\nclass LiftPlugin { }\n");

        ComponentRenamed renamed = await Rename("Mover.cs", lift);

        Assert.Equal(
            $"Game.Mover keeps its name: calling it Lift would stop {Path.GetFileName(_game)} building: The namespace 'Game' already contains a definition for 'LiftPlugin'",
            renamed.Why);
        Assert.Equal(made, File.ReadAllText(lift));
    }

    /// <summary>
    /// The struct is renamed everywhere the game's C# means it - its declaration, a reference in a
    /// doc comment, a type argument, another file's call and <c>nameof</c>, and a file whose name
    /// starts with a dot, which the SDK builds - and nowhere it only reads the same: a string, a
    /// comment, another type's member, the files a build writes or a hidden folder holds, and a
    /// package's, which are its own project's.
    /// </summary>
    [Fact]
    public async Task TheStructIsRenamedWhereverItIsMeant()
    {
        string bobbing = Script("scripts/Bobbing.cs", Component);
        string program = Script("scripts/Program.cs", Registers);
        string built = Script("obj/Debug/Game.g.cs", "class Generated { Game.Wobble wobble; }");
        string hidden = Script(".vs/Scratch.cs", "class Scratch { Game.Wobble wobble; }");
        string package = Script("packages/acme.demo/scripts/Mention.cs", "class Mention { Game.Wobble wobble; }");
        string dotted = Script("scripts/.Dotted.cs", "class Dotted { Game.Wobble wobble; }");

        ComponentRenamed renamed = await Rename("Wobble.cs", bobbing);

        Assert.Null(renamed.Why);
        Assert.Equal([dotted, bobbing, program], renamed.Scripts);
        Assert.Equal(
            Component
                .Replace("<see cref=\"Wobble\"/>", "<see cref=\"Bobbing\"/>", StringComparison.Ordinal)
                .Replace("partial struct Wobble", "partial struct Bobbing", StringComparison.Ordinal)
                .Replace("ComponentType<Wobble>", "ComponentType<Bobbing>", StringComparison.Ordinal),
            File.ReadAllText(bobbing));
        Assert.Equal(
            Registers
                .Replace("ComponentType<Wobble> wobble = Wobble.Register", "ComponentType<Bobbing> wobble = Bobbing.Register", StringComparison.Ordinal)
                .Replace("nameof(Wobble)", "nameof(Bobbing)", StringComparison.Ordinal),
            File.ReadAllText(program));
        Assert.Equal("class Dotted { Game.Bobbing wobble; }", File.ReadAllText(dotted));
        Assert.Equal("class Generated { Game.Wobble wobble; }", File.ReadAllText(built));
        Assert.Equal("class Scratch { Game.Wobble wobble; }", File.ReadAllText(hidden));
        Assert.Equal("class Mention { Game.Wobble wobble; }", File.ReadAllText(package));
    }

    /// <summary>
    /// A package's component renamed with its file is renamed in its package's code, in the code
    /// of a package that needs it and in the game's, each a project of its own as their builds have
    /// them; not in a package that has a type of the same name of its own; and in every scene and
    /// prefab that names it, the game's and its packages'.
    /// </summary>
    [Fact]
    public async Task APackagesComponentIsRenamedInEveryProjectThatUsesIt()
    {
        Script("packages/acme.zest/package.json", """{ "abyssPackage": 1, "id": "acme.zest", "version": "1.0.0", "namespace": "Acme.Zesty" }""");
        Script("packages/acme.demo/package.json", """{ "abyssPackage": 1, "id": "acme.demo", "version": "1.0.0", "dependencies": { "acme.zest": "^1.0" } }""");
        Script("packages/acme.other/package.json", """{ "abyssPackage": 1, "id": "acme.other", "version": "1.0.0" }""");
        string tang = Script("packages/acme.zest/scripts/Tang.cs", """
            using Abyss.Core;

            namespace Acme.Zesty;

            [AbyssComponent]
            public partial struct Zest { public float Amount; }
            """);
        string demo = Script("packages/acme.demo/scripts/Spin.cs", "namespace Acme.Demo; public class Uses { public Acme.Zesty.Zest Taste; }");
        string program = Script("scripts/Program.cs", "namespace Game; public class Uses { public Acme.Zesty.Zest Taste; }");
        string other = Script("packages/acme.other/scripts/Zest.cs", "namespace Acme.Other; public struct Zest { }");

        ComponentRenamed renamed = await Rename("Zest.cs", tang);

        Assert.Null(renamed.Why);
        Assert.Equal((new DeclaredComponent("Zest", "Acme.Zesty.Zest"), new DeclaredComponent("Tang", "Acme.Zesty.Tang")), (renamed.Plan.Was, renamed.Plan.Now));
        Assert.Equal([demo, tang, program], renamed.Scripts);
        Assert.Contains("public partial struct Tang", File.ReadAllText(tang), StringComparison.Ordinal);
        Assert.Equal("namespace Acme.Demo; public class Uses { public Acme.Zesty.Tang Taste; }", File.ReadAllText(demo));
        Assert.Equal("namespace Game; public class Uses { public Acme.Zesty.Tang Taste; }", File.ReadAllText(program));
        Assert.Equal("namespace Acme.Other; public struct Zest { }", File.ReadAllText(other));

        SceneDocument Naming(string component)
        {
            var scene = new SceneDocument();
            scene.Entities.Add(new SceneEntity { Components = [new SceneComponent { Name = component, Fields = [new SceneField("Amount", [1])] }] });
            return scene;
        }

        string level = Save(Path.Combine(_game, "assets"), "levels/one.scene", Naming("Acme.Zesty.Zest"));
        string prop = Save(Path.Combine(_game, "packages", "acme.demo", "assets"), "props/jar.prefab", Naming("Acme.Zesty.Zest"));
        string untouched = Save(Path.Combine(_game, "packages", "acme.other", "assets"), "zest.scene", Naming("Acme.Other.Zest"));

        ScenesRenamed scenes = ComponentRenames.RenameInScenes(_game, Path.Combine(_game, "assets"), renamed.Plan.Was, renamed.Plan.Now);

        Assert.Equal(["levels/one.scene", "props/jar.prefab"], scenes.Rewritten);
        Assert.Equal("Acme.Zesty.Tang", Assert.Single(Assert.Single(SceneJson.Parse(File.ReadAllText(level)).Entities).Components).Name);
        Assert.Equal("Acme.Zesty.Tang", Assert.Single(Assert.Single(SceneJson.Parse(File.ReadAllText(prop)).Entities).Components).Name);
        Assert.Equal("Acme.Other.Zest", Assert.Single(Assert.Single(SceneJson.Parse(File.ReadAllText(untouched)).Entities).Components).Name);
    }

    /// <summary>
    /// A file is written back as it was but for the name: a byte order mark kept, or left out,
    /// Windows line ends kept, UTF-16 in either byte order kept, and a file in an eight-bit code
    /// page kept byte for byte.
    /// </summary>
    [Fact]
    public async Task AFileIsWrittenBackInItsOwnEncoding()
    {
        string bobbing = Script("scripts/Bobbing.cs", Component);
        string program = Path.Combine(_game, "scripts", "Program.cs");
        File.WriteAllText(program, Registers.ReplaceLineEndings("\r\n"), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        // "Качается" in Windows-1251, which is not UTF-8.
        byte[] russian = [0xCA, 0xE0, 0xF7, 0xE0, 0xE5, 0xF2, 0xF1, 0xFF];
        string legacy = Path.Combine(_game, "scripts", "Legacy.cs");
        File.WriteAllBytes(legacy, [.. "namespace Game; // "u8, .. russian, .. "\nstatic class Legacy { static Wobble Made; }\n"u8]);

        // UTF-16, which Visual Studio can be set to save in, in both byte orders.
        string little = Path.Combine(_game, "scripts", "Little.cs");
        string big = Path.Combine(_game, "scripts", "Big.cs");
        File.WriteAllText(little, "namespace Game; static class Little { static Wobble Made; }\n", new UnicodeEncoding(bigEndian: false, byteOrderMark: true));
        File.WriteAllText(big, "namespace Game; static class Big { static Wobble Made; }\n", new UnicodeEncoding(bigEndian: true, byteOrderMark: true));

        ComponentRenamed renamed = await Rename("Wobble.cs", bobbing);

        Assert.Null(renamed.Why);
        Assert.Equal([big, bobbing, legacy, little, program], renamed.Scripts);
        Assert.False(File.ReadAllBytes(bobbing) is [0xEF, 0xBB, 0xBF, ..]);
        Assert.True(File.ReadAllBytes(program) is [0xEF, 0xBB, 0xBF, ..]);
        Assert.Contains("\r\n        ComponentType<Bobbing> wobble = Bobbing.Register(world);\r\n", File.ReadAllText(program), StringComparison.Ordinal);
        Assert.Equal([.. "namespace Game; // "u8, .. russian, .. "\nstatic class Legacy { static Bobbing Made; }\n"u8], File.ReadAllBytes(legacy));
        Assert.Equal([0xFF, 0xFE, .. Encoding.Unicode.GetBytes("namespace Game; static class Little { static Bobbing Made; }\n")], File.ReadAllBytes(little));
        Assert.Equal([0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes("namespace Game; static class Big { static Bobbing Made; }\n")], File.ReadAllBytes(big));
    }

    /// <summary>
    /// A rename that would stop the game building is not made, and says the first error it would
    /// bring: here, a name another of the game's types has, in a file that has an error of that
    /// kind already, on another line.
    /// </summary>
    [Fact]
    public async Task ARenameThatWouldNotBuildIsNotMade()
    {
        const string twice = "class Twice { }\nclass Twice { }\n";
        string toy = Script("scripts/Toy.cs", Component + twice);
        string program = Script("scripts/Program.cs", Registers);

        // And errors in another file on the lines the rename's would be on, which are not its.
        Script("scripts/Other.cs", string.Concat(Enumerable.Range(0, 30).Select(line => $"class Other{line} : Missing{line} {{ }}\n")));

        ComponentRenamed duplicate = await Rename("Wobble.cs", toy);

        Assert.Equal(
            $"Game.Wobble keeps its name: calling it Toy would stop {Path.GetFileName(_game)} building: The namespace 'Game' already contains a definition for 'Toy'",
            duplicate.Why);
        Assert.Empty(duplicate.Scripts);
        Assert.Equal(Component + twice, File.ReadAllText(toy));
        Assert.Equal(Registers, File.ReadAllText(program));
    }

    /// <summary>
    /// A name that would hide a type the game uses is given all the same, with that type's
    /// namespace written out where it is used, so it goes on meaning what it meant: Roslyn's
    /// rename, as Visual Studio's is.
    /// </summary>
    [Fact]
    public async Task ANameThatHidesATypeWritesThatTypeOut()
    {
        string world = Script("scripts/World.cs", Component);
        string program = Script("scripts/Program.cs", Registers);

        ComponentRenamed renamed = await Rename("Wobble.cs", world);

        Assert.Null(renamed.Why);
        Assert.Contains("using Abyss.Core.World world = Abyss.Core.World.Create();", File.ReadAllText(program), StringComparison.Ordinal);
        Assert.Contains("ComponentType<World> wobble = World.Register(world);", File.ReadAllText(program), StringComparison.Ordinal);
    }

    /// <summary>A plan that says why not is not carried out, and a struct not found renames nothing.</summary>
    [Fact]
    public async Task NothingIsRenamedWithoutItsStruct()
    {
        string bobbing = Script("scripts/Bobbing.cs", Component);
        var refused = new ComponentRenamePlan(bobbing, new("Wobble", "Wobble"), new("Bobbing", "Bobbing"), "not this one");
        Assert.Equal(new ComponentRenamed(refused, [], "not this one"), await ComponentRenames.Rename(_game, refused, ComponentRenames.References(null)));

        var elsewhere = new ComponentRenamePlan(Path.Combine(_game, "Nowhere.cs"), new("Wobble", "Wobble"), new("Bobbing", "Bobbing"), null);
        Assert.Equal("Wobble keeps its name: its struct was not found in Nowhere.cs", (await ComponentRenames.Rename(_game, elsewhere, ComponentRenames.References(null))).Why);
        Assert.Equal(Component, File.ReadAllText(bobbing));
    }

    /// <summary>
    /// Every scene and prefab naming the component names it as it is now, on an entity and in an
    /// instance's overrides, an instance's added inside it included, in name order among the rest;
    /// an entity or a field of the same name is left alone, as is a scene that does not name it.
    /// </summary>
    [Fact]
    public void TheScenesNameItAsItIsNow()
    {
        string assets = Path.Combine(_game, "assets");
        var scene = new SceneDocument();
        scene.Entities.Add(new SceneEntity
        {
            Name = "Wobble",
            Components =
            [
                new SceneComponent { Name = "Orbit", Fields = [new SceneField("Wobble", [2])] },
                new SceneComponent { Name = "Wobble", Fields = [new SceneField("Height", [0.25])] },
            ],
        });
        scene.Entities.Add(new SceneEntity
        {
            Prefab = "bobber",
            Overrides =
            [
                new SceneOverride { Id = 7, Components = [new SceneComponent { Name = "Wobble", Fields = [new SceneField("Height", [1])] }] },
                new SceneOverride
                {
                    Id = 8,
                    Parent = 7,
                    Prefab = "bobber",
                    Overrides = [new SceneOverride { Id = 7, Components = [new SceneComponent { Name = "Wobble", Fields = [new SceneField("Height", [2])] }] }],
                },
            ],
        });

        string levels = Save(assets, "levels/one.scene", scene);
        string untouched = Save(assets, "levels/two.scene", new SceneDocument());
        File.SetLastWriteTimeUtc(untouched, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        string hidden = Save(assets, ".cache/three.scene", scene);

        ScenesRenamed renamed = ComponentRenames.RenameInScenes(assets, "Wobble", "Bobbing");

        Assert.Equal(["levels/one.scene"], renamed.Rewritten);
        Assert.Empty(renamed.Notes);

        SceneDocument read = SceneJson.Parse(File.ReadAllText(levels));
        Assert.Equal("Wobble", read.Entities[0].Name);
        Assert.Equal(["Bobbing", "Orbit"], read.Entities[0].Components.Select(component => component.Name));
        Assert.Equal("Wobble", read.Entities[0].Components[1].Fields[0].Name);
        Assert.Equal([0.25], read.Entities[0].Components[0].Fields[0].Values);
        Assert.Equal("Bobbing", Assert.Single(read.Entities[1].Overrides[0].Components).Name);
        Assert.Equal("Bobbing", Assert.Single(Assert.Single(read.Entities[1].Overrides[1].Overrides).Components).Name);

        Assert.Equal(new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc), File.GetLastWriteTimeUtc(untouched));
        Assert.Contains("\"Wobble\": {", File.ReadAllText(hidden), StringComparison.Ordinal);
    }

    /// <summary>
    /// Where an entity holds both names they are one component, the new name's fields first; and a
    /// scene that cannot be read still names it as it was, and says so, where one that does not
    /// name it is not read at all.
    /// </summary>
    [Fact]
    public void BothNamesOnOneEntityAreOneComponent()
    {
        string assets = Path.Combine(_game, "assets");
        var scene = new SceneDocument();
        scene.Entities.Add(new SceneEntity
        {
            Components =
            [
                new SceneComponent { Name = "Bobbing", Fields = [new SceneField("Height", [1])] },
                new SceneComponent { Name = "Wobble", Fields = [new SceneField("Height", [0.25]), new SceneField("Speed", [3])] },
            ],
        });

        string both = Save(assets, "both.scene", scene);
        string broken = Path.Combine(assets, "broken.scene");
        File.WriteAllText(broken, "{ \"Wobble\": ");

        // Broken too, but naming something else: not read, so nothing to say.
        File.WriteAllText(Path.Combine(assets, "unrelated.scene"), "{ \"Orbit\": ");

        ScenesRenamed renamed = ComponentRenames.RenameInScenes(assets, "Wobble", "Bobbing");

        Assert.Equal(["both.scene"], renamed.Rewritten);
        SceneComponent one = Assert.Single(SceneJson.Parse(File.ReadAllText(both)).Entities[0].Components);
        Assert.Equal([("Height", 1d), ("Speed", 3d)], one.Fields.Select(field => (field.Name, field.Values[0])));

        string note = Assert.Single(renamed.Notes);
        Assert.StartsWith("broken.scene still names Wobble, since it could not be rewritten: ", note, StringComparison.Ordinal);
        Assert.Equal("{ \"Wobble\": ", File.ReadAllText(broken));
    }

    /// <summary>
    /// A scene is rewritten in its own line ends, with its last one, and with its byte order mark,
    /// as a checkout on Windows may have given it: only the name changes.
    /// </summary>
    [Fact]
    public void AScenesLineEndsAreKept()
    {
        string assets = Path.Combine(_game, "assets");
        var scene = new SceneDocument();
        scene.Entities.Add(new SceneEntity { Components = [new SceneComponent { Name = "Wobble", Fields = [new SceneField("Height", [1])] }] });

        string file = Path.Combine(assets, "windows.scene");
        Directory.CreateDirectory(assets);
        string json = SceneJson.ToJson(scene).ReplaceLineEndings("\r\n") + "\r\n";
        File.WriteAllText(file, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        Assert.Equal(["windows.scene"], ComponentRenames.RenameInScenes(assets, "Wobble", "Bobbing").Rewritten);

        byte[] expected = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(json.Replace("\"Wobble\"", "\"Bobbing\"", StringComparison.Ordinal))];
        Assert.Equal(expected, File.ReadAllBytes(file));
    }

    /// <summary>
    /// The Orbit sample's Wobble renamed Hovering with its file, and back: its two scripts name
    /// Hovering wherever they meant the struct and nowhere else, its scene names it on every
    /// pyramid that had it, and renamed back, all three are what they were, byte for byte.
    /// </summary>
    [Fact]
    public async Task TheSampleRenamedAndBackIsAsItWas()
    {
        string sample = Path.Combine(Repository(), "dotnet", "samples", "Abyss.Orbit");
        string scripts = Path.Combine(_game, "scripts");
        string scenes = Path.Combine(_game, "assets", "scenes");
        Directory.CreateDirectory(scripts);
        Directory.CreateDirectory(scenes);

        byte[] wobble = File.ReadAllBytes(Path.Combine(sample, "scripts", "Wobble.cs"));
        byte[] program = File.ReadAllBytes(Path.Combine(sample, "scripts", "Program.cs"));
        byte[] scene = File.ReadAllBytes(Path.Combine(sample, "assets", "scenes", "orbit.scene"));
        File.WriteAllBytes(Path.Combine(scripts, "Hovering.cs"), wobble);
        File.WriteAllBytes(Path.Combine(scripts, "Program.cs"), program);
        File.WriteAllBytes(Path.Combine(scenes, "orbit.scene"), scene);

        ComponentRenamed there = await Rename("Wobble.cs", Path.Combine(scripts, "Hovering.cs"));
        Assert.Null(there.Why);
        Assert.Equal(["scenes/orbit.scene"], ComponentRenames.RenameInScenes(Path.Combine(_game, "assets"), there.Plan.Was, there.Plan.Now).Rewritten);

        // Every Wobble but the system's name, which is a string.
        string Meant(byte[] text) => System.Text.RegularExpressions.Regex.Replace(Encoding.UTF8.GetString(text), "\\bWobble\\b", "Hovering")
            .Replace("schedule.Add(\"Hovering\"", "schedule.Add(\"Wobble\"", StringComparison.Ordinal);
        Assert.Equal(Meant(wobble), File.ReadAllText(Path.Combine(scripts, "Hovering.cs")));
        Assert.Equal(Meant(program), File.ReadAllText(Path.Combine(scripts, "Program.cs")));
        Assert.Contains("schedule.Add(\"Wobble\"", File.ReadAllText(Path.Combine(scripts, "Hovering.cs")), StringComparison.Ordinal);

        bool Wobbles(SceneComponent component) => component.Name == there.Plan.Was.Name;
        int wobbling = SceneJson.Parse(Encoding.UTF8.GetString(scene)).Entities.Count(entity => entity.Components.Exists(Wobbles));
        SceneDocument renamed = SceneJson.Parse(File.ReadAllText(Path.Combine(scenes, "orbit.scene")));
        Assert.True(wobbling > 0);
        Assert.Equal(wobbling, renamed.Entities.Count(entity => entity.Components.Exists(component => component.Name == there.Plan.Now.Name)));
        Assert.DoesNotContain(renamed.Entities, entity => entity.Components.Exists(Wobbles));

        File.Move(Path.Combine(scripts, "Hovering.cs"), Path.Combine(scripts, "Wobble.cs"));
        ComponentRenamed back = await Rename("Hovering.cs", Path.Combine(scripts, "Wobble.cs"));
        Assert.Null(back.Why);
        ComponentRenames.RenameInScenes(Path.Combine(_game, "assets"), back.Plan.Was, back.Plan.Now);

        Assert.Equal(wobble, File.ReadAllBytes(Path.Combine(scripts, "Wobble.cs")));
        Assert.Equal(program, File.ReadAllBytes(Path.Combine(scripts, "Program.cs")));
        Assert.Equal(scene, File.ReadAllBytes(Path.Combine(scenes, "orbit.scene")));
    }

    /// <summary>
    /// A component named in full is renamed where a scene names it in full, and not where one names
    /// its struct alone, which is no name of it; a scene that cannot be read is said of and left.
    /// </summary>
    [Fact]
    public void AComponentNamedInFullIsRenamedWhereASceneNamesItInFull()
    {
        string assets = Path.Combine(_game, "assets");
        static SceneDocument Naming(string component)
        {
            var scene = new SceneDocument();
            scene.Entities.Add(new SceneEntity { Components = [new SceneComponent { Name = component, Fields = [new SceneField("Height", [1])] }] });
            return scene;
        }

        string full = Save(assets, "full.scene", Naming("Game.Wobble"));
        string bare = Save(assets, "bare.scene", Naming("Wobble"));
        Save(assets, "other.scene", Naming("Game.Other"));
        string Named(string path) => Assert.Single(Assert.Single(SceneJson.Parse(File.ReadAllText(path)).Entities).Components).Name;

        ScenesRenamed renamed = ComponentRenames.RenameInScenes(assets, new DeclaredComponent("Wobble", "Game.Wobble"), new DeclaredComponent("Bobbing", "Game.Bobbing"));

        Assert.Equal(["full.scene"], renamed.Rewritten);
        Assert.Empty(renamed.Notes);
        Assert.Equal(("Game.Bobbing", "Wobble"), (Named(full), Named(bare)));

        File.WriteAllText(Path.Combine(assets, "broken.scene"), "{ \"Game.Bobbing\": ");
        renamed = ComponentRenames.RenameInScenes(assets, new DeclaredComponent("Bobbing", "Game.Bobbing"), new DeclaredComponent("Wobble", "Game.Wobble"));
        Assert.Equal(["full.scene"], renamed.Rewritten);
        Assert.StartsWith("broken.scene still names Game.Bobbing", Assert.Single(renamed.Notes), StringComparison.Ordinal);
    }

    /// <summary>No assets, no scenes: nothing rewritten and nothing said.</summary>
    [Fact]
    public void NoAssetsIsNothingToRewrite()
    {
        ScenesRenamed renamed = ComponentRenames.RenameInScenes(Path.Combine(_game, "nowhere"), "Wobble", "Bobbing");

        Assert.Empty(renamed.Rewritten);
        Assert.Empty(renamed.Notes);
    }

    /// <summary>
    /// What the inspector is told of a game's script: the assembly the last build made, as it is
    /// asked; each component the text declares, by what a scene calls it, as the rename reads them, with
    /// the line its struct is on; and whether the world has one, which it has once a build declaring it
    /// has loaded.
    /// </summary>
    [Fact]
    public void AScriptIsReadAsTheGameIs()
    {
        using World world = World.Create();
        world.RegisterComponent<Plain>(Height, "Wobble");
        string? assembly = null;
        ScriptReading reading = ComponentRenames.Reading(world, () => assembly);

        Assert.Null(reading.Assembly);
        assembly = "Game.dll";
        Assert.Equal("Game.dll", reading.Assembly);

        const string text = """
            [AbyssComponent] public partial struct Wobble { }
            [AbyssComponent(Name = "Spinning")] public partial struct Spin { }
            public struct Plain { }
            """;
        Assert.Equal([new ScriptComponent("Wobble", "Wobble", 1), new ScriptComponent("Spin", "Spinning", 2)], reading.Declared(text));

        Assert.True(reading.Built("Wobble"));
        Assert.False(reading.Built("Spinning"));
        world.RegisterComponent<WasBob>(Height, "Spinning");
        Assert.True(reading.Built("Spinning"));
    }

    /// <summary>
    /// A name is taken by another component that is called it, or was, since a scene naming it
    /// would mean that one; not by the component being renamed, under the name a rename not yet
    /// built gave it.
    /// </summary>
    [Fact]
    public void ANameIsTakenOnlyByAnotherComponent()
    {
        using World world = World.Create();
        ComponentId wobble = world.RegisterComponent<Plain>(Height, "Wobble").Id;
        world.RegisterComponent<Plain>(Height, "Orbit");
        world.RegisterComponent<WasBob>(Height, "Bobbing");

        Assert.Equal("a component is called Orbit already", ComponentRenames.Taken(world, "Wobble", "Orbit"));
        Assert.Null(ComponentRenames.Taken(world, "Wobble", "Hovering"));
        Assert.Null(ComponentRenames.Taken(world, "Wobble", "Wobble"));

        // A name a struct says it had, with [FormerlySerializedAs]; but not its own.
        Assert.Equal("a scene naming Bob means another component", ComponentRenames.Taken(world, "Wobble", "Bob"));
        Assert.Null(ComponentRenames.Taken(world, "Bobbing", "Bob"));

        // Renamed Lifting, and back before the build: Wobble is still what the world calls it.
        world.SayRenamed("Wobble", "Lifting");
        Assert.Null(ComponentRenames.Taken(world, "Lifting", "Wobble"));
        Assert.Equal("a component is called Orbit already", ComponentRenames.Taken(world, "Lifting", "Orbit"));
        Assert.Equal("a scene naming Lifting means another component", ComponentRenames.Taken(world, "Orbit", "Lifting"));

        // Built: the name the rename left behind is still another component's to a scene.
        ComponentId lifting = world.RegisterComponent<Plain>(Height, "Lifting").Id;
        world.MoveComponent(wobble, lifting);
        Assert.Equal("a scene naming Wobble means another component", ComponentRenames.Taken(world, "Orbit", "Wobble"));
        Assert.Null(ComponentRenames.Taken(world, "Lifting", "Wobble"));

        // A name two components answer to is neither of them.
        world.SayRenamed("Bob", "Orbit");
        Assert.Equal("a component is called Orbit already", ComponentRenames.Taken(world, "Bob", "Orbit"));
    }

    /// <summary>
    /// A rename of a rename not yet built is one from the first name to the last, and one back to
    /// where it started leaves only itself, to rewrite what was saved in between.
    /// </summary>
    [Fact]
    public void RenamesNotYetBuiltAreChained()
    {
        List<(string Was, string Now)> pending = [];

        ComponentRenames.Chain(pending, "Wobble", "Bobbing");
        Assert.Equal([("Wobble", "Bobbing")], pending);

        ComponentRenames.Chain(pending, "Bobbing", "Lifting");
        Assert.Equal([("Wobble", "Lifting"), ("Bobbing", "Lifting")], pending);

        ComponentRenames.Chain(pending, "Spin", "Turn");
        ComponentRenames.Chain(pending, "Lifting", "Wobble");
        Assert.Equal([("Spin", "Turn"), ("Bobbing", "Wobble"), ("Lifting", "Wobble")], pending);
    }

    /// <summary>What a game's code is bound against: the .NET libraries, and the engine's, once each.</summary>
    [Fact]
    public void TheCodeIsBoundAgainstTheLibrariesAndTheEngine()
    {
        IReadOnlyList<string> references = ComponentRenames.References(null);

        Assert.Contains(typeof(object).Assembly.Location, references);
        Assert.Contains(typeof(World).Assembly.Location, references);
        Assert.DoesNotContain(typeof(RenameWithFileTests).Assembly.Location, references);
        Assert.Equal(references.Count, references.Select(Path.GetFileName).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        // Beside a build: what it put there, but for the game's own assembly and a native library.
        string output = Path.Combine(_game, "bin");
        Directory.CreateDirectory(output);
        File.Copy(typeof(World).Assembly.Location, Path.Combine(output, "Abyss.Core.dll"));
        File.Copy(typeof(RenameWithFileTests).Assembly.Location, Path.Combine(output, "Game.dll"));
        File.Copy(typeof(RenameWithFileTests).Assembly.Location, Path.Combine(output, "Helper.dll"));
        File.WriteAllBytes(Path.Combine(output, "native.dll"), [0x4D, 0x5A, 0, 0]);

        IReadOnlyList<string> beside = ComponentRenames.References(Path.Combine(output, "Game.dll"));
        Assert.Contains(Path.Combine(output, "Abyss.Core.dll"), beside);
        Assert.Contains(Path.Combine(output, "Helper.dll"), beside);
        Assert.DoesNotContain(Path.Combine(output, "Game.dll"), beside);
        Assert.DoesNotContain(Path.Combine(output, "native.dll"), beside);
        Assert.DoesNotContain(typeof(World).Assembly.Location, beside);
    }

    /// <summary>Files and names, as a rename says them.</summary>
    [Fact]
    public void NamesAreSaidAsASentenceSaysThem()
    {
        Assert.Equal("nothing", ComponentRenames.Joined([]));
        Assert.Equal("A", ComponentRenames.Joined(["A"]));
        Assert.Equal("A and B", ComponentRenames.Joined(["A", "B"]));
        Assert.Equal("A, B, C and D", ComponentRenames.Joined(["A", "B", "C", "D"]));
        Assert.Equal("A, B and C", ComponentRenames.Listed(["A", "B", "C"]));
        Assert.Equal("4 files", ComponentRenames.Listed(["A", "B", "C", "D"]));
    }

    /// <summary>Where the repository is, found from where the tests run.</summary>
    private static string Repository()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "dotnet", "Abyss.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException($"no repository above {AppContext.BaseDirectory}");
    }

    /// <summary>Saves a scene under the assets, as the editor saves one, and says where.</summary>
    private static string Save(string assets, string path, SceneDocument document)
    {
        string file = Path.Combine(assets, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        using FileStream stream = File.Create(file);
        SceneJson.Write(document, stream);
        return file;
    }

    /// <summary>Renames the struct in <paramref name="file"/>, which was called <paramref name="was"/>, as the panel's rename asks.</summary>
    private Task<ComponentRenamed> Rename(string was, string file)
    {
        ComponentRenamePlan plan = Assert.IsType<ComponentRenamePlan>(ComponentRenames.Plan(was, file, File.ReadAllText(file), (_, _) => null));
        return ComponentRenames.Rename(_game, plan, ComponentRenames.References(null));
    }

    /// <summary>Writes a C# file into the game, and says where.</summary>
    private string Script(string path, string text)
    {
        string file = Path.Combine(_game, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
        return file;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Plain
    {
        public float Height;
    }

    [FormerlySerializedAs("Bob")]
    [StructLayout(LayoutKind.Sequential)]
    private struct WasBob
    {
        public float Height;
    }
}
