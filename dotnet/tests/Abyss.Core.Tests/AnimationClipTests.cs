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
        Assert.StartsWith("{\n  \"abyssClip\": 1,\n  \"samples\": 12,\n  \"loop\": true,", text, StringComparison.Ordinal);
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
        AnimationClipDocument bare = AnimationClipDocument.Parse("""{ "abyssClip": 1, "frames": null }""");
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

    /// <summary>
    /// A turn keyed as orientations is written and read back as it was - its path, its keys in the
    /// order of their times, each rotation of unit length, a key held as it was - copied with the
    /// clip, and as long as its last key reaches; one keyed as angles is three curves of degrees.
    /// </summary>
    [Fact]
    public void OrientationsAreWrittenAndReadBackAsTheyWere()
    {
        var quarter = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        var document = new AnimationClipDocument();
        document.Curves.Add(new ClipCurve("Transform.rotation.y", false, [new CurveKey(0f, 0f), new CurveKey(1f, 720f)]) { Path = "Door" });
        document.Orientations.Add(new ClipOrientation(false, [
            new OrientationKey(0f, Quaternion.Identity),
            new OrientationKey(2.5f, quarter) { Ease = KeyEase.Constant },
        ]) { Path = "Head" });
        Assert.Equal(2.5f, document.Length);

        string text = document.Text();
        Assert.Contains("\"orientations\"", text, StringComparison.Ordinal);
        Assert.Contains("\"constant\"", text, StringComparison.Ordinal);
        AnimationClipDocument read = AnimationClipDocument.Parse(text);
        Assert.Equal(document.Orientations, read.Orientations);
        Assert.Equal("Transform.rotation.y", Assert.Single(read.Curves).Field);
        Assert.Equal(text, read.Text());
        Assert.Equal(document.Orientations, read.Copy().Orientations);

        AnimationClipDocument scaled = AnimationClipDocument.Parse("""
            { "abyssClip": 1, "orientations": [ { "smooth": true, "keys": [{ "time": 1, "rotation": [0, 0, 0, 1] }, { "time": 0, "rotation": [0, 0, 3, 0] }] } ] }
            """);
        ClipOrientation track = Assert.Single(scaled.Orientations);
        Assert.Equal((string.Empty, true), (track.Path, track.Smooth));
        Assert.Equal([0f, 1f], track.Keys.Select(key => key.Time));
        Assert.Equal(new Quaternion(0f, 0f, 1f, 0f), track.Keys[0].Rotation);
        Assert.Equal(KeyEase.Smooth, track.EaseOf(track.Keys[0]));
    }

    /// <summary>
    /// A model's clip's root motion copied into a clip file is written and read back as it was - its
    /// keys, where it was taken from - copied with the clip, and as long as its last key reaches; a clip
    /// with none writes none.
    /// </summary>
    [Fact]
    public void RootMotionIsWrittenAndReadBackAsItWas()
    {
        var document = new AnimationClipDocument
        {
            Root = new ClipRootMotion([
                new RootMotionKey(0f, Vector3.Zero, 0f),
                new RootMotionKey(1.5f, new Vector3(0f, 0f, 2.25f), MathF.PI / 4f),
            ]) { FromTop = true },
        };
        Assert.Equal(1.5f, document.Length);

        string text = document.Text();
        Assert.Contains("\"fromTop\": true", text, StringComparison.Ordinal);
        AnimationClipDocument read = AnimationClipDocument.Parse(text);
        Assert.Equal(document.Root, read.Root);
        Assert.Equal(text, read.Text());
        Assert.Equal(document.Root, read.Copy().Root);

        Assert.DoesNotContain("\"root\"", new AnimationClipDocument().Text(), StringComparison.Ordinal);
        Assert.Null(AnimationClipDocument.Parse("""{ "abyssClip": 1, "root": null }""").Root);
    }

    /// <summary>
    /// A clip's curves are put in the order an editor lists them: by path, the Animator's own first and
    /// an object's own just before what is under it, then by the rank of their fields, then by name; its
    /// orientations by path, a transform's before a game's turn's. Each one's new place is given by its old.
    /// </summary>
    [Fact]
    public void CurvesAreOrderedByPathRankAndName()
    {
        var document = new AnimationClipDocument();
        ClipCurve Curve(string path, string field) => new(field, false, [new CurveKey(0f, 0f)]) { Path = path };
        document.Curves.AddRange(
        [
            Curve("Arm 2", "Transform.translation.x"),
            Curve("Arm/Hand", "Transform.scale.x"),
            Curve(string.Empty, "Acme.Game.Footing.Plant"),
            Curve("Arm", "Transform.scale.x"),
            Curve("Arm", "Transform.translation.y"),
            Curve("Arm", "Transform.translation.x"),
        ]);
        document.Orientations.Add(new ClipOrientation(false, [new OrientationKey(0f, Quaternion.Identity)]) { Path = "Arm", Field = "Acme.Game.Gait.Aim" });
        document.Orientations.Add(new ClipOrientation(false, [new OrientationKey(0f, Quaternion.Identity)]) { Path = "Arm" });

        // Places before scales, as a dopesheet lists them.
        int Rank(string field) => field.Contains(".translation.", StringComparison.Ordinal) ? 0 : field.Contains(".scale.", StringComparison.Ordinal) ? 1 : 2;
        (int[] curves, int[] tracks) = document.Order(Rank);

        Assert.Equal(
            [
                (string.Empty, "Acme.Game.Footing.Plant"),
                ("Arm", "Transform.translation.x"),
                ("Arm", "Transform.translation.y"),
                ("Arm", "Transform.scale.x"),
                ("Arm/Hand", "Transform.scale.x"),
                ("Arm 2", "Transform.translation.x"),
            ],
            document.Curves.Select(curve => (curve.Path, curve.Field)));
        Assert.Equal([5, 4, 0, 3, 2, 1], curves);
        Assert.Equal([null, "Acme.Game.Gait.Aim"], document.Orientations.Select(track => track.Field));
        Assert.Equal([1, 0], tracks);
    }

    /// <summary>
    /// A track of orientations is sampled as the engine samples it: a held key exactly until the
    /// next, the short way at an even pace, its first key's before it and its last's after; smooth,
    /// through its keys, and between them the rotation the engine's own test pins
    /// (rotation/tests.rs, a_smooth_track_goes_through_its_keys).
    /// </summary>
    [Fact]
    public void OrientationsAreSampledAsTheEngineSamplesThem()
    {
        static Quaternion About(Vector3 axis, float radians) => Quaternion.CreateFromAxisAngle(axis, radians);
        static void Near(Quaternion expected, Quaternion actual)
        {
            Quaternion side = Quaternion.Dot(expected, actual) < 0f ? -actual : actual;
            Assert.True(
                MathF.Abs(expected.X - side.X) < 2e-5f && MathF.Abs(expected.Y - side.Y) < 2e-5f && MathF.Abs(expected.Z - side.Z) < 2e-5f && MathF.Abs(expected.W - side.W) < 2e-5f,
                $"{expected} is not {actual}");
        }

        Quaternion end = About(Vector3.UnitY, 270f * MathF.PI / 180f);
        var held = new ClipOrientation(false, [new OrientationKey(0f, Quaternion.Identity) { Ease = KeyEase.Constant }, new OrientationKey(1f, end)]);
        Assert.Equal(Quaternion.Identity, held.Sample(0.999f));
        Assert.Equal((end, end, Quaternion.Identity), (held.Sample(1f), held.Sample(5f), held.Sample(-1f)));
        ClipOrientation straight = held with { Keys = [held.Keys[0] with { Ease = KeyEase.Curve }, held.Keys[1]] };
        Near(About(Vector3.UnitY, -MathF.PI / 4f), straight.Sample(0.5f));

        var smooth = new ClipOrientation(true, [
            new OrientationKey(0f, Quaternion.Identity),
            new OrientationKey(0.5f, About(Vector3.UnitY, 1f)),
            new OrientationKey(1f, About(Vector3.UnitY, 1f) * About(Vector3.UnitX, 1f)),
            new OrientationKey(2f, About(Vector3.UnitZ, -0.5f)),
        ]);
        Assert.All(smooth.Keys, key => Near(key.Rotation, smooth.Sample(key.Time)));
        Near(new Quaternion(0.2408327f, 0.5050962f, -0.1210774f, 0.8198889f), smooth.Sample(0.75f));
        Near(new Quaternion(0.2171174f, 0.4645214f, -0.1186118f, 0.8503007f), (smooth with { Smooth = false }).Sample(0.75f));
        Assert.Equal(1f, smooth.Sample(1.5f).Length(), 4);
    }

    /// <summary>What is not a clip file is refused, saying why.</summary>
    [Theory]
    [InlineData("not json", "It is not JSON")]
    [InlineData("""{ "abyssController": 1 }""", "does not say \"abyssClip\"")]
    [InlineData("""{ "abyssClip": 2 }""", "It is version 2, and this build reads version 1 alone")]
    [InlineData("""{ "abyssClip": 1, "samples": 0 }""", "Its samples, 0, are not above 0")]
    [InlineData("""{ "abyssClip": 1, "samples": 1001 }""", "Its samples, 1001,")]
    [InlineData("""{ "abyssClip": 1, "loop": "yes" }""", "neither true nor false")]
    [InlineData("""{ "abyssClip": 1, "frames": {} }""", "Its \"frames\" are not a list")]
    [InlineData("""{ "abyssClip": 1, "frames": [ { "time": 0 } ] }""", "a frame that is not a time and an image")]
    [InlineData("""{ "abyssClip": 1, "frames": [ { "time": -1, "image": "a.png" } ] }""", "a frame that is not a time and an image")]
    [InlineData("""{ "abyssClip": 1, "frames": [ { "time": 0, "image": "a.png", "guid": "abc" } ] }""", "image's identity, \"abc\", is not one")]
    [InlineData("""{ "abyssClip": 1, "frames": [ { "time": 0, "image": "a.png", "slice": 7 } ] }""", "slice, 7, is not sixteen")]
    [InlineData("""{ "abyssClip": 1, "events": [ { "time": 0 } ] }""", "an event that is not a time, a type and fields")]
    [InlineData("""{ "abyssClip": 1, "curves": [ { "field": "Speed" } ] }""", "a curve that is not a field")]
    [InlineData("""{ "abyssClip": 1, "markers": [ { "time": 0, "name": " " } ] }""", "a sync marker that is not a time and a name")]
    [InlineData("""{ "abyssClip": 1, "orientations": [ { "keys": [{ "time": 0, "rotation": [0, 0, 0, 0] }] } ] }""", "orientations that are not keys of a time and a quaternion")]
    [InlineData("""{ "abyssClip": 1, "orientations": [ { "keys": [{ "time": 0, "rotation": [0, 0, 1] }] } ] }""", "orientations that are not keys of a time and a quaternion")]
    [InlineData("""{ "abyssClip": 1, "orientations": [ { "keys": [[0, 0, 0, 0, 1]] } ] }""", "orientations that are not keys of a time and a quaternion")]
    [InlineData("""{ "abyssClip": 1, "orientations": [ { "keys": [{ "time": 0, "rotation": [0, 0, 0, 1], "value": 1 }] } ] }""", "orientations that are not keys of a time and a quaternion")]
    [InlineData("""{ "abyssClip": 1, "curves": [ { "field": "Speed.x", "keys": [[0, 1]] } ] }""", "a curve that is not a field")]
    [InlineData("""{ "abyssClip": 1, "curves": [ { "field": "Speed.x", "keys": [{ "time": 0, "value": 1, "spin": 2 }] } ] }""", "a curve that is not a field")]
    [InlineData("""{ "abyssClip": 1, "curves": [ { "field": "Speed.x", "keys": [{ "time": 0, "value": 1, "in": "flat" }] } ] }""", "a curve that is not a field")]
    [InlineData("""{ "abyssClip": 1, "root": { "keys": [] } }""", "root motion that is not keys")]
    [InlineData("""{ "abyssClip": 1, "root": { "keys": [{ "time": 0, "move": [0, 0], "turn": 0 }] } }""", "root motion that is not keys")]
    [InlineData("""{ "abyssClip": 1, "root": { "keys": [{ "time": 1, "move": [0, 0, 0], "turn": 0 }, { "time": 0, "move": [0, 0, 0], "turn": 0 }] } }""", "root motion that is not keys")]
    [InlineData("""{ "abyssClip": 1, "root": { "keys": [{ "time": 0, "move": [0, 0, 0], "turn": 0 }], "speed": 2 } }""", "root motion that is not keys")]
    [InlineData("""{ "abyssClip": 1, "root": { "fromTop": 1, "keys": [{ "time": 0, "move": [0, 0, 0], "turn": 0 }] } }""", "root motion that is not keys")]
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
