using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Abyss.Native;

public static unsafe partial class AbyssFfi
{
    /// <summary>Starts loading a model's clip - <c>models/fox.gltf#Walk</c> - and returns the id it will be known by.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_clip_load(nint world, string path, ulong* outClip);

    /// <summary>
    /// Plays a clip on an animator, faded in over <c>fade</c> seconds, looping as <c>looped</c> says:
    /// 0 as the clip says, 1 looping, 2 once; on the layer <c>layer</c> keys, 0 for the first, at
    /// <c>priority</c>. <c>outAction</c> receives the action's id.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_animator_play(nint world, ulong entity, ulong clip, float fade, uint looped, ulong layer, int priority, ulong* outAction);

    /// <summary>How an action played on an animator is getting on, or how it ended: 0 unknown, 1 playing, 2 played, 3 stopped, 4 replaced, 5 refused.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_animator_action(nint world, ulong entity, ulong action, uint* outState);

    /// <summary>Has the layer <c>layer</c> keys of an animator a controller runs weigh <c>weight</c>, going there over <c>fade</c> seconds.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_animator_layer_weight(nint world, ulong entity, ulong layer, float weight, float fade);

    /// <summary>Holds an animator a time into a clip, paused there.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_animator_pose(nint world, ulong entity, ulong clip, float time);

    /// <summary>Starts a tween of an entity's fields, named one to a line, to the numbers given, from those given or where each is; its id.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tween_start(nint world, ulong entity, string fields, float* to, uint toCount, float* from, float seconds, float delay, uint ease, uint loops, uint flags, uint unit, ulong* outId);

    /// <summary>How a tween is getting on, or how it ended.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_tween_state(nint world, ulong id, uint* outState);

    /// <summary>Stops a tween where it is, or where it goes; whether it was running.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tween_stop(nint world, ulong id, uint complete, uint* outStopped);

    /// <summary>Stops every tween of an entity where each is; how many there were.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tween_stop_all(nint world, ulong entity, uint* outCount);

    /// <summary>Starts a tween of a material's value, by its name, to the numbers given, from those given or what it holds; its id.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_tween_start(nint world, ulong material, string name, float* to, uint toCount, float* from, float seconds, float delay, uint ease, uint loops, uint flags, ulong* outId);

    /// <summary>Stops every tween of a material's values where each is; how many there were.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_tweens_stop(nint world, ulong material, uint* outCount);

    /// <summary>What a curve writing a field would start from on an entity, as it is shown: its number, the unit of a length, and whether the entity carries it.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_curve_value(nint world, ulong entity, string field, float* outValue, uint* outUnit, uint* outFound);

    /// <summary>Stops every clip an animator plays; on one a controller runs, what code played on the layer <c>layer</c> keys, 0 for every layer's.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_animator_stop(nint world, ulong entity, ulong layer);

    /// <summary>Makes a component one that takes the root motion of an animator on an entity carrying it, or under one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_root_motion_claim(nint world, uint component);

    /// <summary>
    /// Fills a buffer of <see cref="NativeClipState"/>s with every clip an animator plays, the one
    /// last played first; <c>outTotal</c> says how many there are.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_animator_state(nint world, ulong entity, NativeClipState* outClips, uint capacity, uint* outWritten, uint* outTotal);

    /// <summary>
    /// Fills a buffer of <see cref="NativeLayerReport"/>s, one of <see cref="NativeStateReport"/>s and
    /// one of its blend spaces' points' shares with what an animator plays as its controller runs it,
    /// each with its count written and its total; nothing for an animator no controller runs.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_animator_layers(
        nint world,
        ulong entity,
        NativeLayerReport* outLayers,
        uint layerCapacity,
        uint* outLayersWritten,
        uint* outLayersTotal,
        NativeStateReport* outStates,
        uint stateCapacity,
        uint* outStatesWritten,
        uint* outStatesTotal,
        float* outShares,
        uint shareCapacity,
        uint* outSharesWritten,
        uint* outSharesTotal);

    /// <summary>
    /// Fills a buffer of triangles, three point places each, with those a blend space on a plane joins
    /// its points into, given as pairs of numbers; with the count written and the total. Needs no world.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_blend_triangles(float* points, uint count, uint* outTriangles, uint capacity, uint* outWritten, uint* outTotal);

    /// <summary>
    /// Writes each of a blend space's points' share of the mix where its fields are, given as pairs of
    /// numbers: on a plane where <c>plane</c> is not 0, else on a line along <c>x</c>. Needs no world.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_blend_shares(float* points, uint count, uint plane, float x, float y, float* outShares);

    /// <summary>Reads an animator controller again for every animator naming it.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_controller_reload(nint world, string path);

    /// <summary>Writes what a built game reads of an animator controller. Two calls, as for <see cref="abyss_material_pack"/>.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_controller_pack(nint world, string path, byte* output, uint capacity, uint* outWritten);

    /// <summary>Reads a clip file again into the clips loaded of it.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_clip_file_reload(nint world, string path);

    /// <summary>Writes what a built game reads of a clip file. Two calls, as for <see cref="abyss_material_pack"/>.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_clip_file_pack(nint world, string path, byte* output, uint capacity, uint* outWritten);

    /// <summary>
    /// Writes the mistake in a controller state's condition, nothing for none, and where it is in
    /// bytes. Two calls, as for <see cref="abyss_material_file"/>.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_condition_check(nint world, string text, byte* outText, uint capacity, uint* outWritten, uint* outAt);

    /// <summary>
    /// Writes every field a controller state's condition can read: a line each, the field, a tab, and
    /// 1 for one true or false or 0 for a number. Two calls, as for <see cref="abyss_material_file"/>.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_condition_fields(nint world, byte* outText, uint capacity, uint* outWritten);

    /// <summary>Sets a blend shape's weight on every node at or under an entity whose mesh has it, looked for at a place first, -1 for none; how many it set.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_blend_shape_set(nint world, ulong entity, string name, int hint, float weight, uint* outSet);

    /// <summary>A blend shape's weight on the first node at or under an entity whose mesh has it, and whether one has.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_blend_shape_get(nint world, ulong entity, string name, int hint, float* outWeight, uint* outFound);

    /// <summary>Shows the weights a clip's curves give the blend shapes under an animator a time into it, in what is drawn alone; whether the clip sets any.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_blend_shapes_pose(nint world, ulong entity, ulong clip, float time, uint* outShown);

    /// <summary>Lets go of the blend shapes' weights shown under an animator: each mesh drawn with its list's again.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_blend_shapes_pose_end(nint world, ulong entity);

    /// <summary>The names of the blend shapes of the mesh a node is drawn with, each ended by a null byte; the two-call shape.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_blend_shape_names(nint world, ulong entity, byte* outNames, uint capacity, uint* outWritten);

    /// <summary>The weights each blend shape of the mesh a node is drawn with reaches from and to, two floats a shape; the two-call shape.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_blend_shape_ranges(nint world, ulong entity, byte* outRanges, uint capacity, uint* outWritten);

    /// <summary>Copies the events clips fired on the last frame, and says how many there were.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static unsafe partial int abyss_animation_fired(nint world, NativeFiredEvent* output, uint capacity, uint* count);

    /// <summary>A clip's events, as JSON, in the two-call shape every call handing out text has.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static unsafe partial int abyss_clip_events(nint world, ulong clip, byte* output, uint capacity, uint* written);

    /// <summary>How far an animator's clips moved it on the last frame, in its own space as it stood, and turned it about its up axis; <c>outFound</c> zero where it has played no clip with root motion.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static unsafe partial int abyss_root_motion(nint world, ulong entity, float* outMoved, float* outTurned, uint* outFound);

    /// <summary>The root motion given to an entity since it was last taken, its travel in the world and its turning about the up axis, leaving none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static unsafe partial int abyss_root_motion_take(nint world, ulong entity, float* outMoved, float* outTurned);
}
