using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Render textures from C#: a <c>.rtex</c> file read as written, a camera's Target Texture written in a
/// scene as the file it names, and one made by code that a camera is pointed at.
/// </summary>
public sealed class RenderTextureTests : IDisposable
{
    private const string Monitor = "screens/monitor.rtex";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-render-texture-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public RenderTextureTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "screens"));
        File.WriteAllText(Path.Combine(_root, "screens", "monitor.rtex"), new RenderTextureFile { Width = 256, Height = 128 }.ToJson());
    }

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
    /// A file is read as it is written, every field said; what it leaves out is as a new one has it,
    /// and what is no size or filter is refused. Its picture's size is a share of the screen where it is
    /// sized by one, a pixel at least and no more than the largest.
    /// </summary>
    [Fact]
    public void ARenderTexturesFileIsReadAsItIsWritten()
    {
        var texture = new RenderTextureFile { Size = RenderTextureSize.Screen, Scale = 0.5f, Hdr = true, Mipmaps = true, Filter = RenderTextureFilter.Nearest };
        string json = texture.ToJson();
        Assert.Equal(texture, RenderTextureFile.Parse(json));
        Assert.Contains("\"abyssRenderTexture\": 1", json, StringComparison.Ordinal);
        Assert.Contains("\"size\": \"screen\"", json, StringComparison.Ordinal);
        Assert.Contains("\"mipmaps\": true", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", json, StringComparison.Ordinal);
        Assert.Equal(new RenderTextureFile(), RenderTextureFile.Parse("{}"));

        Assert.Equal((960, 540), texture.SizeOn(1920, 1080));
        Assert.Equal((1, 1), (texture with { Scale = 0f }).SizeOn(1920, 1080));
        Assert.Equal((512, 512), new RenderTextureFile().SizeOn(1, 1));
        Assert.Equal((RenderTextureFile.Largest, 512), new RenderTextureFile { Width = 100_000 }.SizeOn(1, 1));
        Assert.Equal("Screen x 0.5, HDR", texture.Described());
        Assert.Equal("512 x 512", new RenderTextureFile().Described());

        Assert.Throws<FormatException>(() => RenderTextureFile.Parse("{ \"size\": \"huge\" }"));
        Assert.Throws<FormatException>(() => RenderTextureFile.Parse("{ \"filter\": \"blurry\" }"));
        Assert.Throws<FormatException>(() => RenderTextureFile.Parse("[]"));
        Assert.Throws<FormatException>(() => RenderTextureFile.Parse("not json"));
        Assert.True(RenderTextureFile.Is("ui/Monitor.RTEX"));
        Assert.False(RenderTextureFile.Is("ui/monitor.png"));
    }

    /// <summary>
    /// A camera's Target Texture is a render texture it names: so the engine says of its field, which a
    /// scene writes as the file - <c>{"renderTexture": path, "guid": ...}</c> - and reads back the same.
    /// </summary>
    [Fact]
    public void ACamerasTargetTextureIsWrittenAsTheFile()
    {
        World world = Made();
        ComponentId target = world.LayoutOf("TargetTexture").Id;
        FieldHint texture = Assert.Single(world.HintsOf(target), hint => hint.Asset != FieldAsset.None);
        Assert.Equal(("texture", FieldAsset.RenderTexture), (texture.Field, texture.Asset));

        AssetDatabase database = AssetDatabase.Open(_root);
        AssetGuid id = database.IdOf(Monitor);
        SceneLoad load = SceneFile.Apply(world, MonitorCamera(id), database);
        Assert.Empty(load.Notes);
        string json = SceneJson.ToJson(SceneFile.Capture(world, [.. load.Entities], database).Document);

        Assert.Contains($"\"renderTexture\": \"{Monitor}\"", json, StringComparison.Ordinal);
        Assert.Contains($"\"guid\": \"{id}\"", json, StringComparison.Ordinal);
        Assert.Contains("\"every_frame\": 0", json, StringComparison.Ordinal);
        SceneField field = SceneJson.Parse(json).Entities[0].Components.Single(component => component.Name == "TargetTexture").Fields.Single(each => each.Name == "texture");
        Assert.Equal(new SceneReference(FieldAsset.RenderTexture, Monitor, id), field.Reference);
        Assert.Equal(json, SceneJson.ToJson(SceneJson.Parse(json)));
    }

    /// <summary>
    /// Code makes a render texture with no file and points a camera at it, and at the screen again; a
    /// file's loads as an image and is read again as it is saved. What is no camera, an image that is no
    /// render texture, a size of nothing and a file that is no render texture's are refused.
    /// </summary>
    [Fact]
    public void CodeMakesARenderTextureAndPointsACameraAtIt()
    {
        World world = Made();
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneLoad load = SceneFile.Apply(world, MonitorCamera(AssetGuid.None), database);
        ulong camera = load.Entities[0];

        ImageId made = world.CreateRenderTexture(320, 180, hdr: true);
        world.Cameras.SetTexture(camera, made);
        world.RunBevyFrame();
        world.Cameras.SetTexture(camera, null);
        world.RunBevyFrame();

        ImageId file = world.LoadImage(Monitor);
        world.Cameras.SetTexture(camera, file);
        File.WriteAllText(Path.Combine(_root, "screens", "monitor.rtex"), new RenderTextureFile { Hdr = true }.ToJson());
        world.ReloadRenderTexture(Monitor);

        ImageId pixels = world.CreateImage(1, 1, [0, 0, 0, 255]);
        Assert.Equal(AbyssStatus.InvalidImage, Assert.Throws<AbyssException>(() => world.Cameras.SetTexture(camera, pixels)).Status);
        ulong nobody = load.Entities[1];
        Assert.Equal(AbyssStatus.InvalidImage, Assert.Throws<AbyssException>(() => world.Cameras.SetTexture(nobody, made)).Status);
        Assert.Equal(AbyssStatus.InvalidImage, Assert.Throws<AbyssException>(() => world.CreateRenderTexture(0, 10)).Status);
        Assert.Throws<AbyssException>(() => world.ReloadRenderTexture("screens/monitor.png"));
    }

    /// <summary>
    /// A camera code points at a render texture drawing only when asked draws again when code asks;
    /// asking one drawing at every frame changes nothing, and asking what is no camera is refused. A
    /// render texture with mipmaps is made as one without, and the editor shows its picture in a
    /// texture it paints, but in the id kept for nothing.
    /// </summary>
    [Fact]
    public void CodeAsksACameraToDrawAgain()
    {
        World world = Made();
        AssetDatabase database = AssetDatabase.Open(_root);
        SceneLoad load = SceneFile.Apply(world, MonitorCamera(AssetGuid.None), database);
        (ulong camera, ulong nobody) = (load.Entities[0], load.Entities[1]);

        ImageId photo = world.CreateRenderTexture(256, 256, mipmaps: true);
        world.Cameras.SetTexture(camera, photo, everyFrame: false);
        world.RunBevyFrame();
        world.Cameras.Redraw(camera);
        world.RunBevyFrame();
        world.Cameras.SetTexture(camera, photo);
        world.Cameras.Redraw(camera);
        Assert.Equal(AbyssStatus.InvalidImage, Assert.Throws<AbyssException>(() => world.Cameras.Redraw(nobody)).Status);

        world.EnablePainting();
        world.ShowImageIn(7, photo);
        world.ShowImageIn(7, photo);
        Assert.Throws<AbyssException>(() => world.ShowImageIn(uint.MaxValue, photo));
    }

    /// <summary>A world reading the test's folder, its first frame run, disposed with the test.</summary>
    private World Made()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        world.RunBevyFrame();
        return world;
    }

    /// <summary>A scene of a camera whose Target Texture names the render texture <paramref name="id"/> is, none for <see cref="AssetGuid.None"/>.</summary>
    private static SceneDocument MonitorCamera(AssetGuid id) => SceneJson.Parse(id.Known
        ? $$"""
            {
              "abyssScene": {{SceneDocument.CurrentVersion}},
              "assets": [],
              "entities": [
                { "id": 1, "name": "Monitor Camera", "transform": {}, "components": { "Camera3d": {}, "TargetTexture": { "texture": { "renderTexture": "{{Monitor}}", "guid": "{{id}}" }, "every_frame": false } } }
              ]
            }
            """
        : $$"""
            {
              "abyssScene": {{SceneDocument.CurrentVersion}},
              "assets": [],
              "entities": [
                { "id": 1, "name": "Monitor Camera", "transform": {}, "components": { "Camera3d": {} } },
                { "id": 2, "name": "Lamp", "transform": {} }
              ]
            }
            """);
}
