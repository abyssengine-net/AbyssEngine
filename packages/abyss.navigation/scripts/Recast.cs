using System.Runtime.InteropServices;
using System.Text;

namespace Abyss.Navigation;

/// <summary>
/// Recast &amp; Detour, Mikko Mononen's navigation meshes (zlib), as the package's native folder carries
/// them for each platform — <c>native/win-x64/recast.dll</c>, <c>native/linux-x64/librecast.so</c>,
/// <c>native/osx-arm64/librecast.dylib</c> — which the game's build puts beside the game. Their own API
/// is C++, so what is called here is the engine's entry points built into the same library
/// (<c>abyss_recast_*</c>, <c>rust/crates/abyss-recast/shim/abyss_recast.cpp</c>), shaped for the
/// package: a bake one call from triangles to a navmesh's data, and each thing asked of a navmesh one.
/// </summary>
/// <remarks>What crosses is laid out here as the shim lays it out. A navmesh is a pointer the shim made.</remarks>
internal static unsafe partial class Recast
{
    /// <summary>The library's name, by which each platform's file is found.</summary>
    public const string Library = "recast";

    /// <summary>How a navmesh is baked, as the shim's <c>AbyssRecastBake</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Bake
    {
        public float CellSize;
        public float CellHeight;
        public float AgentHeight;
        public float AgentRadius;
        public float AgentClimb;
        public float AgentSlope;
        public float RegionMinSize;
        public float RegionMergeSize;
        public float EdgeMaxLength;
        public float EdgeMaxError;
        public float DetailSampleDistance;
        public float DetailSampleMaxError;
        public int VerticesPerPolygon;
        public int Partition;
    }

    /// <summary>How an agent walks, as the shim's <c>AbyssRecastAgent</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Agent
    {
        public float Radius;
        public float Height;
        public float MaxSpeed;
        public float MaxAcceleration;
        public float SeparationWeight;
        public int Avoidance;
        public int Areas;
    }

    /// <summary>A link a bake is given, as the shim's <c>AbyssRecastLink</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Link
    {
        public System.Numerics.Vector3 Start;
        public System.Numerics.Vector3 End;
        public float Radius;
        public int Area;
        public int BothWays;
        public uint Id;
    }

    /// <summary>A box a bake is given that makes the floor in it an area, as the shim's <c>AbyssRecastVolume</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Volume
    {
        public fixed float Points[8 * 3];
        public int PointCount;
        public float MinY;
        public float MaxY;
        public int Area;
    }

    /// <summary>What an agent is doing, as the shim's <c>AbyssRecastAgentState</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct AgentState
    {
        public System.Numerics.Vector3 Position;
        public System.Numerics.Vector3 Velocity;
        public System.Numerics.Vector3 NextCorner;
        public float RemainingDistance;
        public int OnNavMesh;
        public int Moving;
        public int PathPending;
        public int Partial;
        public int Link;
        public System.Numerics.Vector3 LinkStart;
        public System.Numerics.Vector3 LinkEnd;
    }

    [LibraryImport(Library, EntryPoint = "abyss_recast_error")]
    private static partial int ErrorText(byte* output, int capacity);

    [LibraryImport(Library, EntryPoint = "abyss_recast_version")]
    private static partial byte* VersionText();

    [LibraryImport(Library, EntryPoint = "abyss_recast_bake")]
    public static partial int BakeMesh(float* vertices, int vertexCount, int* triangles, int triangleCount, byte* areas, Volume* volumes, int volumeCount, Link* links, int linkCount, Bake* settings, byte** data, int* size);

    [LibraryImport(Library, EntryPoint = "abyss_recast_free")]
    public static partial void Free(byte* data);

    [LibraryImport(Library, EntryPoint = "abyss_recast_load")]
    public static partial nint Load(byte* data, int size);

    [LibraryImport(Library, EntryPoint = "abyss_recast_destroy")]
    public static partial void Destroy(nint navmesh);

    [LibraryImport(Library, EntryPoint = "abyss_recast_closest_point")]
    public static partial int ClosestPoint(nint navmesh, float* point, float* extents, float* closest);

    [LibraryImport(Library, EntryPoint = "abyss_recast_find_path")]
    public static partial int FindPath(nint navmesh, float* start, float* end, float* extents, int areas, float* corners, int maxCorners, int* partial);

    [LibraryImport(Library, EntryPoint = "abyss_recast_raycast")]
    public static partial int Raycast(nint navmesh, float* start, float* end, float* extents, float* hit, float* t);

    [LibraryImport(Library, EntryPoint = "abyss_recast_triangles")]
    public static partial int Triangles(nint navmesh, float* positions, byte* areas, int maxCorners);

    [LibraryImport(Library, EntryPoint = "abyss_recast_edges")]
    public static partial int Edges(nint navmesh, int outline, float* positions, int maxCorners);

    [LibraryImport(Library, EntryPoint = "abyss_recast_polygons")]
    public static partial int Polygons(nint navmesh, float* min, float* max);

    [LibraryImport(Library, EntryPoint = "abyss_recast_update")]
    public static partial int Update(nint navmesh, float seconds);

    [LibraryImport(Library, EntryPoint = "abyss_recast_costs")]
    public static partial void Costs(nint navmesh, float* costs, int count);

    [LibraryImport(Library, EntryPoint = "abyss_recast_obstacle_add")]
    public static partial uint AddObstacle(nint navmesh, int cylinder, float* center, float* halfExtents, float yaw);

    [LibraryImport(Library, EntryPoint = "abyss_recast_obstacle_remove")]
    public static partial int RemoveObstacle(nint navmesh, uint obstacle);

    [LibraryImport(Library, EntryPoint = "abyss_recast_agent_add")]
    public static partial int AddAgent(nint navmesh, float* position, Agent* agent);

    [LibraryImport(Library, EntryPoint = "abyss_recast_agent_remove")]
    public static partial void RemoveAgent(nint navmesh, int agent);

    [LibraryImport(Library, EntryPoint = "abyss_recast_agent_set")]
    public static partial void SetAgent(nint navmesh, int agent, Agent* walks);

    [LibraryImport(Library, EntryPoint = "abyss_recast_agent_move")]
    public static partial int MoveAgent(nint navmesh, int agent, float* target, float* extents);

    [LibraryImport(Library, EntryPoint = "abyss_recast_agent_velocity")]
    public static partial void AgentVelocity(nint navmesh, int agent, float* velocity);

    [LibraryImport(Library, EntryPoint = "abyss_recast_agent_stop")]
    public static partial void StopAgent(nint navmesh, int agent);

    [LibraryImport(Library, EntryPoint = "abyss_recast_agent_place")]
    public static partial int PlaceAgent(nint navmesh, int agent, float* position, float* extents);

    [LibraryImport(Library, EntryPoint = "abyss_recast_agent_hold")]
    public static partial void HoldAgent(nint navmesh, int agent, float* position, float* velocity);

    [LibraryImport(Library, EntryPoint = "abyss_recast_agent_path")]
    public static partial int AgentPath(nint navmesh, int agent, float* corners, int maxCorners);

    [LibraryImport(Library, EntryPoint = "abyss_recast_agent_state")]
    public static partial int ReadAgent(nint navmesh, int agent, AgentState* state);

    /// <summary>What went wrong in the last call that failed on this thread, in words.</summary>
    public static string Error()
    {
        int length = ErrorText(null, 0);
        if (length <= 0)
        {
            return "Recast said nothing of why";
        }

        Span<byte> text = length < 1024 ? stackalloc byte[length + 1] : new byte[length + 1];
        fixed (byte* output = text)
        {
            ErrorText(output, text.Length);
        }

        return Encoding.UTF8.GetString(text[..length]);
    }

    /// <summary>Recast's version, as released: what a bake was made with.</summary>
    public static string Version() => Marshal.PtrToStringUTF8((nint)VersionText()) ?? string.Empty;
}
