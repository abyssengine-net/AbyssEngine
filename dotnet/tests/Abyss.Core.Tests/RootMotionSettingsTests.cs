using System.Text.Json;

namespace Abyss.Core.Tests;

/// <summary>
/// A model's root motion in its clip settings: each clip's parts and the root bone, written as the
/// importer reads them and kept in the model's sidecar; nothing on says nothing; and what is not
/// parts each true or false, or not a path of names, left out and said.
/// </summary>
public sealed class RootMotionSettingsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-root-settings-{Guid.NewGuid():N}");

    public RootMotionSettingsTests() => Directory.CreateDirectory(Path.Combine(_root, "models"));

    public void Dispose()
    {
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
    /// Walk's travel and turning and the hips named: written as the importer reads them, only the
    /// parts on; two alike are equal; a clip's parts all off take it away; and none says nothing.
    /// </summary>
    [Fact]
    public void AClipsRootMotionIsKeptInItsSettings()
    {
        ClipSettings walking = ClipSettings.Default.WithRootMotion("Walk", new RootMotionParts(Moves: true, Turns: true, Height: false)) with
        {
            RootBone = ["Armature", "Hips"],
        };
        Assert.False(walking.SaysNothing);
        Assert.Equal(new RootMotionParts(true, true, false), walking.RootMotionOf("Walk"));
        Assert.Equal(default, walking.RootMotionOf("Idle"));
        Assert.Equal(
            """{"rootBone":["Armature","Hips"],"rootMotion":{"Walk":{"moves":true,"turns":true}}}""",
            walking.ToJson());
        Assert.Equal(walking, (ClipSettings.Default with { RootBone = ["Armature", "Hips"] }).WithRootMotion("Walk", new RootMotionParts(true, true, false)));
        Assert.NotEqual(walking, walking.WithRootMotion("Walk", new RootMotionParts(true, false, false)));
        Assert.Empty(walking.WithRootMotion("Walk", default).RootMotion);
        Assert.True((walking.WithRootMotion("Walk", default) with { RootBone = [] }).SaysNothing);
    }

    /// <summary>
    /// The world says an entity's root motion: none for one no clip moved; a component of no kind it
    /// gave out cannot take root motion; an entity given none has none to take; none for an entity
    /// that is not there, which is refused.
    /// </summary>
    [Fact]
    public void TheWorldSaysAnEntitysRootMotion()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong entity = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1).Entities[0];
        world.Apply(commands);
        Assert.Equal(RootMotionStep.None, world.RootMotionOf(entity));
        Assert.False(world.RootMotionOf(entity).Any);
        Assert.Throws<Abyss.Native.AbyssException>(() => world.ClaimRootMotion(new ComponentId(uint.MaxValue)));
        Assert.Equal(RootMotionStep.None, world.TakeRootMotion(entity));
        commands.Despawn(entity);
        world.Apply(commands);
        Assert.Throws<Abyss.Native.AbyssException>(() => world.RootMotionOf(entity));
    }

    /// <summary>The model's sidecar keeps each clip's root motion and the root bone, read back as written.</summary>
    [Fact]
    public void AModelsSidecarKeepsItsRootMotion()
    {
        File.WriteAllText(Path.Combine(_root, "models", "fox.glb"), "not read");
        AssetDatabase database = AssetDatabase.Open(_root);
        ClipSettings walking = ClipSettings.Default.WithRootMotion("Walk", new RootMotionParts(true, false, true)) with { RootBone = ["Hips"] };
        Assert.True(database.Set("models/fox.glb", ImportSettings.NothingSaid, walking));

        ClipSettings read = AssetDatabase.Open(_root).ClipsOf("models/fox.glb");
        Assert.Equal(walking, read);
        Assert.Equal(["Hips"], read.RootBone);
    }

    /// <summary>
    /// Parts that are not each true or false, and a clip's that is not an object, are left out and
    /// said; a root bone that is not a path of names is said; the rest is read.
    /// </summary>
    [Fact]
    public void WhatIsNotRootMotionIsLeftOutAndSaid()
    {
        using JsonDocument written = JsonDocument.Parse(
            """
            {
              "rootBone": "Hips",
              "rootMotion": { "Walk": { "moves": true }, "Run": { "moves": 1 }, "Jump": 3 }
            }
            """);
        var notes = new List<string>();
        ClipSettings read = ClipSettings.Default.ReadRootMotion(written.RootElement, "models/fox.glb", notes);
        Assert.Equal(["Walk"], read.RootMotion.Keys);
        Assert.Empty(read.RootBone);
        Assert.Equal(3, notes.Count);
    }
}
