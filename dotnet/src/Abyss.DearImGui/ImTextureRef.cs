namespace Abyss.DearImGui;

/// <summary>A texture as Dear ImGui names one where it is drawn: the library's own, or one of the caller's by its id.</summary>
public unsafe partial struct ImTextureRef
{
    /// <summary>The caller's texture <paramref name="id"/>, as C++'s constructor from an <c>ImTextureID</c> makes it (imgui.h:386 at v1.93.1-docking).</summary>
    public static implicit operator ImTextureRef(nint id) => new() { _TexID = id };
}
