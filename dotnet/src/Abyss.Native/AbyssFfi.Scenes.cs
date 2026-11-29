using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Abyss.Native;

public static unsafe partial class AbyssFfi
{
    /// <summary>Makes a scene a UI document being edited, everything in it a draft no query sees, or a scene again; writes how many entities are in it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_set_draft(nint world, ulong scene, uint draft, uint* outCount);

    /// <summary>Shows the scene's objects under an animator a time into a clip, in what is drawn alone; <paramref name="outShows"/> is zero where the clip writes nothing a pose shows.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_pose(nint world, ulong entity, ulong clip, float time, uint* outShows);

    /// <summary>Lets go of the scene's objects shown a time into a clip.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_pose_end(nint world, ulong entity);

    /// <summary>Makes a scene with a name and a path, empty for none, and writes its entity.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_create(nint world, string name, string path, ulong* outScene);

    /// <summary>Writes the scene an entity is in, zero for none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_of(nint world, ulong entity, ulong* outScene);

    /// <summary>Fills a buffer with everything in a scene; <c>outTotal</c> says how big a buffer it asks.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_entities(
        nint world,
        ulong scene,
        ulong* outEntities,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>Fills a buffer with every scene, in the order they were made; <c>outTotal</c> as above.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scenes(nint world, ulong* outScenes, uint capacity, uint* outWritten, uint* outTotal);

    /// <summary>Writes the file a scene was read from or last written to, empty for none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_path(nint world, ulong scene, byte* outPath, uint capacity, uint* outWritten);

    /// <summary>Says a scene was written to a path, and calls it a name from now on.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_saved_as(nint world, ulong scene, string name, string path);

    /// <summary>Unloads a scene and everything in it, and writes how many entities were in it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_unload(nint world, ulong scene, uint* outCount);

    /// <summary>Makes a scene at an id reserved for it, loading if <paramref name="loading"/> is not zero.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_create_at(nint world, ulong scene, string name, string path, uint loading);

    /// <summary>Writes one if a scene is loading, and zero if it is shown.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_is_loading(nint world, ulong scene, uint* outLoading);

    /// <summary>Switches a scene to loading, or shows it, and writes how many entities are in it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_set_loading(nint world, ulong scene, uint loading, uint* outCount);

    /// <summary>Shows some entities of a loading scene, with whatever above them is still loading, and writes how many were shown.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_show(nint world, ulong* entities, uint count, uint* outCount);

    /// <summary>Puts a scene's list of what is in it in tree order, each entity before everything under it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_sort_by_tree(nint world, ulong scene);
}
