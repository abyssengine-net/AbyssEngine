using Abyss.Native;

namespace Abyss.Core;

/// <summary>The id of a model's clip the engine loaded. See <see cref="MeshId"/>.</summary>
/// <remarks>
/// A clip is a piece of its model, named after the model's path, as a mesh is:
/// <c>models/fox.gltf#Walk</c>. It is played on an entity with an animator — a model's prefab has one
/// at its root wherever the model has clips or a skin — by <see cref="World.Play"/> or
/// <see cref="CommandBuffer.Play"/>.
/// </remarks>
/// <param name="Value">The engine's id.</param>
public readonly record struct ClipId(ulong Value)
{
    /// <summary>No clip.</summary>
    public static ClipId None => default;

    /// <summary>Whether this names no clip.</summary>
    public bool IsNone => Value == 0;

    /// <summary>The id as a person reads it: <c>clip 3</c>.</summary>
    public override string ToString() => Assets.Describe(Value);
}

/// <summary>One event on a clip, as its model's import settings wrote it.</summary>
/// <param name="Time">When, in seconds from the clip's start.</param>
/// <param name="Type">The name its struct is registered by: <c>Footstep</c>.</param>
/// <param name="Fields">Its fields, a JSON object, by their names, as a scene keeps a component's.</param>
public sealed record ClipEvent(float Time, string Type, string Fields)
{
    /// <summary>One out of what <c>abyss_clip_events</c> lists.</summary>
    internal static ClipEvent Read(System.Text.Json.JsonElement listed) =>
        new(
            listed.GetProperty("time").GetSingle(),
            listed.GetProperty("type").GetString() ?? string.Empty,
            // Written compactly whatever the file's indenting, so an event read back is the one written.
            listed.TryGetProperty("fields", out System.Text.Json.JsonElement fields) ? Compact(fields) : "{}");

    /// <summary>JSON as short as it is written with no spaces between its parts.</summary>
    private static string Compact(System.Text.Json.JsonElement element)
    {
        return JsonFiles.Text(writer =>
        {
            element.WriteTo(writer);
        });
    }
}

/// <summary>One event a clip fired on an animator, before its struct is made of its fields.</summary>
/// <param name="Animator">The animator: an entity with an <c>Animator</c>.</param>
/// <param name="Clip">The clip that fired it.</param>
/// <param name="Index">Which of the clip's events, in the order of their times; see <see cref="World.EventsOf"/>.</param>
/// <param name="Time">Its time on the clip, in seconds.</param>
/// <param name="Weight">How much of what is drawn the clip was: 1 alone.</param>
public readonly record struct FiredClipEvent(ulong Animator, ClipId Clip, int Index, float Time, float Weight);

/// <summary>One clip an animator plays, as <see cref="World.AnimatorOf"/> says it.</summary>
/// <param name="Clip">The clip.</param>
/// <param name="Time">How far into it it is, in seconds, within one time round.</param>
/// <param name="Duration">How long it is, in seconds; zero until it has landed.</param>
/// <param name="Weight">How much of what is drawn it is: 1 alone, less while it is faded in or out.</param>
/// <param name="Main">Whether it is the clip last played, which any other is fading out from.</param>
/// <param name="Loops">Whether it loops.</param>
/// <param name="Finished">Whether it played once and is done.</param>
public readonly record struct PlayingClip(ClipId Clip, float Time, float Duration, float Weight, bool Main, bool Loops, bool Finished);

/// <summary>How an action — a clip played from code — is getting on, or how it ended.</summary>
public enum ActionState
{
    /// <summary>
    /// No action of its id is known on the animator: never played there, one of the oldest of the
    /// last 64 it kept the ends of, or played before the game was edited and played again.
    /// </summary>
    Unknown = 0,

    /// <summary>It plays, or waits to: for the animator, or its controller, to be there.</summary>
    Playing = 1,

    /// <summary>It played to its end.</summary>
    Played = 2,

    /// <summary>It was stopped from code before its end, or the layer it played on was taken out of its controller.</summary>
    Stopped = 3,

    /// <summary>Another action took its place before its end.</summary>
    Replaced = 4,

    /// <summary>It never played: one of a higher priority played on its layer.</summary>
    Refused = 5,
}

/// <summary>
/// A clip played from code on an animator, as <see cref="World.Play"/> gives it: what
/// <see cref="World.StateOf(AnimationAction)"/> says how it is getting on by, and
/// <see cref="GameCode.Ended(AnimationAction)"/> waits for the end of.
/// </summary>
/// <param name="Animator">The animator it was played on.</param>
/// <param name="Id">Its id, the world's: never 0.</param>
public readonly record struct AnimationAction(ulong Animator, ulong Id)
{
    /// <summary>No action.</summary>
    public static AnimationAction None => default;

    /// <summary>Whether this names no action.</summary>
    public bool IsNone => Id == 0;
}

/// <summary>What an animator plays: each clip, the one last played first.</summary>
/// <param name="Clips">Each clip it plays, the one last played first; none when it plays nothing.</param>
public sealed record AnimatorState(IReadOnlyList<PlayingClip> Clips)
{
    /// <summary>The clip last played, which is what it plays once any fade is done; null for none.</summary>
    public PlayingClip? Main => Clips.Count > 0 && Clips[0].Main ? Clips[0] : null;

    /// <summary>The clip last played, or <see cref="ClipId.None"/>.</summary>
    public ClipId Clip => Main?.Clip ?? ClipId.None;

    /// <summary>How far into the clip last played it is, in seconds; zero for none.</summary>
    public float Time => Main?.Time ?? 0;

    /// <summary>Whether the clip last played played once and is done; false for none.</summary>
    public bool Finished => Main?.Finished ?? false;

    /// <summary>Whether it plays nothing.</summary>
    public bool Idle => Clips.Count == 0;

    /// <summary>Whether it plays a clip, as the clip last played or one fading out.</summary>
    public bool Plays(ClipId clip) => Clips.Any(playing => playing.Clip == clip);
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Starts loading a model's clip — <c>models/fox.gltf#Walk</c> — or a clip file —
    /// <c>sprites/coin.anim</c> — and returns the id it will be known by: a model's read with its skins
    /// and clips, off the frame, and a clip file at once; playable at once, moving what it plays on
    /// once it has landed. A clip file's frames are shown by the animator's own sprite; see
    /// <see cref="AnimationClipFiles"/>.
    /// </summary>
    /// <remarks>
    /// The same clip again is the same id, held once more, as a mesh's path is; each load is let go of
    /// with <see cref="Release(ClipId)"/>. <see cref="StateOf(ClipId)"/> says whether it has landed,
    /// and failed for a model with no clip of its name — whose clips the log lists.
    /// </remarks>
    /// <param name="path">The model's path under the asset root, <c>#</c>, and the clip's name.</param>
    /// <exception cref="AbyssException">Assets are not enabled, or the path names no clip.</exception>
    public ClipId LoadClip(string path)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);
        path = Reachable(path);

        ulong id;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_clip_load(_handle, path, &id), nameof(AbyssFfi.abyss_clip_load));
        }

        return new ClipId(id);
    }

    /// <summary>Starts loading a clip by its key — a model's, <c>Addresses.Fox.Walk</c>, or a clip file's — found by its identity wherever it is, then by its address.</summary>
    /// <param name="clip">The key the build wrote for a clip of an addressable model, or an addressable clip file.</param>
    public ClipId LoadClip(ClipAddress clip) => LoadClip(PathOf(clip));

    /// <summary>How far along a clip's load is.</summary>
    public AssetState StateOf(ClipId clip) => StateOf(clip.Value);

    /// <summary>What a clip was loaded by: its model's path, <c>#</c>, and its name.</summary>
    /// <exception cref="AbyssException">The world never gave out that id, or it has gone.</exception>
    public string PathOf(ClipId clip) => PathOf(clip.Value);

    /// <summary>Lets go of one load of a clip; what plays it plays it on, and it goes once nothing does.</summary>
    public void Release(ClipId clip) => Release(clip.Value);

    /// <summary>
    /// Plays a clip on an animator: faded in from what it was playing over <paramref name="fade"/>
    /// seconds, or cut to for zero; looping or once as <paramref name="loop"/> says, or as the clip's Loop
    /// setting says for null. Gives the action, to ask how it is getting on.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Playing what already plays carries it on</b>, so a system may ask for its clip every frame; one
    /// that played once and finished starts again. An entity with no animator yet (an instance not built)
    /// plays it once it has one.
    /// </para>
    /// <para>
    /// <b>Where a controller runs</b>, it plays over the list of the layer <paramref name="layer"/> names (the
    /// first for null), held until done or stopped. One action plays on a layer at a time: another takes
    /// its place unless the one playing has a higher <paramref name="priority"/>, when it is refused, so a
    /// flinch interrupts an attack only when it should. On an additive layer the clip's movement since its
    /// first frame is laid on. An unknown layer is the first, logged once. Without a controller, the layer
    /// and priority are not read.
    /// </para>
    /// <para>
    /// Not from a system, whose frame may be running: there, <see cref="CommandBuffer.Play"/>.
    /// </para>
    /// </remarks>
    /// <param name="entity">The animator: an entity with an <c>Animator</c>, the root of a model's instance.</param>
    /// <param name="clip">The clip.</param>
    /// <param name="fade">How long it takes to come in, in seconds; zero or more.</param>
    /// <param name="loop">Whether it loops; null for as the clip says.</param>
    /// <param name="layer">The controller's layer it plays on, by its name; null for the first.</param>
    /// <param name="priority">How much it matters: one playing on its layer is replaced only by one as high or higher.</param>
    /// <exception cref="AbyssException">The entity is not there, the clip id names none, or the fade is no time.</exception>
    public AnimationAction Play(ulong entity, ClipId clip, float fade = 0, bool? loop = null, string? layer = null, int priority = 0)
    {
        ThrowIfDisposed();
        ulong action;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_animator_play(_handle, entity, clip.Value, fade, LoopOf(loop), LayerOf(layer), priority, &action), nameof(AbyssFfi.abyss_animator_play));
        return new AnimationAction(entity, action);
    }

    /// <summary>How an action played on an animator is getting on, or how it ended.</summary>
    /// <param name="action">The action, as <see cref="Play"/> gave it.</param>
    /// <exception cref="AbyssException">Its animator is not there.</exception>
    public ActionState StateOf(AnimationAction action)
    {
        ThrowIfDisposed();
        uint state;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_animator_action(_handle, action.Animator, action.Id, &state), nameof(AbyssFfi.abyss_animator_action));
        return (ActionState)state;
    }

    /// <summary>
    /// Has a layer of an animator a controller runs laid over the layers under it as much as
    /// <paramref name="weight"/>, from 0 to 1, going there from where it is over
    /// <paramref name="fade"/> seconds: in place of its file's weight, until the game stops.
    /// </summary>
    /// <remarks>
    /// Asked before the controller is read, it is set once it is. The first layer, which every other
    /// is laid over, is not weighed. Not from a system: there, <see cref="CommandBuffer.SetLayerWeight"/>.
    /// </remarks>
    /// <param name="entity">The animator.</param>
    /// <param name="layer">The layer, by its name.</param>
    /// <param name="weight">How much of it is laid over: held to 0 to 1.</param>
    /// <param name="fade">How long it takes to get there, in seconds; zero or more.</param>
    /// <exception cref="AbyssException">The entity is not there, no controller runs it as the game plays, the weight is not a number or the fade is no time.</exception>
    public void SetLayerWeight(ulong entity, string layer, float weight, float fade = 0)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(layer);
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_animator_layer_weight(_handle, entity, LayerOf(layer), weight, fade), nameof(AbyssFfi.abyss_animator_layer_weight));
    }

    /// <summary>
    /// Holds an animator <paramref name="time"/> seconds into a clip, paused there, as an editor's
    /// playhead shows it: played looping, and held. Asked again with another time, it moves there;
    /// with another clip, that one is cut to, and nothing else is drawn with it.
    /// </summary>
    /// <remarks>
    /// A clip new to the animator is drawn a frame later, once Bevy has taken in the graph it was
    /// added to. An entity with no animator yet plays it once it has one, and is held at the next
    /// asking.
    /// </remarks>
    /// <param name="entity">The animator.</param>
    /// <param name="clip">The clip.</param>
    /// <param name="time">How far into it, in seconds; zero or more.</param>
    /// <exception cref="AbyssException">The entity is not there, the clip id names none, or the time is none.</exception>
    public void Pose(ulong entity, ClipId clip, float time)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_animator_pose(_handle, entity, clip.Value, time), nameof(AbyssFfi.abyss_animator_pose));
    }

    /// <summary>
    /// What a curve writing <paramref name="field"/> — <c>BackgroundColor.a</c>, <c>Node.width</c> —
    /// would start from on <paramref name="entity"/>, as it is shown: the copy a UI document's canvas
    /// draws for an element of the draft among it, as its sheets style it. A color's part in sRGB, an
    /// angle in degrees, a length in its own unit, one the layout works out as wide or tall as it was
    /// laid out, in pixels. Null where the entity carries no such component.
    /// </summary>
    /// <exception cref="AbyssException">The field is not one a curve can write; the message says why.</exception>
    public unsafe (float Value, LengthUnit Unit)? CurveValue(ulong entity, string field)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(field);
        float value;
        uint unit;
        uint found;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_curve_value(_handle, entity, field, &value, &unit, &found), nameof(AbyssFfi.abyss_curve_value));
        return found == 0 ? null : (value, (LengthUnit)unit);
    }

    /// <summary>
    /// Holds the copy a UI document's canvas draws for the draft's animator <paramref name="entity"/>
    /// <paramref name="time"/> seconds into <paramref name="clip"/>, as the Animation window's playhead
    /// shows it: its curves written into the copy alone, never the document. Asked each frame, as the
    /// copy is made again whenever the document changes. False where the canvas draws no copy of it.
    /// </summary>
    public unsafe bool PoseUiCanvas(ulong entity, ClipId clip, float time)
    {
        ThrowIfDisposed();
        uint found;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_canvas_pose(_handle, entity, clip.Value, time, &found), nameof(AbyssFfi.abyss_ui_canvas_pose));
        return found != 0;
    }

    /// <summary>Lets go of the copy <see cref="PoseUiCanvas"/> held, what its clip wrote put back. False where the canvas draws no copy of it.</summary>
    public unsafe bool EndUiCanvasPose(ulong entity)
    {
        ThrowIfDisposed();
        uint found;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_canvas_pose_end(_handle, entity, &found), nameof(AbyssFfi.abyss_ui_canvas_pose_end));
        return found != 0;
    }

    /// <summary>
    /// Shows the scene's objects under the animator <paramref name="entity"/> <paramref name="time"/>
    /// seconds into <paramref name="clip"/>, as the Animation window's playhead shows them: its curves'
    /// values and its turns written into what is drawn alone, from the next frame until
    /// <see cref="EndScenePose"/>; asked again, moved there. What the editor reads and saves between
    /// frames — the Inspector, a save, an undo — is the scene as it is. Nothing is shown while the
    /// game plays. The editor's alone: a game's executable is built without it.
    /// </summary>
    /// <returns>Whether the clip writes anything a pose shows: a value of Bevy's or a plugin's, or a turn.</returns>
    /// <exception cref="AbyssException">The entity is not there, the clip is none the world has, or the time is not one.</exception>
    public unsafe bool PoseScene(ulong entity, ClipId clip, float time)
    {
        ThrowIfDisposed();
        uint shows;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_scene_pose(_handle, entity, clip.Value, time, &shows), nameof(AbyssFfi.abyss_scene_pose));
        return shows != 0;
    }

    /// <summary>Lets go of what <see cref="PoseScene"/> showed under <paramref name="entity"/>: drawn as it is from the next frame. Nothing where none is shown.</summary>
    public unsafe void EndScenePose(ulong entity)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_scene_pose_end(_handle, entity), nameof(AbyssFfi.abyss_scene_pose_end));
    }

    /// <summary>
    /// The events clips fired on the last frame, in the order they fired: of the clips an animator
    /// plays at once, only the one drawn most fires, and a clip held by <see cref="Pose"/> fires
    /// none.
    /// </summary>

    public IReadOnlyList<FiredClipEvent> FiredClipEvents()
    {
        ThrowIfDisposed();

        uint count;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_animation_fired(_handle, null, 0, &count), nameof(AbyssFfi.abyss_animation_fired));
        if (count == 0)
        {
            return [];
        }

        var fired = new NativeFiredEvent[count];
        fixed (NativeFiredEvent* into = fired)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_animation_fired(_handle, into, count, &count), nameof(AbyssFfi.abyss_animation_fired));
        }

        return [.. fired.Take((int)count).Select(one => new FiredClipEvent(one.Animator, new ClipId(one.Clip), (int)one.Index, one.Time, one.Weight))];
    }

    /// <summary>
    /// The events on a clip, in the order of their times, as its model's import settings wrote them;
    /// none until the clip has landed.
    /// </summary>
    /// <param name="clip">The clip.</param>
    /// <exception cref="AbyssException">The clip id names no clip.</exception>
    public IReadOnlyList<ClipEvent> EventsOf(ClipId clip)
    {
        ThrowIfDisposed();

        string json = World.CallForText(
            (output, capacity, written) => AbyssFfi.abyss_clip_events(_handle, clip.Value, output, capacity, written),
            nameof(AbyssFfi.abyss_clip_events));
        using var document = System.Text.Json.JsonDocument.Parse(json);
        return [.. document.RootElement.EnumerateArray().Select(ClipEvent.Read)];
    }

    /// <summary>
    /// Stops every clip an animator plays, at once, and what was played on it before it had an
    /// animator. On one a controller runs, stops only what code played over its layers' lists —
    /// over <paramref name="layer"/>'s alone where it is named — and the lists take over again.
    /// </summary>
    /// <param name="entity">The animator.</param>
    /// <param name="layer">The controller's layer whose action is stopped, by its name; null for every layer's.</param>
    /// <exception cref="AbyssException">The entity is not there.</exception>
    public void Stop(ulong entity, string? layer = null)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_animator_stop(_handle, entity, LayerOf(layer)), nameof(AbyssFfi.abyss_animator_stop));
    }

    /// <summary>
    /// How far an animator's clips moved it on the last frame, their root motion mixed as their
    /// poses are: its travel in its own space as it stood, and its turning about its up axis. What
    /// moves the entity where its Animator's Apply Root Motion is on, and what code moves it by
    /// itself where it is off; <see cref="RootMotionStep.None"/> for an animator that has played no
    /// clip with root motion.
    /// </summary>
    /// <param name="animator">The animator.</param>
    /// <exception cref="AbyssException">The entity is not there.</exception>
    public RootMotionStep RootMotionOf(ulong animator)
    {
        ThrowIfDisposed();
        System.Numerics.Vector3 moved;
        float turned;
        uint found;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_root_motion(_handle, animator, (float*)&moved, &turned, &found), nameof(AbyssFfi.abyss_root_motion));
        return found == 0 ? RootMotionStep.None : new RootMotionStep(moved, turned);
    }

    /// <summary>
    /// Makes a component one that takes root motion: an animator on or under an entity carrying it, with
    /// Apply Root Motion on, does not move; what it would have moved goes to that entity, in world space,
    /// for <see cref="TakeRootMotion"/>. For a character controller that moves through physics, so it
    /// collides and climbs slopes. Asked again, nothing changes.
    /// </summary>
    /// <param name="component">The component, as <c>world.Component&lt;T&gt;().Id</c> gives it.</param>
    /// <exception cref="AbyssException">This world never gave out the component.</exception>
    public void ClaimRootMotion(ComponentId component)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_root_motion_claim(_handle, component.Value), nameof(AbyssFfi.abyss_root_motion_claim));
    }

    /// <summary>
    /// The root motion given to an entity carrying a component that takes it since it was last
    /// taken (<see cref="ClaimRootMotion"/>): the travel in the world, and the turning about the up
    /// axis, of every animator on it or under it, added up; none left after.
    /// <see cref="RootMotionStep.None"/> for an entity given none.
    /// </summary>
    /// <param name="entity">The entity that takes it.</param>
    /// <exception cref="AbyssException">The entity is not there.</exception>
    public RootMotionStep TakeRootMotion(ulong entity)
    {
        ThrowIfDisposed();
        System.Numerics.Vector3 moved;
        float turned;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_root_motion_take(_handle, entity, (float*)&moved, &turned), nameof(AbyssFfi.abyss_root_motion_take));
        return new RootMotionStep(moved, turned);
    }

    /// <summary>What an animator plays: each clip, its time and length, its weight while it fades, the one last played first.</summary>
    /// <param name="entity">The animator.</param>
    /// <exception cref="AbyssException">The entity is not there, or has no animator.</exception>
    public AnimatorState AnimatorOf(ulong entity)
    {
        ThrowIfDisposed();

        Span<NativeClipState> held = stackalloc NativeClipState[8];
        uint written;
        uint total;
        fixed (NativeClipState* clips = held)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_animator_state(_handle, entity, clips, (uint)held.Length, &written, &total), nameof(AbyssFfi.abyss_animator_state));
        }

        NativeClipState[] read = held[..(int)written].ToArray();
        if (total > written)
        {
            read = new NativeClipState[total];
            fixed (NativeClipState* clips = read)
            {
                AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_animator_state(_handle, entity, clips, total, &written, &total), nameof(AbyssFfi.abyss_animator_state));
            }

            read = read[..(int)written];
        }

        return new AnimatorState([.. read.Select(clip => new PlayingClip(
            new ClipId(clip.Clip),
            clip.Time,
            clip.Duration,
            clip.Weight,
            (clip.Flags & 1) != 0,
            (clip.Flags & 2) != 0,
            (clip.Flags & 4) != 0))]);
    }

    /// <summary>How a layer's name crosses: its key, or 0 for none, the first or every layer.</summary>
    internal static ulong LayerOf(string? layer) => string.IsNullOrEmpty(layer) ? 0 : ControllerLayer.KeyOf(layer);

    /// <summary>How a play's loop crosses: 0 as the clip says, 1 looping, 2 once.</summary>
    internal static uint LoopOf(bool? loop) => loop switch
    {
        null => 0,
        true => 1,
        false => 2,
    };
}
