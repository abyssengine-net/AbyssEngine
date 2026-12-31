using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.Native;
using Abyss.DearImGui;

namespace Abyss.Editor.App;

/// <summary>
/// A file of the project in the Inspector: its address and labels, how it is imported - a model's
/// clips, events and curves, a texture, a sound - and its preview.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>
    /// The paint texture a render texture's picture is shown in, under its settings: after Player's
    /// layered icons, four for each of three platforms.
    /// </summary>
    internal const uint RenderTextureTexture = LayeredIconTextures + (4 * 3);

    /// <summary>The screen a picture sized by the screen is shown for before the Game view has a size, as the engine makes it.</summary>
    private static readonly (int Width, int Height) UnknownScreen = (1280, 720);

    /// <summary>
    /// The render texture whose picture the Inspector showed this frame, by its path, or null where
    /// none did: which picture the engine is to show in <see cref="RenderTextureTexture"/>.
    /// </summary>
    public string? RenderTextureView { get; private set; }

    /// <summary>
    /// The render texture whose picture the engine was last asked to show in <see cref="RenderTextureTexture"/>,
    /// and whether it does; null before any. As <see cref="PreviewShown"/>: painting a texture the
    /// engine has not given anything is a frame it refuses.
    /// </summary>
    public (string Path, bool Shown)? RenderTextureBound { get; set; }

    /// <summary>An animation clip picked in the Project panel, in the Inspector: how many frames, how long, how many samples a second, and whether it loops.</summary>
    private void DrawAnimationClipFile(AnimationClipFileViewModel file)
    {
        ImGui.PushTextWrapPos(0f);
        if (file.Problem is { } problem)
        {
            Said($"It cannot be read: {problem}", WarningColor);
            ImGui.PopTextWrapPos();
            return;
        }

        ImGui.PopTextWrapPos();
        Named("Frames", "How many images or slices it shows, one after another", text: true);
        ImGui.TextUnformatted(file.Frames);
        Placed(_inspectorPlaces, "clip-frames");
        Named("Length", "How long it plays, in seconds: to its last frame and a sample past it", text: true);
        ImGui.TextUnformatted(file.Length);
        Placed(_inspectorPlaces, "clip-length");
        // Its Samples and Loop edited here as in the Animation window, where it can be written.
        bool editable = file.Editable;
        float wide = Named("Samples", "How many samples a second it has, which its frames are placed by", text: !editable);
        if (editable && file.Document is { } document)
        {
            float samples = document.Samples;
            ImGui.SetNextItemWidth(MathF.Min(wide, MathF.Round(ImGui.GetFontSize() * 5f)));
            ImGui.InputFloat("##clip-samples", ref samples, 0f, 0f, "%.0f");
            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                file.SetSamples(samples);
            }
        }
        else
        {
            ImGui.TextUnformatted(file.Samples);
        }

        Placed(_inspectorPlaces, "clip-samples");
        Named("Loop", "Whether it plays round and round when nothing says otherwise", text: !editable);
        if (editable)
        {
            bool loops = file.Loops;
            if (ImGui.Checkbox("##clip-loop", ref loops))
            {
                file.SetLoop(loops);
            }
        }
        else
        {
            ImGui.TextUnformatted(file.Loops ? "Yes" : "No");
        }

        Placed(_inspectorPlaces, "clip-loop");
    }

    /// <summary>
    /// A render texture picked in the Project panel, in the Inspector: its name, then its size, in pixels
    /// or by the screen, whether it holds HDR colors and has mipmaps, and how it is sampled, scrolling
    /// over its picture as its cameras draw it. It saves as it is edited: no Apply.
    /// </summary>
    private void DrawRenderTextureFile(RenderTextureFileViewModel file)
    {
        ImGui.TextUnformatted(Icons.MonitorPlay);
        ImGui.SameLine();
        ImGui.TextUnformatted(file.ShownName);
        ImGui.SameLine();
        Said(file.Kind);

        if (file.Problem is { } problem)
        {
            ImGui.PushTextWrapPos(0f);
            Said($"It cannot be read: {problem}", WarningColor);
            ImGui.PopTextWrapPos();
            return;
        }

        if (file.Texture is not { } texture)
        {
            return;
        }

        BeginSettings(applied: false, previewed: true);
        ImGui.BeginDisabled(!file.Editable);
        float wide = Named("Size", "Fixed: so many pixels. Screen: a share of the screen, made again as it changes size");
        ImGui.SetNextItemWidth(wide);
        if (ImGui.BeginCombo("##rt-size", texture.Size.ToString()))
        {
            foreach (RenderTextureSize size in Enum.GetValues<RenderTextureSize>())
            {
                if (Buttons.Selectable(size.ToString(), size == texture.Size) && size != texture.Size)
                {
                    Later(() => file.SetSize(size));
                }
            }

            ImGui.EndCombo();
        }

        Placed(_inspectorPlaces, "rt-size");
        if (texture.Size == RenderTextureSize.Fixed)
        {
            wide = Named("Width", "How many pixels across");
            int width = texture.Width;
            ImGui.SetNextItemWidth(wide);
            ImGui.InputInt("##rt-width", ref width, 0, 0);
            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                file.SetWidth(Math.Clamp(width, 1, RenderTextureFile.Largest));
            }

            Placed(_inspectorPlaces, "rt-width");
            wide = Named("Height", "How many pixels down");
            int height = texture.Height;
            ImGui.SetNextItemWidth(wide);
            ImGui.InputInt("##rt-height", ref height, 0, 0);
            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                file.SetHeight(Math.Clamp(height, 1, RenderTextureFile.Largest));
            }

            Placed(_inspectorPlaces, "rt-height");
        }
        else
        {
            wide = Named("Scale", "What share of the screen it is: 1 the whole of it, 0.5 half across and half down");
            float scale = texture.Scale;
            ImGui.SetNextItemWidth(wide);
            Drags.Float("##rt-scale", ref scale, 0.01f, RenderTextureFileViewModel.LeastScale, RenderTextureFileViewModel.MostScale, "%.3g");
            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                file.SetScale(Math.Clamp(scale, RenderTextureFileViewModel.LeastScale, RenderTextureFileViewModel.MostScale));
            }

            Placed(_inspectorPlaces, "rt-scale");
        }

        Named("HDR", "Holds colors brighter than white, 16 bits a channel, for a material that glows by them");
        bool hdr = texture.Hdr;
        if (ImGui.Checkbox("##rt-hdr", ref hdr))
        {
            Later(() => file.SetHdr(hdr));
        }

        Placed(_inspectorPlaces, "rt-hdr");
        Named("Mipmaps", "Made again from each picture its cameras draw, so it is smooth where it is shown small or far away; 16 bits a channel");
        bool mipmaps = texture.Mipmaps;
        if (ImGui.Checkbox("##rt-mipmaps", ref mipmaps))
        {
            Later(() => file.SetMipmaps(mipmaps));
        }

        Placed(_inspectorPlaces, "rt-mipmaps");
        wide = Named("Filter", "Linear blends its pixels where it is drawn larger or smaller; Nearest keeps each square, for pixel art");
        ImGui.SetNextItemWidth(wide);
        if (ImGui.BeginCombo("##rt-filter", texture.Filter.ToString()))
        {
            foreach (RenderTextureFilter filter in Enum.GetValues<RenderTextureFilter>())
            {
                if (Buttons.Selectable(filter.ToString(), filter == texture.Filter) && filter != texture.Filter)
                {
                    Later(() => file.SetFilter(filter));
                }
            }

            ImGui.EndCombo();
        }

        Placed(_inspectorPlaces, "rt-filter");
        ImGui.EndDisabled();
        ImGui.EndChild();
        DrawRenderTexturePreview(file, texture);
    }

    /// <summary>
    /// A render texture's picture, at its inspector's foot, as its cameras draw it: how many pixels it
    /// is made with on its row, and the picture fitted into the rest, once the engine shows it in the
    /// texture the inspector paints - painting one it was never given is a frame it refuses.
    /// </summary>
    private void DrawRenderTexturePreview(RenderTextureFileViewModel file, RenderTextureFile texture)
    {
        ImGui.PushID("render-texture-preview");
        if (!PreviewRow())
        {
            ImGui.PopID();
            return;
        }

        (int across, int down) = GamePixels is { } screen
            ? texture.SizeOn((int)screen.Width, (int)screen.Height)
            : texture.SizeOn(UnknownScreen.Width, UnknownScreen.Height);
        ImGui.SameLine();
        Said(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{across} x {down}"));
        Placed(_inspectorPlaces, "rt-pixels");
        RenderTextureView = file.Path;
        if (RenderTextureBound == (file.Path, true))
        {
            ImGui.Image((IntPtr)RenderTextureTexture, FittedPicture(across, down, 0f));
            Placed(_inspectorPlaces, "rt-preview");
        }

        ImGui.PopID();
    }

    /// <summary>
    /// Several files and folders picked in the Project panel: a button for each kind of them, reading
    /// how many and of what, which picks those alone.
    /// </summary>
    /// <remarks>
    /// The inspector cannot show several kinds together, so it says "Narrow the selection:" above a
    /// button for each kind. Each is a row, as the Project panel's list draws one: the icon of the
    /// first of them, and how many. What it picks is picked once the rows are drawn, since it
    /// changes what the inspector shows.
    /// </remarks>
    private void DrawPickedItems(PickedItemsViewModel several)
    {
        _kindPlaces.Clear();
        Said("Narrow the selection:");

        PickedKind? narrowed = null;
        uint text = ImGui.GetColorU32(ImGuiCol.Text);

        foreach (PickedKind kind in several.Kinds)
        {
            ImGui.PushID(kind.Label);
            float left = ImGui.GetCursorPosX();

            if (Buttons.Selectable("##kind", false, ImGuiSelectableFlags.AllowOverlap))
            {
                narrowed = kind;
            }

            Placed(_kindPlaces, kind.Label);
            Tooltips.ForItem(kind.Items.Count == 1 ? "Pick it alone" : "Pick them alone");

            ImGui.SameLine(left);
            ImGui.PushStyleColor(ImGuiCol.Text, IconColorOf(kind.Items[0], text));
            ImGui.TextUnformatted(IconOf(kind.Items[0]));
            ImGui.PopStyleColor();
            ImGui.SameLine();
            ImGui.TextUnformatted(kind.Label);
            ImGui.PopID();
        }

        if (narrowed is not null)
        {
            several.Narrow(narrowed);
        }
    }

    /// <summary>A label's chip: a dark blue of the accent's.</summary>
    private static readonly Vector4 LabelChip = new(0x23 / 255f, 0x34 / 255f, 0x4d / 255f, 1f);

    /// <summary>A label's chip under the pointer.</summary>
    private static readonly Vector4 LabelChipHovered = new(0x2c / 255f, 0x44 / 255f, 0x66 / 255f, 1f);

    /// <summary>A label's words, a light blue of the accent's.</summary>
    private static readonly Vector4 LabelText = new(0xcf / 255f, 0xe3 / 255f, 1f, 1f);

    /// <summary>The address being typed and whose, so another file picked starts from its own; null while none is.</summary>
    private readonly Draft<string, string> _addressDraft = new();

    /// <summary>The label being typed into the label list's field.</summary>
    private string _newLabel = string.Empty;

    /// <summary>
    /// The row under a file's header: the Addressable tick, the address a game loads it by - its path
    /// when ticked, typed over or made its name by Simplify - and, ticked, its labels, each a chip with
    /// a cross that takes it away, and + Label listing the project's to tick, with a field for a new one;
    /// and the key the game's code loads it by, to copy.
    /// </summary>
    /// <remarks>
    /// Each change is written to the file's sidecar at once; there is nothing to import again. What is
    /// wrong is said under it in amber: an address that could not be kept, or one another file has.
    /// </remarks>
    private void DrawAddress(AddressViewModel address)
    {
        ImGui.PushID("address");
        ImGuiStylePtr style = ImGui.GetStyle();

        // A file inside an addressable folder is ticked through it, and changed there: grayed here.
        string? through = address.Through;
        ImGui.BeginDisabled(through is not null);

        bool ticked = address.Addressable;
        if (ImGui.Checkbox("Addressable", ref ticked))
        {
            address.Addressable = ticked;
        }

        Placed(_inspectorPlaces, "addressable");
        Tooltips.ForItem(address.IsFolder
            ? "Whether a game can load every file inside it by the folder's address and the file's path in it"
            : "Whether a game can load it by its address, in the editor and in a built game");

        ImGui.SameLine();
        const string simplify = "Simplify";
        float button = ImGui.CalcTextSize(simplify).X + (style.FramePadding.X * 2f);
        ImGui.SetNextItemWidth(MathF.Max(40f, ImGui.GetContentRegionAvail().X - button - style.ItemSpacing.X));
        ImGui.BeginDisabled(!ticked);

        // Typed into a draft of its own, kept when the box is let go of, so every letter is not a write.
        string text = _addressDraft.Shown(address.Path, address.Address);
        if (ImGui.InputText("##address", ref text, NameLimit))
        {
            _addressDraft.Type(address.Path, text);
        }
        else if (ImGui.IsItemActivated())
        {
            _addressDraft.Type(address.Path, address.Address);
        }

        Placed(_inspectorPlaces, "address");
        Tooltips.ForItem("What a game loads it by: its path, or any name without #");

        if (_addressDraft.Finished(address.Path, out string? typed))
        {
            address.Rename(typed);
        }

        ImGui.SameLine();
        ImGui.BeginDisabled(!address.CanSimplify);
        if (Buttons.Text(simplify))
        {
            address.Simplify();
        }

        ImGui.EndDisabled();
        Placed(_inspectorPlaces, "simplify");
        Tooltips.ForItem($"Make the address its name: {address.Simplified}");
        ImGui.EndDisabled();
        ImGui.EndDisabled();

        if (ticked && through is null)
        {
            float width = Named("Labels", address.IsFolder ? "What a game finds every file inside it by with other files" : "What a game finds it by with other files");
            DrawLabels(address, width);
            DrawGroup(address);
        }

        if (address.Key is { } key)
        {
            // A box that cannot be typed into, so the key is picked and copied as any text is.
            float width = Named("Key", "What the game's code loads it by, written by its build: a key that names nothing does not compile");
            ImGui.SetNextItemWidth(width);
            ImGui.InputText("##key", ref key, NameLimit, ImGuiInputTextFlags.ReadOnly);
            Placed(_inspectorPlaces, "key");
        }

        ImGui.PushTextWrapPos(0f);
        if (through is not null)
        {
            IReadOnlyList<string> labels = address.Labels;
            Dim($"Through its folder, {through}/: {(labels.Count == 0 ? "no labels" : $"labels {string.Join(", ", labels)}")}, group {address.Group}. Untick the folder, or move the file out, to address it on its own.");
        }
        else if (address.Problem is { } why)
        {
            Said(why, WarningColor);
        }
        else if (address.Refused is { } refused)
        {
            Said(refused, WarningColor);
        }

        ImGui.PopTextWrapPos();
        ImGui.PopID();
    }

    /// <summary>The Group row: which pack it is built into, from the project's groups, the default group's the main pack.</summary>
    private void DrawGroup(AddressViewModel address)
    {
        float width = Named("Group", "The pack it is built into: the default group's is the main pack, with the scenes");
        ImGui.SetNextItemWidth(width);
        string held = address.Group;
        if (ImGui.BeginCombo("##group", held))
        {
            foreach (string group in address.Groups)
            {
                if (Buttons.Selectable(group, group == held))
                {
                    address.Group = group;
                }

                Placed(_inspectorPlaces, $"group:{group}");
            }

            ImGui.EndCombo();
        }

        Placed(_inspectorPlaces, "group");
    }

    /// <summary>
    /// A folder the inspector shows, under its Addressable row: how many files are inside it, and each
    /// by its path inside - and its address, where ticking the folder made it addressable.
    /// </summary>
    private static void DrawFolder(FolderInspectionViewModel folder)
    {
        const int Shown = 200;
        IReadOnlyList<string> files = folder.Files;
        Dim(files.Count == 1 ? "1 file inside" : $"{files.Count:N0} files inside");

        var addresses = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string path, AssetAddress address) in folder.Address?.Inside ?? [])
        {
            addresses[path] = address.Address;
        }

        foreach (string file in files.Take(Shown))
        {
            string inside = file[(folder.AssetPath.Length + 1)..];
            if (addresses.TryGetValue(file, out string? address))
            {
                ImGui.TextUnformatted(address);
                Tooltips.ForItem(file);
            }
            else
            {
                ImGui.TextUnformatted(inside);
            }
        }

        if (files.Count > Shown)
        {
            Dim($"and {files.Count - Shown:N0} more");
        }
    }

    /// <summary>
    /// A file's labels as chips, wrapped to <paramref name="width"/>, each taken away by its cross; and
    /// + Label, which lists every label the project's files have, ticked where this file has it, with a
    /// field under them for a new one.
    /// </summary>
    private void DrawLabels(AddressViewModel address, float width)
    {
        ImGuiStylePtr style = ImGui.GetStyle();
        float left = ImGui.GetCursorPosX();
        float right = left + width;
        float gap = style.ItemInnerSpacing.X;
        string? removed = null;
        bool first = true;

        void Place(float wide)
        {
            if (first)
            {
                first = false;
                return;
            }

            ImGui.SameLine(0f, gap);
            if (ImGui.GetCursorPosX() + wide > right)
            {
                ImGui.NewLine();
                ImGui.SetCursorPosX(left);
            }
        }

        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, ImGui.GetFrameHeight() * 0.5f);
        ImGui.PushStyleColor(ImGuiCol.Button, LabelChip);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, LabelChipHovered);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, LabelChipHovered);
        ImGui.PushStyleColor(ImGuiCol.Text, LabelText);

        foreach (string label in address.Labels)
        {
            string chip = $"{label}  {Icons.X}";
            Place(ImGui.CalcTextSize(chip).X + (style.FramePadding.X * 2f));
            if (Buttons.Text($"{chip}##label-{label}"))
            {
                removed = label;
            }

            Placed(_inspectorPlaces, $"label:{label}");
            Tooltips.ForItem($"Take {label} away");
        }

        ImGui.PopStyleColor(4);

        string add = $"{Icons.Plus} Label";
        Place(ImGui.CalcTextSize(add).X + (style.FramePadding.X * 2f));
        if (Buttons.Text(add))
        {
            _newLabel = string.Empty;
            ImGui.OpenPopup("##labels");
        }

        ImGui.PopStyleVar();
        Placed(_inspectorPlaces, "add-label");
        Tooltips.ForItem("Give it a label: one the project has, or a new one");

        if (ImGui.BeginPopup("##labels"))
        {
            foreach (string label in address.AllLabels)
            {
                bool has = address.Labels.Contains(label, StringComparer.Ordinal);
                if (ImGui.Checkbox(label, ref has))
                {
                    address.Toggle(label);
                }

                Placed(_inspectorPlaces, $"labels:{label}");
            }

            if (address.AllLabels.Count == 0)
            {
                Said("The project has no labels yet");
            }

            ImGui.Separator();
            if (ImGui.IsWindowAppearing())
            {
                ImGui.SetKeyboardFocusHere();
            }

            ImGui.SetNextItemWidth(ImGui.GetFontSize() * 12f);
            if (ImGui.InputTextWithHint("##new", "New label, Enter to add", ref _newLabel, NameLimit, ImGuiInputTextFlags.EnterReturnsTrue))
            {
                address.AddLabel(_newLabel);
                _newLabel = string.Empty;
                ImGui.SetKeyboardFocusHere(-1);
            }

            Placed(_inspectorPlaces, "new-label");
            ImGui.EndPopup();
        }

        if (removed is not null)
        {
            address.Toggle(removed);
        }
    }

    private void DrawImport(ImportViewModel import)
    {
        if (import.IsImage)
        {
            DrawTextureImport(import);
            return;
        }

        if (import.IsModel)
        {
            DrawModelImport(import);
            return;
        }

        if (!ImGui.CollapsingHeader($"{import.Kind} — {import.ShownName}###{import.Name}", ImGuiTreeNodeFlags.DefaultOpen))
        {
            return;
        }

        ImGui.PushID("import");

        if (import.Identity.Length > 0)
        {
            Said(import.Identity);
        }

        if (!import.Importable)
        {
            Said(import.WhyNot);
            ImGui.PopID();
            return;
        }

        DrawApply(import);
        ImGui.PopID();
    }

    /// <summary>The tabs a model's import settings are split into.</summary>
    internal enum ModelTab
    {
        /// <summary>Scene, Geometry and Baking, and the meshes the import made.</summary>
        Model,

        /// <summary>The skeleton and the clips.</summary>
        Animation,

        /// <summary>The model's materials, and the material files in their place.</summary>
        Materials,
    }

    /// <summary>Each tab of a model's import settings, with its icon.</summary>
    private static readonly (ModelTab Tab, string Icon, string Name)[] ModelTabs =
    [
        (ModelTab.Model, Icons.Cube, "Model"),
        (ModelTab.Animation, Icons.PersonSimpleRun, "Animation"),
        (ModelTab.Materials, Icons.Sphere, "Materials"),
    ];

    /// <summary>Which tab of a model's import settings is shown. Kept from model to model.</summary>
    private ModelTab _modelTab;

    /// <summary>Which tab of a model's import settings is shown; a test picks one with it.</summary>
    internal ModelTab ShownModelTab
    {
        get => _modelTab;
        set => _modelTab = (_modelTabPicked = value).Value;
    }

    /// <summary>Which view drew the tabs last, one model's or several's, each its own tab bar to Dear ImGui.</summary>
    private string? _modelTabsIn;

    /// <summary>
    /// The tabs of a model's import settings, as the texture's platforms are drawn: the one clicked is
    /// <see cref="_modelTab"/>, which the tabs of one model and of several models both show.
    /// </summary>
    private unsafe void DrawModelTabs(string view)
    {
        if (_modelTabsIn != view)
        {
            _modelTabsIn = view;
            _modelTabPicked = _modelTab;
        }

        if (!ImGui.BeginTabBar("##model-tabs"))
        {
            return;
        }

        foreach ((ModelTab tab, string icon, string name) in ModelTabs)
        {
            bool shown;
            ImGuiTabItemFlags flags = _modelTabPicked == tab ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
            fixed (byte* bytes = System.Text.Encoding.UTF8.GetBytes($"{icon} {name}###{name}\0"))
            {
                shown = ImGuiNative.igBeginTabItem(bytes, null, flags) != 0;
            }

            Placed(_inspectorPlaces, $"model-tab:{name}");
            if (shown)
            {
                _modelTab = tab;
                ImGui.EndTabItem();
            }
        }

        _modelTabPicked = null;
        ImGui.EndTabBar();
    }

    /// <summary>A tab to show the next time the tabs are drawn, as the one kept from another model is: Dear ImGui keeps its own otherwise.</summary>
    private ModelTab? _modelTabPicked = ModelTab.Model;

    /// <summary>
    /// Apply and Revert under a file's settings, where they stay whatever is scrolled; its row is
    /// <c>apply-row</c> to a test, and Apply <c>apply</c>.
    /// </summary>
    private void DrawPinnedApply(IImportSettings import)
    {
        Vector2 at = ImGui.GetCursorScreenPos();
        float height = ImGui.GetFrameHeight();
        _inspectorPlaces["apply-row"] = (at, at + new Vector2(ImGui.GetContentRegionAvail().X, height));
        float apply = ImGui.CalcTextSize("Apply").X + (ImGui.GetStyle().FramePadding.X * 2f);
        _inspectorPlaces["apply"] = (at, at + new Vector2(apply, height));
        DrawApply(import);
    }

    /// <summary>How tall Apply and Revert are, pinned under a file's settings: one row, whatever their note says beside them.</summary>
    private static float ApplyHeight() =>
        ImGui.GetFrameHeightWithSpacing() + ImGui.GetStyle().ItemSpacing.Y;

    /// <summary>
    /// A model's import: its name, then its settings in three tabs - Model (Scene, Geometry, Baking
    /// and the meshes the import made), Animation and Materials - scrolling between the tabs and Apply
    /// and Revert, which stay in sight under them, over the model's picture.
    /// </summary>
    /// <remarks>
    /// Normals are smoothed by an angle. While it imports, a line says a model is drawn from its import
    /// once there is one, as the badge on its tile says it is importing. A part of the model picked in
    /// the Project panel is shown first, whatever the tab.
    /// </remarks>
    private void DrawModelImport(ImportViewModel import)
    {
        import.Poll();
        ImGui.PushID("model-import");

        ImGui.TextUnformatted(Icons.Cube);
        ImGui.SameLine();
        ImGui.TextUnformatted(import.ShownName);
        ImGui.SameLine();
        Said(import.Kind);

        if (import.Importing)
        {
            Vector2 at = ImGui.GetCursorScreenPos();
            float size = ImGui.GetTextLineHeight();
            Turning(ImGui.GetWindowDrawList(), at + new Vector2(size / 2f, size / 2f), size * 0.38f);
            ImGui.Dummy(new Vector2(size, size));
            ImGui.SameLine();
            Said("Importing — a model is drawn from its import, once there is one", WarningColor);
        }
        else if (import.Problem is { } problem)
        {
            Wrapped($"Could not be imported: {problem}", WarningColor);
        }

        DrawModelTabs("one");
        BeginSettings(applied: true, previewed: true);

        if (import.Focused is { } focused)
        {
            DrawModelPart(import, focused.Kind, focused.Key);
        }

        switch (_modelTab)
        {
            case ModelTab.Animation:
                DrawClips(import);
                break;
            case ModelTab.Materials:
                DrawModelMaterials(import);
                break;
            default:
                DrawModelSettings(import);
                DrawMadeMeshes(import);
                break;
        }

        ImGui.EndChild();
        DrawPinnedApply(import);
        ImGui.PopID();
    }

    /// <summary>What a model's import made: a row for each mesh, and the textures it carries.</summary>
    private void DrawMadeMeshes(ImportViewModel import)
    {
        if (ImGui.CollapsingHeader("Meshes", ImGuiTreeNodeFlags.DefaultOpen))
        {
            if (import.Meshes.Count == 0)
            {
                Said(import.Importing ? "Listed once it is imported." : "Not imported yet.");
            }

            foreach (ImportedMesh mesh in import.Meshes)
            {
                ImGui.PushID(mesh.Label);
                DrawImportedMesh(import, mesh, "mesh");
                ImGui.PopID();
            }

            if (import.ModelImported is { Made: { } made } && made.Textures + made.TexturesRefused > 0)
            {
                ImGui.Spacing();
                Said(made.TexturesRefused == 0
                    ? $"{made.Textures} {(made.Textures == 1 ? "texture" : "textures")} it carries, imported beside its meshes"
                    : $"{made.Textures} of the {made.Textures + made.TexturesRefused} textures it carries imported; the Logs say why the rest are not");
            }
        }
    }

    /// <summary>
    /// Several models' import settings, edited at once: how many and which, then in the tabs one
    /// model has the settings it has - Model's Scene, Geometry and Baking; Animation's Import
    /// Animation, the Skeleton and a Loop for every clip; Materials' Extract Materials for each - a
    /// dash where they differ, and Apply and Revert for all of them under them, in sight; see
    /// <see cref="ModelImportsViewModel"/>.
    /// </summary>
    private void DrawModelImports(ModelImportsViewModel several)
    {
        several.Poll();
        ImGui.PushID("model-imports");

        ImGui.TextUnformatted(Icons.Cube);
        ImGui.SameLine();
        ImGui.TextUnformatted($"{several.Count} models");
        ImGui.SameLine();
        Said("model importers");
        Wrapped(several.NamesShown());

        if (several.Importing)
        {
            Vector2 at = ImGui.GetCursorScreenPos();
            float size = ImGui.GetTextLineHeight();
            Turning(ImGui.GetWindowDrawList(), at + new Vector2(size / 2f, size / 2f), size * 0.38f);
            ImGui.Dummy(new Vector2(size, size));
            ImGui.SameLine();
            Said("Importing — each is drawn from its last import until it is done", WarningColor);
        }

        DrawModelTabs("several");
        BeginSettings(applied: true, previewed: false);
        switch (_modelTab)
        {
            case ModelTab.Animation:
                DrawSeveralClips(several);
                break;
            case ModelTab.Materials:
                DrawSeveralMaterials(several);
                break;
            default:
                DrawModelSettings(several);
                break;
        }

        ImGui.EndChild();
        DrawPinnedApply(several);
        ImGui.PopID();
    }

    /// <summary>Several models' Animation tab: Import Animation, the Skeleton, and a Loop for every clip.</summary>
    private void DrawSeveralClips(ModelImportsViewModel several)
    {
        bool imported = several.ImportAnimation;
        if (Switch("Import Animation", ref imported, "Reads each model's clips beside its meshes; off, only its skin is, which another file's clips can move", mixed: several.Differs(ModelSetting.ImportAnimation)))
        {
            several.ImportAnimation = imported;
        }

        Placed(_inspectorPlaces, "import-animation");
        DrawSkeletonSlot(several);

        if (several.HasClips)
        {
            bool loops = several.ClipsLoop;
            if (Switch("Loop", ref loops, $"Every clip of each, {several.ClipCount} in all: looped, or played once", mixed: several.ClipsLoopDiffer))
            {
                several.ClipsLoop = loops;
            }

            Placed(_inspectorPlaces, "loop-all");
        }
    }

    /// <summary>Several models' Materials tab: Extract Materials for each.</summary>
    private void DrawSeveralMaterials(ModelImportsViewModel several)
    {
        ImGui.BeginDisabled(!several.Extract.CanExecute());
        if (Buttons.Text("Extract Materials"))
        {
            several.Extract.Execute();
        }

        ImGui.EndDisabled();
        Placed(_inspectorPlaces, "extract-all");
        Tooltips.ForItem("Writes each model's materials as material files in a folder of its own beside it, the images it carries beside them, and gives each to its material");
    }

    /// <summary>
    /// A model's Scene, Geometry and Baking settings, one model's or several models' together, a dash
    /// where those differ.
    /// </summary>
    private void DrawModelSettings(IModelImportSettings import)
    {
        if (ImGui.CollapsingHeader("Scene", ImGuiTreeNodeFlags.DefaultOpen))
        {
            double scale = import.ScaleFactor;
            ImGui.SetNextItemWidth(Named("Scale Factor", "How many times larger the model is than its file says; greater than zero"));
            if (Drag("##scale", ref scale, import.Differs(ModelSetting.ScaleFactor)) && scale > 0)
            {
                import.ScaleFactor = (float)scale;
            }

            Placed(_inspectorPlaces, "scale-factor");

            bool axes = import.ConvertAxes;
            if (Switch("Bake Axis Conversion", ref axes, "Turns the model from its file's +Z forward to the engine's -Z forward as it is imported", mixed: import.Differs(ModelSetting.ConvertAxes)))
            {
                import.ConvertAxes = axes;
            }

            Placed(_inspectorPlaces, "convert-axes");

            bool hierarchy = import.PreserveHierarchy;
            if (Switch("Preserve Hierarchy", ref hierarchy, "Gives the model's prefab a root of its own, named after the file, even where the file has one node at its top", mixed: import.Differs(ModelSetting.PreserveHierarchy)))
            {
                import.PreserveHierarchy = hierarchy;
            }

            Placed(_inspectorPlaces, "preserve-hierarchy");

            bool casts = import.CastShadows;
            if (Switch("Cast Shadows", ref casts, "Whether the model's meshes cast shadows from the lights that cast them; an instance's mesh can still say otherwise in its Inspector", mixed: import.Differs(ModelSetting.CastShadows)))
            {
                import.CastShadows = casts;
            }

            Placed(_inspectorPlaces, "cast-shadows");

            bool receives = import.ReceiveShadows;
            if (Switch("Receive Shadows", ref receives, "Whether shadows fall on the model's meshes; an instance's mesh can still say otherwise in its Inspector", mixed: import.Differs(ModelSetting.ReceiveShadows)))
            {
                import.ReceiveShadows = receives;
            }

            Placed(_inspectorPlaces, "receive-shadows");

            bool cameras = import.ImportCameras;
            if (Switch("Import Cameras", ref cameras, "The cameras the file has, each on its node and switched off until something switches it on; off, such a node is an empty entity", mixed: import.Differs(ModelSetting.ImportCameras)))
            {
                import.ImportCameras = cameras;
            }

            Placed(_inspectorPlaces, "import-cameras");
        }

        if (ImGui.CollapsingHeader("Geometry", ImGuiTreeNodeFlags.DefaultOpen))
        {
            Choose("Index Format", ImportViewModel.IndexFormatOptions, import.IndexFormat, chosen => import.IndexFormat = chosen, IndexFormatName, import.Differs(ModelSetting.IndexFormat));
            Choose("Normals", ImportViewModel.NormalsOptions, import.Normals, chosen => import.Normals = chosen, mixed: import.Differs(ModelSetting.Normals));
            Placed(_inspectorPlaces, "normals");

            // Only what calculated normals are made with, so grayed otherwise.
            ImGui.BeginDisabled(!import.SmoothingApplies);
            int angle = import.SmoothingAngle;
            ImGui.SetNextItemWidth(Named("Smoothing Angle", "Faces meeting flatter than this are smoothed together; across a sharper edge, each keeps its own"));
            if (ImGui.SliderInt("##smoothing", ref angle, 0, 180, import.Differs(ModelSetting.SmoothingAngle) ? Mixed : "%d°"))
            {
                import.SmoothingAngle = angle;
            }

            Placed(_inspectorPlaces, "smoothing-angle");
            ImGui.EndDisabled();

            ImGui.BeginDisabled(!import.TangentsApply);
            Choose("Tangents", ImportViewModel.TangentsOptions, import.Tangents, chosen => import.Tangents = chosen, TangentsName, import.Differs(ModelSetting.Tangents));
            ImGui.EndDisabled();

            bool shapes = import.ImportBlendShapes;
            if (Switch("Import Blend Shapes", ref shapes, "The meshes' blend shapes — glTF's morph targets, Blender's shape keys — each a weight an instance is set to; off, they are left out, and the memory they take with them", mixed: import.Differs(ModelSetting.ImportBlendShapes)))
            {
                import.ImportBlendShapes = shapes;
            }

            Placed(_inspectorPlaces, "import-blend-shapes");

            ImGui.BeginDisabled(!import.BlendShapeNormalsApply);
            Choose("Blend Shape Normals", ImportViewModel.BlendShapeNormalsOptions, import.BlendShapeNormals, chosen => import.BlendShapeNormals = chosen, mixed: import.Differs(ModelSetting.BlendShapeNormals));
            Placed(_inspectorPlaces, "blend-shape-normals");
            ImGui.EndDisabled();
        }

        // A tick for each package that bakes something of a model's meshes as it is imported.
        if (import.Bakers.Count > 0 && ImGui.CollapsingHeader("Baking", ImGuiTreeNodeFlags.DefaultOpen))
        {
            foreach (BakerInfo baker in import.Bakers)
            {
                bool baked = import.IsBaked(baker.Name);
                if (Switch(baker.Title, ref baked, $"Works out what {baker.Title} makes of each of the model's meshes as it is imported, kept beside the import and packed with the model, so a game reads it rather than working it out as it starts", mixed: import.BakedDiffers(baker.Name)))
                {
                    import.SetBaked(baker.Name, baked);
                }
            }

            if (import.Baking)
            {
                Said("Baking");
            }
        }
    }

    /// <summary>
    /// The Skeleton slot of a model's clips, one model's or several models' (a dash where those differ):
    /// the model they are for, a model dropped on it or picked, its own where none is.
    /// </summary>
    private void DrawSkeletonSlot(IModelImportSettings import)
    {
        float width = Named("Skeleton", "The model these clips are for, where they were exported on their own: the picture plays them on it, and each clip's bones are listed against its. An animator plays a clip on whatever model it is on, its bones found by their names");
        bool mixed = import.Differs(ModelSetting.Skeleton);
        string? held = mixed ? null : import.Skeleton;
        string shown = mixed ? Mixed : held is null ? "Its own" : System.IO.Path.GetFileNameWithoutExtension(held);
        if (AssetSlot("skeleton", width, Icons.Bone, held is null ? null : ClipColor, shown, DraggedModel, import.SkeletonChoices, empty: "Its own", key => System.IO.Path.GetFileName(key), held: held) is { } model)
        {
            import.SetSkeleton(model.Length == 0 ? null : model);
        }
    }

    /// <summary>
    /// A mesh the model's import made: its name and label, its counts at the row's right, what it holds
    /// under them, and its key where the model is addressable; its places noted after <paramref name="place"/>.
    /// </summary>
    private void DrawImportedMesh(ImportViewModel import, ImportedMesh mesh, string place)
    {
        (string counts, string details) = ImportViewModel.Describe(mesh);
        ImGui.TextUnformatted(mesh.Name.Length > 0 ? mesh.Name : "Unnamed");
        ImGui.SameLine();
        Said(mesh.Label);

        // The counts at the row's right edge, or under its name where there is no room.
        float wide = ImGui.CalcTextSize(counts).X;
        ImGui.SameLine();
        float room = ImGui.GetContentRegionAvail().X;
        if (room >= wide + ImGui.GetStyle().ItemSpacing.X)
        {
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + room - wide);
        }
        else
        {
            ImGui.NewLine();
        }

        ImGui.TextUnformatted(counts);
        Placed(_inspectorPlaces, $"{place}:{mesh.Label}");

        Wrapped(details);

        // Its key, where the model is addressable, picked and copied as the model's own is.
        if (import.KeyOf(mesh) is { } key)
        {
            ImGui.SetNextItemWidth(-1f);
            ImGui.InputText("##key", ref key, NameLimit, ImGuiInputTextFlags.ReadOnly);
            Placed(_inspectorPlaces, $"{place}-key:{mesh.Label}");
        }
    }

    /// <summary>
    /// The part of a model picked in the Project panel, unfolded beside it, first in its Inspector: a
    /// mesh as its import made it; a material, what draws it and what the model's file says it is; or
    /// the skeleton, its tree of bones and of what draws a mesh.
    /// </summary>
    private void DrawModelPart(ImportViewModel import, ModelPartKind kind, string key)
    {
        ImGui.PushID("part");
        switch (kind)
        {
            case ModelPartKind.Mesh:
                ImportedMesh? mesh = import.MeshOf(key);
                if (ImGui.CollapsingHeader($"Mesh — {(mesh is { Name.Length: > 0 } ? mesh.Name : key)}###part", ImGuiTreeNodeFlags.DefaultOpen))
                {
                    if (mesh is null)
                    {
                        Said(import.Importing ? "Shown once it is imported." : "Not imported yet.");
                    }
                    else
                    {
                        DrawImportedMesh(import, mesh, "part-mesh");
                    }
                }

                break;

            case ModelPartKind.Material:
                ModelMaterialFacts? facts = import.FactsOf(key);
                if (ImGui.CollapsingHeader($"Material — {facts?.Name ?? key}###part", ImGuiTreeNodeFlags.DefaultOpen))
                {
                    if (facts is null)
                    {
                        Said(import.Importing ? "Shown once it is imported." : "Not imported yet.");
                        break;
                    }

                    if (import.MaterialSlots.FirstOrDefault(slot => slot.Name == facts.Name) is { } slot)
                    {
                        DrawModelMaterialSlot(import, slot);
                    }

                    ImGui.SeparatorText("As the model has it");
                    Named("Color", "Its color, as the model's file has it");
                    ImGui.ColorButton("##color", facts.Color, ImGuiColorEditFlags.NoTooltip | ImGuiColorEditFlags.AlphaPreviewHalf | ImGuiColorEditFlags.NoDragDrop, new Vector2(ImGui.GetFrameHeight() * 2f, ImGui.GetFrameHeight()));
                    Placed(_inspectorPlaces, "part-color");
                    Fact("Metallic", "0 for a dielectric, 1 for a metal", facts.Metallic.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
                    Fact("Roughness", "0 for a mirror, 1 for chalk", facts.Roughness.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
                    Fact("Transparency", "How it is drawn over what is behind it", facts.Transparency.ToString());
                    Fact("Double Sided", "Whether both faces of each triangle are drawn", facts.DoubleSided ? "Yes" : "No");
                    Fact("Unlit", "Whether it ignores lighting", facts.Unlit ? "Yes" : "No");
                    Fact("Vertex Colors", "Whether its meshes' vertex colors tint it", facts.VertexColors ? "Yes" : "No");
                    foreach ((string slotName, string image) in facts.Images)
                    {
                        Fact(slotName, "An image it is drawn with", image);
                    }
                }

                break;

            default:
                IReadOnlyList<(string Name, int Depth, bool Draws)> tree = import.Tree;
                int bones = tree.Count(node => !node.Draws);
                if (ImGui.CollapsingHeader($"Skeleton — {bones} {(bones == 1 ? "bone" : "bones")}###part", ImGuiTreeNodeFlags.DefaultOpen))
                {
                    if (tree.Count == 0)
                    {
                        Said(import.Importing ? "Shown once it is imported." : "Not imported yet.");
                    }

                    float indent = ImGui.GetFontSize();
                    uint bone = ImGui.GetColorU32(ClipColor);
                    uint drawn = ImGui.GetColorU32(PrefabColor);
                    for (int at = 0; at < tree.Count; at++)
                    {
                        (string name, int depth, bool draws) = tree[at];
                        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (depth * indent));
                        ImGui.PushStyleColor(ImGuiCol.Text, draws ? drawn : bone);
                        ImGui.TextUnformatted(draws ? Icons.Cube : Icons.Bone);
                        ImGui.PopStyleColor();
                        ImGui.SameLine();
                        ImGui.TextUnformatted(name);
                        Placed(_inspectorPlaces, $"part-node:{at}");
                    }
                }

                break;
        }

        ImGui.PopID();
    }

    /// <summary>A row naming a value it shows and does not edit: what a model's file says of a part of it.</summary>
    private void Fact(string label, string help, string value)
    {
        Named(label, help);
        ImGui.TextUnformatted(value);
    }

    /// <summary>A video's page: its length, its picture's size, and a row for each sound track by the number code sets it by.</summary>
    private void DrawVideoFile(VideoFileViewModel file)
    {
        ImGui.PushID("video-file");
        ImGui.TextUnformatted(Icons.FileVideo);
        ImGui.SameLine();
        ImGui.TextUnformatted(file.ShownName);
        ImGui.SameLine();
        Said(file.Kind);

        if (file.Description is not { } video)
        {
            Said(file.Problem ?? string.Empty, WarningColor);
            ImGui.PopID();
            return;
        }

        Fact("Length", "How long it plays", VideoFileViewModel.LengthOf(video.Length));
        if (video.Width > 0)
        {
            Fact("Size", "Its picture's width and height, in pixels", $"{video.Width} × {video.Height}");
        }

        for (int track = 0; track < video.Tracks.Count; track++)
        {
            VideoTrack sound = video.Tracks[track];
            string name = sound.Name.Length > 0 ? sound.Name : "Sound";
            string plays = sound.PlaysByDefault ? "plays by default" : "muted by default";
            Fact(
                $"Track {track}",
                "A sound track, by the number world.Videos sets it by",
                $"{name} ({VideoFileViewModel.DescriptionOf(sound)}), {plays}");
        }

        ImGui.PopID();
    }

    /// <summary>
    /// A model's Animation section: Import Animation, its rig, and a row for each clip its import
    /// made - its name, its length and its Loop, and under its name its keys, its curves and the path
    /// a game loads it by.
    /// </summary>
    /// <remarks>
    /// Loop is off until ticked, as most clips a model brings play once. Each clip is also unfolded
    /// under its model in the Project panel, to be dragged onto a controller's state.
    /// </remarks>
    private void DrawClips(ImportViewModel import)
    {
        bool imported = import.ImportAnimation;
        if (Switch("Import Animation", ref imported, "Reads the model's clips beside its meshes; off, only its skin is, which another file's clips can move"))
        {
            import.ImportAnimation = imported;
        }

        Placed(_inspectorPlaces, "import-animation");

        Named("Rig", "The joints its meshes bend by, which a clip moves by their names", text: true);
        Said(Icons.Bone);
        ImGui.SameLine();
        ImGui.TextUnformatted(import.Rig);
        Placed(_inspectorPlaces, "rig");

        // The model its clips are for, where they are another's: what the picture plays them on. And
        // the bone their root motion is taken from.
        if (import.Clips.Count > 0)
        {
            DrawSkeletonSlot(import);
            DrawRootBoneSlot(import);
        }

        IReadOnlyList<ClipRow> rows = import.ClipRows;
        if (rows.Count == 0)
        {
            Said(import.Importing ? "Listed once it is imported." : import.ImportAnimation ? "It has no clips." : "Its clips are not imported.");
        }
        else if (ImGui.BeginTable("##clips", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersOuter))
        {
            ImGui.TableSetupColumn("Clip", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Length", ImGuiTableColumnFlags.WidthFixed);
            ImGui.TableSetupColumn("Loop", ImGuiTableColumnFlags.WidthFixed);
            ImGui.TableHeadersRow();

            ClipRow? pickedRow = import.PickedRow;
            foreach (ClipRow row in rows)
            {
                (string length, string details) = import.DescribeRow(row);
                ImGui.PushID(row.Name);
                ImGui.TableNextRow();

                ImGui.TableNextColumn();
                Said(Icons.FilmStrip, ClipColor);
                ImGui.SameLine();
                bool picked = pickedRow?.Name == row.Name;
                if (_renamingClip == row.Name)
                {
                    DrawClipRename(import, row);
                }
                else
                {
                    bool clicked = Buttons.Selectable(row.Name, picked, ImGuiSelectableFlags.SpanAllColumns | ImGuiSelectableFlags.AllowOverlap);
                    Placed(_inspectorPlaces, $"clip:{row.Name}");

                    // A double-click names it again, as a file is renamed: on the second press, where a
                    // click is on its release, the first click having picked it.
                    bool rename = ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
                    if (clicked && !rename)
                    {
                        import.PickRow(row.Name);
                    }

                    Tooltips.ForItem(picked
                        ? "Picked: its settings and timeline are under the clips; click again for none, double-click to rename"
                        : "Pick it to see its settings and timeline; double-click to rename");
                    if (ImGui.BeginPopupContextItem("##clip-menu"))
                    {
                        if (Menus.Item("Rename", Icons.PencilSimple, OperatingSystem.IsMacOS() ? "Enter" : "F2"))
                        {
                            rename = true;
                        }

                        Placed(_inspectorPlaces, "clip-menu:rename");
                        string? kept = import.WhyNotRemoved(row.Name);
                        string removed = row.Name;
                        if (Menus.Item("Remove", Icons.Trash, enabled: kept is null))
                        {
                            Later(() => import.RemoveClip(removed));
                        }

                        Tooltips.ForItem(kept);
                        Placed(_inspectorPlaces, "clip-menu:remove");
                        ImGui.EndPopup();
                    }

                    if (rename)
                    {
                        BeginClipRename(row.Name);
                    }
                }

                Wrapped(details);

                ImGui.TableNextColumn();
                ImGui.TextUnformatted(length);

                ImGui.TableNextColumn();
                bool loops = import.Loops(row.Name);
                if (ImGui.Checkbox("##loop", ref loops))
                {
                    import.SetLoop(row.Name, loops);
                }

                Placed(_inspectorPlaces, $"loop:{row.Name}");
                Tooltips.ForItem("Loops when a game plays it and says nothing else of it; Apply imports it so");
                ImGui.PopID();
            }

            ImGui.EndTable();

            // F2 (Enter on a Mac) names the picked clip again, while nothing is being typed.
            bool renameKey = OperatingSystem.IsMacOS() ? ImGui.IsKeyPressed(ImGuiKey.Enter) : ImGui.IsKeyPressed(ImGuiKey.F2);
            if (pickedRow is { } named && _renamingClip is null && renameKey && !ImGui.GetIO().WantTextInput
                && ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows))
            {
                BeginClipRename(named.Name);
            }

            DrawAddClip(import);

            if (pickedRow is { } shown)
            {
                DrawClipCut(import, shown);
                DrawRootMotion(import, shown.Name);
                if (import.Timeline.Clip is { } timed)
                {
                    DrawTimeline(import);
                    DrawClipBones(import, timed.Name);
                }
            }
        }

        if (import.AnimationNote.Length > 0)
        {
            Wrapped(import.AnimationNote);
        }
    }

    /// <summary>The clip whose name is being typed in its row, by its name before; null for none.</summary>
    private string? _renamingClip;

    /// <summary>What has been typed as its name.</summary>
    private string _clipName = string.Empty;

    /// <summary>The name box is given the keyboard on the next frame.</summary>
    private bool _clipNameFocus;

    /// <summary>Starts naming a clip again in its row, its name typed over.</summary>
    private void BeginClipRename(string clip)
    {
        _renamingClip = clip;
        _clipName = clip;
        _clipNameFocus = true;
    }

    /// <summary>
    /// A clip's name being typed in its row: Enter keeps it where it is one the clip can have, which
    /// a click elsewhere does too, and Escape leaves the name it had. A name it cannot have is red,
    /// saying why.
    /// </summary>
    private void DrawClipRename(ImportViewModel import, ClipRow row)
    {
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
        if (_clipNameFocus)
        {
            ImGui.SetKeyboardFocusHere();
            _clipNameFocus = false;
        }

        string typed = _clipName.Trim();
        string? problem = typed == row.Name ? null : import.ClipNameProblem(typed, row.Name);
        if (problem is not null)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, ErrorColor);
        }

        bool entered = ImGui.InputText("##clip-name", ref _clipName, 128, ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll);
        if (problem is not null)
        {
            ImGui.PopStyleColor();
        }

        Placed(_inspectorPlaces, $"clip-name:{row.Name}");
        Tooltips.ForItem(problem);
        typed = _clipName.Trim();
        problem = typed == row.Name ? null : import.ClipNameProblem(typed, row.Name);
        if (Popups.Escaped(repeat: true))
        {
            _renamingClip = null;
        }
        else if (entered && problem is not null)
        {
            _clipNameFocus = true;
        }
        else if (entered || ImGui.IsItemDeactivated())
        {
            if (problem is null)
            {
                string from = row.Name;
                Later(() => import.RenameClip(from, typed));
            }

            _renamingClip = null;
        }
    }

    /// <summary>
    /// The button that cuts another clip from one of the file's takes, all of it at first, and picks
    /// it: from the only take at once, or from one picked from a list of them.
    /// </summary>
    private void DrawAddClip(ImportViewModel import)
    {
        IReadOnlyList<Abyss.Core.Scenes.ModelTake> takes = import.Takes;
        if (takes.Count == 0)
        {
            return;
        }

        if (Buttons.Text($"{Icons.Plus} Clip"))
        {
            if (takes.Count == 1)
            {
                string take = takes[0].Name;
                Later(() => PickAdded(import, import.AddClip(take)));
            }
            else
            {
                ImGui.OpenPopup("##add-clip");
            }
        }

        Placed(_inspectorPlaces, "add-clip");
        Tooltips.ForItem("Cuts another clip from one of the file's takes");
        if (ImGui.BeginPopup("##add-clip"))
        {
            foreach (Abyss.Core.Scenes.ModelTake take in takes)
            {
                if (Buttons.Selectable(take.Name))
                {
                    string from = take.Name;
                    Later(() => PickAdded(import, import.AddClip(from)));
                }

                Placed(_inspectorPlaces, $"add-clip:{take.Name}");
            }

            ImGui.EndPopup();
        }
    }

    private static void PickAdded(ImportViewModel import, string? added)
    {
        if (added is not null && import.PickedRow?.Name != added)
        {
            import.PickRow(added);
        }
    }

    /// <summary>
    /// What the picked clip is cut from: its take, and its first and last frame of it, each typed or
    /// dragged, kept within the take.
    /// </summary>
    private void DrawClipCut(ImportViewModel import, ClipRow row)
    {
        Named("Take", "The animation of the file it is cut from", text: true);
        ImGui.TextUnformatted(row.Take);
        Placed(_inspectorPlaces, "clip-take");

        var culture = System.Globalization.CultureInfo.InvariantCulture;
        float width = Named("Frames", $"Its first and last frame of its take, which has {row.TakeFrames.ToString(culture)} at {row.Rate.ToString("0.##", culture)} a second; Apply imports it so");
        float gap = ImGui.GetStyle().ItemInnerSpacing.X;
        float half = MathF.Max(1f, (width - ImGui.CalcTextSize("to").X - (gap * 2f)) / 2f);
        int first = row.FirstFrame;
        int last = row.LastFrame;
        ImGui.SetNextItemWidth(half);
        bool changed = Drags.Int("##first-frame", ref first, 0.2f, 0, row.TakeFrames);
        Placed(_inspectorPlaces, "clip-first");
        ImGui.SameLine(0f, gap);
        ImGui.TextUnformatted("to");
        ImGui.SameLine(0f, gap);
        ImGui.SetNextItemWidth(half);
        changed |= Drags.Int("##last-frame", ref last, 0.2f, 0, row.TakeFrames);
        Placed(_inspectorPlaces, "clip-last");
        if (changed)
        {
            float rate = MathF.Max(row.Rate, 1f);
            import.SetClipRange(row.Name, first / rate, last / rate);
        }
    }

    /// <summary>What the root bone's list calls leaving it to the skeleton's top bone.</summary>
    private const string TopBone = "The skeleton's top bone";

    /// <summary>
    /// The bone the clips' root motion is taken from: the skeleton's top bone the import found, or a
    /// node of the model picked from its list, which goes back to the top bone by its first entry.
    /// </summary>
    private void DrawRootBoneSlot(ImportViewModel import)
    {
        IReadOnlyList<string> choices = import.RootBoneChoices;
        if (choices.Count == 0)
        {
            return;
        }

        float width = Named("Root Motion Bone", "The bone whose travel and turning a clip's root motion gives the animator's entity: the skeleton's top bone, unless one is picked");
        string shown = import.RootBoneName ?? "None";
        string? held = import.RootBone is { Count: > 0 } bone ? string.Join('/', bone) : null;
        string? picked = AssetSlot("root-bone", width, Icons.Bone, import.RootBoneNamed ? ClipColor : null, shown, null, choices, empty: TopBone, held: held, nested: true);
        Placed(_inspectorPlaces, "root-bone");
        if (picked is not null)
        {
            import.SetRootBone(picked);
        }
    }

    /// <summary>
    /// What the picked clip's root motion takes out of its root bone and gives the animator's entity:
    /// its travel along the ground, its turning about the up axis and its rising and falling, each a
    /// box; what is off stays on the bone, in the clip.
    /// </summary>
    private void DrawRootMotion(ImportViewModel import, string clip)
    {
        if (import.RootBone is null)
        {
            return;
        }

        RootMotionParts parts = import.RootMotionOf(clip);
        (bool moves, bool turns, bool height) = (parts.Moves, parts.Turns, parts.Height);
        Named("Root Motion", "What the clip's root bone gives the animator's entity as it plays, rather than keeping: its travel along the ground, its turning about the up axis, its rising and falling. Apply imports it so", text: true);
        bool changed = ImGui.Checkbox("Moves##root", ref moves);
        Placed(_inspectorPlaces, "root:moves");
        Tooltips.ForItem("Its travel along the ground moves the entity");
        ImGui.SameLine();
        changed |= ImGui.Checkbox("Turns##root", ref turns);
        Placed(_inspectorPlaces, "root:turns");
        Tooltips.ForItem("Its turning about the up axis turns the entity");
        ImGui.SameLine();
        changed |= ImGui.Checkbox("Height##root", ref height);
        Placed(_inspectorPlaces, "root:height");
        Tooltips.ForItem("Its rising and falling moves the entity up and down");
        if (changed)
        {
            import.SetRootMotion(clip, new RootMotionParts(moves, turns, height));
        }
    }

    /// <summary>
    /// The bones the picked clip moves, folded under their count: each with the bone of the model's
    /// Skeleton, or its own, it lands on, and one landing on none in the warning's color.
    /// </summary>
    private void DrawClipBones(ImportViewModel import, string clip)
    {
        IReadOnlyList<ClipBone> bones = import.BonesOf(clip);
        if (bones.Count == 0)
        {
            return;
        }

        int unfound = bones.Count(bone => bone.LandsOn is null);
        string title = unfound == 0 ? $"Bones ({bones.Count})" : $"Bones ({bones.Count}, {unfound} on none)";
        bool open = Buttons.TreeNode($"{title}###clip-bones", ImGuiTreeNodeFlags.SpanAvailWidth | ImGuiTreeNodeFlags.FramePadding);
        Placed(_inspectorPlaces, "clip-bones");
        Tooltips.ForItem(import.Skeleton is { } skeleton
            ? $"Each bone the clip moves, and the one of {System.IO.Path.GetFileNameWithoutExtension(skeleton)} it moves there"
            : "Each bone the clip moves, and the one of this model it moves");
        if (!open)
        {
            return;
        }

        if (ImGui.BeginTable("##bones", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV))
        {
            ImGui.TableSetupColumn("Clip's bone", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Moves", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableHeadersRow();
            foreach (ClipBone bone in bones)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(bone.Bone);
                ImGui.TableNextColumn();
                if (bone.LandsOn is { } landed)
                {
                    ImGui.TextUnformatted(landed);
                }
                else
                {
                    Said("None of its name", WarningColor);
                }

                Placed(_inspectorPlaces, $"bone:{bone.Bone}");
            }

            ImGui.EndTable();
        }

        ImGui.TreePop();
    }

    /// <summary>
    /// The picked clip's timeline, under the clips: back to its start, Play, and where the playhead is,
    /// over a ruler of its seconds that a click or a drag moves the playhead along.
    /// </summary>
    /// <remarks>
    /// Under the ruler, the clip's events, a mark each, picked by a click and moved by a drag, with
    /// the picked one's fields below; the lanes for sync markers and curves go under it as each comes.
    /// </remarks>
    private void DrawTimeline(ImportViewModel import)
    {
        ClipTimeline timeline = import.Timeline;
        ImGui.PushID("timeline");
        if (IconButton("timeline-start", Icons.SkipBack, SmallIcon(Icons.SkipBack)))
        {
            timeline.ToStart();
        }

        Placed(_inspectorPlaces, "timeline-start");
        Tooltips.ForItem("Back to its start");
        ImGui.SameLine();
        PlayButton(timeline, "timeline-play");
        ImGui.SameLine();
        ImGui.TextUnformatted(timeline.TimeText);
        Placed(_inspectorPlaces, "timeline-time");
        SameLineIfFits($"{Icons.Lightning} Event");
        DrawAddEvent(import.Lanes, _inspectorPlaces);
        SameLineIfFits($"{Icons.FlagPennant} Sync");
        DrawAddMarker(import.Lanes, _inspectorPlaces);
        SameLineIfFits($"{Icons.ChartLine} Curve");
        DrawAddCurve(import.Lanes, _inspectorPlaces);

        float width = MathF.Max(ImGui.GetContentRegionAvail().X, 1f);
        float height = MathF.Round(ImGui.GetTextLineHeight() * 1.6f);
        Vector2 corner = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##ruler", new Vector2(width, height));
        Placed(_inspectorPlaces, "timeline-ruler");
        if (ImGui.IsItemActive())
        {
            timeline.Seek((ImGui.GetIO().MousePos.X - corner.X) / width * timeline.Duration);
        }

        Tooltips.ForItem("Click or drag to move the playhead");

        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(corner, corner + new Vector2(width, height), ImGui.GetColorU32(ImGuiCol.FrameBg), 3f);
        uint marks = ImGui.GetColorU32(ImGuiCol.TextDisabled);
        float step = ClipTimeline.StepOf(timeline.Duration, width);
        string format = step < 0.1f ? "0.00" : step < 1f ? "0.0" : "0";
        for (int i = 0; i * step <= timeline.Duration + (step * 1e-3f); i++)
        {
            float x = corner.X + MathF.Round(i * step / timeline.Duration * width);
            draw.AddLine(new Vector2(x, corner.Y + height - 5f), new Vector2(x, corner.Y + height), marks);
            string label = (i * step).ToString(format, System.Globalization.CultureInfo.InvariantCulture);
            if (x + ImGui.CalcTextSize(label).X + 3f <= corner.X + width)
            {
                draw.AddText(new Vector2(x + 3f, corner.Y + 1f), marks, label);
            }
        }

        float at = corner.X + (timeline.Duration > 0f ? timeline.Time / timeline.Duration * width : 0f);
        uint head = ImGui.ColorConvertFloat4ToU32(PlayheadColor);
        draw.AddLine(new Vector2(at, corner.Y), new Vector2(at, corner.Y + height), head, 2f);
        draw.AddTriangleFilled(new Vector2(at - 5f, corner.Y), new Vector2(at + 5f, corner.Y), new Vector2(at, corner.Y + 6f), head);
        _inspectorPlaces["playhead"] = (new Vector2(at - 3f, corner.Y), new Vector2(at + 3f, corner.Y + height));
        var axis = new TimeAxis(0f, timeline.Duration);
        DrawEventsLane(import.Lanes, width, axis, _inspectorPlaces);
        DrawMarkersLane(import.Lanes, width, axis, _inspectorPlaces);
        DrawCurveLanes(import.Lanes, width, axis, _inspectorPlaces);
        DrawPickedEvent(import.Lanes, _inspectorPlaces);
        DrawPickedMarker(import.Lanes, _inspectorPlaces);
        DrawPickedCurve(import.Lanes, _inspectorPlaces);
        ImGui.PopID();
    }

    /// <summary>
    /// Keeps the small button labeled <paramref name="label"/> on the line of the item before it when
    /// it fits there, and starts it on a line of its own when it would run past the panel's edge.
    /// </summary>
    private static void SameLineIfFits(string label) =>
        SameLineIfFits(ImGui.CalcTextSize(label).X + (ImGui.GetStyle().FramePadding.X * 2f));

    /// <summary>
    /// Keeps the next item, <paramref name="width"/> wide, on the line of the item before it when it
    /// fits there, and starts it on a line of its own when it would run past the panel's edge.
    /// </summary>
    private static void SameLineIfFits(float width)
    {
        float edge = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        if (ImGui.GetItemRectMax().X + ImGui.GetStyle().ItemSpacing.X + width <= edge)
        {
            ImGui.SameLine();
        }
    }

    /// <summary>
    /// "+ Event", and the list it opens of the game's animation events: one picked is put on the clip
    /// at the playhead, and picked.
    /// </summary>
    private void DrawAddEvent(ClipLanes lanes, Dictionary<string, (Vector2 Min, Vector2 Max)> places)
    {
        if (Buttons.Small($"{Icons.Lightning} Event##add-event"))
        {
            ImGui.OpenPopup("##event-types");
        }

        Placed(places, "add-event");
        Tooltips.ForItem("Put an event on the clip at the playhead: one of the game's [AnimationEvent] structs");

        if (!ImGui.BeginPopup("##event-types"))
        {
            return;
        }

        IReadOnlyList<AnimationEventType> types = lanes.EventTypes();
        if (types.Count == 0)
        {
            Said("No script of the game's declares an [AnimationEvent] struct.");
        }

        foreach (AnimationEventType type in types)
        {
            Said(Icons.Lightning, EventColor);
            ImGui.SameLine();
            if (Buttons.Selectable($"{lanes.EventLabel(type.Name)}##{type.Name}"))
            {
                lanes.AddEvent(type.Name);
            }

            Placed(places, $"event-type:{type.Name}");
        }

        ImGui.EndPopup();
    }

    /// <summary>
    /// "+ Sync", and the list it opens: the names of the sync markers already on the model's clips,
    /// and a box to type a new one in. One picked, or typed and Enter pressed, puts a marker of it on
    /// the clip at the playhead, and picks it.
    /// </summary>
    private void DrawAddMarker(ClipLanes lanes, Dictionary<string, (Vector2 Min, Vector2 Max)> places)
    {
        if (Buttons.Small($"{Icons.FlagPennant} Sync##add-marker"))
        {
            _markerName = string.Empty;
            ImGui.OpenPopup("##marker-names");
        }

        Placed(places, "add-marker");
        Tooltips.ForItem("Put a sync marker on the clip at the playhead: a clip faded into starts at the marker of the same name");

        if (!ImGui.BeginPopup("##marker-names"))
        {
            return;
        }

        foreach (string name in lanes.MarkerNames())
        {
            Said(Icons.FlagPennant, SyncColor);
            ImGui.SameLine();
            if (Buttons.Selectable(name))
            {
                lanes.AddMarker(name);
            }

            Placed(places, $"marker-name:{name}");
        }

        ImGui.SetNextItemWidth(MathF.Round(ImGui.GetTextLineHeight() * 10f));
        if (ImGui.IsWindowAppearing())
        {
            ImGui.SetKeyboardFocusHere();
        }

        if (ImGui.InputTextWithHint("##new-marker", "A new name, then Enter", ref _markerName, NameLimit, ImGuiInputTextFlags.EnterReturnsTrue)
            && _markerName.Trim().Length > 0)
        {
            lanes.AddMarker(_markerName);
            ImGui.CloseCurrentPopup();
        }

        Placed(places, "marker-new");
        ImGui.EndPopup();
    }

    /// <summary>
    /// The clip's sync markers under its events, a pennant each where it is with its name beside it:
    /// a click picks one, and a drag moves it, landing where it is let go.
    /// </summary>
    private void DrawMarkersLane(ClipLanes lanes, float width, TimeAxis axis, Dictionary<string, (Vector2 Min, Vector2 Max)> places)
    {
        ClipTimeline timeline = lanes.Timeline;
        if (timeline.Clip is not { } clip || clip.Duration <= 0f)
        {
            return;
        }

        IReadOnlyList<ClipMarker> markers = lanes.MarkersOf(clip.Name);
        float lane = MathF.Round(ImGui.GetTextLineHeight() * 1.4f);
        float mark = lane - 6f;
        Vector2 corner = ImGui.GetCursorScreenPos();
        Vector2 end = corner + new Vector2(width, lane);
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(corner, end, ImGui.GetColorU32(ImGuiCol.FrameBg, 0.6f), 3f);
        places["markers-lane"] = (corner, end);
        uint blue = ImGui.ColorConvertFloat4ToU32(SyncColor);
        draw.PushClipRect(corner, end, true);

        for (int i = 0; i < markers.Count; i++)
        {
            ClipMarker marker = markers[i];
            float time = marker.Time;
            ImGui.PushID(i);
            ImGui.SetCursorScreenPos(new Vector2(axis.X(corner.X, width, time) - (mark / 2f), corner.Y + 3f));
            ImGui.InvisibleButton("##marker", new Vector2(mark, mark));
            if (ImGui.IsItemActivated())
            {
                timeline.PickMarker(i);
                _markerDragged = false;
            }

            // As an event's mark: where the pointer is let go asked about on its own.
            bool letGo = ImGui.IsItemDeactivated() && _markerDragged;
            if (letGo || (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 2f)))
            {
                _markerDragged = true;
                time = Math.Clamp(axis.Time(corner.X, width, ImGui.GetIO().MousePos.X), 0f, clip.Duration);
            }

            if (letGo)
            {
                _markerDragged = false;
                lanes.MoveMarker(i, time);
            }

            Tooltips.ForItem(FormattableString.Invariant($"{marker.Name} at {time:0.00} s"));

            float x = axis.X(corner.X, width, time);
            Vector2 min = new(x - (mark / 2f), corner.Y + 3f);
            Vector2 max = min + new Vector2(mark, mark);
            bool picked = timeline.PickedMarker == i;
            draw.AddRectFilled(min, max, ImGui.ColorConvertFloat4ToU32(new Vector4(0.11f, 0.17f, 0.27f, 1f)), 3f);
            draw.AddRect(min, max, picked ? ImGui.GetColorU32(ImGuiCol.Text) : ImGui.ColorConvertFloat4ToU32(new Vector4(0.21f, 0.33f, 0.49f, 1f)), 3f, picked ? 2f : 1f, ImDrawFlags.None);
            GuiRuntime.DrawTextIcon(draw, Icons.FlagPennant, (min + max) / 2f, blue);
            draw.AddText(new Vector2(max.X + 3f, corner.Y + ((lane - ImGui.GetTextLineHeight()) / 2f)), ImGui.GetColorU32(ImGuiCol.TextDisabled), marker.Name);
            places[$"marker:{i}"] = (min, max);
            ImGui.PopID();
        }

        draw.PopClipRect();

        // Back below the lane, which the markers were drawn over.
        ImGui.SetCursorScreenPos(corner);
        ImGui.Dummy(new Vector2(width, lane));
    }

    /// <summary>
    /// The picked sync marker under the lanes: its time and a button taking it off, then its name,
    /// typed, or picked from the names of the model's other markers so two clips' match.
    /// </summary>
    private void DrawPickedMarker(ClipLanes lanes, Dictionary<string, (Vector2 Min, Vector2 Max)> places)
    {
        ClipTimeline timeline = lanes.Timeline;
        if (timeline.Clip is not { } clip || timeline.PickedMarker is not int index || index >= lanes.MarkersOf(clip.Name).Count)
        {
            return;
        }

        ClipMarker marker = lanes.MarkersOf(clip.Name)[index];
        ImGui.PushID("picked-marker");
        Said(Icons.FlagPennant, SyncColor);
        ImGui.SameLine();
        ImGui.TextUnformatted("Sync marker");
        Placed(places, "marker-head");
        float box = MathF.Round(ImGui.GetTextLineHeight() * 5f);
        SameLineIfFits(box);
        float time = marker.Time;
        ImGui.SetNextItemWidth(box);
        if (Drags.Float("##marker-time", ref time, 0.005f, 0f, clip.Duration, "%.2f s"))
        {
            lanes.MoveMarker(index, time);
        }

        Placed(places, "marker-time");
        Tooltips.ForItem("When, in seconds from the clip's start");
        SameLineIfFits(Icons.Trash);
        if (IconButton("marker-remove", Icons.Trash, SmallIcon(Icons.Trash)))
        {
            lanes.RemoveMarker(index);
            ImGui.PopID();
            return;
        }

        Placed(places, "marker-delete");
        Tooltips.ForItem("Take the marker off");

        Said("Name");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(MathF.Round(ImGui.GetTextLineHeight() * 8f));
        string name = _markerEditing ? _markerDraft : marker.Name;
        if (ImGui.InputText("##marker-rename", ref name, NameLimit))
        {
            _markerDraft = name;
        }
        else if (ImGui.IsItemActivated())
        {
            _markerDraft = marker.Name;
        }

        _markerEditing = ImGui.IsItemActive();
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            lanes.RenameMarker(index, _markerDraft);
        }

        Placed(places, "marker-rename");
        Tooltips.ForItem("What it is called: a clip faded into starts at its marker of the same name");
        ImGui.SameLine(0f, 0f);
        if (ImGui.BeginCombo("##marker-names", string.Empty, ImGuiComboFlags.NoPreview))
        {
            foreach (string named in lanes.MarkerNames())
            {
                if (Buttons.Selectable(named, named == marker.Name))
                {
                    lanes.RenameMarker(index, named);
                }

                Placed(places, $"marker-rename:{named}");
            }

            ImGui.EndCombo();
        }

        Placed(places, "marker-names");
        Tooltips.ForItem("Name it as another of the model's markers");
        ImGui.PopID();
    }

    /// <summary>
    /// "+ Curve", and the list it opens of the fields a curve can write - every number of a
    /// component the game's scripts declare - each <c>Component.Field</c>: one picked is put on the
    /// clip, a key at the playhead, and picked.
    /// </summary>
    private void DrawAddCurve(ClipLanes lanes, Dictionary<string, (Vector2 Min, Vector2 Max)> places)
    {
        if (Buttons.Small($"{Icons.ChartLine} Curve##add-curve"))
        {
            ImGui.OpenPopup("##curve-fields");
        }

        Placed(places, "add-curve");
        Tooltips.ForItem("Put a curve on the clip: a field of a component on the animator, written as the clip plays");

        if (!ImGui.BeginPopup("##curve-fields"))
        {
            return;
        }

        IReadOnlyList<string> fields = lanes.CurveFields();
        IReadOnlyList<CurveShape> shapes = lanes.CurveShapes();
        if (fields.Count == 0 && shapes.Count == 0)
        {
            Said("No script of the game's declares a component with a number in it.");
        }

        foreach (string field in fields)
        {
            Said(Icons.ChartLine, CurveColor);
            ImGui.SameLine();
            if (Buttons.Selectable(field))
            {
                lanes.AddCurve(field);
            }

            Placed(places, $"curve-field:{field}");
        }

        // The blend shapes of the meshes under the animator, each a weight a curve sets.
        if (shapes.Count > 0)
        {
            if (fields.Count > 0)
            {
                ImGui.Separator();
            }

            foreach (CurveShape shape in shapes)
            {
                Said(Icons.Polygon, CurveColor);
                ImGui.SameLine();
                if (Buttons.Selectable($"{shape.Label}##shape:{shape.Path}/{shape.Shape}"))
                {
                    lanes.AddShapeCurve(shape);
                }

                Placed(places, $"curve-shape:{shape.Path}/{shape.Shape}");
            }
        }

        ImGui.EndPopup();
    }

    /// <summary>
    /// The clip's curves under its events, a lane each: its field's name, its line from the clip's
    /// start to its end, between the lowest and highest it reaches, and a diamond for each key, which
    /// a click picks and a drag moves - along the clip and up and down - landing where it is let go.
    /// Its field's name is left out where a column beside the lanes says it (<paramref name="named"/> false).
    /// </summary>
    private void DrawCurveLanes(ClipLanes lanes, float width, TimeAxis axis, Dictionary<string, (Vector2 Min, Vector2 Max)> places, bool named = true)
    {
        ClipTimeline timeline = lanes.Timeline;
        if (timeline.Clip is not { } clip || clip.Duration <= 0f)
        {
            return;
        }

        IReadOnlyList<ClipCurve> curves = lanes.CurvesOf(clip.Name);
        float lane = MathF.Round(ImGui.GetTextLineHeight() * 3f);
        float key = MathF.Round(ImGui.GetTextLineHeight() * 0.55f);
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        uint green = ImGui.ColorConvertFloat4ToU32(CurveColor);

        for (int c = 0; c < curves.Count; c++)
        {
            ClipCurve curve = curves[c];
            ImGui.PushID($"curve{c}");
            Vector2 corner = ImGui.GetCursorScreenPos();
            Vector2 end = corner + new Vector2(width, lane);
            bool picked = timeline.PickedCurve == c;
            draw.AddRectFilled(corner, end, ImGui.GetColorU32(ImGuiCol.FrameBg, picked ? 0.9f : 0.6f), 3f);
            places[$"curve:{c}"] = (corner, end);
            draw.PushClipRect(corner, end, true);

            // The lane itself: a click on it picks the curve. Its keys, drawn over it after, take a click
            // on them first.
            ImGui.SetNextItemAllowOverlap();
            ImGui.InvisibleButton("##lane", new Vector2(width, lane));
            if (ImGui.IsItemClicked())
            {
                timeline.PickCurve(c);
            }

            // What it spans, which stays as it is while a key is dragged: the curve changes when it is let go.
            (float low, float high) = Span(curve, clip.Duration);
            float top = corner.Y + 4f;
            float bottom = end.Y - 4f;
            float Y(float value) => bottom - ((value - low) / (high - low) * (bottom - top));
            float X(float time) => axis.X(corner.X, width, time);

            for (int step = 0; step < (int)width; step += 2)
            {
                float a = axis.Start + (step / width * axis.Length);
                float b = axis.Start + (Math.Min(step + 2, width) / width * axis.Length);
                draw.AddLine(new Vector2(X(a), Y(curve.Sample(a))), new Vector2(X(b), Y(curve.Sample(b))), green, 1.5f);
            }

            if (named)
            {
                draw.AddText(corner + new Vector2(4f, 2f), ImGui.GetColorU32(ImGuiCol.TextDisabled), curve.Field);
            }

            for (int k = 0; k < curve.Keys.Count; k++)
            {
                CurveKey at = curve.Keys[k];
                (float time, float value) = (at.Time, at.Value);
                ImGui.PushID(k);
                ImGui.SetCursorScreenPos(new Vector2(X(time) - key, Y(value) - key));
                ImGui.InvisibleButton("##key", new Vector2(key * 2f, key * 2f));
                if (ImGui.IsItemActivated())
                {
                    timeline.PickCurve(c, k);
                    _keyDragged = false;
                }

            // As an event's mark: where the pointer is let go asked about on its own.
                bool letGo = ImGui.IsItemDeactivated() && _keyDragged;
                if (letGo || (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 2f)))
                {
                    _keyDragged = true;
                    Vector2 mouse = ImGui.GetIO().MousePos;
                    time = Math.Clamp(axis.Time(corner.X, width, mouse.X), 0f, clip.Duration);
                    value = low + ((bottom - Math.Clamp(mouse.Y, top, bottom)) / (bottom - top) * (high - low));
                }

                if (ImGui.IsItemDeactivated())
                {
                    if (letGo)
                    {
                        lanes.MoveKey(c, k, time, value);
                    }

                    _keyDragged = false;
                }

                Tooltips.ForItem(FormattableString.Invariant($"{value:0.###} at {time:0.00} s"));

                Vector2 middle = new(X(time), Y(value));
                bool on = picked && timeline.PickedKey == k;
                draw.AddQuadFilled(middle + new Vector2(0f, -key), middle + new Vector2(key, 0f), middle + new Vector2(0f, key), middle + new Vector2(-key, 0f), on ? ImGui.GetColorU32(ImGuiCol.Text) : green);
                places[$"key:{c}:{k}"] = (middle - new Vector2(key, key), middle + new Vector2(key, key));
                ImGui.PopID();
            }

            draw.PopClipRect();

            // Back below the lane, which the keys were drawn over.
            ImGui.SetCursorScreenPos(corner);
            ImGui.Dummy(new Vector2(width, lane));
            ImGui.PopID();
        }
    }

    /// <summary>
    /// The lowest and highest a curve reaches over its clip, at least a value's width apart, with a
    /// tenth more each way, so its line keeps off the lane's edges.
    /// </summary>
    private static (float Low, float High) Span(ClipCurve curve, float duration)
    {
        float low = float.MaxValue;
        float high = float.MinValue;
        for (int step = 0; step <= 64; step++)
        {
            float value = curve.Sample(step / 64f * duration);
            (low, high) = (Math.Min(low, value), Math.Max(high, value));
        }

        foreach (CurveKey key in curve.Keys)
        {
            (low, high) = (Math.Min(low, key.Value), Math.Max(high, key.Value));
        }

        if (high - low < 1e-4f)
        {
            (low, high) = (low - 0.5f, high + 0.5f);
        }

        float margin = (high - low) * 0.1f;
        return (low - margin, high + margin);
    }

    /// <summary>
    /// The picked curve under its lanes: its field, Smooth, a key put at the playhead, a bin taking it
    /// off; and its picked key's time and value, and a bin taking the key off.
    /// </summary>
    private void DrawPickedCurve(ClipLanes lanes, Dictionary<string, (Vector2 Min, Vector2 Max)> places)
    {
        ClipTimeline timeline = lanes.Timeline;
        if (timeline.Clip is not { } clip || timeline.PickedCurve is not int c || c >= lanes.CurvesOf(clip.Name).Count)
        {
            return;
        }

        ClipCurve curve = lanes.CurvesOf(clip.Name)[c];
        ImGui.PushID("picked-curve");
        Said(Icons.ChartLine, CurveColor);
        ImGui.SameLine();
        ImGui.TextUnformatted(curve.Field);
        Placed(places, "curve-head");
        SameLineIfFits(ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X + ImGui.CalcTextSize("Smooth").X);
        bool smooth = curve.Smooth;
        if (ImGui.Checkbox("Smooth", ref smooth))
        {
            lanes.SetSmooth(c, smooth);
        }

        Placed(places, "curve-smooth");
        Tooltips.ForItem("Smooth between its keys, rather than straight");
        SameLineIfFits($"{Icons.Plus} Key");
        if (Buttons.Small($"{Icons.Plus} Key"))
        {
            lanes.AddKey(c);
        }

        Placed(places, "curve-add-key");
        Tooltips.ForItem("Put a key at the playhead, at the curve's value there");
        SameLineIfFits(Icons.Trash);
        if (IconButton("curve-remove", Icons.Trash, SmallIcon(Icons.Trash)))
        {
            lanes.RemoveCurve(c);
            ImGui.PopID();
            return;
        }

        Placed(places, "curve-delete");
        Tooltips.ForItem("Take the curve off the clip");

        if (timeline.PickedKey is int k && k < curve.Keys.Count)
        {
            CurveKey at = curve.Keys[k];
            float time = at.Time;
            float value = at.Value;
            float box = MathF.Round(ImGui.GetTextLineHeight() * 5f);
            Said("Key");
            ImGui.SameLine();
            ImGui.SetNextItemWidth(box);
            if (Drags.Float("##key-time", ref time, 0.005f, 0f, clip.Duration, "%.2f s"))
            {
                lanes.MoveKey(c, k, time, value);
            }

            Placed(places, "key-time");
            Tooltips.ForItem("When, in seconds from the clip's start");
            SameLineIfFits(box);
            ImGui.SetNextItemWidth(box);
            if (Drags.Float("##key-value", ref value, 0.01f))
            {
                lanes.MoveKey(c, k, time, value);
            }

            Placed(places, "key-value");
            Tooltips.ForItem("The field's value there");
            SameLineIfFits(Icons.Trash);
            if (IconButton("key-remove", Icons.Trash, SmallIcon(Icons.Trash)))
            {
                lanes.RemoveKey(c, k);
            }

            Placed(places, "key-delete");
            Tooltips.ForItem("Take the key off; the curve's last takes the curve off");
        }

        ImGui.PopID();
    }

    /// <summary>
    /// The clip's events under its ruler, a lightning mark each where it is: a click picks one, and a
    /// drag moves it, landing where it is let go.
    /// </summary>
    private void DrawEventsLane(ClipLanes lanes, float width, TimeAxis axis, Dictionary<string, (Vector2 Min, Vector2 Max)> places)
    {
        ClipTimeline timeline = lanes.Timeline;
        if (timeline.Clip is not { } clip || clip.Duration <= 0f)
        {
            return;
        }

        IReadOnlyList<ClipEvent> events = lanes.EventsOf(clip.Name);
        float lane = MathF.Round(ImGui.GetTextLineHeight() * 1.4f);
        float mark = lane - 6f;
        Vector2 corner = ImGui.GetCursorScreenPos();
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(corner, corner + new Vector2(width, lane), ImGui.GetColorU32(ImGuiCol.FrameBg, 0.6f), 3f);
        places["events-lane"] = (corner, corner + new Vector2(width, lane));
        draw.PushClipRect(corner, corner + new Vector2(width, lane), true);

        for (int i = 0; i < events.Count; i++)
        {
            ClipEvent placed = events[i];
            float time = placed.Time;
            ImGui.PushID(i);
            ImGui.SetCursorScreenPos(new Vector2(axis.X(corner.X, width, time) - (mark / 2f), corner.Y + 3f));
            ImGui.InvisibleButton("##event", new Vector2(mark, mark));
            if (ImGui.IsItemActivated())
            {
                timeline.PickEvent(i);
                _eventDragged = false;
            }

            // Where the pointer is while it drags the mark, and where it is let go: the frame it is
            // let go the mark is no longer held, so that frame is asked about on its own.
            bool letGo = ImGui.IsItemDeactivated() && _eventDragged;
            if (letGo || (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 2f)))
            {
                _eventDragged = true;
                time = Math.Clamp(axis.Time(corner.X, width, ImGui.GetIO().MousePos.X), 0f, clip.Duration);
            }

            if (letGo)
            {
                _eventDragged = false;
                lanes.MoveEvent(i, time);
            }

            Tooltips.ForItem(FormattableString.Invariant($"{lanes.EventLabel(placed.Type)} at {time:0.00} s"));

            float x = axis.X(corner.X, width, time);
            Vector2 min = new(x - (mark / 2f), corner.Y + 3f);
            Vector2 max = min + new Vector2(mark, mark);
            uint amber = ImGui.ColorConvertFloat4ToU32(EventColor);
            draw.AddRectFilled(min, max, ImGui.ColorConvertFloat4ToU32(EventColor with { X = 0.29f, Y = 0.24f, Z = 0.09f }), 3f);
            draw.AddRect(min, max, timeline.PickedEvent == i ? ImGui.GetColorU32(ImGuiCol.Text) : amber, 3f, timeline.PickedEvent == i ? 2f : 1f, ImDrawFlags.None);
            GuiRuntime.DrawTextIcon(draw, Icons.Lightning, (min + max) / 2f, amber);
            places[$"event:{i}"] = (min, max);
            ImGui.PopID();
        }

        draw.PopClipRect();

        // Back below the lane, which the marks were drawn over.
        ImGui.SetCursorScreenPos(corner);
        ImGui.Dummy(new Vector2(width, lane));
    }

    /// <summary>
    /// The picked event under the lane: its type, its time, a button taking it off, and its struct's
    /// fields, edited as a component's are.
    /// </summary>
    private void DrawPickedEvent(ClipLanes lanes, Dictionary<string, (Vector2 Min, Vector2 Max)> places)
    {
        if (lanes.PickedEvent is not { } picked || lanes.Timeline.PickedEvent is not int index || lanes.Timeline.Clip is not { } clip)
        {
            return;
        }

        ImGui.PushID("picked-event");
        Said(Icons.Lightning, EventColor);
        ImGui.SameLine();
        ImGui.TextUnformatted(picked.Known ? $"{lanes.EventLabel(picked.Event.Type)} (Script)" : picked.Event.Type);
        Placed(places, "event-head");
        ImGui.SameLine();
        Said("at");
        ImGui.SameLine();
        float time = picked.Event.Time;
        ImGui.SetNextItemWidth(MathF.Round(ImGui.GetTextLineHeight() * 5f));
        if (Drags.Float("##event-time", ref time, 0.005f, 0f, clip.Duration, "%.2f s"))
        {
            lanes.MoveEvent(index, time);
        }

        Placed(places, "event-time");
        Tooltips.ForItem("When it fires, in seconds from the clip's start");
        ImGui.SameLine();
        if (IconButton("event-remove", Icons.Trash, SmallIcon(Icons.Trash)))
        {
            lanes.RemoveEvent(index);
            ImGui.PopID();
            return;
        }

        Placed(places, "event-delete");
        Tooltips.ForItem("Take it off the clip");

        if (!picked.Known)
        {
            Wrapped($"No script of the game's declares {picked.Event.Type}: its fields are kept as they were written.");
        }

        foreach (FieldViewModel field in picked.Fields)
        {
            if (field.Choices.Count > 0)
            {
                DrawEnumChoice(field, Words.Of(field.Name));
            }
            else
            {
                DrawField(field);
            }

            Placed(places, $"event-field:{field.Name}");
        }

        ImGui.PopID();
    }

    /// <summary>
    /// What part of a clip a timeline's lanes show across their width: from a time, for so many
    /// seconds. The model inspector's shows the whole clip; the Animation window's zooms and pans.
    /// </summary>
    /// <param name="Start">The time at the lanes' left edge, in seconds.</param>
    /// <param name="Length">How many seconds the lanes show across.</param>
    private readonly record struct TimeAxis(float Start, float Length)
    {
        /// <summary>Where <paramref name="time"/> is along lanes starting at <paramref name="left"/>, <paramref name="width"/> wide.</summary>
        public float X(float left, float width, float time) => left + (Length > 0f ? (time - Start) / Length * width : 0f);

        /// <summary>The time at <paramref name="x"/> along lanes starting at <paramref name="left"/>, <paramref name="width"/> wide.</summary>
        public float Time(float left, float width, float x) => Start + (width > 0f ? (x - left) / width * Length : 0f);
    }

    /// <summary>Play, or stop where it is, for a clip's timeline.</summary>
    private void PlayButton(ClipTimeline timeline, string place)
    {
        if (Buttons.Small(timeline.Playing ? $"{Icons.Pause}##{place}" : $"{Icons.Play}##{place}"))
        {
            timeline.TogglePlay();
        }

        Placed(_inspectorPlaces, place);
        Tooltips.ForItem(timeline.Playing ? "Stop it where it is" : "Play it, from its start again at its end");
    }

    /// <summary>
    /// A model's picture, at its inspector's foot: its instance, drawn by a camera of its own, turned
    /// round by dragging and moved in and out by the wheel, and held where its picked clip's
    /// playhead is, which plays on here while the clip plays.
    /// </summary>
    private void DrawModelPreview(ImportViewModel import)
    {
        _previewFollowed = true;
        ClipTimeline timeline = import.Timeline;
        timeline.Advance(ImGui.GetIO().DeltaTime);
        ModelPreview preview = _editor.Preview;

        ImGui.PushID("model-preview");
        if (!PreviewRow())
        {
            preview.Follow(null);
            ImGui.PopID();
            return;
        }

        preview.Follow(import);
        PreviewFlow();
        PreviewLight(preview.Stage);
        PreviewFlow();
        if (PreviewButton("preview-reset", Icons.ArrowCounterClockwise, false, "Reset the view"))
        {
            preview.ResetView();
        }

        ImGui.SameLine();
        if (timeline.Clip is { } clip)
        {
            Said(Icons.FilmStrip, ClipColor);
            ImGui.SameLine();
            ImGui.TextUnformatted(clip.Name);
            ImGui.SameLine();
            PlayButton(timeline, "preview-play");
            ImGui.SameLine();
            Said(timeline.TimeText);
        }
        else
        {
            Said(import.Clips.Count > 0 ? "As it was bound; pick a clip to see it" : "As it was bound");
        }

        PreviewPicture(preview.Orbit, preview.ZoomBy, preview.Status);
        ImGui.PopID();
    }

    /// <summary>
    /// Puts a preview's next button after the last on its row, or on a row of its own where the
    /// inspector is too narrow for it there, so none is cut off at its edge.
    /// </summary>
    private static void PreviewFlow()
    {
        ImGui.SameLine();
        if (ImGui.GetContentRegionAvail().X < ImGui.GetFrameHeight())
        {
            ImGui.NewLine();
        }
    }

    /// <summary>
    /// The row a preview at an inspector's foot starts with: its caret - down while it is shown, right
    /// while it is folded away to the row, for every kind of file at once - and, folded, its name,
    /// <c>preview-name</c> to a test. Shown, the row is the preview's own buttons, which follow the
    /// caret on the same line.
    /// </summary>
    /// <returns>Whether the preview is shown, its picture to be drawn under the row.</returns>
    private bool PreviewRow()
    {
        ImGui.Separator();
        bool folded = _editor.PreviewFolded;
        if (PreviewButton("preview-fold", folded ? Icons.CaretRight : Icons.CaretDown, false, folded ? "Show the preview" : "Fold the preview away"))
        {
            _editor.PreviewFolded = folded = !folded;
        }

        if (folded)
        {
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Preview");
            Placed(_inspectorPlaces, "preview-name");
        }

        return !folded;
    }

    /// <summary>
    /// A preview's slider on its row, after its buttons, as wide as the rest of the row; on a row of
    /// its own where the rest is narrower than its widest label, <paramref name="format"/> showing
    /// <paramref name="most"/>. Its place is <paramref name="place"/>, to a test.
    /// </summary>
    /// <returns>Whether it was moved.</returns>
    private bool PreviewSlider(string id, string place, ref int value, int most, string format)
    {
        ImGui.SameLine();
        string widest = format.Replace("%d", most.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        if (ImGui.GetContentRegionAvail().X < ImGui.CalcTextSize(widest).X + (ImGui.GetStyle().FramePadding.X * 2f))
        {
            ImGui.NewLine();
        }

        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
        bool moved = ImGui.SliderInt(id, ref value, 0, most, format);
        Placed(_inspectorPlaces, place);
        return moved;
    }

    /// <summary>How tall a preview is at an inspector's foot: its row and its picture, or its row alone while it is folded away.</summary>
    private float PreviewPaneHeight() =>
        _editor.PreviewFolded ? ImGui.GetFrameHeightWithSpacing() + ImGui.GetStyle().ItemSpacing.Y : ModelPaneHeight;

    /// <summary>
    /// Begins a file's settings in the Inspector, scrolling over its foot, which stays in sight: Apply
    /// and Revert where they wait for Apply (<paramref name="applied"/>), under them its preview where
    /// it has one (<paramref name="previewed"/>). Ended by <see cref="ImGui.EndChild"/>, then the foot
    /// is drawn; the settings are <c>settings</c> to a test.
    /// </summary>
    private void BeginSettings(bool applied, bool previewed)
    {
        float foot = (applied ? ApplyHeight() : 0f) + (previewed ? PreviewPaneHeight() : 0f);
        ImGui.BeginChild("##settings", new Vector2(0f, -foot));
        _inspectorPlaces["settings"] = (ImGui.GetWindowPos(), ImGui.GetWindowPos() + ImGui.GetWindowSize());
    }

    /// <summary>
    /// A material's picture, at its inspector's foot: one of the engine's shapes drawn with it, picked
    /// by the buttons beside its name and kept for every material, turned round by dragging and moved
    /// in and out by the wheel; and its light, which off leaves the studio alone lighting it. A sprite's
    /// material on a sprite, with neither shapes nor light; an importer's mesh with no shapes. Its caret
    /// folds it away to its row, giving the material's rows the room, and showing nothing meanwhile.
    /// <paramref name="follow"/> tells the preview what it shows.
    /// </summary>
    private void DrawMaterialPreview(Action<MaterialPreview> follow)
    {
        _materialPreviewFollowed = true;
        MaterialPreview preview = _editor.MaterialPreview;

        ImGui.PushID("material-preview");
        if (!PreviewRow())
        {
            preview.Follow(null);
            ImGui.PopID();
            return;
        }

        follow(preview);

        // A sprite's or a UI element's material is shown flat on one, which no shape or light changes;
        // a mesh is its own shape.
        if (!preview.ShowsFlat)
        {
            foreach (PreviewShape shape in preview.ShowsMesh ? Array.Empty<PreviewShape>() : MaterialPreview.Shapes)
            {
                PreviewFlow();
                if (PreviewButton($"preview-shape:{shape}", ShapeIcon(shape), preview.Shape == shape, shape.ToString()))
                {
                    preview.SetShape(shape);
                }
            }

            PreviewFlow();
            PreviewLight(preview.Stage);
        }

        PreviewFlow();
        if (PreviewButton("preview-reset", Icons.ArrowCounterClockwise, false, "Reset the view"))
        {
            preview.ResetView();
        }

        PreviewPicture(preview.Orbit, preview.ZoomBy, string.Empty);
        ImGui.PopID();
    }

    /// <summary>The icon of a shape a material is shown on.</summary>
    private static string ShapeIcon(PreviewShape shape) => shape switch
    {
        PreviewShape.Cube => Icons.Cube,
        PreviewShape.Cylinder => Icons.Cylinder,
        PreviewShape.Capsule => Icons.Pill,
        PreviewShape.Plane => Icons.Square,
        _ => Icons.Sphere,
    };

    /// <summary>A preview's light switch: lit while the light is on.</summary>
    private void PreviewLight(PreviewStage stage)
    {
        if (PreviewButton("preview-light", Icons.Lightbulb, stage.Lit, stage.Lit ? "Light on" : "Light off: the studio alone lights it"))
        {
            stage.SwitchLight();
        }
    }

    /// <summary>One of a preview's buttons, an icon a frame high; lit while what it picks is in use.</summary>
    private bool PreviewButton(string id, string icon, bool lit, string tip)
    {
        float size = ImGui.GetFrameHeight();
        ImGui.PushStyleColor(ImGuiCol.Button, lit ? ImGui.GetColorU32(ImGuiCol.ButtonActive) : 0u);
        bool pressed = IconButton(id, icon, new Vector2(size, size));
        ImGui.PopStyleColor();
        Placed(_inspectorPlaces, id);
        Tooltips.ForItem(tip);
        return pressed;
    }

    /// <summary>
    /// The preview's picture, filling the rest of the inspector: a drag over it turns the camera round
    /// what it shows, the wheel moves it in and out, and <paramref name="status"/> says why nothing is
    /// shown, where it says anything.
    /// </summary>
    private void PreviewPicture(Action<float, float> orbit, Action<float> zoom, string status)
    {
        Vector2 size = ImGui.GetContentRegionAvail();
        size = new Vector2(MathF.Max(size.X, 1f), MathF.Max(size.Y, 1f));
        PreviewView = (size.X, size.Y);
        Vector2 corner = ImGui.GetCursorScreenPos();
        if (PreviewShown)
        {
            ImGui.Image((IntPtr)ModelTexture, size);
        }
        else
        {
            ImGui.Dummy(size);
        }

        _inspectorPlaces["preview-pane"] = (corner, corner + size);

        ImGui.SetCursorScreenPos(corner);
        ImGui.InvisibleButton("##turn", size);
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 0f))
        {
            Vector2 moved = ImGui.GetIO().MouseDelta;
            orbit(moved.X, moved.Y);
        }

        if (ImGui.IsItemHovered() && ImGui.GetIO().MouseWheel != 0f)
        {
            zoom(ImGui.GetIO().MouseWheel);
        }

        if (status.Length > 0)
        {
            ImGui.GetWindowDrawList().AddText(corner + new Vector2(8f, 8f), ImGui.GetColorU32(ImGuiCol.TextDisabled), status);
        }
    }

    /// <summary>
    /// What an animator plays, under its Speed: each clip, how far into it it is, as a bar and in
    /// seconds, the one last played first; and while one fades into another, how much of each is drawn.
    /// </summary>
    private void DrawAnimator(AnimatorSnapshot animator)
    {
        if (animator.Clips.Count == 0)
        {
            Said("Plays nothing.");
            Placed(_inspectorPlaces, "animator");
            return;
        }

        if (ImGui.BeginTable("##playing", 3))
        {
            ImGui.TableSetupColumn("Clip", ImGuiTableColumnFlags.WidthFixed);
            ImGui.TableSetupColumn("How far", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Time", ImGuiTableColumnFlags.WidthFixed);

            foreach (AnimatorClip clip in animator.Clips)
            {
                PlayingClip state = clip.State;
                ImGui.PushID(clip.Path);
                ImGui.TableNextRow();

                ImGui.TableNextColumn();
                Said(Icons.FilmStrip, ClipColor);
                ImGui.SameLine();
                ImGui.TextUnformatted(clip.Name);
                Placed(_inspectorPlaces, $"playing:{clip.Name}");
                Tooltips.ForItem(clip.Path);

                ImGui.TableNextColumn();
                float through = state.Duration > 0 ? Math.Clamp(state.Time / state.Duration, 0f, 1f) : 0f;
                ImGui.PushStyleVar(ImGuiStyleVar.Alpha, state.Main ? 1f : 0.45f);
                ImGui.ProgressBar(through, new Vector2(-1f, ImGui.GetTextLineHeight() * 0.5f), string.Empty);
                ImGui.PopStyleVar();

                ImGui.TableNextColumn();
                string said = state.Finished ? "done" : state.Loops ? "loops" : "once";
                Said($"{state.Time:0.00} / {state.Duration:0.00} s · {said}");
                ImGui.PopID();
            }

            ImGui.EndTable();
        }

        if (animator.Clips.Count > 1)
        {
            AnimatorClip main = animator.Clips[0];
            string weights = string.Join(" / ", animator.Clips.Select(clip => $"{clip.Name} {clip.State.Weight * 100f:0}%"));
            Wrapped($"Fading into {main.Name}: {weights}");
        }

        Placed(_inspectorPlaces, "animator");
    }

    /// <summary>An index format by the name its list gives it.</summary>
    private static string IndexFormatName(ImportIndexFormat format) => format switch
    {
        ImportIndexFormat.UInt16 => "16 bits",
        ImportIndexFormat.UInt32 => "32 bits",
        _ => "Auto",
    };

    /// <summary>Where tangents come from, by the name its list gives it.</summary>
    private static string TangentsName(ImportTangents tangents) => tangents switch
    {
        ImportTangents.Calculate => "Calculate Mikktspace",
        ImportTangents.None => "None",
        _ => "Import",
    };

    /// <summary>
    /// A texture's import: its name, then its settings in four sections -
    /// Texture, Mipmaps, Sampling, Size and Compression - Apply and Revert, and under them what
    /// the GPU is given, shown: a mipmap at a time, a channel or its color.
    /// </summary>
    /// <remarks>
    /// The sections are headed as this inspector heads a component's fields. While it imports, a line
    /// says its source is drawn meanwhile, as the badge on its tile does.
    /// </remarks>
    private void DrawTextureImport(ImportViewModel import)
    {
        import.Poll();
        ImGui.PushID("texture-import");

        ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.Text));
        ImGui.TextUnformatted(Icons.Image);
        ImGui.PopStyleColor();
        ImGui.SameLine();
        ImGui.TextUnformatted(import.ShownName);
        ImGui.SameLine();
        Said(import.Kind);

        if (import.Importing)
        {
            Vector2 at = ImGui.GetCursorScreenPos();
            float size = ImGui.GetTextLineHeight();
            Turning(ImGui.GetWindowDrawList(), at + new Vector2(size / 2f, size / 2f), size * 0.38f);
            ImGui.Dummy(new Vector2(size, size));
            ImGui.SameLine();
            Said("Importing — the original is shown until it is done", WarningColor);
        }
        else if (import.Problem is { } problem)
        {
            Wrapped($"Could not be imported, so its source is drawn: {problem}", WarningColor);
        }

        BeginSettings(applied: true, previewed: true);
        if (import.Noise is { } noise)
        {
            DrawNoise(noise, import);
        }

        if (import.Packed is { } packed)
        {
            DrawPacked(packed);
        }

        DrawTextureSettings(import, import);
        ImGui.EndChild();
        DrawPinnedApply(import);
        DrawPreview(import);
        ImGui.PopID();
    }

    /// <summary>
    /// A noise texture's own settings, above its import settings: what it is made of, its size - deep
    /// as well where it is a 3D texture - and how it is shaped, held until Apply as the import settings
    /// below them are.
    /// </summary>
    private void DrawNoise(NoiseViewModel noise, ImportViewModel import)
    {
        bool deep = import.IsVolume;
        if (!ImGui.CollapsingHeader("Noise", ImGuiTreeNodeFlags.DefaultOpen))
        {
            return;
        }

        if (noise.Problem is { } problem)
        {
            Wrapped(problem, WarningColor);
        }

        Choose("Kind", NoiseViewModel.KindOptions, noise.Kind, import.SetNoiseKind, NoiseKindName);
        Placed(_inspectorPlaces, "noise:Kind");
        uint largest = deep ? NoiseFile.MostVolumeSide : NoiseFile.MostFlatSide;
        NoiseNumber("Width", "How wide it is, in texels", noise.Width, 1, largest, value => noise.Width = (uint)value);
        NoiseNumber("Height", "How tall it is, in texels", noise.Height, 1, largest, value => noise.Height = (uint)value);
        if (deep)
        {
            NoiseNumber("Depth", "How deep it is, in texels", noise.Depth, 2, NoiseFile.MostVolumeSide, value => noise.Depth = (uint)value);
        }

        NoiseNumber("Seed", "Which noise of its kind it is", noise.Seed, 0, int.MaxValue, value => noise.Seed = (uint)value);
        NoiseNumber("Frequency", "How many of its cells fit across its longest side", noise.Frequency, 1, NoiseFile.MostFrequency, value => noise.Frequency = (uint)value);
        Choose("Fractal", NoiseViewModel.FractalOptions, noise.Fractal, chosen => noise.Fractal = chosen, NoiseFractalName);
        Placed(_inspectorPlaces, "noise:Fractal");

        ImGui.BeginDisabled(!noise.HasOctaves);
        NoiseNumber("Octaves", "How many layers of it add up, each finer and fainter than the last", noise.Octaves, 1, NoiseFile.MostOctaves, value => noise.Octaves = (uint)value);
        NoiseNumber("Lacunarity", "How many times finer each octave is than the last", noise.Lacunarity, 2, 4, value => noise.Lacunarity = (uint)value);
        NoiseNumber("Gain", "How much fainter each octave is than the last, from 0 to 1", noise.Gain, 0, 1, value => noise.Gain = (float)value, fraction: true);
        ImGui.EndDisabled();

        ImGui.BeginDisabled(!noise.IsShaped);
        NoiseNumber("Black Point", "The value at and below which it is black, from 0 to 1", noise.BlackPoint, 0, 1, value => noise.BlackPoint = (float)value, fraction: true);
        NoiseNumber("White Point", "The value at and above which it is white, from 0 to 1", noise.WhitePoint, 0, 1, value => noise.WhitePoint = (float)value, fraction: true);
        bool invert = noise.Invert;
        if (Switch("Invert", ref invert, "Black for white"))
        {
            noise.Invert = invert;
        }

        Placed(_inspectorPlaces, "noise:Invert");
        ImGui.EndDisabled();
    }

    /// <summary>
    /// A packed texture's channels, above its import settings: what they are named by, and for each of
    /// red, green, blue and alpha the image it reads, which of its channels and whether turned over, or
    /// the number it holds where it reads none; held until Apply as the import settings below them are.
    /// </summary>
    private void DrawPacked(PackedTextureViewModel packed)
    {
        if (!ImGui.CollapsingHeader("Channels", ImGuiTreeNodeFlags.DefaultOpen))
        {
            return;
        }

        if (packed.Problem is { } problem)
        {
            Wrapped(problem, WarningColor);
        }

        Choose("Layout", PackedTextureViewModel.LayoutOptions, packed.Layout, chosen => packed.Layout = chosen, PackedLayoutName);
        Placed(_inspectorPlaces, "packed:Layout");

        IReadOnlyList<string> images = [.. _editor.Project.FlatImages.Where(packed.Takes)];
        string? dragged = DraggedImage is { } image && packed.Takes(image) ? image : null;
        for (int index = 0; index < PackedTextureFile.ChannelNames.Count; index++)
        {
            string key = $"packed:{PackedTextureFile.ChannelNames[index]}";
            string? texture = packed.TextureOf(index);
            bool missing = packed.IsMissing(index);
            string shown = texture is null ? "None"
                : missing ? $"Missing ({System.IO.Path.GetFileName(texture)})"
                : System.IO.Path.GetFileNameWithoutExtension(texture);

            ImGui.PushID(index);
            float width = Named(packed.LabelOf(index), "Drop an image here, or pick one with the button");
            if (AssetSlot(key, width, Icons.Image, missing ? WarningColor : null, shown, dragged, images, empty: "None", held: texture is not null && !missing ? texture : null) is { } picked)
            {
                packed.Pick(index, picked.Length == 0 ? null : picked);
            }

            ImGui.Indent();
            PackedTextureChannel channel = packed.ChannelAt(index);
            if (channel.Filled)
            {
                int at = index;
                Choose("Source Channel", PackedTextureViewModel.SourceOptions, channel.From, chosen => packed.SetFrom(at, chosen));
                Placed(_inspectorPlaces, key + ":from");
                bool invert = channel.Invert;
                if (Switch("Invert", ref invert, "Turns it over: a smoothness map read as roughness"))
                {
                    packed.SetInvert(index, invert);
                }

                Placed(_inspectorPlaces, key + ":invert");
            }
            else
            {
                float value = channel.Value;
                ImGui.SetNextItemWidth(Named("Value", "What it holds, from 0 to 1"));
                if (Drags.Float("##value", ref value, 0.005f, 0f, 1f, "%.3f", ImGuiSliderFlags.AlwaysClamp))
                {
                    packed.SetValue(index, value);
                }

                Placed(_inspectorPlaces, key + ":value");
            }

            ImGui.Unindent();
            ImGui.PopID();
        }
    }

    /// <summary>One of a noise texture's numbers, typed or dragged, from <paramref name="least"/> to <paramref name="most"/>.</summary>
    private void NoiseNumber(string label, string tip, double now, double least, double most, Action<double> set, bool fraction = false)
    {
        ImGui.SetNextItemWidth(Named(label, tip));
        if (fraction)
        {
            float value = (float)now;
            if (Drags.Float($"##noise-{label}", ref value, 0.005f, (float)least, (float)most, "%.3f", ImGuiSliderFlags.AlwaysClamp))
            {
                set(value);
            }
        }
        else
        {
            int value = (int)Math.Min(now, int.MaxValue);
            if (Drags.Int($"##noise-{label}", ref value, 0.2f, (int)least, (int)Math.Min(most, int.MaxValue), "%d", ImGuiSliderFlags.AlwaysClamp))
            {
                set(value);
            }
        }

        Placed(_inspectorPlaces, $"noise:{label}");
    }

    /// <summary>
    /// Several images' import settings, edited at once: how many and which, then the settings one
    /// image has, a dash where they differ, and Apply and Revert for all of them; see
    /// <see cref="ImportsViewModel"/>.
    /// </summary>
    private void DrawTextureImports(ImportsViewModel several)
    {
        several.Poll();
        ImGui.PushID("texture-imports");

        ImGui.TextUnformatted(Icons.Image);
        ImGui.SameLine();
        ImGui.TextUnformatted($"{several.Count} images");
        ImGui.SameLine();
        Said("texture importers");
        Wrapped(several.NamesShown());

        if (several.Importing)
        {
            Vector2 at = ImGui.GetCursorScreenPos();
            float size = ImGui.GetTextLineHeight();
            Turning(ImGui.GetWindowDrawList(), at + new Vector2(size / 2f, size / 2f), size * 0.38f);
            ImGui.Dummy(new Vector2(size, size));
            ImGui.SameLine();
            Said("Importing — the originals are shown until they are done", WarningColor);
        }

        BeginSettings(applied: true, previewed: false);
        DrawTextureSettings(several, null);
        ImGui.EndChild();
        DrawPinnedApply(several);
        ImGui.PopID();
    }

    /// <summary>
    /// A texture's import settings in their sections - Texture, Mipmaps, Sampling, Size and
    /// Compression - one image's or several images' (<paramref name="alone"/> null), a dash where those
    /// differ. What one image alone has, its Sprite Editor and the format it was imported in, is drawn
    /// only for <paramref name="alone"/>.
    /// </summary>
    private void DrawTextureSettings(ITextureImportSettings import, ImportViewModel? alone)
    {
        // A cubemap is always RGB9E5, sampled across its faces' edges, its mipmaps boxed down: it has
        // no compression, wrap or mip filter to choose.
        bool cube = import.TextureType == ImportTextureType.Cubemap && !import.Differs(TextureSetting.TextureType);

        // A 3D texture is imported as its image holds it: no mipmaps, Max Size or compression.
        bool volume = import.ShowsShape && import.Shape == ImportShape.Volume && !import.Differs(TextureSetting.Shape);

        if (ImGui.CollapsingHeader("Texture", ImGuiTreeNodeFlags.DefaultOpen))
        {
            Choose("Texture Type", ImportViewModel.TypeOptions, import.TextureType, chosen => import.TextureType = chosen, TypeName, import.Differs(TextureSetting.TextureType));
            Placed(_inspectorPlaces, "texture-type");

            if (import.ShowsShape)
            {
                Choose("Texture Shape", ImportViewModel.ShapeOptions, import.Shape, chosen => import.Shape = chosen, ShapeName, import.Differs(TextureSetting.Shape));
                Placed(_inspectorPlaces, "texture-shape");
            }

            if (volume && alone?.Noise is null)
            {
                SliceCount("Columns", "How many slices across the image holds, read left to right and then top to bottom", import.Columns, count => import.Columns = count, import.Differs(TextureSetting.Columns));
                SliceCount("Rows", "How many rows of slices the image holds", import.Rows, count => import.Rows = count, import.Differs(TextureSetting.Rows));
            }

            if (import.ShowsSpriteMode)
            {
                DrawSpriteMode(import, alone);
            }

            // A normal map's and a single channel's numbers are never color, whatever it says.
            ImGui.BeginDisabled(!import.ShowsSrgb);
            bool srgb = import.Srgb;
            if (Switch("sRGB (Color Texture)", ref srgb, "Color somebody chose, decoded from sRGB as it is sampled; off for numbers a shader reads", mixed: import.Differs(TextureSetting.Srgb)))
            {
                import.Srgb = srgb;
            }

            ImGui.EndDisabled();
        }

        if (!volume && ImGui.CollapsingHeader("Mipmaps", ImGuiTreeNodeFlags.DefaultOpen))
        {
            bool mipmapsMixed = import.Differs(TextureSetting.GenerateMipmaps);
            bool mipmaps = import.GenerateMipmaps;
            if (Switch("Generate Mipmaps", ref mipmaps, "Every smaller level down to one texel, so a texture far away is not a shimmer", mixed: mipmapsMixed))
            {
                import.GenerateMipmaps = mipmaps;
            }

            if (!cube)
            {
                ImGui.BeginDisabled(!import.GenerateMipmaps && !mipmapsMixed);
                Choose("Mipmap Filtering", ImportViewModel.MipFilterOptions, import.MipFilter, chosen => import.MipFilter = chosen, mixed: import.Differs(TextureSetting.MipFilter));
                ImGui.EndDisabled();
            }
        }

        if (ImGui.CollapsingHeader("Sampling", ImGuiTreeNodeFlags.DefaultOpen))
        {
            bool filterMixed = import.Differs(TextureSetting.Filter);
            Choose("Filter Mode", ImportViewModel.FilterOptions, import.FilterShown, chosen => import.Filter = chosen, FilterName, filterMixed);

            // Samples at a slant are taken across mipmaps, which a 3D texture has none of.
            if (!volume)
            {
                ImGui.BeginDisabled(import.FilterShown == ImportFilter.Point && !filterMixed);
                int aniso = import.Aniso;
                ImGui.SetNextItemWidth(Named("Aniso Level", "How many samples a surface seen at a slant takes of it, 1 to 16"));
                if (ImGui.SliderInt("##aniso", ref aniso, 1, 16, import.Differs(TextureSetting.Aniso) ? Mixed : "%d"))
                {
                    import.Aniso = aniso;
                }

                ImGui.EndDisabled();
            }

            if (!cube)
            {
                Choose("Wrap Mode", ImportViewModel.WrapModeOptions, import.WrapMode, chosen => import.WrapMode = chosen, WrapModeName, import.Differs(TextureSetting.WrapMode));
                if (import.WrapMode == TextureWrapMode.PerAxis && !import.Differs(TextureSetting.WrapMode))
                {
                    ImGui.Indent();
                    Choose("U", ImportViewModel.WrapOptions, import.WrapShown, chosen => import.Wrap = chosen, mixed: import.Differs(TextureSetting.WrapU));
                    Choose("V", ImportViewModel.WrapOptions, import.WrapVShown, chosen => import.WrapV = chosen, mixed: import.Differs(TextureSetting.WrapV));
                    ImGui.Unindent();
                }
            }
        }

        if (cube && ImGui.CollapsingHeader("Size", ImGuiTreeNodeFlags.DefaultOpen))
        {
            Choose("Max Face Size", ImportSettings.MaxSizes, import.MaxSize, chosen => import.MaxSize = chosen, mixed: import.Differs(TextureSetting.MaxSize));
            Placed(_inspectorPlaces, "max-face-size");
            if (alone is not null)
            {
                Named("Layout", "How the six faces lie in the image, read from its shape", text: true);
                Said(alone.CubemapLayout ?? "not imported yet");
                Placed(_inspectorPlaces, "cubemap-layout");
                Named("Format", "What the GPU is given, as it was last imported", text: true);
                Said(alone.Format);
                alone.ShownOn = null;
            }
        }
        else if (volume)
        {
            if (alone is not null && ImGui.CollapsingHeader("Size", ImGuiTreeNodeFlags.DefaultOpen))
            {
                Named("Format", "What the GPU is given, as it was last imported", text: true);
                Said(alone.Format);
                Placed(_inspectorPlaces, "volume-format");
            }

            if (alone is not null)
            {
                alone.ShownOn = null;
            }
        }
        else if (!cube && ImGui.CollapsingHeader("Size and Compression", ImGuiTreeNodeFlags.DefaultOpen))
        {
            DrawPlatformTabs(import);
            if (_textureTab is not { } platform)
            {
                Choose("Max Size", ImportSettings.MaxSizes, import.MaxSize, chosen => import.MaxSize = chosen, mixed: import.Differs(TextureSetting.MaxSize));
                Choose("Compression", ImportViewModel.CompressionOptions, import.Compression, chosen => import.Compression = chosen, CompressionName, import.Differs(TextureSetting.Compression));
                Placed(_inspectorPlaces, "compression");
                if (alone is not null)
                {
                    Named("Format", "What the GPU is given, as it was last imported", text: true);
                    Said(alone.Format);
                }
            }
            else
            {
                DrawPlatformOverride(import, alone, platform);
            }

            if (alone is not null)
            {
                alone.ShownOn = _textureTab;
            }
        }
    }

    /// <summary>How many degrees a 3D texture's cube turns for each pixel the pointer drags across its preview.</summary>
    private const float TurnPerPixel = 0.5f;

    /// <summary>A 3D texture's columns or rows of slices, a whole number from 1 to <see cref="ImportSettings.MostSlicesAcross"/>, typed or dragged.</summary>
    private void SliceCount(string label, string tip, uint now, Action<uint> set, bool mixed)
    {
        int count = (int)now;
        ImGui.SetNextItemWidth(Named(label, tip));
        if (Drags.Int($"##{label}", ref count, 0.1f, 1, (int)ImportSettings.MostSlicesAcross, mixed ? Mixed : "%d", ImGuiSliderFlags.AlwaysClamp))
        {
            set((uint)count);
        }

        Placed(_inspectorPlaces, $"slices:{label}");
    }

    /// <summary>The platforms a texture's Size and Compression may be overridden for, each a tab beside its Default, with the icon Build Settings shows it by.</summary>
    private static readonly (TexturePlatform? Platform, string Icon, string Name)[] TextureTabs =
    [
        (null, Icons.CheckCircle, "Default"),
        (TexturePlatform.Desktop, Icons.Monitor, "Desktop"),
        (TexturePlatform.Web, Icons.Globe, "Web"),
        (TexturePlatform.Android, Icons.AndroidLogo, "Android"),
        (TexturePlatform.IOS, Icons.DeviceMobile, "iOS"),
    ];

    /// <summary>Which tab of a texture's Size and Compression is shown: its Default's, or a platform's. Kept from texture to texture.</summary>
    private TexturePlatform? _textureTab;

    /// <summary>
    /// The tabs of a texture's Size and Compression: Default, then each platform's, a dot on each
    /// whose switch overrides the Default. The one clicked is <see cref="_textureTab"/>.
    /// </summary>
    private unsafe void DrawPlatformTabs(ITextureImportSettings import)
    {
        if (!ImGui.BeginTabBar("##texture-platforms"))
        {
            return;
        }

        float dot = ImGui.GetFontSize() * 0.16f;
        foreach ((TexturePlatform? platform, string icon, string name) in TextureTabs)
        {
            bool overridden = platform is { } said && import.Overridden(said);

            // Room after its name for the dot an override puts there.
            string label = $"{icon} {name}{(overridden ? "   " : string.Empty)}###{name}";
            bool shown;
            fixed (byte* bytes = System.Text.Encoding.UTF8.GetBytes(label + "\0"))
            {
                shown = ImGuiNative.igBeginTabItem(bytes, null, ImGuiTabItemFlags.None) != 0;
            }

            Vector2 min = ImGui.GetItemRectMin();
            Vector2 max = ImGui.GetItemRectMax();
            _inspectorPlaces[$"texture-tab:{name}"] = (min, max);
            if (overridden)
            {
                ImGui.GetWindowDrawList().AddCircleFilled(
                    new Vector2(max.X - ImGui.GetStyle().FramePadding.X - dot * 1.5f, (min.Y + max.Y) * 0.5f),
                    dot,
                    ImGui.GetColorU32(WarningColor));
            }

            if (shown)
            {
                _textureTab = platform;
                ImGui.EndTabItem();
            }
        }

        ImGui.EndTabBar();
    }

    /// <summary>
    /// A platform's tab of a texture's Size and Compression: its switch, then its Max Size and
    /// Compression, and on Android and iOS the ASTC block its Format names, each grayed while the
    /// switch is off, when they say the Default's; and what the platform takes of it, as it was last
    /// imported. Each is named as the editor says the platform, iOS's as iOS.
    /// </summary>
    private void DrawPlatformOverride(ITextureImportSettings import, ImportViewModel? alone, TexturePlatform platform)
    {
        string name = TexturePlatforms.Shown(platform);
        bool overridden = import.Overridden(platform);
        bool overrideMixed = import.DiffersOn(platform, TextureSetting.Override);
        if (Switch($"Override for {name}", ref overridden, $"Its own Max Size and Compression for {name}, in place of the Default's", mixed: overrideMixed))
        {
            import.SetOverridden(platform, overridden);
        }

        Placed(_inspectorPlaces, $"override:{name}");
        ImGui.BeginDisabled(!overridden && !overrideMixed);
        Choose("Max Size", ImportSettings.MaxSizes, import.MaxSizeOn(platform), chosen => import.SetMaxSizeOn(platform, chosen), mixed: import.DiffersOn(platform, TextureSetting.MaxSize));
        Placed(_inspectorPlaces, $"max-size:{name}");
        Choose("Compression", ImportViewModel.CompressionOptions, import.CompressionOn(platform), chosen => import.SetCompressionOn(platform, chosen), CompressionName, import.DiffersOn(platform, TextureSetting.Compression));
        Placed(_inspectorPlaces, $"compression:{name}");
        if (TexturePlatforms.IsPhone(platform))
        {
            ImGui.BeginDisabled(import.CompressionOn(platform) == ImportCompression.Uncompressed);
            Choose("Format", ImportViewModel.FormatOptions, import.FormatOn(platform), chosen => import.SetFormatOn(platform, chosen), FormatName, import.DiffersOn(platform, TextureSetting.Format));
            Placed(_inspectorPlaces, $"format:{name}");
            ImGui.EndDisabled();
        }

        ImGui.EndDisabled();
        if (alone is not null)
        {
            Named("Format", $"What {name}'s GPU is given, as it was last imported for it", text: true);
            Said(alone.FormatShownOn(platform));
        }
    }

    /// <summary>A phone's Format as its list names it.</summary>
    private static string FormatName(ImportFormat format) => format switch
    {
        ImportFormat.Astc4x4 => "ASTC 4x4",
        ImportFormat.Astc5x5 => "ASTC 5x5",
        ImportFormat.Astc6x6 => "ASTC 6x6",
        ImportFormat.Astc8x8 => "ASTC 8x8",
        _ => "Automatic",
    };

    /// <summary>
    /// A texture's preview, at its inspector's foot: its row - Volume or Slice for a 3D texture, which
    /// channel, and the mipmap or the slice - the picture fitted into the rest, and what it is in words
    /// under the picture. A drag across a 3D texture's cube turns it.
    /// </summary>
    private void DrawPreview(ImportViewModel import)
    {
        ImGui.PushID("texture-preview");
        if (!PreviewRow() || import.Preview is null)
        {
            ImGui.PopID();
            return;
        }

        // A 3D texture is seen whole, a cube of smoke, or a slice at a time.
        if (import.PreviewDepth > 1)
        {
            foreach ((bool sliced, string name) in (ReadOnlySpan<(bool, string)>)[(false, "Volume"), (true, "Slice")])
            {
                if (PreviewChoice(name, import.PreviewsSlices == sliced))
                {
                    import.PreviewsSlices = sliced;
                }
            }
        }

        foreach (PreviewChannel channel in ImportViewModel.ChannelOptions)
        {
            if (PreviewChoice(channel == PreviewChannel.Rgb ? "RGB" : channel.ToString()[..1], import.PreviewChannel == channel))
            {
                import.PreviewChannel = channel;
            }
        }

        if (import.Imported is { Made.Levels: > 1 and var levels })
        {
            int level = (int)import.PreviewLevel;
            if (PreviewSlider("##mip", "preview:mip", ref level, (int)levels - 1, "mip %d"))
            {
                import.PreviewLevel = (uint)level;
            }
        }
        else if (import.PreviewDepth > 1 && import.PreviewsSlices)
        {
            int slice = (int)import.PreviewSlice;
            if (PreviewSlider("##slice", "preview:slice", ref slice, (int)import.PreviewDepth - 1, "slice %d"))
            {
                import.PreviewSlice = (uint)slice;
            }
        }

        // Asked for after the buttons and the slider: one of them may have just made a new picture,
        // and the old one's pixels uploaded under the new one's version would never be replaced.
        if (import.Preview is not { } preview)
        {
            ImGui.PopID();
            return;
        }

        if (UploadPreview(import, import.PreviewVersion, preview, import.Path))
        {
            Vector2 size = FittedPicture(preview.Width, preview.Height, ImGui.GetTextLineHeightWithSpacing());
            Vector2 corner = ImGui.GetCursorScreenPos();
            ImGui.Image((IntPtr)PreviewTexture, size);
            Placed(_inspectorPlaces, "preview");

            // A 3D texture's cube turns with the pointer dragging across it: its yaw is where it is seen
            // from, which goes round the other way.
            if (import.PreviewDepth > 1 && !import.PreviewsSlices)
            {
                ImGui.SetCursorScreenPos(corner);
                ImGui.InvisibleButton("##turn-volume", size);
                if (ImGui.IsItemActive() && ImGui.GetIO().MouseDelta is { } moved && moved != Vector2.Zero)
                {
                    import.TurnPreview(-moved.X * TurnPerPixel, moved.Y * TurnPerPixel);
                }
            }
        }

        PreviewLine(import.PreviewInfo, "preview-info");
        ImGui.PopID();
    }

    /// <summary>
    /// Puts a texture's preview, <paramref name="picture"/>, in <see cref="PreviewTexture"/>: once for
    /// each picture, told apart by what it is of and its <paramref name="version"/>. Whether it is
    /// there to be drawn: a frame naming a texture that was never set is refused whole.
    /// </summary>
    private bool UploadPreview(object of, int version, TexturePreview picture, string path)
    {
        if (!ReferenceEquals(_previewOf, of) || _previewVersion != version)
        {
            _previewOf = of;
            _previewVersion = version;
            _previewShown = false;

            try
            {
                UploadTexture?.Invoke(PreviewTexture, picture.Width, picture.Height, picture.Pixels);
                _previewShown = UploadTexture is not null;
            }
            catch (AbyssException refused)
            {
                Log.Write(LogSeverity.Warning, "texture", $"{path}'s preview could not be shown: {refused.Message}");
            }
        }

        return _previewShown;
    }

    /// <summary>
    /// One of a preview's choices on its row, a word, after the last or on a row of its own where the
    /// inspector is too narrow for it there; lit while it is the one chosen. Its place is
    /// <c>preview:</c> and the word, to a test.
    /// </summary>
    /// <returns>Whether it was clicked.</returns>
    private bool PreviewChoice(string name, bool chosen)
    {
        ImGui.SameLine();
        if (ImGui.GetContentRegionAvail().X < ImGui.CalcTextSize(name).X + (ImGui.GetStyle().FramePadding.X * 2f))
        {
            ImGui.NewLine();
        }

        ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetColorU32(chosen ? ImGuiCol.ButtonActive : ImGuiCol.Button));
        bool pressed = Buttons.Text(name);
        ImGui.PopStyleColor();
        Placed(_inspectorPlaces, $"preview:{name}");
        return pressed;
    }

    /// <summary>
    /// How big a picture <paramref name="width"/> by <paramref name="height"/> is drawn in the rest of
    /// a preview, <paramref name="under"/> kept below it, as large as fits whole; the cursor moved
    /// across so it is drawn in the middle.
    /// </summary>
    private static Vector2 FittedPicture(float width, float height, float under)
    {
        Vector2 room = ImGui.GetContentRegionAvail() - new Vector2(0f, under);
        float scale = MathF.Max(MathF.Min(room.X / MathF.Max(width, 1f), room.Y / MathF.Max(height, 1f)), 0.01f);
        var size = new Vector2(MathF.Max(width * scale, 1f), MathF.Max(height * scale, 1f));
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max((room.X - size.X) / 2f, 0f));
        return size;
    }

    /// <summary>A line of a preview in words, under its picture: cut to the room there is, the whole of it under the pointer.</summary>
    private void PreviewLine(string said, string place)
    {
        if (said.Length == 0)
        {
            return;
        }

        string shown = Fit(said, ImGui.GetContentRegionAvail().X);
        Said(shown);
        Placed(_inspectorPlaces, place);
        if (shown != said)
        {
            Tooltips.ForItem(said);
        }
    }

    /// <summary>
    /// A sound clip's import settings: its name and kind, then its Load Type and the rest scrolling over
    /// Apply and Revert and its preview, as a texture's are.
    /// </summary>
    private void DrawAudioClip(AudioClipViewModel clip)
    {
        ImGui.PushID("audio-clip");

        ImGui.PushStyleColor(ImGuiCol.Text, AudioColor);
        ImGui.TextUnformatted(Icons.FileAudio);
        ImGui.PopStyleColor();
        ImGui.SameLine();
        ImGui.TextUnformatted(clip.ShownName);
        ImGui.SameLine();
        Said(clip.Kind);

        if (clip.Identity.Length > 0)
        {
            Said(clip.Identity);
        }

        if (clip.Importing)
        {
            Vector2 at = ImGui.GetCursorScreenPos();
            float size = ImGui.GetTextLineHeight();
            Turning(ImGui.GetWindowDrawList(), at + new Vector2(size / 2f, size / 2f), size * 0.38f);
            ImGui.Dummy(new Vector2(size, size));
            ImGui.SameLine();
            Said("Importing — its file is played until it is done", WarningColor);
        }
        else if (clip.Problem is { } problem)
        {
            Wrapped($"Could not be imported, so its file is played: {problem}", WarningColor);
        }

        BeginSettings(applied: true, previewed: true);
        bool mono = clip.ForceToMono;
        if (Switch("Force To Mono", ref mono, "Mixes its channels into one as it is imported: half as big, and heard the same from both sides"))
        {
            clip.ForceToMono = mono;
        }

        Placed(_inspectorPlaces, "force-to-mono");

        Choose("Load Type", AudioClipViewModel.LoadTypes, clip.LoadType, chosen => clip.LoadType = chosen, AudioClipViewModel.NameOf);
        Placed(_inspectorPlaces, "load-type");
        Tooltips.ForItem("How it is kept once loaded: decoded whole, kept as the file's bytes and decoded as it plays, or read from the file as it plays, for music and what else is long");

        Choose("Compression Format", AudioClipViewModel.Compressions, clip.Compression, chosen => clip.Compression = chosen, AudioClipViewModel.NameOf);
        Placed(_inspectorPlaces, "compression-format");
        Tooltips.ForItem("As Encoded plays and packs its file as it is; Vorbis, ADPCM and PCM encode it into the project's cache as it is imported, which a build packs");

        // Vorbis's quality, under it, only for Vorbis.
        if (clip.Compression == AudioCompression.Vorbis)
        {
            ImGui.Indent();
            int quality = clip.Quality;
            ImGui.SetNextItemWidth(Named("Quality", "From 1, the smallest, to 100, the nearest its file"));
            if (ImGui.SliderInt("##quality", ref quality, AudioEncoding.LeastQuality, AudioEncoding.MostQuality))
            {
                clip.Quality = quality;
            }

            Placed(_inspectorPlaces, "quality");
            ImGui.Unindent();
        }

        Choose("Sample Rate Setting", AudioClipViewModel.RateSettings, clip.OverridesSampleRate, chosen => clip.OverridesSampleRate = chosen, AudioClipViewModel.NameOfRateSetting);
        Placed(_inspectorPlaces, "sample-rate-setting");
        Tooltips.ForItem("Its own sample rate, or a lower one it is resampled to as it is imported");

        // The rate it is lowered to, under it, only while it is overridden.
        if (clip.OverridesSampleRate)
        {
            ImGui.Indent();
            Choose("Sample Rate", AudioClipViewModel.SampleRates, clip.SampleRate, chosen => clip.SampleRate = chosen, AudioClipViewModel.NameOfRate);
            Placed(_inspectorPlaces, "sample-rate");
            ImGui.Unindent();
        }

        Said(clip.Sizes);
        Placed(_inspectorPlaces, "sizes");
        ImGui.EndChild();
        DrawPinnedApply(clip);
        DrawSound(sound => sound.Follow(clip));
        ImGui.PopID();
    }

    /// <summary>
    /// A text file picked in the Project panel: Import As, None or License, and for a license what it
    /// covers, its name and its URL, written by Apply; then its text, as a script's is shown. See
    /// <see cref="TextFileViewModel"/>.
    /// </summary>
    private void DrawTextFile(TextFileViewModel file)
    {
        // The text as a script's is read again, a few times a second.
        double now = ImGui.GetTime();
        if (now - _scriptLooked >= ScriptLookEvery)
        {
            _scriptLooked = now;
            file.Text.Refresh();
        }

        ImGui.PushID("text-file");

        ImGui.TextUnformatted(TextIconOf(file.Path));
        ImGui.SameLine();
        ImGui.TextUnformatted(file.ShownName);
        ImGui.SameLine();
        Said(file.Kind);

        if (file.Identity.Length > 0)
        {
            Said(file.Identity);
        }

        Choose("Import As", TextFileViewModel.Imports, file.ImportAs, chosen => file.ImportAs = chosen, TextFileViewModel.NameOf);
        Placed(_inspectorPlaces, "import-as");
        Tooltips.ForItem("None keeps it as a note a build leaves out; License has every build write its text into the third-party notices beside the game");

        if (file.IsLicense)
        {
            ImGui.Indent();
            string covers = file.Covers;
            ImGui.SetNextItemWidth(Named("Covers", "What the license is for, as the notices list it: the folder it is in until something else is typed"));
            if (ImGui.InputTextWithHint("##covers", file.CoversByDefault, ref covers, NameLimit))
            {
                file.Covers = covers;
            }

            Placed(_inspectorPlaces, "covers");

            string license = file.License;
            ImGui.SetNextItemWidth(Named("License", "The license's name, as the notices list it beside what it covers: an SPDX name such as OFL-1.1, or its own"));
            if (ImGui.InputText("##license", ref license, NameLimit))
            {
                file.License = license;
            }

            Placed(_inspectorPlaces, "license");

            string url = file.Url;
            ImGui.SetNextItemWidth(Named("URL", "Where what it covers comes from, listed after the license's name"));
            if (ImGui.InputText("##url", ref url, NameLimit * 2))
            {
                file.Url = url;
            }

            Placed(_inspectorPlaces, "url");
            ImGui.Unindent();
        }

        ImGui.BeginDisabled(!file.Changed);
        if (Buttons.Text("Apply"))
        {
            file.Apply.Execute();
        }

        Placed(_inspectorPlaces, "text:apply");
        ImGui.SameLine();
        if (Buttons.Text("Revert"))
        {
            file.Revert.Execute();
        }

        ImGui.EndDisabled();

        if (file.Note.Length > 0)
        {
            Said(file.Note);
        }

        if (ImGui.CollapsingHeader("Text", ImGuiTreeNodeFlags.DefaultOpen))
        {
            if (Buttons.Text("Open"))
            {
                file.Text.Open.Execute();
            }

            (Vector2, Vector2) open = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

            if (file.Text.Note.Length > 0)
            {
                Said(file.Text.Note);
                _scriptDrawn = new ScriptDrawing(open, (ImGui.GetItemRectMin(), ImGui.GetItemRectMax()), -1, -1, 0f, 0f);
            }
            else
            {
                DrawScriptText(file.Text, open);
            }
        }

        ImGui.PopID();
    }

    /// <summary>A waveform's peaks: an amber.</summary>
    private static readonly Vector4 WaveColor = new(0xe9 / 255f, 0xa3 / 255f, 0x3b / 255f, 1f);

    /// <summary>What a waveform is drawn on: a near-black of the panel's.</summary>
    private static readonly Vector4 WaveGround = new(0x14 / 255f, 0x17 / 255f, 0x1d / 255f, 1f);

    /// <summary>The line parting a waveform's channels, and its row from it.</summary>
    private static readonly Vector4 WaveParting = new(0x2c / 255f, 0x32 / 255f, 0x3d / 255f, 1f);

    /// <summary>
    /// A sound clip heard in its inspector, at its foot: its row of Play - Stop while it plays - and
    /// Loop, lit while it is on, and where it is and how long it is at the row's right end; a line of
    /// what its file holds; and its waveform filling the rest, a row a channel, the playhead a white
    /// line, a click on it playing from there. Folded away, nothing is heard. See <see cref="SoundPreview"/>,
    /// which <paramref name="follow"/> tells what it is of.
    /// </summary>
    private void DrawSound(Action<SoundPreview> follow)
    {
        // The row's right end, from its start.
        float right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
        ImGui.PushID("sound-preview");
        if (!PreviewRow())
        {
            ImGui.PopID();
            return;
        }

        SoundPreview sound = _editor.Sounds;
        follow(sound);
        _soundFollowed = true;

        bool playing = sound.Playing;
        PreviewFlow();
        if (PreviewButton("sound-play", playing ? Icons.Stop : Icons.Play, false, playing ? "Stop" : "Play it from its start"))
        {
            if (playing)
            {
                sound.Stop();
            }
            else
            {
                sound.Play();
            }
        }

        bool looping = sound.Loop;
        PreviewFlow();
        if (PreviewButton("sound-loop", Icons.Repeat, looping, looping ? "Loop: it plays again from its start each time it ends" : "Loop: play it once"))
        {
            sound.Loop = !looping;
        }

        string time = sound.Time;
        ImGui.SameLine();
        ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX(), right - ImGui.CalcTextSize(time).X));
        ImGui.AlignTextToFramePadding();
        Said(time);
        Placed(_inspectorPlaces, "sound-time");

        PreviewLine(sound.Info, "sound-info");

        // The waveform, a click on it playing from there; no tooltip over a picture.
        Vector2 min = ImGui.GetCursorScreenPos();
        float width = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        float height = MathF.Max(1f, ImGui.GetContentRegionAvail().Y);
        bool clicked = ImGui.InvisibleButton("##waveform", new Vector2(width, height)) && sound.Length > 0;
        ImGui.PopID();
        if (clicked)
        {
            sound.Play(Math.Clamp((ImGui.GetMousePos().X - min.X) / width, 0f, 1f) * sound.Length);
        }

        Placed(_inspectorPlaces, "sound-wave");
        Vector2 max = min + new Vector2(width, height);
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(min, max, ImGui.GetColorU32(WaveGround));
        draw.AddLine(min, new Vector2(max.X, min.Y), ImGui.GetColorU32(WaveParting));

        if (sound.Peaks is not { } peaks || peaks.Shape.Channels == 0)
        {
            return;
        }

        int channels = (int)peaks.Shape.Channels;
        float row = height / channels;
        uint wave = ImGui.GetColorU32(WaveColor);
        uint middle = ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.06f));
        int columns = (int)width;
        WaveDrawn = (channels, columns);

        for (int channel = 0; channel < channels; channel++)
        {
            float center = min.Y + (row * channel) + (row / 2f);
            draw.AddLine(new Vector2(min.X, center), new Vector2(max.X, center), middle);
            if (channel > 0)
            {
                draw.AddLine(new Vector2(min.X, min.Y + (row * channel)), new Vector2(max.X, min.Y + (row * channel)), ImGui.GetColorU32(WaveParting));
            }

            // Each pixel the lowest and highest of the columns it covers.
            for (int x = 0; x < columns; x++)
            {
                int from = x * peaks.Columns / columns;
                int to = Math.Max(from + 1, (x + 1) * peaks.Columns / columns);
                float low = 0f;
                float high = 0f;
                for (int column = from; column < to && column < peaks.Columns; column++)
                {
                    (float least, float most) = peaks.At(channel, column);
                    low = MathF.Min(low, least);
                    high = MathF.Max(high, most);
                }

                float top = center - (high * row * 0.45f);
                float bottom = MathF.Max(top + 1f, center - (low * row * 0.45f));
                draw.AddRectFilled(new Vector2(min.X + x, top), new Vector2(min.X + x + 1, bottom), wave);
            }
        }

        // The playhead.
        if (sound.Length > 0)
        {
            float x = min.X + MathF.Round((float)(sound.Position / sound.Length) * width);
            draw.AddLine(new Vector2(x + 0.5f, min.Y), new Vector2(x + 0.5f, max.Y), ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 1f)));
            Playhead = x - min.X;
        }
    }

    /// <summary>
    /// An image of the Sprite type's Sprite Mode, Single or Multiple, and for Multiple the Sprite
    /// Editor it is cut in and how many slices it has. Settings not applied are asked about before
    /// the Sprite Editor opens, as they would not be what it shows.
    /// </summary>
    private void DrawSpriteMode(ITextureImportSettings settings, ImportViewModel? import)
    {
        Choose("Sprite Mode", ImportViewModel.SpriteModeOptions, settings.SpriteMode, chosen => settings.SpriteMode = chosen, mixed: settings.Differs(TextureSetting.SpriteMode));
        Placed(_inspectorPlaces, "sprite-mode");

        double perUnit = settings.PixelsPerUnit;
        ImGui.SetNextItemWidth(Named("Pixels Per Unit", "How many of the image's pixels make one world unit: at 100, a 64-pixel sprite is 0.64 units, and a unit is a meter to Physics 2D"));
        if (Drag("##pixels-per-unit", ref perUnit, settings.Differs(TextureSetting.PixelsPerUnit)) && perUnit > 0)
        {
            settings.PixelsPerUnit = (float)perUnit;
        }

        Placed(_inspectorPlaces, "pixels-per-unit");

        // The Sprite Editor cuts one image: several are cut each alone.
        if (import is null || import.SpriteMode != SpriteMode.Multiple)
        {
            return;
        }

        Named(string.Empty, null);
        if (Buttons.Text($"{Icons.SquaresFour} Sprite Editor"))
        {
            if (import.Changed)
            {
                _sheetAsked = import;
            }
            else
            {
                _editor.OpenSpriteEditor(import.Path);
            }
        }

        Placed(_inspectorPlaces, "sprite-editor");
        ImGui.SameLine();
        Said(import.SliceCount == 1 ? "1 slice" : $"{import.SliceCount} slices");
        DrawApplyFirst();
    }

    /// <summary>
    /// Asks, as the Sprite Editor is opened, whether to apply an image's import settings that are not
    /// applied yet: Apply, and the Sprite Editor opens on what they make; Cancel, and nothing does.
    /// </summary>
    private void DrawApplyFirst()
    {
        if (_sheetAsked is not { } import)
        {
            return;
        }

        if (!ImGui.IsPopupOpen(ApplyFirstTitle))
        {
            ImGui.OpenPopup(ApplyFirstTitle);
        }

        bool open = true;
        if (!Dialogs.Begin(ApplyFirstTitle, ref open, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings))
        {
            if (!open)
            {
                _sheetAsked = null;
            }

            return;
        }

        ImGui.TextUnformatted($"Unapplied import settings for '{import.Path}'.");
        ImGui.TextUnformatted("Apply them and go on to the Sprite Editor?");
        ImGui.Spacing();

        var button = new Vector2(ImGui.GetFontSize() * 6f, 0f);
        bool yes = Buttons.Text("Apply", button);
        Placed(_inspectorPlaces, "apply-first:yes");
        yes = yes || ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false);

        ImGui.SameLine();
        bool no = Buttons.Text("Cancel", button);
        Placed(_inspectorPlaces, "apply-first:no");
        no = no || Popups.Escaped() || !open;

        if (yes || no)
        {
            ImGui.CloseCurrentPopup();
            _sheetAsked = null;
            if (yes && !no && (import.Save() || !import.Changed))
            {
                _editor.OpenSpriteEditor(import.Path);
            }
        }

        ImGui.EndPopup();
    }
}
