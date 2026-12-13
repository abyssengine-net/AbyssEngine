using System.Runtime.CompilerServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// Marks a component as holding a player's controls for one fixed step, such as which way it steers and whether it
/// jumps: set once a step by the game's input systems with <see cref="GameNetwork.SetInput{T}"/>, and read by its fixed
/// systems from the entities the player controls.
/// </summary>
/// <remarks>
/// <para>
/// An input system (<see cref="AbyssSystemAttribute.Input"/>, or <see cref="Schedule.Input"/>) reads the devices and sets
/// the step's input; as the input systems end, the engine writes it into the component on every entity this player
/// controls - each it owns (<see cref="Networked.Owner"/>), and each not networked - and zero where none was set that
/// step. An entity another player owns reads zero. A game alone works the same, every entity its player's.
/// </para>
/// <para>
/// A player's game also sends each step's input to its server, numbered as the server numbers its steps, and the server
/// writes it into the entities that player owns at its own step of the same number: so the server's fixed systems move
/// each player's entities by that player's controls. A player's steps run ahead of the server's by as long as its input
/// takes to arrive and two steps more, its fixed clock running up to a twentieth faster or slower to stay there. Where
/// a step's input comes late or is lost, the server takes that player's last again.
/// </para>
/// <para>
/// The struct is to be <c>partial</c>, as the build makes it an <see cref="INetInput"/>, and at most 256 bytes. It holds
/// what the player did, not what happened: a direction and a button, not a position. An <see cref="EntityRef"/> in it
/// names, on the server, the server's entity of the player's copy it named, and none where that is not networked.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Struct, Inherited = false)]
public sealed class NetInputAttribute : Attribute;

/// <summary>
/// What every input system writes, as the systems' access names it: the step's inputs, whose values
/// <see cref="GameNetwork.SetInput{T}"/> keeps. So input systems run one after another, in the order they were added.
/// </summary>
internal struct StepInputs;

/// <summary>A component the build made a player's controls: what a struct marked <see cref="NetInputAttribute"/> is, which <see cref="GameNetwork.SetInput{T}"/> takes.</summary>
public interface INetInput;

public sealed unsafe partial class GameNetwork
{
    /// <summary>The inputs set this step, as the engine takes them: each component's number, the value's length and its bytes.</summary>
    private byte[] _inputs = new byte[64];

    private int _inputsLength;

    /// <summary>
    /// Sets this player's <typeparamref name="T"/> for the fixed step beginning: from an input system, which runs at the
    /// start of each step before the other fixed systems. Set again in the same step, the last one stands; not set, it
    /// reads zero.
    /// </summary>
    /// <remarks>
    /// As the input systems end, the engine writes it into <typeparamref name="T"/> on every entity this player controls,
    /// and a player's game sends it to its server, which writes it into the same entities there at its step of the same
    /// number; see <see cref="NetInputAttribute"/>. A server with no player of its own (<see cref="Serve"/>) has
    /// nothing to set, and nothing is.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Not called from an input system, or <typeparamref name="T"/> is not registered.</exception>
    public void SetInput<T>(in T input)
        where T : unmanaged, INetInput
    {
        if (!_world.InInputPhase)
        {
            throw new InvalidOperationException(
                $"SetInput is called from an input system, [AbyssSystem(Input = true)] or schedule.Input, which runs at the start of each fixed step; {typeof(T).Name} was set elsewhere.");
        }

        uint component = _world.Component<T>().Id.Value;
        if (IsServer && !IsHost)
        {
            return;
        }

        Keep(component, sizeof(T), input);
    }

    /// <summary>Keeps <paramref name="input"/>, <paramref name="size"/> bytes, as the step's value of the component <paramref name="component"/>, in place of one kept before.</summary>
    private void Keep<T>(uint component, int size, in T input)
        where T : unmanaged
    {
        int at = 0;
        while (at < _inputsLength)
        {
            uint already = Unsafe.ReadUnaligned<uint>(ref _inputs[at]);
            int length = (int)Unsafe.ReadUnaligned<uint>(ref _inputs[at + 4]);
            if (already == component)
            {
                Unsafe.WriteUnaligned(ref _inputs[at + 8], input);
                return;
            }

            at += 8 + length;
        }

        int needed = _inputsLength + 8 + size;
        if (needed > _inputs.Length)
        {
            Array.Resize(ref _inputs, Math.Max(needed, _inputs.Length * 2));
        }

        Unsafe.WriteUnaligned(ref _inputs[_inputsLength], component);
        Unsafe.WriteUnaligned(ref _inputs[_inputsLength + 4], (uint)size);
        Unsafe.WriteUnaligned(ref _inputs[_inputsLength + 8], input);
        _inputsLength = needed;
    }

    /// <summary>The inputs set this step, let go of: what <see cref="World.CommitInputs"/> hands the engine.</summary>
    internal ReadOnlySpan<byte> TakeInputs()
    {
        var taken = new ReadOnlySpan<byte>(_inputs, 0, _inputsLength);
        _inputsLength = 0;
        return taken;
    }
}

public sealed unsafe partial class World
{
    /// <summary>Component ids of the game's registered as <see cref="NetInputAttribute"/>, so one built again without it is no input.</summary>
    private readonly HashSet<uint> _netInputs = [];

    /// <summary>Whether the input systems of a fixed step are running: the only time <see cref="GameNetwork.SetInput{T}"/> may be called.</summary>
    internal bool InInputPhase { get; set; }

    /// <summary>
    /// The access an input system takes besides its own: writing the step's inputs (<see cref="StepInputs"/>), a resource
    /// registered once and given its value as each input system is added, so it has one however it lost it since.
    /// </summary>
    internal ResourceTerm WritesStepInputs()
    {
        ResourceType<StepInputs> resource = RegisterResource<StepInputs>("Step Inputs");
        InsertResource(resource);
        return resource.Write();
    }

    /// <summary>
    /// Makes the component <paramref name="id"/> an input where <typeparamref name="T"/> is marked
    /// <see cref="NetInputAttribute"/>, each of its <paramref name="fields"/> a hint says names an entity crossing to the
    /// server as that entity; and no input where it was and is not.
    /// </summary>
    /// <exception cref="AbyssException">It holds more than an input may.</exception>
    private void NetInputKind<T>(uint id, string name, ReadOnlySpan<ComponentFieldSpec> fields, ReadOnlySpan<FieldHint> hints)
    {
        if (typeof(T).IsDefined(typeof(NetInputAttribute), inherit: false))
        {
            uint[] entities = EntityOffsets(fields, hints);
            fixed (uint* offsets = entities)
            {
                AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_input_kind(_handle, id, GameNetwork.Fnv1a(name), offsets, (uint)entities.Length));
            }

            _netInputs.Add(id);
        }
        else if (_netInputs.Remove(id))
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_input_kind(_handle, id, 0, null, 0));
        }
    }

    /// <summary>
    /// Commits the inputs the step's input systems set into the entities this player controls, zero for those they did
    /// not: once a step, between its input systems and its other fixed systems.
    /// </summary>
    internal void CommitInputs()
    {
        ReadOnlySpan<byte> batch = _network is null ? default : _network.TakeInputs();
        if (_netInputs.Count == 0)
        {
            return;
        }

        fixed (byte* bytes = batch)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_net_commit_inputs(_handle, (ulong)Time.FixedSteps, bytes, (uint)batch.Length));
        }

        _network?.InputsCommitted();
    }
}
