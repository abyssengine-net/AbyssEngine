using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A data asset's file, <c>name.asset</c>, in the inspector: its fields as the Inspector's rows show a
/// component's, what its file says over what its kind starts as, each edit a change to undo written
/// to the file at once.
/// </summary>
/// <remarks>
/// <para>
/// <b>A kind no script declares</b> - renamed, or the game not built - has no rows: the file is left
/// as it is, and the inspector says what it says it is. So is a file that cannot be read.
/// </para>
/// <para>Interface thread.</para>
/// </remarks>
public sealed class DataAssetFileViewModel : InspectedFileViewModel, IComponentHost
{
    private readonly Func<string, AssetGuid> _idOf;
    private readonly Func<AssetGuid, string?> _pathOf;
    private readonly Action<Change> _edited;
    private byte[] _bytes;
    private int _gathering;
    private string? _gatheredBefore;
    private string? _gatheredWhat;
    private bool _gatheredAny;

    /// <summary>What a clip's curves write of data assets: nothing, which no clip reaches.</summary>
    private static readonly HashSet<string> NothingAnimated = new(StringComparer.Ordinal);

    /// <param name="path">The file, as the Project panel names it.</param>
    /// <param name="asset">The file under the asset root, which its changes name it by.</param>
    /// <param name="text">What it says now.</param>
    /// <param name="type">Its kind, as the world registered it; null for one no script declares.</param>
    /// <param name="idOf">What a path names, for a reference whose identity is not known.</param>
    /// <param name="pathOf">Where an asset a reference names is, written beside its identity.</param>
    /// <param name="edited">Told each edit, made a change, for the editor to write and keep for an undo.</param>
    public DataAssetFileViewModel(string path, string asset, string text, DataAssetType? type, Func<string, AssetGuid> idOf, Func<AssetGuid, string?> pathOf, Action<Change> edited)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(idOf);
        ArgumentNullException.ThrowIfNull(pathOf);
        ArgumentNullException.ThrowIfNull(edited);
        Path = path;
        Asset = asset;
        Type = type;
        Named = DataAssetFile.TypeOf(text);
        _idOf = idOf;
        _pathOf = pathOf;
        _edited = edited;
        _bytes = type is null ? [] : (byte[])type.Start.Clone();
        Component = type is null ? null : new ComponentViewModel(this, Snapshot());
        Load(text);
    }

    /// <inheritdoc/>
    public override string Path { get; }

    /// <summary>The file under the asset root.</summary>
    public string Asset { get; }

    /// <summary>Its kind, as the world registered it; null for one no script declares.</summary>
    public DataAssetType? Type { get; }

    /// <summary>The kind its file says it is, by the struct's full name; null for a file that does not say.</summary>
    public string? Named { get; }

    /// <inheritdoc/>
    public override string Kind => Type?.Title ?? "Data Asset";

    /// <summary>Its fields, as the Inspector's rows show a component's; null for a kind no script declares.</summary>
    public ComponentViewModel? Component { get; }

    /// <summary>What its file says now.</summary>
    public string Text { get; private set; } = string.Empty;

    /// <summary>Why it is shown without rows or cannot be changed, said above them; null where it can be.</summary>
    public string? Problem { get; private set; }

    /// <summary>Whether it is shown and never changed: what an importer made, which its next import makes again.</summary>
    public bool ReadOnly { get; init; }

    IReadOnlySet<string> IComponentHost.Animated => NothingAnimated;

    /// <summary>Shows what <paramref name="text"/> says: what an undo, or the file written outside the editor, leaves it.</summary>
    public void Load(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Text = text;
        if (Type is null)
        {
            Problem = Named is { } named
                ? $"It is a {named}, which no script of the game's declares: build the game, or put the struct back."
                : "It does not say what kind of data asset it is.";
            return;
        }

        (byte[] bytes, IReadOnlyList<string> problems) = DataAssetFile.Read(Type, text, Asset, _idOf);
        _bytes = bytes;
        Problem = problems.Count == 0 ? null : string.Join(" ", problems) + ". The file is left as it is.";
        Component?.Push(Snapshot());
    }

    IDisposable IComponentHost.Together(string? title)
    {
        if (_gathering++ == 0)
        {
            _gatheredBefore = Text;
            _gatheredWhat = title;
            _gatheredAny = false;
        }

        return new Gathering(this);
    }

    void IComponentHost.Across(ComponentViewModel component, Action<ComponentViewModel> act) => act(component);

    void IComponentHost.Edited(ComponentId component, ValueEdit edit)
    {
        if (Type is null || Problem is not null || ReadOnly)
        {
            return;
        }

        int width = edit.Kind.SizeOf();
        if (edit.Offset < 0 || edit.Offset + width > _bytes.Length)
        {
            return;
        }

        string before = Text;
        edit.Kind.Encode(edit.Value, _bytes.AsSpan(edit.Offset, width));
        string after = DataAssetFile.Write(Type, _bytes, _pathOf);
        Text = after;
        if (_gathering > 0)
        {
            _gatheredAny = true;
            _gatheredWhat ??= edit.What;
            return;
        }

        _edited(new DataAssetFileChange(Asset, before, after, edit.What));
    }

    void IComponentHost.Chose(ComponentId component, string path, string before, string after, string what)
    {
        // A struct of C#'s holds no enum of Bevy's: its enums are numbers, with their names in the hints.
    }

    private void Gathered()
    {
        if (--_gathering > 0 || !_gatheredAny)
        {
            return;
        }

        _edited(new DataAssetFileChange(Asset, _gatheredBefore!, Text, _gatheredWhat ?? Kind));
    }

    /// <summary>The asset as the Inspector's rows read a component: each field and its values, from the bytes it is now.</summary>
    private ComponentSnapshot Snapshot()
    {
        DataAssetType type = Type!;
        var fields = new List<FieldSnapshot>(type.Fields.Count);
        foreach (ComponentField field in type.Fields)
        {
            int width = field.Kind.SizeOf();
            var values = new FieldValue[field.Count];
            for (int i = 0; i < field.Count; i++)
            {
                values[i] = field.Kind.Decode(_bytes.AsSpan(field.Offset + (i * width), width));
            }

            fields.Add(new FieldSnapshot(field.Name, field.Offset, field.Kind, values));
        }

        return new ComponentSnapshot(new ComponentId(0), type.Title, type.Start.Length, Described: true, Readable: true, fields, Hints: type.Hints);
    }

    private sealed class Gathering(DataAssetFileViewModel file) : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            if (!_done)
            {
                _done = true;
                file.Gathered();
            }
        }
    }
}
