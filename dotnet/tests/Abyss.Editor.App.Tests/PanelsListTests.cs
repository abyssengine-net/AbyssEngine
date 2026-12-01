using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>A C# component's enum and fixed list in the inspector.</summary>
public sealed partial class PanelsTests
{
    /// <summary>A body with an enum and a list of two points, the list with room for three.</summary>
    private static ComponentSnapshot ListedBody() => new(
        new ComponentId(12),
        "Body",
        40,
        true,
        true,
        [
            new FieldSnapshot("Kind", 0, FieldKind.I32, [0]),
            new FieldSnapshot("Points.Count", 8, FieldKind.I32, [2]),
            .. Enumerable.Range(0, 3).SelectMany(at => new[]
            {
                new FieldSnapshot($"Points[{at}].X", 12 + (at * 8), FieldKind.F32, [at < 2 ? at + 1 : 0]),
                new FieldSnapshot($"Points[{at}].Y", 16 + (at * 8), FieldKind.F32, [0]),
            }),
        ],
        Hints:
        [
            new FieldHint("Kind") { Choices = [new FieldChoice("Static", 0), new FieldChoice("Dynamic", 4)] },
            new FieldHint("Points") { List = 3 },
        ]);

    /// <summary>
    /// A fixed list is its size, + and -, and a row for each item it holds; a size typed is the
    /// list's only as Enter lets the box go, one change; and an enum is a list of its values' names,
    /// one picked one change.
    /// </summary>
    [Fact]
    public void AListsSizeIsTypedAndAnEnumIsPickedByName()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        EditorViewModel editor = Editor();
        editor.Select(2);
        List<EntitySnapshot> tree = Tree();
        editor.Apply(new InspectionSnapshot(2, 2, tree.Count, 0, tree, [ListedBody()]));
        var changes = new List<Change>();
        editor.Inspector.Changed += changes.Add;
        var panels = new Panels(editor);
        Settle(gui, panels);

        Assert.NotNull(panels.PlaceOfInspectorItem("list:Points"));
        Assert.NotNull(panels.PlaceOfInspectorItem("list:Points:add"));
        Assert.NotNull(panels.PlaceOfInspectorItem("list:Points:remove"));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("list:Points:size"))));
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.A);
        Type(gui, panels, "3");
        Assert.Empty(changes);
        Press(gui, panels, Key.Enter);
        ManyChange resized = Assert.IsType<ManyChange>(Assert.Single(changes));
        Assert.Equal("Body.Points", resized.Title);
        Assert.Equal(3, editor.Inspector.Components[0].ListNamed("Points")!.Count);

        changes.Clear();
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("choice:Kind"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("choice:Kind:Dynamic"))));
        FieldChange picked = Assert.IsType<FieldChange>(Assert.Single(changes));
        Assert.Equal(FieldValue.Whole(4L), picked.After.Value);
    }
    /// <summary>
    /// Each item of a fixed list has a handle and a cross: its handle dragged past the next item moves
    /// it there, and its cross takes it out, those after it moving down; each one change.
    /// </summary>
    [Fact]
    public void AListsItemIsMovedByItsHandleAndTakenOutByItsCross()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        EditorViewModel editor = Editor();
        editor.Select(2);
        List<EntitySnapshot> tree = Tree();
        editor.Apply(new InspectionSnapshot(2, 2, tree.Count, 0, tree, [ListedBody()]));
        var changes = new List<Change>();
        editor.Inspector.Changed += changes.Add;
        var panels = new Panels(editor);
        Settle(gui, panels);
        FieldListViewModel points = editor.Inspector.Components[0].ListNamed("Points")!;
        double[] Xs() => [.. Enumerable.Range(0, points.Count!.Value).Select(at => points.Item(at)!.Values[0].Value)];
        Assert.Equal([1d, 2d], Xs());

        Vector2 first = Center(Assert.NotNull(panels.PlaceOfInspectorItem("list:Points:0:handle")));
        Vector2 second = Center(Assert.NotNull(panels.PlaceOfInspectorItem("list:Points:1:handle")));
        DragRow(gui, panels, first, second + new Vector2(0f, 4f));
        Assert.Equal("Body.Points", Assert.IsType<ManyChange>(Assert.Single(changes)).Title);
        Assert.Equal([2d, 1d], Xs());

        changes.Clear();
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("list:Points:0:remove"))));
        Assert.Equal("Body.Points", Assert.IsType<ManyChange>(Assert.Single(changes)).Title);
        Assert.Equal([1d], Xs());
    }

    /// <summary>A list component holding two stops, as the engine's capture shows one.</summary>
    private static ComponentSnapshot ListedStops() => new(
        new ComponentId(13),
        "Stops",
        24,
        true,
        true,
        [
            new FieldSnapshot("Items.Count", ComponentSnapshot.ListCountOffset, FieldKind.I32, [2]),
            .. Enumerable.Range(0, 2).SelectMany(at => new[]
            {
                new FieldSnapshot($"Items[{at}].Wait", at * 8, FieldKind.F32, [at + 1]),
                new FieldSnapshot($"Items[{at}].Steps", (at * 8) + 4, FieldKind.I32, [0]),
            }),
        ],
        Hints: [new FieldHint("Items") { List = 1 << 20 }])
    {
        List = true,
    };

    /// <summary>
    /// A list component is one list, Items, its size, + and -, and an element for each item it holds;
    /// + sizes it one up, which the engine does, one change of its count.
    /// </summary>
    [Fact]
    public void AListComponentIsItsItemsSizedByPlus()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        EditorViewModel editor = Editor();
        editor.Select(2);
        List<EntitySnapshot> tree = Tree();
        editor.Apply(new InspectionSnapshot(2, 2, tree.Count, 0, tree, [ListedStops()]));
        var changes = new List<Change>();
        editor.Inspector.Changed += changes.Add;
        var panels = new Panels(editor);
        Settle(gui, panels);

        Assert.NotNull(panels.PlaceOfInspectorItem("list:Items"));
        Assert.NotNull(panels.PlaceOfInspectorItem("list:Items:size"));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("list:Items:add"))));
        FieldChange grown = Assert.IsType<FieldChange>(Assert.Single(changes));
        Assert.Equal((ComponentSnapshot.ListCountOffset, FieldValue.Whole(3L)), (grown.After.Offset, grown.After.Value));
        Assert.Equal("Stops.Items", grown.Name);
    }
}
