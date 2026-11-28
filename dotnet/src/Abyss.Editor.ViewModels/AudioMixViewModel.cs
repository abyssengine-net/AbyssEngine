using System.Globalization;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The Audio tab: the game's mix, a strip for each bus side by side, Master first - its name, Solo
/// and Mute, its fader and the meters of what leaves it, and the bus it sends to - and Add Bus.
/// </summary>
/// <remarks>
/// <para>
/// <b>The mix is <c>settings/audio.json</c></b> (<see cref="AudioMix"/>), read as a game opens,
/// written as each change is finished - a fader let go of, a button pressed, a name typed - and told
/// to the world as it changes, so a fader dragged is heard as it moves, a game playing or not. A
/// file that cannot be read is left as it is, and the tab says why and changes nothing.
/// </para>
/// <para>
/// <b>A fader is tapered</b> as a logarithmic potentiometer is, most of its travel in the loudness
/// a mix is made in (<see cref="Taper"/>). <b>A meter</b> shows the loudest of what left the bus
/// since the frame before, and falls from it at <see cref="MeterFall"/>.
/// </para>
/// <para>Interface thread, but for the work it posts to the engine.</para>
/// </remarks>
public sealed class AudioMixViewModel
{
    /// <summary>How fast a meter falls once what it showed has gone, in decibels a second.</summary>
    public const float MeterFall = 60f;

    /// <summary>What a meter shows for silence, its bottom: the quietest a fader goes.</summary>
    public const float Silence = AudioMix.LeastVolume;

    private const string Source = "audio";

    private readonly IEngineGateway _engine;
    private readonly object _gate = new();

    // Interface thread.
    private readonly Dictionary<ulong, (float Left, float Right)> _shown = [];
    private AudioMix _mix = new();
    private string _home = string.Empty;
    private bool _opened;

    // Written by work posted to the engine, read by the interface, under _gate: the loudest each bus
    // let through since the interface last took them, and whether a read of them is on its way.
    private readonly Dictionary<ulong, (float Left, float Right)> _heard = [];
    private bool _asking;

    /// <param name="engine">The world the mix is played in.</param>
    public AudioMixViewModel(IEngineGateway engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;
        Inspection = new BusEffectViewModel(this);
    }

    /// <summary>
    /// The effect picked in a strip, by its bus and its place in the bus's list, which the Inspector
    /// shows (<see cref="Inspection"/>); null while none is.
    /// </summary>
    public (ulong Bus, int Index)? Picked { get; private set; }

    /// <summary>Said as <see cref="Picked"/> changes, to the editor, which shows it in the Inspector or puts it down.</summary>
    public event Action<(ulong Bus, int Index)?>? PickedChanged;

    /// <summary>What the Inspector shows while an effect is picked.</summary>
    public BusEffectViewModel Inspection { get; }

    /// <summary>Picks the effect <paramref name="index"/> of the bus <paramref name="bus"/>, for the Inspector; nothing for one there is not.</summary>
    public bool Pick(ulong bus, int index)
    {
        if (_mix.Find(bus) is not { } held || index < 0 || index >= held.Effects.Count)
        {
            return false;
        }

        Picked = (bus, index);
        PickedChanged?.Invoke(Picked);
        return true;
    }

    /// <summary>Puts down the effect picked: what picking an entity or a file does.</summary>
    public void Unpick()
    {
        if (Picked is null)
        {
            return;
        }

        Picked = null;
        PickedChanged?.Invoke(null);
    }

    /// <summary>The effect <paramref name="index"/> of the bus <paramref name="bus"/>, or null.</summary>
    public BusEffect? EffectAt(ulong bus, int index) =>
        _mix.Find(bus) is { } held && index >= 0 && index < held.Effects.Count ? held.Effects[index] : null;

    /// <summary>Bypasses a bus's effects, each turned dry, or lifts it: its B.</summary>
    public bool SetBypass(ulong id, bool bypass) => Toggle(id, bus => bus.Bypass, bypass, () => _mix.SetBypass(id, bypass));

    /// <summary>Makes a bus's sounds, and those of the buses that send to it, follow the game's time scale, or play at their own speed: its timer.</summary>
    public bool SetFollowsTimeScale(ulong id, bool follows) => Toggle(id, bus => bus.FollowsTimeScale, follows, () => _mix.SetFollowsTimeScale(id, follows));

    /// <summary>The name of the bus a sound on bus <paramref name="id"/> follows the game's time scale through, itself or one it sends to; null where none does.</summary>
    public string? FollowsTimeScaleThrough(ulong id) => _mix.FollowsTimeScaleThrough(id)?.Name;

    /// <summary>Adds an effect of <paramref name="kind"/> at the bottom of a bus's list and picks it.</summary>
    public bool AddEffect(ulong id, BusEffectKind kind)
    {
        if (WhyNot is not null || _mix.AddEffect(id, kind) is not (var at and >= 0))
        {
            return false;
        }

        Changed();
        Pick(id, at);
        return true;
    }

    /// <summary>Takes a bus's effect <paramref name="index"/> away; one picked below it stays picked, and it, picked, gives way to the one in its place.</summary>
    public bool RemoveEffect(ulong id, int index)
    {
        if (WhyNot is not null || !_mix.RemoveEffect(id, index))
        {
            return false;
        }

        Changed();
        if (Picked is { } picked && picked.Bus == id && picked.Index >= index)
        {
            int left = _mix.Find(id)!.Effects.Count;
            int now = picked.Index == index ? Math.Min(index, left - 1) : picked.Index - 1;
            if (now < 0)
            {
                Unpick();
            }
            else
            {
                Pick(id, now);
            }
        }

        return true;
    }

    /// <summary>Moves a bus's effect from <paramref name="from"/> to <paramref name="to"/>, the picked one followed.</summary>
    public bool MoveEffect(ulong id, int from, int to)
    {
        if (WhyNot is not null || !_mix.MoveEffect(id, from, to))
        {
            return false;
        }

        Changed();
        if (Picked is { } picked && picked.Bus == id)
        {
            int at = picked.Index;
            int now = at == from ? to : from < at && at <= to ? at - 1 : to <= at && at < from ? at + 1 : at;
            if (now != at)
            {
                Pick(id, now);
            }
        }

        return true;
    }

    /// <summary>Ticks a bus's effect on, or off, turning it dry.</summary>
    public bool SetEffectOn(ulong id, int index, bool on) =>
        WhyNot is null && EffectAt(id, index) is { } effect && effect.On != on && _mix.SetEffectOn(id, index, on) && Changed();

    /// <summary>Puts every setting of a bus's effect back where a new one starts.</summary>
    public bool ResetEffect(ulong id, int index) =>
        WhyNot is null && EffectAt(id, index) is { } effect && effect != new BusEffect(effect.Kind) with { On = effect.On }
        && _mix.ResetEffect(id, index) && Changed();

    /// <summary>
    /// Changes a setting of a bus's effect: heard as it is dragged and written once
    /// <paramref name="finished"/>, as a fader is - but for a Delay's Time, which makes the bus's
    /// tracks again and so is heard once it is let go of.
    /// </summary>
    public bool SetEffectValue(ulong id, int index, BusEffectValue value, float amount, bool finished)
    {
        if (WhyNot is not null || EffectAt(id, index) is not { } before || !_mix.SetEffectValue(id, index, value, amount))
        {
            return false;
        }

        if (finished)
        {
            return Changed();
        }

        bool remade = value == BusEffectValue.Time && before.Kind == BusEffectKind.Delay;
        if (!remade && EffectAt(id, index) != before)
        {
            Tell();
        }

        return true;
    }

    /// <summary>Whether a game is open, whose mix this is; the editor's own scene has Master alone, and nothing to change it in.</summary>
    public bool HasGame => _home.Length > 0;

    /// <summary>Why the mix cannot be changed now - no game open, or its file could not be read - or null when it can.</summary>
    public string? WhyNot => !HasGame ? "There is no game open, whose mix this would be" : Problem;

    /// <summary>Why the game's mix could not be read or written, said in amber over the strips; null when it could.</summary>
    public string? Problem { get; private set; }

    /// <summary>The buses, in their order, Master first.</summary>
    public IReadOnlyList<AudioBus> Buses => _mix.Buses;

    /// <summary>
    /// Reads the mix of the game at <paramref name="home"/> and tells it to the world: what opening a
    /// game does. The game open already is not read again.
    /// </summary>
    /// <param name="home">The game's folder; empty for none.</param>
    public void Open(string home)
    {
        ArgumentNullException.ThrowIfNull(home);

        if (_opened && home == _home)
        {
            return;
        }

        _opened = true;
        _home = home;
        _shown.Clear();
        Problem = null;

        Unpick();
        try
        {
            _mix = home.Length > 0 ? AudioMix.Read(home) : new AudioMix();
        }
        catch (Exception refused) when (refused is FormatException or IOException)
        {
            _mix = new AudioMix();
            Problem = $"{AudioMix.PathName} could not be read, so it is left as it is and every sound plays on Master: {refused.Message}";
        }

        Tell();
    }

    /// <summary>What the bus of identity <paramref name="id"/> is called; null for one the mix has not.</summary>
    public string? NameOf(ulong id) => _mix.Find(id)?.Name;

    /// <summary>The buses a bus may send to: every one before it, Master first; none for Master.</summary>
    public IEnumerable<AudioBus> SendsFor(ulong id) => _mix.SendsFor(id);

    /// <summary>Adds a bus after the others, sending to Master; see <see cref="AudioMix.Add"/>.</summary>
    /// <returns>The bus added, or null where the mix cannot be changed (<see cref="WhyNot"/>).</returns>
    public AudioBus? Add()
    {
        if (WhyNot is not null)
        {
            return null;
        }

        AudioBus added = _mix.Add();
        Changed();
        return added;
    }

    /// <summary>Takes a bus away, never Master, each that sent to it sending to Master, and its effect picked put down.</summary>
    public bool Remove(ulong id)
    {
        if (WhyNot is not null || !_mix.Remove(id))
        {
            return false;
        }

        if (Picked?.Bus == id)
        {
            Unpick();
        }

        return Changed();
    }

    /// <summary>Calls a bus <paramref name="name"/>, numbered where another is called that; see <see cref="AudioMix.Rename"/>.</summary>
    public bool Rename(ulong id, string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        if (WhyNot is not null || _mix.Find(id) is not { } bus)
        {
            return false;
        }

        return _mix.Rename(id, name) != bus.Name && Changed();
    }

    /// <summary>
    /// Turns a bus's fader to <paramref name="volume"/> decibels, told to the world at once and
    /// written once <paramref name="finished"/>: as a fader is let go of.
    /// </summary>
    public bool SetVolume(ulong id, float volume, bool finished)
    {
        if (WhyNot is not null || _mix.Find(id) is not { } bus)
        {
            return false;
        }

        _mix.SetVolume(id, volume);
        if (finished)
        {
            return Changed();
        }

        if (_mix.Find(id)!.Volume != bus.Volume)
        {
            Tell();
        }

        return true;
    }

    /// <summary>Mutes a bus, or lifts its mute.</summary>
    public bool SetMute(ulong id, bool mute) => Toggle(id, bus => bus.Mute, mute, () => _mix.SetMute(id, mute));

    /// <summary>Solos a bus, or lifts its solo.</summary>
    public bool SetSolo(ulong id, bool solo) => Toggle(id, bus => bus.Solo, solo, () => _mix.SetSolo(id, solo));

    /// <summary>Has a bus send to <paramref name="send"/>, one before it.</summary>
    public bool SetSend(ulong id, ulong send) =>
        WhyNot is null && _mix.Find(id) is { } bus && bus.Send != send && _mix.SetSend(id, send) && Changed();

    /// <summary>
    /// Asks the world how loud each bus has been, unless it has been asked already and not answered:
    /// what the tab does each frame it is shown.
    /// </summary>
    public void Listen()
    {
        lock (_gate)
        {
            if (_asking)
            {
                return;
            }

            _asking = true;
        }

        _engine.Post(world =>
        {
            IReadOnlyList<BusLevel> levels;
            try
            {
                levels = world.Audio.BusLevels();
            }
            finally
            {
                lock (_gate)
                {
                    _asking = false;
                }
            }

            foreach (BusLevel level in levels)
            {
                Heard(level.Bus, level.Left, level.Right);
            }
        });
    }

    /// <summary>Says the bus <paramref name="bus"/> let through samples as loud as these, for the meters' next <see cref="Advance"/>: what the world's levels are given as.</summary>
    internal void Heard(ulong bus, float left, float right)
    {
        lock (_gate)
        {
            (float was, float wasRight) = _heard.GetValueOrDefault(bus);
            _heard[bus] = (MathF.Max(was, left), MathF.Max(wasRight, right));
        }
    }

    /// <summary>
    /// Moves each meter on by <paramref name="seconds"/>: down at <see cref="MeterFall"/>, and up to
    /// the loudest the bus has let through since, which is taken.
    /// </summary>
    public void Advance(float seconds)
    {
        Dictionary<ulong, (float Left, float Right)> heard;
        lock (_gate)
        {
            heard = new Dictionary<ulong, (float Left, float Right)>(_heard);
            _heard.Clear();
        }

        float fall = MeterFall * MathF.Max(0f, seconds);
        foreach (AudioBus bus in _mix.Buses)
        {
            (float left, float right) = _shown.GetValueOrDefault(bus.Id, (Silence, Silence));
            (float leftHeard, float rightHeard) = heard.GetValueOrDefault(bus.Id);
            _shown[bus.Id] = (Meter(left - fall, leftHeard), Meter(right - fall, rightHeard));
        }

        static float Meter(float fallen, float amplitude) => Math.Clamp(MathF.Max(fallen, Decibels.FromLinear(amplitude)), Silence, AudioMix.MostVolume);
    }

    /// <summary>What a bus's meters show, in decibels, from <see cref="Silence"/> to the most a fader goes.</summary>
    public (float Left, float Right) MeterOf(ulong id) => _shown.GetValueOrDefault(id, (Silence, Silence));

    /// <summary>A fader's volume as it reads under it: <c>-6.0 dB</c>, and <c>0.0 dB</c> for any zero.</summary>
    public static string Reading(float volume) =>
        string.Create(CultureInfo.InvariantCulture, $"{(MathF.Round(volume, 1) == 0f ? 0f : volume):0.0} dB");

    /// <summary>
    /// Where on a fader, from zero at its bottom to one at its top, <paramref name="volume"/>
    /// decibels is: a straight line at each end and a cube between, as a logarithmic potentiometer
    /// tapers, so -80 is the bottom, -40 about a twentieth of the way up, -6 half way, zero three
    /// quarters and +6 the top.
    /// </summary>
    public static float Taper(float volume)
    {
        float db = Math.Clamp(volume, AudioMix.LeastVolume, AudioMix.MostVolume);
        if (db > -2.88f)
        {
            return MathF.Min(1f, (db + 16.2f) / 22.22f);
        }

        if (db < -38.602f)
        {
            return (db + 80f) / 830.72f;
        }

        return 1f - MathF.Cbrt(-db / 45f);
    }

    /// <summary>The volume, in decibels, at <paramref name="position"/> on a fader: what <see cref="Taper"/> undoes.</summary>
    public static float Untaper(float position)
    {
        float at = Math.Clamp(position, 0f, 1f);
        float db = at > 0.6f ? (22.22f * at) - 16.2f
            : at < 0.05f ? (830.72f * at) - 80f
            : 45f * MathF.Pow(at - 1f, 3);
        return Math.Clamp(db, AudioMix.LeastVolume, AudioMix.MostVolume);
    }

    private bool Toggle(ulong id, Func<AudioBus, bool> held, bool wanted, Action change)
    {
        if (WhyNot is not null || _mix.Find(id) is not { } bus || held(bus) == wanted)
        {
            return false;
        }

        change();
        return Changed();
    }

    /// <summary>Writes the mix and tells it to the world; always true, for the callers' chains.</summary>
    private bool Changed()
    {
        try
        {
            _mix.Write(_home);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Warning, Source, $"{AudioMix.PathName} could not be written: {refused.Message}");
        }

        Tell();
        return true;
    }

    private void Tell()
    {
        AudioMix told = _mix.Copy();
        _engine.Post(world =>
        {
            try
            {
                world.UseAudioMix(told);
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, Source, $"the world could not use the mix: {refused.Message}");
            }
        });
    }
}
