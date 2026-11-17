namespace Abyss.Editor.ViewModels;

/// <summary>One of a shader's variants as its inspector lists it.</summary>
/// <param name="Number">Its place in the list, from one: the order it was first drawn.</param>
/// <param name="Switches">Its own switches: those not every variant of the shader has.</param>
/// <param name="Size">How big its SPIR-V is, or empty while it has not been compiled.</param>
public sealed record VariantRow(int Number, IReadOnlyList<string> Switches, string Size)
{
    /// <summary>Whether it has not been compiled yet.</summary>
    public bool Pending => Size.Length == 0;
}

/// <summary>
/// A shader picked in the Project panel: what its variants were compiled to, and its text.
/// </summary>
/// <remarks>
/// <para>
/// <b>Compiled</b>, first: how many variants drawing has asked it for and how many are compiled,
/// how big their SPIR-V is and how big packed, what is compiling and what went wrong; then a row
/// a variant. The switches every variant has are folded into one line, <see cref="Shared"/>, so a
/// row shows only its own — what makes it another program — and its size.
/// </para>
/// <para><b>Text</b>, under it: the file, as a script's is shown (<see cref="ScriptViewModel"/>).</para>
/// </remarks>
public sealed class ShaderViewModel : InspectedFileViewModel
{
    private readonly ShaderVariants? _variants;
    private int _version = -1;
    private string _counts = string.Empty;
    private string _sizes = string.Empty;
    private IReadOnlyList<string> _shared = [];
    private IReadOnlyList<VariantRow> _rows = [];

    /// <summary>Shows a shader.</summary>
    /// <param name="path">The file, as the Project panel names it: from the game's folder.</param>
    /// <param name="shader">The shader, by its path in the <c>shaders</c> folder, as the engine knows it.</param>
    /// <param name="onDisk">The whole path to the file.</param>
    /// <param name="variants">The project's compiled variants, or null with no project.</param>
    /// <param name="open">Opens the file, given its whole path, as a double-click on its row does.</param>
    public ShaderViewModel(string path, string shader, string onDisk, ShaderVariants? variants, Action<string> open)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(shader);

        Path = path;
        Shader = shader;
        _variants = variants;
        Text = new ScriptViewModel(path, onDisk, null, open, "shader");
        Clear = new RelayCommand(() =>
        {
            _variants?.Clear(Shader);
            Refresh();
        }, () => _variants is not null && _rows.Count > 0);
        Refresh();
    }

    /// <inheritdoc/>
    public override string Path { get; }

    /// <inheritdoc/>
    public override string Kind => "shader";

    /// <summary>The shader, by its path in the <c>shaders</c> folder.</summary>
    public string Shader { get; }

    /// <summary>The file's text.</summary>
    public ScriptViewModel Text { get; }

    /// <summary>How many variants were collected and how many compiled: <c>6 collected · 6 compiled</c>.</summary>
    public string Counts => _counts;

    /// <summary>How big the compiled ones' SPIR-V is, and packed: <c>356 KB · 189 KB packed</c>; empty with none.</summary>
    public string Sizes => _sizes;

    /// <summary>The switches every variant has, in name order.</summary>
    public IReadOnlyList<string> Shared => _shared;

    /// <summary>A row a variant, in the order each was first drawn.</summary>
    public IReadOnlyList<VariantRow> Rows => _rows;

    /// <summary>Whether its variants are compiling.</summary>
    public bool Compiling => _variants?.IsCompiling(Shader) ?? false;

    /// <summary>What the status bar says while they do, or empty.</summary>
    public string CompilingNote => Compiling ? _variants?.Status ?? "Compiling" : string.Empty;

    /// <summary>What went wrong compiling it the last time it was tried, or empty.</summary>
    public string Problem => _variants?.ProblemOf(Shader) ?? string.Empty;

    /// <summary>What is said where there are no variants yet.</summary>
    public string NoVariants => _rows.Count > 0
        ? string.Empty
        : _variants is null ? "Compiled in a project's cache." : "None yet: each is collected the first time something running the shader is drawn.";

    /// <summary>Forgets its variants and deletes their SPIR-V; each is collected again as it is drawn.</summary>
    public RelayCommand Clear { get; }

    /// <summary>
    /// Reads its variants again if they changed: what the inspector asks every frame while it shows
    /// the shader, a comparison when they did not. Its text is the inspector's to read again, as a
    /// script's is (<see cref="ScriptViewModel.Refresh"/>).
    /// </summary>
    /// <returns>Whether they say something else now.</returns>
    public bool Refresh()
    {
        int version = _variants?.VersionOf(Shader) ?? 0;

        if (version == _version)
        {
            return false;
        }

        _version = version;
        IReadOnlyList<CachedVariant> held = _variants?.Cache.Of(Shader) ?? [];

        List<string[]> switches = [.. held.Select(variant => variant.Switches.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Shown).ToArray())];
        HashSet<string> shared = switches.Count == 0 ? [] : [.. switches[0]];
        foreach (string[] own in switches.Skip(1))
        {
            shared.IntersectWith(own);
        }

        _shared = [.. shared.Order(StringComparer.Ordinal)];
        _rows = [.. held.Select((variant, at) => new VariantRow(
            at + 1,
            [.. switches[at].Where(word => !shared.Contains(word))],
            variant.Compiled ? ImportViewModel.Bytes(variant.Made.Bytes) : string.Empty))];

        int compiled = held.Count(variant => variant.Compiled);
        _counts = $"{held.Count} collected · {compiled} compiled";

        ulong bytes = 0;
        ulong packed = 0;
        foreach (CachedVariant variant in held.Where(variant => variant.Compiled))
        {
            bytes += variant.Made.Bytes;
            packed += variant.Made.Packed;
        }

        _sizes = compiled == 0 ? string.Empty : $"{ImportViewModel.Bytes(bytes)} · {ImportViewModel.Bytes(packed)} packed";

        Notify(string.Empty);
        Clear.Revalidate();
        return true;
    }

    /// <summary>A switch as a person reads it: an unsigned number without WGSL's <c>u</c>.</summary>
    private static string Shown(string word) =>
        word.Length > 2 && word[^1] == 'u' && char.IsAsciiDigit(word[^2]) && word.Contains('=') ? word[..^1] : word;
}
