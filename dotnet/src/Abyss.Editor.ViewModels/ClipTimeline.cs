using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A clip's timeline under a model's Animation section: which clip is picked, where its playhead
/// is, and whether it plays, which the model's preview shows.
/// </summary>
/// <remarks>
/// <para>
/// <b>Picked from its row.</b> Picking another clip starts it at its beginning, stopped; picking the
/// one picked again picks none, and the preview shows the model as it was bound.
/// </para>
/// <para>
/// <b>Played round and round.</b> The preview plays a clip again from its start at its end whatever
/// its Loop says, as a clip is looked at rather than played by a game: Loop is what a game gets.
/// </para>
/// </remarks>
public sealed class ClipTimeline
{
    /// <summary>The ruler's steps, in seconds, from the finest; one at least this many pixels apart is used.</summary>
    private static readonly float[] Steps = [0.01f, 0.02f, 0.05f, 0.1f, 0.2f, 0.5f, 1f, 2f, 5f, 10f, 20f, 30f, 60f];

    /// <summary>The clip picked, or null for none.</summary>
    public ModelClip? Clip { get; private set; }

    /// <summary>Where the playhead is, in seconds from the clip's start.</summary>
    public float Time { get; private set; }

    /// <summary>Whether it plays.</summary>
    public bool Playing { get; private set; }

    /// <summary>Which of the clip's events is picked, in the order of their times, or null for none.</summary>
    public int? PickedEvent { get; private set; }

    /// <summary>Which of the clip's curves is picked, or null for none.</summary>
    public int? PickedCurve { get; private set; }

    /// <summary>Which key of the picked curve is picked, in the order of their times, or null for none.</summary>
    public int? PickedKey { get; private set; }

    /// <summary>Which of the clip's sync markers is picked, in the order of their times, or null for none.</summary>
    public int? PickedMarker { get; private set; }

    /// <summary>An event, a sync marker or a curve picked: what else picks along the same lanes lets go of its own.</summary>
    public event Action? Picked;

    /// <summary>Picks one of the clip's events, by where it is in the order of their times, and no curve or marker; null for none.</summary>
    /// <param name="index">Which.</param>
    public void PickEvent(int? index)
    {
        PickedEvent = index is >= 0 ? index : null;
        if (PickedEvent is not null)
        {
            (PickedCurve, PickedKey, PickedMarker) = (null, null, null);
            Picked?.Invoke();
        }
    }

    /// <summary>Picks one of the clip's sync markers, by where it is in the order of their times, and no event or curve; null for none.</summary>
    /// <param name="index">Which.</param>
    public void PickMarker(int? index)
    {
        PickedMarker = index is >= 0 ? index : null;
        if (PickedMarker is not null)
        {
            (PickedEvent, PickedCurve, PickedKey) = (null, null, null);
            Picked?.Invoke();
        }
    }

    /// <summary>Picks one of the clip's curves, and one of its keys or none, and no event or marker; null for no curve.</summary>
    /// <param name="curve">Which curve.</param>
    /// <param name="key">Which of its keys, in the order of their times.</param>
    public void PickCurve(int? curve, int? key = null)
    {
        PickedCurve = curve is >= 0 ? curve : null;
        PickedKey = PickedCurve is not null && key is >= 0 ? key : null;
        if (PickedCurve is not null)
        {
            (PickedEvent, PickedMarker) = (null, null);
            Picked?.Invoke();
        }
    }

    /// <summary>How long the picked clip is, in seconds; zero for none.</summary>
    public float Duration => Clip?.Duration ?? 0f;

    /// <summary>
    /// How far past the clip's end the playhead may go, in seconds from its start: where a key is put
    /// to make the clip longer, as the Animation window's ruler shows past the end of a clip an Animator plays. Zero, the
    /// clip's end, for a model's.
    /// </summary>
    public float Reach { get; set; }

    /// <summary>The furthest the playhead goes: the clip's end, or <see cref="Reach"/> past it.</summary>
    private float Furthest => MathF.Max(Duration, Reach);

    /// <summary>Where the playhead is, and how long the clip is: <c>0.30 / 0.71 s</c>.</summary>
    public string TimeText => FormattableString.Invariant($"{Time:0.00} / {Duration:0.00} s");

    /// <summary>
    /// Picks <paramref name="clip"/>: at its start, stopped. The clip picked already, picked again,
    /// picks none.
    /// </summary>
    /// <param name="clip">The clip, or null for none.</param>
    public void Pick(ModelClip? clip)
    {
        if (clip is not null && Clip?.Name == clip.Name)
        {
            clip = null;
        }

        Clip = clip;
        Time = 0f;
        Playing = false;
        PickedEvent = null;
        (PickedCurve, PickedKey, PickedMarker) = (null, null, null);
    }

    /// <summary>
    /// Takes in a model's clips as its import has them now: the clip picked kept by its name, at its
    /// new length, and none picked if it is gone.
    /// </summary>
    /// <param name="clips">The model's clips.</param>
    public void Refresh(IReadOnlyList<ModelClip> clips)
    {
        ArgumentNullException.ThrowIfNull(clips);
        if (Clip is null)
        {
            return;
        }

        if (clips.FirstOrDefault(clip => clip.Name == Clip.Name) is { } kept)
        {
            Clip = kept;
            Time = Math.Clamp(Time, 0f, Furthest);
        }
        else
        {
            Pick(null);
        }
    }

    /// <summary>Moves the playhead to <paramref name="time"/>, within the clip, or as far as <see cref="Reach"/> lets it past.</summary>
    /// <param name="time">Seconds from its start.</param>
    public void Seek(float time) => Time = float.IsFinite(time) ? Math.Clamp(time, 0f, Furthest) : 0f;

    /// <summary>Moves the playhead to the clip's start.</summary>
    public void ToStart() => Time = 0f;

    /// <summary>Plays it, or stops it where it is. Nothing, with no clip picked.</summary>
    public void TogglePlay() => Playing = Clip is not null && !Playing;

    /// <summary>
    /// Moves the playhead on by <paramref name="seconds"/> while it plays, from the start again at
    /// the clip's end.
    /// </summary>
    /// <param name="seconds">How long the frame took.</param>
    public void Advance(float seconds)
    {
        if (!Playing || Duration <= 0f || !(seconds > 0f) || !float.IsFinite(seconds))
        {
            return;
        }

        Time = (Time + seconds) % Duration;
    }

    /// <summary>
    /// The step between the ruler's marks: the finest of 0.01, 0.02, 0.05, 0.1 ... seconds that leaves
    /// <paramref name="apart"/> pixels between two marks on a ruler <paramref name="width"/> pixels
    /// wide.
    /// </summary>
    /// <param name="duration">How long the clip is, in seconds.</param>
    /// <param name="width">How wide the ruler is, in pixels.</param>
    /// <param name="apart">The fewest pixels between two marks.</param>
    public static float StepOf(float duration, float width, float apart = 48f)
    {
        if (!(duration > 0f) || !(width > 0f))
        {
            return 1f;
        }

        foreach (float step in Steps)
        {
            if (step / duration * width >= apart)
            {
                return step;
            }
        }

        return Steps[^1];
    }
}
