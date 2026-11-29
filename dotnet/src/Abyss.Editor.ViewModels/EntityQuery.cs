namespace Abyss.Editor.ViewModels;

/// <summary>The text typed into the hierarchy's search box, parsed once.</summary>
/// <remarks>
/// <para>
/// Terms are separated by spaces and all must match, ignoring case. A plain term is matched against
/// the row's text: its name, or <c>#412</c> for an unnamed entity. <c>t:</c> or <c>type:</c> followed
/// by text is matched against the names of the entity's components, and <c>t=</c> names one exactly,
/// so <c>t:spin lamp</c> finds entities with a <c>Spin</c> whose name contains lamp.
/// </para>
/// <para>
/// A type term matches the component's own name only; Bevy components have no base class to walk up
/// to. A game's component's full name is <c>Abyss.Orbit.Wobble</c>, and <c>t=Wobble</c> names it too.
/// </para>
/// <para>
/// An unknown prefix is plain text, since <c>Door:Left</c> is a valid entity name; a mistyped prefix
/// then finds nothing, and the header says so. A lone <c>t:</c> matches everything, since a person
/// is about to type a component name, so the tree does not flash "nothing matches" between keys.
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
    /// satisfied by different ones - <c>t:spin t:mesh</c> is an entity with a spin and a mesh,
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
