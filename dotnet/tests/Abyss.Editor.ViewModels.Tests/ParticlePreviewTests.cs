using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Scene panel's particle overlay: what is picked plays while the game is edited, and the
/// overlay pauses it, plays it, stops it and starts it again; nothing while the game plays.
/// </summary>
public sealed class ParticlePreviewTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-particle-preview-{Guid.NewGuid():N}");
    private readonly World _world;
    private readonly Queued _engine;
    private readonly ParticlePreview _preview;
    private readonly ulong _effect;
    private readonly ulong _lamp;

    public ParticlePreviewTests()
    {
        Directory.CreateDirectory(_root);
        _world = World.Create(new WorldSetup { Assets = new AssetSetup(_root) });

        // A frame moves the effect on by the time it took, but by no more than this: so the frames a test counts are
        // as long on a busy machine as on a quiet one, and its third of a second lasts as many of them.
        _world.UseTimeSettings(new TimeSettings { FixedTimestep = 0.01, MaximumAllowedTimestep = 0.02 });
        _world.GameMode = GameMode.Editing;
        SceneLoad loaded = SceneFile.Apply(_world, SceneJson.Parse("""
            {
              "abyssScene": 14,
              "assets": [],
              "entities": [
                { "name": "Effect", "transform": {} },
                { "name": "Sparks", "parent": 0, "transform": {}, "components": { "ParticleEmitter": { "duration": 0.3, "looping": false, "start_lifetime": { "Constant": 0.2 }, "rate_over_time": { "Constant": 100.0 } } } },
                { "name": "Lamp", "transform": {} }
              ]
            }
            """), _world.CreateScene(), AssetDatabase.Empty, PrefabSource.None);
        _effect = loaded.Entities[0];
        _lamp = loaded.Entities[2];
        _engine = new Queued(_world);
        _preview = new ParticlePreview(_engine);
    }

    public void Dispose()
    {
        _world.Dispose();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// Picked, an effect plays at once, the overlay shown with how long and how many; paused it holds;
    /// what has no emitter picked, the overlay goes; and while the game plays, nothing is shown.
    /// </summary>
    [Fact]
    public void WhatIsPickedPlaysAndTheOverlayHoldsIt()
    {
        Frames([], 2);
        Assert.False(_preview.Shown);

        Frames([_effect], 3);
        Assert.True(_preview.Shown);
        Assert.True(_preview.State is { Emitters: 1, Playing: true, Count: > 0, Seconds: > 0f }, $"{_preview.State}");

        _preview.PlayOrPause();
        Frames([_effect], 1);
        ParticlePreviewState held = _preview.State;
        Frames([_effect], 3);
        Assert.True(_preview.Paused);
        Assert.Equal(held, _preview.State);

        _preview.PlayOrPause();
        Frames([_effect], 1);
        Assert.False(_preview.Paused);
        Assert.True(_preview.State.Seconds > held.Seconds);

        Frames([_lamp], 2);
        Assert.False(_preview.Shown);

        Frames([_effect], 2);
        Assert.True(_preview.Shown);
        Frames([_effect], 2, gamePlays: true);
        Assert.False(_preview.Shown);
    }

    /// <summary>
    /// Restart starts it from nothing at once, a frame's answer from before the click not heard; Stop
    /// takes every particle away and holds it at its start; and one played out plays again from its
    /// start as Play is pressed.
    /// </summary>
    [Fact]
    public void RestartStopAndAPlayedOutEffectStartAgain()
    {
        Frames([_effect], 4);
        Assert.True(_preview.State.Seconds > 0.05f);

        // Pressed after the frame's poll was posted, before it ran.
        _preview.Pump([_effect], gamePlays: false);
        _preview.Restart();
        _engine.Run();
        Assert.Equal(0f, _preview.State.Seconds);

        _preview.Stop();
        Frames([_effect], 3);
        Assert.True(_preview.Paused);
        Assert.Equal((0, 0f), (_preview.State.Count, _preview.State.Seconds));
        _preview.PlayOrPause();
        Frames([_effect], 2);
        Assert.True(_preview.State is { Playing: true, Count: > 0 }, $"{_preview.State}");

        // A third of a second's cycle and a fifth of a second's lives, then none.
        for (int frame = 0; frame < 100 && !_preview.Ended; frame++)
        {
            Frames([_effect], 1);
        }

        Assert.True(_preview.Ended, $"{_preview.State}");
        _preview.PlayOrPause();
        Frames([_effect], 2);
        Assert.False(_preview.Ended);
        Assert.True(_preview.State.Playing);
    }

    /// <summary>
    /// Asked how they are one question at a time, so a frame that takes a while leaves no pile of
    /// them behind it, and not at all while nothing is picked.
    /// </summary>
    [Fact]
    public void OneQuestionAtATimeAndNoneWhileNothingIsPicked()
    {
        _preview.Pump([], gamePlays: false);
        _preview.Pump([], gamePlays: false);
        Assert.Equal(0, _engine.Waiting);

        _preview.Pump([_effect], gamePlays: false);
        _preview.Pump([_effect], gamePlays: false);
        _preview.Pump([_effect], gamePlays: false);
        Assert.Equal(2, _engine.Waiting);

        _engine.Run();
        _preview.Pump([_effect], gamePlays: false);
        Assert.Equal(1, _engine.Waiting);
    }

    /// <summary>An editor frame: the overlay told what is picked, what was posted run, and the engine's frame.</summary>
    private void Frames(ulong[] picked, int count, bool gamePlays = false)
    {
        for (int frame = 0; frame < count; frame++)
        {
            _preview.Pump(picked, gamePlays);
            _engine.Run();
            _world.RunBevyFrame();
            _world.Tick();
            Thread.Sleep(15);
        }

        _preview.Pump(picked, gamePlays);
        _engine.Run();
    }

    /// <summary>An engine thread as the editor's is: posted work queued, and run together when the frame says.</summary>
    private sealed class Queued(World world) : IEngineGateway
    {
        private readonly Queue<Action<World>> _work = new();

        public void Post(Action<World> work) => _work.Enqueue(work);

        /// <summary>How much posted work has not run.</summary>
        public int Waiting => _work.Count;

        /// <summary>Runs what was posted, in the order it was.</summary>
        public void Run()
        {
            while (_work.TryDequeue(out Action<World>? work))
            {
                work(world);
            }
        }
    }
}
