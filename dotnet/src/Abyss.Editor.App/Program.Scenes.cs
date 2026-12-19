using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;
using Abyss.Native;

namespace Abyss.Editor.App;

/// <summary>Opening, saving and restoring scenes and the documents open on their own.</summary>
internal static partial class Program
{
    /// <summary>
    /// Replaces the open scene with one from a file somebody picks.
    /// </summary>
    /// <remarks>
    /// <b>The history is cleared before the world changes, not after.</b> An undo entry names an
    /// entity and a component id, and both mean something only in the world that issued them -
    /// undoing into a replaced scene writes at an entity that is not there any more, which is
    /// refused if you are lucky and aimed at whatever reused the slot if you are not.
    /// </remarks>
    private static void OpenScene(
        Host host,
        EditorViewModel editor,
        Scene scene,
        Notice notice,
        SceneBackups? backups,
        string? current,
        Action<string> opened,
        Action emptied)
    {
        notice.Say("waiting for a file...");

        Files.AskToOpen(Beside(current), path =>
        {
            if (path is not { Length: > 0 })
            {
                notice.Clear();
                return;
            }

            // Asked about the open scene's changes once it is known what replaces it, and on the
            // frame's thread, where the question is drawn: this is the dialog's.
            host.Post(_ => editor.Questions.Leave(Opening(path), () => OpenFile(host, editor, scene, notice, backups, path, opened, emptied)));
        });
    }

    /// <summary>
    /// Opens the UI document at <paramref name="path"/> on its own, the open scene set aside: its
    /// elements built into a draft scene, which the hierarchy lists and the Scene panel draws.
    /// </summary>
    /// <param name="path">The document, under the asset root.</param>
    private static void OpenDocument(Host host, Documents documents, Scene scene, Notice notice, string path) =>
        host.Post(_ =>
        {
            string name = Path.GetFileName(path);
            try
            {
                documents.Open(Host.AssetRoot, path);
                notice.Say($"opened {name}");
            }
            catch (Exception error)
            {
                scene.CloseDocument();
                Failed(notice, $"'{name}' could not be opened: {error.Message}");
            }
        });

    /// <summary>
    /// Opens the prefab or the model at <paramref name="path"/> on its own, the open scene set aside:
    /// its entities built into a scene of their own, which the hierarchy lists and the Scene panel
    /// draws, its top entity picked and framed.
    /// </summary>
    /// <param name="path">The prefab or the model, under the asset root.</param>
    /// <param name="model">Whether it is a model, whose prefab is looked at and never changed.</param>
    private static void OpenPrefab(Host host, Documents documents, Scene scene, Notice notice, string path, bool model) =>
        host.Post(_ =>
        {
            string name = Path.GetFileName(path);
            try
            {
                documents.OpenPrefab(path, model);
                notice.Say(model
                    ? $"opened {name} to look at: its import makes its prefab, so it is changed in its import settings, or in a prefab made of an instance of it; the arrow over the Hierarchy goes back to the scene"
                    : $"opened {name}: its entities in the Hierarchy, drawn in the Scene panel, and saved to it with Ctrl+S; the arrow over the Hierarchy goes back to the scene");
            }
            catch (Exception error)
            {
                scene.CloseDocument();
                Failed(notice, $"'{name}' could not be opened: {error.Message}");
            }
        });

    /// <summary>
    /// Writes the file open on its own to its file - a UI document, its class kept, or a prefab; then,
    /// once it is written, does <paramref name="then"/>. The game's previews of a document are built
    /// again from what was written, and the scene's instances of a prefab once its file is heard of.
    /// A model's prefab is never written, which is said.
    /// </summary>
    /// <remarks>Never when it could not be written: what was to come after a save is what the save was for.</remarks>
    private static void SaveDocument(Host host, Documents documents, Notice notice, DocumentStage open, Action? then = null, Action<string>? failed = null) =>
        host.Post(_ =>
        {
            if (open.ReadOnly)
            {
                notice.Say($"{open.Name} is a model, whose prefab its import makes, so nothing here is written: change it in its import settings, or make a prefab of an instance of it");
                failed?.Invoke($"{open.Name} is a model's prefab, which its import makes, so nothing of it is written");
                return;
            }

            try
            {
                SceneCapture captured = documents.Save(Host.AssetRoot);
                string what = open.IsUi ? "elements" : "entities";
                Said(notice, $"saved {captured.Document.Entities.Count:N0} {what} to {open.Name}", captured.Notes);
            }
            catch (Exception error)
            {
                Failed(notice, $"'{open.Name}' could not be saved: {error.Message}");
                failed?.Invoke($"{open.Name} could not be saved: {error.Message}");
                return;
            }

            then?.Invoke();
        });

    /// <summary>What opening a scene's file is called at the end of the question about the open one's changes.</summary>
    private static string Opening(string path) => $"before opening {Path.GetFileName(path)}";

    /// <summary>Replaces the open scene with the one in a file already chosen; see <see cref="OpenBackedUp"/>.</summary>
    private static void OpenFile(
        Host host,
        EditorViewModel editor,
        Scene scene,
        Notice notice,
        SceneBackups? backups,
        string path,
        Action<string> opened,
        Action emptied,
        Action<string>? failed = null) =>
        host.Post(_ => OpenBackedUp(host, editor, scene, notice, backups, path, opened, emptied, failed));

    /// <summary>The name of the backup of the scene in <paramref name="file"/>, null for one no file holds; see <see cref="SceneBackups.KeyOf"/>.</summary>
    internal static string BackupKey(EditorViewModel editor, string? file) => SceneBackups.KeyOf(
        file is { Length: > 0 } ? editor.Project.Database.IdOf(Path.GetRelativePath(Host.AssetRoot, file).Replace(Path.DirectorySeparatorChar, '/')) : AssetGuid.None,
        file);

    /// <summary>
    /// Replaces the open scene with the one in <paramref name="path"/>, as <see cref="OpenRead"/> does,
    /// asking first about a backup of it written after its file was: Restore opens the backup in the
    /// file's place, and Open Saved deletes it and opens the file. The backup of the scene open until now
    /// is deleted before, as its changes were asked about before this.
    /// </summary>
    /// <param name="post">Where the answer's work is done: the engine's frame, after the question is drawn.</param>
    /// <param name="editor">The editor, whose history the scene replaces.</param>
    /// <param name="scene">The open scene.</param>
    /// <param name="notice">The line along the bottom.</param>
    /// <param name="backups">The project's backups, or null for a project with none.</param>
    /// <param name="path">The scene's file, whole.</param>
    /// <param name="opened">Called with <paramref name="path"/> once it is open.</param>
    /// <param name="emptied">Called where it could not be built once the open scene had gone.</param>
    /// <param name="failed">Told why, where it was not opened.</param>
    internal static void OpenBackedUp(
        IEngineGateway post,
        EditorViewModel editor,
        Scene scene,
        Notice notice,
        SceneBackups? backups,
        string path,
        Action<string> opened,
        Action emptied,
        Action<string>? failed = null)
    {
        if (backups is null)
        {
            OpenRead(editor, scene, notice, path, opened, emptied, failed);
            return;
        }

        backups.Forget();
        if (backups.Of(BackupKey(editor, path), path) is not { } backup
            || !editor.Questions.AskBackup(
                Path.GetFileNameWithoutExtension(path),
                backup.Written,
                () => post.Post(_ => Restore(editor, scene, notice, backups, backup, path, opened, emptied)),
                () => post.Post(_ =>
                {
                    backups.Discard(backup);
                    OpenRead(editor, scene, notice, path, opened, emptied, failed);
                })))
        {
            OpenRead(editor, scene, notice, path, opened, emptied, failed);
        }
    }

    /// <summary>
    /// Asks about the backup of a scene no file held, where one was left, as the editor starts: Restore
    /// opens it in place of the open scene, as a scene no file holds, and Discard deletes it. Not while
    /// another backup is asked about, which leaves it for the next start.
    /// </summary>
    /// <param name="post">Where the answer's work is done.</param>
    /// <param name="editor">The editor.</param>
    /// <param name="scene">The open scene.</param>
    /// <param name="notice">The line along the bottom.</param>
    /// <param name="backups">The project's backups.</param>
    /// <param name="untitled">Says the open scene is one no file holds, so a save asks where.</param>
    internal static void OfferUntitled(
        IEngineGateway post,
        EditorViewModel editor,
        Scene scene,
        Notice notice,
        SceneBackups backups,
        Action untitled)
    {
        if (editor.Questions.BackupQuestion is not null || backups.Of(SceneBackups.Untitled, null) is not { } backup)
        {
            return;
        }

        editor.Questions.AskBackup(
            null,
            backup.Written,
            () => post.Post(_ => Restore(editor, scene, notice, backups, backup, null, _ => untitled(), untitled)),
            () => post.Post(_ => backups.Discard(backup)));
    }

    /// <summary>
    /// Opens <paramref name="backup"/> in place of the open scene, as the scene in <paramref name="path"/> -
    /// or one no file holds, for null - with its changes unsaved, so a save writes them to the file; the
    /// backup kept until then. One that cannot be read is said and kept, and the file opened instead.
    /// </summary>
    internal static void Restore(
        EditorViewModel editor,
        Scene scene,
        Notice notice,
        SceneBackups backups,
        SceneBackup backup,
        string? path,
        Action<string> opened,
        Action emptied)
    {
        string name = path is null ? "the untitled scene" : Path.GetFileName(path);
        SceneDocument document;
        try
        {
            document = SceneFile.Read(backup.Path);
        }
        catch (Exception error)
        {
            Failed(notice, $"the backup of {name} could not be read, and is left at {backup.Path}: {error.Message}");
            if (path is not null)
            {
                OpenRead(editor, scene, notice, path, opened, emptied);
            }

            return;
        }

        bool built = false;
        OpenSceneDocument(editor, scene, notice, document, path ?? backup.Path, chosen =>
        {
            built = true;
            opened(chosen);
        }, emptied);

        if (built)
        {
            editor.History.MarkUnsaved();
            backups.Restored(backup, editor.History.Edits);
            Said(notice, $"restored {name} from its backup of {BackupQuestion.When(backup.Written, DateTime.Now)}: {document.Entities.Count:N0} entities, not saved", []);
        }
    }

    /// <summary>
    /// Replaces the open scene with the one in the file at <paramref name="path"/>, the file read before
    /// anything is let go of: one the editor does not read leaves the open scene, the file it is
    /// saved to and its history as they were, so a save after writes what was open where it was.
    /// </summary>
    internal static void OpenRead(
        EditorViewModel editor,
        Scene scene,
        Notice notice,
        string path,
        Action<string> opened,
        Action emptied,
        Action<string>? failed = null)
    {
        SceneDocument document;
        try
        {
            document = SceneFile.Read(path);
        }
        catch (Exception error)
        {
            Failed(notice, $"'{Path.GetFileName(path)}' could not be opened: {error.Message}");
            failed?.Invoke($"{Path.GetFileName(path)} could not be opened: {error.Message}");
            return;
        }

        OpenSceneDocument(editor, scene, notice, document, path, opened, emptied, failed);
    }

    /// <summary>
    /// Replaces the open scene with <paramref name="document"/>, read from <paramref name="path"/>.
    /// Where it cannot be built once the open scene has gone, what is left is an empty scene no file
    /// holds, so a save asks where rather than writing nothing over the file that was open.
    /// </summary>
    /// <remarks>The history is cleared before the world changes, not after; see <see cref="OpenScene"/>.</remarks>
    internal static void OpenSceneDocument(
        EditorViewModel editor,
        Scene scene,
        Notice notice,
        SceneDocument document,
        string path,
        Action<string> opened,
        Action emptied,
        Action<string>? failed = null)
    {
        editor.History.Clear();

        try
        {
            SceneLoad loaded = scene.Open(document, path);
            opened(path);
            Said(notice, $"opened {Path.GetFileName(path)}: {loaded.Entities.Count:N0} entities", loaded.Notes);
        }
        catch (Exception error)
        {
            emptied();
            Failed(notice, $"'{Path.GetFileName(path)}' could not be opened, so an empty scene is open: {error.Message}");
            failed?.Invoke($"{Path.GetFileName(path)} could not be opened, so an empty scene is open: {error.Message}");
        }
    }

    /// <summary>
    /// Replaces the open scene with a new one made from <paramref name="template"/>, which no file
    /// holds until it is saved: Untitled, and Save asks where.
    /// </summary>
    /// <remarks>The history is cleared before the world changes, as it is for a file opened; see <see cref="OpenScene"/>.</remarks>
    private static void NewScene(
        Host host,
        EditorViewModel editor,
        Scene scene,
        Notice notice,
        SceneTemplate template,
        Action made) =>
        host.Post(_ =>
        {
            editor.History.Clear();
            SceneLoad loaded = scene.New(template.Document());
            made();
            Said(notice, $"made a new scene from {template.Name}: {loaded.Entities.Count:N0} entities", loaded.Notes);
        });

    /// <summary>Asks where the scene should go, and writes it there; then, once it is written, does <paramref name="then"/>.</summary>
    private static void AskWhereToSave(
        Host host,
        EditorViewModel editor,
        Scene scene,
        Notice notice,
        string? current,
        Action<string> saved,
        Action? then = null)
    {
        notice.Say("waiting for a file...");

        Files.AskToSave(Beside(current), Path.GetFileName(current), path =>
        {
            if (path is not { Length: > 0 })
            {
                notice.Clear();
                return;
            }

            saved(path);
            SaveScene(host, editor, scene, notice, path, then);
        });
    }

    /// <summary>Writes the open scene to a path already chosen; then, once it is written, does <paramref name="then"/>.</summary>
    /// <remarks>Never when it could not be written: what was to come after a save is what the save was for.</remarks>
    private static void SaveScene(
        Host host,
        EditorViewModel editor,
        Scene scene,
        Notice notice,
        string path,
        Action? then = null,
        Action<string>? failed = null) =>
        host.Post(_ =>
        {
            try
            {
                SceneCapture captured = scene.Save(path);
                editor.History.Saved();
                Said(
                    notice,
                    $"saved {captured.Document.Entities.Count:N0} entities to {Path.GetFileName(path)}",
                    captured.Notes);
            }
            catch (Exception error)
            {
                Failed(notice, $"'{Path.GetFileName(path)}' could not be saved: {error.Message}");
                failed?.Invoke($"{Path.GetFileName(path)} could not be saved: {error.Message}");
                return;
            }

            then?.Invoke();
        });

    /// <summary>
    /// Reads a game's shader again after it was saved, saying so in the log; one never read is left
    /// to be read when something asks for it.
    /// </summary>
    /// <remarks>
    /// A shader whose values cannot be read is refused and draws as it did, which is said as an error:
    /// a file half-typed is a moment in somebody's editing. A mistake the renderer finds compiling it
    /// is said by the renderer, in the log, the frame it is drawn.
    /// </remarks>
    private static void Reread(World world, string saved)
    {
        try
        {
            if (world.ReloadShader(saved))
            {
                Log.Write(LogSeverity.Info, ShaderSource, $"read {saved} again, and what runs it draws with what it says now");
            }
        }
        catch (AbyssException error)
        {
            Log.Write(LogSeverity.Error, ShaderSource, $"{saved} was saved and not read again, so it draws as it did: {error.Message}");
        }
    }

    /// <summary>The folder a dialog should start in, or null to let the platform decide.</summary>
    private static string? Beside(string? path) =>
        path is { Length: > 0 } ? Path.GetDirectoryName(path) : Host.AssetRoot;

    /// <summary>Whether two paths name one file, as the system compares names: regardless of case on Windows and macOS.</summary>
    private static bool SameFile(string path, string? other) =>
        other is not null && string.Equals(
            Path.GetFullPath(path),
            Path.GetFullPath(other),
            OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>
    /// Where the open scene's file is after the Project panel changed the project's files: where
    /// it was, where a move or a rename of it or of a folder it is in put it, or nowhere, if it
    /// was deleted - and then the next Save asks where to write the scene, as a scene from nowhere
    /// does.
    /// </summary>
    /// <param name="project">The project's folder, which the change's paths start from.</param>
    /// <param name="sceneFile">Where the open scene's file was: a whole path.</param>
    /// <param name="change">What the Project panel did.</param>
    internal static string? Follow(string project, string sceneFile, FileChange change)
    {
        string root = Path.GetFullPath(project);
        string relative = Path.GetRelativePath(root, Path.GetFullPath(sceneFile));

        // A scene outside the project is out of the Project panel's reach.
        if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            return sceneFile;
        }

        return change.Follow(relative.Replace('\\', '/')) is { } now
            ? Path.Combine(root, now.Replace('/', Path.DirectorySeparatorChar))
            : null;
    }
}
