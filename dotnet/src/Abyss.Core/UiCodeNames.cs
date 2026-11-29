namespace Abyss.Core;

/// <summary>
/// What a UI document's class calls its elements and the handlers its buttons call:
/// <c>Title</c>, <c>Play</c> and <c>partial void OnPlayClicked()</c>, written by the build from the
/// document.
/// </summary>
/// <remarks>
/// One file, compiled into the engine and into its source generator alike, so what the Inspector
/// says a document's class has is what the build writes. An element is named as its name in the
/// document made an identifier word by word, as an input action is (<see cref="InputCodeNames"/>);
/// one its class has already - <see cref="UiView"/>'s own members, an object's, the class's own name
/// or an element named before it - takes a number after it. An element with no name is no member.
/// </remarks>
internal static class UiCodeNames
{
    /// <summary>What a document's class has already, which an element cannot be called.</summary>
    private static readonly string[] Taken =
    [
        "World", "Root", "Owner", "Element", "Template", "Dispatch", "Shown", "Hidden", "RootId", "Remove", "IsShown",
        "Equals", "GetHashCode", "ToString", "GetType", "MemberwiseClone", "Finalize",
    ];

    /// <summary>
    /// Each element's member in a class called <paramref name="className"/>, in the order of
    /// <paramref name="names"/>: null for an element with no name.
    /// </summary>
    internal static string?[] Members(string className, System.Collections.Generic.IReadOnlyList<string> names)
    {
        var taken = new System.Collections.Generic.HashSet<string>(Taken, System.StringComparer.Ordinal) { className };
        string?[] members = new string?[names.Count];
        for (int at = 0; at < names.Count; at++)
        {
            if (names[at].Length == 0)
            {
                continue;
            }

            string name = InputCodeNames.Identifier(names[at]);
            string member = name;
            for (int number = 2; !taken.Add(member.TrimStart('@')); number++)
            {
                member = name.TrimStart('@') + number.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            members[at] = member;
        }

        return members;
    }

    /// <summary><c>On</c>, the member in capitals, and what happened: <c>OnPlayClicked</c>.</summary>
    private static string Named(string member, string happened)
    {
        string bare = member.TrimStart('@');
        return "On" + char.ToUpperInvariant(bare[0]) + bare.Substring(1) + happened;
    }

    /// <summary>What an element is by its components, by the names a document gives them: a button, a toggle, a slider, a text field or a dropdown; none for anything else.</summary>
    internal static UiElementKind KindOf(System.Collections.Generic.IEnumerable<string> components)
    {
        UiElementKind kind = UiElementKind.None;
        foreach (string component in components)
        {
            UiElementKind found = component switch
            {
                "Button" or "bevy_ui_widgets::button::Button" => UiElementKind.Button,
                "Checkbox" or "bevy_ui_widgets::checkbox::Checkbox" => UiElementKind.Toggle,
                "Slider" or "bevy_ui_widgets::slider::Slider" => UiElementKind.Slider,
                "UiTextField" or "abyss_core::ui::controls::UiTextField" => UiElementKind.TextField,
                "UiDropdown" or "abyss_core::ui::dropdown::UiDropdown" => UiElementKind.Dropdown,
                "UiNumberField" or "abyss_core::ui::controls::UiNumberField" => UiElementKind.NumberField,
                _ => UiElementKind.None,
            };
            if (found != UiElementKind.None && (kind == UiElementKind.None || found < kind))
            {
                kind = found;
            }
        }

        return kind;
    }

    /// <summary>
    /// The handlers an element of <paramref name="kind"/> can call, by its member, each as its
    /// <c>partial void</c> is declared - <c>OnPlayClicked()</c>, <c>OnMusicToggled(bool on)</c> -
    /// with what it says happened.
    /// </summary>
    internal static (string Signature, string Says)[] Handlers(string member, UiElementKind kind) => kind switch
    {
        UiElementKind.Button => new[]
        {
            (Named(member, "Clicked") + "()", "was clicked, or pressed from the keyboard or a gamepad."),
            (Named(member, "Pressed") + "()", "was pressed down by the mouse, before it is let go of anywhere: what a slot picks a stack up on."),
        },
        UiElementKind.Toggle => new[] { (Named(member, "Toggled") + "(bool on)", "was turned on or off, as on says.") },
        UiElementKind.Slider => new[]
        {
            (Named(member, "Changed") + "(float value)", "moved to value: at every step as it is dragged."),
            (Named(member, "ChangeEnded") + "(float value)", "was let go of at value, or stepped by a key."),
        },
        UiElementKind.TextField => new[]
        {
            (Named(member, "Changed") + "()", "was typed into: its Text says what it says now."),
            (Named(member, "Submitted") + "(string text)", "was submitted, by Enter or a gamepad's South, saying text."),
        },
        UiElementKind.NumberField => new[]
        {
            (Named(member, "Changed") + "(double value)", "now holds value: each number in its range as it is typed, and the number it keeps as the player finishes with it."),
            (Named(member, "Submitted") + "(double value)", "was submitted, by Enter or a gamepad's South, holding value."),
        },
        UiElementKind.Dropdown => new[] { (Named(member, "Changed") + "(int index)", "had another option picked by the player, at index among its options from 0.") },
        _ => System.Array.Empty<(string, string)>(),
    };

    /// <summary>The handlers every document's class can implement, after its elements': <c>OnShown()</c>, <c>OnHidden()</c> and <c>OnCancel()</c>.</summary>
    internal static readonly string[] DocumentHandlers = { "OnShown()", "OnHidden()", "OnCancel()" };

    /// <summary>A handler's name, without what it takes: <c>OnMusicToggled</c> of <c>OnMusicToggled(bool on)</c>.</summary>
    internal static string NameOf(string signature) => signature.Substring(0, signature.IndexOf('('));

    /// <summary>
    /// Whether <paramref name="name"/> can name a document's class: an identifier as it is written,
    /// not a keyword, starting with a letter or an underscore.
    /// </summary>
    internal static bool IsClassName(string name) =>
        name.Length > 0 && !name.StartsWith("@", System.StringComparison.Ordinal) && InputCodeNames.Identifier(name) == name;
}

/// <summary>What a document's element is, for what its class hears of it; in order of which wins where one is two.</summary>
internal enum UiElementKind
{
    /// <summary>Nothing its class hears.</summary>
    None,

    /// <summary>A button: clicked.</summary>
    Button,

    /// <summary>A toggle, Bevy's <c>Checkbox</c>: turned on and off.</summary>
    Toggle,

    /// <summary>A slider: moved, and let go of.</summary>
    Slider,

    /// <summary>A text field: typed into, and submitted.</summary>
    TextField,

    /// <summary>A dropdown: another option picked.</summary>
    Dropdown,

    /// <summary>A number field: typed into, finished with, and submitted.</summary>
    NumberField,
}
