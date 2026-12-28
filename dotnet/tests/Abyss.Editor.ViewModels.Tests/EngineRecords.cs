using System.Text;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The engine's profile records, laid out as <c>abyss_core::profile</c> writes them (its
/// <c>kind</c> module says how), for the Profiler's tests: each frame's and drawing's names told
/// once a session, before the first record that gives them.
/// </summary>
internal sealed class EngineRecords
{
    private const byte Started = 1;
    private const byte Names = 2;
    private const byte FrameKind = 3;
    private const byte RenderKind = 4;

    /// <summary>What the render thread's parts are called, in order (<c>abyss_core::profile::RENDER_PARTS</c>).</summary>
    public static readonly string[] Parts = ["Assets and views", "Window (waits for the display)", "Queue, sort and prepare", "Draw, submit and present", "Cleanup"];

    private readonly Dictionary<string, uint> _names = new(StringComparer.Ordinal);
    private readonly MemoryStream _bytes = new();

    /// <summary>Starts session <paramref name="session"/>: the names told before are told again.</summary>
    public EngineRecords Start(uint session)
    {
        _names.Clear();
        Write(Started, body => body.Write(session));
        return this;
    }

    /// <summary>
    /// The record of frame <paramref name="number"/>: how long it and the host's calls took, its
    /// main schedules, and Bevy's systems that ran in it, each under its schedule or "Extract".
    /// </summary>
    public EngineRecords Frame(
        ulong number,
        double totalMs,
        double hostMs,
        double fixedMs,
        (string Stage, double Ms)[] stages,
        params (string Name, string Under, double Ms, double OwnMs, int Calls)[] systems)
    {
        Tell([.. stages.Select(stage => stage.Stage), .. systems.SelectMany(system => new[] { system.Name, system.Under })]);
        Write(FrameKind, body =>
        {
            body.Write(number);
            body.Write(0ul);
            body.Write(Ns(totalMs));
            body.Write(Ns(hostMs));
            body.Write(Ns(fixedMs));
            body.Write(fixedMs > 0 ? 1u : 0u);
            body.Write((ushort)stages.Length);
            foreach ((string stage, double ms) in stages)
            {
                body.Write(_names[stage]);
                body.Write(Ns(ms));
            }

            body.Write((uint)systems.Length);
            foreach ((string name, string under, double ms, double ownMs, int calls) in systems)
            {
                body.Write(_names[name]);
                body.Write(_names[under]);
                body.Write(Ns(ms));
                body.Write(Ns(ownMs));
                body.Write((uint)calls);
            }
        });
        return this;
    }

    /// <summary>
    /// The render thread's record of a drawing, told as the frame count past the frame it drew:
    /// its parts' times, in <see cref="Parts"/>' order, and the render world's systems in each.
    /// </summary>
    public EngineRecords Render(
        ulong drawing,
        double[] partsMs,
        params (string Name, int Part, double Ms, double OwnMs, int Calls)[] systems)
    {
        Tell([.. Parts, .. systems.Select(system => system.Name)]);
        Write(RenderKind, body =>
        {
            body.Write(drawing);
            body.Write(0ul);
            body.Write(Ns(partsMs.Sum()));
            body.Write((byte)Parts.Length);
            for (int at = 0; at < Parts.Length; at++)
            {
                body.Write(_names[Parts[at]]);
                body.Write(Ns(at < partsMs.Length ? partsMs[at] : 0));
            }

            body.Write((uint)systems.Length);
            foreach ((string name, int part, double ms, double ownMs, int calls) in systems)
            {
                body.Write(_names[name]);
                body.Write((byte)part);
                body.Write(Ns(ms));
                body.Write(Ns(ownMs));
                body.Write((uint)calls);
            }
        });
        return this;
    }

    /// <summary>The records written since the last taken.</summary>
    public byte[] Take()
    {
        byte[] taken = _bytes.ToArray();
        _bytes.SetLength(0);
        return taken;
    }

    private static ulong Ns(double ms) => (ulong)Math.Round(ms * 1e6);

    /// <summary>Tells the names among <paramref name="names"/> not told yet this session, in a record of their own.</summary>
    private void Tell(IEnumerable<string> names)
    {
        List<string> fresh = [.. names.Distinct().Where(name => !_names.ContainsKey(name))];
        if (fresh.Count == 0)
        {
            return;
        }

        uint first = (uint)_names.Count;
        foreach (string name in fresh)
        {
            _names.Add(name, (uint)_names.Count);
        }

        Write(Names, body =>
        {
            body.Write(first);
            body.Write((uint)fresh.Count);
            foreach (string name in fresh)
            {
                byte[] utf8 = Encoding.UTF8.GetBytes(name);
                body.Write((ushort)utf8.Length);
                body.Write(utf8);
            }
        });
    }

    /// <summary>A record of <paramref name="kind"/>: its kind, its body's length and its body, little-endian as <see cref="BinaryWriter"/> writes.</summary>
    private void Write(byte kind, Action<BinaryWriter> write)
    {
        using var body = new MemoryStream();
        using (var writer = new BinaryWriter(body, Encoding.UTF8, leaveOpen: true))
        {
            write(writer);
        }

        using var record = new BinaryWriter(_bytes, Encoding.UTF8, leaveOpen: true);
        record.Write(kind);
        record.Write((uint)body.Length);
        record.Write(body.ToArray());
    }
}
