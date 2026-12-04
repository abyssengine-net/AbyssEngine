using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>The textures Dear ImGui makes for itself, its font atlas foremost, given to the engine as it asks for them.</summary>
public sealed unsafe partial class GuiRuntime
{
    /// <summary>
    /// The paint texture id the library's first texture takes; each one after takes the next, or an id
    /// one before it let go of.
    /// </summary>
    /// <remarks>
    /// Far past the panels' own ids, which count up from two, and past zero, the engine's white pixel.
    /// The library makes a texture for its font atlas, and when that fills up, a bigger one with the old
    /// one's glyphs in it, letting the old one go a frame later (<c>ImTextureStatus</c>, imgui.h:3772-3779
    /// at v1.93.1-docking).
    /// </remarks>
    public const uint LibraryTextures = 1u << 30;

    /// <summary>Ids the library's textures had and let go of, given to the next one it makes.</summary>
    private readonly Stack<uint> _freeTextures = new();

    /// <summary>The id the next texture takes when none was let go of.</summary>
    private uint _nextTexture = LibraryTextures;

    /// <summary>How many times one of the library's textures was given to the engine, made or changed.</summary>
    internal int TextureUploads { get; private set; }

    /// <summary>
    /// Does what the library asks of its textures: makes, updates and lets go of them. After
    /// <c>ImGui.Render</c>, which lists what it wants for the frame, and before the frame is painted.
    /// </summary>
    /// <remarks>
    /// <para>
    /// An update sends the whole texture, as the engine replaces a paint texture whole
    /// (<see cref="Core.World.SetPaintTexture(uint, uint, uint, ReadOnlySpan{byte})"/>): the library
    /// updates its atlas only on the frames that draw a glyph for the first time.
    /// </para>
    /// <para>
    /// The engine has no way to free a paint texture, so an id let go of is given to the next texture
    /// the library makes, whose picture replaces the one it had.
    /// </para>
    /// <para>
    /// A texture asked to go is let go of only once no frame has drawn with it, as the library's own
    /// renderers do (<c>backends/imgui_impl_opengl3.cpp:775</c> at v1.93.1-docking): the frame that
    /// asks may still draw with it.
    /// </para>
    /// </remarks>
    private void ServeTextures()
    {
        ImVector<ImTextureDataPtr> textures = ImGui.GetPlatformIO().Textures;
        for (int at = 0; at < textures.Size; at++)
        {
            ImTextureDataPtr texture = textures[at];
            switch (texture.Status)
            {
                case ImTextureStatus.WantCreate:
                    uint id = _freeTextures.Count > 0 ? _freeTextures.Pop() : _nextTexture++;
                    Upload(texture, id);
                    texture.SetTexID((nint)id);
                    texture.SetStatus(ImTextureStatus.OK);
                    break;

                case ImTextureStatus.WantUpdates:
                    Upload(texture, (uint)texture.TexID);
                    texture.SetStatus(ImTextureStatus.OK);
                    break;

                case ImTextureStatus.WantDestroy when texture.UnusedFrames > 0:
                    _freeTextures.Push((uint)texture.TexID);
                    texture.SetTexID(0);
                    texture.SetStatus(ImTextureStatus.Destroyed);
                    break;
            }
        }
    }

    /// <summary>Gives the engine <paramref name="texture"/>'s pixels as paint texture <paramref name="id"/>.</summary>
    private void Upload(ImTextureDataPtr texture, uint id)
    {
        // The library makes its textures in the format asked of the atlas, which is left at RGBA32.
        if (texture.Format != ImTextureFormat.RGBA32)
        {
            throw new InvalidOperationException($"the interface's texture {id} is {texture.Format}, where the engine takes RGBA32");
        }

        _world.SetPaintTexture(
            id,
            (uint)texture.Width,
            (uint)texture.Height,
            new ReadOnlySpan<byte>(texture.NativePtr->Pixels, texture.Width * texture.Height * texture.BytesPerPixel));
        TextureUploads++;
    }
}
