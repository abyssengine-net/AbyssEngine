using Abyss.Native;

namespace Abyss.Core;

public sealed unsafe partial class GameNetwork
{
    /// <summary>
    /// Whether the predicted fixed systems are running again over steps already taken, as a player puts the copies it
    /// predicts where the server has them (<see cref="NetMovement.Predicted"/>): what a sound, an effect or a spawn checks,
    /// as each belongs in a step's first run alone.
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

    /// <summary>Ends a replay: the step begun before it is the clock's again, and each copy put right slides to where it is.</summary>
    internal void EndReplay()
    {
        IsReplaying = false;
        _world.Time.EndReplay();
        if (_mode != 0)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_replay_end(_world.CheckedHandle));
        }
    }
}
