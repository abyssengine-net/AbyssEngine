using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Abyss.Native;

public static unsafe partial class AbyssFfi
{
    /// <summary>Describes the GPU the renderer is running on; empty until the device is built.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_adapter(nint world, byte* buffer, uint capacity, uint* outWritten);

    /// <summary>Changes the color the window is cleared to.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_set_clear_color(nint world, float* color);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_light_set(nint world, ulong entity, void* light);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_light(nint world, ulong entity, void* outLight);

    /// <summary>Makes a directional light of the game's a sun, or no sun for a null one; see <c>abyss_core::sun::set_sun</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_light_set_sun(nint world, ulong light, void* sun);

    /// <summary>The sun a directional light of the game's is, and whether it is one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_light_sun(nint world, ulong light, void* outSun, uint* outIs);

    /// <summary>Makes a directional light of the game's a moon, or no moon for a null one; see <c>abyss_core::moon::set_moon</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_light_set_moon(nint world, ulong light, void* moon);

    /// <summary>The moon a directional light of the game's is, and whether it is one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_light_moon(nint world, ulong light, void* outMoon, uint* outIs);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_set_ambient(nint world, ulong camera, void* ambient);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_ambient(nint world, ulong camera, void* outAmbient, uint* outOwn);

    /// <summary>The ids of the camera and light the renderer spawned.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_entities(
        nint world,
        ulong* outCamera,
        ulong* outLight,
        uint* outFound);

    /// <summary>How many entities the renderer decided to draw on the last frame.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_visible_count(nint world, uint* outCount);

    /// <summary>Draws the game's cameras into a paint texture of a size, rather than into a window.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_show_game(nint world, uint texture, uint width, uint height, float scale);

    /// <summary>How many of the game's cameras are drawing: active, and not the engine's.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_game_cameras(nint world, uint* outCount);

    /// <summary>
    /// How many of the game's sprites none of its cameras draws: every one shown, where no 2D
    /// camera of the game's is drawing.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_unseen_sprites(nint world, uint* outCount);

    /// <summary>Shakes the camera on <c>camera</c> as far as <c>strength</c> units at most, fading over <c>seconds</c>; a stronger shake takes over and a weaker one does nothing.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_shake(nint world, ulong camera, float strength, float seconds);

    /// <summary>Writes the shot the camera on <c>director</c> shows now to <c>outShot</c>, or 0 for none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_camera_live_shot(nint world, ulong director, ulong* outShot);

    /// <summary>Writes the yaw and pitch of the Look Control on <c>shot</c>, in degrees, to <c>outLook</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_camera_look(nint world, ulong shot, float* outLook);

    /// <summary>Turns the Look Control on <c>shot</c> to <c>yaw</c> and <c>pitch</c>, in degrees, at once.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_camera_set_look(nint world, ulong shot, float yaw, float pitch);

    /// <summary>Has the shot <c>shot</c> follow <c>target</c>, or nothing for 0: the Target of its First Person and of its Third Person.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_camera_set_target(nint world, ulong shot, ulong target);

    /// <summary>Has the Look At Target on the shot <c>shot</c> turn toward <c>target</c>, or nothing for 0.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_camera_set_look_at_target(nint world, ulong shot, ulong target);

    /// <summary>Has every camera with a Camera Director look through the shot <c>shot</c> while the game is edited, as it would as play starts, or none for 0.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_camera_look_through(nint world, ulong shot);

    /// <summary>Writes the point of the world on the XY plane under <c>x</c>, <c>y</c>, logical pixels from the top left of where the camera on <c>camera</c> draws, through a Pixel Perfect Camera's enlargement, and one to <c>outFound</c> where it sees one there.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_camera_screen_to_world(nint world, ulong camera, float x, float y, float* outPoint, uint* outFound);

    /// <summary>Writes where the world's <c>point</c> is drawn, logical pixels from the top left of where the camera on <c>camera</c> draws, through a Pixel Perfect Camera's enlargement, and one to <c>outFound</c> where it sees it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_camera_world_to_screen(nint world, ulong camera, float* point, float* outAt, uint* outFound);

    /// <summary>Writes the ray the camera on <c>camera</c> sees along through a point of where it draws, where it starts and the way it goes, and one to <c>outFound</c> where it sees anything through it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    public static partial int abyss_camera_screen_ray(nint world, ulong camera, float x, float y, float* outOrigin, float* outDirection, uint* outFound);

    /// <summary>Writes how lit the world's point <c>x</c>, <c>y</c> is by its 2D lights: linear red, green and blue, what multiplies what is drawn there, one as drawn.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_lights2d_light_at(nint world, float x, float y, float* outLight);

    /// <summary>Has the engine's camera project as the Scene panel asks; see <c>abyss_core::render::set_projection</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_set_projection(nint world, void* projection);

    /// <summary>Has a camera of the game's project as asked; see <c>abyss_core::world::AbyssWorld::set_projection_of</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_set_projection(nint world, ulong camera, void* projection);

    /// <summary>Fogs a camera of the game's, or clears it of fog for a null fog; see <c>abyss_core::render::set_fog</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_set_fog(nint world, ulong camera, void* fog);

    /// <summary>How a camera of the game's is fogged, and whether it is.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_fog(nint world, ulong camera, void* outFog, uint* outFogged);

    /// <summary>Gives a 3D camera of the game's volumetric fog, or takes it off for a null fog; see <c>abyss_core::volumetric::set_volumetric_fog</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_set_volumetric_fog(nint world, ulong camera, void* fog);

    /// <summary>A 3D camera's volumetric fog, and whether it has one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_volumetric_fog(nint world, ulong camera, void* outFog, uint* outFogged);

    /// <summary>Makes an entity of the game's a box of fog, or takes its fog away for a null one; see <c>abyss_core::volumetric::set_fog_volume</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_fog_volume_set(nint world, ulong entity, void* volume);

    /// <summary>An entity's box of fog, and whether it is one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_fog_volume(nint world, ulong entity, void* outVolume, uint* outIs);

    /// <summary>Gives a camera of the game's a sky, or takes it away for a null sky; see <c>abyss_core::sky::set_sky</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_set_sky(nint world, ulong camera, void* sky);

    /// <summary>The sky a camera of the game's has, and whether it has one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_sky(nint world, ulong camera, void* outSky, uint* outHas);

    /// <summary>Gives a camera of the game's clouds, or takes them away for null; see <c>abyss_core::clouds::set_clouds</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_set_clouds(nint world, ulong camera, void* clouds);

    /// <summary>The clouds a camera of the game's has, and whether it has any.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_clouds(nint world, ulong camera, void* outClouds, uint* outHas);

    /// <summary>Gives a camera of the game's a skybox, or takes it away for a null one; see <c>abyss_core::skybox::set_skybox</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_set_skybox(nint world, ulong camera, void* sky);

    /// <summary>The skybox a camera of the game's has, and whether it has one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_skybox(nint world, ulong camera, void* outSky, uint* outHas);

    /// <summary>Gives a camera of the game's a bloom, in HDR, or takes it away for a null bloom; see <c>abyss_core::post::set_bloom</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_set_bloom(nint world, ulong camera, void* bloom);

    /// <summary>A camera of the game's bloom, and whether it has one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_bloom(nint world, ulong camera, void* outBloom, uint* outHas);

    /// <summary>Gives a camera of the game's a depth of field, or takes it away for a null one; see <c>abyss_core::post::set_depth_of_field</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_set_depth_of_field(nint world, ulong camera, void* depth);

    /// <summary>A camera of the game's depth of field, and whether it has one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_depth_of_field(nint world, ulong camera, void* outDepth, uint* outHas);

    /// <summary>How a camera of the game's projects.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_projection(nint world, ulong camera, void* outProjection);

    /// <summary>Confines the game's camera to a rectangle of the window, in physical pixels.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_set_viewport(
        nint world,
        uint x,
        uint y,
        uint width,
        uint height,
        uint enabled);

    /// <summary>Reports the window's logical size and scale factor.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_size(
        nint world,
        float* outWidth,
        float* outHeight,
        float* outScale,
        uint* outFound);

    /// <summary>Puts an icon on the window, from a PNG file.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_set_icon(nint world, string path, uint* outApplied);

    /// <summary>Puts the executable's own icon on the window.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_set_icon_from_executable(nint world, uint* outApplied);

    /// <summary>Installs the camera painted triangles are drawn by, and the white texture.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_paint_enable(nint world, ulong* outCamera);

    /// <summary>Puts an RGBA image where batches naming an id will find it, its pixels drawn as squares however large where <c>nearest</c> is one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_paint_texture_sampled(
        nint world,
        uint id,
        uint width,
        uint height,
        byte* pixels,
        uint pixelsLength,
        byte nearest);

    /// <summary>Has the texture batches naming an id find show an image of the world's, as it is at each frame.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_paint_show_image(nint world, uint id, ulong image);

    /// <summary>Draws one frame of triangles and reports how many reached a mesh.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_paint_submit(
        nint world,
        void* vertices,
        uint vertexCount,
        uint* indices,
        uint indexCount,
        void* batches,
        uint batchCount,
        uint* outTriangles);

    /// <summary>How many draw calls the last painted frame needed.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_paint_draw_calls(nint world, uint* outCount);

    /// <summary>The operating system handle for the engine's window, and which kind it is.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_handle(nint world, uint* outKind, ulong* outHandle);

    /// <summary>Opens a window beside the primary one, hidden, in physical pixels.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_spawn(
        nint world,
        int x,
        int y,
        uint width,
        uint height,
        uint flags,
        uint background,
        string? title,
        ulong* outId);

    /// <summary>Closes a window opened beside the primary one, and everything drawing into it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_despawn(nint world, ulong id);

    /// <summary>Moves a secondary window's top left corner, in physical pixels.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_place(nint world, ulong id, int x, int y);

    /// <summary>Sizes a secondary window's client area, in physical pixels.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_resize(nint world, ulong id, uint width, uint height);

    /// <summary>Shows a secondary window, which opens hidden.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_show(nint world, ulong id);

    /// <summary>Gives a secondary window the keyboard.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_focus(nint world, ulong id);

    /// <summary>Changes what a window is called: zero for the primary, or a secondary window's id.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_retitle(nint world, ulong id, string? title);

    /// <summary>Says whether the platform's request to close the primary window is the caller's to answer.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_hold_close(nint world, uint held);

    /// <summary>What a window is doing: zero for the primary, or a secondary window's id.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_state(nint world, ulong id, void* outState);

    /// <summary>Whether the game is in the background, nonzero: on a phone, another app in front of it or its screen off.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_in_background(nint world, uint* outBackground);

    /// <summary>Sets the pointer's shape over a window: zero for the primary.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_set_cursor(nint world, ulong id, uint shape);

    /// <summary>Turns the platform's input method on in a window, zero for the primary, for a text field the caller draws; or off in every window.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_set_input_method(nint world, ulong id, uint on, float x, float y);

    /// <summary>What an input method is composing in a window, zero for the primary: its UTF-8, and the byte offsets of its caret, -1 for none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_composition(nint world, ulong id, byte* outText, uint capacity, uint* outWritten, int* outCaretStart, int* outCaretEnd);

    /// <summary>The pointer's shape over a window: zero for the primary.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_cursor(nint world, ulong id, uint* outShape);

    /// <summary>Hides the pointer over a window and holds it there, or lets go of it where it was taken: zero for the primary.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_capture_cursor(nint world, ulong id, uint captured);

    /// <summary>Shows or hides the pointer over a window, held or not: zero for the primary.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_show_cursor(nint world, ulong id, uint shown);

    /// <summary>Whether the pointer over a window is held: zero for the primary.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_cursor_captured(nint world, ulong id, uint* outCaptured);

    /// <summary>The operating system's handle for a secondary window, once it exists.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_secondary_handle(
        nint world,
        ulong id,
        uint* outKind,
        ulong* outHandle);

    /// <summary>Fills a buffer with the monitors the platform reported, the primary first.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_monitors(
        nint world,
        void* outMonitors,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>Draws one frame of triangles into a secondary window, at a size the caller says.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_paint_window(
        nint world,
        ulong id,
        void* vertices,
        uint vertexCount,
        uint* indices,
        uint indexCount,
        void* batches,
        uint batchCount,
        float width,
        float height,
        uint* outTriangles);

    /// <summary>Moves the game's camera into a window: zero for the primary.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_set_window(nint world, ulong id);

    /// <summary>Switches the game's camera on (non-zero) or off.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_set_active(nint world, uint active);
}
