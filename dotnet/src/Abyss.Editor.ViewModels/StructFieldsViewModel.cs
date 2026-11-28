using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A struct's fields as the Inspector's rows show a component's, over its bytes: what a plugin's
/// window draws with <see cref="EditorUi.Fields{T}"/> - its own state, or another struct the world
/// describes. Each row's edit is written into the bytes at once, and is no step of the undo.
/// </summary>
/// <remarks>Interface thread.</remarks>
public sealed class StructFieldsViewModel : IComponentHost
{
    private static readonly HashSet<string> NothingAnimated = new(StringComparer.Ordinal);

    private readonly string _name;
    private readonly IReadOnlyList<ComponentField> _fields;
    private readonly IReadOnlyList<FieldHint> _hints;
    private readonly byte[] _bytes;

    /// <param name="name">What the struct is called.</param>
    /// <param name="fields">Its fields, as its layout has them.</param>
    /// <param name="hints">What its fields' attributes say of showing them.</param>
    /// <param name="size">How many bytes it is.</param>
    public StructFieldsViewModel(string name, IReadOnlyList<ComponentField> fields, IReadOnlyList<FieldHint> hints, int size)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(hints);
        ArgumentOutOfRangeException.ThrowIfNegative(size);
        _name = name;
        _fields = fields;
        _hints = hints;
        _bytes = new byte[size];
        Component = new ComponentViewModel(this, Snapshot());
    }

    /// <summary>Its fields, as the Inspector's rows show a component's: what the window draws.</summary>
    public ComponentViewModel Component { get; }

    /// <summary>How many bytes it is.</summary>
    public int Size => _bytes.Length;

    /// <summary>Whether a row was edited since it was last shown.</summary>
    public bool Edited { get; private set; }

    IReadOnlySet<string> IComponentHost.Animated => NothingAnimated;

    /// <summary>Shows the struct as <paramref name="bytes"/> hold it, for its rows to draw.</summary>
    /// <exception cref="ArgumentException">They are not as long as it.</exception>
    public void Show(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != _bytes.Length)
        {
            throw new ArgumentException($"{_name} is {_bytes.Length} bytes, not {bytes.Length}.", nameof(bytes));
        }

        bytes.CopyTo(_bytes);
        Edited = false;
        Component.Push(Snapshot());
    }

    /// <summary>Copies what its rows left into <paramref name="into"/>.</summary>
    /// <returns>Whether a row was edited since it was shown.</returns>
    public bool Take(Span<byte> into)
    {
        _bytes.CopyTo(into);
        return Edited;
    }

    IDisposable IComponentHost.Together(string? title) => Nothing.Instance;

    void IComponentHost.Across(ComponentViewModel component, Action<ComponentViewModel> act) => act(component);

    void IComponentHost.Edited(ComponentId component, ValueEdit edit)
    {
        int width = edit.Kind.SizeOf();
        if (edit.Offset < 0 || edit.Offset + width > _bytes.Length)
        {
            return;
        }

        edit.Kind.Encode(edit.Value, _bytes.AsSpan(edit.Offset, width));
        Edited = true;
    }

    void IComponentHost.Chose(ComponentId component, string path, string before, string after, string what)
    {
        // A struct of C#'s holds no enum of Bevy's: its enums are numbers, with their names in the hints.
    }

    /// <summary>The struct as the Inspector's rows read a component: each field and its values, from the bytes they are now.</summary>
    private ComponentSnapshot Snapshot()
    {
        var fields = new List<FieldSnapshot>(_fields.Count);
        foreach (ComponentField field in _fields)
        {
            int width = field.Kind.SizeOf();
            var values = new FieldValue[field.Count];
            for (int i = 0; i < field.Count; i++)
            {
                values[i] = field.Kind.Decode(_bytes.AsSpan(field.Offset + (i * width), width));
            }

            fields.Add(new FieldSnapshot(field.Name, field.Offset, field.Kind, values));
        }

        return new ComponentSnapshot(new ComponentId(0), _name, _bytes.Length, Described: true, Readable: true, fields, Hints: _hints);
    }

    /// <summary>Gathering edits together, which a struct no history keeps has no use for.</summary>
    private sealed class Nothing : IDisposable
    {
        public static readonly Nothing Instance = new();

        public void Dispose()
        {
        }
    }
}
