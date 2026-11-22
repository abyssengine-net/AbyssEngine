using System.Numerics;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// A clip file: written and read back as it says, refused saying why, as long as what is on it
/// reaches; loaded, read again and packed by the world; and a sprite given a slice by its name.
/// </summary>
public sealed class AnimationClipTests : IDisposable
{
    private const string Coins = "sprites/coins.tga";

    private static readonly AssetGuid CoinsId = AssetGuid.Parse("bd0682ba36624411a3b60ffee2585e2a");

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-clips-{Guid.NewGuid():N}");

    public AnimationClipTests()
    {
        // 64 by 32: a 20-pixel square in each of its two cells of 32.
        Directory.CreateDirectory(Path.Combine(_root, "sprites"));
        var bytes = new List<byte>(18 + (64 * 32 * 4));
        bytes.AddRange([0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 64, 0, 32, 0, 32, 0x28]);
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 64; x++)
            {
                bytes.AddRange(x % 32 is >= 6 and < 26 && y is >= 6 and < 26 ? [60, 180, 230, 255] : [0, 0, 0, 0]);
            }
        }

        File.WriteAllBytes(Path.Combine(_root, "sprites", "coins.tga"), [.. bytes]);
    }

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

    private static readonly SpriteSlice Gold = new(0x0123_4567_89ab_cdef, "gold", 6, 6, 20, 20, Vector2.Zero, Vector4.Zero);
    private static readonly SpriteSlice Silver = new(0x0fed_cba9_8765_4321, "silver", 38, 6, 20, 20, Vector2.Zero, Vector4.Zero);

    /// <summary>A clip of the two slices and the whole image, a sample each at twelve a second, looping.</summary>
    private static AnimationClipDocument Spin() =>
        AnimationClipDocument.Of([(Coins, CoinsId, Gold.Id), (Coins, CoinsId, Silver.Id), (Coins, AssetGuid.None, null)]);

    /// <summary>
    /// A clip of frames dragged together is a sample each, looping; written, it reads back as it was,
    /// its events, curves and markers too, each put in the order of its times; and is as long as what
    /// is on it reaches.
    /// </summary>
    [Fact]
    public void AClipFileIsWrittenAndReadBackAsItSays()
    {
        AnimationClipDocument spin = Spin();
        Assert.Equal((12f, true), (spin.Samples, spin.Loop));
        Assert.Equal([0f, 1f / 12f, 2f / 12f], spin.Frames.Select(frame => frame.Time));
        Assert.Equal(new ClipFrame(1f / 12f, Coins, CoinsId, Silver.Id), spin.Frames[1]);
        Assert.Equal(0.25f, spin.Length, 5);

        spin.Events.Add(new ClipEvent(0.5f, "Footstep", """{"Loud":true}"""));
        spin.Events.Add(new ClipEvent(0.1f, "Blink", "{}"));
        spin.Curves.Add(new ClipCurve("Footing.Plant", true, [new CurveKey(0f, 0f), new CurveKey(0.4f, 1f)]));
        spin.Markers.Add(new ClipMarker(0.2f, "Up"));
        spin.Markers.Add(new ClipMarker(0f, "Down"));
        Assert.Equal(0.5f, spin.Length);

        string text = spin.Text();
        Assert.StartsWith("{\n  \"abyssClip\": 2,\n  \"samples\": 12,\n  \"loop\": true,", text, StringComparison.Ordinal);
        Assert.Contains($"\"guid\": \"{CoinsId}\"", text, StringComparison.Ordinal);
        Assert.Contains($"\"slice\": \"{Silver.IdText}\"", text, StringComparison.Ordinal);
        AnimationClipDocument read = AnimationClipDocument.Parse(text);
        Assert.Equal(spin.Frames, read.Frames);
        Assert.Equal(["Blink", "Footstep"], read.Events.Select(placed => placed.Type));
        Assert.Equal("""{"Loud":true}""", read.Events[1].Fields);
        Assert.Equal(spin.Curves[0].Field, Assert.Single(read.Curves).Field);
        Assert.Equal(spin.Curves[0].Keys, read.Curves[0].Keys);
        Assert.Equal(["Down", "Up"], read.Markers.Select(marker => marker.Name));
        Assert.Equal(read.Text(), AnimationClipDocument.Parse(read.Text()).Text());

        AnimationClipDocument copy = read.Copy();
        copy.Frames.Clear();
        copy.Loop = false;
        Assert.Equal(3, read.Frames.Count);
        Assert.True(read.Loop);

        // What a new clip file says, and what leaving things out reads as.
        AnimationClipDocument made = AnimationClipDocument.Parse(AnimationClipFiles.New);
        Assert.Equal((12f, true, 0), (made.Samples, made.Loop, made.Frames.Count));
        Assert.Equal(1f / 12f, made.Length, 6);
        AnimationClipDocument bare = AnimationClipDocument.Parse("""{ "abyssClip": 2, "frames": null }""");
        Assert.Equal((12f, false), (bare.Samples, bare.Loop));

        Assert.True(AnimationClipFiles.Is("sprites/coin.anim"));
        Assert.True(AnimationClipFiles.Is("Sprites/COIN.ANIM"));
        Assert.False(AnimationClipFiles.Is("models/fox.glb#Walk"));
        Assert.False(AnimationClipFiles.Is("sprites/coin.anim#Spin"));
        Assert.False(AnimationClipFiles.Is("models/fox.glb#Idle.anim"));
        Assert.False(AnimationClipFiles.Is("sprites/coin.animation"));

        Assert.Equal("coin", AnimationClipFiles.NameOf("sprites/coin.anim"));
        Assert.Equal("Walk", AnimationClipFiles.NameOf("models/fox.glb#Walk"));
        Assert.Null(AnimationClipFiles.NameOf("sprites/coin.png"));
    }

    /// <summary>What is not a clip file is refused, saying why.</summary>
    [Theory]
    [InlineData("not json", "It is not JSON")]
    [InlineData("""{ "abyssController": 3 }""", "does not say \"abyssClip\"")]
    [InlineData("""{ "abyssClip": 3 }""", "It is version 3, and this build reads version 2 alone")]
    [InlineData("""{ "abyssClip": 2, "samples": 0 }""", "Its samples, 0, are not above 0")]
    [InlineData("""{ "abyssClip": 2, "samples": 1001 }""", "Its samples, 1001,")]
    [InlineData("""{ "abyssClip": 2, "loop": "yes" }""", "neither true nor false")]
    [InlineData("""{ "abyssClip": 2, "frames": {} }""", "Its \"frames\" are not a list")]
    [InlineData("""{ "abyssClip": 2, "frames": [ { "time": 0 } ] }""", "a frame that is not a time and an image")]
    [InlineData("""{ "abyssClip": 2, "frames": [ { "time": -1, "image": "a.png" } ] }""", "a frame that is not a time and an image")]
    [InlineData("""{ "abyssClip": 2, "frames": [ { "time": 0, "image": "a.png", "guid": "abc" } ] }""", "image's identity, \"abc\", is not one")]
    [InlineData("""{ "abyssClip": 2, "frames": [ { "time": 0, "image": "a.png", "slice": 7 } ] }""", "slice, 7, is not sixteen")]
    [InlineData("""{ "abyssClip": 2, "events": [ { "time": 0 } ] }""", "an event that is not a time, a type and fields")]
    [InlineData("""{ "abyssClip": 2, "curves": [ { "field": "Speed" } ] }""", "a curve that is not a field")]
    [InlineData("""{ "abyssClip": 2, "markers": [ { "time": 0, "name": " " } ] }""", "a sync marker that is not a time and a name")]
    public void WhatIsNotAClipFileIsRefusedSayingWhy(string text, string says)
    {
        FormatException refused = Assert.Throws<FormatException>(() => AnimationClipDocument.Parse(text));
        Assert.Contains(says, refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The world loads a clip file at once, reads it again, packs it as a built game reads it, and
    /// refuses a path that is no clip file's; and a sprite is given a slice by its name, and drawn at
    /// another frame for the editor until that ends.
    /// </summary>
    [Fact]
    public void TheWorldReadsAClipFileAndASpriteIsGivenASliceByItsName()
    {
        File.WriteAllText(Path.Combine(_root, "sprites", "spin.anim"), Spin().Text());
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        var sheet = new SpriteSheet(SpriteMode.Multiple, 64, 32, [Gold, Silver]);
        world.UseSpriteSheet(Coins, sheet.EngineJson(64, 32));

        ClipId clip = world.LoadClip("sprites/spin.anim");
        Assert.Equal(AssetState.Loaded, world.StateOf(clip));
        Assert.Equal("sprites/spin.anim", world.PathOf(clip));
        world.ReloadAnimationClip("sprites/spin.anim");
        byte[] packed = world.PackAnimationClip("sprites/spin.anim");
        Assert.Equal("ABYCLIP\0"u8.ToArray(), packed[..8]);
        Assert.Equal(AbyssStatus.InvalidAssetPath, Assert.Throws<AbyssException>(() => world.ReloadAnimationClip(Coins)).Status);
        Assert.Equal(AbyssStatus.InvalidAssetPath, Assert.Throws<AbyssException>(() => world.PackAnimationClip(Coins)).Status);
        Assert.Equal(AssetState.Failed, world.StateOf(world.LoadClip("sprites/missing.anim")));

        ImageId image = world.LoadImage(Coins);
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong entity = batch.Entities[0];
        world.Apply(commands);

        Assert.True(world.SetSpriteImage(entity, image, "silver"));
        Assert.Equal(image, world.SpriteImage(entity));
        AssertNear(new Vector2(0.2f, 0.2f), world.SpriteSize(entity)!.Value);
        AbyssException none = Assert.Throws<AbyssException>(() => world.SetSpriteImage(entity, image, "bronze"));
        Assert.Equal(AbyssStatus.InvalidSpriteSheet, none.Status);
        Assert.Contains("has no slice called `bronze`; it has gold, silver", none.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => world.SetSpriteImage(entity, image, string.Empty));

        Assert.True(world.PreviewSpriteFrame(entity, Coins, Gold.Id));
        Assert.True(world.EndSpritePreview(entity));
        Assert.False(world.EndSpritePreview(entity), "ended already");
        Assert.False(world.PreviewSpriteFrame(entity + (1UL << 32), Coins, null), "no such entity");
    }

    /// <summary>Two sizes the same but for what a float leaves over.</summary>
    private static void AssertNear(Vector2 expected, Vector2 actual) =>
        Assert.True(Vector2.Distance(expected, actual) < 1e-5f, $"{actual}, not {expected}");
}
