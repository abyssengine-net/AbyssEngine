using System.Text.RegularExpressions;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>One frame dragged from the Project panel: an image, and the slice of it or none for the whole of it.</summary>
/// <param name="Image">The image's path under the asset root.</param>
/// <param name="Slice">The slice, or null for the whole image.</param>
public readonly record struct DraggedFrame(string Image, SpriteSlice? Slice)
{
    /// <summary>What it is called: the slice's name, or the image's file name without its extension.</summary>
    public string Name => Slice is { Name.Length: > 0 } slice ? slice.Name : Path.GetFileNameWithoutExtension(Image);
}

/// <summary>The clip and controller <see cref="SpriteAnimation.Make"/> made, and the frame the sprite shows first.</summary>
/// <param name="Clip">The clip file's path under the asset root.</param>
/// <param name="Controller">The controller's path under the asset root.</param>
/// <param name="ControllerId">The controller's identity, which the sprite's Animator names it by.</param>
/// <param name="First">The first frame, which the sprite shows until it plays.</param>
public sealed record MadeAnimation(string Clip, string Controller, AssetGuid ControllerId, DraggedFrame First);

/// <summary>
/// Images or slices dragged together and let go of in the Scene panel or the hierarchy, made into a
/// sprite that plays them: a clip of them, a sample each at twelve a second, looping, and a
/// controller with one state playing it, both made beside the first image, with no name to type.
/// </summary>
/// <remarks>
/// <para>
/// <b>Frames in the natural order of their names</b>, a number in a name read as a number:
/// <c>walk_2</c> before <c>walk_10</c>, whatever order they were picked in.
/// </para>
/// <para>
/// <b>Named after the first image</b>, a number at the end of its name left off - <c>walk.anim</c>
/// for <c>walk_0.png</c> to <c>walk_7.png</c> - and numbered where a file of that name is there, as
/// a file made in the Project panel is.
/// </para>
/// </remarks>
public static partial class SpriteAnimation
{
    /// <summary>The frames in the natural order of their names; see the class's notes.</summary>
    /// <param name="frames">What was dragged, in any order.</param>
    public static IReadOnlyList<DraggedFrame> Ordered(IEnumerable<DraggedFrame> frames)
    {
        ArgumentNullException.ThrowIfNull(frames);
        return [.. frames.OrderBy(frame => frame.Name, Comparer<string>.Create(Natural))];
    }

    /// <summary>
    /// Writes the clip of <paramref name="frames"/>, in their natural order, and a controller playing
    /// it, beside the first image, and gives both their identities.
    /// </summary>
    /// <param name="database">The asset folder's identities.</param>
    /// <param name="frames">What was dragged: two or more.</param>
    /// <param name="why">Why nothing was made, or null where it was.</param>
    /// <returns>What was made, or null where nothing was.</returns>
    public static MadeAnimation? Make(AssetDatabase database, IReadOnlyList<DraggedFrame> frames, out string? why)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(frames);
        why = null;
        if (frames.Count == 0 || database.Root.Length == 0)
        {
            why = "Nothing was dragged under the assets";
            return null;
        }

        IReadOnlyList<DraggedFrame> ordered = Ordered(frames);
        DraggedFrame first = ordered[0];
        string folder = (Path.GetDirectoryName(first.Image) ?? string.Empty).Replace('\\', '/');
        string name = NameOf(first.Image);

        var clip = AnimationClipDocument.Of(ordered.Select(frame => (frame.Image, database.IdOf(frame.Image), frame.Slice?.Id)));
        why = AssetFiles.MakeFile(database.Root, folder, name, AnimationClipFiles.Extension, clip.Text(), out string clipPath);
        if (why is not null)
        {
            return null;
        }

        if (!database.Set(clipPath, ImportSettings.NothingSaid) || database.IdOf(clipPath) is not { Known: true } clipId)
        {
            why = $"{clipPath} was written but could not be given an identity";
            return null;
        }

        var controller = new ControllerDocument();
        controller.Layers.Add(new ControllerLayer
        {
            Name = "Base",
            States = { new ControllerState { Name = Path.GetFileNameWithoutExtension(clipPath), Clip = clipPath, Model = clipId } },
        });
        why = AssetFiles.MakeFile(database.Root, folder, name, ControllerFiles.Extension, controller.Text(), out string controllerPath);
        if (why is not null)
        {
            return null;
        }

        if (!database.Set(controllerPath, ImportSettings.NothingSaid) || database.IdOf(controllerPath) is not { Known: true } controllerId)
        {
            why = $"{controllerPath} was written but could not be given an identity";
            return null;
        }

        return new MadeAnimation(clipPath, controllerPath, controllerId, first);
    }

    /// <summary>What the clip and controller of frames starting at <paramref name="image"/> are called: its name, a number at the end left off.</summary>
    /// <param name="image">The first frame's image, by its path.</param>
    public static string NameOf(string image)
    {
        string stem = Path.GetFileNameWithoutExtension(image);
        string bare = TrailingNumber().Replace(stem, string.Empty);
        return bare.Length > 0 ? bare : stem.Length > 0 ? stem : "Animation";
    }

    /// <summary>
    /// Compares two names as a person reads them: a run of digits by the number it is, the rest
    /// letter by letter, ignoring case, and two the same that way by their own order.
    /// </summary>
    public static int Natural(string? a, string? b)
    {
        if (ReferenceEquals(a, b))
        {
            return 0;
        }

        if (a is null || b is null)
        {
            return a is null ? -1 : 1;
        }

        int i = 0;
        int j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsAsciiDigit(a[i]) && char.IsAsciiDigit(b[j]))
            {
                int startA = i;
                int startB = j;
                while (i < a.Length && char.IsAsciiDigit(a[i]))
                {
                    i++;
                }

                while (j < b.Length && char.IsAsciiDigit(b[j]))
                {
                    j++;
                }

                ReadOnlySpan<char> numberA = a.AsSpan(startA, i - startA).TrimStart('0');
                ReadOnlySpan<char> numberB = b.AsSpan(startB, j - startB).TrimStart('0');
                int digits = numberA.Length.CompareTo(numberB.Length);
                if (digits != 0)
                {
                    return digits;
                }

                int same = numberA.CompareTo(numberB, StringComparison.Ordinal);
                if (same != 0)
                {
                    return same;
                }

                continue;
            }

            int letter = char.ToUpperInvariant(a[i]).CompareTo(char.ToUpperInvariant(b[j]));
            if (letter != 0)
            {
                return letter;
            }

            i++;
            j++;
        }

        int left = (a.Length - i).CompareTo(b.Length - j);
        return left != 0 ? left : string.CompareOrdinal(a, b);
    }

    [GeneratedRegex(@"[\s_\-.]*\d+$")]
    private static partial Regex TrailingNumber();
}
