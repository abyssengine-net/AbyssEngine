using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// An entity's component given values written as a game's scene files write them - numbers, <c>[x, y, z]</c>,
/// booleans, a text, an enum's value, a file by its path, another entity - as changes the Inspector would make,
/// which undo puts back: for an AI agent, which knows the scene files' form from the engine's skills.
/// </summary>
public static class ComponentValues
{
    /// <summary>
    /// Reads <paramref name="fields"/>, a component's fields as a scene file writes them under its name, into the
    /// component <paramref name="component"/>; each file a field names given the identity
    /// <paramref name="database"/> knows it by, found by its path under the game's <c>assets</c> folder.
    /// </summary>
    /// <exception cref="InvalidOperationException">They are not written as a scene file writes them, saying why.</exception>
    public static SceneComponent Read(string component, JsonElement fields, AssetDatabase database)
    {
        ArgumentException.ThrowIfNullOrEmpty(component);
        ArgumentNullException.ThrowIfNull(database);
        if (fields.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException($"the fields of {component} are an object of each field's name and its value, not {fields.ValueKind.ToString().ToLowerInvariant()}");
        }

        // Read as one entity of a scene file, so every form a file has is read as a file's is: the
        // transform is the entity's own there, every other component among its components.
        var entity = new JsonObject();
        JsonNode written = JsonNode.Parse(fields.GetRawText())!;
        if (component == "Transform")
        {
            entity["transform"] = written;
        }
        else
        {
            entity["components"] = new JsonObject { [component] = written };
        }

        var file = new JsonObject
        {
            ["abyssScene"] = SceneDocument.CurrentVersion,
            ["assets"] = new JsonArray(),
            ["entities"] = new JsonArray(entity),
        };

        SceneDocument document;
        try
        {
            document = SceneJson.Parse(file.ToJsonString());
        }
        catch (Exception wrong) when (wrong is SceneFormatException or JsonException)
        {
            throw new InvalidOperationException(wrong.Message.TrimEnd('.'), wrong);
        }

        document.ResolveReferences(database);
        SceneComponent read = document.Entities[0].Components.Find(each => each.Name == component)
            ?? new SceneComponent { Name = component, Fields = [] };
        foreach (SceneField field in read.Fields)
        {
            if (field.Reference is { } reference && reference.Guid == AssetGuid.None)
            {
                throw new InvalidOperationException($"'{component}.{field.Name}' names {reference.Path ?? "no file"}, which the game's assets folder has no file at");
            }
        }

        return read;
    }

    /// <summary>
    /// The change that gives <paramref name="entity"/>'s component <paramref name="id"/> the values
    /// <paramref name="values"/> holds, the values it holds now read for the change undone. Engine thread.
    /// </summary>
    /// <param name="world">The world the entity is in, inside its frame.</param>
    /// <param name="entity">The entity, which carries the component.</param>
    /// <param name="id">The component.</param>
    /// <param name="values">Its values, as <see cref="Read"/> read them.</param>
    /// <param name="entities">The entity a field naming one is given for the id it was written with; null where there is none.</param>
    /// <exception cref="InvalidOperationException">A value the component cannot take, saying why; nothing is changed.</exception>
    public static Change Setting(World world, ulong entity, ComponentId id, SceneComponent values, Func<ulong, ulong?> entities)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(entities);

        SceneWrites writes = Planned(world, id, values);
        byte[] held = new byte[world.LayoutOf(id)?.Size ?? 0];
        if (held.Length > 0)
        {
            world.ReadComponent(entity, id, held);
        }

        IReadOnlyDictionary<string, string> chosen = writes.Choices.Count > 0 ? world.ChoicesIn(entity, id) : new Dictionary<string, string>();
        List<FieldEdit> before = [];
        List<FieldEdit> after = [];
        foreach (SceneNumbersWrite write in writes.Numbers)
        {
            int width = write.Field.Kind.SizeOf();
            int count = write.Text is null ? write.Field.Count : 1;
            for (int at = 0; at < count; at++)
            {
                int offset = write.Field.Offset + (at * width);
                FieldValue was = write.Field.Kind.Decode(held.AsSpan(offset, width));
                before.Add(new FieldEdit(entity, id, offset, write.Field.Kind, was));
                after.Add(Given(entity, id, write, at, offset, entities));
            }
        }

        List<Change> changes = [];
        if (after.Count > 0)
        {
            changes.Add(new FieldsChange(before, after, $"set {values.Name}"));
        }

        foreach (SceneChoiceWrite choice in writes.Choices)
        {
            string was = chosen.TryGetValue(choice.Path, out string? current) ? current : "null";
            changes.Add(new ChoiceChange(entity, id, choice.Path, was, choice.Value, $"set {values.Name}"));
        }

        return changes.Count == 1 ? changes[0] : new ManyChange(changes, $"set {values.Name}");
    }

    /// <summary>
    /// The change that adds the component <paramref name="component"/> to <paramref name="entity"/>, as the
    /// Inspector's Add Component does, given <paramref name="values"/> as it is added: one change, which undo
    /// takes off whole. Engine thread.
    /// </summary>
    /// <param name="world">The world the entity is in, inside its frame.</param>
    /// <param name="entity">The entity, which does not carry the component.</param>
    /// <param name="id">The component.</param>
    /// <param name="component">Its name, as the engine has it.</param>
    /// <param name="values">Its values, as <see cref="Read"/> read them; none for those it is added with.</param>
    /// <param name="entities">The entity a field naming one is given for the id it was written with; null where there is none.</param>
    /// <exception cref="InvalidOperationException">A value the component cannot take, saying why; nothing is changed.</exception>
    public static Change Adding(World world, ulong entity, ComponentId id, string component, SceneComponent? values, Func<ulong, ulong?> entities)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentException.ThrowIfNullOrEmpty(component);
        ArgumentNullException.ThrowIfNull(entities);

        if (values is not { Fields.Count: > 0 })
        {
            return new AddComponentChange(entity, component, new AddedComponents());
        }

        // The enums are chosen as it is added, as a menu's choices are; the numbers written after, what they held
        // before mattering to nothing, as undo takes the component off.
        SceneWrites writes = Planned(world, id, values);
        var added = new AddComponentChange(
            entity,
            component,
            new AddedComponents(),
            Choices: [.. writes.Choices.Select(choice => new KeyValuePair<string, string>(choice.Path, choice.Value))]);
        List<FieldEdit> after = [];
        foreach (SceneNumbersWrite write in writes.Numbers)
        {
            int width = write.Field.Kind.SizeOf();
            int count = write.Text is null ? write.Field.Count : 1;
            for (int at = 0; at < count; at++)
            {
                int offset = write.Field.Offset + (at * width);
                after.Add(Given(entity, id, write, at, offset, entities));
            }
        }

        if (after.Count == 0)
        {
            return added;
        }

        List<FieldEdit> before = [.. after.Select(edit => edit with { Value = default, Text = null })];
        return new ManyChange([added, new FieldsChange(before, after, $"set {component}")], added.Name);
    }

    /// <summary>What the component can take of the values, refused whole where it cannot take one of them.</summary>
    private static SceneWrites Planned(World world, ComponentId id, SceneComponent values)
    {
        SceneWrites writes = SceneFile.WritesOf(world, id, values);
        if (writes.Refused.Count > 0)
        {
            throw new InvalidOperationException(writes.Refused[0]);
        }

        if (writes.Numbers.Count == 0 && writes.Choices.Count == 0)
        {
            throw new InvalidOperationException($"no field of {values.Name} was given a value");
        }

        return writes;
    }

    /// <summary>The value one place of a field is given: a number, a text, or the entity a field names.</summary>
    private static FieldEdit Given(ulong entity, ComponentId id, SceneNumbersWrite write, int at, int offset, Func<ulong, ulong?> entities)
    {
        if (write.Text is string text)
        {
            return new FieldEdit(entity, id, offset, write.Field.Kind, default) { Text = text };
        }

        FieldValue value = write.Values[at];
        if (write.Entity)
        {
            ulong named = value.ToUInt64();
            ulong found = named == 0 ? 0 : entities(named)
                ?? throw new InvalidOperationException($"'{write.Field.Name}' names entity {named}, and there is none: ask the hierarchy for its id");
            value = FieldValue.Whole(found);
        }

        return new FieldEdit(entity, id, offset, write.Field.Kind, value);
    }
}
