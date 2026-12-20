using System.Buffers.Binary;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;
using Abyss.Native;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Abyss.Editor.Agents;

/// <summary>
/// The tools an AI agent calls on the editor: what it has open, its entities and their components, its
/// log and the Game view. Each runs on the engine's thread, inside a frame, after the panels have drawn,
/// as all the editor's posted work does; one call at a time, in the order they came.
/// </summary>
/// <remarks>
/// <para>
/// An entity is its id as the engine numbers it, which an agent got from <see cref="Hierarchy"/>. Stop and
/// undo make some entities again under new ids; an id from before is followed to the new one, as the
/// editor's own panels follow it (<see cref="EditorViewModel.Now"/>).
/// </para>
/// <para>
/// What a tool says is JSON, short: agents pay for every word, and a scene's worth of rows runs long.
/// Values are written as the game's scene files write them, which the engine's skills teach agents.
/// </para>
/// </remarks>
public sealed partial class EditorTools
{
    /// <summary>The most entities <see cref="Hierarchy"/> lists at once, whatever it is asked for.</summary>
    public const int MostEntities = 1000;

    /// <summary>The most log lines <see cref="Logs"/> gives at once, whatever it is asked for.</summary>
    public const int MostLines = 500;

    /// <summary>How much of one log line <see cref="Logs"/> gives: a long one is cut there.</summary>
    public const int LongestLine = 4000;

    /// <summary>
    /// How the answers are written: a name or a type as it is, <c>Mesh3d&lt;...&gt;</c> or a Cyrillic name
    /// unescaped. The default escapes them for a web page, which an answer is never put in, and every escape
    /// costs an agent more to read.
    /// </summary>
    private static readonly JsonSerializerOptions Written = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly EditorViewModel _editor;
    private readonly IEngineGateway _engine;
    private readonly SemaphoreSlim _one = new(1, 1);

    /// <summary>Tools for the editor <paramref name="editor"/>, running their work through <paramref name="engine"/>.</summary>
    public EditorTools(EditorViewModel editor, IEngineGateway engine)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(engine);
        _editor = editor;
        _engine = engine;
    }

    /// <summary>How long a call waits for the editor before it gives up and says so.</summary>
    public TimeSpan Patience { get; init; } = TimeSpan.FromSeconds(20);

    /// <summary>Every tool, as the server lists them to agents.</summary>
    public IReadOnlyList<McpServerTool> All() =>
    [
        .. typeof(EditorTools).GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(method => method.GetCustomAttribute<McpServerToolAttribute>() is not null)
            .Select(method => McpServerTool.Create(method, this)),
    ];

    /// <summary>The <c>editor_state</c> tool.</summary>
    [McpServerTool(Name = "editor_state", Title = "Editor state", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("What the AbyssEngine editor has open now: the game, the open scene (or the prefab, UI document or model open on its own in its place, which its kind says) and whether it has unsaved changes, whether the game is playing, the selected entity, whether the game's C# scripts are being built and whether they built (with their errors), the game's build under way and how far it has come or how the last one ended, and how many errors and warnings the log holds. Call it first.")]
    public Task<string> EditorState(CancellationToken cancellationToken) =>
        Call(nameof(EditorState), token => _engine.Ask(world => State(world).ToJsonString(Written), token), cancellationToken);

    /// <summary>The <c>hierarchy</c> tool.</summary>
    [McpServerTool(Name = "hierarchy", Title = "Hierarchy", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The entities of the open scenes as the Hierarchy panel shows them, or of the prefab open on its own while one is, parents before their children: each entity's id, its path of names (Level/Player/Camera), the components it carries and its scene. While the game plays, the playing world's entities, including those the game spawned. Comes in pages: 'more' says how many follow.")]
    public Task<string> Hierarchy(
        [Description("Only this entity and what is under it, by its id.")] ulong? under = null,
        [Description("How many levels below the first to list; 0 for all.")] int depth = 0,
        [Description("Only entities whose name holds this text, ignoring case.")] string? search = null,
        [Description("Also the entities of the UI documents the game shows, while it plays.")] bool ui = false,
        [Description("How many entities of the list to skip, for the next page.")] int skip = 0,
        [Description("How many entities to give, at most 1000.")] int take = 200,
        CancellationToken cancellationToken = default) =>
        Call(nameof(Hierarchy), token => _engine.Ask(world => Tree(world, under, depth, search, ui, skip, take).ToJsonString(Written), token), cancellationToken);

    /// <summary>The <c>inspect</c> tool.</summary>
    [McpServerTool(Name = "inspect", Title = "Inspect an entity", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("One entity's components and every field's value, as the Inspector shows them, written as the game's .scene files write an entity: its name, then each component by name with its fields. While the game plays, the values it has now.")]
    public Task<string> Inspect(
        [Description("The entity, by its id from the hierarchy.")] ulong entity,
        CancellationToken cancellationToken = default) =>
        Call(nameof(Inspect), token => _engine.Ask(world => Entity(world, entity).ToJsonString(Written), token), cancellationToken);

    /// <summary>The <c>components</c> tool.</summary>
    [McpServerTool(Name = "components", Title = "Components", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The components an entity can be given, as the Inspector's Add Component lists them, by where they come from: 'game' for the game's own C# components and its packages', a Bevy crate's name for the engine's.")]
    public Task<string> Components(
        [Description("Only components whose name holds this text, ignoring case.")] string? search = null,
        CancellationToken cancellationToken = default) =>
        Call(nameof(Components), token => _engine.Ask(world => Addable(world, search).ToJsonString(Written), token), cancellationToken);

    /// <summary>The <c>logs</c> tool.</summary>
    [McpServerTool(Name = "logs", Title = "Logs", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Lines of the editor's log, as the Logs panel holds them, with what the playing game logs and the errors of the game's script builds: each with its number, time, severity, source (game, editor, scene, build, ...) and message. Without 'after', the newest lines; with it, the lines after that number, oldest first, so 'last' from one call is 'after' for the next.")]
    public Task<string> Logs(
        [Description("Only lines after this number: 'last' from the call before.")] long? after = null,
        [Description("The least severity to give: info, warning or error.")] string? severity = null,
        [Description("Only lines from this source, such as game.")] string? source = null,
        [Description("Only lines whose message holds this text, ignoring case.")] string? search = null,
        [Description("How many lines to give, at most 500.")] int limit = 100,
        CancellationToken cancellationToken = default) =>
        Call(nameof(Logs), token => _engine.Ask(world => Lines(after, severity, source, search, limit).ToJsonString(Written), token), cancellationToken);

    /// <summary>The <c>screenshot</c> tool.</summary>
    [McpServerTool(Name = "screenshot", Title = "Screenshot of the Game view", ReadOnly = true, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("A picture of the Game view at its size in the editor, as the player sees the game: what the game's camera draws and its UI. Works while the game plays and while it does not; the Game panel must be open.")]
    public Task<CallToolResult> Screenshot(CancellationToken cancellationToken = default) =>
        Call(nameof(Screenshot), token => Picture(token), cancellationToken);

    /// <summary>
    /// Runs one call: told to the status line, after any call before it, given up on after
    /// <see cref="Patience"/>, or <paramref name="patience"/> for one that waits on the website too; what the engine
    /// refused said to the agent as the engine said it.
    /// </summary>
    private async Task<T> Call<T>(string tool, Func<CancellationToken, Task<T>> body, CancellationToken cancellationToken, TimeSpan? patience = null)
    {
        string name = Named(tool);
        TimeSpan waited = patience ?? Patience;
        _editor.Agents.Called(name);
        try
        {
            await _one.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                using var giveUp = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                giveUp.CancelAfter(waited);
                return await body(giveUp.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new McpException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"the editor did not answer within {waited.TotalSeconds:0} seconds: a window of the system's, such as a file dialog, may be holding it"));
            }
            catch (AbyssException refused)
            {
                throw new McpException(refused.Detail);
            }
            finally
            {
                _one.Release();
            }
        }
        finally
        {
            _editor.Agents.Ended();
        }
    }

    /// <summary>A tool's name as agents call it, from its method's: <c>EditorState</c> is <c>editor_state</c>.</summary>
    private static string Named(string method) =>
        typeof(EditorTools).GetMethod(method)?.GetCustomAttribute<McpServerToolAttribute>()?.Name ?? method;

    private JsonObject State(World world)
    {
        string home = _editor.Project.Home;
        SceneHeadingViewModel? scene = _editor.Hierarchy.HeadingOf(_editor.OpenScene);
        ulong selected = _editor.Hierarchy.SelectedId;
        IReadOnlyList<string> errors = _editor.ScriptErrors;
        IReadOnlyList<LogLineViewModel> lines = _editor.Logs.Lines;

        return new JsonObject
        {
            ["editor"] = EngineVersion.Current,
            ["game"] = home.Length > 0 ? GameBuilder.NameOf(home) : null,
            ["folder"] = home.Length > 0 ? home : null,
            ["scene"] = scene is null ? null : new JsonObject
            {
                ["name"] = _editor.OpenSceneName,
                ["path"] = scene.Path.Length > 0 ? Relative(scene.Path) : null,
                ["unsaved"] = _editor.SceneUnsaved,

                // What is open on its own in the scene's place says what an agent may change: a UI document and a
                // model's prefab refuse every edit (EditorViewModel.DoForAgent).
                ["kind"] = _editor.Stage?.Kind switch
                {
                    StageKind.UiDocument => "ui document",
                    StageKind.Prefab => "prefab",
                    StageKind.Model => "model",
                    _ => "scene",
                },
            },
            ["play"] = _editor.Play.State switch
            {
                PlayState.Playing => "playing",
                PlayState.Paused => "paused",
                _ => "editing",
            },
            ["selected"] = selected != 0 && Listed(world) is { } entities && entities.Has(selected) ? Row(entities, selected) : null,
            ["scripts"] = new JsonObject
            {
                ["building"] = _editor.ScriptsBuilding,
                ["built"] = errors.Count == 0,
                ["errors"] = new JsonArray([.. errors.Take(20).Select(error => (JsonNode?)error)]),
            },
            ["build"] = GameBuild(),
            ["logs"] = new JsonObject
            {
                ["errors"] = _editor.Logs.ErrorCount,
                ["warnings"] = _editor.Logs.WarningCount,
                ["last"] = lines.Count > 0 ? lines[^1].Entry.Sequence : 0,
            },
        };
    }

    private JsonObject Tree(World world, ulong? under, int depth, string? search, bool ui, int skip, int take)
    {
        Entities entities = Listed(world, ui);
        take = Math.Clamp(take, 1, MostEntities);
        skip = Math.Max(0, skip);

        IEnumerable<(ulong Id, int Depth)> order;
        if (under is { } top)
        {
            ulong first = _editor.Now(top);
            if (!entities.Has(first))
            {
                throw Gone(top);
            }

            order = entities.Below(first, 0);
        }
        else
        {
            order = entities.Roots().SelectMany(root => entities.Below(root, 0));
        }

        List<(ulong Id, int Depth)> listed = [.. order.Where(each => depth <= 0 || each.Depth <= depth)];
        if (!string.IsNullOrEmpty(search))
        {
            listed = [.. listed.Where(each => entities.NameOf(each.Id)?.Contains(search, StringComparison.OrdinalIgnoreCase) == true)];
        }

        List<(ulong Id, int Depth)> page = [.. listed.Skip(skip).Take(take)];
        return new JsonObject
        {
            ["total"] = listed.Count,
            ["skip"] = skip,
            ["more"] = Math.Max(0, listed.Count - skip - page.Count),
            ["entities"] = new JsonArray([.. page.Select(each => (JsonNode?)Row(entities, each.Id))]),
        };
    }

    private JsonObject Entity(World world, ulong asked)
    {
        Entities entities = Listed(world);
        ulong id = _editor.Now(asked);
        if (!entities.Has(id))
        {
            throw Gone(asked);
        }

        // Every field written, and an instance's every value with it rather than only what differs from
        // its prefab: an agent asks what the entity holds, not what a file of it would keep.
        SceneCapture captured = SceneFile.Capture(
            world,
            [id],
            _editor.Project.Database,
            PrefabSource.None,
            new SceneWriting { ForceSerializeAllFields = true });

        JsonObject written = JsonNode.Parse(SceneJson.ToJson(captured.Document))!.AsObject();
        JsonObject answer = Row(entities, id);
        answer["entity"] = written["entities"]?.AsArray().FirstOrDefault()?.DeepClone();
        if (written["assets"] is JsonArray { Count: > 0 } assets)
        {
            answer["assets"] = assets.DeepClone();
        }

        return answer;
    }

    private static JsonObject Addable(World world, string? search)
    {
        var modules = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        int count = 0;
        foreach (AddableComponent component in world.AddableComponents())
        {
            if (!string.IsNullOrEmpty(search) && !component.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!modules.TryGetValue(component.Module, out List<string>? names))
            {
                names = [];
                modules[component.Module] = names;
            }

            names.Add(component.Name);
            count++;
        }

        var listed = new JsonObject();
        foreach ((string module, List<string> names) in modules)
        {
            names.Sort(StringComparer.Ordinal);
            listed[module] = new JsonArray([.. names.Select(name => (JsonNode?)name)]);
        }

        return new JsonObject { ["count"] = count, ["components"] = listed };
    }

    private JsonObject Lines(long? after, string? severity, string? source, string? search, int limit)
    {
        LogSeverity least = severity?.Trim().ToLowerInvariant() switch
        {
            null or "" or "info" => LogSeverity.Info,
            "warning" => LogSeverity.Warning,
            "error" => LogSeverity.Error,
            _ => throw new McpException($"severity is info, warning or error, not {severity}"),
        };

        limit = Math.Clamp(limit, 1, MostLines);
        IReadOnlyList<LogLineViewModel> lines = _editor.Logs.Lines;
        List<LogEntry> kept = [.. lines.Select(line => line.Entry).Where(entry =>
            (after is not { } from || entry.Sequence > from)
            && entry.Severity >= least
            && (string.IsNullOrEmpty(source) || string.Equals(entry.Source, source, StringComparison.OrdinalIgnoreCase))
            && (string.IsNullOrEmpty(search) || entry.Message.Contains(search, StringComparison.OrdinalIgnoreCase)))];

        // The newest where no place to start was given, so a first look shows what just happened; the oldest
        // after it where one was, so reading on from 'last' misses nothing.
        List<LogEntry> given = after is null ? [.. kept.TakeLast(limit)] : [.. kept.Take(limit)];
        return new JsonObject
        {
            ["lines"] = new JsonArray([.. given.Select(entry => (JsonNode?)new JsonObject
            {
                ["n"] = entry.Sequence,
                ["time"] = entry.Time.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                ["severity"] = entry.Severity.ToString().ToLowerInvariant(),
                ["source"] = entry.Source,
                ["message"] = entry.Message.Length > LongestLine ? entry.Message[..LongestLine] + "..." : entry.Message,
            })]),
            ["more"] = after is null ? 0 : kept.Count - given.Count,
            ["last"] = given.Count > 0 ? given[^1].Sequence : lines.Count > 0 ? lines[^1].Entry.Sequence : 0,
        };
    }

    private async Task<CallToolResult> Picture(CancellationToken cancellationToken)
    {
        string folder = Path.Combine(Path.GetTempPath(), "AbyssEngine");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, $"agent-{Guid.NewGuid():N}.png");

        (Task<string?> taken, string state) = await _engine.Ask(
            world =>
            {
                if (_editor.Project.Home.Length == 0)
                {
                    throw new McpException("the editor has no game open");
                }

                return (_editor.Screenshots.TakeFor(path, cancellationToken), _editor.Play.State.ToString().ToLowerInvariant());
            },
            cancellationToken).ConfigureAwait(false);

        try
        {
            string? why;
            try
            {
                why = await taken.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // The engine answered the ask, so the editor runs; what it did not do is draw, which it does
                // only while its window has a size (Program.cs, onScreen).
                throw new McpException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"the editor took no picture within {Patience.TotalSeconds:0} seconds: it draws the Game view only while its window is not minimized"));
            }

            if (why is not null)
            {
                throw new McpException($"no picture: {why}");
            }

            byte[] png = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);

            // A PNG's size is in its header's first chunk, IHDR: width, then height, big-endian, after the
            // 8-byte signature and the chunk's length and type (PNG specification, 5.2 and 11.2.2).
            string size = png.Length >= 24
                ? string.Create(CultureInfo.InvariantCulture, $"{BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16))}x{BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(20))}")
                : "unknown size";

            return new CallToolResult
            {
                Content =
                [
                    ImageContentBlock.FromBytes(png, "image/png"),
                    new TextContentBlock { Text = $"The Game view, {size}, while the game is {state}." },
                ],
            };
        }
        finally
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception kept) when (kept is IOException or UnauthorizedAccessException)
            {
                // A file of the system's temporary folder, which it clears in its own time.
            }
        }
    }

    /// <summary>An entity's row as the hierarchy lists it: its id, path, components and scene.</summary>
    private static JsonObject Row(Entities entities, ulong id) => new()
    {
        ["id"] = id,
        ["path"] = entities.PathOf(id),
        ["components"] = new JsonArray([.. entities.ComponentsOf(id).Select(name => (JsonNode?)name)]),
        ["scene"] = entities.SceneOf(id),
    };

    private static McpException Gone(ulong entity) =>
        new($"there is no entity {entity.ToString(CultureInfo.InvariantCulture)}: it was deleted, or the scene was opened again; ask the hierarchy for its id");

    /// <summary>A path under the game's folder as the game's files write one, with forward slashes; any other as it is.</summary>
    private string Relative(string path)
    {
        string home = _editor.Project.Home;
        if (home.Length == 0)
        {
            return path;
        }

        string relative = Path.GetRelativePath(home, path);
        return relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative) ? path : relative.Replace('\\', '/');
    }

    /// <summary>The world's entities as the Hierarchy panel lists them now: those of what is open on its own, while something is.</summary>
    private Entities Listed(World world, bool ui = true) => new(world, ui, _editor.Stage?.Scene);

    /// <summary>
    /// The world's entities as the hierarchy shows them, read once for one call: their names, parents,
    /// order among their siblings and scenes; never the engine's own, and the game's UI only when asked.
    /// </summary>
    private sealed class Entities
    {
        private const int Page = 4096;

        private readonly World _world;
        private readonly Dictionary<ulong, EntityRow> _rows = [];
        private readonly Dictionary<ulong, List<ulong>> _children = [];
        private readonly Dictionary<SceneId, string> _scenes = [];
        private readonly Dictionary<ulong, string?> _names = [];
        private readonly List<SceneId> _sceneOrder = [];

        /// <param name="world">The world, inside its frame.</param>
        /// <param name="ui">Whether the entities of the UI documents the game shows are listed.</param>
        /// <param name="stage">
        /// The scene of what is open on its own, a prefab or a UI document, whose entities are then all that is
        /// listed, as the Hierarchy panel lists them (<see cref="HierarchyViewModel.Apply"/>); null for none, when
        /// every scene's are but the drafts', a scene set aside among them.
        /// </param>
        public Entities(World world, bool ui = true, SceneId? stage = null)
        {
            _world = world;
            var page = new EntityRow[Page];
            int skip = 0;
            while (true)
            {
                int written = world.Entities(skip, page, out int total);
                for (int i = 0; i < written; i++)
                {
                    EntityRow row = page[i];
                    if ((row.Flags & (EntityKind.Engine | EntityKind.Scene | EntityKind.Loading)) != 0
                        || (!ui && (row.Flags & EntityKind.Ui) != 0)
                        || (stage is { } open ? row.Scene != open : (row.Flags & EntityKind.Draft) != 0))
                    {
                        continue;
                    }

                    _rows[row.Id] = row;
                }

                skip += written;
                if (written == 0 || skip >= total)
                {
                    break;
                }
            }

            foreach (EntityRow row in _rows.Values)
            {
                if (row.Parent != 0 && _rows.ContainsKey(row.Parent))
                {
                    if (!_children.TryGetValue(row.Parent, out List<ulong>? siblings))
                    {
                        siblings = [];
                        _children[row.Parent] = siblings;
                    }

                    siblings.Add(row.Id);
                }
            }

            foreach (List<ulong> siblings in _children.Values)
            {
                siblings.Sort(Before);
            }

            foreach (SceneId scene in world.Scenes())
            {
                _scenes[scene] = world.SceneName(scene);
                _sceneOrder.Add(scene);
            }
        }

        public bool Has(ulong id) => _rows.ContainsKey(id);

        /// <summary>The entity <paramref name="id"/> is right under, or zero where it is under none listed.</summary>
        public ulong ParentOf(ulong id) => _rows.TryGetValue(id, out EntityRow row) && _rows.ContainsKey(row.Parent) ? row.Parent : 0;

        /// <summary>What is right under <paramref name="parent"/>, in the hierarchy's order; for zero, what is under nothing.</summary>
        public IEnumerable<ulong> ChildrenOf(ulong parent) =>
            parent == 0 ? Roots() : _children.TryGetValue(parent, out List<ulong>? children) ? children : [];

        /// <summary>The scene <paramref name="id"/> is in.</summary>
        public SceneId SceneIdOf(ulong id) => _rows[id].Scene;

        /// <summary>Whether <paramref name="id"/> is part of a UI document the game shows.</summary>
        public bool IsUi(ulong id) => _rows.TryGetValue(id, out EntityRow row) && (row.Flags & EntityKind.Ui) != 0;

        /// <summary>Whether <paramref name="id"/> carries <paramref name="component"/>.</summary>
        public bool Carries(ulong id, ComponentId component) =>
            _rows.TryGetValue(id, out EntityRow row) && _world.ArchetypeComponents(row.Archetype).Contains(component);

        /// <summary>Every entity listed.</summary>
        public IEnumerable<ulong> All() => _rows.Keys;

        /// <summary>Whether <paramref name="id"/> is somewhere under <paramref name="ancestor"/>.</summary>
        public bool Under(ulong id, ulong ancestor) => FirstAbove(id, at => at == ancestor) != 0;

        /// <summary>The nearest entity above <paramref name="id"/> that carries <paramref name="component"/>, or zero for none.</summary>
        public ulong Above(ulong id, ComponentId component) => FirstAbove(id, at => Carries(at, component));

        /// <summary>What the hierarchy calls <paramref name="id"/>: its name, or <c>#</c> and its index for one with none.</summary>
        public string LabelOf(ulong id) =>
            NameOf(id) is { Length: > 0 } name ? name : "#" + _rows[id].Index.ToString(CultureInfo.InvariantCulture);

        /// <summary>The nearest entity above <paramref name="id"/> that <paramref name="wanted"/> takes, or zero for none.</summary>
        private ulong FirstAbove(ulong id, Func<ulong, bool> wanted)
        {
            // Bounded by how many there are, as the hierarchy's own walk up is.
            ulong at = ParentOf(id);
            for (int step = 0; at != 0 && step <= _rows.Count; step++)
            {
                if (wanted(at))
                {
                    return at;
                }

                at = ParentOf(at);
            }

            return 0;
        }

        public string? NameOf(ulong id)
        {
            if (!_names.TryGetValue(id, out string? name))
            {
                name = _world.EntityName(id);
                _names[id] = name;
            }

            return name;
        }

        /// <summary>The entities with no parent listed, scene by scene in the world's order, then those in none.</summary>
        public IEnumerable<ulong> Roots()
        {
            List<ulong> roots = [.. _rows.Values.Where(row => row.Parent == 0 || !_rows.ContainsKey(row.Parent)).Select(row => row.Id)];
            roots.Sort(Before);
            return
            [
                .. _sceneOrder.SelectMany(scene => roots.Where(id => _rows[id].Scene == scene)),
                .. roots.Where(id => !_scenes.ContainsKey(_rows[id].Scene)),
            ];
        }

        /// <summary><paramref name="id"/>, then everything under it, parents before their children, each with how deep it is.</summary>
        public IEnumerable<(ulong Id, int Depth)> Below(ulong id, int depth)
        {
            yield return (id, depth);
            if (_children.TryGetValue(id, out List<ulong>? children))
            {
                foreach (ulong child in children)
                {
                    foreach ((ulong Id, int Depth) each in Below(child, depth + 1))
                    {
                        yield return each;
                    }
                }
            }
        }

        /// <summary>The names from the top down to <paramref name="id"/>, by slashes; one with no name is <c>#</c> and its index.</summary>
        public string PathOf(ulong id)
        {
            var names = new List<string>();
            for (ulong at = id; at != 0 && _rows.TryGetValue(at, out EntityRow row) && names.Count <= _rows.Count; at = row.Parent)
            {
                names.Add(LabelOf(at));
            }

            names.Reverse();
            return string.Join('/', names);
        }

        /// <summary>
        /// The components the Inspector shows of an entity: not what Bevy or the engine works out, nor the
        /// entity's own parts (<see cref="InspectorViewModel.IsEntityPart"/>), which say nothing an agent can use.
        /// </summary>
        public IEnumerable<string> ComponentsOf(ulong id)
        {
            if (!_rows.TryGetValue(id, out EntityRow row))
            {
                return [];
            }

            return _world.ArchetypeComponents(row.Archetype)
                .Where(component => (_world.TraitsOf(component) & ComponentTraits.Computed) == 0)
                .Select(component => _world.NameOf(component))
                .Where(name => name.Length > 0 && !InspectorViewModel.IsEntityPart(name));
        }

        public string? SceneOf(ulong id) =>
            _rows.TryGetValue(id, out EntityRow row) && _scenes.TryGetValue(row.Scene, out string? name) ? name : null;

        /// <summary>Siblings in the hierarchy's order: by their place among them, those with none after, by index.</summary>
        private int Before(ulong left, ulong right)
        {
            EntityRow a = _rows[left];
            EntityRow b = _rows[right];
            int byOrder = a.Order.CompareTo(b.Order);
            return byOrder != 0 ? byOrder : a.Index.CompareTo(b.Index);
        }
    }
}
