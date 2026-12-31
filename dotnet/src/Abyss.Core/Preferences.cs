using System.ComponentModel;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// Marks a partial class as a player's preferences: what <see cref="Preferences.Save{T}"/> keeps
/// and <see cref="Preferences.Load{T}"/> reads back, as <c>name.json</c> in the player's folder.
/// </summary>
/// <remarks>
/// <para>
/// The source generator writes its serializer, so nothing relies on reflection, which an ahead-of-time
/// compiled game lacks. Public fields, and properties with a getter and a setter, are kept if they are
/// numbers, <c>bool</c>, <c>string</c>, enums, <c>Vector2</c> to <c>Vector4</c>, <c>Quaternion</c>, <c>Color</c>, arrays
/// and lists of those, or other classes marked <see cref="PreferencesAttribute"/>; anything else is not
/// kept, and the build warns where it is declared (<c>ABYSS020</c>).
/// </para>
/// <para>
/// A file written before the class changed still reads: a member the file lacks keeps its initial
/// value, and one the class no longer has is skipped. A renamed member keeps its value if it names its
/// old name with <see cref="FormerlySerializedAsAttribute"/>.
/// </para>
/// <para>
/// The name is the file's, and stays when the class is renamed: <c>graphics</c> is <c>graphics.json</c>.
/// A package's is kept in a folder of its own, under <see cref="Preferences.PackagesFolder"/>: Acme
/// Inventory's <c>settings</c> is <c>packages/acme.inventory/settings.json</c>, apart from the game's
/// <c>settings.json</c>. A class stored only inside another needs none.
/// </para>
/// <para>
/// A class of the player's private settings - an account's sign-in, a token - is marked
/// <see cref="Protected"/>: kept encrypted, as <c>name.protected</c>, with a key the platform keeps
/// safe, and read, saved and shared as any other.
/// </para>
/// </remarks>
/// <code>
/// [Preferences("graphics")]
/// public sealed partial class GraphicsSettings
/// {
///     public float Brightness = 1f;
///     public bool Fullscreen = true;
/// }
///
/// GraphicsSettings graphics = world.Preferences.Load&lt;GraphicsSettings&gt;();
/// graphics.Brightness = 1.2f;
/// world.Preferences.Save(graphics);
/// </code>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class PreferencesAttribute : Attribute
{
    /// <summary>A class kept only inside another's.</summary>
    public PreferencesAttribute()
    {
    }

    /// <summary>A class kept as <c>name.json</c>.</summary>
    /// <param name="name">The file's name, without <c>.json</c>: a path under the player's folder, its parts joined by <c>/</c>.</param>
    public PreferencesAttribute(string name) => Name = name;

    /// <summary>The file's name, without <c>.json</c>; null for a class kept only inside another's.</summary>
    public string? Name { get; }

    /// <summary>
    /// Whether the class is the player's private settings, kept encrypted with a key the platform
    /// keeps safe - DPAPI on Windows, the Keychain on macOS and iOS, the keystore on Android - so
    /// only the player's own account on that device reads them. Where the platform has no such
    /// place, a Linux and a browser, the key is kept in the player's folder, which a browser's page
    /// keeps encrypted with a key of its own whose bytes no script can read;
    /// <see cref="Preferences.IsProtected"/> says which. Only a class kept as a file of its own.
    /// </summary>
    public bool Protected { get; set; }
}

/// <summary>What the source generator gives a class marked <see cref="PreferencesAttribute"/>: how its members are written and read.</summary>
public interface IPreferencesData
{
    /// <summary>Writes its members into the object being written.</summary>
    void WritePreferences(Utf8JsonWriter writer);

    /// <summary>Reads its members from <paramref name="element"/>, keeping what it starts with where that says nothing of one.</summary>
    void ReadPreferences(JsonElement element);
}

/// <summary>A class marked <see cref="PreferencesAttribute"/> with a name: kept as a file of its own.</summary>
public interface IPreferences : IPreferencesData
{
    /// <summary>The file's name, without <c>.json</c>.</summary>
    static abstract string PreferencesName { get; }

    /// <summary>Whether it is kept protected: <see cref="PreferencesAttribute.Protected"/>.</summary>
    static virtual bool PreferencesProtected => false;
}

/// <summary>
/// A player's own data (the settings a game keeps for its player, rebound keys, later saves) in a
/// folder of theirs: <see cref="World.Preferences"/>.
/// </summary>
/// <remarks>
/// <para>
/// The engine chooses the folder, the same for every game on a platform: on Windows
/// <c>%LOCALAPPDATA%\Company\Product</c>, from Project Settings' Player, which a standalone game gets
/// at startup. The editor keeps a game it plays apart, in the project's <c>cache/preferences</c>, so
/// testing changes nothing for a player of the built game.
/// </para>
/// <para>
/// A file is never half written: it is written beside itself and moved over the old one once
/// complete, so a game that stops while saving leaves the previous file.
/// </para>
/// <para>
/// Typed settings, a game class marked <see cref="PreferencesAttribute"/>, are loaded
/// (<see cref="Load{T}"/>) and saved (<see cref="Save{T}"/>) whole, with no keys typed anywhere;
/// anything else is a file with a name the game chooses, read and written as bytes or text. A class
/// marked <see cref="PreferencesAttribute.Protected"/> is kept encrypted, with a key the platform
/// keeps safe where it can (<see cref="IsProtected"/>).
/// </para>
/// <para>
/// Each package's files are kept under <see cref="PackagesFolder"/>, in a folder named by its id:
/// its typed settings are filed there by the build, and a package keeps its other files there too.
/// </para>
/// </remarks>
public sealed unsafe class Preferences
{
    /// <summary>The engine's own file of each player's rebound keys; no class of a game's may be called it.</summary>
    public const string InputBindingsName = "input-bindings";

    /// <summary>The folder each package's own files are kept in, under one named by its id: <c>packages/acme.inventory/settings.json</c>; no class of a game's is kept in it.</summary>
    public const string PackagesFolder = "packages";

    /// <summary>The version of a typed file this build writes and reads.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The folder of a project's cache the editor keeps a game's player's data in, apart from the built game's.</summary>
    public const string CacheFolder = "preferences";

    /// <summary>What a protected class's file is called after its name: <c>auth.protected</c>.</summary>
    public const string ProtectedExtension = ".protected";

    /// <summary>The engine's own file in the player's folder its protected classes' key is kept in, where the platform keeps it there.</summary>
    public const string ProtectedKeyName = ".protected-key";

    /// <summary>Where the editor keeps the player's data of the game in <paramref name="project"/>: its cache's <see cref="CacheFolder"/>.</summary>
    public static string InProject(string project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return Path.Combine(project, ModelImporter.CacheFolder, CacheFolder);
    }

    private const string Source = "preferences";

    private readonly World _world;

    internal Preferences(World world) => _world = world;

    /// <summary>The folder the player's data is kept in, or null where none was said.</summary>
    public string? Folder
    {
        get
        {
            nint world = _world.CheckedHandle;
            uint written;
            uint has;
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_preferences_folder(world, null, 0, &written, &has));
            if (has == 0)
            {
                return null;
            }

            byte[] bytes = new byte[written];
            fixed (byte* buffer = bytes)
            {
                AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_preferences_folder(world, buffer, written, &written, &has));
            }

            return Encoding.UTF8.GetString(bytes);
        }
    }

    /// <summary>
    /// Keeps the player's data in <paramref name="folder"/>, or nowhere: what the editor says of a
    /// game it plays. The keys each player rebound there are read back at once.
    /// </summary>
    public void UseFolder(string? folder)
    {
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_preferences_use_folder(_world.CheckedHandle, folder));
        _world.RestoreBindings();
    }

    /// <summary>
    /// Keeps the player's data where a game called <paramref name="product"/>, made by
    /// <paramref name="company"/>, keeps it on this platform: what a game on its own says as it
    /// starts. The keys each player rebound there are read back at once.
    /// </summary>
    /// <exception cref="AbyssException">The platform says nowhere.</exception>
    public void UseGame(string company, string product)
    {
        ArgumentNullException.ThrowIfNull(company);
        ArgumentNullException.ThrowIfNull(product);
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_preferences_use_game(_world.CheckedHandle, company, product));
        _world.RestoreBindings();
    }

    /// <summary>The player's file <paramref name="name"/>, or null where there is none.</summary>
    /// <exception cref="AbyssException">No folder was said, the name is no file under it, or the platform will not read it.</exception>
    /// <exception cref="ArgumentException">The name has a null character in it, where the engine would read it as ending.</exception>
    public byte[]? Read(string name)
    {
        Check(name);
        byte* bytes;
        uint length;
        uint found;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_preferences_read(_world.CheckedHandle, name, &bytes, &length, &found));
        return found == 0 ? null : new ReadOnlySpan<byte>(bytes, (int)length).ToArray();
    }

    /// <summary>The player's file <paramref name="name"/> as UTF-8 text, or null where there is none.</summary>
    /// <exception cref="AbyssException">As <see cref="Read"/>.</exception>
    public string? ReadText(string name) => Read(name) is { } bytes ? Encoding.UTF8.GetString(bytes) : null;

    /// <summary>Writes <paramref name="bytes"/> as the player's file <paramref name="name"/>, whole or not at all, making the folders it is in.</summary>
    /// <exception cref="AbyssException">No folder was said, the name is no file under it, or the platform will not write it.</exception>
    /// <exception cref="ArgumentException">The name has a null character in it, where the engine would read it as ending.</exception>
    public void Write(string name, ReadOnlySpan<byte> bytes)
    {
        Check(name);
        fixed (byte* pointer = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_preferences_write(_world.CheckedHandle, name, pointer, (uint)bytes.Length));
        }
    }

    /// <summary>Writes <paramref name="text"/> as UTF-8 as the player's file <paramref name="name"/>.</summary>
    /// <exception cref="AbyssException">As <see cref="Write"/>.</exception>
    public void WriteText(string name, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Write(name, Encoding.UTF8.GetBytes(text));
    }

    /// <summary>Deletes the player's file <paramref name="name"/>.</summary>
    /// <returns>Whether there was one.</returns>
    /// <exception cref="AbyssException">No folder was said, the name is no file under it, or the platform will not delete it.</exception>
    /// <exception cref="ArgumentException">The name has a null character in it, where the engine would read it as ending.</exception>
    public bool Delete(string name)
    {
        Check(name);
        uint existed;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_preferences_delete(_world.CheckedHandle, name, &existed));
        return existed != 0;
    }

    /// <summary>
    /// Whether the platform keeps the player's <see cref="PreferencesAttribute.Protected"/> classes safe: true for a
    /// game on its own on Windows, macOS, iOS and Android, where only the player's account on their device reads them;
    /// false on Linux, in a browser and in the editor, where their key is kept in the player's folder. A browser's page keeps
    /// it encrypted with a key of its own whose bytes no script can read, though a script on the page could still use it.
    /// </summary>
    /// <exception cref="AbyssException">No folder was said, or the platform will not write the key.</exception>
    public bool IsProtected
    {
        get
        {
            uint isProtected;
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_preferences_protected(_world.CheckedHandle, &isProtected));
            return isProtected != 0;
        }
    }

    /// <summary>The player's protected file <paramref name="name"/> as UTF-8 text, decrypted; null where there is none, or it cannot be opened.</summary>
    private string? ReadProtectedText(string name)
    {
        byte* bytes;
        uint length;
        uint found;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_preferences_read_protected(_world.CheckedHandle, name, &bytes, &length, &found));
        return found == 0 ? null : Encoding.UTF8.GetString(bytes, (int)length);
    }

    /// <summary>Writes <paramref name="text"/> as UTF-8 as the player's protected file <paramref name="name"/>, encrypted, whole or not at all.</summary>
    private void WriteProtectedText(string name, string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        fixed (byte* pointer = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_preferences_write_protected(_world.CheckedHandle, name, pointer, (uint)bytes.Length));
        }
    }

    /// <summary>A class's file as UTF-8 text: protected or not, as it says.</summary>
    private string? ReadFile<T>()
        where T : IPreferences => T.PreferencesProtected ? ReadProtectedText(FileOf<T>()) : ReadText(FileOf<T>());

    /// <summary>Writes a class's file, protected or not, as <paramref name="isProtected"/> says.</summary>
    private void WriteFile(string file, string text, bool isProtected)
    {
        if (isProtected)
        {
            WriteProtectedText(file, text);
        }
        else
        {
            WriteText(file, text);
        }
    }

    /// <summary>
    /// The player's <typeparamref name="T"/> as last saved, what the class starts with where it has
    /// never been, or a file that cannot be read says so in the log.
    /// </summary>
    /// <exception cref="AbyssException">No folder was said, or the platform will not read it.</exception>
    public T Load<T>()
        where T : class, IPreferences, new()
    {
        var loaded = new T();
        string name = FileOf<T>();
        if (ReadFile<T>() is not { } text)
        {
            return loaded;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new JsonException("it is not an object");
            }

            loaded.ReadPreferences(document.RootElement);
        }
        catch (JsonException unread)
        {
            Log.Write(LogSeverity.Warning, Source, $"{name} could not be read, so the game has what {typeof(T).Name} starts with: {unread.Message}");
        }

        return loaded;
    }

    /// <summary>Keeps <paramref name="preferences"/> as the player's <typeparamref name="T"/>, whole or not at all.</summary>
    /// <exception cref="AbyssException">No folder was said, or the platform will not write it.</exception>
    public void Save<T>(T preferences)
        where T : class, IPreferences
    {
        ArgumentNullException.ThrowIfNull(preferences);
        WriteFile(FileOf<T>(), ToJson(preferences), T.PreferencesProtected);
    }

    /// <summary>Forgets the player's <typeparamref name="T"/>, so the next <see cref="Load{T}"/> has what the class starts with.</summary>
    /// <returns>Whether there was one saved.</returns>
    public bool Forget<T>()
        where T : class, IPreferences => Delete(FileOf<T>());

    /// <summary>
    /// The one <typeparamref name="T"/> the game shares as it plays, read from the player's file the
    /// first time it is asked for: what every element bound to it is bound to. It is saved where it
    /// says otherwise than its file - as an element bound to it is let go of (a slider let go, a
    /// toggle turned, a name typed), by <see cref="SaveUsed"/>, and as the game stops - and let go of
    /// then, so the next game reads it afresh.
    /// </summary>
    /// <code>
    /// AudioSettings audio = World.Preferences.Use&lt;AudioSettings&gt;();
    /// Volume.Bind(() =&gt; audio.Volume, value =&gt; audio.Volume = value);
    /// </code>
    /// <exception cref="AbyssException">As <see cref="Load{T}"/>.</exception>
    public T Use<T>()
        where T : class, IPreferences, new()
    {
        if (_used.TryGetValue(typeof(T), out Used? held))
        {
            return (T)held.Value;
        }

        T loaded = Load<T>();
        _used[typeof(T)] = new Used(loaded, FileOf<T>(), T.PreferencesProtected, ToJson(loaded));
        return loaded;
    }

    /// <summary>Saves each of what <see cref="Use{T}"/> gave that says otherwise than its file now: how many it saved.</summary>
    /// <exception cref="AbyssException">As <see cref="Save{T}"/>.</exception>
    public int SaveUsed()
    {
        int saved = 0;
        foreach (Used used in _used.Values)
        {
            string now = ToJson(used.Value);
            if (string.Equals(now, used.Saved, StringComparison.Ordinal))
            {
                continue;
            }

            WriteFile(used.File, now, used.Protected);
            used.Saved = now;
            saved++;
        }

        return saved;
    }

    /// <summary>Saves what <see cref="Use{T}"/> gave where it changed, and lets go of it: the game stopped, its classes with it.</summary>
    internal void LetGo()
    {
        try
        {
            SaveUsed();
        }
        catch (AbyssException refused)
        {
            Log.Write(LogSeverity.Warning, Source, $"the player's settings could not be saved as the game stopped: {refused.Message}");
        }

        _used.Clear();
    }

    /// <summary>What <see cref="Use{T}"/> gave, by its class.</summary>
    private readonly Dictionary<Type, Used> _used = [];

    /// <summary>A setting <see cref="Use{T}"/> gave: the one copy, its file, whether it is protected, and what was last read from or written to it.</summary>
    private sealed class Used(IPreferences value, string file, bool isProtected, string saved)
    {
        public IPreferences Value { get; } = value;

        public string File { get; } = file;

        public bool Protected { get; } = isProtected;

        public string Saved { get; set; } = saved;
    }

    /// <summary>What <paramref name="preferences"/> is kept as.</summary>
    public static string ToJson(IPreferencesData preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        return JsonFiles.FileText(writer =>
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssPreferences", CurrentVersion);
            preferences.WritePreferences(writer);
            writer.WriteEndObject();
        }, JsonFiles.Options);
    }

    private static string FileOf<T>()
        where T : IPreferences => T.PreferencesName + (T.PreferencesProtected ? ProtectedExtension : ".json");

    /// <summary>Refuses a name the engine would be given cut short: one with a null character in it, where its text ends.</summary>
    private static void Check(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("A player's file's name cannot have a null character in it.", nameof(name));
        }
    }
}

/// <summary>
/// How a member of a class marked <see cref="PreferencesAttribute"/> is written and read: what the
/// source generator's code calls. Not for a game's own code.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class PreferencesFields
{
#pragma warning disable CS1591 // One of each, by what it writes and reads.
    public static void WriteValue(Utf8JsonWriter writer, bool value) => writer.WriteBooleanValue(value);
    public static void WriteValue(Utf8JsonWriter writer, sbyte value) => writer.WriteNumberValue(value);
    public static void WriteValue(Utf8JsonWriter writer, byte value) => writer.WriteNumberValue(value);
    public static void WriteValue(Utf8JsonWriter writer, short value) => writer.WriteNumberValue(value);
    public static void WriteValue(Utf8JsonWriter writer, ushort value) => writer.WriteNumberValue(value);
    public static void WriteValue(Utf8JsonWriter writer, int value) => writer.WriteNumberValue(value);
    public static void WriteValue(Utf8JsonWriter writer, uint value) => writer.WriteNumberValue(value);
    public static void WriteValue(Utf8JsonWriter writer, long value) => writer.WriteNumberValue(value);
    public static void WriteValue(Utf8JsonWriter writer, ulong value) => writer.WriteNumberValue(value);

    public static void WriteValue(Utf8JsonWriter writer, float value)
    {
        if (float.IsFinite(value))
        {
            writer.WriteNumberValue(value);
        }
        else
        {
            writer.WriteNullValue();
        }
    }

    public static void WriteValue(Utf8JsonWriter writer, double value)
    {
        if (double.IsFinite(value))
        {
            writer.WriteNumberValue(value);
        }
        else
        {
            writer.WriteNullValue();
        }
    }

    public static void WriteValue(Utf8JsonWriter writer, string? value)
    {
        if (value is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WriteStringValue(value);
        }
    }

    public static void WriteValue(Utf8JsonWriter writer, Vector2 value) => Numbers(writer, [value.X, value.Y]);
    public static void WriteValue(Utf8JsonWriter writer, Vector3 value) => Numbers(writer, [value.X, value.Y, value.Z]);
    public static void WriteValue(Utf8JsonWriter writer, Vector4 value) => Numbers(writer, [value.X, value.Y, value.Z, value.W]);
    public static void WriteValue(Utf8JsonWriter writer, Quaternion value) => Numbers(writer, [value.X, value.Y, value.Z, value.W]);
    public static void WriteValue(Utf8JsonWriter writer, Color value) => Numbers(writer, [value.R, value.G, value.B, value.A]);

    /// <summary>
    /// An enum as the name of its member, or of each member of a flags enum, <c>"Bold, Italic"</c>, which a
    /// renumbering leaves as it is; a value no name covers as its number, which .NET would write as digits.
    /// </summary>
    public static void WriteEnum<T>(Utf8JsonWriter writer, T value)
        where T : struct, Enum
    {
        string named = value.ToString();
        if (!IsNumber(named))
        {
            writer.WriteStringValue(named);
        }
        else if (Type.GetTypeCode(typeof(T)) == TypeCode.UInt64)
        {
            writer.WriteNumberValue(Convert.ToUInt64(value, System.Globalization.CultureInfo.InvariantCulture));
        }
        else
        {
            writer.WriteNumberValue(Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    public static void WriteNested(Utf8JsonWriter writer, IPreferencesData? value)
    {
        if (value is null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStartObject();
        value.WritePreferences(writer);
        writer.WriteEndObject();
    }

    /// <summary>A class's members as its file keeps them, an object of JSON: what a settings class's description says a new one is.</summary>
    public static string Written(IPreferencesData value)
    {
        ArgumentNullException.ThrowIfNull(value);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            value.WritePreferences(writer);
            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>The member called <paramref name="name"/>, or the first of its former names there is.</summary>
    public static bool Find(JsonElement element, string name, out JsonElement found, params string[] former)
    {
        if (element.TryGetProperty(name, out found))
        {
            return true;
        }

        foreach (string old in former)
        {
            if (element.TryGetProperty(old, out found))
            {
                return true;
            }
        }

        return false;
    }

    public static bool TryRead(JsonElement element, out bool value)
    {
        value = element.ValueKind == JsonValueKind.True;
        return element.ValueKind is JsonValueKind.True or JsonValueKind.False;
    }

    public static bool TryRead(JsonElement element, out sbyte value)
    {
        value = default;
        return element.ValueKind == JsonValueKind.Number && element.TryGetSByte(out value);
    }

    public static bool TryRead(JsonElement element, out byte value)
    {
        value = default;
        return element.ValueKind == JsonValueKind.Number && element.TryGetByte(out value);
    }

    public static bool TryRead(JsonElement element, out short value)
    {
        value = default;
        return element.ValueKind == JsonValueKind.Number && element.TryGetInt16(out value);
    }

    public static bool TryRead(JsonElement element, out ushort value)
    {
        value = default;
        return element.ValueKind == JsonValueKind.Number && element.TryGetUInt16(out value);
    }

    public static bool TryRead(JsonElement element, out int value)
    {
        value = default;
        return element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out value);
    }

    public static bool TryRead(JsonElement element, out uint value)
    {
        value = default;
        return element.ValueKind == JsonValueKind.Number && element.TryGetUInt32(out value);
    }

    public static bool TryRead(JsonElement element, out long value)
    {
        value = default;
        return element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out value);
    }

    public static bool TryRead(JsonElement element, out ulong value)
    {
        value = default;
        return element.ValueKind == JsonValueKind.Number && element.TryGetUInt64(out value);
    }

    public static bool TryRead(JsonElement element, out float value)
    {
        value = default;
        return element.ValueKind == JsonValueKind.Number && element.TryGetSingle(out value);
    }

    public static bool TryRead(JsonElement element, out double value)
    {
        value = default;
        return element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out value);
    }

    public static bool TryRead(JsonElement element, out string? value)
    {
        value = element.ValueKind == JsonValueKind.String ? element.GetString() : null;
        return element.ValueKind is JsonValueKind.String or JsonValueKind.Null;
    }

    public static bool TryRead(JsonElement element, out Vector2 value)
    {
        bool read = TryNumbers(element, 2, out float[] numbers);
        value = read ? new Vector2(numbers[0], numbers[1]) : default;
        return read;
    }

    public static bool TryRead(JsonElement element, out Vector3 value)
    {
        bool read = TryNumbers(element, 3, out float[] numbers);
        value = read ? new Vector3(numbers[0], numbers[1], numbers[2]) : default;
        return read;
    }

    public static bool TryRead(JsonElement element, out Vector4 value)
    {
        bool read = TryNumbers(element, 4, out float[] numbers);
        value = read ? new Vector4(numbers[0], numbers[1], numbers[2], numbers[3]) : default;
        return read;
    }

    public static bool TryRead(JsonElement element, out Color value)
    {
        bool read = TryNumbers(element, 4, out float[] numbers);
        value = read ? new Color(numbers[0], numbers[1], numbers[2], numbers[3]) : default;
        return read;
    }

    public static bool TryRead(JsonElement element, out Quaternion value)
    {
        bool read = TryNumbers(element, 4, out float[] numbers);
        value = read ? new Quaternion(numbers[0], numbers[1], numbers[2], numbers[3]) : default;
        return read;
    }

    /// <summary>
    /// An enum read as its member's name now, <paramref name="renamed"/>'s for one it had, or for a flags enum
    /// several between commas; or as the number it is, which a value no name covers is written as.
    /// </summary>
    /// <param name="element">What the file holds.</param>
    /// <param name="value">The value read; its default for none.</param>
    /// <param name="renamed">The names the enum's members had, each old name, a colon and the name now, between commas; null for none.</param>
    public static bool TryReadEnum<T>(JsonElement element, out T value, string? renamed = null)
        where T : struct, Enum
    {
        value = default;
        if (element.ValueKind == JsonValueKind.Number)
        {
            if (element.TryGetInt64(out long number))
            {
                value = (T)Enum.ToObject(typeof(T), number);
                return true;
            }

            if (element.TryGetUInt64(out ulong large))
            {
                value = (T)Enum.ToObject(typeof(T), large);
                return true;
            }

            return false;
        }

        // Names only: Enum.TryParse takes digits as well, which a file writes as a number.
        if (element.ValueKind != JsonValueKind.String || element.GetString() is not { Length: > 0 } said || IsNumber(said.TrimStart()))
        {
            return false;
        }

        // Enum.TryParse joins names between commas whatever the enum, and two members of a plain one can make a third.
        if (said.Contains(',', StringComparison.Ordinal) && !typeof(T).IsDefined(typeof(FlagsAttribute), inherit: false))
        {
            return false;
        }

        // A name still in use wins over one a member had.
        if (renamed is not null)
        {
            string[] names = Enum.GetNames<T>();
            said = string.Join(", ", said.Split(',').Select(static part => part.Trim()).Select(part => names.Contains(part, StringComparer.Ordinal) ? part : NowCalled(part, renamed)));
        }

        // A value names only what it is: a combination of a plain enum's members is not one of them.
        return Enum.TryParse(said, ignoreCase: false, out value) && !IsNumber(value.ToString());
    }

    /// <summary>What a member once called <paramref name="name"/> is called now, by <see cref="TryReadEnum{T}"/>'s pairs; the name itself for one never renamed.</summary>
    private static string NowCalled(string name, string renamed)
    {
        foreach (string pair in renamed.Split(','))
        {
            int colon = pair.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0 && pair.AsSpan(0, colon).SequenceEqual(name))
            {
                return pair[(colon + 1)..];
            }
        }

        return name;
    }

    /// <summary>Whether an enum's text is a number, as .NET writes a value no name covers, or reads one.</summary>
    private static bool IsNumber(string text) => text.Length > 0 && (char.IsAsciiDigit(text[0]) || text[0] is '-' or '+');

    /// <summary>A class kept inside another's, read into <paramref name="into"/>, made where it is null; null where the file says null.</summary>
    public static bool TryReadNested<T>(JsonElement element, T? into, out T? value)
        where T : class, IPreferencesData, new()
    {
        value = into;
        if (element.ValueKind == JsonValueKind.Null)
        {
            value = null;
            return true;
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        value ??= new T();
        value.ReadPreferences(element);
        return true;
    }
#pragma warning restore CS1591

    private static void Numbers(Utf8JsonWriter writer, ReadOnlySpan<float> numbers)
    {
        writer.WriteStartArray();
        foreach (float number in numbers)
        {
            WriteValue(writer, number);
        }

        writer.WriteEndArray();
    }

    private static bool TryNumbers(JsonElement element, int count, out float[] numbers)
    {
        numbers = new float[count];
        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() != count)
        {
            return false;
        }

        int at = 0;
        foreach (JsonElement item in element.EnumerateArray())
        {
            if (!TryRead(item, out numbers[at++]))
            {
                return false;
            }
        }

        return true;
    }
}

public sealed partial class World
{
    private Preferences? _preferences;

    /// <summary>The player's own data: typed settings and files, in a folder of theirs; see <see cref="Abyss.Core.Preferences"/>.</summary>
    public Preferences Preferences => _preferences ??= new Preferences(this);
}
