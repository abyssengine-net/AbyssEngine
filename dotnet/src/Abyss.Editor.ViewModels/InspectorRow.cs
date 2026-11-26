using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// One row a <see cref="ComponentEditor"/> shows in place of a component's fields.
/// </summary>
/// <remarks>
/// <para>
/// <b>The small set of controls an editor is built from</b>, which the panel knows how to draw:
/// an editor says which rows it wants, through <see cref="InspectorRows"/>, and never draws. So an
/// editor is tested with no window, as every other panel here is, and what several selected
/// entities disagree about can be shown once, in these, rather than in every editor.
/// </para>
/// <para>
/// Among them: <see cref="FieldRow"/>, a field's numbers under a name of the editor's choosing;
/// <see cref="AnglesRow"/>, a rotation as three angles; <see cref="TurnRow"/>, a rotation in a
/// plane as one; <see cref="ProjectionRow"/>, a camera's
/// projection, its field of view or size and its clipping planes; <see cref="FieldsRow"/>, the
/// rest of a component as the generic editor shows it; <see cref="AssetSlotRow"/>, the mesh or the
/// material an entity is drawn with; <see cref="MarkerSwitchRow"/>, a switch that is on while the
/// entity does not carry a marker; <see cref="ChoiceRow"/>, an enum under another name;
/// <see cref="TicksRow"/>, switches on one line; and a sprite's own, <see cref="SpriteImageRow"/>,
/// <see cref="SpriteSizeRow"/> and <see cref="PivotRow"/>.
/// </para>
/// <para>
/// <b>So every editor edits several entities at once</b>, without having to say it can: each row
/// does what it is asked to the same row on every entity picked, by that entity's own values, and
/// says where they differ.
/// </para>
/// </remarks>
public abstract class InspectorRow : ObservableObject
{
    private protected InspectorRow(string label, string code)
    {
        Label = label;
        Code = code;
    }

    /// <summary>What the row is called on screen: <c>Position</c>, not <c>translation</c>.</summary>
    public string Label { get; }

    /// <summary>The field it stands for, as the code names it: <c>translation</c>.</summary>
    public string Code { get; }

    /// <summary>The inspector whose section the row is in, which does what it asks to every entity picked.</summary>
    internal InspectorViewModel? Inspector { get; set; }

    /// <summary>The rows inside it, for a row that holds others — a layer of an element's background — and none for most.</summary>
    internal virtual IReadOnlyList<InspectorRow> Within => [];

    /// <summary>Brings the row up to date after a capture. Interface thread.</summary>
    internal virtual void Refresh()
    {
    }

    /// <summary>Stops holding what was asked for; see <see cref="InspectorViewModel.Release"/>.</summary>
    internal virtual void Release()
    {
    }

    /// <summary>
    /// Says of what the row shows whether the same row on the others picked shows another. A row of
    /// a field's numbers says nothing itself: the numbers are the component's, which says it.
    /// </summary>
    /// <param name="peers">The same row on each of the others picked, of the same kind; empty for one alone.</param>
    internal virtual void Compare(IReadOnlyList<InspectorRow> peers)
    {
    }

    /// <summary>Does <paramref name="act"/> to this row and to the same row on each other entity picked, as one change.</summary>
    private protected void Across<TRow>(Action<TRow> act)
        where TRow : InspectorRow
    {
        var row = (TRow)this;

        if (Inspector is { } inspector)
        {
            inspector.Across(row, act);
        }
        else
        {
            act(row);
        }
    }
}

/// <summary>A described field's numbers, under a name of the editor's choosing.</summary>
/// <remarks>
/// The numbers are the field's own, so they are held, edited and undone exactly as they are in
/// the generic editor; only what the row is called changes.
/// </remarks>
public sealed class FieldRow : InspectorRow
{
    internal FieldRow(string label, FieldViewModel field)
        : base(label, field.Name) => Field = field;

    /// <summary>The field whose numbers these are.</summary>
    public FieldViewModel Field { get; }

    /// <summary>The component the field is in, where the editor said: what a stylesheet's rule setting it is found by.</summary>
    public ComponentId? Component { get; internal init; }
}

/// <summary>Which asset an <see cref="AssetSlotRow"/> holds.</summary>
public enum AssetSlotKind
{
    /// <summary>The mesh an entity carries.</summary>
    Mesh,

    /// <summary>The material it is drawn with.</summary>
    Material,

    /// <summary>The material a UI element is drawn with: one running a UI shader.</summary>
    UiMaterial,
}

/// <summary>
/// The mesh or the material an entity is drawn with, as a slot a file is dropped on or one is
/// picked into: what a component holding only an asset shows, which the engine's field tables
/// cannot describe.
/// </summary>
/// <remarks>
/// It says what the capture read, by the name a scene gives it, and whether the others picked
/// hold another; what is dropped or picked is given to every one of them by the editor, as one
/// change, as a material file dropped on them in the hierarchy is.
/// </remarks>
public sealed class AssetSlotRow : InspectorRow
{
    internal AssetSlotRow(string label, string code, AssetSlotKind kind)
        : base(label, code) => Kind = kind;

    /// <summary>Which asset it holds.</summary>
    public AssetSlotKind Kind { get; }

    /// <summary>
    /// What it holds, as a scene names it: a built-in mesh's name, a file's path, a model's mesh's
    /// path and label, or the id of one made by code; empty for none.
    /// </summary>
    public string Key { get; private set; } = string.Empty;

    /// <summary>Whether the others picked hold another.</summary>
    public bool Mixed { get; private set; }

    /// <inheritdoc/>
    internal override void Refresh()
    {
        string key = (Kind == AssetSlotKind.Mesh ? Inspector?.MeshKey : Inspector?.MaterialKey) ?? string.Empty;
        if (key != Key)
        {
            Key = key;
            Notify(nameof(Key));
        }
    }

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        bool mixed = peers.OfType<AssetSlotRow>().Any(peer => peer.Key != Key);
        if (mixed != Mixed)
        {
            Mixed = mixed;
            Notify(nameof(Mixed));
        }
    }
}

/// <summary>
/// A switch that is on while the entity does not carry a marker — a component of no bytes, whose
/// being there is all it says — and puts it on or takes it off as it is switched: a mesh's Cast
/// Shadows, off as it carries Bevy's <c>NotShadowCaster</c>.
/// </summary>
/// <remarks>
/// So a marker that turns something off is a switch where what it turns off is, and not a section
/// to add and remove; switched, it is put on or taken off every entity picked, as one change, as Add
/// Component and Remove Component do.
/// </remarks>
public sealed class MarkerSwitchRow : InspectorRow
{
    internal MarkerSwitchRow(string label, string marker, bool onWhileCarried = false)
        : base(label, marker)
    {
        Marker = marker;
        OnWhileCarried = onWhileCarried;
        On = !onWhileCarried;
    }

    /// <summary>The marker, by the engine's name.</summary>
    public string Marker { get; }

    /// <summary>Whether it is on while the entity carries the marker, rather than while it does not.</summary>
    public bool OnWhileCarried { get; }

    /// <summary>Whether it is on: the entity does not carry the marker, or carries it where <see cref="OnWhileCarried"/>.</summary>
    public bool On { get; private set; }

    /// <summary>Whether the others picked are switched otherwise.</summary>
    public bool Mixed { get; private set; }

    /// <summary>Switches it, on every entity picked: the marker taken off for on, put on for off, or the other way where <see cref="OnWhileCarried"/>.</summary>
    public void Set(bool on) => Inspector?.Mark(Marker, carry: on == OnWhileCarried);

    /// <inheritdoc/>
    internal override void Refresh()
    {
        bool on = (Inspector?.Holds(Marker) == true) == OnWhileCarried;
        if (on != On)
        {
            On = on;
            Notify(nameof(On));
        }
    }

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        bool mixed = peers.OfType<MarkerSwitchRow>().Any(peer => peer.On != On);
        if (mixed != Mixed)
        {
            Mixed = mixed;
            Notify(nameof(Mixed));
        }
    }
}

/// <summary>
/// A component's fields and enums, as the generic editor shows them, inside an editor's section:
/// what the editor has no rows of its own for.
/// </summary>
/// <remarks>
/// So an editor that shows part of a component its own way does not take the rest out of the
/// normal view: a camera's projection has rows of its own, and its clear color, its order and the
/// rest are as they were.
/// </remarks>
public sealed class FieldsRow : InspectorRow
{
    private readonly IReadOnlySet<string>? _only;

    internal FieldsRow(ComponentViewModel component, string? heading = null, IReadOnlySet<string>? only = null)
        : base(component.Name, component.Name)
    {
        Component = component;
        Heading = heading;
        _only = only;
    }

    /// <summary>The component whose fields these are.</summary>
    public ComponentViewModel Component { get; }

    /// <summary>
    /// Whether the row shows the field or the enum at <paramref name="path"/>: every one, or only
    /// those the editor named, by the field each is or is in — <c>translation</c> for
    /// <c>translation.x</c>.
    /// </summary>
    public bool Shows(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        int dot = path.IndexOf('.', StringComparison.Ordinal);
        return _only is null || _only.Contains(dot < 0 ? path : path[..dot]);
    }

    /// <summary>What they are headed with in the section, or null for no heading: a camera's Color Grading.</summary>
    public string? Heading { get; }
}

/// <summary>
/// A rotation as three angles in degrees — about X, Y and Z, in the order
/// <see cref="EulerAngles"/> applies them — over a quaternion field.
/// </summary>
/// <remarks>
/// <para>
/// <b>What somebody typed stays what they typed.</b> A rotation has many sets of angles, and the
/// one read back out of a quaternion is not always the one that went in: type 190 about Y and the
/// quaternion reads back as −170. So the row keeps the angles somebody set, and shows them for as
/// long as the world's rotation is still the one they make; when something else turns the entity
/// — a script, an undo — the row reads the angles out of the quaternion again.
/// </para>
/// <para>
/// The two holds every value in the panel has apply too: nothing a capture says moves the angles
/// while somebody is dragging or typing one, and angles set stay on screen until the world reports
/// the rotation back, or until <see cref="FieldValueViewModel.Patience"/> captures have not.
/// </para>
/// <para>
/// An edit writes all four numbers of the quaternion as one change, so a frame never sees three of
/// them new and one old, and one undo puts all four back.
/// </para>
/// </remarks>
public sealed class AnglesRow : InspectorRow, ICopyable
{
    private static readonly string[] Axes = ["x", "y", "z"];

    private readonly InspectorViewModel _inspector;
    private readonly ComponentViewModel _component;
    private readonly FieldViewModel _field;
    private readonly FieldValueViewModel[] _quaternion;
    private readonly double[] _shown = new double[3];
    private readonly bool[] _mixed = new bool[3];
    private readonly Angle[] _angles;
    private double[]? _typed;
    private int _patience;
    private bool _editing;

    internal AnglesRow(
        string label,
        InspectorViewModel inspector,
        ComponentViewModel component,
        FieldViewModel field,
        FieldValueViewModel[] quaternion)
        : base(label, field.Name)
    {
        _inspector = inspector;
        _component = component;
        _field = field;
        _quaternion = quaternion;
        _angles = [new Angle(this, 0), new Angle(this, 1), new Angle(this, 2)];
        Refresh();
    }

    /// <summary>What each angle is about: x, y and z.</summary>
    public IReadOnlyList<string> Labels => Axes;

    /// <summary>The component whose rotation it shows.</summary>
    public ComponentId Component => _component.Id;

    /// <summary>The angle about one axis, in degrees: 0 for X, 1 for Y, 2 for Z.</summary>
    public double this[int axis] => _shown[axis];

    /// <summary>Whether the Animation window's clip shows it at the playhead, in place of the entity's own.</summary>
    public bool Animated => _field.Animated;

    /// <summary>Whether somebody is dragging or typing one of the angles; set by the panel.</summary>
    /// <remarks>Leaving puts back whatever the world said meanwhile.</remarks>
    public bool Editing
    {
        get => _editing;
        set
        {
            if (Set(ref _editing, value) && !value)
            {
                Refresh();
            }
        }
    }

    /// <summary>
    /// Whether the others picked are turned another way about one axis, which the panel shows as a
    /// dash in that box alone; false while one is picked.
    /// </summary>
    public bool IsMixed(int axis) => _mixed[axis];

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        for (int axis = 0; axis < 3; axis++)
        {
            bool mixed = peers.OfType<AnglesRow>().Any(peer => peer._shown[axis] != _shown[axis]);
            if (_mixed[axis] != mixed)
            {
                _mixed[axis] = mixed;
                Notify(nameof(IsMixed));
            }
        }
    }

    /// <summary>
    /// Turns the entity so that the angle about one axis is this one, the others as shown, and with
    /// several picked, each of them, each keeping its own other two angles, as one change.
    /// </summary>
    public void Set(int axis, double degrees)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(axis);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(axis, 2);
        Across<AnglesRow>(row => row.Turn(axis, degrees));
    }

    /// <summary>
    /// One angle's box, which Copy and Paste reach as one number: the angle in degrees, which is what
    /// the box shows, not a number of the quaternion behind it.
    /// </summary>
    public ICopyable Axis(int axis) => _angles[axis];

    /// <summary>
    /// What Copy Euler Angles puts on the clipboard: the three angles shown, in degrees, as
    /// <c>Vector3(x,y,z)</c>; null while the entities picked are turned differently.
    /// </summary>
    public string? CopiedAngles =>
        _mixed.Any(mixed => mixed) ? null : CopiedText.Vector([.. _shown.Select(angle => CopiedText.Number(angle, FieldKind.F32))]);

    /// <summary>
    /// What Copy Quaternion puts on the clipboard, and what Control+C copies: the quaternion, as
    /// <c>Quaternion(x,y,z,w)</c>. Null while the entities picked are turned differently.
    /// </summary>
    public string? Copied
    {
        get
        {
            if (_mixed.Any(mixed => mixed))
            {
                return null;
            }

            // What was typed, while the world has yet to say it back.
            (double x, double y, double z, double w) = _typed is { } typed ? EulerAngles.ToQuaternion(typed) : World();
            return CopiedText.Quaternion(x, y, z, w);
        }
    }

    /// <summary>
    /// Why Paste cannot take <paramref name="text"/>, or null when it can: a quaternion as
    /// <c>Quaternion(x,y,z,w)</c>, or three angles as <c>Vector3(x,y,z)</c>.
    /// </summary>
    public string? WhyNotPasted(string? text) =>
        _component.Computed || _component.Missing ? Copying.Unsettable
        : text is null ? Copying.NoText
        : Read(text) is { } _ ? null
        : CopiedText.TryQuaternion(text, out _) ? "A quaternion of no length is no rotation."
        : "The clipboard holds no rotation: it takes one as Quaternion(x,y,z,w), or as angles as Vector3(x,y,z).";

    /// <summary>
    /// Turns the entity to the rotation <paramref name="text"/> says, and with several picked, each
    /// of them, as one change; a quaternion is written as it was copied, made one long.
    /// </summary>
    public bool Paste(string text)
    {
        if (WhyNotPasted(text) is not null || Read(text) is not { } pasted)
        {
            return false;
        }

        Across<AnglesRow>(row => row.Place(pasted.Angles, pasted.Quaternion));
        return true;
    }

    /// <summary>A rotation pasted: the angles to show, and the quaternion itself where one was pasted.</summary>
    private static (double[] Angles, (double X, double Y, double Z, double W)? Quaternion)? Read(string text)
    {
        if (CopiedText.TryQuaternion(text, out double[] q))
        {
            double length = Math.Sqrt((q[0] * q[0]) + (q[1] * q[1]) + (q[2] * q[2]) + (q[3] * q[3]));
            if (length == 0 || !double.IsFinite(length))
            {
                return null;
            }

            (double X, double Y, double Z, double W) unit = (q[0] / length, q[1] / length, q[2] / length, q[3] / length);
            (double x, double y, double z) = EulerAngles.FromQuaternion(unit.X, unit.Y, unit.Z, unit.W);
            return ([x, y, z], unit);
        }

        return CopiedText.TryVector(text, 3, out double[] angles) ? (angles, null) : null;
    }

    private void Turn(int axis, double degrees)
    {
        if (_shown[axis] == degrees || !double.IsFinite(degrees))
        {
            return;
        }

        double[] next = [.. _shown];
        next[axis] = degrees;
        Place(next, null);
    }

    /// <summary>Turns the entity to these angles, or to the quaternion given for them, as one change.</summary>
    private void Place(double[] next, (double X, double Y, double Z, double W)? exactly)
    {
        (double X, double Y, double Z, double W) before = World();
        (double X, double Y, double Z, double W) after = exactly ?? EulerAngles.ToQuaternion(next);

        // A rotation pasted onto the one it already is: nothing to ask, and nothing to undo.
        if (before == after && next.AsSpan().SequenceEqual(_shown))
        {
            return;
        }

        _typed = next;
        _patience = FieldValueViewModel.Patience;
        Show(next);

        double[] was = [before.X, before.Y, before.Z, before.W];
        double[] now = [after.X, after.Y, after.Z, after.W];
        var edits = new List<ValueEdit>(4);

        for (int at = 0; at < 4; at++)
        {
            FieldValueViewModel value = _quaternion[at];
            edits.Add(new ValueEdit(value.Offset, value.Kind, now[at], was[at], $"{_field.Name}.{value.Label}"));
        }

        _inspector.Edited(_component, edits, $"{_component.Name}.{_field.Name}");
    }

    /// <inheritdoc/>
    internal override void Refresh()
    {
        if (_editing)
        {
            return;
        }

        (double X, double Y, double Z, double W) world = World();

        if (_typed is { } typed)
        {
            if (EulerAngles.Same(world, EulerAngles.ToQuaternion(typed)))
            {
                // The world has the rotation somebody set: keep showing it the way they wrote it.
                _patience = 0;
                Show(typed);
                return;
            }

            if (_patience > 0)
            {
                // Not there yet. A slow frame should not flick the angles back and forth.
                _patience--;
                Show(typed);
                return;
            }

            // Something else turned it, or the write was refused: the world is right.
            _typed = null;
        }

        // The angles the Animation window's clip keys, while it turns the entity to them.
        if (_inspector.ClipAngles.TryGetValue((_component.Id, _field.Name), out double[]? keyed) && EulerAngles.Same(world, EulerAngles.ToQuaternion(keyed)))
        {
            Show(keyed);
            return;
        }

        (double x, double y, double z) = EulerAngles.FromQuaternion(world.X, world.Y, world.Z, world.W);
        Show([x, y, z]);
    }

    /// <inheritdoc/>
    internal override void Release()
    {
        _typed = null;
        _patience = 0;
    }

    private (double X, double Y, double Z, double W) World() =>
        (_quaternion[0].Value, _quaternion[1].Value, _quaternion[2].Value, _quaternion[3].Value);

    private void Show(double[] angles)
    {
        for (int axis = 0; axis < 3; axis++)
        {
            if (_shown[axis] != angles[axis])
            {
                _shown[axis] = angles[axis];
                Notify("Item[]");
            }
        }
    }

    /// <summary>One angle, as Copy and Paste reach it: a number in degrees; see <see cref="Axis"/>.</summary>
    private sealed class Angle(AnglesRow row, int axis) : ICopyable
    {
        public string? Copied => row._mixed[axis] ? null : CopiedText.Number(row._shown[axis], FieldKind.F32);

        public string? WhyNotPasted(string? text) =>
            row._component.Computed || row._component.Missing ? Copying.Unsettable
            : text is null ? Copying.NoText
            : CopiedText.TryNumber(text, FieldKind.F64, out _) ? null
            : "The clipboard holds no number.";

        public bool Paste(string text)
        {
            if (WhyNotPasted(text) is not null || !CopiedText.TryNumber(text, FieldKind.F64, out FieldValue degrees))
            {
                return false;
            }

            row.Set(axis, degrees.Number);
            return true;
        }
    }
}

/// <summary>
/// A rotation in a plane as one angle in degrees, over a field Bevy keeps as its cosine and sine —
/// a <c>Rot2</c>, as a UI element's <c>UiTransform</c> is turned by.
/// </summary>
/// <remarks>
/// <para>
/// <b>An angle, not two numbers that must agree.</b> Set apart, a cosine and a sine turn and size
/// at once — a sine of 0.15 beside a cosine of 1 is 8.5 degrees and a hundredth bigger, as Bevy
/// makes a matrix of them as they are. The angle shown is the one they make; one set writes both,
/// as one change, one long.
/// </para>
/// <para>
/// <b>What somebody typed stays what they typed</b>, as <see cref="AnglesRow"/>'s: 190 reads back
/// as −170, so the row shows what was typed while the world's rotation is still the one it makes,
/// and holds it a few captures for the world to say it.
/// </para>
/// </remarks>
public sealed class TurnRow : InspectorRow, ICopyable
{
    private readonly InspectorViewModel _inspector;
    private readonly ComponentViewModel _component;
    private readonly FieldViewModel _field;
    private readonly FieldValueViewModel _cos;
    private readonly FieldValueViewModel _sin;
    private double? _typed;
    private int _patience;
    private bool _editing;

    internal TurnRow(
        string label,
        InspectorViewModel inspector,
        ComponentViewModel component,
        FieldViewModel field,
        FieldValueViewModel cos,
        FieldValueViewModel sin)
        : base(label, field.Name)
    {
        _inspector = inspector;
        _component = component;
        _field = field;
        _cos = cos;
        _sin = sin;
        Refresh();
    }

    /// <summary>The angle, in degrees.</summary>
    public double Degrees { get; private set; }

    /// <summary>Whether the others picked are turned otherwise, which the panel shows as a dash; false while one is picked.</summary>
    public bool Mixed { get; private set; }

    /// <summary>Whether the Animation window's clip shows it at the playhead, in place of the entity's own.</summary>
    public bool Animated => _field.Animated;

    /// <summary>Whether it cannot be set: Bevy works it out, or nothing declares its component.</summary>
    public bool Computed => _component.Computed || _component.Missing;

    /// <summary>The component it is a field of, which a stylesheet's rule setting it is found by.</summary>
    public ComponentId Component => _component.Id;

    /// <summary>Whether somebody is dragging or typing it; set by the panel. Leaving puts back whatever the world said meanwhile.</summary>
    public bool Editing
    {
        get => _editing;
        set
        {
            if (Set(ref _editing, value) && !value)
            {
                Refresh();
            }
        }
    }

    /// <summary>What Copy puts on the clipboard: the angle in degrees; null while the others picked are turned otherwise.</summary>
    public string? Copied => Mixed ? null : CopiedText.Number(Degrees, FieldKind.F32);

    /// <summary>Turns the element to <paramref name="degrees"/>, and with several picked, each of them, as one change.</summary>
    public void Set(double degrees) => Across<TurnRow>(row => row.Turn(degrees));

    /// <summary>Why Paste cannot take <paramref name="text"/>, or null when it can: a number, of degrees.</summary>
    public string? WhyNotPasted(string? text) =>
        Computed ? Copying.Unsettable
        : text is null ? Copying.NoText
        : CopiedText.TryNumber(text, FieldKind.F64, out _) ? null
        : "The clipboard holds no number.";

    /// <summary>Turns the element to the angle <paramref name="text"/> says, and with several picked, each of them.</summary>
    public bool Paste(string text)
    {
        if (WhyNotPasted(text) is not null || !CopiedText.TryNumber(text, FieldKind.F64, out FieldValue degrees))
        {
            return false;
        }

        Set(degrees.Number);
        return true;
    }

    /// <inheritdoc/>
    internal override void Compare(IReadOnlyList<InspectorRow> peers)
    {
        bool mixed = peers.OfType<TurnRow>().Any(peer => peer.Degrees != Degrees);
        if (mixed != Mixed)
        {
            Mixed = mixed;
            Notify(nameof(Mixed));
        }
    }

    /// <inheritdoc/>
    internal override void Refresh()
    {
        if (_editing)
        {
            return;
        }

        double world = World();
        if (_typed is { } typed)
        {
            if (Same(typed, world))
            {
                // The world has the rotation somebody set: keep showing it the way they wrote it.
                _patience = 0;
                Show(typed);
                return;
            }

            if (_patience > 0)
            {
                // Not there yet. A slow frame should not flick the angle back and forth.
                _patience--;
                Show(typed);
                return;
            }

            // Something else turned it, or the write was refused: the world is right.
            _typed = null;
        }

        Show(world);
    }

    /// <inheritdoc/>
    internal override void Release()
    {
        _typed = null;
        _patience = 0;
    }

    private void Turn(double degrees)
    {
        if (!double.IsFinite(degrees) || Computed)
        {
            return;
        }

        double radians = degrees * Math.PI / 180d;
        (double cos, double sin) = (Math.Cos(radians), Math.Sin(radians));

        // Turned to what it is already, as it shows it: nothing to ask, and nothing to undo.
        if (degrees == Degrees && (float)cos == (float)_cos.Value && (float)sin == (float)_sin.Value)
        {
            return;
        }

        _typed = degrees;
        _patience = FieldValueViewModel.Patience;
        Show(degrees);
        _inspector.Edited(
            _component,
            [
                new ValueEdit(_cos.Offset, _cos.Kind, cos, _cos.Value, $"{_field.Name}.{_cos.Label}"),
                new ValueEdit(_sin.Offset, _sin.Kind, sin, _sin.Value, $"{_field.Name}.{_sin.Label}"),
            ],
            $"{_component.Name}.{_field.Name}");
    }

    /// <summary>The angle the world's cosine and sine make, in degrees, −180 to 180.</summary>
    private double World() => Math.Atan2(_sin.Value, _cos.Value) * 180d / Math.PI;

    /// <summary>Whether two angles are one rotation, a whole turn apart or not, as far as an <c>f32</c> tells.</summary>
    private static bool Same(double typed, double world)
    {
        double apart = Math.Abs(typed - world) % 360d;
        return Math.Min(apart, 360d - apart) < 1e-3;
    }

    private void Show(double degrees)
    {
        if (Degrees != degrees)
        {
            Degrees = degrees;
            Notify(nameof(Degrees));
        }
    }
}

/// <summary>
/// What an editor builds its section from: the rows it can ask for, over the components it takes
/// on that the entity carries.
/// </summary>
/// <remarks>
/// Each asks by the engine's names — the component, and the field as the generic editor rows it:
/// <c>translation</c> for the three numbers that arrive as <c>translation.x</c>, <c>.y</c> and
/// <c>.z</c>. Each returns null when the entity does not carry that, so an editor can fall back to
/// the fields rather than show half a section.
/// </remarks>
public sealed class InspectorRows
{
    private readonly InspectorViewModel _inspector;
    private readonly IReadOnlyList<ComponentViewModel> _components;

    internal InspectorRows(InspectorViewModel inspector, IReadOnlyList<ComponentViewModel> components)
    {
        _inspector = inspector;
        _components = components;
    }

    /// <summary>A field's numbers under another name, or null if there is no such field.</summary>
    public FieldRow? Numbers(string component, string field, string label) =>
        Find(component, field) is ({ } owner, { } found) ? new FieldRow(label, found) { Component = owner.Id } : null;

    /// <summary>
    /// A quaternion field as three angles in degrees, or null if there is no such field or it is
    /// not four numbers labeled x, y, z and w.
    /// </summary>
    public AnglesRow? Angles(string component, string field, string label)
    {
        if (Find(component, field) is not ({ } owner, { } found))
        {
            return null;
        }

        var quaternion = new FieldValueViewModel[4];
        string[] parts = ["x", "y", "z", "w"];

        for (int at = 0; at < parts.Length; at++)
        {
            FieldValueViewModel? value = found.Values.FirstOrDefault(candidate => candidate.Label == parts[at]);
            if (value is null)
            {
                return null;
            }

            quaternion[at] = value;
        }

        return new AnglesRow(label, _inspector, owner, found, quaternion);
    }

    /// <summary>
    /// A component that is an enum of Bevy's projections, as <see cref="ProjectionRow"/> shows one,
    /// or null if there is no such component or it is not an enum holding a perspective and an
    /// orthographic variant.
    /// </summary>
    public ProjectionRow? Projection(string component, string label)
    {
        ChoiceViewModel? whole = Named(component)?.Choices.FirstOrDefault(choice => choice.Path.Length == 0);

        return whole is not null
            && whole.Variants.Any(variant => variant.Name == ProjectionRow.Perspective)
            && whole.Variants.Any(variant => variant.Name == ProjectionRow.Orthographic)
                ? new ProjectionRow(label, whole)
                : null;
    }

    /// <summary>A component's fields, as the generic editor shows them, or null if there is no such component.</summary>
    public FieldsRow? Fields(string component) => Named(component) is { } found ? new FieldsRow(found) : null;

    /// <summary>A component's fields under a heading, as the generic editor shows them, or null if there is no such component.</summary>
    public FieldsRow? Fields(string component, string heading) =>
        Named(component) is { } found ? new FieldsRow(found, heading) : null;

    /// <summary>
    /// Some of a component's fields, as the generic editor shows them — those named, and the enums
    /// in them — or null if there is no such component; see <see cref="FieldsRow.Shows"/>.
    /// </summary>
    public FieldsRow? Part(string component, params string[] fields) =>
        Named(component) is { } found ? new FieldsRow(found, null, new HashSet<string>(fields, StringComparer.Ordinal)) : null;

    /// <summary>
    /// A rotation in a plane as one angle in degrees, or null if there is no such field or it is not
    /// two numbers labeled cos and sin; see <see cref="TurnRow"/>.
    /// </summary>
    public TurnRow? Turn(string component, string field, string label) =>
        Find(component, field) is ({ } owner, { } found)
        && found.Values.FirstOrDefault(value => value.Label == "cos") is { } cos
        && found.Values.FirstOrDefault(value => value.Label == "sin") is { } sin
            ? new TurnRow(label, _inspector, owner, found, cos, sin)
            : null;

    /// <summary>
    /// An enum of a component's under another name, its variants called as <paramref name="names"/>
    /// says where it names them, or null if there is no such enum.
    /// </summary>
    public ChoiceRow? Choice(string component, string path, string label, IReadOnlyDictionary<string, string>? names = null) =>
        ChoiceOf(component, path) is { } found ? new ChoiceRow(label, found, names) : null;

    /// <summary>
    /// Switches on one line, one for each field named — each a single number — by what each is
    /// called; or null if any is not there.
    /// </summary>
    public TicksRow? Ticks(string component, string label, params (string Field, string Label)[] ticks)
    {
        var found = new List<(string Label, FieldViewModel Field)>(ticks.Length);
        foreach ((string field, string called) in ticks)
        {
            if (Find(component, field) is not (_, { Count: 1 } row))
            {
                return null;
            }

            found.Add((called, row));
        }

        return new TicksRow(label, found);
    }

    /// <summary>The inspector the rows are for, which an editor's own rows do what they do through.</summary>
    internal InspectorViewModel Inspector => _inspector;

    /// <summary>The enum at <paramref name="path"/> in a component, or null.</summary>
    internal ChoiceViewModel? ChoiceOf(string component, string path) =>
        Named(component)?.Choices.FirstOrDefault(choice => choice.Path == path);

    /// <summary>A component the entity carries, by the engine's name for it, or null.</summary>
    internal ComponentViewModel? ComponentNamed(string component) => Named(component);

    /// <summary>A field of a component, with the component, or nulls.</summary>
    internal (ComponentViewModel? Component, FieldViewModel? Field) FieldOf(string component, string field) => Find(component, field);

    private ComponentViewModel? Named(string component) =>
        _components.FirstOrDefault(candidate => candidate.Name == component);

    private (ComponentViewModel? Component, FieldViewModel? Field) Find(string component, string field)
    {
        foreach (ComponentViewModel candidate in _components)
        {
            if (candidate.Name != component)
            {
                continue;
            }

            foreach (FieldViewModel row in candidate.Fields)
            {
                if (row.Name == field)
                {
                    return (candidate, row);
                }
            }
        }

        return (null, null);
    }
}

/// <summary>
/// The transform as Position, Rotation and Scale — the rotation as three angles in degrees rather
/// than the quaternion the engine keeps.
/// </summary>
/// <remarks>
/// The first editor of its own, and the one nearly everything carries. Where the transform the
/// entity carries does not have the fields this expects, the section shows the fields as they
/// come, rather than a transform with a row missing.
/// </remarks>
public sealed class TransformEditor : ComponentEditor
{
    /// <inheritdoc/>
    public override string Title => "Transform";

    /// <inheritdoc/>
    public override IReadOnlyList<string> Components { get; } = ["Transform"];

    /// <inheritdoc/>
    protected internal override IReadOnlyList<InspectorRow>? Build(InspectorRows rows) =>
        rows.Numbers("Transform", "translation", "Position") is { } position
        && rows.Angles("Transform", "rotation", "Rotation") is { } rotation
        && rows.Numbers("Transform", "scale", "Scale") is { } scale
            ? [position, rotation, scale]
            : null;
}
