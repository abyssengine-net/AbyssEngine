using System.Globalization;
using System.Text.Json;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Several entities edited at once in the inspector: what they all carry, a dash where they differ,
/// and every edit made to each of them by its own values, as one change.
/// </summary>
public sealed class SeveralPickedTests
{
    private const ulong A = 1;
    private const ulong B = 2;
    private const ulong C = 3;

    private static readonly ComponentChoice Shown = new(
        string.Empty,
        [new ChoiceVariant("Inherited", "\"Inherited\""), new ChoiceVariant("Hidden", "\"Hidden\""), new ChoiceVariant("Visible", "\"Visible\"")]);

    private static readonly ComponentChoice Color = new(
        "color",
        [new ChoiceVariant("Srgba", "{\"Srgba\":{\"red\":0.0,\"green\":0.0,\"blue\":0.0,\"alpha\":0.0}}")]);

    private static readonly ComponentChoice Projections = new(
        string.Empty,
        [
            new ChoiceVariant(
                "Perspective",
                """{"Perspective":{"fov":0.7853982,"aspect_ratio":1.0,"near":0.1,"far":1000.0}}"""),
            new ChoiceVariant(
                "Orthographic",
                """{"Orthographic":{"near":0.0,"far":1000.0,"viewport_origin":[0.5,0.5],"scaling_mode":"WindowSize","scale":1.0,"area":{"min":[-1.0,-1.0],"max":[1.0,1.0]}}}"""),
        ]);

    private static ComponentSnapshot Thing(double amount) =>
        Snapshots.Described(7, "Thing", 8, Snapshots.Field("amount", 0, amount));

    private static ComponentSnapshot Other() => Snapshots.Described(8, "Other", 4, Snapshots.Field("x", 0, 0));

    private static ComponentSnapshot Extra() => Snapshots.Described(9, "Extra", 4, Snapshots.Field("y", 0, 0));

    private static ComponentSnapshot Visibility(string value) =>
        Snapshots.Undescribed(6, "Visibility", 1) with { Choices = [new ChoiceSnapshot(Shown, value)] };

    private static ComponentSnapshot Light(double red) =>
        Snapshots.Described(11, "PointLight", 64, Snapshots.Field("intensity", 0, 1000)) with
        {
            Choices = [new ChoiceSnapshot(Color, "{\"Srgba\":{\"red\":" + red.ToString("0.0###", CultureInfo.InvariantCulture) + ",\"green\":1.0,\"blue\":1.0,\"alpha\":1.0}}")],
        };

    private static ComponentSnapshot Transform((double X, double Y, double Z, double W) rotation) =>
        Snapshots.Described(
            10,
            "Transform",
            40,
            Snapshots.Field("rotation.x", 0, (float)rotation.X),
            Snapshots.Field("rotation.y", 4, (float)rotation.Y),
            Snapshots.Field("rotation.z", 8, (float)rotation.Z),
            Snapshots.Field("rotation.w", 12, (float)rotation.W),
            Snapshots.Field("translation.x", 16, 0),
            Snapshots.Field("translation.y", 20, 0),
            Snapshots.Field("translation.z", 24, 0),
            Snapshots.Field("scale.x", 28, 1),
            Snapshots.Field("scale.y", 32, 1),
            Snapshots.Field("scale.z", 36, 1));

    private static ComponentSnapshot[] Camera(string projection) =>
    [
        Snapshots.Described(3, "Camera", 16, Snapshots.Field("order", 0, 0, FieldKind.I64)) with { Required = true, RequiredBy = ["Camera3d"] },
        Snapshots.Described(4, "Camera3d", 0),
        Snapshots.Undescribed(5, "Projection", 48) with
        {
            Choices = [new ChoiceSnapshot(Projections, projection)],
            ComputedFields = ["Perspective.aspect_ratio", "Orthographic.area"],
            Required = true,
            RequiredBy = ["Camera3d"],
        },
    ];

    /// <summary>
    /// A capture of <paramref name="selected"/>, the one picked last, and of each other picked,
    /// carrying what it carries.
    /// </summary>
    private static InspectionSnapshot Capture(
        long sequence,
        ulong selected,
        ComponentSnapshot[] components,
        params (ulong Entity, ComponentSnapshot[] Components)[] others) =>
        Snapshots.Of(sequence, [Snapshots.Entity(1), Snapshots.Entity(2), Snapshots.Entity(3)], selected: selected, components: components) with
        {
            Also = [.. others.Select(other => new InspectionSnapshot(sequence, other.Entity, 3, 0, [], other.Components))],
        };

    /// <summary>An inspector showing <see cref="A"/>, picked last, with <paramref name="others"/>, as captured.</summary>
    private static InspectorViewModel Picking(
        ComponentSnapshot[] components,
        params (ulong Entity, ComponentSnapshot[] Components)[] others)
    {
        var inspector = new InspectorViewModel();
        inspector.Inspect(A, [.. others.Select(other => other.Entity)]);
        inspector.Apply(Capture(1, A, components, others));
        return inspector;
    }

    private static FieldValueViewModel Amount(InspectorViewModel inspector) =>
        inspector.Components.Single(component => component.Name == "Thing").Fields[0].Values[0];

    private static ChoiceViewModel Choice(InspectorViewModel inspector, string component) =>
        Assert.Single(inspector.Components.Single(each => each.Name == component).Choices);

    private static double Number(string json, string variant, string part) =>
        JsonDocument.Parse(json).RootElement.GetProperty(variant).GetProperty(part).GetDouble();

    /// <summary>
    /// The sections every one of them has are shown, nothing until each is captured, and what only
    /// some carry is named instead; one of them picked alone again shows all of its own.
    /// </summary>
    [Fact]
    public void WhatTheyAllCarryIsShownAndTheRestIsNamed()
    {
        var inspector = new InspectorViewModel();
        Assert.True(inspector.Inspect(A, [B]));
        Assert.Equal((A, 2), (inspector.Entity, inspector.Several));
        Assert.Empty(inspector.Sections);

        ComponentSnapshot handle = Snapshots.Undescribed(12, "Handle", 8);
        inspector.Apply(Capture(1, A, [Thing(1), Other(), handle], (B, [Thing(1), Extra(), handle])));

        Assert.Equal(["Thing"], inspector.Sections.Select(section => section.Title));
        Assert.Equal(["Other", "Extra"], inspector.Partial);
        Assert.Equal(["Handle"], inspector.Unshown);
        Assert.Equal(["Thing", "Handle"], inspector.Common.Select(component => component.Name));
        Assert.Equal("2 entities, 2 components they all carry", inspector.Header);

        inspector.Apply(Capture(2, A, [Thing(1), Other(), handle], (B, [Thing(1), Extra()])));
        Assert.Empty(inspector.Unshown);
        Assert.Equal(["Other", "Extra", "Handle"], inspector.Partial);

        Assert.True(inspector.Inspect(A));
        Assert.Equal(["Thing", "Other"], inspector.Sections.Select(section => section.Title));
        Assert.Equal(["Handle"], inspector.Unshown);
        Assert.Empty(inspector.Partial);
        Assert.Equal(0, inspector.Several);
    }

    /// <summary>
    /// A capture taken before the others were picked shows none of them and says nothing about the
    /// rest: there is nothing yet to say they have in common.
    /// </summary>
    [Fact]
    public void NothingIsSharedUntilEachOfThemIsCaptured()
    {
        var inspector = new InspectorViewModel();
        inspector.Inspect(A, [B]);

        inspector.Apply(Capture(1, A, [Thing(1)]));
        Assert.Empty(inspector.Sections);
        Assert.Empty(inspector.Partial);

        inspector.Apply(Capture(2, A, [Thing(1)], (B, [Thing(1)])));
        Assert.Equal(["Thing"], inspector.Sections.Select(section => section.Title));
    }

    /// <summary>One of them captured carrying nothing the panel shows leaves nothing shared, and says so.</summary>
    [Fact]
    public void OneCarryingNothingLeavesNothingShared()
    {
        var inspector = new InspectorViewModel();
        inspector.Inspect(A, [B]);
        inspector.Apply(Capture(1, A, [Thing(1)]));

        inspector.Apply(Capture(2, A, [Thing(1)], (B, [])));

        Assert.Empty(inspector.Sections);
        Assert.Equal(["Thing"], inspector.Partial);
    }

    /// <summary>
    /// Letting go of one of them keeps what the rest share on screen, with no capture needed: the
    /// others' inspectors are kept, captured as they were.
    /// </summary>
    [Fact]
    public void LettingGoOfOneKeepsWhatTheRestShare()
    {
        var inspector = new InspectorViewModel();
        inspector.Inspect(A, [B, C]);
        inspector.Apply(Capture(1, A, [Thing(1)], (B, [Thing(2)]), (C, [])));
        Assert.Empty(inspector.Sections);

        inspector.Inspect(A, [B]);

        Assert.Equal(["Thing"], inspector.Sections.Select(section => section.Title));
        Assert.True(Amount(inspector).Mixed);
    }

    /// <summary>
    /// An editor's section whose rows could not be built on one of them - a camera with no
    /// projection Bevy's list names - is not theirs to edit together, and is said to be on only
    /// some.
    /// </summary>
    [Fact]
    public void ASectionBuiltDifferentlyOnOneIsNotShared()
    {
        var custom = new ComponentChoice(string.Empty, [new ChoiceVariant("Custom", null)]);
        ComponentSnapshot[] odd =
        [
            .. Camera("""{"Perspective":{"fov":0.7853982,"aspect_ratio":1.0,"near":0.1,"far":1000.0}}""").Where(component => component.Name != "Projection"),
            Snapshots.Undescribed(5, "Projection", 48) with { Choices = [new ChoiceSnapshot(custom, "{\"Custom\":{}}")] },
        ];

        InspectorViewModel inspector = Picking(
            Camera("""{"Perspective":{"fov":0.7853982,"aspect_ratio":1.0,"near":0.1,"far":1000.0}}"""),
            (B, odd));

        Assert.Empty(inspector.Sections);
        Assert.Equal(["Camera"], inspector.Partial);
    }

    /// <summary>A value is a dash while any of them holds another, and not once they agree, or one is picked alone.</summary>
    [Fact]
    public void AValueTheyDifferInIsADashUntilTheyAgree()
    {
        var inspector = new InspectorViewModel();
        inspector.Inspect(A, [B, C]);
        inspector.Apply(Capture(1, A, [Thing(1)], (B, [Thing(2)]), (C, [Thing(1)])));
        FieldValueViewModel amount = Amount(inspector);
        Assert.True(amount.Mixed);

        inspector.Apply(Capture(2, A, [Thing(1)], (B, [Thing(1)]), (C, [Thing(1)])));
        Assert.False(amount.Mixed);

        inspector.Apply(Capture(3, A, [Thing(1)], (B, [Thing(1)]), (C, [Thing(3)])));
        Assert.True(amount.Mixed);

        inspector.Inspect(A);
        Assert.False(amount.Mixed);
    }

    /// <summary>
    /// A value set is set on each of them, each keeping what it held for undo, as one change named
    /// for how many; the dash goes at once.
    /// </summary>
    [Fact]
    public void AValueSetIsSetOnEachOfThemAsOneChange()
    {
        InspectorViewModel inspector = Picking([Thing(1)], (B, [Thing(2)]));
        List<Change> changes = Changes.All(inspector);

        Amount(inspector).Value = 5;

        ManyChange many = Assert.IsType<ManyChange>(Assert.Single(changes));
        Assert.Equal("Thing.amount on 2 entities", many.Name);
        Assert.Equal(
            [(A, 1.0, 5.0), (B, 2.0, 5.0)],
            many.Changes.Cast<FieldChange>().Select(change => (change.Entity, change.Before.Value, change.After.Value)));
        Assert.False(Amount(inspector).Mixed);
    }

    /// <summary>The one drawn already holding the value, the others are still given it.</summary>
    [Fact]
    public void TheOthersAreSetWhenTheOneDrawnAlreadyHoldsIt()
    {
        InspectorViewModel inspector = Picking([Thing(5)], (B, [Thing(2)]));
        List<Change> changes = Changes.All(inspector);

        Amount(inspector).Value = 5;

        ManyChange many = Assert.IsType<ManyChange>(Assert.Single(changes));
        FieldChange only = Assert.IsType<FieldChange>(Assert.Single(many.Changes));
        Assert.Equal((B, 2.0, 5.0), (only.Entity, only.Before.Value, only.After.Value));
    }

    /// <summary>
    /// A drag across several is one entry, and undoing it puts each back where it was - those it
    /// reached only after the first frame too, which it started level with.
    /// </summary>
    [Fact]
    public void ADragOnSeveralIsOneEntryThatPutsEachBack()
    {
        InspectorViewModel inspector = Picking([Thing(1)], (B, [Thing(2)]), (C, [Thing(2)]));
        var history = new History();
        inspector.Changed += history.Record;

        FieldValueViewModel amount = Amount(inspector);
        amount.Value = 2;
        history.Hold(7);
        amount.Value = 3;
        history.Hold(7);
        amount.Value = 4;
        history.Hold(0);

        Assert.Equal(1, history.Count);
        Assert.Equal("Undo Thing.amount on 3 entities", history.UndoName);

        Change? undone = null;
        history.Replay += (change, forward) => undone = change;
        history.Undo.Execute();

        ManyChange many = Assert.IsType<ManyChange>(undone);
        Assert.Equal(
            [(A, 1.0, 4.0), (B, 2.0, 4.0), (C, 2.0, 4.0)],
            many.Changes.Cast<FieldChange>().Select(change => (change.Entity, change.Before.Value, change.After.Value)));
    }

    /// <summary>A drag on several that ends where it began leaves nothing to undo.</summary>
    [Fact]
    public void ADragOnSeveralBackToWhereItBeganIsNoEntry()
    {
        InspectorViewModel inspector = Picking([Thing(1)], (B, [Thing(1)]));
        var history = new History();
        inspector.Changed += history.Record;

        FieldValueViewModel amount = Amount(inspector);
        amount.Value = 2;
        history.Hold(7);
        amount.Value = 1;
        history.Hold(0);

        Assert.Equal(0, history.Count);
    }

    /// <summary>
    /// A change of several folds into the one before it only where one of its changes goes further
    /// with one of that one's: another value while the same control is held is an entry of its own.
    /// </summary>
    [Fact]
    public void ChangesOfSeveralFoldOnlyWhereOneGoesFurther()
    {
        static FieldChange Set(ulong entity, int offset, double from, double to) => new(
            new FieldEdit(entity, new ComponentId(7), offset, FieldKind.F32, from),
            new FieldEdit(entity, new ComponentId(7), offset, FieldKind.F32, to),
            "Thing.amount");

        var history = new History();
        history.Record(new ManyChange([Set(A, 0, 1, 2), Set(B, 0, 1, 2)], "first"));
        history.Hold(7);
        history.Record(new ManyChange([Set(A, 4, 0, 1)], "second"));

        Assert.Equal(2, history.Count);
    }

    /// <summary>
    /// An angle typed turns each of them about that axis and keeps each one's own other two; each box
    /// is a dash where they differ about its axis.
    /// </summary>
    [Fact]
    public void AnAngleTypedTurnsEachKeepingItsOwnOtherTwo()
    {
        InspectorViewModel inspector = Picking(
            [Transform(EulerAngles.ToQuaternion([0, 30, 0]))],
            (B, [Transform(EulerAngles.ToQuaternion([10, 0, 20]))]));
        AnglesRow rotation = Assert.IsType<AnglesRow>(Assert.Single(inspector.Sections).Rows?[1]);
        Assert.Equal(new[] { true, true, true }, new[] { rotation.IsMixed(0), rotation.IsMixed(1), rotation.IsMixed(2) });

        List<Change> changes = Changes.All(inspector);
        rotation.Set(0, 45);

        ManyChange many = Assert.IsType<ManyChange>(Assert.Single(changes));
        FieldsChange[] turned = [.. many.Changes.Cast<FieldsChange>()];
        Assert.Equal([A, B], turned.Select(each => each.Entity));

        (double X, double Y, double Z, double W) mine = EulerAngles.ToQuaternion([45, 30, 0]);
        (double X, double Y, double Z, double W) theirs = EulerAngles.ToQuaternion([45, 0, 20]);
        Assert.Equal([mine.X, mine.Y, mine.Z, mine.W], turned[0].After.Select(edit => edit.Value.Number), new Near(1e-4));
        Assert.Equal([theirs.X, theirs.Y, theirs.Z, theirs.W], turned[1].After.Select(edit => edit.Value.Number), new Near(1e-4));
        Assert.Equal(new[] { false, true, true }, new[] { rotation.IsMixed(0), rotation.IsMixed(1), rotation.IsMixed(2) });
    }

    /// <summary>
    /// An enum is a dash while they hold different variants, and a variant chosen reaches those
    /// holding another.
    /// </summary>
    [Fact]
    public void AVariantChosenReachesThoseHoldingAnother()
    {
        InspectorViewModel inspector = Picking([Visibility("\"Hidden\"")], (B, [Visibility("\"Visible\"")]));
        ChoiceViewModel visibility = Choice(inspector, "Visibility");
        Assert.True(visibility.Mixed);

        List<Change> changes = Changes.All(inspector);
        Assert.True(visibility.Choose("Hidden"));

        ManyChange many = Assert.IsType<ManyChange>(Assert.Single(changes));
        ChoiceChange chosen = Assert.IsType<ChoiceChange>(Assert.Single(many.Changes));
        Assert.Equal((B, "\"Visible\"", "\"Hidden\""), (chosen.Entity, chosen.Before, chosen.After));
        Assert.Equal("Visibility to Hidden on 2 entities", many.Name);
        Assert.False(visibility.Mixed);
    }

    /// <summary>
    /// A number inside a variant is set in each one's own value, the rest of which each keeps; the
    /// numbers they differ in are dashes.
    /// </summary>
    [Fact]
    public void ANumberInAVariantIsSetInEachOnesOwnValue()
    {
        InspectorViewModel inspector = Picking(
            Camera("""{"Perspective":{"fov":0.7853982,"aspect_ratio":1.0,"near":0.1,"far":1000.0}}"""),
            (B, Camera("""{"Perspective":{"fov":0.5,"aspect_ratio":1.0,"near":0.3,"far":1000.0}}""")));
        ChoiceViewModel projection = Choice(inspector, "Projection");
        Assert.False(projection.Mixed);

        FieldValueViewModel Named(string name) => projection.Fields.Single(field => field.Name == name).Values[0];
        Assert.Equal((true, true, false), (Named("fov").Mixed, Named("near").Mixed, Named("far").Mixed));

        List<Change> changes = Changes.All(inspector);
        Named("fov").Value = 1.0;

        ChoiceChange[] set = [.. Assert.IsType<ManyChange>(Assert.Single(changes)).Changes.Cast<ChoiceChange>()];
        Assert.Equal([A, B], set.Select(each => each.Entity));
        Assert.Equal([1.0, 1.0], set.Select(each => Number(each.After, "Perspective", "fov")));
        Assert.Equal([0.1, 0.3], set.Select(each => Number(each.After, "Perspective", "near")), new Near(1e-6));
    }

    /// <summary>
    /// Cameras of different projections show a dash for the projection, and a projection chosen
    /// reaches those that are another, each keeping its own clipping planes; a plane set is set on
    /// each, each keeping the other.
    /// </summary>
    [Fact]
    public void CamerasOfDifferentProjectionsAreChangedEachByItsOwn()
    {
        InspectorViewModel inspector = Picking(
            Camera("""{"Perspective":{"fov":0.7853982,"aspect_ratio":1.0,"near":0.1,"far":1000.0}}"""),
            (B, Camera("""{"Orthographic":{"near":0.0,"far":1000.0,"viewport_origin":[0.5,0.5],"scaling_mode":"WindowSize","scale":1.0,"area":{"min":[-1.0,-1.0],"max":[1.0,1.0]}}}""")));
        ProjectionRow row = Assert.IsType<ProjectionRow>(Assert.Single(inspector.Sections).Rows?[0]);
        Assert.Equal((true, true, false), (row.Mixed, row.NearMixed, row.FarMixed));

        List<Change> changes = Changes.All(inspector);
        Assert.True(row.Choose(ProjectionRow.Orthographic));

        ChoiceChange chosen = Assert.IsType<ChoiceChange>(Assert.Single(Assert.IsType<ManyChange>(Assert.Single(changes)).Changes));
        Assert.Equal(A, chosen.Entity);
        Assert.Equal(0.1, Number(chosen.After, "Orthographic", "near"), 6);
        Assert.False(row.Mixed);

        changes.Clear();
        row.SetFar(500);

        ChoiceChange[] set = [.. Assert.IsType<ManyChange>(Assert.Single(changes)).Changes.Cast<ChoiceChange>()];
        Assert.Equal([A, B], set.Select(each => each.Entity));
        Assert.Equal([500.0, 500.0], set.Select(each => Number(each.After, "Orthographic", "far")));
        Assert.Equal([0.1, 0.0], set.Select(each => Number(each.After, "Orthographic", "near")), new Near(1e-6));
    }

    /// <summary>
    /// The header's name is a dash while they are called differently, or are unnamed and so
    /// numbered differently, and its box is one while some are switched off.
    /// </summary>
    [Fact]
    public void TheHeaderSaysWhereTheyDiffer()
    {
        var inspector = new InspectorViewModel();
        inspector.Inspect(A, [B]);
        ComponentSnapshot off = Snapshots.Described(20, "Disabled", 0);

        InspectionSnapshot Called(long sequence, string? mine, string? theirs, bool theirsOff) =>
            Capture(sequence, A, [Thing(1)]) with
            {
                SelectedName = mine,
                Also = [new InspectionSnapshot(sequence, B, 3, 0, [], theirsOff ? [Thing(1), off] : [Thing(1)], null, theirs)],
            };

        inspector.Apply(Called(1, "Cube", "Cube", theirsOff: false));
        Assert.Equal((false, false), (inspector.EntityHeader.NameMixed, inspector.EntityHeader.ActiveMixed));

        inspector.Apply(Called(2, "Cube", "Sphere", theirsOff: true));
        Assert.Equal((true, true), (inspector.EntityHeader.NameMixed, inspector.EntityHeader.ActiveMixed));

        inspector.Apply(Called(3, null, null, theirsOff: false));
        Assert.Equal((true, false), (inspector.EntityHeader.NameMixed, inspector.EntityHeader.ActiveMixed));
    }

    /// <summary>
    /// A name typed names each of them, and the box ticked switches on each that is off, each as
    /// one change named for those it was done to.
    /// </summary>
    [Fact]
    public void TheHeaderRenamesAndSwitchesEachOfThem()
    {
        var inspector = new InspectorViewModel();
        inspector.Inspect(A, [B]);
        inspector.Apply(Capture(1, A, [Thing(1)]) with
        {
            SelectedName = "Cube",
            Also = [new InspectionSnapshot(1, B, 3, 0, [], [Thing(1), Snapshots.Described(20, "Disabled", 0)], null, "Sphere")],
        });
        List<Change> changes = Changes.All(inspector);

        inspector.EntityHeader.Name = "Box";
        inspector.EntityHeader.Active = true;

        Assert.Equal(["rename 2 entities", "switch on 1 entity"], changes.Select(change => change.Name));
        Assert.Equal(
            [(A, "Cube", "Box"), (B, "Sphere", "Box")],
            ((ManyChange)changes[0]).Changes.Cast<NameChange>().Select(named => (named.Entity, named.Before, named.After)));
        ActiveChange switched = Assert.IsType<ActiveChange>(Assert.Single(((ManyChange)changes[1]).Changes));
        Assert.Equal((B, false, true), (switched.Entity, switched.Before, switched.After));
        Assert.Equal((false, false), (inspector.EntityHeader.NameMixed, inspector.EntityHeader.ActiveMixed));
    }

    /// <summary>
    /// Add Component offers what not all of them carry, and puts it on each that does not, as one
    /// change named for those.
    /// </summary>
    [Fact]
    public void AComponentIsAddedToEachThatLacksIt()
    {
        var inspector = new InspectorViewModel();
        inspector.Inspect(A, [B]);
        inspector.Apply(Capture(1, A, [Thing(1), Other()], (B, [Thing(1)])) with
        {
            Addable = [new AddableComponent("Thing", "game"), new AddableComponent("Other", "game"), new AddableComponent("Third", "game")],
        });
        Assert.Equal(["Other", "Third"], inspector.AddComponent.Results.Select(entry => entry.Component));

        List<Change> changes = Changes.All(inspector);
        inspector.AddComponent.Add(inspector.AddComponent.Results[0]);
        inspector.AddComponent.Add(inspector.AddComponent.Results[1]);

        Assert.Equal(["add Other to 1 entity", "add Third to 2 entities"], changes.Select(change => change.Name));
        Assert.Equal([B], ((ManyChange)changes[0]).Changes.Cast<AddComponentChange>().Select(added => added.Entity));
        Assert.Equal([A, B], ((ManyChange)changes[1]).Changes.Cast<AddComponentChange>().Select(added => added.Entity));
    }

    /// <summary>
    /// A section is taken off all of them or none: refused while something on any of them depends on
    /// it, saying so, and otherwise taken off each, as one change.
    /// </summary>
    [Fact]
    public void ASectionIsTakenOffAllOfThemOrNone()
    {
        ComponentSnapshot needed = Thing(1) with { Required = true, RequiredBy = ["Other"] };
        InspectorViewModel refusing = Picking([Thing(1)], (B, [needed, Other()]));
        InspectorSection thing = Assert.Single(refusing.Sections);

        Removal refused = refusing.RemovalOf(thing);
        Assert.False(refused.Allowed);
        Assert.Equal("Other depends on it on some of them.", refused.Reason);

        InspectorViewModel inspector = Picking([Thing(1)], (B, [Thing(2)]));
        List<Change> changes = Changes.All(inspector);
        Assert.True(inspector.Remove(Assert.Single(inspector.Sections)));

        ManyChange many = Assert.IsType<ManyChange>(Assert.Single(changes));
        Assert.Equal("remove Thing from 2 entities", many.Name);
        Assert.Equal([A, B], many.Changes.Cast<RemoveComponentChange>().Select(removed => removed.Entity));
    }

    /// <summary>
    /// A section is reset on all of them or none: not while it is missing its code on any of them,
    /// and otherwise on each, as one change, each kept under its own number.
    /// </summary>
    [Fact]
    public void ASectionIsResetOnAllOfThemOrNone()
    {
        InspectorViewModel refusing = Picking([Thing(1) with { HasDefault = true }], (B, [Thing(2) with { HasDefault = true, Missing = true }]));
        List<Change> refused = Changes.All(refusing);
        Assert.False(refusing.CanReset(Assert.Single(refusing.Sections)));
        Assert.False(refusing.Reset(Assert.Single(refusing.Sections)));
        Assert.Empty(refused);

        InspectorViewModel inspector = Picking([Thing(1) with { HasDefault = true }], (B, [Thing(2) with { HasDefault = true }]));
        List<Change> changes = Changes.All(inspector);
        Assert.True(inspector.Reset(Assert.Single(inspector.Sections)));

        ManyChange many = Assert.IsType<ManyChange>(Assert.Single(changes));
        Assert.Equal("reset Thing on 2 entities", many.Name);
        ResetComponentChange[] each = [.. many.Changes.Cast<ResetComponentChange>()];
        Assert.Equal([A, B], each.Select(reset => reset.Entity));
        Assert.All(each, reset => Assert.Equal([7u], reset.Components.Select(component => component.Value)));
        Assert.NotEqual(each[0].Token, each[1].Token);
    }

    /// <summary>A material is shown while they are all drawn with it, and not while they are drawn with different ones.</summary>
    [Fact]
    public void AMaterialIsShownOnlyWhileTheyShareIt()
    {
        var inspector = new InspectorViewModel();
        inspector.Inspect(A, [B]);

        InspectionSnapshot Drawn(long sequence, uint theirs) =>
            Capture(sequence, A, [Thing(1)]) with
            {
                Material = Snapshots.Surface(1),
                Also = [new InspectionSnapshot(sequence, B, 3, 0, [], [Thing(1)], Snapshots.Surface(theirs))],
            };

        inspector.Apply(Drawn(1, 1));
        Assert.NotNull(inspector.Material);

        inspector.Apply(Drawn(2, 2));
        Assert.Null(inspector.Material);
        Assert.False(inspector.HasMaterial);
    }

    /// <summary>
    /// A color they differ in is a dash, and a color picked is given to each of them, even when
    /// it is the one drawn's already.
    /// </summary>
    [Fact]
    public void AColorTheyDifferInIsADashAndPickedForEach()
    {
        InspectorViewModel inspector = Picking([Light(1.0)], (B, [Light(0.5)]));
        ColorViewModel color = Assert.IsType<ColorViewModel>(Choice(inspector, "PointLight").Color);
        Assert.True(color.Mixed);

        List<Change> changes = Changes.All(inspector);
        color.Set(color.Value);

        ChoiceChange picked = Assert.IsType<ChoiceChange>(Assert.Single(Assert.IsType<ManyChange>(Assert.Single(changes)).Changes));
        Assert.Equal(B, picked.Entity);
        Assert.Equal(1.0, JsonDocument.Parse(picked.After).RootElement.GetProperty("Srgba").GetProperty("red").GetDouble(), 5);
        Assert.False(color.Mixed);
    }

    /// <summary>Two numbers are the same to within a tolerance.</summary>
    private sealed class Near(double tolerance) : IEqualityComparer<double>
    {
        public bool Equals(double x, double y) => Math.Abs(x - y) <= tolerance;

        public int GetHashCode(double obj) => 0;
    }
}
