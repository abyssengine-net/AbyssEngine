using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What an Inspector edit does while the Animation window shows its clip or records: the Inspector
/// shows the clip's values at the playhead, and an edit of what the clip animates is keyed into the
/// clip instead of made to the entity.
/// </summary>
internal sealed class ClipKeying
{
    private readonly EditorViewModel _editor;

    internal ClipKeying(EditorViewModel editor) => _editor = editor;

    /// <summary>What the picked element holds under the Animation window's clip, by its enum's path, where the Inspector shows the clip's.</summary>
    private readonly Dictionary<(ulong Entity, ComponentId Component, string Path), string> _underClip = [];

    /// <summary>The numbers the picked element holds under the Animation window's clip, by their places, where the Inspector shows the clip's.</summary>
    private readonly Dictionary<(ulong Entity, ComponentId Component, int Offset), FieldValue> _underNumbers = [];

    /// <summary>The material the picked object is drawn with as it is under the Animation window's clip, where the Inspector shows the clip's values of it.</summary>
    private MaterialSnapshot? _underMaterial;

    /// <summary>
    /// The capture as the Inspector shows it while the Animation window shows its clip: what the clip
    /// writes of the picked element on the canvas, or of the picked scene object in the Scene view, at
    /// the playhead, in place of its own values, and marked for the Inspector to tint
    /// (<see cref="UiAnimation.Shown"/>, <see cref="SceneAnimation.Shown"/>), and of the material a
    /// scene object is drawn with (<see cref="MaterialShown"/>); the capture as it is otherwise. What
    /// it replaced is kept, so what of an edit is not keyed is undone to the entity's own value, not
    /// the clip's.
    /// </summary>
    internal InspectionSnapshot ClipShown(InspectionSnapshot snapshot)
    {
        _underClip.Clear();
        _underNumbers.Clear();
        _underMaterial = null;
        HashSet<string> animated = new(StringComparer.Ordinal);
        Dictionary<(ComponentId Component, string Field), double[]> angles = [];
        AnimationWindowViewModel window = _editor.AnimationWindow;
        if (window is { ShowsClip: true, Document: { } document } && snapshot.Selected != 0
            && window.Animated.FirstOrDefault(each => each.Entity == snapshot.Selected) is { } owner)
        {
            float time = window.Timeline.Time;
            List<ClipCurve> curves = [.. document.Curves.Where(curve => curve.Path == owner.Path && curve.Keys.Count > 0)];
            List<ComponentSnapshot> components = [];
            foreach (ComponentSnapshot component in snapshot.Components)
            {
                (ComponentSnapshot shown, IReadOnlyList<string> marked) = window.IsElement
                    ? UiAnimation.Shown(component, curves.GroupBy(curve => curve.Field, StringComparer.Ordinal)
                        .ToDictionary(group => group.Key, group => (group.First().Sample(time), group.First().Unit), StringComparer.Ordinal))
                    : component.Name == TransformName
                        ? PosedTransform(snapshot.Selected, component, angles)
                        : SceneShown(snapshot.Selected, component, curves.GroupBy(curve => curve.Field, StringComparer.Ordinal)
                            .ToDictionary(group => group.Key, group => group.First().Sample(time), StringComparer.Ordinal), angles);
                components.Add(shown);
                animated.UnionWith(marked);
                foreach (ChoiceSnapshot choice in component.Choices ?? [])
                {
                    if (choice.Value is { } own && marked.Contains($"{component.Name}/{choice.Choice.Path}"))
                    {
                        _underClip[(snapshot.Selected, component.Id, choice.Choice.Path)] = own;
                    }
                }

                // The numbers given the clip's value, by the snapshots put in their place.
                foreach (FieldSnapshot field in component.Fields.Where((field, at) => at < shown.Fields.Count && !ReferenceEquals(field, shown.Fields[at])))
                {
                    int size = field.Kind.SizeOf();
                    for (int at = 0; at < field.Values.Count; at++)
                    {
                        _underNumbers[(snapshot.Selected, component.Id, field.Offset + (at * size))] = field.Values[at];
                    }
                }
            }

            snapshot = snapshot with { Components = components };
            if (!window.IsElement && snapshot.Material is { } material
                && MaterialShown(material, curves.GroupBy(curve => curve.Field, StringComparer.Ordinal)
                    .ToDictionary(group => group.Key, group => group.First().Sample(time), StringComparer.Ordinal)) is ({ } posed, { Count: > 0 } keyed))
            {
                _underMaterial = material;
                snapshot = snapshot with { Material = posed };
                animated.UnionWith(keyed);
            }
        }

        _editor.Inspector.Animated = animated;
        _editor.Inspector.ClipAngles = angles;
        return snapshot;
    }

    /// <summary>The component an object's place, turn and size are kept in, as the engine names it.</summary>
    private const string TransformName = "Transform";

    /// <summary>
    /// The material a scene object is drawn with as the Animation window's clip shows it at the
    /// playhead: each number a curve of <paramref name="values"/> keys (<see cref="MaterialAnimation"/>)
    /// given the curve's value, a whole number rounded as the engine writes one, and each row so given
    /// named, <c>Material/speed</c>, <c>Material/base_color</c>, for the Inspector to tint. A surface
    /// not described yet is shown as it is.
    /// </summary>
    private static (MaterialSnapshot Shown, IReadOnlyList<string> Animated) MaterialShown(MaterialSnapshot material, IReadOnlyDictionary<string, float> values)
    {
        List<string> animated = [];
        if (material.Values is { } held)
        {
            List<ShaderValueSnapshot> shaded = [.. held];
            for (int at = 0; at < shaded.Count; at++)
            {
                ShaderValue value = shaded[at].Value;
                double[] numbers = [.. shaded[at].Numbers];
                bool keyed = false;
                for (int part = 0; MaterialAnimation.Keys(value) && part < value.Count && part < numbers.Length; part++)
                {
                    if (values.TryGetValue(MaterialAnimation.FieldOf(value.Name, value.Count, value.IsColor, part), out float written))
                    {
                        // A clip keys a color's red, green and blue in sRGB, and the material holds them linear.
                        numbers[part] = value.IsColor && part < 3 ? ColorSpace.ToLinear(written)
                            : value.Kind == FieldKind.F32 ? written
                            : Math.Round(written);
                        keyed = true;
                    }
                }

                if (keyed)
                {
                    shaded[at] = shaded[at] with { Numbers = numbers };
                    animated.Add($"{MaterialAnimation.Component}/{value.Name}");
                }
            }

            return animated.Count == 0 ? (material, animated) : (material with { Values = shaded }, animated);
        }

        if (!material.Described)
        {
            return (material, animated);
        }

        MaterialSpec spec = material.Spec;
        foreach ((string name, MaterialField field, int count, bool color) in MaterialAnimation.SurfaceValues)
        {
            int stride = field.Kind.SizeOf();
            bool keyed = false;
            for (int part = 0; part < count; part++)
            {
                if (values.TryGetValue(MaterialAnimation.FieldOf(name, count, color, part), out float written))
                {
                    spec = spec.With(field.Offset + (part * stride), field.Kind, written);
                    keyed = true;
                }
            }

            if (keyed)
            {
                animated.Add($"{MaterialAnimation.Component}/{field.Name}");
            }
        }

        return animated.Count == 0 ? (material, animated) : (material with { Spec = spec }, animated);
    }

    /// <summary>
    /// A scene object's transform as the Scene view draws it while the Animation window poses the
    /// scene, each part the clip writes marked, <c>Transform/rotation</c>, so what is edited starts from
    /// what is seen; and the angles the clip keys of its turn, into <paramref name="angles"/>. The capture
    /// flattens a transform, a number a field: <c>rotation.x</c>.
    /// </summary>
    private (ComponentSnapshot Shown, IReadOnlyList<string> Animated) PosedTransform(ulong entity, ComponentSnapshot transform, Dictionary<(ComponentId Component, string Field), double[]> angles)
    {
        if (PlacedOf(entity, transform) is not { } own || _editor.AnimationWindow.Posed(own) is not { } posed)
        {
            return (transform, []);
        }

        bool Writes(string part) => new[] { "x", "y", "z" }.Any(axis => _editor.AnimationWindow.Animates(entity, $"Transform.{part}.{axis}"));
        (bool moves, bool turns, bool sizes) = (Writes("translation"), Writes("rotation"), Writes("scale"));
        List<FieldSnapshot> fields = [];
        foreach (FieldSnapshot field in transform.Fields)
        {
            double? shown = field.Values.Count != 1 ? null : field.Name switch
            {
                "translation.x" when moves => posed.Translation.X,
                "translation.y" when moves => posed.Translation.Y,
                "translation.z" when moves => posed.Translation.Z,
                "rotation.x" when turns => posed.Rotation.X,
                "rotation.y" when turns => posed.Rotation.Y,
                "rotation.z" when turns => posed.Rotation.Z,
                "rotation.w" when turns => posed.Rotation.W,
                "scale.x" when sizes => posed.Scale.X,
                "scale.y" when sizes => posed.Scale.Y,
                "scale.z" when sizes => posed.Scale.Z,
                _ => null,
            };
            fields.Add(shown is double number ? field with { Values = [FieldValue.Of(number)] } : field);
        }

        if (turns && _editor.AnimationWindow.AnglesShown(entity, own.Rotation) is { } keyed)
        {
            angles[(transform.Id, "rotation")] = [keyed.X, keyed.Y, keyed.Z];
        }

        string[] marked = [.. new[] { moves ? "translation" : null, turns ? "rotation" : null, sizes ? "scale" : null }.OfType<string>().Select(part => $"{TransformName}/{part}")];
        return (marked.Length == 0 ? transform : transform with { Fields = fields }, marked);
    }

    /// <summary>
    /// A scene object's component as the Animation window's clip shows it at the playhead: each game's
    /// turn it holds (<see cref="ClipTurn"/>) the rotation the clip keys, its four numbers, its angles as
    /// the curves key them into <paramref name="angles"/>, and its row marked; then the rest the clip
    /// writes of it (<see cref="SceneAnimation.Shown"/>). A turn's angle is never shown as a number of it.
    /// </summary>
    private (ComponentSnapshot Shown, IReadOnlyList<string> Animated) SceneShown(ulong entity, ComponentSnapshot component, Dictionary<string, float> values, Dictionary<(ComponentId Component, string Field), double[]> angles)
    {
        List<string> marked = [];
        List<FieldSnapshot> fields = [.. component.Fields];
        string prefix = component.Name + ".";
        foreach (string game in _editor.Project.CurveTurns.Where(turn => turn.StartsWith(prefix, StringComparison.Ordinal)))
        {
            string name = game[prefix.Length..];
            int[] at = [.. new[] { "X", "Y", "Z", "W" }.Select(axis => fields.FindIndex(field => field.Name == $"{name}.{axis}" && field.Values.Count == 1))];
            var turn = ClipTurn.Of(game);
            foreach (string angle in turn.Angles)
            {
                values.Remove(angle);
            }

            if (at.Any(index => index < 0))
            {
                continue;
            }

            float Part(int axis) => (float)fields[at[axis]].Values[0].Number;
            if (_editor.AnimationWindow.TurnShown(entity, turn, new Quaternion(Part(0), Part(1), Part(2), Part(3))) is not { } shown)
            {
                continue;
            }

            float[] parts = [shown.Turn.X, shown.Turn.Y, shown.Turn.Z, shown.Turn.W];
            for (int axis = 0; axis < 4; axis++)
            {
                fields[at[axis]] = fields[at[axis]] with { Values = [FieldValue.Of(parts[axis])] };
            }

            angles[(component.Id, name)] = [shown.Angles.X, shown.Angles.Y, shown.Angles.Z];
            marked.Add($"{component.Name}/{name}");
        }

        (ComponentSnapshot rest, IReadOnlyList<string> also) = SceneAnimation.Shown(component with { Fields = fields }, values);
        return (rest, [.. marked, .. also]);
    }

    /// <summary>
    /// An entity's transform as a capture of its Transform read it, a number a field
    /// (<c>translation.x</c>): its translation, rotation and scale; null where any is missing.
    /// </summary>
    private static Placed? PlacedOf(ulong entity, ComponentSnapshot transform)
    {
        float? Number(string name) =>
            transform.Fields.FirstOrDefault(field => field.Name == name && field.Values.Count == 1) is { } found ? (float)found.Values[0].Number : null;
        Vector3? Three(string name) =>
            Number($"{name}.x") is { } x && Number($"{name}.y") is { } y && Number($"{name}.z") is { } z ? new Vector3(x, y, z) : null;
        return Three("translation") is { } at && Three("scale") is { } size
            && Number("rotation.x") is { } rx && Number("rotation.y") is { } ry && Number("rotation.z") is { } rz && Number("rotation.w") is { } rw
            ? new Placed(entity, at, new Quaternion(rx, ry, rz, rw), size)
            : null;
    }

    /// <summary>
    /// An edit of what the Inspector shows of the Animation window's clip, made with Record off, as
    /// it is undone: to what the element held under the clip; a material's, which crosses whole, made
    /// from what the material holds under the clip with only what the edit changed; any other as it is.
    /// </summary>
    internal Change Unshown(Change change) => change switch
    {
        ChoiceChange choice when _underClip.TryGetValue((choice.Entity, choice.Component, choice.Path), out string? own) => choice with { Before = own },
        FieldChange field => field with { Before = Under(field.Before) },
        FieldsChange fields => fields with { Before = [.. fields.Before.Select(Under)] },
        SurfaceChange surface when MaterialKeyed(surface.After.Material) is not null && _underMaterial is { Described: true, Values: null } own && own.Id == surface.After.Material =>
            surface with
            {
                Before = surface.Before with { Spec = own.Spec },
                After = surface.After with { Spec = Changed(own.Spec, surface.Before.Spec, surface.After.Spec) },
            },
        ShaderValueChange value when MaterialKeyed(value.After.Material) is not null && _underMaterial is { } own && own.Id == value.After.Material
            && own.Values?.FirstOrDefault(each => each.Value.Name == value.After.Name) is { } held =>
            UnshownValue(value, ShadedMaterialViewModel.Words(held.Value, held.Numbers)),
        _ => change,
    };

    /// <summary>
    /// <paramref name="own"/> with what changed from <paramref name="before"/> to <paramref name="after"/>,
    /// four bytes at a time, as a surface crosses whole: the clip's numbers shown in the rest
    /// never made the material's.
    /// </summary>
    /// <remarks>
    /// Four bytes hold one number or half a texture id, save the four switches, which share them: a clip keys only the
    /// numbers <see cref="MaterialAnimation"/> lists, so the switches <paramref name="before"/> shows are
    /// <paramref name="own"/>'s, and taking all four from <paramref name="after"/> takes only the one edited.
    /// </remarks>
    private static MaterialSpec Changed(MaterialSpec own, MaterialSpec before, MaterialSpec after)
    {
        Span<uint> made = MemoryMarshal.Cast<MaterialSpec, uint>(new Span<MaterialSpec>(ref own));
        ReadOnlySpan<uint> was = MemoryMarshal.Cast<MaterialSpec, uint>(new ReadOnlySpan<MaterialSpec>(in before));
        ReadOnlySpan<uint> now = MemoryMarshal.Cast<MaterialSpec, uint>(new ReadOnlySpan<MaterialSpec>(in after));
        for (int at = 0; at < made.Length; at++)
        {
            if (was[at] != now[at])
            {
                made[at] = now[at];
            }
        }

        return own;
    }

    /// <summary>A value of a game's shader edited, from what the material holds under the clip, <paramref name="own"/>: each of its numbers the edit changed, the rest its own.</summary>
    private static ShaderValueChange UnshownValue(ShaderValueChange change, IReadOnlyList<uint> own)
    {
        uint[] made = [.. own];
        for (int part = 0; part < made.Length && part < change.Before.Words.Count && part < change.After.Words.Count; part++)
        {
            if (change.Before.Words[part] != change.After.Words[part])
            {
                made[part] = change.After.Words[part];
            }
        }

        return change with { Before = change.Before with { Words = own }, After = change.After with { Words = made } };
    }

    /// <summary>A number an edit changed, as the element held it under the Animation window's clip, where the clip showed it.</summary>
    private FieldEdit Under(FieldEdit edit) =>
        _underNumbers.TryGetValue((edit.Entity, edit.Component, edit.Offset), out FieldValue own) ? edit with { Value = own } : edit;

    /// <summary>
    /// Keys at the playhead what <paramref name="change"/> changes of an element or a scene object the
    /// Animation window's Animator moves, where the window shows its clip and the clip animates it - or
    /// with Record on, any of it - in place of the change, which the clip would draw over: a length, a
    /// color, a number, a move, a scale, a turn and a value of a scene object's material
    /// (<see cref="AnimationWindowViewModel.Key"/>,
    /// <see cref="AnimationWindowViewModel.KeyTransform"/>).
    /// </summary>
    /// <returns>What of the change is still the entity's own to make; null where all of it was keyed.</returns>
    internal Change? Keyed(Change change)
    {
        AnimationWindowViewModel window = _editor.AnimationWindow;
        if (!(window.Recording || window.ShowsClip))
        {
            return change;
        }

        return change switch
        {
            ChoiceChange choice when _editor.NameOf(choice.Component) is { } component => KeyedChoice(choice, component),
            FieldChange field when TransformOf(field.After) is { } transform => KeyedTransform(change, transform, [field.After]),
            FieldsChange fields when fields.After.Count > 0 && TransformOf(fields.After[0]) is { } transform => KeyedTransform(change, transform, fields.After),
            FieldsChange fields when GameTurnOf(fields.After) is ({ } component, { } row) => KeyedGameTurn(change, component, row, fields.After),
            FieldChange field => KeyedNumbers(change, [field.Before], [field.After]),
            FieldsChange fields => KeyedNumbers(change, fields.Before, fields.After),
            SurfaceChange surface when MaterialKeyed(surface.After.Material) is { } entity => KeyedSurface(surface, entity),
            ShaderValueChange value when MaterialKeyed(value.After.Material) is { } entity => KeyedShaderValue(value, entity),
            _ => change,
        };
    }

    /// <summary>
    /// The picked scene object an edit of <paramref name="material"/> is keyed on: made in the
    /// Inspector's rows of the material the object is drawn with, not in a material file's, which
    /// edit the material itself. Null for any other edit.
    /// </summary>
    private ulong? MaterialKeyed(MaterialId material)
    {
        InspectorViewModel inspector = _editor.Inspector;
        return !_editor.AnimationWindow.IsElement && inspector.File is null && inspector.Several == 0 && inspector.Entity != 0
            && inspector.Material?.Id == material
            ? inspector.Entity
            : null;
    }

    /// <summary>
    /// A surface edited in the Inspector and keyed, each number by the curve that writes it
    /// (<see cref="MaterialAnimation"/>), a color whole where any channel changed: what no curve keys
    /// is the material's own, the rest of the change.
    /// </summary>
    private Change? KeyedSurface(SurfaceChange change, ulong entity)
    {
        (MaterialSpec before, MaterialSpec after) = (change.Before.Spec, change.After.Spec);
        List<(RecordedKey Key, int Offset, FieldKind Kind, double Was)> keys = [];
        foreach ((string name, MaterialField field, int count, bool color) in MaterialAnimation.SurfaceValues)
        {
            int stride = field.Kind.SizeOf();
            bool whole = color && Enumerable.Range(0, count).Any(part => before.Read(field, part) != after.Read(field, part));
            for (int part = 0; part < count; part++)
            {
                (double was, double now) = (before.Read(field, part), after.Read(field, part));
                if (whole || was != now)
                {
                    keys.Add((new RecordedKey(MaterialAnimation.FieldOf(name, count, color, part), LengthUnit.Px, (float)was, (float)now), field.Offset + (part * stride), field.Kind, was));
                }
            }
        }

        IReadOnlySet<string> keyed = _editor.AnimationWindow.Key(entity, [.. keys.Select(each => each.Key)]);
        if (keyed.Count == 0)
        {
            return change;
        }

        // Each number keyed is as it was: what is left is the material's own.
        MaterialSpec left = after;
        foreach ((RecordedKey key, int offset, FieldKind kind, double was) in keys.Where(each => keyed.Contains(each.Key.Field)))
        {
            left = left.With(offset, kind, was);
        }

        return left.Matches(before) ? null : change with { After = change.After with { Spec = left } };
    }

    /// <summary>
    /// A value of a game's shader edited in the Inspector and keyed, each of its numbers by the curve
    /// that writes it, a color whole where any channel changed: what no curve keys is the material's
    /// own, the rest of the change. A matrix is not keyed.
    /// </summary>
    private Change? KeyedShaderValue(ShaderValueChange change, ulong entity)
    {
        if (_editor.Inspector.Material?.Shaded?.ValueNamed(change.After.Name) is not { } value || !MaterialAnimation.Keys(value)
            || change.Before.Words.Count < value.Count || change.After.Words.Count < value.Count)
        {
            return change;
        }

        // A clip keys a color's red, green and blue in sRGB, and the material holds them linear.
        float Number(int part, uint word) => value.Kind switch
        {
            FieldKind.I32 => unchecked((int)word),
            FieldKind.U32 => word,
            _ when value.IsColor && part < 3 => (float)ColorSpace.ToSrgb(BitConverter.UInt32BitsToSingle(word)),
            _ => BitConverter.UInt32BitsToSingle(word),
        };
        bool whole = value.IsColor && !change.Before.Words.Take(value.Count).SequenceEqual(change.After.Words.Take(value.Count));
        List<RecordedKey> keys = [.. Enumerable.Range(0, value.Count)
            .Where(part => whole || change.Before.Words[part] != change.After.Words[part])
            .Select(part => new RecordedKey(MaterialAnimation.FieldOf(value.Name, value.Count, value.IsColor, part), LengthUnit.Px, Number(part, change.Before.Words[part]), Number(part, change.After.Words[part])))];
        IReadOnlySet<string> keyed = _editor.AnimationWindow.Key(entity, keys);
        if (keyed.Count == 0)
        {
            return change;
        }

        // Each number keyed is as it was: what is left is the material's own.
        uint[] left = [.. change.After.Words];
        for (int part = 0; part < value.Count; part++)
        {
            if (keyed.Contains(MaterialAnimation.FieldOf(value.Name, value.Count, value.IsColor, part)))
            {
                left[part] = change.Before.Words[part];
            }
        }

        return left.SequenceEqual(change.Before.Words) ? null : change with { After = change.After with { Words = left } };
    }

    /// <summary>
    /// The picked scene object's transform an edit is of, while the Animation window poses the scene and
    /// its clip writes the transform, or Record is on; null for any other, whose edit is as ever.
    /// </summary>
    private ComponentViewModel? TransformOf(FieldEdit edit) =>
        _editor.AnimationWindow.PosesScene && edit.Entity == _editor.Inspector.Entity && _editor.Inspector.Several == 0
        && (_editor.AnimationWindow.Recording || TransformFields.Any(field => _editor.AnimationWindow.Animates(edit.Entity, field)))
            ? _editor.Inspector.Components.FirstOrDefault(component => component.Id == edit.Component && component.Name == TransformName)
            : null;

    /// <summary>Every field of a transform a clip's curve keys: its place's, its turn's angles and its size's.</summary>
    private static readonly string[] TransformFields = [.. SceneAnimation.All.Where(property => property.Component == TransformName).SelectMany(property => property.Fields)];

    /// <summary>
    /// The picked scene object's game turn an edit is of - a component's Quaternion field, whose angles
    /// row wrote all four of its numbers - while the Animation window shows a clip on the scene; null
    /// for any other edit.
    /// </summary>
    private (ComponentViewModel? Component, FieldViewModel? Row) GameTurnOf(IReadOnlyList<FieldEdit> edits)
    {
        if (edits.Count == 0 || !_editor.AnimationWindow.ShowsClip || _editor.AnimationWindow.IsElement || edits[0].Entity != _editor.Inspector.Entity || _editor.Inspector.Several != 0
            || _editor.Inspector.Components.FirstOrDefault(component => component.Id == edits[0].Component) is not { } component
            || component.Fields.FirstOrDefault(row => row.IsTurn && row.Values.Any(value => value.Offset == edits[0].Offset)) is not { } row
            || !edits.All(edit => edit.Component == component.Id && row.Values.Any(value => value.Offset == edit.Offset))
            || !_editor.Project.CurveTurns.Contains($"{component.Name}.{row.Name}", StringComparer.Ordinal))
        {
            return (null, null);
        }

        return (component, row);
    }

    /// <summary>
    /// A game's turn edited in the Inspector while the Animation window shows its clip, keyed as a
    /// transform's rotation is (<see cref="AnimationWindowViewModel.KeyTurn"/>): from what the Inspector
    /// shows, the clip's, to that with <paramref name="edits"/>, at the angles typed. What of it nothing
    /// keys is the entity's own, made on its turn under the clip.
    /// </summary>
    private Change? KeyedGameTurn(Change change, ComponentViewModel component, FieldViewModel row, IReadOnlyList<FieldEdit> edits)
    {
        FieldValueViewModel? Part(string axis) => row.Values.FirstOrDefault(value => string.Equals(value.Label, axis, StringComparison.OrdinalIgnoreCase));
        if (Part("x") is not { } x || Part("y") is not { } y || Part("z") is not { } z || Part("w") is not { } w)
        {
            return change;
        }

        ulong entity = edits[0].Entity;
        FieldValueViewModel[] values = [x, y, z, w];
        float[] shown = [.. values.Select(value => (float)value.Value)];
        float[] own = [.. values.Select(value => _underNumbers.TryGetValue((entity, component.Id, value.Offset), out FieldValue under) ? (float)under.Number : (float)value.Value)];
        float[] edited = [.. shown];
        foreach (FieldEdit edit in edits)
        {
            int at = Array.FindIndex(values, value => value.Offset == edit.Offset);
            if (at >= 0)
            {
                edited[at] = (float)edit.Value.Number;
            }
        }

        static Quaternion Of(float[] parts) => new(parts[0], parts[1], parts[2], parts[3]);
        Vector3? typed = row.Angles is { } angles ? new Vector3((float)angles[0], (float)angles[1], (float)angles[2]) : null;
        (Quaternion scene, bool keyed) = _editor.AnimationWindow.KeyTurn(entity, ClipTurn.Of($"{component.Name}.{row.Name}"), Of(own), Of(shown), Quaternion.Normalize(Of(edited)), typed);
        if (!keyed && own.SequenceEqual(shown))
        {
            return change;
        }

        // What of the edit is the entity's own, from its own turn, never the clip's.
        float[] made = [scene.X, scene.Y, scene.Z, scene.W];
        List<int> moved = [.. Enumerable.Range(0, 4).Where(at => made[at] != own[at])];
        if (moved.Count == 0)
        {
            return null;
        }

        FieldEdit Edit(int at, float number) => new(entity, component.Id, values[at].Offset, values[at].Kind, FieldValue.Of(number));
        return new FieldsChange([.. moved.Select(at => Edit(at, own[at]))], [.. moved.Select(at => Edit(at, made[at]))], ((FieldsChange)change).Name);
    }

    /// <summary>
    /// An enum's change keyed, a color whole where any channel changed: what of it no curve keys is the
    /// entity's own, its value under the clip with those channels changed.
    /// </summary>
    private Change? KeyedChoice(ChoiceChange choice, string component)
    {
        IReadOnlyList<RecordedKey> keys = _editor.AnimationWindow.IsElement
            ? UiAnimation.KeysOf(component, choice.Path, choice.Before, choice.After)
            : SceneAnimation.KeysOf(component, choice.Path, choice.Before, choice.After);
        if (keys.Count > 1 && keys.All(key => key.Before == key.After))
        {
            return choice;
        }

        IReadOnlySet<string> keyed = _editor.AnimationWindow.Key(choice.Entity, keys);
        if (keyed.Count == 0)
        {
            return choice;
        }

        List<RecordedKey> left = [.. keys.Where(key => !keyed.Contains(key.Field) && key.Before != key.After)];
        if (left.Count == 0)
        {
            return null;
        }

        // A color with channels of no curve: those channels changed in its own value.
        string own = _underClip.GetValueOrDefault((choice.Entity, choice.Component, choice.Path)) ?? choice.Before;
        if (UiAnimation.Srgba(own) is not { } parts)
        {
            return null;
        }

        for (int at = 0; at < keys.Count && at < parts.Length; at++)
        {
            if (!keyed.Contains(keys[at].Field))
            {
                parts[at] = keys[at].After;
            }
        }

        return choice with { After = UiAnimation.SrgbaJson(parts) };
    }

    /// <summary>
    /// Numbers changed and keyed, each by the curve that writes it: what no curve keys is the entity's
    /// own, the rest of the change's numbers.
    /// </summary>
    private Change? KeyedNumbers(Change change, IReadOnlyList<FieldEdit> before, IReadOnlyList<FieldEdit> after)
    {
        if (after.Count == 0 || _editor.Inspector.Components.FirstOrDefault(component => component.Id == after[0].Component) is not { } component)
        {
            return change;
        }

        List<RecordedKey> keys = NumberKeys(component, before, after);
        IReadOnlySet<string> keyed = _editor.AnimationWindow.Key(after[0].Entity, keys);
        if (keyed.Count == 0)
        {
            return change;
        }

        List<int> left = [.. Enumerable.Range(0, Math.Min(before.Count, after.Count)).Where(at => CurveOf(component, after[at]) is not { } field || !keyed.Contains(field))];
        return left.Count == 0 ? null
            : change is FieldsChange fields ? fields with { Before = [.. left.Select(at => before[at])], After = [.. left.Select(at => after[at])] }
            : change;
    }

    /// <summary>
    /// A scene object's transform edited in the Inspector while the Animation window poses the scene,
    /// keyed: from what the Inspector shows, the clip's, to that with <paramref name="edits"/>; a turn at
    /// the angles typed. What of it nothing keys is the scene's own, made on the transform under the
    /// clip, as a turn about X the clip does not key is the object's with none of the clip's turn about Y.
    /// </summary>
    private Change? KeyedTransform(Change change, ComponentViewModel transform, IReadOnlyList<FieldEdit> edits)
    {
        FieldViewModel? Field(string name) => transform.Fields.FirstOrDefault(field => field.Name == name);
        if (Field("translation") is not { Values: [var tx, var ty, var tz] } || Field("rotation") is not { Values: [var rx, var ry, var rz, var rw] }
            || Field("scale") is not { Values: [var sx, var sy, var sz] })
        {
            return change;
        }

        ulong entity = edits[0].Entity;
        FieldValueViewModel[] values = [tx, ty, tz, rx, ry, rz, rw, sx, sy, sz];
        float[] shown = [.. values.Select(value => (float)value.Value)];
        float[] own = [.. values.Select(value => _underNumbers.TryGetValue((entity, transform.Id, value.Offset), out FieldValue under) ? (float)under.Number : (float)value.Value)];
        float[] edited = [.. shown];
        bool turned = false;
        foreach (FieldEdit edit in edits)
        {
            int at = Array.FindIndex(values, value => value.Offset == edit.Offset);
            if (at >= 0)
            {
                edited[at] = (float)edit.Value.Number;
                turned |= at is >= 3 and < 7;
            }
        }

        static Placed Of(ulong entity, float[] numbers) =>
            new(entity, new Vector3(numbers[0], numbers[1], numbers[2]), new Quaternion(numbers[3], numbers[4], numbers[5], numbers[6]), new Vector3(numbers[7], numbers[8], numbers[9]));
        Vector3? typed = turned && _editor.Inspector.Sections.SelectMany(section => section.Rows ?? []).OfType<AnglesRow>().FirstOrDefault(row => row.Component == transform.Id) is { } angles
            ? new Vector3((float)angles[0], (float)angles[1], (float)angles[2])
            : null;
        Placed after = Of(entity, edited) with { Rotation = Quaternion.Normalize(Of(entity, edited).Rotation) };
        Placed scene = _editor.AnimationWindow.KeyTransform(Of(entity, own), Of(entity, shown), after, typed).Scene;

        // What of the edit is the scene's, from its own transform, never the clip's: each of its numbers
        // that is not what it was under the clip.
        float[] made = [scene.Translation.X, scene.Translation.Y, scene.Translation.Z, scene.Rotation.X, scene.Rotation.Y, scene.Rotation.Z, scene.Rotation.W, scene.Scale.X, scene.Scale.Y, scene.Scale.Z];
        List<int> moved = [.. Enumerable.Range(0, values.Length).Where(at => made[at] != own[at])];
        if (moved.Count == 0)
        {
            return null;
        }

        FieldEdit Edit(int at, float number) => new(entity, transform.Id, values[at].Offset, values[at].Kind, FieldValue.Of(number));
        string name = change is FieldsChange many ? many.Name : ((FieldChange)change).Name;
        return new FieldsChange([.. moved.Select(at => Edit(at, own[at]))], [.. moved.Select(at => Edit(at, made[at]))], name);
    }

    /// <summary>
    /// The keys numbers changed of the picked entity make: a UI element's scale, opacity and its turn
    /// from the two numbers it is kept as, where both changed together; a scene object's number of
    /// one value, by its component's name and its own, <c>PointLight.intensity</c>.
    /// </summary>
    private List<RecordedKey> NumberKeys(ComponentViewModel component, IReadOnlyList<FieldEdit> before, IReadOnlyList<FieldEdit> after)
    {
        float Number(FieldEdit edit) => (float)edit.Value.Number;
        List<RecordedKey> keys = [];
        (float Before, float After)? cos = null, sin = null;
        for (int at = 0; at < after.Count && at < before.Count; at++)
        {
            string? name = Named(component, after[at]);
            switch (component.Name, name)
            {
                case ("UiTransform", "rotation.cos"):
                    cos = (Number(before[at]), Number(after[at]));
                    break;
                case ("UiTransform", "rotation.sin"):
                    sin = (Number(before[at]), Number(after[at]));
                    break;
                default:
                    if (CurveOf(component, after[at]) is { } field && Number(before[at]) != Number(after[at]))
                    {
                        keys.Add(new RecordedKey(field, LengthUnit.Px, Number(before[at]), Number(after[at])));
                    }

                    break;
            }
        }

        if (cos is { } turnedCos && sin is { } turnedSin)
        {
            static float Degrees(float cosine, float sine) => MathF.Atan2(sine, cosine) * 180f / MathF.PI;
            keys.Add(new RecordedKey(
                "UiTransform.rotation", LengthUnit.Px, Degrees(turnedCos.Before, turnedSin.Before), Degrees(turnedCos.After, turnedSin.After)));
        }

        return keys;
    }

    /// <summary>A number of a component by the row it is on and its label: <c>scale.x</c>, <c>intensity</c>.</summary>
    private static string? Named(ComponentViewModel component, FieldEdit edit) =>
        component.Fields.SelectMany(row => row.Values.Select(value => (row, value)))
            .Where(each => each.value.Offset == edit.Offset)
            .Select(each => each.row.Count > 1 ? $"{each.row.Name}.{each.value.Label}" : each.row.Name)
            .FirstOrDefault();

    /// <summary>
    /// The curve that writes a number an edit changed: a UI element's scale, opacity or turn; a scene
    /// object's number of one value, but its transform's, whose turn is keyed as angles. Null for any
    /// other.
    /// </summary>
    private string? CurveOf(ComponentViewModel component, FieldEdit edit) =>
        (component.Name, Named(component, edit), _editor.AnimationWindow.IsElement) switch
        {
            ("UiTransform", "scale.x" or "scale.y", true) => $"UiTransform.{Named(component, edit)}",
            ("UiOpacity", "opacity", true) => "UiOpacity.opacity",
            ("UiTransform", "rotation.cos" or "rotation.sin", true) => "UiTransform.rotation",
            (_, { } name, false) when component.Name != TransformName
                && component.Fields.Any(row => row.Count == 1 && row.Name == name) => $"{component.Name}.{name}",
            _ => null,
        };
}
