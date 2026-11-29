using Abyss.Core;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App;

/// <summary>
/// The editor's shortcuts: Play, Pause and Step, the scene's New, Open, Save and Save As, Refresh,
/// undo and redo, making an entity, the Scene panel's tools, and moving between panels.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>
    /// Ctrl+P plays and stops, Ctrl+Shift+P pauses and Ctrl+Alt+P steps.
    /// </summary>
    /// <remarks>
    /// Not while something is being typed into, like the other chords, and matched with exactly
    /// their modifiers, so Ctrl+Shift+P is not also Ctrl+P.
    /// </remarks>
    private void PlayChord()
    {
        if (ImGui.GetIO().WantTextInput)
        {
            return;
        }

        PlayViewModel play = _editor.Play;

        if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.P))
        {
            play.Play.Execute();
        }
        else if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.ModShift | ImGuiKey.P) && play.IsPlaying)
        {
            play.Pause.Execute();
        }
        else if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.ModAlt | ImGuiKey.P))
        {
            play.Step.Execute();
        }
    }

    /// <summary>
    /// What the keyboard asked for, if anything.
    /// </summary>
    /// <remarks>
    /// <b>Only when nothing is being typed into.</b> Dear ImGui says so through
    /// <c>WantTextInput</c>, and without asking it Ctrl+S in the hierarchy's search box would save
    /// the scene instead of doing nothing, which is a small thing that would feel broken.
    /// </remarks>
    private static Request Chord()
    {
        if (ImGui.GetIO().WantTextInput)
        {
            return Request.None;
        }

        if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.ModShift | ImGuiKey.S))
        {
            return Request.SaveSceneAs;
        }

        if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.S))
        {
            return Request.SaveScene;
        }

        if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.O))
        {
            return Request.OpenScene;
        }

        if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.N))
        {
            return Request.NewScene;
        }

        if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.R))
        {
            return Request.Refresh;
        }

        return Request.None;
    }

    /// <summary>
    /// Ctrl+Z takes back the last change and Ctrl+Y, or Ctrl+Shift+Z, does it again - the chords
    /// the Edit menu lists.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Not while something is being typed into: a text field has an undo of its own, for what is
    /// in it, and taking the last change to the world back from under it would be taking back
    /// something else.
    /// </para>
    /// </remarks>
    private void HistoryChord()
    {
        if (ImGui.GetIO().WantTextInput)
        {
            return;
        }

        History history = _editor.History;

        // The Sprite Editor takes back its own edits, until they are applied, while it has the focus.
        if (_sheetFocused && _editor.SpriteEditor.Path is not null)
        {
            if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.Z))
            {
                _editor.SpriteEditor.Undo();
            }
            else if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.Y) || ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.ModShift | ImGuiKey.Z))
            {
                _editor.SpriteEditor.Redo();
            }

            return;
        }

        if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.Z) && history.CanUndo)
        {
            ClosePicker();
            history.Undo.Execute();
        }
        else if ((ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.Y) ||
            ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.ModShift | ImGuiKey.Z)) && history.CanRedo)
        {
            ClosePicker();
            history.Redo.Execute();
        }
    }

    /// <summary>
    /// Ctrl+Shift+N makes an empty entity at the top, and Alt+Shift+N one under what is picked: the
    /// Entity menu's Create Empty and Create Empty Child.
    /// </summary>
    /// <remarks>Not while something is being typed into, like the other chords.</remarks>
    private void CreateChord()
    {
        if (ImGui.GetIO().WantTextInput)
        {
            return;
        }

        if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.ModShift | ImGuiKey.N))
        {
            _editor.Hierarchy.Edits.Create(NewEntity.Empty, null);
        }
        else if (ImGui.IsKeyChordPressed(ImGuiKey.ModAlt | ImGuiKey.ModShift | ImGuiKey.N))
        {
            _editor.Hierarchy.Edits.CreateChild(NewEntity.Empty);
        }
    }

    /// <summary>
    /// W, E and R choose the Scene panel's Move, Rotate and Scale tools, Z and X where its handle is
    /// and how it is turned, F frames what is picked in it, Ctrl+Shift+F aligns what is picked with
    /// its view and Ctrl+Alt+F moves it to the view (Cmd on a Mac), 2 takes it into its 2D view and out, and
    /// the keypad's 5 switches its camera between perspective and orthographic, read by where they
    /// are on the keyboard, as every key is, so they are the same whatever layout is typing.
    /// </summary>
    /// <remarks>
    /// Not while something is being typed into, like the other chords, nor while the Scene panel's
    /// camera flies, whose W and E move it, so flying does not change the tool.
    /// </remarks>
    private void ToolChord()
    {
        // W, E, R and F are the game's while it has the keyboard, and the Input page's while it
        // listens for a key to bind.
        if (ImGui.GetIO().WantTextInput || _editor.Scene.Camera.Flying || GameHasKeyboard || _editor.Input.Listening)
        {
            return;
        }

        SceneHandles handles = _editor.Scene.Handles;

        if (TileChord())
        {
            return;
        }

        if (ImGui.IsKeyChordPressed(ImGuiKey.W))
        {
            ChooseTool(SceneTool.Move);
        }
        else if (ImGui.IsKeyChordPressed(ImGuiKey.E))
        {
            ChooseTool(SceneTool.Rotate);
        }
        else if (ImGui.IsKeyChordPressed(ImGuiKey.R))
        {
            ChooseTool(SceneTool.Scale);
        }
        else if (ImGui.IsKeyChordPressed(ImGuiKey.T))
        {
            ChooseTool(SceneTool.Rect);
        }
        else if (ImGui.IsKeyChordPressed(ImGuiKey.Z))
        {
            handles.TogglePivot();
        }
        else if (ImGui.IsKeyChordPressed(ImGuiKey.X))
        {
            handles.ToggleSpace();
        }
        else if (ImGui.IsKeyChordPressed(ImGuiKey.F))
        {
            _frameAsked = true;
        }
        else if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.ModShift | ImGuiKey.F))
        {
            if (Overlay is { } overlay)
            {
                _editor.SceneActions.AlignWithView(overlay);
            }
        }
        else if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.ModAlt | ImGuiKey.F))
        {
            if (Overlay is { } overlay)
            {
                _editor.SceneActions.MoveToView(overlay);
            }
        }
        else if (ImGui.IsKeyChordPressed(ImGuiKey._2))
        {
            _editor.Scene.Camera.SetTwoD(!_editor.Scene.Camera.TwoD);
            Layout.Changed();
        }
        else if (ImGui.IsKeyChordPressed(ImGuiKey.Keypad5))
        {
            // As the gizmo's cube does, and not while the view's turning is locked.
            if (!_editor.Scene.Camera.RotationLocked)
            {
                _editor.Scene.Camera.ToggleOrthographic();
            }
        }
    }

    /// <summary>Opens or brings forward the panel whose shortcut was pressed; see <see cref="WindowMenu"/>.</summary>
    private void PanelChord()
    {
        if (ImGui.GetIO().WantTextInput)
        {
            return;
        }

        // A chord is matched with exactly its modifiers, so Ctrl+Shift+C is not also Ctrl+C.
        foreach ((string title, _, _, _, ImGuiKey chord) in WindowMenu)
        {
            if (chord != ImGuiKey.None && ImGui.IsKeyChordPressed(chord))
            {
                Show(title);
            }
        }
    }
}
