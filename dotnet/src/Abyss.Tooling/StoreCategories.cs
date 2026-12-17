namespace Abyss.Tooling;

/// <summary>A category of the website's store: one of its groups, or a category in one.</summary>
/// <param name="Id">Its id, as a manifest names it: <c>3d</c> for a group, <c>3d/environments</c> for one in it.</param>
/// <param name="Name">What the store shows it as.</param>
/// <param name="Children">The categories in a group; none in a category.</param>
public sealed record StoreCategory(string Id, string Name, IReadOnlyList<StoreCategory> Children);

/// <summary>
/// The website's store's categories, two levels deep: the groups it lists and the categories in each. A package
/// names one category in its manifest (<c>"category": "tools/physics"</c>), any but those of Templates, which are
/// templates' by genre. The website keeps the list and refuses a category not in it; this is the list as this
/// editor knows it.
/// </summary>
public static class StoreCategories
{
    /// <summary>The group templates are listed in, by genre, which no package is.</summary>
    public const string TemplatesGroup = "templates";

    /// <summary>The groups, in the order the store lists them, each with its categories.</summary>
    public static IReadOnlyList<StoreCategory> All { get; } =
    [
        Group("3d", "3D", ("characters", "Characters"), ("environments", "Environments"), ("props", "Props"), ("vehicles", "Vehicles"), ("vegetation", "Vegetation"), ("animations", "Animations")),
        Group("2d", "2D", ("characters", "Characters"), ("environments", "Environments"), ("tilesets", "Tilesets"), ("interface", "Interface"), ("fonts", "Fonts"), ("icons", "Icons")),
        Group("audio", "Audio", ("music", "Music"), ("sound-effects", "Sound effects"), ("ambience", "Ambience"), ("voices", "Voices")),
        Group("effects", "Effects", ("particles", "Particles"), ("shaders", "Shaders"), ("camera-effects", "Camera effects")),
        Group(
            "tools",
            "Tools",
            ("physics", "Physics"),
            ("ai-and-navigation", "AI and navigation"),
            ("animation", "Animation"),
            ("camera", "Camera"),
            ("input", "Input"),
            ("networking", "Networking"),
            ("interface", "Interface"),
            ("monetization", "Monetization"),
            ("editor", "Editor"),
            ("utilities", "Utilities")),
        Group(TemplatesGroup, "Templates", ("starter", "Starter"), ("shooter", "Shooter"), ("platformer", "Platformer"), ("puzzle", "Puzzle"), ("racing", "Racing"), ("role-playing", "Role-playing"), ("strategy", "Strategy")),
    ];

    /// <summary>The groups a package's category is in: all but Templates.</summary>
    public static IEnumerable<StoreCategory> PackageGroups => All.Where(group => group.Id != TemplatesGroup);

    /// <summary>The category <paramref name="id"/> names, in a group; null where it names none, or names a group.</summary>
    public static StoreCategory? Of(string? id) =>
        All.SelectMany(group => group.Children).FirstOrDefault(category => category.Id == id);

    /// <summary>What a category is shown as, its group's name before its own: <c>Tools › Physics</c>; its id where it is none.</summary>
    public static string NameOf(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return Of(id) is { } category && All.FirstOrDefault(group => group.Children.Contains(category)) is { } group
            ? $"{group.Name} › {category.Name}"
            : id;
    }

    private static StoreCategory Group(string id, string name, params (string Id, string Name)[] categories) =>
        new(id, name, [.. categories.Select(category => new StoreCategory($"{id}/{category.Id}", category.Name, []))]);
}
