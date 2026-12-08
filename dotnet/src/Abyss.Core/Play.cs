using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>Which of a game's systems run on a world's frames.</summary>
/// <remarks>
/// Numbered as the native library numbers them. A system that runs always reads
/// <see cref="World.GameMode"/> to tell editing from playing.
/// </remarks>
public enum GameMode
{
    /// <summary>
    /// Open in an editor and not playing: only the plugins marked
    /// <see cref="ExecuteAlwaysAttribute"/> run.
    /// </summary>
    Editing = 0,

    /// <summary>All of it runs. A game on its own is always playing.</summary>
    Playing = 1,

    /// <summary>None of it runs, what always runs included: a game held in Play mode.</summary>
    Paused = 2,
}

// Playing, and not. An editor has a game open without playing it, and the engine runs what a
// game's Rust plugins add to Bevy's schedules as GameMode says: what always runs unless paused, and
// the rest only while playing. A game on its own always plays; an editor says Editing before its
// first frame, and Playing, with RestartGame, at Play. The game's C# systems are in schedules whoever
// plays the game runs, so they need no switch here. See `abyss_core::game`.
//
// Snapshot keeps what every entity holds, and WorldSnapshot.Restore puts it back onto the same
// entities, which is what Stop does.
public sealed unsafe partial class World
{
    /// <summary>Which of the game's own systems - its Rust plugins' - run on this world's frames.</summary>
    /// <remarks>
    /// <see cref="GameMode.Playing"/> in a new world, so a game plays from its first frame. Setting
    /// it takes effect from the next of the game's schedules to run, which may be later in the same
    /// frame: set from inside the frame loop, the game's <c>Update</c> and what follows it run in
    /// that frame. Bevy's clock, which the game's Rust systems read, is held while it says
    /// <see cref="GameMode.Paused"/>, so the game's time does not move while it is paused.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">Set to a value that is not one of the modes.</exception>
    public GameMode GameMode
    {
        get
        {
            ThrowIfDisposed();
            uint mode;
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_game_mode(_handle, &mode));
            return (GameMode)mode;
        }

        set
        {
            ThrowIfDisposed();
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "Not a game mode.");
            }

            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_game_set_mode(_handle, (uint)value));
        }
    }

    /// <summary>
    /// Makes the next frame the game plays its first again: its startup systems run before it, as
    /// they did before its first, and Bevy's clock, which its Rust systems read, starts again from
    /// zero. What an editor does at every Play. What always runs is not started again; it has been
    /// running all along.
    /// </summary>
    public void RestartGame()
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_game_restart(_handle));
    }

    /// <summary>
    /// Ends the game the world plays, once its schedules have stopped: every UI document's class told it is
    /// hidden and every document taken away, the settings the game shared saved where they changed and let go
    /// of, and its network stopped, telling the other side. What runs a game calls it as the game stops: the engine's player as it quits, and an editor at
    /// Stop and before it loads the game's code again.
    /// </summary>
    /// <remarks>
    /// An editor shows each document again as a preview, afresh, in the next frame. The game's classes are let
    /// go of with it, so the code they came from can be unloaded.
    /// </remarks>
    public void EndGame()
    {
        ThrowIfDisposed();
        Ui.End(despawn: true);
        Preferences.LetGo();
        _network?.Stop();
    }

    /// <summary>
    /// Lets the game have the whole of the next frame, and holds it again at the start of the one
    /// after: what an editor's Step does. <see cref="GameMode"/> says <see cref="GameMode.Playing"/>
    /// for that frame and <see cref="GameMode.Paused"/> from the next.
    /// </summary>
    /// <remarks>
    /// The whole of a frame from its start, so Bevy's clock moves on by that frame, as it would had
    /// the game been playing: held while the game is paused, it cannot be let go of halfway through
    /// a frame it has already been read in. Setting <see cref="GameMode"/> forgets a step not yet
    /// taken.
    /// </remarks>
    public void StepGame()
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_game_step(_handle));
    }

    /// <summary>Keeps what every entity holds, to be put back with <see cref="WorldSnapshot.Restore"/>.</summary>
    /// <param name="except">
    /// Entities to leave out, and alone when it is put back: what the caller drives itself, such as
    /// an editor's camera. The engine's own entities - windows, observers - are always left alone.
    /// </param>
    /// <exception cref="AbyssException">An id in <paramref name="except"/> is not one.</exception>
    public WorldSnapshot Snapshot(ReadOnlySpan<ulong> except = default)
    {
        ThrowIfDisposed();

        nint snapshot;
        fixed (ulong* ids = except)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_world_snapshot(_handle, ids, (uint)except.Length, &snapshot));
        }

        return new WorldSnapshot(this, snapshot);
    }

    /// <summary>
    /// Keeps what every entity holds as <see cref="Snapshot"/> does, and every material the world holds besides:
    /// what an editor keeps as a game begins to play, so that <see cref="WorldSnapshot.Restore"/> also puts back what
    /// the game did to a material - a value set, a tween - stopping its tweens of materials first.
    /// </summary>
    /// <remarks>
    /// A material file's is read again from its file, which keeps what the Inspector saved to it as the game played;
    /// any other material is put back as it was. Only what changed is put back.
    /// </remarks>
    /// <inheritdoc cref="Snapshot" path="/param"/>
    /// <exception cref="AbyssException">An id in <paramref name="except"/> is not one.</exception>
    public WorldSnapshot SnapshotForPlay(ReadOnlySpan<ulong> except = default)
    {
        ThrowIfDisposed();

        nint snapshot;
        fixed (ulong* ids = except)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_world_snapshot_for_play(_handle, ids, (uint)except.Length, &snapshot));
        }

        return new WorldSnapshot(this, snapshot);
    }
}

/// <summary>What a world's entities held at one moment, to restore onto the same entities.</summary>
/// <remarks>
/// <para>
/// It restores onto the same entities, not by saving and reloading a scene, since a selection, the
/// hierarchy's folded rows and the undo history refer to entity ids.
/// </para>
/// <para>
/// Every copyable value is kept: through Bevy's reflection for Bevy's and plugins' components, and as
/// bytes for C# ones; what cannot be copied is listed in <see cref="Unkept"/>. Restoring despawns what
/// appeared since, recreates what was removed under new ids (<see cref="SnapshotRestore.Respawned"/>),
/// and rebuilds the hierarchy's order if anything moved. See <c>abyss_core::snapshot</c>. The game's
/// resources (a score, a level) are restored the same way: changes written back, new ones removed,
/// removed ones restored. Only the game's; see <see cref="Resources"/>.
/// </para>
/// </remarks>
public sealed unsafe class WorldSnapshot : IDisposable
{
    private readonly World _world;
    private nint _handle;

    internal WorldSnapshot(World world, nint handle)
    {
        _world = world;
        _handle = handle;

        using JsonDocument report = Report();
        Entities = report.RootElement.GetProperty("entities").GetInt32();
        Resources = report.RootElement.GetProperty("resources").GetInt32();
        Unkept = [.. report.RootElement.GetProperty("unkept").EnumerateArray().Select(name => name.GetString() ?? string.Empty)];
    }

    /// <summary>How many entities it holds.</summary>
    public int Entities { get; }

    /// <summary>
    /// How many of the game's resources it holds the values of: every resource declared from C#,
    /// and a Rust one whose type comes from a crate that names one of the game's plugins. The
    /// engine's and Bevy's are left as they are. See <c>abyss_core::snapshot</c>, <i>A game's
    /// resources</i>.
    /// </summary>
    public int Resources { get; }

    /// <summary>
    /// The components on its entities whose values it could not keep, by name, once each: a value
    /// that owns something and cannot be reflected. Putting it back leaves what they hold alone.
    /// </summary>
    public IReadOnlyList<string> Unkept { get; }

    /// <summary>Puts every entity back as it was; see the class remarks. May be done more than once.</summary>
    /// <exception cref="ObjectDisposedException">It, or its world, has been disposed.</exception>
    public SnapshotRestore Restore()
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        _world.ThrowIfDisposed();

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_snapshot_restore(_world.CheckedHandle, _handle));

        // Entities came and went, so every chunk pointer this side holds is stale.
        _world.RefreshVersion();

        using JsonDocument report = Report();
        List<(ulong Was, ulong Is)> respawned = [];

        foreach (JsonElement pair in report.RootElement.GetProperty("respawned").EnumerateArray())
        {
            respawned.Add((pair[0].GetUInt64(), pair[1].GetUInt64()));
        }

        // A C# component comes back as its bytes, so what one names that came back is named as it is now.
        _world.Repoint(respawned);

        return new SnapshotRestore(respawned, report.RootElement.GetProperty("despawned").GetInt32());
    }

    /// <summary>
    /// The first thing the world holds otherwise than this kept it, in a few words - "Transform on
    /// 5v1" - or null where it holds the same: the same entities, each with the same components and
    /// values, in the same hierarchy in the same order, and the game's resources the same. What an
    /// editor asks after a command it ran, to tell whether it changed anything.
    /// </summary>
    /// <remarks>
    /// Values compared as Bevy's reflection compares them, a C# component's by its bytes; what it
    /// could not keep (<see cref="Unkept"/>) is not asked about. About as long as taking it.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">It, or its world, has been disposed.</exception>
    public string? Changed()
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        _world.ThrowIfDisposed();

        uint changed;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_snapshot_changed(_world.CheckedHandle, _handle, &changed));
        if (changed == 0)
        {
            return null;
        }

        using JsonDocument report = Report();
        return report.RootElement.GetProperty("changed").GetString();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        AbyssFfi.abyss_snapshot_destroy(_handle);
        _handle = 0;
        GC.SuppressFinalize(this);
    }

    /// <summary>Lets go of what it keeps once nothing holds it: an undo history it was dropped from.</summary>
    ~WorldSnapshot() => AbyssFfi.abyss_snapshot_destroy(_handle);

    private JsonDocument Report()
    {
        nint handle = _handle;
        string text = World.CallForText(
            (output, capacity, written) => AbyssFfi.abyss_snapshot_report(handle, output, capacity, written),
            nameof(AbyssFfi.abyss_snapshot_report));

        return JsonDocument.Parse(text);
    }
}

/// <summary>What putting a <see cref="WorldSnapshot"/> back did.</summary>
/// <param name="Respawned">
/// Entities that had gone and are back, as their old id and their new one: Bevy gives an id out
/// once, so something that pointed at the old one - a selection - has to be pointed at the new.
/// </param>
/// <param name="Despawned">How many entities that appeared since were taken away.</param>
public sealed record SnapshotRestore(IReadOnlyList<(ulong Was, ulong Is)> Respawned, int Despawned);
