using System.Numerics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The questions the editor asks before it goes on with something that would lose work or change a
/// project: the open scene's changes, import settings not applied, a new scene's template, another
/// engine version, a restart for changed Rust, clearing the player's data, a scene's backup, and a
/// scene's file written by something else. One of each is up at a time.
/// </summary>
public sealed class EditorQuestions
{
    private readonly EditorViewModel _editor;

    internal EditorQuestions(EditorViewModel editor) => _editor = editor;

    /// <summary>What the project's engine version is said in the log as; see <see cref="Stamp"/>.</summary>
    private const string StampSource = "project";

    /// <summary>The question being asked about the open scene's changes, or null when none is; see <see cref="Leave"/>.</summary>
    public SaveQuestion? SaveQuestion { get; private set; }

    /// <summary>
    /// The question being asked about import settings left not applied, or null when none is: asked as
    /// the Inspector stops showing a file whose settings were changed and not applied, and before
    /// quitting; see <see cref="ApplyThen"/>.
    /// </summary>
    public ApplyQuestion? ApplyQuestion { get; private set; }

    /// <summary>
    /// Goes on with something that would lose the import settings the Inspector shows changed and not
    /// applied - quitting - asking first whether to apply them, when there are any: Apply writes them
    /// and goes on once they are written; Revert goes on; Cancel does nothing, and they stay as they are.
    /// </summary>
    /// <param name="before">What it is, as the question ends: <c>before quitting</c>.</param>
    /// <param name="then">What to go on with.</param>
    /// <returns>Whether it went on at once, or asked; false when a question was already up.</returns>
    public bool ApplyThen(string before, Action then)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(then);

        if (ApplyQuestion is not null)
        {
            return false;
        }

        if (_editor.Inspector.File is not IImportSettings { Changed: true, Present: true } settings)
        {
            then();
            return true;
        }

        ApplyQuestion = new ApplyQuestion(Unapplied(_editor.Inspector.File), before, answer =>
        {
            ApplyQuestion = null;
            switch (answer)
            {
                case ApplyAnswer.Apply:
                    settings.Apply.Execute();
                    if (!settings.Changed)
                    {
                        then();
                    }

                    break;
                case ApplyAnswer.Revert:
                    settings.Revert.Execute();
                    then();
                    break;
            }
        });

        return true;
    }

    /// <summary>
    /// Asks about a file's import settings changed and not applied as the Inspector stops showing it:
    /// Apply writes them, and goes back to it where they could not be; Revert lets them go; Cancel goes
    /// back to it, picked again as it was. Not for a file gone since, nor while another question is up.
    /// </summary>
    internal void Left(InspectedFileViewModel left)
    {
        if (left is not IImportSettings { Changed: true, Present: true } settings || ApplyQuestion is not null)
        {
            return;
        }

        ApplyQuestion = new ApplyQuestion(Unapplied(left), null, answer =>
        {
            ApplyQuestion = null;
            switch (answer)
            {
                case ApplyAnswer.Apply:
                    settings.Apply.Execute();
                    if (settings.Changed)
                    {
                        _editor.Project.Return(left);
                    }

                    break;
                case ApplyAnswer.Revert:
                    settings.Revert.Execute();
                    break;
                case ApplyAnswer.Cancel:
                    _editor.Project.Return(left);
                    break;
            }
        });
    }

    /// <summary>What the question about settings not applied names: the file, <c>'models/door.gltf'</c>, or how many.</summary>
    private static string Unapplied(InspectedFileViewModel file) => file switch
    {
        ImportsViewModel images => $"{images.Count} images",
        ModelImportsViewModel models => $"{models.Count} models",
        _ when file.Path.StartsWith("assets/", StringComparison.Ordinal) => $"'{file.Path["assets/".Length..]}'",
        _ => $"'{file.Path}'",
    };

    /// <summary>The New Scene window while it is up, or null; see <see cref="AskNewScene"/>.</summary>
    public NewSceneChoice? NewSceneChoice { get; private set; }

    /// <summary>
    /// Makes a new scene from a template in place of the open one, which no file holds until it is
    /// saved. The editor's to give, since it has the scene; see <see cref="AskNewScene"/>.
    /// </summary>
    public Action<SceneTemplate>? MakeScene { get; set; }

    /// <summary>
    /// Puts up the New Scene window, File > New Scene's: the templates, Basic picked. Create asks
    /// about the open scene's changes, as opening another does, and then makes the new scene from
    /// the template through <see cref="MakeScene"/>; Cancel does nothing.
    /// </summary>
    /// <remarks>
    /// The changes are asked about once a template is chosen, not before the window is up: what
    /// would lose them is the Create, and a Cancel loses nothing.
    /// </remarks>
    /// <returns>Whether the window went up: not while it, or a question about saving, already is.</returns>
    public bool AskNewScene()
    {
        if (NewSceneChoice is not null || SaveQuestion is not null)
        {
            return false;
        }

        NewSceneChoice = new NewSceneChoice(SceneTemplate.All, chosen =>
        {
            NewSceneChoice = null;
            if (chosen is not null)
            {
                Leave(MakingNewScene, () =>
                {
                    MakeScene?.Invoke(chosen);

                    // A scene for sprites opens in the 2D view, ten world units high, as the
                    // scene's camera shows it.
                    if (chosen.TwoD)
                    {
                        _editor.Scene.Camera.SetTwoD(true, instant: true);
                        _editor.Scene.Camera.LookAt(Vector3.Zero, Quaternion.Identity, SpriteSceneSize, instant: true, orthographic: true);
                    }
                });
            }
        });

        return true;
    }

    /// <summary>How much of a scene made from the 2D template the Scene panel shows, as its Size: half the height, in world units, as its camera shows.</summary>
    public const float SpriteSceneSize = (float)ProjectionRow.StartingSize;

    /// <summary>What making a new scene is called at the end of the question about the open one's changes.</summary>
    public const string MakingNewScene = "before making a new scene";

    /// <summary>
    /// Saves the open scene and then calls what it is given, once it has been saved: asking where to
    /// write it first when it has never been, and never calling it when that is canceled or the save
    /// fails. The editor's to give, since it has the scene; see <see cref="Leave"/>.
    /// </summary>
    public Action<Action>? SaveThen { get; set; }

    /// <summary>
    /// Goes on with something that would lose the open scene's changes (opening another, quitting),
    /// first asking whether to save them, if there are any.
    /// </summary>
    /// <remarks>
    /// With nothing unsaved it goes on at once. Otherwise <see cref="SaveQuestion"/> asks: Save saves
    /// through <see cref="SaveThen"/> and goes on once saved, Don't Save goes on, and Cancel keeps the
    /// scene open as it is. Only one question is up at a time; asking again while it is up (the close
    /// button clicked twice) does nothing.
    /// </remarks>
    /// <param name="before">How the question ends: <c>before quitting</c>.</param>
    /// <param name="then">What to go on with.</param>
    /// <returns>Whether it went on at once or asked; false when a question was already up.</returns>
    public bool Leave(string before, Action then)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(then);

        if (SaveQuestion is not null)
        {
            return false;
        }

        if (!_editor.SceneUnsaved)
        {
            then();
            return true;
        }

        string? file = _editor.Hierarchy.HeadingOf(_editor.OpenScene)?.Path is { Length: > 0 } path ? AsShown(path) : null;
        SaveQuestion = new SaveQuestion(_editor.OpenSceneName, file, before, answer =>
        {
            SaveQuestion = null;
            switch (answer)
            {
                case SaveAnswer.Save:
                    SaveThen?.Invoke(then);
                    break;
                case SaveAnswer.DontSave:
                    then();
                    break;
            }
        });

        return true;
    }

    /// <summary>The question being asked about the open project's engine version, or null when none is; see <see cref="Stamp"/>.</summary>
    public VersionQuestion? VersionQuestion { get; private set; }

    /// <summary>
    /// Stamps the open project with this engine's version in <c>settings/project.json</c>, first asking
    /// through <see cref="VersionQuestion"/> when it was last opened with another; Open writes the
    /// stamp, and Quit calls <paramref name="quit"/>.
    /// </summary>
    /// <remarks>
    /// A project never stamped is stamped without asking, as a new one is. An unreadable stamp is logged
    /// and written again. A game with no identity is given one (<see cref="ProjectStamp.Game"/>). With
    /// nobody to answer, as in a build run from a script, it logs a warning instead of asking.
    /// </remarks>
    /// <param name="ask">Whether to ask about another version, or only log it.</param>
    /// <param name="quit">What Quit does: quits the editor.</param>
    /// <returns>Whether a question is up.</returns>
    public bool Stamp(bool ask, Action quit)
    {
        ArgumentNullException.ThrowIfNull(quit);

        if (_editor.Project.Home is not { Length: > 0 } home || VersionQuestion is not null)
        {
            return false;
        }

        ProjectStamp? stamp;
        try
        {
            stamp = ProjectStamp.Read(home);
        }
        catch (Exception refused) when (refused is FormatException or IOException)
        {
            Log.Write(LogSeverity.Warning, StampSource, $"{ProjectStamp.PathName} could not be read, and is written again: {refused.Message}");
            stamp = null;
        }

        // A game with no identity is given one, which every build of it stamps its packs with.
        ProjectAge age = ProjectStamp.AgeOf(stamp);
        AssetGuid game = stamp?.Game is { Known: true } known ? known : new AssetGuid(Guid.NewGuid());
        if (age == ProjectAge.Same)
        {
            if (!stamp!.Game.Known)
            {
                WriteStamp(home, stamp, game);
            }

            return false;
        }

        if (stamp is null)
        {
            WriteStamp(home, stamp, game);
            return false;
        }

        string project = Path.GetFileName(Path.TrimEndingDirectorySeparator(home));
        var question = new VersionQuestion(project, age, stamp.Engine, EngineVersion.Current, open =>
        {
            VersionQuestion = null;
            if (open)
            {
                WriteStamp(home, stamp, game);
                MoveSdk(home);
            }
            else
            {
                quit();
            }
        })
        {
            Sdk = SdkIn(home),
        };

        if (!ask)
        {
            Log.Write(LogSeverity.Warning, StampSource, $"{question.Question} {question.Detail}");
            WriteStamp(home, stamp, game);
            MoveSdk(home);
            return false;
        }

        VersionQuestion = question;
        return true;
    }

    /// <summary>The question being asked about restarting the editor for the game's changed Rust, or null when none is; see <see cref="AskRestart"/>.</summary>
    public RestartQuestion? RestartQuestion { get; private set; }

    /// <summary>
    /// Asks whether to restart the editor, a build of <paramref name="game"/> having changed its Rust:
    /// <see cref="RestartQuestion"/>, whose Restart calls <paramref name="restart"/> and whose Later
    /// calls <paramref name="later"/>. Not asked a second time while it is up.
    /// </summary>
    /// <param name="game">What the game is called.</param>
    /// <param name="restart">What Restart does: restarts the editor.</param>
    /// <param name="later">What Later does.</param>
    /// <returns>Whether this asked it.</returns>
    public bool AskRestart(string game, Action restart, Action later)
    {
        ArgumentNullException.ThrowIfNull(restart);
        ArgumentNullException.ThrowIfNull(later);

        if (RestartQuestion is not null)
        {
            return false;
        }

        RestartQuestion = new RestartQuestion(game, answer =>
        {
            RestartQuestion = null;
            if (answer)
            {
                restart();
            }
            else
            {
                later();
            }
        });
        return true;
    }

    /// <summary>The question asked before Edit > Player Data clears, or null when none is; see <see cref="AskClearPlayerData"/>.</summary>
    public PlayerDataQuestion? PlayerDataQuestion { get; private set; }

    /// <summary>
    /// Asks before clearing <paramref name="what"/> of the player's data, Edit > Player Data > Clear Preferences or
    /// Clear All, and on Clear clears it, saying how much went; not asked while it cannot be (see
    /// <see cref="EditorViewModel.CanClearPlayerData"/>), nor while it is up.
    /// </summary>
    /// <returns>Whether this asked it.</returns>
    public bool AskClearPlayerData(PlayerDataClear what)
    {
        if (!_editor.CanClearPlayerData || PlayerDataQuestion is not null)
        {
            return false;
        }

        string folder = _editor.PlayerDataFolder!;
        string game = Path.GetFileName(Path.TrimEndingDirectorySeparator(_editor.Project.Home));
        PlayerDataQuestion = new PlayerDataQuestion(what, game, clear =>
        {
            PlayerDataQuestion = null;
            if (!clear || _editor.Play.IsPlaying)
            {
                return;
            }

            (int deleted, IReadOnlyList<string> problems) = PlayerData.Clear(folder, what);
            string cleared = $"{game}'s {(what == PlayerDataClear.Preferences ? "preferences" : "player data")}";
            string files = deleted == 1 ? "1 file" : $"{deleted} files";
            string said = problems.Count == 0
                ? $"cleared {cleared}: {files}"
                : $"cleared {cleared} but for {problems.Count} of its files: {problems[0]}";
            Log.Write(problems.Count == 0 ? LogSeverity.Info : LogSeverity.Warning, "editor", said);
            _editor.Say(said);
        });
        return true;
    }

    /// <summary>The question being asked about a scene's backup as the scene opens, or null when none is; see <see cref="AskBackup"/>.</summary>
    public BackupQuestion? BackupQuestion { get; private set; }

    /// <summary>
    /// Asks whether to restore the backup of <paramref name="scene"/> written at <paramref name="written"/>:
    /// <see cref="BackupQuestion"/>, whose Restore calls <paramref name="restore"/> and whose Open Saved, or
    /// Discard, calls <paramref name="decline"/>. Not asked a second time while it is up.
    /// </summary>
    /// <param name="scene">What the scene is called; null for one no file holds.</param>
    /// <param name="written">When the backup was written, in UTC.</param>
    /// <param name="restore">What Restore does: opens the backup.</param>
    /// <param name="decline">What the other answer does: deletes the backup, and opens the file.</param>
    /// <returns>Whether this asked it.</returns>
    public bool AskBackup(string? scene, DateTime written, Action restore, Action decline)
    {
        ArgumentNullException.ThrowIfNull(restore);
        ArgumentNullException.ThrowIfNull(decline);

        if (BackupQuestion is not null)
        {
            return false;
        }

        BackupQuestion = new BackupQuestion(scene, written, answer =>
        {
            BackupQuestion = null;
            if (answer)
            {
                restore();
            }
            else
            {
                decline();
            }
        });
        return true;
    }

    /// <summary>The question being asked about the open scene's file written by something else, or null when none is; see <see cref="AskSceneChanged"/>.</summary>
    public SceneChangedQuestion? SceneChangedQuestion { get; private set; }

    /// <summary>
    /// Asks whether to open <paramref name="scene"/> again, its file written by something else while it
    /// has unsaved changes: <see cref="SceneChangedQuestion"/>, whose Reload calls <paramref name="reload"/>
    /// and whose Keep Mine calls <paramref name="keep"/>. Not asked a second time while it is up.
    /// </summary>
    /// <param name="scene">What the scene is called.</param>
    /// <param name="reload">What Reload does: opens the file again.</param>
    /// <param name="keep">What Keep Mine does.</param>
    /// <returns>Whether this asked it.</returns>
    public bool AskSceneChanged(string scene, Action reload, Action keep)
    {
        ArgumentNullException.ThrowIfNull(reload);
        ArgumentNullException.ThrowIfNull(keep);

        if (SceneChangedQuestion is not null)
        {
            return false;
        }

        SceneChangedQuestion = new SceneChangedQuestion(scene, answer =>
        {
            SceneChangedQuestion = null;
            if (answer)
            {
                reload();
            }
            else
            {
                keep();
            }
        });
        return true;
    }

    /// <summary>The version of the engine's SDK a project names, or null for none, or where its files cannot be read.</summary>
    private static string? SdkIn(string home)
    {
        try
        {
            return GameSdk.VersionIn(home);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Has a project opened with this engine name its SDK - <c>AbyssEngine.Sdk/0.2.0</c> - where it
    /// named another's, saying so in the log, and when it cannot; its files changed are built again as any
    /// change to its project is.
    /// </summary>
    private static void MoveSdk(string home)
    {
        try
        {
            foreach (string moved in GameSdk.Move(home, EngineVersion.Current))
            {
                Log.Write(LogSeverity.Info, StampSource, $"{Path.GetFileName(moved)} names {GameSdk.Name}/{EngineVersion.Current} now, the engine opening it");
            }
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, StampSource, $"the project's {GameSdk.Name} version could not be moved to {EngineVersion.Current}: {refused.Message}");
        }
    }

    /// <summary>
    /// Writes this engine's stamp into a project, with the game's identity and what else
    /// <paramref name="stamp"/> said, saying in the log when it cannot.
    /// </summary>
    private static void WriteStamp(string home, ProjectStamp? stamp, AssetGuid game)
    {
        try
        {
            ((stamp ?? ProjectStamp.Now) with { Engine = EngineVersion.Current, Game = game }).Write(home);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, StampSource, $"{ProjectStamp.PathName} could not be written: {refused.Message}");
        }
    }

    /// <summary>A file as the question shows it: under the project's folder from there, and anywhere else whole.</summary>
    private string AsShown(string path)
    {
        if (_editor.Project.Home is not { Length: > 0 } home)
        {
            return path;
        }

        string under = Path.GetRelativePath(home, path);
        return under.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(under)
            ? path
            : under.Replace(Path.DirectorySeparatorChar, '/');
    }
}
