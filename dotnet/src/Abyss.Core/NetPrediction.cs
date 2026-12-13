using System.Numerics;
using Abyss.Native;

namespace Abyss.Core;

public sealed unsafe partial class GameNetwork
{
    /// <summary>
    /// Whether the predicted fixed systems are running again over steps already taken, as a player puts the copies it
    /// predicts where the server has them (<see cref="NetMovement.Predicted"/>): what a sound, an effect or an instance of
    /// this player's alone checks, as each belongs in a step's first run alone. A networked instance spawned with
    /// <see cref="Spawn"/> needs no check: a step run again spawns it again in place.
    /// </summary>
    /// <remarks>
    /// While it is true, <see cref="GameTime.FixedSteps"/> and <see cref="GameTime.ElapsedTime"/> are the step's run again,
    /// and only the systems marked <see cref="AbyssSystemAttribute.Predicted"/> run, over the copies the player predicts,
    /// each with the input it had in that step.
    /// </remarks>
    public bool IsReplaying { get; private set; }

    /// <summary>
    /// Whether this copy of the game moves an entity marked <paramref name="networked"/> itself, rather than showing it where
    /// another copy puts it: every entity in a game of one; on a server, all but those a player moves
    /// (<see cref="NetMovement.Owner"/>) other than its own player; on a player, its own that it moves or predicts
    /// (<see cref="NetMovement.Predicted"/>).
    /// </summary>
    /// <remarks>
    /// What a system that steps entities checks, such as physics: one moved elsewhere is where its Transform puts it.
    /// </remarks>
    /// <param name="networked">The entity's <see cref="Networked"/>.</param>
    public bool MovesHere(in Networked networked)
    {
        if (_mode == 0)
        {
            return true;
        }

        bool mine = !networked.Owner.IsNone && networked.Owner == Client.Player;
        if (IsServer)
        {
            return networked.Movement != NetMovement.Owner || networked.Owner.IsNone || mine;
        }

        return mine && networked.Movement != NetMovement.Server;
    }

    /// <summary>
    /// Begins a fixed step, before its input systems: on a player with a correction due, the server's values are written
    /// into the copies it predicts, and the steps to run their predicted systems again for are given, by
    /// <see cref="GameTime.FixedSteps"/>: the first, and how many. None elsewhere.
    /// </summary>
    internal (long First, long Count) StepBegin()
    {
        if (_mode == 0)
        {
            return default;
        }

        ulong first;
        ulong count;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_step_begin(_world.CheckedHandle, (ulong)_world.Time.FixedSteps, &first, &count));
        return ((long)first, (long)count);
    }

    /// <summary>Begins running again the step numbered <paramref name="step"/>: its time, and the inputs it was taken with written into the copies predicted.</summary>
    internal void BeginReplayStep(long step)
    {
        IsReplaying = true;
        _world.Time.BeginReplay(step);
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_replay_inputs(_world.CheckedHandle, (ulong)step));
    }

    /// <summary>Ends a fixed step, or a replay's of one, after its fixed systems: a player keeps what each copy it predicts is now.</summary>
    internal void StepTaken()
    {
        if (_mode != 0)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_step_taken(_world.CheckedHandle, (ulong)_world.Time.FixedSteps));
        }
    }

    /// <summary>
    /// Ends a replay: the step begun before it is the clock's again, each copy put right slides to where it is, and each
    /// instance spawned ahead in the steps it ran again that it did not spawn again goes.
    /// </summary>
    internal void EndReplay()
    {
        IsReplaying = false;
        _world.Time.EndReplay();
        if (_mode == 0)
        {
            return;
        }

        ulong* entities;
        uint count;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_replay_end(_world.CheckedHandle, &entities, &count));
        if (count == 0)
        {
            return;
        }

        CommandBuffer commands = _world.CreateCommandBuffer();
        foreach (ulong unspawned in new ReadOnlySpan<ulong>(entities, (int)count))
        {
            _copies.Remove(unspawned);
            commands.Despawn(unspawned);
        }

        _world.Apply(commands);
    }

    /// <summary>
    /// Spawns an instance of <paramref name="prefab"/>, a prefab whose top is <see cref="Networked"/>, for
    /// <paramref name="owner"/>, from a system marked <see cref="AbyssSystemAttribute.Predicted"/>: built at once in the
    /// owner's game too, rather than a round trip later as the server's copy comes, and made that copy as it does. A thrown
    /// ball, a rocket, a mine put down.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Call it as <see cref="CommandBuffer.Instantiate"/> is called, in the same predicted system on every side, for the
    /// player whose input it answers: <c>context.Network.Spawn(ball, at, Quaternion.Identity, networked.Owner)</c>. It is
    /// built when the system's commands apply, at its place among them, so what the system records after it finds it.
    /// </para>
    /// <para>
    /// A server builds it, theirs at once, and marks it with the step and how many of the prefab they spawned in it before.
    /// The owner's game builds it too, a stand-in it predicts as its own copies (<see cref="NetMovement.Predicted"/>), until
    /// the server's copy comes with the same mark: then the stand-in is that copy, the same entity, put right where the two
    /// differ. A stand-in the server's state of its step comes without goes, as the server never made it. A step run again
    /// (<see cref="IsReplaying"/>) builds nothing new: its spawn places the stand-in it built before where it now says, and
    /// one it no longer spawns goes as the replay ends. Another player's game builds nothing, and has the server's copy as
    /// it comes; a game of one builds it as <see cref="CommandBuffer.Instantiate"/> does.
    /// </para>
    /// <para>
    /// The prefab is to be loaded before: one still loading is built once loaded, later than the server's. A value a
    /// predicted system changes in the instance is to be <see cref="ReplicatedAttribute"/>, as for any copy predicted: what a
    /// step run again starts from is what crosses.
    /// </para>
    /// </remarks>
    /// <param name="prefab">The prefab, loaded, its top <see cref="Networked"/>.</param>
    /// <param name="position">Where its top goes.</param>
    /// <param name="rotation">How its top is turned.</param>
    /// <param name="owner">Whose it is: the player whose input spawned it.</param>
    /// <returns>Its top entity, as <see cref="CommandBuffer.Instantiate"/> returns one; 0 where this copy of the game builds none: another player's.</returns>
    /// <exception cref="InvalidOperationException">Not called from a predicted system, or the system did not declare <see cref="StructuralAccess.AndInstantiate"/>.</exception>
    public ulong Spawn(PrefabId prefab, Vector3 position, Quaternion rotation, NetPlayer owner)
    {
        CommandBuffer commands = _world.PredictedCommands ?? throw new InvalidOperationException(
            "Network.Spawn spawns from a system marked Predicted, which every copy of the game runs for the same step: " +
            "mark the system [AbyssSystem(Fixed = true, Predicted = true)], or call schedule.Fixed.Predict on it.");
        if (_mode == 0)
        {
            return commands.Instantiate(prefab, position, rotation);
        }

        AssetGuid guid = _world.Prefabs.GuidOf(prefab);
        uint what;
        ulong entity;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_spawn(_world.CheckedHandle, guid.Low, guid.High, owner.Id, &what, &entity));
        switch (what)
        {
            case 1:
                ulong made = commands.Instantiate(prefab, position, rotation);
                AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_spawn_made(_world.CheckedHandle, made));

                // A stand-in goes with the copies as the connection ends.
                if (!IsServer)
                {
                    _copies.Add(made);
                }

                return made;
            case 2:
                commands.InstantiateAgain(entity, prefab, position, rotation);
                return entity;
            default:
                return 0;
        }
    }
}
