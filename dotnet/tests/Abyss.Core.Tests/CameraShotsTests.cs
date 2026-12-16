using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Camera shots from C#: a scene's camera with a director shows its first-person shot at the
/// player's eyes, the live shot is asked for, a Look Control's angles are read and set, kept
/// inside its limits, and refused of what has none, a shot is given its target, and the editor
/// looks through a shot.
/// </summary>
public sealed class CameraShotsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-camera-shots-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public CameraShotsTests() => Directory.CreateDirectory(_root);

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

    /// <summary>
    /// The camera shows the eyes shot, the higher of the two, at the player's eyes and turned as its
    /// Look Control says; turned from code, it looks the new way the next frame.
    /// </summary>
    [Fact]
    public void ACameraShowsItsLiveShotTurnedFromCode()
    {
        (World world, SceneLoad load) = Loaded();
        ulong camera = load.Named["Main Camera"];
        ulong eyes = load.Named["Eyes"];
        world.RunBevyFrame();
        world.RunBevyFrame();

        Assert.Equal(eyes, world.Cameras.LiveShot(camera));
        Assert.Equal(0ul, world.Cameras.LiveShot(load.Named["Player"]));
        GlobalTransform drawn = Drawn(world, camera);
        Assert.Equal(new Vector3(2f, 1.5f, 0f), new Vector3(drawn.TranslationX, drawn.TranslationY, drawn.TranslationZ));

        Assert.Equal(new LookAngles(20f, 10f), world.Cameras.Look(eyes));
        world.Cameras.SetLook(eyes, new LookAngles(90f, 70f));
        Assert.Equal(new LookAngles(90f, 60f), world.Cameras.Look(eyes));
        world.RunBevyFrame();
        Vector3 forward = Vector3.Transform(-Vector3.UnitZ, Rotation(Drawn(world, camera)));
        Vector3 expected = Vector3.Normalize(new Vector3(-MathF.Cos(MathF.PI / 3f), MathF.Sin(MathF.PI / 3f), 0f));
        Assert.True(Vector3.Distance(expected, forward) < 1e-3f, $"{forward}");

        world.Cameras.SetLook(eyes, new LookAngles(270f, 0f));
        Assert.Equal(-90f, world.Cameras.Look(eyes).Yaw, 3);
    }

    /// <summary>The angles are refused of what has no Look Control, of bits that pack no entity, and of what is not a number.</summary>
    [Fact]
    public void WhatHasNoLookControlHasNoAngles()
    {
        (World world, SceneLoad load) = Loaded();
        ulong eyes = load.Named["Eyes"];
        Assert.Equal(AbyssStatus.InvalidCameraEffect, Assert.Throws<AbyssException>(() => world.Cameras.Look(load.Named["Player"])).Status);
        Assert.Equal(AbyssStatus.InvalidCameraEffect, Assert.Throws<AbyssException>(() => world.Cameras.SetLook(eyes, new LookAngles(float.NaN, 0f))).Status);
        Assert.Equal(AbyssStatus.MalformedEntityId, Assert.Throws<AbyssException>(() => world.Cameras.Look(0)).Status);
        Assert.Equal(AbyssStatus.MalformedEntityId, Assert.Throws<AbyssException>(() => world.Cameras.LiveShot(0)).Status);
    }

    /// <summary>
    /// While the game is edited the camera is drawn from the shot the editor names, as play would start it, and from
    /// where it is once none is named; its own transform stays where the scene put it.
    /// </summary>
    [Fact]
    public void TheEditorLooksThroughTheShotItNames()
    {
        (World world, SceneLoad load) = Loaded();
        world.GameMode = GameMode.Editing;
        ulong camera = load.Named["Main Camera"];
        world.Cameras.LookThrough(load.Named["Eyes"]);
        world.RunBevyFrame();

        GlobalTransform drawn = Drawn(world, camera);
        Assert.Equal(new Vector3(2f, 1.5f, 0f), new Vector3(drawn.TranslationX, drawn.TranslationY, drawn.TranslationZ));
        Assert.Equal(0ul, world.Cameras.LiveShot(camera));

        world.Cameras.LookThrough(0);
        world.RunBevyFrame();
        drawn = Drawn(world, camera);
        Assert.Equal(Vector3.Zero, new Vector3(drawn.TranslationX, drawn.TranslationY, drawn.TranslationZ));
        Assert.Equal(AbyssStatus.MalformedEntityId, Assert.Throws<AbyssException>(() => world.Cameras.LookThrough(1UL << 32)).Status);
    }

    /// <summary>
    /// Code gives the eyes shot another target, as for a player spawned in play, and the camera is at its eyes the next
    /// frame; a shot with nothing to follow or turn toward is refused, and so are bits that pack no entity.
    /// </summary>
    [Fact]
    public void ATargetIsGivenFromCode()
    {
        (World world, SceneLoad load) = Loaded();
        ulong camera = load.Named["Main Camera"];
        ulong eyes = load.Named["Eyes"];
        world.RunBevyFrame();
        world.Cameras.SetTarget(eyes, load.Named["Other"]);
        world.RunBevyFrame();

        GlobalTransform drawn = Drawn(world, camera);
        Assert.Equal(new Vector3(-3f, 1.5f, 0f), new Vector3(drawn.TranslationX, drawn.TranslationY, drawn.TranslationZ));
        world.Cameras.SetTarget(eyes, 0);
        Assert.Equal(AbyssStatus.InvalidCameraEffect, Assert.Throws<AbyssException>(() => world.Cameras.SetTarget(load.Named["Wide"], camera)).Status);
        Assert.Equal(AbyssStatus.InvalidCameraEffect, Assert.Throws<AbyssException>(() => world.Cameras.SetLookAtTarget(eyes, camera)).Status);
        Assert.Equal(AbyssStatus.MalformedEntityId, Assert.Throws<AbyssException>(() => world.Cameras.SetTarget(eyes, 1UL << 32)).Status);
    }

    /// <summary>Looking along -Z with a yaw of zero, a quarter turn to the left faces -X, and its right is -Z.</summary>
    [Fact]
    public void AnglesFaceTheWayTheySay()
    {
        var left = new LookAngles(90f, 30f);
        Assert.True(Vector3.Distance(-Vector3.UnitX, left.Forward) < 1e-5f);
        Assert.True(Vector3.Distance(-Vector3.UnitZ, left.Right) < 1e-5f);
        Assert.True(Vector3.Distance(-Vector3.UnitX, Vector3.Transform(-Vector3.UnitZ, left.Facing)) < 1e-5f);
    }

    /// <summary>A player at x = 2, the camera directed, a shot at the player's eyes and a lower one elsewhere, and another entity at x = -3.</summary>
    private (World World, SceneLoad Load) Loaded()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root), Rendering = new RenderSetup { Gpu = false } });
        _worlds.Add(world);
        SceneLoad load = SceneFile.Apply(world, SceneJson.Parse($$"""
            {
              "abyssScene": {{SceneDocument.CurrentVersion}},
              "assets": [],
              "entities": [
                { "id": 1, "name": "Player", "transform": { "translation.x": 2.0 } },
                { "id": 2, "name": "Main Camera", "transform": {}, "components": { "Camera3d": {}, "CameraDirector": {} } },
                { "id": 3, "name": "Eyes", "transform": {}, "components": {
                  "CameraShot": { "priority": 20 },
                  "FirstPerson": { "target": { "entity": 1 }, "eye_offset.y": 1.5 },
                  "LookControl": { "yaw": 20.0, "pitch": 10.0, "pitch_max": 60.0 } } },
                { "id": 4, "name": "Wide", "transform": { "translation.z": 9.0 }, "components": { "CameraShot": {} } },
                { "id": 5, "name": "Other", "transform": { "translation.x": -3.0 } }
              ]
            }
            """), world.CreateScene(), AssetDatabase.Open(_root), PrefabSource.None);
        Assert.Empty(load.Notes);
        return (world, load);
    }

    private static GlobalTransform Drawn(World world, ulong entity)
    {
        ComponentId id = world.ComponentByName("GlobalTransform")!.Value;
        var bytes = new byte[Marshal.SizeOf<GlobalTransform>()];
        world.ReadComponent(entity, id, bytes);
        return MemoryMarshal.Read<GlobalTransform>(bytes);
    }

    private static Quaternion Rotation(GlobalTransform drawn)
    {
        var matrix = new Matrix4x4(
            drawn.AxisX.GetElement(0), drawn.AxisX.GetElement(1), drawn.AxisX.GetElement(2), 0f,
            drawn.AxisY.GetElement(0), drawn.AxisY.GetElement(1), drawn.AxisY.GetElement(2), 0f,
            drawn.AxisZ.GetElement(0), drawn.AxisZ.GetElement(1), drawn.AxisZ.GetElement(2), 0f,
            0f, 0f, 0f, 1f);
        return Quaternion.CreateFromRotationMatrix(matrix);
    }
}
