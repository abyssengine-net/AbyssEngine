using System.Globalization;

namespace Abyss.Core;

/// <summary>Which part of a version <see cref="PackageVersion.Next"/> raises.</summary>
public enum PackageBump
{
    /// <summary>A fix: <c>1.2.0</c> to <c>1.2.1</c>.</summary>
    Patch,

    /// <summary>Something added: <c>1.2.0</c> to <c>1.3.0</c>.</summary>
    Minor,

    /// <summary>Something that breaks what used it: <c>1.2.0</c> to <c>2.0.0</c>.</summary>
    Major,
}

/// <summary>
/// A package's version, <c>major.minor.patch</c> with a pre-release after <c>-</c> if it is one, as
/// its manifest gives it (<see cref="PackageManifest.IsVersion"/>), compared as semantic versions are,
/// and the ranges a package's dependencies are given in: <c>^1.2.0</c>, <c>~1.2.0</c>, <c>1.2.0</c>.
/// </summary>
/// <param name="Major">What changes where it breaks what used it.</param>
/// <param name="Minor">What changes where something is added.</param>
/// <param name="Patch">What changes for a fix.</param>
/// <param name="PreRelease">What it is before its release, <c>beta.1</c>; null for a release.</param>
public readonly record struct PackageVersion(int Major, int Minor, int Patch, string? PreRelease = null) : IComparable<PackageVersion>
{
    /// <summary>A version as its manifest writes it; null where it is none.</summary>
    public static PackageVersion? Parse(string? text)
    {
        if (!PackageManifest.IsVersion(text))
        {
            return null;
        }

        string[] parts = text!.Split('-', 2);
        int[] numbers = [.. parts[0].Split('.').Select(number => int.Parse(number, NumberStyles.None, CultureInfo.InvariantCulture))];
        return new PackageVersion(numbers[0], numbers[1], numbers[2], parts.Length == 2 ? parts[1] : null);
    }

    /// <summary>The version after this one, raised as <paramref name="bump"/> says, the parts after it zero.</summary>
    public PackageVersion Next(PackageBump bump) => bump switch
    {
        PackageBump.Major => new PackageVersion(Major + 1, 0, 0),
        PackageBump.Minor => new PackageVersion(Major, Minor + 1, 0),
        _ => PreRelease is null ? new PackageVersion(Major, Minor, Patch + 1) : new PackageVersion(Major, Minor, Patch),
    };

    /// <inheritdoc/>
    public int CompareTo(PackageVersion other)
    {
        int numbers = (Major, Minor, Patch).CompareTo((other.Major, other.Minor, other.Patch));
        if (numbers != 0)
        {
            return numbers;
        }

        // A pre-release comes before its release; two, word by word, numbers before words.
        if (PreRelease is null || other.PreRelease is null)
        {
            return (PreRelease is null ? 1 : 0) - (other.PreRelease is null ? 1 : 0);
        }

        // A number is digits alone, so -1 is a word, as semantic versions and the registry read it.
        string[] mine = PreRelease.Split('.');
        string[] theirs = other.PreRelease.Split('.');
        for (int at = 0; at < Math.Min(mine.Length, theirs.Length); at++)
        {
            bool number = int.TryParse(mine[at], NumberStyles.None, CultureInfo.InvariantCulture, out int a);
            bool other_ = int.TryParse(theirs[at], NumberStyles.None, CultureInfo.InvariantCulture, out int b);
            int word = number && other_ ? a.CompareTo(b) : number ? -1 : other_ ? 1 : string.CompareOrdinal(mine[at], theirs[at]);
            if (word != 0)
            {
                return word;
            }
        }

        return mine.Length.CompareTo(theirs.Length);
    }

    /// <summary>
    /// Whether this version is one <paramref name="range"/> takes: <c>^1.2.0</c> any from it to the
    /// next major - or, below 1, to the next minor, <c>^0.2.0</c> up to <c>0.3.0</c> - <c>~1.2.0</c>
    /// any from it to the next minor, and <c>1.2.0</c> it alone; a part left out is zero,
    /// <c>^1.0</c>. A pre-release only where the range names one of the same three numbers.
    /// </summary>
    public bool Satisfies(string range)
    {
        ArgumentNullException.ThrowIfNull(range);
        if (Range.Parse(range) is not { } read)
        {
            return false;
        }

        if (PreRelease is not null && ((Major, Minor, Patch) != (read.Low.Major, read.Low.Minor, read.Low.Patch) || read.Low.PreRelease is null))
        {
            return false;
        }

        return CompareTo(read.Low) >= 0 && (read.High is not { } high ? CompareTo(read.Low) == 0 : CompareTo(high) < 0);
    }

    /// <summary>Whether <paramref name="range"/> is a range a dependency may be given in.</summary>
    public static bool IsRange(string? range) => range is not null && Range.Parse(range) is not null;

    /// <summary>The newest of <paramref name="versions"/> that <paramref name="range"/> takes; null where none does.</summary>
    public static string? Newest(IEnumerable<string> versions, string range)
    {
        ArgumentNullException.ThrowIfNull(versions);
        ArgumentNullException.ThrowIfNull(range);
        return versions
            .Select(text => (Text: text, Version: Parse(text)))
            .Where(found => found.Version is { } version && version.Satisfies(range))
            .OrderByDescending(found => found.Version!.Value)
            .Select(found => found.Text)
            .FirstOrDefault();
    }

    /// <inheritdoc/>
    public override string ToString() => PreRelease is null ? $"{Major}.{Minor}.{Patch}" : $"{Major}.{Minor}.{Patch}-{PreRelease}";

    /// <summary>A range read: the lowest version it takes, and the first it does not; no high for one version alone.</summary>
    private readonly record struct Range(PackageVersion Low, PackageVersion? High)
    {
        internal static Range? Parse(string text)
        {
            // As the registry reads one (the backend's VersionRange.TryParse), which resolves it to what
            // this would have chosen.
            if (text.Length > 64)
            {
                return null;
            }

            string range = text.Trim();
            char kind = range.Length > 0 && range[0] is '^' or '~' ? range[0] : '=';
            string rest = kind == '=' ? range : range[1..];
            string[] parts = rest.Split('-', 2);
            string[] numbers = parts[0].Split('.');
            if (numbers.Length is < 1 or > 3 || numbers.Any(number => number.Length == 0 || !number.All(char.IsAsciiDigit)) || (kind == '=' && numbers.Length != 3))
            {
                return null;
            }

            if (parts.Length == 2 && (parts[1].Length == 0 || !parts[1].Split('.').All(word => word.Length > 0 && word.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))))
            {
                return null;
            }

            int[] values = new int[3];
            for (int at = 0; at < numbers.Length; at++)
            {
                // The next major, minor or patch fits too.
                if (!int.TryParse(numbers[at], NumberStyles.None, CultureInfo.InvariantCulture, out values[at]) || values[at] == int.MaxValue)
                {
                    return null;
                }
            }

            (int major, int minor, int patch) = (values[0], values[1], values[2]);
            var low = new PackageVersion(major, minor, patch, parts.Length == 2 ? parts[1] : null);
            PackageVersion? high = kind switch
            {
                '^' when major > 0 || numbers.Length == 1 => new PackageVersion(major + 1, 0, 0),
                '^' when minor > 0 || numbers.Length == 2 => new PackageVersion(0, minor + 1, 0),
                '^' => new PackageVersion(0, 0, patch + 1),
                '~' when numbers.Length == 1 => new PackageVersion(major + 1, 0, 0),
                '~' => new PackageVersion(major, minor + 1, 0),
                _ => null,
            };
            return new Range(low, high);
        }
    }
}
