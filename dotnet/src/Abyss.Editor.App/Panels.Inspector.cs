using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App;

/// <summary>
/// The Inspector: what is picked, its header, its components and their sections, Add Component,
/// copy and paste, a prefab instance's overrides, and the rules a style sheet gives an element.
/// </summary>
internal sealed partial class Panels
{
    private void DrawInspector()
    {
        InspectorViewModel inspector = _editor.Inspector;
        _scriptDrawn = null;
        TakeHeights();

        if (!IsOpen(Inspector))
        {
            return;
        }

        if (!BeginPanel(Inspector))
        {
            ImGui.End();
            return;
        }

        if (Padlock(Inspector, inspector.IsLocked))
        {
            inspector.IsLocked = !inspector.IsLocked;
        }

        if (!inspector.HasSelection)
        {
            Said("Nothing selected.");
            ImGui.End();
            return;
        }

        _inspectorPlaces.Clear();

        if (inspector.File is { } file)
        {
            ImGui.TextUnformatted(inspector.Header);

            if (file.Address is { } address)
            {
                DrawAddress(address);
            }

            ImGui.Separator();

            // A model's settings scroll between its tabs and Apply, over its picture, which stays at
            // the inspector's foot; see DrawModelImport.
            ImportViewModel? model = file is ImportViewModel { IsModel: true } shown ? shown : null;

            // And a material's rows over its picture; see DrawMaterialFile.
            MaterialFileViewModel? previewed = file is MaterialFileViewModel { Problem: null, Material: not null } readable ? readable : null;

            switch (file)
            {
                case MaterialFileViewModel filed:
                    DrawMaterialFile(filed);
                    break;
                case ImportViewModel import:
                    DrawImport(import);
                    break;
                case AudioClipViewModel clip:
                    DrawAudioClip(clip);
                    break;
                case ImportedFileViewModel imported:
                    DrawImportedFile(imported);
                    break;
                case TextFileViewModel text:
                    DrawTextFile(text);
                    break;
                case FolderInspectionViewModel folder:
                    DrawFolder(folder);
                    break;
                case ShaderViewModel shader:
                    DrawShader(shader);
                    break;
                case ScriptViewModel script:
                    DrawScript(script);
                    break;
                case ImportsViewModel images:
                    DrawTextureImports(images);
                    break;
                case ModelImportsViewModel models:
                    DrawModelImports(models);
                    break;
                case PickedItemsViewModel several:
                    DrawPickedItems(several);
                    break;
                case BusEffectViewModel effect:
                    DrawBusEffect(effect);
                    break;
                case ControllerStateViewModel state:
                    DrawControllerState(state);
                    break;
                case ControllerLayerViewModel layer:
                    DrawControllerLayer(layer);
                    break;
                case ControllerFileViewModel controller:
                    DrawControllerFile(controller);
                    break;
                case AnimationClipFileViewModel clip:
                    DrawAnimationClipFile(clip);
                    break;
                case RenderTextureFileViewModel texture:
                    DrawRenderTextureFile(texture);
                    break;
                case VideoFileViewModel video:
                    DrawVideoFile(video);
                    break;
                case DataAssetFileViewModel data:
                    DrawDataAssetFile(data);
                    break;
                case LocalizedAssetViewModel localized:
                    DrawLocalizedAsset(localized);
                    break;
                case UiDocumentFileViewModel document:
                    DrawUiDocumentFile(document);
                    break;
                case StyleRuleViewModel rule:
                    DrawStyleRule(rule);
                    break;
            }

            if (model is not null)
            {
                DrawModelPreview(model);
            }

            if (previewed is not null)
            {
                DrawMaterialPreview(preview => preview.Follow(previewed));
            }

            ImGui.End();
            return;
        }

        _sectionPlaces.Clear();

        // In the window's own scope, so a menu opened from inside a row is the one drawn below them all.
        s_copyMenuId = ImGui.GetID(CopyMenu);
        s_copyFocus = null;
        s_copyPlaces.Clear();
        s_copyChanged.Clear();
        s_copyItems.Clear();

        // A model's prefab is looked at: what it is shown, and nothing changed.
        bool looked = _editor.Stage is { ReadOnly: true };
        if (looked && _editor.WhyNotTransformed is { } lookedAt)
        {
            DimWrapped($"{lookedAt}: change it in its import settings, or in a prefab made of an instance of it.");
        }

        ImGui.BeginDisabled(looked);
        DrawEntityHeader(inspector);
        ImGui.Separator();

        // What a document's stylesheets set on the one element of it picked: each row a rule sets
        // marked, and what the element holds no row for listed after its sections.
        _rules.Clear();
        s_ruledRows.Clear();
        s_ruleMarks.Clear();
        s_ruleClicked = null;
        s_changedMarks.Clear();
        s_applyPlaces.Clear();
        s_changedClicked = null;
        s_revertAsked = null;
        s_applyAsked = null;
        s_revertTo = RevertedTo();
        s_applyTargets = InspectedInstance() is { } inspected ? _editor.Prefabs.ApplyTargetsOf(inspected) ?? [] : [];
        IReadOnlyList<UiRule> rules = _editor.Stage is { IsUi: true } && !inspector.Debug && _editor.Hierarchy.PickedIds is [ulong styled] && Overlay is { } styles
            ? styles.CanvasRules(styled)
            : [];
        foreach (UiRule rule in rules)
        {
            _rules[RuleKey(rule.Component, rule.Path)] = rule;
        }

        if (inspector.Debug)
        {
            // Everything the entity carries, as the engine lists it, which is what this panel was
            // before it had a normal view; with several picked, everything they all carry.
            Dim(inspector.Header);

            foreach (ComponentViewModel component in inspector.Common)
            {
                DrawComponent(component);
            }
        }
        else
        {
            foreach (InspectorSection section in inspector.Sections)
            {
                // A prefab's top entity is where each instance puts it: its Transform shown, and kept.
                string? kept = !looked && section.Title == "Transform" ? _editor.WhyNotTransformed : null;
                ImGui.BeginDisabled(kept is not null);
                DrawSection(inspector, section);
                ImGui.EndDisabled();
                if (kept is not null)
                {
                    DimWrapped($"{kept}.");
                }
            }

            // What the instance took off, after everything the entity has.
            foreach (RemovedSection taken in inspector.PrefabRemoved)
            {
                DrawRemoved(inspector, taken);
            }
        }

        if (inspector.Material is { } material)
        {
            DrawMaterial(material);
        }

        if (rules.Count > 0)
        {
            DrawRulesBeyond(rules);
        }

        if (!inspector.Debug && inspector.Unshown.Count > 0)
        {
            ImGui.Spacing();
            DimWrapped(Unshown([.. inspector.Unshown.Select(inspector.HeaderOf)]));
        }

        // What only some of those picked carry is not shown, and is named here instead.
        if (inspector.Partial.Count > 0)
        {
            ImGui.Spacing();
            DimWrapped(Partial([.. inspector.Partial.Select(inspector.HeaderOf)]));
        }

        if (!inspector.Debug)
        {
            DrawAddComponent(inspector.AddComponent);
        }

        ImGui.EndDisabled();
        CopyPasteKeys();
        CopyPasteMenu();

        foreach ((string key, (Vector2 Min, Vector2 Max) place) in s_ruleMarks)
        {
            _inspectorPlaces[key] = place;
        }

        foreach ((string key, (Vector2 Min, Vector2 Max) place) in s_changedMarks)
        {
            _inspectorPlaces[key] = place;
        }

        // A change's mark clicked: Revert, to the prefab's value.
        if (s_changedClicked is { } clickedChange)
        {
            _reverting = clickedChange;
            ImGui.OpenPopup("##changed");
        }

        if (_reverting is { } reverting && ImGui.BeginPopup("##changed"))
        {
            if (Buttons.MenuItem($"Revert to {s_revertTo}"))
            {
                s_revertAsked = reverting;
            }

            Placed(_inspectorPlaces, "changed:revert");
            ApplyItems(reverting, place: "changed:apply:");
            foreach ((string key, (Vector2 Min, Vector2 Max) place) in s_applyPlaces)
            {
                _inspectorPlaces[key] = place;
            }

            ImGui.EndPopup();
        }

        if (s_revertAsked is { } asked)
        {
            _editor.Prefabs.RevertToPrefab(asked.Component, asked.Path, asked.Title);
        }

        if (s_applyAsked is ({ } change, { } into) && InspectedInstance() is { } applied)
        {
            _editor.Prefabs.ApplyOverride(applied, new PrefabOverride(OverrideKind.Changed, _editor.Inspector.Entity, _editor.Hierarchy.RowOf(_editor.Inspector.Entity)?.Label ?? string.Empty, change.Component, change.Path), into, change.Title);
        }

        if (s_ruleClicked is ({ } clicked, bool ctrl))
        {
            if (clicked.Overridden && !ctrl)
            {
                // Set over by the element: back to the rule, or to the rule itself.
                _overridden = clicked;
                ImGui.OpenPopup("##overridden");
            }
            else
            {
                Later(() => FollowRule(clicked, ctrl));
            }
        }

        SettleParticleHolds();

        if (_overridden is { } over && ImGui.BeginPopup("##overridden"))
        {
            if (Buttons.MenuItem("Revert to Rule"))
            {
                _editor.RuleOverrides.Revert(over);
            }

            Placed(_inspectorPlaces, "overridden:revert");
            if (Buttons.MenuItem("Go to the Rule"))
            {
                Later(() => FollowRule(over, ctrl: false));
            }

            ImGui.EndPopup();
        }

        ImGui.End();
    }

    /// <summary>The rule of a row the element sets over it whose ring was clicked last, which its menu reverts to or goes to.</summary>
    private UiRule? _overridden;

    /// <summary>
    /// Goes to the rule a field's violet mark names: picked in the Style Sheets panel, which comes
    /// forward with the rule in sight, so its value is changed where it is set; with Ctrl, or for a
    /// rule whose line is not known, its sheet opened in the code editor at it.
    /// </summary>
    private void FollowRule(UiRule rule, bool ctrl)
    {
        if (ctrl || rule.Line == 0 || !_editor.StyleSheets.PickAt(rule.Sheet, rule.Line))
        {
            _editor.StyleSheets.OpenAt(rule.Sheet, rule.Line);
            return;
        }

        Show(StyleSheetsPanel);
        _revealRule = _editor.StyleSheets.Picked is { } picked ? (picked.Sheet, picked.Rule) : null;
    }

    /// <summary>The rules of a document's stylesheets setting the element picked, by <see cref="RuleKey"/>; empty while none is.</summary>
    private readonly Dictionary<string, UiRule> _rules = new(StringComparer.Ordinal);

    /// <summary>What a rule is found by: its component's number and the field's path.</summary>
    private static string RuleKey(ComponentId component, string path) => $"{component.Value}/{path}";

    /// <summary>The rule setting the row of <paramref name="component"/> at <paramref name="path"/>, which the row is marked with; null for none.</summary>
    private UiRule? RuleAt(ComponentId component, string path)
    {
        if (_rules.Count == 0)
        {
            return null;
        }

        // Or a rule setting what it is part of: a corner's radius across, set by the corner's rule.
        for (string at = path; ; at = at[..at.LastIndexOf('.')])
        {
            if (_rules.TryGetValue(RuleKey(component, at), out UiRule? rule))
            {
                return rule;
            }

            if (!at.Contains('.', StringComparison.Ordinal))
            {
                return null;
            }
        }
    }

    /// <summary>
    /// What the stylesheets set on the element picked that no row of its sections was drawn for - a
    /// component it does not hold itself, a section folded - as a section of its own after them:
    /// each property by its CSS name and the value the rule gives it, marked as a row a rule sets is.
    /// </summary>
    private void DrawRulesBeyond(IReadOnlyList<UiRule> rules)
    {
        List<UiRule> beyond = [.. rules.Where(rule => !s_ruledRows.Contains(RuleKey(rule.Component, rule.Path)))];
        if (beyond.Count == 0)
        {
            return;
        }

        ImGui.Spacing();
        bool open = ImGui.CollapsingHeader($"{Icons.FileCss} From Style Sheets##ruled", ImGuiTreeNodeFlags.DefaultOpen);
        Placed(_inspectorPlaces, "ruled");
        Tooltips.ForItem("What the document's stylesheets set on it that it holds no row of its own for: drawn by these, beneath nothing of its own");
        if (!open)
        {
            return;
        }

        foreach (UiRule rule in beyond)
        {
            ImGui.PushID(RuleKey(rule.Component, rule.Path));
            s_rowRule = rule;
            Named(rule.Css, null, text: true);
            s_rowRule = null;
            ImGui.TextUnformatted(rule.Value);
            ImGui.PopID();
        }
    }

    // -------------------------------------------------------------------------------------------
    // Copy and Paste
    // -------------------------------------------------------------------------------------------

    /// <summary>What the inspector's Copy and Paste menu is called, in the window's own scope.</summary>
    private const string CopyMenu = "##copy-paste";

    /// <summary>What grayed Copy says: why it is grayed.</summary>
    private const string CopyDiffers = "The entities picked differ in it.";

    /// <summary>The menu's identity, worked out as the inspector's window begins.</summary>
    private static uint s_copyMenuId;

    /// <summary>What the menu open is for, and what the clipboard held as it opened.</summary>
    private static ICopyable? s_copyMenu;
    private static string? s_copyClip;

    /// <summary>What has the keyboard this frame, which Control+C and Control+V act on.</summary>
    private static ICopyable? s_copyFocus;

    /// <summary>Where each value and each item of the menu was drawn this frame; see <see cref="PlaceOfCopyable"/>.</summary>
    private static readonly Dictionary<ICopyable, (Vector2 Min, Vector2 Max)> s_copyPlaces = new(ReferenceEqualityComparer.Instance);
    private static readonly Dictionary<string, (Vector2 Min, Vector2 Max)> s_copyItems = new(StringComparer.Ordinal);

    /// <summary>
    /// Makes the item just drawn stand for <paramref name="value"/>: a right-click on it offers Copy and
    /// Paste, and while it has the keyboard, Ctrl+C and Ctrl+V act on it.
    /// </summary>
    /// <remarks>
    /// A field's name and its boxes each work this way: a right-click on either offers Copy and Paste,
    /// and a click gives a field the keyboard for Ctrl+C and Ctrl+V (Dear ImGui <c>v1.93.1-docking</c>,
    /// <c>imgui_widgets.cpp:2818</c> for a number, <c>:639</c> for a button). A row's name copies the row,
    /// and a box its number. Grayed rows work too, which is why the menu is opened here and drawn once
    /// below everything: Copy applies to a value not set here, and a menu drawn inside a grayed row would
    /// be grayed with it. The clipboard is read once, when the menu opens.
    /// </remarks>
    private static void Copies(ICopyable? value)
    {
        if (value is null)
        {
            return;
        }

        Placed(s_copyPlaces, value);
        if (s_rowChanged is { } changed)
        {
            s_copyChanged[value] = changed;
        }

        if (ImGui.IsMouseClicked(ImGuiMouseButton.Right) && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            s_copyMenu = value;
            s_copyClip = ClipboardText();
            ImGui.OpenPopup(s_copyMenuId);
        }

        if (ImGui.IsItemFocused())
        {
            s_copyFocus = value;
        }
    }

    /// <summary>The text on the clipboard, or null for none.</summary>
    private static string? ClipboardText() => ImGui.GetClipboardText() is { Length: > 0 } text ? text : null;

    /// <summary>Control+C and Control+V, on what has the keyboard, while nothing is being typed.</summary>
    private static void CopyPasteKeys()
    {
        if (s_copyFocus is not { } value
            || !ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows)
            || ImGui.GetIO().WantTextInput)
        {
            return;
        }

        if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.C))
        {
            if (value.Copied is { } text)
            {
                ImGui.SetClipboardText(text);
            }
        }
        else if (ImGui.IsKeyChordPressed(ImGuiKey.ModCtrl | ImGuiKey.V) && ClipboardText() is { } clip)
        {
            value.Paste(clip);
        }
    }

    /// <summary>
    /// The menu a right-click opens on a value: Copy and Paste, and on a rotation, Copy Euler Angles
    /// and Copy Quaternion in place of Copy. Each grayed item says why when the pointer rests on it.
    /// </summary>
    private static void CopyPasteMenu()
    {
        if (!ImGui.BeginPopup(CopyMenu))
        {
            return;
        }

        if (s_copyMenu is { } value)
        {
            bool mac = OperatingSystem.IsMacOS();

            if (value is AnglesRow rotation)
            {
                CopyItem("Copy Euler Angles", rotation.CopiedAngles, null);
                CopyItem("Copy Quaternion", rotation.Copied, null);
            }
            else
            {
                CopyItem("Copy", value.Copied, mac ? "Cmd+C" : "Ctrl+C");
            }

            string? why = value.WhyNotPasted(s_copyClip);
            if (Menus.Item("Paste", Icons.Clipboard, mac ? "Cmd+V" : "Ctrl+V", enabled: why is null) && s_copyClip is { } clip)
            {
                value.Paste(clip);
            }

            Placed(s_copyItems, "Paste");
            Tooltips.ForItem(why);

            // A row an instance changed of its prefab takes the prefab's back.
            if (s_copyChanged.TryGetValue(value, out RowChange changed))
            {
                ImGui.Separator();
                if (Menus.Item($"Revert to {s_revertTo}", Icons.ArrowCounterClockwise))
                {
                    s_revertAsked = changed;
                }

                Placed(s_copyItems, "Revert");
                ApplyItems(changed, place: "Apply:");
            }
        }

        ImGui.EndPopup();
    }

    private static void CopyItem(string label, string? text, string? keys)
    {
        if (Menus.Item(label, Icons.Copy, keys, enabled: text is not null) && text is not null)
        {
            ImGui.SetClipboardText(text);
        }

        Placed(s_copyItems, label);
        Tooltips.ForItem(text is null ? CopyDiffers : null);
    }

    /// <summary>
    /// Add Component: a button under the last section, and a list below it filtered by typing.
    /// </summary>
    /// <remarks>
    /// The search box has the keyboard when the list opens, so the name can be typed at once; Enter adds
    /// the first entry, and a click adds any. Each entry shows its source faintly, since Bevy's crates and
    /// the game's components sit side by side. The popup is placed inside the window it opened from: left
    /// alone, the library puts it wherever the monitor has room, and one hanging below the window gets a
    /// window of its own each time it opens.
    /// </remarks>
    private void DrawAddComponent(AddComponentViewModel add)
    {
        const string popup = "##add-component";
        const float listHeight = 260f;
        const float margin = 8f;

        ImGui.Spacing();
        float width = ImGui.GetContentRegionAvail().X;
        ImGuiStylePtr style = ImGui.GetStyle();

        // A popup is as tall as what is in it, so the list is given a height and the popup's is
        // worked out from it: a list left to fill the popup made it a few pixels taller than asked,
        // past the window's edge, and it opened as a window of its own.
        float height = ImGui.GetFrameHeight() + style.ItemSpacing.Y + listHeight + (style.WindowPadding.Y * 2f);
        float inner = width - (style.WindowPadding.X * 2f);

        if (Buttons.Text("Add Component", new Vector2(width, 0f)))
        {
            add.Open();
            _addSearch = string.Empty;
            _addOpening = true;
            ImGui.OpenPopup(popup);
        }

        Vector2 below = new(ImGui.GetItemRectMin().X, ImGui.GetItemRectMax().Y);
        ImGuiViewportPtr viewport = ImGui.GetWindowViewport();
        float bottom = viewport.WorkPos.Y + viewport.WorkSize.Y - margin;
        float right = viewport.WorkPos.X + viewport.WorkSize.X - margin;
        float top = MathF.Max(viewport.WorkPos.Y, MathF.Min(below.Y, bottom - height));
        float left = MathF.Max(viewport.WorkPos.X, MathF.Min(below.X, right - width));

        ImGui.SetNextWindowPos(new Vector2(left, top), ImGuiCond.Appearing);

        if (!ImGui.BeginPopup(popup))
        {
            return;
        }

        if (_addOpening)
        {
            ImGui.SetKeyboardFocusHere();
            _addOpening = false;
        }

        ImGui.SetNextItemWidth(inner);
        bool enter = ImGui.InputTextWithHint("##search", "Search", ref _addSearch, SearchLimit, ImGuiInputTextFlags.EnterReturnsTrue);
        add.Search = _addSearch;

        IReadOnlyList<AddableEntry> results = add.Results;

        if (enter && results.Count > 0 && results[0].WhyNot is null)
        {
            add.Add(results[0]);
            ImGui.CloseCurrentPopup();
        }

        if (ImGui.BeginChild("##results", new Vector2(inner, listHeight)))
        {
            float edge = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;

            if (!add.Loaded)
            {
                Dim("Reading what can be added...");
            }
            else if (results.Count == 0)
            {
                Dim(add.Search.Length == 0 ? "Nothing more can be added." : "Nothing by that name can be added.");
            }

            foreach (AddableEntry entry in results)
            {
                ImGui.PushID(entry.Component);

                ImGui.BeginDisabled(entry.WhyNot is not null);
                if (Buttons.Selectable(entry.Title, false, ImGuiSelectableFlags.AllowOverlap))
                {
                    add.Add(entry);
                    ImGui.CloseCurrentPopup();
                }

                ImGui.EndDisabled();
                Placed(_addablePlaces, entry.Component);

                // What the code calls it, where the line reads otherwise, as a section's header says.
                if (entry.WhyNot is not null)
                {
                    Tooltips.ForItem(entry.WhyNot);
                }
                else if (entry.Editor is null && entry.Title != entry.Component)
                {
                    Tooltips.ForItem(entry.Component);
                }

                if (entry.Module.Length > 0)
                {
                    ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX(), edge - ImGui.CalcTextSize(entry.Module).X));
                    Dim(entry.Module);
                }

                ImGui.PopID();
            }
        }

        ImGui.EndChild();
        ImGui.EndPopup();
    }

    /// <summary>
    /// The top of the Inspector for an entity: the enable checkbox, its name, and the normal/Debug view
    /// switch.
    /// </summary>
    /// <remarks>
    /// The name is committed when the field loses focus or on Enter, so a rename is one undo entry, not
    /// one per letter; Escape restores it. Debug is a toggle at the end of the line, drawn like the Logs
    /// panel's filters (flat and gray while off), since this panel has no menu and a toggle shows the
    /// current view without being opened.
    /// </remarks>
    private void DrawEntityHeader(InspectorViewModel inspector)
    {
        EntityHeaderViewModel header = inspector.EntityHeader;
        ImGuiStylePtr style = ImGui.GetStyle();

        bool active = header.Active;
        if (MixedCheckbox("##active", ref active, header.ActiveMixed))
        {
            header.Active = active;
        }

        Tooltips.ForItem((header.ActiveMixed, active) switch
        {
            (true, true) => "Switch all of them off, with everything under them",
            (true, false) => "Switch all of them on",
            (false, true) => "Switch off, with everything under it",
            (false, false) => "Switch on",
        });
        ImGui.SameLine();
        DrawEye(header);
        ImGui.SameLine();

        const string debug = "Debug";
        float toggle = ImGui.CalcTextSize(debug).X + (style.FramePadding.X * 2f);
        ImGui.SetNextItemWidth(MathF.Max(40f, ImGui.GetContentRegionAvail().X - toggle - style.ItemSpacing.X));

        // Named differently, the picked are a dash until somebody types, and the box starts empty.
        string name = header.NameEditing ? _nameDraft : header.NameMixed ? string.Empty : header.Name;
        bool typed = ImGui.InputTextWithHint("##name", header.NameMixed ? Mixed : header.Placeholder, ref name, NameLimit);

        if (typed)
        {
            _nameDraft = name;
        }
        else if (ImGui.IsItemActivated())
        {
            _nameDraft = header.NameMixed ? string.Empty : header.Name;
        }

        header.NameEditing = ImGui.IsItemActive();

        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            header.Name = _nameDraft;
        }

        ImGui.SameLine();
        bool on = inspector.Debug;
        ImGui.PushStyleColor(ImGuiCol.Button, on ? ImGui.GetColorU32(ImGuiCol.Button) : 0u);
        ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(on ? ImGuiCol.Text : ImGuiCol.TextDisabled));

        if (Buttons.Text(debug))
        {
            inspector.Debug = !on;
            Layout.Changed();
        }

        // No tooltip: one at the window's right-hand edge hung past it, and the library gave it a
        // window of its own each time it appeared.
        ImGui.PopStyleColor(2);

        DrawEntityLayer(header);
        DrawEntityPrefab();

        if (header.SwitchedOffAbove)
        {
            Dim("Switched off by something above it.");
        }

        if (header.HiddenAbove is { } hider)
        {
            Dim($"Hidden by {hider} above it.");
            Placed(_inspectorPlaces, "hidden-above");
        }
    }

    /// <summary>
    /// The Prefab row under the layer, for one entity picked that is an instance of a prefab or in
    /// one: Open, which opens that instance's prefab on its own, as a double-click on its file does;
    /// grayed while it cannot be, saying why.
    /// </summary>
    private void DrawEntityPrefab()
    {
        HierarchyViewModel tree = _editor.Hierarchy;
        if (tree.PickedIds is not [ulong picked] || tree.RowOf(picked) is not { } row || tree.Edits.InstanceOf(row) is not { } instance)
        {
            return;
        }

        // An entity the scene added inside the instance is the scene's, not the prefab's.
        bool added = !ReferenceEquals(instance, row) && !row.IsPrefabPart;
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Prefab");
        Tooltips.ForItem(ReferenceEquals(instance, row) ? "It is an instance of a prefab"
            : added ? $"It was added to {instance.Label}, an instance of a prefab, which does not have it"
            : $"It is in {instance.Label}, an instance of a prefab");
        ImGui.SameLine();
        if (added)
        {
            DrawAddedTo(row, instance);
            return;
        }

        // What the prefab is called, in its teal, and the one it is a variant of after it; Overrides
        // and Open at the row's end, the name cut short where it would not fit before them.
        ImGuiStylePtr style = ImGui.GetStyle();
        string overrides = $"Overrides {Icons.CaretDown}";
        float buttons = ImGui.CalcTextSize("Open").X + ImGui.CalcTextSize(overrides).X + (style.FramePadding.X * 4f) + style.ItemSpacing.X;
        float room = ImGui.GetContentRegionAvail().X - buttons - style.ItemSpacing.X;
        float end = ImGui.GetCursorPosX() + MathF.Max(room + style.ItemSpacing.X, 0f);
        PrefabRowSaid = null;
        if (_editor.Prefabs.PrefabNamed(instance) is { } names && room > 0f)
        {
            string name = $"{(names.Base is null ? Icons.Cube : Icons.CubeFocus)} {names.Name}";
            string variant = names.Base is { } basis ? $", a variant of {basis}" : string.Empty;
            PrefabRowSaid = names.Name + variant;
            if (ImGui.CalcTextSize(name + variant).X <= room)
            {
                Said(name, PrefabColor);
                if (variant.Length > 0)
                {
                    ImGui.SameLine(0f, 0f);
                    Dim(variant);
                }
            }
            else
            {
                Said(Fit(name + variant, room), PrefabColor);
            }

            ImGui.SameLine();
        }

        ImGui.SetCursorPosX(end);
        if (Buttons.Text($"{overrides}##overrides"))
        {
            _overridesAsked = instance.Id;
            _editor.Prefabs.ReadOverrides(instance);
            ImGui.OpenPopup(OverridesList);
        }

        Placed(_inspectorPlaces, "overrides");
        Tooltips.ForItem("What this instance changed and added of its prefab: each taken back, or applied to the prefab, or all of it");
        DrawOverrides(instance);
        ImGui.SameLine();

        string? why = _editor.Prefabs.WhyNotPrefabOpened(row);
        ImGui.BeginDisabled(why is not null);
        if (Buttons.Text("Open##open-prefab"))
        {
            _editor.Prefabs.OpenPrefab(row);
        }

        Placed(_inspectorPlaces, "open-prefab");
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip | ImGuiHoveredFlags.AllowWhenDisabled))
        {
            Tooltips.Show(why ?? "Opens the prefab on its own, the scene set aside, as a double-click on its file does");
        }

        ImGui.EndDisabled();
    }

    /// <summary>
    /// The Prefab row of an entity the scene added inside an instance: what it was added to - or the
    /// entity it was added with, which it is under - and Apply, which puts that, with all under it,
    /// into the prefab, asking which where it can go to several; and Revert, which takes it out.
    /// </summary>
    private void DrawAddedTo(EntityViewModel row, EntityViewModel instance)
    {
        // What was added: the highest of what is above it that the prefab did not supply.
        HierarchyViewModel tree = _editor.Hierarchy;
        EntityViewModel top = row;
        for (int step = 0; step < 4096 && tree.RowOf(top.Parent) is { } above && above.Id != instance.Id && !above.IsPrefabPart; step++)
        {
            top = above;
        }

        string said = ReferenceEquals(top, row) ? $"added to {instance.Label}" : $"in {top.Label}, added to {instance.Label}";
        PrefabRowSaid = said;
        ImGuiStylePtr style = ImGui.GetStyle();
        float buttons = ImGui.CalcTextSize("Apply").X + ImGui.CalcTextSize("Revert").X + (style.FramePadding.X * 4f) + style.ItemSpacing.X;
        float room = ImGui.GetContentRegionAvail().X - buttons - style.ItemSpacing.X;
        float end = ImGui.GetCursorPosX() + MathF.Max(room + style.ItemSpacing.X, 0f);
        if (room > 0f)
        {
            Said(Fit(said, room));
            ImGui.SameLine();
        }

        ImGui.SetCursorPosX(end);
        var item = new PrefabOverride(OverrideKind.AddedEntity, top.Id, top.Label);
        IReadOnlyList<PrefabTarget>? targets = _editor.Prefabs.ApplyTargetsOf(instance);
        ImGui.BeginDisabled(targets is not { Count: > 0 });
        if (Buttons.Text("Apply##added-apply") && targets is { Count: > 0 })
        {
            if (targets.Count == 1)
            {
                _editor.Prefabs.ApplyOverride(instance, item, targets[0], top.Label);
            }
            else
            {
                ImGui.OpenPopup(AddedApplyTo);
            }
        }

        ImGui.EndDisabled();
        Placed(_inspectorPlaces, "added-apply");
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip | ImGuiHoveredFlags.AllowWhenDisabled))
        {
            Tooltips.Show(targets is { Count: 0 } ? NoApply : $"Puts {top.Label}, with all under it, into the prefab, so every instance of it has it");
        }

        if (targets is { Count: > 1 } && ImGui.BeginPopup(AddedApplyTo))
        {
            foreach (PrefabTarget target in targets)
            {
                if (Menus.Item($"Apply to {target.Name}", Icons.Plus))
                {
                    _editor.Prefabs.ApplyOverride(instance, item, target, top.Label);
                }

                Placed(_inspectorPlaces, $"added-apply-to:{target.Name}");
            }

            ImGui.EndPopup();
        }

        ImGui.SameLine();
        if (Buttons.Text("Revert##added-revert"))
        {
            _editor.Prefabs.RevertOverride(instance, item, top.Label);
        }

        Placed(_inspectorPlaces, "added-revert");
        Tooltips.ForItem($"Takes {top.Label}, with all under it, out of {instance.Label}");
    }

    /// <summary>What the menu asking which prefab an added entity's Apply goes to is known as.</summary>
    private const string AddedApplyTo = "##added-apply-to";

    /// <summary>What the list of what an instance did of its prefab is known as.</summary>
    private const string OverridesList = "##overrides-list";

    /// <summary>The instance the list was last asked to be read for, so it is asked once for each, as one built again is another.</summary>
    private ulong _overridesAsked;

    /// <summary>What an Apply of the list waits to be told where to go: the item, or null for all of it, and its title.</summary>
    private (PrefabOverride? Item, string Title)? _applying;

    /// <summary>
    /// The list of what <paramref name="instance"/> did of its prefab, under the Prefab row's Overrides:
    /// entity by entity, each component it changed marked by a teal dot and each it added, and each
    /// entity added, by a teal +; a line picked picks its entity, and pointed at shows its own Revert
    /// and Apply. Revert All and Apply All at its foot. Apply to an instance of a variant asks which
    /// prefab: the variant, or one it is a variant of.
    /// </summary>
    private void DrawOverrides(EntityViewModel instance)
    {
        float em = ImGui.GetFontSize();
        ImGui.SetNextWindowSizeConstraints(new Vector2(em * 16f, 0f), new Vector2(em * 32f, em * 30f));

        // Under the button, its right edge at the button's, wherever on the button it was clicked: at
        // the pointer, as a popup opens, it ran off the editor's screen onto the next one when the
        // button was clicked near its right. Put there each frame, as the list grows once it is read.
        if (_inspectorPlaces.TryGetValue("overrides", out (Vector2 Min, Vector2 Max) button))
        {
            ImGui.SetNextWindowPos(button.Max, ImGuiCond.Always, new Vector2(1f, 0f));
        }

        if (!ImGui.BeginPopup(OverridesList))
        {
            return;
        }

        _overridesPlaces.Clear();
        _overridesPlaces["list"] = (ImGui.GetWindowPos(), ImGui.GetWindowPos() + ImGui.GetWindowSize());
        IReadOnlyList<PrefabTarget> targets = _editor.Prefabs.ApplyTargetsOf(instance) ?? [];
        if (_editor.Prefabs.Overrides is not { } read || read.Instance != instance.Id)
        {
            // The instance as it is now: one built again by a revert is another entity, read again.
            if (_overridesAsked != instance.Id)
            {
                _overridesAsked = instance.Id;
                _editor.Prefabs.ReadOverrides(instance);
            }

            Dim("Reading what it changed…");
            ImGui.EndPopup();
            return;
        }

        HierarchyViewModel tree = _editor.Hierarchy;

        // Under the entity it is about, an entity added under the one it was put under; one of two
        // headings alike - a part of each of two instances of one prefab - after what it is under.
        ulong Under(PrefabOverride item) =>
            item.Kind == OverrideKind.AddedEntity && tree.RowOf(item.Entity) is { Parent: not 0 } added ? added.Parent : item.Entity;
        string Label(ulong entity) => tree.RowOf(entity)?.Label ?? string.Empty;
        HashSet<string> alike = [.. read.Items.Select(Under).Distinct().GroupBy(Label).Where(group => group.Count() > 1).Select(group => group.Key)];

        ulong heading = 0;
        bool acted = false;
        foreach (PrefabOverride item in read.Items)
        {
            ulong under = Under(item);
            if (under != heading)
            {
                heading = under;
                string label = tree.RowOf(under)?.Label ?? item.Name;
                Dim(alike.Contains(label) && tree.RowOf(under) is { Parent: not 0 } row ? $"{Label(row.Parent)} {Icons.CaretRight} {label}" : label);
            }

            string what = item.Kind == OverrideKind.AddedEntity ? item.Name
                : item.Kind == OverrideKind.RemovedComponent ? _editor.Inspector.HeaderOfRemoved(item.Component!)
                : _editor.Inspector.HeaderOf(item.Component!);
            string title = item.Kind == OverrideKind.AddedEntity ? item.Name : $"{item.Name}'s {what}";
            string key = $"{item.Kind}:{item.Name}:{item.Component}";

            // By the entity, which two lines of one name each have their own of.
            ImGui.PushID($"{item.Kind}:{item.Entity}:{item.Component}");

            Vector2 at = ImGui.GetCursorScreenPos();
            float width = ImGui.GetContentRegionAvail().X;
            float height = ImGui.GetFrameHeight();
            // Still pointed at while one of its buttons is held, or the press would never be let go on it.
            bool hot = ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem) && ImGui.IsMouseHoveringRect(at, at + new Vector2(width, height));
            if (Buttons.Selectable($"      {what}##line", false, ImGuiSelectableFlags.AllowOverlap, new Vector2(0f, height)) && tree.RowOf(item.Entity) is { } picked)
            {
                tree.Click(picked);
            }

            Placed(_overridesPlaces, $"line:{key}");

            // A teal dot for what it changed, a teal + for what it added, a teal minus for what it took off.
            ImDrawListPtr draw = ImGui.GetWindowDrawList();
            uint teal = ImGui.ColorConvertFloat4ToU32(PrefabColor);
            var mark = new Vector2(at.X + (em * 0.6f), at.Y + (height / 2f));
            if (item.Kind == OverrideKind.Changed)
            {
                draw.AddCircleFilled(mark, 3f, teal);
            }
            else
            {
                string sign = item.Kind == OverrideKind.RemovedComponent ? RemovedMark : AddedMark;
                draw.AddText(mark - (ImGui.CalcTextSize(sign) / 2f), teal, sign);
            }

            if (hot)
            {
                float revert = ImGui.CalcTextSize("Revert").X + (ImGui.GetStyle().FramePadding.X * 2f);
                float apply = ImGui.CalcTextSize("Apply").X + (ImGui.GetStyle().FramePadding.X * 2f);
                ImGui.SameLine(MathF.Max(0f, ImGui.GetCursorStartPos().X + width - revert - apply - ImGui.GetStyle().ItemSpacing.X));
                if (Buttons.Text("Revert##line-revert"))
                {
                    acted = _editor.Prefabs.RevertOverride(instance, item, title);
                }

                Placed(_overridesPlaces, $"revert:{key}");
                ImGui.SameLine();
                ImGui.BeginDisabled(targets.Count == 0);
                if (Buttons.Text("Apply##line-apply"))
                {
                    acted = Apply(instance, item, title, targets);
                }

                ImGui.EndDisabled();
                Placed(_overridesPlaces, $"apply:{key}");
                if (targets.Count == 0 && ImGui.IsItemHovered(ImGuiHoveredFlags.ForTooltip | ImGuiHoveredFlags.AllowWhenDisabled))
                {
                    Tooltips.Show(NoApply);
                }
            }

            ImGui.PopID();
        }

        if (read.Items.Count == 0)
        {
            Dim("Nothing changed of the prefab.");
        }

        ImGui.Separator();
        ImGui.BeginDisabled(read.Items.Count == 0);
        if (Buttons.Text("Revert All"))
        {
            acted = _editor.Prefabs.RevertOverride(instance, null, $"all of {instance.Label}");
        }

        Placed(_overridesPlaces, "revert-all");
        ImGui.SameLine();
        ImGui.BeginDisabled(targets.Count == 0);
        if (Buttons.Text("Apply All"))
        {
            acted = Apply(instance, null, $"all of {instance.Label}", targets);
        }

        ImGui.EndDisabled();
        Placed(_overridesPlaces, "apply-all");
        ImGui.EndDisabled();

        // Apply to an instance of a variant: to which prefab.
        if (_applying is { } applying && ImGui.BeginPopup(ApplyTo))
        {
            foreach (PrefabTarget target in targets)
            {
                if (Buttons.MenuItem($"Apply to {target.Name}"))
                {
                    acted = _editor.Prefabs.ApplyOverride(instance, applying.Item, target, applying.Title);
                    _applying = null;
                }

                Placed(_overridesPlaces, $"apply-to:{target.Name}");
            }

            ImGui.EndPopup();
        }

        // What was done changes the list, which is read again for the instance as it is then.
        if (acted)
        {
            _overridesAsked = 0;
            _editor.Prefabs.ReadOverrides(instance);
        }

        ImGui.EndPopup();
    }

    /// <summary>What the menu asking which prefab an Apply goes to is known as.</summary>
    private const string ApplyTo = "##apply-to";

    /// <summary>Why nothing of a model's instance is applied, as a grayed Apply says.</summary>
    private const string NoApply = "A model's prefab is made by its import: change it in its import settings, or in a prefab made of an instance of it";

    /// <summary>
    /// Applies <paramref name="item"/> to the instance's prefab where there is one prefab it can go to;
    /// where there are more, a variant's and its bases', asks which.
    /// </summary>
    /// <returns>Whether it was applied now.</returns>
    private bool Apply(EntityViewModel instance, PrefabOverride? item, string title, IReadOnlyList<PrefabTarget> targets)
    {
        if (targets.Count == 1)
        {
            return _editor.Prefabs.ApplyOverride(instance, item, targets[0], title);
        }

        _applying = (item, title);
        ImGui.OpenPopup(ApplyTo);
        return false;
    }

    /// <summary>Where each part of the Overrides list was drawn this frame, for a test to find: <c>list</c>, the list itself; <c>line:</c>, <c>revert:</c> and <c>apply:</c> and an item's kind, entity and component, <c>revert-all</c>, <c>apply-all</c> and <c>apply-to:</c> and a prefab's name.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _overridesPlaces = new(StringComparer.Ordinal);

    /// <summary>Where a part of the Overrides list was drawn the last frame it was; see <see cref="_overridesPlaces"/>.</summary>
    internal (Vector2 Min, Vector2 Max)? PlaceOfOverride(string key) =>
        _overridesPlaces.TryGetValue(key, out (Vector2, Vector2) place) ? place : null;

    /// <summary>The layer a Layer row was asked to put the entity on, while the question whether its children go too is open.</summary>
    private int? _layerAsked;

    /// <summary>
    /// The entity's layer, a row under its name: a list of the project's named layers, each by its
    /// number and name, the one it is on picked, and Add Layer... under them, which opens Project
    /// Settings at Layers. Picked for an entity with something under it, it asks whether that
    /// goes too.
    /// </summary>
    private void DrawEntityLayer(EntityHeaderViewModel header)
    {
        LayersViewModel layers = _editor.Layers;
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Layer");
        Tooltips.ForItem("The layer it is on, of the project's 32: what a camera's Culling Mask draws, and what physics and rays meet");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(MathF.Min(ImGui.GetContentRegionAvail().X, ImGui.GetFontSize() * 14f));

        string shown = header.LayerMixed ? Mixed : LayerLabel(header.Layer, layers.NameOf(header.Layer));
        bool open = ImGui.BeginCombo("##entity-layer", shown);
        (Vector2 Min, Vector2 Max) list = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        _inspectorPlaces["entity-layer"] = list;
        if (open)
        {
            foreach ((int layer, string name) in layers.Named)
            {
                if (Buttons.Selectable($"{LayerLabel(layer, name)}##{layer}", !header.LayerMixed && layer == header.Layer))
                {
                    if (header.HasChildren)
                    {
                        _layerAsked = layer;
                    }
                    else
                    {
                        header.SetLayer(layer, children: false);
                    }
                }

                Placed(_inspectorPlaces, $"entity-layer:{layer}");
            }

            ImGui.Separator();
            if (Buttons.Selectable("Add Layer..."))
            {
                OpenProjectSettings(ProjectSettingsViewModel.LayersCategory);
            }

            Placed(_inspectorPlaces, "entity-layer:add");
            ImGui.EndCombo();
        }

        if (_layerAsked is not null && !ImGui.IsPopupOpen("##layer-children"))
        {
            ImGui.OpenPopup("##layer-children");
        }

        // Asked under the list, where the layer was picked, rather than wherever the pointer let go
        // of it; moved left and up as far as it must be to stay on the screen.
        if (_layerAsked is { } pending)
        {
            const float margin = 8f;
            ImGuiStylePtr style = ImGui.GetStyle();
            float answers = LayerAnswers.Sum(answer => ImGui.CalcTextSize(answer).X + (style.FramePadding.X * 2f)) + (style.ItemSpacing.X * (LayerAnswers.Length - 1));
            float width = MathF.Max(ImGui.CalcTextSize(LayerQuestion(pending)).X, answers) + (style.WindowPadding.X * 2f);
            float height = ImGui.GetTextLineHeightWithSpacing() + ImGui.GetFrameHeight() + (style.WindowPadding.Y * 2f);
            ImGuiViewportPtr viewport = ImGui.GetWindowViewport();
            float left = MathF.Max(viewport.WorkPos.X, MathF.Min(list.Min.X, viewport.WorkPos.X + viewport.WorkSize.X - margin - width));
            float top = MathF.Max(viewport.WorkPos.Y, MathF.Min(list.Max.Y + style.ItemSpacing.Y, viewport.WorkPos.Y + viewport.WorkSize.Y - margin - height));
            ImGui.SetNextWindowPos(new Vector2(left, top), ImGuiCond.Appearing);
        }

        if (!ImGui.BeginPopup("##layer-children"))
        {
            _layerAsked = null;
            return;
        }

        if (_layerAsked is not { } asked)
        {
            ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
            return;
        }

        _inspectorPlaces["layer-children"] = (ImGui.GetWindowPos(), ImGui.GetWindowPos() + ImGui.GetWindowSize());
        ImGui.TextUnformatted(LayerQuestion(asked));
        if (Buttons.Text(LayerAnswers[0]))
        {
            header.SetLayer(asked, children: true);
            _layerAsked = null;
            ImGui.CloseCurrentPopup();
        }

        Placed(_inspectorPlaces, "layer-children:yes");
        ImGui.SameLine();
        if (Buttons.Text(LayerAnswers[1]))
        {
            header.SetLayer(asked, children: false);
            _layerAsked = null;
            ImGui.CloseCurrentPopup();
        }

        Placed(_inspectorPlaces, "layer-children:no");
        ImGui.SameLine();
        if (Buttons.Text(LayerAnswers[2]))
        {
            _layerAsked = null;
            ImGui.CloseCurrentPopup();
        }

        Placed(_inspectorPlaces, "layer-children:cancel");
        ImGui.EndPopup();
    }

    /// <summary>The answers to <see cref="LayerQuestion"/>, in the order they stand.</summary>
    private static readonly string[] LayerAnswers = ["Yes, Change Children", "No, This Entity Only", "Cancel"];

    /// <summary>What picking layer <paramref name="layer"/> for an entity with something under it asks.</summary>
    private string LayerQuestion(int layer) => $"Put what is under it on {LayerLabel(layer, _editor.Layers.NameOf(layer))} as well?";

    /// <summary>A layer as a list of them shows it: <c>8: Player</c>, or its number alone where it has no name.</summary>
    private static string LayerLabel(int layer, string? name) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{layer}: {name ?? "(unnamed)"}");

    /// <summary>A fixed text's box while it is typed in, by its row; made the row's as the box is let go of.</summary>
    private readonly Draft<FieldViewModel, string> _textDraft = new();

    /// <summary>
    /// A field that is a fixed text - a <see cref="FixedText64"/> - as a box to type in, taking no
    /// more bytes than its room, kept as it is let go of, as one change; Mixed where the entities
    /// picked hold others.
    /// </summary>
    private void DrawTextField(FieldViewModel field, string label)
    {
        ImGui.PushID(field.Name);
        float width = Named(label, field.Tooltip, code: field.Name);
        ImGui.BeginDisabled(field.ReadOnly);
        ImGui.SetNextItemWidth(width);
        string? held = field.TextValue;
        string text = _textDraft.Shown(field, held ?? string.Empty);
        if (ImGui.InputTextWithHint("##text", held is null ? Mixed : string.Empty, ref text, (uint)field.TextRoom + 1))
        {
            _textDraft.Type(field, text);
        }

        Placed(_inspectorPlaces, "text:" + field.Name);
        if (_textDraft.Finished(field, out string? typed))
        {
            field.UseText(typed);
        }

        ImGui.EndDisabled();
        ImGui.PopID();
    }

    /// <summary>
    /// A field that is which layers meet which - a <see cref="LayerMatrix"/>, Physics 2D's collisions -
    /// as a triangle of ticks: the named layers down the side, and along the top on their sides, the
    /// last first, so each pair has one tick, ticked where they meet.
    /// </summary>
    private void DrawLayerMatrix(FieldViewModel field, string label)
    {
        IReadOnlyList<(int Layer, string Name)> named = _editor.Layers.Named;
        int count = named.Count;
        ImGui.PushID(field.Name);
        ImGui.TextUnformatted(label);
        if (field.Tooltip is { } tooltip)
        {
            Tooltips.ForItem(tooltip);
        }

        ImGuiStylePtr style = ImGui.GetStyle();
        float cell = ImGui.GetFrameHeight() + 2f;
        float line = ImGui.GetTextLineHeight();
        float widest = named.Max(layer => ImGui.CalcTextSize(layer.Name).X);
        float side = widest + style.ItemSpacing.X;
        Vector2 origin = ImGui.GetCursorScreenPos() + new Vector2(style.IndentSpacing, 0f);
        float top = origin.Y + widest + style.ItemSpacing.Y;

        // The names along the top, on their sides, reading upwards, each over its column.
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        uint color = ImGui.GetColorU32(ImGuiCol.Text);
        for (int column = 0; column < count; column++)
        {
            string name = named[count - 1 - column].Name;
            var pivot = new Vector2(origin.X + side + (column * cell) + ((cell - line) / 2f), top - style.ItemSpacing.Y);
            DrawSideways(draw, pivot, color, name);
        }

        ImGui.Dummy(new Vector2(style.IndentSpacing + side + (count * cell), widest + style.ItemSpacing.Y));

        // A row a layer, the first at the top: a tick for each layer from the last down to its own.
        ImGui.BeginDisabled(field.ReadOnly);
        for (int row = 0; row < count; row++)
        {
            (int layer, string name) = named[row];
            float y = top + (row * cell);
            ImGui.SetCursorScreenPos(new Vector2(origin.X, y + ((cell - ImGui.GetFrameHeight()) / 2f) + style.FramePadding.Y));
            ImGui.TextUnformatted(name);
            for (int column = 0; column < count - row; column++)
            {
                int other = named[count - 1 - column].Layer;
                ImGui.SetCursorScreenPos(new Vector2(origin.X + side + (column * cell), y));
                bool meet = field.Meet(layer, other) ?? false;
                if (ImGui.Checkbox(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"##{layer}-{other}"), ref meet))
                {
                    field.UseMeet(layer, other, meet);
                }

                Placed(_inspectorPlaces, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"matrix:{field.Name}:{layer}:{other}"));
                Tooltips.ForItem(meet ? $"{name} and {named[count - 1 - column].Name} meet" : $"{name} and {named[count - 1 - column].Name} pass through each other");
            }
        }

        ImGui.EndDisabled();
        ImGui.SetCursorScreenPos(new Vector2(origin.X - style.IndentSpacing, top + (count * cell)));
        ImGui.Dummy(new Vector2(0f, style.ItemSpacing.Y));
        ImGui.PopID();
    }

    /// <summary>
    /// Draws <paramref name="text"/> on its side, reading upwards, its foot at <paramref name="pivot"/>:
    /// drawn as any text, and its corners turned a quarter about that point, which Dear ImGui does
    /// not do itself.
    /// </summary>
    private static unsafe void DrawSideways(ImDrawListPtr draw, Vector2 pivot, uint color, string text)
    {
        int first = draw.VtxBuffer.Size;
        draw.AddText(pivot, color, text);
        var vertices = (ImDrawVert*)draw.VtxBuffer.Data;
        for (int at = first; at < draw.VtxBuffer.Size; at++)
        {
            Vector2 from = vertices[at].pos - pivot;
            vertices[at].pos = pivot + new Vector2(from.Y, -from.X);
        }
    }

    /// <summary>
    /// A field that is a mask of the project's layers - a camera's Culling Mask - as a list of them to
    /// tick, under Nothing and Everything: the text Nothing, Everything, the one layer's name, or
    /// Mixed... for several.
    /// </summary>
    private void DrawLayerMaskChoice(FieldViewModel field, string label)
    {
        LayersViewModel layers = _editor.Layers;
        ImGui.PushID(field.Name);
        float width = Named(label, field.Tooltip, code: field.Name);
        ImGui.BeginDisabled(field.ReadOnly);
        ImGui.SetNextItemWidth(width);

        uint? held = field.LayerMask;
        string shown = held switch
        {
            null => Mixed,
            0u => "Nothing",
            uint.MaxValue => "Everything",
            { } one when System.Numerics.BitOperations.PopCount(one) == 1 => layers.NameOf(System.Numerics.BitOperations.TrailingZeroCount(one)) ?? LayerLabel(System.Numerics.BitOperations.TrailingZeroCount(one), null),
            _ => "Mixed...",
        };

        bool open = ImGui.BeginCombo("##mask", shown);
        Placed(_inspectorPlaces, "mask:" + field.Name);
        if (open)
        {
            if (Buttons.Selectable("Nothing", held == 0u))
            {
                field.UseLayerMask(0u);
            }

            Placed(_inspectorPlaces, $"mask:{field.Name}:Nothing");
            if (Buttons.Selectable("Everything", held == uint.MaxValue))
            {
                field.UseLayerMask(uint.MaxValue);
            }

            Placed(_inspectorPlaces, $"mask:{field.Name}:Everything");
            ImGui.Separator();

            // A box each, which keeps the list open, so several are ticked at once.
            foreach ((int layer, string name) in layers.Named)
            {
                uint bit = 1u << layer;
                bool on = held is { } all && (all & bit) != 0;
                if (ImGui.Checkbox($"{name}##{layer}", ref on))
                {
                    field.UseLayerMask(on ? (held ?? 0u) | bit : (held ?? 0u) & ~bit);
                }

                Placed(_inspectorPlaces, $"mask:{field.Name}:{layer}");
            }

            ImGui.EndCombo();
        }

        ImGui.EndDisabled();
        ImGui.PopID();
    }

    /// <summary>
    /// The entity's eye, after its checkbox: whether it is drawn, Bevy's <c>Visibility</c> - an eye
    /// for Inherited, struck through for Hidden, in the accent for Visible, and dimmed while
    /// something above hides it or several picked differ. A click hides it and shows it again; the
    /// arrow beside it, or a right-click, opens all three.
    /// </summary>
    private void DrawEye(EntityHeaderViewModel header)
    {
        EntityVisibility state = header.Visibility;
        bool mixed = header.VisibilityMixed;
        string icon = state == EntityVisibility.Hidden && !mixed ? Icons.EyeSlash : Icons.Eye;
        uint color = mixed || header.HiddenAbove is not null ? ImGui.GetColorU32(ImGuiCol.TextDisabled)
            : state == EntityVisibility.Visible ? ImGui.GetColorU32(ImGuiCol.CheckMark)
            : ImGui.GetColorU32(ImGuiCol.Text);

        ImGui.PushStyleColor(ImGuiCol.Button, 0u);
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        if (IconButton("eye", icon, new Vector2(ImGui.GetFrameHeight(), ImGui.GetFrameHeight())))
        {
            header.ToggleVisibility();
        }

        ImGui.PopStyleColor();
        Placed(_inspectorPlaces, "eye");
        bool menu = ImGui.IsItemClicked(ImGuiMouseButton.Right);
        Tooltips.ForItem(mixed ? "Drawn differently: click to hide them all"
            : state == EntityVisibility.Hidden ? "Hidden, and what is under it set to Inherited: click to show it again. Its code still runs"
            : state == EntityVisibility.Visible ? "Drawn even under a hidden parent: click to hide it"
            : header.HiddenAbove is { } hider ? $"Inherited, and hidden by {hider} above it: click to hide it itself"
            : "Drawn where what is above it is: click to hide it, with what is under it. The arrow for all three");

        ImGui.SameLine(0f, 0f);
        ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled));
        if (IconButton("eye-arrow", Icons.CaretDown, new Vector2(MathF.Round(ImGui.GetFrameHeight() * 0.6f), ImGui.GetFrameHeight())))
        {
            menu = true;
        }

        ImGui.PopStyleColor(2);
        Placed(_inspectorPlaces, "eye-arrow");
        Tooltips.ForItem("Inherited, Hidden or Visible");

        if (menu)
        {
            ImGui.OpenPopup("##visibility");
        }

        if (!ImGui.BeginPopup("##visibility"))
        {
            return;
        }

        foreach ((EntityVisibility each, string glyph, string says) in new[]
        {
            (EntityVisibility.Inherited, Icons.Eye, "as what is above it"),
            (EntityVisibility.Hidden, Icons.EyeSlash, "with what is under it"),
            (EntityVisibility.Visible, Icons.Eye, "even under a hidden parent"),
        })
        {
            if (Buttons.Selectable($"{glyph} {each}##{each}", !mixed && each == state))
            {
                header.Visibility = each;
            }

            Placed(_inspectorPlaces, $"eye:{each}");
            ImGui.SameLine();
            Said(says);
        }

        ImGui.EndPopup();
    }

    /// <summary>How far from a framed header's left its name ends, where the library puts it: after its arrow and three paddings.</summary>
    private static float NameEnd(string name) => ImGui.GetFontSize() + (ImGui.GetStyle().FramePadding.X * 3f) + ImGui.CalcTextSize(name).X;

    /// <summary>What each section's header says on its right, as cut to fit, by the code's name: none where it said nothing.</summary>
    private readonly Dictionary<string, string> _sectionDetails = new(StringComparer.Ordinal);

    /// <summary>What the header of the section <paramref name="title"/> said on its right, as cut to fit; null for nothing.</summary>
    internal string? DetailOf(string title) => _sectionDetails.GetValueOrDefault(title);

    /// <summary>What an open section with nothing in it says.</summary>
    internal const string NothingToShow = "This component has nothing to show.";

    /// <summary>One section of the normal view: an editor's, or one component in the generic editor.</summary>
    /// <remarks>
    /// Opened and closed by its first component, so it stays as somebody left it through every
    /// capture - and through the section being rebuilt, when the entity gains a component.
    /// </remarks>
    private void DrawSection(InspectorViewModel inspector, InspectorSection section)
    {
        ComponentViewModel lead = section.Lead;
        ImGui.PushID(unchecked((int)lead.Id.Value));
        float start = ImGui.GetCursorPosX();
        float end = start + ImGui.GetContentRegionAvail().X;
        float screenEnd = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        Uri? page = _editor.Manual.PageOf(section);

        // Headed in words, and known to the library by the code's name, which stays as the words
        // change: a script built again is still the section somebody left open or closed. The
        // pointer resting on it says what the code calls it, as a field's name does. What the
        // entity's instance added, which its prefab does not give it, has a teal + before its name,
        // drawn in room the name leaves before it.
        bool added = section.Components.Any(component => inspector.AddsToPrefab(component.Name));
        string room = added ? Room(AddedMark) : string.Empty;
        Vector2 headed = ImGui.GetCursorScreenPos();
        // Overlapped by its ? at the right, which takes the click there.
        bool open = ImGui.CollapsingHeader($"{room}{section.Header}###{section.Title}", ImGuiTreeNodeFlags.DefaultOpen | ImGuiTreeNodeFlags.AllowOverlap);
        Placed(_sectionPlaces, section.Title);
        if (added)
        {
            // Where the library puts a framed header's name: after its arrow and three paddings.
            ImGuiStylePtr style = ImGui.GetStyle();
            Vector2 mark = headed + new Vector2(ImGui.GetFontSize() + (style.FramePadding.X * 3f), style.FramePadding.Y);
            ImGui.GetWindowDrawList().AddText(mark, ImGui.ColorConvertFloat4ToU32(PrefabColor), AddedMark);
            _inspectorPlaces[$"added:{section.Title}"] = (mark, mark + ImGui.CalcTextSize(AddedMark));
        }

        if (section.Editor is null && section.Header != section.Title)
        {
            Tooltips.ForItem(section.Title);
        }
        else if (added)
        {
            Tooltips.ForItem($"Added to this instance: its prefab, {s_revertTo}, has no {section.Header}");
        }

        SectionMenu(inspector, section);

        // Its page in the manual, at the header's right end, square, the header's height: what F1 opens with the
        // pointer over the section too. A game's component that names no page has none. What the header says on its
        // right keeps off the header's edge, or sits close by the ?, whose own room keeps it apart.
        float right = end - ImGui.GetStyle().FramePadding.X;
        if (page is not null)
        {
            var size = new Vector2(ImGui.GetFrameHeight());
            ImGui.SameLine(end - size.X);
            ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, ImGui.GetStyle().Colors[(int)ImGuiCol.HeaderActive]);
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, ImGui.GetStyle().Colors[(int)ImGuiCol.HeaderActive]);
            if (IconButton($"manual:{section.Title}", Icons.Question, size))
            {
                _editor.Manual.Open(page);
            }

            ImGui.PopStyleColor(3);
            Tooltips.ForItem(ManualViewModel.TipOf(section, page));
            right = end - size.X - (ImGui.GetStyle().ItemInnerSpacing.X * 0.5f);
        }

        // What the editor says on the header's right of what the entity carries - which kind of material, a
        // game's component's namespace - in the room the name leaves: cut from its start where it does not fit,
        // its last words saying the most, the whole of it on the pointer; left out where not a word fits.
        _sectionDetails.Remove(section.Title);
        if (section.Detail is { Length: > 0 } detail)
        {
            float named = start + NameEnd(room + section.Header) + ImGui.GetStyle().ItemSpacing.X;
            string shown = FitFromStart(detail, right - named);
            if (shown != NameLines.Ellipsis && ImGui.CalcTextSize(shown).X <= right - named)
            {
                ImGui.SameLine(right - ImGui.CalcTextSize(shown).X);
                Said(shown);
                Tooltips.ForItem(shown == detail ? null : detail);
                _sectionDetails[section.Title] = shown;
                _inspectorPlaces[$"detail:{section.Title}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }
        }

        _inspectorPlaces[$"named:{section.Title}"] = (headed, headed + new Vector2(NameEnd(room + section.Header), ImGui.GetFrameHeight()));

        // A component a plugin edits in the Scene view: its button first, Edit Collider.
        if (open && section.EditsInScene && _editables.FirstOrDefault(editable => editable.Component == lead.Id) is { Button: not null } editable)
        {
            DrawEditInScene(editable, section.Header);
        }

        // Where the section's insides start: still there after them, it showed nothing.
        float insides = ImGui.GetCursorPosY();

        if (open && section.Rows is { } rows)
        {
            // What the editor asked for, in place of the fields; a group folded skips the rows that are its.
            for (int at = 0; at < rows.Count; at++)
            {
                if (rows[at] is GroupRow group)
                {
                    if (!DrawGroup(group, [.. rows.Skip(at + 1).Take(group.Count).OfType<LayerRow>()]))
                    {
                        at += group.Count;
                    }

                    continue;
                }

                if (rows[at] is ParticleModuleRow module)
                {
                    if (!DrawParticleModule(module))
                    {
                        at += module.Count;
                    }

                    continue;
                }

                DrawRow(rows[at]);
            }
        }
        else if (open)
        {
            foreach (ComponentViewModel component in section.Components)
            {
                // An editor's section says whose fields are whose once it holds more than one.
                if (section.Components.Count > 1)
                {
                    Dim(inspector.HeaderOf(component.Name));
                }

                DrawFields(component);
            }
        }

        // An animator says what it plays under its Speed.
        if (open && section.Title == Abyss.Core.Scenes.ModelPrefab.Animator && inspector.Animator is { } animator)
        {
            DrawAnimator(animator);
        }

        // A marker such as an Audio Listener, whose being there is all it says.
        if (open && ImGui.GetCursorPosY() == insides)
        {
            Dim(NothingToShow);
            Placed(_inspectorPlaces, $"empty:{section.Title}");
        }

        HelpedComponent(page, headed, new Vector2(screenEnd, ImGui.GetCursorScreenPos().Y));
        ImGui.PopID();
    }

    /// <summary>
    /// The row that starts editing a component in the Scene view, a plugin's: its name, Edit Collider,
    /// and a button of a polygon's dots, lit while it is edited. See <see cref="SceneEditing"/>.
    /// </summary>
    private void DrawEditInScene(SceneEditable editable, string title)
    {
        SceneEditing editing = _editor.Scene.Editing;
        bool on = editing.IsEditing(editable.Component);
        Named(editable.Button, "Drag the dots of its shape in the Scene view; Ctrl and a click deletes one, a click on a line adds one.");

        ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetColorU32(on ? ImGuiCol.ButtonActive : ImGuiCol.Button));
        bool pressed = IconButton($"edit-in-scene-{editable.Component.Value}", Icons.Polygon, new Vector2(EditInSceneWidth, ImGui.GetFrameHeight()));
        ImGui.PopStyleColor();
        Tooltips.ForItem(on ? $"Stop editing {title} (Esc in the Scene view)" : $"Edit {title} in the Scene view");

        if (pressed)
        {
            editing.Toggle(editable, title, _editor.Hierarchy.PickedIds);
        }
    }

    /// <summary>How wide the button that starts editing a component in the Scene view is.</summary>
    private const float EditInSceneWidth = 30f;

    /// <summary>One of an editor's rows, as its kind is drawn; a layer's own rows through this too.</summary>
    private void DrawRow(InspectorRow row)
    {
        switch (row)
        {
            case LayerRow layer:
                DrawLayer(layer);
                break;

            case TerrainBrushRow brush:
                DrawTerrainBrush(brush);
                break;

            case TerrainHeightsRow heights:
                DrawTerrainHeights(heights);
                break;

            case TerrainLayersRow layers:
                DrawTerrainLayers(layers);
                break;

            case PartColorRow color:
                DrawColor(color.Color, color.Label);
                break;

            case PartVectorRow vector:
                DrawPartVector(vector);
                break;

            case ColorSidesRow colors:
                DrawColorSides(colors);
                break;

            case WordsRow words:
                s_rowRule = RuleAt(words.Choice.ComponentId, words.Choice.Path);
                s_rowChanged = ChangedAt(words.Choice.ComponentId, words.Choice.Path);
                DrawWordsRow(words);
                (s_rowRule, s_rowChanged) = (null, null);
                break;

            case GradientsRow gradients:
                DrawGradients(gradients);
                break;

            case ParticleNumberRow number:
                DrawParticleNumber(number);
                break;

            case ParticleColorRow color:
                DrawParticleColor(color);
                break;

            case ParticleBurstsRow bursts:
                DrawParticleBursts(bursts);
                break;

            case LinePointsRow points:
                DrawLinePoints(points);
                break;

            case SplineKnotsRow knots:
                DrawSplineKnots(knots);
                break;

            case PartNumberRow part:
                DrawPartNumber(part);
                break;

            case PartChoiceRow part:
                DrawPartChoice(part);
                break;

            case PairRow pair:
                DrawPair(pair);
                break;

            case SidesRow sides:
                DrawSides(sides);
                break;

            case IconsRow icons:
                s_rowRule = RuleAt(icons.Choice.ComponentId, icons.Choice.Path);
                s_rowChanged = ChangedAt(icons.Choice.ComponentId, icons.Choice.Path);
                DrawIcons(icons);
                (s_rowRule, s_rowChanged) = (null, null);
                break;

            case PickedRow picked:
                s_rowChanged = ChangedAt(picked.Component, PickedRow.Field);
                DrawPicked(picked);
                s_rowChanged = null;
                break;

            case FieldRow numbers:
                if (numbers.Field.IsSortingLayer)
                {
                    DrawSortingLayerChoice(numbers.Field, numbers.Label);
                }
                else if (numbers.Field.IsLayerMask)
                {
                    DrawLayerMaskChoice(numbers.Field, numbers.Label);
                }
                else if (numbers.Field.Choices.Count > 0)
                {
                    DrawEnumChoice(numbers.Field, numbers.Label);
                }
                else if (numbers.Field.Asset != FieldAsset.None)
                {
                    DrawReferenceSlot(numbers.Field, numbers.Label);
                }
                else
                {
                    s_rowRule = numbers.Component is { } component ? RuleAt(component, numbers.Field.Name) : null;
                    s_rowChanged = numbers.Component is { } changing ? ChangedAt(changing, numbers.Field.Name) : null;
                    DrawField(numbers.Field, numbers.Label);
                    (s_rowRule, s_rowChanged) = (null, null);
                }

                break;

            case AnglesRow angles:
                s_rowChanged = ChangedAt(angles.Component, angles.Code);
                DrawAngles(angles);
                s_rowChanged = null;
                break;

            case TurnRow turn:
                s_rowChanged = ChangedAt(turn.Component, turn.Code);
                DrawTurn(turn);
                s_rowChanged = null;
                break;

            case ProjectionRow projection:
                DrawProjection(projection);
                break;

            case FieldsRow fields:
                if (fields.Heading is { } heading)
                {
                    Dim(heading);
                    Placed(_inspectorPlaces, $"heading:{heading}");
                }

                DrawFields(fields.Component, fields);
                break;

            case AssetSlotRow slot:
                DrawAssetSlotRow(slot);
                break;

            case MarkerSwitchRow marker:
                bool on = marker.On;
                if (Switch(marker.Label, ref on, MarkerTip(marker.Marker), marker.Code, marker.Mixed))
                {
                    marker.Set(on);
                }

                Placed(_inspectorPlaces, $"switch:{marker.Marker}");
                break;

            case LocalizedTextRow localized:
                DrawLocalizedText(localized);
                break;

            case ChoiceRow choice:
                s_rowRule = RuleAt(choice.Choice.ComponentId, choice.Choice.Path);
                s_rowChanged = ChangedAt(choice.Choice.ComponentId, choice.Choice.Path);
                DrawChoice(choice.Choice, raw: false, choice.Label, choice.NameOf);
                (s_rowRule, s_rowChanged) = (null, null);
                break;

            case TicksRow ticks:
                DrawTicks(ticks);
                break;

            case SpriteImageRow image:
                DrawSpriteImage(image);
                break;

            case SpriteMaterialRow material:
                DrawSpriteMaterial(material);
                break;

            case ParticleMaterialRow material:
                DrawParticleMaterial(material);
                break;

            case ParticleMeshRow mesh:
                DrawParticleMesh(mesh);
                break;

            case ParticleColliderRow collider:
                DrawParticleCollider(collider);
                break;

            case PartTicksRow ticks:
                DrawPartTicks(ticks);
                break;

            case SubEmittersRow subs:
                DrawSubEmitters(subs);
                break;

            case ParticleAxesRow axes:
                bool apart = axes.On;
                if (Switch(axes.Label, ref apart, null, axes.Code, axes.Mixed))
                {
                    axes.SetOn(apart);
                }

                Placed(_inspectorPlaces, $"axes:{axes.Code}");
                break;

            case ShownWhileRow shown:
                if (shown.Shown)
                {
                    Vector2 from = ImGui.GetCursorScreenPos();
                    float across = ImGui.GetContentRegionAvail().X;
                    DrawRow(shown.Inner);
                    _inspectorPlaces[$"shown:{shown.Code}"] = (from, new Vector2(from.X + across, ImGui.GetCursorScreenPos().Y));
                }

                break;

            case StyleSheetsRow sheets:
                DrawStyleSheetsRow(sheets);
                break;

            case SpriteSizeRow size:
                DrawSpriteSize(size);
                break;

            case PivotRow pivot:
                DrawPivot(pivot);
                break;

            default:
                break;
        }
    }

    /// <summary>
    /// A row whose field holds something other than numbers, drawn as what it holds says, labeled
    /// <paramref name="label"/>: a bus, an input action, a sorting layer, a fixed text, which layers meet which, a mask
    /// of the layers, a C# enum, or a slot of an asset or an entity.
    /// </summary>
    /// <returns>Whether it was such a row; false for numbers, which <see cref="DrawField(FieldViewModel, string, bool)"/> draws.</returns>
    private bool DrawSpecialRow(FieldViewModel field, string label)
    {
        // A field naming a bus is a list of the mix's buses, where Debug shows its number.
        if (field.IsBus)
        {
            DrawBusChoice(field);
            return true;
        }

        // One naming an input action a list of the game's actions.
        if (field.IsAction)
        {
            DrawActionChoice(field);
            return true;
        }

        // And one naming a sorting layer a list of the game's layers.
        if (field.IsSortingLayer)
        {
            DrawSortingLayerChoice(field, label);
            return true;
        }

        // A fixed text a box to type in.
        if (field.IsText)
        {
            DrawTextField(field, label);
            return true;
        }

        // And which layers meet which a triangle of ticks by their names.
        if (field.IsLayerMatrix)
        {
            DrawLayerMatrix(field, label);
            return true;
        }

        // And one that is a mask of the layers a list of their names to tick.
        if (field.IsLayerMask)
        {
            DrawLayerMaskChoice(field, label);
            return true;
        }

        // And one holding a C# enum a list of its values.
        if (field.Choices.Count > 0)
        {
            DrawEnumChoice(field, label);
            return true;
        }

        // A field naming a prefab or a sound clip is a slot, where Debug shows its two numbers.
        if (field.Asset != FieldAsset.None)
        {
            DrawReferenceSlot(field);
            return true;
        }

        // And one naming a string of the game's a slot it is picked in.
        if (field.NamesString)
        {
            DrawStringSlot(field);
            return true;
        }

        // And one naming an entity a slot for one, where Debug shows its number.
        if (field.NamesEntity)
        {
            DrawEntitySlot(field);
            return true;
        }

        return false;
    }

    /// <summary>A component's fields and enums, as the generic editor shows them.</summary>
    private void DrawFields(ComponentViewModel component, FieldsRow? part = null)
    {
        if (component.Missing)
        {
            MissingNote(component.Note);
        }
        else if (!component.HasFields && component.Note.Length > 0 && component.Size > 0)
        {
            Dim(component.Note);
        }

        PluginNote(component.Said);

        ImGui.PushID(unchecked((int)component.Id.Value));

        // What is kept for a component nothing declares is shown and not edited; its model
        // refuses the edit anyway.
        ImGui.BeginDisabled(component.Missing);

        foreach (FieldViewModel field in component.Fields)
        {
            // What a [HideInInspector] left out, and what Bevy works out for itself - a camera's
            // matrices - is nobody's to set; Debug still shows both. And what an editor's row of
            // part of them leaves to another.
            if (field.Hidden || field.Computed || part?.Shows(field.Name) == false)
            {
                continue;
            }

            // A fixed list is one list, its size and the items it holds under it, which it draws.
            if (component.ListNamed(field.Name) is { } list)
            {
                DrawFieldList(list);
                continue;
            }

            if (component.ListHolding(field) is not null || DrawSpecialRow(field, Words.Of(field.Name)))
            {
                continue;
            }

            s_rowRule = RuleAt(component.Id, field.Name);
            s_rowChanged = ChangedAt(component.Id, field.Name);
            DrawField(field);
            (s_rowRule, s_rowChanged) = (null, null);
        }

        foreach (ChoiceViewModel choice in component.Choices)
        {
            // An enum a Rust field's #[reflect(@HideInInspector)] left out, as a number's, and one
            // Bevy works out for itself.
            if (!choice.Hidden && !choice.Computed && part?.Shows(choice.Path) != false)
            {
                s_rowRule = RuleAt(component.Id, choice.Path);
                s_rowChanged = ChangedAt(component.Id, choice.Path);
                DrawChoice(choice, raw: false);
                (s_rowRule, s_rowChanged) = (null, null);
            }
        }

        ImGui.EndDisabled();
        ImGui.PopID();
    }

    /// <summary>What marks a component an instance added, before its header's name.</summary>
    private const string AddedMark = "+";

    /// <summary>Spaces as wide as <paramref name="text"/> and a space after it, which it is drawn over.</summary>
    private static string Room(string text)
    {
        float wanted = ImGui.CalcTextSize(text + " ").X;
        float space = MathF.Max(ImGui.CalcTextSize(" ").X, 1f);
        return new string(' ', (int)MathF.Ceiling(wanted / space));
    }

    /// <summary>What marks a component an instance took off, before its header's name.</summary>
    private const string RemovedMark = "−";

    /// <summary>
    /// A section the entity's instance took off of what its prefab gives it: its header where it was,
    /// dimmed, its name struck through after a teal minus, and nothing under it. Its right-click menu
    /// has Revert, which puts it back with the prefab's values, and Apply to each prefab it can go to,
    /// which takes it off the prefab too.
    /// </summary>
    private void DrawRemoved(InspectorViewModel inspector, RemovedSection removed)
    {
        ImGui.PushID($"removed:{removed.Header}");
        Vector2 headed = ImGui.GetCursorScreenPos();

        // Closed whatever is clicked, its arrow dimmed, and its words drawn here rather than by the
        // library: where a framed header's text goes, after its arrow and three paddings.
        ImGui.SetNextItemOpen(false, ImGuiCond.Always);
        ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled));
        ImGui.CollapsingHeader("###removed");
        ImGui.PopStyleColor();
        Placed(_inspectorPlaces, $"removed:{removed.Header}");
        Tooltips.ForItem($"Taken off this instance: its prefab, {s_revertTo}, gives it {removed.Header}");

        // The minus in the prefab's teal, then the name, dimmed and struck through.
        ImGuiStylePtr style = ImGui.GetStyle();
        Vector2 text = headed + new Vector2(ImGui.GetFontSize() + (style.FramePadding.X * 3f), style.FramePadding.Y);
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        draw.AddText(text, ImGui.ColorConvertFloat4ToU32(PrefabColor), RemovedMark);
        _inspectorPlaces[$"removed-mark:{removed.Header}"] = (text, text + ImGui.CalcTextSize(RemovedMark));
        var words = new Vector2(text.X + ImGui.CalcTextSize(RemovedMark + " ").X, text.Y);
        uint dim = ImGui.GetColorU32(ImGuiCol.TextDisabled);
        draw.AddText(words, dim, removed.Header);
        float middle = MathF.Round(words.Y + (ImGui.GetFontSize() * 0.55f));
        draw.AddLine(new Vector2(words.X, middle), new Vector2(words.X + ImGui.CalcTextSize(removed.Header).X, middle), dim, 1f);

        if (ImGui.BeginPopupContextItem("##removed-menu"))
        {
            if (InspectedInstance() is { } instance)
            {
                string name = _editor.Hierarchy.RowOf(inspector.Entity)?.Label ?? string.Empty;
                var item = new PrefabOverride(OverrideKind.RemovedComponent, inspector.Entity, name, removed.Names[0], With: removed.Names.Count > 1 ? [.. removed.Names.Skip(1)] : null);
                string title = $"{name}'s {removed.Header}";
                if (Menus.Item($"Revert: Put Back {removed.Header}", Icons.ArrowCounterClockwise))
                {
                    _editor.Prefabs.RevertOverride(instance, item, title);
                }

                Placed(_inspectorPlaces, "removed:revert");
                if (s_applyTargets.Count == 0)
                {
                    Menus.Item($"Apply to {s_revertTo}", Icons.Plus, enabled: false);
                    Tooltips.ForItem(NoApply);
                }

                foreach (PrefabTarget target in s_applyTargets)
                {
                    if (Menus.Item($"Apply to {target.Name}", Icons.Plus))
                    {
                        _editor.Prefabs.ApplyOverride(instance, item, target, title);
                    }

                    Placed(_inspectorPlaces, $"removed:apply:{target.Name}");
                }
            }

            ImGui.EndPopup();
        }

        ImGui.PopID();
    }

    /// <summary>
    /// What a right-click on a section's header offers: Edit Script for a component a script
    /// declares; for a component the entity's instance added, Revert, which takes it off, and Apply to
    /// each prefab it can go to, which puts it on the prefab; what plugins add; and last, Reset, which
    /// sets it back to how a new one starts, and Remove Component, or why not. A line goes between
    /// groups only where both are there.
    /// </summary>
    /// <remarks>
    /// When something else on the entity depends on it, the item is there and grayed, with what
    /// depends on it under it, rather than missing - a person looking for it should find out why
    /// they cannot, not whether it exists.
    /// </remarks>
    private void SectionMenu(InspectorViewModel inspector, InspectorSection section)
    {
        if (!ImGui.BeginPopupContextItem("##section-menu"))
        {
            return;
        }

        bool above = false;
        if (inspector.ScriptedOf(section) is { } scripted)
        {
            if (Buttons.MenuItem("Edit Script", string.Empty, false, true))
            {
                _editor.Project.EditScript(scripted);
            }

            Placed(_inspectorPlaces, "section:edit-script");
            above = true;
        }

        // What the instance added: taken off, or put on the prefab.
        if (section.Components.FirstOrDefault(component => inspector.AddsToPrefab(component.Name)) is { } added
            && InspectedInstance() is { } instance)
        {
            string name = _editor.Hierarchy.RowOf(inspector.Entity)?.Label ?? string.Empty;
            var item = new PrefabOverride(OverrideKind.AddedComponent, inspector.Entity, name, added.Name);
            string title = $"{name}'s {section.Header}";
            if (above)
            {
                ImGui.Separator();
            }

            above = true;
            if (Menus.Item($"Revert: Remove {section.Header}", Icons.ArrowCounterClockwise))
            {
                _editor.Prefabs.RevertOverride(instance, item, title);
            }

            Placed(_inspectorPlaces, "section:revert");
            if (s_applyTargets.Count == 0)
            {
                Menus.Item($"Apply to {s_revertTo}", Icons.Plus, enabled: false);
                Tooltips.ForItem(NoApply);
            }

            foreach (PrefabTarget target in s_applyTargets)
            {
                if (Menus.Item($"Apply to {target.Name}", Icons.Plus))
                {
                    _editor.Prefabs.ApplyOverride(instance, item, target, title);
                }

                Placed(_inspectorPlaces, $"section:apply:{target.Name}");
            }
        }

        if (PluginComponentItems(inspector, section, above) || above)
        {
            ImGui.Separator();
        }

        if (Buttons.MenuItem("Reset", string.Empty, false, inspector.CanReset(section)))
        {
            inspector.Reset(section);
        }

        Placed(_inspectorPlaces, "section:reset");

        Removal removal = inspector.RemovalOf(section);
        if (Buttons.MenuItem("Remove Component", string.Empty, false, removal.Allowed))
        {
            inspector.Remove(section);
        }

        Placed(_inspectorPlaces, "section:remove");
        if (!removal.Allowed)
        {
            Dim(removal.Reason);
        }

        ImGui.EndPopup();
    }

    /// <summary>
    /// What the line at the bottom says about what only some of the entities picked carry, which is
    /// not shown, so that a section missing is not a mystery. Named as their sections' headers are.
    /// </summary>
    internal static string Partial(IReadOnlyList<string> names) =>
        names.Count == 1
            ? $"{names[0]} is on only some of them, so it is not shown."
            : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]} are on only some of them, so they are not shown.";

    /// <summary>What the line at the bottom of the normal view says about what it cannot show.</summary>
    private static string Unshown(IReadOnlyList<string> names) =>
        (names.Count == 1
            ? $"1 component is not shown here yet: {names[0]}."
            : $"{names.Count} components are not shown here yet: {string.Join(", ", names)}.")
        + " The engine cannot describe what they hold; Debug lists everything the entity carries.";

    /// <summary>
    /// What a section says above the fields of a component no code declares any more: a warning's
    /// icon and color, as a warning in the log has, and what became of what it holds.
    /// </summary>
    /// <remarks>
    /// Above the fields rather than instead of them: what is kept is what comes back, so it is
    /// shown, grayed, below the note.
    /// </remarks>
    private static void MissingNote(string note)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
        ImGui.PushTextWrapPos(0f);
        ImGui.TextUnformatted(Icons.Warning + " " + note);
        ImGui.PopTextWrapPos();
        ImGui.PopStyleColor();
    }

    /// <summary>What a plugin has a component's section say above its fields (<see cref="Schedule.NoteInEditor{T}"/>), dimmed and wrapped; nothing for nothing.</summary>
    private static void PluginNote(string note)
    {
        if (note.Length == 0)
        {
            return;
        }

        ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled));
        ImGui.PushTextWrapPos(0f);
        foreach (string line in note.Split('\n'))
        {
            ImGui.TextUnformatted(Icons.Info + " " + line);
        }

        ImGui.PopTextWrapPos();
        ImGui.PopStyleColor();
    }
}
