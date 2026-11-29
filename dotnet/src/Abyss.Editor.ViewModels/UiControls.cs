using System.Text.Json;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The controls the hierarchy's UI menu makes in a UI document opened on its own, each complete (a
/// button with its label, a toggle with its box and label, a slider with its rail and handle, a
/// scroll view with an item), and the theme rules that style them.
/// </summary>
/// <remarks>
/// <para>
/// Layout is the control's, looks are the theme's. A control is made with the layout that makes it
/// work (a slider's handle placed along its track, a toggle's box beside its label) and a class per
/// part (<c>button</c>, <c>button-label</c>). Colors, corners and text come from the theme's rules for
/// those classes, so changing the theme restyles every control in every document, and a single
/// element's differences are its own values, under the rules.
/// </para>
/// <para>
/// The theme gets a control's rules the first time one is made (<see cref="RulesOf"/>,
/// <see cref="Styles"/>): appended to the project's theme sheet if it has none for that class, or
/// written into a new theme sheet if the project names none.
/// </para>
/// <para>
/// The structures are what Bevy's headless controls need: a <c>Checkbox</c> toggles on a click
/// anywhere on it, so the whole row is the toggle, and a <c>Slider</c> moves its <c>SliderThumb</c>
/// entity along its parent, so the handle sits in a track as wide as the slider minus the handle
/// (bevy_ui_widgets 0.20.1, <c>src/slider.rs</c>).
/// </para>
/// </remarks>
public static class UiControls
{
    /// <summary>An element with nothing of its own: what Create Empty makes in a UI document.</summary>
    public static NewEntity Element { get; } = NewEntity.Ui("Element", null, called => Document($$"""
        { "entities": [
          { "name": {{Json(called)}}, "components": { "Node": {} } }
        ] }
        """));

    /// <summary>
    /// An image element called <paramref name="name"/> drawing the image <paramref name="image"/>,
    /// as an element's image is kept among its choices, at the image's own size: what an image
    /// dropped on a UI document's canvas or its rows makes.
    /// </summary>
    public static NewEntity ImageOf(string name, string image) => NewEntity.Ui(name, "image", called => Document($$"""
        { "entities": [
          { "name": {{Json(called)}}, "components": { "ImageNode": { "image": {{image}} }, "UiClasses": "image" } }
        ] }
        """), dropped: true);

    /// <summary>
    /// An instance of the UI document at <paramref name="path"/> under the assets, of identity
    /// <paramref name="guid"/>, called <paramref name="name"/>: a template placed in the document open
    /// on its own, built of its file as a prefab's instance is, which a document dropped on the canvas
    /// or the rows makes. What is changed in it is kept as its document's, and the rest follows the
    /// template's file.
    /// </summary>
    public static NewEntity TemplateOf(string name, string path, AssetGuid guid) => NewEntity.Ui(name, null, called =>
    {
        var document = new SceneDocument();
        document.Assets.Add(new SceneAsset { Name = "template", Kind = SceneAssetKind.Prefab, Path = path, Guid = guid });
        document.Entities.Add(new SceneEntity { Name = called, Prefab = "template" });
        return document;
    }, dropped: true);

    /// <summary>A panel: what holds other elements, in a column.</summary>
    public static NewEntity Panel { get; } = NewEntity.Ui("Panel", "panel", called => Document($$"""
        { "entities": [
          { "name": {{Json(called)}}, "components": { "Node": { "flex_direction": "Column", "row_gap": { "Px": 12.0 }, "padding.left": { "Px": 24.0 }, "padding.right": { "Px": 24.0 }, "padding.top": { "Px": 24.0 }, "padding.bottom": { "Px": 24.0 } }, "UiClasses": "panel" } }
        ] }
        """));

    /// <summary>A line of text.</summary>
    public static NewEntity Text { get; } = NewEntity.Ui("Text", "text", called => Document($$"""
        { "entities": [
          { "name": {{Json(called)}}, "components": { "Text": "Text", "UiClasses": "text" } }
        ] }
        """));

    /// <summary>An image, drawing none until one is given it.</summary>
    public static NewEntity Image { get; } = NewEntity.Ui("Image", "image", called => Document($$"""
        { "entities": [
          { "name": {{Json(called)}}, "components": { "Node": { "width": { "Px": 128.0 }, "height": { "Px": 128.0 } }, "ImageNode": {}, "UiClasses": "image" } }
        ] }
        """));

    /// <summary>A button and its label.</summary>
    public static NewEntity Button { get; } = NewEntity.Ui("Button", "button", called => Document($$"""
        { "entities": [
          { "name": {{Json(called)}}, "components": { "Node": { "justify_content": "Center", "align_items": "Center", "padding.left": { "Px": 28.0 }, "padding.right": { "Px": 28.0 }, "padding.top": { "Px": 10.0 }, "padding.bottom": { "Px": 10.0 } }, "Button": {}, "UiClasses": "button" } },
          { "name": "Label", "parent": 0, "components": { "Text": "Button", "UiClasses": "button-label" } }
        ] }
        """));

    /// <summary>A toggle: the row it is, its box and its label, so a click on the label turns it too.</summary>
    public static NewEntity Toggle { get; } = NewEntity.Ui("Toggle", "toggle", called => Document($$"""
        { "entities": [
          { "name": {{Json(called)}}, "components": { "Node": { "align_items": "Center", "column_gap": { "Px": 14.0 } }, "Checkbox": {}, "UiClasses": "toggle" } },
          { "name": "Box", "parent": 0, "components": { "Node": { "width": { "Px": 28.0 }, "height": { "Px": 28.0 } }, "UiClasses": "toggle-box" } },
          { "name": "Label", "parent": 0, "components": { "Text": "Toggle", "UiClasses": "toggle-label" } }
        ] }
        """));

    /// <summary>A slider: its rail, and its handle in a track as wide as the slider less the handle.</summary>
    public static NewEntity Slider { get; } = NewEntity.Ui("Slider", "slider", called => Document($$"""
        { "entities": [
          { "name": {{Json(called)}}, "components": { "Node": { "width": { "Px": 240.0 }, "height": { "Px": 24.0 } }, "Slider": {}, "SliderValue": 0.5, "UiClasses": "slider" } },
          { "name": "Rail", "parent": 0, "components": { "Node": { "position_type": "Absolute", "left": { "Px": 0.0 }, "right": { "Px": 0.0 }, "top": { "Px": 9.0 }, "height": { "Px": 6.0 } }, "UiClasses": "slider-rail" } },
          { "name": "Track", "parent": 0, "components": { "Node": { "position_type": "Absolute", "left": { "Px": 0.0 }, "right": { "Px": 24.0 }, "top": { "Px": 0.0 }, "bottom": { "Px": 0.0 } } } },
          { "name": "Handle", "parent": 2, "components": { "Node": { "position_type": "Absolute", "width": { "Px": 24.0 }, "height": { "Px": 24.0 } }, "SliderThumb": {}, "UiClasses": "slider-handle" } }
        ] }
        """));

    /// <summary>A scroll view, scrolled up and down, with an item in it.</summary>
    public static NewEntity ScrollView { get; } = NewEntity.Ui("Scroll View", "scroll-view", called => Document($$"""
        { "entities": [
          { "name": {{Json(called)}}, "components": { "Node": { "width": { "Px": 320.0 }, "height": { "Px": 200.0 }, "flex_direction": "Column", "row_gap": { "Px": 6.0 }, "overflow.y": "Scroll" }, "ScrollArea": {}, "UiClasses": "scroll-view" } },
          { "name": "Item", "parent": 0, "components": { "Node": { "flex_shrink": 0.0 }, "Text": "Item", "UiClasses": "scroll-item" } }
        ] }
        """));

    /// <summary>A text field, empty.</summary>
    public static NewEntity TextField { get; } = NewEntity.Ui("Text Field", "text-field", called => Document($$"""
        { "entities": [
          { "name": {{Json(called)}}, "components": { "Node": { "width": { "Px": 320.0 }, "height": { "Px": 40.0 }, "padding.left": { "Px": 10.0 }, "padding.right": { "Px": 10.0 }, "padding.top": { "Px": 6.0 }, "padding.bottom": { "Px": 6.0 } }, "UiTextField": {}, "UiClasses": "text-field" } }
        ] }
        """));

    /// <summary>A number field, at zero.</summary>
    public static NewEntity NumberField { get; } = NewEntity.Ui("Number Field", "number-field", called => Document($$"""
        { "entities": [
          { "name": {{Json(called)}}, "components": { "Node": { "width": { "Px": 160.0 }, "height": { "Px": 40.0 }, "padding.left": { "Px": 10.0 }, "padding.right": { "Px": 10.0 }, "padding.top": { "Px": 6.0 }, "padding.bottom": { "Px": 6.0 } }, "UiNumberField": {}, "UiClasses": "number-field" } }
        ] }
        """));

    /// <summary>
    /// A dropdown: the field saying the option picked and an arrow, and its list, hidden until it
    /// opens, scrolling where it is long, with three options, each its own text so each is localized
    /// by itself. The arrow is two borders of a square, turned by the theme as it opens.
    /// </summary>
    public static NewEntity Dropdown { get; } = NewEntity.Ui("Dropdown", "dropdown", called => Document($$"""
        { "entities": [
          { "name": {{Json(called)}}, "components": { "Node": { "width": { "Px": 240.0 }, "height": { "Px": 44.0 }, "align_items": "Center", "justify_content": "SpaceBetween", "padding.left": { "Px": 14.0 }, "padding.right": { "Px": 16.0 } }, "UiDropdown": {}, "UiClasses": "dropdown" } },
          { "name": "Label", "parent": 0, "components": { "Text": "Option A", "UiDropdownLabel": {}, "UiClasses": "dropdown-label" } },
          { "name": "Arrow", "parent": 0, "components": { "Node": { "width": { "Px": 9.0 }, "height": { "Px": 9.0 }, "border.right": { "Px": 3.0 }, "border.bottom": { "Px": 3.0 } }, "UiClasses": "dropdown-arrow" } },
          { "name": "List", "parent": 0, "components": { "Node": { "position_type": "Absolute", "flex_direction": "Column", "row_gap": { "Px": 2.0 }, "overflow.y": "Scroll" }, "ScrollArea": {}, "UiDropdownList": {}, "UiClasses": "dropdown-list" } },
          { "name": "Option A", "parent": 3, "components": { "Node": { "flex_shrink": 0.0 }, "Text": "Option A", "UiDropdownOption": {}, "UiClasses": "dropdown-option" } },
          { "name": "Option B", "parent": 3, "components": { "Node": { "flex_shrink": 0.0 }, "Text": "Option B", "UiDropdownOption": {}, "UiClasses": "dropdown-option" } },
          { "name": "Option C", "parent": 3, "components": { "Node": { "flex_shrink": 0.0 }, "Text": "Option C", "UiDropdownOption": {}, "UiClasses": "dropdown-option" } }
        ] }
        """));

    /// <summary>Every control the UI menu makes, in the order it lists them.</summary>
    public static IReadOnlyList<NewEntity> All { get; } = [Panel, Text, Image, Button, Toggle, Slider, Dropdown, ScrollView, TextField, NumberField];

    /// <summary>Where a project's theme sheet is made when it names none, under the asset root.</summary>
    public const string ThemePath = "ui/theme.css";

    /// <summary>What a theme sheet made for the controls starts with, before their rules.</summary>
    public const string ThemeHeader = """
        /* The project's theme: how every UI document's controls look, beneath each document's own
           sheets. The UI menu adds a control's rules here the first time one is made. */

        """;

    /// <summary>
    /// The rules a theme styles the control <paramref name="what"/> by, or null for something that is
    /// no control: its parts' classes, the states its sheet reacts to, and a ring round it while a
    /// key or a gamepad has given it focus.
    /// </summary>
    public static string? RulesOf(NewEntity what) => what.Look switch
    {
        "panel" => """

            .panel {
                border-radius: 12px;
                background-color: #1b1f2bcc;
            }

            """,
        "text" => """

            .text {
                font-size: 24px;
                color: #f3efe6;
            }

            """,
        "image" => """

            .image {
                border-radius: 8px;
            }

            """,
        "button" => """

            .button {
                border-radius: 10px;
                background-color: #f2c14e;
                transition: background-color 0.15s;
            }

            .button:hover {
                background-color: #ffd56e;
            }

            .button:active {
                background-color: #d9a730;
            }

            .button:focus-visible {
                outline-width: 3px;
                outline-color: #6e92f5;
                outline-offset: 3px;
            }

            .button-label {
                font-size: 26px;
                color: #1b1f2b;
            }

            """,
        "toggle" => """

            .toggle {
                border-radius: 6px;
            }

            .toggle > .toggle-box {
                border: 3px solid #f3efe6;
                border-radius: 6px;
                background-color: #1b1f2b;
                transition: background-color 0.12s;
            }

            .toggle:checked > .toggle-box {
                background-color: #f2c14e;
            }

            .toggle:focus-visible {
                outline-width: 3px;
                outline-color: #6e92f5;
                outline-offset: 3px;
            }

            .toggle-label {
                font-size: 24px;
                color: #f3efe6;
            }

            """,
        "slider" => """

            .slider-rail {
                border-radius: 3px;
                background-color: #5a6072;
            }

            .slider-handle {
                border-radius: 12px;
                background-color: #f2c14e;
            }

            .slider:focus-visible {
                outline-width: 3px;
                outline-color: #6e92f5;
                outline-offset: 3px;
            }

            """,
        "dropdown" => """

            .dropdown {
                border-radius: 10px;
                background-color: #f3efe6;
                transition: background-color 0.15s;
            }

            .dropdown:hover {
                background-color: #ffffff;
            }

            .dropdown:focus-visible {
                outline-width: 3px;
                outline-color: #6e92f5;
                outline-offset: 3px;
            }

            .dropdown-label {
                font-size: 22px;
                color: #1b1f2b;
            }

            .dropdown-arrow {
                border-color: #1b1f2b;
                rotate: 45deg;
            }

            .dropdown.open .dropdown-arrow {
                rotate: 225deg;
            }

            .dropdown-list {
                padding: 4px;
                border-radius: 10px;
                background-color: #fbf8f1;
                box-shadow: 0px 8px 24px #00000059;
                max-height: 280px;
            }

            .dropdown-option {
                padding: 8px 12px;
                border-radius: 6px;
                font-size: 22px;
                color: #1b1f2b;
            }

            .dropdown-option:hover {
                background-color: #efe7d6;
            }

            .dropdown-option:checked {
                color: #1f8a5b;
            }

            .dropdown-option:focus-visible {
                background-color: #f2c14e;
            }

            .dropdown-list.centered {
                width: 80vw;
                max-height: 70vh;
                border-radius: 16px;
            }

            .dropdown-list.centered .dropdown-option {
                padding: 14px 16px;
                font-size: 28px;
            }

            .dropdown-backdrop {
                background-color: #05070e9e;
            }

            """,
        "scroll-view" => """

            .scroll-view {
                border: 2px solid #5a6072;
                border-radius: 6px;
                padding: 6px;
            }

            .scroll-item {
                padding: 6px 10px;
                border-radius: 4px;
                font-size: 20px;
                color: #f3efe6;
                background-color: #262b3a;
            }

            .scroll-item:hover {
                background-color: #353b4f;
            }

            """,
        "text-field" => """

            .text-field {
                border: 2px solid #5a6072;
                border-radius: 6px;
                background-color: #1b1f2b;
                color: #f3efe6;
                font-size: 22px;
            }

            .text-field:focus-visible {
                outline-width: 3px;
                outline-color: #6e92f5;
                outline-offset: 3px;
            }

            """,
        "number-field" => """

            .number-field {
                border: 2px solid #5a6072;
                border-radius: 6px;
                background-color: #1b1f2b;
                color: #f3efe6;
                font-size: 22px;
            }

            .number-field:focus-visible {
                outline-width: 3px;
                outline-color: #6e92f5;
                outline-offset: 3px;
            }

            """,
        _ => null,
    };

    /// <summary>
    /// Whether the sheet <paramref name="sheet"/> has rules for the control <paramref name="what"/>
    /// already: a rule whose selector starts with its class.
    /// </summary>
    public static bool Styles(string sheet, NewEntity what)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(what);
        if (what.Look is not { } look)
        {
            return true;
        }

        string selector = "." + look;
        for (int at = sheet.IndexOf(selector, StringComparison.Ordinal); at >= 0; at = sheet.IndexOf(selector, at + 1, StringComparison.Ordinal))
        {
            int end = at + selector.Length;
            if (end == sheet.Length || sheet[end] is ' ' or '{' or ':' or ',' or '>' or '\n' or '\r' or '\t' or '.')
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A string as JSON writes it, quoted.</summary>
    private static string Json(string text) => $"\"{JsonEncodedText.Encode(text)}\"";

    /// <summary>A control's elements as a file would say them, of the version every file is.</summary>
    private static SceneDocument Document(string entities)
    {
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(
            $$"""{ "abyssScene": {{SceneDocument.CurrentVersion}}, "assets": [], {{entities.Trim()[1..]}}"""));
        return SceneJson.Read(stream);
    }
}
