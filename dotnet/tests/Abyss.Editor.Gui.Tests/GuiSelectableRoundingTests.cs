using System.Numerics;
using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui.Tests;

/// <summary>A selectable's highlight with a frame's corners, where the library's own is square.</summary>
public sealed partial class GuiIconTests
{
    /// <summary>
    /// <see cref="Buttons.Selectable"/> picked draws its highlight with a frame's corners: no vertex of
    /// a fill in the highlight's color draws the corner of its rectangle solid, where the library's
    /// own, square, does (<see cref="SolidAt"/>).
    /// </summary>
    [Fact]
    public void ASelectablesHighlightHasAFramesCorners()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        Assert.True(ImGui.GetStyle().FrameRounding > 0f, "the editor's frames are rounded");

        (bool Filled, bool Corner) CornerDrawn(bool rounded)
        {
            gui.BeginFrame(1f / 60f, 1280f, 720f, default);
            ImGui.SetNextWindowPos(new Vector2(100f, 100f));
            ImGui.SetNextWindowSize(new Vector2(400f, 200f));
            ImGui.Begin("Rows", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoSavedSettings);
            _ = rounded ? Buttons.Selectable("A row", selected: true) : ImGui.Selectable("A row", true);
            Vector2 corner = ImGui.GetItemRectMin();
            uint header = ImGui.GetColorU32(ImGuiCol.Header);
            ImGui.End();
            gui.EndFrame();

            return Fill(header, corner);
        }

        Assert.True(CornerDrawn(rounded: false).Corner, "the library's own is square");
        Assert.Equal((true, false), CornerDrawn(rounded: true));
    }

    /// <summary>
    /// A row down a pane with no padding - Project Settings' pages, Build Settings' platforms - is highlighted
    /// within the pane, its corner rounded where the library's widening would put it past the pane's edge and
    /// cut it off square; and a row a frame tall has its words in its middle, as far below where a line-tall
    /// row has them as half what it is taller.
    /// </summary>
    [Fact]
    public void ARowDownAPaneIsRoundedWithinIt_AndATallRowsWordsAreInItsMiddle()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        AtlasGlyph zed = Assert.NotNull(AtlasGlyph.Of(Face(), 'Z'));

        Vector2 pane = default;
        Vector2 paneEnd = default;
        float lineRow = 0f;
        float tallRow = 0f;
        float taller = 0f;
        uint header = 0;
        gui.BeginFrame(1f / 60f, 1280f, 720f, default);
        ImGui.SetNextWindowPos(new Vector2(100f, 100f));
        ImGui.SetNextWindowSize(new Vector2(400f, 300f));
        ImGui.Begin("Panes", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoSavedSettings);
        ImGui.BeginChild("##pages", new Vector2(200f, 200f));
        pane = ImGui.GetWindowPos();
        paneEnd = pane + ImGui.GetWindowSize();
        Buttons.Selectable("Z##tall", selected: true, ImGuiSelectableFlags.None, new Vector2(0f, ImGui.GetFrameHeight()));
        tallRow = ImGui.GetItemRectMin().Y;
        Buttons.Selectable("Z##line", selected: false);
        lineRow = ImGui.GetItemRectMin().Y;
        taller = ImGui.GetFrameHeight() - ImGui.GetTextLineHeight();
        header = ImGui.GetColorU32(ImGuiCol.Header);
        ImGui.EndChild();
        ImGui.End();
        gui.EndFrame();

        float left = float.MaxValue;
        float right = float.MinValue;
        float top = float.MaxValue;
        bool cornerDrawn = false;
        var glyphTops = new List<float>();
        ImDrawDataPtr data = ImGui.GetDrawData();
        for (int list = 0; list < data.CmdLists.Size; list++)
        {
            ImPtrVector<ImDrawVertPtr> vertices = data.CmdLists[list].VtxBuffer;
            for (int vertex = 0; vertex < vertices.Size; vertex++)
            {
                ImDrawVertPtr drawn = vertices[vertex];
                if (drawn.col == header)
                {
                    left = MathF.Min(left, drawn.pos.X);
                    right = MathF.Max(right, drawn.pos.X);
                    top = MathF.Min(top, drawn.pos.Y);
                    cornerDrawn |= SolidAt(drawn, pane);
                }
                else if (drawn.uv == zed.Uv)
                {
                    glyphTops.Add(drawn.pos.Y);
                }
            }
        }

        Assert.True(left >= pane.X && right <= paneEnd.X && top >= pane.Y, $"within the pane: {left} to {right}, from {top}; the pane {pane} to {paneEnd}");
        Assert.False(cornerDrawn, "its corner rounded, inside the pane");

        // Each row's Z, by its top: the tall row's lower in its row than the line's in its, by half the difference.
        float tallZ = glyphTops.Where(y => y < lineRow).Min() - tallRow;
        float lineZ = glyphTops.Where(y => y >= lineRow).Min() - lineRow;
        Assert.Equal(taller / 2f, tallZ - lineZ, 1f);
    }

    /// <summary>
    /// A row of a pane's list is highlighted from the pane's one side to its other, its words a frame's
    /// padding in from where a row's are, and what comes after it back at the pane's side.
    /// </summary>
    [Fact]
    public void APanesRowIsHighlightedAcrossIt_ItsWordsSetIn()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        AtlasGlyph zed = Assert.NotNull(AtlasGlyph.Of(Face(), 'Z'));

        Vector2 pane = default;
        Vector2 paneEnd = default;
        float insetRow = 0f;
        float after = 0f;
        uint header = 0;
        gui.BeginFrame(1f / 60f, 1280f, 720f, default);
        ImGui.SetNextWindowPos(new Vector2(100f, 100f));
        ImGui.SetNextWindowSize(new Vector2(400f, 300f));
        ImGui.Begin("Panes", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoSavedSettings);
        ImGui.BeginChild("##platforms", new Vector2(200f, 200f));
        pane = ImGui.GetWindowPos();
        paneEnd = pane + ImGui.GetWindowSize();
        Buttons.Selectable("Z##flush", selected: false, ImGuiSelectableFlags.None, new Vector2(0f, ImGui.GetFrameHeight()));
        Buttons.PaneRow("Z##inset", selected: true);
        insetRow = ImGui.GetItemRectMin().Y;
        ImGui.Dummy(new Vector2(10f, 10f));
        after = ImGui.GetItemRectMin().X;
        header = ImGui.GetColorU32(ImGuiCol.Header);
        ImGui.EndChild();
        ImGui.End();
        gui.EndFrame();

        float left = float.MaxValue;
        float right = float.MinValue;
        var glyphs = new List<Vector2>();
        ImDrawDataPtr data = ImGui.GetDrawData();
        for (int list = 0; list < data.CmdLists.Size; list++)
        {
            ImPtrVector<ImDrawVertPtr> vertices = data.CmdLists[list].VtxBuffer;
            for (int vertex = 0; vertex < vertices.Size; vertex++)
            {
                ImDrawVertPtr drawn = vertices[vertex];
                if (drawn.col == header)
                {
                    left = MathF.Min(left, drawn.pos.X);
                    right = MathF.Max(right, drawn.pos.X);
                }
                else if (drawn.uv == zed.Uv)
                {
                    glyphs.Add(drawn.pos);
                }
            }
        }

        // To within the half a pixel a filled rectangle's solid edge is in from its blurred one.
        Assert.Equal(pane.X, left, 1f);
        Assert.Equal(paneEnd.X, right, 1f);
        float flushZ = glyphs.Where(at => at.Y < insetRow).Min(at => at.X);
        float insetZ = glyphs.Where(at => at.Y >= insetRow).Min(at => at.X);
        Assert.Equal(ImGui.GetStyle().FramePadding.X, insetZ - flushZ, 0.5f);
        Assert.Equal(pane.X, after, 0.5f);
    }

    /// <summary>
    /// A tree node picked and a menu item under the pointer are highlighted with a frame's corners, where
    /// the library's own are square.
    /// </summary>
    [Fact]
    public void ATreeNodeAndAMenuItemHaveAFramesCorners()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        const ImGuiTreeNodeFlags Picked = ImGuiTreeNodeFlags.Selected | ImGuiTreeNodeFlags.Leaf | ImGuiTreeNodeFlags.NoTreePushOnOpen;

        Assert.True(Highlight(gui, () => ImGui.TreeNodeEx("A node", Picked), ImGuiCol.Header, default).Corner, "the library's own is square");
        Assert.Equal((true, false), Highlight(gui, () => Buttons.TreeNode("A node", Picked), ImGuiCol.Header, default));

        // Under the pointer: a frame to find where it is, then frames with the pointer on it.
        Vector2 middle = default;
        Highlight(gui, () => { ImGui.MenuItem("An item"); middle = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2f; }, ImGuiCol.HeaderHovered, default);
        InputState over = GuiInputProbe.At(middle.X, middle.Y);
        Assert.True(Highlight(gui, () => ImGui.MenuItem("An item"), ImGuiCol.HeaderHovered, over).Corner, "the library's own is square");
        Assert.Equal((true, false), Highlight(gui, () => Buttons.MenuItem("An item"), ImGuiCol.HeaderHovered, over));
        Assert.Equal((true, false), Highlight(gui, () => Menus.Item("An item", Icons.Package), ImGuiCol.HeaderHovered, over));
    }

    /// <summary>
    /// A tree's row - the hierarchy's, the Project panel's folders - is highlighted square, picked and
    /// under the pointer, where every other row has a frame's corners.
    /// </summary>
    [Fact]
    public void ATreesRowIsHighlightedSquare()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        Assert.Equal((true, true), Highlight(gui, () => Buttons.TreeRow("A row", selected: true, ImGuiSelectableFlags.None), ImGuiCol.Header, default));

        // Under the pointer: a frame to find where it is, then frames with the pointer on it.
        Vector2 middle = default;
        Highlight(gui, () => { Buttons.TreeRow("A row", selected: false, ImGuiSelectableFlags.None); middle = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2f; }, ImGuiCol.HeaderHovered, default);
        InputState over = GuiInputProbe.At(middle.X, middle.Y);
        Assert.Equal((true, true), Highlight(gui, () => Buttons.TreeRow("A row", selected: false, ImGuiSelectableFlags.None), ImGuiCol.HeaderHovered, over));
    }

    /// <summary>
    /// A row across a table's columns, picked, is highlighted rounded across the whole row, under every
    /// column: drawn before the second column's text, and clipped to no less than reaches it - though the
    /// first column draws something clipped of its own, which keeps the table from merging its draw
    /// calls with the others' and puts them after the others' (<c>imgui_tables.cpp:2558-2563</c>).
    /// </summary>
    [Fact]
    public void ATableRowIsHighlightedUnderEveryColumn()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        AtlasGlyph zed = Assert.NotNull(AtlasGlyph.Of(Face(), 'Z'));

        Vector2 corner = default;
        uint header = 0;
        gui.BeginFrame(1f / 60f, 1280f, 720f, default);
        ImGui.SetNextWindowPos(new Vector2(100f, 100f));
        ImGui.SetNextWindowSize(new Vector2(400f, 200f));
        ImGui.Begin("Table", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoSavedSettings);
        if (ImGui.BeginTable("rows", 2))
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            Buttons.Selectable("A row", selected: true, ImGuiSelectableFlags.SpanAllColumns);
            corner = ImGui.GetItemRectMin();
            ImGui.PushClipRect(corner, corner + new Vector2(30f, 30f), true);
            ImGui.TextUnformatted("a");
            ImGui.PopClipRect();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted("Z");
            ImGui.EndTable();
        }

        header = ImGui.GetColorU32(ImGuiCol.Header);
        ImGui.End();
        gui.EndFrame();

        float reach = float.MinValue;
        float clippedTo = float.MinValue;
        int highlightAt = int.MaxValue;
        int glyphAt = int.MaxValue;
        bool cornerDrawn = false;
        float glyphX = 0f;
        ImDrawDataPtr data = ImGui.GetDrawData();
        for (int list = 0; list < data.CmdLists.Size; list++)
        {
            ImDrawListPtr drawn = data.CmdLists[list];
            for (int index = 0; index < drawn.IdxBuffer.Size; index++)
            {
                ImDrawVertPtr vertex = drawn.VtxBuffer[drawn.IdxBuffer[index]];
                if (vertex.col == header)
                {
                    reach = MathF.Max(reach, vertex.pos.X);
                    if (index < highlightAt)
                    {
                        // The draw call it is in, and how far across that call is clipped to.
                        for (int command = 0; command < drawn.CmdBuffer.Size; command++)
                        {
                            ImDrawCmdPtr call = drawn.CmdBuffer[command];
                            if (index >= call.IdxOffset && index < call.IdxOffset + call.ElemCount)
                            {
                                clippedTo = call.ClipRect.Z;
                            }
                        }
                    }

                    highlightAt = Math.Min(highlightAt, index);
                    cornerDrawn |= SolidAt(vertex, corner);
                }
                else if (vertex.uv == zed.Uv)
                {
                    glyphAt = Math.Min(glyphAt, index);
                    glyphX = vertex.pos.X;
                }
            }
        }

        Assert.False(cornerDrawn, "rounded");
        Assert.True(glyphAt < int.MaxValue, "the second column's text is drawn");
        Assert.True(reach > glyphX, $"across the second column: to {reach}, the text at {glyphX}");
        Assert.True(highlightAt < glyphAt, "under the second column's text");
        Assert.True(clippedTo > glyphX, $"clipped to {clippedTo}, short of the text at {glyphX}");
    }

    /// <summary>
    /// Whether frames drawing <paramref name="item"/> drew a fill in <paramref name="color"/> at all,
    /// and whether a vertex of it draws the item's top-left corner solid, as a square one does.
    /// </summary>
    private static (bool Filled, bool Corner) Highlight(GuiRuntime gui, Action item, ImGuiCol color, InputState input)
    {
        Vector2 corner = default;
        uint fill = 0;
        for (int frame = 0; frame < 3; frame++)
        {
            gui.BeginFrame(1f / 60f, 1280f, 720f, input);
            ImGui.SetNextWindowPos(new Vector2(100f, 100f));
            ImGui.SetNextWindowSize(new Vector2(400f, 200f));
            ImGui.Begin("Rows", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoSavedSettings);
            item();
            corner = ImGui.GetItemRectMin();
            fill = ImGui.GetColorU32(color);
            ImGui.End();
            gui.EndFrame();
        }

        return Fill(fill, corner);
    }

    /// <summary>Whether the last frame drew a fill in <paramref name="fill"/> at all, and whether a vertex of it draws <paramref name="corner"/> solid.</summary>
    /// <summary>
    /// The pointer on the edge two rows of a table share, which the library widens each of into the
    /// other, highlights one of them: the one that takes the click.
    /// </summary>
    [Fact]
    public void ThePointerBetweenTwoRowsHighlightsOne()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (Vector2 Min, Vector2 Max) first = default;
        (Vector2 Min, Vector2 Max) second = default;
        uint hovered = 0;
        void Rows(in InputState input)
        {
            gui.BeginFrame(1f / 60f, 1280f, 720f, input);
            ImGui.SetNextWindowPos(new Vector2(100f, 100f));
            ImGui.SetNextWindowSize(new Vector2(400f, 200f));
            ImGui.Begin("Rows", ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoSavedSettings);
            if (ImGui.BeginTable("##lines", 2, ImGuiTableFlags.RowBg))
            {
                foreach (string row in (string[])["first", "second"])
                {
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    Buttons.Selectable(row, selected: false, ImGuiSelectableFlags.SpanAllColumns);
                    (row == "first" ? ref first : ref second) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted("said");
                }

                ImGui.EndTable();
            }

            hovered = ImGui.GetColorU32(ImGuiCol.HeaderHovered);
            ImGui.End();
            gui.EndFrame();
        }

        Rows(default);
        Assert.True(first.Max.Y > second.Min.Y, $"the rows overlap: the first ends at {first.Max.Y}, the second begins at {second.Min.Y}");
        float edge = (first.Max.Y + second.Min.Y) / 2f;
        for (int frame = 0; frame < 3; frame++)
        {
            Rows(GuiInputProbe.At(first.Min.X + 20f, edge));
        }

        int inFirst = 0;
        int inSecond = 0;
        ImDrawDataPtr data = ImGui.GetDrawData();
        for (int list = 0; list < data.CmdLists.Size; list++)
        {
            ImPtrVector<ImDrawVertPtr> vertices = data.CmdLists[list].VtxBuffer;
            for (int vertex = 0; vertex < vertices.Size; vertex++)
            {
                if (vertices[vertex].col == hovered)
                {
                    float y = vertices[vertex].pos.Y;
                    inFirst += y < second.Min.Y - 0.5f ? 1 : 0;
                    inSecond += y > first.Max.Y + 0.5f ? 1 : 0;
                }
            }
        }

        Assert.True(inFirst > 0, "the row that takes the click is highlighted");
        Assert.True(inSecond == 0, $"one row is highlighted, not both: {inSecond} vertices of a highlight below the first row");
    }

    private static (bool Filled, bool Corner) Fill(uint fill, Vector2 corner)
    {
        bool filled = false;
        bool atCorner = false;
        ImDrawDataPtr data = ImGui.GetDrawData();
        for (int list = 0; list < data.CmdLists.Size; list++)
        {
            ImPtrVector<ImDrawVertPtr> vertices = data.CmdLists[list].VtxBuffer;
            for (int vertex = 0; vertex < vertices.Size; vertex++)
            {
                if (vertices[vertex].col == fill)
                {
                    filled = true;
                    atCorner |= SolidAt(vertices[vertex], corner);
                }
            }
        }

        return (filled, atCorner);
    }

    /// <summary>
    /// Whether <paramref name="vertex"/> draws <paramref name="corner"/> solid: is there, and reads the
    /// atlas's white pixel. A rounded corner's vertex there reads a picture of the curve from the atlas
    /// instead (imgui_draw.cpp:2448-2452 at v1.93.1-docking), and a corner rounded the old way, by
    /// triangles, has none there at all.
    /// </summary>
    private static bool SolidAt(ImDrawVertPtr vertex, Vector2 corner) =>
        Vector2.Distance(vertex.pos, corner) < 0.01f && vertex.uv == ImGui.GetIO().Fonts.TexUvWhitePixel;
}
