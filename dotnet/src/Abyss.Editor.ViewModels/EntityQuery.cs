namespace Abyss.Editor.ViewModels;

/// <summary>What somebody typed into the hierarchy's search box, taken apart once.</summary>
/// <remarks>
/// <para>
/// <b>Terms are separated by spaces and every one of them has to hold</b>, whatever its case. A
/// plain term is looked for in what the row reads — its name, or <c>#412</c> for an entity nothing
/// named. <c>t:</c> or <c>type:</c> followed by some text is looked for in the names of the
/// components the entity carries, and <c>t=</c> names one exactly. So <c>t:spin</c> is "which of
/// these has a <c>Spin</c> on it", and <c>t:spin lamp</c> narrows that to the ones whose name says
/// lamp.
/// </para>
/// <para>
/// <b>A type term matches the component's own name</b>, and nothing above it: a Bevy component
/// has no parent class, so there is nothing to walk up to. A game's component is named in full,
/// <c>Abyss.Orbit.Wobble</c>, and <c>t=Wobble</c> names it too.
/// </para>
/// <para>
/// <b>A prefix this does not know is text.</b> It is looked for in the row, because
/// <c>Door:Left</c> is a name somebody can give an entity and a search box that could not find it
/// would be wrong about the one thing it is for. A mistyped prefix then finds nothing, and the
/// header says so.
/// </para>
/// <para>
/// <b>An empty type term asks nothing.</b> <c>t:</c> on its own is somebody about to type a
/// component name, so it leaves the tree as it was rather than flashing "nothing matches" between
/// two keystrokes.
/// </para>
/// </remarks>
public sealed class EntityQuery
{
    private readonly string[] _text;
    private readonly string[] _partial;
    private readonly string[] _exact;

    private EntityQuery(string[] text, string[] partial, string[] exact)
    {
        _text = text;
        _partial = partial;
        _exact = exact;
    }

    /// <summary>A query that asks nothing, which every entity satisfies.</summary>
    public static EntityQuery None { get; } = new([], [], []);

    /// <summary>Whether this asks anything at all.</summary>
    public bool IsEmpty => _text.Length == 0 && _partial.Length == 0 && _exact.Length == 0;

    /// <summary>Whether any term is about what an entity carries rather than what it reads.</summary>
    public bool AsksWhatItCarries => _partial.Length > 0 || _exact.Length > 0;

    /// <summary>Takes a search box's text apart.</summary>
    /// <param name="typed">What was typed; null reads as nothing.</param>
    public static EntityQuery Parse(string? typed)
    {
        if (string.IsNullOrWhiteSpace(typed))
        {
            return None;
        }

        List<string> text = [];
        List<string> partial = [];
        List<string> exact = [];

        foreach (string term in typed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if ((After(term, "t:") ?? After(term, "type:")) is { } some)
            {
                // Empty is somebody still typing; see the remarks.
                if (some.Length > 0)
                {
                    partial.Add(some);
                }

                continue;
            }

            if ((After(term, "t=") ?? After(term, "type=")) is { } named)
            {
                if (named.Length > 0)
                {
                    exact.Add(named);
                }

                continue;
            }

            text.Add(term);
        }

        return text.Count == 0 && partial.Count == 0 && exact.Count == 0
            ? None
            : new EntityQuery([.. text], [.. partial], [.. exact]);
    }

    /// <summary>Whether a row that reads <paramref name="label"/> is one this asks for.</summary>
    public bool MatchesLabel(string label)
    {
        ArgumentNullException.ThrowIfNull(label);

        foreach (string term in _text)
        {
            if (!label.Contains(term, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether an entity carrying these components is one this asks for.</summary>
    /// <remarks>
    /// Each term has to be satisfied by <i>some</i> component, and different terms may be
    /// satisfied by different ones — <c>t:spin t:mesh</c> is an entity with a spin and a mesh,
    /// which is what anyone typing it means.
    /// </remarks>
    public bool MatchesCarried(IReadOnlyList<string> carries)
    {
        ArgumentNullException.ThrowIfNull(carries);

        foreach (string term in _partial)
        {
            if (!Any(carries, term, exactly: false))
            {
                return false;
            }
        }

        foreach (string term in _exact)
        {
            if (!Any(carries, term, exactly: true))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The rest of a term after a prefix, ignoring case, or null if it has another one.</summary>
    private static string? After(string term, string prefix) =>
        term.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? term[prefix.Length..] : null;

    private static bool Any(IReadOnlyList<string> carries, string term, bool exactly)
    {
        foreach (string component in carries)
        {
            // A game's component is named in full, Abyss.Orbit.Wobble, and named exactly by its own
            // name, the last word of it, as well.
            bool found = exactly
                ? string.Equals(component, term, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(component[(component.LastIndexOf('.') + 1)..], term, StringComparison.OrdinalIgnoreCase)
                : component.Contains(term, StringComparison.OrdinalIgnoreCase);

            if (found)
            {
                return true;
            }
        }

        return false;
    }
}
