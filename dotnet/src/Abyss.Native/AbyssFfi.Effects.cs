using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Abyss.Native;

public static unsafe partial class AbyssFfi
{
    /// <summary>Asks the Particle Emitter on <c>entity</c> to do something on the next frame the game plays: <c>what</c> 0 plays it, 1 stops it, its particles taken away too for a <c>count</c> that is not zero, and 2 sends <c>count</c> particles out.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_particles_ask(nint world, ulong entity, uint what, uint count);

    /// <summary>Writes how many particles the Particle Emitter on <c>entity</c> had as of the last frame, and whether it was playing, 1 or 0.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_particles_state(nint world, ulong entity, uint* outCount, uint* outPlaying);

    /// <summary>Has the editor play the emitters on and under the <c>count</c> entities at <c>picked</c> while the game is edited, held where they are for a <c>paused</c> that is not zero.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_particles_preview(nint world, ulong* picked, uint count, uint paused);

    /// <summary>Starts what the editor plays again from nothing on the next frame.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_particles_preview_restart(nint world);

    /// <summary>Writes how what the editor plays was on the last frame: how long it has played, how many emitters play, how many particles they have out, and whether any is in a cycle, 1 or 0.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_particles_preview_state(nint world, float* outSeconds, uint* outEmitters, uint* outCount, uint* outPlaying);

    /// <summary>Writes the particles of the emitter on <c>entity</c> as of the last frame, in the world, as many as <c>capacity</c> holds, and how many there are.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_particles_read(nint world, ulong entity, void* output, uint capacity, uint* outCount);

    /// <summary>Lets go of every point the Trail on <c>entity</c> has left.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_trails_clear(nint world, ulong entity);

    /// <summary>Has the Trail on <c>entity</c> leave a point at <c>x</c>, <c>y</c>, <c>z</c>, in the world, now.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_trails_add_point(nint world, ulong entity, float x, float y, float z);

    /// <summary>Writes the points the Trail on <c>entity</c> has left, the oldest first, each its X, Y and Z in the world, as many as <c>capacity</c> holds, and how many there are.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_trails_points(nint world, ulong entity, void* output, uint capacity, uint* outCount);

    /// <summary>Has the Trail on <c>entity</c> leave points as it moves, <c>emitting</c> not zero, or stop.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_trails_set_emitting(nint world, ulong entity, uint emitting);

    /// <summary>Writes whether the Trail on <c>entity</c> leaves points as it moves, 1 or 0.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_trails_emitting(nint world, ulong entity, uint* outEmitting);

    /// <summary>Gives the Line on <c>entity</c> the <c>count</c> points at <c>points</c>, each its X, Y and Z, in its entity's space or the world's as it says.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_lines_set_points(nint world, ulong entity, void* points, uint count);

    /// <summary>Moves the Line on <c>entity</c>'s point <c>index</c> to <c>x</c>, <c>y</c>, <c>z</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_lines_set_point(nint world, ulong entity, uint index, float x, float y, float z);

    /// <summary>Writes the points of the Line on <c>entity</c>, each its X, Y and Z, as many as <c>capacity</c> holds, and how many there are.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_lines_points(nint world, ulong entity, void* output, uint capacity, uint* outCount);

    /// <summary>Puts each of the <c>count</c> cells at <c>cells</c> in its cell of the Tilemap on <c>entity</c>, writing its tiles' text once.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tilemaps_set_tiles(nint world, ulong entity, NativeTileCell* cells, uint count);

    /// <summary>Writes what the cell at <c>x</c>, <c>y</c> of the Tilemap on <c>entity</c> holds: a slice of zero for none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tilemaps_tile(nint world, ulong entity, int x, int y, NativeTileCell* output);

    /// <summary>Writes every cell of the Tilemap on <c>entity</c> holding a tile, as many as <c>capacity</c> holds, and how many there are: called first with no room to learn how many.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tilemaps_tiles(nint world, ulong entity, NativeTileCell* output, uint capacity, uint* count);

    /// <summary>Fills the cells of the Tilemap on <c>entity</c> joined by their sides to the cell <c>cell</c> says, holding what it holds, with its slice - 0 empties them - and writes how many changed.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tilemaps_fill(nint world, ulong entity, NativeTileCell* cell, uint* outCount);

    /// <summary>Writes the version of the outline of the Tilemap on <c>entity</c> as Physics 2D meets it, made again first where it is stale.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tilemaps_outline_version(nint world, ulong entity, ulong* outVersion);

    /// <summary>Writes the outline of the Tilemap on <c>entity</c> as Physics 2D meets it: its version, its lines' corners and where each line is among them, as many as each buffer holds, and how many there are.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tilemaps_outlines(nint world, ulong entity, ulong* outVersion, void* points, uint pointsCapacity, uint* outPointCount, NativeTileOutlinePath* paths, uint pathsCapacity, uint* outPathCount);

    /// <summary>Takes every tile off the Tilemap on <c>entity</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tilemaps_clear(nint world, ulong entity);

    /// <summary>Writes how wide and tall a tile of the Tilemap on <c>entity</c> is, in units: its Tile Size, or its tile set's own.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tilemaps_tile_size(nint world, ulong entity, float* outSize);

    /// <summary>Writes the cell of the Tilemap on <c>entity</c> the world's point <c>x</c>, <c>y</c>, <c>z</c> is over.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_tilemaps_cell_at(nint world, ulong entity, float x, float y, float z, int* outX, int* outY);

    /// <summary>Gives the Tilemap on <c>entity</c> an image as its tile set, 0 for none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tilemaps_set_tileset(nint world, ulong entity, ulong image);

    /// <summary>Writes the image the Tilemap on <c>entity</c> takes its tiles from: 0 for none, and for one the engine neither made nor read.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tilemaps_tileset(nint world, ulong entity, ulong* outImage);

    /// <summary>Writes the identity of the slice called a name of the tile set of the Tilemap on <c>entity</c>.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tilemaps_slice_named(nint world, ulong entity, string name, ulong* outSlice);

    /// <summary>The version of the particle colliders' contract the engine reads.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial uint abyss_particle_colliders_version();

    /// <summary>Registers a physics package's colliders for particles to meet, in place of one with the same id.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_particle_colliders_register(nint world, byte* id, uint idLen, byte* name, uint nameLen, uint flat, uint version, nint cast, nint context);

    /// <summary>Unregisters a provider of particle colliders by its id; writes whether there was one, 1 or 0.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_particle_colliders_unregister(nint world, byte* id, uint idLen, uint* outFound);

    /// <summary>Writes the providers of particle colliders registered as JSON: an array of <c>{"id", "name", "flat"}</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_particle_colliders(nint world, byte* output, uint capacity, uint* written);

    /// <summary>Writes the sub-emitters of the emitter on <c>entity</c> as JSON: an array of <c>{"entity", "trigger"}</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_particle_sub_emitters(nint world, ulong entity, byte* output, uint capacity, uint* written);

    /// <summary>Sorts sprites by the project's sorting layers from the next frame drawn: the text of <c>settings/sorting.json</c>.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_sprite_use_sorting_layers(nint world, string json);

    /// <summary>Gives the world an image's slices, as its sidecar keeps them, or takes them away with <c>json</c> null.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_sprite_use_sheet(nint world, string path, string? json);

    /// <summary>
    /// Writes the rectangles round each island of an image file that is not clear, four numbers each,
    /// as many as <c>capacity</c>, how many there are and the image's size. Takes no world.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_sprite_islands(string source, uint least, uint* rects, uint capacity, uint* outCount, uint* outWidth, uint* outHeight);

    /// <summary>
    /// Writes the loops round what shows of a slice of a picture, as a Traced tile of it is met: each
    /// loop's corners, two numbers each from the slice's top left down, one loop after another, as
    /// many as <c>pointCapacity</c>; how many corners each has, as many as <c>countCapacity</c>; and how
    /// many corners and loops there are. <c>sizes</c> is the picture's width and height and its
    /// source's, <c>rect</c> the slice's x, y, width and height in the source. Takes no world.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_sprite_trace(byte* pixels, uint* sizes, uint* rect, float smoothing, float* points, uint pointCapacity, uint* counts, uint countCapacity, uint* outPoints, uint* outLoops);

    /// <summary>Writes the identity of the project's sorting layer called <c>name</c>, and one to <c>outFound</c> where there is one.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_sprite_sorting_layer_named(nint world, string name, uint* outLayer, byte* outFound);

    /// <summary>Has an entity's sprite drawn at another frame by a stand-in that is never saved: an image, and a slice of it or 0 for the whole.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_sprite_preview_frame(nint world, ulong entity, string path, ulong slice, uint* outFound);

    /// <summary>Stops drawing an entity's sprite at another frame.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_sprite_preview_end(nint world, ulong entity, uint* outFound);
}
