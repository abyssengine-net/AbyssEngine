using System.Buffers.Binary;
using System.Text;

namespace Abyss.Navigation;

/// <summary>
/// A baked navmesh as stored in its <c>.abynav</c> file: what a <see cref="NavMeshSurface3D"/>'s
/// <see cref="NavMeshSurface3D.Baked"/> names, which a game reads when the surface appears.
/// </summary>
/// <remarks>
/// It is little-endian: <c>ABYNAV</c>, the file version (16 bits), Recast's version as a length
/// (16 bits) and text, the agent it was baked for (radius, height, step and slope, 4 floats), and then
/// the bake as <see cref="NavMesh3D.Bake"/> made it: its tiles' floor layers, which Detour's tile cache
/// builds into a navmesh and obstacles cut into during play. The layers are Detour's, each with its
/// own version, so a navmesh baked by a version that cannot be read is reported as needing a rebake, as
/// is a version 1 file, a single-tile navmesh.
/// </remarks>
public static class NavMeshFile
{
    /// <summary>The ending of a navmesh's file.</summary>
    public const string Extension = ".abynav";

    /// <summary>The version of the file this build writes and reads.</summary>
    public const int CurrentVersion = 1;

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
        if (version != CurrentVersion)
        {
            throw new InvalidDataException($"It is a navmesh's file of version {version}, and this build reads version {CurrentVersion} alone: bake it again.");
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
