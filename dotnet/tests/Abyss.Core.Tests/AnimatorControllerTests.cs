using System.Runtime.InteropServices;
using System.Text;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>A gate's state, as a game's component: how far it is wanted open, and whether it is shut fast.</summary>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Gate
{
    /// <summary>How far it is wanted open.</summary>
    public float Want;

    /// <summary>Whether it is shut fast.</summary>
    public bool Shut;
}

/// <summary>
/// Animator controllers from C#: a file read and written as it was, what it leaves out as it starts,
/// what is not one said; and in a world, a door whose Animator names one, its states picked by a
/// game's component's fields, conditions checked, the fields one can read listed, read again and
/// packed.
/// </summary>
public sealed class AnimatorControllerTests : IDisposable
{
    private const string Hero = """
        {
          "abyssController": 1,
          "layers": [
            {
              "name": "Base",
              "fade": 0.25,
              "curve": "smooth",
              "fades": [
                {
                  "from": "Jump",
                  "to": "Fall",
                  "seconds": 0.1
                },
                {
                  "to": "Jump",
                  "seconds": 0.05,
                  "curve": "smooth"
                }
              ],
              "states": [
                {
                  "name": "Fall",
                  "when": "!Movement.Grounded && Movement.VerticalSpeed < -2",
                  "clip": "models/hero.glb#Fall",
                  "model": "6d33cf113bfc4cd183855291b38be3c0"
                },
                {
                  "name": "Jump",
                  "when": "!Movement.Grounded",
                  "clip": "models/hero.glb#Jump",
                  "leaves": "end"
                },
                {
                  "name": "Idle",
                  "clip": "models/hero.glb#Idle",
                  "speed": 0.8,
                  "leaves": {
                    "after": 0.3
                  }
                }
              ]
            }
          ]
        }

        """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-controllers-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>A file read says its layers and states, and written gives back the same text.</summary>
    [Fact]
    public void AFileIsReadAndWrittenAsItWas()
    {
        string text = Hero.ReplaceLineEndings("\n");
        ControllerDocument read = ControllerDocument.Parse(text);
        ControllerLayer layer = Assert.Single(read.Layers);
        Assert.Equal(("Base", 0.25f, FadeCurve.Smooth), (layer.Name, layer.Fade, layer.Curve));
        Assert.Equal(("Jump", "Fall", 0.1f, FadeCurve.Linear), (layer.Fades[0].From, layer.Fades[0].To, layer.Fades[0].Seconds, layer.Fades[0].Curve));
        Assert.Null(layer.Fades[1].From);
        Assert.Equal(["Fall", "Jump", "Idle"], layer.States.Select(state => state.Name));
        Assert.Equal("!Movement.Grounded && Movement.VerticalSpeed < -2", layer.States[0].When);
        Assert.Equal(AssetGuid.Parse("6d33cf113bfc4cd183855291b38be3c0"), layer.States[0].Model);
        Assert.Equal(Leaving.End, layer.States[1].Leaves);
        Assert.Equal((0.8f, Leaving.After, 0.3f), (layer.States[2].Speed, layer.States[2].Leaves, layer.States[2].After));

        Assert.Equal(text, read.Text());
        Assert.Equal(text, read.Copy().Text());
    }

    /// <summary>What a file leaves out starts as the engine starts it, and is left out again when written.</summary>
    [Fact]
    public void WhatAFileLeavesOutStartsAsTheEngineStartsIt()
    {
        ControllerDocument read = ControllerDocument.Parse("""{ "abyssController": 1, "layers": [ { "states": [ { "name": "Idle" } ] } ] }""");
        ControllerLayer layer = read.Layers[0];
        Assert.Equal((string.Empty, ControllerLayer.DefaultFade, FadeCurve.Linear), (layer.Name, layer.Fade, layer.Curve));
        ControllerState idle = layer.States[0];
        Assert.Equal((string.Empty, string.Empty, 1f, Leaving.Condition), (idle.When, idle.Clip, idle.Speed, idle.Leaves));
        Assert.False(idle.Model.Known);
        Assert.DoesNotContain("speed", read.Text());
        Assert.DoesNotContain("leaves", read.Text());

        ControllerDocument fresh = ControllerDocument.Parse(ControllerFiles.New);
        Assert.Equal("Base", Assert.Single(fresh.Layers).Name);
        Assert.Empty(fresh.Layers[0].States);
        Assert.True(ControllerFiles.Is("animators/Hero.CONTROLLER"));
        Assert.False(ControllerFiles.Is("animators/hero.mat"));
    }

    /// <summary>Text that is not a controller file is refused, saying why.</summary>
    [Theory]
    [InlineData("not json", "is not JSON")]
    [InlineData("""{ "abyssMaterial": 1 }""", "so it is not a controller file")]
    [InlineData("""{ "abyssController": 4 }""", "version 4, and this build reads version 1 alone")]
    [InlineData("""{ "abyssController": 1, "layers": 3 }""", "\"layers\" are not a list")]
    [InlineData("""{ "abyssController": 1, "layers": [ { "states": [ 1 ] } ] }""", "a state that is not a JSON object")]
    public void TextThatIsNotAControllerFileIsRefused(string text, string says)
    {
        FormatException refused = Assert.Throws<FormatException>(() => ControllerDocument.Parse(text));
        Assert.Contains(says, refused.Message);
    }

    private const string Mover = """
        {
          "abyssController": 1,
          "layers": [
            {
              "name": "Base",
              "fade": 0.25,
              "states": [
                {
                  "name": "Strafe",
                  "when": "Movement.Aiming",
                  "blend": {
                    "along": [
                      "Movement.Strafe",
                      "Movement.Forward"
                    ],
                    "points": [
                      {
                        "clip": "models/hero.glb#Idle",
                        "at": [
                          0,
                          0
                        ]
                      },
                      {
                        "clip": "models/hero.glb#Forward",
                        "model": "6d33cf113bfc4cd183855291b38be3c0",
                        "at": [
                          0,
                          1
                        ]
                      },
                      {
                        "at": [
                          -1,
                          0.5
                        ]
                      }
                    ]
                  }
                },
                {
                  "name": "Move",
                  "blend": {
                    "along": "Movement.Speed",
                    "points": [
                      {
                        "clip": "models/hero.glb#Walk",
                        "at": 1.5
                      },
                      {
                        "clip": "models/hero.glb#Run",
                        "at": 5
                      }
                    ]
                  },
                  "speed": 1.2
                }
              ]
            }
          ]
        }

        """;

    private const string Layered = """
        {
          "abyssController": 1,
          "layers": [
            {
              "name": "Base",
              "fade": 0.25,
              "states": []
            },
            {
              "name": "Upper Body",
              "weight": 0.75,
              "mask": {
                "from": "models/hero.glb",
                "model": "6d33cf113bfc4cd183855291b38be3c0",
                "bones": [
                  "Spine1",
                  "Head"
                ]
              },
              "fade": 0.25,
              "states": []
            },
            {
              "name": "Hit",
              "blending": "additive",
              "fade": 0.1,
              "states": []
            }
          ]
        }

        """;

    /// <summary>Each layer's weight, blending and mask, read and written as they were; a copy's mask its own.</summary>
    [Fact]
    public void ALayersWeightBlendingAndMaskAreReadAndWrittenAsTheyWere()
    {
        string text = Layered.ReplaceLineEndings("\n");
        ControllerDocument read = ControllerDocument.Parse(text);
        ControllerLayer upper = read.Layers[1];
        Assert.Equal((1f, LayerBlending.Override, true), (read.Layers[0].Weight, read.Layers[0].Blending, read.Layers[0].Mask is null));
        Assert.Equal((0.75f, LayerBlending.Override), (upper.Weight, upper.Blending));
        Assert.Equal(("models/hero.glb", AssetGuid.Parse("6d33cf113bfc4cd183855291b38be3c0")), (upper.Mask!.From, upper.Mask.Model));
        Assert.Equal(["Spine1", "Head"], upper.Mask.Bones);
        Assert.Equal((1f, LayerBlending.Additive), (read.Layers[2].Weight, read.Layers[2].Blending));

        Assert.Equal(text, read.Text());
        ControllerDocument copy = read.Copy();
        copy.Layers[1].Mask!.Bones.Add("Neck");
        Assert.Equal(text, read.Text());
    }

    /// <summary>A layer laid over the door's first at half its weight says so as the game plays.</summary>
    [Fact]
    public void AnAnimatorsLayerIsReportedWithHowMuchOfItIsLaidOver()
    {
        (World world, ulong door, _, _) = Door(
            """{ "abyssController": 1, "layers": [ { "name": "Base", "fade": 0, "states": [ { "name": "Close", "clip": "models/door.gltf#Close" } ] }, { "name": "Over", "weight": 0.5, "fade": 0, "states": [ { "name": "Open", "clip": "models/door.gltf#Open" } ] } ] }""");

        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        IReadOnlyList<LayerRun> layers = [];
        while (DateTime.UtcNow < deadline && layers is not [_, { Current: 0 }])
        {
            world.RunBevyFrame();
            world.Tick();
            layers = world.LayersOf(door);
        }

        Assert.Equal(2, layers.Count);
        Assert.Equal((1f, 0.5f), (layers[0].Weight, layers[1].Weight));
    }

    /// <summary>A state's blend space, on a line or a plane, read and written as it was; a copy's its own.</summary>
    [Fact]
    public void ABlendSpaceIsReadAndWrittenAsItWas()
    {
        string text = Mover.ReplaceLineEndings("\n");
        ControllerDocument read = ControllerDocument.Parse(text);
        ControllerState strafe = read.Layers[0].States[0];
        ControllerState move = read.Layers[0].States[1];
        Assert.Equal(string.Empty, strafe.Clip);

        BlendSpace plane = strafe.Blend!;
        Assert.True(plane.OnPlane);
        Assert.Equal(["Movement.Strafe", "Movement.Forward"], plane.Along);
        Assert.Equal([(0f, 0f), (0f, 1f), (-1f, 0.5f)], plane.Points.Select(point => (point.X, point.Y)));
        Assert.Equal(AssetGuid.Parse("6d33cf113bfc4cd183855291b38be3c0"), plane.Points[1].Model);
        Assert.Equal(string.Empty, plane.Points[2].Clip);

        BlendSpace line = move.Blend!;
        Assert.False(line.OnPlane);
        Assert.Equal(["Movement.Speed"], line.Along);
        Assert.Equal([1.5f, 5f], line.Points.Select(point => point.X));
        Assert.Equal(1.2f, move.Speed);

        Assert.Equal(text, read.Text());
        ControllerDocument copy = read.Copy();
        copy.Layers[0].States[1].Blend!.Points[0].X = 2f;
        copy.Layers[0].States[1].Blend!.Along[0] = "Movement.Pace";
        Assert.Equal(text, read.Text());
        Assert.NotEqual(text, copy.Text());
    }

    /// <summary>A blend space's mix and triangles are the engine's: on a line, between its two nearest points; on a plane, by the triangle round where it is.</summary>
    [Fact]
    public void ABlendSpacesMixIsTheEngines()
    {
        var line = new BlendSpace();
        line.Points.Add(new BlendPoint { X = 1f });
        line.Points.Add(new BlendPoint { X = 3f });
        Assert.Equal([0.75f, 0.25f], line.Shares(new System.Numerics.Vector2(1.5f, 9f)));
        Assert.Equal([1f, 0f], line.Shares(new System.Numerics.Vector2(-4f, 0f)));
        Assert.Empty(line.Triangles());
        Assert.Empty(new BlendSpace().Shares(System.Numerics.Vector2.Zero));

        var plane = new BlendSpace();
        plane.Along.Add("Movement.Forward");
        foreach ((float x, float y) in new[] { (0f, 0f), (0f, 1f), (1f, 0f), (0f, -1f), (-1f, 0f) })
        {
            plane.Points.Add(new BlendPoint { X = x, Y = y });
        }

        Assert.Equal(4, plane.Triangles().Count);
        Assert.All(plane.Triangles(), triangle => Assert.Equal(0, Math.Min(triangle.A, Math.Min(triangle.B, triangle.C))));
        float[] shares = plane.Shares(new System.Numerics.Vector2(0.25f, 0.5f));
        Assert.Equal([0.25f, 0.5f, 0.25f, 0f, 0f], shares.Select(share => MathF.Round(share, 4)));

        for (int more = 0; more < BlendSpace.MostPoints; more++)
        {
            plane.Points.Add(new BlendPoint { X = more, Y = more * more });
        }

        Assert.Throws<AbyssException>(() => plane.Shares(System.Numerics.Vector2.Zero));
    }

    /// <summary>
    /// The door's blend space, Open at 0 and Close at 1 along its Gate's Want: what each clip's share
    /// is, and where the field is, as the game plays.
    /// </summary>
    [Fact]
    public void AnAnimatorsBlendSpaceIsReportedWithItsShares()
    {
        (World world, ulong door, ComponentType<Gate> gate, _) = Door(
            """{ "abyssController": 1, "layers": [ { "name": "Base", "fade": 0, "states": [ { "name": "Swing", "blend": { "along": "Gate.Want", "points": [ { "clip": "models/door.gltf#Open", "at": 0 }, { "clip": "models/door.gltf#Close", "at": 1 } ] } }, { "name": "Close", "clip": "models/door.gltf#Close" }, { "name": "Back", "blend": { "along": "Gate.Want", "points": [ { "clip": "models/door.gltf#Close", "at": 0 }, { "clip": "models/door.gltf#Open", "at": 2 }, { "clip": "models/door.gltf#Close", "at": 4 } ] } } ] } ] }""");

        LayerRun layer = Until(world, door, run => run.Current == 0 && run.States[0].Weight > 0.99f);
        Assert.Equal([1f, 0f], layer.States[0].Shares);
        Assert.Empty(layer.States[1].Shares);
        Assert.Equal([1f, 0f, 0f], layer.States[2].Shares);

        world.WriteComponent(door, gate.Id, 0, BitConverter.GetBytes(0.25f));
        layer = Until(world, door, run => run.States[0].At.X > 0.2f);
        Assert.Equal(new System.Numerics.Vector2(0.25f, 0f), layer.States[0].At);
        Assert.Equal([0.75f, 0.25f], layer.States[0].Shares.Select(share => MathF.Round(share, 4)));
        Assert.Equal([0.875f, 0.125f, 0f], layer.States[2].Shares.Select(share => MathF.Round(share, 4)));

        // Placed along a flag, it cannot be, and never plays.
        File.WriteAllText(
            Path.Combine(_root, "assets", "animators", "door.controller"),
            """{ "abyssController": 1, "layers": [ { "name": "Base", "fade": 0, "states": [ { "name": "Swing", "blend": { "along": "Gate.Shut", "points": [ { "clip": "models/door.gltf#Open" } ] } }, { "name": "Close", "clip": "models/door.gltf#Close" } ] } ] }""");
        world.ReloadController("animators/door.controller");
        layer = Until(world, door, run => run.Current == 1);
        Assert.True(layer.States[0].Broken);
    }

    /// <summary>
    /// The door, its Animator naming a controller in which Open plays while its Gate is wanted open
    /// past a half and Close otherwise; the controller's states followed as the field changes.
    /// </summary>
    [Fact]
    public void AnAnimatorsControllerPicksItsStateByAGamesFields()
    {
        (World world, ulong door, ComponentType<Gate> gate, AssetDatabase database) = Door(
            """{ "abyssController": 1, "layers": [ { "name": "Base", "fade": 0, "states": [ { "name": "Open", "when": "Gate.Want > 0.5 && !Gate.Shut", "clip": "models/door.gltf#Open" }, { "name": "Close", "clip": "models/door.gltf#Close" } ] } ] }""");

        LayerRun layer = Until(world, door, run => run.Current == 1 && run.States[1].Weight > 0.99f);
        Assert.Equal(new StateRun(1f, true, true, false, false), layer.States[1]);
        Assert.False(layer.States[0].Holds);

        world.WriteComponent(door, gate.Id, 0, BitConverter.GetBytes(1f));
        layer = Until(world, door, run => run.Current == 0);
        Assert.True(layer.States[0].Holds && layer.States[0].Plays);

        world.WriteComponent(door, gate.Id, 4, [1]);
        Until(world, door, run => run.Current == 1);

        // The file changed, the controller read again.
        File.WriteAllText(
            Path.Combine(_root, "assets", "animators", "door.controller"),
            """{ "abyssController": 1, "layers": [ { "name": "Base", "states": [ { "name": "Close", "when": "Gate.Shut", "clip": "models/door.gltf#Close" }, { "name": "Broken", "when": "Gate.Want >", "clip": "models/door.gltf#Open" } ] } ] }""");
        world.ReloadController("animators/door.controller");
        layer = Until(world, door, run => run.Current == 0);
        Assert.True(layer.States[1].Broken);

        byte[] packed = world.PackController("animators/door.controller");
        Assert.Equal("ABYCTL\0\0", Encoding.ASCII.GetString(packed, 0, 8));
        Assert.Throws<AbyssException>(() => world.PackController("models/door.gltf"));
        _ = database;
    }

    /// <summary>
    /// An Animator's Controller is a controller it names: so the engine says of its field, which a
    /// scene writes as the file - <c>{"controller": path, "guid": ...}</c> - and reads back the same.
    /// </summary>
    [Fact]
    public void AnAnimatorsControllerIsWrittenAsTheFile()
    {
        (World world, ulong door, _, AssetDatabase database) = Door("""{ "abyssController": 1 }""");
        ComponentId animator = world.ComponentByName("Animator")!.Value;
        FieldHint slot = Assert.Single(world.HintsOf(animator), hint => hint.Asset != FieldAsset.None);
        Assert.Equal(("controller", FieldAsset.Controller), (slot.Field, slot.Asset));

        AssetGuid id = database.IdOf("animators/door.controller");
        string json = SceneJson.ToJson(SceneFile.Capture(world, [door], database).Document);
        Assert.Contains("\"controller\": \"animators/door.controller\"", json, StringComparison.Ordinal);
        Assert.Contains($"\"guid\": \"{id}\"", json, StringComparison.Ordinal);
        SceneField field = SceneJson.Parse(json).Entities.SelectMany(entity => entity.Components).Single(component => component.Name == "Animator").Fields.Single(each => each.Name == "controller");
        Assert.Equal(new SceneReference(FieldAsset.Controller, "animators/door.controller", id), field.Reference);
        Assert.Equal(json, SceneJson.ToJson(SceneJson.Parse(json)));

        SceneFormatException wrong = Assert.Throws<SceneFormatException>(() => SceneJson.Parse(json.Replace("\"animators/door.controller\"", "7", StringComparison.Ordinal)));
        Assert.Contains("names an animator controller by 7", wrong.Message, StringComparison.Ordinal);
    }

    /// <summary>The world says what is wrong with a condition, where, and every field one can read.</summary>
    [Fact]
    public void TheWorldChecksAConditionAndListsWhatOneCanRead()
    {
        (World world, _, _, _) = Door("""{ "abyssController": 1 }""");

        Assert.Null(world.CheckCondition("Gate.Want > 0.5 && !Gate.Shut"));
        Assert.Null(world.CheckCondition(string.Empty));
        Assert.Equal(new ConditionMistake("Gate has no field called Wnt. It has Want, Shut", 0), world.CheckCondition("Gate.Wnt > 0"));
        ConditionMistake? cut = world.CheckCondition("Gate.Want >");
        Assert.Equal(11, cut?.At);
        Assert.Contains("> takes a number", world.CheckCondition("Gate.Shut > 1")?.Message);

        IReadOnlyList<ConditionField> fields = world.ConditionFields();
        Assert.Contains(new ConditionField("Gate.Want", false), fields);
        Assert.Contains(new ConditionField("Gate.Shut", true), fields);
        Assert.Contains(fields, field => field.Name == "Transform.translation.y" && !field.IsFlag);
    }

    /// <summary>
    /// A game's component is named in full, dots and all: a condition reads its fields by its full
    /// name and not its struct's, and each field listed says which part of its name is its component's.
    /// </summary>
    [Fact]
    public void AFieldListedSaysItsComponentNamedInFull()
    {
        (World world, _, _, _) = Door("""{ "abyssController": 1 }""");
        Hover.Register(world);

        Assert.Null(world.CheckCondition("Acme.Game.Hover.Height > 0.5"));
        Assert.StartsWith("No component is called Hover", world.CheckCondition("Hover.Height > 0.5")?.Message, StringComparison.Ordinal);

        IReadOnlyList<ConditionField> fields = world.ConditionFields();
        ConditionField hover = Assert.Single(fields, field => field.Name == "Acme.Game.Hover.Height");
        Assert.Equal(new ConditionField("Acme.Game.Hover.Height", false, "Acme.Game.Hover"), hover);
        Assert.Equal("Acme.Game.Hover", hover.ComponentName);
        ConditionField want = Assert.Single(fields, field => field.Name == "Gate.Want");
        Assert.Null(want.Component);
        Assert.Equal("Gate", want.ComponentName);
        Assert.Equal("Transform", Assert.Single(fields, field => field.Name == "Transform.translation.y").ComponentName);
    }

    /// <summary>The door's first layer playing Close, and over it Over, which plays Open while the gate is shut.</summary>
    private const string OverDoor = """{ "abyssController": 1, "layers": [ { "name": "Base", "fade": 0, "states": [ { "name": "Close", "clip": "models/door.gltf#Close" } ] }, { "name": "Over", "fade": 0, "states": [ { "name": "Open", "when": "Gate.Shut", "clip": "models/door.gltf#Open" } ] } ] }""";

    /// <summary>A layer's name is known across to the engine by the FNV-1a hash of its UTF-8, as the engine makes it.</summary>
    [Fact]
    public void ALayersKeyIsItsNamesHash()
    {
        Assert.Equal(0xcbf29ce484222325UL, ControllerLayer.KeyOf(string.Empty));
        Assert.Equal(0xaf63dc4c8601ec8cUL, ControllerLayer.KeyOf("a"));
        Assert.NotEqual(ControllerLayer.KeyOf("Look"), ControllerLayer.KeyOf("look"));
        foreach (string name in new[] { "Верх", new string('é', 200) })
        {
            ulong key = 0xcbf29ce484222325;
            foreach (byte one in Encoding.UTF8.GetBytes(name))
            {
                key = (key ^ one) * 0x100000001b3;
            }

            Assert.Equal(key, ControllerLayer.KeyOf(name));
        }
    }

    /// <summary>
    /// A clip played on a layer by its name at a priority says how it is getting on: one of a lower
    /// priority refused while it plays; the layer's weight set from code; the layer's action stopped.
    /// </summary>
    [Fact]
    public void AnActionPlaysOnALayerAtAPriorityAndSaysHowItEnded()
    {
        (World world, ulong door, _, _) = Door(OverDoor);
        Until(world, door, layer => layer.Current == 0);
        ClipId open = Clip(world, "models/door.gltf#Open");
        ClipId close = Clip(world, "models/door.gltf#Close");

        AnimationAction attack = world.Play(door, open, loop: true, layer: "Over", priority: 5);
        Assert.Equal((door, false), (attack.Animator, attack.IsNone));
        LayerRun over = Upper(world, door, layer => !layer.Action.IsNone);
        Assert.Equal((open, 5), (over.Action, over.ActionPriority));
        AnimationAction flinch = world.Play(door, close, loop: true, layer: "Over", priority: 1);
        Assert.Equal((ActionState.Playing, ActionState.Refused), (world.StateOf(attack), world.StateOf(flinch)));

        world.SetLayerWeight(door, "Over", 0.5f);
        Assert.Equal(0.5f, Upper(world, door, layer => layer.Weight < 1f).Weight, 3);
        Assert.Throws<AbyssException>(() => world.SetLayerWeight(door, "Over", float.NaN));
        Assert.Throws<ArgumentException>(() => world.SetLayerWeight(door, string.Empty, 0.5f));

        AnimationAction under = world.Play(door, close, loop: true);
        world.Stop(door, "Over");
        Assert.Equal((ActionState.Stopped, ActionState.Playing), (world.StateOf(attack), world.StateOf(under)));
        Assert.Equal(ActionState.Unknown, world.StateOf(new AnimationAction(door, ulong.MaxValue)));
        Assert.Throws<AbyssException>(() => world.StateOf(new AnimationAction(ulong.MaxValue, attack.Id)));
    }

    /// <summary>A command buffer plays a clip on a layer at a priority, weighs the layer and stops it; a weight or a fade that is not one is refused as it is recorded.</summary>
    [Fact]
    public void CommandsPlayOnALayerWeighItAndStopIt()
    {
        (World world, ulong door, _, _) = Door(OverDoor);
        Until(world, door, layer => layer.Current == 0);
        ClipId open = Clip(world, "models/door.gltf#Open");

        CommandBuffer commands = world.CreateCommandBuffer();
        commands.Play(door, open, loop: true, layer: "Over", priority: -2);
        world.Apply(commands);
        LayerRun over = Upper(world, door, layer => !layer.Action.IsNone);
        Assert.Equal((open, -2), (over.Action, over.ActionPriority));

        commands = world.CreateCommandBuffer();
        commands.SetLayerWeight(door, "Over", 0.25f);
        world.Apply(commands);
        Assert.Equal(0.25f, Upper(world, door, layer => layer.Weight < 1f).Weight, 3);

        world.Play(door, open, loop: true);
        commands = world.CreateCommandBuffer();
        commands.Stop(door, "Over");
        world.Apply(commands);
        Upper(world, door, layer => layer.Action.IsNone);
        Assert.Equal(open, world.LayersOf(door)[0].Action);

        Assert.Throws<ArgumentOutOfRangeException>(() => commands.SetLayerWeight(door, "Over", float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => commands.SetLayerWeight(door, "Over", 0.5f, -1f));
        Assert.Throws<ArgumentException>(() => commands.SetLayerWeight(door, string.Empty, 0.5f));
    }

    /// <summary>
    /// A flow plays a clip on a layer and waits for it: true once it has played to its end, false once
    /// another of its priority took its place, or its animator is gone.
    /// </summary>
    [Fact]
    public void AFlowWaitsForAClipItPlays()
    {
        (World world, ulong door, _, _) = Door(OverDoor);
        Until(world, door, layer => layer.Current == 0);
        ClipId open = Clip(world, "models/door.gltf#Open");
        ClipId close = Clip(world, "models/door.gltf#Close");
        using var schedule = new Schedule(world);
        bool? once = null;
        bool? replaced = null;
        bool? gone = null;
        schedule.AddFlow("Swing", async flow =>
        {
            once = await flow.Play(door, open, loop: false, layer: "Over");
            ValueTask<bool> looping = flow.Play(door, open, loop: true, layer: "Over", priority: 1);
            await flow.NextFrame();
            flow.World.Play(door, close, layer: "Over", priority: 1);
            replaced = await looping;

            ValueTask<bool> lost = flow.Play(door, open, loop: true, layer: "Over", priority: 2);
            await flow.NextFrame();
            CommandBuffer commands = flow.World.CreateCommandBuffer();
            commands.Despawn(door);
            flow.World.Apply(commands);
            gone = await lost;
        });
        schedule.Started();

        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && gone is null)
        {
            world.RunBevyFrame();
            world.Tick();
            world.StepAsync(0.1f, false);
            Thread.Sleep(2);
        }

        Assert.Equal((true, false, false), (once, replaced, gone));
    }

    /// <summary>A clip loaded, and there.</summary>
    private static ClipId Clip(World world, string path)
    {
        ClipId clip = world.LoadClip(path);
        for (int frame = 0; frame < 2000 && world.StateOf(clip) == AssetState.Loading; frame++)
        {
            world.RunBevyFrame();
            world.Tick();
            Thread.Sleep(2);
        }

        Assert.Equal(AssetState.Loaded, world.StateOf(clip));
        return clip;
    }

    /// <summary>The door's second layer, once <paramref name="done"/> says so of it.</summary>
    private static LayerRun Upper(World world, ulong door, Func<LayerRun, bool> done)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            world.RunBevyFrame();
            world.Tick();
            if (world.LayersOf(door) is [_, LayerRun layer, ..] && done(layer))
            {
                return layer;
            }

            Thread.Sleep(2);
        }

        throw new Xunit.Sdk.XunitException($"it never happened: {string.Join(", ", world.LayersOf(door))}");
    }

    /// <summary>A world reading the door and a controller file, the door's Animator naming the controller, and a Gate on it.</summary>
    private (World World, ulong Door, ComponentType<Gate> Gate, AssetDatabase Database) Door(string controller)
    {
        string assets = Path.Combine(_root, "assets");
        Directory.CreateDirectory(Path.Combine(assets, "models"));
        Directory.CreateDirectory(Path.Combine(assets, "animators"));
        Directory.CreateDirectory(Path.Combine(_root, "cache"));
        File.Copy(Sample("door.gltf"), Path.Combine(assets, "models", "door.gltf"), overwrite: true);
        File.WriteAllText(Path.Combine(assets, "animators", "door.controller"), controller);
        string artifact = Path.Combine(_root, "cache", "door" + ModelImporter.Extension);
        ModelImporter.Import(Path.Combine(assets, "models", "door.gltf"), ImportSettings.NothingSaid, artifact, ClipSettings.Default with { Looped = ["Open", "Close"] });

        World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        _worlds.Add(world);
        world.UseImportedModel("models/door.gltf", artifact);
        AssetDatabase database = AssetDatabase.Open(assets);
        world.UseAssetIndex(database);
        ComponentType<Gate> gate = Gate.Register(world);

        ModelDescription described = ModelDescription.Read(ModelImporter.DescriptionOf(artifact));
        SceneDocument prefab = ModelPrefab.Build(described, "models/door.gltf", database.IdOf("models/door.gltf"), keepHierarchy: false, _ => AssetGuid.None, []);
        ulong door = SceneFile.Apply(world, prefab).Entities[0];
        Assert.True(world.AddComponent(door, gate.Id));

        ComponentId animator = world.ComponentByName("Animator") ?? throw new InvalidOperationException("no Animator");
        ComponentField slot = world.LayoutOf(animator)!["controller"];
        var held = new PrefabRef(database.IdOf("animators/door.controller"));
        byte[] halves = [.. BitConverter.GetBytes(held.Low), .. BitConverter.GetBytes(held.High)];
        world.WriteComponent(door, animator, slot.Offset, halves);
        return (world, door, gate, database);
    }

    private static LayerRun Until(World world, ulong door, Func<LayerRun, bool> done)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            world.RunBevyFrame();
            world.Tick();
            if (world.LayersOf(door) is [LayerRun layer, ..] && done(layer))
            {
                return layer;
            }

            Thread.Sleep(2);
        }

        throw new Xunit.Sdk.XunitException($"it never happened: {string.Join(", ", world.LayersOf(door))}");
    }

    private static string Sample(string model)
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "dotnet", "Abyss.slnx")))
            {
                return Path.Combine(folder.FullName, "dotnet", "samples", "Abyss.Orbit", "assets", "models", model);
            }
        }

        throw new InvalidOperationException($"no repository above {AppContext.BaseDirectory}");
    }
}
