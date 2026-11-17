using System.Globalization;
using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>
/// A UI document's file in the Inspector, and the Style Sheets panel: the sheets, their rules and
/// their variables.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>An animation clip picked in the Project panel, in the Inspector: how many frames, how long, how many samples a second, and whether it loops.</summary>
    /// <summary>
    /// A UI document picked in the Project panel, in the Inspector: the class the build makes of it,
    /// renamed where its name is; its elements as that class names them; the handlers its game's
    /// half can implement; and that half's script, opened, or made where there is none.
    /// </summary>
    private void DrawUiDocumentFile(UiDocumentFileViewModel file)
    {
        if (file.Problem is { } problem)
        {
            ImGui.PushTextWrapPos(0f);
            ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
            ImGui.TextUnformatted($"It cannot be read: {problem}");
            ImGui.PopStyleColor();
            ImGui.PopTextWrapPos();
            return;
        }

        // Nothing here changes while the document is open on its own: its saving writes over the file.
        if (file.WhyNotChanged is { } open)
        {
            ImGui.PushTextWrapPos(0f);
            Said($"{Icons.AppWindow} {open}", UiDocumentColor);
            ImGui.PopTextWrapPos();
            ImGui.Spacing();
        }

        ImGui.BeginDisabled(file.WhyNotChanged is not null);

        // Its class, given as Enter is pressed or the box let go of.
        string key = file.AssetPath;
        float width = Named("Class", "The class the build makes of the document, which its script declares the other half of: renamed here, it is renamed there too");
        ImGui.SetNextItemWidth(width);
        string name = _uiClassDraft is { } drafted && drafted.Key == key ? drafted.Text : file.Class;
        if (ImGui.InputText("##ui-class", ref name, NameLimit))
        {
            _uiClassDraft = (key, name);
        }

        _inspectorPlaces["ui-class"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (ImGui.IsItemDeactivatedAfterEdit() && _uiClassDraft is { } typed && typed.Key == key)
        {
            _uiClassRefused = file.Rename(typed.Text) is { } why ? (key, why) : null;
            _uiClassDraft = null;
        }
        else if (!ImGui.IsItemActive() && _uiClassDraft is { } left && left.Key == key)
        {
            _uiClassDraft = null;
        }

        ImGui.PushTextWrapPos(0f);
        if (_uiClassRefused is { } refused && refused.Key == key)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, WarningColor);
            ImGui.TextUnformatted(refused.Why);
            ImGui.PopStyleColor();
        }

        Named("Elements", "Each named element, as the class names it: Title.Text, Play.Focus()", text: true);
        ImGui.TextUnformatted(file.Members.Count == 0 ? "None named" : string.Join(", ", file.Members));
        _inspectorPlaces["ui-members"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        DrawUiDocumentStyles(file);
        DrawUiDocumentNavigation(file);
        ImGui.EndDisabled();

        ImGui.Spacing();
        Dim("What its script can implement, each heard where it is:");
        foreach (string handler in file.Handlers)
        {
            ImGui.TextUnformatted($"partial void {handler}");
        }

        ImGui.Spacing();
        ImGui.BeginDisabled(file.WhyNoScript is not null);
        string label = file.Script is null ? $"{Icons.FileCSharp} Create Script" : $"{Icons.FileCSharp} Open Script";
        if (Buttons.Text(label))
        {
            Later(() => file.OpenScript());
        }

        ImGui.EndDisabled();
        _inspectorPlaces["ui-script"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem(file.WhyNoScript);
        Dim(file.Script is { } script
            ? $"Its other half is in {script}. The build writes this half from the document, and the two meet by the class's name."
            : $"No script declares partial class {file.Class} yet: Create Script makes one in the scripts folder, the handlers above listed in it to implement.");
        ImGui.PopTextWrapPos();
    }

    /// <summary>
    /// A UI document's stylesheets, in order, each with a grip to drag it by and an × to take it
    /// away, a slot to add one, and each element's classes, a box each, given as the box is let go
    /// of; see <see cref="UiDocumentFileViewModel"/>.
    /// </summary>
    private void DrawUiDocumentStyles(UiDocumentFileViewModel file)
    {
        ImGui.Spacing();
        Named("Style Sheets", "The stylesheets it is styled by, above the project's theme: a later one's rule is above an earlier one's", text: true);
        ImGui.NewLine();
        DrawSheetList(file.Sheets, file.SheetChoices(), (from, to) => file.MoveSheet(from, to), gone => file.RemoveSheet(gone), added => file.AddSheet(added));
        DrawUiDocumentClasses(file);
    }

    /// <summary>
    /// A top element's stylesheets as its inspector lists them while its document is open on its own:
    /// the list a document's own inspector shows, each change one on the element.
    /// </summary>
    private void DrawStyleSheetsRow(StyleSheetsRow row)
    {
        Named(row.Label, "The stylesheets the document is styled by, above the project's theme: a later one's rule is above an earlier one's", text: true);
        ImGui.NewLine();
        if (row.Mixed)
        {
            Said(Mixed);
            return;
        }

        ProjectViewModel project = _editor.Project;
        DrawSheetList(
            row.Sheets,
            project.StyleSheets,
            row.Move,
            row.Remove,
            added => row.Add(added, project.IdentityOf(added) is { Known: true } id ? id.ToString() : null));
    }

    /// <summary>
    /// The selectors the element last picked on the canvas offers, in a list over the panel just
    /// under a sheet's Add box while it is typed in, so nothing under it moves: each a row, what of
    /// the element it names after it. A click on one adds a rule of it and picks it; the click lets
    /// go of the box as it is pressed, so it is found by where each row was drawn.
    /// </summary>
    private void DrawSuggestions(StyleSheetViewModel sheet, bool typing, bool left, (Vector2 Min, Vector2 Max) under)
    {
        if (left && ImGui.IsMouseClicked(ImGuiMouseButton.Left) && _suggestingFor == sheet)
        {
            Vector2 mouse = ImGui.GetMousePos();
            int hit = _offeredPlaces.FindIndex(place => mouse.X >= place.Min.X && mouse.X < place.Max.X && mouse.Y >= place.Min.Y && mouse.Y < place.Max.Y);
            if (hit >= 0 && hit < _offered.Count)
            {
                string selector = _offered[hit].Selector;
                Later(() => sheet.AddSuggested(selector));
            }
        }

        if (!typing || _styledElement is not { } element || Overlay is not { } overlay)
        {
            if (_suggestingFor == sheet)
            {
                _suggestingFor = null;
                _offered = [];
                _offeredPlaces.Clear();
            }

            return;
        }

        if (_styleNamed.Element != element)
        {
            string label = _editor.Hierarchy.Entities.FirstOrDefault(row => row.Id == element)?.Label ?? "it";
            _styleNamed = (element, overlay.CanvasNamed(element), label);
        }

        _suggestingFor = sheet;
        _offered = sheet.Suggestions(_styleNamed.Named, _styleNamed.Label);
        _offeredPlaces.Clear();
        if (_offered.Count == 0)
        {
            return;
        }

        // Over everything, as a tooltip is, so the panel it is over does not come in front of it.
        const ImGuiWindowFlags floating = ImGuiWindowFlags.Tooltip | ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoMove
            | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.AlwaysAutoResize
            | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoDocking;
        ImGui.SetNextWindowPos(new Vector2(under.Min.X, under.Max.Y + 1f));
        ImGui.SetNextWindowSizeConstraints(new Vector2(under.Max.X - under.Min.X, 0f), new Vector2(float.MaxValue, float.MaxValue));
        if (ImGui.Begin("##selector-suggestions", floating))
        {
            for (int at = 0; at < _offered.Count; at++)
            {
                SelectorSuggestion each = _offered[at];
                ImGui.PushID(at);
                Buttons.Selectable($"{each.Selector}  ##suggested");
                (Vector2 Min, Vector2 Max) place = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                _offeredPlaces.Add(place);
                _stylePlaces[$"suggest:{each.Selector}"] = place;
                ImGui.SameLine();
                Dim(each.Why);
                ImGui.PopID();
            }
        }

        ImGui.End();
    }

    /// <summary>Where each box and row of the Style Sheets panel and a rule's Inspector was drawn, by what it is, for a test to find.</summary>
    private readonly Dictionary<string, (Vector2 Min, Vector2 Max)> _stylePlaces = [];

    /// <summary>Where each box and row of the Style Sheets panel and a rule's Inspector was last drawn.</summary>
    internal IReadOnlyDictionary<string, (Vector2 Min, Vector2 Max)> StylePlaces => _stylePlaces;

    /// <summary>The elements the canvas outlined last frame as what the rule picked applies to, for a test to find.</summary>
    internal IReadOnlyCollection<ulong> CanvasMatched => _canvasMatched;

    private readonly HashSet<ulong> _canvasMatched = [];

    /// <summary>How many frames apart the panel asks what applies on the canvas.</summary>
    private const int MatchEvery = 10;

    /// <summary>Frames until the panel asks what applies on the canvas again.</summary>
    private int _matchWait;

    /// <summary>The element last picked alone in the document open on its own, whose selectors the Add box offers; null for none.</summary>
    private ulong? _styledElement;

    /// <summary>The sheet whose Add box offers selectors now; null for none.</summary>
    private StyleSheetViewModel? _suggestingFor;

    /// <summary>What the element the Add box offers selectors of is named by, asked once for each element.</summary>
    private (ulong? Element, UiNamed? Named, string Label) _styleNamed = (null, null, string.Empty);

    /// <summary>The selectors the Add box offered on the last frame, and where each was drawn.</summary>
    private IReadOnlyList<SelectorSuggestion> _offered = [];

    /// <summary>See <see cref="_offered"/>.</summary>
    private readonly List<(Vector2 Min, Vector2 Max)> _offeredPlaces = [];


    /// <summary>The rule to bring into sight in the Style Sheets panel as it is drawn next; null for none.</summary>
    private (StyleSheetViewModel Sheet, int Rule)? _revealRule;

    /// <summary>What a rule dragged in the Style Sheets panel is carried as; the rule itself is <see cref="_draggingRule"/>.</summary>
    private const string RulePayload = "STYLE_RULE";

    /// <summary>The units a length is picked in, as CSS writes them.</summary>
    private static readonly string[] LengthUnits = ["px", "%", "em", "rem", "vw", "vh", "vmin", "vmax", "auto"];

    /// <summary>A rule being dragged in the Style Sheets panel, by its sheet and its place, while the drag goes on.</summary>
    private (StyleSheetViewModel Sheet, int Rule)? _draggingRule;

    /// <summary>A rule being renamed in the Style Sheets panel: what is typed, and whether its box has had the keyboard.</summary>
    private (StyleSheetViewModel Sheet, int Rule, string Text, bool Typed)? _renamingRule;

    /// <summary>A rule's number being dragged in the Inspector, by its property, held until it is let go.</summary>
    private (string Css, float Value)? _styleNumber;

    /// <summary>A rule's value being typed in the Inspector, by its property, written as the box is left.</summary>
    private (string Css, string Text)? _styleText;

    /// <summary>
    /// The Style Sheets panel: the sheets in reach — a UI document's open on its own, and the theme;
    /// or a stylesheet picked in the Project panel — each with a box adding a rule and its rules, picked
    /// for the Inspector, renamed, duplicated, dragged into order and deleted. See
    /// <see cref="StyleSheetsViewModel"/>. A panel the layout file never heard of joins the
    /// hierarchy's dock.
    /// </summary>
    private unsafe void DrawStyleSheets()
    {
        StyleSheetsViewModel panel = _editor.StyleSheets;

        // What applies on the canvas, asked a few times a second: the rule picked is outlined there
        // whether or not the panel is open.
        if (_editor.Stage is not { IsUi: true } || Overlay is not { } overlay)
        {
            _styledElement = null;
            _matchWait = 0;
            if (panel.Matches is not null)
            {
                panel.TakeMatches(null);
            }
        }
        else
        {
            if (_editor.Hierarchy.PickedIds is [ulong one])
            {
                _styledElement = one;
            }

            if (--_matchWait <= 0)
            {
                _matchWait = MatchEvery;
                panel.TakeMatches(overlay.CanvasMatched());
            }
        }

        if (!IsOpen(StyleSheetsPanel))
        {
            return;
        }

        if (_docks.GetValueOrDefault(Hierarchy) is var dock and not 0)
        {
            ImGui.SetNextWindowDockID(dock, ImGuiCond.FirstUseEver);
        }

        if (!BeginPanel(StyleSheetsPanel))
        {
            ImGui.End();
            return;
        }

        panel.Refresh();
        if (ImGui.GetDragDropPayload().NativePtr == null)
        {
            _draggingRule = null;
        }

        if (panel.Sheets.Count == 0)
        {
            ImGui.PushTextWrapPos(0f);
            Said(_editor.Stage is not { IsUi: true }
                ? "Pick a style sheet in the Project panel, or open a UI document, to edit its rules here."
                : "This document names no style sheet, and the project has no theme.");
            ImGui.PopTextWrapPos();
            ImGui.End();
            return;
        }

        foreach (StyleSheetViewModel sheet in panel.Sheets)
        {
            DrawStyleSheet(panel, sheet);
        }

        ImGui.End();
    }

    /// <summary>One sheet in the Style Sheets panel: its name, its Add New Selector box, and its rules.</summary>
    private unsafe void DrawStyleSheet(StyleSheetsViewModel panel, StyleSheetViewModel sheet)
    {
        ImGui.PushID(sheet.Path);
        bool open = ImGui.CollapsingHeader($"{Icons.FileCss}  {Path.GetFileNameWithoutExtension(sheet.Name)}###sheet", ImGuiTreeNodeFlags.DefaultOpen);
        Tooltips.ForItem(sheet.Path);
        if (!open)
        {
            ImGui.PopID();
            return;
        }

        if (!sheet.Found)
        {
            Said("Its file is not there", WarningColor);
            ImGui.PopID();
            return;
        }

        float button = ImGui.GetFrameHeight();
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - button - ImGui.GetStyle().ItemSpacing.X);
        string adding = sheet.Adding;
        bool entered = ImGui.InputTextWithHint("##add", "Add new selector...", ref adding, NameLimit, ImGuiInputTextFlags.EnterReturnsTrue);
        if (adding != sheet.Adding)
        {
            sheet.Adding = adding;
        }

        _stylePlaces[$"add:{sheet.Path}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        bool typing = ImGui.IsItemActive();
        bool left = ImGui.IsItemDeactivated();
        (Vector2 Min, Vector2 Max) box = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine();
        bool clicked = Buttons.Text($"{Icons.Plus}##add", new Vector2(button, button));
        Tooltips.ForItem("Adds a rule of this selector at the sheet's end");
        if ((entered || clicked) && sheet.AddProblem is null && sheet.Adding.Trim().Length > 0)
        {
            Later(() => sheet.Add());
        }

        DrawSuggestions(sheet, typing, left, box);
        if (sheet.AddProblem is { } why)
        {
            Said(why, WarningColor);
        }

        if (sheet.Problem is { } refused)
        {
            Said(refused, WarningColor);
        }

        for (int at = 0; at < sheet.Rules.Count; at++)
        {
            DrawSheetRule(panel, sheet, at);
        }

        // Dropped below the last rule: a rule at the top goes to the end.
        ImGui.Dummy(new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetFrameHeight() * 0.5f));
        if (_draggingRule is { } dragged && dragged.Sheet == sheet && dragged.Rule < sheet.Rules.Count
            && sheet.Rules[dragged.Rule].Depth == 0 && ImGui.BeginDragDropTarget())
        {
            if (ImGui.AcceptDragDropPayload(RulePayload).NativePtr != null)
            {
                int from = dragged.Rule;
                Later(() => sheet.Move(from, null));
            }

            ImGui.EndDragDropTarget();
        }

        ImGui.PopID();
    }

    /// <summary>
    /// One rule in the Style Sheets panel: a step in for each group and rule it is in, picked by a
    /// click, renamed by a double click, dragged before another beside it, and its menu.
    /// </summary>
    private unsafe void DrawSheetRule(StyleSheetsViewModel panel, StyleSheetViewModel sheet, int at)
    {
        SheetRule rule = sheet.Rules[at];
        ImGui.PushID(at);
        float indent = ImGui.GetStyle().IndentSpacing * rule.Depth;
        if (indent > 0f)
        {
            ImGui.Indent(indent);
        }

        if (_renamingRule is { } renaming && renaming.Sheet == sheet && renaming.Rule == at)
        {
            DrawRuleRename(sheet, at, renaming);
        }
        else
        {
            bool picked = panel.Picked is { } shown && shown.Sheet == sheet && shown.Rule == at;
            bool muted = rule.Kind != SheetRuleKind.Rule || !rule.Valid;
            if (muted)
            {
                ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
            }

            string label = rule.Kind == SheetRuleKind.Group ? $"{Icons.Folder}  {rule.Selector}" : rule.Selector;
            if (Buttons.Selectable($"{label}##rule", picked) && rule.Kind == SheetRuleKind.Rule)
            {
                Later(() => panel.Pick(sheet, at));
            }

            if (muted)
            {
                ImGui.PopStyleColor();
            }

            (Vector2 rowMin, Vector2 rowMax) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            _stylePlaces[$"rule:{sheet.Path}:{at}"] = (rowMin, rowMax);
            if (_revealRule is { } reveal && reveal.Sheet == sheet && reveal.Rule == at)
            {
                ImGui.SetScrollHereY(0.5f);
                _revealRule = null;
            }

            bool counted = false;
            if (panel.MatchCount(sheet, at) is { } count)
            {
                string said = count.ToString(CultureInfo.InvariantCulture);
                Vector2 size = ImGui.CalcTextSize(said);
                Vector2 place = new(rowMax.X - size.X - ImGui.GetStyle().FramePadding.X, rowMin.Y + ((rowMax.Y - rowMin.Y - size.Y) / 2f));
                ImGui.GetWindowDrawList().AddText(place, ImGui.GetColorU32(ImGuiCol.TextDisabled), said);
                _stylePlaces[$"count:{sheet.Path}:{at}"] = (place, place + size);
                if (ImGui.IsMouseHoveringRect(place, place + size) && ImGui.IsWindowHovered())
                {
                    counted = true;
                    Tooltips.Show(count == 1
                        ? "Applies to one element on the canvas now, with the states held there"
                        : $"Applies to {said} elements on the canvas now, with the states held there; a rule that sets nothing applies to none");
                }
            }

            // The count's own tooltip over its number; the row's over the rest of it.
            if (!counted && !rule.Valid)
            {
                Tooltips.ForItem("flair reads no rule of this selector: it is skipped as the sheet is read");
            }
            else if (!counted && rule.Kind == SheetRuleKind.Other)
            {
                Tooltips.ForItem("Edited in the sheet's text: Open in Code Editor");
            }

            if (rule.Kind == SheetRuleKind.Rule && ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
            {
                _renamingRule = (sheet, at, rule.Selector, false);
            }

            if (ImGui.BeginDragDropSource())
            {
                _draggingRule = (sheet, at);
                ImGui.SetDragDropPayload(RulePayload, IntPtr.Zero, 0);
                ImGui.TextUnformatted(rule.Selector);
                ImGui.EndDragDropSource();
            }

            // Dropped on a rule beside it, in the same group or rule: before it.
            if (_draggingRule is { } dragged && dragged.Sheet == sheet && dragged.Rule != at && dragged.Rule < sheet.Rules.Count
                && sheet.Parent(dragged.Rule) == sheet.Parent(at) && ImGui.BeginDragDropTarget())
            {
                if (ImGui.AcceptDragDropPayload(RulePayload).NativePtr != null)
                {
                    int from = dragged.Rule;
                    Later(() => sheet.Move(from, at));
                }

                ImGui.EndDragDropTarget();
            }

            if (ImGui.BeginPopupContextItem("##menu"))
            {
                if (rule.Kind == SheetRuleKind.Rule && Menus.Item("Rename", Icons.PencilSimple))
                {
                    _renamingRule = (sheet, at, rule.Selector, false);
                }

                if (Menus.Item("Duplicate", Icons.Copy))
                {
                    Later(() => sheet.Duplicate(at));
                }

                if (Menus.Item("Delete", Icons.Trash))
                {
                    Later(() => sheet.Delete(at));
                }

                ImGui.Separator();
                if (Menus.Item("Open in Code Editor", Icons.FileCode))
                {
                    panel.Open(sheet, rule.Line);
                }

                ImGui.EndPopup();
            }
        }

        if (indent > 0f)
        {
            ImGui.Unindent(indent);
        }

        ImGui.PopID();
    }

    /// <summary>A rule's selector being typed anew: written as Enter is pressed or the box is left, Escape keeping it.</summary>
    private void DrawRuleRename(StyleSheetViewModel sheet, int at, (StyleSheetViewModel Sheet, int Rule, string Text, bool Typed) renaming)
    {
        ImGui.SetNextItemWidth(-1f);
        if (!renaming.Typed)
        {
            ImGui.SetKeyboardFocusHere();
        }

        string text = renaming.Text;
        bool entered = ImGui.InputText("##rename", ref text, NameLimit, ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll);
        bool active = ImGui.IsItemActive();
        _renamingRule = (sheet, at, text, renaming.Typed || active);
        string? problem = StyleSheetText.SelectorProblem(text, sheet.Rules[at].Depth > 0);
        if (problem is not null)
        {
            Said(problem, WarningColor);
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Escape))
        {
            _renamingRule = null;
            return;
        }

        if (entered || (renaming.Typed && !active))
        {
            _renamingRule = null;
            if (problem is null)
            {
                Later(() => sheet.Rename(at, text));
            }
        }
    }

    /// <summary>
    /// A stylesheet's rule in the Inspector: its selector, its sheet and line with Open, and every
    /// property a rule can set in its group, what the rule sets marked violet and in full color, the
    /// rest faint at what each starts as; each changed written into the sheet, each set one's menu
    /// unsetting it. See <see cref="StyleRuleViewModel"/>.
    /// </summary>
    private void DrawStyleRule(StyleRuleViewModel rule)
    {
        float edge = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
        ImGui.TextUnformatted(rule.Selector);
        Said($"{rule.Sheet.Name}, line {rule.Line}");
        float open = ImGui.CalcTextSize("Open").X + (ImGui.GetStyle().FramePadding.X * 2f);
        ImGui.SameLine(edge - open);
        if (Buttons.Text("Open"))
        {
            rule.Open();
        }

        Tooltips.ForItem("Opens the sheet in your code editor, at this rule where it can");
        ImGui.Separator();

        if (rule.Sheet.Problem is { } refused)
        {
            Said(refused, WarningColor);
        }

        if (!rule.Editable)
        {
            Said("Edited in the sheet's text.");
            return;
        }

        DrawStyleVariables(rule);
        foreach (StyleGroup group in rule.Groups)
        {
            int set = group.Rows.Count(row => row.IsSet);
            string header = set > 0 ? $"{group.Name}  ({set})" : group.Name;
            if (!ImGui.CollapsingHeader($"{header}###style-{group.Name}", set > 0 ? ImGuiTreeNodeFlags.DefaultOpen : ImGuiTreeNodeFlags.None))
            {
                continue;
            }

            foreach (StyleRow row in group.Rows)
            {
                DrawStyleRow(rule, row);
            }
        }
    }

    /// <summary>One property of a rule in the Inspector: a violet bar before its name where the rule sets it.</summary>
    private void DrawStyleRow(StyleRuleViewModel rule, StyleRow row)
    {
        string css = row.Property.Css;
        ImGui.PushID(css);
        Vector2 at = ImGui.GetCursorScreenPos();
        float right = at.X + ImGui.GetContentRegionAvail().X;
        if (row.IsSet)
        {
            ImGui.GetWindowDrawList().AddRectFilled(
                at + new Vector2(-6f, 3f),
                at + new Vector2(-3f, ImGui.GetFrameHeight() - 3f),
                ImGui.ColorConvertFloat4ToU32(RuleColor));
        }

        string tip = row.FromShorthand ? $"{css}, set by {row.Value!.From}: {row.Value.Text}" : css;
        if (!row.IsSet)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
        }

        if (row.Color is { } color)
        {
            DrawColor(color);
        }
        else if (row.Variable is { } used)
        {
            DrawVariableUsed(row, used, Named(row.Label, tip, code: css));
        }
        else
        {
            float width = Named(row.Label, tip, code: css);
            ImGui.SetNextItemWidth(width);
            DrawStyleValue(rule, row);
        }

        if (!row.IsSet)
        {
            ImGui.PopStyleColor();
        }

        // Its menu opened by a right-click anywhere on it, its name or its value; a color's copy
        // menu, opened as the button goes down, is replaced as it comes up.
        Vector2 end = new(right, ImGui.GetItemRectMax().Y);
        _stylePlaces[$"row:{css}"] = (at, end);
        if (ImGui.IsMouseReleased(ImGuiMouseButton.Right) && ImGui.IsMouseHoveringRect(at, end)
            && ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByPopup))
        {
            _styleUsable = rule.UsableFor(css);
            ImGui.OpenPopup("##style-row");
        }

        if (ImGui.BeginPopup("##style-row"))
        {
            bool offering = Buttons.BeginMenu("Use Variable", _styleUsable.Count > 0);
            _stylePlaces["use-variable"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            if (offering)
            {
                foreach (StyleVariable each in _styleUsable)
                {
                    string name = each.Name;
                    if (Menus.Item($"{name}  {each.Value}", null, selected: row.Variable == name))
                    {
                        Later(() => rule.UseVariable(css, name));
                    }

                    _stylePlaces[$"use:{name}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                }

                ImGui.EndMenu();
            }

            if (row.Variable is not null)
            {
                if (Menus.Item("Remove Variable", Icons.LinkBreak))
                {
                    Later(() => rule.RemoveVariableFrom(css));
                }

                _stylePlaces["remove-variable"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                Tooltips.ForItem("Writes the variable's value in its place, so it looks as it does");
            }

            if (row.IsSet)
            {
                if (Menus.Item("Unset", Icons.X))
                {
                    Later(() => rule.Unset(css));
                }

                _stylePlaces["unset"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }

            ImGui.EndPopup();
        }

        if (rule.Problems.TryGetValue(css, out string? problem))
        {
            Said(problem, WarningColor);
        }

        ImGui.PopID();
    }

    /// <summary>
    /// A value set to a variable, in a row <paramref name="width"/> wide: the variable's color where it
    /// is one, its name in lime, and its value faint after it, or that no sheet in reach says it.
    /// </summary>
    private void DrawVariableUsed(StyleRow row, string used, float width)
    {
        Vector2 min = ImGui.GetCursorScreenPos();
        float height = ImGui.GetFrameHeight();
        ImGui.InvisibleButton("##variable", new Vector2(MathF.Max(1f, width), height));
        _stylePlaces[$"variable-used:{row.Property.Css}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        float x = min.X + ImGui.GetStyle().FramePadding.X;
        float text = min.Y + ((height - ImGui.GetTextLineHeight()) / 2f);
        if (row.VariableColor is { } color)
        {
            float side = ImGui.GetTextLineHeight();
            var linear = new LinearColor(ColorSpace.ToLinear(color.X), ColorSpace.ToLinear(color.Y), ColorSpace.ToLinear(color.Z), color.W);
            Swatch(draw, new Vector2(x, text), new Vector2(x + side, text + side), linear, true, false, false);
            x += side + ImGui.GetStyle().ItemInnerSpacing.X;
        }

        string named = $"var({used})";
        draw.AddText(new Vector2(x, text), ImGui.ColorConvertFloat4ToU32(VariableColor), named);
        x += ImGui.CalcTextSize(named).X + ImGui.GetStyle().ItemInnerSpacing.X;
        draw.AddText(
            new Vector2(x, text),
            ImGui.GetColorU32(row.VariableValue is null ? ImGuiCol.Text : ImGuiCol.TextDisabled),
            row.VariableValue is { } said ? said : "said by no sheet in reach");
        Tooltips.ForItem(row.VariableValue is { } value
            ? $"{used} is {value}; its menu uses another, or writes its value in its place"
            : $"No sheet in reach says {used}: flair leaves the property as it would be unset");
    }

    /// <summary>
    /// A rule's variables in its Inspector, before its properties: its own, then those of the :root
    /// rules of the sheets in reach, each edited as a value is, a color picked; then a row adding one
    /// to the rule, by its name and its value.
    /// </summary>
    private void DrawStyleVariables(StyleRuleViewModel rule)
    {
        if (!ReferenceEquals(_variableFor, rule))
        {
            _variableFor = rule;
            _variableName = string.Empty;
            _variableValue = string.Empty;
            _variableProblem = null;
        }

        string header = rule.Variables.Count > 0 ? $"Variables  ({rule.Variables.Count})" : "Variables";
        bool open = ImGui.CollapsingHeader($"{header}###style-variables", ImGuiTreeNodeFlags.DefaultOpen);
        _stylePlaces["variables"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem("What a value can be set to by its name: the rule's own, then those of the :root rules, which every element of a document can use");
        if (!open)
        {
            return;
        }

        foreach (StyleVariable variable in rule.Variables)
        {
            DrawStyleVariable(rule, variable);
        }

        float width = ImGui.GetContentRegionAvail().X;
        float button = ImGui.GetFrameHeight();
        float gap = ImGui.GetStyle().ItemSpacing.X;
        float name = MathF.Max(1f, (width - button - (gap * 2f)) * 0.4f);
        ImGui.SetNextItemWidth(name);
        ImGui.InputTextWithHint("##variable-name", "--name", ref _variableName, NameLimit);
        _stylePlaces["variable-name"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine();
        ImGui.SetNextItemWidth(MathF.Max(1f, width - name - button - (gap * 2f)));
        bool entered = ImGui.InputTextWithHint("##variable-value", "value", ref _variableValue, 1024, ImGuiInputTextFlags.EnterReturnsTrue);
        _stylePlaces["variable-value"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ImGui.SameLine();
        bool clicked = Buttons.Text($"{Icons.Plus}##variable-add", new Vector2(button, button));
        _stylePlaces["variable-add"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        Tooltips.ForItem("Adds a variable of this name and value to the rule");
        if ((entered || clicked) && _variableName.Trim().Length > 0)
        {
            (string named, string valued) = (_variableName, _variableValue);
            Later(() =>
            {
                _variableProblem = rule.AddVariable(named, valued);
                if (_variableProblem is null)
                {
                    _variableName = string.Empty;
                    _variableValue = string.Empty;
                }
            });
        }

        if (_variableProblem is { } why)
        {
            Said(why, WarningColor);
        }

        ImGui.Spacing();
    }

    /// <summary>
    /// One variable in a rule's Inspector: a lime bar before one the rule says itself; a color picked
    /// where it is one, its text typed otherwise, written into the rule that says it; Remove in its
    /// menu, opened by a right-click anywhere on it.
    /// </summary>
    private void DrawStyleVariable(StyleRuleViewModel rule, StyleVariable variable)
    {
        bool own = variable.Sheet == rule.Sheet && variable.Rule == rule.Rule;
        ImGui.PushID($"{variable.Sheet.Path}:{variable.Rule}:{variable.Name}");
        Vector2 at = ImGui.GetCursorScreenPos();
        float right = at.X + ImGui.GetContentRegionAvail().X;
        if (own)
        {
            ImGui.GetWindowDrawList().AddRectFilled(
                at + new Vector2(-6f, 3f),
                at + new Vector2(-3f, ImGui.GetFrameHeight() - 3f),
                ImGui.ColorConvertFloat4ToU32(VariableColor));
        }

        string tip = own
            ? $"{variable.Name}, said by {variable.Selector}"
            : $"{variable.Name}, said by {variable.Selector} in {variable.Sheet.Name}: every element of a document can use it";
        if (variable.Color is { } color)
        {
            DrawColor(color);
        }
        else
        {
            float width = Named(variable.Name, tip, code: variable.Name);
            ImGui.SetNextItemWidth(width);
            string key = $"var:{variable.Sheet.Path}:{variable.Rule}:{variable.Name}";
            string text = _styleText is { } typed && typed.Css == key ? typed.Text : variable.Value;
            if (ImGui.InputText("##value", ref text, 1024))
            {
                _styleText = (key, text);
            }

            if (ImGui.IsItemDeactivatedAfterEdit() && _styleText is { } done && done.Css == key)
            {
                _styleText = null;
                Later(() => rule.SetVariable(variable, done.Text));
            }
        }

        Vector2 end = new(right, ImGui.GetItemRectMax().Y);
        _stylePlaces[$"var:{variable.Name}"] = (at, end);
        if (ImGui.IsMouseReleased(ImGuiMouseButton.Right) && ImGui.IsMouseHoveringRect(at, end)
            && ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByPopup))
        {
            ImGui.OpenPopup("##style-variable");
        }

        if (ImGui.BeginPopup("##style-variable"))
        {
            if (Menus.Item("Remove", Icons.X))
            {
                Later(() => rule.RemoveVariable(variable));
            }

            _stylePlaces["remove"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            ImGui.EndPopup();
        }

        if (rule.Problems.TryGetValue(variable.Name, out string? problem))
        {
            Said(problem, WarningColor);
        }

        ImGui.PopID();
    }

    /// <summary>The color a variable is marked and named in: the lime of a UI document's icon.</summary>
    private static readonly Vector4 VariableColor = new(0.78f, 0.87f, 0.39f, 1f);

    /// <summary>The variables a row's menu offers, worked out as it opens.</summary>
    private IReadOnlyList<StyleVariable> _styleUsable = [];

    /// <summary>The rule whose Inspector the Add Variable row is typed in, its name and its value, and why the last was refused.</summary>
    private StyleRuleViewModel? _variableFor;

    /// <summary>See <see cref="_variableFor"/>.</summary>
    private string _variableName = string.Empty;

    /// <summary>See <see cref="_variableFor"/>.</summary>
    private string _variableValue = string.Empty;

    /// <summary>See <see cref="_variableFor"/>.</summary>
    private string? _variableProblem;

    /// <summary>
    /// A rule's value, as what it is: a keyword picked from its words; a length dragged in its unit,
    /// the unit picked; a number dragged; anything else — and a value written as a variable or a
    /// calculation — typed. A drag is written as it is let go, a box as it is left.
    /// </summary>
    private void DrawStyleValue(StyleRuleViewModel rule, StyleRow row)
    {
        string css = row.Property.Css;
        StyleValue? value = row.Value;
        switch (row.Property.Kind)
        {
            case StylePropertyKind.Keyword when value is null || value.Keyword is not null:
            {
                string now = value?.Keyword ?? row.Property.Initial;
                if (ImGui.BeginCombo("##keyword", now))
                {
                    foreach (string word in row.Property.Keywords)
                    {
                        if (Buttons.Selectable(word, word == now) && word != now)
                        {
                            Later(() => rule.Set(css, word));
                        }
                    }

                    ImGui.EndCombo();
                }

                break;
            }

            case StylePropertyKind.Length when value is null || value.Unit is not null:
            {
                (float number, string unit) = value is { Unit: { } written } ? (value.Number ?? 0f, written) : LengthOf(row.Property.Initial);
                float width = ImGui.CalcItemWidth();
                float units = ImGui.GetFontSize() * 3.8f;
                ImGui.SetNextItemWidth(MathF.Max(1f, width - units - ImGui.GetStyle().ItemSpacing.X));
                ImGui.BeginDisabled(unit == "auto");
                float dragged = _styleNumber is { } held && held.Css == css ? held.Value : number;
                if (ImGui.DragFloat("##number", ref dragged, 0.5f, 0f, 0f, "%g"))
                {
                    _styleNumber = (css, dragged);
                }

                if (ImGui.IsItemDeactivatedAfterEdit() && _styleNumber is { } let && let.Css == css)
                {
                    _styleNumber = null;
                    Later(() => rule.Set(css, CssNumber(let.Value, unit)));
                }

                ImGui.EndDisabled();
                ImGui.SameLine();
                ImGui.SetNextItemWidth(units);
                if (ImGui.BeginCombo("##unit", unit))
                {
                    foreach (string choice in LengthUnits)
                    {
                        if (Buttons.Selectable(choice, choice == unit) && choice != unit)
                        {
                            Later(() => rule.Set(css, choice == "auto" ? "auto" : CssNumber(number, choice)));
                        }
                    }

                    ImGui.EndCombo();
                }

                break;
            }

            case StylePropertyKind.Number when value is null || value.Number is not null:
            {
                float number = value?.Number ?? (float.TryParse(row.Property.Initial, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float initial) ? initial : 0f);
                float dragged = _styleNumber is { } held && held.Css == css ? held.Value : number;
                if (ImGui.DragFloat("##number", ref dragged, 0.05f, 0f, 0f, "%g"))
                {
                    _styleNumber = (css, dragged);
                }

                if (ImGui.IsItemDeactivatedAfterEdit() && _styleNumber is { } let && let.Css == css)
                {
                    _styleNumber = null;
                    Later(() => rule.Set(css, CssNumber(let.Value, string.Empty)));
                }

                break;
            }

            default:
            {
                string text = _styleText is { } typed && typed.Css == css ? typed.Text : row.Shown;
                if (ImGui.InputText("##text", ref text, 1024))
                {
                    _styleText = (css, text);
                }

                if (ImGui.IsItemDeactivatedAfterEdit() && _styleText is { } done && done.Css == css)
                {
                    _styleText = null;
                    Later(() => rule.Set(css, done.Text));
                }

                break;
            }
        }
    }

    /// <summary>A length CSS writes — <c>auto</c>, <c>12px</c>, <c>50%</c> — as its number and its unit; zero pixels for what it does not read.</summary>
    private static (float Number, string Unit) LengthOf(string written)
    {
        string text = written.Trim();
        if (text == "auto")
        {
            return (0f, "auto");
        }

        foreach (string unit in LengthUnits.Where(unit => unit != "auto").OrderByDescending(unit => unit.Length))
        {
            if (text.EndsWith(unit, StringComparison.Ordinal)
                && float.TryParse(text[..^unit.Length], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float number))
            {
                return (number, unit);
            }
        }

        return (0f, "px");
    }

    /// <summary>A number as CSS writes it, with <paramref name="unit"/> after it: <c>12px</c>, <c>0.5</c>.</summary>
    private static string CssNumber(float number, string unit) =>
        number.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + unit;

    /// <summary>
    /// A list of stylesheets: each a row with a grip it is dragged into order by and a cross taking
    /// it away, then a slot adding one from <paramref name="choices"/> or dropped from the Project
    /// panel. What each does is done after the panel is drawn.
    /// </summary>
    private void DrawSheetList(IReadOnlyList<string> sheets, IReadOnlyList<string> choices, Action<int, int> move, Action<int> remove, Action<string> add)
    {
        for (int at = 0; at < sheets.Count; at++)
        {
            ImGui.PushID(at);
            float right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - ImGui.GetFrameHeight();
            Buttons.IconSelectable("grip", Icons.DotsSixVertical, false, ImGuiSelectableFlags.None, new Vector2(ImGui.GetFrameHeight(), ImGui.GetFrameHeight()));
            if (ImGui.IsItemActive() && !ImGui.IsItemHovered())
            {
                float moved = ImGui.GetMouseDragDelta(ImGuiMouseButton.Left).Y;
                int to = at + (moved < 0f ? -1 : 1);
                if (to >= 0 && to < sheets.Count)
                {
                    int from = at;
                    Later(() => move(from, to));
                    ImGui.ResetMouseDragDelta(ImGuiMouseButton.Left);
                }
            }

            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.PushStyleColor(ImGuiCol.Text, StyleSheetColor);
            ImGui.TextUnformatted(Icons.FileCss);
            ImGui.PopStyleColor();
            ImGui.SameLine();
            ImGui.TextUnformatted(Path.GetFileNameWithoutExtension(sheets[at]));
            Tooltips.ForItem(sheets[at]);
            ImGui.SameLine(right);
            if (Buttons.Text($"{Icons.X}##remove", new Vector2(ImGui.GetFrameHeight(), ImGui.GetFrameHeight())))
            {
                int gone = at;
                Later(() => remove(gone));
            }

            Tooltips.ForItem("Styled by it no more");
            _inspectorPlaces[$"ui-sheet:{sheets[at]}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            ImGui.PopID();
        }

        IReadOnlyList<string> offered = [.. choices.Where(sheet => !sheets.Contains(sheet))];
        string? dragged = _dragging is [AssetEntryViewModel { IsStyleSheet: true, AssetPath: { } path }] ? path : null;
        if (AssetSlot("ui-add-sheet", ImGui.GetContentRegionAvail().X, Icons.FileCss, null, "Add a style sheet", dragged, offered, empty: null) is { Length: > 0 } added)
        {
            Later(() => add(added));
        }

        _inspectorPlaces["ui-add-sheet"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
    }

    /// <summary>Each element's classes, a box each, indented by how deep it is: a document's own inspector's.</summary>
    private void DrawUiDocumentClasses(UiDocumentFileViewModel file)
    {
        ImGui.Spacing();
        Named("Classes", "Each element's classes, apart by spaces: what a stylesheet's .class selects it by", text: true);
        ImGui.NewLine();
        IReadOnlyList<UiElementClasses> elements = file.Elements;
        float indent = ImGui.GetStyle().IndentSpacing * 0.6f;
        float names = MathF.Min(ImGui.GetContentRegionAvail().X * 0.45f, ImGui.GetFontSize() * 11f);
        for (int at = 0; at < elements.Count; at++)
        {
            UiElementClasses element = elements[at];
            ImGui.PushID(at);
            ImGui.AlignTextToFramePadding();
            float left = ImGui.GetCursorPosX();
            ImGui.SetCursorPosX(left + (indent * element.Depth));
            ImGui.TextUnformatted(element.Name.Length > 0 ? element.Name : "(no name)");
            ImGui.SameLine(left + names);
            ImGui.SetNextItemWidth(-1f);
            string key = $"{file.AssetPath}#{at}";
            string classes = _uiClassesDraft is { } drafted && drafted.Key == key ? drafted.Text : element.Classes;
            if (ImGui.InputTextWithHint("##classes", "none", ref classes, NameLimit))
            {
                _uiClassesDraft = (key, classes);
            }

            if (ImGui.IsItemDeactivatedAfterEdit() && _uiClassesDraft is { } typed && typed.Key == key)
            {
                int index = at;
                string given = typed.Text;
                Later(() => file.SetClasses(index, given));
                _uiClassesDraft = null;
            }
            else if (!ImGui.IsItemActive() && _uiClassesDraft is { } left2 && left2.Key == key)
            {
                _uiClassesDraft = null;
            }

            _inspectorPlaces[$"ui-classes:{element.Name}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            ImGui.PopID();
        }
    }

    /// <summary>A class box being typed in, by its document and element, and what it holds; null while none is.</summary>
    private (string Key, string Text)? _uiClassesDraft;

    /// <summary>What a direction left to the guess from where elements are drawn is called in its list.</summary>
    private const string Automatic = "Automatic";

    /// <summary>
    /// How focus moves between a UI document's elements that can have it: a row each, opened to tick
    /// it to have focus first — one a document — and to pick where Up, Down, Left and Right go from
    /// it, another element by its name or Automatic for the guess from where they are drawn; what a
    /// row has set is said beside it while it is shut. See <see cref="UiDocumentFileViewModel"/>.
    /// </summary>
    private void DrawUiDocumentNavigation(UiDocumentFileViewModel file)
    {
        ImGui.Spacing();
        Named("Navigation", "How keys and a gamepad move focus between the elements that can have it: the one that has it first, and where a direction goes where the guess from where they are drawn is wrong", text: true);
        ImGui.NewLine();
        IReadOnlyList<UiElementNavigation> elements = file.Navigation;
        if (elements.Count == 0)
        {
            Dim("None of its elements can have focus: a button, a toggle, a slider and a text field can.");
            return;
        }

        string[] names = [.. elements.Select(element => element.Name).Where(name => name.Length > 0).Distinct(StringComparer.Ordinal)];
        foreach (UiElementNavigation element in elements)
        {
            ImGui.PushID(element.Index);
            string shown = element.Name.Length > 0 ? element.Name : "(no name)";
            bool open = Buttons.TreeNode($"{shown}##navigation", ImGuiTreeNodeFlags.SpanAvailWidth);
            _inspectorPlaces[$"ui-navigation:{element.Name}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            if (!open)
            {
                IEnumerable<string> set = Enum.GetValues<UiDirection>()
                    .Where(direction => element.Toward(direction).Length > 0)
                    .Select(direction => $"{direction} to {element.Toward(direction)}");
                string said = string.Join(", ", element.First ? set.Prepend("first") : set);
                if (said.Length > 0)
                {
                    ImGui.SameLine();
                    Said(said);
                }

                ImGui.PopID();
                continue;
            }

            bool first = element.First;
            Named("Focus First", "Has focus as its document is shown, where the document gives focus, so a gamepad presses it at once: one element a document");
            if (ImGui.Checkbox("##first", ref first))
            {
                int index = element.Index;
                bool ticked = first;
                Later(() => file.SetFocusFirst(index, ticked));
            }

            _inspectorPlaces[$"ui-first:{element.Name}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            foreach (UiDirection direction in Enum.GetValues<UiDirection>())
            {
                string goes = element.Toward(direction);
                ImGui.SetNextItemWidth(Named(direction.ToString(), $"Where {direction} goes from it: another element, by its name, or {Automatic}, the one in that direction where they are drawn"));
                bool picking = ImGui.BeginCombo($"##{direction}", goes.Length > 0 ? goes : Automatic);
                _inspectorPlaces[$"ui-{direction}:{element.Name}"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                if (picking)
                {
                    int index = element.Index;
                    UiDirection toward = direction;
                    if (Buttons.Selectable(Automatic, goes.Length == 0))
                    {
                        Later(() => file.SetDirection(index, toward, string.Empty));
                    }

                    foreach (string name in names.Where(name => name != element.Name))
                    {
                        if (Buttons.Selectable(name, name == goes))
                        {
                            string picked = name;
                            Later(() => file.SetDirection(index, toward, picked));
                        }
                    }

                    ImGui.EndCombo();
                }
            }

            ImGui.TreePop();
            ImGui.PopID();
        }
    }
}
