using System.Text;
using System.Text.Json;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// Marks a struct or a class in a game's or package's code as project settings: a Project Settings
/// page titled <see cref="Title"/>, and <c>settings/&lt;file&gt;.json</c>, which a built game's pack
/// carries. A struct is also a resource every world has from the start, read by systems with
/// <see cref="Res{T}"/>, and holds fixed-size data alone; a class holds text, lists and classes of
/// its own, and is read by C# with <see cref="WorldSettings.Settings{T}(World)"/>.
/// </summary>
/// <remarks>
/// <para>
/// A field the project's file does not set starts at its initializer; a field the file names that
/// the settings no longer have is skipped, and a renamed one is found through
/// <see cref="FormerlySerializedAsAttribute"/>.
/// </para>
/// <para>
/// A class, and each class it holds, is <c>partial</c>, with a constructor that takes nothing: the
/// source generator writes how its public members are read and written, which a built game needs, as
/// nothing is found by reflection there.
/// </para>
/// <para>
/// A game may change them while it runs, for that run only: the file is the project's, written only
/// by Project Settings, and Play and Stop in the editor restore the project's values.
/// </para>
/// </remarks>
/// <code>
/// [ProjectSettings("Physics 2D")]
/// public partial struct Physics2DSettings
/// {
///     public Vector2 Gravity = new(0f, -9.81f);
///     public LayerMatrix Collisions = LayerMatrix.All;
/// }
///
/// [ProjectSettings("Purchases")]
/// public sealed partial class PurchaseSettings
/// {
///     public List&lt;ProductEntry&gt; Products { get; set; } = [];
///     public bool UseTestStoreInBuilds { get; set; }
/// }
/// </code>
[AttributeUsage(AttributeTargets.Struct | AttributeTargets.Class, Inherited = false)]
public sealed class ProjectSettingsAttribute : Attribute
{
    /// <summary>Settings shown as the page <paramref name="title"/>, kept in the file the title makes.</summary>
    /// <param name="title">The page's name in Project Settings: <c>Physics 2D</c>.</param>
    public ProjectSettingsAttribute(string title) => Title = title;

    /// <summary>The page's name in Project Settings.</summary>
    public string Title { get; }

    /// <summary>
    /// The file they are kept in, without <c>.json</c>, under <c>settings</c>: by default the title in
    /// small letters, a hyphen between its words - <c>physics-2d</c> - after the file of the page they
    /// are under and a hyphen where they are under one - <c>purchases-google-play</c>. Said to keep a
    /// file as the title changes.
    /// </summary>
    public string? File { get; init; }

    /// <summary>
    /// The settings whose page theirs is under in Project Settings - another <c>[ProjectSettings]</c>
    /// struct or class, of the game's or a package's it uses - or null for a page of its own. Its
    /// title need only differ from the others' under the same page.
    /// </summary>
    public Type? Parent { get; init; }
}

/// <summary>A project's settings declared in code, described for an editor to show and a file to keep. See <see cref="World.SettingsTypes"/>.</summary>
/// <param name="Title">Its page's name in Project Settings.</param>
/// <param name="File">Its file under <c>settings</c>, without <c>.json</c>.</param>
/// <param name="Name">The struct's or class's full name; a struct's component is registered by it.</param>
/// <param name="Fields">A struct's fields, as its layout has them; empty for a class.</param>
/// <param name="Hints">What a struct's fields' attributes say of showing them; empty for a class.</param>
/// <param name="Start">The bytes a struct starts as, its fields' initializers; empty for a class.</param>
public sealed record SettingsType(string Title, string File, string Name, IReadOnlyList<ComponentField> Fields, IReadOnlyList<FieldHint> Hints, byte[] Start)
{
    /// <summary>A class's members, what it starts as among them; null for a struct.</summary>
    public SettingsShape? Shape { get; init; }

    /// <summary>The file of the settings whose page theirs is under, without <c>.json</c>; null for a page of its own.</summary>
    public string? Parent { get; init; }

    /// <summary>Where a game keeps them, and its pack: <c>settings/physics-2d.json</c>.</summary>
    public string PathName => BuildSettings.FolderName + "/" + File + ".json";

    /// <summary>Where the game at <paramref name="game"/> keeps them.</summary>
    public string FileIn(string game) => Path.Combine(game, BuildSettings.FolderName, File + ".json");
}

/// <summary>
/// A project's settings as their file keeps them:
/// <c>{"abyssSettings": 1, "fields": {"Gravity": [0, -9.81]}}</c>, every field by its dotted name,
/// each a number, or a list of numbers for one of several, as a scene keeps a component's; a fixed
/// text as its text, and a reference to an asset as <c>{"guid": ..., "path": ...}</c>.
/// </summary>
public static partial class ProjectSettingsFile
{
    /// <summary>The version of the file this build writes and reads.</summary>
    public const int CurrentVersion = 1;

    /// <summary>
    /// The settings' bytes, made of their file: what they start as, each field the file names written
    /// over it. A field the struct does not have is passed over, one renamed found by its old name;
    /// a file that cannot be read is what they start as, and why is said.
    /// </summary>
    /// <param name="type">The settings, described.</param>
    /// <param name="json">The file's text, or null for none, which is what they start as.</param>
    /// <param name="idOf">What a path names, for a reference whose identity is not known; none where there is nothing to ask.</param>
    public static (byte[] Bytes, IReadOnlyList<string> Problems) Read(SettingsType type, string? json, Func<string, AssetGuid>? idOf = null)
    {
        ArgumentNullException.ThrowIfNull(type);
        byte[] bytes = (byte[])type.Start.Clone();
        if (json is null)
        {
            return (bytes, []);
        }

        List<string> problems = [];
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("abyssSettings", out JsonElement version)
                || !version.TryGetInt32(out int number))
            {
                return (bytes, [$"{type.PathName} does not say which version of settings it is (\"abyssSettings\"), so {type.Title} are what they start as"]);
            }

            if (number != CurrentVersion)
            {
                return (bytes, [$"{type.PathName} is version {number}, and this build reads version {CurrentVersion} alone, so {type.Title} are what they start as"]);
            }

            if (!root.TryGetProperty("fields", out JsonElement fields) || fields.ValueKind != JsonValueKind.Object)
            {
                return (bytes, []);
            }

            StructFields.Read(fields, type.Fields, type.Hints, bytes, type.PathName, problems, idOf);
            return (bytes, problems);
        }
        catch (JsonException refused)
        {
            return ((byte[])type.Start.Clone(), [$"{type.PathName} is not JSON, so {type.Title} are what they start as: {refused.Message}"]);
        }
    }

    /// <summary>The file of settings whose bytes are <paramref name="bytes"/>: every field, in the order the struct has them.</summary>
    /// <param name="type">The settings, described.</param>
    /// <param name="bytes">Their bytes, as large as the struct.</param>
    /// <param name="pathOf">Where an asset a reference names is, written beside its identity; none where there is nothing to ask.</param>
    public static string Write(SettingsType type, ReadOnlySpan<byte> bytes, Func<AssetGuid, string?>? pathOf = null)
    {
        ArgumentNullException.ThrowIfNull(type);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssSettings", CurrentVersion);
            writer.WriteStartObject("fields");
            StructFields.Write(writer, type.Fields, type.Hints, bytes, pathOf);
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray()) + "\n";
    }
}

public sealed unsafe partial class World
{
    /// <summary>The project's settings declared in code, by their files.</summary>
    private readonly Dictionary<string, RegisteredSettings> _projectSettings = new(StringComparer.Ordinal);

    /// <summary>
    /// Registers a project settings struct: as a component nothing has, so its fields are described and
    /// shown like a component's, and as the resource <typeparamref name="T"/>, set to its starting value.
    /// The generator behind <see cref="ProjectSettingsAttribute"/> calls it from a game's or package's
    /// registration.
    /// </summary>
    /// <remarks>
    /// The same struct again returns its existing registration. The same struct rebuilt (a game's or
    /// package's scripts rebuilt, with the same full name) replaces it, whether or not
    /// <see cref="ForgetTypesFrom"/> released the old one.
    /// </remarks>
    /// <typeparam name="T">The struct.</typeparam>
    /// <param name="fields">Its measured field offsets.</param>
    /// <param name="hints">What its fields' attributes say about showing them.</param>
    /// <param name="name">Its full name, which its component is registered by.</param>
    /// <param name="title">Its page's name in Project Settings.</param>
    /// <param name="file">Its file under <c>settings</c>, without <c>.json</c>.</param>
    /// <param name="start">Its starting value.</param>
    /// <param name="parent">The file of the settings whose page its page is under; null for none.</param>
    /// <returns>The resource, which <see cref="Resource{T}"/> also finds.</returns>
    /// <exception cref="ArgumentException">The title or file is reserved by the engine, or not a valid file name, or the page is under itself.</exception>
    /// <exception cref="InvalidOperationException">Other settings already have the file, or the title under the same page.</exception>
    public ResourceType<T> RegisterSettings<T>(
        ReadOnlySpan<ComponentFieldSpec> fields,
        ReadOnlySpan<FieldHint> hints,
        string name,
        string title,
        string file,
        in T start,
        string? parent = null)
        where T : unmanaged
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(file);
        ThrowIfMisnamed(title, file, parent);

        if (_projectSettings.TryGetValue(file, out RegisteredSettings? held))
        {
            if (held.Type == typeof(T))
            {
                return new ResourceType<T>(held.Resource.Value);
            }

            if (held.Type.FullName != typeof(T).FullName)
            {
                throw new InvalidOperationException($"settings/{file}.json is {held.Type.FullName}'s already, so {typeof(T).FullName} cannot be kept in it: give one of them a File of its own.");
            }

            Forget(file, held);
        }

        ThrowIfTitled<T>(title, parent);
        ComponentType<T> described = RegisterComponent<T>(fields, hints, name, start);
        ResourceType<T> resource = RegisterResource<T>();
        InsertResource(resource);
        ResourceValue(resource) = start;

        var type = new SettingsType(
            title.Trim(),
            file,
            name,
            LayoutOf(described.Id)?.Fields ?? [],
            HintsOf(described.Id),
            StartOf(described.Id))
        {
            Parent = parent,
        };
        _projectSettings[file] = new RegisteredSettings(typeof(T), type, described.Id, resource.Id);
        SettingsVersion++;
        return resource;
    }

    /// <summary>
    /// Registers project settings that are a class: what they start as, a new one's members written
    /// out, and their page and file. The generator behind <see cref="ProjectSettingsAttribute"/> calls
    /// it from a game's or package's registration; <see cref="WorldSettings.Settings{T}(World)"/> reads them.
    /// </summary>
    /// <remarks>
    /// The same class again returns its existing registration. The same class rebuilt replaces it, as a
    /// struct's does.
    /// </remarks>
    /// <typeparam name="T">The class.</typeparam>
    /// <param name="name">Its full name.</param>
    /// <param name="title">Its page's name in Project Settings.</param>
    /// <param name="file">Its file under <c>settings</c>, without <c>.json</c>.</param>
    /// <param name="shape">Its members, described, and what a new one is.</param>
    /// <param name="parent">The file of the settings whose page its page is under; null for none.</param>
    /// <returns>The settings, described.</returns>
    /// <exception cref="ArgumentException">The title or file is reserved by the engine, or not a valid file name, or the page is under itself.</exception>
    /// <exception cref="InvalidOperationException">Other settings already have the file, or the title under the same page.</exception>
    public SettingsType RegisterSettings<T>(string name, string title, string file, SettingsShape shape, string? parent = null)
        where T : class, ISettingsData, new()
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(shape);
        ThrowIfMisnamed(title, file, parent);
        if (_projectSettings.TryGetValue(file, out RegisteredSettings? held))
        {
            if (held.Type == typeof(T))
            {
                return held.Described;
            }

            if (held.Type.FullName != typeof(T).FullName)
            {
                throw new InvalidOperationException($"settings/{file}.json is {held.Type.FullName}'s already, so {typeof(T).FullName} cannot be kept in it: give one of them a File of its own.");
            }

            Forget(file, held);
        }

        ThrowIfTitled<T>(title, parent);
        var type = new SettingsType(title.Trim(), file, name, [], [], []) { Shape = shape, Parent = parent };
        _projectSettings[file] = new RegisteredSettings(typeof(T), type, default, default) { Values = shape.Start, Make = static () => new T() };
        SettingsVersion++;
        return type;
    }

    /// <summary>Refuses settings that cannot be called <paramref name="title"/>, kept in <paramref name="file"/> or be under <paramref name="parent"/>'s page.</summary>
    private static void ThrowIfMisnamed(string title, string file, string? parent)
    {
        if (ProjectSettingsNames.WhyNot(title, file) is { } why)
        {
            throw new ArgumentException(why + ".", nameof(file));
        }

        if (parent == file)
        {
            throw new ArgumentException($"The settings kept in settings/{file}.json cannot be under their own page.", nameof(parent));
        }
    }

    /// <summary>Refuses <typeparamref name="T"/> a title another page under the same page has; pages under others may share it.</summary>
    private void ThrowIfTitled<T>(string title, string? parent)
    {
        if (_projectSettings.Values.FirstOrDefault(other => other.Described.Parent == parent && string.Equals(other.Described.Title, title.Trim(), StringComparison.OrdinalIgnoreCase)) is { } named)
        {
            string where = parent is null ? "Project Settings has a page" : $"The page of settings/{parent}.json has a page under it";
            throw new InvalidOperationException($"{where} called {named.Described.Title} already, {named.Type.FullName}'s, so {typeof(T).FullName} cannot be called it.");
        }
    }

    /// <summary>
    /// Registers what checks the settings class <typeparamref name="T"/> past its attributes, which
    /// <see cref="CheckSettings"/> runs. The generator behind <see cref="ProjectSettingsAttribute"/>
    /// calls it from the settings' registration, for each <see cref="SettingsRules{T}"/> beside them.
    /// </summary>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is no settings registered in this world.</exception>
    public void RegisterSettingsRules<T>(SettingsRules<T> rules)
        where T : class, ISettingsData, new()
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(rules);
        RegisteredSettings held = _projectSettings.Values.FirstOrDefault(each => each.Type == typeof(T) && each.Described.Shape is not null)
            ?? throw new InvalidOperationException($"{typeof(T).Name} is no project settings registered in this world, so nothing it is checked by can be.");
        held.Rules = rules;
    }

    /// <summary>
    /// What is wrong with the settings kept in <paramref name="file"/> as they are now: what their
    /// attributes ask, and what their rules say. The editor asks it as their file changes; a game
    /// that is built never does. Kept for <see cref="SettingsProblems"/>.
    /// </summary>
    /// <exception cref="KeyNotFoundException">No settings are kept in that file.</exception>
    public IReadOnlyList<SettingsProblem> CheckSettings(string file)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(file);
        RegisteredSettings held = _projectSettings.TryGetValue(file, out RegisteredSettings? found)
            ? found
            : throw new KeyNotFoundException($"No settings are kept in settings/{file}.json in this world.");
        if (held.Described.Shape is not { } shape)
        {
            return [];
        }

        string text = held.Values ?? shape.Start;
        var values = System.Text.Json.Nodes.JsonNode.Parse(text) as System.Text.Json.Nodes.JsonObject ?? [];
        List<SettingsProblem> problems = [.. SettingsChecks.Check(shape, values, KeyNames)];
        if (held.Rules is { } rules && held.Make is { } make)
        {
            try
            {
                ISettingsData settings = make();
                using (var document = System.Text.Json.JsonDocument.Parse(text))
                {
                    settings.ReadPreferences(document.RootElement);
                }

                var paths = new Dictionary<object, string>(ReferenceEqualityComparer.Instance);
                settings.VisitSettings(string.Empty, (held, path) => paths.TryAdd(held, path));
                var said = new SettingsProblems(paths);
                rules.Check(settings, said);
                problems.AddRange(said.Said);
            }
            catch (Exception failed) when (failed is not OutOfMemoryException)
            {
                problems.Add(new SettingsProblem(string.Empty, $"{rules.GetType().Name} could not check {held.Described.Title}: {failed.Message}"));
            }
        }

        if (!problems.SequenceEqual(held.Problems))
        {
            held.Problems = problems;
            SettingsProblemsVersion++;
        }

        return problems;
    }

    /// <summary>
    /// The names of the keys the list marked <see cref="KeysAttribute"/> with <paramref name="of"/>
    /// makes, as its settings are now, in its order; null where no list makes them.
    /// </summary>
    public IReadOnlyList<string>? KeyNames(string of)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(of);
        foreach (RegisteredSettings held in _projectSettings.Values)
        {
            if (held.Described.Shape is { } shape && shape.Members.FirstOrDefault(member => member.Keys == of) is { } list)
            {
                return SettingsChecks.KeyNames(list, System.Text.Json.Nodes.JsonNode.Parse(held.Values ?? shape.Start) as System.Text.Json.Nodes.JsonObject);
            }
        }

        return null;
    }

    /// <summary>What <see cref="CheckSettings"/> last found wrong with the settings kept in <paramref name="file"/>; empty for none, or none checked.</summary>
    public IReadOnlyList<SettingsProblem> SettingsProblems(string file)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(file);
        return _projectSettings.TryGetValue(file, out RegisteredSettings? held) ? held.Problems : [];
    }

    /// <summary>A number that changes whenever <see cref="CheckSettings"/> finds other problems than before, for an editor to see.</summary>
    public int SettingsProblemsVersion { get; private set; }

    /// <summary>A number that changes whenever settings are registered or let go of, for an editor to see the list has.</summary>
    public int SettingsVersion { get; private set; }

    /// <summary>The project's settings declared in code, described for an editor, in the order of their titles.</summary>
    public IReadOnlyList<SettingsType> SettingsTypes()
    {
        ThrowIfDisposed();
        return [.. _projectSettings.Values.Select(held => held.Described).OrderBy(type => type.Title, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Makes the settings kept in <paramref name="file"/> what their file's text says: what the
    /// project's file says as a game starts, and as the editor changes it.
    /// </summary>
    /// <param name="file">The settings' file under <c>settings</c>, without <c>.json</c>.</param>
    /// <param name="json">The file's text, or null for none, which is what they start as.</param>
    /// <returns>What could not be read, to be said; empty where all of it could.</returns>
    /// <exception cref="KeyNotFoundException">No settings are kept in that file.</exception>
    public IReadOnlyList<string> UseSettings(string file, string? json)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(file);
        RegisteredSettings held = _projectSettings.TryGetValue(file, out RegisteredSettings? found)
            ? found
            : throw new KeyNotFoundException($"No settings are kept in settings/{file}.json in this world.");

        if (held.Described.Shape is not null)
        {
            (System.Text.Json.Nodes.JsonObject values, IReadOnlyList<string> said) = ProjectSettingsFile.ReadValues(held.Described, json);
            held.Values = values.ToJsonString();
            held.Instance = null;
            return said;
        }

        (byte[] bytes, IReadOnlyList<string> problems) = ProjectSettingsFile.Read(held.Described, json);
        byte* value = FetchResource(held.Resource);
        try
        {
            bytes.AsSpan().CopyTo(new Span<byte>(value, bytes.Length));
        }
        finally
        {
            ReleaseResource(held.Resource);
        }

        return problems;
    }

    /// <summary>The bytes the struct settings kept in <paramref name="file"/> are now, as a game may have changed them.</summary>
    /// <exception cref="KeyNotFoundException">No settings are kept in that file.</exception>
    /// <exception cref="InvalidOperationException">The settings kept there are a class, which has no bytes.</exception>
    public byte[] SettingsBytes(string file)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(file);
        RegisteredSettings held = _projectSettings.TryGetValue(file, out RegisteredSettings? found)
            ? found
            : throw new KeyNotFoundException($"No settings are kept in settings/{file}.json in this world.");
        if (held.Described.Shape is not null)
        {
            throw new InvalidOperationException($"settings/{file}.json keeps {held.Type.Name}, a class, which has no bytes: read it with Settings<{held.Type.Name}>().");
        }

        byte* value = FetchResource(held.Resource);
        try
        {
            return new ReadOnlySpan<byte>(value, held.Described.Start.Length).ToArray();
        }
        finally
        {
            ReleaseResource(held.Resource);
        }
    }

    /// <summary>
    /// The project's settings <typeparamref name="T"/> as they are now, to read and to change for this
    /// run: outside a system, where a system takes <see cref="Res{T}"/> or <see cref="ResMut{T}"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is no settings registered in this world.</exception>
    public ref T Settings<T>()
        where T : unmanaged
    {
        ThrowIfDisposed();
        foreach (RegisteredSettings held in _projectSettings.Values)
        {
            if (held.Type == typeof(T))
            {
                return ref ResourceValue(new ResourceType<T>(held.Resource.Value));
            }
        }

        throw new InvalidOperationException($"{typeof(T).Name} is no project settings registered in this world: mark it [ProjectSettings], and build the game with the engine's source generator.");
    }

    /// <summary>
    /// The project's settings class <typeparamref name="T"/> as it is now: made of its values as it is
    /// first asked for after they change, and the same one until they change again.
    /// </summary>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is no settings registered in this world.</exception>
    internal T ClassSettings<T>()
        where T : class, ISettingsData, new()
    {
        ThrowIfDisposed();
        foreach (RegisteredSettings held in _projectSettings.Values)
        {
            if (held.Type != typeof(T) || held.Described.Shape is null)
            {
                continue;
            }

            if (held.Instance is T made)
            {
                return made;
            }

            // Made under the type asking: after a Play's fresh load hands these across, one made before is the old load's.
            var settings = new T();
            using (var document = System.Text.Json.JsonDocument.Parse(held.Values ?? held.Described.Shape.Start))
            {
                settings.ReadPreferences(document.RootElement);
            }

            held.Instance = settings;
            return settings;
        }

        throw new InvalidOperationException($"{typeof(T).Name} is no project settings registered in this world: mark it [ProjectSettings], and build the game with the engine's source generator.");
    }

    /// <summary>Whether <paramref name="component"/> names a project's settings struct, which no entity carries.</summary>
    internal bool IsSettingsComponent(string component) => _projectSettings.Values.Any(held => held.Described.Name == component);

    /// <summary>Lets go of the settings an assembly declared, their resources taken out, so it can be unloaded; see <see cref="ForgetTypesFrom"/>.</summary>
    private void ForgetSettingsFrom(System.Reflection.Assembly assembly)
    {
        foreach ((string file, RegisteredSettings held) in _projectSettings.Where(pair => pair.Value.Type.Assembly == assembly).ToList())
        {
            Forget(file, held);
        }
    }

    /// <summary>The types of the settings an assembly declared, and of what checks them.</summary>
    private IEnumerable<Type> SettingsDeclaredBy(System.Reflection.Assembly assembly) =>
        [.. _projectSettings.Values
            .SelectMany(held => held.Rules is { } rules ? new[] { held.Type, rules.GetType() } : [held.Type])
            .Where(type => type.Assembly == assembly)];

    /// <summary>
    /// Settings found by the types of the same build loaded again from now on, their resources and values
    /// as they were; a class's made, and its rules, under the new load's types, so nothing of the old one
    /// is held. See <see cref="AdoptTypes"/>.
    /// </summary>
    private void AdoptSettings(Dictionary<Type, Type> twins)
    {
        foreach ((string file, RegisteredSettings held) in _projectSettings.Where(pair => twins.ContainsKey(pair.Value.Type)).ToList())
        {
            Type twin = twins[held.Type];
            _projectSettings[file] = held.Described.Shape is null
                ? held with { Type = twin }
                : held with
                {
                    Type = twin,
                    Instance = null,
                    Make = () => (ISettingsData)MadeOf(twin),
                    Rules = held.Rules is { } rules && twins.TryGetValue(rules.GetType(), out Type? checker) ? (ISettingsRules)MadeOf(checker) : null,
                };
        }
    }

    /// <summary>A new one of a type the same build's earlier load registered, by its constructor that takes nothing.</summary>
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage(
        "Trimming",
        "IL2067",
        Justification = "Only the editor loads a build again; a game that is built and trimmed never adopts its types.")]
    private static object MadeOf(Type type) => Activator.CreateInstance(type)!;

    /// <summary>Lets go of the settings kept in <paramref name="file"/>, a struct's resource taken out.</summary>
    private void Forget(string file, RegisteredSettings held)
    {
        if (held.Described.Shape is null)
        {
            ForgetResource(held.Resource.Value);
            _resources.Remove((held.Type, held.Type.Name));
        }

        _projectSettings.Remove(file);
        SettingsVersion++;
    }

    /// <summary>Settings as this world registered them: a struct's component and resource, or a class's values and the one made of them.</summary>
    private sealed record RegisteredSettings(Type Type, SettingsType Described, ComponentId Component, ResourceId Resource)
    {
        /// <summary>A class's values as its file keeps them, every member there; null for a struct.</summary>
        public string? Values { get; set; }

        /// <summary>The class made of <see cref="Values"/>, until they change; null before it is asked for, and for a struct.</summary>
        public object? Instance { get; set; }

        /// <summary>Makes a new one of a class, read into for a check; null for a struct.</summary>
        public Func<ISettingsData>? Make { get; set; }

        /// <summary>What checks a class past its attributes; null for none.</summary>
        public ISettingsRules? Rules { get; set; }

        /// <summary>What the last check found wrong.</summary>
        public IReadOnlyList<SettingsProblem> Problems { get; set; } = [];
    }
}

/// <summary>Reads project settings that are a class: see <see cref="ProjectSettingsAttribute"/>.</summary>
public static class WorldSettings
{
    /// <summary>
    /// The project's settings class <typeparamref name="T"/> as it is now, outside a system: what the
    /// project's file says, or what it starts as. A change made to it lasts until the file is read
    /// again: the next Play, or the next edit in Project Settings.
    /// </summary>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is no settings registered in this world.</exception>
    public static T Settings<T>(this World world)
        where T : class, ISettingsData, new()
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.ClassSettings<T>();
    }
}
