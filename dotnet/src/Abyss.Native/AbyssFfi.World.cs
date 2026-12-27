using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Abyss.Native;

public static unsafe partial class AbyssFfi
{
    /// <summary>
    /// Creates a world with what <c>setup</c> names, then the game's plugins. A null <c>setup</c> is
    /// a world with none of it.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_create(NativeWorldSetup* setup, nint* outWorld);

    /// <summary>Destroys a world. Null is a no-op.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void abyss_world_destroy(nint world);

    /// <summary>Reads the world's structural version.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_world_version(nint world, ulong* outVersion);

    /// <summary>Reads the live entity count. Diagnostic only; walks entity metadata.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_entity_count(nint world, uint* outCount);

    /// <summary>Advances the world's change tick.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_tick(nint world);

    /// <summary>Runs one frame of Bevy's own schedule; writes 0 if a plugin is still starting.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_bevy_update(nint world, int* outRan);

    /// <summary>
    /// Fills a buffer of <c>Abyss.Core.RayHit</c>s with the entities whose drawn meshes and sprites
    /// a ray passes through, topmost first; <c>outTotal</c> says how many, so a null buffer asks.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_cast_ray(
        nint world,
        float ox,
        float oy,
        float oz,
        float dx,
        float dy,
        float dz,
        void* outHits,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>
    /// Fills a buffer of <c>Abyss.Core.SceneMarker</c>s with every light and camera the editor's
    /// Scene panel marks; <c>outTotal</c> says how many there are, so a null buffer asks.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_scene_markers(
        nint world,
        void* outMarkers,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>
    /// Fills a buffer of <c>Abyss.Core.SceneBone</c>s with every joint of every skin the editor's
    /// Scene panel draws the bones of; <c>outTotal</c> says how many there are, so a null buffer
    /// asks.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_scene_bones(
        nint world,
        void* outBones,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>
    /// Has the editor's Scene panel draw the scene shaded, as a wireframe or both, and writes how
    /// it is drawn: shaded where the GPU draws no lines.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_set_scene_draw(nint world, uint draw, uint* outDrawn);

    /// <summary>
    /// Has the editor's Scene panel draw its grid, or not, upright on the XY plane for its 2D view
    /// or on the ground; asked again the same, it writes nothing.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_set_scene_grid(nint world, uint shown, uint upright);

    /// <summary>Draws triangles and lines in the editor's Scene panel under a name, replacing what was drawn under it.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_set_scene_drawing(nint world, string name, float* triangles, uint triangleCorners, float* fill, float* lines, uint lineCorners, float* lineColor);

    /// <summary>Draws triangles and lines flat in the editor's Scene panel, on the XY plane at a depth over what a scene draws in 2D, under a name, replacing what was drawn under it.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_set_scene_drawing_2d(nint world, string name, float* triangles, uint triangleCorners, float* fill, float* lines, uint lineCorners, float* lineColor, float depth);

    /// <summary>Takes away what was drawn in the editor's Scene panel under a name.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_forget_scene_drawing(nint world, string name);

    /// <summary>
    /// Has the editor's Scene panel lit by the scene's own lights, or by the editor's; asked again the
    /// same, it writes nothing.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_set_scene_lighting(nint world, uint shown);

    /// <summary>
    /// Has the editor's Scene panel draw the sky the game's camera draws, or its clear color; asked
    /// again the same, it writes nothing.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_set_scene_sky(nint world, uint shown);

    /// <summary>
    /// Fills a buffer of packed entities with those seen in a rectangle of the view an
    /// <c>Abyss.Core.Lens</c> sees, each once; <c>outTotal</c> says how many there are, so a null
    /// buffer asks.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_seen_in(
        nint world,
        void* lens,
        float fromX,
        float fromY,
        float toX,
        float toY,
        ulong* outEntities,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>
    /// Fills a buffer of <c>Abyss.Core.OutlineEdge</c>s with the outline of what the picked entities
    /// draw, and of what is under them, seen through an <c>Abyss.Core.Lens</c>; <c>outTotal</c> says
    /// how many there are, so a null buffer asks.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_outline(
        nint world,
        ulong* picked,
        uint pickedCount,
        void* lens,
        void* outEdges,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>
    /// Fills a buffer of <c>Abyss.Core.Placement</c>s with each picked entity the editor's move,
    /// rotate and scale handles can move; never more than were picked, and <c>outTotal</c> says how
    /// many.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_placements(
        nint world,
        ulong* picked,
        uint pickedCount,
        void* outPlacements,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>
    /// Gives each entity of a buffer of <c>Abyss.Core.Placed</c>s its transform, working out at once
    /// where it and what is under it are; all of them or none.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_place(nint world, void* moves, uint count);

    /// <summary>
    /// Fills a buffer of <c>Abyss.Core.GizmoSegment</c>s with the lines a game's gizmos last drew; null
    /// with no capacity asks how many there are.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_game_gizmos(nint world, void* outSegments, uint capacity, uint* outWritten, uint* outTotal);

    /// <summary>
    /// Says which entities the editor has picked, for a game's systems to read, and writes back those of
    /// them in the world, each once; a buffer as long as what was picked holds them all.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_select(nint world, ulong* picked, uint pickedCount, ulong* outKept, uint* outKeptCount);

    /// <summary>Writes what the editor's Help > About says of the engine as JSON: <c>{"bevy", "adapter", "backend"}</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_about(nint world, byte* output, uint capacity, uint* written);

    /// <summary>Writes which of the game's systems run on the world's frames: 0 editing, 1 playing, 2 paused.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_game_mode(nint world, uint* outMode);

    /// <summary>Says which of the game's systems run on the world's frames, numbered as <see cref="abyss_game_mode"/> writes them.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_game_set_mode(nint world, uint mode);

    /// <summary>Makes the next frame the game runs its first again, its startup systems before it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_game_restart(nint world);

    /// <summary>Lets the game have the whole of the next frame, and holds it again at the start of the one after.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_game_step(nint world);

    /// <summary>Gives the game's clock a project's Time settings: the fixed step, the most a frame may move it on, and how fast it runs.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_time_use(nint world, double fixedStep, double maxDelta, double scale);

    /// <summary>How fast the game's clock runs from now on.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_time_set_scale(nint world, double scale);

    /// <summary>Keeps what every entity holds, except the engine's own and the ones named.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_snapshot(nint world, ulong* except, uint exceptCount, nint* outSnapshot);

    /// <summary>Keeps what every entity holds as <see cref="abyss_world_snapshot"/> does, and a copy of every material the world holds besides: what Play keeps.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_snapshot_for_play(nint world, ulong* except, uint exceptCount, nint* outSnapshot);

    /// <summary>Puts every entity back as a snapshot has it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_snapshot_restore(nint world, nint snapshot);

    /// <summary>Writes 1 if the world holds anything otherwise than a snapshot kept it, and 0 if the same.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_snapshot_changed(nint world, nint snapshot, uint* outChanged);

    /// <summary>Writes what a snapshot holds and what its last restore did, as JSON.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_snapshot_report(nint snapshot, byte* output, uint capacity, uint* outWritten);

    /// <summary>Destroys a snapshot. Null is a no-op.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void abyss_snapshot_destroy(nint snapshot);

    /// <summary>The engine's version, as UTF-8.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_engine_version(byte* output, uint capacity, uint* outWritten);

    /// <summary>Fills a buffer with a page of the world's entities.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_entities(
        nint world,
        uint skip,
        void* outIds,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>Fills a buffer with the component ids every entity in one archetype carries.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_archetype_components(
        nint world,
        uint archetype,
        uint* outIds,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>
    /// Hands the frame loop to Bevy. Does not return until the loop ends, and the world is gone
    /// when it does.
    /// </summary>
    /// <remarks>
    /// The callback must not let an exception escape into Rust; the managed wrapper catches.
    /// </remarks>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_app_run(
        nint world,
        delegate* unmanaged[Cdecl]<nint, NativeFrameTime*, int> frame,
        delegate* unmanaged[Cdecl]<nint, NativeFrameTime*, int> fixedStep,
        nint userData,
        int* outExitCode);

    /// <summary>
    /// Whether the engine is ending the loop of <see cref="abyss_app_run"/> for a reason of its own, as its renderer
    /// stopping for good does: 1 for the frame that is the last, which the loop ends after whatever it returns.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_app_ending(nint world, uint* outEnding);

    /// <summary>Registers a list component: each entity's a list of items of this size and these fields.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_list_register(
        nint world,
        string name,
        uint itemSize,
        uint itemAlign,
        NativeFieldDescriptor* fields,
        uint fieldCount,
        uint* outComponentId);

    /// <summary>What one item of a list component is: its size, its alignment and its fields.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_list_item(
        nint world,
        uint component,
        uint* outSize,
        uint* outAlign,
        NativeFieldDescriptor* outFields,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>Makes room in one list for at least this many items. Takes no world, so a worker thread may call it for its own rows.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_list_reserve(NativeListHeader* header, uint capacity);

    /// <summary>The world's store of texts, held until given to <see cref="abyss_text_store_release"/>; made and read from any thread under its own lock.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_text_store(nint world, nint* outStore);

    /// <summary>Lets go of a store <see cref="abyss_text_store"/> gave.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_text_store_release(nint store);

    /// <summary>A handle to a text holding these bytes of UTF-8: the one held already for equal text, or a new one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_text_make(nint store, byte* text, uint length, ulong* outText);

    /// <summary>Copies the UTF-8 of the text a handle names, as much as there is room for, and says how long it is.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_text_read(nint store, ulong text, byte* outBytes, uint capacity, uint* outLength);

    /// <summary>How many sweeps have let go of a text: a handle read before the last of them may name none now.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_text_swept(nint store, ulong* outSwept);

    /// <summary>Creates a query over the given terms.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_query_create(
        nint world,
        NativeQueryTerm* terms,
        uint termCount,
        NativeQueryFilter* filters,
        uint filterCount,
        nint* outQuery);

    /// <summary>Marks a query a predicted system's, or no longer: on a player's machine it then sees only the copies that player predicts.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_query_set_predicted(nint query, byte predicted);

    /// <summary>Destroys a query. Null is a no-op.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void abyss_query_destroy(nint query);

    /// <summary>Resolves the query against the world's current shape.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_query_resolve(
        nint world,
        nint query,
        NativeChunk** outChunks,
        uint* outChunkCount,
        ulong* outVersion);

    /// <summary>Bumps change ticks for every write column in the resolved chunks.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_query_mark_changed(nint world, nint query);

    /// <summary>Releases the borrows a query holds. No-op when borrow checking is off.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_query_release(nint world, nint query);

    /// <summary>Turns development-time borrow checking on or off.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_set_borrow_checking(nint world, uint enabled);

    /// <summary>Reads whether borrow checking is active.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_borrow_checking(nint world, uint* outEnabled);

    /// <summary>Registers a component set that entities can be created with.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_archetype_register(
        nint world,
        uint* componentIds,
        uint count,
        uint* outArchetype);

    /// <summary>Reads the byte offsets and total size of a spawn payload.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_archetype_layout(
        nint world,
        uint archetype,
        uint entityCount,
        uint* outOffsets,
        uint* outTotalBytes);

    /// <summary>Reads how many components an archetype has.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_archetype_component_count(
        nint world,
        uint archetype,
        uint* outCount);

    /// <summary>Looks up a component the engine declares itself, with the layout to check.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_engine_component_lookup(
        nint world,
        string name,
        uint* outComponentId,
        uint* outSize,
        uint* outAlign);

    /// <summary>Looks up a registered system by its display name.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_system_lookup(nint world, string name, uint* outSystemId);

    /// <summary>Runs a hosted Bevy system, applying its deferred buffers before returning.</summary>
    /// <remarks>
    /// This call owns the world for its duration, so no chunk pointer resolved from it may be in
    /// use on another thread. The schedule arranges that by making a hosted system a barrier.
    /// </remarks>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_system_run(nint world, uint systemId);

    /// <summary>Looks up a native body by name.</summary>
    /// <remarks>
    /// Takes no world handle, and neither does <see cref="abyss_native_body_run"/>: bodies are
    /// code, not world state. That is what lets a body run on a worker thread while other systems
    /// are resolving queries against the world - it touches nothing they touch.
    /// </remarks>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_native_body_lookup(string name, uint* outBody);

    /// <summary>Reads the columns a native body expects, in term order.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_native_body_columns(
        uint body,
        NativeColumn* outColumns,
        uint capacity,
        uint* outCount);

    /// <summary>Runs a native body over already-resolved chunks.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_native_body_run(
        uint body,
        NativeChunk* chunks,
        uint chunkCount,
        float deltaTime,
        ulong frame);

    /// <summary>Applies a recorded command buffer.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_commands_apply(
        nint world,
        NativeCommandHeader* headers,
        uint headerCount,
        byte* data,
        uint dataLength,
        NativeCommandOutcome* outOutcome);

    /// <summary>Registers a resource type by name and memory layout.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_resource_register(
        nint world,
        string name,
        uint size,
        uint align,
        uint* outResourceId);

    /// <summary>Gives the resource a zero-initialized value, replacing any existing one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_resource_insert(nint world, uint resourceId);

    /// <summary>Removes the resource's value.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_resource_remove(nint world, uint resourceId, uint* outRemoved);

    /// <summary>Removes the resource's value and the entity it was held on, which a removal keeps for the next value.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_resource_forget(nint world, uint resourceId, uint* outRemoved);

    /// <summary>Reads whether the resource currently holds a value.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_resource_has(nint world, uint resourceId, uint* outPresent);

    /// <summary>
    /// Fetches pointers to several resources in one call, taking the borrows the terms declare.
    /// </summary>
    /// <remarks>
    /// Terms rather than bare ids because a borrow has to know whether it is shared or exclusive.
    /// Pair every successful call with <see cref="abyss_resource_release"/>.
    /// </remarks>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_resource_pointers(
        nint world,
        NativeResourceTerm* resources,
        uint count,
        byte** outPointers);

    /// <summary>Releases the borrows a resource fetch took for the same terms.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_resource_release(
        nint world,
        NativeResourceTerm* resources,
        uint count);

    /// <summary>Registers a system by the access it declares.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_system_register(
        nint world,
        string name,
        NativeQueryTerm* terms,
        uint termCount,
        NativeQueryFilter* filters,
        uint filterCount,
        NativeResourceTerm* resources,
        uint resourceCount,
        uint* outSystemId);

    /// <summary>Removes every registered system.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_system_clear(nint world);

    /// <summary>Removes every system registered after the first <paramref name="count"/>, keeping those and the engine's own.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_system_clear_after(nint world, uint count);

    /// <summary>Reads the number of registered systems.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_system_count(nint world, uint* outCount);

    /// <summary>Reads whether two systems may be in flight at the same time.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_system_compatible(
        nint world,
        uint first,
        uint second,
        uint* outCompatible);

    /// <summary>Computes the conflict graph over every registered system.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_schedule_conflicts(
        nint world,
        NativeSystemConflict** outConflicts,
        uint* outCount);
}
