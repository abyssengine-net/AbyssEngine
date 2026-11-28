using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.DearImGui;

namespace Abyss.WindowDemo;

/// <summary>
/// The sample's Dear ImGui interface, drawn inside the engine's own frame.
/// </summary>
/// <remarks>
/// <para>
/// This is what the editor is being rebuilt on, shown at the smallest size worth looking at. There
/// is one window: the game fills it and the interface is drawn over the top, which is the whole
/// point - nothing is reparented, nothing is composited twice, and the viewport is a rectangle
/// rather than a second operating-system window.
/// </para>
/// <para>
/// The library's own demo window is included on purpose. It exercises scrolling, tables, tabs,
/// popups, color pickers, sliders and trees in one place, and every one of those is a clip
/// rectangle and a texture going through the engine's painting path. A panel written by hand
/// proves that the path works; the demo proves that it works for everything the editor is about
/// to need.
/// </para>
/// </remarks>
internal static class Interface
{
    /// <summary>Where the font is, beside the executable.</summary>
    public static string FontPath { get; } = Path.Combine(
        AppContext.BaseDirectory,
        "assets",
        "fonts",
        "Roboto",
        "Roboto-VariableFont_wdth,wght.ttf");

    private static bool _demo = true;

    /// <summary>What somebody typed into the name field.</summary>
    /// <remarks>
    /// A byte buffer rather than a string, because that is what the library edits in place.
    /// Sixty-four bytes of UTF-8 is a sample's worth of name.
    /// </remarks>
    private static readonly byte[] _name = new byte[64];

    /// <summary>Draws one frame.</summary>
    /// <param name="gui">The interface.</param>
    /// <param name="scene">What the sample wants shown and changed.</param>
    public static void Draw(GuiRuntime gui, ref SceneReadout scene)
    {
        ImGui.SetNextWindowPos(new Vector2(20f, 20f), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSize(new Vector2(320f, 560f), ImGuiCond.FirstUseEver);

        if (ImGui.Begin("Scene"))
        {
            ImGui.TextColored(new Vector4(0.48f, 0.73f, 1.00f, 1f), "AbyssEngine");
            ImGui.Separator();

            ImGui.Text($"Cubes   {scene.Cubes:N0}");
            ImGui.Text($"Drawn   {scene.Drawn:N0}");
            ImGui.Text($"Frame   {scene.DeltaSeconds * 1000f:F2} ms");
            ImGui.Text($"Interface {gui.Triangles:N0} tris in {gui.DrawCalls} call(s)");

            ImGui.Spacing();

            if (ImGui.CollapsingHeader("Camera", ImGuiTreeNodeFlags.DefaultOpen))
            {
                ImGui.SliderFloat("Distance", ref scene.Distance, 1f, scene.FarthestUseful);

                if (ImGui.Button("Frame scene"))
                {
                    scene.Distance = scene.Framed;
                }
            }

            if (ImGui.CollapsingHeader("Simulation", ImGuiTreeNodeFlags.DefaultOpen))
            {
                ImGui.Checkbox("Spin", ref scene.Spinning);
                ImGui.SliderFloat("Speed", ref scene.Speed, 0f, 4f);
            }

            if (ImGui.CollapsingHeader("Naming", ImGuiTreeNodeFlags.DefaultOpen))
            {
                // A real text field, which is what the engine's typed-character stream exists for.
                // Nothing here decodes a keyboard: the platform did that, the engine carried the
                // characters across in order, and the library put them where the cursor is.
                ImGui.InputText("Scene name", _name, (uint)_name.Length);
            }

            if (ImGui.CollapsingHeader("Input", ImGuiTreeNodeFlags.DefaultOpen))
            {
                // What the engine saw and what the interface made of it, side by side. A sample
                // that draws an interface should be able to say why a click did nothing.
                ImGui.Text($"engine  {scene.CursorX:F0}, {scene.CursorY:F0} {(scene.CursorInWindow ? "in" : "out")}");
                ImGui.Text($"buttons {scene.Buttons}");
                ImGui.Text($"imgui   {ImGui.GetIO().MousePos.X:F0}, {ImGui.GetIO().MousePos.Y:F0}");
                ImGui.Text($"down    {ImGui.GetIO().MouseDown[0]}  wants {gui.WantsMouse}");
            }

            ImGui.Spacing();
            ImGui.Checkbox("Dear ImGui demo", ref _demo);
        }

        ImGui.End();

        if (_demo)
        {
            ImGui.ShowDemoWindow(ref _demo);
        }
    }
}

/// <summary>What the sample's interface reads and writes.</summary>
/// <remarks>
/// A plain struct passed by reference, so a control writes straight into what the frame loop is
/// already using. That is the immediate-mode bargain and the reason there is no binding layer here -
/// the value on screen and the value the camera uses are the same variable.
/// </remarks>
internal struct SceneReadout
{
    /// <summary>How many cubes the sample spawned.</summary>
    public int Cubes;

    /// <summary>How many meshes the renderer submitted.</summary>
    public uint Drawn;

    /// <summary>How long the last frame took.</summary>
    public float DeltaSeconds;

    /// <summary>How far the camera is from the origin.</summary>
    public float Distance;

    /// <summary>The distance that fits the whole grid on screen.</summary>
    public float Framed;

    /// <summary>The largest distance worth offering on a slider.</summary>
    public float FarthestUseful;

    /// <summary>Whether the cubes are turning.</summary>
    public bool Spinning;

    /// <summary>How fast.</summary>
    public float Speed;

    /// <summary>Where the engine says the cursor is.</summary>
    public float CursorX;

    /// <summary>Where the engine says the cursor is.</summary>
    public float CursorY;

    /// <summary>Whether the engine says the cursor is over the window.</summary>
    public bool CursorInWindow;

    /// <summary>Which mouse buttons the engine says are down.</summary>
    public MouseButtons Buttons;
}
