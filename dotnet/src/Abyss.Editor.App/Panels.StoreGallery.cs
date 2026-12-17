using System.Numerics;
using Abyss.Core;
using Abyss.DearImGui;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App;

/// <summary>
/// A Store package's gallery in the Package Manager, as its store page shows it: the entry picked large, and every
/// entry small in a row under it to pick from.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>The gallery entry picked, by package; the first where none is.</summary>
    private (string Id, int Entry) _galleryPicked;

    /// <summary>Draws a Store package's gallery, where it has one, and its README under it.</summary>
    private void DrawStoreMedia(PackagesViewModel packages, StoreItem item)
    {
        IReadOnlyList<StoreGalleryEntry> gallery = item.Gallery ?? [];
        if (gallery.Count > 0)
        {
            ImGui.Spacing();
            DrawGallery(packages.Store.Pictures, item.Id, gallery);
        }

        if (item.Readme is { } readme)
        {
            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();
            DrawReadme(readme, packages.Store.Pictures, packages.Visit);
        }
    }

    private void DrawGallery(MediaPictures pictures, string id, IReadOnlyList<StoreGalleryEntry> gallery)
    {
        float em = ImGui.GetFontSize();
        int picked = _galleryPicked.Id == id ? Math.Clamp(_galleryPicked.Entry, 0, gallery.Count - 1) : 0;
        StoreGalleryEntry entry = gallery[picked];

        // The stage: as wide as the window, as tall as a wide picture, the entry fitted into it.
        float width = ImGui.GetContentRegionAvail().X;
        var stage = new Vector2(width, MathF.Round(MathF.Min(width * 9f / 16f, em * 24f)));
        Vector2 min = ImGui.GetCursorScreenPos();
        if (entry.Media is { Kind: StoreMediaKind.Video } video)
        {
            DrawGalleryVideo(pictures, video, min, stage);
        }
        else if (entry.Media is { Kind: StoreMediaKind.Model } model)
        {
            DrawGalleryModel(pictures, model, min, stage);
        }
        else if (entry.Media is { } media)
        {
            ImGui.GetWindowDrawList().AddRectFilled(min, min + stage, ImGui.GetColorU32(ImGuiCol.FrameBg), em * 0.3f);
            DrawGalleryMedia(pictures, media, min, min + stage, large: true);
            ImGui.Dummy(stage);
        }
        else
        {
            DrawGallerySounds(entry.Sounds, stage);
        }

        _packagePlaces["gallery-stage"] = (min, min + stage);
        if (entry.Media?.Caption is { Length: > 0 } caption)
        {
            Wrapped(caption);
        }
        else if (gallery.Any(each => each.Media?.Caption is { Length: > 0 }))
        {
            // The caption's line is kept for every entry once one has a caption, so the tiles stay where they are.
            ImGui.Dummy(new Vector2(0f, ImGui.GetTextLineHeight()));
        }

        if (gallery.Count < 2)
        {
            return;
        }

        // Every entry small, in a row that scrolls across where they do not fit.
        var tile = new Vector2(MathF.Round(em * 6.4f), MathF.Round(em * 3.6f));
        float rowHeight = tile.Y + ImGui.GetStyle().ScrollbarSize + (ImGui.GetStyle().WindowPadding.Y * 2f);
        if (ImGui.BeginChild("##gallery-row", new Vector2(0f, rowHeight), ImGuiChildFlags.None, ImGuiWindowFlags.HorizontalScrollbar))
        {
            for (int index = 0; index < gallery.Count; index++)
            {
                if (index > 0)
                {
                    ImGui.SameLine();
                }

                Vector2 at = ImGui.GetCursorScreenPos();
                ImGui.PushID(index);
                if (ImGui.InvisibleButton("##tile", tile))
                {
                    _galleryPicked = (id, index);
                }

                ImGui.PopID();
                Placed(_packagePlaces, $"gallery:{index}");
                ImDrawListPtr row = ImGui.GetWindowDrawList();
                row.AddRectFilled(at, at + tile, ImGui.GetColorU32(ImGuiCol.FrameBg), em * 0.2f);
                if (gallery[index].Media is { } shown)
                {
                    DrawGalleryMedia(pictures, shown, at, at + tile, large: false);
                }
                else
                {
                    GlyphIn(row, Icons.SpeakerHigh, at, tile, em * 1.4f);
                }

                uint edge = ImGui.GetColorU32(index == picked ? ImGuiCol.ButtonActive : ImGui.IsItemHovered() ? ImGuiCol.ButtonHovered : ImGuiCol.Border);
                row.AddRect(at, at + tile, edge, em * 0.2f, index == picked ? 2f : 1f);
            }
        }

        ImGui.EndChild();
    }

    /// <summary>
    /// Draws the gallery's video on the stage, playing it as it is drawn: its poster until it is played, then its picture
    /// as the engine draws it, a click on which holds it or plays it on; and under it a bar with its button, its time, and
    /// a line a click on which moves it there.
    /// </summary>
    private void DrawGalleryVideo(MediaPictures pictures, StoreMedia media, Vector2 min, Vector2 stage)
    {
        StoreVideo video = _editor.StoreVideo;
        video.Follow(media, StoreVideoTexture);
        _storeVideoFollowed = true;

        float em = ImGui.GetFontSize();
        float line = ImGui.GetFrameHeight();
        float gap = ImGui.GetStyle().ItemSpacing.Y;
        var screen = new Vector2(stage.X, MathF.Max(1f, stage.Y - line - gap));
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(min, min + screen, ImGui.GetColorU32(ImGuiCol.FrameBg), em * 0.3f);
        VideoPreviewStatus status = video.Status;
        if (video.Showing && status.Width > 0 && status.Height > 0)
        {
            float scale = MathF.Min(screen.X / status.Width, screen.Y / status.Height);
            var shown = new Vector2(status.Width * scale, status.Height * scale);
            Vector2 at = min + ((screen - shown) / 2f);
            draw.AddImage((IntPtr)StoreVideoTexture, at, at + shown);
        }
        else
        {
            DrawGalleryMedia(pictures, media, min, min + screen, large: true, video.Fetching || video.Playing ? Icons.CloudArrowDown : Icons.Play);
        }

        if (video.Problem is { } problem)
        {
            DrawStageProblem(draw, problem, min, screen);
        }

        ImGui.SetCursorScreenPos(min);
        if (ImGui.InvisibleButton("##video", screen))
        {
            video.Toggle();
        }

        Placed(_packagePlaces, "video-screen");

        // The bar: its button, its time, and the line along it.
        ImGui.SetCursorScreenPos(new Vector2(min.X, min.Y + screen.Y + gap));
        if (IconButton("store-video-play", video.Playing ? Icons.Pause : Icons.Play, new Vector2(line, line)))
        {
            video.Toggle();
        }

        Placed(_packagePlaces, "video-play");
        double length = status.Length > 0 ? status.Length : media.Duration ?? 0;
        string time = $"{Minutes(status.Time)} / {Minutes(length)}";
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        Said(time);
        ImGui.SameLine();
        float across = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        Vector2 lineMin = ImGui.GetCursorScreenPos();
        if (ImGui.InvisibleButton("##video-seek", new Vector2(across, line)))
        {
            video.Seek((ImGui.GetMousePos().X - lineMin.X) / across);
        }

        Placed(_packagePlaces, "video-seek");
        bool held = ImGui.IsItemActive();
        double played = held ? Math.Clamp((ImGui.GetMousePos().X - lineMin.X) / across, 0f, 1f)
            : length > 0 ? Math.Clamp(status.Time / length, 0, 1) : 0;
        float middle = lineMin.Y + (line / 2f);
        float x = lineMin.X + (float)(played * across);
        float thick = MathF.Max(2f, em * 0.2f);
        draw.AddRectFilled(new Vector2(lineMin.X, middle - (thick / 2f)), new Vector2(lineMin.X + across, middle + (thick / 2f)), ImGui.GetColorU32(ImGuiCol.FrameBg), thick);
        draw.AddRectFilled(new Vector2(lineMin.X, middle - (thick / 2f)), new Vector2(x, middle + (thick / 2f)), ImGui.GetColorU32(WaveColor), thick);
        if (held || ImGui.IsItemHovered())
        {
            draw.AddCircleFilled(new Vector2(x, middle), thick * 2f, ImGui.GetColorU32(ImGuiCol.Text));
        }

        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(stage);
    }

    /// <summary>
    /// Draws the gallery's model on the stage: its poster until it is asked for, then the model as the engine's Package
    /// Manager preview draws it, turned round by a drag over it and moved in and out by the wheel; and under it a bar with
    /// the preview's light and a reset of its view.
    /// </summary>
    private void DrawGalleryModel(MediaPictures pictures, StoreMedia media, Vector2 min, Vector2 stage)
    {
        StoreModel model = _editor.StoreModel;
        model.Follow(media);
        _storeModelFollowed = true;

        float em = ImGui.GetFontSize();
        float line = ImGui.GetFrameHeight();
        float gap = ImGui.GetStyle().ItemSpacing.Y;
        var screen = new Vector2(stage.X, MathF.Max(1f, stage.Y - line - gap));
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(min, min + screen, ImGui.GetColorU32(ImGuiCol.FrameBg), em * 0.3f);
        bool showing = model.Showing;
        if (showing)
        {
            StoreModelView = (screen.X, screen.Y);
            if (StoreModelShown)
            {
                draw.AddImageRounded((IntPtr)StoreModelTexture, min, min + screen, Vector2.Zero, Vector2.One, uint.MaxValue, em * 0.3f);
            }
        }
        else
        {
            DrawGalleryMedia(pictures, media, min, min + screen, large: true, model.Fetching || model.Importing ? Icons.CloudArrowDown : null);
        }

        if (model.Problem is { } problem)
        {
            DrawStageProblem(draw, problem, min, screen);
        }

        ImGui.SetCursorScreenPos(min);
        bool clicked = ImGui.InvisibleButton("##model", screen);
        Placed(_packagePlaces, "model-screen");
        if (!showing)
        {
            if (clicked)
            {
                model.Show();
            }
        }
        else
        {
            if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 0f))
            {
                Vector2 moved = ImGui.GetIO().MouseDelta;
                model.Orbit(moved.X, moved.Y);
            }

            // The wheel the model's alone while over it, not the window's too.
            if (ImGui.IsItemHovered() && ImGui.GetIO().MouseWheel != 0f)
            {
                ImGui.SetItemKeyOwner(ImGuiKey.MouseWheelY);
                model.ZoomBy(ImGui.GetIO().MouseWheel);
            }
        }

        // The bar: the preview's light, and its view put back as it started.
        ImGui.SetCursorScreenPos(new Vector2(min.X, min.Y + screen.Y + gap));
        ImGui.BeginDisabled(!showing);
        var button = new Vector2(line, line);
        bool lit = model.Stage.Lit;
        ImGui.PushStyleColor(ImGuiCol.Button, lit ? ImGui.GetColorU32(ImGuiCol.ButtonActive) : 0u);
        if (IconButton("store-model-light", Icons.Lightbulb, button))
        {
            model.Stage.SwitchLight();
        }

        ImGui.PopStyleColor();
        Placed(_packagePlaces, "model-light");
        Tooltips.ForItem(lit ? "Light on" : "Light off: the studio alone lights it");
        ImGui.SameLine();
        if (IconButton("store-model-reset", Icons.ArrowCounterClockwise, button))
        {
            model.ResetView();
        }

        Placed(_packagePlaces, "model-reset");
        Tooltips.ForItem("Reset the view");
        ImGui.EndDisabled();

        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(stage);
    }

    /// <summary>Says why what is on the stage could not be shown, on a dark box at the foot of its screen.</summary>
    private static void DrawStageProblem(ImDrawListPtr draw, string problem, Vector2 min, Vector2 screen)
    {
        float em = ImGui.GetFontSize();
        float wrap = screen.X - (em * 2f);
        Vector2 said = ImGui.CalcTextSize(problem, false, wrap);
        Vector2 corner = new(min.X + em, min.Y + screen.Y - said.Y - em);
        draw.AddRectFilled(corner - new Vector2(em * 0.4f), corner + said + new Vector2(em * 0.4f), ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 0.7f)), em * 0.2f);
        draw.AddText(ImGui.GetFont(), ImGui.GetFontSize(), corner, ImGui.GetColorU32(WarningColor), problem, wrap);
    }

    /// <summary>Draws a picture, or a video's or model's poster with what it is marked on it, fitted into a box.</summary>
    /// <param name="mark">What a video or model is marked with in place of its own mark; null for its own.</param>
    private void DrawGalleryMedia(MediaPictures pictures, StoreMedia media, Vector2 min, Vector2 max, bool large, string? mark = null)
    {
        float em = ImGui.GetFontSize();
        Vector2 box = max - min;
        PictureSource? source = media.Kind == StoreMediaKind.Picture ? new PictureSource("media:" + media.Id, Url: media.Url)
            : media.Poster is { } poster ? new PictureSource("poster:" + media.Id, Url: poster)
            : null;
        if (source is not null && pictures.Of(source) is { Pixels: not null } read)
        {
            float scale = MathF.Min(box.X / read.Width, box.Y / read.Height);
            if (!large)
            {
                // A tile is filled, its picture's edges cut where it is another shape.
                scale = MathF.Max(box.X / read.Width, box.Y / read.Height);
            }

            var shown = new Vector2(read.Width * scale, read.Height * scale);
            Vector2 at = min + ((box - shown) / 2f);
            ImGui.PushClipRect(min, max, true);
            MediaPicture(source.Key, read, at, at + shown);
            ImGui.PopClipRect();
        }

        mark ??= media.Kind switch
        {
            StoreMediaKind.Video => Icons.Play,
            StoreMediaKind.Model => Icons.Cube,
            _ => null,
        };
        if (mark is not null)
        {
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            float size = large ? em * 2.6f : em * 1.3f;
            Vector2 middle = min + (box / 2f);
            draw.AddCircleFilled(middle, size * 0.75f, ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 0.55f)));
            GlyphIn(draw, mark, min, box, size);
        }
    }

    /// <summary>
    /// Draws the playlist on the stage as the site does, playing it as it is drawn: each sound with its button, its
    /// title, its time and its waveform, a click on which plays it from there.
    /// </summary>
    private void DrawGallerySounds(IReadOnlyList<StoreMedia> sounds, Vector2 stage)
    {
        StoreSounds player = _editor.StoreSounds;
        player.Follow(sounds);
        _storeSoundsFollowed = true;

        float em = ImGui.GetFontSize();
        float rowHeight = MathF.Round(em * 2.8f);
        float pad = MathF.Round(em * 0.6f);
        float button = MathF.Round(em * 1.8f);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ImGui.GetColorU32(ImGuiCol.FrameBg));
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, em * 0.3f);
        bool open = ImGui.BeginChild("##sounds", stage);
        ImGui.PopStyleVar();
        ImGui.PopStyleColor();
        if (open)
        {
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            for (int index = 0; index < sounds.Count; index++)
            {
                StoreMedia sound = sounds[index];
                bool current = sound.Id == player.Current?.Id;
                Vector2 row = ImGui.GetCursorScreenPos();
                float width = ImGui.GetContentRegionAvail().X;
                if (current)
                {
                    draw.AddRectFilled(row, row + new Vector2(width, rowHeight), ImGui.GetColorU32(ImGuiCol.Header), em * 0.2f);
                }

                ImGui.PushID(index);
                ImGui.SetCursorScreenPos(row + new Vector2(pad, MathF.Round((rowHeight - button) / 2f)));
                bool playing = current && player.Playing;
                ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, button / 2f);
                if (IconButton($"store-sound:{index}", playing ? Icons.Pause : Icons.Play, new Vector2(button, button)))
                {
                    player.Toggle(sound);
                }

                ImGui.PopStyleVar();
                Placed(_packagePlaces, $"sound:{index}");

                // Its title, and under it its time, or why it could not be played.
                float textX = row.X + pad + button + pad;
                float textWidth = MathF.Min(em * 12f, MathF.Max(em * 4f, (width * 0.35f) - textX + row.X));
                float lineY = row.Y + MathF.Round((rowHeight - (ImGui.GetTextLineHeight() * 2f)) / 2f);
                ImGui.PushClipRect(new Vector2(textX, row.Y), new Vector2(textX + textWidth, row.Y + rowHeight), true);
                draw.AddText(new Vector2(textX, lineY), ImGui.GetColorU32(ImGuiCol.Text), sound.Caption is { Length: > 0 } caption ? caption : "Untitled");
                double length = sound.Duration ?? 0;
                string? problem = player.ProblemOf(sound);
                string time = current && player.Position > 0 ? $"{Minutes(player.Position)} / {Minutes(length)}" : Minutes(length);
                draw.AddText(
                    new Vector2(textX, lineY + ImGui.GetTextLineHeight()),
                    problem is null ? ImGui.GetColorU32(ImGuiCol.TextDisabled) : ImGui.GetColorU32(WarningColor),
                    problem ?? (current && player.Fetching ? $"{time}  {Icons.CloudArrowDown}" : time));
                ImGui.PopClipRect();

                // Its waveform, what has played of it lit, a click on it playing it from there.
                float waveX = textX + textWidth + pad;
                var wave = new Vector2(row.X + width - pad - waveX, rowHeight - pad);
                if (wave.X > em)
                {
                    Vector2 waveMin = new(waveX, row.Y + (pad / 2f));
                    ImGui.SetCursorScreenPos(waveMin);
                    if (ImGui.InvisibleButton("##wave", wave))
                    {
                        player.Seek(sound, (ImGui.GetMousePos().X - waveMin.X) / wave.X);
                    }

                    if (ImGui.IsItemHovered())
                    {
                        ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                    }

                    Placed(_packagePlaces, $"sound-wave:{index}");
                    double played = current && length > 0 ? player.Position / length : 0;
                    DrawWaveBars(draw, sound.Waveform, waveMin, wave, played);
                }

                ImGui.PopID();
                ImGui.SetCursorScreenPos(row);
                ImGui.Dummy(new Vector2(width, rowHeight));
            }
        }

        ImGui.EndChild();
    }

    /// <summary>Draws a sound's loudness as bars across a box, those of the first <paramref name="played"/> of it lit.</summary>
    private static void DrawWaveBars(ImDrawListPtr draw, IReadOnlyList<byte> peaks, Vector2 min, Vector2 size, double played)
    {
        float middle = min.Y + (size.Y / 2f);
        uint lit = ImGui.GetColorU32(WaveColor);
        uint unlit = ImGui.GetColorU32(ImGuiCol.TextDisabled);
        if (peaks.Count == 0)
        {
            draw.AddLine(new Vector2(min.X, middle), new Vector2(min.X + size.X, middle), unlit);
            return;
        }

        int bars = Math.Clamp((int)(size.X / 3f), 1, peaks.Count);
        float step = size.X / bars;
        float wide = MathF.Max(1f, step - 1f);
        for (int bar = 0; bar < bars; bar++)
        {
            int from = bar * peaks.Count / bars;
            int to = Math.Max(from + 1, (bar + 1) * peaks.Count / bars);
            int peak = 0;
            for (int at = from; at < to; at++)
            {
                peak = Math.Max(peak, peaks[at]);
            }

            float half = MathF.Max(1f, peak / 255f * size.Y / 2f);
            float x = min.X + (bar * step);
            draw.AddRectFilled(new Vector2(x, middle - half), new Vector2(x + wide, middle + half), (bar + 0.5) / bars <= played ? lit : unlit);
        }
    }

    /// <summary>A length as the store writes one: <c>1:05</c>, <c>1:02:05</c> past an hour.</summary>
    private static string Minutes(double seconds) => TimeSpan.FromSeconds(Math.Max(0, Math.Floor(seconds)))
        .ToString(seconds >= 3600 ? @"h\:mm\:ss" : @"m\:ss", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Draws an icon in the middle of a box, at <paramref name="size"/>.</summary>
    private static void GlyphIn(ImDrawListPtr draw, string icon, Vector2 min, Vector2 box, float size)
    {
        ImFontPtr font = ImGui.GetFont();
        Vector2 measured = font.CalcTextSizeA(size, float.MaxValue, 0f, icon);
        draw.AddText(font, size, min + ((box - measured) / 2f), ImGui.GetColorU32(ImGuiCol.Text), icon);
    }
}
