using System.Numerics;
using Abyss.Core;

namespace Abyss.Orbit;

/// <summary>
/// The panel of <c>scenes/tweens.scene</c>, <c>ui/tweens.ui</c>: it comes in from the left as it fades in,
/// fills its bar and turns its swatch's color, and starts the tween of each <see cref="Tweened"/> of the
/// scene. Stop leaves them where they are, Complete sends them to their ends, Again starts them over, and
/// Slow runs the game's time at a quarter, which every tween follows but the pulse's.
/// </summary>
partial class TweensView
{
    /// <summary>The tweens it started last, which its buttons stop and complete.</summary>
    private readonly List<TweenId> _tweens = [];

    /// <summary>Where each tweened entity stood as the panel first started it, which it starts from again.</summary>
    private readonly Dictionary<ulong, Vector3> _homes = [];

    private bool _slow;

    partial void OnShown()
    {
        World.Tween(Panel.Entity, Fields.UiTransform.Translation, to: Vector2.Zero, seconds: 0.6f, ease: Ease.OutCubic, from: new Vector2(-480f, 0f));
        World.Tween(Panel.Entity, Fields.UiOpacity.Opacity, to: 1f, seconds: 0.6f, from: 0f);
        World.Tween(Panel.Entity, Fields.BackdropFilter.Blur, to: 2f, seconds: 0.6f, ease: Ease.OutCubic, from: 0f);
        Start();
        Status.SetText($"Started {_tweens.Count} tweens.");
    }

    partial void OnStopClicked()
    {
        int stopped = 0;
        foreach (TweenId tween in _tweens)
        {
            stopped += World.StopTween(tween) ? 1 : 0;
        }

        Status.SetText($"Stopped {stopped}: each stays where it was.");
    }

    partial void OnCompleteClicked()
    {
        int completed = 0;
        foreach (TweenId tween in _tweens)
        {
            completed += World.CompleteTween(tween) ? 1 : 0;
        }

        Status.SetText($"Completed {completed}: each went to its end.");
    }

    partial void OnAgainClicked()
    {
        Start();
        Status.SetText($"Started {_tweens.Count} tweens again.");
    }

    partial void OnSlowClicked()
    {
        _slow = !_slow;
        World.Time.Scale = _slow ? 0.25f : 1f;
        SlowLabel.SetText(_slow ? "Fast" : "Slow");
        Status.SetText(_slow ? "Game time at a quarter: the pulse keeps real time." : "Game time at full speed.");
    }

    /// <summary>Starts the panel's own tweens and each tweened entity's, from where each starts.</summary>
    private void Start()
    {
        _tweens.Clear();
        _tweens.Add(World.Tween(Fill.Entity, Fields.Node.Width, to: UiLength.Percent(100f), seconds: 2f, ease: Ease.InOutSine, loops: Loops.Forever, pingPong: true, from: UiLength.Percent(0f)));
        _tweens.Add(World.Tween(Swatch.Entity, Fields.BackgroundColor.Color, to: new Color(0.36f, 0.62f, 1f), seconds: 1.5f, ease: Ease.InOutSine, loops: Loops.Forever, pingPong: true, from: new Color(0.95f, 0.45f, 0.3f)));

        foreach ((ulong entity, Tweened show, Vector3 home) in Found())
        {
            Vector3 from = _homes.TryAdd(entity, home) ? home : _homes[entity];
            switch (show.Show)
            {
                case TweenShow.Slide:
                    _tweens.Add(World.Tween(entity, Fields.Transform.Translation, to: from + show.By, seconds: show.Seconds, ease: Ease.InOutSine, loops: Loops.Forever, pingPong: true, from: from));
                    break;
                case TweenShow.Pulse:
                    _tweens.Add(World.Tween(entity, Fields.Transform.Scale, to: show.By, seconds: show.Seconds, ease: Ease.OutBack, loops: Loops.Forever, pingPong: true, unscaled: true, from: Vector3.One));
                    break;
                case TweenShow.Glow:
                    _tweens.Add(World.Tween(entity, Fields.PointLight.Color, to: new Color(show.By.X, show.By.Y, show.By.Z), seconds: show.Seconds, ease: Ease.InOutSine, loops: Loops.Forever, pingPong: true, from: new Color(1f, 0.55f, 0.2f)));
                    _tweens.Add(World.Tween(entity, Fields.PointLight.Intensity, to: 2_000_000f, seconds: show.Seconds, ease: Ease.InOutSine, loops: Loops.Forever, pingPong: true, from: 200_000f));
                    break;
                case TweenShow.Bob:
                    _tweens.Add(World.Tween(entity, Fields.Wobble.Height, to: show.By.X, seconds: show.Seconds, ease: Ease.InOutSine, loops: Loops.Forever, pingPong: true, from: 0f));
                    break;
                case TweenShow.Twirl:
                    _tweens.Add(World.Tween(entity, Fields.Abyss.Physics3D.Rigidbody3D.AngularVelocity, to: show.By, seconds: show.Seconds, ease: Ease.InOutSine, loops: Loops.Forever, pingPong: true, from: -show.By));
                    break;
                case TweenShow.Shine when World.MaterialOf(entity) is { } material:
                    _tweens.Add(World.Tween(material, Shaders.Standard.Emissive, to: new Color(show.By.X, show.By.Y, show.By.Z), seconds: show.Seconds, ease: Ease.InOutSine, loops: Loops.Forever, pingPong: true, from: Color.Black));
                    break;
            }
        }
    }

    /// <summary>Each tweened entity, its tween and where it stands: found before any is tweened, as a tween can move an entity's chunk.</summary>
    private List<(ulong Entity, Tweened Show, Vector3 Home)> Found()
    {
        var found = new List<(ulong, Tweened, Vector3)>();
        using Query query = World.CreateQuery(World.Component<Tweened>().Read(), World.Transform().Read());
        using ChunkCollection chunks = query.Resolve();
        foreach (Chunk chunk in chunks)
        {
            ReadOnlySpan<Tweened> shows = chunk.GetReadOnlySpan<Tweened>(0);
            ReadOnlySpan<Transform> transforms = chunk.GetReadOnlySpan<Transform>(1);
            ReadOnlySpan<ulong> entities = chunk.Entities;
            for (int at = 0; at < entities.Length; at++)
            {
                found.Add((entities[at], shows[at], transforms[at].Translation));
            }
        }

        return found;
    }
}
