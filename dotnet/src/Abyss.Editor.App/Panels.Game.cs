using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>
/// The Game panel: the game drawn as it plays, its toolbar, its size, screenshots and videos, and
/// Maximize on Play.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>
    /// The game as its own cameras see it, beside the Scene panel's view through the editor's.
    /// </summary>
    /// <remarks>
    /// <para>
    /// How the game will look once built: its cameras draw into <see cref="GameTexture"/> at the
    /// panel's size, and the panel paints it, so the picture is the panel's shape. See
    /// <c>abyss_core::render::GameView</c> for why a texture and not a hole like the Scene panel's.
    /// </para>
    /// <para>
    /// With no camera of the game's drawing, it says so, rather than showing a picture from
    /// anywhere else.
    /// </para>
    /// <para>
    /// Above the picture, a row as the Scene panel has; see <see cref="DrawGameToolbar"/>.
    /// </para>
    /// </remarks>
    private void DrawGame()
    {
        if (!IsOpen(Game))
        {
            GameView = null;
            GamePicture = null;
            GameFocused = false;
            GameHovered = false;
            return;
        }

        // A layout saved before there was a Game panel does not know it, and the library would float
        // it as a window of its own. It joins the Scene panel's tabs instead, which is where the
        // default arrangement puts it; a layout that knows where it is keeps it there.
        if (!_gameMaximized && DockOf(Viewport) is not 0 and uint scene)
        {
            ImGui.SetNextWindowDockID(scene, ImGuiCond.FirstUseEver);
        }

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);

        bool open = _gameMaximized
            ? BeginMaximizedGame()
            : BeginPanel(Game, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);

        ImGui.PopStyleVar();

        // Where it is docked, which it fills the editor only from: one torn off is a window of its own.
        if (open && !_gameMaximized)
        {
            _gameInMainWindow = ImGui.GetWindowViewport().ID == ImGui.GetMainViewport().ID;
        }


        GameFocused = open && ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows);
        GameHovered = false;
        if (open)
        {
            DrawGameToolbar();

            // Measured from the corner of whichever viewport the panel is in, as the Scene panel's
            // rectangle is: the cursor's position over the window is measured from the window's.
            ImGuiViewportPtr viewport = ImGui.GetWindowViewport();
            Vector2 corner = ImGui.GetCursorScreenPos() - viewport.Pos;
            Vector2 size = ImGui.GetContentRegionAvail();
            GameView = size is { X: >= 1f, Y: >= 1f } ? (size.X, size.Y) : null;

            // A size picked: the game drawn at it, and its picture fitted into the panel, bars about it;
            // and while a video holds the Game view, the video's.
            GameFixed = _editor.Video.Held is { } held ? (held.Width, held.Height) : _editor.GameSize.Pixels;
            (Vector2 offset, Vector2 shown) = GameFixed is { } drawnAt && GameView is not null
                ? Fitted(size, drawnAt)
                : (Vector2.Zero, size);
            GamePicture = GameView is not null ? (viewport.ID, corner.X + offset.X, corner.Y + offset.Y, shown.X, shown.Y) : null;

            if (GameCameras == 0)
            {
                NoCameras(size);
            }
            else if (GameShown && GameView is not null)
            {
                // Out to the panel's sides and its foot, as the Scene panel's view is: Dear ImGui
                // clips what a panel draws a pixel in from each side, which framed the picture in
                // the panel's color.
                Vector2 panel = ImGui.GetWindowPos();
                ImGui.PushClipRect(panel, panel + ImGui.GetWindowSize(), false);
                if (GameFixed is not null)
                {
                    Vector2 at = ImGui.GetCursorScreenPos();
                    ImGui.GetWindowDrawList().AddRectFilled(at, at + size, ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 1f)));
                    ImGui.SetCursorScreenPos(at + offset);
                }

                ImGui.Image((IntPtr)GameTexture, shown);
                ImGui.PopClipRect();
                GameHovered = ImGui.IsItemHovered();

                // A click into the picture takes a cursor the game holds again, Escape lets it go.
                if (ImGui.IsItemClicked(ImGuiMouseButton.Left))
                {
                    CursorLetGo = false;
                }
            }

            if (GameFocused && ImGui.IsKeyPressed(ImGuiKey.Escape, false))
            {
                CursorLetGo = true;
            }
        }
        else
        {
            GameView = null;
            GamePicture = null;
        }

        ImGui.End();
    }

    /// <summary>
    /// The Game panel's row along its top, above the picture, as the Scene panel has one: at its
    /// right end Mute Audio, lit while the game's sounds are muted. The row is where what else the
    /// game's view is switched by will go. At its left end the size the game is drawn at, then the
    /// language it plays in where it is localized (<see cref="GameLanguagePicker"/>), then a warning
    /// when the game's sprites are not drawn for want of a 2D camera, which only draws them, while other
    /// cameras of the game's are.
    /// </summary>
    private void DrawGameToolbar()
    {
        GameNotice = null;

        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        Vector2 min = ImGui.GetCursorScreenPos();
        float width = ImGui.GetContentRegionAvail().X;
        const float side = 6f;

        // Its foot from edge to edge, past the pixel Dear ImGui keeps in from each side.
        Vector2 panel = ImGui.GetWindowPos();
        ImGui.PushClipRect(panel, panel + ImGui.GetWindowSize(), false);
        draw.AddLine(min + new Vector2(0f, ToolbarHeight - 0.5f), min + new Vector2(width, ToolbarHeight - 0.5f), ImGui.GetColorU32(ImGuiCol.Border));
        ImGui.PopClipRect();

        bool muted = _editor.MuteAudio;
        var at = new Vector2(MathF.Max(min.X + side, min.X + width - side - ToolButton), min.Y + ((ToolbarHeight - ToolButton) / 2f));
        string tip = muted
            ? "Mute Audio: hear the game's sounds again"
            : "Mute Audio: silence the game's sounds, which go on";
        if (ToolButtonAt(at, muted ? Icons.SpeakerSlash : Icons.SpeakerHigh, null, new Vector2(ToolButton), muted, tip, "MuteAudio"))
        {
            _editor.MuteAudio = !muted;
            Layout.Changed();
        }

        // Before it, the screenshot's camera, and under the arrow beside it how screenshots are taken.
        float caret = MathF.Round(ToolButton * 0.6f);
        var shot = at with { X = MathF.Max(min.X + side, at.X - 6f - caret - ToolButton) };
        if (ToolButtonAt(shot, Icons.Camera, null, new Vector2(ToolButton), false, _screenshotTip ??= ScreenshotTip, "Screenshot"))
        {
            _editor.Screenshots.Take();
        }

        if (ToolButtonAt(shot with { X = shot.X + ToolButton }, Icons.CaretDown, null, new Vector2(caret, ToolButton), false, "How screenshots are taken and kept", "ScreenshotSettings"))
        {
            ImGui.OpenPopup("##screenshot");
            ImGui.SetNextWindowPos(new Vector2(shot.X + ToolButton + caret, min.Y + ToolbarHeight), ImGuiCond.Always, new Vector2(1f, 0f));
        }

        ScreenshotMenu();

        // Before it, Record, red while a video is recorded, how long it is so far before it, and under
        // the arrow beside it how videos are recorded.
        VideoViewModel video = _editor.Video;
        var record = shot with { X = MathF.Max(min.X + side, shot.X - 6f - caret - ToolButton) };
        if (video.Busy)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, RecordColor);
        }

        bool recordPressed = ToolButtonAt(record, Icons.Record, null, new Vector2(ToolButton), video.Busy, _recordTip ??= RecordTip, "Record");
        if (video.Busy)
        {
            ImGui.PopStyleColor();
        }

        if (recordPressed)
        {
            video.Toggle();
        }

        if (ToolButtonAt(record with { X = record.X + ToolButton }, Icons.CaretDown, null, new Vector2(caret, ToolButton), false, "How videos are recorded", "VideoSettings"))
        {
            ImGui.OpenPopup("##video");
            ImGui.SetNextWindowPos(new Vector2(record.X + ToolButton + caret, min.Y + ToolbarHeight), ImGuiCond.Always, new Vector2(1f, 0f));
        }

        VideoMenu();

        float before = record.X;
        if (video.Phase == VideoPhase.Recording)
        {
            string elapsed = video.Elapsed;
            Vector2 size = ImGui.CalcTextSize(elapsed);
            before = MathF.Max(min.X + side, record.X - 4f - size.X);
            ImGui.SetCursorScreenPos(new Vector2(before, min.Y + ((ToolbarHeight - size.Y) / 2f)));
            Said(elapsed, RecordColor);
            ToolButtons["RecordElapsed"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }

        // Before them, Maximize on Play: the Game panel filling the editor while the game plays.
        var maximize = shot with { X = MathF.Max(min.X + side, before - 6f - ToolButton) };
        string maximizeTip = MaximizeOnPlay
            ? "Maximize on Play: the game fills the editor while it plays; click to keep it in its panel"
            : "Maximize on Play: fill the editor with the game while it plays, every panel back on Stop";
        if (ToolButtonAt(maximize, Icons.CornersOut, null, new Vector2(ToolButton), MaximizeOnPlay, maximizeTip, "MaximizeOnPlay"))
        {
            MaximizeOnPlay = !MaximizeOnPlay;
            Layout.Changed();
        }

        // At its left end the size the game is drawn at: the panel's own, or one of the list, turned or not.
        ImGui.SetCursorScreenPos(new Vector2(min.X + side, min.Y + ((ToolbarHeight - ImGui.GetFrameHeight()) / 2f)));
        if (SizePicker("GameSize", _editor.GameSize, "Automatic", ImGui.GetFontSize() * 8f))
        {
            Layout.Changed();
        }

        float picked = ImGui.GetItemRectMax().X + 8f;

        // After it, where the game is localized, the language it plays and shows its strings in.
        if (_editor.Localization is { Enabled: true, Languages.Count: > 0 } localization)
        {
            ImGui.SetCursorScreenPos(new Vector2(picked, min.Y + ((ToolbarHeight - ImGui.GetFrameHeight()) / 2f)));
            GameLanguagePicker(localization);
            picked = ImGui.GetItemRectMax().X + 8f;
        }

        // After it, where the game has add-ons, whether it plays with them attached.
        if (_editor.AddOnSettings.HasAddOns)
        {
            ImGui.SetCursorScreenPos(new Vector2(picked, min.Y + ((ToolbarHeight - ImGui.GetFrameHeight()) / 2f)));
            GameAddOnsPicker(_editor.AddOnSettings);
            picked = ImGui.GetItemRectMax().X + 8f;
        }

        // With no camera at all, the panel says so in its middle instead.
        if (GameCameras > 0 && UnseenSprites > 0)
        {
            // The icon alone where the words would reach the buttons; resting on it says the rest.
            string said = $"{Icons.Warning} No 2D camera: sprites are not drawn";
            float room = maximize.X - side - picked;
            if (ImGui.CalcTextSize(said).X > room)
            {
                said = Icons.Warning;
            }

            ImGui.SetCursorScreenPos(new Vector2(picked, min.Y + ((ToolbarHeight - ImGui.GetTextLineHeight()) / 2f)));
            Said(said, WarningColor);
            GameNotice = (said, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            Tooltips.ForItem(UnseenSprites == 1
                ? "This scene's sprite is drawn only by a 2D camera: add one from the hierarchy's + menu, Camera > Camera 2D."
                : $"This scene's {UnseenSprites} sprites are drawn only by a 2D camera: add one from the hierarchy's + menu, Camera > Camera 2D.");
        }

        // The row taken from the panel, so the picture starts at its foot, not an item's spacing
        // below the button.
        ImGui.SetCursorScreenPos(min);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        ImGui.Dummy(new Vector2(width, ToolbarHeight));
        ImGui.PopStyleVar();
    }

    /// <summary>
    /// The language the game plays in here, in the Game panel's row where it is localized: Game's
    /// Choice, the language its settings pick at Play and its default while stopped, or one of its
    /// languages, each by its own name with its English name and code dimmed after it. While the
    /// game plays it shows the language in use, the game's own code switching it included, and a
    /// pick switches it at once. Last, Pseudo plays it in pseudo-localization, the default language's
    /// strings accented and lengthened, and Pseudo RTL right to left, its strings mirrored and its UI
    /// documents laid out right to left, in the editor alone. Places as <c>GameLanguage</c>,
    /// <c>GameLanguage:Choice</c>, <c>GameLanguage:ru</c>, <c>GameLanguage:Pseudo</c> and
    /// <c>GameLanguage:PseudoRtl</c>.
    /// </summary>
    private void GameLanguagePicker(LocalizationViewModel localization)
    {
        Language? picked = localization.PlayIn;
        bool accented = localization.PlayPseudo;
        bool mirrored = localization.PlayPseudoRightToLeft;
        bool pseudo = accented || mirrored;
        Language? shown = _editor.Play.IsPlaying ? localization.InUse ?? picked : picked;
        string named = pseudo && (!_editor.Play.IsPlaying || shown is null || shown == localization.Default)
            ? mirrored ? "Pseudo RTL" : "Pseudo"
            : shown is { } language ? NameOf(language) : "Game's Choice";
        float em = ImGui.GetFontSize();
        ImGui.SetNextItemWidth(em * 9f);
        // As wide as its widest row, a language's own name and then its English name and code at the
        // right with two ems between, so a long own name, 简体中文, never runs into Chinese (Simplified).
        float widest = em * 16f;
        foreach (Language each in localization.Languages)
        {
            string own = NameOf(each);
            string said = own == each.EnglishName ? each.Code : $"{each.EnglishName}   {each.Code}";
            widest = MathF.Max(widest, ImGui.CalcTextSize(own).X + (em * 2f) + ImGui.CalcTextSize(said).X + (ImGui.GetStyle().WindowPadding.X * 2f) + (ImGui.GetStyle().FramePadding.X * 2f));
        }

        ImGui.SetNextWindowSizeConstraints(new Vector2(widest, 0f), new Vector2(float.MaxValue, float.MaxValue));
        if (ImGui.BeginCombo("##GameLanguage", $"{Icons.Translate}  {named}", ImGuiComboFlags.HeightLargest))
        {
            if (Buttons.Selectable("Game's Choice##GameLanguage-choice", picked is null && !pseudo))
            {
                localization.SetPlayIn(null);
            }

            ToolButtons["GameLanguage:Choice"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            ImGui.Separator();
            foreach (Language each in localization.Languages)
            {
                string own = NameOf(each);
                if (Buttons.Selectable($"{own}##GameLanguage-{each.Code}", picked == each))
                {
                    localization.SetPlayIn(each);
                }

                (Vector2 rowMin, Vector2 rowMax) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                ToolButtons[$"GameLanguage:{each.Code}"] = (rowMin, rowMax);
                string said = own == each.EnglishName ? each.Code : $"{each.EnglishName}   {each.Code}";
                Vector2 text = ImGui.CalcTextSize(said);
                ImGui.GetWindowDrawList().AddText(
                    new Vector2(rowMax.X - text.X - ImGui.GetStyle().FramePadding.X, rowMin.Y + ((rowMax.Y - rowMin.Y - text.Y) / 2f)),
                    ImGui.GetColorU32(ImGuiCol.TextDisabled),
                    said);
            }

            // A language for trying the game before it is translated, never in a build.
            ImGui.Separator();
            if (Buttons.Selectable("Pseudo##GameLanguage-pseudo", accented))
            {
                localization.SetPseudo();
            }

            (Vector2 pseudoMin, Vector2 pseudoMax) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            ToolButtons["GameLanguage:Pseudo"] = (pseudoMin, pseudoMax);
            Vector2 test = ImGui.CalcTextSize("test");
            ImGui.GetWindowDrawList().AddText(
                new Vector2(pseudoMax.X - test.X - ImGui.GetStyle().FramePadding.X, pseudoMin.Y + ((pseudoMax.Y - pseudoMin.Y - test.Y) / 2f)),
                ImGui.GetColorU32(ImGuiCol.TextDisabled),
                "test");
            Tooltips.ForItem("Pseudo: the default language's strings accented and a third longer, in brackets, [Šéţţîñĝš···], so a string not localized stands out, one cut short loses its bracket, and layouts are tried with longer words. In the editor only");

            if (Buttons.Selectable("Pseudo RTL##GameLanguage-pseudo-rtl", mirrored))
            {
                localization.SetPseudoRightToLeft();
            }

            (Vector2 mirrorMin, Vector2 mirrorMax) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            ToolButtons["GameLanguage:PseudoRtl"] = (mirrorMin, mirrorMax);
            ImGui.GetWindowDrawList().AddText(
                new Vector2(mirrorMax.X - test.X - ImGui.GetStyle().FramePadding.X, mirrorMin.Y + ((mirrorMax.Y - mirrorMin.Y - test.Y) / 2f)),
                ImGui.GetColorU32(ImGuiCol.TextDisabled),
                "test");
            Tooltips.ForItem("Pseudo RTL: the game shown right to left, as Arabic would be: the default language's strings mirrored and every UI document laid out right to left, so what does not mirror shows before there is a translation. In the editor only");

            ImGui.EndCombo();
        }

        ToolButtons["GameLanguage"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem("Language: what the game plays and shows its strings in here; its settings and the player's choice stay as they are");
    }

    /// <summary>
    /// Whether the game plays with its add-ons, in the Game panel's row where it has any: Attached,
    /// every add-on group as the project has it, or To Download, none until the game downloads it, at
    /// the Test Server's speed, as a new player plays it. Told to the game as Play starts, so it is
    /// not changed while it plays. Places as <c>GameAddOns</c>, <c>GameAddOns:Attached</c> and
    /// <c>GameAddOns:ToDownload</c>.
    /// </summary>
    private void GameAddOnsPicker(AddOnSettingsViewModel addOns)
    {
        bool toDownload = addOns.PlayToDownload;
        float em = ImGui.GetFontSize();
        ImGui.BeginDisabled(_editor.Play.IsPlaying);
        ImGui.SetNextItemWidth(em * 9f);
        if (ImGui.BeginCombo("##GameAddOns", $"{Icons.PuzzlePiece}  {(toDownload ? "To Download" : "Attached")}", ImGuiComboFlags.HeightLargest))
        {
            if (Buttons.Selectable("Attached##GameAddOns-attached", !toDownload))
            {
                addOns.SetPlayToDownload(false);
            }

            ToolButtons["GameAddOns:Attached"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            if (Buttons.Selectable("To Download##GameAddOns-download", toDownload))
            {
                addOns.SetPlayToDownload(true);
            }

            ToolButtons["GameAddOns:ToDownload"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            ImGui.EndCombo();
        }

        ImGui.EndDisabled();
        ToolButtons["GameAddOns"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(toDownload
            ? "Add-ons: the game plays as a new player, with none attached until it downloads one, which takes as long as the Test Server's speed says; loading what only an add-on holds finds nothing and names it. Told to the game as Play starts"
            : "Add-ons: the game plays with every add-on attached, as the project has them. Told to the game as Play starts");
    }

    /// <summary>
    /// How many times the camera's and Record's words were made, each naming the folder from the game's
    /// Player settings, which reads them from the disk: only while the pointer rests on one, never
    /// every frame.
    /// </summary>
    internal int FolderTipsMade { get; private set; }

    /// <summary><see cref="ScreenshotTip"/>, made once, so the row hands over no new delegate a frame.</summary>
    private Func<string?>? _screenshotTip;

    /// <summary><see cref="RecordTip"/>, made once.</summary>
    private Func<string?>? _recordTip;

    /// <summary>What the Game panel's camera button does, as resting on it says, and its key.</summary>
    private string ScreenshotTip()
    {
        FolderTipsMade++;
        return _editor.Screenshots.Saving switch
        {
            ScreenshotSaving.Clipboard => "Screenshot (F12): copied, to paste anywhere",
            ScreenshotSaving.FileAndClipboard => $"Screenshot (F12): saved in {_editor.Screenshots.Folder}, and copied",
            _ => $"Screenshot (F12): saved in {_editor.Screenshots.Folder}",
        };
    }

    /// <summary>Each screenshot's Save, as its list names it.</summary>
    private static readonly (ScreenshotSaving Saving, string Name)[] ScreenshotSavings =
    [
        (ScreenshotSaving.File, "Save to File"),
        (ScreenshotSaving.FileAndClipboard, "Save and Copy"),
        (ScreenshotSaving.Clipboard, "Copy Only"),
    ];

    /// <summary>
    /// How screenshots are taken and kept, under the arrow beside the Game panel's camera: the
    /// Resolution — Automatic, the Game view's own, one of a list, or a size of its own typed — the
    /// Supersample, Save to File, Save and Copy or Copy Only, and the Format, a PNG or a JPEG; and
    /// Take Screenshot, with the last one shown in its folder beside it. Each kept with the layout as
    /// it changes; the folder they go in is Edit ▸ Preferences'. See <see cref="ScreenshotViewModel"/>.
    /// </summary>
    private void ScreenshotMenu()
    {
        if (!ImGui.BeginPopup("##screenshot"))
        {
            return;
        }

        ScreenshotViewModel shots = _editor.Screenshots;
        float em = ImGui.GetFontSize();
        float column = em * 7f;
        float field = em * 15f;

        void Label(string name)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(name);
            ImGui.SameLine(column);
            ImGui.SetNextItemWidth(field);
        }

        // The Resolution: the Game view's own, or a size of the Game view's list, turned or not.
        Label("Resolution");
        string automatic = GamePixels is { } pixels ? $"Automatic ({pixels.Width} × {pixels.Height})" : "Automatic";
        if (SizePicker("ScreenshotSize", shots.Choice, automatic, field - ImGui.GetFrameHeight() - ImGui.GetStyle().ItemSpacing.X))
        {
            Layout.Changed();
        }

        // Drawn as many times as wide and as high, and scaled down: smoother edges than the camera's own.
        Label("Supersample");
        foreach (uint times in ScreenshotViewModel.Supersamples)
        {
            if (times != ScreenshotViewModel.Supersamples[0])
            {
                ImGui.SameLine();
            }

            if (ImGui.RadioButton($"{times}×##supersample", shots.Supersample == times) && shots.Supersample != times)
            {
                shots.Supersample = times;
                Layout.Changed();
            }

            ToolButtons[$"Supersample{times}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            Tooltips.ForItem(times == 1
                ? "As the camera draws it"
                : $"Drawn {times} times as wide and as high, then scaled down: edges and small detail smoother than the camera's own anti-aliasing makes them");
        }

        // Saved, copied, or both.
        Label("Save");
        string saving = ScreenshotSavings.First(each => each.Saving == shots.Saving).Name;
        if (ImGui.BeginCombo("##screenshot-save", saving))
        {
            foreach ((ScreenshotSaving each, string name) in ScreenshotSavings)
            {
                if (Buttons.Selectable($"{name}##{each}", shots.Saving == each))
                {
                    shots.Saving = each;
                    Layout.Changed();
                }

                ToolButtons[$"ScreenshotSave:{each}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }

            ImGui.EndCombo();
        }

        ToolButtons["ScreenshotSave"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        // A PNG, or a smaller JPEG; a file needs none when only copied.
        ImGui.BeginDisabled(shots.Saving == ScreenshotSaving.Clipboard);
        Label("Format");
        foreach ((ScreenshotFormat each, string name) in ScreenshotFormats)
        {
            if (each != ScreenshotFormats[0].Format)
            {
                ImGui.SameLine();
            }

            if (ImGui.RadioButton($"{name}##format", shots.Format == each) && shots.Format != each)
            {
                shots.Format = each;
                Layout.Changed();
            }

            ToolButtons[$"ScreenshotFormat:{each}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }

        ImGui.EndDisabled();

        // Take Screenshot, and beside it the last one taken shown in its folder.
        ImGui.Separator();
        float reveal = ImGui.GetFrameHeight();
        if (Buttons.Text($"{Icons.Camera} Take Screenshot", new Vector2(column + field - reveal - ImGui.GetStyle().ItemSpacing.X, 0f)))
        {
            shots.Take();
            ImGui.CloseCurrentPopup();
        }

        ToolButtons["ScreenshotTake"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem("F12, wherever the editor is");
        ImGui.SameLine();
        if (IconButton("screenshot-reveal", Icons.FolderOpen, new Vector2(reveal)))
        {
            shots.Reveal();
        }

        ToolButtons["ScreenshotReveal"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem($"{RevealLabel}: the last screenshot, in {shots.Folder}");
        ImGui.EndPopup();
    }

    /// <summary>The kinds of file a screenshot is saved as, as its Format names them.</summary>
    private static readonly (ScreenshotFormat Format, string Name)[] ScreenshotFormats =
    [
        (ScreenshotFormat.Png, "PNG"),
        (ScreenshotFormat.Jpeg, "JPEG"),
    ];

    /// <summary>The Game view's size in pixels, as the engine draws it; null before it is first shown.</summary>
    internal (uint Width, uint Height)? GamePixels { get; set; }

    /// <summary>
    /// F12 takes a screenshot of the game, as the Game panel's camera does: wherever the editor is
    /// and while the game plays, which sees the key too, as it is the key games leave for one.
    /// </summary>
    private void ScreenshotChord()
    {
        ImGuiIOPtr io = ImGui.GetIO();
        if (io.WantTextInput || io.KeyCtrl || io.KeyShift || io.KeyAlt)
        {
            return;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.F12, false))
        {
            _editor.Screenshots.Take();
        }
    }

    /// <summary>What the Game panel's Record button does, as resting on it says, and its key.</summary>
    private string RecordTip()
    {
        FolderTipsMade++;
        return _editor.Video.Phase switch
        {
            VideoPhase.Recording => $"Stop Recording (Shift+F12): {_editor.Video.Elapsed} so far",
            VideoPhase.Starting => "Starting the video: click to give it up",
            VideoPhase.Finishing => "Writing the video",
            _ => $"Record (Shift+F12): a video of the game as it plays, saved in {_editor.Video.Folder}",
        };
    }

    /// <summary>The qualities a video's pictures are, as its Quality names them.</summary>
    private static readonly (RecordingQuality Quality, string Name, string Tip)[] VideoQualities =
    [
        (RecordingQuality.Low, "Low", "Smallest: a twentieth of a bit a pixel"),
        (RecordingQuality.Medium, "Medium", "A tenth of a bit a pixel: 12 million bits a second at 1920 × 1080 and 60"),
        (RecordingQuality.High, "High", "Sharpest: a fifth of a bit a pixel, twice Medium's file"),
    ];

    /// <summary>
    /// How videos are recorded, under the arrow beside the Game panel's Record button: the Resolution —
    /// Automatic, the Game view's own, one of a list, or a size of its own typed — the Frame Rate, the
    /// Quality, whether it is Steady or As It Plays, and whether the game's sound is kept; and Record
    /// or Stop, with the last video shown in its folder beside it. Each kept with the layout as it
    /// changes; the folder they go in is Edit ▸ Preferences'. See <see cref="VideoViewModel"/>.
    /// </summary>
    private void VideoMenu()
    {
        if (!ImGui.BeginPopup("##video"))
        {
            return;
        }

        VideoViewModel video = _editor.Video;
        float em = ImGui.GetFontSize();
        float column = em * 7f;
        float field = em * 15f;

        void Label(string name)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(name);
            ImGui.SameLine(column);
            ImGui.SetNextItemWidth(field);
        }

        // Settings hold still while a video is recorded: it is recorded as it was started.
        ImGui.BeginDisabled(video.Busy);

        // The Resolution: the Game view's own, or a size of the Game view's list, turned or not.
        Label("Resolution");
        string automatic = GamePixels is { } pixels ? $"Automatic ({pixels.Width & ~1u} × {pixels.Height & ~1u})" : "Automatic";
        if (SizePicker("VideoSize", video.Choice, automatic, field - ImGui.GetFrameHeight() - ImGui.GetStyle().ItemSpacing.X))
        {
            Layout.Changed();
        }

        Label("Frame Rate");
        foreach (uint rate in VideoViewModel.Rates)
        {
            if (rate != VideoViewModel.Rates[0])
            {
                ImGui.SameLine();
            }

            if (ImGui.RadioButton($"{rate}##fps", video.Fps == rate) && video.Fps != rate)
            {
                video.Fps = rate;
                Layout.Changed();
            }

            ToolButtons[$"VideoFps{rate}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        }

        Label("Quality");
        foreach ((RecordingQuality each, string name, string tip) in VideoQualities)
        {
            if (each != VideoQualities[0].Quality)
            {
                ImGui.SameLine();
            }

            if (ImGui.RadioButton($"{name}##quality", video.Quality == each) && video.Quality != each)
            {
                video.Quality = each;
                Layout.Changed();
            }

            ToolButtons[$"VideoQuality:{each}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            Tooltips.ForItem(tip);
        }

        // Steady: every picture the next, however long the frame took, the game slowed where the
        // machine is behind; or as it plays, a picture left out or shown again.
        Label("Timing");
        if (ImGui.RadioButton("Steady##timing", video.Timing == VideoTiming.Steady) && video.Timing != VideoTiming.Steady)
        {
            video.Timing = VideoTiming.Steady;
            Layout.Changed();
        }

        ToolButtons["VideoTiming:Steady"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem("Smooth whatever the machine manages: the game's clock moves a picture's time each frame and the game plays no faster than the video, slower where the machine is behind. Its sound is heard a twentieth of a second late, silent for a moment where the machine falls behind");
        ImGui.SameLine();
        if (ImGui.RadioButton("As It Plays##timing", video.Timing == VideoTiming.RealTime) && video.Timing != VideoTiming.RealTime)
        {
            video.Timing = VideoTiming.RealTime;
            Layout.Changed();
        }

        ToolButtons["VideoTiming:RealTime"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem("The game as you play it, heard as it records: a frame quicker than the video's rate is left out, and a slower one shown again");

        Label("Sound");
        bool sound = video.Sound;
        if (ImGui.Checkbox("The game's sound##video-sound", ref sound))
        {
            video.Sound = sound;
            Layout.Changed();
        }

        ToolButtons["VideoSound"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.EndDisabled();

        // Record or Stop, and beside it the last video shown in its folder.
        ImGui.Separator();
        float reveal = ImGui.GetFrameHeight();
        string action = video.Busy ? $"{Icons.Stop} Stop Recording" : $"{Icons.Record} Record";
        ImGui.BeginDisabled(video.Phase == VideoPhase.Finishing);
        if (Buttons.Text(action + "##video-record", new Vector2(column + field - reveal - ImGui.GetStyle().ItemSpacing.X, 0f)))
        {
            video.Toggle();
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndDisabled();
        ToolButtons["VideoRecord"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem("Shift+F12, wherever the editor is; the game is played first where it is not playing");
        ImGui.SameLine();
        if (IconButton("video-reveal", Icons.FolderOpen, new Vector2(reveal)))
        {
            video.Reveal();
        }

        ToolButtons["VideoReveal"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem($"{RevealLabel}: the last video, in {video.Folder}");
        ImGui.EndPopup();
    }

    /// <summary>
    /// Shift+F12 records a video of the game or stops it, as the Game panel's Record button does:
    /// wherever the editor is, beside F12's screenshot.
    /// </summary>
    private void VideoChord()
    {
        ImGuiIOPtr io = ImGui.GetIO();
        if (io.WantTextInput || io.KeyCtrl || !io.KeyShift || io.KeyAlt)
        {
            return;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.F12, false))
        {
            _editor.Video.Toggle();
        }
    }

    /// <summary>The size the Game panel has the game drawn at, a size picked, in pixels; null for the panel's own.</summary>
    internal (uint Width, uint Height)? GameFixed { get; private set; }

    /// <summary>A picture <paramref name="drawn"/> pixels fitted into <paramref name="room"/>, its shape kept: where it starts in the room, and how big it is.</summary>
    internal static (Vector2 Offset, Vector2 Size) Fitted(Vector2 room, (uint Width, uint Height) drawn)
    {
        float fit = MathF.Min(room.X / drawn.Width, room.Y / drawn.Height);
        Vector2 size = new(MathF.Max(MathF.Round(drawn.Width * fit), 1f), MathF.Max(MathF.Round(drawn.Height * fit), 1f));
        Vector2 offset = new(MathF.Floor((room.X - size.X) / 2f), MathF.Floor((room.Y - size.Y) / 2f));
        return (offset, size);
    }

    /// <summary>Which picker's Custom… was asked for this frame, for its editor to open after the list.</summary>
    private string? _customAsked;

    /// <summary>The width and height being typed into a picker's Custom… editor.</summary>
    private int _customWidth = 1920;
    private int _customHeight = 1080;

    /// <summary>
    /// A size picker, as the Game panel's row and a screenshot's Resolution have: Automatic, said as
    /// <paramref name="automatic"/>; the list's sizes under its groups — Desktop, Tablets, Mobiles —
    /// each with its aspect ratio and its name; the person's own under Custom, each with an × to
    /// forget it; and Custom… to type another, kept. Beside it Rotate, which turns a size between
    /// portrait and landscape. Places as <c>key</c>, <c>key:1920x1080</c>, <c>key:Custom</c>,
    /// <c>key:Forget:320x240</c>, <c>key:Rotate</c>, <c>key:Width</c>, <c>key:Height</c> and
    /// <c>key:Add</c>.
    /// </summary>
    /// <returns>Whether the choice changed.</returns>
    private bool SizePicker(string key, SizeChoice choice, string automatic, float width)
    {
        bool changed = false;
        float em = ImGui.GetFontSize();
        string shown = choice.Pixels is { } pixels ? $"{pixels.Width} × {pixels.Height}" : automatic;
        ImGui.SetNextItemWidth(width);
        ImGui.SetNextWindowSizeConstraints(new Vector2(em * 18f, 0f), new Vector2(float.MaxValue, float.MaxValue));
        if (ImGui.BeginCombo($"##{key}", shown, ImGuiComboFlags.HeightLargest))
        {
            if (Buttons.Selectable($"{automatic}##{key}-automatic", choice.Automatic))
            {
                choice.Size = null;
                changed = true;
            }

            ToolButtons[$"{key}:Automatic"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

            foreach (ViewSizeGroup group in ViewSizes.Groups)
            {
                ImGui.SeparatorText(group.Name);
                foreach (ViewSize size in group.Sizes)
                {
                    changed |= SizeRow(key, choice, size, forgettable: false);
                }
            }

            if (_editor.CustomSizes.Sizes.Count > 0)
            {
                ImGui.SeparatorText("Custom");
                foreach (ViewSize size in _editor.CustomSizes.Sizes.ToArray())
                {
                    changed |= SizeRow(key, choice, size, forgettable: true);
                }
            }

            ImGui.Separator();
            if (Buttons.Selectable($"Custom...##{key}-custom", false))
            {
                _customAsked = key;
                (_customWidth, _customHeight) = choice.Pixels is { } now ? ((int)now.Width, (int)now.Height) : (1920, 1080);
            }

            ToolButtons[$"{key}:Custom"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            ImGui.EndCombo();
        }

        ToolButtons[key] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        // Rotate: the size turned between portrait and landscape. As the buttons along a panel's row
        // are, with no background of its own, and lit while it is turned.
        ImGui.SameLine(0f, ImGui.GetStyle().ItemSpacing.X);
        ImGui.BeginDisabled(choice.Automatic);
        ImGui.PushStyleColor(ImGuiCol.Button, choice.Rotated ? ImGui.GetColorU32(ImGuiCol.ButtonActive) : 0u);
        bool rotate = IconButton($"{key}-rotate", Icons.DeviceRotate, new Vector2(ImGui.GetFrameHeight()));
        ImGui.PopStyleColor();
        if (rotate)
        {
            choice.Rotated = !choice.Rotated;
            changed = true;
        }

        ToolButtons[$"{key}:Rotate"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip | ImGuiHoveredFlags.AllowWhenDisabled))
        {
            Tooltips.Show(choice.Automatic ? "Rotate: pick a size to turn it" : choice.Rotated ? "Rotate: back the way the list has it" : "Rotate: turn it between portrait and landscape");
        }

        ImGui.EndDisabled();

        // Custom…: a size typed, kept, and picked.
        if (_customAsked == key)
        {
            _customAsked = null;
            ImGui.OpenPopup($"##{key}-size");
        }

        if (ImGui.BeginPopup($"##{key}-size"))
        {
            ImGui.SetNextItemWidth(em * 5f);
            ImGui.InputInt($"##{key}-width", ref _customWidth, 0, 0);
            ToolButtons[$"{key}:Width"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            ImGui.SameLine();
            ImGui.TextUnformatted("×");
            ImGui.SameLine();
            ImGui.SetNextItemWidth(em * 5f);
            ImGui.InputInt($"##{key}-height", ref _customHeight, 0, 0);
            ToolButtons[$"{key}:Height"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            ImGui.SameLine();
            if (Buttons.Text($"Add##{key}-add"))
            {
                choice.Size = _editor.CustomSizes.Remember((uint)Math.Max(_customWidth, 0), (uint)Math.Max(_customHeight, 0));
                choice.Rotated = false;
                changed = true;
                ImGui.CloseCurrentPopup();
            }

            ToolButtons[$"{key}:Add"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            ImGui.EndPopup();
        }

        return changed;
    }

    /// <summary>
    /// One size of a picker's list: its width by its height, and to its right its aspect ratio and
    /// its name, dimmed; a person's own with an × after it that forgets it.
    /// </summary>
    /// <returns>Whether the choice changed.</returns>
    private bool SizeRow(string key, SizeChoice choice, ViewSize size, bool forgettable)
    {
        bool changed = false;
        string place = $"{key}:{SizeText(size.Width, size.Height)}";
        float forget = forgettable ? ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.X : 0f;
        bool now = choice.Size is { } picked && picked.Is(size.Width, size.Height);
        if (Buttons.Selectable($"{size.Width} × {size.Height}##{place}", now, ImGuiSelectableFlags.None, new Vector2(ImGui.GetContentRegionAvail().X - forget, 0f)))
        {
            choice.Size = size;
            changed = true;
        }

        (Vector2 min, Vector2 max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ToolButtons[place] = (min, max);
        string said = size.Name is { } name ? $"{size.Ratio}   {name}" : size.Ratio;
        Vector2 text = ImGui.CalcTextSize(said);
        ImGui.GetWindowDrawList().AddText(
            new Vector2(max.X - text.X - ImGui.GetStyle().FramePadding.X, min.Y + ((max.Y - min.Y - text.Y) / 2f)),
            ImGui.GetColorU32(ImGuiCol.TextDisabled),
            said);

        if (forgettable)
        {
            ImGui.SameLine();
            if (IconButton($"{place}-forget", Icons.X, new Vector2(ImGui.GetFrameHeight(), max.Y - min.Y)))
            {
                _editor.CustomSizes.Forget(size);
                if (now)
                {
                    choice.Size = null;
                }

                changed = true;
            }

            ToolButtons[$"{key}:Forget:{SizeText(size.Width, size.Height)}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            Tooltips.ForItem("Forget this size");
        }

        return changed;
    }

    /// <summary>Whether the Game panel fills the editor while the game plays, as its Maximize on Play says; kept with the layout.</summary>
    internal bool MaximizeOnPlay { get; set; }

    /// <summary>Whether the Game panel fills the editor this frame: the game playing, Maximize on Play on, the panel in the editor's window.</summary>
    internal bool GameMaximized => _gameMaximized;

    private bool _gameMaximized;
    private bool _justMaximized;

    /// <summary>Whether this frame the panels come back from under the maximized Game panel.</summary>
    private bool _quietlyBack;

    /// <summary>The panels docked as the Game panel filled the editor, which it keeps there, empty, under it.</summary>
    private readonly HashSet<string> _docked = [];

    /// <summary>Where each panel drawn the frame before was docked, as <see cref="DockOf"/> says of this one's.</summary>
    private readonly Dictionary<string, uint> _lastDocks = [];
    private bool _gameInMainWindow = true;

    /// <summary>
    /// The Game panel filling the editor, Maximize on Play on, while the game plays: a window of its
    /// own over the panels' dock space, under the menu and its Play, Pause and Step and above the
    /// status line, given the keyboard as it fills it, the game's then. The docked panels are not
    /// drawn meanwhile; Stop, or the toggle, puts them back as they were.
    /// </summary>
    private bool BeginMaximizedGame()
    {
        // Its docked window kept, empty, under it: its tab stays in front in its dock, which would
        // otherwise show another of its tabs once the panels came back.
        ImGui.Begin(Label(Game), ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        ImGui.End();

        ImGuiViewportPtr main = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(main.WorkPos);
        ImGui.SetNextWindowSize(new Vector2(main.WorkSize.X, main.WorkSize.Y - StatusHeight));
        ImGui.SetNextWindowViewport(main.ID);
        if (_focus == Game || _justMaximized)
        {
            if (_focus == Game)
            {
                _focus = null;
            }

            ImGui.SetNextWindowFocus();
        }

        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        bool visible = ImGui.Begin(
            "###Game Maximized",
            ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove |
            ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoSavedSettings |
            ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        ImGui.PopStyleVar(2);

        if (visible)
        {
            _showing.Add(Game);
        }

        _places[Game] = (ImGui.GetWindowPos(), ImGui.GetWindowSize());
        return visible;
    }

    /// <summary>What the Game panel says with no camera of the game's drawing, in the middle of it.</summary>
    private static void NoCameras(Vector2 size)
    {
        const string said = "No cameras rendering";
        Vector2 text = ImGui.CalcTextSize(said);
        Vector2 corner = ImGui.GetCursorPos();

        ImGui.SetCursorPos(corner + Vector2.Max((size - text) * 0.5f, Vector2.Zero));
        Said(said);
    }
}
