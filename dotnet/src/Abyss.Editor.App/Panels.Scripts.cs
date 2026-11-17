using System.Globalization;
using System.Numerics;
using Abyss.Core.Scenes;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;
using ImGuiNET;

namespace Abyss.Editor.App;

/// <summary>
/// A script's or a shader's file in the Inspector, shown as text.
/// </summary>
internal sealed partial class Panels
{
    /// <summary>
    /// A script: the assembly it is built into, its text, which is not edited here, and Open; and
    /// the components it declares.
    /// </summary>
    /// <remarks>
    /// The assembly and the components are read-only boxes with their names beside them, as every
    /// other row of the inspector is, so each can be selected and copied.
    /// </remarks>
    private void DrawScript(ScriptViewModel script)
    {
        // Whether the file changed, a few times a second rather than every frame: nothing else hears
        // of a script edited where it is (see ScriptViewModel.Refresh).
        double now = ImGui.GetTime();
        if (now - _scriptLooked >= ScriptLookEvery)
        {
            _scriptLooked = now;
            script.Refresh();
        }

        if (!ImGui.CollapsingHeader($"{script.Kind} — {script.ShownName}###{script.Name}", ImGuiTreeNodeFlags.DefaultOpen))
        {
            return;
        }

        ImGui.PushID("script");

        if (script.Assembly.Length > 0)
        {
            Shown("Assembly", script.Assembly);
        }

        for (int at = 0; at < script.Components.Count; at++)
        {
            ScriptComponentViewModel component = script.Components[at];

            ImGui.PushID(at);
            Shown("Component", component.Name);
            if (!component.Built)
            {
                Said(component.NotBuilt);
            }

            ImGui.PopID();
        }

        if (script.NoComponents.Length > 0)
        {
            Said(script.NoComponents);
        }

        if (Buttons.Text("Open"))
        {
            script.Open.Execute(null);
        }

        (Vector2, Vector2) open = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

        if (script.Note.Length > 0)
        {
            Said(script.Note);
            _scriptDrawn = new ScriptDrawing(open, (ImGui.GetItemRectMin(), ImGui.GetItemRectMax()), -1, -1, 0f, 0f);
        }
        else
        {
            DrawScriptText(script, open);
        }

        ImGui.PopID();
    }

    /// <summary>
    /// A shader picked in the Project panel: what its variants compiled to, a row each, and its text
    /// under them; see <see cref="ShaderViewModel"/>.
    /// </summary>
    /// <remarks>
    /// What every variant shares is folded into one line, and each row holds only its own switches,
    /// which are what make it another program, with its size at the end.
    /// </remarks>
    private void DrawShader(ShaderViewModel shader)
    {
        // The text as a script's is read again, a few times a second; the variants every frame,
        // which is a comparison when they did not change.
        double now = ImGui.GetTime();
        if (now - _scriptLooked >= ScriptLookEvery)
        {
            _scriptLooked = now;
            shader.Text.Refresh();
        }

        shader.Refresh();
        ImGui.PushID("shader");

        ImGui.PushStyleColor(ImGuiCol.Text, ShaderColor);
        ImGui.TextUnformatted(Icons.FileCode);
        ImGui.PopStyleColor();
        ImGui.SameLine();
        ImGui.TextUnformatted(shader.ShownName);
        ImGui.SameLine();
        Said(shader.Kind);

        if (ImGui.CollapsingHeader("Compiled", ImGuiTreeNodeFlags.DefaultOpen))
        {
            Shown("Variants", shader.Counts);
            _inspectorPlaces["shader-variants"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

            if (shader.Sizes.Length > 0)
            {
                Shown("SPIR-V", shader.Sizes);
            }

            if (shader.Compiling)
            {
                Vector2 at = ImGui.GetCursorScreenPos();
                float size = ImGui.GetTextLineHeight();
                Turning(ImGui.GetWindowDrawList(), at + new Vector2(size / 2f, size / 2f), size * 0.38f);
                ImGui.Dummy(new Vector2(size, size));
                ImGui.SameLine();
                Said(shader.CompilingNote, WarningColor);
            }

            if (shader.Problem.Length > 0)
            {
                ImGui.PushTextWrapPos();
                Said(shader.Problem, ErrorColor);
                ImGui.PopTextWrapPos();
                _inspectorPlaces["shader-problem"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }

            if (shader.Shared.Count > 0 && Buttons.TreeNode($"Shared by all · {shader.Shared.Count} switches###shared"))
            {
                Chips(shader.Shared);
                ImGui.TreePop();
            }

            if (shader.Rows.Count > 0
                && ImGui.BeginTable("##variants", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX))
            {
                ImGui.TableSetupColumn("number", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("00").X);
                ImGui.TableSetupColumn("switches", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn("size", ImGuiTableColumnFlags.WidthFixed, ImGui.CalcTextSize("000.0 KB").X);

                foreach (VariantRow row in shader.Rows)
                {
                    ImGui.TableNextRow();
                    ImGui.TableSetColumnIndex(0);
                    Said(row.Number.ToString(CultureInfo.InvariantCulture));

                    ImGui.TableSetColumnIndex(1);
                    if (row.Switches.Count == 0)
                    {
                        Said("only those shared by all");
                    }
                    else
                    {
                        Chips(row.Switches);
                    }

                    ImGui.TableSetColumnIndex(2);
                    if (!row.Pending)
                    {
                        float width = ImGui.CalcTextSize(row.Size).X;
                        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - width);
                        Said(row.Size);
                    }
                    else if (shader.Compiling)
                    {
                        Vector2 at = ImGui.GetCursorScreenPos();
                        float size = ImGui.GetTextLineHeight();
                        Turning(ImGui.GetWindowDrawList(), at + new Vector2(size / 2f, size / 2f), size * 0.38f);
                        ImGui.Dummy(new Vector2(size, size));
                        ImGui.SameLine();
                        Said("new", WarningColor);
                    }
                    else
                    {
                        Said("not compiled");
                    }
                }

                ImGui.EndTable();
                _inspectorPlaces["shader-rows"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }

            if (shader.NoVariants.Length > 0)
            {
                ImGui.PushTextWrapPos();
                Said(shader.NoVariants);
                ImGui.PopTextWrapPos();
            }

            ImGui.BeginDisabled(!shader.Clear.CanExecute(null));
            if (Buttons.Text("Clear"))
            {
                shader.Clear.Execute(null);
            }

            ImGui.EndDisabled();
            _inspectorPlaces["shader-clear"] = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            Tooltips.ForItem("Forgets these variants and deletes their SPIR-V; each is collected again as it is drawn");
        }

        if (ImGui.CollapsingHeader("Text", ImGuiTreeNodeFlags.DefaultOpen))
        {
            if (Buttons.Text("Open"))
            {
                shader.Text.Open.Execute(null);
            }

            (Vector2, Vector2) open = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

            if (shader.Text.Note.Length > 0)
            {
                Said(shader.Text.Note);
                _scriptDrawn = new ScriptDrawing(open, (ImGui.GetItemRectMin(), ImGui.GetItemRectMax()), -1, -1, 0f, 0f);
            }
            else
            {
                DrawScriptText(shader.Text, open);
            }
        }

        ImGui.PopID();
    }

    /// <summary>
    /// Words in small boxes of the frame's color, as many to a line as fit and the rest on the next:
    /// a shader's switches.
    /// </summary>
    private static void Chips(IReadOnlyList<string> words)
    {
        ImDrawListPtr draw = ImGui.GetWindowDrawList();
        Vector2 start = ImGui.GetCursorScreenPos();
        float right = start.X + MathF.Max(ImGui.GetContentRegionAvail().X, 1f);
        Vector2 pad = new(5f, 1f);
        const float Gap = 4f;
        float line = ImGui.GetTextLineHeight() + (pad.Y * 2f);
        uint fill = ImGui.GetColorU32(ImGuiCol.FrameBg);
        uint ink = ImGui.GetColorU32(ImGuiCol.Text);
        Vector2 at = start;

        foreach (string word in words)
        {
            Vector2 size = ImGui.CalcTextSize(word) + (pad * 2f);
            if (at.X > start.X && at.X + size.X > right)
            {
                at = new Vector2(start.X, at.Y + line + Gap);
            }

            draw.AddRectFilled(at, at + size, fill, 3f);
            draw.AddText(at + pad, ink, word);
            at.X += size.X + Gap;
        }

        ImGui.Dummy(new Vector2(right - start.X, at.Y + line - start.Y));
    }

    /// <summary>A value that is read and not edited, in a box as an edited one is, after its name.</summary>
    private static void Shown(string label, string value)
    {
        string text = value;
        ImGui.SetNextItemWidth(Named(label, null));
        ImGui.InputText($"##{label}", ref text, (uint)Math.Max(value.Length + 1, 64), ImGuiInputTextFlags.ReadOnly);
    }

    /// <summary>
    /// A script's text, down the rest of the panel: its lines numbered in a column that stays where
    /// it is while a line longer than the panel is scrolled sideways, rather than wrapped. Only the
    /// lines in view are drawn.
    /// </summary>
    private unsafe void DrawScriptText(ScriptViewModel script, (Vector2, Vector2) open)
    {
        IReadOnlyList<string> lines = script.Lines;
        float line = ImGui.GetTextLineHeightWithSpacing();
        float below = script.More > 0 ? line : 0f;
        float height = MathF.Max(ImGui.GetContentRegionAvail().Y - below, 6f * line);

        // The widest line is how far the text scrolls, measured once for each reading of it.
        if (!ReferenceEquals(lines, _measuredLines))
        {
            _measuredLines = lines;
            _widestLine = 0f;
            foreach (string each in lines)
            {
                _widestLine = MathF.Max(_widestLine, ImGui.CalcTextSize(each).X);
            }
        }

        float numbers = ImGui.CalcTextSize(lines.Count.ToString(CultureInfo.InvariantCulture)).X;
        int first = -1;
        int last = -1;

        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(6f, 0f));
        if (ImGui.BeginTable("##text", 2, ImGuiTableFlags.ScrollX | ImGuiTableFlags.ScrollY | ImGuiTableFlags.BordersOuter, new Vector2(0f, height)))
        {
            ImGui.TableSetupScrollFreeze(1, 0);
            ImGui.TableSetupColumn("line", ImGuiTableColumnFlags.WidthFixed, numbers);
            ImGui.TableSetupColumn("text", ImGuiTableColumnFlags.WidthFixed, MathF.Max(_widestLine, 1f));

            ImGuiListClipperPtr clipper = new(ImGuiNative.ImGuiListClipper_ImGuiListClipper());
            clipper.Begin(lines.Count);

            while (clipper.Step())
            {
                for (int row = clipper.DisplayStart; row < clipper.DisplayEnd; row++)
                {
                    ImGui.TableNextRow();
                    ImGui.TableSetColumnIndex(0);

                    // Numbers to the right of their column, as a code editor has them.
                    string number = (row + 1).ToString(CultureInfo.InvariantCulture);
                    ImGui.SetCursorPosX(ImGui.GetCursorPosX() + numbers - ImGui.CalcTextSize(number).X);
                    Said(number);

                    ImGui.TableSetColumnIndex(1);
                    ImGui.TextUnformatted(lines[row]);

                    first = first < 0 ? row : Math.Min(first, row);
                    last = Math.Max(last, row);
                }
            }

            clipper.End();
            clipper.Destroy();

            // Asked of the table's own scrolling window, which is the one current until it ends.
            float reach = ImGui.GetScrollMaxX();
            ImGui.EndTable();

            _scriptDrawn = new ScriptDrawing(open, (ImGui.GetItemRectMin(), ImGui.GetItemRectMax()), first, last, numbers + _widestLine, reach);
        }

        ImGui.PopStyleVar();

        if (script.More > 0)
        {
            Said($"and {script.More:N0} more lines");
        }
    }

    /// <summary>
    /// Whether the Edit menu's Cut, Copy, Paste, Rename, Duplicate and Delete are the Project panel's:
    /// a file or a folder is picked in it, or nothing is picked in either panel and it had the
    /// keyboard after the hierarchy last did.
    /// </summary>
    /// <remarks>
    /// They are for the panel with the keyboard, but the menu has it while it is open, so which of
    /// the two had it last is kept; and a pick in one lets go of the other's, so what is picked says
    /// which, whichever panel it was picked from.
    /// </remarks>
    private bool FilesEdited(HierarchyViewModel tree, ProjectViewModel project) =>
        project.Picked is not null || (tree.PickedIds.Count == 0 && _filesLast);
}
