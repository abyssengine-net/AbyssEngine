using System.Buffers.Binary;
using System.Text;

namespace Abyss.Navigation;

/// <summary>
/// A baked navmesh as its file keeps it, <c>.abynav</c>: what a <see cref="NavMeshSurface3D"/>'s
/// <see cref="NavMeshSurface3D.Baked"/> names, which a game reads as the surface appears.
/// </summary>
/// <remarks>
/// <para>
/// <b>Little-endian</b>: <c>ABYNAV</c>, the file's version (16 bits), Recast's version as its length
/// (16 bits) and text, the agent it was baked for — radius, height, step and slope (4 floats) — and
/// the bake for the rest, as <see cref="NavMesh3D.Bake"/> made it: its tiles' layers of floor,
/// which Detour's tile cache builds into a navmesh and obstacles cut into as the game plays.
/// </para>
/// <para>
/// <b>Detour's layers are Detour's</b>, its own version in each: a navmesh baked by another version
/// that cannot read them is said as one to bake again, as is one of version 1, a navmesh of one tile.
/// </para>
/// </remarks>
public static class NavMeshFile
{
    /// <summary>The ending of a navmesh's file.</summary>
    public const string Extension = ".abynav";

    /// <summary>The version of the file this build writes, and the newest it reads.</summary>
    public const int CurrentVersion = 2;

    private static ReadOnlySpan<byte> Magic => "ABYNAV"u8;

    /// <summary>A navmesh's file, of <paramref name="data"/> baked for <paramref name="agent"/>.</summary>
    public static byte[] Write(in NavAgentType3D agent, ReadOnlySpan<byte> data)
    {
        byte[] recast = Encoding.UTF8.GetBytes(Recast.Version());
        var file = new byte[Magic.Length + 4 + recast.Length + 16 + data.Length];
        Span<byte> into = file;
        Magic.CopyTo(into);
        into = into[Magic.Length..];
        BinaryPrimitives.WriteUInt16LittleEndian(into, CurrentVersion);
        BinaryPrimitives.WriteUInt16LittleEndian(into[2..], (ushort)recast.Length);
        recast.CopyTo(into[4..]);
        into = into[(4 + recast.Length)..];
        BinaryPrimitives.WriteSingleLittleEndian(into, agent.Radius);
        BinaryPrimitives.WriteSingleLittleEndian(into[4..], agent.Height);
        BinaryPrimitives.WriteSingleLittleEndian(into[8..], agent.StepHeight);
        BinaryPrimitives.WriteSingleLittleEndian(into[12..], agent.MaxSlope);
        data.CopyTo(into[16..]);
        return file;
    }

    /// <summary>The navmesh a file holds, loaded.</summary>
    /// <exception cref="InvalidDataException">It is no navmesh's file, one of a newer version, or one Detour cannot read.</exception>
    public static NavMesh3D Read(ReadOnlySpan<byte> file)
    {
        if (file.Length < Magic.Length + 4 || !file[..Magic.Length].SequenceEqual(Magic))
        {
            throw new InvalidDataException("It is no navmesh's file.");
        }

        int version = BinaryPrimitives.ReadUInt16LittleEndian(file[Magic.Length..]);
        if (version == 1)
        {
            throw new InvalidDataException("It is a navmesh's file of version 1, from before navmeshes were cut into tiles: bake it again.");
        }

        if (version < 1 || version > CurrentVersion)
        {
            throw new InvalidDataException($"It is a navmesh's file of version {version}, and this build reads up to {CurrentVersion}: bake it again.");
        }

        int recast = BinaryPrimitives.ReadUInt16LittleEndian(file[(Magic.Length + 2)..]);
        int data = Magic.Length + 4 + recast + 16;
        if (file.Length <= data)
        {
            throw new InvalidDataException("The navmesh's file ends before its navmesh.");
        }

        return NavMesh3D.Load(file[data..]);
    }
}
