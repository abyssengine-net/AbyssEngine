using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A project opened is stamped with the engine that opened it, <c>settings/project.json</c>: one
/// never stamped at once, one stamped by this engine left as it is, and one stamped by another asked
/// about first - Open, which stamps it, or Quit, which leaves it - or, from a script, only said.
/// </summary>
public sealed class VersionQuestionTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-version-question-{Guid.NewGuid():N}", "Orbiting");
    private readonly List<World> _worlds = [];

    public VersionQuestionTests()
    {
        Directory.CreateDirectory(Assets);
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
    }

    private string Assets => Path.Combine(_game, "assets");

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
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

    private EditorViewModel Editor(bool game = true)
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world));
        if (game)
        {
            editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        }

        return editor;
    }

    private string Stamped => ProjectStamp.Read(_game)?.Engine ?? "none";

    /// <summary>A project never stamped is stamped without a question; one stamped by this engine is left as it is.</summary>
    [Fact]
    public void AProjectNeverStampedIsStampedAtOnce()
    {
        EditorViewModel editor = Editor();
        int quit = 0;

        Assert.False(editor.Questions.Stamp(ask: true, () => quit++));
        Assert.Null(editor.Questions.VersionQuestion);
        Assert.Equal(EngineVersion.Current, Stamped);

        DateTime written = File.GetLastWriteTimeUtc(ProjectStamp.FileIn(_game));
        Assert.False(editor.Questions.Stamp(ask: true, () => quit++));
        Assert.Equal(written, File.GetLastWriteTimeUtc(ProjectStamp.FileIn(_game)));
        Assert.Equal(0, quit);
    }

    /// <summary>
    /// A game is given an identity as it is stamped, which it keeps from then on: one stamped by this
    /// engine with none is given one, and one an older engine stamped keeps its own as it is opened.
    /// </summary>
    [Fact]
    public void AGameIsGivenAnIdentityItKeeps()
    {
        EditorViewModel editor = Editor();
        editor.Questions.Stamp(ask: true, () => { });
        AssetGuid given = ProjectStamp.Read(_game)!.Game;
        Assert.True(given.Known);
        editor.Questions.Stamp(ask: true, () => { });
        Assert.Equal(given, ProjectStamp.Read(_game)!.Game);

        ProjectStamp.Now.Write(_game);
        Editor().Questions.Stamp(ask: true, () => { });
        AssetGuid again = ProjectStamp.Read(_game)!.Game;
        Assert.True(again.Known);
        Assert.NotEqual(given, again);

        new ProjectStamp("0.0.1") { Game = given }.Write(_game);
        EditorViewModel older = Editor();
        Assert.True(older.Questions.Stamp(ask: true, () => { }));
        older.Questions.VersionQuestion!.Answer(true);
        Assert.Equal(new ProjectStamp(EngineVersion.Current) { Game = given }, ProjectStamp.Read(_game));
    }

    /// <summary>
    /// A project last opened with an older engine is asked about, saying both versions; Quit quits
    /// and leaves its stamp, and Open stamps it with this engine's.
    /// </summary>
    [Fact]
    public void AnOlderProjectIsAskedAboutFirst()
    {
        new ProjectStamp("0.0.1").Write(_game);
        EditorViewModel editor = Editor();
        int quit = 0;

        Assert.True(editor.Questions.Stamp(ask: true, () => quit++));
        VersionQuestion question = Assert.IsType<VersionQuestion>(editor.Questions.VersionQuestion);
        Assert.Equal((ProjectAge.Older, "0.0.1", EngineVersion.Current, "Orbiting"), (question.Age, question.Made, question.Engine, question.Project));
        Assert.Equal("Orbiting was last opened with AbyssEngine 0.0.1, and this editor is " + EngineVersion.Current + ".", question.Question);
        Assert.Contains("0.0.1 may not read them", question.Detail, StringComparison.Ordinal);
        Assert.Equal(("Open", "Opening a Project Made with an Older Engine"), (question.Open, question.Title));

        // Asked again while it is up, nothing more is asked.
        Assert.False(editor.Questions.Stamp(ask: true, () => quit++));
        Assert.Same(question, editor.Questions.VersionQuestion);

        question.Answer(false);
        Assert.Equal(1, quit);
        Assert.Null(editor.Questions.VersionQuestion);
        Assert.Equal("0.0.1", Stamped);

        // Answered once: a second answer does nothing.
        question.Answer(true);
        Assert.Equal("0.0.1", Stamped);

        Assert.True(editor.Questions.Stamp(ask: true, () => quit++));
        editor.Questions.VersionQuestion!.Answer(true);
        Assert.Equal((1, EngineVersion.Current), (quit, Stamped));
        Assert.Null(editor.Questions.VersionQuestion);
    }

    /// <summary>
    /// A project naming the engine's SDK at its engine's version is told, as it is asked about, that
    /// its project file moves to this engine's; Quit leaves it, Open moves it, and from a script it
    /// is moved as it is stamped. One naming none, built from the engine's repository, is told nothing of it.
    /// </summary>
    [Fact]
    public void AProjectNamingTheSdkIsMovedToThisEnginesAsItIsOpened()
    {
        string project = Path.Combine(_game, "Orbiting.csproj");
        File.WriteAllText(project, "<Project Sdk=\"AbyssEngine.Sdk/0.0.1\">\n</Project>\n");
        new ProjectStamp("0.0.1").Write(_game);
        EditorViewModel editor = Editor();

        Assert.True(editor.Questions.Stamp(ask: true, () => { }));
        VersionQuestion question = editor.Questions.VersionQuestion!;
        Assert.Equal("0.0.1", question.Sdk);
        Assert.EndsWith($" Its project names AbyssEngine.Sdk/0.0.1, which becomes AbyssEngine.Sdk/{EngineVersion.Current}.", question.Detail, StringComparison.Ordinal);

        question.Answer(false);
        Assert.Equal("<Project Sdk=\"AbyssEngine.Sdk/0.0.1\">\n</Project>\n", File.ReadAllText(project));

        Assert.True(editor.Questions.Stamp(ask: true, () => { }));
        editor.Questions.VersionQuestion!.Answer(true);
        Assert.Equal($"<Project Sdk=\"AbyssEngine.Sdk/{EngineVersion.Current}\">\n</Project>\n", File.ReadAllText(project));

        File.WriteAllText(project, "<Project Sdk=\"AbyssEngine.Sdk/0.0.1\">\n</Project>\n");
        new ProjectStamp("0.0.1").Write(_game);
        Assert.False(editor.Questions.Stamp(ask: false, () => { }));
        Assert.Equal(EngineVersion.Current, GameSdk.VersionIn(_game));

        // One naming this engine's SDK already, stamped by another, has nothing of it to be told.
        new ProjectStamp("0.0.1").Write(_game);
        Assert.True(editor.Questions.Stamp(ask: true, () => { }));
        Assert.Equal(EngineVersion.Current, editor.Questions.VersionQuestion!.Sdk);
        Assert.DoesNotContain("AbyssEngine.Sdk", editor.Questions.VersionQuestion.Detail, StringComparison.Ordinal);
        editor.Questions.VersionQuestion.Answer(true);

        File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\">\n</Project>\n");
        new ProjectStamp("0.0.1").Write(_game);
        Assert.True(editor.Questions.Stamp(ask: true, () => { }));
        Assert.Null(editor.Questions.VersionQuestion!.Sdk);
        Assert.DoesNotContain("AbyssEngine.Sdk", editor.Questions.VersionQuestion.Detail, StringComparison.Ordinal);
    }

    /// <summary>A project last opened with a newer engine is asked about too, warning of what may be lost, its answer Open Anyway.</summary>
    [Fact]
    public void ANewerProjectIsOpenedAnyway()
    {
        new ProjectStamp("999.0.0").Write(_game);
        EditorViewModel editor = Editor();

        Assert.True(editor.Questions.Stamp(ask: true, () => { }));
        VersionQuestion question = editor.Questions.VersionQuestion!;
        Assert.Equal((ProjectAge.Newer, "Open Anyway", "Opening a Project Made with a Newer Engine"), (question.Age, question.Open, question.Title));
        Assert.Contains("may be lost", question.Detail, StringComparison.Ordinal);
        Assert.Equal($"{ProjectStamp.PathName} · \"engine\": \"999.0.0\"", question.Where);

        question.Answer(true);
        Assert.Equal(EngineVersion.Current, Stamped);
    }

    /// <summary>From a script nobody answers: another engine's project is said in the log as a warning, and stamped.</summary>
    [Fact]
    public void FromAScriptItIsOnlySaid()
    {
        new ProjectStamp("0.0.1").Write(_game);
        LogReader reader = LogReader.FromNow();
        EditorViewModel editor = Editor();

        Assert.False(editor.Questions.Stamp(ask: false, () => Assert.Fail("a build from a script does not quit over it")));
        Assert.Null(editor.Questions.VersionQuestion);
        Assert.Equal(EngineVersion.Current, Stamped);

        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Source == "project" && entry.Severity == LogSeverity.Warning && entry.Message.StartsWith("Orbiting was last opened with AbyssEngine 0.0.1", StringComparison.Ordinal));
    }

    /// <summary>A stamp that cannot be read is said, and written again; with no game open nothing is stamped.</summary>
    [Fact]
    public void AStampThatCannotBeReadIsWrittenAgain()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ProjectStamp.FileIn(_game))!);
        File.WriteAllText(ProjectStamp.FileIn(_game), "not json");
        LogReader reader = LogReader.FromNow();

        Assert.False(Editor().Questions.Stamp(ask: true, () => { }));
        Assert.Equal(EngineVersion.Current, Stamped);

        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Source == "project" && entry.Message.StartsWith("settings/project.json could not be read, and is written again", StringComparison.Ordinal));

        File.Delete(ProjectStamp.FileIn(_game));
        Assert.False(Editor(game: false).Questions.Stamp(ask: true, () => { }));
        Assert.False(File.Exists(ProjectStamp.FileIn(_game)));
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
