using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The Audio panel, as the editor shows it: a tab beside Logs, a strip for each bus of the game's
/// mix, each changed by a click, a drag or a name typed, and written to <c>settings/audio.json</c>.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>An editor with a game open at <paramref name="game"/>, whose mix is Master and Music, and the Audio panel in front.</summary>
    private static (EditorViewModel Editor, Panels Panels) Mixing(GuiRuntime gui, string game)
    {
        var mix = new AudioMix();
        mix.Rename(mix.Add().Id, "Music");
        mix.Write(game);

        EditorViewModel editor = Editor();
        editor.Mix.Open(game);
        var panels = new Panels(editor);
        Settle(gui, panels);
        panels.Show(Panels.Audio);
        Settle(gui, panels);
        Assert.True(panels.IsShowing(Panels.Audio));
        return (editor, panels);
    }

    private static Vector2 AudioItem(Panels panels, string key) => Center(Assert.NotNull(panels.PlaceOfAudioItem(key)));

    private static string Mixed(string game) => string.Join(", ", AudioMix.Read(game).Buses.Select(bus => bus.Name));

    /// <summary>The Audio panel is a tab beside Logs and Project, behind the Project panel, and Ctrl+8 brings it forward.</summary>
    [Fact]
    public void AudioIsATabBesideLogsAndCtrl8BringsItForward()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var panels = new Panels(Editor());
        Settle(gui, panels);
        Assert.NotEqual(0u, panels.DockOf(Panels.Audio));
        Assert.Equal(panels.DockOf(Panels.Logs), panels.DockOf(Panels.Audio));
        Assert.False(panels.IsShowing(Panels.Audio));
        Assert.Equal($"{Icons.Faders} Audio###Audio", Panels.Label(Panels.Audio));

        KeyEvent[] chord = [new(GuiInputProbe.Shortcut, true), new(Key.Digit8, true), new(Key.Digit8, false), new(GuiInputProbe.Shortcut, false)];
        gui.BeginFrame(1f / 60f, Width, Height, default, default, chord);
        panels.Draw(false);
        gui.EndFrame();
        Settle(gui, panels);

        Assert.True(panels.IsShowing(Panels.Audio));
        Assert.False(panels.IsShowing(Panels.Project));

        // Docked along the bottom whether or not the Logs panel is open.
        var closed = new Panels(Editor());
        closed.Close(Panels.Logs);
        Settle(gui, closed);
        Assert.NotEqual(0u, closed.DockOf(Panels.Audio));
        Assert.Equal(closed.DockOf(Panels.Project), closed.DockOf(Panels.Audio));
    }

    /// <summary>A layout saved before the Audio panel existed puts it beside the Logs panel rather than floating it.</summary>
    [Fact]
    public void ALayoutFromBeforeAudioPutsItBesideLogs()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");

        try
        {
            var first = new Panels(Editor());

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, first))
            {
                Settle(gui, first);
            }

            string[] kept = File.ReadAllLines(file);
            int from = Array.IndexOf(kept, "[Window][###Audio]");
            Assert.True(from >= 0, "the file never had the panel to take out");
            int to = Array.FindIndex(kept, from + 1, line => line.StartsWith('['));
            File.WriteAllLines(file, [.. kept[..from], .. kept[to..]]);

            var second = new Panels(Editor());

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, second))
            {
                Settle(gui, second, restored: true);

                Assert.NotEqual(0u, second.DockOf(Panels.Audio));
                Assert.Equal(second.DockOf(Panels.Logs), second.DockOf(Panels.Audio));
            }
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    /// <summary>
    /// A strip for each bus, Master first: Add Bus adds one after them; a click on a name lets it be
    /// typed over, which Enter keeps and Escape does not; S and M light as they solo and mute; a bus
    /// sends where its list says; and each is written to the file at once.
    /// </summary>
    [Fact]
    public void BusesAreAddedRenamedMutedSoloedAndSent()
    {
        using var folder = new Folders();
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Mixing(gui, folder.Home);

        (Vector2 Min, Vector2 Max) master = Assert.NotNull(panels.PlaceOfAudioItem("strip:0"));
        (Vector2 Min, Vector2 Max) music = Assert.NotNull(panels.PlaceOfAudioItem("strip:1"));
        Assert.True(music.Min.X > master.Max.X, "Music's strip is not right of Master's");
        Assert.Equal(master.Min.Y, music.Min.Y);
        Assert.True(Assert.NotNull(panels.PlaceOfAudioItem("add-bus")).Min.X > music.Max.X);
        Assert.Null(panels.PlaceOfAudioItem("send:0"));

        Click(gui, panels, AudioItem(panels, "add-bus"));
        Assert.Equal("Master, Music, New Bus", Mixed(folder.Home));
        Assert.NotNull(panels.PlaceOfAudioItem("strip:2"));

        Click(gui, panels, AudioItem(panels, "name:2"));
        Assert.Equal(2UL, panels.RenamingBus);
        Chord(gui, panels, Key.A);
        Type(gui, panels, "SFX");
        Assert.Equal("Master, Music, New Bus", Mixed(folder.Home));
        Press(gui, panels, Key.Enter);
        Assert.Equal("Master, Music, SFX", Mixed(folder.Home));

        Click(gui, panels, AudioItem(panels, "name:2"));
        Chord(gui, panels, Key.A);
        Type(gui, panels, "Gone");
        Press(gui, panels, Key.Escape);
        Assert.Equal("Master, Music, SFX", Mixed(folder.Home));

        // Master's name is Master's: a click on it opens nothing to type in.
        Click(gui, panels, AudioItem(panels, "name:0"));
        Assert.Null(panels.RenamingBus);
        Type(gui, panels, "Main");
        Press(gui, panels, Key.Enter);
        Assert.Equal("Master", editor.Mix.Buses[0].Name);

        Click(gui, panels, AudioItem(panels, "mute:1"));
        Click(gui, panels, AudioItem(panels, "solo:2"));
        AudioMix read = AudioMix.Read(folder.Home);
        Assert.Equal((true, false, true), (read.Find(1)!.Mute, read.Find(1)!.Solo, read.Find(2)!.Solo));
        Click(gui, panels, AudioItem(panels, "mute:1"));
        Assert.False(AudioMix.Read(folder.Home).Find(1)!.Mute);

        Click(gui, panels, AudioItem(panels, "send:2"));
        Assert.NotNull(panels.PlaceOfAudioItem("send-to:0:2"));
        Assert.Null(panels.PlaceOfAudioItem("send-to:2:2"));
        Click(gui, panels, AudioItem(panels, "send-to:1:2"));
        Assert.Equal(1UL, AudioMix.Read(folder.Home).Find(2)!.Send);

        // The timer at the end of the send row, inside the strip: Music's sounds follow the time
        // scale, and SFX's through Music, which it sends to.
        (Vector2 Min, Vector2 Max) send = Assert.NotNull(panels.PlaceOfAudioItem("send:2"));
        (Vector2 Min, Vector2 Max) timer = Assert.NotNull(panels.PlaceOfAudioItem("time-scale:2"));
        Assert.True(timer.Min.X > send.Max.X && timer.Max.X <= Assert.NotNull(panels.PlaceOfAudioItem("strip:2")).Max.X);
        Assert.NotNull(panels.PlaceOfAudioItem("time-scale:0"));
        Click(gui, panels, AudioItem(panels, "time-scale:1"));
        Assert.True(AudioMix.Read(folder.Home).Find(1)!.FollowsTimeScale);
        Assert.Equal("Music", editor.Mix.FollowsTimeScaleThrough(2));
        Click(gui, panels, AudioItem(panels, "time-scale:1"));
        Assert.False(AudioMix.Read(folder.Home).Find(1)!.FollowsTimeScale);
    }

    /// <summary>
    /// A fader dragged down turns its bus down, heard as it moves and written once it is let go of,
    /// and with Ctrl held lands on a whole decibel; Reset Volume puts it back at zero; Delete Bus
    /// takes it away, which Master's menu cannot.
    /// </summary>
    [Fact]
    public void AFaderIsDraggedAndABusResetAndDeleted()
    {
        using var folder = new Folders();
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Mixing(gui, folder.Home);

        (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfAudioItem("fader:1"));
        var knob = new Vector2((min.X + max.X) / 2f, max.Y - ((max.Y - min.Y) * AudioMixViewModel.Taper(0f)));
        Frame(gui, panels, GuiInputProbe.At(knob.X, knob.Y));
        Frame(gui, panels, GuiInputProbe.At(knob.X, knob.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        for (float moved = 3f; moved <= 9f; moved += 3f)
        {
            Frame(gui, panels, GuiInputProbe.At(knob.X, knob.Y + moved, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        }

        float dragged = editor.Mix.Buses[1].Volume;
        Assert.True(dragged is < -1f and > -40f, $"the fader is at {dragged} dB");
        Assert.NotEqual(MathF.Round(dragged), dragged);
        Assert.Equal(0f, AudioMix.Read(folder.Home).Find(1)!.Volume);
        Frame(gui, panels, GuiInputProbe.At(knob.X, knob.Y + 9f, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        Assert.Equal(dragged, AudioMix.Read(folder.Home).Find(1)!.Volume);

        // The same again with Ctrl held.
        (min, max) = Assert.NotNull(panels.PlaceOfAudioItem("fader:1"));
        knob = new Vector2((min.X + max.X) / 2f, max.Y - ((max.Y - min.Y) * AudioMixViewModel.Taper(dragged)));
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(knob.X, knob.Y), GuiInputProbe.Shortcut), [new(GuiInputProbe.Shortcut, true)]);
        Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(knob.X, knob.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None), GuiInputProbe.Shortcut), []);
        for (float moved = 3f; moved <= 6f; moved += 3f)
        {
            Frame(gui, panels, GuiInputProbe.Held(GuiInputProbe.At(knob.X, knob.Y + moved, MouseButtons.Left, MouseButtons.None, MouseButtons.None), GuiInputProbe.Shortcut), []);
        }

        Frame(gui, panels, GuiInputProbe.At(knob.X, knob.Y + 6f, MouseButtons.None, MouseButtons.None, MouseButtons.Left), [new(GuiInputProbe.Shortcut, false)]);
        Settle(gui, panels);
        float whole = AudioMix.Read(folder.Home).Find(1)!.Volume;
        Assert.True(whole < dragged, $"the fader went from {dragged} to {whole} dB");
        Assert.Equal(MathF.Round(whole), whole);

        RightClick(gui, panels, AudioItem(panels, "strip:1") + new Vector2(0f, 30f));
        Click(gui, panels, AudioItem(panels, "reset:1"));
        Assert.Equal(0f, AudioMix.Read(folder.Home).Find(1)!.Volume);

        RightClick(gui, panels, AudioItem(panels, "strip:0") + new Vector2(0f, 30f));
        Click(gui, panels, AudioItem(panels, "delete:0"));
        Assert.Equal("Master, Music", Mixed(folder.Home));
        // Grayed, it leaves the menu open, which a click elsewhere closes: the corner of Music's strip, above the menu.
        Assert.NotNull(panels.PlaceOfAudioItem("delete:0"));
        Click(gui, panels, Assert.NotNull(panels.PlaceOfAudioItem("strip:1")).Min + new Vector2(3f, 3f));
        Assert.Null(panels.PlaceOfAudioItem("delete:0"));

        RightClick(gui, panels, AudioItem(panels, "strip:1") + new Vector2(0f, 30f));
        Click(gui, panels, AudioItem(panels, "delete:1"));
        Assert.Equal("Master", Mixed(folder.Home));
        Assert.Null(panels.PlaceOfAudioItem("strip:1"));
    }

    /// <summary>With no game open the strips are shown and nothing changes them: Add Bus is grayed and does nothing.</summary>
    [Fact]
    public void WithNoGameTheMixIsShownAndNotChanged()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        EditorViewModel editor = Editor();
        var panels = new Panels(editor);
        Settle(gui, panels);
        panels.Show(Panels.Audio);
        Settle(gui, panels);

        Assert.NotNull(panels.PlaceOfAudioItem("strip:0"));
        Click(gui, panels, AudioItem(panels, "add-bus"));
        Click(gui, panels, AudioItem(panels, "mute:0"));
        Assert.Equal([new AudioBus(AudioMix.Master, "Master")], editor.Mix.Buses);
    }

    /// <summary>
    /// An Audio Source's Output is a list of the mix's buses by their names, the one it names
    /// shown; one picked is put in it as one change; a bus the mix has not any more is said as
    /// missing.
    /// </summary>
    [Fact]
    public void AnAudioSourcesOutputIsPickedFromTheBuses()
    {
        using var folder = new Folders();
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Mixing(gui, folder.Home);

        editor.Select(2);
        List<EntitySnapshot> tree = Tree();
        ComponentSnapshot Source(ulong bus) => new(
            new ComponentId(9),
            "AudioSource",
            16,
            true,
            true,
            [new FieldSnapshot("volume", 0, FieldKind.F32, [1]), new FieldSnapshot("output", 8, FieldKind.U64, [FieldValue.Whole(bus)])],
            Hints: [new FieldHint("output") { Bus = true }]);
        editor.Apply(new InspectionSnapshot(2, 2, tree.Count, 0, tree, [Source(7)], null));
        Settle(gui, panels);

        FieldViewModel output = editor.Inspector.Components.Single(each => each.Name == "AudioSource").Fields.Single(field => field.Name == "output");
        Assert.Equal(7UL, output.Bus);
        Assert.Null(editor.Mix.NameOf(7));
        Assert.NotNull(panels.PlaceOfInspectorItem("bus"));

        List<Change> changes = Changes(editor);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("bus"))));
        Assert.NotNull(panels.PlaceOfInspectorItem("bus:Master"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("bus:Music"))));
        FieldChange change = Assert.IsType<FieldChange>(Assert.Single(changes));
        Assert.Equal((8, 1UL), (change.After.Offset, change.After.Value.ToUInt64()));

        Assert.Equal(1UL, output.Bus);
        Assert.Equal("Music", editor.Mix.NameOf(1));
    }

    /// <summary>
    /// A bus's meters fill from the bottom as far up the fader's scale as the loudest it let
    /// through, in green below the yellow; one that let nothing through is drawn empty.
    /// </summary>
    [Fact]
    public void ABusesMetersShowWhatItLetThrough()
    {
        using var folder = new Folders();
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Mixing(gui, folder.Home);
        uint green = ImGui.GetColorU32(Panels.MeterGreen);
        Assert.Equal(0, Painted(green));

        // A tenth of full scale on the left, a twentieth on the right: -20 and -26 decibels, about a
        // quarter of the way up.
        editor.Mix.Heard(1, 0.1f, 0.05f);
        Frame(gui, panels, default);
        (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfAudioItem("fader:1"));
        float tall = max.Y - min.Y;
        Assert.Equal(8, Painted(green));
        Assert.Equal(tall * AudioMixViewModel.Taper(Decibels.FromLinear(0.1f)), Across(green), 1f);
        Assert.Equal((Decibels.FromLinear(0.1f), Decibels.FromLinear(0.05f)), editor.Mix.MeterOf(1));
        Assert.Equal((AudioMixViewModel.Silence, AudioMixViewModel.Silence), editor.Mix.MeterOf(0));
    }

    /// <summary>
    /// An editor with a game open at <paramref name="game"/>, whose mix is Master and Music, the Audio
    /// panel in front in a bottom dock tall enough for a strip of several effects.
    /// </summary>
    private static (EditorViewModel Editor, Panels Panels) Effecting(GuiRuntime gui, string game)
    {
        var mix = new AudioMix();
        mix.Rename(mix.Add().Id, "Music");
        mix.Write(game);

        EditorViewModel editor = Editor();
        editor.Mix.Open(game);
        var panels = new Panels(editor) { BottomShare = 0.6f };
        Settle(gui, panels);
        panels.Show(Panels.Audio);
        Settle(gui, panels);
        return (editor, panels);
    }

    private static string Effects(string game) =>
        string.Join(", ", AudioMix.Read(game).Find(1)!.Effects.Select(effect => effect.Type.Name + (effect.On ? string.Empty : " (off)")));

    /// <summary>
    /// + lists the effects, and one picked goes at the bottom of the bus's list and into the
    /// Inspector; a click on an effect picks it; its tick turns it off; B bypasses its bus.
    /// </summary>
    [Fact]
    public void EffectsAreAddedPickedTickedAndBypassed()
    {
        using var folder = new Folders();
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Effecting(gui, folder.Home);

        Click(gui, panels, AudioItem(panels, "add-effect:1"));
        Assert.NotNull(panels.PlaceOfAudioItem("add-effect:reverb:1"));
        Click(gui, panels, AudioItem(panels, "add-effect:lowPass:1"));
        Click(gui, panels, AudioItem(panels, "add-effect:1"));
        Click(gui, panels, AudioItem(panels, "add-effect:reverb:1"));
        Assert.Equal("Low Pass, Reverb", Effects(folder.Home));
        Assert.Equal(((ulong, int)?)(1UL, 1), editor.Mix.Picked);
        Assert.Same(editor.Mix.Inspection, editor.Inspector.File);
        Assert.NotNull(panels.PlaceOfInspectorItem("effect:roomSize"));

        Click(gui, panels, AudioItem(panels, "effect:0:1"));
        Assert.Equal(((ulong, int)?)(1UL, 0), editor.Mix.Picked);
        Assert.NotNull(panels.PlaceOfInspectorItem("effect:cutoff"));
        Assert.Null(panels.PlaceOfInspectorItem("effect:roomSize"));

        Click(gui, panels, AudioItem(panels, "effect-on:0:1"));
        Assert.Equal("Low Pass (off), Reverb", Effects(folder.Home));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("effect-on"))));
        Assert.Equal("Low Pass, Reverb", Effects(folder.Home));

        // + , an effect's tick and the Inspector's menu have their icons in their middles.
        foreach (string id in new[] { "add-effect", "effect-on", "effect-more" })
        {
            Assert.True(panels.IconButtons.TryGetValue(id, out (string Icon, Vector2 Min, Vector2 Max) button), $"there is no {id} button");
            Vector2 middle = (button.Min + button.Max) / 2f;
            AtlasGlyph glyph = AtlasGlyph.Of(ImGui.GetIO().Fonts.Fonts[0], button.Icon[0])!.Value;
            (Vector2 topLeft, Vector2 bottomRight) = Assert.Single(
                glyph.Places(),
                place => Vector2.Distance((place.TopLeft + place.BottomRight) / 2f, middle) < 4f);
            Vector2 apart = ((topLeft + bottomRight) / 2f) - middle;
            Assert.True(MathF.Abs(apart.X) <= 0.5f && MathF.Abs(apart.Y) <= 0.5f, $"the {id} button's icon is {apart} from its middle");
        }

        Click(gui, panels, AudioItem(panels, "bypass:1"));
        Assert.True(AudioMix.Read(folder.Home).Find(1)!.Bypass);
        Click(gui, panels, AudioItem(panels, "bypass:1"));
        Assert.False(AudioMix.Read(folder.Home).Find(1)!.Bypass);
    }

    /// <summary>
    /// An effect's right-click menu, and the Inspector's, move it up and down its list, put its
    /// settings back, and take it away; one is dragged by its row into another place.
    /// </summary>
    [Fact]
    public void AnEffectIsMovedResetRemovedAndDragged()
    {
        using var folder = new Folders();
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Effecting(gui, folder.Home);
        foreach (BusEffectKind kind in new[] { BusEffectKind.Eq, BusEffectKind.Delay, BusEffectKind.Reverb })
        {
            editor.Mix.AddEffect(1, kind);
        }

        Settle(gui, panels);
        RightClick(gui, panels, AudioItem(panels, "effect:0:1"));
        Click(gui, panels, AudioItem(panels, "effect-down:0:1"));
        Assert.Equal("Delay, EQ, Reverb", Effects(folder.Home));

        RightClick(gui, panels, AudioItem(panels, "effect:2:1"));
        Click(gui, panels, AudioItem(panels, "effect-up:2:1"));
        Assert.Equal("Delay, Reverb, EQ", Effects(folder.Home));

        editor.Mix.SetEffectValue(1, 0, BusEffectValue.Feedback, -30f, finished: true);
        RightClick(gui, panels, AudioItem(panels, "effect:0:1"));
        Click(gui, panels, AudioItem(panels, "effect-reset:0:1"));
        Assert.Equal(-6f, AudioMix.Read(folder.Home).Find(1)!.Effects[0].Get(BusEffectValue.Feedback));

        // Dragged from the bottom to the top.
        DragTo(gui, panels, AudioItem(panels, "effect:2:1"), AudioItem(panels, "effect:0:1"));
        Assert.Equal("EQ, Delay, Reverb", Effects(folder.Home));

        // The Inspector's menu, on the effect it shows.
        Click(gui, panels, AudioItem(panels, "effect:1:1"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("effect-more"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("effect-remove"))));
        Assert.Equal("EQ, Reverb", Effects(folder.Home));
        Assert.Equal(((ulong, int)?)(1UL, 1), editor.Mix.Picked);
    }

    /// <summary>
    /// An effect's settings are dragged in the Inspector - heard as they move and saved when let go
    /// of - and a choice is picked from its list.
    /// </summary>
    [Fact]
    public void AnEffectsSettingsAreChangedInTheInspector()
    {
        using var folder = new Folders();
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Effecting(gui, folder.Home);
        editor.Mix.AddEffect(1, BusEffectKind.LowPass);
        Settle(gui, panels);

        (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfInspectorItem("effect:cutoff"));
        var from = new Vector2((min.X + max.X) / 2f, (min.Y + max.Y) / 2f);
        Frame(gui, panels, GuiInputProbe.At(from.X, from.Y));
        Frame(gui, panels, GuiInputProbe.At(from.X, from.Y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
        for (float moved = 5f; moved <= 40f; moved += 5f)
        {
            Frame(gui, panels, GuiInputProbe.At(from.X - moved, from.Y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        }

        float dragged = editor.Mix.EffectAt(1, 0)!.Get(BusEffectValue.Cutoff)!.Value;
        Assert.True(dragged < 1000f, $"the cutoff is at {dragged} Hz");
        Assert.Equal(1000f, AudioMix.Read(folder.Home).Find(1)!.Effects[0].Get(BusEffectValue.Cutoff));
        Frame(gui, panels, GuiInputProbe.At(from.X - 40f, from.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);
        Assert.Equal(dragged, AudioMix.Read(folder.Home).Find(1)!.Effects[0].Get(BusEffectValue.Cutoff));

        editor.Mix.AddEffect(1, BusEffectKind.Distortion);
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("effect:clip"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("effect:clip:soft"))));
        Assert.Equal(1f, AudioMix.Read(folder.Home).Find(1)!.Effects[1].Get(BusEffectValue.Clip));
    }
}
