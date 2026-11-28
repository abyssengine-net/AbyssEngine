using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Audio tab's mix in the editor: read as a game opens and told to the world, written as each
/// change is finished, left alone where it cannot be read; its faders tapered, its meters rising to
/// what the world heard and falling after; and a field naming a bus, an Audio Source's Output.
/// </summary>
public sealed class AudioMixViewModelTests : IDisposable
{
    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-audio-mix-vm-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public AudioMixViewModelTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "assets", "audio"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
        File.WriteAllBytes(Path.Combine(_game, "assets", "audio", "long.wav"), Wav(3f));
    }

    /// <summary>A WAV of <paramref name="seconds"/> of a tone, one channel of 16 bits at 8,000 a second.</summary>
    private static byte[] Wav(float seconds)
    {
        const int Rate = 8_000;
        int samples = (int)(seconds * Rate);
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + (samples * 2));
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(Rate);
        writer.Write(Rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(samples * 2);
        for (int at = 0; at < samples; at++)
        {
            writer.Write((short)(Math.Sin(at * 440.0 * 2 * Math.PI / Rate) * 8_000));
        }

        writer.Flush();
        return stream.ToArray();
    }

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private World Project()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_game, "assets")) });
        _worlds.Add(world);
        return world;
    }

    private static string Names(IEnumerable<AudioBus> buses) => string.Join(", ", buses.Select(bus => bus.Name));

    private string Written => File.ReadAllText(AudioMix.FileIn(_game));

    /// <summary>
    /// A game opened is its mix, told to the world; one with none is Master alone, and writes nothing
    /// until it is changed; the editor with no game open changes nothing.
    /// </summary>
    [Fact]
    public void AGameOpenedIsItsMixToldToTheWorld()
    {
        World world = Project();
        var engine = new Counting(world);
        var mix = new AudioMixViewModel(engine);
        Assert.Equal("There is no game open, whose mix this would be", mix.WhyNot);
        Assert.Null(mix.Add());
        Assert.False(mix.SetMute(AudioMix.Master, true));

        var written = new AudioMix();
        written.Rename(written.Add().Id, "Music");
        written.Write(_game);
        mix.Open(_game);
        Assert.Null(mix.WhyNot);
        Assert.Equal("Master, Music", Names(mix.Buses));
        Assert.True(world.Audio.HasBus("Music"));
        Assert.Equal(1, engine.Posted);

        // The same game again is not read again, nor told again.
        mix.Open(_game);
        Assert.Equal(1, engine.Posted);

        File.Delete(AudioMix.FileIn(_game));
        string other = Path.Combine(_game, "other");
        Directory.CreateDirectory(other);
        mix.Open(other);
        Assert.Equal("Master", Names(mix.Buses));
        Assert.False(world.Audio.HasBus("Music"));
        Assert.False(File.Exists(AudioMix.FileIn(other)));

        mix.Open(string.Empty);
        Assert.NotNull(mix.WhyNot);
    }

    /// <summary>
    /// Each change is written to the file and told to the world: a bus added, renamed, muted, soloed,
    /// sent elsewhere and taken away; what changes nothing is neither.
    /// </summary>
    [Fact]
    public void EachChangeIsWrittenAndToldToTheWorld()
    {
        World world = Project();
        var engine = new Counting(world);
        var mix = new AudioMixViewModel(engine);
        mix.Open(_game);
        int told = engine.Posted;

        AudioBus music = Assert.IsType<AudioBus>(mix.Add());
        Assert.True(mix.Rename(music.Id, "Music"));
        AudioBus sfx = Assert.IsType<AudioBus>(mix.Add());
        Assert.True(mix.Rename(sfx.Id, " SFX "));
        Assert.Equal("Master, Music, SFX", Names(AudioMix.Read(_game).Buses));
        Assert.True(world.Audio.HasBus("SFX"));
        Assert.Equal(told + 4, engine.Posted);

        Assert.False(mix.Rename(sfx.Id, "SFX"));
        Assert.False(mix.Rename(sfx.Id, "  "));
        Assert.False(mix.Rename(AudioMix.Master, "Main"));
        Assert.False(mix.Rename(9, "Gone"));
        Assert.Equal(told + 4, engine.Posted);

        Assert.True(mix.SetMute(music.Id, true));
        Assert.False(mix.SetMute(music.Id, true));
        Assert.True(mix.SetSolo(sfx.Id, true));
        Assert.False(mix.SetSolo(9, true));
        Assert.True(mix.SetSend(sfx.Id, music.Id));
        Assert.False(mix.SetSend(sfx.Id, music.Id));
        Assert.False(mix.SetSend(music.Id, sfx.Id));
        AudioMix read = AudioMix.Read(_game);
        Assert.Equal((true, true, music.Id), (read.Find(music.Id)!.Mute, read.Find(sfx.Id)!.Solo, read.Find(sfx.Id)!.Send));
        Assert.Equal(told + 7, engine.Posted);

        Assert.True(mix.Remove(music.Id));
        Assert.False(mix.Remove(AudioMix.Master));
        Assert.Equal(("Master, SFX", AudioMix.Master), (Names(AudioMix.Read(_game).Buses), AudioMix.Read(_game).Find(sfx.Id)!.Send));
        Assert.False(world.Audio.HasBus("Music"));
        Assert.Equal(["Master"], mix.SendsFor(sfx.Id).Select(bus => bus.Name));
        Assert.Equal(("SFX", (string?)null), (mix.NameOf(sfx.Id), mix.NameOf(music.Id)));
    }

    /// <summary>
    /// The editor reads a game's mix as its project is scanned, and a pack built carries it, which a
    /// game playing from it plays with; a game with none packs none.
    /// </summary>
    [Fact]
    public void TheEditorOpensAGamesMixAndPacksIt()
    {
        string assets = Path.Combine(_game, "assets");
        World world = Project();
        var editor = new EditorViewModel(new Counting(world));
        editor.Project.Scan(assets, AssetDatabase.Open(assets), ["scripts"]);
        Assert.Equal("Master", Names(editor.Mix.Buses));
        Assert.Null(editor.Mix.WhyNot);

        string bare = Path.Combine(_game, "bare", Pack.Main);
        Built(editor, bare);
        using (Pack pack = Pack.Open(bare))
        {
            Assert.Equal(PackEntryKind.None, pack.Find(AudioMix.PathName).Kind);
        }

        editor.Mix.Rename(editor.Mix.Add()!.Id, "Music");
        string packed = Path.Combine(_game, "build", Pack.Main);
        Built(editor, packed);
        using (Pack pack = Pack.Open(packed))
        {
            Assert.Equal(PackEntryKind.Settings, pack.Find(AudioMix.PathName).Kind);
        }

        Assert.Equal("Master, Music", Names(Player.Plan(Path.Combine(_game, "build"), []).Mix.Buses));

        // Another editor opening the game reads what this one wrote.
        var again = new EditorViewModel(new Counting(Project()));
        again.Project.Scan(assets, AssetDatabase.Open(assets), ["scripts"]);
        Assert.Equal("Master, Music", Names(again.Mix.Buses));
    }

    /// <summary>A pack built at <paramref name="path"/>, once what it waits for has landed.</summary>
    private static void Built(EditorViewModel editor, string path)
    {
        editor.Pack.Start(path);
        editor.Pack.Pump();
        for (int round = 0; round < 2; round++)
        {
            editor.Textures.Finish();
            editor.Models.Finish();
            editor.Clips.Finish();
            editor.Variants.Finish();
            editor.Show();
        }

        editor.Pack.Finish();
        Assert.True(editor.Pack.Last?.Written is not null, string.Join("; ", editor.Pack.Last?.Notes ?? []));
    }

    /// <summary>
    /// A bus's timer makes its sounds follow the game's time scale, written and told as one change,
    /// and a bus that sends to it follows it through it; asked again as it is, nothing changes.
    /// </summary>
    [Fact]
    public void ABusesTimerMakesItsSoundsFollowTheTimeScale()
    {
        World world = Project();
        var engine = new Counting(world);
        var mix = new AudioMixViewModel(engine);
        Assert.False(mix.SetFollowsTimeScale(AudioMix.Master, true));
        mix.Open(_game);
        ulong sfx = mix.Add()!.Id;
        int told = engine.Posted;
        Assert.Null(mix.FollowsTimeScaleThrough(sfx));

        Assert.True(mix.SetFollowsTimeScale(AudioMix.Master, true));
        Assert.False(mix.SetFollowsTimeScale(AudioMix.Master, true));
        Assert.Equal(told + 1, engine.Posted);
        Assert.True(AudioMix.Read(_game).Buses[0].FollowsTimeScale);
        Assert.Equal("Master", mix.FollowsTimeScaleThrough(sfx));

        Assert.True(mix.SetFollowsTimeScale(AudioMix.Master, false));
        Assert.Null(mix.FollowsTimeScaleThrough(sfx));
        Assert.DoesNotContain("followsTimeScale", Written, StringComparison.Ordinal);
    }

    /// <summary>
    /// An effect added goes at the bottom of its bus's list and is picked; each change is written and
    /// told - its tick, a setting as it is dragged and let go of, its reset, its bus's bypass - but
    /// for a Delay's Time, which is told only once it is let go of; what is not there changes
    /// nothing.
    /// </summary>
    [Fact]
    public void AnEffectIsAddedPickedAndChanged()
    {
        World world = Project();
        var engine = new Counting(world);
        var mix = new AudioMixViewModel(engine);
        List<(ulong Bus, int Index)?> picks = [];
        mix.PickedChanged += picks.Add;
        Assert.False(mix.AddEffect(AudioMix.Master, BusEffectKind.Reverb));
        mix.Open(_game);
        int told = engine.Posted;

        Assert.True(mix.AddEffect(AudioMix.Master, BusEffectKind.LowPass));
        Assert.True(mix.AddEffect(AudioMix.Master, BusEffectKind.Delay));
        Assert.Equal([(AudioMix.Master, 0), (AudioMix.Master, 1)], picks);
        Assert.Equal(((ulong, int)?)(AudioMix.Master, 1), mix.Picked);
        Assert.False(mix.AddEffect(9, BusEffectKind.Eq));
        Assert.Equal(told + 2, engine.Posted);
        Assert.Equal([BusEffectKind.LowPass, BusEffectKind.Delay], AudioMix.Read(_game).Buses[0].Effects.Select(effect => effect.Kind));

        Assert.True(mix.SetEffectOn(AudioMix.Master, 0, false));
        Assert.False(mix.SetEffectOn(AudioMix.Master, 0, false));
        Assert.False(AudioMix.Read(_game).Buses[0].Effects[0].On);
        Assert.True(mix.SetBypass(AudioMix.Master, true));
        Assert.True(AudioMix.Read(_game).Buses[0].Bypass);
        Assert.Equal(told + 4, engine.Posted);

        string before = Written;
        Assert.True(mix.SetEffectValue(AudioMix.Master, 0, BusEffectValue.Cutoff, 400f, finished: false));
        Assert.True(mix.SetEffectValue(AudioMix.Master, 0, BusEffectValue.Cutoff, 400f, finished: false));
        Assert.Equal(told + 5, engine.Posted);
        Assert.Equal(before, Written);
        Assert.True(mix.SetEffectValue(AudioMix.Master, 0, BusEffectValue.Cutoff, 400f, finished: true));
        Assert.Equal(400f, AudioMix.Read(_game).Buses[0].Effects[0].Get(BusEffectValue.Cutoff));
        Assert.Equal(told + 6, engine.Posted);

        // A delay's time makes the tracks again: not as it is dragged, only as it is let go of.
        Assert.True(mix.SetEffectValue(AudioMix.Master, 1, BusEffectValue.Time, 120f, finished: false));
        Assert.Equal(told + 6, engine.Posted);
        Assert.True(mix.SetEffectValue(AudioMix.Master, 1, BusEffectValue.Time, 120f, finished: true));
        Assert.Equal(told + 7, engine.Posted);
        Assert.False(mix.SetEffectValue(AudioMix.Master, 1, BusEffectValue.Cutoff, 120f, finished: true));

        Assert.True(mix.ResetEffect(AudioMix.Master, 1));
        Assert.False(mix.ResetEffect(AudioMix.Master, 1));
        Assert.Equal(500f, AudioMix.Read(_game).Buses[0].Effects[1].Get(BusEffectValue.Time));
        Assert.Equal(told + 8, engine.Posted);
        Assert.Equal(mix.Inspection.Effect, mix.EffectAt(AudioMix.Master, 1));
        Assert.Equal(("Effect 1 on Master", "Bus Effect", "settings/audio.json"), (mix.Inspection.Where, mix.Inspection.Kind, mix.Inspection.Path));
    }

    /// <summary>The effect picked follows it as it is moved, gives way to the one in its place as it is taken away, and is put down with its bus or another game.</summary>
    [Fact]
    public void ThePickedEffectFollowsItsEffect()
    {
        var mix = new AudioMixViewModel(new Counting(Project()));
        mix.Open(_game);
        ulong bus = mix.Add()!.Id;
        foreach (BusEffectKind kind in new[] { BusEffectKind.Eq, BusEffectKind.Delay, BusEffectKind.Reverb })
        {
            mix.AddEffect(bus, kind);
        }

        Assert.True(mix.Pick(bus, 1));
        Assert.False(mix.Pick(bus, 3));
        Assert.True(mix.MoveEffect(bus, 1, 2));
        Assert.Equal(((ulong, int)?)(bus, 2), mix.Picked);
        Assert.True(mix.MoveEffect(bus, 0, 2));
        Assert.Equal(((ulong, int)?)(bus, 1), mix.Picked);
        Assert.Equal(BusEffectKind.Delay, mix.Inspection.Effect?.Kind);
        Assert.True(mix.MoveEffect(bus, 2, 0));
        Assert.Equal(((ulong, int)?)(bus, 2), mix.Picked);
        Assert.False(mix.MoveEffect(bus, 2, 3));

        Assert.True(mix.RemoveEffect(bus, 0));
        Assert.Equal(((ulong, int)?)(bus, 1), mix.Picked);
        Assert.Equal(BusEffectKind.Delay, mix.Inspection.Effect?.Kind);
        Assert.True(mix.RemoveEffect(bus, 1));
        Assert.Equal(((ulong, int)?)(bus, 0), mix.Picked);
        Assert.True(mix.RemoveEffect(bus, 0));
        Assert.Null(mix.Picked);
        Assert.Null(mix.Inspection.Effect);
        Assert.Equal(-1, mix.Inspection.Index);

        mix.AddEffect(bus, BusEffectKind.Eq);
        Assert.True(mix.Remove(bus));
        Assert.Null(mix.Picked);
        mix.AddEffect(AudioMix.Master, BusEffectKind.Eq);
        mix.Open(Path.Combine(_game, "other"));
        Assert.Null(mix.Picked);
    }

    /// <summary>
    /// An effect picked is what the inspector shows, one selection with entities and files: picking an
    /// entity or a file puts it down, and picking it puts them down.
    /// </summary>
    [Fact]
    public void AnEffectIsOneSelectionWithEntitiesAndFiles()
    {
        string assets = Path.Combine(_game, "assets");
        File.WriteAllText(Path.Combine(assets, "notes.txt"), "text");
        var editor = new EditorViewModel(new Counting(Project()));
        editor.Project.Scan(assets, AssetDatabase.Open(assets), ["scripts"]);
        editor.Mix.AddEffect(AudioMix.Master, BusEffectKind.Compressor);
        Assert.Same(editor.Mix.Inspection, editor.Inspector.File);
        Assert.Equal("Bus Effect", editor.Inspector.Header);

        editor.Apply(Snapshots.Of(1, [Snapshots.Named(1, "Cube")]));
        editor.Select(1);
        Assert.Null(editor.Mix.Picked);
        Assert.NotEqual(editor.Mix.Inspection, editor.Inspector.File);

        editor.Mix.Pick(AudioMix.Master, 0);
        Assert.Same(editor.Mix.Inspection, editor.Inspector.File);
        Assert.Equal(0UL, editor.Hierarchy.SelectedId);

        editor.Project.Picked = editor.Project.Entries.First();
        Assert.Null(editor.Mix.Picked);
        Assert.IsNotType<BusEffectViewModel>(editor.Inspector.File);

        editor.Mix.Pick(AudioMix.Master, 0);
        Assert.Null(editor.Project.Picked);
        editor.Mix.Unpick();
        Assert.Null(editor.Inspector.File);
    }

    /// <summary>A setting reads as the inspector shows it: kilohertz from a thousand, milliseconds, decibels, a ratio, a percentage, a choice's name.</summary>
    [Fact]
    public void ASettingReadsInItsUnit()
    {
        BusEffectField Field(BusEffectKind kind, BusEffectValue value) => BusEffects.Of(kind).Fields.Single(field => field.Value == value);
        BusEffectField cutoff = Field(BusEffectKind.LowPass, BusEffectValue.Cutoff);
        Assert.Equal(["500 Hz", "2.40 kHz", "12.5 kHz"], new[] { 500f, 2400f, 12_500f }.Select(value => BusEffectViewModel.Text(cutoff, value)));
        BusEffectField attack = Field(BusEffectKind.Compressor, BusEffectValue.Attack);
        Assert.Equal(["8.5 ms", "120 ms"], new[] { 8.5f, 120f }.Select(value => BusEffectViewModel.Text(attack, value)));
        Assert.Equal("-6.0 dB", BusEffectViewModel.Text(Field(BusEffectKind.Delay, BusEffectValue.Feedback), -6f));
        Assert.Equal("4.0:1", BusEffectViewModel.Text(Field(BusEffectKind.Compressor, BusEffectValue.Ratio), 4f));
        Assert.Equal("50%", BusEffectViewModel.Text(Field(BusEffectKind.Reverb, BusEffectValue.Mix), 0.5f));
        Assert.Equal("0.90", BusEffectViewModel.Text(Field(BusEffectKind.Reverb, BusEffectValue.RoomSize), 0.9f));
        Assert.Equal("Soft Clip", BusEffectViewModel.Text(Field(BusEffectKind.Distortion, BusEffectValue.Clip), 1f));
    }

    /// <summary>A fader dragged is told to the world as it moves and written when it is let go of.</summary>
    [Fact]
    public void AFaderIsHeardAsItMovesAndWrittenWhenLetGo()
    {
        World world = Project();
        var engine = new Counting(world);
        var mix = new AudioMixViewModel(engine);
        mix.Open(_game);
        AudioBus music = mix.Add()!;
        string before = Written;
        int told = engine.Posted;

        Assert.True(mix.SetVolume(music.Id, -10f, finished: false));
        Assert.True(mix.SetVolume(music.Id, -10f, finished: false));
        Assert.Equal(told + 1, engine.Posted);
        Assert.Equal(before, Written);
        Assert.Equal(-10f, mix.Buses[1].Volume);

        Assert.True(mix.SetVolume(music.Id, -12f, finished: true));
        Assert.Equal(-12f, AudioMix.Read(_game).Find(music.Id)!.Volume);
        Assert.Equal(told + 2, engine.Posted);
        Assert.False(mix.SetVolume(9, 0f, finished: true));
    }

    /// <summary>A file that cannot be read is left as it is, and the tab says why and changes nothing.</summary>
    [Fact]
    public void AMixThatCannotBeReadIsLeftAsItIs()
    {
        Directory.CreateDirectory(Path.Combine(_game, "settings"));
        File.WriteAllText(AudioMix.FileIn(_game), "{\"abyssAudio\": 9}");
        var mix = new AudioMixViewModel(new Counting(Project()));
        mix.Open(_game);

        Assert.StartsWith("settings/audio.json could not be read, so it is left as it is and every sound plays on Master: ", mix.Problem, StringComparison.Ordinal);
        Assert.Contains("version 9", mix.Problem, StringComparison.Ordinal);
        Assert.Equal(mix.Problem, mix.WhyNot);
        Assert.Equal("Master", Names(mix.Buses));
        Assert.Null(mix.Add());
        Assert.False(mix.SetVolume(AudioMix.Master, -3f, finished: true));
        Assert.Equal("{\"abyssAudio\": 9}", Written);
    }

    /// <summary>
    /// A fader's travel is tapered: -80 at its bottom, -40 a twentieth of the way up, -6 about half
    /// way, zero three quarters, +6 at its top; and undone again; and its reading never says -0.0.
    /// </summary>
    [Fact]
    public void AFaderIsTaperedAndItsReadingSaysItsDecibels()
    {
        Assert.Equal(0f, AudioMixViewModel.Taper(-80f));
        Assert.Equal(0f, AudioMixViewModel.Taper(-200f));
        Assert.Equal(0.0482, AudioMixViewModel.Taper(-40f), 3);
        Assert.Equal(0.4891, AudioMixViewModel.Taper(-6f), 3);
        Assert.Equal(0.7291, AudioMixViewModel.Taper(0f), 3);
        Assert.Equal(0.999, AudioMixViewModel.Taper(6f), 3);
        Assert.Equal(AudioMixViewModel.Taper(6f), AudioMixViewModel.Taper(12f));

        foreach (float volume in new[] { -80f, -60f, -38.7f, -38.5f, -20f, -3f, -2.8f, 0f, 3f, 6f })
        {
            Assert.Equal(volume, AudioMixViewModel.Untaper(AudioMixViewModel.Taper(volume)), 2);
        }

        Assert.Equal(-80f, AudioMixViewModel.Untaper(-1f));
        Assert.Equal(6f, AudioMixViewModel.Untaper(2f));
        Assert.Equal(-2.88f, AudioMixViewModel.Untaper(0.6f), 3);

        Assert.Equal("0.0 dB", AudioMixViewModel.Reading(-0.04f));
        Assert.Equal("-6.0 dB", AudioMixViewModel.Reading(-6f));
        Assert.Equal("3.5 dB", AudioMixViewModel.Reading(3.5f));
    }

    /// <summary>
    /// A meter rises to the loudest its bus let through and falls sixty decibels a second once that
    /// has gone, down to silence; a bus the world heard nothing of stays silent.
    /// </summary>
    [Fact]
    public void AMeterRisesToWhatWasHeardAndFalls()
    {
        World world = Project();
        var engine = new Queued(world);
        var mix = new AudioMixViewModel(engine);
        mix.Open(_game);
        AudioBus music = mix.Add()!;
        mix.Add();
        engine.Run();

        AudioClipId clip = world.LoadAudioClip("audio/long.wav");
        Sound sound = world.Audio.Play(clip, new PlayOptions { Loop = true, Bus = "New Bus" });
        Until(world, () => world.Audio.StateOf(sound) == SoundState.Playing);

        // Asked once until it is answered.
        mix.Listen();
        mix.Listen();
        Assert.Equal(1, engine.Waiting);
        Frames(world, 3);
        engine.Run();
        mix.Advance(0.016f);
        (float left, float right) = mix.MeterOf(music.Id);
        Assert.InRange(left, -20f, 0f);
        Assert.Equal(left, right);
        Assert.Equal((AudioMixViewModel.Silence, AudioMixViewModel.Silence), mix.MeterOf(2));

        world.Audio.Stop(sound);
        Until(world, () => world.Audio.StateOf(sound) == SoundState.Stopped);
        mix.Listen();
        Frames(world, 3);
        engine.Run();
        mix.Listen();
        engine.Run();
        mix.Advance(0.1f);
        Assert.Equal(left - 6f, mix.MeterOf(music.Id).Left, 1);
        mix.Advance(5f);
        Assert.Equal(AudioMixViewModel.Silence, mix.MeterOf(music.Id).Left);
        Assert.Equal((AudioMixViewModel.Silence, AudioMixViewModel.Silence), mix.MeterOf(9));
    }

    /// <summary>
    /// A field naming a bus is a row that knows it, holding the bus its number names; set, it is one
    /// change; a row naming different buses on the entities picked holds none; a row that is not one
    /// cannot be set.
    /// </summary>
    [Fact]
    public void ABusRowHoldsABusAndIsSetAsOneChange()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1)], selected: 1, components: [Source(2)]));
        List<Change> changes = Changes.All(inspector);

        FieldViewModel output = Row(inspector, "Output");
        Assert.True(output.IsBus);
        Assert.Equal(2UL, output.Bus);
        Assert.False(Row(inspector, "Volume").IsBus);
        Assert.Null(Row(inspector, "Volume").Bus);
        Assert.False(Row(inspector, "Volume").UseBus(1));

        Assert.True(output.UseBus(1));
        FieldChange change = Assert.IsType<FieldChange>(Assert.Single(changes));
        Assert.Equal(FieldValue.Whole(1UL), change.After.Value);
        Assert.Equal(1UL, output.Bus);

        var plain = new InspectorViewModel();
        plain.Apply(Snapshots.Of(1, [Snapshots.Entity(1)], selected: 1, components: [Source(2) with { Hints = [] }]));
        Assert.False(Row(plain, "Output").IsBus);
        Assert.False(Row(plain, "Output").UseBus(1));
    }

    /// <summary>An Audio Source as the world describes one: its volume, and its Output naming bus <paramref name="bus"/>.</summary>
    private static ComponentSnapshot Source(ulong bus) =>
        Snapshots.Described(
            9,
            "AudioSource",
            16,
            Snapshots.Field("Volume", 0, 1),
            new FieldSnapshot("Output", 8, FieldKind.U64, [FieldValue.Whole(bus)])) with
        {
            Hints = [new FieldHint("Output") { Bus = true }],
        };

    private static FieldViewModel Row(InspectorViewModel inspector, string row) =>
        inspector.Components.Single(each => each.Name == "AudioSource").Fields.Single(field => field.Name == row);

    private static void Frames(World world, int count)
    {
        for (int frame = 0; frame < count; frame++)
        {
            Thread.Sleep(10);
            world.RunBevyFrame();
        }
    }

    private static void Until(World world, Func<bool> done)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && !done())
        {
            world.RunBevyFrame();
            world.Tick();
            Thread.Sleep(2);
        }

        Assert.True(done(), "it never happened");
    }

    /// <summary>An engine thread that is this one, counting what it is given.</summary>
    private sealed class Counting(World world) : IEngineGateway
    {
        public int Posted { get; private set; }

        public void Post(Action<World> work)
        {
            Posted++;
            work(world);
        }
    }

    /// <summary>An engine thread as the editor's is: posted work queued, and run together when the frame says.</summary>
    private sealed class Queued(World world) : IEngineGateway
    {
        private readonly Queue<Action<World>> _work = new();

        public int Waiting => _work.Count;

        public void Post(Action<World> work) => _work.Enqueue(work);

        public void Run()
        {
            while (_work.TryDequeue(out Action<World>? work))
            {
                work(world);
            }
        }
    }
}
