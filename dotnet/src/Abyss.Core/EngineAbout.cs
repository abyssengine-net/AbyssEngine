namespace Abyss.Core;

/// <summary>What the editor's Help > About says of the engine a world runs; see <see cref="World.About"/>.</summary>
/// <param name="Bevy">The version of Bevy the engine is built on: <c>0.19.1</c>.</param>
/// <param name="Adapter">The graphics adapter its renderer chose, or null for a world that draws nothing.</param>
/// <param name="Backend">The graphics API it draws through - Vulkan, DirectX 12, Metal, OpenGL - or null.</param>
public sealed record EngineAbout(string Bevy, string? Adapter, string? Backend);
