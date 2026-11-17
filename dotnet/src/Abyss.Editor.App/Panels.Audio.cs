using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>
/// The Audio panel: the game's buses as a mixer's strips, their effects, and their meters.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>How wide a bus's strip in the Audio panel is, in logical pixels.</summary>
    private const float StripWidth = 132f;

    /// <summary>How wide a bus's fader is, and each of its meters.</summary>
    private const float FaderWidth = 22f;

    private const float MeterWidth = 6f;

    /// <summary>A bus's strip, its border, and Master's.</summary>
    private static readonly Vector4 StripColor = new(0x1d / 255f, 0x21 / 255f, 0x29 / 255f, 1f);

    private static readonly Vector4 StripBorder = new(0x2c / 255f, 0x32 / 255f, 0x3d / 255f, 1f);

    private static readonly Vector4 MasterBorder = new(0x3a / 255f, 0x42 / 255f, 0x56 / 255f, 1f);

    /// <summary>Solo lit, and its letter; Mute lit, and its.</summary>
    private static readonly Vector4 SoloColor = new(0xb9 / 255f, 0xa1 / 255f, 0x3e / 255f, 1f);

    private static readonly Vector4 SoloText = new(0x11 / 255f, 0x11 / 255f, 0x11 / 255f, 1f);

    private static readonly Vector4 MuteColor = new(0xc0 / 255f, 0x56 / 255f, 0x4a / 255f, 1f);

    /// <summary>Bypass lit: the preview's blue.</summary>
    private static readonly Vector4 BypassColor = new(0x5d / 255f, 0x7d / 255f, 0xb0 / 255f, 1f);

    /// <summary>A bus's timer lit, its sounds following the game's time scale: teal.</summary>
    private static readonly Vector4 TimeScaleColor = new(0x3e / 255f, 0x9c / 255f, 0x8f / 255f, 1f);

    /// <summary>A meter's well, and its green, yellow and red from the bottom up.</summary>
    private static readonly Vector4 MeterWell = new(0x26 / 255f, 0x2b / 255f, 0x35 / 255f, 1f);

    internal static readonly Vector4 MeterGreen = new(0x4c / 255f, 0xaf / 255f, 0x6a / 255f, 1f);

    private static readonly Vector4 MeterYellow = new(0xd8 / 255f, 0xc0 / 255f, 0x4a / 255f, 1f);

    private static readonly Vector4 MeterRed = new(0xd0 / 255f, 0x50 / 255f, 0x3e / 255f, 1f);

    /// <summary>
    /// Where each thing of the Audio panel was during the last frame drawn — <c>strip:</c>,
    /// <c>name:</c>, <c>solo:</c>, <c>mute:</c>, <c>fader:</c> and <c>send:</c> and a bus's identity,
    /// and <c>add-bus</c> — for the tests.
    /// </summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _audioPlaces = [];

    /// <summary>Where something of the Audio panel was during the last frame drawn; see <see cref="_audioPlaces"/>.</summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfAudioItem(string key) =>
        _audioPlaces.TryGetValue(key, out (Vector2 Min, Vector2 Max) place) ? place : null;

    /// <summary>Keeps where the last item of the Audio panel was, under <paramref name="key"/>.</summary>
    private void AudioPlace(string key, ulong bus) =>
        _audioPlaces[string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{key}:{bus}")] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

    /// <summary>
    /// The Audio panel: the game's mix, a strip for each bus side by side, Master first, and Add Bus
    /// after them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A strip</b> is the bus's name, which a click on lets be typed over; S to solo it and M to
    /// mute it; its fader, from -80 to +6 decibels, and beside it a meter of each channel of what
    /// leaves it; the fader's reading; and the bus it sends to, Master's to the speakers. A right
    /// click on it offers Reset Volume and Delete Bus.
    /// </para>
    /// <para>
    /// Everything is written to <c>settings/audio.json</c> as it is finished and heard as it changes;
    /// see <see cref="AudioMixViewModel"/>. A panel the layout file never heard of joins the Logs
    /// panel's dock, as the Logs panel joins the Project panel's.
    /// </para>
    /// </remarks>
    private unsafe void DrawAudio()
    {
        AudioMixViewModel mix = _editor.Mix;
        _audioPlaces.Clear();

        if (!IsOpen(Audio))
        {
            return;
        }

        if (_logsDock != 0)
        {
            ImGui.SetNextWindowDockID(_logsDock, ImGuiCond.FirstUseEver);
        }

        if (!BeginPanel(Audio))
        {
            ImGui.End();
            return;
        }

        mix.Listen();
        mix.Advance(ImGui.GetIO().DeltaTime);

        // A drag of an effect let go of anywhere but on its list is over.
        if (ImGui.GetDragDropPayload().NativePtr == null)
        {
            _draggingEffect = null;
        }

        if (mix.Problem is { } problem)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
            ImGui.PushTextWrapPos(0f);
            ImGui.TextUnformatted(problem);
            ImGui.PopTextWrapPos();
            ImGui.PopStyleColor();
        }

        ImGui.BeginChild("##buses", Vector2.Zero, ImGuiChildFlags.None, ImGuiWindowFlags.HorizontalScrollbar);
        float height = ImGui.GetContentRegionAvail().Y;
        bool fixedMix = mix.WhyNot is not null;

        // A copy, which a strip changing the mix leaves as it is.
        foreach (AudioBus bus in mix.Buses.ToArray())
        {
            DrawBus(mix, bus, height, fixedMix);
            ImGui.SameLine();
        }

        // Add Bus after the last strip, half way down it.
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + ((height - ImGui.GetFrameHeight()) / 2f));
        ImGui.BeginDisabled(fixedMix);
        if (Buttons.Text($"{Icons.Plus} Add Bus"))
        {
            mix.Add();
        }

        _audioPlaces["add-bus"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(mix.WhyNot ?? "A bus after the others, sending to Master");
        ImGui.EndDisabled();

        ImGui.EndChild();
        ImGui.End();
    }

    /// <summary>One bus's strip in the Audio panel; see <see cref="DrawAudio"/>.</summary>
    private void DrawBus(AudioMixViewModel mix, AudioBus bus, float height, bool fixedMix)
    {
        bool master = bus.Id == AudioMix.Master;
        ImGui.PushID(unchecked((int)bus.Id));
        ImGui.PushStyleColor(ImGuiCol.ChildBg, StripColor);
        ImGui.PushStyleColor(ImGuiCol.Border, master ? MasterBorder : StripBorder);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 4f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(6f, 6f));
        ImGui.BeginChild("##strip", new Vector2(StripWidth, height), ImGuiChildFlags.Borders | ImGuiChildFlags.AlwaysUseWindowPadding);
        ImGui.PopStyleVar(2);
        ImGui.PopStyleColor(2);
        _audioPlaces[string.Create(System.Globalization.CultureInfo.InvariantCulture, $"strip:{bus.Id}")] = (ImGui.GetWindowPos(), ImGui.GetWindowPos() + ImGui.GetWindowSize());

        float inner = ImGui.GetContentRegionAvail().X;
        ImGui.BeginDisabled(fixedMix);

        // Its name, a click on which lets it be typed over; Master's is always Master.
        if (_busDraft is { } draft && draft.Bus == bus.Id)
        {
            string text = draft.Text;
            if (!_busDraftFocused)
            {
                ImGui.SetKeyboardFocusHere();
                _busDraftFocused = true;
            }

            ImGui.SetNextItemWidth(inner);
            if (ImGui.InputText("##name", ref text, 64))
            {
                _busDraft = (bus.Id, text);
            }

            AudioPlace("name", bus.Id);

            // Let go of, it is the bus's name; Escape has put back what it was, which changes nothing.
            if (ImGui.IsItemDeactivated())
            {
                mix.Rename(bus.Id, text);
                _busDraft = null;
            }
        }
        else
        {
            if (Buttons.Text($"{bus.Name}##name", new Vector2(inner, 0f)) && !master)
            {
                _busDraft = (bus.Id, bus.Name);
                _busDraftFocused = false;
            }

            AudioPlace("name", bus.Id);

            Tooltips.ForItem(master ? "Master: every bus is heard through it, on its way to the speakers" : "Click to rename it: a game's code plays on it by its name");
        }

        // Solo, Mute and Bypass, and + to add an effect, side by side in the middle.
        Vector2 letter = new(24f, ImGui.GetFrameHeight());
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ((inner - (letter.X * 4f) - (ImGui.GetStyle().ItemSpacing.X * 3f)) / 2f));
        if (Lit("S", bus.Solo, SoloColor, SoloText, letter, bus.Solo ? "Solo: hear the other buses again" : "Solo: hear this bus alone, and what it is heard through"))
        {
            mix.SetSolo(bus.Id, !bus.Solo);
        }

        AudioPlace("solo", bus.Id);
        ImGui.SameLine();
        if (Lit("M", bus.Mute, MuteColor, Vector4.One, letter, bus.Mute ? "Mute: hear it again" : "Mute: silence it"))
        {
            mix.SetMute(bus.Id, !bus.Mute);
        }

        AudioPlace("mute", bus.Id);
        ImGui.SameLine();
        if (Lit("B", bus.Bypass, BypassColor, Vector4.One, letter, bus.Bypass ? "Bypass: hear its effects again" : "Bypass: hear it without its effects"))
        {
            mix.SetBypass(bus.Id, !bus.Bypass);
        }

        AudioPlace("bypass", bus.Id);
        ImGui.SameLine();
        if (IconButton("add-effect", Icons.Plus, letter))
        {
            ImGui.OpenPopup("##add-effect-menu");
        }

        AudioPlace("add-effect", bus.Id);
        Tooltips.ForItem("Add Effect: one at the bottom of its list; its effects run in order, before its fader");
        if (ImGui.BeginPopup("##add-effect-menu"))
        {
            Dim("Add Effect");
            foreach (BusEffectType type in BusEffects.All)
            {
                if (Buttons.MenuItem(type.Name))
                {
                    mix.AddEffect(bus.Id, type.Kind);
                }

                AudioPlace($"add-effect:{type.Key}", bus.Id);
            }

            ImGui.EndPopup();
        }

        // Its fader and its meters, as tall as the strip leaves under them its reading, its effects
        // — four at most, the rest scrolled to — and where it sends.
        float row = ImGui.GetFrameHeight();
        float gap = ImGui.GetStyle().ItemSpacing.Y;
        int listed = Math.Min(bus.Effects.Count, 4);
        float list = listed == 0 ? 0f : (listed * (row + gap)) - gap;
        float below = ImGui.GetTextLineHeightWithSpacing() + (list > 0f ? list + gap : 0f) + ImGui.GetFrameHeightWithSpacing();
        float tall = MathF.Max(40f, ImGui.GetContentRegionAvail().Y - below);
        float across = FaderWidth + 8f + (MeterWidth * 2f) + 2f;
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ((inner - across) / 2f));
        float position = AudioMixViewModel.Taper(bus.Volume);
        if (ImGui.VSliderFloat("##fader", new Vector2(FaderWidth, tall), ref position, 0f, 1f, string.Empty))
        {
            float volume = AudioMixViewModel.Untaper(position);
            mix.SetVolume(bus.Id, ImGui.GetIO().KeyCtrl ? MathF.Round(volume) : volume, finished: false);
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            mix.SetVolume(bus.Id, mix.Buses.First(held => held.Id == bus.Id).Volume, finished: true);
        }

        AudioPlace("fader", bus.Id);
        Tooltips.ForItem($"{bus.Name}'s volume: hold Ctrl to move it a whole decibel at a time");

        Vector2 well = ImGui.GetItemRectMin() + new Vector2(FaderWidth + 8f, 0f);
        (float left, float right) = mix.MeterOf(bus.Id);
        Meter(well, tall, left);
        Meter(well + new Vector2(MeterWidth + 2f, 0f), tall, right);

        // Its reading, and where it sends.
        string reading = AudioMixViewModel.Reading(bus.Volume);
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ((inner - ImGui.CalcTextSize(reading).X) / 2f));
        Dim(reading);

        if (list > 0f)
        {
            // A window of its own, so a right click on an effect is the effect's and not the strip's.
            ImGui.BeginChild("##effects", new Vector2(inner, list));
            for (int at = 0; at < bus.Effects.Count; at++)
            {
                DrawEffectRow(mix, bus, at);
            }

            ImGui.EndChild();
        }

        // Where it sends, and at the end of the row its timer: whether its sounds follow the game's
        // time scale.
        float sends = inner - letter.X - ImGui.GetStyle().ItemSpacing.X;
        if (master)
        {
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ((sends - ImGui.CalcTextSize("Speakers").X) / 2f));
            ImGui.AlignTextToFramePadding();
            Dim("Speakers");
            Tooltips.ForItem("Master sends to the speakers");
        }
        else
        {
            ImGui.SetNextItemWidth(sends);
            bool sending = ImGui.BeginCombo("##send", mix.NameOf(bus.Send) ?? "Master");
            if (!sending)
            {
                AudioPlace("send", bus.Id);
                Tooltips.ForItem("Send: the bus it is heard through, Master or one left of it");
            }

            if (sending)
            {
                foreach (AudioBus to in mix.SendsFor(bus.Id))
                {
                    if (Buttons.Selectable($"{to.Name}##{to.Id}", to.Id == bus.Send))
                    {
                        mix.SetSend(bus.Id, to.Id);
                    }

                    AudioPlace($"send-to:{to.Id}", bus.Id);
                }

                ImGui.EndCombo();
            }
        }

        // Lit where it says so; dim where its sounds follow the time scale through a bus it sends to.
        ImGui.SameLine();
        string? through = mix.FollowsTimeScaleThrough(bus.Id);
        bool timed = bus.FollowsTimeScale;
        string timing = timed
            ? "Follows the time scale: its sounds, and those of the buses sending to it, slow down, speed up and stop with the game's time. Click to play them at their own speed"
            : through is not null
                ? $"Follows the time scale through {through}. Click to make it follow it itself"
                : "Plays at its own speed whatever the game's time does. Click to make its sounds, and those of the buses sending to it, follow the time scale";
        Vector4 lit = timed ? TimeScaleColor : TimeScaleColor * new Vector4(1f, 1f, 1f, 0.45f);
        if (Lit(Icons.Timer, timed || through is not null, lit, Vector4.One, letter, timing))
        {
            mix.SetFollowsTimeScale(bus.Id, !timed);
        }

        AudioPlace("time-scale", bus.Id);

        ImGui.EndDisabled();

        // A right click anywhere on it.
        if (!fixedMix && ImGui.BeginPopupContextWindow("##bus-menu"))
        {
            if (Buttons.MenuItem("Reset Volume", string.Empty, false, bus.Volume != 0f))
            {
                mix.SetVolume(bus.Id, 0f, finished: true);
            }

            AudioPlace("reset", bus.Id);
            ImGui.Separator();
            if (Buttons.MenuItem("Delete Bus", string.Empty, false, !master))
            {
                mix.Remove(bus.Id);
            }

            AudioPlace("delete", bus.Id);

            if (master)
            {
                Dim("Master cannot be deleted: every bus is heard through it");
            }

            ImGui.EndPopup();
        }

        ImGui.EndChild();
        ImGui.PopID();
    }

    /// <summary>The effect being dragged within a bus's list, by its bus and its place; null while none is.</summary>
    private (ulong Bus, int Index)? _draggingEffect;

    /// <summary>
    /// One effect in a bus's strip: a row a click on picks for the Inspector, lit while it is; its
    /// grip, which drags it to another place in the list; its tick; and its name, grayed while it is
    /// off or its bus bypassed. A right click offers Move Up, Move Down, Reset to Defaults and
    /// Remove.
    /// </summary>
    private unsafe void DrawEffectRow(AudioMixViewModel mix, AudioBus bus, int at)
    {
        BusEffect effect = bus.Effects[at];
        ImGui.PushID(at);
        Vector2 start = ImGui.GetCursorScreenPos();
        float row = ImGui.GetFrameHeight();
        bool picked = mix.Picked == (bus.Id, at);

        if (Buttons.Selectable("##effect", picked, ImGuiSelectableFlags.AllowOverlap, new Vector2(0f, row)))
        {
            mix.Pick(bus.Id, at);
        }

        AudioPlace($"effect:{at}", bus.Id);
        (Vector2 min, Vector2 max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        if (ImGui.BeginDragDropSource())
        {
            _draggingEffect = (bus.Id, at);
            ImGui.SetDragDropPayload(EffectPayload, IntPtr.Zero, 0);
            ImGui.TextUnformatted($"{Icons.Faders} {effect.Type.Name}");
            ImGui.EndDragDropSource();
        }

        if (_draggingEffect is { } dragged && dragged.Bus == bus.Id && ImGui.BeginDragDropTarget())
        {
            // A line where it would go: above this one, or below it for the bottom of the list.
            float line = dragged.Index < at ? max.Y : min.Y;
            ImGui.GetWindowDrawList().AddLine(new Vector2(min.X, line), new Vector2(max.X, line), ImGui.GetColorU32(ImGuiCol.DragDropTarget), 2f);
            if (ImGui.AcceptDragDropPayload(EffectPayload).NativePtr != null)
            {
                mix.MoveEffect(bus.Id, dragged.Index, at);
                _draggingEffect = null;
            }

            ImGui.EndDragDropTarget();
        }

        if (ImGui.BeginPopupContextItem("##effect-menu"))
        {
            EffectMenu(mix, bus, at);
            ImGui.EndPopup();
        }

        // Over the row: the grip, the tick and the name.
        ImGui.SetCursorScreenPos(start + new Vector2(2f, (row - ImGui.GetTextLineHeight()) / 2f));
        ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled));
        ImGui.TextUnformatted(Icons.DotsSixVertical);
        ImGui.PopStyleColor();
        ImGui.SameLine();
        ImGui.SetCursorScreenPos(new Vector2(ImGui.GetCursorScreenPos().X, start.Y + 2f));
        var tick = new Vector2(row - 4f, row - 4f);
        if (effect.On ? IconButton("effect-on", Icons.Check, tick) : Buttons.Text("##effect-on", tick))
        {
            mix.SetEffectOn(bus.Id, at, !effect.On);
        }

        AudioPlace($"effect-on:{at}", bus.Id);
        Tooltips.ForItem(effect.On ? "On: tick off to hear it without this effect" : "Off: tick to hear this effect");
        ImGui.SameLine();
        ImGui.SetCursorScreenPos(new Vector2(ImGui.GetCursorScreenPos().X, start.Y + ((row - ImGui.GetTextLineHeight()) / 2f)));
        if (effect.On && !bus.Bypass)
        {
            ImGui.TextUnformatted(effect.Type.Name);
        }
        else
        {
            Dim(effect.Type.Name);
        }

        // The next row a row and a gap below, as a list of plain rows has it.
        ImGui.SetCursorScreenPos(new Vector2(start.X, start.Y + row));
        ImGui.Dummy(Vector2.Zero);
        ImGui.PopID();
    }

    /// <summary>What a bus's effect offers from its right-click menu and its Inspector's: Move Up, Move Down, Reset to Defaults, Remove.</summary>
    private void EffectMenu(AudioMixViewModel mix, AudioBus bus, int at, bool inspector = false)
    {
        // Where each item was, for the tests: the strip's by its bus, the Inspector's with its own.
        void Place(string key)
        {
            if (inspector)
            {
                _inspectorPlaces[key] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }
            else
            {
                AudioPlace($"{key}:{at}", bus.Id);
            }
        }

        if (Buttons.MenuItem("Move Up", string.Empty, false, at > 0))
        {
            mix.MoveEffect(bus.Id, at, at - 1);
        }

        Place("effect-up");
        if (Buttons.MenuItem("Move Down", string.Empty, false, at < bus.Effects.Count - 1))
        {
            mix.MoveEffect(bus.Id, at, at + 1);
        }

        Place("effect-down");
        if (Buttons.MenuItem("Reset to Defaults"))
        {
            mix.ResetEffect(bus.Id, at);
        }

        Place("effect-reset");
        ImGui.Separator();
        if (Buttons.MenuItem("Remove"))
        {
            mix.RemoveEffect(bus.Id, at);
        }

        Place("effect-remove");
    }

    /// <summary>What an effect dragged within a bus's list is called to Dear ImGui.</summary>
    private const string EffectPayload = "ABYSS_EFFECT";

    /// <summary>
    /// The effect picked in the Audio panel, in the Inspector: its name and where it is, its tick and
    /// a menu, then each of its settings — a slider, moving as a logarithm through a frequency or a
    /// time, or a list for one of a few — heard as it is dragged and saved as it is let go of.
    /// </summary>
    private void DrawBusEffect(BusEffectViewModel view)
    {
        if (view.Effect is not { } effect || view.Bus is not { } bus)
        {
            Dim("The effect is no longer there.");
            return;
        }

        BusEffectType type = effect.Type;
        float end = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
        ImGui.TextUnformatted($"{Icons.Faders} {type.Name}");
        ImGui.SameLine();
        Dim(view.Where);

        ImGui.BeginDisabled(view.WhyNot is not null);
        bool on = effect.On;
        if (ImGui.Checkbox($"{type.Name}##effect-on", ref on))
        {
            view.SetOn(on);
        }

        _inspectorPlaces["effect-on"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(on ? "On: tick off to hear the bus without it" : "Off: tick to hear it");
        ImGui.SameLine(end - ImGui.GetFrameHeight());
        if (IconButton("effect-more", Icons.DotsThreeVertical, new Vector2(ImGui.GetFrameHeight())))
        {
            ImGui.OpenPopup("##effect-more-menu");
        }

        _inspectorPlaces["effect-more"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (ImGui.BeginPopup("##effect-more-menu"))
        {
            EffectMenu(_editor.Mix, bus, view.Index, inspector: true);
            ImGui.EndPopup();
        }

        ImGui.Separator();

        for (int at = 0; at < type.Fields.Count; at++)
        {
            BusEffectField field = type.Fields[at];
            float value = effect.Values[at];
            ImGui.PushID(field.Key);
            float width = Named(field.Name, FieldTip(field), code: $"BusEffectValue.{field.Value}");
            ImGui.SetNextItemWidth(width);

            if (field.IsChoice)
            {
                if (ImGui.BeginCombo("##choice", field.Choices[(int)value]))
                {
                    for (int choice = 0; choice < field.Choices.Count; choice++)
                    {
                        if (Buttons.Selectable(field.Choices[choice], choice == (int)value))
                        {
                            view.Set(field.Value, choice, finished: true);
                        }

                        _inspectorPlaces[$"effect:{field.Key}:{field.ChoiceKeys[choice]}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                    }

                    ImGui.EndCombo();
                }
                else
                {
                    _inspectorPlaces[$"effect:{field.Key}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                }
            }
            else
            {
                // A share is dragged as a percentage, and read so.
                float scale = field.Unit == "%" ? 100f : 1f;
                float shown = value * scale;
                string text = BusEffectViewModel.Text(field, value).Replace("%", "%%", StringComparison.Ordinal);
                if (ImGui.SliderFloat("##value", ref shown, field.Least * scale, field.Most * scale, text, field.Log ? ImGuiSliderFlags.Logarithmic : ImGuiSliderFlags.None))
                {
                    view.Set(field.Value, shown / scale, finished: false);
                }

                if (ImGui.IsItemDeactivatedAfterEdit())
                {
                    view.Set(field.Value, view.Effect?.Values[at] ?? value, finished: true);
                }

                _inspectorPlaces[$"effect:{field.Key}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }

            ImGui.PopID();
        }

        if (effect.Kind == BusEffectKind.Delay)
        {
            ImGui.PushTextWrapPos(0f);
            Dim("Time is set as the mix's tracks are made: changing it makes them again, stopping what plays.");
            ImGui.PopTextWrapPos();
        }

        ImGui.EndDisabled();
    }

    /// <summary>What a setting's name says when the pointer rests on it: its range, and where a new effect starts.</summary>
    private static string FieldTip(BusEffectField field) =>
        field.IsChoice
            ? $"{string.Join(" or ", field.Choices)}; a new one is {field.Choices[(int)field.Start]}"
            : $"From {BusEffectViewModel.Text(field, field.Least)} to {BusEffectViewModel.Text(field, field.Most)}; a new one starts at {BusEffectViewModel.Text(field, field.Start)}";

    /// <summary>A letter's button, S or M, lit in <paramref name="color"/> while it is on.</summary>
    private static bool Lit(string letter, bool on, Vector4 color, Vector4 text, Vector2 size, string tip)
    {
        if (on)
        {
            ImGui.PushStyleColor(ImGuiCol.Button, color);
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, color * new Vector4(1.12f, 1.12f, 1.12f, 1f));
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, color);
            ImGui.PushStyleColor(ImGuiCol.Text, text);
        }

        bool pressed = Buttons.Text(letter, size);
        if (on)
        {
            ImGui.PopStyleColor(4);
        }

        Tooltips.ForItem(tip);
        return pressed;
    }

    /// <summary>
    /// One channel's meter, <paramref name="tall"/> high from <paramref name="top"/>: its well, and
    /// from the bottom as far as <paramref name="volume"/> is on the fader's scale, green for most of
    /// the way, then yellow, then red over the top.
    /// </summary>
    private static void Meter(Vector2 top, float tall, float volume)
    {
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        Vector2 bottom = top + new Vector2(MeterWidth, tall);
        draw.AddRectFilled(top, bottom, ImGui.GetColorU32(MeterWell), 2f);

        float filled = volume <= AudioMixViewModel.Silence ? 0f : AudioMixViewModel.Taper(volume);
        if (filled <= 0f)
        {
            return;
        }

        // The colors by how far up they are, as the preview's gradient: green to 70%, to yellow at
        // 85%, to red at the top; drawn only as far as the meter reaches.
        (float From, float To, Vector4 Low, Vector4 High)[] bands =
        [
            (0f, 0.70f, MeterGreen, MeterGreen),
            (0.70f, 0.85f, MeterGreen, MeterYellow),
            (0.85f, 1f, MeterYellow, MeterRed),
        ];

        foreach ((float from, float to, Vector4 low, Vector4 high) in bands)
        {
            if (filled <= from)
            {
                break;
            }

            float reach = MathF.Min(filled, to);
            Vector4 upper = Vector4.Lerp(low, high, (reach - from) / (to - from));
            uint under = ImGui.GetColorU32(low);
            uint over = ImGui.GetColorU32(upper);
            var min = new Vector2(top.X, bottom.Y - (tall * reach));
            var max = new Vector2(bottom.X, bottom.Y - (tall * from));
            draw.AddRectFilledMultiColor(min, max, over, over, under, under);
        }
    }
}
