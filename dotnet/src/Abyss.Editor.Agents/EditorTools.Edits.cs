using System.ComponentModel;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Abyss.Editor.Agents;

/// <remarks>
/// The tools that change what the editor has open, as its panels do: each change one step of its undo, named
/// for the agent (<see cref="EditorViewModel.DoForAgent"/>), and refused while the editor waits on the developer
/// to answer it, as every click is.
/// </remarks>
public sealed partial class EditorTools
{
    /// <summary>The <c>set_field</c> tool.</summary>
    [McpServerTool(Name = "set_field", Title = "Set fields", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Sets fields of a component an entity carries, as the Inspector does: one step of the editor's undo. The fields are written as the game's .scene files write the component, by the names inspect gives them: {\"intensity\": 2000, \"shadows_enabled\": 1}; a Bevy enum {\"Srgba\": {\"red\": 1, \"green\": 0.5, \"blue\": 0, \"alpha\": 1}}; a file by its path under assets/, {\"audio\": \"audio/step.wav\"}; an entity {\"entity\": id}, by its id from the hierarchy; the Transform {\"translation.y\": 1}. Answers with the component's values after. While the game plays, Stop undoes it.")]
    public Task<string> SetField(
        [Description("The entity, by its id from the hierarchy.")] ulong entity,
        [Description("The component, by its name as inspect writes it: Transform, PointLight, MyGame.Swing.")] string component,
        [Description("The fields to set and their values, as a .scene file writes them.")] JsonElement fields,
        CancellationToken cancellationToken = default) =>
        Call(
            nameof(SetField),
            token => Edit<(ulong Entity, string Component)>(
                world =>
                {
                    Entities entities = Listed(world);
                    ulong id = Found(entities, entity);
                    ComponentId type = Settable(world, component);
                    string name = world.NameOf(type);
                    if (!entities.Carries(id, type))
                    {
                        throw new McpException($"{entities.LabelOf(id)} has no {name}: add_component adds it");
                    }

                    SceneComponent values = Said(() => ComponentValues.Read(name, fields, _editor.Project.Database));
                    return (Said(() => ComponentValues.Setting(world, id, type, values, Following(entities))), (id, name));
                },
                (world, set) => Valued(world, set.Entity, set.Component),
                values: true,
                token),
            cancellationToken);

    /// <summary>The <c>add_component</c> tool.</summary>
    [McpServerTool(Name = "add_component", Title = "Add a component", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Adds a component to an entity, as the Inspector's Add Component does, with the components it needs: one step of the editor's undo. The components tool lists what can be added. Fields may be given as set_field takes them; the rest start as the component starts them. Answers with the component's values. While the game plays, Stop undoes it.")]
    public Task<string> AddComponent(
        [Description("The entity, by its id from the hierarchy.")] ulong entity,
        [Description("The component, by its name as the components tool lists it.")] string component,
        [Description("Fields to give it as it is added, as set_field takes them.")] JsonElement? fields = null,
        CancellationToken cancellationToken = default) =>
        Call(
            nameof(AddComponent),
            token => Edit<(ulong Entity, string Component)>(
                world =>
                {
                    Entities entities = Listed(world);
                    ulong id = Found(entities, entity);
                    string given = component?.Trim() ?? string.Empty;
                    IReadOnlyList<AddableComponent> addable = world.AddableComponents();
                    ComponentId? known = given.Length > 0 ? world.ComponentByName(given) : null;
                    string named = known is { } found ? world.NameOf(found) : given;
                    string name = addable.Select(each => each.Name).FirstOrDefault(each => each == given || each == named)
                        ?? throw (known is null
                            ? NoComponent(world, given, "the components tool lists those the Inspector adds")
                            : new McpException($"{given} is not a component the Inspector adds: the components tool lists those"));
                    ComponentId type = world.ComponentByName(name) ?? throw new McpException($"{name} is not a component of this world");
                    if (entities.Carries(id, type))
                    {
                        throw new McpException($"{entities.LabelOf(id)} has a {name} already: set_field sets its fields");
                    }

                    SceneComponent? values = fields is { } written ? Said(() => ComponentValues.Read(name, written, _editor.Project.Database)) : null;
                    return (Said(() => ComponentValues.Adding(world, id, type, name, values, Following(entities))), (id, name));
                },
                (world, added) => Valued(world, added.Entity, added.Component),
                values: false,
                token),
            cancellationToken);

    /// <summary>The <c>remove_component</c> tool.</summary>
    [McpServerTool(Name = "remove_component", Title = "Remove a component", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Removes a component from an entity, as the Inspector's Remove Component does, with what was added only for it: one step of the editor's undo. Refused while another component needs it. While the game plays, Stop undoes it.")]
    public Task<string> RemoveComponent(
        [Description("The entity, by its id from the hierarchy.")] ulong entity,
        [Description("The component, by its name as inspect writes it.")] string component,
        CancellationToken cancellationToken = default) =>
        Call(
            nameof(RemoveComponent),
            token => Edit<ulong>(
                world =>
                {
                    Entities entities = Listed(world);
                    ulong id = Found(entities, entity);
                    string given = component?.Trim() ?? string.Empty;
                    string name = given.Length > 0 && world.ComponentByName(given) is { } known ? world.NameOf(known) : given;
                    return (Said<Change>(() => _editor.Inspector.Removing(world, id, name)), id);
                },
                (world, id) => Listed(world) is { } entities && entities.Has(id) ? Row(entities, id) : throw Gone(id),
                values: false,
                token),
            cancellationToken);

    /// <summary>The <c>create_entity</c> tool.</summary>
    [McpServerTool(Name = "create_entity", Title = "Create an entity", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Makes an entity as the Entity menu does, or an instance of a prefab or a model: one step of the editor's undo. A kind is Empty, or a path of the Entity menu: '3D Object/Cube', '2D Object/Square', 'Light/Point Light', 'Audio/Audio Source', 'Effects/Particle Emitter', 'UI/UI Document', 'Camera/Camera', or the game's own items; a name alone where one item has it. An unknown kind is answered with every kind. Made at the top of the open scene, or under a parent; in a prefab open on its own, under its top entity. Answers with its id. While the game plays, Stop undoes it.")]
    public Task<string> CreateEntity(
        [Description("What to make, as the Entity menu names it; Empty where neither this nor prefab is given.")] string? kind = null,
        [Description("A prefab or a model to make an instance of, by its path: assets/prefabs/lamp.prefab.")] string? prefab = null,
        [Description("Its name; the kind's or the file's, numbered beside a sibling of that name, where none is given.")] string? name = null,
        [Description("The entity to make it under, by its id from the hierarchy.")] ulong? parent = null,
        [Description("Where to put it, [x, y, z]: in the world at the top, from its parent under one; at the origin, or at its parent, where none is given.")] double[]? position = null,
        CancellationToken cancellationToken = default) =>
        Call(
            nameof(CreateEntity),
            token => Edit<CreateChange>(
                world => Creating(world, kind, prefab, name, parent, position),
                (world, created) => created.Made.Entity is not 0 and ulong made && Listed(world) is { } entities && entities.Has(made)
                    ? Row(entities, made)
                    : throw new McpException($"{created.Called} was not made: the editor's log says why"),
                values: false,
                token),
            cancellationToken);

    /// <summary>The <c>delete_entities</c> tool.</summary>
    [McpServerTool(Name = "delete_entities", Title = "Delete entities", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Deletes entities with everything under them, as the Hierarchy's Delete does: one step of the editor's undo, which puts them back. Nothing is deleted where one of them cannot be: what a prefab put in an instance of it, or the game's UI. While the game plays, Stop undoes it.")]
    public Task<string> DeleteEntities(
        [Description("The entities, by their ids from the hierarchy.")] ulong[] entities,
        CancellationToken cancellationToken = default) =>
        Call(
            nameof(DeleteEntities),
            token => Edit<List<string>>(
                world =>
                {
                    if (entities is not { Length: > 0 })
                    {
                        throw new McpException("give the ids of the entities to delete");
                    }

                    Entities listed = Listed(world);
                    List<ulong> ids = [];
                    foreach (ulong asked in entities)
                    {
                        ulong id = Found(listed, asked);
                        if (Kept(world, listed, id, "its document takes away", "entities") is { } why)
                        {
                            throw new McpException(why);
                        }

                        if (!ids.Contains(id))
                        {
                            ids.Add(id);
                        }
                    }

                    // What is under another deleted goes with it.
                    ids = [.. ids.Where(id => !ids.Any(other => listed.Under(id, other)))];
                    List<string> paths = [.. ids.Select(listed.PathOf)];
                    return (_editor.Hierarchy.Edits.Deleting([.. ids.Select(id => (id, listed.LabelOf(id)))]), paths);
                },
                (_, paths) => new JsonObject { ["deleted"] = new JsonArray([.. paths.Select(path => (JsonNode?)path)]) },
                values: false,
                token),
            cancellationToken);

    /// <summary>The <c>rename_entity</c> tool.</summary>
    [McpServerTool(Name = "rename_entity", Title = "Rename an entity", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Renames an entity, as the Hierarchy does: one step of the editor's undo. An empty name takes its name away. While the game plays, Stop undoes it.")]
    public Task<string> RenameEntity(
        [Description("The entity, by its id from the hierarchy.")] ulong entity,
        [Description("Its new name.")] string name,
        CancellationToken cancellationToken = default) =>
        Call(
            nameof(RenameEntity),
            token => Edit<ulong>(
                world =>
                {
                    Entities entities = Listed(world);
                    ulong id = Found(entities, entity);
                    string? was = entities.NameOf(id) is { Length: > 0 } had ? had : null;
                    string? now = name?.Trim() is { Length: > 0 } typed ? typed : null;
                    return (now == was ? null : new NameChange(id, was, now), id);
                },
                (world, id) => Listed(world) is { } entities && entities.Has(id) ? Row(entities, id) : throw Gone(id),
                values: false,
                token),
            cancellationToken);

    /// <summary>The <c>move_entity</c> tool.</summary>
    [McpServerTool(Name = "move_entity", Title = "Move an entity", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Moves an entity in the hierarchy, under another or to the top, and before a sibling or last, keeping where it is in the world, as a drag in the Hierarchy does: one step of the editor's undo. It stays in its scene. While the game plays, Stop undoes it.")]
    public Task<string> MoveEntity(
        [Description("The entity, by its id from the hierarchy.")] ulong entity,
        [Description("The entity to put it under, by its id; none for the top.")] ulong? parent = null,
        [Description("The sibling to put it before, by its id; none for last.")] ulong? before = null,
        CancellationToken cancellationToken = default) =>
        Call(
            nameof(MoveEntity),
            token => Edit<ulong>(
                world => Moving(world, entity, parent, before),
                (world, id) => Listed(world) is { } entities && entities.Has(id) ? Row(entities, id) : throw Gone(id),
                values: false,
                token),
            cancellationToken);

    /// <summary>The <c>select</c> tool.</summary>
    [McpServerTool(Name = "select", Title = "Select an entity", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Selects an entity in the editor, as a click on its row does, so the developer sees it in the Hierarchy, the Inspector and the Scene view. Changes nothing of the game's.")]
    public Task<string> Select(
        [Description("The entity, by its id from the hierarchy.")] ulong entity,
        CancellationToken cancellationToken = default) =>
        Call(
            nameof(Select),
            token => _engine.Ask(
                world =>
                {
                    Entities entities = Listed(world);
                    ulong id = Found(entities, entity);
                    _editor.Select(id);
                    return Row(entities, id).ToJsonString(Written);
                },
                token),
            cancellationToken);

    /// <summary>The <c>save_scene</c> tool.</summary>
    [McpServerTool(Name = "save_scene", Title = "Save the scene", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Saves what the editor has open to its file, as File > Save does: the open scene, or the prefab or UI document open on its own. Given a path, saves the open scene as a new scene file there, which is then the one open. Refused while the game plays.")]
    public Task<string> SaveScene(
        [Description("A new scene file to save the open scene as: assets/scenes/level.scene. None for its own file.")] string? path = null,
        CancellationToken cancellationToken = default) =>
        Call(nameof(SaveScene), token => AskSceneFiles(() => path is null ? null : ScenePath(path, existing: false), (files, file) => files.Save(file), token), cancellationToken);

    /// <summary>The <c>open_scene</c> tool.</summary>
    [McpServerTool(Name = "open_scene", Title = "Open a scene", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Opens a scene file in place of the open scene, as File > Open Scene does. Refused while the open scene has changes not saved: save_scene saves them, or the developer chooses to drop them. Refused while the game plays.")]
    public Task<string> OpenScene(
        [Description("The scene file: assets/scenes/level.scene.")] string path,
        CancellationToken cancellationToken = default) =>
        Call(nameof(OpenScene), token => AskSceneFiles(() => ScenePath(path, existing: true), (files, file) => files.Open(file!), token), cancellationToken);

    /// <summary>
    /// Makes a change on the engine's thread, has the editor do it for the agent, and once it is done reads the
    /// answer there: <paramref name="make"/> gives the change, null for none needed, and what <paramref name="read"/>
    /// is given.
    /// </summary>
    private async Task<string> Edit<T>(Func<World, (Change? Change, T Made)> make, Func<World, T, JsonObject> read, bool values, CancellationToken cancellationToken)
    {
        T made = await _engine.Ask(
            world =>
            {
                Unasked();
                (Change? change, T result) = make(world);
                return change is not null && _editor.DoForAgent(change, values) is { } why ? throw new McpException(why) : result;
            },
            cancellationToken).ConfigureAwait(false);

        // Asked after it is done: the work the editor posted to do it runs before anything posted after.
        return await _engine.Ask(
            world =>
            {
                JsonObject answer = read(world, made);
                if (_editor.Play.State is PlayState.Playing or PlayState.Paused)
                {
                    answer["note"] = "the game is playing: Stop undoes this, as it undoes every change made while it plays";
                }

                return answer.ToJsonString(Written);
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Refuses while the editor asks the developer something, which every click waits on, saying what.</summary>
    private void Unasked()
    {
        if (_editor.Asking is { } question)
        {
            throw new McpException($"the editor waits for the developer to answer it, and does nothing else until they do: {question}");
        }
    }

    /// <summary>What <paramref name="work"/> gives; what it refused, said to the agent as it said it.</summary>
    private static T Said<T>(Func<T> work)
    {
        try
        {
            return work();
        }
        catch (InvalidOperationException refused)
        {
            throw new McpException(refused.Message, refused);
        }
    }

    /// <summary>The entity <paramref name="asked"/> is now, which the hierarchy lists; refused as gone where it does not.</summary>
    private ulong Found(Entities entities, ulong asked)
    {
        ulong id = _editor.Now(asked);
        return entities.Has(id) ? id : throw Gone(asked);
    }

    /// <summary>For a field naming an entity: the entity an id given is now, where the hierarchy lists it.</summary>
    private Func<ulong, ulong?> Following(Entities entities) => asked =>
    {
        ulong id = _editor.Now(asked);
        return entities.Has(id) ? id : null;
    };

    /// <summary>
    /// The refusal of a component name there is none of, naming the components meant where it is the end of their
    /// full names: a package's and the game's are named with their namespace, <c>Abyss.Physics3D.Rigidbody3D</c>.
    /// </summary>
    private static McpException NoComponent(World world, string given, string otherwise)
    {
        string[] meant = given.Length == 0 ? [] : [.. world.AddableComponents()
            .Select(each => each.Name)
            .Where(name => name.EndsWith($".{given}", StringComparison.OrdinalIgnoreCase) || string.Equals(name, given, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];
        return new McpException(meant.Length > 0
            ? $"there is no component called {given}: did you mean {string.Join(" or ", meant)}?"
            : $"there is no component called {given}: {otherwise}");
    }

    /// <summary>The component <paramref name="component"/> names, where an agent sets its fields: not one of an entity's own parts, nor what the engine works out.</summary>
    private static ComponentId Settable(World world, string? component)
    {
        string given = component?.Trim() ?? string.Empty;
        if (given.Length == 0 || world.ComponentByName(given) is not { } type)
        {
            throw NoComponent(world, given, "inspect writes the entity's");
        }

        string name = world.NameOf(type);
        if (InspectorViewModel.IsEntityPart(name))
        {
            throw new McpException($"{name} is the entity's own, which rename_entity and move_entity change");
        }

        return (world.TraitsOf(type) & ComponentTraits.Computed) != 0
            ? throw new McpException($"{name} is worked out by the engine from the entity's other components")
            : type;
    }

    /// <summary>The entity's row, and the values of its component <paramref name="component"/> as a scene file writes them.</summary>
    private JsonObject Valued(World world, ulong id, string component)
    {
        JsonObject inspected = Entity(world, id);
        JsonNode? entity = inspected["entity"];
        JsonNode? values = component == "Transform" ? entity?["transform"] : entity?["components"]?[component];
        inspected.Remove("entity");
        inspected.Remove("assets");
        inspected[component] = values?.DeepClone();
        return inspected;
    }

    /// <summary>
    /// Why <paramref name="id"/> is not the agent's to delete or arrange, as the Hierarchy says of a row (see
    /// <see cref="HierarchyEdits.WhyNotDeleted(EntityViewModel)"/>): the game's interface, which
    /// <paramref name="interfaceDoes"/>, and what a prefab put in an instance of it, which keeps its prefab's
    /// <paramref name="prefabKeeps"/>. Null where it is.
    /// </summary>
    private static string? Kept(World world, Entities entities, ulong id, string interfaceDoes, string prefabKeeps)
    {
        if (entities.IsUi(id))
        {
            return $"{entities.LabelOf(id)} is part of the game's interface, which {interfaceDoes}";
        }

        if (world.ComponentByName("PrefabPart") is not { } part || !entities.Carries(id, part)
            || world.ComponentByName("PrefabInstance") is not { } instance)
        {
            return null;
        }

        ulong root = entities.Above(id, instance);
        return root == 0 ? null : $"{entities.LabelOf(id)} is in an instance of a prefab, {entities.LabelOf(root)}, which keeps its prefab's {prefabKeeps}";
    }

    /// <summary>The creation <c>create_entity</c> asks for, and the entity it makes, once it is done.</summary>
    private (Change? Change, CreateChange Made) Creating(World world, string? kind, string? prefab, string? name, ulong? parent, double[]? position)
    {
        if (kind is { Length: > 0 } && prefab is { Length: > 0 })
        {
            throw new McpException("give a kind or a prefab, not both");
        }

        Vector3? at = position switch
        {
            null => null,
            [double x, double y, double z] when double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(z) => new Vector3((float)x, (float)y, (float)z),
            _ => throw new McpException("a position is three numbers, [x, y, z]"),
        };

        Entities entities = Listed(world);
        ulong under = 0;
        if (parent is { } asked)
        {
            under = Found(entities, asked);
            if (entities.IsUi(under))
            {
                throw new McpException($"{entities.LabelOf(under)} is part of the game's interface, which its document makes");
            }
        }
        else if (_editor.Stage is { Kind: StageKind.Prefab })
        {
            // A prefab is one entity and what is under it.
            under = entities.Roots().FirstOrDefault();
        }

        NewEntity what;
        if (prefab is { Length: > 0 })
        {
            string file = UnderAssets(prefab);
            if (!file.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) && !ModelImporter.IsModel(file))
            {
                throw new McpException($"{prefab} is neither a prefab nor a model");
            }

            if (!File.Exists(Path.Combine(_editor.Project.Root, file)))
            {
                throw new McpException($"there is no file at {prefab}");
            }

            if (_editor.Prefabs.WhyNotInstanced(file) is { } why)
            {
                throw new McpException(why);
            }

            what = NewEntity.Instance(file, _editor.Project.Database.IdOf(file), at ?? Vector3.Zero);
            at = null;
        }
        else
        {
            what = KindOf(kind is { Length: > 0 } ? kind : "Empty");
        }

        string called = name?.Trim() is { Length: > 0 } given ? given : Unique(entities, under, what.Name);
        var placement = new Placement(under, 0);
        if (!what.Directed)
        {
            var made = new CreateChange(what, called, placement, new MadeEntity(), at);
            return (made, made);
        }

        // A camera shot, read by the game's Look action and shown by the scene's 3D cameras, as the menu makes one:
        // each camera with no director is given one with it.
        var shot = new CreateChange(what.Looking(_editor.Hierarchy.Edits.LookAction()), called, placement, new MadeEntity(), at);
        List<Change> changes = [shot];
        if (world.ComponentByName("Camera3d") is { } camera)
        {
            ComponentId? director = world.ComponentByName(NewEntity.CameraDirector);
            changes.AddRange(entities.All()
                .Where(id => !entities.IsUi(id) && entities.Carries(id, camera) && (director is not { } directed || !entities.Carries(id, directed)))
                .Order()
                .Select(id => new AddComponentChange(id, NewEntity.CameraDirector, new AddedComponents())));
        }

        return (changes.Count == 1 ? shot : new ManyChange(changes, shot.Name), shot);
    }

    /// <summary>What the Entity menu makes of <paramref name="kind"/>: by its path in the menu, or by its name where one item has it.</summary>
    private NewEntity KindOf(string kind)
    {
        List<(string Path, NewEntity What)> kinds = [.. Kinds()];
        string given = kind.Trim().Trim('/');
        if (kinds.FirstOrDefault(each => string.Equals(each.Path, given, StringComparison.OrdinalIgnoreCase)) is { What: { } exact })
        {
            return exact;
        }

        List<(string Path, NewEntity What)> named = [.. kinds.Where(each => string.Equals(each.Path[(each.Path.LastIndexOf('/') + 1)..], given, StringComparison.OrdinalIgnoreCase))];
        return named.Count switch
        {
            1 => named[0].What,
            0 => throw new McpException($"there is no kind called {kind}: the kinds are {string.Join(", ", kinds.Select(each => each.Path))}"),
            _ => throw new McpException($"{kind} is {string.Join(" and ", named.Select(each => each.Path))}: give its path"),
        };
    }

    /// <summary>What the Entity menu makes, each by its path in the menu: Create Empty, the editor's menus, then the plugins' items.</summary>
    private IEnumerable<(string Path, NewEntity What)> Kinds()
    {
        yield return ("Empty", NewEntity.Empty);
        foreach ((string menu, IReadOnlyList<NewEntity> items) in NewEntity.Menus)
        {
            foreach (NewEntity item in items)
            {
                yield return ($"{menu}/{item.Name}", item);
            }
        }

        foreach (PluginMenuGroup group in _editor.PluginMenus.Of(EditorMenuPlace.Entity))
        {
            foreach (EditorMenuItem item in group.Items)
            {
                yield return (group.Package is { } package ? $"{package}/{item.Path}" : item.Path, NewEntity.Filled(item.Name, item.Run));
            }
        }
    }

    /// <summary><paramref name="name"/>, or it with the first number after it that nothing under <paramref name="parent"/> is called, as the Hierarchy names what it makes.</summary>
    private static string Unique(Entities entities, ulong parent, string name)
    {
        HashSet<string> taken = [.. entities.ChildrenOf(parent).Select(entities.LabelOf)];
        if (!taken.Contains(name))
        {
            return name;
        }

        for (int number = 1; ; number++)
        {
            string numbered = string.Create(CultureInfo.InvariantCulture, $"{name} ({number})");
            if (!taken.Contains(numbered))
            {
                return numbered;
            }
        }
    }

    /// <summary>The move <c>move_entity</c> asks for, as the Hierarchy's drag is refused or done; none where it is there already.</summary>
    private (Change? Change, ulong Entity) Moving(World world, ulong entity, ulong? parent, ulong? before)
    {
        Entities entities = Listed(world);
        ulong id = Found(entities, entity);
        if (Kept(world, entities, id, "its document arranges", "arrangement") is { } kept)
        {
            throw new McpException(kept);
        }

        string label = entities.LabelOf(id);
        ulong under = 0;
        if (parent is { } asked && asked != 0)
        {
            under = Found(entities, asked);
            if (under == id || entities.Under(under, id))
            {
                throw new McpException($"{label} cannot go under itself, or under anything under it");
            }

            if (entities.IsUi(under))
            {
                throw new McpException($"{entities.LabelOf(under)} is part of the game's interface, which its document arranges");
            }

            // The engine would see to it that a child is in its parent's scene, leaving an undo that put it back in a
            // scene it was not in.
            if (entities.SceneIdOf(under) != entities.SceneIdOf(id))
            {
                throw new McpException($"{label} is in {entities.SceneOf(id)} and {entities.LabelOf(under)} in {entities.SceneOf(under)}: an entity stays in its scene");
            }
        }
        else if (_editor.Stage is { Kind: StageKind.Prefab } && entities.ParentOf(id) != 0)
        {
            throw new McpException("a prefab is one entity and what is under it, so what is in it goes under its top one");
        }

        ulong next = 0;
        if (before is { } sibling && sibling != 0)
        {
            next = Found(entities, sibling);
            if (next == id || entities.ParentOf(next) != under || (under == 0 && entities.SceneIdOf(next) != entities.SceneIdOf(id)))
            {
                throw new McpException($"{entities.LabelOf(next)} is not beside where {label} would go: give a sibling under the same parent, in its scene");
            }
        }

        // Where it is already: under that parent, and before that sibling, or last.
        List<ulong> siblings = [.. entities.ChildrenOf(under).Where(each => under != 0 || entities.SceneIdOf(each) == entities.SceneIdOf(id))];
        int at = siblings.IndexOf(id);
        if (at >= 0 && (at + 1 < siblings.Count ? siblings[at + 1] : 0) == next)
        {
            return (null, id);
        }

        return (new MoveChange(id, new Placement(under, next), new MovedFrom()), id);
    }

    /// <summary>
    /// Saves or opens the scene file <paramref name="path"/> gives through <paramref name="ask"/>, which the editor
    /// answers as its File menu would, once it is written or open: told to the agent as it is told in the status
    /// line, or why not.
    /// </summary>
    private async Task<string> AskSceneFiles(Func<string?> path, Func<SceneFiles, string?, Task<string>> ask, CancellationToken cancellationToken)
    {
        Task<string> answer = await _engine.Ask(
            _ =>
            {
                Unasked();
                return ask(_editor.SceneFiles, path());
            },
            cancellationToken).ConfigureAwait(false);

        try
        {
            string said = await answer.WaitAsync(cancellationToken).ConfigureAwait(false);
            return new JsonObject { ["done"] = said }.ToJsonString(Written);
        }
        catch (InvalidOperationException refused)
        {
            throw new McpException(refused.Message, refused);
        }
    }

    /// <summary>The scene file <paramref name="path"/> names, whole: one that is there, for <paramref name="existing"/>.</summary>
    private string ScenePath(string path, bool existing)
    {
        string file = UnderAssets(path);
        if (!file.EndsWith(".scene", StringComparison.OrdinalIgnoreCase))
        {
            throw new McpException($"{path} is not a scene file, whose name ends in .scene");
        }

        string whole = Path.GetFullPath(Path.Combine(_editor.Project.Root, file));
        return existing && !File.Exists(whole) ? throw new McpException($"there is no scene at {path}") : whole;
    }

    /// <summary>
    /// A file's path under the game's assets folder, with forward slashes, from a path given from the game's folder,
    /// <c>assets/prefabs/lamp.prefab</c>, as the tools write them, or from the assets folder, as scene files write them.
    /// </summary>
    private string UnderAssets(string path)
    {
        string root = _editor.Project.Root;
        string given = path?.Trim().Replace('\\', '/') ?? string.Empty;
        if (root.Length == 0 || _editor.Project.Home.Length == 0)
        {
            throw new McpException("the editor has no game open");
        }

        if (given.Length == 0)
        {
            throw new McpException("give the file's path, such as assets/scenes/level.scene");
        }

        string from = given.StartsWith("assets/", StringComparison.OrdinalIgnoreCase) ? _editor.Project.Home : root;
        string relative = Path.GetRelativePath(root, Path.GetFullPath(Path.IsPathRooted(given) ? given : Path.Combine(from, given)));
        return relative == "." || relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative)
            ? throw new McpException($"{path} is not in the game's assets folder")
            : relative.Replace('\\', '/');
    }
}
