using System.Numerics;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Where the Scene panel looked in each scene, kept in the project's cache folder: read back by the
/// next editor, the scene open last found where it was moved; a record that cannot be read, or a
/// place that is no place, kept as nothing; and the camera put back where it was, its way out of 2D
/// with it.
/// </summary>
public sealed class SceneViewsTests : IDisposable
{
    private const float Close = 1e-3f;

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-scene-views-{Guid.NewGuid():N}");

    public SceneViewsTests()
    {
        foreach (string file in new[] { "assets/scenes/level1.scene", "assets/scenes/level2.scene" })
        {
            string full = Path.Combine(_game, file);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, "x");
        }
    }

    private string Assets => Path.Combine(_game, "assets");

    private string Kept => Path.Combine(_game, TextureCache.FolderName, SceneViews.FileName);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private static SceneCameraPlace Askew(bool twoD = false) => new(
        new Vector3(12.5f, -3f, 40.25f),
        Quaternion.Normalize(Quaternion.CreateFromYawPitchRoll(0.6f, -0.5f, 0f)),
        7.5f,
        Orthographic: twoD,
        TwoD: twoD,
        Before2D: twoD ? Quaternion.Normalize(Quaternion.CreateFromYawPitchRoll(-1.1f, -0.3f, 0f)) : null,
        OrthographicBefore2D: twoD);

    private static void Near(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) <= Close, $"{actual} is not {expected}");

    private static void SameTurn(Quaternion expected, Quaternion actual) =>
        Assert.True(Math.Abs(Quaternion.Dot(expected, actual)) > 0.99999f, $"{actual} is not {expected}");

    /// <summary>
    /// What one editor keeps the next reads: each scene's place, in 2D with its way back out, and the
    /// scene open last; in the cache folder, which version control leaves out.
    /// </summary>
    [Fact]
    public void WhereEachSceneWasLookedAtIsReadBackByTheNextEditor()
    {
        AssetDatabase database = AssetDatabase.Open(Assets);
        AssetGuid first = database.IdOf("scenes/level1.scene");
        AssetGuid second = database.IdOf("scenes/level2.scene");
        var views = new SceneViews();
        Assert.True(views.Open(_game));

        views.Follow(first, Askew());
        views.Follow(second, Askew(twoD: true));
        Assert.True(views.Changed);
        views.Save();
        Assert.False(views.Changed);
        Assert.Null(views.Problem);
        Assert.True(File.Exists(Kept));
        Assert.True(File.Exists(Path.Combine(_game, TextureCache.FolderName, ".gitignore")));

        var next = new SceneViews();
        Assert.True(next.Open(_game));
        Assert.Equal(Askew(), next.Of(first));
        Assert.Equal(Askew(twoD: true), next.Of(second));
        Assert.Equal(second, next.LastScene);
        Assert.Equal("scenes/level2.scene", next.LastSceneIn(database, Assets));
        Assert.False(next.Changed);
    }

    /// <summary>
    /// Following the same place changes nothing, so nothing is written for it; a scene never saved,
    /// which has no identity, keeps nothing, nor a place with a number that is none; and with no
    /// project nothing is written.
    /// </summary>
    [Fact]
    public void OnlyAChangeOfASavedSceneIsKept()
    {
        AssetGuid scene = AssetDatabase.Open(Assets).IdOf("scenes/level1.scene");
        var views = new SceneViews();
        views.Open(_game);

        views.Follow(scene, Askew());
        views.Save();
        views.Follow(scene, Askew());
        Assert.False(views.Changed, "the same place again");

        views.Follow(AssetGuid.None, Askew(twoD: true));
        Assert.False(views.Changed, "a scene never saved");
        Assert.Equal(scene, views.LastScene);

        views.Follow(scene, Askew() with { Pivot = new Vector3(float.NaN, 0f, 0f) });
        Assert.False(views.Changed, "a place nobody could look from");
        Assert.Equal(Askew(), views.Of(scene));

        var none = new SceneViews();
        Assert.False(none.Open(string.Empty));
        none.Follow(scene, Askew());
        none.Save();
        Assert.Null(none.Problem);
    }

    /// <summary>
    /// The scene open last is found where it was moved, by its identity, and is none once its file
    /// has gone.
    /// </summary>
    [Fact]
    public void TheSceneOpenLastIsFoundWhereItWasMoved()
    {
        AssetDatabase database = AssetDatabase.Open(Assets);
        AssetGuid scene = database.IdOf("scenes/level1.scene");
        var views = new SceneViews();
        views.Open(_game);
        views.Follow(scene, Askew());

        Directory.CreateDirectory(Path.Combine(Assets, "levels"));
        File.Move(Path.Combine(Assets, "scenes", "level1.scene"), Path.Combine(Assets, "levels", "level1.scene"));
        File.Move(Path.Combine(Assets, "scenes", "level1.scene.abyss"), Path.Combine(Assets, "levels", "level1.scene.abyss"));
        database.Refresh();
        Assert.Equal("levels/level1.scene", views.LastSceneIn(database, Assets));

        File.Delete(Path.Combine(Assets, "levels", "level1.scene"));
        Assert.Null(views.LastSceneIn(database, Assets));
    }

    /// <summary>
    /// A record that cannot be read is no record, and says so; one from another version is passed
    /// over; and a place that is no place - a number that is none, a turn of no length, no size - is
    /// not kept, the others beside it are.
    /// </summary>
    [Fact]
    public void WhatCannotBeReadIsKeptAsNothing()
    {
        AssetGuid good = AssetGuid.Parse("2c41aa00aa00aa00aa00aa00aa00aa00");
        AssetGuid broken = AssetGuid.Parse("3d52bb00bb00bb00bb00bb00bb00bb00");
        Directory.CreateDirectory(Path.GetDirectoryName(Kept)!);

        File.WriteAllText(Kept, "{ not json");
        var unread = new SceneViews();
        Assert.True(unread.Open(_game));
        Assert.NotNull(unread.Problem);
        Assert.False(unread.LastScene.Known);

        File.WriteAllText(Kept, $$"""{ "version": 99, "lastScene": "{{good}}", "scenes": {} }""");
        var other = new SceneViews();
        other.Open(_game);
        Assert.False(other.LastScene.Known);
        Assert.Null(other.Problem);

        foreach (string bad in new[]
        {
            """{ "pivot": [0, "NaN", 0], "rotation": [0, 0, 0, 1], "size": 5, "orthographic": false, "twoD": false }""",
            """{ "pivot": [0, 0, 0], "rotation": [0, 0, 0, 0], "size": 5, "orthographic": false, "twoD": false }""",
            """{ "pivot": [0, 0, 0], "rotation": [0, 0, 0, 1], "size": 0, "orthographic": false, "twoD": false }""",
            """{ "pivot": [0, 0], "rotation": [0, 0, 0, 1], "size": 5, "orthographic": false, "twoD": false }""",
        })
        {
            File.WriteAllText(Kept, $$"""
                { "version": 1, "scenes": {
                    "{{good}}": { "pivot": [1, 2, 3], "rotation": [0, 0, 0, 2], "size": 5, "orthographic": true, "twoD": false },
                    "{{broken}}": {{bad}} } }
                """);
            var views = new SceneViews();
            views.Open(_game);
            Assert.Null(views.Of(broken));
            SceneCameraPlace kept = Assert.IsType<SceneCameraPlace>(views.Of(good));
            Near(new Vector3(1f, 2f, 3f), kept.Pivot);
            SameTurn(Quaternion.Identity, kept.Rotation);
            Assert.True(kept.Orthographic);
        }
    }

    /// <summary>
    /// The camera is put back where it was kept, at once: in 3D as it looked, orthographic or not; in
    /// 2D with the way it looked before, which leaving 2D turns back to; or, with none, the view from
    /// in front and to the right.
    /// </summary>
    [Fact]
    public void TheCameraIsPutBackWhereItWasKept()
    {
        var looked = new FlyCamera();
        looked.LookAt(new Vector3(4f, 1f, -9f), Quaternion.CreateFromYawPitchRoll(-0.8f, -0.4f, 0f), 6f, instant: true, orthographic: true);
        SceneCameraPlace inThreeD = looked.Kept;

        var camera = new FlyCamera();
        camera.PutBack(inThreeD);
        Assert.False(camera.Moving, "at once");
        Assert.Equal(inThreeD, camera.Kept);
        Assert.True(camera.Flat);

        looked.SetOrthographic(false, instant: true);
        Quaternion before = looked.Rotation;
        looked.SetTwoD(true, instant: true);
        SceneCameraPlace inTwoD = looked.Kept;
        Assert.True(inTwoD.TwoD);
        SameTurn(before, inTwoD.Before2D!.Value);

        var again = new FlyCamera();
        again.PutBack(inTwoD);
        Assert.True(again.TwoD);
        Near(inTwoD.Pivot, again.Pivot);
        again.SetTwoD(false, instant: true);
        SameTurn(before, again.Rotation);
        Assert.False(again.Orthographic);

        var fresh = new FlyCamera();
        fresh.PutBack(inTwoD with { Before2D = null });
        fresh.SetTwoD(false, instant: true);
        SameTurn(FlyCamera.FromFrontRight, fresh.Rotation);
    }
}
