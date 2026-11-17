using System.Text;
using System.Text.Json;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// Marks a struct as a project's settings, declared in a game's or a package's code: a resource every
/// world has from the start, which its systems read with <see cref="Res{T}"/>; a page of Project
/// Settings by <see cref="Title"/>, its fields edited with the Inspector's rows; and
/// <c>settings/&lt;file&gt;.json</c>, which a built game's pack carries.
/// </summary>
/// <remarks>
/// <para>
/// <b>What it starts as</b> is what its fields' initializers say, where the project's file says
/// nothing of a field; a field the file names that the struct no longer has is passed over, and one
/// renamed is found by <see cref="FormerlySerializedAsAttribute"/>.
/// </para>
/// <para>
/// <b>A game may change them as it plays</b>, with <see cref="ResMut{T}"/>, for that run: the file is
/// the project's, written only by Project Settings, and Play and Stop in the editor put the project's
/// values back.
/// </para>
/// </remarks>
/// <code>
/// [ProjectSettings("Physics 2D")]
/// public partial struct Physics2DSettings
/// {
///     public Vector2 Gravity = new(0f, -9.81f);
///     public LayerMatrix Collisions = LayerMatrix.All;
/// }
/// </code>
[AttributeUsage(AttributeTargets.Struct, Inherited = false)]
public sealed class ProjectSettingsAttribute : Attribute
{
    /// <summary>Settings shown as the page <paramref name="title"/>, kept in the file the title makes.</summary>
    /// <param name="title">The page's name in Project Settings: <c>Physics 2D</c>.</param>
    public ProjectSettingsAttribute(string title) => Title = title;

    /// <summary>The page's name in Project Settings.</summary>
    public string Title { get; }

    /// <summary>
    /// The file they are kept in, without <c>.json</c>, under <c>settings</c>: by default the title in
    /// small letters, a hyphen between its words — <c>physics-2d</c>. Said to keep a file as the
    /// title changes.
    /// </summary>
    public string? File { get; init; }
}

/// <summary>A project's settings declared in code, described for an editor to show and a file to keep. See <see cref="World.SettingsTypes"/>.</summary>
/// <param name="Title">Its page's name in Project Settings.</param>
/// <param name="File">Its file under <c>settings</c>, without <c>.json</c>.</param>
/// <param name="Name">The struct's full name, as its component is registered.</param>
/// <param name="Fields">Its fields, as its layout has them.</param>
/// <param name="Hints">What its fields' attributes say of showing them.</param>
/// <param name="Start">The bytes it starts as: its fields' initializers.</param>
public sealed record SettingsType(string Title, string File, string Name, IReadOnlyList<ComponentField> Fields, IReadOnlyList<FieldHint> Hints, byte[] Start)
{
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
public static class ProjectSettingsFile
{
    /// <summary>The version of the file this build writes, and the newest it reads.</summary>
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

            if (number < 1 || number > CurrentVersion)
            {
                return (bytes, [$"{type.PathName} is version {number}, and this build reads up to {CurrentVersion}, so {type.Title} are what they start as"]);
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
    /// Registers a project's settings struct: as a component nothing carries, so its fields are
    /// described and shown as a component's are, and as the resource <typeparamref name="T"/>, which
    /// it is from now on what it starts as. What the generator behind
    /// <see cref="ProjectSettingsAttribute"/> calls; a game's or a package's registration calls that.
    /// </summary>
    /// <remarks>
    /// The same struct again is the registration it had. The same struct built again — a game's or a
    /// package's scripts rebuilt, its full name the same — takes its place, whether or not
    /// <see cref="ForgetTypesFrom"/> let go of the one it replaces.
    /// </remarks>
    /// <typeparam name="T">The struct.</typeparam>
    /// <param name="fields">Where its fields are, measured.</param>
    /// <param name="hints">What its fields' attributes say of showing them.</param>
    /// <param name="name">Its full name, which its component is registered by.</param>
    /// <param name="title">Its page's name in Project Settings.</param>
    /// <param name="file">Its file under <c>settings</c>, without <c>.json</c>.</param>
    /// <param name="start">What it starts as.</param>
    /// <returns>The resource it is, which <see cref="Resource{T}"/> finds too.</returns>
    /// <exception cref="ArgumentException">The title or the file is the engine's, or no file's name.</exception>
    /// <exception cref="InvalidOperationException">Other settings have the title or the file already.</exception>
    public ResourceType<T> RegisterSettings<T>(
        ReadOnlySpan<ComponentFieldSpec> fields,
        ReadOnlySpan<FieldHint> hints,
        string name,
        string title,
        string file,
        in T start)
        where T : unmanaged
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(file);
        if (ProjectSettingsNames.WhyNot(title, file) is { } why)
        {
            throw new ArgumentException(why + ".", nameof(file));
        }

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

        if (_projectSettings.Values.FirstOrDefault(other => string.Equals(other.Described.Title, title.Trim(), StringComparison.OrdinalIgnoreCase)) is { } named)
        {
            throw new InvalidOperationException($"Project Settings has a page called {named.Described.Title} already, {named.Type.FullName}'s, so {typeof(T).FullName} cannot be called it.");
        }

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
            StartOf(described.Id));
        _projectSettings[file] = new RegisteredSettings(typeof(T), type, described.Id, resource.Id);
        SettingsVersion++;
        return resource;
    }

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

    /// <summary>The bytes the settings kept in <paramref name="file"/> are now, as a game may have changed them.</summary>
    /// <exception cref="KeyNotFoundException">No settings are kept in that file.</exception>
    public byte[] SettingsBytes(string file)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(file);
        RegisteredSettings held = _projectSettings.TryGetValue(file, out RegisteredSettings? found)
            ? found
            : throw new KeyNotFoundException($"No settings are kept in settings/{file}.json in this world.");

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

    /// <summary>The types of the settings an assembly declared.</summary>
    private IEnumerable<Type> SettingsDeclaredBy(System.Reflection.Assembly assembly) =>
        [.. _projectSettings.Values.Select(held => held.Type).Where(type => type.Assembly == assembly)];

    /// <summary>Settings found by the types of the same build loaded again from now on, their resources and values as they were; see <see cref="AdoptTypes"/>.</summary>
    private void AdoptSettings(Dictionary<Type, Type> twins)
    {
        foreach ((string file, RegisteredSettings held) in _projectSettings.Where(pair => twins.ContainsKey(pair.Value.Type)).ToList())
        {
            _projectSettings[file] = held with { Type = twins[held.Type] };
        }
    }

    /// <summary>Lets go of the settings kept in <paramref name="file"/>, their resource taken out.</summary>
    private void Forget(string file, RegisteredSettings held)
    {
        ForgetResource(held.Resource.Value);
        _resources.Remove((held.Type, held.Type.Name));
        _projectSettings.Remove(file);
        SettingsVersion++;
    }

    /// <summary>Settings as this world registered them.</summary>
    private sealed record RegisteredSettings(Type Type, SettingsType Described, ComponentId Component, ResourceId Resource);
}
