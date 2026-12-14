using System.Collections.ObjectModel;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The values of a material running a game's shader, as rows to edit: each value the shader takes, by
/// the shader's name for it, and each texture.
/// </summary>
/// <remarks>
/// The rows are a component's, as for Bevy's own surface: a value is a row with a box per number, a
/// slider where the shader gives it a <c>@range</c>, a color (a <c>vec3</c> or <c>vec4</c> the
/// shader marks <c>@color</c> or <c>@hdr_color</c>) a swatch, and a 4x4 matrix four rows of its
/// columns. The shader's description is all there is; nothing here names a shader. An edit is
/// one value by name, which is what the engine's write takes (<see cref="ShaderValueChange"/>), held
/// until a capture reports it back, as for a surface.
/// </remarks>
public sealed class ShadedMaterialViewModel : IFieldOwner
{
    private readonly InspectorViewModel _inspector;
    private readonly Func<string> _name;
    private readonly Func<string, bool> _animates;
    private readonly ObservableCollection<FieldViewModel> _fields = [];
    private readonly Dictionary<string, FieldViewModel> _byName = [];
    private readonly Dictionary<string, ColorViewModel> _colors = [];
    private readonly ObservableCollection<TextureViewModel> _textures = [];
    private readonly Dictionary<string, (double[] Numbers, int Patience)> _wanted = [];
    private readonly Dictionary<string, double[]> _numbers = [];
    private IReadOnlyList<ShaderValueSnapshot> _values = [];
    private AlphaKind _transparency;
    private bool _doubleSided;
    private (AlphaKind Transparency, bool DoubleSided, int Patience)? _wantedDrawing;

    internal ShadedMaterialViewModel(InspectorViewModel inspector, MaterialId id, Func<string> name, Func<string, bool> animates)
    {
        _inspector = inspector;
        _name = name;
        _animates = animates;
        Id = id;
        Fields = new ReadOnlyObservableCollection<FieldViewModel>(_fields);
        Textures = new ReadOnlyObservableCollection<TextureViewModel>(_textures);
    }

    /// <summary>Which material.</summary>
    public MaterialId Id { get; }

    /// <summary>Its values, a row each, in the order its shader declares them; a matrix is four.</summary>
    public ReadOnlyObservableCollection<FieldViewModel> Fields { get; }

    /// <summary>Its texture slots, by the names its shader gives them, filled or not.</summary>
    public ReadOnlyObservableCollection<TextureViewModel> Textures { get; }

    /// <summary>A row of <see cref="Fields"/> as a color, which the panel shows as a swatch; null for any other.</summary>
    /// <param name="field">The row's name.</param>
    public ColorViewModel? ColorOf(string field) => _colors.GetValueOrDefault(field);

    /// <summary>Whether an edit is still waiting to be seen in the world.</summary>
    public bool Held => _wanted.Count > 0 || _wantedDrawing is not null;

    /// <summary>
    /// Whether a row shows the Animation window's clip at the playhead, not the material's own
    /// value: as its material's (<see cref="MaterialViewModel.Animates"/>).
    /// </summary>
    /// <param name="row">The row's name: the value's.</param>
    internal bool Animates(string row) => _animates(row);

    /// <summary>The value its shader calls <paramref name="name"/>, as the last capture described it; null for none.</summary>
    internal ShaderValue? ValueNamed(string name) => _values.FirstOrDefault(value => value.Value.Name == name)?.Value;

    /// <summary>The ways a material can be drawn over what is behind it, in the order the list offers them.</summary>
    public IReadOnlyList<AlphaKind> TransparencyOptions { get; } = Enum.GetValues<AlphaKind>();

    /// <summary>
    /// How it is drawn over what is behind it, as Bevy's own surface's Transparency is: Mask cuts out
    /// what its shader discards, from its shadow too where the shader draws one, and Blend and the
    /// rest draw it over what is behind.
    /// </summary>
    public AlphaKind Transparency
    {
        get => _transparency;
        set => Draw(value, _doubleSided, "transparency");
    }

    /// <summary>Whether its back faces are drawn too, as Bevy's own surface's Double Sided says.</summary>
    public bool DoubleSided
    {
        get => _doubleSided;
        set => Draw(_transparency, value, "double sided");
    }

    // How it is drawn, edited: both said together, so an undo puts back each as it was.
    private void Draw(AlphaKind transparency, bool doubleSided, string what)
    {
        if (transparency == _transparency && doubleSided == _doubleSided)
        {
            return;
        }

        var was = new ShaderDrawEdit(Id, _transparency, _doubleSided);
        _wantedDrawing = (transparency, doubleSided, MaterialViewModel.Patience);
        _transparency = transparency;
        _doubleSided = doubleSided;

        string name = _name();
        _inspector.Edited(was, new ShaderDrawEdit(Id, transparency, doubleSided), $"{name} {what}", MaterialFiles.Is(name) ? name : string.Empty);
    }

    /// <summary>Brings the rows up to date with a capture. Interface thread.</summary>
    internal void Push(MaterialSnapshot material)
    {
        ArgumentNullException.ThrowIfNull(material);

        // The shader read again taking other values, or saying otherwise of them - a slider, a
        // color: the rows made for what it said before go, and are made as it says now. A row is
        // made once and its numbers kept up to date, so it would keep the old.
        IReadOnlyList<ShaderValueSnapshot> values = material.Values ?? [];
        if (!values.Select(value => value.Value).SequenceEqual(_values.Select(value => value.Value)))
        {
            _fields.Clear();
            _byName.Clear();
            _colors.Clear();
        }

        _values = values;

        // How it is drawn, as asked, believed until the world reports it, as a value is.
        (AlphaKind transparency, bool doubleSided) = (material.ShaderTransparency, material.ShaderDoubleSided);
        if (_wantedDrawing is { } asked)
        {
            if ((asked.Transparency == transparency && asked.DoubleSided == doubleSided) || asked.Patience <= 1)
            {
                _wantedDrawing = null;
            }
            else
            {
                _wantedDrawing = (asked.Transparency, asked.DoubleSided, asked.Patience - 1);
                (transparency, doubleSided) = (asked.Transparency, asked.DoubleSided);
            }
        }

        _transparency = transparency;
        _doubleSided = doubleSided;

        foreach (ShaderValueSnapshot value in _values)
        {
            double[] numbers = [.. value.Numbers];

            if (_wanted.TryGetValue(value.Value.Name, out (double[] Numbers, int Patience) wanted))
            {
                if (wanted.Numbers.AsSpan().SequenceEqual(numbers))
                {
                    _wanted.Remove(value.Value.Name);
                }
                else if (wanted.Patience > 1)
                {
                    _wanted[value.Value.Name] = (wanted.Numbers, wanted.Patience - 1);
                    numbers = wanted.Numbers;
                }
                else
                {
                    _wanted.Remove(value.Value.Name);
                }
            }

            Adopt(value.Value, numbers);
        }

        Slots(material.Textures);
    }

    /// <summary>Stops holding what was asked for, as an undo needs; see <see cref="MaterialViewModel.Release"/>.</summary>
    internal void Release()
    {
        _wanted.Clear();
        _wantedDrawing = null;
    }

    void IFieldOwner.Edited(ValueEdit edit)
    {
        foreach (ShaderValueSnapshot each in _values)
        {
            ShaderValue value = each.Value;
            if (edit.Offset < value.Offset || edit.Offset >= value.Offset + (value.Count * 4))
            {
                continue;
            }

            double[] numbers = [.. Now(value)];
            numbers[(edit.Offset - value.Offset) / 4] = edit.Value.Number;
            Post(value, numbers, edit.What);
            return;
        }
    }

    void IFieldOwner.Across(FieldViewModel row, Action<FieldViewModel> act) => act(row);

    bool IFieldOwner.ReadOnly => false;

    IDisposable IFieldOwner.Together(string what) => _inspector.Together($"{_name()} {what}");

    /// <summary>What a value holds as the panel shows it now.</summary>
    private double[] Now(ShaderValue value) =>
        _numbers.TryGetValue(value.Name, out double[]? numbers) ? numbers : new double[value.Count];

    /// <summary>Asks the world for a value, and believes it until the world reports back.</summary>
    private void Post(ShaderValue value, double[] numbers, string what)
    {
        double[] was = Now(value);
        if (was.AsSpan().SequenceEqual(numbers))
        {
            return;
        }

        _wanted[value.Name] = (numbers, MaterialViewModel.Patience);
        Adopt(value, numbers);

        // A material read out of a file is called by the file's path.
        string name = _name();
        _inspector.Edited(
            new ShaderValueEdit(Id, value.Name, Words(value, was)),
            new ShaderValueEdit(Id, value.Name, Words(value, numbers)),
            $"{name} {what}",
            MaterialFiles.Is(name) ? name : string.Empty);
    }

    /// <summary>Shows what a value holds: its row, or its rows, and its swatch.</summary>
    private void Adopt(ShaderValue value, double[] numbers)
    {
        _numbers[value.Name] = numbers;

        // A matrix is four rows, a column each, as WGSL holds it.
        int rows = value.Count == 16 ? 4 : 1;
        int across = value.Count / rows;

        for (int row = 0; row < rows; row++)
        {
            FieldViewModel field = Row(rows == 1 ? value.Name : $"{value.Name} {row}");
            for (int lane = 0; lane < across; lane++)
            {
                int at = (row * across) + lane;
                field.Push(Lane(value, lane), value.Offset + (at * 4), value.Kind, numbers[at], new ValueHints(value.Range?.For(value.Kind), null, false));
            }
        }

        if (value.IsColor)
        {
            var color = new LinearColor(numbers[0], numbers[1], numbers[2], value.Count == 4 ? numbers[3] : 1d);
            if (_colors.TryGetValue(value.Name, out ColorViewModel? swatch))
            {
                swatch.Update(color);
            }
            else
            {
                _colors[value.Name] = new ColorViewModel(value.Name, color, picked => Pick(value, picked), alpha: value.Count == 4, hdr: value.IsHdr, animated: () => Animates(value.Name));
            }
        }
    }

    /// <summary>Asks for a color picked, its channels as one value, so one undo puts all of them back.</summary>
    private void Pick(ShaderValue value, LinearColor color) =>
        Post(value, value.Count == 4 ? [color.R, color.G, color.B, color.A] : [color.R, color.G, color.B], value.Name);

    private void Slots(IReadOnlyList<TextureSnapshot> slots)
    {
        for (int i = 0; i < slots.Count; i++)
        {
            if (i < _textures.Count && _textures[i].Name == slots[i].Name)
            {
                _textures[i].Push(slots[i]);
                continue;
            }

            if (i < _textures.Count)
            {
                _textures[i] = new TextureViewModel(slots[i]);
                continue;
            }

            _textures.Add(new TextureViewModel(slots[i]));
        }

        while (_textures.Count > slots.Count)
        {
            _textures.RemoveAt(_textures.Count - 1);
        }
    }

    private FieldViewModel Row(string name)
    {
        if (_byName.TryGetValue(name, out FieldViewModel? existing))
        {
            return existing;
        }

        var created = new FieldViewModel(this, name);
        _byName[name] = created;
        _fields.Add(created);
        return created;
    }

    /// <summary>What to label one box of a row: a color's channels, a vector's axes, or the value's name.</summary>
    private static string Lane(ShaderValue value, int lane) => value switch
    {
        { Count: 1 } => value.Name,
        { IsColor: true } => lane switch { 0 => "r", 1 => "g", 2 => "b", _ => "a" },
        _ => lane switch { 0 => "x", 1 => "y", 2 => "z", _ => "w" },
    };

    /// <summary>A value's numbers as the words the engine writes: a float's bits, or a whole number's.</summary>
    internal static uint[] Words(ShaderValue value, IReadOnlyList<double> numbers) =>
        [.. numbers.Select(number => value.Kind switch
        {
            FieldKind.I32 => unchecked((uint)(int)Math.Clamp(Math.Round(number), int.MinValue, int.MaxValue)),
            FieldKind.U32 => (uint)Math.Clamp(Math.Round(number), 0, uint.MaxValue),
            _ => BitConverter.SingleToUInt32Bits((float)number),
        })];
}
