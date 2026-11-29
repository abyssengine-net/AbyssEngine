using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>A variant's row on the Shader Variants page.</summary>
/// <param name="Number">Its number among its shader's, from 1.</param>
/// <param name="Switches">Its switches, as the engine writes them.</param>
/// <param name="Own">Its own switches as a person reads them: those not every variant of its shader has.</param>
/// <param name="Size">How big its SPIR-V is, or that it is not compiled yet.</param>
public sealed record VariantListRow(int Number, string Switches, IReadOnlyList<string> Own, string Size);

/// <summary>A shader's section on the Shader Variants page.</summary>
/// <param name="Shader">The shader, by its path in its <c>shaders</c> folder, as the engine names it.</param>
/// <param name="Name">The shader as the list's file names it: <c>shaders/glow.wgsl</c>, <c>acme.demo://noise.wesl</c>.</param>
/// <param name="Shared">The switches every variant of it has, as a person reads them, in order.</param>
/// <param name="Rows">A row a variant.</param>
/// <param name="InGame">
/// Whether the game has the shader: one renamed or deleted keeps its variants in the list, which a
/// build passes over, until they are cleared. Not cleared for it, as a package's shaders are not
/// there until its packages are restored.
/// </param>
public sealed record VariantListSection(string Shader, string Name, IReadOnlyList<string> Shared, IReadOnlyList<VariantListRow> Rows, bool InGame = true);

/// <summary>A switch of the variant being made, as its chip shows it.</summary>
/// <param name="Switch">The switch, as the engine writes it.</param>
/// <param name="Shown">As a person reads it.</param>
/// <param name="Kept">Whether the variant has it: one dropped is shown struck through, to be given back.</param>
/// <param name="Added">Whether it was added to the copy, not in the variant it was copied from.</param>
public sealed record DraftSwitch(string Switch, string Shown, bool Kept, bool Added);

/// <summary>A switch the variant being made could be given, as the list under + Switch offers it.</summary>
/// <param name="Switch">The switch, as the engine writes it.</param>
/// <param name="Shown">As a person reads it.</param>
/// <param name="Where">Which variants have it: <c>in #2</c>, or another shader's.</param>
public sealed record SwitchSuggestion(string Switch, string Shown, string Where);

/// <summary>
/// Project Settings' Shader Variants: <c>settings/shader-variants.json</c>, one section per shader and
/// one row per variant, with its own switches on the row and the switches every variant of the
/// shader shares folded into one line, as the shader's Inspector shows them
/// (<see cref="ShaderViewModel"/>).
/// </summary>
/// <remarks>
/// <para>
/// A variant is added by copying one and changing its switches: each switch is a chip clicked to drop
/// or restore it, and + Switch offers every switch of the game's variants, filtered as typed, or a new
/// name. This is for variants the editor never draws, such as one a game's code makes on one platform
/// only. A copy identical to an existing variant names it and is not added.
/// </para>
/// <para>
/// Clear All asks first, on the page, since it empties a file the team commits; a row's remove and a
/// section's Clear do not.
/// </para>
/// <para>Interface thread.</para>
/// </remarks>
public sealed class ShaderVariantsPageViewModel
{
    /// <summary>How many switches the list under + Switch offers at most.</summary>
    public const int MostSuggestions = 12;

    private readonly ShaderVariants _variants;
    private readonly Func<IReadOnlyList<string>> _shaders;
    private List<VariantListSection> _sections = [];
    private int _version = -1;
    private string _root = "\0";
    private string _inGame = "\0";

    /// <param name="variants">The game's variants.</param>
    /// <param name="shaders">The game's shaders and its packages', as the engine names them: <see cref="ProjectViewModel.Shaders"/>.</param>
    public ShaderVariantsPageViewModel(ShaderVariants variants, Func<IReadOnlyList<string>> shaders)
    {
        ArgumentNullException.ThrowIfNull(variants);
        ArgumentNullException.ThrowIfNull(shaders);
        _variants = variants;
        _shaders = shaders;
    }

    /// <summary>Whether a game is open, whose variants these are.</summary>
    public bool HasGame => _variants.Cache.Root.Length > 0;

    /// <summary>Why the game's list could not be read or written, said in amber on the page; null when it could.</summary>
    public string? Problem =>
        _variants.Cache.Problem is { } problem && problem.StartsWith(ShaderVariantList.PathName, StringComparison.Ordinal) ? problem : null;

    /// <summary>Every shader with a variant, in order.</summary>
    public IReadOnlyList<VariantListSection> Sections
    {
        get
        {
            Refresh();
            return _sections;
        }
    }

    /// <summary>How many variants of how many shaders: <c>9 variants of 5 shaders</c>.</summary>
    public string Summary
    {
        get
        {
            IReadOnlyList<VariantListSection> sections = Sections;
            int variants = sections.Sum(section => section.Rows.Count);
            return $"{variants} variant{(variants == 1 ? "" : "s")} of {sections.Count} shader{(sections.Count == 1 ? "" : "s")}";
        }
    }

    /// <summary>Whether Clear All is waiting for its answer.</summary>
    public bool AskingClearAll { get; private set; }

    /// <summary>What Clear All asks before it empties the list.</summary>
    public string ClearAllQuestion => $"Clear all {Summary}? Each is collected again as it is drawn.";

    /// <summary>The shader the variant being made is of; null while none is.</summary>
    public string? DraftShader { get; private set; }

    /// <summary>The number of the variant the one being made was copied from.</summary>
    public int DraftFrom { get; private set; }

    private readonly List<DraftSwitch> _draft = [];
    private HashSet<string> _draftShared = new(StringComparer.Ordinal);

    /// <summary>The switches of the variant being made that are not every variant's, in order: its own, and those added.</summary>
    public IReadOnlyList<DraftSwitch> DraftOwn => [.. _draft.Where(each => !_draftShared.Contains(each.Switch))];

    /// <summary>The switches of the variant being made that every variant of its shader has, folded away on the page.</summary>
    public IReadOnlyList<DraftSwitch> DraftShared => [.. _draft.Where(each => _draftShared.Contains(each.Switch))];

    /// <summary>The variant being made, its switches as the engine writes them; empty with none being made.</summary>
    public string DraftSwitches =>
        DraftShader is null ? string.Empty : Canonical(string.Join(' ', _draft.Where(each => each.Kept).Select(each => each.Switch))) ?? string.Empty;

    /// <summary>The number of the variant already there that the one being made is the same as, or null.</summary>
    public int? DraftSameAs =>
        DraftShader is { } shader && Sections.FirstOrDefault(section => section.Shader == shader) is { } held
            ? held.Rows.FirstOrDefault(row => row.Switches == DraftSwitches)?.Number
            : null;

    /// <summary>Why the variant being made cannot be added - the same as one there - or null when it can.</summary>
    public string? WhyNotAdd => DraftShader is null ? "No variant is being made" : DraftSameAs is { } same ? $"The same as #{same}" : null;

    /// <summary>Reads the variants again if they changed; says whether they did.</summary>
    public bool Refresh()
    {
        int version = _variants.Version;
        IReadOnlyList<string> shaders = _shaders();
        string inGame = string.Join('\n', shaders);
        if (version == _version && _root == _variants.Cache.Root && inGame == _inGame)
        {
            return false;
        }

        _version = version;
        _root = _variants.Cache.Root;
        _inGame = inGame;
        var known = new HashSet<string>(shaders, StringComparer.Ordinal);
        _sections = [.. _variants.Cache.Shaders.Select(shader => Section(shader, known.Contains(shader))).Where(section => section.Rows.Count > 0)];
        if (DraftShader is { } shader && _sections.All(section => section.Shader != shader))
        {
            Cancel();
        }

        return true;
    }

    /// <summary>Opens a copy of a variant under it, to change its switches and add it.</summary>
    /// <param name="shader">The shader, as <see cref="VariantListSection.Shader"/> names it.</param>
    /// <param name="number">The variant's number.</param>
    public void Copy(string shader, int number)
    {
        ArgumentException.ThrowIfNullOrEmpty(shader);

        VariantListSection? section = Sections.FirstOrDefault(each => each.Shader == shader);
        VariantListRow? row = section?.Rows.FirstOrDefault(each => each.Number == number);
        if (section is null || row is null)
        {
            return;
        }

        IReadOnlyList<CachedVariant> held = _variants.Cache.Of(shader);
        HashSet<string> shared = held.Count == 0 ? [] : [.. Words(held[0].Switches)];
        foreach (CachedVariant variant in held.Skip(1))
        {
            shared.IntersectWith(Words(variant.Switches));
        }

        AskingClearAll = false;
        DraftShader = shader;
        DraftFrom = number;
        _draftShared = new HashSet<string>(shared, StringComparer.Ordinal);
        _draft.Clear();
        _draft.AddRange(Words(row.Switches).Select(word => new DraftSwitch(word, Shown(word), true, false)));
    }

    /// <summary>Drops a switch of the variant being made, or gives back one dropped; one added is taken away.</summary>
    /// <param name="word">The switch, as <see cref="DraftSwitch.Switch"/> has it.</param>
    public void Toggle(string word)
    {
        int at = _draft.FindIndex(each => each.Switch == word);
        if (at < 0)
        {
            return;
        }

        if (_draft[at].Added)
        {
            _draft.RemoveAt(at);
            return;
        }

        _draft[at] = _draft[at] with { Kept = !_draft[at].Kept };
    }

    /// <summary>
    /// Gives the variant being made a switch: one offered, or a name of its own as the engine reads
    /// one - <c>NAME</c>, <c>NAME=false</c>, <c>NAME=3</c>, <c>NAME=3u</c> - and back one it was
    /// copied with and dropped.
    /// </summary>
    /// <param name="typed">The switch.</param>
    /// <returns>Why it cannot be one, or null when it was given.</returns>
    public string? Give(string typed)
    {
        ArgumentNullException.ThrowIfNull(typed);

        string word = typed.Trim();
        if (DraftShader is null)
        {
            return "No variant is being made";
        }

        if (word.Length == 0 || word.Any(char.IsWhiteSpace) || Canonical(word) is not { } canonical)
        {
            return $"{word} is not a switch: a switch is a name, and after = a value, as NAME=3 or NAME=false";
        }

        string name = NameOf(canonical);
        int at = _draft.FindIndex(each => NameOf(each.Switch) == name);
        if (at >= 0 && _draft[at].Switch == canonical)
        {
            _draft[at] = _draft[at] with { Kept = true };
            return null;
        }

        // A switch of the same name with another value is the one given now.
        if (at >= 0)
        {
            _draft.RemoveAt(at);
        }

        _draft.Add(new DraftSwitch(canonical, Shown(canonical), true, true));
        return null;
    }

    /// <summary>
    /// What + Switch offers for <paramref name="typed"/>: every switch any of the game's variants
    /// has and the variant being made has not, its letters' case aside, its own shader's first.
    /// </summary>
    public IReadOnlyList<SwitchSuggestion> Suggestions(string typed)
    {
        ArgumentNullException.ThrowIfNull(typed);

        if (DraftShader is not { } shader)
        {
            return [];
        }

        string looked = typed.Trim();
        HashSet<string> kept = [.. _draft.Where(each => each.Kept).Select(each => each.Switch)];
        var offered = new Dictionary<string, SwitchSuggestion>(StringComparer.Ordinal);

        // Its own shader's variants first, by number; then every other shader's, in order.
        foreach (VariantListSection section in Sections.OrderBy(section => section.Shader == shader ? 0 : 1))
        {
            foreach (VariantListRow row in section.Rows)
            {
                foreach (string word in Words(row.Switches).Where(word => !kept.Contains(word) && !offered.ContainsKey(word)))
                {
                    if (looked.Length > 0 && !Shown(word).Contains(looked, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string where = section.Shader == shader
                        ? "in " + string.Join(", ", section.Rows.Where(other => Words(other.Switches).Contains(word)).Select(other => $"#{other.Number}"))
                        : "in " + Path.GetFileName(section.Name);
                    offered[word] = new SwitchSuggestion(word, Shown(word), where);
                }
            }
        }

        return [.. offered.Values.Take(MostSuggestions)];
    }

    /// <summary>Adds the variant being made to the game's list, and closes it; says whether it was added.</summary>
    public bool Add()
    {
        if (DraftShader is not { } shader || WhyNotAdd is not null)
        {
            return false;
        }

        string switches = DraftSwitches;
        Cancel();
        _variants.Add(shader, switches);
        return true;
    }

    /// <summary>Closes the variant being made without adding it.</summary>
    public void Cancel()
    {
        DraftShader = null;
        DraftFrom = 0;
        _draft.Clear();
        _draftShared.Clear();
    }

    /// <summary>Takes a variant out of the game's list and deletes what it compiled to.</summary>
    /// <param name="shader">The shader, as <see cref="VariantListSection.Shader"/> names it.</param>
    /// <param name="number">The variant's number.</param>
    public void Remove(string shader, int number)
    {
        ArgumentException.ThrowIfNullOrEmpty(shader);

        if (Sections.FirstOrDefault(each => each.Shader == shader)?.Rows.FirstOrDefault(each => each.Number == number) is not { } row)
        {
            return;
        }

        if (DraftShader == shader)
        {
            Cancel();
        }

        _variants.Remove(shader, row.Switches);
    }

    /// <summary>Takes every variant of a shader out of the game's list; see <see cref="ShaderVariants.Clear"/>.</summary>
    /// <param name="shader">The shader, as <see cref="VariantListSection.Shader"/> names it.</param>
    public void Clear(string shader)
    {
        ArgumentException.ThrowIfNullOrEmpty(shader);

        if (DraftShader == shader)
        {
            Cancel();
        }

        _variants.Clear(shader);
    }

    /// <summary>Asks whether to clear the whole list, on the page: Clear All.</summary>
    public void AskClearAll()
    {
        if (Sections.Count > 0)
        {
            AskingClearAll = true;
        }
    }

    /// <summary>Clear All answered no.</summary>
    public void KeepAll() => AskingClearAll = false;

    /// <summary>Clear All answered yes: empties the game's list; see <see cref="ShaderVariants.ClearAll"/>.</summary>
    public void ClearAll()
    {
        if (!AskingClearAll)
        {
            return;
        }

        AskingClearAll = false;
        Cancel();
        _variants.ClearAll();
    }

    /// <summary>A shader's section, as the cache and the game's list hold it, and whether the game has it.</summary>
    private VariantListSection Section(string shader, bool inGame)
    {
        IReadOnlyList<CachedVariant> held = _variants.Cache.Of(shader);
        List<string[]> switches = [.. held.Select(variant => Words(variant.Switches).Select(Shown).ToArray())];
        HashSet<string> shared = switches.Count == 0 ? [] : [.. switches[0]];
        foreach (string[] own in switches.Skip(1))
        {
            shared.IntersectWith(own);
        }

        bool compiling = _variants.IsCompiling(shader);
        List<VariantListRow> rows = [.. held.Select((variant, at) => new VariantListRow(
            at + 1,
            variant.Switches,
            [.. switches[at].Where(word => !shared.Contains(word))],
            variant.Compiled ? ImportViewModel.Bytes(variant.Made.Bytes) : compiling ? "compiling" : "not compiled"))];

        string name = shader.Contains("://", StringComparison.Ordinal) ? shader : "shaders/" + shader;
        return new VariantListSection(shader, name, [.. shared.Order(StringComparer.Ordinal)], rows, inGame);
    }

    /// <summary>A variant's switches, one a word.</summary>
    private static string[] Words(string switches) => switches.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>A switch's name, before its value.</summary>
    private static string NameOf(string word) => word.Split('=', 2)[0];

    /// <summary>A variant as the engine writes it - each switch once, in name order - or null for words that are not switches.</summary>
    private static string? Canonical(string switches)
    {
        if (switches.Trim().Length == 0)
        {
            return string.Empty;
        }

        try
        {
            return ShaderCompiler.VariantsFor(ShaderTarget.Native, switches)[0];
        }
        catch (AbyssException)
        {
            return null;
        }
    }

    /// <summary>A switch as a person reads it: an unsigned number without WGSL's <c>u</c>.</summary>
    internal static string Shown(string word) =>
        word.Length > 2 && word[^1] == 'u' && char.IsAsciiDigit(word[^2]) && word.Contains('=') ? word[..^1] : word;
}
