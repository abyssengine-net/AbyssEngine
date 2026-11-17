using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The Scene panel's particle overlay: while the game is edited, the engine plays the emitters on
/// and under what is picked (<c>abyss_core::particles::ParticlePreview</c>), each from its start, so
/// an effect is seen as it is made; this says how they are, and pauses, plays, stops and starts them
/// again.
/// </summary>
/// <remarks>
/// <para>
/// <b>Told what is picked as it changes</b>, which starts them from nothing, and nothing while the
/// game plays, whose particles are the game's own. Asked each frame how they are while something is
/// picked, one question at a time.
/// </para>
/// <para>
/// <b>A click is heard over a frame's answer</b>: the answer to a poll posted before a click, and
/// run after it, says how they were, not how they are, and is not heard
/// (<see cref="SoundPreview"/> the same).
/// </para>
/// </remarks>
public sealed class ParticlePreview
{
    private readonly IEngineGateway _engine;
    private readonly object _gate = new();
    private ulong[] _picked = [];
    private bool _paused;

    // Written by work posted to the engine, read by the interface, under _gate.
    private ParticlePreviewState _state;

    // How many times the overlay's buttons have been pressed, under _gate.
    private int _asked;

    // Whether a poll is posted and has not run, under _gate: one at a time, so a frame that takes a
    // while does not leave a pile of them behind it.
    private bool _polling;

    /// <summary>Makes the overlay's preview for an editor.</summary>
    /// <param name="engine">Where the emitters play.</param>
    public ParticlePreview(IEngineGateway engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;
    }

    /// <summary>Whether the overlay is shown: something picked has an emitter, on it or under it, and the game is edited.</summary>
    public bool Shown => _picked.Length > 0 && State.Emitters > 0;

    /// <summary>Whether the particles are held where they are.</summary>
    public bool Paused => _paused;

    /// <summary>How they were as of the last frame.</summary>
    public ParticlePreviewState State
    {
        get
        {
            lock (_gate)
            {
                return _state;
            }
        }
    }

    /// <summary>
    /// Whether they have played out: none out and none sending any, as an emitter that does not loop
    /// is once its cycle and its particles' lives are over. Play then plays them from their start.
    /// </summary>
    public bool Ended => State is { Playing: false, Count: 0 } && !_paused;

    /// <summary>
    /// Says what is picked, once a frame: the engine is told as it changes, which starts the
    /// emitters from nothing and lets them play, and told of nothing while the game plays. Asks how
    /// they are.
    /// </summary>
    /// <param name="picked">The entities picked.</param>
    /// <param name="gamePlays">Whether the game plays, or is paused while it plays.</param>
    public void Pump(IReadOnlyList<ulong> picked, bool gamePlays)
    {
        ArgumentNullException.ThrowIfNull(picked);
        ulong[] shown = gamePlays ? [] : [.. picked];
        if (!shown.AsSpan().SequenceEqual(_picked))
        {
            _picked = shown;
            _paused = false;
            Clicked(new ParticlePreviewState());
            Tell();
        }

        int asked;
        lock (_gate)
        {
            if (_picked.Length == 0 || _polling)
            {
                return;
            }

            _polling = true;
            asked = _asked;
        }

        _engine.Post(world =>
        {
            ParticlePreviewState state = world.Particles.PreviewState;
            lock (_gate)
            {
                _polling = false;
                if (asked == _asked)
                {
                    _state = state;
                }
            }
        });
    }

    /// <summary>Holds the particles where they are, or lets them play on: from their start once they have played out.</summary>
    public void PlayOrPause()
    {
        if (Ended)
        {
            Restart();
            return;
        }

        _paused = !_paused;
        Clicked(State);
        Tell();
    }

    /// <summary>Starts them again from nothing, playing.</summary>
    public void Restart()
    {
        _paused = false;
        Clicked(State with { Seconds = 0f, Count = 0 });
        Tell();
        _engine.Post(world => world.Particles.RestartPreview());
    }

    /// <summary>Takes every particle away and holds them at their start, for Play to play them from.</summary>
    public void Stop()
    {
        _paused = true;
        Clicked(State with { Seconds = 0f, Count = 0 });
        Tell();
        _engine.Post(world => world.Particles.RestartPreview());
    }

    private void Tell()
    {
        ulong[] picked = _picked;
        bool paused = _paused;
        _engine.Post(world => world.Particles.Preview(picked, paused));
    }

    private void Clicked(ParticlePreviewState now)
    {
        lock (_gate)
        {
            _asked++;
            _state = now;
        }
    }
}
