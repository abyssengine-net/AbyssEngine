using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App;

/// <summary>
/// The Inspector's slots and lists: a material, a texture, an asset, an entity or a data asset put
/// in a field, a list of values, and the choices of an enum, an audio bus or a sorting layer.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>
    /// What the material an entity is drawn with holds, headed by the material's name at the foot of
    /// the inspector: an asset of its own, which other entities may be drawn with too, given in the
    /// Mesh Material 3D section's slot.
    /// </summary>
    private void DrawMaterial(MaterialViewModel material)
    {
        string named = material.IsMissing ? $"Missing ({MaterialShown(material.Name)})" : MaterialShown(material.Name);
        if (!ImGui.CollapsingHeader($"{Icons.Sphere} {named}###surface", ImGuiTreeNodeFlags.DefaultOpen))
        {
            return;
        }

        ImGui.PushID("surface");
        Said(material.Source);
        if (!material.IsMissing)
        {
            DrawMaterialRows(material, null);
        }

        ImGui.PopID();
    }

    /// <summary>What a switch standing for a marker's absence says when the pointer rests on its name.</summary>
    private static string? MarkerTip(string marker) => marker switch
    {
        MeshEditor.NoShadowCast => "Whether the mesh casts shadows from the lights that cast them",
        MeshEditor.NoShadowReceived => "Whether shadows fall on the mesh",
        _ => null,
    };

    /// <summary>
    /// What a material slot calls a material: a material file by its name, a model's as
    /// <c>model › Stone</c> by its label's name, and any other by its id.
    /// </summary>
    private static string MaterialShown(string key)
    {
        if (MaterialFiles.Is(key))
        {
            return System.IO.Path.GetFileNameWithoutExtension(key);
        }

        int hash = key.IndexOf('#', StringComparison.Ordinal);
        return hash < 0 ? key : $"{System.IO.Path.GetFileNameWithoutExtension(key[..hash])} › {ModelLabels.Named(key[(hash + 1)..])}";
    }

    /// <summary>
    /// The mesh or the material an entity is drawn with, as a slot: a model or a material file
    /// dropped on it from the Project panel, or one picked from its list, given to every entity
    /// picked as one change. A dash where those picked differ.
    /// </summary>
    private void DrawAssetSlotRow(AssetSlotRow slot)
    {
        IReadOnlyList<ulong> picked = [.. _editor.Hierarchy.PickedIds];

        if (slot.Kind is AssetSlotKind.Material or AssetSlotKind.UiMaterial)
        {
            bool element = slot.Kind == AssetSlotKind.UiMaterial;
            float wide = Named(
                slot.Label,
                element
                    ? "What it is drawn with, above its background and its image and below its text: drop a material file running a UI shader here, or one running a text shader to draw its letters, or pick one with the button"
                    : "What it is drawn with: drop a material file here, or a model's material unfolded in the Project panel, or pick one with the button",
                code: slot.Code);
            string named = slot.Mixed ? "—"
                : _editor.Inspector.Material is { IsMissing: true } missing && missing.Name == slot.Key ? $"Missing ({MaterialShown(slot.Key)})"
                : MaterialShown(slot.Key);
            IReadOnlyList<string> listed = element ? _editor.Project.UiMaterials : [.. _editor.Project.Materials, .. _editor.Project.ImportedMaterialParts];
            if (AssetSlot(element ? "ui-material-slot" : "material-slot", wide, Icons.Sphere, MaterialFiles.Is(slot.Key) ? MaterialColor : null, named, element ? DraggedMaterial : DraggedMaterial ?? DraggedModelMaterial, listed, empty: null, held: slot.Mixed ? null : slot.Key) is { Length: > 0 } file)
            {
                _editor.Assign(picked, file);
            }

            return;
        }

        float width = Named(slot.Label, "The mesh it is drawn as: drop a model here for its first mesh, or one of its meshes unfolded in the Project panel, or pick a built-in one or a model's with the button", code: slot.Code);
        string shown = slot.Mixed ? "—" : _editor.MeshShown(slot.Key);
        IReadOnlyList<MeshChoice> choices = _editor.MeshChoices();
        var names = new Dictionary<string, string>(choices.Count, StringComparer.Ordinal);
        foreach (MeshChoice choice in choices)
        {
            names[choice.Key] = choice.Shown;
        }

        if (AssetSlot("mesh-slot", width, Icons.CubeTransparent, null, shown, DraggedMesh ?? DraggedModel, [.. names.Keys], empty: null, key => names.GetValueOrDefault(key, key), key => !key.Contains('#', StringComparison.Ordinal) ? "Built In" : ModelImporter.IsModel(AssetDatabase.Source(key)) ? "Models" : "Imported", held: slot.Mixed ? null : slot.Key) is { Length: > 0 } picked2)
        {
            // A model dropped is its first mesh; a built-in one's name has no extension, a model's path has.
            bool mesh = picked2.Contains('#', StringComparison.Ordinal) || !picked2.Contains('.', StringComparison.Ordinal);
            if ((mesh ? picked2 : _editor.FirstMeshOf(picked2)) is { } dropped)
            {
                _editor.SetMesh(picked, dropped);
            }
        }
    }

    /// <summary>
    /// A material file picked in the Project panel: its name, the shader it runs, picked from a
    /// list, and what its material holds, edited where it is shown and saved to the file.
    /// </summary>
    private void DrawMaterialFile(MaterialFileViewModel file)
    {
        ImGui.PushID("material-file");

        ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(MaterialColor));
        ImGui.TextUnformatted(Icons.Sphere);
        ImGui.PopStyleColor();
        ImGui.SameLine();
        ImGui.TextUnformatted(file.ShownName);

        if (file.Problem is { } problem)
        {
            Wrapped(problem);
            ImGui.PopID();
            return;
        }

        if (file.Material is not { } material)
        {
            Said("reading the file");
            ImGui.PopID();
            return;
        }

        // Its rows scroll over its picture, which stays at the inspector's foot, or its row alone
        // where it is folded away; see DrawMaterialPreview. It saves as it is edited: no Apply.
        BeginSettings(applied: false, previewed: true);
        ImGui.SetNextItemWidth(Named("Shader", "What the material runs: Bevy's own surface, or one of the game's shaders"));
        bool open = ImGui.BeginCombo("##shader", file.ShaderTitle, ImGuiComboFlags.HeightLarge);
        Placed(_inspectorPlaces, "shader");
        if (open)
        {
            DrawShaderList(file);
            ImGui.EndCombo();
        }

        DrawMaterialRows(material, file);
        ImGui.EndChild();
        ImGui.PopID();
    }

    /// <summary>
    /// A material's Shader list: a search box, which has the keyboard as the list opens, over Bevy's
    /// own surface, the game's shaders in their folders and each package's under its name; typed
    /// into, the shaders it finds, each with where it is, Enter picking the first.
    /// </summary>
    private void DrawShaderList(MaterialFileViewModel file)
    {
        if (ImGui.IsWindowAppearing())
        {
            _shaderSearch = string.Empty;
            ImGui.SetKeyboardFocusHere();
        }

        ImGui.SetNextItemWidth(-1f);
        bool enter = ImGui.InputTextWithHint("##shader-search", "Search", ref _shaderSearch, SearchLimit, ImGuiInputTextFlags.EnterReturnsTrue);
        Placed(_inspectorPlaces, "shader-search");

        if (_shaderSearch.Trim().Length == 0)
        {
            ShaderTree menu = file.ShaderMenu;
            DrawShaderItem(file, menu.Standard);
            DrawShaderFolder(file, menu.Game, string.Empty);
            if (menu.Packages.Count > 0)
            {
                ImGui.Separator();
                ImGui.PushID("packages");
                foreach (ShaderFolder package in menu.Packages)
                {
                    DrawShaderSubmenu(file, package, "package:");
                }

                ImGui.PopID();
            }

            return;
        }

        IReadOnlyList<ShaderChoice> found = file.ShadersMatching(_shaderSearch);
        if (enter && found.Count > 0)
        {
            file.PickShader(found[0].Shader);
            ImGui.CloseCurrentPopup();
        }

        if (found.Count == 0)
        {
            Dim("No shader by that name.");
        }

        float edge = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
        foreach (ShaderChoice choice in found)
        {
            DrawShaderItem(file, choice, ImGuiSelectableFlags.AllowOverlap);

            // Where it is, faintly, as Add Component says where a component comes from.
            if (choice.Place.Length > 0)
            {
                ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX(), edge - ImGui.CalcTextSize(choice.Place).X));
                Dim(choice.Place);
            }
        }
    }

    /// <summary>A folder of the Shader list: its folders, each a submenu, then its shaders.</summary>
    private void DrawShaderFolder(MaterialFileViewModel file, ShaderFolder folder, string placed)
    {
        foreach (ShaderFolder inside in folder.Folders)
        {
            DrawShaderSubmenu(file, inside, placed);
        }

        foreach (ShaderChoice choice in folder.Shaders)
        {
            DrawShaderItem(file, choice);
        }
    }

    private void DrawShaderSubmenu(MaterialFileViewModel file, ShaderFolder folder, string placed)
    {
        bool open = Buttons.BeginMenu(folder.Name);
        Placed(_inspectorPlaces, $"shader-folder:{placed}{folder.Name}");
        if (open)
        {
            DrawShaderFolder(file, folder, $"{placed}{folder.Name}/");
            ImGui.EndMenu();
        }
    }

    /// <summary>One shader of the Shader list, by its name, ticked where the material runs it.</summary>
    private void DrawShaderItem(MaterialFileViewModel file, ShaderChoice choice, ImGuiSelectableFlags flags = ImGuiSelectableFlags.None)
    {
        ImGui.PushID(choice.Shader);
        if (Buttons.Selectable(choice.Name, choice.Shader == file.Shader, flags))
        {
            file.PickShader(choice.Shader);
        }

        ImGui.PopID();
        Placed(_inspectorPlaces, "shader:" + choice.Shader);
    }

    /// <summary>
    /// A model's materials, a row for each by its name in the file: the material file it is drawn as
    /// instead of its own - dropped on its slot or picked with the button, written with Apply - and
    /// Extract Materials under them, which writes each as a file and gives it to it at once.
    /// </summary>
    /// <remarks>
    /// Each material's slot, then Extract Materials, then Apply and Revert below every section.
    /// </remarks>
    private void DrawModelMaterials(ImportViewModel import)
    {
        IReadOnlyList<ModelMaterialSlot> slots = import.MaterialSlots;
        if (slots.Count == 0)
        {
            Said(import.Importing || import.ModelImported is null ? "Listed once it is imported." : "It has no materials.");
            return;
        }

        for (int at = 0; at < slots.Count; at++)
        {
            ImGui.PushID(at);
            DrawModelMaterialSlot(import, slots[at]);
            ImGui.PopID();
        }

        ImGui.BeginDisabled(!import.Extract.CanExecute());
        if (Buttons.Text("Extract Materials"))
        {
            import.Extract.Execute();
        }

        ImGui.EndDisabled();
        Placed(_inspectorPlaces, "extract");
        Tooltips.ForItem($"Writes each of them as a material file in {MaterialExtraction.FolderOf(import.Path)}, the images the model carries beside them, and gives each to its material");
    }

    /// <summary>
    /// A material of a model as a slot of its import settings: its own, or a material file dropped on
    /// it or picked, to be written with Apply; and under it its keys, where the model is addressable.
    /// </summary>
    private void DrawModelMaterialSlot(ImportViewModel import, ModelMaterialSlot slot)
    {
        float width = Named(slot.Name, "What it is drawn as: its own, as the model has it, or a material file dropped here or picked with the button");
        string shown = slot.File is null ? "The model's own" : System.IO.Path.GetFileNameWithoutExtension(slot.File);
        if (AssetSlot("model-material", width, Icons.Sphere, slot.File is null ? null : MaterialColor, shown, DraggedMaterial, _editor.Project.Materials, empty: "The model's own", held: slot.File) is { } picked)
        {
            import.SetMaterial(slot.Name, picked);
        }

        // Its key, where the model is addressable, picked and copied as the model's own is.
        IReadOnlyList<string> keys = import.KeysOf(slot);
        for (int key = 0; key < keys.Count; key++)
        {
            string shownKey = keys[key];
            ImGui.PushID(key);
            ImGui.SetNextItemWidth(-1f);
            ImGui.InputText("##key", ref shownKey, NameLimit, ImGuiInputTextFlags.ReadOnly);
            Placed(_inspectorPlaces, $"material-key:{slot.Name}:{key}");
            ImGui.PopID();
        }
    }

    /// <summary>
    /// What a material holds, as rows: Bevy's own surface's switches, alpha mode, numbers and
    /// texture slots, or what a game's shader names. Its texture slots take an image dropped on them
    /// or picked, where it is a file's being shown as one.
    /// </summary>
    private void DrawMaterialRows(MaterialViewModel material, MaterialFileViewModel? file)
    {
        if (material.Shaded is { } shaded)
        {
            bool sides = shaded.DoubleSided;
            if (Switch("Double Sided", ref sides))
            {
                shaded.DoubleSided = sides;
            }

            Placed(_inspectorPlaces, "shader-double-sided");

            Choose("Alpha Mode", shaded.AlphaModeOptions, shaded.AlphaMode, chosen => shaded.AlphaMode = chosen);
            Placed(_inspectorPlaces, "shader-alpha-mode");
            Tooltips.ForItem("How it is drawn over what is behind it: Mask leaves out what its shader discards, and from its shadow too where the shader answers PREPASS_PIPELINE, as the Lit Shader does");

            foreach (FieldViewModel field in shaded.Fields)
            {
                if (shaded.ColorOf(field.Name) is { } color)
                {
                    DrawColor(color);
                }
                else
                {
                    DrawField(field);
                }
            }

            DrawTextures(shaded.Textures, file);
            return;
        }

        if (!material.Described)
        {
            Said("waiting for the file");
            return;
        }

        bool unlit = material.Unlit;
        if (Switch("Unlit", ref unlit))
        {
            material.Unlit = unlit;
        }

        bool doubleSided = material.DoubleSided;
        if (Switch("Double Sided", ref doubleSided))
        {
            material.DoubleSided = doubleSided;
        }

        bool flip = material.FlipNormalMapY;
        if (Switch("Flip Normal Map Y", ref flip))
        {
            material.FlipNormalMapY = flip;
        }

        bool vertexColors = material.VertexColors;
        if (Switch("Vertex Colors", ref vertexColors))
        {
            material.VertexColors = vertexColors;
        }

        Choose("Alpha Mode", material.AlphaModeOptions, material.AlphaMode, chosen => material.AlphaMode = chosen);

        foreach (FieldViewModel field in material.Fields)
        {
            if (material.ColorOf(field.Name) is { } color)
            {
                DrawColor(color);
            }
            else if (!MaterialViewModel.PlacesTextures(field.Name))
            {
                DrawField(field);
            }
        }

        DrawTextures(material.Textures, file);
        foreach (FieldViewModel field in material.Fields)
        {
            if (MaterialViewModel.PlacesTextures(field.Name))
            {
                DrawField(field);
            }
        }

        DrawUv1Textures(material);
    }

    /// <summary>
    /// The textures Bevy's own surface lays by the mesh's second UV set, as a list to tick under Nothing
    /// and Everything: the text Nothing, Everything, or the names of those it holds.
    /// </summary>
    private void DrawUv1Textures(MaterialViewModel material)
    {
        float width = Named("UV1 Textures", "The textures laid by the mesh's second UV set rather than its first");
        ImGui.SetNextItemWidth(width);
        StandardTextures held = material.Uv1Textures;
        // Every box in sight: the regular height holds eight lines of text, not two choices, a separator
        // and five boxes a frame high, and would scroll the last of them away.
        bool open = ImGui.BeginCombo("##uv1", material.Uv1Text, ImGuiComboFlags.HeightLargest);
        if (!open)
        {
            Placed(_inspectorPlaces, "uv1-textures");
            return;
        }

        if (Buttons.Selectable("Nothing", held == StandardTextures.None))
        {
            material.Uv1Textures = StandardTextures.None;
        }

        Placed(_inspectorPlaces, "uv1-textures:Nothing");
        if (Buttons.Selectable("Everything", held == MaterialViewModel.AllUv1Textures))
        {
            material.Uv1Textures = MaterialViewModel.AllUv1Textures;
        }

        Placed(_inspectorPlaces, "uv1-textures:Everything");
        ImGui.Separator();

        // A box each, which keeps the list open, so several are ticked at once.
        foreach ((StandardTextures texture, string name) in MaterialViewModel.Uv1Choices)
        {
            bool on = (held & texture) != 0;
            if (ImGui.Checkbox($"{name}##{(uint)texture}", ref on))
            {
                material.Uv1Textures = on ? held | texture : held & ~texture;
            }

            Placed(_inspectorPlaces, $"uv1-textures:{name}");
        }

        ImGui.EndCombo();
    }

    /// <summary>
    /// A material's texture slots: for a file's, each a slot an image is dropped on or picked into,
    /// None first; for any other, the image each holds, as a line of text.
    /// </summary>
    private void DrawTextures(IReadOnlyList<TextureViewModel> textures, MaterialFileViewModel? file)
    {
        foreach (TextureViewModel texture in textures)
        {
            if (file is null)
            {
                Named(Words.Of(texture.Name), null, text: true, code: texture.Name);
                Dim(texture.Filled ? texture.Path : "none");
                continue;
            }

            float width = Named(Words.Of(texture.Name), "Drop an image here, or pick one with the button", code: texture.Name);

            // A file named that is not in the project, said so rather than shown as if it were.
            bool missing = texture.Filled && !_editor.Project.Database.IdOf(AssetDatabase.Source(texture.Path)).Known;
            string shown = !texture.Filled ? "None"
                : missing ? $"Missing ({System.IO.Path.GetFileName(texture.Path)})"
                : System.IO.Path.GetFileNameWithoutExtension(texture.Path);

            bool localized = texture.Filled && LocalizedAsset.Is(texture.Path);
            IReadOnlyList<string> images = _editor.Project.MaterialImages;
            bool drawn = texture.Filled && RenderTextureFile.Is(texture.Path);
            if (AssetSlot(texture.Name, width, localized ? Icons.Globe : drawn ? Icons.MonitorPlay : Icons.Image, missing ? WarningColor : localized ? LocalizedColor : null, shown, DraggedImageOrLocalized ?? DraggedRenderTexture, images, empty: "None", held: texture.Filled && !missing ? texture.Path : null) is { } picked)
            {
                file.PickTexture(texture.Name, picked.Length == 0 ? null : picked);
            }
        }
    }

    /// <summary>
    /// A slot holding an asset: its icon and name in a box that accepts a file of its kind dropped from the
    /// Project panel, and a button beside it listing the project's files of that kind to choose from, with
    /// <paramref name="empty"/> first when it can be emptied.
    /// </summary>
    /// <param name="id">What tells it apart from others in the row's scope.</param>
    /// <param name="width">The box's and button's combined width.</param>
    /// <param name="icon">Its kind's icon.</param>
    /// <param name="tint">The icon's color, or null for the text's.</param>
    /// <param name="shown">The name of what it holds.</param>
    /// <param name="dragged">The file of its kind being dragged from the Project panel, by path under the asset root; null for none.</param>
    /// <param name="choices">What the button lists, by path under the asset root.</param>
    /// <param name="empty">The list's name for holding nothing, or null when it cannot be emptied.</param>
    /// <param name="named">The list's name for each choice, or null for its path without extension.</param>
    /// <param name="held">
    /// What it holds, as its choices name it (a file's path under the asset root, a model part after a
    /// <c>#</c>, an image slice after <see cref="SpriteImageRow.SliceMark"/>), which clicking the box shows
    /// in the Project panel and double-clicking selects there; null for nothing to show.
    /// </param>
    /// <param name="nested">
    /// Whether the choices are names joined by <c>/</c> (a skeleton's bones), listed as a tree; what it
    /// holds is then not a file to show in the Project panel.
    /// </param>
    /// <returns>The path dropped or chosen, empty for <paramref name="empty"/>, or null when nothing was.</returns>
    /// <remarks>Its button opens the slot's list; see <see cref="DrawPicker"/>.</remarks>
    private string? AssetSlot(string id, float width, string icon, Vector4? tint, string shown, string? dragged, IReadOnlyList<string> choices, string? empty, Func<string, string>? named = null, Func<string, string>? grouped = null, string? held = null, bool nested = false)
    {
        ImGui.PushID(id);
        string? result = null;
        float button = ImGui.GetFrameHeight();
        float gap = ImGui.GetStyle().ItemInnerSpacing.X;
        var box = new Vector2(MathF.Max(1f, width - button - gap), ImGui.GetFrameHeight());

        ImGui.InvisibleButton("##box", box);
        (Vector2 min, Vector2 max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        _inspectorPlaces[id] = (min, max);

        // What it holds shown in the Project panel by a click, and picked there by a double-click.
        if (held is { Length: > 0 } && !nested && ImGui.IsItemClicked(ImGuiMouseButton.Left))
        {
            (string file, ulong? slice) = SpriteImageRow.Split(held);
            bool twice = ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
            Later(() => ShowHeld(file, slice, twice));
        }

        if (dragged is not null && ImGui.BeginDragDropTarget())
        {
            if (Dropped(AssetPayload))
            {
                result = dragged;
            }

            ImGui.EndDragDropTarget();
        }

        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        ImGuiStylePtr style = ImGui.GetStyle();
        uint text = ImGui.GetColorU32(ImGuiCol.Text);
        draw.AddRectFilled(min, max, ImGui.GetColorU32(ImGuiCol.FrameBg), style.FrameRounding);
        draw.PushClipRect(min, max, true);
        var at = new Vector2(min.X + style.FramePadding.X, min.Y + style.FramePadding.Y);
        draw.AddText(at, tint is { } color ? ImGui.GetColorU32(color) : text, icon);
        draw.AddText(at + new Vector2(ImGui.CalcTextSize(icon).X + gap, 0f), text, shown);
        draw.PopClipRect();

        ImGui.SameLine(0f, gap);
        if (IconButton($"{id}:pick", Icons.CrosshairSimple, new Vector2(button, button)))
        {
            ImGui.OpenPopup("##choices");
        }

        Placed(_inspectorPlaces, id + ":pick");
        Tooltips.ForItem("Pick one from the project");

        // A name the slot gives a slice says its image with a caret, where a model's part has a mark.
        Func<string, string>? shownInList = named is null ? null : key => named(key).Replace($" {Icons.CaretRight} ", SlotPicker.PartMark, StringComparison.Ordinal);
        if (DrawPicker(id, (min, ImGui.GetItemRectMax()), icon, list => list.Update(choices, shownInList, grouped), empty, held, nested, "None in the project") is { } chosen)
        {
            result = chosen;
        }

        ImGui.PopID();
        return result;
    }

    /// <summary>
    /// Shows a file a slot holds, or a slice of an image, in the Project panel - brought in front
    /// where it is a tab behind another - marked for a moment; and with <paramref name="pick"/> picks
    /// it there, so the inspector shows it.
    /// </summary>
    private void ShowHeld(string file, ulong? slice, bool pick)
    {
        ProjectViewModel project = _editor.Project;
        if (!(pick ? project.Locate(file, slice) : project.Ping(file, slice)))
        {
            return;
        }

        _pingedAt = ImGui.GetTime();
        if (!_projectVisible || !IsOpen(Project))
        {
            Show(Project);
        }
    }

    /// <summary>
    /// Scrolls the Project panel's contents to what a slot's click showed, once for each time it is
    /// shown, its row <paramref name="row"/> of rows <paramref name="tall"/> apart, in the middle.
    /// </summary>
    private void ScrollToPinged(ProjectViewModel project, int row, float tall)
    {
        _pingScrolled = project.Pings;
        float top = row * tall;
        ImGui.SetScrollY(Math.Clamp(top - ((ImGui.GetWindowHeight() - tall) / 2f), 0f, MathF.Max(ImGui.GetScrollMaxY(), top)));
    }

    /// <summary>The mark round what a slot's click showed in the Project panel, the last item drawn, fading.</summary>
    private void DrawPinged(ProjectViewModel project, ProjectItemViewModel item)
    {
        double gone = ImGui.GetTime() - _pingedAt;
        if (!ReferenceEquals(item, project.Pinged) || gone >= PingSeconds)
        {
            return;
        }

        float left = 1f - (float)(gone / PingSeconds);
        uint color = ImGui.GetColorU32(BoxEdge with { W = BoxEdge.W * left });
        ImGui.GetWindowDrawList().AddRect(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), color, ImGui.GetStyle().FrameRounding, 2f, ImDrawFlags.None);
    }

    /// <summary>
    /// A field naming a file: a <see cref="PrefabRef"/>, an Audio Source's clip, an Animator's
    /// controller, a UI Document's document, a data asset, or a <see cref="FileRef"/>'s file of a
    /// package's own kind, a scene, or a camera's Target Texture. A slot showing the prefab, model, sound clip, controller, document, file or scene
    /// it names, which takes one dropped on it from the Project panel, and whose button lists the
    /// project's, None first. Set on every entity picked, as one change. Labeled <paramref name="label"/>, the
    /// field's own name where none is given.
    /// </summary>
    private void DrawReferenceSlot(FieldViewModel field, string? label = null)
    {
        ImGui.PushID(field.Name);
        bool clip = field.Asset == FieldAsset.Audio;
        bool controller = field.Asset == FieldAsset.Controller;
        bool ui = field.Asset == FieldAsset.Ui;
        bool data = field.Asset == FieldAsset.Data;
        bool file = field.Asset == FieldAsset.File;
        bool scene = field.Asset == FieldAsset.Scene;
        bool texture = field.Asset == FieldAsset.RenderTexture;
        bool video = field.Asset == FieldAsset.Video;
        string fileKind = field.FileKind is { Length: > 1 } ending ? $"{ending[1..].ToUpperInvariant()} File" : "File";
        string dataKind = _editor.Project.DataAssetTypes.FirstOrDefault(type => type.Name == field.DataType)?.Title
            ?? field.DataType?.Split('.')[^1] ?? "Data Asset";
        (string kind, string icon) = clip ? ("Audio Clip", Icons.FileAudio) : controller ? ("Animator Controller", Icons.PersonSimpleRun) : ui ? ("UI Document", Icons.Layout) : data ? (dataKind, Icons.Blueprint) : file ? (fileKind, Icons.File) : scene ? ("Scene", Icons.FilmSlate) : texture ? ("Render Texture", Icons.MonitorPlay) : video ? ("Video", Icons.FileVideo) : ("Prefab", Icons.Cube);
        string said = data ? $"Drop a {dataKind} here, or pick one with the button"
            : file ? $"Drop {(field.FileKind is { } kindOf ? $"a {kindOf} file" : "a file")} here, or pick one with the button"
            : clip ? "Drop a sound clip here, or pick one with the button"
            : controller ? "Drop an animator controller here, or pick one with the button: it picks what this plays as the game runs"
            : ui ? "Drop a UI document here, or pick one with the button: it is shown as the game plays"
            : scene ? "Drop a scene here, or pick one with the button"
            : texture ? "Drop a render texture here, or pick one with the button: the camera draws into it in place of the screen"
            : video ? "Drop a video here, or pick one with the button"
            : "Drop a prefab or a model here, or pick one with the button";
        float width = Named(label ?? Words.Of(field.Name), field.Tooltip ?? said, code: field.Name);
        ProjectViewModel project = _editor.Project;

        (Vector4? tint, string shown, string? named) = field.Referenced switch
        {
            null => ((Vector4?)null, Mixed, (string?)null),
            { Known: false } => (null, $"None ({kind})", null),
            { } held when project.Database.PathOf(held) is { } path => (Tint(path), PartLabel(path), path),
            _ => (WarningColor, $"Missing ({kind})", null),
        };

        ImGui.BeginDisabled(field.ReadOnly);
        string? dragged = data ? DraggedData(field.DataType) : file ? DraggedFile(field.FileKind) : clip ? DraggedAudio : controller ? DraggedController : ui ? DraggedUiDocument : scene ? DraggedScene : texture ? DraggedRenderTexture : video ? DraggedVideo : DraggedPrefab;
        IReadOnlyList<string> choices = project.Referable(field.Asset, field.DataType, field.FileKind);
        if (clip && named is not null && LocalizedAsset.Is(named))
        {
            icon = Icons.Globe;
        }

        if (AssetSlot(data ? "data-slot" : file ? "file-slot" : clip ? "clip-slot" : controller ? "controller-slot" : ui ? "ui-slot" : scene ? "scene-slot" : texture ? "render-texture-slot" : video ? "video-slot" : "prefab-slot", width, icon, tint, shown, dragged, choices, empty: "None", named: data || clip ? PartLabel : null, held: named) is { } picked)
        {
            field.Refer(picked.Length == 0 ? AssetGuid.None : project.Database.IdOf(picked));
        }

        ImGui.EndDisabled();
        ImGui.PopID();

        // A sound clip in its color, as the Project panel draws it, a controller and a document; a prefab in its own, a model and a scene in the text's.
        Vector4? Tint(string path) => data ? DataAssetColor : file || scene || texture || video ? null : clip && LocalizedAsset.Is(path) ? LocalizedColor : clip ? AudioColor : controller ? ControllerColor : ui ? UiDocumentColor : ModelImporter.IsModel(path) ? null : PrefabColor;
    }

    /// <summary>
    /// A field naming an entity - an <see cref="EntityRef"/>, a joint's Connected Body. A slot showing
    /// the entity it names as the Hierarchy calls it, which takes one dragged onto it from the
    /// Hierarchy, shows where it is there when clicked, and whose button lists the scene's entities as
    /// the tree has them, None first, with a search. Set on every entity picked, as one change.
    /// </summary>
    private void DrawEntitySlot(FieldViewModel field)
    {
        ImGui.PushID(field.Name);
        float width = Named(Words.Of(field.Name), field.Tooltip ?? "Drag an entity here from the Hierarchy, or pick one with the button", code: field.Name);
        HierarchyViewModel hierarchy = _editor.Hierarchy;
        ulong? named = field.Named;
        string? label = named is ulong one && one != 0 ? hierarchy.LabelOf(one) : null;
        (Vector4? tint, string shown) = named switch
        {
            null => ((Vector4?)null, Mixed),
            0 => (null, "None (Entity)"),
            _ when label is not null => (null, label),
            _ => (WarningColor, "Missing (Entity)"),
        };

        ImGui.BeginDisabled(field.ReadOnly);
        float button = ImGui.GetFrameHeight();
        float gap = ImGui.GetStyle().ItemInnerSpacing.X;
        var box = new Vector2(MathF.Max(1f, width - button - gap), ImGui.GetFrameHeight());

        // Clicked, it shows where what it names is in the Hierarchy, picking nothing.
        if (ImGui.InvisibleButton("##box", box) && label is not null)
        {
            hierarchy.Reveal(named!.Value);
        }

        (Vector2 min, Vector2 max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        _inspectorPlaces["entity-slot"] = (min, max);

        if (_draggingEntity is [EntityViewModel dragged, ..] && ImGui.BeginDragDropTarget())
        {
            if (Dropped(EntityPayload))
            {
                field.Point(dragged.Id);
            }

            ImGui.EndDragDropTarget();
        }

        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        ImGuiStylePtr style = ImGui.GetStyle();
        uint text = ImGui.GetColorU32(ImGuiCol.Text);
        draw.AddRectFilled(min, max, ImGui.GetColorU32(ImGuiCol.FrameBg), style.FrameRounding);
        draw.PushClipRect(min, max, true);
        var at = new Vector2(min.X + style.FramePadding.X, min.Y + style.FramePadding.Y);
        draw.AddText(at, tint is { } color ? ImGui.GetColorU32(color) : text, Icons.Cube);
        draw.AddText(at + new Vector2(ImGui.CalcTextSize(Icons.Cube).X + gap, 0f), text, shown);
        draw.PopClipRect();

        ImGui.SameLine(0f, gap);
        if (IconButton("entity-slot:pick", Icons.CrosshairSimple, new Vector2(button, button)))
        {
            ImGui.OpenPopup("##choices");
        }

        Placed(_inspectorPlaces, "entity-slot:pick");
        Tooltips.ForItem("Pick one from the scene");

        // The scene's entities as the tree has them, each by its id, under its parent.
        void Entities(SlotPicker list)
        {
            var choices = new List<SlotChoice>();
            var above = new List<(string Key, string Label)>();
            foreach ((EntityViewModel row, int depth) in hierarchy.Pickable())
            {
                above.RemoveRange(Math.Min(depth, above.Count), Math.Max(0, above.Count - depth));
                string key = row.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
                choices.Add(new SlotChoice(key, row.Label, string.Join('/', above.Select(each => each.Label)), null, above.Count > 0 ? above[^1].Key : null, above.Count));
                above.Add((key, row.Label));
            }

            list.Update(choices);
        }

        string? holding = named is ulong some && some != 0 ? some.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
        if (DrawPicker("entity-slot", (min, ImGui.GetItemRectMax()), Icons.Cube, Entities, "None", holding, nested: true, "None in the scene", treeIcon: Icons.Cube) is { } picked)
        {
            field.Point(picked.Length == 0 ? 0 : ulong.Parse(picked, System.Globalization.CultureInfo.InvariantCulture));
        }

        ImGui.EndDisabled();
        ImGui.PopID();
    }

    /// <summary>
    /// A data asset's file in the inspector: its fields as the Inspector's rows show a component's,
    /// each edit a step of the undo written at once; or, for a kind no script declares or a file that
    /// cannot be read, why, and nothing to change.
    /// </summary>
    private void DrawDataAssetFile(DataAssetFileViewModel file)
    {
        if (file.Problem is { } problem)
        {
            SaidWrapped(problem, WarningColor);
            Placed(_inspectorPlaces, "data-problem");
        }

        if (file.Component is not { } component)
        {
            return;
        }

        ImGui.BeginDisabled(file.Problem is not null || file.ReadOnly);
        DrawFields(component);
        ImGui.EndDisabled();
    }

    /// <summary>
    /// A fixed list a component holds: its name, which folds it away, its size to type and Enter, +
    /// to add a copy of the last and - to take out the last; and under it each item it holds, Element 0,
    /// Element 1, a row each after a handle that moves it and before a cross that takes it out - or by
    /// their names, where they have them: a node's blend shapes, with a search over them where there are many.
    /// </summary>
    private void DrawFieldList(FieldListViewModel list)
    {
        ImGui.PushID(list.Name);
        float width = Named($"{(list.Expanded ? Icons.CaretDown : Icons.CaretRight)} {Words.Of(list.Name)}", list.Tooltip, code: list.Name);
        Placed(_inspectorPlaces, $"list:{list.Name}");
        if (ImGui.IsItemClicked())
        {
            list.Expanded = !list.Expanded;
        }

        float spacing = ImGui.GetStyle().ItemInnerSpacing.X;
        float button = ImGui.GetFrameHeight();
        ImGui.BeginDisabled(list.ReadOnly || list.Count is null);
        ImGui.SetNextItemWidth(MathF.Max(1f, width - (2f * (button + spacing))));

        // The size typed is kept until the box is let go of, by Enter or a click away, and only then
        // made the list's: a number box takes no Enter of its own, and 12 typed is not 1 first.
        string box = list.Count is null ? "##mixed" : "##size";
        uint id = ImGui.GetID(box);
        int size = _listSizeDraft.Shown(id, list.Count ?? 0);
        if (ImGui.InputInt(box, ref size, 0, 0))
        {
            _listSizeDraft.Type(id, size);
        }

        if (_listSizeDraft.Finished(id, out int typed))
        {
            list.Resize(typed);
        }

        Placed(_inspectorPlaces, $"list:{list.Name}:size");
        ImGui.SameLine(0f, spacing);
        if (Buttons.Text("+", new Vector2(button, 0f)))
        {
            list.Add();
        }

        Placed(_inspectorPlaces, $"list:{list.Name}:add");
        ImGui.SameLine(0f, spacing);
        if (Buttons.Text("-", new Vector2(button, 0f)) && list.Count is { } count)
        {
            list.Resize(count - 1);
        }

        Placed(_inspectorPlaces, $"list:{list.Name}:remove");
        ImGui.EndDisabled();

        if (list.Expanded && list.Count is { } held)
        {
            ImGui.Indent();
            string search = string.Empty;
            if (list.Named && held > ListSearchFrom)
            {
                search = _listSearches.GetValueOrDefault(list.Name) ?? string.Empty;
                ImGui.SetNextItemWidth(-1f);
                if (ImGui.InputTextWithHint("##item-search", $"{Icons.MagnifyingGlass} Search", ref search, SearchLimit))
                {
                    _listSearches[list.Name] = search;
                }

                Placed(_inspectorPlaces, $"list:{list.Name}:search");
            }

            // Each item's handle moves it and its cross takes it out; not a node's blend shapes, which are
            // its mesh's, nor while a search shows some items only.
            bool arranged = !list.ReadOnly && !list.Named && search.Length == 0;
            List<int> ids = SettingsItemIds("field|" + ImGui.GetID("##items").ToString(System.Globalization.CultureInfo.InvariantCulture), held);
            float row = ImGui.GetFrameHeight();
            for (int index = 0; index < held; index++)
            {
                string label = list.LabelOf(index);
                if (search.Length > 0 && !label.Contains(search, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                IReadOnlyList<FieldViewModel> parts = list.PartsOf(index);
                bool isStruct = parts.Count > 1 || (parts.Count == 1 && parts[0] != list.Item(index));
                if (!isStruct && list.Item(index) is null)
                {
                    continue;
                }

                if (arranged && ArrangedItem(list, ids, index, row, spacing))
                {
                    break;
                }

                // A struct's header reaches under the cross, drawn first so it takes the click there.
                s_rowEnd = arranged && !isStruct ? row + spacing : 0f;
                if (isStruct)
                {
                    DrawListStruct(list, index, label, parts);
                }
                else if (list.Item(index) is { Choices.Count: > 0 } choice)
                {
                    DrawEnumChoice(choice, label);
                }
                else
                {
                    FieldViewModel item = list.Item(index)!;
                    s_rowChanged = ListChangedAt(list, item.Name);
                    DrawField(item, label);
                    s_rowChanged = null;
                }

                s_rowEnd = 0f;
            }

            ImGui.Unindent();
        }

        ImGui.PopID();
    }

    /// <summary>
    /// An item's cross at the right of its line, which takes it out, and its handle at the left, which,
    /// dragged past the item before or after it, moves it a place that way; the cursor left after the
    /// handle for the item's row. Each keeps its identity as its item moves, so a drag goes on holding it.
    /// </summary>
    /// <returns>Whether the item was taken out, which ends drawing the list this frame.</returns>
    private bool ArrangedItem(FieldListViewModel list, List<int> ids, int index, float row, float spacing)
    {
        Vector2 start = ImGui.GetCursorScreenPos();
        ImGui.PushID(ids[index]);
        ImGui.SetCursorScreenPos(new Vector2(start.X + ImGui.GetContentRegionAvail().X - row, start.Y));
        if (Buttons.Icon("##remove", Icons.X, new Vector2(row, row)))
        {
            list.RemoveAt(index);
            ids.RemoveAt(index);
            ImGui.PopID();
            return true;
        }

        Placed(_inspectorPlaces, $"list:{list.Name}:{index}:remove");
        ImGui.SetCursorScreenPos(start);
        Buttons.IconSelectable("##handle", Icons.DotsSixVertical, false, ImGuiSelectableFlags.AllowOverlap, new Vector2(row, row));
        Placed(_inspectorPlaces, $"list:{list.Name}:{index}:handle");
        if (ImGui.IsItemActive() && !ImGui.IsItemHovered())
        {
            int to = index + (ImGui.GetMouseDragDelta(ImGuiMouseButton.Left).Y < 0f ? -1 : 1);
            if (list.Move(index, to))
            {
                (ids[index], ids[to]) = (ids[to], ids[index]);
                ImGui.ResetMouseDragDelta(ImGuiMouseButton.Left);
            }
        }

        ImGui.PopID();
        ImGui.SameLine(0f, spacing);
        return false;
    }

    /// <summary>What marks a list component's row the instance changed from its prefab, as a scene names it; nothing for a fixed list's.</summary>
    private RowChange? ListChangedAt(FieldListViewModel list, string row) =>
        list.OfList && _editor.Inspector.Components.FirstOrDefault(component => component.ListNamed(list.Name) == list) is { } holder
            ? ChangedAt(holder.Id, list.PathOf(row))
            : null;

    /// <summary>
    /// An item of a list that is a struct holding more than numbers - a fixed text, a color, a struct
    /// of its own - folded under its name, and opened its rows each as a component's are: its
    /// numbers a row each, its text a box to type in, its color a swatch.
    /// </summary>
    private void DrawListStruct(FieldListViewModel list, int index, string label, IReadOnlyList<FieldViewModel> parts)
    {
        string item = FieldHint.ItemOf(list.Name, index);
        bool open = Buttons.TreeNode($"{label}###{item}", ImGuiTreeNodeFlags.SpanAvailWidth | ImGuiTreeNodeFlags.FramePadding);
        Placed(_inspectorPlaces, $"list:{list.Name}:{index}");
        if (!open)
        {
            return;
        }

        foreach (FieldViewModel part in parts)
        {
            if (part.Name == item)
            {
                // The item's own numbers, a row each, named as their fields are.
                foreach (FieldValueViewModel box in part.Shown)
                {
                    ImGui.PushID(part.Name + "." + box.Label);
                    s_rowChanged = ListChangedAt(list, $"{part.Name}.{box.Label}");
                    float width = Named(Words.Of(box.Label), box.Tooltip, code: $"{part.Name}.{box.Label}");
                    s_rowChanged = null;
                    ImGui.SetNextItemWidth(width);
                    Number(Words.Of(box.Label), box, raw: false);
                    ImGui.PopID();
                }

                continue;
            }

            if (part.Hidden)
            {
                continue;
            }

            string named = Words.Of(part.Name[(item.Length + 1)..]);
            s_rowChanged = ListChangedAt(list, part.Name);
            if (!DrawSpecialRow(part, named))
            {
                DrawField(part, named);
            }

            s_rowChanged = null;
        }

        ImGui.TreePop();
    }

    /// <summary>
    /// A field holding a C# enum, as a list of its values by name, the one it holds picked; a
    /// <c>[Flags]</c> one as Nothing and Everything, and a box to tick for each of its bits, the
    /// text naming those it holds. A number no name says is shown as the number.
    /// </summary>
    private void DrawEnumChoice(FieldViewModel field, string label)
    {
        ImGui.PushID(field.Name);
        float width = Named(label, field.Tooltip, code: field.Name);

        ImGui.BeginDisabled(field.ReadOnly);
        ImGui.SetNextItemWidth(width);
        if (!ImGui.BeginCombo("##choice", field.ChoiceText ?? Mixed))
        {
            Placed(_inspectorPlaces, "choice:" + field.Name);
        }
        else
        {
            long? held = field.Choice;
            if (field.IsFlags)
            {
                if (Buttons.Selectable("Nothing", held == 0))
                {
                    field.UseChoice(0);
                }

                Placed(_inspectorPlaces, $"choice:{field.Name}:Nothing");

                if (Buttons.Selectable("Everything", held == field.Everything))
                {
                    field.UseChoice(field.Everything);
                }

                Placed(_inspectorPlaces, $"choice:{field.Name}:Everything");
                ImGui.Separator();

                // A box each, which keeps the list open, so several are ticked at once.
                foreach (FieldChoice bit in field.Bits)
                {
                    bool on = held is { } all && (all & bit.Value) == bit.Value;
                    if (ImGui.Checkbox($"{Words.Of(bit.Name)}##{bit.Value}", ref on))
                    {
                        field.UseChoice(on ? (held ?? 0) | bit.Value : (held ?? 0) & ~bit.Value);
                    }

                    Placed(_inspectorPlaces, $"choice:{field.Name}:{bit.Name}");
                }
            }
            else
            {
                foreach (FieldChoice choice in field.Choices)
                {
                    bool now = choice.Value == held;
                    if (Buttons.Selectable($"{Words.Of(choice.Name)}##{choice.Value}", now))
                    {
                        field.UseChoice(choice.Value);
                    }

                    Placed(_inspectorPlaces, $"choice:{field.Name}:{choice.Name}");
                    if (now)
                    {
                        ImGui.SetItemDefaultFocus();
                    }
                }
            }

            ImGui.EndCombo();
        }

        ImGui.EndDisabled();
        ImGui.PopID();
    }

    /// <summary>
    /// A field naming a bus of the game's mix by its identity - an Audio Source's Output - as a list of
    /// the buses by their names, the one it names picked. One the mix has not any more is said in
    /// amber, and plays on Master.
    /// </summary>
    private void DrawBusChoice(FieldViewModel field)
    {
        ImGui.PushID(field.Name);
        AudioMixViewModel mix = _editor.Mix;
        float width = Named(Words.Of(field.Name), field.Tooltip, code: field.Name);
        bool missing = field.Bus is { } held && mix.NameOf(held) is null;
        string shown = field.Bus switch
        {
            null => Mixed,
            { } id when mix.NameOf(id) is { } name => name,
            { } id => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Missing (Bus {id})"),
        };

        ImGui.BeginDisabled(field.ReadOnly);
        ImGui.SetNextItemWidth(width);
        if (missing)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
        }

        bool open = ImGui.BeginCombo("##bus", shown);
        if (missing)
        {
            ImGui.PopStyleColor();
        }

        if (!open)
        {
            Placed(_inspectorPlaces, "bus");
            if (missing)
            {
                Tooltips.ForItem("The mix has no such bus any more, so it plays on Master");
            }
        }
        else
        {
            foreach (AudioBus bus in mix.Buses)
            {
                bool now = bus.Id == field.Bus;
                if (Buttons.Selectable($"{bus.Name}##{bus.Id}", now))
                {
                    field.UseBus(bus.Id);
                }

                Placed(_inspectorPlaces, "bus:" + bus.Name);

                if (now)
                {
                    ImGui.SetItemDefaultFocus();
                }
            }

            ImGui.EndCombo();
        }

        ImGui.EndDisabled();
        ImGui.PopID();
    }

    /// <summary>
    /// A field naming an input action of the game's by its identity - a Look Control's Look Action - as
    /// a list of the actions by their paths under None, the one it names picked. One the game has not
    /// any more is said in amber, and reads nothing.
    /// </summary>
    private void DrawActionChoice(FieldViewModel field)
    {
        ImGui.PushID(field.Name);
        InputActions actions = _editor.Input.Actions;
        float width = Named(Words.Of(field.Name), field.Tooltip, code: field.Name);
        InputAction? named = field.Action is { } wanted and not 0 ? actions.AllActions.FirstOrDefault(action => action.Id == wanted) : null;
        bool missing = field.Action is not (null or 0) && named is null;
        string shown = field.Action switch
        {
            null => Mixed,
            0 => "None",
            _ when named is not null => named.Path,
            { } id => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Missing (Action {id:x16})"),
        };

        ImGui.BeginDisabled(field.ReadOnly);
        ImGui.SetNextItemWidth(width);
        if (missing)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
        }

        bool open = ImGui.BeginCombo("##action", shown);
        if (missing)
        {
            ImGui.PopStyleColor();
        }

        if (!open)
        {
            Placed(_inspectorPlaces, "action");
            if (missing)
            {
                Tooltips.ForItem("The game has no such input action any more, so it reads nothing");
            }
        }
        else
        {
            if (Buttons.Selectable("None##0", field.Action == 0))
            {
                field.UseAction(0);
            }

            Placed(_inspectorPlaces, "action:None");
            foreach (InputAction action in actions.AllActions)
            {
                bool now = action.Id == field.Action;
                if (Buttons.Selectable($"{action.Path}##{action.Id}", now))
                {
                    field.UseAction(action.Id);
                }

                Placed(_inspectorPlaces, "action:" + action.Path);

                if (now)
                {
                    ImGui.SetItemDefaultFocus();
                }
            }

            ImGui.EndCombo();
        }

        ImGui.EndDisabled();
        ImGui.PopID();
    }

    /// <summary>A dropdown's Picked, as a list of its options by their words, the one picked lit; see <see cref="PickedRow"/>.</summary>
    private void DrawPicked(PickedRow row)
    {
        FieldViewModel field = row.Value;
        ImGui.PushID(field.Name);
        float width = Named(row.Label, field.Tooltip, code: field.Name);

        ImGui.BeginDisabled(field.ReadOnly);
        ImGui.SetNextItemWidth(width);
        if (!ImGui.BeginCombo("##picked", row.Shown ?? Mixed))
        {
            Placed(_inspectorPlaces, "picked");
        }
        else
        {
            IReadOnlyList<string> options = row.Options;
            for (int at = 0; at < options.Count; at++)
            {
                bool now = at == row.Picked;
                ImGui.PushID(at);
                if (Buttons.Selectable(options[at], now))
                {
                    row.Pick(at);
                }

                ImGui.PopID();
                Placed(_inspectorPlaces, $"picked:{at}");
                if (now)
                {
                    ImGui.SetItemDefaultFocus();
                }
            }

            ImGui.EndCombo();
        }

        ImGui.EndDisabled();
        ImGui.PopID();
    }

    /// <summary>
    /// A field naming a sorting layer of the game's by its identity - a sprite's Sorting Layer - as a
    /// list of the layers by their names, the one it names picked, and Add Sorting Layer... under
    /// them, which opens Project Settings at them. One the list has not any more is said in amber, and
    /// is drawn on Default.
    /// </summary>
    private void DrawSortingLayerChoice(FieldViewModel field, string label)
    {
        ImGui.PushID(field.Name);
        SortingLayersViewModel sorting = _editor.Sorting;
        float width = Named(label, field.Tooltip, code: field.Name);
        bool missing = field.SortingLayer is { } held && sorting.NameOf(held) is null;
        string shown = field.SortingLayer switch
        {
            null => Mixed,
            { } id when sorting.NameOf(id) is { } name => name,
            { } id => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Missing (Layer {id})"),
        };

        ImGui.BeginDisabled(field.ReadOnly);
        ImGui.SetNextItemWidth(width);
        if (missing)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
        }

        bool open = ImGui.BeginCombo("##layer", shown);
        if (missing)
        {
            ImGui.PopStyleColor();
        }

        if (!open)
        {
            Placed(_inspectorPlaces, "sorting-layer");
            if (missing)
            {
                Tooltips.ForItem("The project has no such sorting layer any more, so it is drawn on Default");
            }
        }
        else
        {
            foreach (SortingLayer layer in sorting.Layers)
            {
                bool now = layer.Id == field.SortingLayer;
                if (Buttons.Selectable($"{layer.Name}##{layer.Id}", now))
                {
                    field.UseSortingLayer(layer.Id);
                }

                Placed(_inspectorPlaces, "sorting-layer:" + layer.Name);

                if (now)
                {
                    ImGui.SetItemDefaultFocus();
                }
            }

            ImGui.Separator();
            if (Buttons.Selectable("Add Sorting Layer..."))
            {
                OpenProjectSettings(ProjectSettingsViewModel.LayersCategory);
            }

            Placed(_inspectorPlaces, "sorting-layer:add");
            ImGui.EndCombo();
        }

        ImGui.EndDisabled();
        ImGui.PopID();
    }
}
