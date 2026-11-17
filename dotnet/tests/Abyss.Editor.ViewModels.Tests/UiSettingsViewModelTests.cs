using Abyss.Core;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Project Settings' UI in the editor: read as a game opens and told to the world, written as each
/// change is made, its theme named by its path and identity, and left alone where it cannot be read.
/// </summary>
public sealed class UiSettingsViewModelTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-ui-settings-vm-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public UiSettingsViewModelTests() => Directory.CreateDirectory(Path.Combine(_game, "assets", "ui"));

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private World Project()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_game, "assets")) });
        _worlds.Add(world);
        return world;
    }

    /// <summary>
    /// A game opened is its settings, told to the world; one with none has the defaults and writes
    /// nothing until they are changed; each change is written and told; with no game, nothing changes.
    /// </summary>
    [Fact]
    public void AGameOpenedIsItsSettingsToldAndEachChangeWritten()
    {
        World world = Project();
        var engine = new Counting(world);
        AssetGuid theme = AssetGuid.Parse("00112233445566778899aabbccddeeff");
        var ui = new UiSettingsViewModel(engine, path => path == "ui/theme.css" ? theme : AssetGuid.None);
        Assert.Equal("There is no game open, whose interface this would be", ui.WhyNot);
        ui.SetTheme("ui/theme.css");
        Assert.Null(ui.Theme);

        ui.Open(_game);
        Assert.Equal(1, engine.Posted);
        Assert.Null(ui.WhyNot);
        Assert.Equal((null, 1920f, 1080f, 1f, true), (ui.Theme, ui.ReferenceWidth, ui.ReferenceHeight, ui.MatchHeight, ui.Scaled));
        Assert.False(File.Exists(UiSettings.FileIn(_game)));
        ui.Open(_game);
        Assert.Equal(1, engine.Posted);

        ui.SetTheme("ui/theme.css");
        Assert.Equal(2, engine.Posted);
        UiSettings written = UiSettings.Read(_game);
        Assert.Equal(("ui/theme.css", theme), (written.Theme, written.ThemeId));

        ui.SetReference(1280f, 720f);
        ui.SetReference(0f, 720f);
        ui.SetMatchHeight(0.25f);
        Assert.Equal(0.25f, ui.MatchHeight);
        ui.SetMatchHeight(3f);
        Assert.Equal(1f, ui.MatchHeight);
        ui.SetMatchHeight(-2f);
        Assert.Equal(0f, ui.MatchHeight);
        ui.SetMatchHeight(1f);
        ui.SetScaled(false);
        written = UiSettings.Read(_game);
        Assert.Equal((1280f, 720f, 1f, false), (written.ReferenceWidth, written.ReferenceHeight, written.MatchHeight, written.Scaled));
        int posted = engine.Posted;
        ui.SetScaled(false);
        Assert.Equal(posted, engine.Posted);
        ui.Retell();
        Assert.Equal(posted + 1, engine.Posted);

        ui.SetTheme(null);
        Assert.Null(UiSettings.Read(_game).Theme);
    }

    /// <summary>A game whose settings cannot be read is left as it is, saying why, and nothing changes them.</summary>
    [Fact]
    public void SettingsThatCannotBeReadAreLeftAsTheyAre()
    {
        Directory.CreateDirectory(Path.Combine(_game, "settings"));
        File.WriteAllText(UiSettings.FileIn(_game), "not json");
        var ui = new UiSettingsViewModel(new Counting(Project()), _ => AssetGuid.None);
        ui.Open(_game);
        Assert.StartsWith("settings/ui.json could not be read", ui.Problem, StringComparison.Ordinal);
        Assert.Equal(ui.Problem, ui.WhyNot);
        ui.SetReference(800f, 600f);
        Assert.Equal("not json", File.ReadAllText(UiSettings.FileIn(_game)));
    }

    private sealed class Counting(World world) : IEngineGateway
    {
        public int Posted { get; private set; }

        public void Post(Action<World> work)
        {
            Posted++;
            work(world);
        }
    }
}
