using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>
/// The questions the editor asks before what cannot be undone: saving the scene, a new scene, a
/// version the game was made with, a restart, a prefab's changes.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>
    /// Asks whether to save the open scene's changes before something that would lose them: Save,
    /// Don't Save or Cancel, as every editor of documents asks. Enter is Save, N is Don't Save, and
    /// Escape and the close button are Cancel.
    /// </summary>
    /// <remarks>
    /// In the main window, centered, whichever panel asked: what it is about is the whole scene. See
    /// <see cref="EditorViewModel.Leave"/>.
    /// </remarks>
    private void DrawSaveQuestion()
    {
        if (_editor.SaveQuestion is not { } question)
        {
            return;
        }

        if (!ImGui.IsPopupOpen(SaveTitle))
        {
            ImGui.OpenPopup(SaveTitle);
        }

        ImGuiViewportPtr viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowViewport(viewport.ID);
        ImGui.SetNextWindowPos(viewport.GetCenter(), ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));

        bool open = true;
        if (!ImGui.BeginPopupModal(SaveTitle, ref open, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings))
        {
            if (!open)
            {
                question.Answer(SaveAnswer.Cancel);
            }

            return;
        }

        SaveShown = true;
        _savePlaces.Clear();
        ImGui.TextUnformatted(question.Question);
        ImGui.Spacing();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + (ImGui.GetFontSize() * 26f));
        Said(question.Where);
        Said(question.Detail);
        ImGui.PopTextWrapPos();
        ImGui.Spacing();

        var button = new Vector2(ImGui.GetFontSize() * 6f, 0f);
        SaveAnswer? answer = null;

        if (Buttons.Text("Save", button))
        {
            answer = SaveAnswer.Save;
        }

        _savePlaces["save"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine();

        if (Buttons.Text("Don't Save", button))
        {
            answer = SaveAnswer.DontSave;
        }

        _savePlaces["dont-save"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine();

        if (Buttons.Text("Cancel", button))
        {
            answer = SaveAnswer.Cancel;
        }

        _savePlaces["cancel"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        answer ??= ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false) ? SaveAnswer.Save
            : ImGui.IsKeyPressed(ImGuiKey.N, false) ? SaveAnswer.DontSave
            : ImGui.IsKeyPressed(ImGuiKey.Escape, false) || !open ? SaveAnswer.Cancel
            : null;

        if (answer is not null)
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();

        // After the popup is ended, as what it says may open a dialog, a scene or nothing at all.
        if (answer is { } said)
        {
            question.Answer(said);
        }
    }

    /// <summary>
    /// Asks, after Create Localized Asset, whether what uses the file it was made of uses the localized
    /// asset instead: the open scenes and the files that name it, listed, then Use It There, which does
    /// it as one step of the undo, or Only Create It. Enter is the first, and Escape and the close
    /// button the second.
    /// </summary>
    /// <remarks>
    /// Asked once the open scenes' uses are counted, a frame after it was made; nothing is asked of a
    /// file nothing uses. See <see cref="EditorViewModel.LocalizedAsked"/>.
    /// </remarks>
    private void DrawLocalizedQuestion()
    {
        if (_editor.LocalizedAsked is not { Counted: true } asked || asked.Everywhere.Count == 0)
        {
            return;
        }

        if (!ImGui.IsPopupOpen(LocalizedTitle))
        {
            ImGui.OpenPopup(LocalizedTitle);
        }

        ImGuiViewportPtr viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowViewport(viewport.ID);
        ImGui.SetNextWindowPos(viewport.GetCenter(), ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));

        bool open = true;
        if (!ImGui.BeginPopupModal(LocalizedTitle, ref open, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings))
        {
            if (!open)
            {
                _editor.OnlyCreateLocalized();
            }

            return;
        }

        IReadOnlyList<string> places = asked.Everywhere;
        string from = System.IO.Path.GetFileName(asked.From.Path);
        string to = System.IO.Path.GetFileName(asked.To.Path);
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + (ImGui.GetFontSize() * 28f));
        Said($"{from} is used in {(places.Count == 1 ? "1 place" : $"{places.Count} places")}: {string.Join(", ", places)}");
        ImGui.PopTextWrapPos();
        ImGui.Spacing();

        bool? use = null;
        if (Buttons.Text($"Use {to} There"))
        {
            use = true;
        }

        _inspectorPlaces["localized:use"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine();
        if (Buttons.Text("Only Create It"))
        {
            use = false;
        }

        _inspectorPlaces["localized:only"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        use ??= ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false) ? true
            : ImGui.IsKeyPressed(ImGuiKey.Escape, false) || !open ? false
            : null;

        if (use is not null)
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();

        if (use == true)
        {
            _editor.UseLocalizedThere();
        }
        else if (use == false)
        {
            _editor.OnlyCreateLocalized();
        }
    }

    /// <summary>
    /// Asks whether to apply import settings changed and not applied, as the Inspector stops showing
    /// them or before quitting: Apply, Revert or Cancel, as the question about the scene's changes
    /// asks. Enter is Apply, and Escape and the close button are Cancel.
    /// </summary>
    /// <remarks>
    /// In the main window, centered, as that question is; see <see cref="EditorViewModel.ApplyQuestion"/>.
    /// </remarks>
    private void DrawApplyQuestion()
    {
        if (_editor.ApplyQuestion is not { } question)
        {
            return;
        }

        if (!ImGui.IsPopupOpen(ApplyTitle))
        {
            ImGui.OpenPopup(ApplyTitle);
        }

        ImGuiViewportPtr viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowViewport(viewport.ID);
        ImGui.SetNextWindowPos(viewport.GetCenter(), ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));

        bool open = true;
        if (!ImGui.BeginPopupModal(ApplyTitle, ref open, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings))
        {
            if (!open)
            {
                question.Answer(ApplyAnswer.Cancel);
            }

            return;
        }

        ApplyShown = true;
        _applyPlaces.Clear();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + (ImGui.GetFontSize() * 26f));
        ImGui.TextUnformatted(question.Said);
        ImGui.TextUnformatted(question.Question);
        ImGui.Spacing();
        Said(question.Detail);
        ImGui.PopTextWrapPos();
        ImGui.Spacing();

        var button = new Vector2(ImGui.GetFontSize() * 6f, 0f);
        ApplyAnswer? answer = null;

        if (Buttons.Text("Apply", button))
        {
            answer = ApplyAnswer.Apply;
        }

        _applyPlaces["apply"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine();

        if (Buttons.Text("Revert", button))
        {
            answer = ApplyAnswer.Revert;
        }

        _applyPlaces["revert"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine();

        if (Buttons.Text("Cancel", button))
        {
            answer = ApplyAnswer.Cancel;
        }

        _applyPlaces["cancel"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        answer ??= ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false) ? ApplyAnswer.Apply
            : ImGui.IsKeyPressed(ImGuiKey.Escape, false) || !open ? ApplyAnswer.Cancel
            : null;

        if (answer is not null)
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();

        // After the popup is ended, as what it says picks a file again or quits.
        if (answer is { } said)
        {
            question.Answer(said);
        }
    }

    /// <summary>
    /// File ▸ New Scene's window: the templates a new scene is made from, one a row with what it holds
    /// beside its name, the picked one lit, and Create and Cancel. A click picks a row and a
    /// double-click makes a scene from it; Up and Down move the pick, Enter is Create, and Escape and
    /// the close button are Cancel. See <see cref="EditorViewModel.AskNewScene"/>.
    /// </summary>
    /// <remarks>
    /// In the main window, centered, as the question about saving is, which Create may put up next.
    /// </remarks>
    private void DrawNewScene()
    {
        _newScenePlaces.Clear();
        if (_editor.NewSceneChoice is not { } choice)
        {
            return;
        }

        if (!ImGui.IsPopupOpen(NewSceneTitle))
        {
            ImGui.OpenPopup(NewSceneTitle);
        }

        ImGuiViewportPtr viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowViewport(viewport.ID);
        ImGui.SetNextWindowPos(viewport.GetCenter(), ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));

        bool open = true;
        if (!ImGui.BeginPopupModal(NewSceneTitle, ref open, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings))
        {
            if (!open)
            {
                choice.Cancel();
            }

            return;
        }

        float wide = ImGui.GetFontSize() * 24f;
        float described = ImGui.GetFontSize() * 7f;
        bool create = false;

        foreach (SceneTemplate template in choice.Templates)
        {
            ImGui.PushID(template.Name);
            float left = ImGui.GetCursorPosX();
            bool picked = ReferenceEquals(template, choice.Picked);
            if (Buttons.Selectable($"{Icons.FilmSlate} {template.Name}", picked, ImGuiSelectableFlags.AllowDoubleClick | ImGuiSelectableFlags.NoAutoClosePopups, new Vector2(wide, 0f)))
            {
                choice.Picked = template;
                create = ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
            }

            _newScenePlaces[$"template:{template.Name}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            ImGui.SameLine(left + described);
            Said(template.Description);
            ImGui.PopID();
        }

        ImGui.Spacing();
        var button = new Vector2(ImGui.GetFontSize() * 6f, 0f);
        bool cancel = false;

        if (Buttons.Text("Create", button))
        {
            create = true;
        }

        _newScenePlaces["create"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine();

        if (Buttons.Text("Cancel", button))
        {
            cancel = true;
        }

        _newScenePlaces["cancel"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        if (ImGui.IsKeyPressed(ImGuiKey.DownArrow))
        {
            choice.Move(1);
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.UpArrow))
        {
            choice.Move(-1);
        }

        create = create || ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false);
        cancel = !create && (cancel || ImGui.IsKeyPressed(ImGuiKey.Escape, false) || !open);

        if (create || cancel)
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();

        // After the popup is ended, as Create may put up the question about saving, or make the scene.
        if (create)
        {
            choice.Create();
        }
        else if (cancel)
        {
            choice.Cancel();
        }
    }

    /// <summary>
    /// The question asked as a project last opened with another version of the engine is opened:
    /// Open, which writes this version into it, or Quit. See <see cref="EditorViewModel.Stamp"/>.
    /// </summary>
    /// <remarks>
    /// In the main window, centered, as the question about saving is, and with no close button:
    /// closing it would be neither answer. Enter opens; there is no key for Quit, which a stray
    /// Escape should not be.
    /// </remarks>
    private unsafe void DrawVersionQuestion()
    {
        if (_editor.VersionQuestion is not { } question)
        {
            return;
        }

        if (!ImGui.IsPopupOpen(VersionTitle))
        {
            ImGui.OpenPopup(VersionTitle);
        }

        ImGuiViewportPtr viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowViewport(viewport.ID);
        ImGui.SetNextWindowPos(viewport.GetCenter(), ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));

        // Natively, which takes no close button where the wrapper's overload with flags has one.
        bool newer = question.Age == ProjectAge.Newer;
        bool begun;
        fixed (byte* title = System.Text.Encoding.UTF8.GetBytes($"{(newer ? Icons.Warning : Icons.Info)} {question.Title}{VersionTitle}\0"))
        {
            begun = ImGuiNative.igBeginPopupModal(title, null, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings) != 0;
        }

        if (!begun)
        {
            return;
        }

        VersionShown = true;
        _versionPlaces.Clear();
        float em = ImGui.GetFontSize();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + (em * 30f));
        ImGui.TextUnformatted($"{question.Question} {question.Detail}");
        ImGui.PopTextWrapPos();
        ImGui.Spacing();
        Said(question.Where);
        ImGui.Spacing();

        // Quit, then the answer that opens it on the right, lit as the one Enter gives.
        var button = new Vector2(em * 7f, 0f);
        float right = ImGui.GetCursorPosX() + MathF.Max((em * 30f) - (button.X * 2f) - ImGui.GetStyle().ItemSpacing.X, 0f);
        bool? answer = null;

        ImGui.SetCursorPosX(right);
        if (Buttons.Text("Quit", button))
        {
            answer = false;
        }

        _versionPlaces["quit"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine();

        ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetColorU32(ImGuiCol.ButtonActive));
        if (Buttons.Text(question.Open, button))
        {
            answer = true;
        }

        ImGui.PopStyleColor();
        _versionPlaces["open"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        answer ??= ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false) ? true : null;

        if (answer is not null)
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();

        if (answer is { } said)
        {
            question.Answer(said);
        }
    }

    /// <summary>
    /// The question asked as a build changes the game's Rust: Restart, which quits as Quit does and
    /// starts the editor again on the game and its scene, or Later. See
    /// <see cref="EditorViewModel.AskRestart"/>.
    /// </summary>
    /// <remarks>
    /// In the main window, centered, as the question about the engine's version is, with no close
    /// button: Enter restarts, and Escape is Later, which leaves everything as it is.
    /// </remarks>
    private unsafe void DrawRestartQuestion()
    {
        if (_editor.RestartQuestion is not { } question)
        {
            return;
        }

        if (!ImGui.IsPopupOpen(RestartTitle))
        {
            ImGui.OpenPopup(RestartTitle);
        }

        ImGuiViewportPtr viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowViewport(viewport.ID);
        ImGui.SetNextWindowPos(viewport.GetCenter(), ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));

        // Natively, which takes no close button where the wrapper's overload with flags has one.
        bool begun;
        fixed (byte* title = System.Text.Encoding.UTF8.GetBytes($"{Icons.ArrowsClockwise} {question.Title}{RestartTitle}\0"))
        {
            begun = ImGuiNative.igBeginPopupModal(title, null, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings) != 0;
        }

        if (!begun)
        {
            return;
        }

        RestartShown = true;
        _restartPlaces.Clear();
        float em = ImGui.GetFontSize();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + (em * 30f));
        ImGui.TextUnformatted($"{question.Question} {question.Detail}");
        ImGui.PopTextWrapPos();
        ImGui.Spacing();

        // Later, then Restart on the right, lit as the one Enter gives.
        var button = new Vector2(em * 7f, 0f);
        float right = ImGui.GetCursorPosX() + MathF.Max((em * 30f) - (button.X * 2f) - ImGui.GetStyle().ItemSpacing.X, 0f);
        bool? answer = null;

        ImGui.SetCursorPosX(right);
        if (Buttons.Text("Later", button))
        {
            answer = false;
        }

        _restartPlaces["later"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine();

        ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetColorU32(ImGuiCol.ButtonActive));
        if (Buttons.Text("Restart", button))
        {
            answer = true;
        }

        ImGui.PopStyleColor();
        _restartPlaces["restart"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        answer ??= ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false) ? true
            : ImGui.IsKeyPressed(ImGuiKey.Escape, false) ? false
            : null;

        if (answer is not null)
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();

        if (answer is { } said)
        {
            question.Answer(said);
        }
    }

    /// <summary>
    /// The question asked as a scene opens with a backup its file is older than: Restore, lit, which
    /// Enter gives, or Open Saved — Discard for a scene no file holds. See
    /// <see cref="EditorViewModel.AskBackup"/>.
    /// </summary>
    /// <remarks>
    /// In the main window, centered, as the other questions are, with no close button, and Escape
    /// answers nothing: either answer does something that cannot be taken back, and the backup is what
    /// the question is there to keep.
    /// </remarks>
    private unsafe void DrawBackupQuestion()
    {
        if (_editor.BackupQuestion is not { } question)
        {
            return;
        }

        if (!ImGui.IsPopupOpen(BackupTitle))
        {
            ImGui.OpenPopup(BackupTitle);
        }

        ImGuiViewportPtr viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowViewport(viewport.ID);
        ImGui.SetNextWindowPos(viewport.GetCenter(), ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));

        // Natively, which takes no close button where the wrapper's overload with flags has one.
        bool begun;
        fixed (byte* title = System.Text.Encoding.UTF8.GetBytes($"{Icons.ArrowCounterClockwise} {question.Title}{BackupTitle}\0"))
        {
            begun = ImGuiNative.igBeginPopupModal(title, null, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings) != 0;
        }

        if (!begun)
        {
            return;
        }

        BackupShown = true;
        _backupPlaces.Clear();
        float em = ImGui.GetFontSize();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + (em * 30f));
        ImGui.TextUnformatted($"{question.Question} {question.Detail}");
        ImGui.PopTextWrapPos();
        ImGui.Spacing();

        // The other answer, then Restore on the right, lit as the one Enter gives.
        var button = new Vector2(em * 7f, 0f);
        float right = ImGui.GetCursorPosX() + MathF.Max((em * 30f) - (button.X * 2f) - ImGui.GetStyle().ItemSpacing.X, 0f);
        bool? answer = null;

        ImGui.SetCursorPosX(right);
        if (Buttons.Text(question.Decline, button))
        {
            answer = false;
        }

        _backupPlaces["decline"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine();

        ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetColorU32(ImGuiCol.ButtonActive));
        if (Buttons.Text("Restore", button))
        {
            answer = true;
        }

        ImGui.PopStyleColor();
        _backupPlaces["restore"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        if (answer is null && (ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false)))
        {
            answer = true;
        }

        if (answer is not null)
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();

        if (answer is { } said)
        {
            question.Answer(said);
        }
    }

    /// <summary>
    /// The question asked as the open scene's file is written by something else while the scene has
    /// unsaved changes: Keep Mine, lit, which Enter and Escape give, or Reload. See
    /// <see cref="EditorViewModel.AskSceneChanged"/>.
    /// </summary>
    /// <remarks>
    /// In the main window, centered, as the other questions are, with no close button. Keep Mine is the
    /// one the keys give, as it loses nothing now; Reload throws the changes away, so it takes a click.
    /// </remarks>
    private unsafe void DrawSceneChangedQuestion()
    {
        if (_editor.SceneChangedQuestion is not { } question)
        {
            return;
        }

        if (!ImGui.IsPopupOpen(SceneChangedTitle))
        {
            ImGui.OpenPopup(SceneChangedTitle);
        }

        ImGuiViewportPtr viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowViewport(viewport.ID);
        ImGui.SetNextWindowPos(viewport.GetCenter(), ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));

        // Natively, which takes no close button where the wrapper's overload with flags has one.
        bool begun;
        fixed (byte* title = System.Text.Encoding.UTF8.GetBytes($"{Icons.ArrowsClockwise} {question.Title}{SceneChangedTitle}\0"))
        {
            begun = ImGuiNative.igBeginPopupModal(title, null, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings) != 0;
        }

        if (!begun)
        {
            return;
        }

        SceneChangedShown = true;
        _sceneChangedPlaces.Clear();
        float em = ImGui.GetFontSize();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + (em * 30f));
        ImGui.TextUnformatted($"{question.Question} {question.Detail}");
        ImGui.PopTextWrapPos();
        ImGui.Spacing();

        // Reload, then Keep Mine on the right, lit as the one the keys give.
        var button = new Vector2(em * 7f, 0f);
        float right = ImGui.GetCursorPosX() + MathF.Max((em * 30f) - (button.X * 2f) - ImGui.GetStyle().ItemSpacing.X, 0f);
        bool? answer = null;

        ImGui.SetCursorPosX(right);
        if (Buttons.Text("Reload", button))
        {
            answer = true;
        }

        _sceneChangedPlaces["reload"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine();

        ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetColorU32(ImGuiCol.ButtonActive));
        if (Buttons.Text("Keep Mine", button))
        {
            answer = false;
        }

        ImGui.PopStyleColor();
        _sceneChangedPlaces["keep"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        if (answer is null && (ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false) || ImGui.IsKeyPressed(ImGuiKey.Escape, false)))
        {
            answer = false;
        }

        if (answer is not null)
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();

        if (answer is { } said)
        {
            question.Answer(said);
        }
    }

    /// <summary>
    /// The question asked as instances of prefabs are dropped on a folder to be made prefabs: Variant,
    /// lit, which Enter gives, Original, or Cancel, which Escape and the close button give. See
    /// <see cref="EditorViewModel.DropForPrefabs"/>.
    /// </summary>
    /// <remarks>In the main window, centered, as the other questions are.</remarks>
    private void DrawPrefabQuestion()
    {
        if (_editor.PrefabQuestion is not { } question)
        {
            return;
        }

        string title = $"{question.Title}{PrefabQuestionTitle}";
        if (!ImGui.IsPopupOpen(title))
        {
            ImGui.OpenPopup(title);
        }

        ImGuiViewportPtr viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowViewport(viewport.ID);
        ImGui.SetNextWindowPos(viewport.GetCenter(), ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));

        bool open = true;
        if (!ImGui.BeginPopupModal(title, ref open, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings))
        {
            if (!open)
            {
                question.Answer(null);
            }

            return;
        }

        PrefabQuestionShown = true;
        _prefabQuestionPlaces.Clear();
        float em = ImGui.GetFontSize();
        ImGui.TextUnformatted(question.Question);
        ImGui.Spacing();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + (em * 26f));
        Said(question.Detail);
        ImGui.PopTextWrapPos();
        ImGui.Spacing();

        // Variant first and lit, as the one Enter gives.
        var button = new Vector2(em * 6f, 0f);
        PrefabKind? kind = null;
        bool answered = false;

        ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetColorU32(ImGuiCol.ButtonActive));
        if (Buttons.Text("Variant", button))
        {
            (kind, answered) = (PrefabKind.Variant, true);
        }

        ImGui.PopStyleColor();
        _prefabQuestionPlaces["variant"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine();

        if (Buttons.Text("Original", button))
        {
            (kind, answered) = (PrefabKind.Original, true);
        }

        _prefabQuestionPlaces["original"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine();

        if (Buttons.Text("Cancel", button))
        {
            answered = true;
        }

        _prefabQuestionPlaces["cancel"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        if (!answered && (ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false)))
        {
            (kind, answered) = (PrefabKind.Variant, true);
        }
        else if (!answered && (ImGui.IsKeyPressed(ImGuiKey.Escape, false) || !open))
        {
            answered = true;
        }

        if (answered)
        {
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();

        // After the popup is ended, as what it says posts to the engine and changes the hierarchy.
        if (answered)
        {
            question.Answer(kind);
        }
    }
}
