using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;
using ModelContextProtocol;

namespace Abyss.Editor.Agents.Tests;

/// <summary>
/// The tools that try the game, called as the server calls them while frames go by as the editor runs them:
/// playing it as its buttons do, input played into it over frames whatever has the keyboard, its UI clicked,
/// what it holds found, and its scripts built; each answered with what the log said meanwhile.
/// </summary>
public sealed class EditorPlayToolsTests : IDisposable
{
    /// <summary>The time each frame of these tests takes, as the editor says it.</summary>
    private static readonly TimeSpan OneFrame = TimeSpan.FromSeconds(1.0 / 60);

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-agent-play-{Guid.NewGuid():N}", "Lantern");
    private readonly List<EngineThread> _engines = [];
    private int _frames;
    private long _lines;

    public EditorPlayToolsTests() => Directory.CreateDirectory(Path.Combine(Assets, "ui"));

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
    /// Play, pause, resume, step and stop are asked of the editor as its buttons do them, each answered with what
    /// the editor said, where the game is now and what the log said meanwhile; play lets the game run the time
    /// asked, and step takes one frame each.
    /// </summary>
    [Fact]
    public async Task PlayPauseStepAndStopAreAskedAsTheButtonsDoThem()
    {
        (EditorTools tools, EditorViewModel editor, EngineThread engine, _) = Editor();
        List<(PlayAction Action, int Frame)> asked = [];
        // Answered on the engine's thread, between frames, as the editor answers.
        editor.Play.Asked += request => engine.Post(_ =>
        {
            asked.Add((request.Action, _frames));
            editor.Play.Report(request.Action switch
            {
                PlayAction.Stop => PlayState.Editing,
                PlayAction.Pause or PlayAction.Step => PlayState.Paused,
                _ => PlayState.Playing,
            });
            Say(editor, $"{request.Action} asked");
            request.Done($"{request.Action} done");
        });

        int before = _frames;
        JsonNode played = Parse(await Run(tools.Play(wait: 0.5), engine, editor));
        Assert.Equal(("Play done", "playing"), ((string?)played["done"], (string?)played["play"]));
        Assert.Equal(["Play asked"], Said(played));
        Assert.InRange(_frames - before, 30, 32);

        JsonNode paused = Parse(await Run(tools.Pause(), engine, editor));
        Assert.Equal(("Pause done", "paused"), ((string?)paused["done"], (string?)paused["play"]));
        Assert.Equal(["Pause asked"], Said(paused));

        JsonNode stepped = Parse(await Run(tools.Step(3), engine, editor));
        Assert.Equal("Step done: 3 frames on", (string?)stepped["done"]);
        Assert.Equal(["Step asked", "Step asked", "Step asked"], Said(stepped));
        int[] frames = [.. asked.Where(each => each.Action == PlayAction.Step).Select(each => each.Frame)];
        Assert.Equal(3, frames.Distinct().Count());

        Assert.Equal("playing", (string?)Parse(await Run(tools.Pause(resume: true), engine, editor))["play"]);
        Assert.Equal("editing", (string?)Parse(await Run(tools.Stop(), engine, editor))["play"]);
        Assert.Equal(
            [PlayAction.Play, PlayAction.Pause, PlayAction.Step, PlayAction.Step, PlayAction.Step, PlayAction.Resume, PlayAction.Stop],
            asked.Select(each => each.Action));
    }

    /// <summary>
    /// What the editor refuses is said to the agent as the editor said it: in an editor that plays no game, what
    /// its handler refuses, and anything while it waits on the developer to answer it.
    /// </summary>
    [Fact]
    public async Task WhatTheEditorRefusesToPlayIsSaid()
    {
        (EditorTools tools, EditorViewModel editor, EngineThread engine, _) = Editor();
        await Refused("this editor plays no game", Run(tools.Play(), engine, editor));

        editor.Play.Asked += request => request.Refuse("the game's scripts do not build");
        await Refused("the game's scripts do not build", Run(tools.Play(), engine, editor));

        editor.Questions.AskSceneChanged("Level", () => { }, () => { });
        McpException waiting = await Assert.ThrowsAsync<McpException>(() => Run(tools.Stop(), engine, editor));
        Assert.StartsWith("the editor waits for the developer to answer it", waiting.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Keys, the mouse and a gamepad played as steps reach the game's actions over its frames while the keyboard
    /// and mouse are shut from it, as they are while the Game panel has not the focus: a press for a frame, a key
    /// held for a time and one held until let go of, the mouse moved, a stick pushed; what is still held is let go
    /// of at the end. A value watched is sampled as it plays.
    /// </summary>
    [Fact]
    public async Task InputReachesTheGameOverItsFramesWhateverHasTheKeyboard()
    {
        (EditorTools tools, EditorViewModel editor, EngineThread engine, IReadOnlyList<ulong> ids) = Editor();
        editor.Play.Report(PlayState.Playing);
        engine.Do(world => world.SetGameInput(new GameInput(KeyboardMouse: false, Gamepads: true)));

        List<(bool Jump, Vector2 Move, Vector2 Look)> seen = [];
        string answer = await Run(
            tools.SendInput(
                Json("""
                    [
                      { "key": "Space" },
                      { "wait": 0.1 },
                      { "key": "d", "for": 0.1 },
                      { "move": [12, 0] },
                      { "key": "W", "down": true },
                      { "wait": 0.1 },
                      { "key": "W", "down": false },
                      { "axis": "LeftStickX", "value": -1, "for": 0.1 },
                      { "button": "South", "down": true },
                      { "wait": 0.1 }
                    ]
                    """),
                Json($$"""[{ "entity": {{ids[0]}}, "component": "Transform", "field": "translation.y" }]"""),
                every: 0.05),
            engine,
            editor,
            world => seen.Add((world.Input.Held("Jump"), world.Input.Vector("Move"), world.Input.Vector("Look"))));

        JsonNode said = Parse(answer);
        Assert.StartsWith("played 10 steps over ", (string?)said["done"], StringComparison.Ordinal);
        Assert.Equal("playing", (string?)said["play"]);

        // Space for a frame: Jump held on one frame alone.
        int jumped = seen.FindIndex(frame => frame.Jump);
        Assert.True(jumped >= 0, "Space never reached the game");
        Assert.False(seen[jumped + 1].Jump);

        // D held 0.1 s, about six frames, and W with it after; the mouse moved once.
        Assert.InRange(seen.Count(frame => frame.Move == new Vector2(1, 0)), 5, 7);
        Assert.Contains(seen, frame => frame.Look.X > 0);
        Assert.Contains(seen, frame => frame.Move.Y > 0);

        // The pad's stick pushed left, and South for Jump; all let go of at the end.
        Assert.Contains(seen, frame => frame.Move == new Vector2(-1, 0));
        Assert.True(seen.FindLastIndex(frame => frame.Jump) > jumped + 1, "South never reached the game");
        Assert.Equal((false, Vector2.Zero), (seen[^1].Jump, seen[^1].Move));

        JsonNode watched = said["watched"]![0]!;
        Assert.Equal(("Transform", "translation.y"), ((string?)watched["component"], (string?)watched["field"]));
        double[] at = [.. watched["samples"]!.AsArray().Select(sample => (double)sample![0]!)];
        Assert.Equal(0.0, at[0]);
        Assert.InRange(at.Length, 9, 14);
        Assert.Equal(at.Order(), at);
        Assert.All(watched["samples"]!.AsArray(), sample => Assert.Equal(0.0, (double)sample![1]!));
    }

    /// <summary>
    /// Input is refused, saying why, before any of it is played: while the game does not play or is held, steps
    /// that are not steps, names that are no key or button, more than a minute of it, and a watch of what is not there.
    /// </summary>
    [Fact]
    public async Task InputThatCannotBePlayedIsRefused()
    {
        (EditorTools tools, EditorViewModel editor, EngineThread engine, IReadOnlyList<ulong> ids) = Editor();
        JsonElement space = Json("""[{ "key": "Space" }]""");
        await Refused("the game is not playing, so nothing can send input: play it first", Run(tools.SendInput(space), engine, editor));
        editor.Play.Report(PlayState.Paused);
        await Refused("the game is paused, so nothing can send input: pause with resume set lets it go on", Run(tools.SendInput(space), engine, editor));
        editor.Play.Report(PlayState.Playing);

        await Refused("the steps are an array of steps: [{\"key\": \"Space\"}, {\"wait\": 0.5}]", Run(tools.SendInput(Json("{}")), engine, editor));
        await Refused("there is no key called Spacebar: keys are named as settings/input.json names them, such as Space, W, ArrowLeft, Digit1", Run(tools.SendInput(Json("""[{ "key": "Spacebar" }]""")), engine, editor));
        await Refused("there is no button called Jump: the names are " + string.Join(", ", Enum.GetNames<GamepadButton>()), Run(tools.SendInput(Json("""[{ "button": "Jump" }]""")), engine, editor));
        await Refused("None is no mouse button", Run(tools.SendInput(Json("""[{ "mouse": "none" }]""")), engine, editor));
        await Refused("{\"teleport\": 1} is not a step: a step is a key, mouse, button, axis, move, scroll or wait", Run(tools.SendInput(Json("""[{"teleport": 1}]""")), engine, editor));
        await Refused("move is two numbers, [x, y]", Run(tools.SendInput(Json("""[{ "move": [1] }]""")), engine, editor));
        await Refused("an axis step gives its value, -1 to 1: {\"axis\": \"LeftStickX\", \"value\": 1}", Run(tools.SendInput(Json("""[{ "axis": "LeftStickX" }]""")), engine, editor));
        await Refused("the steps last 61 seconds, and at most 60 are played at once: send them in parts", Run(tools.SendInput(Json("""[{ "key": "W", "for": 60 }, { "wait": 1 }]""")), engine, editor));

        await Refused("Transform has no field called height: inspect writes its fields, such as translation.y", Run(tools.SendInput(space, Json($$"""[{ "entity": {{ids[0]}}, "component": "Transform", "field": "height" }]""")), engine, editor));
        await Refused($"{ids[3]} carries no FogVolume: inspect writes what it carries", Run(tools.SendInput(space, Json($$"""[{ "entity": {{ids[3]}}, "component": "FogVolume" }]""")), engine, editor));
    }

    /// <summary>
    /// Input stopped by the game stopping ends there, what is held let go of, and is answered with what the log
    /// said, which is where a game says why; one paused is answered so too.
    /// </summary>
    [Fact]
    public async Task InputEndsWhereTheGameStops()
    {
        (EditorTools tools, EditorViewModel editor, EngineThread engine, _) = Editor();
        editor.Play.Report(PlayState.Playing);
        bool held = false;
        string answer = await Run(
            tools.SendInput(Json("""[{ "key": "Space", "for": 5 }]""")),
            engine,
            editor,
            world =>
            {
                held = world.Input.Held("Jump");
                if (_frames == 20)
                {
                    Say(editor, "the player fell out of the world");
                    editor.Play.Report(PlayState.Editing);
                }
            });

        JsonNode said = Parse(answer);
        Assert.Matches("^the game stopped playing 0.3[0-9]* seconds into the input, which ended there$", (string?)said["done"]);
        Assert.Equal("editing", (string?)said["play"]);
        Assert.Equal(["the player fell out of the world"], Said(said));
        engine.Do(world => world.RunBevyFrame());
        engine.Do(world => held = world.Input.Held("Jump"));
        Assert.False(held);

        editor.Play.Report(PlayState.Playing);
        string paused = await Run(
            tools.SendInput(Json("""[{ "wait": 5 }]""")),
            engine,
            editor,
            _ =>
            {
                if (_frames % 10 == 0)
                {
                    editor.Play.Report(PlayState.Paused);
                }
            });
        Assert.StartsWith("the game was paused ", (string?)Parse(paused)["done"], StringComparison.Ordinal);
    }

    /// <summary>
    /// An element of the UI the game shows is clicked as a player's click would, heard by its document's class,
    /// and answered after with what the log said; what is not part of the UI shown is refused.
    /// </summary>
    [Fact]
    public async Task AUiElementIsClickedAsAPlayersClickWould()
    {
        File.WriteAllText(Path.Combine(Assets, "ui", "menu.ui"), UiDocumentFiles.New("ui/menu.ui"));
        (EditorTools tools, EditorViewModel editor, EngineThread engine, IReadOnlyList<ulong> ids) = Editor();
        SceneDocument written = SceneJson.Parse(File.ReadAllText(Path.Combine(Assets, "ui", "menu.ui")));
        ulong Id(string name) => written.Entities.Single(entity => entity.Name == name).Id!.Value;

        Menu? made = null;
        engine.Do(world =>
        {
            AssetDatabase database = AssetDatabase.Open(Assets);
            world.SceneLoader.Database = database;
            world.SceneLoader.Prefabs = new PrefabFolder(database);
            world.Ui.Register(database.IdOf("ui/menu.ui"), () => made = new Menu(editor, Id("Screen")));
            SceneFile.Apply(world, SceneJson.Parse($$"""
                {
                  "abyssScene": 1,
                  "entities": [
                    { "id": 1, "name": "Menu", "components": { "UiDocument": { "document": { "ui": "ui/menu.ui", "guid": "{{database.IdOf("ui/menu.ui")}}" } } } }
                  ]
                }
                """));
        });
        for (int frame = 0; frame < 600 && made is not { Root: not 0 }; frame++)
        {
            engine.Do(Frame);
        }

        Assert.NotNull(made);
        editor.Play.Report(PlayState.Playing);
        ulong play = made.ElementOf(Id("Play")).Entity;
        Assert.Contains(play, Parse(await Run(tools.Hierarchy(ui: true), engine, editor))["entities"]!.AsArray().Select(row => (ulong)row!["id"]!));

        JsonNode clicked = Parse(await Run(tools.ClickUi(play), engine, editor));
        Assert.Equal([(Id("Play"), UiEventKind.Clicked)], made.Heard);
        Assert.Equal(["Play clicked"], Said(clicked));
        Assert.EndsWith("/Play", (string?)clicked["done"], StringComparison.Ordinal);
        Assert.StartsWith("clicked ", (string?)clicked["done"], StringComparison.Ordinal);

        await Refused("Player is not part of the UI the game shows: hierarchy with ui set lists its elements", Run(tools.ClickUi(ids[0]), engine, editor));
        editor.Play.Report(PlayState.Editing);
        await Refused("the game is not playing, so nothing can click its UI: play it first", Run(tools.ClickUi(play), engine, editor));
    }

    /// <summary>
    /// The entities that carry every component named are found in the hierarchy's order, in pages, with the values
    /// of the components asked for; a component there is none of, or none named, is refused.
    /// </summary>
    [Fact]
    public async Task EntitiesAreFoundByWhatTheyCarry()
    {
        (EditorTools tools, EditorViewModel editor, EngineThread engine, IReadOnlyList<ulong> ids) = Editor();

        JsonNode fog = Parse(await Run(tools.FindEntities(["FogVolume"], values: ["FogVolume", "Transform"]), engine, editor));
        Assert.Equal((1, 0), ((int?)fog["total"], (int?)fog["more"]));
        JsonNode camera = fog["entities"]![0]!;
        Assert.Equal((ids[1], "Player/Camera"), ((ulong?)camera["id"], (string?)camera["path"]));
        Assert.Equal(0.4, (double)camera["FogVolume"]!["density_factor"]!, 5);
        Assert.Equal(2.0, (double)camera["Transform"]!["translation.x"]!, 5);

        JsonNode page = Parse(await Run(tools.FindEntities(["Transform"], skip: 1, take: 2), engine, editor));
        Assert.Equal((4, 1, 1), ((int?)page["total"], (int?)page["skip"], (int?)page["more"]));
        Assert.Equal(["Player/Camera", "Player/Camera/Lens"], page["entities"]!.AsArray().Select(row => (string?)row!["path"]));

        await Refused("there is no component called Enemy: inspect writes the entity's, and components lists what there are", Run(tools.FindEntities(["Enemy"]), engine, editor));
        await Refused("give the components the entities carry: [\"Transform\"]", Run(tools.FindEntities([]), engine, editor));
    }

    /// <summary>
    /// A build of the scripts is asked of the editor, and answered once it has finished with whether they built and
    /// the compiler's errors; an editor with no game refuses it.
    /// </summary>
    [Fact]
    public async Task ScriptsAreBuiltAndAnsweredWithTheirErrors()
    {
        (EditorTools tools, EditorViewModel editor, EngineThread engine, _) = Editor();
        await Refused("this editor has no game whose scripts it builds", Run(tools.ReloadScripts(), engine, editor));

        EditorRequest? asked = null;
        editor.ScriptsRequested += request => asked = request;
        Task<string> building = Run(tools.ReloadScripts(), engine, editor);
        await Until(() => asked is not null);
        Assert.False(building.IsCompleted, "answered before the build finished");

        editor.ScriptErrors = ["scripts/Lamp.cs(3,1): error CS1002: ; expected"];
        asked!.Done("did not build: 1 errors, and what was loaded stays");
        JsonNode said = Parse(await building);
        Assert.Equal(("did not build: 1 errors, and what was loaded stays", false, 0), ((string?)said["done"], (bool?)said["built"], (int?)said["more"]));
        Assert.Equal(["scripts/Lamp.cs(3,1): error CS1002: ; expected"], said["errors"]!.AsArray().Select(error => (string?)error));

        editor.ScriptErrors = [];
        asked = null;
        Task<string> again = Run(tools.ReloadScripts(), engine, editor);
        await Until(() => asked is not null);
        asked!.Done("built in 1.2 s");
        Assert.True((bool?)Parse(await again)["built"]);
    }

    /// <summary>
    /// An editor over a world of its own, with the game <c>Lantern</c> open and its scene <c>Level</c>: Player, its
    /// child Camera, with a fog volume, and its child Lens; and a lamp. Their ids, in that order; the tools and the
    /// editor on one engine thread.
    /// </summary>
    private (EditorTools Tools, EditorViewModel Editor, EngineThread Engine, IReadOnlyList<ulong> Ids) Editor()
    {
        var engine = new EngineThread(() => World.Create(new WorldSetup { Assets = new AssetSetup(Assets) }));
        _engines.Add(engine);
        var editor = new EditorViewModel(engine);
        AssetDatabase database = AssetDatabase.Open(Assets);
        editor.Project.Scan(Assets, database);
        IReadOnlyList<ulong> ids = engine.Do(world =>
        {
            SceneId level = world.CreateScene("Level", string.Empty);
            SceneLoad loaded = SceneFile.Apply(world, SceneJson.Parse("""
                {
                  "abyssScene": 1,
                  "assets": [],
                  "entities": [
                    { "name": "Player", "transform": {} },
                    { "name": "Camera", "parent": 0, "transform": { "translation.x": 2 }, "components": { "FogVolume": { "density_factor": 0.4 } } },
                    { "name": "Lens", "parent": 1, "transform": {} },
                    { "name": "Lamp", "transform": {} }
                  ]
                }
                """), level, database, PrefabSource.None);
            world.RunBevyFrame();
            return loaded.Entities;
        });
        return (new EditorTools(editor, engine), editor, engine, ids);
    }

    /// <summary>
    /// What <paramref name="call"/> answers, with frames run as the editor runs them while it waits: the work done
    /// each frame, then the game's frame, then <paramref name="each"/>.
    /// </summary>
    private async Task<string> Run(Task<string> call, EngineThread engine, EditorViewModel editor, Action<World>? each = null)
    {
        for (int frame = 0; frame < 10_000 && !call.IsCompleted; frame++)
        {
            if (!editor.EveryFrame.Busy)
            {
                await Task.Delay(1);
                continue;
            }

            await engine.Ask(world =>
            {
                editor.EveryFrame.Frame(world, OneFrame);
                Frame(world);
                each?.Invoke(world);
                return frame;
            });
        }

        return await call;
    }

    /// <summary>One frame of the game: its loads, its code between frames and Bevy's frame.</summary>
    private void Frame(World world)
    {
        world.SceneLoader.Step();
        world.StepAsync((float)OneFrame.TotalSeconds);
        world.RunBevyFrame();
        _frames++;
    }

    /// <summary>Writes a line to the editor's log, as the game would.</summary>
    private void Say(EditorViewModel editor, string message) =>
        editor.Logs.Add([new LogEntry(++_lines, LogSeverity.Info, DateTimeOffset.UnixEpoch, "game", message)]);

    private static async Task Until(Func<bool> done)
    {
        for (int tries = 0; tries < 2_000 && !done(); tries++)
        {
            await Task.Delay(1);
        }

        Assert.True(done(), "it never happened");
    }

    private static async Task Refused(string why, Task<string> call) =>
        Assert.Equal(why, (await Assert.ThrowsAsync<McpException>(() => call)).Message);

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static JsonNode Parse(string text) => JsonNode.Parse(text)!;

    private static List<string?> Said(JsonNode answer) => [.. answer["log"]!["lines"]!.AsArray().Select(line => (string?)line!["message"])];

    /// <summary>What a game's build would write half of: a class that hears its document, and says what it heard in the log.</summary>
    private sealed class Menu(EditorViewModel editor, ulong rootId) : UiView
    {
        public List<(ulong Element, UiEventKind Kind)> Heard { get; } = [];

        public UiElement ElementOf(ulong id) => Element(id);

        protected override ulong RootId => rootId;

        protected override void Dispatch(ulong element, UiEventKind kind, float value)
        {
            Heard.Add((element, kind));
            editor.Logs.Add([new LogEntry(1_000 + Heard.Count, LogSeverity.Info, DateTimeOffset.UnixEpoch, "game", "Play clicked")]);
        }
    }
}
