using System.Globalization;
using System.Numerics;
using Abyss.Core.Scenes;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App;

/// <summary>
/// A color in the Inspector: its swatch and the color picker it opens.
/// </summary>
internal sealed partial class Panels
{
    // -------------------------------------------------------------------------------------------
    // Colors
    // -------------------------------------------------------------------------------------------

    /// <summary>What Dear ImGui calls the picker's popup, inside the color's own row.</summary>
    private const string PickerPopup = "##picker";

    /// <summary>
    /// How wide the picker is, in logical pixels.
    /// </summary>
    private const float PickerWidth = 270f;

    /// <summary>How wide the hue bar beside the square is.</summary>
    private const float HueBarWidth = 18f;

    /// <summary>How wide a slider's letter is, before its track.</summary>
    private const float ChannelNameWidth = 16f;

    /// <summary>How wide a slider's number is, after its track.</summary>
    private const float ChannelValueWidth = 56f;

    /// <summary>
    /// How many cells a gradient is drawn in, each corner of each in its exact color.
    /// </summary>
    /// <remarks>
    /// The engine blends the colors across a triangle as light adds up, not as a person sees
    /// them (<c>rust/crates/abyss-core/src/paint.rs:50-56</c>), so one rectangle from white to red
    /// would be lighter in the middle than the color it stands for there. Sixteen cells a side
    /// keep every point within a sixteenth of its own color.
    /// </remarks>
    private const int GradientCells = 16;

    /// <summary>The names of <see cref="ColorSliders"/>, as the picker writes them.</summary>
    private static readonly (ColorSliders Sliders, string Name)[] SliderNames =
    [
        (ColorSliders.Rgb255, "RGB 0-255"),
        (ColorSliders.Rgb1, "RGB 0-1.0"),
        (ColorSliders.Hsv, "HSV"),
    ];

    /// <summary>
    /// A color, as a row: its name, and a swatch, which a click opens the picker under.
    /// </summary>
    /// <remarks>
    /// The pointer resting on the swatch shows the color in hexadecimal, its alpha and intensity.
    /// </remarks>
    /// <param name="color">The color.</param>
    /// <param name="label">What the row is called, where it is not the color's own name as words: a tuple's lone color, <c>0</c>, is Color.</param>
    private void DrawColor(ColorViewModel color, string? label = null)
    {
        bool animated = color.Animated;
        float from = Animated(animated);
        ImGui.PushID(color.Name);
        ImGui.BeginDisabled(color.Computed);

        string written = label ?? Words.Of(color.Name);
        float width = Named(written, color.Tooltip, code: color.Name);
        Copies(color);
        Vector2 min = ImGui.GetCursorScreenPos();
        Vector2 max = min + new Vector2(width, ImGui.GetFrameHeight());

        bool clicked = ImGui.InvisibleButton("##swatch", max - min);
        _inspectorPlaces[$"swatch:{written}"] = (min, max);
        Copies(color);
        Swatch(ImGui.GetWindowDrawList(), min, max, color.Value, color.ShowsAlpha, color.Hdr, color.Mixed);
        Tooltips.ForItem(color.Mixed ? MixedTip : Described(color.Value, color.ShowsAlpha, color.Hdr));

        // The bar down the row's edge ends with the swatch, the picker under it left as it is.
        Animated(animated, from);
        if (clicked && !color.Computed)
        {
            _picker?.Close();
            _picker = new ColorPickerViewModel(color, color.Hdr ? _hdrSliders : _sliders);
            ImGui.OpenPopup(PickerPopup);
        }

        if (_picker is { } picker && ReferenceEquals(picker.Color, color))
        {
            DrawPicker(picker, (min, max));
        }

        ImGui.EndDisabled();
        ImGui.PopID();
    }

    /// <summary>What the pointer resting on a swatch shows: the color in hexadecimal, its alpha and its intensity.</summary>
    private static string Described(LinearColor color, bool alpha, bool hdr)
    {
        (double r, double g, double b, double intensity) = ColorSpace.Split(color);
        string text = "#" + ColorSpace.Hex(r, g, b);

        if (alpha)
        {
            text += string.Create(CultureInfo.InvariantCulture, $"  alpha {color.A:0.00}");
        }

        if (hdr)
        {
            text += string.Create(CultureInfo.InvariantCulture, $"  intensity {intensity:0.00}");
        }

        return text;
    }

    /// <summary>
    /// A swatch: the color; its alpha as a white bar along a black one at the bottom; and for an
    /// HDR color, the ordinary color it is brightened from at both ends, and HDR written on it.
    /// </summary>
    /// <remarks>
    /// The bar is a fifth of the swatch high, between 2 and 20 pixels, and the thirds at the ends
    /// shade into the ordinary color when the color is brighter than it. A color the entities
    /// picked differ in is a light gray with the dash on it, and no bar.
    /// </remarks>
    private static void Swatch(ImDrawListPtr draw, Vector2 min, Vector2 max, LinearColor color, bool alpha, bool hdr, bool mixed = false)
    {
        if (mixed)
        {
            draw.AddRectFilled(min, max, Paint((0.82, 0.82, 0.82)));
            Vector2 dash = ImGui.CalcTextSize(Mixed);
            draw.AddText(((min + max) / 2f) - (dash / 2f), 0x80000000u, Mixed);
            draw.AddRect(min, max, ImGui.GetColorU32(ImGuiCol.Border));
            return;
        }

        uint full = Paint(ColorSpace.Shown(color));
        draw.AddRectFilled(min, max, full);

        if (hdr)
        {
            (double r, double g, double b, double intensity) = ColorSpace.Split(color);
            if (intensity > 0)
            {
                uint plain = Paint((r, g, b));
                float third = (max.X - min.X) / 3f;
                draw.AddRectFilledMultiColor(min, new Vector2(min.X + third, max.Y), plain, full, full, plain);
                draw.AddRectFilledMultiColor(new Vector2(max.X - third, min.Y), max, full, plain, plain, full);
            }
        }

        if (alpha)
        {
            float bar = Math.Clamp((max.Y - min.Y) * 0.2f, 2f, 20f);
            float along = (max.X - min.X) * (float)Math.Clamp(color.A, 0, 1);
            draw.AddRectFilled(new Vector2(min.X, max.Y - bar), max, Paint((0, 0, 0)));
            draw.AddRectFilled(new Vector2(min.X, max.Y - bar), new Vector2(min.X + along, max.Y), Paint((1, 1, 1)));
        }

        if (hdr)
        {
            const string label = "HDR";
            float size = ImGui.GetFontSize() * 0.7f;
            Vector2 text = ImGui.CalcTextSize(label) * 0.7f;
            Vector2 at = ((min + max) / 2f) - (text / 2f);
            draw.AddText(ImGui.GetFont(), size, at, ImGui.GetColorU32(ImGuiCol.TextDisabled), label);
        }

        draw.AddRect(min, max, ImGui.GetColorU32(ImGuiCol.Border));
    }

    /// <summary>A color as a person sees it, in what the library draws with, faded as a grayed row is.</summary>
    private static uint Paint((double R, double G, double B) color) =>
        ImGui.GetColorU32(new Vector4((float)color.R, (float)color.G, (float)color.B, 1f));

    /// <summary>
    /// The color picker, under the swatch it was opened from; see <see cref="ColorPickerViewModel"/>.
    /// </summary>
    /// <remarks>
    /// A popup inside the window it opened from, placed like the Add Component list: below the swatch
    /// when there is room and above it otherwise, since one reaching past the window gets a window of its
    /// own. A click elsewhere or Enter keeps the chosen color, and Escape restores the starting one, except
    /// while the hexadecimal or a number is being typed, where Escape and Enter belong to the box.
    /// </remarks>
    private unsafe void DrawPicker(ColorPickerViewModel picker, (Vector2 Min, Vector2 Max) swatch)
    {
        ImGuiStylePtr style = ImGui.GetStyle();
        float inner = PickerWidth - (style.WindowPadding.X * 2f);
        float line = ImGui.GetFrameHeight();
        float gap = style.ItemSpacing.Y;
        float square = inner - HueBarWidth - style.ItemSpacing.X;
        int rows = 1 + 1 + 3 + (picker.ShowsAlpha ? 1 : 0) + 1 + (picker.Hdr ? 2 : 0);
        float height = (style.WindowPadding.Y * 2f) + square + gap + (rows * (line + gap));

        const float margin = 8f;
        ImGuiViewportPtr viewport = ImGui.GetWindowViewport();
        float bottom = viewport.WorkPos.Y + viewport.WorkSize.Y - margin;
        float right = viewport.WorkPos.X + viewport.WorkSize.X - margin;
        float below = swatch.Max.Y + 2f;
        float top = below + height <= bottom ? below : MathF.Max(viewport.WorkPos.Y, swatch.Min.Y - 2f - height);
        float left = MathF.Max(viewport.WorkPos.X, MathF.Min(swatch.Min.X, right - PickerWidth));

        // Escape and Enter are the popup's, and the library closes it itself only for a click somewhere
        // else, which keeps what was picked. Enter is read before it; Escape inside it, as the popup on
        // top hears it first (Popups.Escaped).
        bool typing = ImGui.GetIO().WantTextInput;
        bool done = !typing && (ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false));

        ImGui.SetNextWindowPos(new Vector2(left, top), ImGuiCond.Appearing);

        if (!ImGui.BeginPopup(PickerPopup))
        {
            picker.Close();
            _picker = null;
            return;
        }

        _pickerDrawn = true;

        bool cancel = !typing && Popups.Escaped();
        if (!picker.Open || cancel || done)
        {
            picker.Close(keep: !cancel);
            _picker = null;
            ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
            return;
        }

        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        Vector2 mouse = ImGui.GetIO().MousePos;

        // The color it opened with, which a click puts back, and the color now.
        Vector2 was = ImGui.GetCursorScreenPos();
        var half = new Vector2(inner / 2f, line);
        if (ImGui.InvisibleButton("##was", half))
        {
            picker.Reset();
        }

        Tooltips.ForItem("The color it opened with: click to put it back");
        Swatch(draw, was, was + half, picker.Original, picker.ShowsAlpha, hdr: false);
        ImGui.SameLine(0f, 0f);
        Vector2 now = ImGui.GetCursorScreenPos();
        ImGui.Dummy(half);
        Swatch(draw, now, now + half, picker.Color.Value, picker.ShowsAlpha, hdr: false);

        // Saturation across the square and value up it, and the hue beside it, top to bottom.
        Vector2 field = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##square", new Vector2(square, square));
        if (ImGui.IsItemActive())
        {
            picker.SetHsv(picker.Hue, (mouse.X - field.X) / square, 1f - ((mouse.Y - field.Y) / square));
        }

        Grid(draw, field, new Vector2(square, square), (across, down) => ColorSpace.FromHsv(picker.Hue, across, 1 - down), GradientCells, GradientCells);
        Vector2 spot = field + new Vector2((float)picker.Saturation * square, (float)(1 - picker.Value) * square);
        uint ring = picker.Value > 0.5 ? Paint((0, 0, 0)) : Paint((1, 1, 1));
        draw.AddCircle(spot, 5f, ring, 0, 1.5f);

        ImGui.SameLine(0f, style.ItemSpacing.X);
        Vector2 bar = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##hue", new Vector2(HueBarWidth, square));
        if (ImGui.IsItemActive())
        {
            // Kept just short of the bottom, which is red again, so the bar's two ends are not one hue.
            picker.SetHsv(Math.Min(Math.Clamp((mouse.Y - bar.Y) / square, 0, 1), 1 - 1e-9), picker.Saturation, picker.Value);
        }

        Grid(draw, bar, new Vector2(HueBarWidth, square), (_, down) => ColorSpace.FromHsv(down, 1, 1), 1, 36);
        float mark = bar.Y + ((float)picker.Hue * square);
        draw.AddRect(new Vector2(bar.X - 1f, mark - 2f), new Vector2(bar.X + HueBarWidth + 1f, mark + 2f), Paint((1, 1, 1)), 0f, 2f, ImDrawFlags.None);

        // What the sliders are, at the right.
        const float modeWidth = 120f;
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + inner - modeWidth);
        ImGui.SetNextItemWidth(modeWidth);
        if (ImGui.BeginCombo("##sliders", SliderNames.First(each => each.Sliders == picker.Sliders).Name))
        {
            foreach ((ColorSliders sliders, string name) in SliderNames)
            {
                if (Buttons.Selectable(name, sliders == picker.Sliders))
                {
                    picker.Sliders = sliders;
                    if (picker.Hdr)
                    {
                        _hdrSliders = sliders;
                    }
                    else
                    {
                        _sliders = sliders;
                    }
                }
            }

            ImGui.EndCombo();
        }

        // The sliders, each over what it would make the color along it.
        var tracks = new List<(Vector2 Min, Vector2 Max)>();
        float track = inner - ChannelNameWidth - ChannelValueWidth - (style.ItemSpacing.X * 2f);

        for (int channel = 0; channel < (picker.ShowsAlpha ? 4 : 3); channel++)
        {
            ImGui.PushID(channel);
            Vector2 start = ImGui.GetCursorScreenPos();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(picker.Channels[channel]);
            ImGui.SameLine(0f, 0f);
            ImGui.SetCursorScreenPos(new Vector2(start.X + ChannelNameWidth + style.ItemSpacing.X, start.Y));

            Vector2 from = ImGui.GetCursorScreenPos();
            ImGui.InvisibleButton("##track", new Vector2(track, line));
            if (ImGui.IsItemActive())
            {
                picker.SetChannel(channel, Math.Clamp((mouse.X - from.X) / track, 0, 1) * picker.Most(channel));
            }

            float inset = line * 0.2f;
            Vector2 low = from + new Vector2(0f, inset);
            var size = new Vector2(track, line - (inset * 2f));
            tracks.Add((low, low + size));

            if (channel == 3)
            {
                Checker(draw, low, low + size);
                (double r, double g, double b) = (picker.Red, picker.Green, picker.Blue);
                draw.AddRectFilledMultiColor(
                    low,
                    low + size,
                    ImGui.GetColorU32(new Vector4((float)r, (float)g, (float)b, 0f)),
                    Paint((r, g, b)),
                    Paint((r, g, b)),
                    ImGui.GetColorU32(new Vector4((float)r, (float)g, (float)b, 0f)));
            }
            else
            {
                int at = channel;
                Grid(draw, low, size, (across, _) => picker.Along(at, across), GradientCells, 1);
            }

            float knob = low.X + ((float)picker.Fraction(channel) * track);
            draw.AddRectFilled(new Vector2(knob - 2f, from.Y + 1f), new Vector2(knob + 2f, from.Y + line - 1f), Paint((1, 1, 1)));
            draw.AddRect(new Vector2(knob - 2f, from.Y + 1f), new Vector2(knob + 2f, from.Y + line - 1f), Paint((0, 0, 0)));

            ImGui.SameLine(0f, style.ItemSpacing.X);
            ImGui.SetNextItemWidth(ChannelValueWidth);
            double value = picker.Channel(channel);
            double least = 0;
            double most = picker.Most(channel);
            string format = picker.Sliders == ColorSliders.Rgb1 ? "%.3f" : "%.0f";
            if (Drags.Scalar("##value", ImGuiDataType.Double, (IntPtr)(&value), (float)(most / 255), (IntPtr)(&least), (IntPtr)(&most), format, ImGuiSliderFlags.AlwaysClamp))
            {
                picker.SetChannel(channel, value);
            }

            ImGui.PopID();
        }

        // The ordinary color in hexadecimal, taken when its box is left or Enter is pressed.
        const float hexWidth = 96f;
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Hexadecimal");
        ImGui.SameLine(0f, 0f);
        ImGui.SetCursorPosX(ImGui.GetCursorStartPos().X + inner - hexWidth);
        ImGui.SetNextItemWidth(hexWidth);
        string hex = _hexTyping ? _hexDraft : picker.Hex;
        if (ImGui.InputText("##hex", ref hex, 10, ImGuiInputTextFlags.CharsHexadecimal | ImGuiInputTextFlags.CharsUppercase | ImGuiInputTextFlags.AutoSelectAll))
        {
            _hexDraft = hex;
        }

        if (ImGui.IsItemActivated())
        {
            _hexDraft = picker.Hex;
        }

        _hexTyping = ImGui.IsItemActive();
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            picker.SetHex(_hexDraft);
        }

        var stops = new List<(Vector2 Min, Vector2 Max)>();

        if (picker.Hdr)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Intensity");
            ImGui.SameLine();
            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
            double intensity = picker.Intensity;
            double lowest = -picker.Reach;
            double highest = picker.Reach;
            if (ImGui.SliderScalar("##intensity", ImGuiDataType.Double, (IntPtr)(&intensity), (IntPtr)(&lowest), (IntPtr)(&highest), "%.2f"))
            {
                picker.SetIntensity(intensity);
            }

            Tooltips.ForItem("How many stops brighter than the color above: each doubles its light. Ctrl+click to type one past the ends.");

            // Five swatches, a stop or two either side: a click moves the intensity by as many.
            float each = MathF.Min(44f, inner / 5f);
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ((inner - (each * 5f)) / 2f));
            for (int stop = -2; stop <= 2; stop++)
            {
                ImGui.PushID(stop);
                if (stop > -2)
                {
                    ImGui.SameLine(0f, 0f);
                }

                Vector2 cell = ImGui.GetCursorScreenPos();
                if (ImGui.InvisibleButton("##stop", new Vector2(each, line)))
                {
                    picker.Step(stop);
                }

                (double r, double g, double b) = ColorSpace.Shown(picker.Stop(stop));
                draw.AddRectFilled(cell, cell + new Vector2(each, line), Paint((r, g, b)));
                bool light = (0.299 * r) + (0.587 * g) + (0.114 * b) >= 0.5;
                if (stop != 0)
                {
                    string label = stop > 0 ? $"+{stop}" : stop.ToString(CultureInfo.InvariantCulture);
                    Vector2 text = ImGui.CalcTextSize(label);
                    draw.AddText(cell + ((new Vector2(each, line) - text) / 2f), light ? Paint((0, 0, 0)) : Paint((1, 1, 1)), label);
                }
                else
                {
                    draw.AddRect(cell, cell + new Vector2(each, line), light ? Paint((0, 0, 0)) : Paint((1, 1, 1)), 0f, 2f, ImDrawFlags.None);
                }

                stops.Add((cell, cell + new Vector2(each, line)));
                ImGui.PopID();
            }
        }

        PickerDrawn = new PickerDrawing(swatch, (was, was + half), (field, field + new Vector2(square, square)), (bar, bar + new Vector2(HueBarWidth, square)), tracks, stops);
        ImGui.EndPopup();
    }

    /// <summary>Paints a rectangle as a grid of cells, each corner of each in the color a function gives it there.</summary>
    /// <param name="draw">What to paint on.</param>
    /// <param name="min">The rectangle's top left.</param>
    /// <param name="size">Its size.</param>
    /// <param name="at">The color a person sees, from how far across and how far down, each from 0 to 1.</param>
    /// <param name="across">How many cells across.</param>
    /// <param name="down">How many cells down.</param>
    private static void Grid(ImDrawListPtr draw, Vector2 min, Vector2 size, Func<double, double, (double R, double G, double B)> at, int across, int down)
    {
        for (int column = 0; column < across; column++)
        {
            for (int row = 0; row < down; row++)
            {
                double left = (double)column / across;
                double right = (double)(column + 1) / across;
                double top = (double)row / down;
                double under = (double)(row + 1) / down;

                draw.AddRectFilledMultiColor(
                    min + new Vector2((float)left * size.X, (float)top * size.Y),
                    min + new Vector2((float)right * size.X, (float)under * size.Y),
                    Paint(at(left, top)),
                    Paint(at(right, top)),
                    Paint(at(right, under)),
                    Paint(at(left, under)));
            }
        }
    }

    /// <summary>A light and dark checkerboard, behind what can be seen through.</summary>
    private static void Checker(ImDrawListPtr draw, Vector2 min, Vector2 max)
    {
        const float cell = 5f;
        draw.AddRectFilled(min, max, Paint((0.9, 0.9, 0.9)));

        for (float y = min.Y; y < max.Y; y += cell)
        {
            for (float x = min.X + ((int)((y - min.Y) / cell) % 2 * cell); x < max.X; x += cell * 2f)
            {
                draw.AddRectFilled(new Vector2(x, y), new Vector2(MathF.Min(x + cell, max.X), MathF.Min(y + cell, max.Y)), Paint((0.7, 0.7, 0.7)));
            }
        }
    }

    /// <summary>Where the picker drew its parts last frame, for the tests.</summary>
    /// <param name="Swatch">The swatch it was opened from.</param>
    /// <param name="Was">The color it opened with, which a click puts back.</param>
    /// <param name="Square">Saturation across and value up.</param>
    /// <param name="Hue">The hue bar.</param>
    /// <param name="Tracks">Each slider's track, in order.</param>
    /// <param name="Stops">An HDR color's five swatches, from -2 to +2; empty for another.</param>
    internal sealed record PickerDrawing(
        (Vector2 Min, Vector2 Max) Swatch,
        (Vector2 Min, Vector2 Max) Was,
        (Vector2 Min, Vector2 Max) Square,
        (Vector2 Min, Vector2 Max) Hue,
        IReadOnlyList<(Vector2 Min, Vector2 Max)> Tracks,
        IReadOnlyList<(Vector2 Min, Vector2 Max)> Stops);
}
