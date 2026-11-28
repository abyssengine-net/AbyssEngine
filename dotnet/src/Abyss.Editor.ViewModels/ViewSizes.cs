using System.Globalization;

namespace Abyss.Editor.ViewModels;

/// <summary>A size the game is drawn at, the Game view's or a screenshot's, in its natural orientation.</summary>
/// <param name="Width">Its width in pixels.</param>
/// <param name="Height">Its height in pixels.</param>
/// <param name="Name">What it is known by, where a name helps: Full HD, iPhone 15; null for none.</param>
public sealed record ViewSize(uint Width, uint Height, string? Name = null)
{
    /// <summary>Its aspect ratio as the list says it: <c>16:9</c>, or <c>≈ 9:19.5</c> where it is near one; see <see cref="ViewSizes.RatioOf"/>.</summary>
    public string Ratio => ViewSizes.RatioOf(Width, Height);

    /// <summary>Whether it is <paramref name="width"/> by <paramref name="height"/>, whatever it is named.</summary>
    public bool Is(uint width, uint height) => Width == width && Height == height;
}

/// <summary>Sizes the list puts together under a heading: Desktop, Tablets, Mobiles.</summary>
/// <param name="Name">The heading.</param>
/// <param name="Sizes">Its sizes, in the list's order.</param>
public sealed record ViewSizeGroup(string Name, IReadOnlyList<ViewSize> Sizes);

/// <summary>
/// A size picked for the game to be drawn at, as the Game view's and a screenshot's lists pick one:
/// Automatic, a size of the list or one of the person's own, and turned between portrait and
/// landscape.
/// </summary>
public sealed class SizeChoice
{
    /// <summary>The size picked, in its natural orientation; null for Automatic.</summary>
    public ViewSize? Size { get; set; }

    /// <summary>Whether it is turned, its width and height swapped: a phone held sideways.</summary>
    public bool Rotated { get; set; }

    /// <summary>Whether no size is picked: the game drawn at the size of whatever shows it.</summary>
    public bool Automatic => Size is null;

    /// <summary>The width and height the game is drawn at, turned where <see cref="Rotated"/> says; null for Automatic.</summary>
    public (uint Width, uint Height)? Pixels => Size is { } size
        ? Rotated ? (size.Height, size.Width) : (size.Width, size.Height)
        : null;
}

/// <summary>
/// The sizes the Game view and screenshots are drawn at, grouped by the screens players have -
/// Desktop, Tablets, Mobiles - each with its aspect ratio, and its name where one helps. A tablet's
/// and a phone's are portrait, as the device is held; Rotate turns them.
/// </summary>
public static class ViewSizes
{
    /// <summary>The smallest a side of a size of the person's own can be.</summary>
    public const uint LeastSide = 16;

    /// <summary>The largest a side of a size of the person's own can be, as most GPUs draw.</summary>
    public const uint MostSide = 8192;

    /// <summary>How far, of the ratio, one can be from a common one and be said near it, with an approximately-equal sign.</summary>
    private const double Near = 0.025;

    /// <summary>The list's groups, in its order.</summary>
    public static IReadOnlyList<ViewSizeGroup> Groups { get; } =
    [
        new("Desktop",
        [
            new(1280, 720, "HD"),
            new(1920, 1080, "Full HD"),
            new(2560, 1440, "QHD"),
            new(3840, 2160, "4K"),
            new(1920, 1200),
            new(2560, 1600),
            new(3440, 1440, "Ultrawide"),
        ]),
        new("Tablets",
        [
            new(2064, 2752, "iPad Pro 13″"),
            new(1640, 2360, "iPad 10.9″"),
            new(1600, 2560, "Galaxy Tab S9"),
        ]),
        new("Mobiles",
        [
            new(1080, 1920),
            new(1080, 2400, "Pixel 7"),
            new(1179, 2556, "iPhone 15"),
            new(750, 1334, "iPhone SE"),
        ]),
    ];

    /// <summary>The ratios people call screens by, landscape and portrait: what a size's ratio is said as where it is one, or near one.</summary>
    private static readonly (double Across, double Down)[] Common =
    [
        (16, 9), (16, 10), (4, 3), (3, 2), (21, 9), (32, 9), (5, 4), (1, 1),
        (19.5, 9), (20, 9), (18, 9),
        (9, 16), (10, 16), (3, 4), (2, 3), (7, 10), (4, 5), (9, 21),
        (9, 19.5), (9, 20), (9, 18),
    ];

    /// <summary>The size of the list that is <paramref name="width"/> by <paramref name="height"/>, with its name; null for one it does not have.</summary>
    public static ViewSize? Find(uint width, uint height) =>
        Groups.SelectMany(group => group.Sizes).FirstOrDefault(size => size.Is(width, height));

    /// <summary>
    /// The aspect ratio a size is said as: a common one it is - <c>16:9</c>, <c>16:10</c>, not <c>8:5</c> -
    /// or <c>≈</c> one it is within 2.5% of, as 3440 x 1440 is of 21:9 and 1179 x 2556 of 9:19.5;
    /// otherwise its own, reduced, where that is short, and its width over its height where not.
    /// </summary>
    public static string RatioOf(uint width, uint height)
    {
        if (width == 0 || height == 0)
        {
            return string.Empty;
        }

        double ratio = (double)width / height;
        (double Across, double Down) nearest = Common.MinBy(common => Math.Abs(Math.Log(ratio * common.Down / common.Across)));
        if (Math.Abs((width * nearest.Down) - (height * nearest.Across)) < 0.5)
        {
            return Said(nearest);
        }

        if (Math.Abs((ratio * nearest.Down / nearest.Across) - 1) <= Near)
        {
            return "≈ " + Said(nearest);
        }

        uint divisor = Divisor(width, height);
        (uint across, uint down) = (width / divisor, height / divisor);
        if (across <= 50 && down <= 50)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{across}:{down}");
        }

        return ratio >= 1
            ? string.Create(CultureInfo.InvariantCulture, $"{ratio:0.##}:1")
            : string.Create(CultureInfo.InvariantCulture, $"1:{1 / ratio:0.##}");

        static string Said((double Across, double Down) common) =>
            string.Create(CultureInfo.InvariantCulture, $"{common.Across:0.#}:{common.Down:0.#}");
    }

    private static uint Divisor(uint a, uint b)
    {
        while (b != 0)
        {
            (a, b) = (b, a % b);
        }

        return a;
    }
}

/// <summary>
/// The sizes a person typed under Custom, kept for the next time and listed under the presets, the
/// Game view's and the screenshots' alike; kept with the editor's layout.
/// </summary>
public sealed class CustomSizes
{
    /// <summary>The most kept: an older one goes as another is added.</summary>
    public const int Most = 8;

    private readonly List<ViewSize> _sizes = [];

    /// <summary>The sizes kept, the oldest first.</summary>
    public IReadOnlyList<ViewSize> Sizes => _sizes;

    /// <summary>
    /// Keeps <paramref name="width"/> by <paramref name="height"/>, each side from
    /// <see cref="ViewSizes.LeastSide"/> to <see cref="ViewSizes.MostSide"/>: the list's own where
    /// it has it, the one kept where it is kept already, and otherwise kept now, the oldest let go of
    /// past <see cref="Most"/>.
    /// </summary>
    /// <returns>The size, to pick.</returns>
    public ViewSize Remember(uint width, uint height)
    {
        width = Math.Clamp(width, ViewSizes.LeastSide, ViewSizes.MostSide);
        height = Math.Clamp(height, ViewSizes.LeastSide, ViewSizes.MostSide);
        if (ViewSizes.Find(width, height) is { } listed)
        {
            return listed;
        }

        if (_sizes.FirstOrDefault(size => size.Is(width, height)) is { } kept)
        {
            return kept;
        }

        var made = new ViewSize(width, height);
        _sizes.Add(made);
        if (_sizes.Count > Most)
        {
            _sizes.RemoveAt(0);
        }

        return made;
    }

    /// <summary>Lets go of a size kept; whether it was.</summary>
    public bool Forget(ViewSize size) => _sizes.RemoveAll(each => each.Is(size.Width, size.Height)) > 0;

    /// <summary>Lets go of every size kept.</summary>
    public void Clear() => _sizes.Clear();
}
