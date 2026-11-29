using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What of the picked UI element the Inspector sets over its style sheets' rules, as a browser's
/// style attribute does: an edit of a field a rule sets is set over the rule in the same change, and
/// Revert gives the rule back.
/// </summary>
public sealed class UiRuleOverrides
{
    private readonly EditorViewModel _editor;

    internal UiRuleOverrides(EditorViewModel editor) => _editor = editor;

    /// <summary>
    /// The rules of a UI document's sheets setting each field of an element drawn on its canvas, as
    /// the world reads them; see <see cref="ISceneOverlay.CanvasRules"/>. Given by whoever shows the
    /// Scene panel; while none is, nothing is set over a rule.
    /// </summary>
    public Func<ulong, IReadOnlyList<UiRule>>? CanvasRules { get; set; }

    /// <summary>What has been set over a rule, by its element and its property's CSS name, that no capture has shown yet.</summary>
    private readonly HashSet<(ulong Element, string Css)> _overriding = [];

    /// <summary>Forgets what was set over a rule and not shown yet, as a history takes a change back or does it again.</summary>
    internal void Forget() => _overriding.Clear();

    /// <summary>
    /// A change of the one element of a UI document picked that sets a field a rule of its sheets
    /// sets, given with its setting that over the rule - its <c>UiInline</c> naming the property - as
    /// one change, so what is set is what is drawn, as a browser's style attribute is, and Ctrl+Z
    /// takes both back. A color made clear gives the rule back instead: no color of its own, which is
    /// what a background's x does.
    /// </summary>
    internal Change Overriding(Change change)
    {
        if (_editor.Stage is not { IsUi: true } || CanvasRules is not { } rulesOf || _editor.Hierarchy.PickedIds is not [ulong element])
        {
            return change;
        }

        IReadOnlyList<UiRule> rules = rulesOf(element);
        if (rules.Count == 0)
        {
            return change;
        }

        var over = new List<string>();
        var back = new List<string>();
        void Set(ComponentId component, string path, string? value)
        {
            foreach (UiRule rule in rules.Where(rule => rule.Component == component && Covers(rule.Path, path)))
            {
                bool clear = value is not null && Clear(value);
                List<string> into = clear ? back : over;
                if ((clear ? rule.Overridden || _overriding.Contains((element, rule.Css)) : !rule.Overridden) && !into.Contains(rule.Css))
                {
                    into.Add(rule.Css);
                }
            }
        }

        foreach (Change each in change is ManyChange many ? many.Changes : [change])
        {
            switch (each)
            {
                case ChoiceChange chosen when chosen.Entity == element:
                    Set(chosen.Component, chosen.Path, chosen.After);
                    break;

                case FieldChange field when field.After.Entity == element && _editor.Inspector.PathAt(field.After.Component, field.After.Offset) is { } path:
                    Set(field.After.Component, path, null);
                    break;

                case FieldsChange fields:
                    foreach (FieldEdit edit in fields.After.Where(edit => edit.Entity == element))
                    {
                        if (_editor.Inspector.PathAt(edit.Component, edit.Offset) is { } at)
                        {
                            Set(edit.Component, at, null);
                        }
                    }

                    break;

                default:
                    break;
            }
        }

        Change[] inline = [.. new[] { Inline(element, over, set: true), Inline(element, back, set: false) }.OfType<Change>()];
        return inline.Length == 0 ? change : new ManyChange([change, .. inline], change.Name);
    }

    /// <summary>
    /// Has the one element of a UI document picked no longer set <paramref name="rule"/>'s property
    /// over the rule, which is drawn again; its own value is kept beneath the rule. One change.
    /// </summary>
    /// <returns>Whether anything was asked of the world.</returns>
    public bool Revert(UiRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (_editor.Stage is not { IsUi: true } || _editor.Hierarchy.PickedIds is not [ulong element] || Inline(element, [rule.Css], set: false) is not { } change)
        {
            return false;
        }

        _editor.Commit(change);
        return true;
    }

    /// <summary>
    /// The change that has <paramref name="element"/> set <paramref name="css"/> over its sheets'
    /// rules - or no longer, where not <paramref name="set"/> - or null where that changes nothing.
    /// </summary>
    private Change? Inline(ulong element, IReadOnlyList<string> css, bool set)
    {
        if (css.Count == 0)
        {
            return null;
        }

        ComponentViewModel? inline = _editor.Inspector.Components.FirstOrDefault(component => component.Name == NodeEditor.Inline);
        ChoiceViewModel? text = inline?.Choices.FirstOrDefault(choice => choice.Path == "0");
        List<string> names = [.. (text?.Text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries)];
        List<string> held = [.. names, .. _overriding.Where(each => each.Element == element && !names.Contains(each.Css)).Select(each => each.Css)];
        List<string> now = set ? [.. held, .. css.Where(name => !held.Contains(name))] : [.. held.Where(name => !css.Contains(name))];
        if (now.SequenceEqual(held))
        {
            return null;
        }

        foreach (string name in css)
        {
            if (set)
            {
                _overriding.Add((element, name));
            }
            else
            {
                _overriding.Remove((element, name));
            }
        }

        string written = JsonValue.Create(string.Join(' ', now)).ToJsonString();
        string what = set ? $"set {string.Join(", ", css)} over its rule" : $"{string.Join(", ", css)} back to its rule";
        return inline is null || text is null
            ? new AddComponentChange(element, NodeEditor.Inline, new AddedComponents(), what, [new("0", written)])
            : new ChoiceChange(element, inline.Id, "0", text.Value, written, what);
    }

    /// <summary>
    /// Whether a field at <paramref name="path"/> is the one a rule sets at <paramref name="rule"/>,
    /// or holds it: the numbers of a struct are a row under the struct's name, the clip margin's
    /// <c>overflow_clip_margin</c> holding the <c>overflow_clip_margin.margin</c> a rule sets.
    /// </summary>
    private static bool Covers(string rule, string path) =>
        rule == path || rule.StartsWith(path + ".", StringComparison.Ordinal) || path.StartsWith(rule + ".", StringComparison.Ordinal);

    /// <summary>Whether a value written as JSON is a color holding no alpha: <c>{"Srgba":{...,"alpha":0.0}}</c>.</summary>
    private static bool Clear(string value)
    {
        try
        {
            using var document = JsonDocument.Parse(value);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.EnumerateObject().FirstOrDefault().Value is { ValueKind: JsonValueKind.Object } space
                && space.TryGetProperty("alpha", out JsonElement alpha)
                && alpha.ValueKind == JsonValueKind.Number
                && alpha.GetDouble() == 0d;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
