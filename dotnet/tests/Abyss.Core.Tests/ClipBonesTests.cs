using Abyss.Core.Scenes;

namespace Abyss.Core.Tests;

/// <summary>
/// Where a clip's bones land on a skeleton, as the editor lists them: the engine's own fitting
/// (<c>abyss_core::model::animation::fit</c>), whose test these are the cases of, so the two say the same.
/// </summary>
public sealed class ClipBonesTests
{
    private static IReadOnlyList<string> Names(params string[] names) => names;

    private static readonly IReadOnlyList<IReadOnlyList<string>> Kept =
    [
        Names(),
        Names("Mesh"),
        Names("Mesh", "Body"),
        Names("Root"),
        Names("Root", "Dino_Center"),
        Names("Root", "Dino_Center", "Spine1"),
        Names("Root", "Dino_Center", "LegL1", "Foot"),
        Names("Root", "Dino_Center", "LegR1", "Foot"),
    ];

    private static readonly IReadOnlyList<IReadOnlyList<string>> Folded =
    [
        Names(),
        Names("Dino_Center"),
        Names("Dino_Center", "Spine1"),
        Names("Dino_Center", "LegL1", "Foot"),
        Names("Dino_Center", "Tail9"),
    ];

    /// <summary>
    /// A clip of a file whose one top node was folded into the model lands on the skeleton that kept
    /// its top, a level down; a bone the skeleton has no bone of the name of lands nowhere.
    /// </summary>
    [Fact]
    public void AClipLandsOnASkeletonNamedOneLevelApart()
    {
        Assert.Equal([0, 4, 5, 6, ClipBones.Nowhere], ClipBones.Fit(Folded, Kept));
    }

    /// <summary>
    /// The other way about, the top itself lands nowhere, and the right foot not on the skeleton's
    /// one left foot, as the clip moves two feet.
    /// </summary>
    [Fact]
    public void ABoneOfTwoOfItsNameLandsOnlyWhereItsPathAgrees()
    {
        Assert.Equal([ClipBones.Nowhere, 1, 2, 3, ClipBones.Nowhere], ClipBones.Fit([.. Kept.Skip(3)], Folded));
    }

    /// <summary>Each bone of a skeleton lands on itself.</summary>
    [Fact]
    public void EachBoneLandsOnItself()
    {
        Assert.Equal(Enumerable.Range(0, Kept.Count), ClipBones.Fit(Kept, Kept));
    }

    /// <summary>Two feet whose paths both end as the clip's: neither is taken.</summary>
    [Fact]
    public void ATieLandsNowhere()
    {
        Assert.Equal([ClipBones.Nowhere], ClipBones.Fit([Names("Foot")], [Names("L", "Foot"), Names("R", "Foot")]));
    }

    /// <summary>Under a top named otherwise, the one bone of its name, as the clip moves one of that name.</summary>
    [Fact]
    public void UnderATopNamedOtherwiseTheOneBoneOfItsName()
    {
        Assert.Equal([1], ClipBones.Fit([Names("Armature", "Hips")], [Names("Root"), Names("Root", "Hips")]));
        Assert.Equal([ClipBones.Nowhere, ClipBones.Nowhere], ClipBones.Fit([Names("Armature", "Hips"), Names("Rig", "Hips")], [Names("Root"), Names("Root", "Hips")]));
    }
}
