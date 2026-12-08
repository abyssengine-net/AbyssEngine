using System.Text;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>Kept for the tests: a player's settings, as a game would declare them.</summary>
[Preferences("graphics")]
public sealed partial class TestGraphics
{
    public float Brightness = 1f;

    [FormerlySerializedAs("Full")]
    public bool Fullscreen = true;

    public TestQuality Quality = TestQuality.Medium;

    public List<string> Recent = [];
}

/// <summary>Kept for the tests in a folder of the player's folder.</summary>
[Preferences("saves/slot")]
public sealed partial class TestSlot
{
    public int Level;
}

/// <summary>Kept for the tests: a player's private settings, kept protected.</summary>
[Preferences("auth", Protected = true)]
public sealed partial class TestAuth
{
    public string Token { get; set; } = string.Empty;

    public string Username { get; set; } = string.Empty;
}

public enum TestQuality
{
    Low,
    Medium,
    High,
}

/// <summary>
/// A player's own data in a folder of theirs: files written whole and read back, and a game's typed
/// settings saved and loaded with no key typed anywhere.
/// </summary>
public sealed class PreferencesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-preferences-{Guid.NewGuid():N}");
    private readonly World _world = World.Create();

    public void Dispose()
    {
        _world.Dispose();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // Nothing was written.
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// A file is written into the player's folder, the folders it is in made, and read back as it
    /// was; deleted, it is gone; one never written is none; and with no folder said, or a name that
    /// is no file under it, nothing is read or written.
    /// </summary>
    [Fact]
    public void APlayersFilesAreKeptInTheirFolder()
    {
        Preferences preferences = _world.Preferences;
        Assert.Null(preferences.Folder);
        Assert.Throws<AbyssException>(() => preferences.Read("a.txt"));
        Assert.Throws<AbyssException>(() => preferences.Write("a.txt", [1]));

        preferences.UseFolder(_root);
        Assert.Equal(Path.GetFullPath(_root), Path.GetFullPath(preferences.Folder!));
        Assert.Same(preferences, _world.Preferences);

        Assert.Null(preferences.Read("a.txt"));
        preferences.Write("a.txt", [1, 2, 3]);
        Assert.Equal([1, 2, 3], preferences.Read("a.txt")!);
        preferences.Write("a.txt", []);
        Assert.Equal([], preferences.Read("a.txt")!);

        preferences.WriteText("saves/one/notes.txt", "Привет, мир");
        Assert.Equal("Привет, мир", File.ReadAllText(Path.Combine(_root, "saves", "one", "notes.txt"), Encoding.UTF8));
        Assert.Equal("Привет, мир", preferences.ReadText("saves/one/notes.txt"));
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, "saves", "one"), "*.writing"));

        Assert.True(preferences.Delete("a.txt"));
        Assert.False(preferences.Delete("a.txt"));
        Assert.Null(preferences.Read("a.txt"));

        foreach (string refused in new[] { "", "../out.txt", "a/../b", "/abs", "a//b", "c:x", "a." })
        {
            AbyssException said = Assert.Throws<AbyssException>(() => preferences.Write(refused, [1]));
            Assert.Contains("no player file", said.Message, StringComparison.Ordinal);
        }

        // Cut short where its text ends, it would be another file's name.
        Assert.Throws<ArgumentException>(() => preferences.Write("a\0b", [1]));
        Assert.Throws<ArgumentException>(() => preferences.Read("a\0b"));
        Assert.False(File.Exists(Path.Combine(_root, "a")));

        preferences.UseFolder(null);
        Assert.Null(preferences.Folder);
    }

    /// <summary>A game's folder is where its platform keeps a game's data, by its company and its name.</summary>
    [Fact]
    public void AGamesFolderIsWhereItsPlatformKeepsIt()
    {
        _world.Preferences.UseGame("Abyss Tests", "Prefs: Test");
        string folder = _world.Preferences.Folder!;
        Assert.EndsWith(Path.Combine("Abyss Tests", "Prefs_ Test"), folder, StringComparison.Ordinal);
        if (OperatingSystem.IsWindows())
        {
            Assert.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), folder, StringComparison.OrdinalIgnoreCase);
        }

        _world.Preferences.UseGame("", "");
        Assert.EndsWith("Game", _world.Preferences.Folder!, StringComparison.Ordinal);
    }

    /// <summary>
    /// A game's settings load as the class starts them where nothing was saved; saved, they are a file
    /// of the class's name, read back as they were; forgotten, they are as the class starts them
    /// again; and a name may put them in a folder.
    /// </summary>
    [Fact]
    public void TypedSettingsAreSavedAndLoaded()
    {
        Preferences preferences = _world.Preferences;
        preferences.UseFolder(_root);

        TestGraphics graphics = preferences.Load<TestGraphics>();
        Assert.Equal((1f, true, TestQuality.Medium), (graphics.Brightness, graphics.Fullscreen, graphics.Quality));

        graphics.Brightness = 0.5f;
        graphics.Fullscreen = false;
        graphics.Quality = TestQuality.High;
        graphics.Recent.Add("forest");
        preferences.Save(graphics);
        string file = Path.Combine(_root, "graphics.json");
        Assert.Contains("\"abyssPreferences\": 1", File.ReadAllText(file), StringComparison.Ordinal);
        Assert.Contains("\"Quality\": \"High\"", File.ReadAllText(file), StringComparison.Ordinal);

        TestGraphics loaded = preferences.Load<TestGraphics>();
        Assert.NotSame(graphics, loaded);
        Assert.Equal((0.5f, false, TestQuality.High), (loaded.Brightness, loaded.Fullscreen, loaded.Quality));
        Assert.Equal(["forest"], loaded.Recent);

        preferences.Save(new TestSlot { Level = 4 });
        Assert.True(File.Exists(Path.Combine(_root, "saves", "slot.json")));
        Assert.Equal(4, preferences.Load<TestSlot>().Level);

        Assert.True(preferences.Forget<TestGraphics>());
        Assert.False(preferences.Forget<TestGraphics>());
        Assert.Equal(1f, preferences.Load<TestGraphics>().Brightness);
    }

    /// <summary>
    /// A protected class is kept as <c>name.protected</c>, encrypted, nothing of it in the clear, its key beside it in
    /// a folder the editor says; read back by another world given the same folder; shared, saved and forgotten as any
    /// other; and the folder says it is not protected by the platform.
    /// </summary>
    [Fact]
    public void ProtectedSettingsAreKeptEncrypted()
    {
        Preferences preferences = _world.Preferences;
        preferences.UseFolder(_root);
        Assert.Equal(string.Empty, preferences.Load<TestAuth>().Token);

        preferences.Save(new TestAuth { Token = "session-4f2a9c", Username = "nova" });
        string file = Path.Combine(_root, "auth" + Preferences.ProtectedExtension);
        Assert.True(File.Exists(file));
        Assert.False(File.Exists(Path.Combine(_root, "auth.json")));
        Assert.True(File.Exists(Path.Combine(_root, Preferences.ProtectedKeyName)));
        string onDisk = Encoding.Latin1.GetString(File.ReadAllBytes(file));
        Assert.DoesNotContain("session-4f2a9c", onDisk, StringComparison.Ordinal);
        Assert.DoesNotContain("nova", onDisk, StringComparison.Ordinal);
        Assert.False(preferences.IsProtected);

        using (World another = World.Create())
        {
            another.Preferences.UseFolder(_root);
            TestAuth read = another.Preferences.Load<TestAuth>();
            Assert.Equal(("session-4f2a9c", "nova"), (read.Token, read.Username));
        }

        TestAuth shared = preferences.Use<TestAuth>();
        shared.Token = "session-renewed";
        Assert.Equal(1, preferences.SaveUsed());
        Assert.DoesNotContain("session-renewed", Encoding.Latin1.GetString(File.ReadAllBytes(file)), StringComparison.Ordinal);
        Assert.Equal("session-renewed", preferences.Load<TestAuth>().Token);

        Assert.True(preferences.Forget<TestAuth>());
        Assert.False(File.Exists(file));
        Assert.Equal(string.Empty, preferences.Load<TestAuth>().Token);
    }

    /// <summary>
    /// A game's protected class on its own platform: kept safe by Windows (DPAPI), its key nowhere in the clear; on a
    /// Linux, kept in the player's folder and said to be. Not on a Mac, where it would be the machine's own Keychain.
    /// </summary>
    [Fact]
    public void AGamesProtectedSettingsAreKeptAsSafelyAsItsPlatformKeepsThem()
    {
        if (OperatingSystem.IsMacOS())
        {
            return;
        }

        Preferences preferences = _world.Preferences;
        preferences.UseGame("Abyss Tests", $"Protected {Guid.NewGuid():N}");
        string folder = preferences.Folder!;
        try
        {
            preferences.Save(new TestAuth { Token = "session-on-its-own" });
            Assert.Equal(OperatingSystem.IsWindows(), preferences.IsProtected);
            Assert.Equal("session-on-its-own", preferences.Load<TestAuth>().Token);
            byte[] key = File.ReadAllBytes(Path.Combine(folder, Preferences.ProtectedKeyName));
            Assert.Equal(OperatingSystem.IsWindows() ? 1 : 0, key[0]);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// A disposed world saves the settings it gave out that were changed; one never disposed and collected
    /// saves nothing, as its finalizer only releases native memory.
    /// </summary>
    [Fact]
    public void OnlyADisposedWorldSavesTheSettingsItGaveOut()
    {
        Changed(dispose: false);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        Assert.False(File.Exists(Path.Combine(_root, "graphics.json")), "nothing saved by the finalizer");

        Changed(dispose: true);
        Assert.Contains("\"Brightness\": 0.25", File.ReadAllText(Path.Combine(_root, "graphics.json")), StringComparison.Ordinal);
    }

    /// <summary>A world whose settings were changed through <see cref="Preferences.Use{T}"/>, disposed or dropped.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private void Changed(bool dispose)
    {
        World world = World.Create();
        world.Preferences.UseFolder(_root);
        world.Preferences.Use<TestGraphics>().Brightness = 0.25f;
        if (dispose)
        {
            world.Dispose();
        }
    }

    /// <summary>
    /// A file written before the class changed reads a member by its old name; one that is not JSON,
    /// or not an object, gives what the class starts with, and the log says why.
    /// </summary>
    [Fact]
    public void AFileThatCannotBeReadGivesWhatTheClassStartsWith()
    {
        Preferences preferences = _world.Preferences;
        preferences.UseFolder(_root);

        preferences.WriteText("graphics.json", "{ \"abyssPreferences\": 1, \"Full\": false, \"Brightness\": \"bright\" }");
        TestGraphics old = preferences.Load<TestGraphics>();
        Assert.False(old.Fullscreen);
        Assert.Equal(1f, old.Brightness);

        foreach (string broken in new[] { "{ \"Brightness\": 0.5", "[0.5]" })
        {
            preferences.WriteText("graphics.json", broken);
            LogReader reader = LogReader.FromNow();
            TestGraphics read = preferences.Load<TestGraphics>();
            Assert.Equal((1f, true), (read.Brightness, read.Fullscreen));

            List<LogEntry> said = [];
            reader.Read(said);
            Assert.Contains(said, entry => entry.Severity == LogSeverity.Warning
                && entry.Message.StartsWith("graphics.json could not be read, so the game has what TestGraphics starts with", StringComparison.Ordinal));
        }
    }
}
