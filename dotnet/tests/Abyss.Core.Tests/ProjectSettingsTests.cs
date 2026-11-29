using System.Numerics;
using System.Text;
using Abyss.Tooling;

namespace Abyss.Core.Tests;

/// <summary>Settings a test's code declares, as a game's or a package's would.</summary>
[ProjectSettings("Test Physics")]
public partial struct TestPhysics
{
    public Vector2 Gravity = new(0f, -9.81f);

    [Range(1, 32)]
    [Tooltip("Steps a frame.")]
    public int Iterations = 4;

    [FormerlySerializedAs("Bounce")]
    public float Restitution = 0.5f;

    public LayerMask Ground = LayerMask.Everything;

    public LayerMatrix Collisions = LayerMatrix.All;
}

/// <summary>Other settings, kept in a file of their own choosing.</summary>
[ProjectSettings("Test Audio Extras", File = "extras")]
public partial struct TestExtras
{
    public float Volume = 1f;
}

/// <summary>
/// A project's settings declared in code: registered as a resource that starts as its initializers
/// say, described as a component nothing carries; made what its file says, which tolerates fields
/// added, renamed and gone and says what it cannot read; written back field by field; read by a
/// system; given to a game from its folders or its pack; and let go of with the code that declared
/// them. And which layers meet which.
/// </summary>
public sealed class ProjectSettingsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-project-settings-{Guid.NewGuid():N}");

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// Registered, the settings are a resource that starts as their initializers say, described by
    /// their title and the file the title makes, their fields as a component's are, a mask and a
    /// matrix of the layers hinted as such; no entity can carry them, and no clip's curve write them.
    /// The same struct again is the registration it had.
    /// </summary>
    [Fact]
    public void SettingsAreAResourceThatStartsAsTheirInitialisersSay()
    {
        using World world = World.Create();
        ResourceType<TestPhysics> resource = TestPhysics.Register(world);

        SettingsType type = Assert.Single(world.SettingsTypes());
        Assert.Equal(("Test Physics", "test-physics", "settings/test-physics.json"), (type.Title, type.File, type.PathName));
        Assert.Equal(["Gravity.X", "Gravity.Y", "Iterations", "Restitution", "Ground", "Collisions"], type.Fields.Select(field => field.Name));
        Assert.Equal(32, type.Fields.Single(field => field.Name == "Collisions").Count);
        Assert.True(type.Hints.Single(hint => hint.Field == "Ground").LayerMask);
        Assert.True(type.Hints.Single(hint => hint.Field == "Collisions").LayerMatrix);
        Assert.Equal("Steps a frame.", type.Hints.Single(hint => hint.Field == "Iterations").Tooltip);

        ref TestPhysics now = ref world.Settings<TestPhysics>();
        Assert.Equal((new Vector2(0f, -9.81f), 4, 0.5f), (now.Gravity, now.Iterations, now.Restitution));
        Assert.Equal((LayerMask.Everything, LayerMatrix.All), (now.Ground, now.Collisions));
        Assert.Equal(resource.Id, world.Resource<TestPhysics>().Id);
        Assert.Equal(resource.Id, TestPhysics.Register(world).Id);

        Assert.DoesNotContain(world.AddableComponents(), component => component.Name == type.Name);
        Assert.DoesNotContain(world.CurveFields(), field => field.StartsWith(type.Name, StringComparison.Ordinal));

        TestExtras.Register(world);
        Assert.Equal(["Test Audio Extras", "Test Physics"], world.SettingsTypes().Select(each => each.Title));
        Assert.Equal("settings/extras.json", world.SettingsTypes()[0].PathName);
    }

    /// <summary>The engine's own pages and files, and one another's, are not to be had.</summary>
    [Fact]
    public void TheEnginesPagesAndFilesAndAnothersAreNotToBeHad()
    {
        using World world = World.Create();
        TestPhysics.Register(world);
        TestPhysics start = new();

        Assert.Throws<ArgumentException>(() => world.RegisterSettings(TestPhysics.AbyssFields, TestPhysics.AbyssHints, "A.Time", "Clock", "time", start));
        Assert.Throws<ArgumentException>(() => world.RegisterSettings(TestPhysics.AbyssFields, TestPhysics.AbyssHints, "A.Lists", "Lists", "addressables", start));
        Assert.Throws<ArgumentException>(() => world.RegisterSettings(TestPhysics.AbyssFields, TestPhysics.AbyssHints, "A.Time", "Time", "clock", start));
        Assert.Throws<ArgumentException>(() => world.RegisterSettings(TestPhysics.AbyssFields, TestPhysics.AbyssHints, "A.Odd", "Odd", "Odd File", start));
        Assert.Throws<ArgumentException>(() => world.RegisterSettings(TestPhysics.AbyssFields, TestPhysics.AbyssHints, "A.Untitled", " ", "untitled", start));

        TestExtras extras = new();
        Assert.Throws<InvalidOperationException>(() => world.RegisterSettings(TestExtras.AbyssFields, TestExtras.AbyssHints, "A.Extras", "Extras", "test-physics", extras));
        Assert.Throws<InvalidOperationException>(() => world.RegisterSettings(TestExtras.AbyssFields, TestExtras.AbyssHints, "A.Extras", "test PHYSICS", "other", extras));
        Assert.Equal("physics-2d", ProjectSettingsNames.FileOf("Physics 2D!"));
        Assert.Equal("my-game-s-rules", ProjectSettingsNames.FileOf("  My Game's   Rules "));
    }

    /// <summary>
    /// A file makes them what it says: a field it names written over what they start as, one renamed
    /// found by its old name, one they no longer have passed over; a field that is no number, a
    /// version too new, and text that is no JSON each said, and what they start as kept; and written,
    /// every field is, which reads back as it was.
    /// </summary>
    [Fact]
    public void AFileMakesThemWhatItSaysAndWhatItCannotSayIsSaid()
    {
        using World world = World.Create();
        TestPhysics.Register(world);
        SettingsType type = world.SettingsTypes()[0];

        Assert.Empty(world.UseSettings("test-physics", """{"abyssSettings": 1, "fields": {"Gravity.Y": -3, "Bounce": 0.25, "Gone": 7}}"""));
        TestPhysics read = world.Settings<TestPhysics>();
        Assert.Equal((new Vector2(0f, -3f), 4, 0.25f), (read.Gravity, read.Iterations, read.Restitution));

        IReadOnlyList<string> said = world.UseSettings("test-physics", """{"abyssSettings": 1, "fields": {"Iterations": "many", "Gravity.X": 2}}""");
        Assert.Contains("Iterations is not a number", Assert.Single(said), StringComparison.Ordinal);
        Assert.Equal((new Vector2(2f, -9.81f), 4), (world.Settings<TestPhysics>().Gravity, world.Settings<TestPhysics>().Iterations));

        Assert.Contains("version 2", Assert.Single(world.UseSettings("test-physics", """{"abyssSettings": 2, "fields": {}}""")), StringComparison.Ordinal);
        Assert.Contains("is not JSON", Assert.Single(world.UseSettings("test-physics", "{ not json")), StringComparison.Ordinal);
        Assert.Contains("which version", Assert.Single(world.UseSettings("test-physics", """{"fields": {}}""")), StringComparison.Ordinal);
        Assert.Empty(world.UseSettings("test-physics", null));
        Assert.Equal(new TestPhysics().Gravity, world.Settings<TestPhysics>().Gravity);
        Assert.Throws<KeyNotFoundException>(() => world.UseSettings("nobody", null));

        // Written, every field is, and it reads back as it was.
        ref TestPhysics changed = ref world.Settings<TestPhysics>();
        changed.Iterations = 9;
        changed.Collisions.Set(3, 5, meet: false);
        changed.Ground = LayerMask.Of(0, 8);
        string json = ProjectSettingsFile.Write(type, world.SettingsBytes("test-physics"));
        Assert.Contains("\"Collisions\"", json, StringComparison.Ordinal);
        Assert.Contains("\"Restitution\"", json, StringComparison.Ordinal);
        Assert.Equal(world.SettingsBytes("test-physics"), ProjectSettingsFile.Read(type, json).Bytes);

        world.UseSettings("test-physics", null);
        world.UseSettings("test-physics", json);
        TestPhysics back = world.Settings<TestPhysics>();
        Assert.Equal((9, LayerMask.Of(0, 8)), (back.Iterations, back.Ground));
        Assert.False(back.Collisions.Meet(5, 3));
        Assert.True(back.Collisions.Meet(3, 4));
    }

    /// <summary>A system reads them as any resource, and may change them for the run.</summary>
    [Fact]
    public void ASystemReadsAndChangesThem()
    {
        using World world = World.Create();
        ResourceType<TestPhysics> resource = TestPhysics.Register(world);
        world.UseSettings("test-physics", """{"abyssSettings": 1, "fields": {"Iterations": 12}}""");

        int seen = 0;
        using var schedule = new Schedule(world);
        schedule.Add("Read", [], default, [resource.Write()], context =>
        {
            ref TestPhysics settings = ref context.ResourceMut<TestPhysics>(0).Value;
            seen = settings.Iterations;
            settings.Iterations = 20;
        });
        schedule.Run(0.016f);

        Assert.Equal((12, 20), (seen, world.Settings<TestPhysics>().Iterations));
    }

    /// <summary>
    /// A game is given what its files say as it starts, from its folders or the pack it plays from,
    /// and what it starts as for one it has none of; what cannot be read is said in the log.
    /// </summary>
    [Fact]
    public void AGameIsGivenWhatItsFilesSayFromItsFoldersOrItsPack()
    {
        string home = Path.Combine(_root, "game");
        Directory.CreateDirectory(Path.Combine(home, "settings"));
        Directory.CreateDirectory(Path.Combine(home, "assets"));
        File.WriteAllText(Path.Combine(home, "settings", "test-physics.json"), """{"abyssSettings": 1, "fields": {"Iterations": 7}}""");
        File.WriteAllText(Path.Combine(home, "settings", "extras.json"), "not json");

        using (World world = World.Create())
        {
            TestPhysics.Register(world);
            TestExtras.Register(world);
            LogReader reader = LogReader.FromNow();
            Player.UseProjectSettings(world, new PlayerStart(home, null, new BuildSettings(), new PlayerSettings()));
            Assert.Equal(7, world.Settings<TestPhysics>().Iterations);
            Assert.Equal(1f, world.Settings<TestExtras>().Volume);
            List<LogEntry> said = [];
            reader.Read(said);
            Assert.Contains(said, entry => entry.Severity == LogSeverity.Warning && entry.Message.StartsWith("settings/extras.json is not JSON", StringComparison.Ordinal));
        }

        string pack = Path.Combine(_root, "game.abypack");
        using (PackWriter writer = PackWriter.Create(pack, AssetGuid.Parse("00112233445566778899aabbccddeeff")))
        {
            writer.Add(AssetGuid.None, 0, PackEntryKind.Settings, BuildSettings.PathName, Encoding.UTF8.GetBytes(new BuildSettings().ToJson()));
            writer.Add(AssetGuid.None, 9, PackEntryKind.Settings, "settings/test-physics.json", Encoding.UTF8.GetBytes("""{"abyssSettings": 1, "fields": {"Iterations": 3}}"""));
            writer.Finish();
        }

        using (World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(home, "assets")) }))
        {
            TestPhysics.Register(world);
            TestExtras.Register(world);
            world.MountPack(pack);
            Player.UseProjectSettings(world, new PlayerStart(home, pack, new BuildSettings(), new PlayerSettings()));
            Assert.Equal((3, 1f), (world.Settings<TestPhysics>().Iterations, world.Settings<TestExtras>().Volume));
        }
    }

    /// <summary>The code that declared them let go of, they are too, and the code built again registers them afresh.</summary>
    [Fact]
    public void SettingsAreLetGoOfWithTheCodeThatDeclaredThem()
    {
        using World world = World.Create();
        world.Entities(0, [], out int empty);
        TestPhysics.Register(world);
        int version = world.SettingsVersion;

        world.ForgetTypesFrom(typeof(TestPhysics).Assembly);
        Assert.Empty(world.SettingsTypes());
        Assert.NotEqual(version, world.SettingsVersion);
        Assert.Throws<InvalidOperationException>(() => world.Settings<TestPhysics>());

        // Nor is the entity their resource was held on left behind.
        world.Entities(0, [], out int left);
        Assert.Equal(empty, left);

        TestPhysics.Register(world);
        Assert.Equal(4, world.Settings<TestPhysics>().Iterations);
    }

    /// <summary>
    /// The same struct built again - loaded once more, as a rebuilt game's or package's scripts are,
    /// its full name the same - takes the place of the one registered, what it starts as again, even
    /// where the code it replaces was never let go of.
    /// </summary>
    [Fact]
    public void TheSameStructBuiltAgainTakesItsPlace()
    {
        using World world = World.Create();
        TestPhysics.Register(world);
        world.UseSettings("test-physics", """{"abyssSettings": 1, "fields": {"Iterations": 9}}""");

        var context = new System.Runtime.Loader.AssemblyLoadContext("built-again", isCollectible: true);
        try
        {
            using FileStream image = File.OpenRead(typeof(TestPhysics).Assembly.Location);
            System.Reflection.Assembly again = context.LoadFromStream(image);
            Type rebuilt = again.GetType(typeof(TestPhysics).FullName!)!;
            Assert.NotEqual(typeof(TestPhysics), rebuilt);
            rebuilt.GetMethod("Register", [typeof(World), typeof(string)])!.Invoke(null, [world, null]);

            SettingsType type = Assert.Single(world.SettingsTypes(), each => each.File == "test-physics");
            Assert.Equal("Test Physics", type.Title);
            Assert.Equal(4, BitConverter.ToInt32(world.SettingsBytes("test-physics"), type.Fields.Single(field => field.Name == "Iterations").Offset));
            Assert.Throws<InvalidOperationException>(() => world.Settings<TestPhysics>());
        }
        finally
        {
            context.Unload();
        }
    }

    /// <summary>Which layers meet which: every one or none to begin with, set both ways, read as the mask of what one meets.</summary>
    [Fact]
    public void ALayerMatrixSaysWhichLayersMeetBothWays()
    {
        LayerMatrix matrix = LayerMatrix.All;
        Assert.True(matrix.Meet(0, 31) && matrix.Meet(31, 31));
        Assert.False(LayerMatrix.None.Meet(4, 4));
        Assert.Equal(default, LayerMatrix.None);

        matrix.Set(8, 9, meet: false);
        Assert.False(matrix.Meet(8, 9) || matrix.Meet(9, 8));
        Assert.Equal(LayerMask.Everything.Without(9), matrix.MetBy(8));
        Assert.NotEqual(LayerMatrix.All, matrix);
        matrix.Set(9, 8, meet: true);
        Assert.Equal(LayerMatrix.All, matrix);
        Assert.Equal(LayerMatrix.All.GetHashCode(), matrix.GetHashCode());
        Assert.Throws<ArgumentOutOfRangeException>(() => matrix.Meet(32, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => matrix.Set(0, -1, meet: true));
    }
}
