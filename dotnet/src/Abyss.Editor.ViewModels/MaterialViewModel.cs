using System.Collections.ObjectModel;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>One texture slot of the inspected material, as a panel shows it.</summary>
/// <remarks>
/// Read-only, and that is a gap rather than a decision: changing a slot means picking an image,
/// which is the project browser's job and not a number anybody can type. What it can do is say
/// what is in the slot, which is the question somebody looking at an untextured model asks first.
/// </remarks>
public sealed class TextureViewModel : ObservableObject
{
    private string _path = string.Empty;
    private bool _filled;

    internal TextureViewModel(TextureSnapshot slot)
    {
        Name = slot.Name;
        Push(slot);
    }

    /// <summary>Which slot, in the engine's own words.</summary>
    public string Name { get; }

    /// <summary>The file the image came from, or what stands in for one.</summary>
    public string Path
    {
        get => _path;
        private set => Set(ref _path, value);
    }

    /// <summary>Whether anything is in the slot.</summary>
    public bool Filled
    {
        get => _filled;
        private set
        {
            if (Set(ref _filled, value))
            {
                Notify(nameof(Emphasis));
            }
        }
    }

    /// <summary>How strongly to draw the slot, so an empty one reads as empty at a glance.</summary>
    public double Emphasis => _filled ? 0.75 : 0.4;

    internal void Push(TextureSnapshot slot)
    {
        Filled = slot.Filled;
        Path = slot switch
        {
            { Filled: false } => "none",
            { Path.Length: 0 } => "an image that came from no file",
            _ => slot.Path,
        };
    }
}

/// <summary>
/// The surface the selected entity is drawn with, and the way a person changes it.
/// </summary>
/// <remarks>
/// <para>
/// <b>An edit here reaches more than one entity.</b> A material is an asset, not a component: the
/// entities drawn with it share the engine's handle, so changing it changes all of them at once.
/// The panel says whose material it is for that reason: a person who has picked one cube and is
/// about to recolor four hundred should be able to tell.
/// </para>
/// <para>
/// <b>The numbers go through the same rows a component's do</b>, down to the byte offsets:
/// <see cref="FieldViewModel"/> groups them, labels them and holds them while somebody is typing,
/// and <see cref="MaterialSpec.Fields"/> says where each one sits. What is not a number (three
/// flags, the transparency rule, five texture slots) is named here, which one material type
/// affords.
/// </para>
/// <para>
/// <b>What crosses back is the whole description</b>, not the field that changed: a material is
/// rebuilt from a spec, so the smallest thing that can be asked for is a whole spec.
/// </para>
/// </remarks>
public sealed class MaterialViewModel : ObservableObject, IFieldOwner
{
    /// <summary>How many captures an unacknowledged edit is held for.</summary>
    /// <remarks>
    /// The same three seconds a field value gets, for the same reason and one level up: the write
    /// goes to the engine thread and comes back through a capture, so there is a window in which
    /// the panel knows something the world has not been told yet. Without the hold a checkbox
    /// somebody ticked flicks back for a tenth of a second, which reads as the click not having
    /// registered.
    /// </remarks>
    public const int Patience = 30;

    private static readonly AlphaKind[] Rules = Enum.GetValues<AlphaKind>();

    private readonly InspectorViewModel _inspector;
    private readonly ObservableCollection<FieldViewModel> _fields = [];
    private readonly Dictionary<string, FieldViewModel> _byName = [];
    private readonly ObservableCollection<TextureViewModel> _textures = [];
    private readonly Dictionary<string, ColorViewModel> _colors = [];

    private MaterialSpec _spec = MaterialSpec.Default;
    private MaterialSpec? _wanted;
    private int _patience;
    private string _path = string.Empty;
    private bool _described;
    private bool _expanded = true;
    private AssetState _state;
    private string? _shader;
    private ShadedMaterialViewModel? _shaded;
    private string? _problem;

    internal MaterialViewModel(InspectorViewModel inspector, MaterialSnapshot material)
    {
        _inspector = inspector;
        Id = material.Id;
        Fields = new ReadOnlyObservableCollection<FieldViewModel>(_fields);
        Textures = new ReadOnlyObservableCollection<TextureViewModel>(_textures);
        Push(material);

        // The two colors, each as one swatch: the base color with its alpha, and the emission as
        // an HDR color with none; see ColorViewModel.
        foreach ((string name, bool hdr) in (ReadOnlySpan<(string, bool)>)[("base_color", false), ("emissive", true)])
        {
            MaterialField field = MaterialSpec.Fields.First(each => each.Name == name);
            _colors[name] = new ColorViewModel(name, Color(_spec, field), picked => Pick(field, picked), alpha: !hdr, hdr: hdr);
        }
    }

    /// <summary>Which material.</summary>
    public MaterialId Id { get; }

    /// <summary>Its editable numbers, grouped into rows the way a component's are.</summary>
    public ReadOnlyObservableCollection<FieldViewModel> Fields { get; }

    /// <summary>
    /// Whether a row of <see cref="Fields"/> says where the textures are laid on the mesh -
    /// <c>tiling</c> and <c>offset</c> - which is shown after the texture slots it is about.
    /// </summary>
    /// <param name="field">The row's name.</param>
    public static bool PlacesTextures(string field) => field is "tiling" or "offset";

    /// <summary>Its five texture slots, filled or not.</summary>
    public ReadOnlyObservableCollection<TextureViewModel> Textures { get; }

    /// <summary>
    /// A row of <see cref="Fields"/> as a color, which the panel shows as a swatch in place of its
    /// numbers: <c>base_color</c> and <c>emissive</c>; null for any other row.
    /// </summary>
    /// <param name="field">The row's name.</param>
    public ColorViewModel? ColorOf(string field) => _colors.GetValueOrDefault(field);

    /// <summary>The transparency rules a person can choose between.</summary>
    /// <remarks>
    /// <b>The one enum in the inspector that is shown as an enum.</b> Every other one shows as its
    /// underlying integer, because the engine's field tables carry eight primitive kinds and none
    /// of them is "a choice from a list". This one can be named because the engine names it too -
    /// <see cref="AlphaKind"/> is the engine's own enum with explicit values, matched one for one
    /// on both sides - rather than because the panel guessed at a Bevy discriminant.
    /// </remarks>
    public IReadOnlyList<AlphaKind> TransparencyOptions => Rules;

    /// <summary>What to call it: the file it came from, or its id.</summary>
    public string Name => _path.Length > 0 ? _path : Id.ToString();

    /// <summary>The shader file it runs, or null for Bevy's own surface; see <see cref="MaterialSnapshot.Shader"/>.</summary>
    public string? Shader => _shader;

    /// <summary>What it holds as its shader names it, for one running a game's shader; null for Bevy's own surface.</summary>
    public ShadedMaterialViewModel? Shaded
    {
        get => _shaded;
        private set => Set(ref _shaded, value);
    }

    /// <summary>Whether it was read out of a material file, so an edit of it is saved there and reaches everything drawn with it.</summary>
    public bool IsFile => MaterialFiles.Is(_path);

    /// <summary>
    /// Whether it stands for a material file that is not there: deleted, or gone before the scene
    /// named it. Nothing of it is edited, as an edit would make the file again of magenta.
    /// </summary>
    public bool IsMissing => _state == AssetState.Missing;

    /// <summary>Why its material file could not be read, in the engine's words; null for one that was.</summary>
    public string? Problem
    {
        get => _problem;
        private set => Set(ref _problem, value);
    }

    /// <summary>Where it came from, said in a way a person can read.</summary>
    public string Source => (_path.Length, _state) switch
    {
        _ when _shader is { } shader && IsFile => $"{_path}, running shaders/{shader}",
        _ when _shader is { } shader => $"runs shaders/{shader}",
        (0, _) => "created in this world",
        (_, AssetState.Missing) => $"Missing ({_path}): drawn magenta until the file is back",
        (_, AssetState.Loaded) => _path,
        (_, AssetState.Failed) => $"{_path} — the file could not be read",
        _ => $"{_path} — waiting for the file",
    };

    /// <summary>Whether the engine could say what the surface is yet.</summary>
    /// <remarks>
    /// False for a material whose file has not arrived. It exists, entities are already drawn with
    /// it, and what they are drawn with is Bevy's white placeholder - so there is nothing to show
    /// and nothing to edit, and saying so beats showing white as though the file said white.
    /// </remarks>
    public bool Described
    {
        get => _described;
        private set => Set(ref _described, value);
    }

    /// <summary>Whether the panel is showing the material's rows.</summary>
    public bool Expanded
    {
        get => _expanded;
        set => Set(ref _expanded, value);
    }

    /// <summary>Whether an edit is still waiting to be seen in the world.</summary>
    public bool Held => _wanted is not null;

    /// <summary>Ignore lighting entirely, which is how a scene with no light is still visible.</summary>
    public bool Unlit
    {
        get => _spec.Unlit != 0;
        set => Post(_spec with { Unlit = value ? 1u : 0u }, "unlit");
    }

    /// <summary>Draw both faces of every triangle rather than culling the back one.</summary>
    public bool DoubleSided
    {
        get => _spec.DoubleSided != 0;
        set => Post(_spec with { DoubleSided = value ? 1u : 0u }, "double sided");
    }

    /// <summary>The normal map's green channel points the other way, as some exporters write it.</summary>
    public bool FlipNormalMapY
    {
        get => _spec.FlipNormalMapY != 0;
        set => Post(_spec with { FlipNormalMapY = value ? 1u : 0u }, "flip normal y");
    }

    /// <summary>Which transparency rule the surface is drawn under.</summary>
    public AlphaKind Transparency
    {
        get => _spec.Transparency;
        set => Post(_spec with { AlphaMode = (uint)value }, "transparency");
    }

    /// <summary>Brings the panel up to date with a capture. Interface thread.</summary>
    internal void Push(MaterialSnapshot material)
    {
        ArgumentNullException.ThrowIfNull(material);

        _path = material.Path;
        _state = material.State;
        _shader = material.Shader;
        Described = material.Described;
        Problem = material.Problem;

        Notify(nameof(Name));
        Notify(nameof(Source));
        Notify(nameof(Shader));
        Notify(nameof(IsFile));

        // A material running a game's shader holds what its shader names, and no spec.
        if (material.Values is not null)
        {
            Shaded ??= new ShadedMaterialViewModel(_inspector, Id, () => Name);
            Shaded.Push(material);
            return;
        }

        Slots(material.Textures);

        if (!material.Described)
        {
            return;
        }

        if (_wanted is { } wanted)
        {
            if (wanted.Matches(material.Spec))
            {
                // The write landed. Following the world again from here.
                _wanted = null;
                Notify(nameof(Held));
            }
            else if (--_patience > 0)
            {
                return;
            }
            else
            {
                // Nothing ever came back: the engine refused the description, or something else
                // owns this surface. Either way the world is right and the panel was not.
                _wanted = null;
                Notify(nameof(Held));
            }
        }

        Adopt(material.Spec);
    }

    void IFieldOwner.Edited(ValueEdit edit) =>
        Post(_spec.With(edit.Offset, edit.Kind, edit.Value.Number), edit.What);

    void IFieldOwner.Across(FieldViewModel row, Action<FieldViewModel> act) => act(row);

    bool IFieldOwner.ReadOnly => false;

    IDisposable IFieldOwner.Together(string what) => _inspector.Together($"{Name} {what}");

    /// <summary>Stops holding the description that was asked for. See <see cref="Push"/>.</summary>
    /// <remarks>
    /// What undo needs: the hold keeps the panel showing a surface until the world reports it
    /// back, and an undo means the world is about to report a different one on purpose.
    /// </remarks>
    internal void Release()
    {
        _shaded?.Release();

        if (_wanted is null)
        {
            return;
        }

        _wanted = null;
        _patience = 0;
        Notify(nameof(Held));
    }

    /// <summary>Takes what the world says the surface is, and shows it.</summary>
    private void Adopt(MaterialSpec spec)
    {
        _spec = spec;

        foreach (MaterialField field in MaterialSpec.Fields)
        {
            FieldViewModel row = Row(field.Name);
            int stride = field.Kind.SizeOf();

            for (int element = 0; element < field.Count; element++)
            {
                row.Push(
                    Channel(field, element),
                    field.Offset + (element * stride),
                    field.Kind,
                    spec.Read(field, element));
            }
        }

        foreach (MaterialField field in MaterialSpec.Fields)
        {
            if (_colors.TryGetValue(field.Name, out ColorViewModel? color))
            {
                color.Update(Color(spec, field));
            }
        }

        Notify(nameof(Unlit));
        Notify(nameof(DoubleSided));
        Notify(nameof(FlipNormalMapY));
        Notify(nameof(Transparency));
    }

    /// <summary>A color of the surface, which it keeps linear, as <c>StandardMaterial</c> does.</summary>
    private static LinearColor Color(MaterialSpec spec, MaterialField field) =>
        new(spec.Read(field, 0), spec.Read(field, 1), spec.Read(field, 2), spec.Read(field, 3));

    /// <summary>Asks for a color picked, all four channels as one description, so one undo puts all four back.</summary>
    private void Pick(MaterialField field, LinearColor color)
    {
        int stride = field.Kind.SizeOf();
        MaterialSpec spec = _spec
            .With(field.Offset, field.Kind, color.R)
            .With(field.Offset + stride, field.Kind, color.G)
            .With(field.Offset + (stride * 2), field.Kind, color.B)
            .With(field.Offset + (stride * 3), field.Kind, color.A);

        Post(spec, field.Name);
    }

    /// <summary>Asks the world for a surface, and believes it until the world reports back.</summary>
    /// <param name="spec">What the surface should be.</param>
    /// <param name="what">Which part of it a person changed, for the undo menu to name.</param>
    private void Post(MaterialSpec spec, string what)
    {
        if (spec.Matches(_spec))
        {
            return;
        }

        // Read before `Adopt` replaces it: a material edit sends a whole description, so what
        // undo puts back is the whole description that was there rather than one field of it.
        MaterialSpec was = _spec;

        _wanted = spec;
        _patience = Patience;

        Adopt(spec);
        Notify(nameof(Held));
        _inspector.Edited(Id, was, spec, $"{Name} {what}", IsFile ? _path : string.Empty);
    }

    private void Slots(IReadOnlyList<TextureSnapshot> slots)
    {
        for (int i = 0; i < slots.Count; i++)
        {
            if (i < _textures.Count)
            {
                _textures[i].Push(slots[i]);
                continue;
            }

            _textures.Add(new TextureViewModel(slots[i]));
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

    /// <summary>What to label one box of a row.</summary>
    /// <remarks>
    /// A color's four channels are <c>r g b a</c> rather than <c>x y z w</c>. That is the one
    /// place a material's rows differ from a component's, and it is worth the difference: a
    /// person reading <c>x</c> next to a color has to translate, every time.
    /// </remarks>
    private static string Channel(MaterialField field, int element) => field.Count switch
    {
        1 => field.Name,
        2 => element == 0 ? "x" : "y",
        4 => element switch { 0 => "r", 1 => "g", 2 => "b", _ => "a" },
        _ => element.ToString(),
    };
}
