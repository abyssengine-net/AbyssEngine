using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Editor.ViewModels;
using ModelContextProtocol;

namespace Abyss.Editor.Agents.Tests;

/// <summary>
/// The tool that builds the game, called as the server calls it while the editor runs its frames: a Build Profile built as
/// Build Settings' Build builds it, never uploaded, answered with what it made or what went wrong; how far it has come
/// said as it goes, other calls answered meanwhile, and the build going on when the call is cut short; refused, with why,
/// where the editor cannot build it now.
/// </summary>
public sealed class EditorBuildToolsTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-agent-build-{Guid.NewGuid():N}", "Lantern");
    private readonly List<EngineThread> _engines = [];

    public EditorBuildToolsTests()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "scenes"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
        File.WriteAllText(Path.Combine(Assets, "scenes", "level.scene"), """{ "abyssScene": 1, "entities": [ { "id": 1, "name": "Lamp", "transform": {} } ] }""");

        // Its profiles are its own: Windows' set to upload, as only a store's can, and one for a console this editor
        // knows nothing of.
        List<BuildProfile> profiles = BuildProfiles.Defaults();
        BuildProfile windows = profiles.Single(profile => profile.Id == "win64");
        windows.AndroidUpload = true;
        windows.IOSUpload = true;
        profiles.Add(new BuildProfile("console", "Console", "Switch"));
        new BuildSettings { Profiles = profiles, Scenes = { new BuildScene("scenes/level.scene", AssetGuid.None) } }.Write(_game);
        new PlayerSettings { Product = "Lantern" }.Write(_game);
    }

    private string Assets => Path.Combine(_game, "assets");

    public void Dispose()
    {
        foreach (EngineThread engine in _engines)
        {
            engine.Dispose();
        }

        try
        {
            Directory.Delete(Path.GetDirectoryName(_game)!, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// A build is answered once it has ended, with the profile, its platform, what it made under the game's folder, how
    /// long it took, and what its build warned of; Build Settings shows the profile, built with its uploads off, and
    /// editor_state says how it ended. A profile is named by its id or its name.
    /// </summary>
    [Fact]
    public async Task ABuildIsAnsweredWithWhatItMade()
    {
        (EditorTools tools, EditorViewModel editor, EngineThread engine) = Editor(new Publisher { Said = ["Steamworks.NET is not trimmed: NativeAOT cannot vouch for it"] });

        JsonNode built = Parse(await Run(tools.Build(), engine, editor));
        Assert.Equal(("win64", "Windows", true), ((string?)built["profile"], (string?)built["platform"], (bool?)built["built"]));
        Assert.Equal("builds/win64/Lantern.exe", (string?)built["output"]);
        Assert.True((double?)built["took"] >= 0);
        Assert.Empty(Strings(built["errors"]));
        Assert.Equal(["Steamworks.NET is not trimmed: NativeAOT cannot vouch for it"], Strings(built["warnings"]));
        Assert.Equal(0, (int?)built["more"]);
        Assert.True(File.Exists(Path.Combine(_game, "builds", "win64", "Lantern.exe")));
        Assert.True(File.Exists(Path.Combine(_game, "builds", "win64", Pack.Main)));

        (string Shown, bool AndroidUpload, bool IOSUpload, bool Kept) after = engine.Do(_ =>
            (editor.BuildSettings.Shown.Id, editor.Build.Profile.AndroidUpload, editor.Build.Profile.IOSUpload, editor.BuildSettings.Shown.AndroidUpload));
        Assert.Equal(("win64", false, false, true), after);

        JsonNode state = Parse(await tools.EditorState(CancellationToken.None));
        Assert.Equal(built.ToJsonString(), state["build"]!.ToJsonString());

        Assert.True((bool?)Parse(await Run(tools.Build(" WINDOWS "), engine, editor))["built"]);
    }

    /// <summary>A build that fails is answered with what went wrong, as the compiler wrote it, and nothing made.</summary>
    [Fact]
    public async Task WhatWentWrongIsAnswered()
    {
        (EditorTools tools, EditorViewModel editor, EngineThread engine) = Editor(new Publisher { Refusal = "scripts/Lamp.cs(3,1): error CS1002: ; expected" });

        JsonNode built = Parse(await Run(tools.Build("win64"), engine, editor));
        Assert.False((bool?)built["built"]);
        Assert.Null(built["output"]);
        Assert.Equal(["scripts/Lamp.cs(3,1): error CS1002: ; expected"], Strings(built["errors"]));
        Assert.False((bool?)Parse(await tools.EditorState(CancellationToken.None))["build"]!["built"]);
    }

    /// <summary>
    /// What cannot be built now is refused, with why, and Build Settings shows what it did: a profile the game has not,
    /// with those it has; a platform this editor does not build; Android without its tools, saying which; a build
    /// while another is under way; anything while the editor waits on the developer; and anything with no game open.
    /// </summary>
    [Fact]
    public async Task WhatCannotBeBuiltNowIsRefusedWithWhy()
    {
        using var gate = new ManualResetEventSlim();
        (EditorTools tools, EditorViewModel editor, EngineThread engine) = Editor(new Publisher { Gate = gate });
        editor.BuildSettings.AndroidToolsMissing = () => ["the Android NDK 27 or newer, which Install Android Build Support installs"];

        McpException unknown = await Assert.ThrowsAsync<McpException>(() => tools.Build("nope"));
        Assert.StartsWith("the game has no Build Profile nope: its profiles are win64 (Windows), ", unknown.Message, StringComparison.Ordinal);
        Assert.EndsWith(", console (Console)", unknown.Message, StringComparison.Ordinal);
        await Refused("This editor builds for no platform called Switch", tools.Build("console"));
        if (engine.Do(_ => GamePlatform.Android.WhyNot) is null)
        {
            await Refused("Building for Android needs the Android NDK 27 or newer, which Install Android Build Support installs", tools.Build("android"));
        }

        Assert.Equal("win64", engine.Do(_ => editor.BuildSettings.Shown.Id));
        Assert.False(engine.Do(_ => editor.Build.Busy));

        Task<string> building = tools.Build();
        await Until(() => engine.Do(_ => editor.Build.Busy));
        await Refused("Windows is being built: editor_state says how far it has come, and how it ended once it has", tools.Build("win64"));
        gate.Set();
        Assert.True((bool?)Parse(await Run(building, engine, editor))["built"]);

        engine.Do(_ => editor.Questions.AskSceneChanged("Level", () => { }, () => { }));
        McpException waiting = await Assert.ThrowsAsync<McpException>(() => tools.Build());
        Assert.StartsWith("the editor waits for the developer to answer it", waiting.Message, StringComparison.Ordinal);

        (EditorTools nothing, _, _) = Editor(publisher: null);
        await Refused("No game is open: the editor's own scene has nothing to build", nothing.Build());
    }

    /// <summary>
    /// While it builds, the call says how far it has come, its progress counting up, and other calls are answered,
    /// editor_state saying what it is doing; a call cut short leaves it building, and so does one that outwaits its
    /// patience, which says so; editor_state then says how it ended.
    /// </summary>
    [Fact]
    public async Task ABuildSaysHowFarItHasComeAndGoesOnPastItsCall()
    {
        using var gate = new ManualResetEventSlim();
        (EditorTools tools, EditorViewModel editor, EngineThread engine) = Editor(new Publisher { Gate = gate });
        var told = new ConcurrentQueue<ProgressNotificationValue>();
        using var cut = new CancellationTokenSource();

        Task<string> call = tools.Build(progress: new Told(told), cancellationToken: cut.Token);
        await Until(() => engine.Do(_ =>
        {
            editor.Show();
            return editor.Build.Publishing;
        }));
        // The pack's progress, then the player's.
        await Until(() => told.Count(value => value.Message?.StartsWith("Building the player · 0:0", StringComparison.Ordinal) == true) >= 2);
        Assert.All(told, value => Assert.Matches("^Building (pack|the player · 0:0)", value.Message));
        List<float> counted = [.. told.Select(value => value.Progress)];
        Assert.Equal(counted.Order(), counted);
        Assert.Equal(counted.Count, counted.Distinct().Count());

        JsonNode working = Parse(await tools.EditorState(CancellationToken.None))["build"]!;
        Assert.Equal("win64", (string?)working["profile"]);
        Assert.StartsWith("Building the player · 0:0", (string?)working["working"], StringComparison.Ordinal);

        await cut.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        Assert.True(engine.Do(_ => editor.Build.Busy));
        gate.Set();
        await Ended(editor, engine);
        JsonNode ended = Parse(await tools.EditorState(CancellationToken.None))["build"]!;
        Assert.Equal(("win64", true, "builds/win64/Lantern.exe"), ((string?)ended["profile"], (bool?)ended["built"], (string?)ended["output"]));

        gate.Reset();
        var impatient = new EditorTools(editor, engine) { GameBuildPatience = TimeSpan.FromMilliseconds(50), ProgressEvery = TimeSpan.FromMilliseconds(10) };
        McpException outwaited = await Assert.ThrowsAsync<McpException>(() => impatient.Build());
        Assert.Equal("Windows is still being built after 0 minutes: editor_state says how far it has come, and how it ended once it has", outwaited.Message);
        Assert.True(engine.Do(_ => editor.Build.Busy));
        gate.Set();
        await Ended(editor, engine);
        Assert.True((bool?)Parse(await tools.EditorState(CancellationToken.None))["build"]!["built"]);
    }

    /// <summary>An editor with a game open whose executable <paramref name="publisher"/> builds, or none with no publisher.</summary>
    private (EditorTools Tools, EditorViewModel Editor, EngineThread Engine) Editor(IPlayerPublisher? publisher)
    {
        var engine = new EngineThread(() => World.Create(new WorldSetup { Assets = new AssetSetup(Assets) }));
        _engines.Add(engine);
        var editor = new EditorViewModel(engine);
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        editor.Build.Publisher = publisher;

        // Built for Windows, and shown so, whatever the tests run on.
        editor.Build.Profile = BuildProfiles.For(GamePlatform.Windows);
        editor.BuildSettings.Reload();
        editor.BuildSettings.Show(editor.BuildSettings.Profiles.First(profile => profile.Id == "win64"));
        return (new EditorTools(editor, engine) { ProgressEvery = TimeSpan.FromMilliseconds(10) }, editor, engine);
    }

    /// <summary>
    /// What <paramref name="call"/> answers, with frames run as the editor runs them while it waits: each takes what
    /// the imports and the build under way have done, and between them the engine does what the pack asks of it.
    /// </summary>
    private static async Task<string> Run(Task<string> call, EngineThread engine, EditorViewModel editor)
    {
        for (int frame = 0; frame < 20_000 && !call.IsCompleted; frame++)
        {
            engine.Do(_ => editor.Show());
            await Task.Delay(1);
        }

        return await call;
    }

    /// <summary>Runs frames until the build under way has ended.</summary>
    private static Task Ended(EditorViewModel editor, EngineThread engine) => Until(() => engine.Do(_ =>
    {
        editor.Show();
        return !editor.Build.Busy;
    }));

    private static async Task Until(Func<bool> done)
    {
        for (int tries = 0; tries < 6_000 && !done(); tries++)
        {
            await Task.Delay(5);
        }

        Assert.True(done());
    }

    private static async Task Refused(string why, Task<string> call) =>
        Assert.Equal(why, (await Assert.ThrowsAsync<McpException>(() => call)).Message);

    private static JsonNode Parse(string text) => JsonNode.Parse(text)!;

    private static List<string?> Strings(JsonNode? array) => [.. array!.AsArray().Select(each => (string?)each)];

    /// <summary>What a client is told of a call's progress, kept as it comes, from whichever thread.</summary>
    private sealed class Told(ConcurrentQueue<ProgressNotificationValue> told) : IProgress<ProgressNotificationValue>
    {
        public void Report(ProgressNotificationValue value) => told.Enqueue(value);
    }

    /// <summary>What a game's project would do, without compiling anything: writes the executable, or refuses; held while its gate is shut.</summary>
    private sealed class Publisher : IPlayerPublisher
    {
        public string? Refusal { get; init; }

        /// <summary>What it says beside a game it built.</summary>
        public IReadOnlyList<string> Said { get; init; } = [];

        /// <summary>What the build waits on before it makes anything: as compiling takes minutes.</summary>
        public ManualResetEventSlim? Gate { get; init; }

        public PlayerPublished Publish(string folder, string name, string? resources, CancellationToken stop)
        {
            Gate?.Wait(stop);
            if (Refusal is { } refused)
            {
                return new PlayerPublished(null, [refused], TimeSpan.Zero);
            }

            string executable = Path.Combine(folder, name + ".exe");
            File.WriteAllText(executable, "a game");
            return new PlayerPublished(executable, [], TimeSpan.FromSeconds(1)) { Notes = Said };
        }

        public PlayerPublished PublishForWeb(string folder, string name, WebPageChoice choice, CancellationToken stop) =>
            new(null, ["these tests build no page"], TimeSpan.Zero);
    }
}
