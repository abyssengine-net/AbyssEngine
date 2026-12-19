using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Editor.ViewModels;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Abyss.Editor.Agents;

/// <remarks>
/// The tools that try the game: playing it in the editor, as its Play, Pause and Step buttons do, playing input
/// into it over frames, clicking its interface, finding what it made and building its scripts. Each answers with
/// what the log said while it ran, which is where a game says what went wrong.
/// </remarks>
public sealed partial class EditorTools
{
    /// <summary>The most log lines an answer of these tools carries; <see cref="Logs"/> gives the rest.</summary>
    public const int SaidLines = 50;

    /// <summary>The most seconds <see cref="Play"/> lets the game run before it answers.</summary>
    public const double LongestWait = 10;

    /// <summary>The most frames <see cref="Step"/> takes at once.</summary>
    public const int MostSteps = 600;

    /// <summary>The most seconds of input <see cref="SendInput"/> plays at once, its waits and holds together.</summary>
    public const double LongestInput = 60;

    /// <summary>The most samples <see cref="SendInput"/> takes of each value it watches.</summary>
    public const int MostSamples = 200;

    /// <summary>How long a build of the game's scripts may take before <see cref="ReloadScripts"/> gives up waiting on it.</summary>
    private static readonly TimeSpan BuildPatience = TimeSpan.FromMinutes(5);

    /// <summary>The <c>play</c> tool.</summary>
    [McpServerTool(Name = "play", Title = "Play the game", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Plays the game in the editor, as the Play button does, lets it run a moment and answers with what the log said meanwhile. While it plays, hierarchy, inspect and find_entities read the playing world, send_input and click_ui play it, and stop undoes every change made since. Refused while its scripts do not build: editor_state says their errors.")]
    public Task<string> Play(
        [Description("How many seconds to let it run before answering, up to 10.")] double wait = 1,
        CancellationToken cancellationToken = default) =>
        Call(nameof(Play), token => Playing(PlayAction.Play, Seconds(wait, LongestWait), token), cancellationToken, Patience + TimeSpan.FromSeconds(LongestWait));

    /// <summary>The <c>stop</c> tool.</summary>
    [McpServerTool(Name = "stop", Title = "Stop the game", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Stops the game playing in the editor, as the Play button does while it plays: the scene is put back as it was at Play, every change made since undone. Answers with what the log said.")]
    public Task<string> Stop(CancellationToken cancellationToken = default) =>
        Call(nameof(Stop), token => Playing(PlayAction.Stop, TimeSpan.Zero, token), cancellationToken);

    /// <summary>The <c>pause</c> tool.</summary>
    [McpServerTool(Name = "pause", Title = "Pause the game", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Holds the playing game on the frame it is on, as the Pause button does, or lets it go on. While it is held, step moves it on a frame at a time.")]
    public Task<string> Pause(
        [Description("True to let a held game go on instead.")] bool resume = false,
        CancellationToken cancellationToken = default) =>
        Call(nameof(Pause), token => Playing(resume ? PlayAction.Resume : PlayAction.Pause, TimeSpan.Zero, token), cancellationToken);

    /// <summary>The <c>step</c> tool.</summary>
    [McpServerTool(Name = "step", Title = "Step the game", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Moves the game on by frames and holds it there, as the Step button does, one a frame; plays it first, held, where it is not playing. Answers with what the log said meanwhile.")]
    public Task<string> Step(
        [Description("How many frames, up to 600.")] int frames = 1,
        CancellationToken cancellationToken = default) =>
        Call(nameof(Step), token => Stepping(Math.Clamp(frames, 1, MostSteps), token), cancellationToken, Patience + TimeSpan.FromSeconds(LongestWait));

    /// <summary>The <c>send_input</c> tool.</summary>
    [McpServerTool(Name = "send_input", Title = "Send input", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Plays input into the playing game over its frames, step after step, as a player would, whether or not the Game panel has the keyboard; the editor itself never sees it. Each step is one of: {\"key\": \"Space\"} pressed for a frame, {\"key\": \"Space\", \"for\": 0.3} held that many seconds, {\"key\": \"W\", \"down\": true} held until {\"key\": \"W\", \"down\": false}; the same with \"mouse\" (Left, Right, Middle) or a gamepad's \"button\" (South, East, West, North, Start, ...); {\"axis\": \"LeftStickX\", \"value\": 1, \"for\": 0.5}; {\"move\": [x, y]} the mouse by pixels; {\"scroll\": [x, y]} lines; {\"wait\": 0.5} seconds. Keys are named as settings/input.json names them. Everything held is let go of at the end. 'watch' samples values as it plays, such as a player's height through a jump. Answers once the last step is done, with what the log said.")]
    public Task<string> SendInput(
        [Description("The steps, in order.")] JsonElement steps,
        [Description("Values to sample as the input plays: [{\"entity\": id, \"component\": \"Transform\", \"field\": \"translation.y\"}]; a field as inspect names it, or none for the whole component.")] JsonElement? watch = null,
        [Description("Seconds between samples, from 0 for every frame.")] double every = 0.05,
        CancellationToken cancellationToken = default) =>
        Call(nameof(SendInput), token => Sending(steps, watch, Seconds(every, 1), token), cancellationToken, Patience + TimeSpan.FromSeconds(LongestInput));

    /// <summary>The <c>click_ui</c> tool.</summary>
    [McpServerTool(Name = "click_ui", Title = "Click the game's UI", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Clicks an element of the UI the playing game shows, as a player's click would - a button pressed, a toggle turned - and answers a few frames later with what the log said meanwhile. The element by its id from hierarchy with ui set.")]
    public Task<string> ClickUi(
        [Description("The element, by its id from hierarchy with ui set.")] ulong element,
        CancellationToken cancellationToken = default) =>
        Call(nameof(ClickUi), token => Clicking(element, token), cancellationToken);

    /// <summary>The <c>find_entities</c> tool.</summary>
    [McpServerTool(Name = "find_entities", Title = "Find entities", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The entities that carry every component named, each with the values of the components asked for as inspect writes them: while the game plays, the playing world's right now, including what the game spawned. In pages: 'more' says how many follow.")]
    public Task<string> FindEntities(
        [Description("The components an entity must carry, by name: [\"MyGame.Enemy\", \"Transform\"].")] string[] with,
        [Description("The components whose values to give, by name.")] string[]? values = null,
        [Description("Also the entities of the UI documents the game shows.")] bool ui = false,
        [Description("How many entities to skip, for the next page.")] int skip = 0,
        [Description("How many entities to give, at most 1000.")] int take = 50,
        CancellationToken cancellationToken = default) =>
        Call(nameof(FindEntities), token => _engine.Ask(world => Found(world, with, values, ui, skip, take).ToJsonString(Written), token), cancellationToken);

    /// <summary>The <c>reload_scripts</c> tool.</summary>
    [McpServerTool(Name = "reload_scripts", Title = "Build and reload scripts", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Builds the game's C# scripts and loads what built, as File > Refresh does, and answers once the build has finished: whether it built, and its errors as the compiler wrote them. Call it after changing the game's C#: the editor builds by itself only as its window gets the focus. While the game plays, what built is loaded when it stops.")]
    public Task<string> ReloadScripts(CancellationToken cancellationToken = default) =>
        Call(nameof(ReloadScripts), Building, cancellationToken, BuildPatience);

    /// <summary>Asks for <paramref name="action"/>, lets the game run <paramref name="wait"/>, and answers with what the log said.</summary>
    private async Task<string> Playing(PlayAction action, TimeSpan wait, CancellationToken cancellationToken)
    {
        long after = await _engine.Ask(_ => Unasked(LastLine), cancellationToken).ConfigureAwait(false);
        string said = await Told(_editor.Play.Ask(action), cancellationToken).ConfigureAwait(false);
        await RunFor(wait, cancellationToken).ConfigureAwait(false);
        return await Answered(said, after, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Steps <paramref name="frames"/> frames, one a frame, and answers with what the log said.</summary>
    private async Task<string> Stepping(int frames, CancellationToken cancellationToken)
    {
        long after = await _engine.Ask(_ => Unasked(LastLine), cancellationToken).ConfigureAwait(false);
        string said = string.Empty;
        for (int frame = 0; frame < frames; frame++)
        {
            said = await Told(_editor.Play.Ask(PlayAction.Step), cancellationToken).ConfigureAwait(false);
            await RunFor(TimeSpan.Zero, cancellationToken).ConfigureAwait(false);
        }

        return await Answered(frames == 1 ? said : $"{said}: {frames} frames on", after, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Plays the steps <paramref name="given"/> into the game, one frame's worth at a time, sampling what is watched.</summary>
    private async Task<string> Sending(JsonElement given, JsonElement? watch, TimeSpan every, CancellationToken cancellationToken)
    {
        List<InputStep> steps = Steps(given);
        List<Watched> watched = Watches(watch);
        long after = await _engine.Ask(
            world =>
            {
                Unasked();
                Playable("send input");
                Entities entities = Listed(world, ui: true);
                foreach (Watched watch in watched)
                {
                    watch.Entity = Found(entities, watch.Asked);
                    Sample(world, watch, TimeSpan.Zero);
                }

                return LastLine();
            },
            cancellationToken).ConfigureAwait(false);

        var player = new InputPlayer(steps);
        TimeSpan played = TimeSpan.Zero;
        TimeSpan sampled = TimeSpan.Zero;
        PlayState state = PlayState.Playing;
        await _editor.EveryFrame.Run((world, delta) =>
        {
            state = _editor.Play.State;
            if (cancellationToken.IsCancellationRequested || state != PlayState.Playing)
            {
                player.LetGo(world);
                return true;
            }

            played += delta;
            if (watched.Count > 0 && played - sampled >= every)
            {
                sampled = played;
                foreach (Watched watch in watched)
                {
                    Sampled(world, watch, played);
                }
            }

            try
            {
                return player.Frame(world, delta);
            }
            catch
            {
                player.LetGo(world);
                throw;
            }
        }).WaitAsync(cancellationToken).ConfigureAwait(false);

        string seconds = played.TotalSeconds.ToString("0.##", CultureInfo.InvariantCulture);
        string done = state switch
        {
            PlayState.Playing => $"played {given.GetArrayLength()} steps over {seconds} seconds",
            PlayState.Paused => $"the game was paused {seconds} seconds into the input, which ended there",
            _ => $"the game stopped playing {seconds} seconds into the input, which ended there",
        };

        return await _engine.Ask(
            _ =>
            {
                JsonObject answer = new()
                {
                    ["done"] = done,
                    ["play"] = PlayName(_editor.Play.State),
                };
                if (watched.Count > 0)
                {
                    answer["watched"] = new JsonArray([.. watched.Select(watch => (JsonNode?)watch.Said())]);
                }

                answer["log"] = Lines(after, null, null, null, SaidLines);
                return answer.ToJsonString(Written);
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Clicks <paramref name="asked"/> and answers a few frames later with what the log said.</summary>
    private async Task<string> Clicking(ulong asked, CancellationToken cancellationToken)
    {
        (long after, string path) = await _engine.Ask(
            world =>
            {
                Unasked();
                Playable("click its UI");
                Entities entities = Listed(world, ui: true);
                ulong id = Found(entities, asked);
                if (!entities.IsUi(id))
                {
                    throw new McpException($"{entities.LabelOf(id)} is not part of the UI the game shows: hierarchy with ui set lists its elements");
                }

                world.SimulateUiClick(id);
                return (LastLine(), entities.PathOf(id));
            },
            cancellationToken).ConfigureAwait(false);

        // A click is heard on the step after it, and what it does takes a frame or two more.
        await RunFor(TimeSpan.FromSeconds(0.1), cancellationToken).ConfigureAwait(false);
        return await Answered($"clicked {path}", after, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Builds the game's scripts, and answers with whether they built and their errors.</summary>
    private async Task<string> Building(CancellationToken cancellationToken)
    {
        await _engine.Ask(_ => Unasked(() => 0), cancellationToken).ConfigureAwait(false);
        string said = await Told(_editor.BuildScripts(), cancellationToken).ConfigureAwait(false);
        return await _engine.Ask(
            _ =>
            {
                IReadOnlyList<string> errors = _editor.ScriptErrors;
                return new JsonObject
                {
                    ["done"] = said,
                    ["built"] = errors.Count == 0,
                    ["errors"] = new JsonArray([.. errors.Take(20).Select(error => (JsonNode?)error)]),
                    ["more"] = Math.Max(0, errors.Count - 20),
                }.ToJsonString(Written);
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The entities that carry every one of <paramref name="with"/>, in the hierarchy's order, with the values of <paramref name="values"/>.</summary>
    private JsonObject Found(World world, string[] with, string[]? values, bool ui, int skip, int take)
    {
        if (with is not { Length: > 0 })
        {
            throw new McpException("give the components the entities carry: [\"Transform\"]");
        }

        ComponentId[] carried = [.. with.Select(name => Component(world, name).Id)];
        string[] valued = [.. (values ?? []).Select(name => Component(world, name).Name)];
        Entities entities = Listed(world, ui);
        take = Math.Clamp(take, 1, MostEntities);
        skip = Math.Max(0, skip);

        List<ulong> listed = [.. entities.Roots()
            .SelectMany(root => entities.Below(root, 0))
            .Select(each => each.Id)
            .Where(id => carried.All(component => entities.Carries(id, component)))];
        List<ulong> page = [.. listed.Skip(skip).Take(take)];

        return new JsonObject
        {
            ["total"] = listed.Count,
            ["skip"] = skip,
            ["more"] = Math.Max(0, listed.Count - skip - page.Count),
            ["entities"] = new JsonArray([.. page.Select(id =>
            {
                JsonObject row = Row(entities, id);
                if (valued.Length > 0)
                {
                    JsonNode? entity = Entity(world, id)["entity"];
                    foreach (string name in valued)
                    {
                        row[name] = (name == "Transform" ? entity?["transform"] : entity?["components"]?[name])?.DeepClone();
                    }
                }

                return (JsonNode?)row;
            })]),
        };
    }

    /// <summary>The component <paramref name="name"/> names, by its id and its name as inspect writes it; refused where there is none.</summary>
    private static (ComponentId Id, string Name) Component(World world, string? name)
    {
        string given = name?.Trim() ?? string.Empty;
        return given.Length > 0 && world.ComponentByName(given) is { } id
            ? (id, world.NameOf(id))
            : throw NoComponent(world, given, "inspect writes the entity's, and components lists what there are");
    }

    /// <summary>Refuses where the game is not playing, or is held, saying what could not be done.</summary>
    private void Playable(string what)
    {
        switch (_editor.Play.State)
        {
            case PlayState.Editing:
                throw new McpException($"the game is not playing, so nothing can {what}: play it first");
            case PlayState.Paused:
                throw new McpException($"the game is paused, so nothing can {what}: pause with resume set lets it go on");
        }
    }

    /// <summary>What <paramref name="read"/> gives, while the editor asks the developer nothing; refused, saying the question, where it does.</summary>
    private T Unasked<T>(Func<T> read)
    {
        Unasked();
        return read();
    }

    /// <summary>The number of the log's last line, from which what a call makes it say is read.</summary>
    private long LastLine() => _editor.Logs.Lines is { Count: > 0 } lines ? lines[^1].Entry.Sequence : 0;

    /// <summary>What the editor answered <paramref name="asked"/> with; what it refused, said to the agent as it said it.</summary>
    private static async Task<string> Told(Task<string> asked, CancellationToken cancellationToken)
    {
        try
        {
            return await asked.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException refused)
        {
            throw new McpException(refused.Message, refused);
        }
    }

    /// <summary>Lets the game run frames for <paramref name="time"/>: one frame at least.</summary>
    private Task RunFor(TimeSpan time, CancellationToken cancellationToken)
    {
        TimeSpan left = time;
        return _editor.EveryFrame.Run((_, delta) =>
        {
            left -= delta;
            return cancellationToken.IsCancellationRequested || left <= TimeSpan.Zero;
        }).WaitAsync(cancellationToken);
    }

    /// <summary>The answer of a tool that plays: what was done, where the game is now, and what the log said since <paramref name="after"/>.</summary>
    private Task<string> Answered(string said, long after, CancellationToken cancellationToken) =>
        _engine.Ask(
            _ => new JsonObject
            {
                ["done"] = said,
                ["play"] = PlayName(_editor.Play.State),
                ["log"] = Lines(after, null, null, null, SaidLines),
            }.ToJsonString(Written),
            cancellationToken);

    /// <summary>Where the game is, as editor_state says it.</summary>
    private static string PlayName(PlayState state) => state switch
    {
        PlayState.Playing => "playing",
        PlayState.Paused => "paused",
        _ => "editing",
    };

    /// <summary>Seconds given, kept between none and <paramref name="most"/>.</summary>
    private static TimeSpan Seconds(double seconds, double most) =>
        TimeSpan.FromSeconds(double.IsFinite(seconds) ? Math.Clamp(seconds, 0, most) : 0);

    /// <summary>Takes one sample of what <paramref name="watch"/> watches, <paramref name="at"/> into the input; refused where it cannot be read.</summary>
    private void Sample(World world, Watched watch, TimeSpan at)
    {
        if (watch.Samples.Count >= MostSamples)
        {
            return;
        }

        JsonNode? entity = Entity(world, watch.Entity)["entity"];
        JsonNode? component = (watch.Component == "Transform" ? entity?["transform"] : entity?["components"]?[watch.Component])
            ?? throw new McpException($"{watch.Asked} carries no {watch.Component}: inspect writes what it carries");
        JsonNode? value = component;
        if (watch.Field is { } field)
        {
            value = component is JsonObject fields && fields.TryGetPropertyValue(field, out JsonNode? named)
                ? named
                : throw new McpException($"{watch.Component} has no field called {field}: inspect writes its fields, such as translation.y");
        }

        watch.Samples.Add(new JsonArray(Math.Round(at.TotalSeconds, 3), value?.DeepClone()));
    }

    /// <summary>
    /// Takes one sample as the input plays: where what is watched can no longer be read - the entity despawned,
    /// its component taken off - the watch says so and ends, and the input goes on.
    /// </summary>
    private void Sampled(World world, Watched watch, TimeSpan at)
    {
        if (watch.Ended is not null)
        {
            return;
        }

        try
        {
            Sample(world, watch, at);
        }
        catch (McpException lost)
        {
            watch.Ended = string.Create(CultureInfo.InvariantCulture, $"{at.TotalSeconds:0.###} s: {lost.Message}");
        }
    }

    /// <summary>The steps <c>send_input</c> was given, each checked before any is played.</summary>
    private static List<InputStep> Steps(JsonElement steps)
    {
        if (steps.ValueKind != JsonValueKind.Array || steps.GetArrayLength() == 0)
        {
            throw new McpException("the steps are an array of steps: [{\"key\": \"Space\"}, {\"wait\": 0.5}]");
        }

        List<InputStep> played = [];
        foreach (JsonElement step in steps.EnumerateArray())
        {
            played.AddRange(InputStep.Read(step));
        }

        double seconds = played.Sum(step => step.Wait.TotalSeconds);
        return seconds > LongestInput
            ? throw new McpException(string.Create(CultureInfo.InvariantCulture, $"the steps last {seconds:0.#} seconds, and at most {LongestInput:0} are played at once: send them in parts"))
            : played;
    }

    /// <summary>What <c>send_input</c> was asked to watch.</summary>
    private static List<Watched> Watches(JsonElement? watch)
    {
        if (watch is not { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined } given)
        {
            return [];
        }

        if (given.ValueKind != JsonValueKind.Array)
        {
            throw new McpException("watch is an array: [{\"entity\": id, \"component\": \"Transform\", \"field\": \"translation.y\"}]");
        }

        List<Watched> watched = [];
        foreach (JsonElement each in given.EnumerateArray())
        {
            if (each.ValueKind != JsonValueKind.Object
                || !each.TryGetProperty("entity", out JsonElement entity) || !entity.TryGetUInt64(out ulong id)
                || !each.TryGetProperty("component", out JsonElement component) || component.ValueKind != JsonValueKind.String)
            {
                throw new McpException("each watch names an entity by its id and a component: {\"entity\": id, \"component\": \"Transform\", \"field\": \"translation.y\"}");
            }

            string? field = each.TryGetProperty("field", out JsonElement named) && named.ValueKind == JsonValueKind.String ? named.GetString() : null;
            watched.Add(new Watched(id, component.GetString()!.Trim(), field));
        }

        return watched;
    }

    /// <summary>A value <c>send_input</c> samples as it plays.</summary>
    private sealed class Watched(ulong asked, string component, string? field)
    {
        /// <summary>The entity, by the id the agent gave.</summary>
        public ulong Asked { get; } = asked;

        /// <summary>The entity it is now.</summary>
        public ulong Entity { get; set; }

        public string Component { get; } = component;

        public string? Field { get; } = field;

        /// <summary>Each sample: seconds into the input, and the value.</summary>
        public List<JsonArray> Samples { get; } = [];

        /// <summary>When and why it could no longer be read, where it could not.</summary>
        public string? Ended { get; set; }

        public JsonObject Said()
        {
            JsonObject said = new()
            {
                ["entity"] = Asked,
                ["component"] = Component,
                ["field"] = Field,
                ["samples"] = new JsonArray([.. Samples.Select(sample => (JsonNode?)sample)]),
            };
            if (Ended is { } ended)
            {
                said["ended"] = ended;
            }

            return said;
        }
    }
}
