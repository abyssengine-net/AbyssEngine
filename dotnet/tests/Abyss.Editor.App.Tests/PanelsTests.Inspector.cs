using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;
using Abyss.DearImGui;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The Inspector: values copied and pasted, the bar above the details, Add Component, numbers,
/// sliders and enums, colors and their picker, names written as words, sections and their headers,
/// and the debug toggle.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// A right-click on a row's name copies the row as text, a position as <c>Vector3(x,y,z)</c>, and
    /// pastes it back, as one change; Paste is grayed for a clipboard that holds no such value. A box
    /// clicked has the keyboard, and Control+C and Control+V copy and paste its own number, the number
    /// pasted taking on Enter, as one typed does (<c>ImGuiItemFlags_LiveEditOnInputScalar</c>, off). A
    /// rotation's name offers its angles and its quaternion.
    /// </summary>
    [Fact]
    public void AValueIsCopiedAndPastedFromItsMenuAndItsKeys()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        editor.Inspector.Inspect(2);
        editor.Apply(new InspectionSnapshot(
            2,
            2,
            1,
            0,
            [new EntitySnapshot(2, 2, 0, "Root 1")],
            [new ComponentSnapshot(new ComponentId(7), "Transform", 40, true, true, [
                new FieldSnapshot("rotation.x", 0, FieldKind.F32, [0]),
                new FieldSnapshot("rotation.y", 4, FieldKind.F32, [0]),
                new FieldSnapshot("rotation.z", 8, FieldKind.F32, [0]),
                new FieldSnapshot("rotation.w", 12, FieldKind.F32, [1]),
                new FieldSnapshot("translation.x", 16, FieldKind.F32, [1]),
                new FieldSnapshot("translation.y", 20, FieldKind.F32, [2.5]),
                new FieldSnapshot("translation.z", 24, FieldKind.F32, [-3]),
                new FieldSnapshot("scale.x", 28, FieldKind.F32, [1]),
                new FieldSnapshot("scale.y", 32, FieldKind.F32, [1]),
                new FieldSnapshot("scale.z", 36, FieldKind.F32, [1])])],
            null,
            "Root 1"));

        var changes = new List<Change>();
        editor.Inspector.Changed += changes.Add;
        var panels = new Panels(editor);
        Settle(gui, panels);

        InspectorSection transform = Assert.Single(editor.Inspector.Sections);
        FieldViewModel position = Assert.IsType<FieldRow>(transform.Rows?[0]).Field;
        AnglesRow rotation = Assert.IsType<AnglesRow>(transform.Rows?[1]);

        OnCopyMenu(gui, panels, position, "Copy");
        Assert.Equal("Vector3(1,2.5,-3)", gui.Clipboard.Text);

        gui.Clipboard.Text = "Vector3(4,5,6)";
        OnCopyMenu(gui, panels, position, "Paste");
        Assert.Equal("Transform.translation", Assert.IsType<ManyChange>(Assert.Single(changes)).Name);

        // Grayed, and the menu stays open on it; the click that closes it does nothing else.
        gui.Clipboard.Text = "north";
        OnCopyMenu(gui, panels, position, "Paste");
        Assert.Single(changes);
        Assert.NotNull(Panels.PlaceOfCopyItem("Paste"));

        (float left, float right) = InspectorEdges(panels);
        Click(gui, panels, (left + right) / 2f, Height - 30f);
        Settle(gui, panels);
        Assert.Null(Panels.PlaceOfCopyItem("Paste"));

        Vector2 y = Center(Assert.NotNull(Panels.PlaceOfCopyable(position.Values[1])));
        Click(gui, panels, y.X, y.Y);
        Settle(gui, panels);
        Assert.Same(position.Values[1], Panels.CopyableFocused);
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.C);
        Assert.Equal("5", gui.Clipboard.Text);

        gui.Clipboard.Text = "7";
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.V);
        Keys(gui, panels, Key.Enter);
        FieldChange pasted = Assert.IsType<FieldChange>(changes[^1]);
        Assert.Equal(("Transform.translation.y", 7.0), (pasted.Name, pasted.After.Value));

        OnCopyMenu(gui, panels, rotation, "Copy Euler Angles");
        Assert.Equal("Vector3(0,0,0)", gui.Clipboard.Text);
        OnCopyMenu(gui, panels, rotation, "Copy Quaternion");
        Assert.Equal("Quaternion(0,0,0,1)", gui.Clipboard.Text);
        Assert.Null(Panels.PlaceOfCopyItem("Copy"));
    }

    /// <summary>Right-clicks what stands for <paramref name="value"/> in the inspector and clicks the item of its menu that reads <paramref name="item"/>.</summary>
    private static void OnCopyMenu(GuiRuntime gui, Panels panels, ICopyable value, string item)
    {
        RightClick(gui, panels, Center(Assert.NotNull(Panels.PlaceOfCopyable(value))));
        Vector2 at = Center(Assert.NotNull(Panels.PlaceOfCopyItem(item)));
        Click(gui, panels, at.X, at.Y);
        Settle(gui, panels);
    }

    private static Vector2 Center((Vector2 Min, Vector2 Max) place) => (place.Min + place.Max) / 2f;

    /// <summary>
    /// The bar between the lines and the details asks for the up-and-down arrow, gives the details
    /// more of the panel when it is dragged up, and where it was left is kept with the layout.
    /// </summary>
    /// <remarks>Found by resting the pointer up the middle of the panel until it asks for the arrow.</remarks>
    [Fact]
    public void TheBarAboveTheDetailsIsDraggedAndKept()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");

        try
        {
            EditorViewModel editor = Editor();
            editor.Logs.Add([new LogEntry(1, LogSeverity.Info, DateTimeOffset.UtcNow, "game", "a")]);
            var first = new Panels(editor);

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, first))
            {
                Settle(gui, first);
                first.Show(Panels.Logs);
                editor.Logs.Click(editor.Logs.Shown[0]);
                Settle(gui, first);

                (_, float x, float y, float wide, float tall) = Assert.IsType<(uint, float, float, float, float)>(first.Scene);
                float across = x + (wide / 2f);
                float bar = Height - 32f;

                for (; bar >= y + tall + 40f && gui.Cursor != CursorShape.ResizeNS; bar -= 1f)
                {
                    Frame(gui, first, GuiInputProbe.At(across, bar));
                    Frame(gui, first, GuiInputProbe.At(across, bar));
                }

                Assert.Equal(CursorShape.ResizeNS, gui.Cursor);
                bar += 1f;

                Frame(gui, first, GuiInputProbe.At(across, bar, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));
                Frame(gui, first, GuiInputProbe.At(across, bar - 20f, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
                Frame(gui, first, GuiInputProbe.At(across, bar - 20f, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
                Frame(gui, first, GuiInputProbe.At(across, bar - 20f, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
                Settle(gui, first);

                Assert.True(
                    first.DetailsShare > Panels.DefaultDetailsShare + 0.05f,
                    $"the details have {first.DetailsShare:P0} of the panel after the bar was dragged up");
            }

            string kept = Assert.Single(File.ReadAllLines(file), line => line.StartsWith("LogsDetails=", StringComparison.Ordinal));
            var second = new Panels(Editor());

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, second))
            {
                Assert.Equal(kept, "LogsDetails=" + second.DetailsShare.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                Assert.NotEqual(Panels.DefaultDetailsShare, second.DetailsShare);
            }
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    /// <summary>An editor inspecting entity 2, "Root 1", which carries a transform and nothing else.</summary>
    private static EditorViewModel Inspecting()
    {
        EditorViewModel editor = Editor();
        editor.Inspector.Inspect(2);
        editor.Apply(Inspection(2));
        return editor;
    }

    /// <summary>A capture of entity 2, and what can be added to it when the capture was asked to say.</summary>
    private static InspectionSnapshot Inspection(long sequence, IReadOnlyList<AddableComponent>? addable = null) =>
        new(
            sequence,
            2,
            1,
            0,
            [new EntitySnapshot(2, 2, 0, "Root 1")],
            [new ComponentSnapshot(new ComponentId(7), "Transform", 48, true, true, [new FieldSnapshot("translation.x", 16, FieldKind.F32, [0])])],
            null,
            "Root 1",
            addable);

    /// <summary>
    /// The Add Component button under the sections opens a list whose search box has the keyboard:
    /// typing finds the component, and Enter adds it.
    /// </summary>
    /// <remarks>
    /// The button is found by clicking up the middle of the inspector from well below it, which
    /// meets the button before the section header above it - a click on the header would fold the
    /// section and move the button up past where the scan is.
    /// </remarks>
    [Fact]
    public void AddComponentFindsAComponentByTypingAndEnterAddsIt()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Inspecting();
        var changes = new List<Change>();
        editor.Inspector.Changed += changes.Add;
        bool asked = false;
        editor.Inspector.AddComponent.CatalogWanted += () => asked = true;

        var panels = new Panels(editor);
        Settle(gui, panels);
        (float left, float right) = InspectorEdges(panels);
        float across = (left + right) / 2f;

        for (float y = 400f; y >= 60f && !asked; y -= 4f)
        {
            Click(gui, panels, across, y);
        }

        Assert.True(asked, "nothing up the middle of the inspector opened the list");

        // What the engine would answer with, on the capture after.
        editor.Apply(Inspection(3, [new("DirectionalLight", "bevy_light"), new("StreetLamp", "game"), new("Transform", "bevy_transform")]));

        // The search box takes the keyboard the frame after the list opens, as the library resolves a
        // focus request on the frame after it is made; a person is never quicker than that.
        Frame(gui, panels, GuiInputProbe.At(across, 0f));
        Frame(gui, panels, GuiInputProbe.At(across, 0f));

        uint[] typed = [.. "Street".Select(letter => (uint)letter)];
        gui.BeginFrame(1f / 60f, Width, Height, GuiInputProbe.At(across, 0f), typed);
        panels.Draw(false);
        gui.EndFrame();
        Assert.Equal(["StreetLamp"], editor.Inspector.AddComponent.Results.Select(entry => entry.Component));

        // The line reads Street Lamp, and the pointer resting on it says StreetLamp: its t and its L
        // closer together than the line's, which have a space between them. Counted once what was
        // typed is drawn in its box.
        Frame(gui, panels, GuiInputProbe.At(across, 0f));
        Frame(gui, panels, GuiInputProbe.At(across, 0f));
        ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];
        List<Vector2> Places(char letter) => [.. AtlasGlyph.Of(face, letter)!.Value.Places().Select(place => place.TopLeft)];
        float Gap(Vector2 l, IEnumerable<Vector2> ts) => l.X - ts.Where(t => MathF.Abs(t.Y - l.Y) < 8f && t.X < l.X).Max(t => t.X);

        (List<Vector2> ts, List<Vector2> ls) = (Places('t'), Places('L'));
        (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfAddable("StreetLamp"));
        Vector2 line = Assert.Single(ls, l => l.Y >= min.Y - 4f && l.Y < max.Y);
        Idle(gui, panels, (min.X + max.X) / 2f, (min.Y + max.Y) / 2f);

        Vector2 tip = Assert.Single(Places('L').Except(ls));
        Assert.True(Gap(tip, Places('t').Except(ts)) < Gap(line, ts), "the tooltip reads as the line does, not as the code's name");

        Press(gui, panels, Key.Enter);

        AddComponentChange added = Assert.IsType<AddComponentChange>(Assert.Single(changes));
        Assert.Equal((2ul, "StreetLamp"), (added.Entity, added.Component));
    }

    /// <summary>
    /// A line of Add Component that says why it cannot be added - a Sky on an entity that is no
    /// camera - is drawn grayed: Enter with it first adds nothing, nor does a click on it, the list
    /// staying open; the pointer resting on it says why; and a click on the line after it adds that.
    /// </summary>
    [Fact]
    public void AGrayedLineOfAddComponentAddsNothing()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Inspecting();
        var changes = new List<Change>();
        editor.Inspector.Changed += changes.Add;
        bool asked = false;
        editor.Inspector.AddComponent.CatalogWanted += () => asked = true;

        var panels = new Panels(editor);
        Settle(gui, panels);
        (float left, float right) = InspectorEdges(panels);
        float across = (left + right) / 2f;

        for (float y = 400f; y >= 60f && !asked; y -= 4f)
        {
            Click(gui, panels, across, y);
        }

        Assert.True(asked, "nothing up the middle of the inspector opened the list");
        editor.Apply(Inspection(3, [new("Sky", "abyss_core"), new("Spin", "game")]));
        Frame(gui, panels, GuiInputProbe.At(across, 0f));
        Frame(gui, panels, GuiInputProbe.At(across, 0f));
        Assert.Equal(["Sky", "Spin"], editor.Inspector.AddComponent.Results.Select(entry => entry.Component));
        Assert.NotNull(editor.Inspector.AddComponent.Results[0].WhyNot);

        Press(gui, panels, Key.Enter);
        Assert.Empty(changes);

        (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfAddable("Sky"));
        Click(gui, panels, (min + max) / 2f);
        Assert.Empty(changes);

        // "Only a 3D camera draws a sky": the only 3 drawn is the tooltip's.
        ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];
        int Threes() => AtlasGlyph.Of(face, '3')!.Value.Places().Count();
        int before = Threes();
        Idle(gui, panels, (min.X + max.X) / 2f, (min.Y + max.Y) / 2f);
        Assert.True(Threes() > before, "the pointer resting on the grayed line says why it is grayed");

        (Vector2 spinMin, Vector2 spinMax) = Assert.NotNull(panels.PlaceOfAddable("Spin"));
        Click(gui, panels, (spinMin + spinMax) / 2f);
        Assert.Equal("Spin", Assert.IsType<AddComponentChange>(Assert.Single(changes)).Component);
    }

    /// <summary>
    /// A section with nothing to show, a marker such as an Audio Listener, says so while it is open; one
    /// with a field does not.
    /// </summary>
    [Fact]
    public void ASectionWithNothingToShowSaysSo()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        editor.Inspector.Inspect(2);
        editor.Apply(new InspectionSnapshot(
            2,
            2,
            1,
            0,
            [new EntitySnapshot(2, 2, 0, "Root 1")],
            [
                new ComponentSnapshot(new ComponentId(9), "Spin", 4, true, true, [new FieldSnapshot("Speed", 0, FieldKind.F32, [1])]),
                new ComponentSnapshot(new ComponentId(10), "Listening", 0, true, true, []),
            ],
            null,
            "Root 1"));

        var panels = new Panels(editor);
        Settle(gui, panels);

        Assert.NotNull(panels.PlaceOfInspectorItem("empty:Listening"));
        Assert.Null(panels.PlaceOfInspectorItem("empty:Spin"));
    }

    /// <summary>
    /// A game's number with a <c>[Range]</c> is a slider: a click along it sets the number there,
    /// inside the range, where a click on an ordinary number box sets nothing; and the box beside it
    /// takes a number typed on a click, one past the range held at its end.
    /// </summary>
    /// <remarks>
    /// The row is found by clicking down the inspector, for the reason the other tests scan. A click
    /// that lands on the section's header folds it, so every click that changes nothing is made
    /// twice, far enough apart not to be a double click: the second unfolds what the first folded,
    /// and costs nothing anywhere else.
    /// </remarks>
    [Fact]
    public void ANumberWithARangeIsASlider()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        editor.Inspector.Inspect(2);
        editor.Apply(new InspectionSnapshot(
            2,
            2,
            1,
            0,
            [new EntitySnapshot(2, 2, 0, "Root 1")],
            [
                new ComponentSnapshot(
                    new ComponentId(9),
                    "Spin",
                    4,
                    true,
                    true,
                    [new FieldSnapshot("Speed", 0, FieldKind.F32, [1])],
                    Hints: [new FieldHint("Speed") { Range = new FieldRange(0, 10), Tooltip = "How fast." }]),
            ],
            null,
            "Root 1"));

        var changes = new List<Change>();
        editor.Inspector.Changed += changes.Add;

        var panels = new Panels(editor);
        Settle(gui, panels);
        (float left, float right) = InspectorEdges(panels);

        // A little in from where the number box beside it starts is near the top of a slider that
        // takes the row after its name.
        float along = right - Panels.RangedNumberWidth - 30f;
        float row = 0f;

        for (float y = 30f; y <= 300f && changes.Count == 0; y += 5f)
        {
            row = y;
            Click(gui, panels, along, y);
            if (changes.Count == 0)
            {
                Idle(gui, panels, along, y);
                Click(gui, panels, along, y);
                Idle(gui, panels, along, y);
            }
        }

        FieldChange set = Assert.IsType<FieldChange>(Assert.Single(changes));
        Assert.InRange(set.After.Value.Number, 5.0, 10.0);

        // The box beside it takes the number typed on a click, held inside the range.
        Idle(gui, panels, right - 20f, row);
        Click(gui, panels, right - 20f, row);
        Type(gui, panels, "7.25");
        Press(gui, panels, Key.Enter);
        Assert.Equal(7.25, ((FieldChange)changes[^1]).After.Value.Number, 5);

        Click(gui, panels, right - 20f, row);
        Type(gui, panels, "40");
        Press(gui, panels, Key.Enter);
        Assert.Equal(10.0, ((FieldChange)changes[^1]).After.Value.Number, 5);
    }

    /// <summary>
    /// A number dragged is written at every frame it moves, so the world moves with it, and is one
    /// entry to take back, from what it was before the press to where it was let go; dragged
    /// again, it is another.
    /// </summary>
    /// <remarks>
    /// The box is found by dragging down the inspector, each drag that changes nothing made twice
    /// for the reason the slider's clicks are: one on the section's header folds it.
    /// </remarks>
    [Fact]
    public void ANumberDraggedIsOneEntryToTakeBack()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = HoldingOne(new FieldSnapshot("Height", 0, FieldKind.F32, [1]));
        var changes = new List<Change>();
        editor.Inspector.Changed += changes.Add;

        var panels = new Panels(editor);
        Settle(gui, panels);
        (float left, float right) = InspectorEdges(panels);
        float along = (left + right) / 2f;
        float found = Found(gui, panels, changes, along);

        Assert.True(changes.Count > 1, $"the drag wrote {changes.Count} times, where it moved at every frame");
        FieldChange drag = Assert.IsType<FieldChange>(TakenBack(editor));
        Assert.Equal((1.0, ((FieldChange)changes[^1]).After.Value), (drag.Before.Value, drag.After.Value));

        editor.History.Redo.Execute();
        Drag(gui, panels, along, found);
        Idle(gui, panels, along, found);

        Assert.Equal(2, editor.History.Count);
    }

    /// <summary>
    /// A number dragged lands on its step: dragged up and back as far it is 0
    /// again, not what adding hundredths up and taking them away leaves in binary; with Alt, whose
    /// step is a hundred times finer, it keeps four decimals; and a number typed keeps every digit.
    /// </summary>
    [Fact]
    public void ADraggedNumberLandsOnItsStep()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = HoldingOne(new FieldSnapshot("Height", 0, FieldKind.F64, [0]));
        var changes = new List<Change>();
        editor.Inspector.Changed += changes.Add;
        FieldValueViewModel box = editor.Inspector.Components[0].Fields[0].Values[0];

        var panels = new Panels(editor);
        Settle(gui, panels);
        (float left, float right) = InspectorEdges(panels);
        float along = (left + right) / 2f;
        float found = Found(gui, panels, changes, along);

        double up = box.Value;
        Assert.True(up >= 0.3, $"a drag right went to {up}");
        Assert.Equal(Math.Round(up, 2), up);

        for (int back = 0; back < (int)Math.Round(up / 0.4); back++)
        {
            DragBy(gui, panels, along, found, -40f);
            Idle(gui, panels, along, found);
        }

        Assert.Equal(0.0, box.Value);

        DragBy(gui, panels, along, found, 40f, Key.AltLeft);
        Idle(gui, panels, along, found);
        Assert.Equal(0.004, box.Value);

        // A click types into it, everything in it picked to be typed over.
        Click(gui, panels, along, found);
        gui.BeginFrame(1f / 60f, Width, Height, GuiInputProbe.At(along, found), [.. "0.123456".Select(c => (uint)c)]);
        panels.Draw(false);
        gui.EndFrame();
        Keys(gui, panels, Key.Enter);

        Assert.Equal(0.123456, box.Value);
    }

    /// <summary>
    /// A whole number is dragged in whole numbers, a step a pixel: every write on the way is a whole
    /// number, and forty pixels right take 5 past 35, an sbyte at -20 up through zero. A byte, an
    /// sbyte, a short and a ushort dragged stop at their tops.
    /// </summary>
    [Theory]
    [InlineData(FieldKind.I32, 5, 35, 45)]
    [InlineData(FieldKind.I8, -20, 10, 20)]
    [InlineData(FieldKind.U8, 250, 255, 255)]
    [InlineData(FieldKind.I8, 120, 127, 127)]
    [InlineData(FieldKind.I16, 32760, 32767, 32767)]
    [InlineData(FieldKind.U16, 65530, 65535, 65535)]
    public void AWholeNumberIsDraggedInWholeNumbers(FieldKind kind, double start, double least, double most)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = HoldingOne(new FieldSnapshot("Lives", 0, kind, [start]));
        var changes = new List<Change>();
        editor.Inspector.Changed += changes.Add;
        FieldValueViewModel box = editor.Inspector.Components[0].Fields[0].Values[0];

        var panels = new Panels(editor);
        Settle(gui, panels);
        (float left, float right) = InspectorEdges(panels);
        Found(gui, panels, changes, (left + right) / 2f);

        double[] written = [.. changes.Select(change => Assert.IsType<FieldChange>(change).After.Value.Number)];
        Assert.All(written, value => Assert.Equal(Math.Round(value), value));
        Assert.All(written, value => Assert.InRange(value, start, most));
        Assert.InRange(box.Value, least, most);
    }

    /// <summary>
    /// A shared text is a box saying its string, not its handle; typed in and let go of, it is one
    /// change carrying the string it says and the one it said, for the engine to make a text of.
    /// </summary>
    [Fact]
    public void ASharedTextIsABoxTypedIn()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = HoldingOne(new FieldSnapshot("Caption", 0, FieldKind.Text, [FieldValue.Whole(0x1_0000_0003UL)]) { Text = "Exit" });
        var changes = new List<Change>();
        editor.Inspector.Changed += changes.Add;

        var panels = new Panels(editor);
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("text:Caption"))));
        Chord(gui, panels, Key.A);
        Type(gui, panels, "Way out");
        Press(gui, panels, Key.Enter);
        Settle(gui, panels);

        FieldChange change = Assert.IsType<FieldChange>(Assert.Single(changes));
        Assert.Equal(("Exit", "Way out"), (change.Before.Text, change.After.Text));
        Assert.Equal(FieldKind.Text, change.After.Kind);
        Assert.Equal("Way out", editor.Inspector.Components[0].Fields[0].TextValue);
    }

    /// <summary>
    /// A 64-bit whole number is dragged as every digit it has: a <c>u64</c> past the largest signed
    /// number stays past it, each write the exact number, and one at the top of its kind, signed or
    /// not, stops there rather than wrapping round to the bottom.
    /// </summary>
    [Theory]
    [InlineData(FieldKind.U64, 9223372036854776807UL)]
    [InlineData(FieldKind.U64, 18446744073709551600UL)]
    [InlineData(FieldKind.I64, 9223372036854775790UL)]
    public void A64BitNumberIsDraggedAsEveryDigit(FieldKind kind, ulong start)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        FieldValue first = kind == FieldKind.U64 ? FieldValue.Whole(start) : FieldValue.Whole((long)start);
        EditorViewModel editor = HoldingOne(new FieldSnapshot("Serial", 0, kind, [first]));
        var changes = new List<Change>();
        editor.Inspector.Changed += changes.Add;
        FieldValueViewModel box = editor.Inspector.Components[0].Fields[0].Values[0];

        var panels = new Panels(editor);
        Settle(gui, panels);
        (float left, float right) = InspectorEdges(panels);
        Found(gui, panels, changes, (left + right) / 2f);

        FieldValue[] written = [.. changes.Select(change => Assert.IsType<FieldChange>(change).After.Value)];
        Assert.All(written, value => Assert.True(value.IsWhole));

        ulong most = kind == FieldKind.U64 ? ulong.MaxValue : long.MaxValue;
        Assert.All(written, value => Assert.InRange(value.ToUInt64(), start, most));
        Assert.InRange(box.Exact.ToUInt64(), start + 1, most);
    }

    /// <summary>
    /// Two entities picked: a number they differ in is a dash, and so are the name while they are
    /// called differently and an enum while they hold different variants of it; what only one of
    /// them carries is said at the bottom; and the dash dragged sets the number on both, each change
    /// of the drag one change of both, after which it is a number again.
    /// </summary>
    [Fact]
    public void SeveralPickedAreADashWhereTheyDiffer()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];

        static ComponentSnapshot Wobble(double speed) =>
            new(new ComponentId(9), "Wobble", 4, true, true, [new FieldSnapshot("Speed", 0, FieldKind.F32, [speed])]);

        static ComponentSnapshot Samples(string value) =>
            new(new ComponentId(6), "Stance", 1, false, true, [], Choices: [new ChoiceSnapshot(new ComponentChoice(string.Empty, [new ChoiceVariant("Standing", "\"Standing\""), new ChoiceVariant("Crouching", "\"Crouching\"")]), value)]);

        EditorViewModel editor = Editor();
        editor.Inspector.Inspect(2, [4]);
        editor.Apply(new InspectionSnapshot(
            2,
            2,
            2,
            0,
            [new EntitySnapshot(2, 2, 0, "Root 1"), new EntitySnapshot(4, 4, 0, "Root 2")],
            [Wobble(1), Samples("\"Standing\"")],
            null,
            "Root 1",
            Also:
            [
                new InspectionSnapshot(
                    2,
                    4,
                    2,
                    0,
                    [],
                    [Wobble(3), Samples("\"Crouching\""), new ComponentSnapshot(new ComponentId(10), "Zigzag", 4, true, true, [new FieldSnapshot("Q", 0, FieldKind.F32, [0])])],
                    null,
                    "Root 2"),
            ]));

        var changes = new List<Change>();
        editor.Inspector.Changed += changes.Add;

        var panels = new Panels(editor);
        Settle(gui, panels);
        (float left, float right) = InspectorEdges(panels);

        IEnumerable<(Vector2 TopLeft, Vector2 BottomRight)> Inspected(char letter) =>
            AtlasGlyph.Of(face, letter)?.Places().Where(place => InInspector(place, left)) ?? [];

        Assert.Equal(3, Inspected(Panels.Mixed[0]).Count());
        Assert.Single(Inspected('Z'));

        Found(gui, panels, changes, (left + right) / 2f);
        Assert.NotEmpty(changes);
        Assert.All(changes, change => Assert.Equal(
            [2UL, 4UL],
            Assert.IsType<ManyChange>(change).Changes.Select(each => Assert.IsType<FieldChange>(each).Entity).Order()));

        Settle(gui, panels);
        Assert.Equal(2, Inspected(Panels.Mixed[0]).Count());
    }

    /// <summary>
    /// Two entities picked that differ in a yes-or-no field show a bar in its checkbox, the library's
    /// sign of a value that differs, where the first of them, off, alone would leave it empty.
    /// </summary>
    [Fact]
    public void SeveralPickedThatDifferInAFlagShowABar()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        static ComponentSnapshot Lamp(bool on) =>
            new(new ComponentId(9), "Lamp", 4, true, true, [new FieldSnapshot("On", 0, FieldKind.Bool, [on ? 1 : 0])]);

        EditorViewModel editor = Editor();
        editor.Inspector.Inspect(2, [4]);
        editor.Apply(new InspectionSnapshot(
            2,
            2,
            2,
            0,
            [new EntitySnapshot(2, 2, 0, "Root 1"), new EntitySnapshot(4, 4, 0, "Root 2")],
            [Lamp(false)],
            null,
            "Root 1",
            Also: [new InspectionSnapshot(2, 4, 2, 0, [], [Lamp(true)], null, "Root 2")]));

        var panels = new Panels(editor);
        Settle(gui, panels);

        // In the field's own box: the component's header has a ticked box of its own.
        FieldViewModel on = Assert.Single(Assert.Single(editor.Inspector.Sections).Lead.Fields);
        (Vector2 min, Vector2 max) = Assert.NotNull(Panels.PlaceOfCopyable(on.Values[0]));
        uint mark = ImGui.GetColorU32(ImGuiCol.CheckMark);
        int marked = 0;
        ImDrawDataPtr data = ImGui.GetDrawData();
        for (int list = 0; list < data.CmdLists.Size; list++)
        {
            ImPtrVector<ImDrawVertPtr> vertices = data.CmdLists[list].VtxBuffer;
            for (int vertex = 0; vertex < vertices.Size; vertex++)
            {
                Vector2 at = vertices[vertex].pos;
                marked += vertices[vertex].col == mark && at.X >= min.X && at.X <= max.X && at.Y >= min.Y && at.Y <= max.Y ? 1 : 0;
            }
        }

        Assert.True(marked > 0, "the checkbox of a flag they differ in is empty");
    }

    /// <summary>
    /// Presses at a point, moves <paramref name="by"/> pixels across in eight steps with keys held,
    /// and lets go.
    /// </summary>
    private static void DragBy(GuiRuntime gui, Panels panels, float x, float y, float by, params Key[] held)
    {
        KeyEvent[] down = [.. held.Select(key => new KeyEvent(key, true))];
        KeyEvent[] up = [.. held.Select(key => new KeyEvent(key, false))];
        InputState At(float at, MouseButtons buttons, MouseButtons pressed, MouseButtons released) =>
            GuiInputProbe.Held(GuiInputProbe.At(at, y, buttons, pressed, released), held);

        Frame(gui, panels, At(x, MouseButtons.None, MouseButtons.None, MouseButtons.None), down);
        Frame(gui, panels, At(x, MouseButtons.Left, MouseButtons.Left, MouseButtons.None), []);

        for (int step = 1; step <= 8; step++)
        {
            Frame(gui, panels, At(x + (by * step / 8f), MouseButtons.Left, MouseButtons.None, MouseButtons.None), []);
        }

        Frame(gui, panels, At(x + by, MouseButtons.None, MouseButtons.None, MouseButtons.Left), []);
        Frame(gui, panels, GuiInputProbe.At(x + by, y), up);
    }

    /// <summary>
    /// A slider dragged is one entry too, from the value before it was pressed: a slider writes in
    /// the frame it is pressed, where the pointer is, before the library has said it is held.
    /// </summary>
    [Fact]
    public void ASliderDraggedIsOneEntryFromBeforeItWasPressed()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = HoldingOne(
            new FieldSnapshot("Speed", 0, FieldKind.F32, [1]),
            new FieldHint("Speed") { Range = new FieldRange(0, 10) });
        var changes = new List<Change>();
        editor.Inspector.Changed += changes.Add;

        var panels = new Panels(editor);
        Settle(gui, panels);
        (float left, float right) = InspectorEdges(panels);

        // Half way across the panel is past the middle of a box that takes the first two thirds of
        // the row, so the press alone sets it to more than 5.
        Found(gui, panels, changes, (left + right) / 2f);

        Assert.True(changes.Count > 1, $"the drag wrote {changes.Count} times, where it moved at every frame");
        FieldChange drag = Assert.IsType<FieldChange>(TakenBack(editor));
        Assert.Equal(1.0, drag.Before.Value);
        Assert.Equal(((FieldChange)changes[^1]).After.Value, drag.After.Value);
    }

    /// <summary>An editor inspecting entity 2, which carries one component holding one number.</summary>
    private static EditorViewModel HoldingOne(FieldSnapshot field, FieldHint? hint = null)
    {
        EditorViewModel editor = Editor();
        editor.Inspector.Inspect(2);
        editor.Apply(new InspectionSnapshot(
            2,
            2,
            1,
            0,
            [new EntitySnapshot(2, 2, 0, "Root 1")],
            [new ComponentSnapshot(new ComponentId(9), "Wobble", 4, true, true, [field], Hints: hint is null ? null : [hint])],
            null,
            "Root 1"));
        return editor;
    }

    /// <summary>
    /// Drags down the inspector at <paramref name="along"/> until a drag changes something, and
    /// says how far down that was.
    /// </summary>
    private static float Found(GuiRuntime gui, Panels panels, List<Change> changes, float along)
    {
        for (float y = 30f; y <= 300f; y += 5f)
        {
            Drag(gui, panels, along, y);
            Idle(gui, panels, along, y);

            if (changes.Count > 0)
            {
                return y;
            }

            Drag(gui, panels, along, y);
            Idle(gui, panels, along, y);
        }

        Assert.Fail("no drag down the middle of the inspector changed anything");
        return 0f;
    }

    /// <summary>
    /// Presses at a point, moves right five pixels a frame for forty, and lets go: a drag, as the
    /// library sees one.
    /// </summary>
    private static void Drag(GuiRuntime gui, Panels panels, float x, float y)
    {
        Frame(gui, panels, GuiInputProbe.At(x, y));
        Frame(gui, panels, GuiInputProbe.At(x, y, MouseButtons.Left, MouseButtons.Left, MouseButtons.None));

        for (float moved = 5f; moved <= 40f; moved += 5f)
        {
            Frame(gui, panels, GuiInputProbe.At(x + moved, y, MouseButtons.Left, MouseButtons.None, MouseButtons.None));
        }

        Frame(gui, panels, GuiInputProbe.At(x + 40f, y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
    }

    /// <summary>Asserts the history holds one entry and takes it back, returning what was undone.</summary>
    private static Change TakenBack(EditorViewModel editor)
    {
        Assert.Equal(1, editor.History.Count);

        Change? undone = null;
        editor.History.Replay += (change, _) => undone = change;
        editor.History.Undo.Execute();

        Assert.False(editor.History.CanUndo);
        return Assert.IsAssignableFrom<Change>(undone);
    }

    /// <summary>
    /// An enum is a list to choose from: a click opens it under the box, and a click on the line
    /// after the one it holds chooses that.
    /// </summary>
    /// <remarks>
    /// Found as the slider is, by clicking down the inspector - the list is open when the model
    /// says so - and then clicking down under the box, opening it again whenever a click let it go
    /// without choosing: the first line is the variant already held, which asks for nothing.
    /// </remarks>
    [Fact]
    public void AnEnumIsChosenFromItsList()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var samples = new ComponentChoice(
            string.Empty,
            [new ChoiceVariant("Standing", "\"Standing\""), new ChoiceVariant("Crouching", "\"Crouching\""), new ChoiceVariant("Prone", "\"Prone\"")]);

        EditorViewModel editor = Editor();
        editor.Inspector.Inspect(2);
        editor.Apply(new InspectionSnapshot(
            2,
            2,
            1,
            0,
            [new EntitySnapshot(2, 2, 0, "Root 1")],
            [new ComponentSnapshot(new ComponentId(6), "Stance", 1, false, true, [], Choices: [new ChoiceSnapshot(samples, "\"Standing\"")])],
            null,
            "Root 1"));

        var changes = new List<Change>();
        editor.Inspector.Changed += changes.Add;
        ChoiceViewModel visibility = Assert.Single(editor.Inspector.Components[0].Choices);

        var panels = new Panels(editor);
        Settle(gui, panels);
        (float left, float right) = InspectorEdges(panels);
        float along = (left + right) / 2f;
        float? box = null;

        for (float y = 30f; y <= 300f && box is null; y += 5f)
        {
            Click(gui, panels, along, y);
            if (visibility.Editing)
            {
                box = y;
                break;
            }

            Idle(gui, panels, along, y);
            Click(gui, panels, along, y);
            Idle(gui, panels, along, y);
        }

        Assert.True(box is not null, "no click down the inspector opened the list");

        for (float y = box.Value + 8f; y <= box.Value + 120f && changes.Count == 0; y += 4f)
        {
            if (!visibility.Editing)
            {
                Idle(gui, panels, along, box.Value);
                Click(gui, panels, along, box.Value);
            }

            Click(gui, panels, along, y);
        }

        ChoiceChange chosen = Assert.IsType<ChoiceChange>(Assert.Single(changes));
        Assert.Equal(("\"Standing\"", "\"Crouching\""), (chosen.Before, chosen.After));
    }

    /// <summary>
    /// A row's name is on the left, and what it holds after it, where the column for the name ends:
    /// a click on the name changes nothing, and the first click along the row that does is on the
    /// switch, at the start of the value.
    /// </summary>
    [Fact]
    public void ARowsNameIsOnTheLeftAndWhatItHoldsAfterIt()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = HoldingOne(new FieldSnapshot("Quick", 0, FieldKind.Bool, [0]));
        var changes = new List<Change>();
        editor.Inspector.Changed += changes.Add;

        var panels = new Panels(editor);
        Settle(gui, panels);
        (float left, float right) = InspectorEdges(panels);

        ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];
        (Vector2 q, Vector2 qEnd) = Assert.Single(AtlasGlyph.Of(face, 'Q')!.Value.Places(), place => InInspector(place, left));
        Assert.True(q.X < left + 30f, $"the name starts at {q.X}, not at the panel's left-hand edge, {left}");

        float y = (q.Y + qEnd.Y) / 2f;
        Click(gui, panels, q.X + 20f, y);
        Idle(gui, panels, q.X + 20f, y);
        Assert.Empty(changes);

        float padding = ImGui.GetStyle().WindowPadding.X;
        float value = left + padding + Panels.NameWidth(right - left - (padding * 2f)) + 2f;
        float? switched = null;

        for (float x = q.X + 40f; x < right && switched is null; x += 4f)
        {
            Click(gui, panels, x, y);
            Idle(gui, panels, x, y);
            if (changes.Count > 0)
            {
                switched = x;
            }
        }

        Assert.NotNull(switched);
        Assert.InRange(switched.Value, value - 1f, value + ImGui.GetFrameHeight());
    }

    /// <summary>The Srgba light color a picker test starts from.</summary>
    private const string Orange = "{\"Srgba\":{\"red\":1.0,\"green\":0.5,\"blue\":0.25,\"alpha\":1.0}}";

    /// <summary>An editor inspecting entity 2, which carries a light whose color is <see cref="Orange"/>.</summary>
    private static EditorViewModel Lit(FieldHint? hint = null)
    {
        var color = new ComponentChoice(
            "color",
            [new ChoiceVariant("Srgba", "{\"Srgba\":{\"red\":0.0,\"green\":0.0,\"blue\":0.0,\"alpha\":0.0}}")]);

        EditorViewModel editor = Editor();
        editor.Inspector.Inspect(2);
        editor.Apply(new InspectionSnapshot(
            2,
            2,
            1,
            0,
            [new EntitySnapshot(2, 2, 0, "Root 1")],
            [
                new ComponentSnapshot(
                    new ComponentId(7),
                    "DirectionalLight",
                    64,
                    true,
                    true,
                    [],
                    Hints: hint is null ? null : [hint],
                    Choices: [new ChoiceSnapshot(color, Orange)]),
            ],
            null,
            "Root 1"));
        return editor;
    }

    /// <summary>Clicks down the right of the inspector until a swatch opens its picker, and says where.</summary>
    /// <remarks>
    /// A click that opens nothing is made twice, for the reason the slider's are: one on the
    /// section's header folds it.
    /// </remarks>
    private static float Opened(GuiRuntime gui, Panels panels)
    {
        (_, float right) = InspectorEdges(panels);
        float along = right - 40f;

        for (float y = 30f; y <= 300f; y += 5f)
        {
            Click(gui, panels, along, y);
            if (panels.Picking is not null)
            {
                return y;
            }

            Idle(gui, panels, along, y);
            Click(gui, panels, along, y);
            Idle(gui, panels, along, y);
        }

        Assert.Fail("no click down the inspector opened a picker");
        return 0f;
    }

    private static bool SameJson(string left, string right)
    {
        using var a = System.Text.Json.JsonDocument.Parse(left);
        using var b = System.Text.Json.JsonDocument.Parse(right);
        return System.Text.Json.JsonElement.DeepEquals(a.RootElement, b.RootElement);
    }

    /// <summary>
    /// A color is a swatch, and a click opens its picker inside the window. A drag across its
    /// square and a click on its hue bar write at every frame, and are one entry, from the color
    /// it opened with; a click elsewhere closes it, keeping what was picked. Opened again, changed
    /// and put back with Escape, it leaves no entry.
    /// </summary>
    [Fact]
    public void AColorsSwatchOpensAPickerWhoseChangesAreOneEntry()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Lit();
        var changes = new List<ChoiceChange>();
        editor.Inspector.Changed += change =>
        {
            if (change is ChoiceChange chosen)
            {
                changes.Add(chosen);
            }
        };

        var panels = new Panels(editor);
        Settle(gui, panels);
        (float left, float right) = InspectorEdges(panels);

        // One swatch, and no list of Bevy's color spaces: nothing in the inspector reads Srgba (under the bar across
        // the top, whose Sign In is above it).
        Assert.DoesNotContain(Places("S"), place => place.TopLeft.X > left && place.TopLeft.Y > ImGui.GetFrameHeight() && place.TopLeft.Y < Height - 40f);

        float row = Opened(gui, panels);

        Panels.PickerDrawing drawn = Assert.IsType<Panels.PickerDrawing>(panels.PickerDrawn);
        Assert.InRange(drawn.Swatch.Min.Y, row - 20f, row);
        Assert.InRange(drawn.Square.Min.X, 0f, Width);
        Assert.InRange(drawn.Square.Max.X, 0f, Width);
        Assert.InRange(drawn.Square.Max.Y, 0f, Height);
        Assert.Equal(4, drawn.Tracks.Count);
        Assert.Empty(drawn.Stops);

        Vector2 middle = (drawn.Square.Min + drawn.Square.Max) / 2f;
        Vector2 corner = drawn.Square.Min + new Vector2(4f, 4f);
        HoldOver(gui, panels, middle, corner);
        Frame(gui, panels, GuiInputProbe.At(corner.X, corner.Y, MouseButtons.None, MouseButtons.None, MouseButtons.Left));
        Settle(gui, panels);

        // The square's top left is no saturation and all the value: white.
        ColorPickerViewModel open = Assert.IsType<ColorPickerViewModel>(panels.Picking);
        Assert.True(open.Value > 0.9 && open.Saturation < 0.1, $"the corner picked value {open.Value} and saturation {open.Saturation}");

        // A third of the way down the hue bar is a third of the way round the wheel: green.
        Vector2 hue = new((drawn.Hue.Min.X + drawn.Hue.Max.X) / 2f, drawn.Hue.Min.Y + ((drawn.Hue.Max.Y - drawn.Hue.Min.Y) / 3f));
        Click(gui, panels, hue.X, hue.Y);
        Settle(gui, panels);
        Assert.InRange(open.Hue, 0.30, 0.37);

        Assert.True(changes.Count > 2, $"the picker wrote {changes.Count} times");
        Assert.NotNull(panels.Picking);
        Assert.Equal(1, editor.History.Count);

        Click(gui, panels, (left + right) / 2f, Height - 60f);
        Settle(gui, panels);
        Assert.Null(panels.Picking);

        ChoiceChange entry = Assert.IsType<ChoiceChange>(TakenBack(editor));
        Assert.True(SameJson(Orange, entry.Before), entry.Before);
        Assert.Equal(changes[^1].After, entry.After);
        editor.History.Redo.Execute();

        // Again, and Escape.
        string opened = changes[^1].After;
        Opened(gui, panels);
        drawn = Assert.IsType<Panels.PickerDrawing>(panels.PickerDrawn);
        Vector2 bottom = new((drawn.Square.Min.X + drawn.Square.Max.X) / 2f, drawn.Square.Max.Y - 4f);
        Click(gui, panels, bottom.X, bottom.Y);
        Assert.False(SameJson(opened, changes[^1].After), "the click in the square changed nothing");

        // The square's bottom is no value: near black.
        Assert.True(Assert.IsType<ColorPickerViewModel>(panels.Picking).Value < 0.1, "the square's bottom is not dark");

        // The swatch of the color it opened with puts that back, and the picker stays open.
        Click(gui, panels, (drawn.Was.Min.X + drawn.Was.Max.X) / 2f, (drawn.Was.Min.Y + drawn.Was.Max.Y) / 2f);
        Assert.True(SameJson(opened, changes[^1].After), changes[^1].After);
        Assert.NotNull(panels.Picking);

        Click(gui, panels, bottom.X, bottom.Y);
        Assert.False(SameJson(opened, changes[^1].After), "the second click in the square changed nothing");

        Keys(gui, panels, Key.Escape);
        Assert.Null(panels.Picking);
        Assert.True(SameJson(opened, changes[^1].After), changes[^1].After);
        Assert.Equal(1, editor.History.Count);
    }

    /// <summary>
    /// Ctrl+Z with a picker open closes it, keeping what it picked, and takes that back: the picker
    /// is not left holding a color the world no longer has.
    /// </summary>
    [Fact]
    public void CtrlZWithAPickerOpenClosesItAndTakesItBack()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Lit();
        ColorViewModel color = Assert.IsType<ColorViewModel>(Assert.Single(editor.Inspector.Components[0].Choices).Color);
        Change? undone = null;
        editor.History.Replay += (change, forward) =>
        {
            if (!forward)
            {
                undone = change;
            }
        };

        var panels = new Panels(editor);
        Settle(gui, panels);
        Opened(gui, panels);
        Panels.PickerDrawing drawn = Assert.IsType<Panels.PickerDrawing>(panels.PickerDrawn);
        Click(gui, panels, (drawn.Square.Min.X + drawn.Square.Max.X) / 2f, drawn.Square.Max.Y - 4f);
        Assert.Equal(1, editor.History.Count);

        Keys(gui, panels, GuiInputProbe.Shortcut, Key.Z);

        Assert.Null(panels.Picking);
        Assert.False(color.Editing);
        Assert.IsType<ChoiceChange>(undone);
        Assert.Equal(0, editor.History.Count);
    }

    /// <summary>
    /// A picker whose color is no longer drawn - the entity has lost the component - closes, and
    /// lets go of the color, rather than holding it against the world with nothing on screen.
    /// </summary>
    [Fact]
    public void APickerWhoseColorGoesAwayCloses()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Lit();
        ColorViewModel color = Assert.IsType<ColorViewModel>(Assert.Single(editor.Inspector.Components[0].Choices).Color);

        var panels = new Panels(editor);
        Settle(gui, panels);
        Opened(gui, panels);
        Assert.True(color.Editing);

        editor.Apply(new InspectionSnapshot(3, 2, 1, 0, [new EntitySnapshot(2, 2, 0, "Root 1")], [], null, "Root 1"));
        Settle(gui, panels);

        Assert.Null(panels.Picking);
        Assert.False(color.Editing);
    }

    /// <summary>
    /// The name column is worked out from the row to the pixel: 45% of the row less 40, and never
    /// under 120.
    /// </summary>
    [Fact]
    public void TheNameColumnIsWorkedOutFromTheRowsWidth()
    {
        Assert.Equal(120f, Panels.NameWidth(300f));
        Assert.Equal(140f, Panels.NameWidth(400f));
        Assert.Equal(410f, Panels.NameWidth(1000f));
    }

    /// <summary>
    /// The pointer resting on a row's name shows what the name does not say already: the whole of
    /// it where it is cut, what the code calls it where that is not what is written, and the
    /// field's tooltip.
    /// </summary>
    [Fact]
    public void ANamesTooltipSaysWhatTheNameDoesNot()
    {
        Assert.Null(Panels.NameTip("Speed", "Speed", null, cut: false));
        Assert.Null(Panels.NameTip("Unlit", null, null, cut: false));
        Assert.Null(Panels.NameTip("Unlit", null, string.Empty, cut: false));

        Assert.Equal("shadow_depth_bias", Panels.NameTip("Shadow Depth Bias", "shadow_depth_bias", null, cut: false));
        Assert.Equal("How far.", Panels.NameTip("Speed", "Speed", "How far.", cut: false));
        Assert.Equal("Position", Panels.NameTip("Position", null, string.Empty, cut: true));
        Assert.Equal(
            "Shadow Depth Bias\nshadow_depth_bias\nHow far.",
            Panels.NameTip("Shadow Depth Bias", "shadow_depth_bias", "How far.", cut: true));
    }

    /// <summary>An editor that takes on two components and shows each one's fields, under its name.</summary>
    private sealed class PairEditor : ComponentEditor
    {
        public override string Title => "Pair";

        public override IReadOnlyList<string> Components { get; } = ["pair_one", "pair_two"];
    }

    /// <summary>
    /// A section is headed with its component's name in words, a game's as the engine's with nothing
    /// after it, and the pointer resting on the header says what the code calls it;
    /// so is each component an editor's section holds, and each named at the bottom, what cannot be
    /// shown and what only some of those picked carry. Debug heads each as the code does.
    /// </summary>
    /// <remarks>
    /// Told apart by the underscores of the names, and by brackets, which no header has.
    /// </remarks>
    [Fact]
    public void ASectionIsHeadedInWords()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        static ComponentSnapshot Number(uint id, string name, string field) =>
            new(new ComponentId(id), name, 4, true, true, [new FieldSnapshot(field, 0, FieldKind.F32, [1])]);

        ComponentSnapshot[] both =
        [
            Number(9, "kite_line", "length"),
            Number(10, "Mover", "speed"),
            Number(11, "pair_one", "first"),
            Number(12, "pair_two", "second"),
            new(new ComponentId(13), "mesh_handle", 8, false, false, []),
        ];

        EditorViewModel editor = Editor();
        editor.Inspector.Declared = name => name == "Mover";
        editor.Inspector.Editors.Register(new PairEditor());
        editor.Inspector.Inspect(2, [4]);
        editor.Apply(new InspectionSnapshot(
            2,
            2,
            2,
            0,
            [new EntitySnapshot(2, 2, 0, "Root 1"), new EntitySnapshot(4, 4, 0, "Root 2")],
            [.. both, Number(14, "only_here", "alone")],
            null,
            "Root 1",
            Also: [new InspectionSnapshot(2, 4, 2, 0, [], both, null, "Root 2")]));

        var panels = new Panels(editor);
        Settle(gui, panels);
        (float left, _) = InspectorEdges(panels);
        ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];

        int Drawn(char letter) => AtlasGlyph.Of(face, letter)?.Places().Count ?? 0;
        int Inspected(char letter) =>
            AtlasGlyph.Of(face, letter)?.Places().Count(place => InInspector(place, left)) ?? 0;

        Assert.Equal((0, 0, 0), (Inspected('_'), Inspected('('), Inspected(')')));

        // Resting on Kite Line's header shows kite_line; on Mover's nothing, as the code calls it that too.
        (Vector2 min, Vector2 max) = Assert.NotNull(panels.PlaceOfSection("kite_line"));
        Idle(gui, panels, (min.X + max.X) / 2f, (min.Y + max.Y) / 2f);
        Assert.Equal(1, Drawn('_'));

        int ms = Drawn('M');
        (min, max) = Assert.NotNull(panels.PlaceOfSection("Mover"));
        Idle(gui, panels, (min.X + max.X) / 2f, (min.Y + max.Y) / 2f);
        Assert.Equal((0, ms), (Drawn('_'), Drawn('M')));

        // kite_line, pair_one, pair_two and mesh_handle, which all of them carry.
        editor.Inspector.Debug = true;
        Idle(gui, panels, 5f, 5f);
        Assert.Equal((4, 0), (Inspected('_'), Inspected('(')));
    }

    /// <summary>
    /// Every name in the inspector is written as words: a row's, a box's, a color's, an enum's and
    /// each of its variants' - and in Debug, as the code writes it.
    /// </summary>
    /// <remarks>
    /// Told apart by the underscores of the code's names: none in the normal view, and each of them
    /// in Debug, the list of variants opened in both.
    /// </remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryNameInTheInspectorIsWrittenAsWordsButInDebug(bool debug)
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var scaling = new ComponentChoice(
            "scaling_mode",
            [
                new ChoiceVariant("window_size", "\"window_size\""),
                new ChoiceVariant("fixed_vertical", "{\"fixed_vertical\":{\"viewport_height\":1.0}}"),
            ]);
        var color = new ComponentChoice(
            "light_color",
            [new ChoiceVariant("Srgba", "{\"Srgba\":{\"red\":0.0,\"green\":0.0,\"blue\":0.0,\"alpha\":0.0}}")]);

        EditorViewModel editor = Editor();
        editor.Inspector.Inspect(2);
        editor.Apply(new InspectionSnapshot(
            2,
            2,
            1,
            0,
            [new EntitySnapshot(2, 2, 0, "Root 1")],
            [
                new ComponentSnapshot(
                    new ComponentId(9),
                    "Lamp",
                    12,
                    true,
                    true,
                    [
                        new FieldSnapshot("shadow_depth_bias", 0, FieldKind.F32, [0.25]),
                        new FieldSnapshot("uv_offset.start_at", 4, FieldKind.F32, [0]),
                        new FieldSnapshot("uv_offset.end_at", 8, FieldKind.F32, [1]),
                    ],
                    Choices:
                    [
                        new ChoiceSnapshot(color, Orange),
                        new ChoiceSnapshot(scaling, "{\"fixed_vertical\":{\"viewport_height\":2.0}}"),
                    ]),
            ],
            null,
            "Root 1"));
        editor.Inspector.Debug = debug;

        var panels = new Panels(editor);
        Settle(gui, panels);
        (float left, _) = InspectorEdges(panels);
        ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];

        int Inspected(char letter) =>
            AtlasGlyph.Of(face, letter)?.Places().Count(place => InInspector(place, left)) ?? 0;

        // shadow_depth_bias, uv_offset, start_at, end_at, light_color, scaling_mode, fixed_vertical
        // and viewport_height.
        Assert.Equal(debug ? 9 : 0, Inspected('_'));
        Assert.Equal(debug ? 0 : 1, Inspected('B'));

        // The one x is in the variant chosen, fixed_vertical: a click on it opens the list, which
        // adds window_size and fixed_vertical.
        (Vector2 x, Vector2 xEnd) = Assert.Single(AtlasGlyph.Of(face, 'x')!.Value.Places(), place => InInspector(place, left));
        Click(gui, panels, (x.X + xEnd.X) / 2f, (x.Y + xEnd.Y) / 2f);
        Settle(gui, panels);

        Assert.Equal(debug ? 11 : 0, Inspected('_'));
        Assert.Equal(debug ? 0 : 1, Inspected('W'));
    }

    /// <summary>
    /// A child's parent, in Debug, is the name its row in the hierarchy has, not the number the engine
    /// knows it by: the Q of Quill is drawn in the Inspector, and nothing else there has one.
    /// </summary>
    [Fact]
    public void AParentIsShownByItsName()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        editor.Inspector.Inspect(2);
        editor.Apply(new InspectionSnapshot(
            2,
            2,
            2,
            0,
            [new EntitySnapshot(3, 3, 0, "Quill"), new EntitySnapshot(2, 2, 0, "Root 1", 3)],
            [
                new ComponentSnapshot(
                    new ComponentId(9),
                    "ChildOf",
                    8,
                    true,
                    true,
                    [new FieldSnapshot("0", 0, FieldKind.Entity, [FieldValue.Whole(3UL)])]),
            ],
            null,
            "Root 1"));
        editor.Inspector.Debug = true;

        var panels = new Panels(editor);
        Settle(gui, panels);
        (float left, _) = InspectorEdges(panels);
        ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];

        Assert.Equal(1, AtlasGlyph.Of(face, 'Q')?.Places().Count(place => InInspector(place, left)) ?? 0);
    }

    /// <summary>
    /// A camera's section is its projection's list, then Field of View, then Clipping Planes with
    /// Near above Far, then the rest of the camera as it was; made orthographic from the list, at a
    /// Size of 5, Size is where Field of View was. The list open holds the projection.
    /// </summary>
    /// <remarks>
    /// Told apart by letters only one row has: the V of Field of View, the z of Size, the N of Near,
    /// the F of Field of View and of Far, and the W of the camera's MSAA Writeback; the list is
    /// opened by the v of Perspective, and Orthographic is picked by its O.
    /// </remarks>
    [Fact]
    public void ACamerasSectionShowsItsProjectionFirst()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var projections = new ComponentChoice(
            string.Empty,
            [
                new ChoiceVariant("Perspective", """{"Perspective":{"fov":0.7853982,"aspect_ratio":1.0,"near":0.1,"far":1000.0}}"""),
                new ChoiceVariant(
                    "Orthographic",
                    """{"Orthographic":{"near":0.0,"far":1000.0,"viewport_origin":[0.5,0.5],"scaling_mode":"WindowSize","scale":1.0,"area":{"min":[-1.0,-1.0],"max":[1.0,1.0]}}}"""),
            ]);

        EditorViewModel editor = Editor();
        editor.Inspector.Inspect(2);
        editor.Apply(new InspectionSnapshot(
            2,
            2,
            1,
            0,
            [new EntitySnapshot(2, 2, 0, "Root 1")],
            [
                new ComponentSnapshot(new ComponentId(3), "Camera", 4, true, true, [new FieldSnapshot("msaa_writeback", 0, FieldKind.F32, [1])]),
                new ComponentSnapshot(new ComponentId(4), "Camera3d", 0, true, true, []),
                new ComponentSnapshot(
                    new ComponentId(5),
                    "Projection",
                    48,
                    false,
                    true,
                    [],
                    Choices: [new ChoiceSnapshot(projections, """{"Perspective":{"fov":0.7853982,"aspect_ratio":1.6,"near":0.1,"far":1000.0}}""")]),
            ],
            null,
            "Root 1"));

        var changes = new List<Change>();
        editor.Inspector.Changed += changes.Add;

        var panels = new Panels(editor);
        Settle(gui, panels);
        (float left, _) = InspectorEdges(panels);
        ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];

        IEnumerable<(Vector2 TopLeft, Vector2 BottomRight)> Inspected(char letter) =>
            AtlasGlyph.Of(face, letter)?.Places().Where(place => InInspector(place, left)) ?? [];

        ProjectionRow row = Assert.IsType<ProjectionRow>(Assert.Single(editor.Inspector.Sections).Rows?[0]);
        Assert.Equal((1, 0, 1, 2, 1), (Inspected('V').Count(), Inspected('z').Count(), Inspected('N').Count(), Inspected('F').Count(), Inspected('W').Count()));

        (Vector2 v, Vector2 vEnd) = Assert.Single(Inspected('v'));
        Click(gui, panels, (v.X + vEnd.X) / 2f, (v.Y + vEnd.Y) / 2f);
        Settle(gui, panels);
        Assert.True(row.Editing, "the list open holds the projection");

        (Vector2 o, Vector2 oEnd) = Assert.Single(Inspected('O'));
        Click(gui, panels, (o.X + oEnd.X) / 2f, (o.Y + oEnd.Y) / 2f);
        Settle(gui, panels);

        ChoiceChange chosen = Assert.IsType<ChoiceChange>(Assert.Single(changes));
        Assert.Contains("\"scaling_mode\":{\"FixedVertical\":{\"viewport_height\":10}}", chosen.After, StringComparison.Ordinal);
        Assert.Equal((0, 1, 1, 1, 1), (Inspected('V').Count(), Inspected('z').Count(), Inspected('N').Count(), Inspected('F').Count(), Inspected('W').Count()));
        Assert.False(row.Editing, "the list closed lets the projection go");
    }

    /// <summary>A surface's Tiling and Offset are under its texture slots, which they lay on the mesh, and its UV1 Textures under them.</summary>
    [Fact]
    public void ASurfacesTilingAndOffsetAreUnderItsTextureSlots()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];

        EditorViewModel editor = Editor();
        editor.Inspector.Inspect(2);
        editor.Apply(new InspectionSnapshot(
            2,
            2,
            1,
            0,
            [new EntitySnapshot(2, 2, 0, "Root 1")],
            [],
            new MaterialSnapshot(
                new MaterialId(2UL << 56),
                string.Empty,
                AssetState.NotLoaded,
                true,
                MaterialSpec.Default,
                [new TextureSnapshot("base_color_texture", Assets.None, string.Empty)]),
            "Root 1"));

        var panels = new Panels(editor);
        Settle(gui, panels);
        (float left, _) = InspectorEdges(panels);
        IEnumerable<Vector2> Tops(char letter) => AtlasGlyph.Of(face, letter)!.Value.Places().Where(place => InInspector(place, left)).Select(place => place.TopLeft);

        // The V of UV1 Textures, the last row, the lower V of it and Vertex Colors; above it the x of Base
        // Color Texture, the slot; the g of Tiling below it, lower than Roughness's; the s of Offset lower still.
        float uv1 = Tops('V').Max(top => top.Y);
        float Lowest(char letter) => Tops(letter).Where(top => top.Y < uv1).Max(top => top.Y);
        Assert.True(Lowest('g') > Lowest('x'), "Tiling under the slot");
        Assert.True(Lowest('s') > Lowest('g'), "Offset under Tiling");
        Assert.True(uv1 > Lowest('s'), "UV1 Textures under Offset");
    }

    /// <summary>
    /// A surface's numbers and its texture slots are named as words too, and a slot says what the
    /// engine calls it when the pointer rests on it.
    /// </summary>
    [Fact]
    public void ASurfacesNamesAreWrittenAsWords()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];

        EditorViewModel editor = Editor();
        editor.Inspector.Inspect(2);
        editor.Apply(new InspectionSnapshot(
            2,
            2,
            1,
            0,
            [new EntitySnapshot(2, 2, 0, "Root 1")],
            [],
            new MaterialSnapshot(
                new MaterialId(2UL << 56),
                string.Empty,
                AssetState.NotLoaded,
                true,
                MaterialSpec.Default,
                [new TextureSnapshot("base_color_texture", Assets.None, string.Empty)]),
            "Root 1"));

        var panels = new Panels(editor);
        Settle(gui, panels);
        (float left, _) = InspectorEdges(panels);

        List<(Vector2 TopLeft, Vector2 BottomRight)> Inspected(char letter) =>
            [.. AtlasGlyph.Of(face, letter)?.Places().Where(place => InInspector(place, left)) ?? []];

        // perceptual_roughness is Perceptual Roughness, and the slot Base Color Texture, the middle of its
        // x, Vertex Colors' above it and UV1 Textures' below.
        Assert.Empty(Inspected('_'));
        Assert.Single(Inspected('P'));

        Assert.Equal(3, Inspected('x').Count);
        (Vector2 x, Vector2 xEnd) = Inspected('x').OrderBy(place => place.TopLeft.Y).ElementAt(1);
        Idle(gui, panels, (x.X + xEnd.X) / 2f, (x.Y + xEnd.Y) / 2f);
        Assert.Equal(2, AtlasGlyph.Of(face, '_')!.Value.Places().Count);
    }

    /// <summary>
    /// A name written as words says what the code calls it when the pointer rests on it: a number's,
    /// a switch's, an enum's, a color's, and the one each of the transform's rows stands for. A
    /// box's own says its label in words.
    /// </summary>
    [Fact]
    public void ANameSaysWhatTheCodeCallsItWhenThePointerRestsOnIt()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        ImFontPtr face = ImGui.GetIO().Fonts.Fonts[0];

        int Drawn(char letter) => AtlasGlyph.Of(face, letter)?.Places().Count ?? 0;

        var scaling = new ComponentChoice(
            "scaling_mode",
            [new ChoiceVariant("Fixed", "{\"Fixed\":{\"viewport_height\":1.0}}")]);
        var color = new ComponentChoice(
            "light_color",
            [new ChoiceVariant("Srgba", "{\"Srgba\":{\"red\":0.0,\"green\":0.0,\"blue\":0.0,\"alpha\":0.0}}")]);

        EditorViewModel editor = Editor();
        editor.Inspector.Inspect(2);
        editor.Apply(new InspectionSnapshot(
            2,
            2,
            1,
            0,
            [new EntitySnapshot(2, 2, 0, "Root 1")],
            [
                new ComponentSnapshot(
                    new ComponentId(9),
                    "Wobble",
                    16,
                    true,
                    true,
                    [
                        new FieldSnapshot("shadow_depth_bias", 0, FieldKind.F32, [0.25]),
                        new FieldSnapshot("keeps_quiet", 4, FieldKind.Bool, [1]),
                        new FieldSnapshot("uv_offset.start_at", 8, FieldKind.F32, [7]),
                        new FieldSnapshot("uv_offset.end_at", 12, FieldKind.F32, [1]),
                    ],
                    Choices:
                    [
                        new ChoiceSnapshot(scaling, "{\"Fixed\":{\"viewport_height\":2.0}}"),
                        new ChoiceSnapshot(color, Orange),
                    ]),
            ],
            null,
            "Root 1"));

        var panels = new Panels(editor);
        Settle(gui, panels);
        (float left, _) = InspectorEdges(panels);
        Assert.Equal(0, Drawn('_'));

        // Under the header, whose Layer has an L of its own.
        float below = Assert.NotNull(panels.PlaceOfInspectorItem("entity-layer")).Max.Y;

        void RestOn(char letter)
        {
            (Vector2 at, Vector2 end) = Assert.Single(AtlasGlyph.Of(face, letter)!.Value.Places(), place => place.TopLeft.X > left && place.TopLeft.Y > below);
            Idle(gui, panels, (at.X + end.X) / 2f, (at.Y + end.Y) / 2f);
        }

        // Shadow Depth Bias, Keeps Quiet, Scaling Mode and Light Color.
        foreach ((char letter, int underscores) in new[] { ('B', 2), ('Q', 1), ('M', 1), ('L', 1) })
        {
            RestOn(letter);
            Assert.Equal((letter, underscores), (letter, Drawn('_')));
        }

        // The box holding 7 is Start At's, in the Uv Offset struct, opened by its U.
        (Vector2 u, Vector2 uEnd) = Assert.Single(AtlasGlyph.Of(face, 'U')!.Value.Places(), place => InInspector(place, left));
        Click(gui, panels, (u.X + uEnd.X) / 2f, (u.Y + uEnd.Y) / 2f);
        Settle(gui, panels);
        int capitals = Drawn('A');
        RestOn('7');
        Assert.Equal((0, capitals + 1), (Drawn('_'), Drawn('A')));

        // A name too long for its column is cut before Diffuse, and says all of itself above what
        // the code calls it.
        editor = HoldingOne(new FieldSnapshot("affects_lightmapped_mesh_diffuse", 0, FieldKind.F32, [0.25]));
        panels = new Panels(editor);
        Settle(gui, panels);
        int ds = Drawn('D');

        RestOn('L');
        Assert.Equal((3, ds + 1), (Drawn('_'), Drawn('D')));

        // Position is the transform's translation, and Rotation its rotation.
        editor = Editor();
        editor.Inspector.Inspect(2);
        editor.Apply(new InspectionSnapshot(
            2,
            2,
            1,
            0,
            [new EntitySnapshot(2, 2, 0, "Root 1")],
            [
                new ComponentSnapshot(
                    new ComponentId(7),
                    "Transform",
                    40,
                    true,
                    true,
                    [
                        new FieldSnapshot("rotation.x", 0, FieldKind.F32, [0]),
                        new FieldSnapshot("rotation.y", 4, FieldKind.F32, [0]),
                        new FieldSnapshot("rotation.z", 8, FieldKind.F32, [0]),
                        new FieldSnapshot("rotation.w", 12, FieldKind.F32, [1]),
                        new FieldSnapshot("translation.x", 16, FieldKind.F32, [0]),
                        new FieldSnapshot("translation.y", 20, FieldKind.F32, [0]),
                        new FieldSnapshot("translation.z", 24, FieldKind.F32, [0]),
                        new FieldSnapshot("scale.x", 28, FieldKind.F32, [1]),
                        new FieldSnapshot("scale.y", 32, FieldKind.F32, [1]),
                        new FieldSnapshot("scale.z", 36, FieldKind.F32, [1]),
                    ]),
            ],
            null,
            "Root 1"));

        panels = new Panels(editor);
        Settle(gui, panels);
        left = InspectorEdges(panels).Left;
        int ls = Drawn('l');
        int rs = Drawn('r');

        (Vector2 p, Vector2 pEnd) = Assert.Single(AtlasGlyph.Of(face, 'P')!.Value.Places(), place => InInspector(place, left));
        Idle(gui, panels, (p.X + pEnd.X) / 2f, (p.Y + pEnd.Y) / 2f);
        Assert.Equal((ls + 1, rs + 1), (Drawn('l'), Drawn('r')));

        // The lowest R in the inspector is Rotation's; the entity's name, Root 1, is above it.
        (Vector2 r, Vector2 rEnd) = AtlasGlyph.Of(face, 'R')!.Value.Places().Where(place => InInspector(place, left)).MaxBy(place => place.TopLeft.Y);
        Idle(gui, panels, (r.X + rEnd.X) / 2f, (r.Y + rEnd.Y) / 2f);
        Assert.Equal((ls, rs + 1), (Drawn('l'), Drawn('r')));
    }

    /// <summary>
    /// A number is written no longer than it needs: four is <c>4</c>, not <c>4.000000</c>, so three
    /// boxes fit beside their names.
    /// </summary>
    [Fact]
    public void ANumberIsWrittenNoLongerThanItNeeds()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var panels = new Panels(HoldingOne(new FieldSnapshot("Height", 0, FieldKind.F32, [4])));
        Settle(gui, panels);
        (float left, _) = InspectorEdges(panels);

        Assert.Contains(Places("4"), place => place.TopLeft.X > left && place.TopLeft.Y < Height - 40f);
        Assert.DoesNotContain(Places("."), place => place.TopLeft.X > left && place.TopLeft.Y < Height - 40f);
    }

    /// <summary>
    /// An HDR color's picker has five swatches under its intensity, and a click on +1 doubles its
    /// light.
    /// </summary>
    [Fact]
    public void AnHdrColorsStopsStepItsIntensity()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Lit(new FieldHint("color") { Color = new FieldColor(false, true) });
        ColorViewModel color = Assert.IsType<ColorViewModel>(Assert.Single(editor.Inspector.Components[0].Choices).Color);

        var panels = new Panels(editor);
        Settle(gui, panels);
        Opened(gui, panels);

        Panels.PickerDrawing drawn = Assert.IsType<Panels.PickerDrawing>(panels.PickerDrawn);
        Assert.Equal(3, drawn.Tracks.Count);
        Assert.Equal(5, drawn.Stops.Count);

        double red = color.Value.R;
        (Vector2 min, Vector2 max) = drawn.Stops[3];
        Click(gui, panels, (min.X + max.X) / 2f, (min.Y + max.Y) / 2f);

        Assert.Equal(red * 2, color.Value.R, 5);
        Assert.Equal(1, Assert.IsType<ColorPickerViewModel>(panels.Picking).Intensity, 9);
    }

    /// <summary>A third of a second with the pointer still, which is longer than a double click.</summary>
    private static void Idle(GuiRuntime gui, Panels panels, float x, float y)
    {
        for (int frame = 0; frame < 20; frame++)
        {
            Frame(gui, panels, GuiInputProbe.At(x, y));
        }
    }

    /// <summary>Where the inspector's header row can be looked for: its left and right edges.</summary>
    /// <remarks>
    /// The inspector is docked down the right, from the scene's right-hand edge to the window's.
    /// Its header row is under its tab, which is under the menu bar; the tests scan down from the
    /// top for it, for the reason the others scan.
    /// </remarks>
    private static (float Left, float Right) InspectorEdges(Panels panels)
    {
        (_, float x, _, float wide, _) = Assert.IsType<(uint, float, float, float, float)>(panels.Scene);
        return (x + wide, Width);
    }

    /// <summary>
    /// Whether a glyph is drawn in the Inspector: right of its left edge, under the bar across the top and over the
    /// line along the bottom, 26 pixels tall, whose right ends hold the Build Profile picked and the account.
    /// </summary>
    private static bool InInspector((Vector2 TopLeft, Vector2 BottomRight) place, float left) =>
        place.TopLeft.X > left && place.TopLeft.Y > ImGui.GetFrameHeight() && place.TopLeft.Y < Height - 26f;

    /// <summary>The checkbox at the start of the inspector's header switches the entity off.</summary>
    [Fact]
    public void TheHeadersCheckboxSwitchesTheEntityOff()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Inspecting();
        var changes = new List<Change>();
        editor.Inspector.Changed += changes.Add;

        var panels = new Panels(editor);
        Settle(gui, panels);
        (float left, _) = InspectorEdges(panels);

        for (float y = 30f; y <= 110f && changes.Count == 0; y += 4f)
        {
            Click(gui, panels, left + 18f, y);
        }

        Assert.Equal(new ActiveChange(2, true, false), Assert.Single(changes));
    }

    /// <summary>
    /// Typing in the header's name field and pressing Enter renames the entity, once, with what
    /// was typed.
    /// </summary>
    [Fact]
    public void TypingANameInTheHeaderRenamesTheEntity()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Inspecting();
        var changes = new List<Change>();
        editor.Inspector.Changed += changes.Add;

        var panels = new Panels(editor);
        Settle(gui, panels);
        (float left, float right) = InspectorEdges(panels);
        float across = (left + right) / 2f;

        for (float y = 30f; y <= 110f && !editor.Inspector.EntityHeader.NameEditing; y += 4f)
        {
            Click(gui, panels, across, y);
        }

        Assert.True(editor.Inspector.EntityHeader.NameEditing, "no click down the header landed in the name field");

        // Everything already there selected and replaced, as a person would: Ctrl+A, then the name.
        KeyEvent[] selectAll = [new(GuiInputProbe.Shortcut, true), new(Key.A, true), new(Key.A, false), new(GuiInputProbe.Shortcut, false)];
        gui.BeginFrame(1f / 60f, Width, Height, GuiInputProbe.At(across, 0f), default, selectAll);
        panels.Draw(false);
        gui.EndFrame();

        uint[] typed = [.. "Crate".Select(letter => (uint)letter)];
        gui.BeginFrame(1f / 60f, Width, Height, GuiInputProbe.At(across, 0f), typed);
        panels.Draw(false);
        gui.EndFrame();
        Assert.Empty(changes);

        Press(gui, panels, Key.Enter);

        Assert.Equal(new NameChange(2, "Root 1", "Crate"), Assert.Single(changes));
    }

    /// <summary>
    /// The Debug toggle at the end of the header shows everything the entity carries, and is kept
    /// with the layout.
    /// </summary>
    [Fact]
    public void TheDebugToggleIsKeptWithTheLayout()
    {
        string folder = Path.Combine(Path.GetTempPath(), "abyss-panels-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "layout.ini");

        try
        {
            EditorViewModel editor = Inspecting();
            var first = new Panels(editor);

            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, first))
            {
                Settle(gui, first);
                (_, float right) = InspectorEdges(first);

                for (float y = 30f; y <= 110f && !editor.Inspector.Debug; y += 4f)
                {
                    Click(gui, first, right - 30f, y);
                }

                Assert.True(editor.Inspector.Debug, "nothing at the end of the header switched to Debug");
                Settle(gui, first);
            }

            Assert.Contains("InspectorDebug=1", File.ReadAllLines(file));

            EditorViewModel after = Editor();
            using (World world = Painting())
            using (GuiRuntime gui = Remembering(world, file, new Panels(after)))
            {
                Assert.True(after.Inspector.Debug);
            }
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
