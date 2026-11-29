using System.Text;
using Abyss.Core.Scenes;
using Abyss.Tooling;

namespace Abyss.Core.Tests;

/// <summary>
/// A game's mix - its buses, kept in <c>settings/audio.json</c> and in its pack - changed as the
/// Audio tab changes it, played on from code by a bus's name, and what the engine's player makes of
/// it.
/// </summary>
public sealed class AudioMixTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-audio-mix-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public AudioMixTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "audio"));
        File.WriteAllBytes(Path.Combine(_root, "audio", "long.wav"), AudioTests.Wav(3f));
    }

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>Master, Music at -6 sending to it, SFX muted and soloed, and Footsteps sending to SFX.</summary>
    private static AudioMix Orbit()
    {
        var mix = new AudioMix();
        AudioBus music = mix.Add();
        mix.Rename(music.Id, "Music");
        mix.SetVolume(music.Id, -6f);
        AudioBus sfx = mix.Add();
        mix.Rename(sfx.Id, "SFX");
        mix.SetMute(sfx.Id, true);
        mix.SetSolo(sfx.Id, true);
        AudioBus steps = mix.Add();
        mix.Rename(steps.Id, "Footsteps");
        mix.SetSend(steps.Id, sfx.Id);
        return mix;
    }

    private static string Names(AudioMix mix) => string.Join(", ", mix.Buses.Select(bus => bus.Name));

    /// <summary>Written and read back the same, every bus in its order with what it says; a game with no file has Master alone.</summary>
    [Fact]
    public void AMixIsWrittenAndReadBackTheSame()
    {
        Assert.Equal([new AudioBus(AudioMix.Master, "Master")], AudioMix.Read(_root).Buses);

        AudioMix written = Orbit();
        written.Write(_root);
        AudioMix read = AudioMix.Read(_root);

        Assert.Equal(written.Buses, read.Buses);
        Assert.Equal("Master, Music, SFX, Footsteps", Names(read));
        Assert.Equal((-6f, true, true, 2UL), (read.Buses[1].Volume, read.Buses[2].Mute, read.Buses[2].Solo, read.Buses[3].Send));
        Assert.Equal(written.ToJson(), read.ToJson());
        Assert.Equal(File.ReadAllText(AudioMix.FileIn(_root)), written.ToJson());
        Assert.Equal(Path.Combine(_root, "settings", "audio.json"), AudioMix.FileIn(_root));
        Assert.Equal("settings/audio.json", AudioMix.PathName);
    }

    /// <summary>The file says what a bus does not start with, and Master's send never.</summary>
    [Fact]
    public void TheFileSaysOnlyWhatABusChanged()
    {
        string json = Orbit().ToJson();
        Assert.Contains("\"abyssAudio\": 1", json, StringComparison.Ordinal);
        Assert.Contains("{\n      \"id\": 0,\n      \"name\": \"Master\"\n    }", json, StringComparison.Ordinal);
        Assert.Contains("\"volume\": -6", json, StringComparison.Ordinal);
        Assert.Single(json.Split("\"mute\"")[1..]);
        Assert.Single(json.Split("\"solo\"")[1..]);
        Assert.Equal(3, json.Split("\"send\"").Length - 1);
        Assert.EndsWith("}\n", json, StringComparison.Ordinal);
    }

    /// <summary>What is no mix this build reads is refused, saying why, as the engine refuses it.</summary>
    [Theory]
    [InlineData("not json", "it is not a mix")]
    [InlineData("{\"buses\": []}", "\"abyssAudio\"")]
    [InlineData("{\"abyssAudio\": 3, \"buses\": []}", "version 3, and this build reads version 1 alone")]
    [InlineData("{\"abyssAudio\": 1, \"buses\": [{\"id\": 0, \"name\": \"Master\", \"effects\": [{\"cutoff\": 3}]}]}", "Master's effect 0 says no kind")]
    [InlineData("{\"abyssAudio\": 1, \"buses\": [{\"id\": 0, \"name\": \"Master\", \"effects\": [{\"kind\": \"chorus\"}]}]}", "Master's effect 0: chorus is no kind of effect")]
    [InlineData("{\"abyssAudio\": 1, \"buses\": [{\"id\": 0, \"name\": \"Master\", \"effects\": [{\"kind\": \"eq\"}, {\"kind\": \"reverb\", \"cutoff\": 3}]}]}", "Master's effect 1: Reverb has no cutoff")]
    [InlineData("{\"abyssAudio\": 1, \"buses\": [{\"id\": 0, \"name\": \"Master\", \"effects\": [{\"kind\": \"reverb\", \"mix\": \"all\"}]}]}", "Master's effect 0: its mix is not one it can be")]
    [InlineData("{\"abyssAudio\": 1, \"buses\": [{\"id\": 0, \"name\": \"Master\", \"effects\": [{\"kind\": \"reverb\", \"mix\": 1e300}]}]}", "Master's effect 0: its mix is not one it can be")]
    [InlineData("{\"abyssAudio\": 1, \"buses\": [{\"id\": 0, \"name\": \"Master\", \"effects\": [{\"kind\": \"distortion\", \"clip\": \"gentle\"}]}]}", "Master's effect 0: its clip is not one it can be")]
    [InlineData("{\"abyssAudio\": 1, \"buses\": [{\"id\": 0, \"name\": \"Master\", \"effects\": [{\"kind\": \"delay\", \"on\": 1}]}]}", "Master's effect 0: its on is no tick")]
    [InlineData("{\"abyssAudio\": 1}", "it has no buses")]
    [InlineData("{\"abyssAudio\": 1, \"buses\": []}", "its first bus is not Master")]
    [InlineData("{\"abyssAudio\": 1, \"buses\": [{\"id\": 1, \"name\": \"Music\"}]}", "its first bus is not Master")]
    [InlineData("{\"abyssAudio\": 1, \"buses\": [{\"id\": 0, \"name\": \"Master\"}, {\"id\": 0, \"name\": \"Music\"}]}", "two buses are 0")]
    [InlineData("{\"abyssAudio\": 1, \"buses\": [{\"id\": 0, \"name\": \"Master\"}, {\"id\": 1, \"name\": \"Master\"}]}", "two buses are called Master")]
    [InlineData("{\"abyssAudio\": 1, \"buses\": [{\"id\": 0, \"name\": \"Master\"}, {\"id\": 1, \"name\": \" \"}]}", "bus 1 has no name")]
    [InlineData("{\"abyssAudio\": 1, \"buses\": [{\"id\": 0, \"name\": \"Master\"}, {\"id\": 1, \"name\": \"A\", \"send\": 2}, {\"id\": 2, \"name\": \"B\"}]}", "A sends to 2, which is no bus before it")]
    [InlineData("{\"abyssAudio\": 1, \"buses\": [{\"id\": 0, \"name\": \"Master\"}, {\"id\": -1, \"name\": \"A\"}]}", "it is not a mix")]
    [InlineData("{\"abyssAudio\": 1, \"buses\": [{\"id\": 0}]}", "it is not a mix")]
    public void WhatIsNoMixIsRefused(string json, string why)
    {
        FormatException refused = Assert.Throws<FormatException>(() => AudioMix.Parse(json));
        Assert.Contains(why, refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A bus added sends to Master, called New Bus or the first number after it no bus is, under an
    /// identity no bus of the mix has had - one taken away included, read again or not.
    /// </summary>
    [Fact]
    public void ABusAddedIsNewAndItsIdentityIsNeverGivenTwice()
    {
        var mix = new AudioMix();
        AudioBus first = mix.Add();
        AudioBus second = mix.Add();
        Assert.Equal((1UL, "New Bus", AudioMix.Master), (first.Id, first.Name, first.Send));
        Assert.Equal((2UL, "New Bus 2"), (second.Id, second.Name));

        Assert.True(mix.Remove(second.Id));
        Assert.Equal(3UL, mix.Add().Id);
        Assert.True(mix.Remove(3));

        mix.Write(_root);
        AudioMix read = AudioMix.Read(_root);
        Assert.Equal(4UL, read.Add().Id);
        Assert.Equal(5UL, read.Copy().Add().Id);

        // A file that says nothing of what is next gives the one after the last.
        AudioMix said = AudioMix.Parse("{\"abyssAudio\": 1, \"buses\": [{\"id\": 0, \"name\": \"Master\"}, {\"id\": 7, \"name\": \"A\"}]}");
        Assert.Equal(8UL, said.Add().Id);
        AudioMix behind = AudioMix.Parse("{\"abyssAudio\": 1, \"next\": 2, \"buses\": [{\"id\": 0, \"name\": \"Master\"}, {\"id\": 7, \"name\": \"A\"}]}");
        Assert.Equal(8UL, behind.Add().Id);
    }

    /// <summary>A bus taken away is never Master, and each that sent to it sends to Master.</summary>
    [Fact]
    public void ABusTakenAwaySendsWhatSentToItToMaster()
    {
        AudioMix mix = Orbit();
        Assert.False(mix.Remove(AudioMix.Master));
        Assert.False(mix.Remove(9));
        Assert.True(mix.Remove(2));
        Assert.Equal("Master, Music, Footsteps", Names(mix));
        Assert.Equal(AudioMix.Master, mix.Find(3)!.Send);
        Assert.Equal(AudioMix.Master, mix.Find(1)!.Send);
    }

    /// <summary>
    /// A bus renamed takes the name trimmed, and a number after it where another has it; nothing but
    /// spaces leaves it as it was, and Master is always Master.
    /// </summary>
    [Fact]
    public void ABusRenamedIsNumberedWhereItsNameIsTaken()
    {
        AudioMix mix = Orbit();
        Assert.Equal("Score", mix.Rename(1, "  Score "));
        Assert.Equal("SFX 2", mix.Rename(1, "SFX"));
        Assert.Equal("SFX 3", mix.Rename(3, "SFX"));
        Assert.Equal("SFX 2", mix.Rename(1, "SFX 2"));
        Assert.Equal("SFX 2", mix.Rename(1, "   "));
        Assert.Equal("Master", mix.Rename(AudioMix.Master, "Main"));
        Assert.Null(mix.Rename(9, "Gone"));
        Assert.Equal("Master, SFX 2, SFX, SFX 3", Names(mix));
        Assert.Equal(1UL, mix.Named("SFX 2")!.Id);
        Assert.Null(mix.Named("sfx"));
    }

    /// <summary>
    /// A fader is held between -80 and +6, a volume that is no number put at the bottom; a bus sends
    /// only to one before it; and a copy is changed without changing what it was copied from.
    /// </summary>
    [Fact]
    public void AFaderIsHeldInItsRangeAndABusSendsOnlyBackwards()
    {
        AudioMix mix = Orbit();
        mix.SetVolume(1, -200f);
        Assert.Equal(AudioMix.LeastVolume, mix.Find(1)!.Volume);
        mix.SetVolume(1, 12f);
        Assert.Equal(AudioMix.MostVolume, mix.Find(1)!.Volume);
        mix.SetVolume(1, float.NaN);
        Assert.Equal(AudioMix.LeastVolume, mix.Find(1)!.Volume);

        Assert.Equal("Master, Music", string.Join(", ", mix.SendsFor(2).Select(bus => bus.Name)));
        Assert.Empty(mix.SendsFor(AudioMix.Master));
        Assert.Empty(mix.SendsFor(9));
        Assert.False(mix.SetSend(1, 2));
        Assert.False(mix.SetSend(1, 1));
        Assert.False(mix.SetSend(AudioMix.Master, 1));
        Assert.True(mix.SetSend(2, 1));
        Assert.Equal(1UL, mix.Find(2)!.Send);

        AudioMix copy = mix.Copy();
        copy.SetMute(1, true);
        copy.Remove(3);
        Assert.False(mix.Find(1)!.Mute);
        Assert.NotNull(mix.Find(3));
        Assert.Equal(mix.Add().Id, copy.Add().Id);
    }

    private World Ready()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });
        _worlds.Add(world);
        return world;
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

    /// <summary>
    /// How loud each bus was over one frame, the levels before it taken first, once what was asked
    /// has been heard: a fader moves over a hundredth of a second, so as not to click.
    /// </summary>
    private static Dictionary<ulong, float> HeardOverAFrame(World world)
    {
        for (int frame = 0; frame < 3; frame++)
        {
            Thread.Sleep(10);
            world.RunBevyFrame();
        }

        world.Audio.BusLevels();
        Thread.Sleep(30);
        world.RunBevyFrame();
        world.Tick();
        return world.Audio.BusLevels().ToDictionary(level => level.Bus, level => MathF.Max(level.Left, level.Right));
    }

    /// <summary>
    /// A sound played on a bus by its name is heard through it and through Master and not through
    /// another; a name the mix has not plays it on Master and says so; a game's code mutes a bus and
    /// turns it by its name, and a mix told again forgets it.
    /// </summary>
    [Fact]
    public void ASoundPlaysOnTheBusItNamesAndCodeChangesABusByItsName()
    {
        World world = Ready();
        var mix = new AudioMix();
        mix.Rename(mix.Add().Id, "Music");
        mix.Rename(mix.Add().Id, "SFX");
        world.UseAudioMix(mix);
        world.RunBevyFrame();
        Assert.True(world.Audio.HasBus("SFX"));
        Assert.False(world.Audio.HasBus("sfx"));

        AudioClipId clip = world.LoadAudioClip("audio/long.wav");
        Until(world, () => world.StateOf(clip) != AssetState.Loading);
        Sound music = world.Audio.Play(clip, new PlayOptions { Loop = true, Bus = "Music" });
        Until(world, () => world.Audio.StateOf(music) == SoundState.Playing);

        Dictionary<ulong, float> heard = HeardOverAFrame(world);
        Assert.True(heard[1] > 0.1f && heard[0] > 0.1f, string.Join(", ", heard));
        Assert.Equal(0f, heard[2]);

        world.Audio.SetBusMute("Music", true);
        heard = HeardOverAFrame(world);
        Assert.Equal((0f, 0f), (heard[1], heard[0]));

        world.UseAudioMix(mix);
        heard = HeardOverAFrame(world);
        Assert.True(heard[1] > 0.1f, string.Join(", ", heard));

        // Turned down to -20 dB: a tenth of what it was, near enough.
        float whole = heard[1];
        world.Audio.SetBusVolume("Music", -20f);
        heard = HeardOverAFrame(world);
        Assert.InRange(heard[1], whole * 0.05f, whole * 0.2f);

        LogReader reader = LogReader.FromNow();
        world.Audio.SetBusVolume("Voice", -3f);
        Sound stray = world.Audio.Play(clip, new PlayOptions { Loop = true, Bus = "Voice" });
        Until(world, () => world.Audio.StateOf(stray) == SoundState.Playing);
        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Severity == LogSeverity.Warning && entry.Message == "The mix has no bus called Voice, so nothing changed");
        Assert.Contains(said, entry => entry.Severity == LogSeverity.Warning && entry.Message == "The mix has no bus called Voice, so the sound plays on Master");
        world.Audio.Stop(music);
        Until(world, () => world.Audio.StateOf(music) == SoundState.Stopped);
        heard = HeardOverAFrame(world);
        Assert.True(heard[0] > 0.1f, string.Join(", ", heard));
        Assert.Equal(0f, heard[1]);
    }

    /// <summary>
    /// An Audio Source's Output names a bus by its identity, so the engine says of its field, and it
    /// plays on that bus; one naming a bus the mix has not plays on Master.
    /// </summary>
    [Fact]
    public void AnAudioSourcePlaysOnTheBusItsOutputNames()
    {
        World world = Ready();
        FieldHint output = Assert.Single(world.HintsOf(world.LayoutOf("AudioSource").Id), hint => hint.Bus);
        Assert.Equal(("output", FieldAsset.None), (output.Field, output.Asset));

        var mix = new AudioMix();
        mix.Rename(mix.Add().Id, "Music");
        mix.Rename(mix.Add().Id, "SFX");
        world.UseAudioMix(mix);

        AssetDatabase database = AssetDatabase.Open(_root);
        world.UseAssetIndex(database);
        AssetGuid clip = database.IdOf("audio/long.wav");
        var document = new SceneDocument();
        document.Entities.Add(new SceneEntity
        {
            Name = "Radio",
            Components =
            [
                new SceneComponent { Name = "Transform", Fields = [] },
                new SceneComponent
                {
                    Name = "AudioSource",
                    Fields = [SceneField.Referring("clip", FieldAsset.Audio, clip, "audio/long.wav"), new SceneField("output", [2]), new SceneField("looping", [1]), new SceneField("spatial_blend", [0])],
                },
            ],
        });
        SceneLoad load = SceneFile.Apply(world, document, database);
        Until(world, () => world.Audio.StateOf(world.Audio.SoundOf(load.Entities[0])) == SoundState.Playing);

        Dictionary<ulong, float> heard = HeardOverAFrame(world);
        Assert.True(heard[2] > 0.1f && heard[0] > 0.1f, string.Join(", ", heard));
        Assert.Equal(0f, heard[1]);
    }

    /// <summary>
    /// A share of the whole and decibels turn into each other - a half about -6, one zero, a tenth
    /// -20 - the quietest a fader goes standing for silence either way.
    /// </summary>
    [Fact]
    public void LinearAndDecibelsTurnIntoEachOther()
    {
        Assert.Equal(0f, Decibels.FromLinear(1f));
        Assert.Equal(-6.0206f, Decibels.FromLinear(0.5f), 3);
        Assert.Equal(6.0206f, Decibels.FromLinear(2f), 3);
        Assert.Equal(-20f, Decibels.FromLinear(0.1f), 3);
        Assert.All(new[] { 0f, -1f, float.NaN, 1e-6f }, linear => Assert.Equal(AudioMix.LeastVolume, Decibels.FromLinear(linear)));
        Assert.Equal(1f, Decibels.ToLinear(0f));
        Assert.Equal(0.5f, Decibels.ToLinear(-6.0206f), 3);
        Assert.Equal(0.1f, Decibels.ToLinear(-20f), 3);
        Assert.All(new[] { AudioMix.LeastVolume, -200f, float.NegativeInfinity }, decibels => Assert.Equal(0f, Decibels.ToLinear(decibels)));
        foreach (float linear in new[] { 0.001f, 0.05f, 0.25f, 0.5f, 0.75f, 1f, 1.5f })
        {
            Assert.Equal(linear, Decibels.ToLinear(Decibels.FromLinear(linear)), 3);
        }

        var mix = new AudioMix();
        mix.SetVolume(AudioMix.Master, float.PositiveInfinity);
        Assert.Equal(AudioMix.MostVolume, mix.Buses[0].Volume);
        mix.SetVolume(AudioMix.Master, float.NegativeInfinity);
        Assert.Equal(AudioMix.LeastVolume, mix.Buses[0].Volume);
    }

    /// <summary>
    /// A game's code turns a bus by a share of the whole, a half heard at half its loudness; zero
    /// silences it, and so does minus infinity in decibels.
    /// </summary>
    [Fact]
    public void ABusIsTurnedByAShareOfTheWhole()
    {
        World world = Ready();
        var mix = new AudioMix();
        mix.Rename(mix.Add().Id, "Music");
        world.UseAudioMix(mix);
        AudioClipId clip = world.LoadAudioClip("audio/long.wav");
        Until(world, () => world.StateOf(clip) != AssetState.Loading);
        Sound music = world.Audio.Play(clip, new PlayOptions { Loop = true, Bus = "Music" });
        Until(world, () => world.Audio.StateOf(music) == SoundState.Playing);
        float whole = HeardOverAFrame(world)[1];
        Assert.True(whole > 0.1f, $"{whole}");

        world.Audio.SetBusVolumeLinear("Music", 0.5f);
        Assert.InRange(HeardOverAFrame(world)[1], whole * 0.4f, whole * 0.6f);
        world.Audio.SetBusVolumeLinear("Music", 0f);
        Assert.Equal(0f, HeardOverAFrame(world)[1]);

        world.Audio.SetBusVolume("Music", 0f);
        Assert.True(HeardOverAFrame(world)[1] > 0.1f);
        world.Audio.SetBusVolume("Music", float.NegativeInfinity);
        Assert.Equal(0f, HeardOverAFrame(world)[1]);
    }

    /// <summary>
    /// The effects are the engine's: every kind and every setting the code names is in its table, in
    /// order, each starting inside its range; the Compressor starts at -20 dB and 4:1.
    /// </summary>
    [Fact]
    public void TheEffectsAreTheEngines()
    {
        Assert.Equal(Enum.GetValues<BusEffectKind>(), BusEffects.All.Select(type => type.Kind));
        Assert.Equal(["Reverb", "Low Pass", "High Pass", "EQ", "Delay", "Compressor", "Distortion"], BusEffects.All.Select(type => type.Name));
        Assert.Equal(Enum.GetValues<BusEffectValue>().Order(), BusEffects.All.SelectMany(type => type.Fields).Select(field => field.Value).Distinct().Order());
        Assert.All(BusEffects.All.SelectMany(type => type.Fields), field => Assert.InRange(field.Start, field.Least, field.Most));
        Assert.Equal(["lowGain", "lowFrequency", "midGain", "midFrequency", "midWidth", "highGain", "highFrequency"], BusEffects.Of(BusEffectKind.Eq).Fields.Select(field => field.Key));
        var compressor = new BusEffect(BusEffectKind.Compressor);
        Assert.Equal((-20f, 4f, (float?)null), (compressor.Get(BusEffectValue.Threshold), compressor.Get(BusEffectValue.Ratio), compressor.Get(BusEffectValue.Cutoff)));
        BusEffectField clip = BusEffects.Of(BusEffectKind.Distortion).Fields[0];
        Assert.Equal(["Hard Clip", "Soft Clip"], clip.Choices);
        Assert.Equal(["hard", "soft"], clip.ChoiceKeys);
        Assert.True(clip.IsChoice);
        Assert.Equal(BusEffectKind.LowPass, BusEffects.Keyed("lowPass")?.Kind);
        Assert.Null(BusEffects.Keyed("chorus"));
    }

    /// <summary>
    /// A bus's effects are kept in its file in their order - each its kind, every setting, a choice by
    /// its key, off where it is off - and its bypass, and read back the same; a file of the version
    /// before effects reads too.
    /// </summary>
    [Fact]
    public void ABusesEffectsAreWrittenAndReadBack()
    {
        AudioMix mix = Orbit();
        Assert.Equal(0, mix.AddEffect(1, BusEffectKind.LowPass));
        Assert.Equal(1, mix.AddEffect(1, BusEffectKind.Distortion));
        Assert.True(mix.SetEffectValue(1, 0, BusEffectValue.Cutoff, 2400f));
        Assert.True(mix.SetEffectValue(1, 1, BusEffectValue.Clip, 1f));
        Assert.True(mix.SetEffectOn(1, 1, false));
        mix.SetBypass(2, true);
        mix.Write(_root);

        string json = File.ReadAllText(AudioMix.FileIn(_root));
        Assert.Contains("\"kind\": \"lowPass\"", json, StringComparison.Ordinal);
        Assert.Contains("\"cutoff\": 2400", json, StringComparison.Ordinal);
        Assert.Contains("\"clip\": \"soft\"", json, StringComparison.Ordinal);
        Assert.Single(json.Split("\"on\": false")[1..]);
        Assert.Single(json.Split("\"bypass\": true")[1..]);

        AudioMix read = AudioMix.Read(_root);
        Assert.Equal(mix.Buses, read.Buses);
        Assert.Equal(read.ToJson(), json);
        Assert.Equal([BusEffectKind.LowPass, BusEffectKind.Distortion], read.Find(1)!.Effects.Select(effect => effect.Kind));
        Assert.Equal((2400f, false), (read.Find(1)!.Effects[0].Get(BusEffectValue.Cutoff)!.Value, read.Find(1)!.Effects[1].On));
        Assert.True(read.Find(2)!.Bypass);
        Assert.NotEqual(read.Buses[1], read.Buses[1] with { Effects = [] });

        Assert.Empty(AudioMix.Parse("{\"abyssAudio\": 1, \"buses\": [{\"id\": 0, \"name\": \"Master\"}]}").Buses[0].Effects);
        AudioMix kept = AudioMix.Parse("{\"abyssAudio\": 1, \"buses\": [{\"id\": 0, \"name\": \"Master\", \"effects\": [{\"kind\": \"lowPass\", \"cutoff\": 1e9}]}]}");
        Assert.Equal(20_000f, kept.Buses[0].Effects[0].Get(BusEffectValue.Cutoff));
        Assert.Equal(new BusEffect(BusEffectKind.LowPass), AudioMix.Parse("{\"abyssAudio\": 1, \"buses\": [{\"id\": 0, \"name\": \"Master\", \"effects\": [{\"kind\": \"lowPass\"}]}]}").Buses[0].Effects[0]);
    }

    /// <summary>
    /// A bus follows the game's time scale as its file says, written only where it does, and the buses
    /// that send to it follow it through it; the engine takes a mix that says so.
    /// </summary>
    [Fact]
    public void ABusFollowsTheTimeScaleAsItsFileSays()
    {
        AudioMix mix = Orbit();
        Assert.Null(mix.FollowsTimeScaleThrough(3));
        Assert.DoesNotContain("followsTimeScale", mix.ToJson(), StringComparison.Ordinal);

        mix.SetFollowsTimeScale(2, true);
        Assert.Equal(("SFX", "SFX"), (mix.FollowsTimeScaleThrough(2)?.Name, mix.FollowsTimeScaleThrough(3)?.Name));
        Assert.Null(mix.FollowsTimeScaleThrough(1));
        Assert.Null(mix.FollowsTimeScaleThrough(9));
        Assert.NotEqual(Orbit().Find(2), mix.Find(2));

        AudioMix read = AudioMix.Parse(mix.ToJson());
        Assert.Equal(mix.Buses, read.Buses);
        Assert.Single(mix.ToJson().Split("\"followsTimeScale\": true")[1..]);

        mix.SetFollowsTimeScale(AudioMix.Master, true);
        Assert.Equal("Master", mix.FollowsTimeScaleThrough(1)?.Name);

        World world = Ready();
        world.UseAudioMix(mix);
        world.RunBevyFrame();
    }

    /// <summary>
    /// An effect is added at the bottom, moved, ticked, changed within its range, put back where it
    /// starts and taken away; what is not there changes nothing.
    /// </summary>
    [Fact]
    public void ABusesEffectsAreAddedMovedChangedAndTakenAway()
    {
        var mix = new AudioMix();
        Assert.Equal(-1, mix.AddEffect(9, BusEffectKind.Eq));
        mix.AddEffect(AudioMix.Master, BusEffectKind.Eq);
        mix.AddEffect(AudioMix.Master, BusEffectKind.Delay);
        mix.AddEffect(AudioMix.Master, BusEffectKind.Reverb);
        string Order() => string.Join(", ", mix.Buses[0].Effects.Select(effect => effect.Type.Name));
        Assert.Equal("EQ, Delay, Reverb", Order());

        Assert.True(mix.MoveEffect(AudioMix.Master, 2, 0));
        Assert.Equal("Reverb, EQ, Delay", Order());
        Assert.True(mix.MoveEffect(AudioMix.Master, 0, 2));
        Assert.Equal("EQ, Delay, Reverb", Order());
        Assert.False(mix.MoveEffect(AudioMix.Master, 0, 3));
        Assert.False(mix.MoveEffect(AudioMix.Master, 1, 1));
        Assert.False(mix.MoveEffect(AudioMix.Master, -1, 0));

        Assert.True(mix.SetEffectValue(AudioMix.Master, 1, BusEffectValue.Feedback, 9f));
        Assert.Equal(0f, mix.Buses[0].Effects[1].Get(BusEffectValue.Feedback));
        Assert.False(mix.SetEffectValue(AudioMix.Master, 1, BusEffectValue.Cutoff, 300f));
        Assert.False(mix.SetEffectValue(AudioMix.Master, 1, BusEffectValue.Feedback, float.NaN));
        Assert.False(mix.SetEffectValue(AudioMix.Master, 5, BusEffectValue.Feedback, -3f));
        Assert.True(mix.SetEffectOn(AudioMix.Master, 1, false));
        Assert.False(mix.SetEffectOn(AudioMix.Master, 3, false));

        Assert.True(mix.ResetEffect(AudioMix.Master, 1));
        Assert.Equal((-6f, false), (mix.Buses[0].Effects[1].Get(BusEffectValue.Feedback)!.Value, mix.Buses[0].Effects[1].On));
        Assert.True(mix.RemoveEffect(AudioMix.Master, 0));
        Assert.Equal("Delay, Reverb", Order());
        Assert.False(mix.RemoveEffect(AudioMix.Master, 2));
        Assert.False(mix.ResetEffect(AudioMix.Master, 2));
    }

    /// <summary>
    /// A bus's effect is heard: a Low Pass far under the tone takes most of it away; ticked off from
    /// code, the bus bypassed, or its cutoff raised over a fade, the tone comes through; and what is
    /// not there is said in the log.
    /// </summary>
    [Fact]
    public void ABusesEffectIsHeardAndChangedFromCode()
    {
        World world = Ready();
        var mix = new AudioMix();
        ulong music = mix.Add().Id;
        mix.Rename(music, "Music");
        mix.AddEffect(music, BusEffectKind.LowPass);
        mix.SetEffectValue(music, 0, BusEffectValue.Cutoff, 50f);
        world.UseAudioMix(mix);
        AudioClipId clip = world.LoadAudioClip("audio/long.wav");
        Until(world, () => world.StateOf(clip) != AssetState.Loading);
        Sound sound = world.Audio.Play(clip, new PlayOptions { Loop = true, Bus = "Music" });
        Until(world, () => world.Audio.StateOf(sound) == SoundState.Playing);

        void Heard(Action change, bool muffled)
        {
            change();
            float level = HeardOverAFrame(world)[music];
            Assert.True(muffled ? level < 0.05f : level > 0.1f, $"{level}");
        }

        Heard(() => { }, muffled: true);
        Heard(() => world.Audio.SetBusEffectEnabled("Music", 0, false), muffled: false);
        Heard(() => world.Audio.SetBusEffectEnabled("Music", 0, true), muffled: true);
        Heard(() => world.Audio.SetBusBypass("Music", true), muffled: false);
        Heard(() => world.Audio.SetBusBypass("Music", false), muffled: true);
        Heard(() => world.Audio.SetBusEffect("Music", 0, BusEffectValue.Cutoff, 20_000f, fade: 0.01f), muffled: false);

        LogReader reader = LogReader.FromNow();
        world.Audio.SetBusEffect("Music", 4, BusEffectValue.Mix, 0.5f);
        world.Audio.SetBusEffect("Music", -1, BusEffectValue.Mix, 0.5f);
        world.Audio.SetBusEffectEnabled("Voice", 0, false);
        HeardOverAFrame(world);
        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Message.Contains("Music has 1 effects, and no effect 4", StringComparison.Ordinal));
        Assert.Contains(said, entry => entry.Message == "Music has no effect -1, so nothing changed");
        Assert.Contains(said, entry => entry.Message == "The mix has no bus called Voice, so nothing changed");
    }

    /// <summary>A mix the engine cannot use is refused with why; a world with no sound reads none.</summary>
    [Fact]
    public void BusesAreReadOfAWorldOnlyWithSound()
    {
        using World silent = World.Create();
        Assert.Empty(silent.Audio.BusLevels());
        Assert.False(silent.Audio.HasBus("Master"));
        silent.UseAudioMix(Orbit());

        World world = Ready();
        world.UseAudioMix(Orbit());
        world.RunBevyFrame();
        Assert.Equal([0UL, 1, 2, 3], world.Audio.BusLevels().Select(level => level.Bus));
    }

    /// <summary>
    /// A game plays with the mix its pack holds, or its folders; one with none has Master alone, and
    /// one that cannot be read has Master alone and says why.
    /// </summary>
    [Fact]
    public void AGamePlaysWithTheMixItsPackOrItsFoldersHold()
    {
        string home = Path.Combine(_root, "game");
        Directory.CreateDirectory(home);
        Assert.Equal("Master", Names(Player.Plan(home, []).Mix));

        Orbit().Write(home);
        PlayerStart folders = Player.Plan(home, []);
        Assert.Equal(("Master, Music, SFX, Footsteps", (string?)null), (Names(folders.Mix), folders.MixProblem));

        string beside = Path.Combine(home, Pack.Main);
        var packed = new AudioMix();
        packed.Rename(packed.Add().Id, "Packed");
        Packed(beside, packed.ToJson());
        Assert.Equal("Master, Packed", Names(Player.Plan(home, []).Mix));

        string old = Path.Combine(_root, "old.abypack");
        Packed(old, null);
        Assert.Equal("Master", Names(Player.Plan(home, ["--pack", old]).Mix));

        string broken = Path.Combine(_root, "broken.abypack");
        Packed(broken, "{\"abyssAudio\": 1, \"buses\": []}");
        PlayerStart refused = Player.Plan(home, ["--pack", broken]);
        Assert.Equal("Master", Names(refused.Mix));
        Assert.Contains("its first bus is not Master", refused.MixProblem, StringComparison.Ordinal);

        File.Delete(beside);
        File.WriteAllText(AudioMix.FileIn(home), "not json");
        PlayerStart unread = Player.Plan(home, []);
        Assert.Equal("Master", Names(unread.Mix));
        Assert.NotNull(unread.MixProblem);

        // As the game starts, its world plays that mix, and one that could not be read is said.
        World world = Ready();
        Player.UseMix(world, folders);
        Assert.True(world.Audio.HasBus("Footsteps"));
        LogReader reader = LogReader.FromNow();
        Player.UseMix(world, unread);
        Assert.False(world.Audio.HasBus("Footsteps"));
        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Severity == LogSeverity.Warning && entry.Message.StartsWith("settings/audio.json could not be read, so every sound plays on Master: ", StringComparison.Ordinal));
    }

    /// <summary>A pack holding the build's settings and, unless there is none, a mix.</summary>
    private static void Packed(string path, string? mix)
    {
        using PackWriter writer = PackWriter.Create(path, AssetGuid.Parse("00112233445566778899aabbccddeeff"));
        writer.Add(AssetGuid.None, 0, PackEntryKind.Settings, BuildSettings.PathName, Encoding.UTF8.GetBytes(new BuildSettings().ToJson()));
        if (mix is not null)
        {
            writer.Add(AssetGuid.None, 3, PackEntryKind.Settings, AudioMix.PathName, Encoding.UTF8.GetBytes(mix));
        }

        writer.Finish();
    }
}
