using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core.Scenes;

namespace Abyss.Core;

/// <summary>
/// A UI document's file: <c>.ui</c>, in the format scenes and prefabs are written in, its elements
/// the entities in it and their components Bevy's own UI's - <c>Node</c>, <c>Text</c>,
/// <c>Button</c> - and, beside them, the name of the class the build makes of it.
/// </summary>
/// <remarks>
/// A document is shown by a UI Document component; see <see cref="GameUi"/>. Its class's name is
/// kept in the file rather than worked out from the file's name, so code written against it keeps
/// working as the file is renamed; a file renamed while its class is still the one its old name gave
/// takes its new name's (<see cref="ClassOnRename"/>).
/// </remarks>
public static class UiDocumentFiles
{
    /// <summary>The extension a UI document has.</summary>
    public const string Extension = ".ui";

    /// <summary>Whether a path names a UI document, by its extension.</summary>
    public static bool Is(string path) => path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The class a document at <paramref name="path"/> is named for: its file's name made an
    /// identifier word by word, starting in capitals and ending in View - <c>main menu.ui</c> is
    /// <c>MainMenuView</c>.
    /// </summary>
    public static string ClassFor(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return UiCodeNames.ClassFor(Path.GetFileNameWithoutExtension(path));
    }

    /// <summary>
    /// <paramref name="name"/> as a document's class must be: as it is where it ends in View, else
    /// with View after it - <c>Settings</c> is <c>SettingsView</c>.
    /// </summary>
    public static string Viewed(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return UiCodeNames.Viewed(name);
    }

    /// <summary>
    /// The class a document renamed from <paramref name="from"/> to <paramref name="to"/> is named
    /// for: its new name's, where it still has the one its old name gave it, and otherwise its own,
    /// which somebody chose.
    /// </summary>
    /// <param name="from">Its path before.</param>
    /// <param name="to">Its path after.</param>
    /// <param name="current">The class it names now.</param>
    public static string ClassOnRename(string from, string to, string? current) =>
        current is null || current == ClassFor(from) ? ClassFor(to) : current;

    /// <summary>
    /// What a new document at <paramref name="path"/> says: a screen-filling column, its title and a
    /// Play button in the middle of it, its class named for the file, and its look its own.
    /// </summary>
    public static string New(string path) => New(path, null);

    /// <summary>
    /// What a new document at <paramref name="path"/> says, styled by the sheet at
    /// <paramref name="sheet"/>: its elements and their layout the same as <see cref="New(string)"/>'s,
    /// each given a class - <c>screen</c>, <c>title</c>, <c>button</c>, <c>button-label</c> - and
    /// their look in the sheet <see cref="StyleSheetFiles.Starter"/> writes, which the document names.
    /// </summary>
    /// <param name="path">Where the document is under the asset root.</param>
    /// <param name="sheet">Where its sheet is under the asset root; null for a document whose look is its own.</param>
    public static string New(string path, string? sheet)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (sheet is not null)
        {
            return Styled(path, sheet);
        }

        ulong root = Fresh();
        ulong title = Fresh();
        ulong play = Fresh();
        ulong label = Fresh();
        string Id(ulong id) => id.ToString(CultureInfo.InvariantCulture);
        string Json(string value) => "\"" + System.Text.Json.JsonEncodedText.Encode(value, System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping) + "\"";
        string text = $$"""
            {
              "abyssScene": 1,
              "ui": { "class": {{Json(ClassFor(path))}} },
              "assets": [],
              "entities": [
                {
                  "id": {{Id(root)}},
                  "name": "Screen",
                  "components": {
                    "Node": {
                      "width": { "Percent": 100.0 },
                      "height": { "Percent": 100.0 },
                      "flex_direction": "Column",
                      "justify_content": "Center",
                      "align_items": "Center",
                      "row_gap": { "Px": 24.0 }
                    }
                  }
                },
                {
                  "id": {{Id(title)}},
                  "name": "Title",
                  "parent": 0,
                  "components": {
                    "Text": "My Game",
                    "TextFont": { "font_size": { "Px": 64.0 } }
                  }
                },
                {
                  "id": {{Id(play)}},
                  "name": "Play",
                  "parent": 0,
                  "components": {
                    "BackgroundColor": { "0": { "Srgba": { "red": 0.949, "green": 0.757, "blue": 0.306, "alpha": 1.0 } } },
                    "Button": {},
                    "Node": {
                      "padding.left": { "Px": 40.0 },
                      "padding.right": { "Px": 40.0 },
                      "padding.top": { "Px": 14.0 },
                      "padding.bottom": { "Px": 14.0 },
                      "border_radius.top_left.x": { "Px": 10.0 },
                      "border_radius.top_left.y": "Auto",
                      "border_radius.top_right.x": { "Px": 10.0 },
                      "border_radius.top_right.y": "Auto",
                      "border_radius.bottom_left.x": { "Px": 10.0 },
                      "border_radius.bottom_left.y": "Auto",
                      "border_radius.bottom_right.x": { "Px": 10.0 },
                      "border_radius.bottom_right.y": "Auto"
                    }
                  }
                },
                {
                  "id": {{Id(label)}},
                  "name": "Label",
                  "parent": 2,
                  "components": {
                    "Text": "Play",
                    "TextColor": { "0": { "Srgba": { "red": 0.106, "green": 0.122, "blue": 0.169, "alpha": 1.0 } } },
                    "TextFont": { "font_size": { "Px": 32.0 } }
                  }
                }
              ]
            }

            """;
        return text.Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    /// <summary>The document <see cref="New(string, string?)"/> makes with a sheet.</summary>
    private static string Styled(string path, string sheet)
    {
        ulong root = Fresh();
        ulong title = Fresh();
        ulong play = Fresh();
        ulong label = Fresh();
        string Id(ulong id) => id.ToString(CultureInfo.InvariantCulture);
        string Json(string value) => "\"" + System.Text.Json.JsonEncodedText.Encode(value, System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping) + "\"";
        string text = $$"""
            {
              "abyssScene": 1,
              "ui": { "class": {{Json(ClassFor(path))}} },
              "assets": [],
              "entities": [
                {
                  "id": {{Id(root)}},
                  "name": "Screen",
                  "components": {
                    "Node": {
                      "width": { "Percent": 100.0 },
                      "height": { "Percent": 100.0 },
                      "flex_direction": "Column",
                      "justify_content": "Center",
                      "align_items": "Center",
                      "row_gap": { "Px": 24.0 }
                    },
                    "UiClasses": "screen",
                    "UiStyleSheets": { "sheets": [ { "css": {{Json(sheet)}} } ] }
                  }
                },
                {
                  "id": {{Id(title)}},
                  "name": "Title",
                  "parent": 0,
                  "components": {
                    "Text": "My Game",
                    "UiClasses": "title"
                  }
                },
                {
                  "id": {{Id(play)}},
                  "name": "Play",
                  "parent": 0,
                  "components": {
                    "Button": {},
                    "Node": {
                      "padding.left": { "Px": 40.0 },
                      "padding.right": { "Px": 40.0 },
                      "padding.top": { "Px": 14.0 },
                      "padding.bottom": { "Px": 14.0 }
                    },
                    "UiClasses": "button"
                  }
                },
                {
                  "id": {{Id(label)}},
                  "name": "Label",
                  "parent": 2,
                  "components": {
                    "Text": "Play",
                    "UiClasses": "button-label"
                  }
                }
              ]
            }

            """;
        return text.Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    /// <summary>The class <paramref name="text"/>, a document, names; null where it names none, or is no document.</summary>
    public static string? ClassIn(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        try
        {
            return JsonNode.Parse(text) is JsonObject { } document
                && document["ui"] is JsonObject ui
                && ui["class"] is JsonValue named
                && named.TryGetValue(out string? name)
                ? name
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// <paramref name="text"/>, a document, with its class named <paramref name="name"/>: null where
    /// it is named so already, or is no document.
    /// </summary>
    public static string? WithClass(string text, string name)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (ClassIn(text) == name)
        {
            return null;
        }

        JsonObject document;
        try
        {
            if (JsonNode.Parse(text) is not JsonObject read)
            {
                return null;
            }

            document = read;
        }
        catch (JsonException)
        {
            return null;
        }

        if (document["ui"] is not JsonObject ui)
        {
            ui = [];
            document["ui"] = ui;
        }

        ui["class"] = name;
        return Text(document);
    }

    /// <summary>
    /// The stylesheets <paramref name="text"/>, a document, is styled by, in order, as its top element
    /// names them: each by its path under the asset root and its identity, where it was known. None
    /// for a document that names none, or is no document.
    /// </summary>
    public static IReadOnlyList<UiSheetReference> SheetsIn(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (Parsed(text) is not { } document || Top(document) is not { } top
            || top["components"]?["UiStyleSheets"]?["sheets"] is not JsonArray sheets)
        {
            return [];
        }

        List<UiSheetReference> listed = [];
        foreach (JsonNode? sheet in sheets)
        {
            if (sheet?["css"] is JsonValue css && css.TryGetValue(out string? path) && path.Length > 0)
            {
                string? guid = sheet["guid"] is JsonValue id && id.TryGetValue(out string? written) ? written : null;
                listed.Add(new UiSheetReference(path, AssetGuid.Parse(guid)));
            }
        }

        return listed;
    }

    /// <summary>
    /// <paramref name="text"/>, a document, styled by <paramref name="sheets"/> in that order, as its
    /// top element names them; by none, the list is <c>null</c>. Null where it is so already, or is no
    /// document.
    /// </summary>
    public static string? WithSheets(string text, IReadOnlyList<UiSheetReference> sheets)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(sheets);
        if (SheetsIn(text).SequenceEqual(sheets) || Parsed(text) is not { } document || Top(document) is not { } top)
        {
            return null;
        }

        if (top["components"] is not JsonObject components)
        {
            components = [];
            top["components"] = components;
        }

        JsonNode? listed = null;
        if (sheets.Count > 0)
        {
            var array = new JsonArray();
            foreach (UiSheetReference sheet in sheets)
            {
                var named = new JsonObject { ["css"] = sheet.Path };
                if (sheet.Id.Known)
                {
                    named["guid"] = sheet.Id.ToString();
                }

                array.Add((JsonNode)named);
            }

            listed = array;
        }

        components["UiStyleSheets"] = new JsonObject { ["sheets"] = listed };
        return Text(document);
    }

    /// <summary>
    /// Each element of <paramref name="text"/>, a document, in its order: its name, how deep it is
    /// under the top, and its classes, apart by spaces. None for no document.
    /// </summary>
    public static IReadOnlyList<UiElementClasses> ElementsIn(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (Parsed(text)?["entities"] is not JsonArray entities)
        {
            return [];
        }

        List<UiElementClasses> elements = [];
        List<int> depths = [];
        foreach (JsonNode? entity in entities)
        {
            int depth = entity?["parent"] is JsonValue parent && parent.TryGetValue(out int under) && under >= 0 && under < depths.Count
                ? depths[under] + 1
                : 0;
            depths.Add(depth);
            string name = entity?["name"] is JsonValue named && named.TryGetValue(out string? written) ? written : string.Empty;
            string classes = entity?["components"]?["UiClasses"] is JsonValue held && held.TryGetValue(out string? said) ? said : string.Empty;
            elements.Add(new UiElementClasses(name, depth, classes));
        }

        return elements;
    }

    /// <summary>
    /// <paramref name="text"/>, a document, its element at <paramref name="index"/> given the classes
    /// <paramref name="classes"/>, apart by spaces; none, it holds no classes at all. Null where it
    /// has them already, or is no such element.
    /// </summary>
    public static string? WithClasses(string text, int index, string classes)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(classes);
        string tidy = string.Join(' ', classes.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (Parsed(text) is not { } document || document["entities"] is not JsonArray entities
            || index < 0 || index >= entities.Count || entities[index] is not JsonObject entity)
        {
            return null;
        }

        string held = entity["components"]?["UiClasses"] is JsonValue value && value.TryGetValue(out string? said) ? said : string.Empty;
        if (held == tidy)
        {
            return null;
        }

        if (entity["components"] is not JsonObject components)
        {
            components = [];
            entity["components"] = components;
        }

        if (tidy.Length == 0)
        {
            components.Remove("UiClasses");
        }
        else
        {
            // Its one field written as its value, as SceneJson writes a component of one unnamed field.
            components["UiClasses"] = tidy;
        }

        return Text(document);
    }

    /// <summary>
    /// The elements of <paramref name="text"/>, a document, that can have focus - its buttons,
    /// toggles, sliders and text fields - in its order: each with its id, whether it is ticked to have
    /// focus first and, for each direction, the id of the element that direction goes to from it, 0
    /// where the guess from where elements are drawn decides.
    /// </summary>
    public static IReadOnlyList<UiElementNavigation> NavigationIn(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (Parsed(text)?["entities"] is not JsonArray entities)
        {
            return [];
        }

        List<UiElementNavigation> found = [];
        List<int> depths = [];
        for (int at = 0; at < entities.Count; at++)
        {
            JsonNode? entity = entities[at];
            int depth = entity?["parent"] is JsonValue parent && parent.TryGetValue(out int under) && under >= 0 && under < depths.Count
                ? depths[under] + 1
                : 0;
            depths.Add(depth);
            if (entity?["components"] is not JsonObject components
                || UiCodeNames.KindOf(components.Select(component => component.Key)) == UiElementKind.None)
            {
                continue;
            }

            string name = entity["name"] is JsonValue named && named.TryGetValue(out string? written) ? written : string.Empty;
            ulong id = entity["id"] is JsonValue held && held.TryGetValue(out ulong own) ? own : 0;
            ulong Toward(UiDirection direction) => Named(components["UiNavigation"]?[FieldOf(direction)]);
            found.Add(new UiElementNavigation(
                at,
                id,
                name,
                depth,
                components.ContainsKey("UiFocusFirst"),
                Toward(UiDirection.Up),
                Toward(UiDirection.Down),
                Toward(UiDirection.Left),
                Toward(UiDirection.Right)));
        }

        return found;
    }

    /// <summary>
    /// <paramref name="text"/>, a document, its element at <paramref name="index"/> ticked to have
    /// focus first, every other let go of, as a document has one first element; or, where
    /// <paramref name="first"/> is false, not ticked. Null where nothing changes, or is no such
    /// element.
    /// </summary>
    public static string? WithFocusFirst(string text, int index, bool first)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (Parsed(text) is not { } document || document["entities"] is not JsonArray entities
            || index < 0 || index >= entities.Count || entities[index] is not JsonObject)
        {
            return null;
        }

        bool changed = false;
        for (int at = 0; at < entities.Count; at++)
        {
            if (entities[at] is not JsonObject entity)
            {
                continue;
            }

            bool ticked = at == index && first;
            JsonObject? components = entity["components"] as JsonObject;
            bool held = components?.ContainsKey("UiFocusFirst") == true;
            if (ticked == held)
            {
                continue;
            }

            if (components is null)
            {
                components = [];
                entity["components"] = components;
            }

            if (ticked)
            {
                components["UiFocusFirst"] = new JsonObject();
            }
            else
            {
                components.Remove("UiFocusFirst");
            }

            changed = true;
        }

        return changed ? Text(document) : null;
    }

    /// <summary>
    /// <paramref name="text"/>, a document, <paramref name="direction"/> from its element at
    /// <paramref name="index"/> going to the element of id <paramref name="to"/>, as the document names an
    /// entity, <c>{"entity": 4128}</c>; 0, to where the guess from where elements are drawn takes it. Null
    /// where it goes there already, or is no such element.
    /// </summary>
    public static string? WithDirection(string text, int index, UiDirection direction, ulong to)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (Parsed(text) is not { } document || document["entities"] is not JsonArray entities
            || index < 0 || index >= entities.Count || entities[index] is not JsonObject entity)
        {
            return null;
        }

        string field = FieldOf(direction);
        if (Named(entity["components"]?["UiNavigation"]?[field]) == to)
        {
            return null;
        }

        if (entity["components"] is not JsonObject components)
        {
            components = [];
            entity["components"] = components;
        }

        if (components["UiNavigation"] is not JsonObject navigation)
        {
            navigation = [];
            components["UiNavigation"] = navigation;
        }

        if (to == 0)
        {
            navigation.Remove(field);
        }
        else
        {
            navigation[field] = new JsonObject { ["entity"] = to };
        }

        if (navigation.Count == 0)
        {
            components.Remove("UiNavigation");
        }

        return Text(document);
    }

    /// <summary>The id a direction kept as a document names an entity, <c>{"entity": 4128}</c>, goes to; 0 for none, or for the guess.</summary>
    private static ulong Named(JsonNode? goes) =>
        goes is JsonObject named && named["entity"] is JsonValue id && id.TryGetValue(out ulong to) ? to : 0;

    /// <summary>The field of the engine's <c>UiNavigation</c> that <paramref name="direction"/> is kept in.</summary>
    private static string FieldOf(UiDirection direction) => direction switch
    {
        UiDirection.Up => "up",
        UiDirection.Down => "down",
        UiDirection.Left => "left",
        _ => "right",
    };

    /// <summary>The document <paramref name="text"/> is, or null for none.</summary>
    private static JsonObject? Parsed(string text)
    {
        try
        {
            return JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>A document's top element: its first, which is under none.</summary>
    private static JsonObject? Top(JsonObject document) =>
        document["entities"] is JsonArray entities
            ? entities.OfType<JsonObject>().FirstOrDefault(entity => entity["parent"] is null)
            : null;

    /// <summary>
    /// <paramref name="document"/> written with its keys where a save of the scene puts them, so a
    /// component added here lands among the others by name rather than last.
    /// </summary>
    private static string Text(JsonObject document)
    {
        Put(document, InOrder(document, DocumentKeys));
        if (document["entities"] is JsonArray entities)
        {
            foreach (JsonObject entity in entities.OfType<JsonObject>())
            {
                Put(entity, InOrder(entity, EntityKeys));
                if (entity["components"] is JsonObject components)
                {
                    // By name, as SceneFile sorts an entity's components.
                    Put(components, components.OrderBy(component => component.Key, StringComparer.Ordinal));
                    if (components["UiNavigation"] is JsonObject navigation)
                    {
                        Put(navigation, InOrder(navigation, NavigationKeys));
                    }
                }
            }
        }

        return document.ToJsonString(Written) + "\n";
    }

    /// <summary>The keys of <paramref name="json"/> in <paramref name="known"/>'s order; the rest after, as they were.</summary>
    private static IEnumerable<KeyValuePair<string, JsonNode?>> InOrder(JsonObject json, string[] known) =>
        json.OrderBy(pair => Array.IndexOf(known, pair.Key) is int at and >= 0 ? at : known.Length);

    /// <summary><paramref name="json"/> holding <paramref name="ordered"/>, its own keys, in that order.</summary>
    private static void Put(JsonObject json, IEnumerable<KeyValuePair<string, JsonNode?>> ordered)
    {
        KeyValuePair<string, JsonNode?>[] pairs = [.. ordered];
        json.Clear();
        foreach ((string key, JsonNode? value) in pairs)
        {
            json[key] = value;
        }
    }

    /// <summary>A document's keys as SceneJson writes them.</summary>
    private static readonly string[] DocumentKeys = ["abyssScene", "ui", "assets", "entities"];

    /// <summary>An entity's keys as SceneJson.WriteEntity writes them.</summary>
    private static readonly string[] EntityKeys = ["id", "name", "parent", "mesh", "material", "prefab", "visibility", "transform", "components", "removed", "overrides"];

    /// <summary>The fields of the engine's <c>UiNavigation</c> (ui/controls.rs), in its order.</summary>
    private static readonly string[] NavigationKeys = ["up", "down", "left", "right"];

    private static readonly JsonSerializerOptions Written = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// What the build writes of <paramref name="document"/>'s class, the document at
    /// <paramref name="path"/>: its name, each named element's member in the document's order, and
    /// the handlers the game's half can implement - each control's, then <c>OnShown()</c>,
    /// <c>OnHidden()</c> and <c>OnCancel()</c> - as the source generator writes them, by the same
    /// rules.
    /// </summary>
    public static UiDocumentCode CodeOf(SceneDocument document, string path)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(path);

        string name = document.UiClass ?? ClassFor(path);
        string?[] members = UiCodeNames.Members(name, [.. document.Entities.Select(entity => entity.Name ?? string.Empty)]);
        List<string> named = [];
        List<string> handlers = [];
        for (int at = 0; at < members.Length; at++)
        {
            if (members[at] is not { } member)
            {
                continue;
            }

            named.Add(member);
            UiElementKind kind = UiCodeNames.KindOf(document.Entities[at].Components.Select(component => component.Name));
            handlers.AddRange(UiCodeNames.Handlers(member, kind).Select(handler => handler.Signature));
        }

        handlers.AddRange(UiCodeNames.DocumentHandlers);
        return new UiDocumentCode(name, named, handlers);
    }

    /// <summary>Whether <paramref name="name"/> can name a document's class: an identifier as written, no keyword, ending in View after a name of its own.</summary>
    public static bool IsClassName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return UiCodeNames.IsClassName(name) && UiCodeNames.EndsInView(name);
    }

    /// <summary>A document-local identity no other entity of the document is likely to have: 48 random bits, never zero.</summary>
    private static ulong Fresh() => (ulong)Random.Shared.NextInt64(1, 1L << 48);
}

/// <summary>What the build writes of a UI document's class; see <see cref="UiDocumentFiles.CodeOf"/>.</summary>
/// <param name="Class">The class's name.</param>
/// <param name="Members">Each named element's member, in the document's order.</param>
/// <param name="Handlers">The handlers the game's half can implement, each a <c>partial void</c> as it is declared: <c>OnPlayClicked()</c>, <c>OnMusicToggled(bool on)</c>.</param>
public sealed record UiDocumentCode(string Class, IReadOnlyList<string> Members, IReadOnlyList<string> Handlers);

/// <summary>A stylesheet a document names: by its path under the asset root, and its identity where it is known.</summary>
/// <param name="Path">Where it is under the asset root.</param>
/// <param name="Id">Its identity, which finds it where it has moved; <see cref="AssetGuid.None"/> where it is not known.</param>
public sealed record UiSheetReference(string Path, AssetGuid Id);

/// <summary>An element of a document and its classes, as its Inspector lists them.</summary>
/// <param name="Name">Its name; empty for one with none.</param>
/// <param name="Depth">How deep it is under the document's top: zero for the top.</param>
/// <param name="Classes">Its classes, apart by spaces; empty for none.</param>
public sealed record UiElementClasses(string Name, int Depth, string Classes);

/// <summary>A direction focus moves in between a document's elements.</summary>
public enum UiDirection
{
    /// <summary>Up: the arrow, the stick pushed up.</summary>
    Up,

    /// <summary>Down.</summary>
    Down,

    /// <summary>Left.</summary>
    Left,

    /// <summary>Right.</summary>
    Right,
}

/// <summary>An element of a document that can have focus, and how focus comes to it and goes from it, as its Inspector lists them.</summary>
/// <param name="Index">Where it is among the document's elements.</param>
/// <param name="Id">Its id in the document, which a direction to it names.</param>
/// <param name="Name">Its name; empty for one with none.</param>
/// <param name="Depth">How deep it is under the document's top: zero for the top.</param>
/// <param name="First">Whether it has focus first, as its document is shown.</param>
/// <param name="Up">The element Up goes to from it, by its id; 0 where the guess from where elements are drawn decides.</param>
/// <param name="Down">The element Down goes to.</param>
/// <param name="Left">The element Left goes to.</param>
/// <param name="Right">The element Right goes to.</param>
public sealed record UiElementNavigation(int Index, ulong Id, string Name, int Depth, bool First, ulong Up, ulong Down, ulong Left, ulong Right)
{
    /// <summary>The element <paramref name="direction"/> goes to from it, by its id; 0 for the guess.</summary>
    public ulong Toward(UiDirection direction) => direction switch
    {
        UiDirection.Up => Up,
        UiDirection.Down => Down,
        UiDirection.Left => Left,
        _ => Right,
    };
}
