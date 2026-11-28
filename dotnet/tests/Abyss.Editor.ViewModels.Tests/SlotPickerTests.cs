using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A slot's list: each choice named by its own name in its folder, a search keeping the choices
/// whose name or folder has every word typed, a skeleton's bones as a tree, and the keyboard moving
/// over headings, opening and folding branches.
/// </summary>
public sealed class SlotPickerTests
{
    /// <summary>
    /// A file is its name without its extension in its folder; a model's part its own name in its
    /// model, the slot's name for it taken after its last mark; a package's file in the package's
    /// folder; a choice built in by its name, in no folder; a nested key its last segment under the
    /// others, which are its parent.
    /// </summary>
    [Fact]
    public void AChoiceIsNamedByItsOwnNameInItsFolder()
    {
        Assert.Equal(new SlotChoice("characters/rat/rat_albedo.png", "rat_albedo", "characters/rat", null, null, 0), SlotPicker.Describe("characters/rat/rat_albedo.png", null, null, nested: false));
        Assert.Equal(("Walk", "models/fox"), Named(SlotPicker.Describe("models/fox.glb#Walk", key => $"fox{SlotPicker.PartMark}Walk", null, nested: false)));
        Assert.Equal(("Mesh0", "fox"), Named(SlotPicker.Describe("fox.glb#Mesh0", null, null, nested: false)));
        Assert.Equal(("ice", "acme.physics/materials"), Named(SlotPicker.Describe("acme.physics://materials/ice.mat", null, null, nested: false)));
        Assert.Equal(("Cube", string.Empty), Named(SlotPicker.Describe("Cube", null, key => "Built In", nested: false)));
        Assert.Equal("Built In", SlotPicker.Describe("Cube", null, key => "Built In", nested: false).Group);
        Assert.Equal(("Same as Particles", string.Empty), Named(SlotPicker.Describe("same", key => "Same as Particles", null, nested: false)));
        Assert.Equal(new SlotChoice("CTRL/root/hip", "hip", "CTRL/root", null, "CTRL/root", 2), SlotPicker.Describe("CTRL/root/hip", null, null, nested: true));
        Assert.Equal(new SlotChoice("CTRL", "CTRL", string.Empty, null, null, 0), SlotPicker.Describe("CTRL", null, null, nested: true));

        static (string, string) Named(SlotChoice choice) => (choice.Name, choice.Folder);
    }

    /// <summary>
    /// The empty choice first, then each group's heading over its choices; the keyboard on what the
    /// slot holds. A search keeps the choices whose name or folder has every word, in any case, and
    /// the headings of what it keeps; the empty choice stays; the keyboard goes to the first kept.
    /// </summary>
    [Fact]
    public void ASearchKeepsTheChoicesWithEveryWord()
    {
        var picker = new SlotPicker(nested: false, "None", held: "props/door.gltf#Hinge");
        picker.Update(["Cube", "Sphere", "props/door.gltf#Door", "props/door.gltf#Hinge", "rat/rat.fbx#Body"], null, key => key.Contains('#', StringComparison.Ordinal) ? "Models" : "Built In");
        Assert.Equal(["", "#Built In", "Cube", "Sphere", "#Models", "props/door.gltf#Door", "props/door.gltf#Hinge", "rat/rat.fbx#Body"], Keys(picker));
        Assert.Equal("props/door.gltf#Hinge", picker.HotKey);

        picker.Search = "DOOR h";
        Assert.Equal(["", "#Models", "props/door.gltf#Hinge"], Keys(picker));
        Assert.Equal("props/door.gltf#Hinge", picker.HotKey);
        Assert.Equal([(0, 1)], picker.Matched("Hinge"));

        picker.Search = "body rat";
        Assert.Equal("rat/rat.fbx#Body", picker.HotKey);
        picker.Search = "nothing like it";
        Assert.Equal([""], Keys(picker));
        Assert.Equal(string.Empty, picker.HotKey);

        picker.Search = string.Empty;
        Assert.Equal(8, picker.Rows.Count);
    }

    /// <summary>
    /// A word found in a heading keeps nothing, but where the list searches its headings too: then
    /// <c>hand rot</c> keeps the hand's rotation, its heading over it, and no other's.
    /// </summary>
    [Fact]
    public void ASearchFindsAHeadingOnlyWhereTheListSaysSo()
    {
        var picker = new SlotPicker(nested: false, null, held: null);
        picker.Update(
        [
            new SlotChoice("Arm|Transform|Rotation", "Rotation", "Transform", "Arm", null, 0),
            new SlotChoice("Arm/Hand|Transform|Position", "Position", "Transform", "Arm/Hand", null, 0),
            new SlotChoice("Arm/Hand|Transform|Rotation", "Rotation", "Transform", "Arm/Hand", null, 0),
        ]);

        picker.Search = "hand rot";
        Assert.Empty(Keys(picker));

        picker.SearchesGroups = true;
        picker.Search = "hand  rot";
        Assert.Equal(["#Arm/Hand", "Arm/Hand|Transform|Rotation"], Keys(picker));
        Assert.Equal("Arm/Hand|Transform|Rotation", picker.HotKey);
    }

    /// <summary>The keyboard moves over headings, a page at a time too, and stops at either end.</summary>
    [Fact]
    public void TheKeyboardMovesOverHeadings()
    {
        var picker = new SlotPicker(nested: false, "None", held: null);
        picker.Update(["Cube", "a/b.glb#M", "a/c.glb#N"], null, key => key.Contains('#', StringComparison.Ordinal) ? "Models" : "Built In");
        Assert.Equal(string.Empty, picker.HotKey);
        picker.Move(1);
        Assert.Equal("Cube", picker.HotKey);
        picker.Move(1);
        Assert.Equal("a/b.glb#M", picker.HotKey);
        picker.Move(-1);
        Assert.Equal("Cube", picker.HotKey);
        picker.Move(13);
        Assert.Equal("a/c.glb#N", picker.HotKey);
        picker.Move(-13);
        Assert.Equal(string.Empty, picker.HotKey);
        picker.Move(-1);
        Assert.Equal(string.Empty, picker.HotKey);
    }

    /// <summary>
    /// A skeleton's bones as a tree, each under its parent in the order given among its siblings,
    /// whatever order they came in; open at its two top levels and down to the bone the slot holds,
    /// which the keyboard is on. A branch folds and opens; the arrows open a branch, step into it,
    /// fold it and step out of it. A search shows the bones it keeps flat.
    /// </summary>
    [Fact]
    public void ASkeletonsBonesAreATree()
    {
        string[] bones =
        [
            "Rig/Hips/Spine/Chest/Neck", "Rig", "Rig/Hips", "Rig/Hips/Spine", "Rig/Hips/Spine/Chest",
            "Rig/Hips/Leg_L", "Rig/Hips/Leg_L/Foot_L", "Mesh",
        ];
        var picker = new SlotPicker(nested: true, "The skeleton's top bone", held: "Rig/Hips/Spine/Chest/Neck");
        picker.Update(bones, null, null);
        Assert.Equal(["", "Rig", "Rig/Hips", "Rig/Hips/Spine", "Rig/Hips/Spine/Chest", "Rig/Hips/Spine/Chest/Neck", "Rig/Hips/Leg_L", "Mesh"], Keys(picker));
        Assert.Equal("Rig/Hips/Spine/Chest/Neck", picker.HotKey);
        Assert.Equal([0, 0, 1, 2, 3, 4, 2, 0], picker.Rows.Select(row => row.Level));
        Assert.True(picker.Rows[1] is { Branch: true, Open: true });
        Assert.True(picker.Rows[6] is { Branch: true, Open: false });
        Assert.True(picker.Rows[7] is { Branch: false });

        // Out of the neck to the chest, which folds and steps out to the spine.
        picker.Left();
        Assert.Equal("Rig/Hips/Spine/Chest", picker.HotKey);
        picker.Left();
        Assert.False(picker.IsOpen("Rig/Hips/Spine/Chest"));
        Assert.Equal("Rig/Hips/Spine/Chest", picker.HotKey);
        picker.Left();
        Assert.Equal("Rig/Hips/Spine", picker.HotKey);

        // Into the leg: opened, then its foot.
        picker.Move(2);
        Assert.Equal("Rig/Hips/Leg_L", picker.HotKey);
        picker.Right();
        Assert.True(picker.IsOpen("Rig/Hips/Leg_L"));
        Assert.Equal("Rig/Hips/Leg_L", picker.HotKey);
        picker.Right();
        Assert.Equal("Rig/Hips/Leg_L/Foot_L", picker.HotKey);

        // A click on a caret folds what is open, keeping the keyboard where it is.
        Assert.True(picker.Fold("Rig/Hips"));
        Assert.Equal(["", "Rig", "Rig/Hips", "Mesh"], Keys(picker));
        Assert.Equal("Rig/Hips", picker.HotKey);
        Assert.False(picker.Fold("Mesh"));

        picker.Search = "foot";
        Assert.Equal(["", "Rig/Hips/Leg_L/Foot_L"], Keys(picker));
        Assert.Equal(("Foot_L", "Rig/Hips/Leg_L"), (picker.Rows[1].Choice!.Name, picker.Rows[1].Choice!.Folder));
        picker.Right();
        Assert.Equal("Rig/Hips/Leg_L/Foot_L", picker.HotKey);
    }

    /// <summary>
    /// What every name starts with, up to its last <c>_</c> or <c>:</c>, is dimmed; nothing where
    /// names do not share one, where one name is all of it, or where there is one name.
    /// </summary>
    [Fact]
    public void APrefixEveryNameSharesIsFound()
    {
        Assert.Equal("mixamorig:", Prefix("mixamorig:Hips", "mixamorig:Spine", "mixamorig:LeftUpLeg"));
        Assert.Equal("rp_nathan_walking_", Prefix("rp_nathan_walking_root", "rp_nathan_walking_hip", "rp_nathan_walking_spine_01"));
        Assert.Equal(string.Empty, Prefix("Hips", "Spine"));
        Assert.Equal(string.Empty, Prefix("bone_", "bone_a"));
        Assert.Equal(string.Empty, Prefix("mixamorig:Hips"));

        static string Prefix(params string[] names)
        {
            var picker = new SlotPicker(nested: true, null, held: null);
            picker.Update(names, null, null);
            return picker.SharedPrefix;
        }
    }

    /// <summary>The same choices again change nothing: the search and the keyboard stay; others are taken as they come.</summary>
    [Fact]
    public void TheSameChoicesAgainKeepTheList()
    {
        var picker = new SlotPicker(nested: false, null, held: null);
        picker.Update(["a.png", "b.png", "c.png"], null, null);
        picker.Search = "b";
        picker.Update(["a.png", "b.png", "c.png"], null, null);
        Assert.Equal("b.png", picker.HotKey);
        picker.Update(["a.png", "b.png", "bb.png"], null, null);
        Assert.Equal(["b.png", "bb.png"], Keys(picker));
    }

    /// <summary>
    /// A scene's entities, given as they are shown - each by its id, its name and its parent's id -
    /// are a tree too, and are found by their names; a rename is taken, the same again changes nothing.
    /// </summary>
    [Fact]
    public void ChoicesGivenAsTheyAreShownAreATree()
    {
        var picker = new SlotPicker(nested: true, "None", held: "3");
        SlotChoice[] scene =
        [
            new("1", "Player", string.Empty, null, null, 0),
            new("2", "Camera", "Player", null, "1", 1),
            new("3", "Lamp", string.Empty, null, null, 0),
        ];
        picker.Update(scene);
        Assert.Equal(["", "1", "2", "3"], Keys(picker));
        Assert.Equal("3", picker.HotKey);

        picker.Search = "cam";
        Assert.Equal(["", "2"], Keys(picker));
        picker.Search = string.Empty;

        picker.Update([scene[0], scene[1], scene[2] with { Name = "Street Lamp" }]);
        Assert.Equal("Street Lamp", picker.Rows[3].Choice!.Name);
    }

    /// <summary>Each row's key, a heading's as <c>#</c> and its name.</summary>
    private static string[] Keys(SlotPicker picker) =>
        [.. picker.Rows.Select(row => row.Kind == SlotRowKind.Heading ? "#" + row.Heading : row.Key!)];
}
