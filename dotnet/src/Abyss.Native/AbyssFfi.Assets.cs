using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Abyss.Native;

public static unsafe partial class AbyssFfi
{
    /// <summary>Says the localized asset at <c>path</c> shows the file at <c>file</c>, or its default for null, in place.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localized_use(nint world, string path, string? file);

    /// <summary>Has preview <c>stage</c>'s camera draw into a paint texture of a size: an editor's picture of one model.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preview_show(nint world, uint stage, uint texture, uint width, uint height, float scale);

    /// <summary>Stops preview <c>stage</c>'s camera drawing.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preview_hide(nint world, uint stage);

    /// <summary>Makes an entity and everything under it the model preview <c>stage</c> shows, or none for 0.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preview_adopt(nint world, uint stage, ulong root);

    /// <summary>Turns preview <c>stage</c>'s camera round its model.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preview_orbit(nint world, uint stage, float yaw, float pitch, float zoom);

    /// <summary>Switches preview <c>stage</c>'s light on, for a nonzero <c>on</c>, or off, which leaves its studio alone lighting what it shows.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preview_light(nint world, uint stage, uint on);

    /// <summary>Frames preview <c>stage</c>'s model afresh, from its meshes' bounds as they are now.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preview_reframe(nint world, uint stage);

    /// <summary>
    /// Asks for the picture of entity <c>root</c>, and what is under it, to be drawn and written to
    /// the PNG <c>file</c>, once those asked for before it are done; the engine's from then on.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_thumbnail_take(nint world, ulong root, string file);

    /// <summary>
    /// The oldest thumbnail done with since this was last asked: its entity, whether its PNG was
    /// written, and 1 into <c>outTaken</c>; or 0 into <c>outTaken</c> where none has been.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_thumbnail_finished(nint world, ulong* outRoot, int* outWritten, int* outTaken);

    /// <summary>
    /// Starts preparing what a game will draw: mesh <c>meshes[i]</c> with material <c>materials[i]</c>
    /// for each of <c>drawCount</c>, and the instance under each of <c>roots</c>, drawn once where
    /// nobody sees it; the batch goes to <c>outBatch</c>.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_prepare(
        nint world,
        ulong* meshes,
        ulong* materials,
        uint drawCount,
        ulong* roots,
        uint rootCount,
        ulong* outBatch);

    /// <summary>Writes 1 to <c>outDone</c> once a batch of <c>abyss_prepare</c> is done, 0 while it is being prepared.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_prepared(nint world, ulong batch, uint* outDone);

    /// <summary>
    /// Starts loading an image from a file and returns the id it will be known by.
    /// </summary>
    /// <remarks>
    /// <c>settings</c> is how the file says it should be read, and <b>null means nothing was
    /// said</b> - which is the load this engine has always made. It points at an
    /// <c>Abyss.Core.ImportSettings</c>, which is where that layout is written down.
    /// </remarks>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_asset_load_image(
        nint world,
        string path,
        void* settings,
        ulong* outImage);

    /// <summary>Starts loading the cubemap an image is imported as, a sky's, and returns the id it will be known by; see <c>abyss_core::asset::AssetRegistry::load_cubemap</c>.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_asset_load_cubemap(nint world, string path, ulong* outImage);

    /// <summary>Starts loading the 3D texture an image is imported as, a fog volume's density, and returns the id it will be known by; see <c>abyss_core::asset::AssetRegistry::load_volume</c>.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_asset_load_volume(nint world, string path, ulong* outImage);

    /// <summary>Starts loading a mesh from a file and returns the id it will be known by.</summary>
    /// <remarks><c>settings</c> may be null, meaning the file said nothing.</remarks>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_asset_load_mesh(
        nint world,
        string path,
        void* settings,
        ulong* outMesh);

    /// <summary>Starts loading a material from a file and returns the id it will be known by.</summary>
    /// <remarks><c>settings</c> may be null, meaning the file said nothing.</remarks>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_asset_load_material(
        nint world,
        string path,
        void* settings,
        ulong* outMaterial);

    /// <summary>Reports how far along an asset load is.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_asset_state(nint world, ulong asset, uint* outState);

    /// <summary>Writes the path an image id was loaded from, as null-terminated UTF-8.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_asset_path(nint world, ulong asset, byte* outPath, uint capacity, uint* outWritten);

    /// <summary>Creates a mesh from vertex data and returns the id it is known by.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_mesh_create(
        nint world,
        float* positions,
        uint positionCount,
        float* normals,
        uint normalCount,
        float* uvs,
        uint uvCount,
        float* colors,
        uint colorCount,
        uint* colors32,
        uint color32Count,
        uint* indices,
        uint indexCount,
        ulong* outMesh);

    /// <summary>Replaces a mesh made by code with other vertex data, whole, under the same id.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_mesh_update(
        nint world,
        ulong mesh,
        float* positions,
        uint positionCount,
        float* normals,
        uint normalCount,
        float* uvs,
        uint uvCount,
        float* colors,
        uint colorCount,
        uint* colors32,
        uint color32Count,
        uint* indices,
        uint indexCount);

    /// <summary>How many times a mesh's data has been replaced since it was made.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_mesh_revision(nint world, ulong mesh, uint* outRevision);

    /// <summary>Creates a material and returns the id it is known by.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_create(nint world, void* spec, ulong* outMaterial);

    /// <summary>Reads what a material was created from.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_spec(nint world, ulong material, void* outSpec);

    /// <summary>Changes a material that already exists, for everything drawn with it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_update(nint world, ulong material, void* spec);

    /// <summary>Makes a material that starts as another is.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_copy(nint world, ulong material, ulong* outMaterial);

    /// <summary>Makes an image from 8-bit RGBA pixels.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_image_create(
        nint world,
        uint width,
        uint height,
        byte* pixels,
        ulong length,
        uint color,
        ulong* outImage);

    /// <summary>Gives an image new 8-bit RGBA pixels, in place.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_image_update(
        nint world,
        ulong image,
        uint width,
        uint height,
        byte* pixels,
        ulong length);

    /// <summary>Makes a render texture with no file, HDR and with mipmaps where each is one, for a camera to draw into.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_texture_create(nint world, uint width, uint height, uint hdr, uint mipmaps, ulong* outImage);

    /// <summary>Has a camera draw into a render texture, at every frame where <c>everyFrame</c> is one and only when asked where it is zero, or the screen again for zero.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_set_texture(nint world, ulong camera, ulong image, uint everyFrame);

    /// <summary>Has a camera drawing into its render texture only when asked draw it again.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_redraw(nint world, ulong camera);

    /// <summary>Reads a render texture's file again, its picture made again in place.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_texture_reload(nint world, string path);

    /// <summary>Tells an image made from pixels how to be drawn, its mipmaps made of its pixels.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_image_set_sampling(
        nint world,
        ulong image,
        uint filter,
        uint wrap,
        uint aniso,
        uint mipLevels);

    /// <summary>An image's pixels, four bytes a texel, of its first level; a first call with no buffer asks its size.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_image_pixels(
        nint world,
        ulong image,
        byte* output,
        uint capacity,
        uint* outWritten,
        uint* outWidth,
        uint* outHeight);

    /// <summary>Lets go of an asset, which stays while anything else holds it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_asset_release(nint world, ulong asset);

    /// <summary>Reads a shader file out of the world's <c>shaders</c> folder.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_load(nint world, string path, ulong* outShader);

    /// <summary>Reads a shader file again if it has been read.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_reload(nint world, string path, uint* outReloaded);

    /// <summary>Writes what a shader takes as JSON; ask with a null buffer for the size.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_layout(nint world, ulong id, byte* outJson, uint capacity, uint* outWritten);

    /// <summary>Writes the variants drawing has asked shaders for since they were last read, a line each; ask with a null buffer for the size.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_variants_drawn(nint world, byte* outText, uint capacity, uint* outWritten);

    /// <summary>Forgets which variants of a shader drawing has asked for.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_variants_forget(nint world, string path);

    /// <summary>Draws every game shader from its compiled variants, or from its text again.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_use_compiled(nint world, uint on);

    /// <summary>Gives a shader the compiled variants it is drawn from: a line each, its switches, a tab, its file.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_compiled_variants(nint world, string path, string variants, uint* outUsed);

    /// <summary>Makes a compiler of the game's shaders as their files are now, for a target: 0 a desktop's GPU, 1 WebGL2, 2 WebGPU, 3 a phone's GPU.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_compiler_create_for(nint world, uint target, nint* outCompiler);

    /// <summary>Writes the variants a target asks a shader for in place of one collected on this GPU, a line each; ask with a null buffer for the size.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_variants_for(uint target, string variant, byte* outText, uint capacity, uint* outWritten);

    /// <summary>Writes what a shader's variants are compiled from, as one hash; ask with a null buffer for the size.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_compiler_stamp(nint compiler, string path, byte* outText, uint capacity, uint* outWritten);

    /// <summary>Compiles one variant of a shader into a SPIR-V file. Any thread, one compiler at a time.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_compile(nint compiler, string path, string variant, string artifact, void* outCompiled);

    /// <summary>Destroys a shader compiler. Zero is a no-op.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void abyss_shader_compiler_destroy(nint compiler);

    /// <summary>Makes a material that runs a shader.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_create_shaded(nint world, ulong shader, ulong* outMaterial);

    /// <summary>Says how a shader's material is drawn over what is behind it, as a material spec's alpha mode numbers it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_set_alpha_mode(nint world, ulong material, uint alpha);

    /// <summary>How a shader's material is drawn over what is behind it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_alpha_mode(nint world, ulong material, uint* outAlpha);

    /// <summary>Says whether a shader's material is drawn from both sides: nonzero for its back faces drawn too.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_set_double_sided(nint world, ulong material, uint on);

    /// <summary>Whether a shader's material is drawn from both sides: 1 if it is.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_double_sided(nint world, ulong material, uint* outOn);

    /// <summary>Gives one of a shader's material's values new words, by name.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_set_value(nint world, ulong material, string name, uint* words, uint count);

    /// <summary>Reads the words one of a shader's material's values holds, by name.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_value(nint world, ulong material, string name, uint* outWords, uint capacity, uint* outCount);

    /// <summary>Gives a shader's material's texture slot an image, by name; zero empties it.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_set_texture(nint world, ulong material, string name, ulong image);

    /// <summary>Reads the shader a material runs, if it runs one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_shader(nint world, ulong material, ulong* outShader, uint* outFound);

    /// <summary>Reads a material file again if it has been read; writes the id its material is known by now, or zero.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_reload(nint world, string path, ulong* outMaterial);

    /// <summary>Writes a material as a material file says it; ask with a null buffer for the size.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_file(nint world, ulong material, byte* outText, uint capacity, uint* outWritten);

    /// <summary>Writes the texture importer's version: a texture imported by any other is imported again.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_texture_importer_version(uint* outVersion);

    /// <summary>
    /// Imports an image file into a KTX2 file, writing what it made. Takes no world: any thread.
    /// </summary>
    /// <remarks>
    /// <c>settings</c> points at an <c>Abyss.Core.ImportSettings</c>, null for nothing said,
    /// <c>target</c> at an <c>Abyss.Core.ImportTarget</c>, null for a desktop's, and
    /// <c>outTexture</c> at an <c>Abyss.Core.ImportedTexture</c>.
    /// </remarks>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_texture_import(string source, void* settings, void* target, string artifact, void* outTexture);

    /// <summary>
    /// Imports a packed texture into a KTX2 file, its channels read from the images the JSON list
    /// <c>channels</c> names by their whole paths, writing what it made. Takes no world: any thread.
    /// </summary>
    /// <remarks>
    /// <c>name</c> is the packed texture's own file, named in what an error says; <c>settings</c>,
    /// <c>target</c> and <c>outTexture</c> are as <see cref="abyss_texture_import"/>'s.
    /// </remarks>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_texture_import_packed(string channels, string name, void* settings, void* target, string artifact, void* outTexture);

    /// <summary>
    /// Writes an image file as it is, its alpha not multiplied in, no wider or taller than
    /// <c>largest</c>, with the size drawn and the source's own. Takes no world.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_texture_source(
        string source,
        uint largest,
        byte* pixels,
        uint capacity,
        uint* outWidth,
        uint* outHeight,
        uint* outSourceWidth,
        uint* outSourceHeight);

    /// <summary>
    /// Writes the image a packed texture's channels make - JSON as for
    /// <see cref="abyss_texture_import_packed"/> - as <see cref="abyss_texture_source"/> writes an
    /// image file's. Takes no world.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_texture_source_packed(
        string channels,
        string name,
        uint largest,
        byte* pixels,
        uint capacity,
        uint* outWidth,
        uint* outHeight,
        uint* outSourceWidth,
        uint* outSourceHeight);

    /// <summary>
    /// Writes one mipmap of an imported texture, one slice of a 3D texture's, one channel or its
    /// color, as four bytes a pixel no wider or taller than <c>largest</c>. Takes no world.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_texture_preview(
        string artifact,
        uint level,
        uint slice,
        uint channel,
        uint largest,
        byte* pixels,
        uint capacity,
        uint* outWidth,
        uint* outHeight);

    /// <summary>
    /// Writes an imported 3D texture seen as a cube of smoke from <c>yaw</c> and <c>pitch</c>
    /// degrees, as four bytes a pixel, <c>largest</c> pixels square. Takes no world.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_texture_preview_volume(
        string artifact,
        uint channel,
        float yaw,
        float pitch,
        uint largest,
        byte* pixels,
        uint capacity,
        uint* outWidth,
        uint* outHeight);

    /// <summary>
    /// Says an image has been imported into a KTX2 file: every load of its path reads the import,
    /// and one already loaded is the import from now on.
    /// </summary>
    /// <remarks><c>settings</c> points at an <c>Abyss.Core.ImportSettings</c>, null for nothing said.</remarks>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_image_use_imported(nint world, string path, string artifact, void* settings);

    /// <summary>
    /// Says how an image is read, as its import settings say: every load of its path from its
    /// source from now on reads it so, whoever asks.
    /// </summary>
    /// <remarks><c>settings</c> points at an <c>Abyss.Core.ImportSettings</c>, null for nothing said.</remarks>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_image_use_settings(nint world, string path, void* settings);

    /// <summary>
    /// Tells a world every file's identity and where it is now, a line each - the identity's
    /// thirty-two hexadecimal digits, a tab, its path - replacing what it was told before.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_asset_index_set(nint world, string index);

    /// <summary>Has what was loaded from a file or folder renamed or moved known by where it is now; writes how many moved.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_asset_paths_move(nint world, string from, string to, uint shaders, uint* outMoved);

    /// <summary>The material standing for a material file that is not there, drawn magenta; one for each path.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_missing(nint world, string path, ulong* outMaterial);

    /// <summary>Has what was read from a material file deleted, or a folder of them, drawn as missing; writes how many.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_materials_mark_missing(nint world, string path, uint* outMarked);

    /// <summary>Writes the model importer's version: a model imported by any other is imported again.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_model_importer_version(uint* outVersion);

    /// <summary>
    /// Imports a glTF file's meshes into an <c>.abymesh</c> file, writing what it made. Takes no
    /// world: any thread.
    /// </summary>
    /// <remarks>
    /// <c>settings</c> points at an <c>Abyss.Core.ImportSettings</c>, null for nothing said, and
    /// <c>outModel</c> at an <c>Abyss.Core.ImportedModel</c>.
    /// </remarks>
    /// <remarks>
    /// <c>clips</c> is JSON - <c>{"import": false}</c> to leave the clips out, <c>"loop": [names]</c>
    /// for those that loop - or null for the defaults; the skins and clips go beside the meshes as an
    /// <c>.abyanim</c> file. <c>root</c> is the asset root, which an image whose maps are packed is
    /// found under by its name where it is not where the file says, or null to look nowhere else.
    /// </remarks>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_model_import(string? root, string source, void* settings, string? clips, string artifact, void* outModel);

    /// <summary>
    /// Writes each image a model's file carries inside it into a folder, as it carries it, named by
    /// its texture's place in the model's description - <c>Texture0.png</c> - and how many it wrote. Takes no world.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_model_extract_images(string? root, string source, string folder, uint* written);

    /// <summary>
    /// Imports each texture a model's file carries inside it again, for the GPUs <c>target</c>
    /// names, beside <c>artifact</c> as its own import puts them, and how many were imported and how
    /// many could not be. Takes no world.
    /// </summary>
    /// <remarks><c>target</c> points at an <c>Abyss.Core.ImportTarget</c>, null for a desktop's.</remarks>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_model_import_textures(string? root, string source, void* target, string artifact, uint* made, uint* refused);

    /// <summary>
    /// Writes what an imported model holds, as JSON, from its tables alone; ask with a null buffer
    /// for the size. Takes no world.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_model_contents(string artifact, byte* outText, uint capacity, uint* outWritten);

    /// <summary>
    /// Writes a clip of an imported model as a clip file's JSON, its own copy to save beside the model;
    /// ask with a null buffer for the size. Takes no world; the editor's alone.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_clip_file_of_model(string artifact, string clip, byte* outText, uint capacity, uint* outWritten);

    /// <summary>
    /// Copies the corners and triangles of one mesh of an imported model, by its label, as
    /// <see cref="abyss_mesh_geometry"/> does a loaded mesh's; ask with null buffers for the counts.
    /// Takes no world.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_model_geometry(
        string artifact,
        string label,
        float* outPositions,
        uint positionCapacity,
        uint* outPositionsWritten,
        uint* outPositionsTotal,
        uint* outIndices,
        uint indexCapacity,
        uint* outIndicesWritten,
        uint* outIndicesTotal,
        uint* outFound);

    /// <summary>
    /// Says a model has been imported into an <c>.abymesh</c> file: every mesh of its path is read
    /// out of the import, and each already loaded is too, in place.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_model_use_imported(nint world, string path, string artifact);

    /// <summary>Says the mesh an importer made, loaded by <c>path</c>, is kept in the mesh file <c>artifact</c> under <c>label</c>, read out of it from now on.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_mesh_use_imported(nint world, string path, string artifact, string label);

    /// <summary>Says the material an importer made, loaded by <c>path</c>, is kept as the material file <c>file</c>, read as it says from now on.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_use_imported(nint world, string path, string file);

    /// <summary>Says the clip an importer made, loaded by <c>path</c>, is kept as the clip file <c>file</c>, read from it from now on.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_clip_use_imported(nint world, string path, string file);

    /// <summary>Writes a mesh an importer made, its vertex data crossing as <see cref="abyss_mesh_create"/>'s does, to the mesh file <c>artifact</c> under <c>label</c>. No world; any thread.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_mesh_file_write(
        string label,
        float* positions,
        uint positionCount,
        float* normals,
        uint normalCount,
        float* uvs,
        uint uvCount,
        float* colors,
        uint colorCount,
        uint* indices,
        uint indexCount,
        string artifact);

    /// <summary>Mounts a pack over any mounted already, so every load looks in it before the world's folder; writes how many entries it holds.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_pack_mount(nint world, string path, uint* outEntries);

    /// <summary>Takes away the pack mounted from a path; writes 1 if one was, 0 if none was.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_pack_unmount(nint world, string path, uint* outUnmounted);

    /// <summary>Says a package is a folder holding its <c>assets</c> and <c>shaders</c>, so a path in it, <c>acme.physics://models/rock.glb</c>, is read from there.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_package_put(nint world, string id, string folder);

    /// <summary>Takes a package out; writes 1 if there was one, 0 if there was none.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_package_take_out(nint world, string id, uint* outTaken);

    /// <summary>Opens a pack for reading from any thread; destroyed with <see cref="abyss_pack_destroy"/>.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_pack_open(string path, nint* outPack);

    /// <summary>Writes what a pack holds under a path: its kind, or zero for nothing, and how many bytes it holds.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_pack_find(nint pack, string name, uint* outKind, ulong* outLength);

    /// <summary>Reads an entry of a pack, made whole and checked, into a buffer that holds all of it.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_pack_read(nint pack, string name, byte* output, ulong capacity);

    /// <summary>Closes a pack. Null is a no-op.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void abyss_pack_destroy(nint pack);

    /// <summary>Starts a pack at a path, which it replaces, its entries compressed with a codec: 1 LZ4, 2 Zstd, 0 none.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_pack_writer_create(string path, uint codec, nint* outWriter);

    /// <summary>Adds an entry to a pack: its bytes, under an identity and a part, at a path, needing the identities given.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_pack_writer_add(
        nint writer,
        byte* id,
        uint part,
        uint kind,
        string name,
        byte* bytes,
        ulong length,
        byte* needed,
        uint neededCount);

    /// <summary>Adds the file at <c>path</c> to a pack as it is, never compressed, copied a piece at a time: a video, read from where it is in the pack.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_pack_writer_add_file(
        nint writer,
        byte* id,
        uint part,
        uint kind,
        string name,
        string path);

    /// <summary>Adds an image to a pack: its KTX2 import, with the settings it was imported with.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_pack_writer_add_image(
        nint writer,
        byte* id,
        uint part,
        string name,
        void* settings,
        byte* ktx2,
        ulong length);

    /// <summary>Adds a sound clip to a pack: its file's bytes, with the settings it is played with, never compressed.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_pack_writer_add_audio(
        nint writer,
        byte* id,
        string name,
        void* settings,
        byte* sound,
        ulong length);

    /// <summary>Adds a compiled variant of a game's shader to a pack: the GPU it was compiled for, its switches and its SPIR-V.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_pack_writer_add_variant(
        nint writer,
        byte* id,
        uint part,
        string name,
        uint target,
        string switches,
        byte* spirv,
        ulong length);

    /// <summary>Makes a pack whole: writes its table, dependencies, names and header, and says what it holds.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_pack_writer_finish(nint writer, uint* outEntries, ulong* outLength, ulong* outStored);

    /// <summary>Destroys a pack writer. Null is a no-op.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void abyss_pack_writer_destroy(nint writer);

    /// <summary>Writes the <c>.abymat</c> a material file packs into. Two calls: the bytes needed always come back.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_pack(nint world, string path, byte* output, uint capacity, uint* outWritten);

    /// <summary>Writes what a pack holds of a shader as its part 0, its layout. Two calls, as for <see cref="abyss_material_pack"/>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_packed_layout(nint world, ulong shader, byte* output, uint capacity, uint* outWritten);

    /// <summary>Gives a mesh a name, so something written to a file can refer to it.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_mesh_set_name(nint world, string name, ulong mesh);

    /// <summary>Finds the mesh a name refers to, if anything named one.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_mesh_by_name(nint world, string name, ulong* outMesh, uint* outFound);

    /// <summary>Writes what a mesh is called, as null-terminated UTF-8.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_mesh_name(nint world, ulong mesh, byte* outName, uint capacity, uint* outWritten);

    /// <summary>Finds the image of one of the engine's shapes by the name of its type, made the first time it is asked for.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_image_by_name(nint world, string name, ulong* outImage, uint* outFound);

    /// <summary>Writes what an image is called - the name of the engine's shape it is - as null-terminated UTF-8.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_image_name(nint world, ulong image, byte* outName, uint capacity, uint* outWritten);

    /// <summary>
    /// Copies a mesh's corners, three floats each, and its triangles' corners, as indices, as many of
    /// each as there is room for, and writes how many there are and whether its data could be read.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_mesh_geometry(
        nint world,
        ulong mesh,
        float* outPositions,
        uint positionCapacity,
        uint* outPositionsWritten,
        uint* outPositionsTotal,
        uint* outIndices,
        uint indexCapacity,
        uint* outIndicesWritten,
        uint* outIndicesTotal,
        uint* outFound);
}
