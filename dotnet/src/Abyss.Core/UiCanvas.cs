using System.Numerics;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A UI document being edited: a scene whose elements are a draft no query sees, and the canvas a
/// copy of them is drawn on, styled as a game shows it.
/// </summary>
/// <remarks>
/// <para>
/// <b>The draft is what is edited and saved.</b> A document opened to be edited is built into a
/// scene made a draft with <see cref="SetSceneDraft"/>: everything in it is left out of every query,
/// so Bevy's interface never lays it out or draws it, its stylesheets never style it and a game's
/// systems never meet it, while the editor reaches it by its entities, as it reaches anything it
/// lists. Whatever is put in it after - made, pasted, put back by an undo - is a draft too.
/// </para>
/// <para>
/// <b>The canvas draws a copy of it</b> (<see cref="ShowUiCanvasIn"/>), made again as the draft
/// changes and shown in place of the last once its sheets have styled it, since a document shown is
/// changed by being shown: styling one writes what its rules say into its elements. So the draft
/// keeps each element's own values, as its file does.
/// </para>
/// </remarks>
public sealed unsafe partial class World
{
    /// <summary>
    /// Makes <paramref name="scene"/> a UI document being edited, everything in it a draft that every
    /// query leaves out and whatever is put in it after, or a scene again.
    /// </summary>
    /// <returns>How many entities are in the scene.</returns>
    /// <exception cref="AbyssException">The entity is not a scene.</exception>
    public int SetSceneDraft(SceneId scene, bool draft)
    {
        ThrowIfDisposed();

        uint count;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_scene_set_draft(_handle, scene.Value, draft ? 1u : 0u, &count),
            nameof(AbyssFfi.abyss_scene_set_draft));

        RefreshVersion();
        return (int)count;
    }

    /// <summary>
    /// Draws the draft scene <paramref name="scene"/> on the canvas: into paint texture
    /// <paramref name="texture"/>, <paramref name="width"/> by <paramref name="height"/> physical
    /// pixels, laid out as a screen <paramref name="screen"/> pixels big at the scale the project's
    /// reference resolution gives it, whatever the game's own documents are drawn at. Its camera is
    /// made the first time, on a render layer nothing else is on.
    /// </summary>
    /// <remarks>Saying the same again changes nothing, so a caller can say it at every frame.</remarks>
    /// <exception cref="AbyssException">
    /// Rendering is not enabled, the scene is not a draft, or the picture or the screen has no size.
    /// </exception>
    public void ShowUiCanvasIn(SceneId scene, uint texture, uint width, uint height, Vector2 screen)
    {
        ThrowIfDisposed();

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_ui_canvas_show(_handle, scene.Value, texture, width, height, screen.X, screen.Y),
            nameof(AbyssFfi.abyss_ui_canvas_show));

        RefreshVersion();
    }

    /// <summary>Stops drawing the canvas, its copy taken away. Nothing, if it was never shown.</summary>
    public void HideUiCanvas()
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_canvas_hide(_handle), nameof(AbyssFfi.abyss_ui_canvas_hide));
        RefreshVersion();
    }

    /// <summary>
    /// The elements of the draft drawn under <paramref name="at"/>, a point of the canvas's picture
    /// as a share of its width and its height, zero to one from its top left: the one on top first,
    /// then each drawn beneath it. None where nothing is drawn.
    /// </summary>
    public ulong[] PickInUiCanvas(Vector2 at)
    {
        ThrowIfDisposed();

        uint written;
        uint total;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_ui_canvas_pick(_handle, at.X, at.Y, null, 0, &written, &total),
            nameof(AbyssFfi.abyss_ui_canvas_pick));
        if (total == 0)
        {
            return [];
        }

        var hits = new ulong[total];
        fixed (ulong* buffer = hits)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_ui_canvas_pick(_handle, at.X, at.Y, buffer, total, &written, &total),
                nameof(AbyssFfi.abyss_ui_canvas_pick));
        }

        return written == hits.Length ? hits : hits[..(int)written];
    }

    /// <summary>
    /// Where the element of the draft <paramref name="element"/> is drawn on the canvas: its corners
    /// as shares of the picture's width and height, from the top left round clockwise; null where it
    /// is not drawn.
    /// </summary>
    /// <exception cref="AbyssException">The bits are no entity's.</exception>
    public Vector2[]? UiCanvasCorners(ulong element)
    {
        ThrowIfDisposed();

        float* corners = stackalloc float[8];
        uint drawn;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_ui_canvas_corners(_handle, element, corners, &drawn),
            nameof(AbyssFfi.abyss_ui_canvas_corners));
        return drawn == 0
            ? null
            : [new(corners[0], corners[1]), new(corners[2], corners[3]), new(corners[4], corners[5]), new(corners[6], corners[7])];
    }

    /// <summary>
    /// Each field of the element of the draft <paramref name="element"/> a stylesheet's rule sets as
    /// it is drawn on the canvas, with the rule that sets it; none where it is not drawn.
    /// </summary>
    /// <exception cref="AbyssException">The bits are no entity's.</exception>
    public IReadOnlyList<UiRule> UiCanvasRules(ulong element)
    {
        ThrowIfDisposed();

        string text = CallForText(
            (output, capacity, written) => AbyssFfi.abyss_ui_canvas_rules(_handle, element, output, capacity, written),
            nameof(AbyssFfi.abyss_ui_canvas_rules));
        return UiRule.ReadAll(text);
    }

    /// <summary>
    /// Every rule of the document's sheets applying to an element drawn on the canvas, as bevy_flair
    /// applies it now - the states held there with the rest - with the elements of the draft it
    /// applies to; none while the canvas is hidden. A rule that sets nothing applies to nothing.
    /// </summary>
    public IReadOnlyList<UiMatch> UiCanvasMatched()
    {
        ThrowIfDisposed();

        string text = CallForText(
            (output, capacity, written) => AbyssFfi.abyss_ui_canvas_matched(_handle, output, capacity, written),
            nameof(AbyssFfi.abyss_ui_canvas_matched));
        return UiMatch.ReadAll(text);
    }

    /// <summary>
    /// What a selector can name the element of the draft <paramref name="element"/> by as it is drawn
    /// on the canvas: its kind, its name and its classes; null where it is not drawn.
    /// </summary>
    /// <exception cref="AbyssException">The bits are no entity's.</exception>
    public UiNamed? UiCanvasNamed(ulong element)
    {
        ThrowIfDisposed();

        string text = CallForText(
            (output, capacity, written) => AbyssFfi.abyss_ui_canvas_named(_handle, element, output, capacity, written),
            nameof(AbyssFfi.abyss_ui_canvas_named));
        return UiNamed.Read(text);
    }

    /// <summary>
    /// Holds the element of the draft <paramref name="element"/> in <paramref name="states"/> on the
    /// canvas, so what its sheets say for each is what it is drawn by with nothing pointing at it; or
    /// lets it go, with none. Each copy made of it after is held so too.
    /// </summary>
    /// <exception cref="AbyssException">The bits are no entity's.</exception>
    public void HoldInUiCanvas(ulong element, UiStates states)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_canvas_hold(_handle, element, (uint)states), nameof(AbyssFfi.abyss_ui_canvas_hold));
    }

    /// <summary>
    /// How the element of the draft <paramref name="element"/> is laid out on the canvas, in the
    /// document's own pixels; null where it is not drawn.
    /// </summary>
    /// <exception cref="AbyssException">The bits are no entity's.</exception>
    public UiCanvasLaid? UiCanvasLaidOut(ulong element)
    {
        ThrowIfDisposed();

        float* laid = stackalloc float[7];
        ulong drawn;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_ui_canvas_laid(_handle, element, laid, &drawn),
            nameof(AbyssFfi.abyss_ui_canvas_laid));
        return drawn == 0 ? null : UiCanvasLaid.Read(drawn, new ReadOnlySpan<float>(laid, 7));
    }
}

/// <summary>
/// The states an element of a UI document can be held in on its canvas, as a browser's tools hold
/// one, so what its sheets say for each is seen: a bit each, as the engine numbers them.
/// </summary>
[Flags]
public enum UiStates : uint
{
    /// <summary>None: as it is.</summary>
    None = 0,

    /// <summary><c>:hover</c>, as the pointer is over it.</summary>
    Hover = 1,

    /// <summary><c>:focus</c> and <c>:focus-visible</c>, as the keyboard or a gamepad has it.</summary>
    Focus = 2,

    /// <summary><c>:active</c>, as it is pressed.</summary>
    Active = 4,

    /// <summary><c>:checked</c>, as a toggle that is on.</summary>
    Checked = 8,

    /// <summary>A dropdown open: its list shown where it opens, with its classes, to be styled.</summary>
    Open = 16,

    /// <summary>
    /// On the document's top: as on a phone, the top given the class <c>touch</c>, and a dropdown that
    /// opens as the screen suits opening in the middle of it.
    /// </summary>
    Phone = 32,
}

/// <summary>A field of an element a stylesheet's rule sets, and the rule.</summary>
/// <param name="Component">The component the field is in.</param>
/// <param name="ComponentName">The component's name, as the inspector names it.</param>
/// <param name="Path">Where the field is in it, as the inspector's rows name it: <c>width</c>, <c>0</c>, <c>padding.left</c>.</param>
/// <param name="Css">The property as CSS names it: <c>width</c>, <c>background-color</c>.</param>
/// <param name="Value">What the rule gives it, as CSS would write it: <c>14px</c>, <c>#ffd877</c>.</param>
/// <param name="Sheet">The sheet the rule is in, by its path under the assets.</param>
/// <param name="Selector">The rule's selector as the sheet writes it; null where the sheet's text says otherwise.</param>
/// <param name="Line">The line the rule begins on, from one; zero where its selector is not known.</param>
/// <param name="Overridden">Whether the element sets the field over the rule, by its <c>UiInline</c>, so its own value is what is drawn.</param>
public sealed record UiRule(ComponentId Component, string ComponentName, string Path, string Css, string Value, string Sheet, string? Selector, int Line, bool Overridden = false)
{
    /// <summary>Reads the rules as the engine writes them: a JSON array of objects.</summary>
    /// <exception cref="System.Text.Json.JsonException">The text is not that.</exception>
    internal static IReadOnlyList<UiRule> ReadAll(string text)
    {
        using var document = System.Text.Json.JsonDocument.Parse(text);
        var rules = new List<UiRule>();
        foreach (System.Text.Json.JsonElement rule in document.RootElement.EnumerateArray())
        {
            System.Text.Json.JsonElement selector = rule.GetProperty("selector");
            rules.Add(new UiRule(
                new ComponentId(rule.GetProperty("component").GetUInt32()),
                rule.GetProperty("name").GetString() ?? string.Empty,
                rule.GetProperty("path").GetString() ?? string.Empty,
                rule.GetProperty("css").GetString() ?? string.Empty,
                rule.GetProperty("value").GetString() ?? string.Empty,
                rule.GetProperty("sheet").GetString() ?? string.Empty,
                selector.ValueKind == System.Text.Json.JsonValueKind.String ? selector.GetString() : null,
                rule.GetProperty("line").GetInt32(),
                rule.TryGetProperty("overridden", out System.Text.Json.JsonElement overridden) && overridden.GetBoolean()));
        }

        return rules;
    }
}

/// <summary>A rule of a document's sheets applying to elements drawn on the canvas.</summary>
/// <param name="Sheet">The sheet the rule is in, by its path under the assets.</param>
/// <param name="Line">The line the rule begins on, from one.</param>
/// <param name="Elements">The elements of the draft it applies to.</param>
public sealed record UiMatch(string Sheet, int Line, IReadOnlyList<ulong> Elements)
{
    /// <summary>Reads the rules as the engine writes them: a JSON array of objects.</summary>
    /// <exception cref="System.Text.Json.JsonException">The text is not that.</exception>
    internal static IReadOnlyList<UiMatch> ReadAll(string text)
    {
        using var document = System.Text.Json.JsonDocument.Parse(text);
        var found = new List<UiMatch>();
        foreach (System.Text.Json.JsonElement each in document.RootElement.EnumerateArray())
        {
            found.Add(new UiMatch(
                each.GetProperty("sheet").GetString() ?? string.Empty,
                each.GetProperty("line").GetInt32(),
                [.. each.GetProperty("elements").EnumerateArray().Select(element => element.GetUInt64())]));
        }

        return found;
    }
}

/// <summary>What a selector can name an element by, as bevy_flair styles it.</summary>
/// <param name="Kind">Its kind, <c>button</c> or <c>text</c>; null for an element of no kind bevy_flair names.</param>
/// <param name="Name">Its name, which <c>#</c> selects; null where it has none.</param>
/// <param name="Classes">Its classes, in the order it has them.</param>
public sealed record UiNamed(string? Kind, string? Name, IReadOnlyList<string> Classes)
{
    /// <summary>Reads what an element is named by as the engine writes it: a JSON object, or <c>null</c>.</summary>
    /// <exception cref="System.Text.Json.JsonException">The text is not that.</exception>
    internal static UiNamed? Read(string text)
    {
        using var document = System.Text.Json.JsonDocument.Parse(text);
        System.Text.Json.JsonElement root = document.RootElement;
        if (root.ValueKind != System.Text.Json.JsonValueKind.Object)
        {
            return null;
        }

        static string? Text(System.Text.Json.JsonElement value) =>
            value.ValueKind == System.Text.Json.JsonValueKind.String ? value.GetString() : null;
        return new UiNamed(
            Text(root.GetProperty("kind")),
            Text(root.GetProperty("name")),
            [.. root.GetProperty("classes").EnumerateArray().Select(each => each.GetString() ?? string.Empty)]);
    }
}

/// <summary>How an element of a UI document open on its own is laid out on its canvas, in the document's own pixels.</summary>
/// <param name="Drawn">The element drawn for it, whose <c>Node</c> is the element's as its sheets style it.</param>
/// <param name="Size">Its width and its height, to the outside of its border.</param>
/// <param name="Offset">
/// Where its top left corner is from the inside of its parent's border, where an absolute
/// element's insets are measured from; from the screen's corner for a top element.
/// </param>
/// <param name="Within">
/// What a share of its width, its height or its insets is of: the inside of its parent's border for
/// an absolute element, its parent's content for one in the flow, and the screen for a top element.
/// </param>
/// <param name="Scale">The screen's pixels to one of the document's: what the reference resolution scales it by.</param>
public readonly record struct UiCanvasLaid(ulong Drawn, Vector2 Size, Vector2 Offset, Vector2 Within, float Scale)
{
    /// <summary>Reads one from the seven numbers the engine writes it as, and the element drawn.</summary>
    internal static UiCanvasLaid Read(ulong drawn, ReadOnlySpan<float> numbers) =>
        new(drawn, new(numbers[0], numbers[1]), new(numbers[2], numbers[3]), new(numbers[4], numbers[5]), numbers[6]);
}
