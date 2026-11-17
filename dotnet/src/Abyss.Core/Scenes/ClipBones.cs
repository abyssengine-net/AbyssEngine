namespace Abyss.Core.Scenes;

/// <summary>
/// Which bone of a skeleton each bone a clip moves lands on, as the engine fits a clip to the
/// skeleton of the animator playing it: by its path where the skeleton has it, else the bone whose
/// path is the clip's with nodes at its top added or taken away, else the one bone of its name
/// where the clip, too, moves only one of that name. So a clip of a file whose lone top node was
/// folded into the model, <c>Dino_Center/Spine1</c>, lands on <c>Root/Dino_Center/Spine1</c> of a
/// model of the same skeleton whose top was kept.
/// </summary>
/// <remarks>The engine's own is <c>abyss_core::model::animation::fit</c>; the two say the same.</remarks>
public static class ClipBones
{
    /// <summary>What <see cref="Fit"/> says of a bone that lands nowhere.</summary>
    public const int Nowhere = -1;

    /// <summary>
    /// Where each of <paramref name="targets"/>, a clip's bones by their paths, lands in
    /// <paramref name="skeleton"/>, a model's nodes by theirs: its place there, or
    /// <see cref="Nowhere"/> — no bone of its name, or none decided, two of its name whose paths are
    /// not its own. The model's root, a path of no names, lands on a root of none if the skeleton
    /// lists one, and nowhere else.
    /// </summary>
    public static int[] Fit(IReadOnlyList<IReadOnlyList<string>> targets, IReadOnlyList<IReadOnlyList<string>> skeleton)
    {
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(skeleton);

        var held = new Dictionary<string, int>(StringComparer.Ordinal);
        var named = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        for (int at = 0; at < skeleton.Count; at++)
        {
            held.TryAdd(Key(skeleton[at]), at);
            if (skeleton[at].Count > 0)
            {
                string last = skeleton[at][^1];
                if (!named.TryGetValue(last, out List<int>? bones))
                {
                    bones = [];
                    named[last] = bones;
                }

                bones.Add(at);
            }
        }

        var channelsNamed = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (IReadOnlyList<string> target in targets.Where(target => target.Count > 0))
        {
            channelsNamed[target[^1]] = channelsNamed.GetValueOrDefault(target[^1]) + 1;
        }

        int[] landed = new int[targets.Count];
        for (int at = 0; at < targets.Count; at++)
        {
            IReadOnlyList<string> path = targets[at];
            if (held.TryGetValue(Key(path), out int same))
            {
                landed[at] = same;
                continue;
            }

            if (path.Count == 0 || !named.TryGetValue(path[^1], out List<int>? bones))
            {
                landed[at] = Nowhere;
                continue;
            }

            // A bone whose path ends as the target's, or the target's as its: the same below the top.
            int whole = Nowhere;
            bool tied = false;
            foreach (int bone in bones)
            {
                int shorter = Math.Min(skeleton[bone].Count, path.Count);
                bool agrees = true;
                for (int back = 1; back <= shorter && agrees; back++)
                {
                    agrees = string.Equals(skeleton[bone][^back], path[^back], StringComparison.Ordinal);
                }

                if (agrees)
                {
                    tied |= whole != Nowhere;
                    whole = bone;
                }
            }

            landed[at] = whole != Nowhere && !tied ? whole
                : whole == Nowhere && bones.Count == 1 && channelsNamed.GetValueOrDefault(path[^1]) == 1 ? bones[0]
                : Nowhere;
        }

        return landed;
    }

    /// <summary>A path as one text, its names apart by a character no name holds.</summary>
    private static string Key(IReadOnlyList<string> path) => string.Join('\u001f', path);
}
