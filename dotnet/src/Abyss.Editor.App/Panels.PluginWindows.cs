using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App;

/// <summary>
/// The windows the game's plugins and its packages' give the editor: in the Window menu, the game's
/// own first, then each package's under its name; each open one in a window of its own the first
/// time, and wherever it was left after, drawn by its plugin with the editor's own rows
/// (<see cref="EditorUi"/>).
/// </summary>
internal sealed partial class Panels
{
    /// <summary>How large a plugin's window opens the first time, in the font's size: as the Preferences window is.</summary>
    private static readonly Vector2 PluginWindowSize = new(28f, 20f);

    /// <summary>What the plugins' windows drew their structs' fields with, by the window and the struct, kept from one frame to the next.</summary>
    private readonly Dictionary<(string Window, ComponentId Struct), StructFieldsViewModel> _windowFields = [];

    /// <summary>Which of <see cref="_windowFields"/> a window drew this frame; the rest are let go of.</summary>
    private readonly HashSet<(string Window, ComponentId Struct)> _windowFieldsDrawn = [];

    /// <summary>
    /// The world the plugins' windows draw from, on this thread, between the panels; none where
    /// nothing gives one, which draws no window.
    /// </summary>
    internal World? World { get; set; }

    /// <summary>The Window menu's windows from plugins, after the editor's own under a line: the game's own, then each package's.</summary>
    private void PluginWindowItems()
    {
        IReadOnlyList<PluginWindowGroup> groups = _editor.PluginWindows.Groups();
        if (groups.Count == 0)
        {
            return;
        }

        ImGui.Separator();
        PluginItems([.. groups.Select(group => (group.Package, group.Windows))], window => window.Path, "Window", _editor.PluginWindows.Open, enabled: true);
    }

    /// <summary>The same for a Mac's menu bar.</summary>
    private List<NativeItem> NativePluginWindowItems()
    {
        IReadOnlyList<PluginWindowGroup> groups = _editor.PluginWindows.Groups();
        return groups.Count == 0
            ? []
            : [NativeItem.Separator, .. NativePluginItems([.. groups.Select(group => (group.Package, group.Windows))], window => window.Path, _editor.PluginWindows.Open)];
    }

    /// <summary>Each plugin's window that is open, drawn by its plugin.</summary>
    private void DrawPluginWindows()
    {
        _windowFieldsDrawn.Clear();
        if (World is { } world)
        {
            foreach (EditorWindowItem window in _editor.PluginWindows.Showing.ToList())
            {
                DrawPluginWindow(world, window);
            }
        }

        foreach ((string, ComponentId) gone in _windowFields.Keys.Where(key => !_windowFieldsDrawn.Contains(key)).ToList())
        {
            _windowFields.Remove(gone);
        }
    }

    /// <summary>
    /// A plugin's window, centered the first time and wherever it was left after, known by its key so
    /// two packages' windows of one name are two; what its draw left of its state kept, and one that
    /// threw said in it.
    /// </summary>
    private void DrawPluginWindow(World world, EditorWindowItem window)
    {
        bool focus = _editor.PluginWindows.TakeFocus(window);
        bool shown = true;
        if (BeginOwnWindow(Icons.AppWindow, window.Name, PluginWindowSize, ref shown, ref focus, $"plugin-window:{window.Key}"))
        {
            _pluginWindowPlaces[window.Key] = (ImGui.GetWindowPos(), ImGui.GetWindowPos() + ImGui.GetWindowSize());
            ImGui.PushID(window.Key);
            if (!world.DrawEditorWindow(window, new WindowUi(this, world, window.Key, _windowFields, _windowFieldsDrawn), _editor.PluginWindows.StateOf(window)))
            {
                Said($"{window.Name} could not be drawn: the Logs say why.", WarningColor);
            }

            ImGui.PopID();
            _editor.PluginWindows.Drawn(window);
        }

        ImGui.End();
        if (!shown)
        {
            _editor.PluginWindows.Close(window);
        }
    }

    /// <summary>Where each plugin's window was drawn last, by its key, for the tests.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _pluginWindowPlaces = [];

    /// <summary>Where the plugin's window known by <paramref name="key"/> was drawn last, or null where it was not.</summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfPluginWindow(string key) =>
        _pluginWindowPlaces.TryGetValue(key, out (Vector2 Min, Vector2 Max) place) ? place : null;

    /// <summary>Where each row and button of a plugin's window was drawn last, by the window's key and its label, for the tests.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _pluginWindowItems = [];

    /// <summary>Where the row or button labelled <paramref name="label"/> was drawn last in the window known by <paramref name="key"/>, or null.</summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfPluginWindowItem(string key, string label) =>
        _pluginWindowItems.TryGetValue($"{key}/{label}", out (Vector2 Min, Vector2 Max) place) ? place : null;

    /// <summary>A plugin's window's picture of a kind, as the editor draws it, and its color.</summary>
    private static (string Glyph, Vector4? Color) IconOf(EditorIcon icon) => icon switch
    {
        EditorIcon.Info => (Icons.Info, TurningColor),
        EditorIcon.Warning => (Icons.Warning, WarningColor),
        EditorIcon.Error => (Icons.XCircle, ErrorColor),
        EditorIcon.Check => (Icons.CheckCircle, CurveColor),
        EditorIcon.Entity => (Icons.Cube, null),
        EditorIcon.File => (Icons.File, null),
        EditorIcon.Folder => (Icons.Folder, WarningColor),
        _ => (string.Empty, null),
    };

    /// <summary>What a label shows: all of it before <c>##</c>, which tells two rows of one label apart.</summary>
    private static string Shown(string label) =>
        label.IndexOf("##", StringComparison.Ordinal) is var at and >= 0 ? label[..at] : label;

    /// <summary>
    /// What a plugin's window is drawn with: the Inspector's rows, the editor's buttons and its
    /// rounded rows, each a line under the last. Made for one window's draw, this frame.
    /// </summary>
    private sealed class WindowUi(
        Panels panels,
        World world,
        string key,
        Dictionary<(string Window, ComponentId Struct), StructFieldsViewModel> cache,
        HashSet<(string Window, ComponentId Struct)> drawn) : EditorUi
    {
        public override unsafe bool Fields<T>(ref T state)
        {
            ComponentType<T> type = world.Component<T>();
            (string, ComponentId) held = (key, type.Id);
            if (!cache.TryGetValue(held, out StructFieldsViewModel? fields))
            {
                ComponentLayout layout = world.LayoutOf(type.Id)
                    ?? throw new InvalidOperationException($"{typeof(T).Name}'s fields are not described: mark it [WindowState] or [ImportSettings], and build the game with the engine's source generator.");
                fields = new StructFieldsViewModel(typeof(T).Name, layout.Fields, world.HintsOf(type.Id), ComponentType<T>.Size);
                cache[held] = fields;
            }

            drawn.Add(held);
            Span<byte> bytes = MemoryMarshal.AsBytes(new Span<T>(ref state));
            fields.Show(bytes);
            ImGui.PushID(typeof(T).Name);
            panels.DrawFields(fields.Component);
            ImGui.PopID();
            return fields.Take(bytes);
        }

        public override bool Number(string label, ref float value)
        {
            ImGui.PushID(label);
            ImGui.SetNextItemWidth(Named(Shown(label), null));
            double number = value;
            bool changed = Drag("##number", ref number);
            if (changed)
            {
                value = (float)number;
            }

            ImGui.PopID();
            return changed;
        }

        public override bool Number(string label, ref int value)
        {
            ImGui.PushID(label);
            ImGui.SetNextItemWidth(Named(Shown(label), null));
            float speed = (float)Math.Max(1, Math.Sqrt(Math.Abs((double)value)) * 0.03);
            bool changed = Drags.Int("##number", ref value, speed);
            ImGui.PopID();
            return changed;
        }

        public override bool Toggle(string label, ref bool value)
        {
            ImGui.PushID(label);
            bool changed = Switch(Shown(label), ref value);
            ImGui.PopID();
            return changed;
        }

        public override bool Text(string label, ref string value)
        {
            ArgumentNullException.ThrowIfNull(value);
            ImGui.PushID(label);
            ImGui.SetNextItemWidth(Named(Shown(label), null));
            bool changed = ImGui.InputText("##text", ref value, 4096);
            ImGui.PopID();
            return changed;
        }

        public override bool Button(string label)
        {
            bool pressed = Buttons.Text(label);
            Placed(label);
            return pressed;
        }

        public override void Command(string label, Action<World> run)
        {
            ArgumentNullException.ThrowIfNull(run);
            if (Buttons.Text(label))
            {
                panels._editor.RunCommand(Shown(label), run);
            }

            Placed(label);
        }

        public override void Heading(string text) => ImGui.SeparatorText(Shown(text));

        public override void Label(string text) => SaidWrapped(text);

        public override bool Row(string text, EditorIcon icon = EditorIcon.None, ulong pick = 0)
        {
            (string glyph, Vector4? color) = IconOf(icon);
            string words = Shown(text);
            float height = ImGui.GetTextLineHeight();
            bool clicked = Buttons.Selectable($"##row:{text}", false, ImGuiSelectableFlags.None, new Vector2(0f, height));
            Placed(text);

            // The picture in its color, then the words, over the row the highlight is drawn on.
            Vector2 at = ImGui.GetItemRectMin();
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            uint ink = ImGui.GetColorU32(ImGuiCol.Text);
            if (glyph.Length > 0)
            {
                draw.AddText(at, color is { } tint ? ImGui.ColorConvertFloat4ToU32(tint) : ink, glyph);
                at.X += ImGui.CalcTextSize(glyph + " ").X;
            }

            draw.AddText(at, ink, words);
            if (clicked && pick != 0)
            {
                panels._editor.Select(pick);
            }

            return clicked;
        }

        public override void Separator() => ImGui.Separator();

        /// <summary>Keeps where the item just drawn is, by the window and its label, for the tests.</summary>
        private void Placed(string label) =>
            Panels.Placed(panels._pluginWindowItems, $"{key}/{label}");
    }
}
