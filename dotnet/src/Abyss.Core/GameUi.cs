using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>What an element of a shown UI document did.</summary>
public enum UiEventKind : uint
{
    /// <summary>A button was pressed and let go of over itself, or pressed from the keyboard or a gamepad.</summary>
    Clicked = 1,

    /// <summary>A toggle was turned on, the value one, or off, zero.</summary>
    Toggled = 2,

    /// <summary>A slider moved, to the value.</summary>
    Changed = 3,

    /// <summary>A slider was let go of, or stepped by a key, at the value.</summary>
    ChangeEnded = 4,

    /// <summary>A text field's text changed.</summary>
    TextChanged = 5,

    /// <summary>A text field was submitted: the UI map's Submit while it had focus.</summary>
    Submitted = 6,

    /// <summary>A modal document heard the UI map's Cancel: the event is its top element's.</summary>
    Canceled = 7,

    /// <summary>A button was pressed down by the mouse's left button, before it is let go of anywhere: what a slot of an inventory picks a stack up on. A press from the keyboard or a gamepad is a click alone.</summary>
    Pressed = 8,
}

/// <summary>Laid out as <c>abyss_core::ui::UiEvent</c> is, which is checked at startup.</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct UiEventRecord
{
    public readonly ulong Entity;
    public readonly UiEventKind Kind;
    public readonly float Value;
}

/// <summary>Laid out as <c>abyss_core::ui::UiWanted</c> is, which is checked at startup.</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct UiWantedRecord
{
    public readonly ulong Owner;
    public readonly ulong DocumentLow;
    public readonly ulong DocumentHigh;
    public readonly ulong Root;

    public AssetGuid Document => AssetGuid.FromHalves(DocumentLow, DocumentHigh);
}

/// <summary>What holds an element's value; numbered as the engine numbers it.</summary>
internal enum UiValueKind : uint
{
    /// <summary>Nothing: it holds no value.</summary>
    None = 0,

    /// <summary>A toggle: one on, zero off.</summary>
    Toggle = 1,

    /// <summary>A slider.</summary>
    Slider = 2,

    /// <summary>A dropdown: the place of its picked option, from zero.</summary>
    Dropdown = 3,
}

/// <summary>What is done with one of an element's classes; numbered as the engine numbers it.</summary>
internal enum ClassChange : uint
{
    /// <summary>Asked after.</summary>
    Has = 0,

    /// <summary>Given.</summary>
    Add = 1,

    /// <summary>Taken away.</summary>
    Remove = 2,

    /// <summary>Given where it is not had, taken away where it is.</summary>
    Toggle = 3,
}

/// <summary>A rectangle of an image, in its pixels from its top-left: what <see cref="UiElement.SetImage"/> draws of it.</summary>
/// <param name="Left">Its left edge.</param>
/// <param name="Top">Its top edge.</param>
/// <param name="Right">Its right edge, past its left.</param>
/// <param name="Bottom">Its bottom edge, below its top.</param>
public readonly record struct ImageRegion(float Left, float Top, float Right, float Bottom)
{
    /// <summary>The rectangle at (<paramref name="x"/>, <paramref name="y"/>) as wide and as tall as said: a cell of a sheet.</summary>
    public static ImageRegion At(float x, float y, float width, float height) => new(x, y, x + width, y + height);
}

/// <summary>
/// An element of a shown UI document, found by the identity the document gave it: what a document's class
/// names each element as, one for each element shown, so <c>Title.Text = "Paused";</c> sets its own text.
/// </summary>
public sealed class UiElement
{
    private readonly GameUi? _ui;

    internal UiElement(GameUi? ui, ulong entity)
    {
        _ui = ui;
        Entity = entity;
    }

    /// <summary>The element that is none: what a document's class finds before it is shown, or for an identity its document does not have.</summary>
    internal static UiElement None { get; } = new(null, 0);

    /// <summary>The entity it is; zero for none - an element its document no longer has.</summary>
    public ulong Entity { get; }

    /// <summary>Whether it is there.</summary>
    public bool Exists => Entity != 0;

    /// <summary>
    /// The material it is drawn with - above its background and its image, below its text - or
    /// null for none. Set, it is drawn with that one: a material running a UI shader, which one
    /// shared by several elements draws for all of them; <see cref="World.CopyMaterial"/> gives one
    /// element values of its own.
    /// </summary>
    /// <exception cref="InvalidOperationException">The element is not there.</exception>
    /// <exception cref="ArgumentException">The material runs Bevy's own surface, which draws no UI element.</exception>
    public MaterialId? Material
    {
        get => Exists ? _ui!.World.MaterialOf(Entity) : null;
        set
        {
            ThrowIfGone();
            if (value is not { } material)
            {
                throw new ArgumentNullException(nameof(value), "An element's material is taken away by its document, as it has none there.");
            }

            if (!material.RunsShader)
            {
                throw new ArgumentException($"{material} runs Bevy's own surface, which draws meshes: a UI element is drawn by a material running a UI shader.", nameof(value));
            }

            World world = _ui!.World;
            CommandBuffer commands = world.CreateCommandBuffer();
            commands.SetMaterial(Entity, material);
            world.Apply(commands);
        }
    }

    /// <summary>What it says; empty for one with no text. Set, it says that, and an element with no text is given some.</summary>
    /// <remarks>Read, it is a string made for the asking; to set text that changes every frame, see <see cref="SetText(ref UiTextHandler)"/>.</remarks>
    /// <exception cref="InvalidOperationException">It is not there.</exception>
    public string Text
    {
        get => Exists ? _ui!.World.UiText(Entity) ?? string.Empty : string.Empty;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            SetText(value.AsSpan());
        }
    }

    /// <summary>
    /// Gives it text written as an interpolated string, making no string: <c>Score.SetText($"Score: {score}")</c>,
    /// <c>Timer.SetText($"{seconds:F1} s")</c>. <see cref="UiTextHandler"/> writes each piece into a borrowed
    /// buffer, so text changing every frame costs no garbage. Text it already says is no change.
    /// </summary>
    /// <exception cref="InvalidOperationException">It is not there.</exception>
    public void SetText(ref UiTextHandler text)
    {
        try
        {
            SetText(text.Written);
        }
        finally
        {
            text.Free();
        }
    }

    /// <summary>Gives it the text in <paramref name="text"/>, from a buffer of the caller's: no string is made.</summary>
    /// <exception cref="InvalidOperationException">It is not there.</exception>
    public void SetText(scoped ReadOnlySpan<char> text)
    {
        ThrowIfGone();
        int most = Encoding.UTF8.GetMaxByteCount(text.Length);
        byte[]? rented = null;
        Span<byte> utf8 = most <= StackText ? stackalloc byte[StackText] : (rented = ArrayPool<byte>.Shared.Rent(most));
        try
        {
            int length = Encoding.UTF8.GetBytes(text, utf8);
            _ui!.World.SetUiText(Entity, utf8[..length]);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    /// <summary>
    /// Makes what it says a string of the game's, in the player's language:
    /// <c>Title.Localize(Strings.Menu.Play)</c>, <c>Coins.Localize(Strings.Hud.Coins, ("count", coins))</c>.
    /// The engine fills it now, and again as the language changes, with no code of the game's; given
    /// other arguments, it is filled with them. Text given it after, by <see cref="Text"/> or
    /// <see cref="SetText(ReadOnlySpan{char})"/>, is its own again; in a game that is not
    /// localized it keeps what it said. See <see cref="Abyss.Core.Localization"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">It is not there.</exception>
    public void Localize(StringKey key, params ReadOnlySpan<LocalizedArgument> arguments)
    {
        ThrowIfGone();
        _ui!.World.LocalizeUi(Entity, key, arguments);
    }

    /// <summary>Stops filling it from the game's strings (<see cref="Localize"/>): it says its own words again, what it was written as.</summary>
    /// <exception cref="InvalidOperationException">It is not there.</exception>
    public void Unlocalize()
    {
        ThrowIfGone();
        _ui!.World.UnlocalizeUi(Entity);
    }

    /// <summary>Gives it the text <paramref name="utf8"/> says, as UTF-8 - what <c>Utf8.TryWrite</c> writes.</summary>
    /// <exception cref="InvalidOperationException">It is not there.</exception>
    /// <exception cref="AbyssException">It is not UTF-8.</exception>
    public void SetText(scoped ReadOnlySpan<byte> utf8)
    {
        ThrowIfGone();
        _ui!.World.SetUiText(Entity, utf8);
    }

    /// <summary>
    /// Draws <paramref name="image"/> in it, made (<see cref="AssetAccess.CreateImage"/>) or loaded, or the rectangle
    /// <paramref name="region"/> of it in its pixels: an icon from a sheet, a cell of an atlas. Drawn as its sheet
    /// draws an image, over its stylesheets, as a style a page's script sets. What it draws already is no change.
    /// </summary>
    /// <exception cref="InvalidOperationException">It is not there.</exception>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidUiRequest"/> for a region that is no rectangle - a number that is
    /// not one, a corner left of or above the image, or one past the other - and the image's own for
    /// an id that names none.
    /// </exception>
    public void SetImage(ImageId image, ImageRegion? region = null)
    {
        ThrowIfGone();
        _ui!.World.SetUiImage(Entity, image.Value, region);
    }

    /// <summary>Draws no image in it: Bevy's transparent one, as an element given none draws.</summary>
    /// <exception cref="InvalidOperationException">It is not there.</exception>
    public void ClearImage()
    {
        ThrowIfGone();
        _ui!.World.SetUiImage(Entity, 0, null);
    }

    /// <summary>
    /// Puts it at <paramref name="at"/> from its parent's top-left, in its document's units
    /// (<see cref="GameUi.Pointer"/>'s), as its left and top, where its sheet places it absolutely: a stack carried
    /// under the pointer, a tooltip. Set over its stylesheets. Where it is already is no change.
    /// </summary>
    /// <exception cref="InvalidOperationException">It is not there.</exception>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.InvalidUiRequest"/> for a place that is no number.</exception>
    public void MoveTo(System.Numerics.Vector2 at)
    {
        ThrowIfGone();
        _ui!.World.MoveUi(Entity, at);
    }

    /// <summary>How long a text is encoded on the stack, in bytes; a longer one borrows its buffer.</summary>
    private const int StackText = 1024;

    private void ThrowIfGone()
    {
        if (!Exists)
        {
            throw new InvalidOperationException("The element is not there: its document has no element of that identity.");
        }
    }

    /// <summary>
    /// Gives it the class <paramref name="name"/>, which a stylesheet's <c>.name</c> selects, as an
    /// HTML element is given one: <c>Health.AddClass("low")</c>. A class it has already is no change.
    /// </summary>
    /// <remarks>Its other classes stay. The engine restyles it in the frame, with the sheet's transitions.</remarks>
    /// <exception cref="InvalidOperationException">It is not there.</exception>
    /// <exception cref="AbyssException">The name is no class: empty, or holding a space.</exception>
    public void AddClass(string name) => ChangeClass(name, ClassChange.Add);

    /// <summary>Takes the class <paramref name="name"/> away from it; one it has not is no change.</summary>
    /// <exception cref="InvalidOperationException">It is not there.</exception>
    /// <exception cref="AbyssException">The name is no class: empty, or holding a space.</exception>
    public void RemoveClass(string name) => ChangeClass(name, ClassChange.Remove);

    /// <summary>Gives it the class <paramref name="name"/> where it has it not, takes it away where it has, and says whether it has it now.</summary>
    /// <exception cref="InvalidOperationException">It is not there.</exception>
    /// <exception cref="AbyssException">The name is no class: empty, or holding a space.</exception>
    public bool ToggleClass(string name) => ChangeClass(name, ClassChange.Toggle);

    /// <summary>Gives it the class <paramref name="name"/> where <paramref name="on"/>, and takes it away where not: <c>Door.ToggleClass("open", isOpen)</c>.</summary>
    /// <exception cref="InvalidOperationException">It is not there.</exception>
    /// <exception cref="AbyssException">The name is no class: empty, or holding a space.</exception>
    public void ToggleClass(string name, bool on) => ChangeClass(name, on ? ClassChange.Add : ClassChange.Remove);

    /// <summary>
    /// Whether it has the class <paramref name="name"/>, its own or one the engine gives it as its state
    /// is - <c>rtl</c> and <c>touch</c> on a document's top, <c>open</c> on an open dropdown; an element
    /// that is not there has none.
    /// </summary>
    /// <exception cref="AbyssException">The name is no class: empty, or holding a space.</exception>
    public bool HasClass(string name) => Exists && ChangeClass(name, ClassChange.Has);

    /// <summary>How long a class's name is encoded on the stack, in bytes; a longer one borrows its buffer.</summary>
    private const int StackClass = 256;

    private bool ChangeClass(string name, ClassChange change)
    {
        ArgumentNullException.ThrowIfNull(name);
        ThrowIfGone();
        int most = Encoding.UTF8.GetMaxByteCount(name.Length);
        byte[]? rented = null;
        Span<byte> utf8 = most <= StackClass ? stackalloc byte[StackClass] : (rented = ArrayPool<byte>.Shared.Rent(most));
        try
        {
            int length = Encoding.UTF8.GetBytes(name, utf8);
            return _ui!.World.ChangeUiClass(Entity, utf8[..length], change);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    /// <summary>
    /// Makes an instance of the UI document whose class is <typeparamref name="T"/> under this element, after what
    /// is in it: a template, a card in a panel of cards, part of this document from then on, and its class,
    /// given back, hearing its elements. Shown at once where its document has loaded, else once it has.
    /// </summary>
    /// <typeparam name="T">The template's class, which the build makes of its document.</typeparam>
    /// <exception cref="InvalidOperationException">
    /// This element is not there, nor part of a document shown; or <typeparamref name="T"/> is no
    /// UI document's class.
    /// </exception>
    public T Add<T>()
        where T : UiView
    {
        ThrowIfGone();
        return _ui!.Add<T>(this);
    }

    /// <summary>The template instances made under this element, in the order they were made; see <see cref="Add{T}"/>.</summary>
    public IReadOnlyList<UiView> Items => Exists ? _ui!.ItemsUnder(Entity) : [];

    /// <summary>Takes every template instance made under this element away, each class told it is hidden.</summary>
    public void Clear()
    {
        if (Exists)
        {
            _ui!.ClearUnder(Entity);
        }
    }

    /// <summary>
    /// Binds a slider to what the game holds: moved to what <paramref name="read"/> says, between
    /// frames, where it says otherwise; and, given <paramref name="write"/>, each value the player
    /// moves it to written - <c>Volume.Bind(() =&gt; audio.Volume, value =&gt; audio.Volume = value)</c>.
    /// A setting <see cref="Preferences.Use{T}"/> gave is saved as the slider is let go of.
    /// </summary>
    /// <remarks>
    /// One binding an element: binding it again lets go of the one before. A binding goes with its
    /// document, or with <see cref="Unbind"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">It is not there, is part of no document shown, or is no slider.</exception>
    public void Bind(Func<float> read, Action<float>? write = null)
    {
        ArgumentNullException.ThrowIfNull(read);
        Holding(UiValueKind.Slider, "slider");
        _ui!.Bind(new SliderBinding(this, read, write));
    }

    /// <summary>
    /// Binds a dropdown to what the game holds: its option at the place <paramref name="read"/> says
    /// picked where it says otherwise, and, given <paramref name="write"/>, the place of each option
    /// the player picks written - <c>Quality.Bind(() =&gt; settings.Quality, picked =&gt; settings.Quality = picked)</c>,
    /// saved as it is picked where it is a setting <see cref="Preferences.Use{T}"/> gave. A slider is
    /// bound to a whole number as to any number, its value rounded as it is written.
    /// </summary>
    /// <remarks>As <see cref="Bind(Func{float}, Action{float}?)"/>.</remarks>
    /// <exception cref="InvalidOperationException">It is not there, is part of no document shown, or is neither a dropdown nor a slider.</exception>
    public void Bind(Func<int> read, Action<int>? write = null)
    {
        ArgumentNullException.ThrowIfNull(read);
        ThrowIfGone();
        switch (_ui!.World.UiValue(Entity).Kind)
        {
            case UiValueKind.Dropdown:
                _ui!.Bind(new DropdownBinding(this, read, write));
                break;
            case UiValueKind.Slider:
                _ui!.Bind(new SliderBinding(this, () => read(), write is null ? null : value => write((int)MathF.Round(value))));
                break;
            default:
                throw new InvalidOperationException("The element is neither a dropdown nor a slider: a whole number is bound to the one's pick or the other's value.");
        }
    }

    /// <summary>
    /// Binds a toggle to what the game holds: turned to what <paramref name="read"/> says where it
    /// says otherwise, and, given <paramref name="write"/>, what the player turns it to written - saved
    /// as it is turned, where it is a setting <see cref="Preferences.Use{T}"/> gave.
    /// </summary>
    /// <remarks>As <see cref="Bind(Func{float}, Action{float}?)"/>.</remarks>
    /// <exception cref="InvalidOperationException">It is not there, is part of no document shown, or is no toggle.</exception>
    public void Bind(Func<bool> read, Action<bool>? write = null)
    {
        ArgumentNullException.ThrowIfNull(read);
        Holding(UiValueKind.Toggle, "toggle");
        _ui!.Bind(new ToggleBinding(this, read, write));
    }

    /// <summary>
    /// Binds its text to what the game holds: a label's - <c>Score.Bind(() =&gt; $"Score: {score}")</c> -
    /// or a text field's, which, given <paramref name="write"/>, writes what the player types, a
    /// letter at a time, saved as it is typed where it is a setting <see cref="Preferences.Use{T}"/>
    /// gave.
    /// </summary>
    /// <remarks>
    /// As <see cref="Bind(Func{float}, Action{float}?)"/>. What <paramref name="read"/> gives is a
    /// string made each frame; text that changes every frame is <see cref="SetText(ref UiTextHandler)"/>'s,
    /// which makes none.
    /// </remarks>
    /// <exception cref="InvalidOperationException">It is not there, or is part of no document shown.</exception>
    public void Bind(Func<string> read, Action<string>? write = null)
    {
        ArgumentNullException.ThrowIfNull(read);
        ThrowIfGone();
        _ui!.Bind(new TextBinding(this, read, write));
    }

    /// <summary>
    /// Binds this element to a list: one instance of <typeparamref name="TView"/>'s document under it for each item,
    /// in order, each shown its item by <paramref name="show"/>: <c>Cards.Bind(items, (ItemCard card, Item item) =&gt; card.Show(item))</c>.
    /// Compared between frames: an item added gets a card, one taken out loses it, and the cards follow its order.
    /// </summary>
    /// <remarks>
    /// Items are told apart as their type tells two apart, alike ones by order; a card taken away while its item
    /// is listed is made again. Otherwise as <see cref="Bind(Func{float}, Action{float}?)"/>; unbound, the cards stay.
    /// </remarks>
    /// <typeparam name="TView">The template's class, which the build makes of its document.</typeparam>
    /// <typeparam name="TItem">What the list holds.</typeparam>
    /// <exception cref="InvalidOperationException">
    /// It is not there, or is part of no document shown; or <typeparamref name="TView"/> is no UI
    /// document's class.
    /// </exception>
    public void Bind<TView, TItem>(IReadOnlyList<TItem> items, Action<TView, TItem> show)
        where TView : UiView
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(show);
        ThrowIfGone();
        if (!_ui!.IsTemplate(typeof(TView)))
        {
            throw new InvalidOperationException($"{typeof(TView).Name} is no UI document's class: a template's is written by the build of its .ui file.");
        }

        _ui!.Bind(new ListBinding<TView, TItem>(_ui, this, items, show));
    }

    /// <summary>Lets go of its binding, leaving it as it is; whether it had one.</summary>
    public bool Unbind() => Exists && _ui!.Unbind(Entity);

    /// <summary>Refuses an element that is not there, or holds no value of <paramref name="kind"/>.</summary>
    private void Holding(UiValueKind kind, string what)
    {
        ThrowIfGone();
        if (_ui!.World.UiValue(Entity).Kind != kind)
        {
            throw new InvalidOperationException($"The element is no {what}: a {what}'s value is bound to it.");
        }
    }

    /// <summary>Whether it was clicked since the frame before: asked from a system as a key is.</summary>
    public bool WasClicked => Exists && _ui!.WasClicked(Entity);

    /// <summary>Whether it was pressed down by the mouse since the frame before, let go of or not: asked from a system as a key is.</summary>
    public bool WasPressed => Exists && _ui!.WasPressed(Entity);

    /// <summary>Whether it has the interface's focus: what the keyboard and the gamepad press.</summary>
    public bool Focused => Exists && _ui!.World.UiFocus(0) == Entity;

    /// <summary>
    /// Whether it is on, for a toggle: set, it is turned on or off, and its class is not told - the
    /// code setting it knows. False for what is no toggle, which setting leaves as it is.
    /// </summary>
    /// <exception cref="InvalidOperationException">It is not there, as it is set.</exception>
    public bool Checked
    {
        get => Exists && _ui!.World.UiValue(Entity) is (UiValueKind.Toggle, not 0f);
        set
        {
            ThrowIfGone();
            _ui!.World.SetUiValue(Entity, value ? 1f : 0f);
        }
    }

    /// <summary>
    /// A slider's value: set, it is moved there, kept in its range, and its class is not told - the
    /// code setting it knows. Zero for what is no slider, which setting leaves as it is.
    /// </summary>
    /// <exception cref="InvalidOperationException">It is not there, as it is set.</exception>
    public float Value
    {
        get => Exists && _ui!.World.UiValue(Entity) is (UiValueKind.Slider, float value) ? value : 0f;
        set
        {
            ThrowIfGone();
            _ui!.World.SetUiValue(Entity, value);
        }
    }

    /// <summary>
    /// A dropdown's picked option, by its place among its options from zero: set, that option is
    /// picked - the first for a place below zero, the last where it has fewer - and its class is not
    /// told, the code setting it knows.
    /// Zero for what is no dropdown, which setting leaves as it is.
    /// </summary>
    /// <exception cref="InvalidOperationException">It is not there, as it is set.</exception>
    public int Picked
    {
        get => Exists && _ui!.World.UiValue(Entity) is (UiValueKind.Dropdown, float value) ? (int)value : 0;
        set
        {
            ThrowIfGone();
            _ui!.World.SetUiValue(Entity, value);
        }
    }

    /// <summary>The words of a dropdown's picked option, as its label says them; empty for what is no dropdown, or has no options.</summary>
    public string PickedText
    {
        get
        {
            IReadOnlyList<string> options = Options;
            int picked = Picked;
            return picked < options.Count ? options[picked] : string.Empty;
        }
    }

    /// <summary>The words of each of a dropdown's options, in order; none for what is no dropdown.</summary>
    public IReadOnlyList<string> Options =>
        Exists && _ui!.World.UiValue(Entity).Kind == UiValueKind.Dropdown ? _ui!.World.UiDropdownOptions(Entity) : [];

    /// <summary>
    /// Gives a dropdown these options, in order: <c>Language.SetOptions(languages.Select(each =&gt; each.NativeName))</c>.
    /// Options past what it had are copies of its first, extra ones are taken away, and each loses any localized
    /// text. The option picked stays where it still is, else the last is picked.
    /// </summary>
    /// <exception cref="InvalidOperationException">It is not there, or is no dropdown.</exception>
    /// <exception cref="ArgumentException">An option holds U+001E, which ends each option's words as they cross to the engine.</exception>
    public void SetOptions(IEnumerable<string> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Holding(UiValueKind.Dropdown, "dropdown");
        _ui!.World.SetUiDropdownOptions(Entity, options);
    }

    /// <summary>Whether a dropdown's list is open; false for what is no dropdown.</summary>
    public bool IsOpen => Exists && _ui!.World.UiValue(Entity).Kind == UiValueKind.Dropdown && _ui!.World.UiDropdownOpen(Entity, 2);

    /// <summary>Opens a dropdown's list, where it opens, focus on the picked option, as a click on it would.</summary>
    /// <exception cref="InvalidOperationException">It is not there, or is no dropdown.</exception>
    public void Open()
    {
        Holding(UiValueKind.Dropdown, "dropdown");
        _ui!.World.UiDropdownOpen(Entity, 1);
    }

    /// <summary>Closes a dropdown's list as it is, nothing picked, focus back on the dropdown.</summary>
    /// <exception cref="InvalidOperationException">It is not there, or is no dropdown.</exception>
    public void Close()
    {
        Holding(UiValueKind.Dropdown, "dropdown");
        _ui!.World.UiDropdownOpen(Entity, 0);
    }

    /// <summary>Presses it as a click on it would - a button clicked, a toggle turned - heard on the next step: for a test of a game's interface.</summary>
    /// <exception cref="InvalidOperationException">It is not there.</exception>
    public void SimulateClick()
    {
        if (!Exists)
        {
            throw new InvalidOperationException("The element is not there: its document has no element of that identity.");
        }

        _ui!.World.SimulateUiClick(Entity);
    }

    /// <summary>Gives it the interface's focus, so Enter presses it where it is a button.</summary>
    /// <exception cref="InvalidOperationException">It is not there.</exception>
    public void Focus()
    {
        if (!Exists)
        {
            throw new InvalidOperationException("The element is not there: its document has no element of that identity.");
        }

        _ui!.World.UiFocus(Entity);
    }
}

/// <summary>
/// What <see cref="UiElement.SetText(ref UiTextHandler)"/> is given in place of a string: an
/// interpolated string's pieces, written into a buffer it borrows as the compiler hands them over.
/// </summary>
/// <remarks>
/// Written by the compiler, never by hand: <c>element.SetText($"Score: {score}")</c>. A value that
/// formats itself into a span - every number, a <see cref="DateTime"/>, a <see cref="Guid"/> - is
/// written straight into the buffer, in its format and the current culture, as a string's
/// interpolation writes it; anything else is written as its <c>ToString</c> says.
/// </remarks>
[InterpolatedStringHandler]
public ref struct UiTextHandler
{
    private char[] _buffer;
    private int _written;

    /// <summary>Borrows a buffer as big as the pieces are likely to need; called by the compiler.</summary>
    /// <param name="literalLength">How long the text written between the holes is.</param>
    /// <param name="formattedCount">How many holes there are.</param>
    public UiTextHandler(int literalLength, int formattedCount)
    {
        _buffer = ArrayPool<char>.Shared.Rent(Math.Max(literalLength + (formattedCount * 16), 32));
        _written = 0;
    }

    /// <summary>What has been written.</summary>
    internal readonly ReadOnlySpan<char> Written => _buffer.AsSpan(0, _written);

    /// <summary>Writes text between the holes.</summary>
    public void AppendLiteral(string value) => AppendFormatted(value.AsSpan());

    /// <summary>Writes text.</summary>
    public void AppendFormatted(scoped ReadOnlySpan<char> value)
    {
        Room(value.Length);
        value.CopyTo(_buffer.AsSpan(_written));
        _written += value.Length;
    }

    /// <summary>Writes text, padded to <paramref name="alignment"/> characters: on the left where it is positive.</summary>
    public void AppendFormatted(scoped ReadOnlySpan<char> value, int alignment = 0, string? format = null)
    {
        _ = format;
        int start = _written;
        AppendFormatted(value);
        Align(start, alignment);
    }

    /// <summary>Writes text.</summary>
    public void AppendFormatted(string? value) => AppendFormatted(value.AsSpan());

    /// <summary>Writes text, padded to <paramref name="alignment"/> characters: on the left where it is positive.</summary>
    public void AppendFormatted(string? value, int alignment = 0, string? format = null) => AppendFormatted(value.AsSpan(), alignment, format);

    /// <summary>Writes a value.</summary>
    public void AppendFormatted<T>(T value) => AppendFormatted(value, null);

    /// <summary>
    /// Writes a value in <paramref name="format"/>: <c>{seconds:F1}</c>. A number is read where it lies, never boxed,
    /// even unoptimized; anything else that formats into a span is asked as the runtime's handler asks.
    /// </summary>
    public void AppendFormatted<T>(T value, string? format)
    {
        if (typeof(T) == typeof(int))
        {
            Write(Unsafe.As<T, int>(ref value), format);
            return;
        }

        if (typeof(T) == typeof(float))
        {
            Write(Unsafe.As<T, float>(ref value), format);
            return;
        }

        if (typeof(T) == typeof(double))
        {
            Write(Unsafe.As<T, double>(ref value), format);
            return;
        }

        if (typeof(T) == typeof(long))
        {
            Write(Unsafe.As<T, long>(ref value), format);
            return;
        }

        if (typeof(T) == typeof(uint))
        {
            Write(Unsafe.As<T, uint>(ref value), format);
            return;
        }

        if (typeof(T) == typeof(ulong))
        {
            Write(Unsafe.As<T, ulong>(ref value), format);
            return;
        }

        if (typeof(T) == typeof(short))
        {
            Write(Unsafe.As<T, short>(ref value), format);
            return;
        }

        if (typeof(T) == typeof(ushort))
        {
            Write(Unsafe.As<T, ushort>(ref value), format);
            return;
        }

        if (typeof(T) == typeof(byte))
        {
            Write(Unsafe.As<T, byte>(ref value), format);
            return;
        }

        if (typeof(T) == typeof(sbyte))
        {
            Write(Unsafe.As<T, sbyte>(ref value), format);
            return;
        }

        if (typeof(T) == typeof(decimal))
        {
            Write(Unsafe.As<T, decimal>(ref value), format);
            return;
        }

        if (typeof(T) == typeof(char))
        {
            Write(Unsafe.As<T, char>(ref value), format);
            return;
        }

        // As the runtime's own handler does: for a value type, the test and the call through the
        // interface are a constrained call once optimized for it, and nothing is boxed.
        if (value is ISpanFormattable)
        {
            int written;
            while (!((ISpanFormattable)value).TryFormat(_buffer.AsSpan(_written), out written, format, null))
            {
                Room(_buffer.Length - _written + 1);
            }

            _written += written;
            return;
        }

        string? text = value is IFormattable formattable ? formattable.ToString(format, null) : value?.ToString();
        AppendFormatted(text.AsSpan());
    }

    /// <summary>Writes a value padded to <paramref name="alignment"/> characters: on the left where it is positive.</summary>
    public void AppendFormatted<T>(T value, int alignment) => AppendFormatted(value, alignment, null);

    /// <summary>Writes a value in <paramref name="format"/>, padded to <paramref name="alignment"/> characters: on the left where it is positive.</summary>
    public void AppendFormatted<T>(T value, int alignment, string? format)
    {
        int start = _written;
        AppendFormatted(value, format);
        Align(start, alignment);
    }

    /// <summary>Writes a value that formats itself into a span, called on it as the value it is: nothing is boxed.</summary>
    private void Write<TValue>(TValue value, string? format)
        where TValue : ISpanFormattable
    {
        int written;
        while (!value.TryFormat(_buffer.AsSpan(_written), out written, format, null))
        {
            Room(_buffer.Length - _written + 1);
        }

        _written += written;
    }

    /// <summary>Gives the buffer back: once the text is given to the element.</summary>
    internal void Free()
    {
        char[] buffer = _buffer;
        this = default;
        if (buffer is not null)
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    /// <summary>Pads what was written from <paramref name="start"/> to as many characters as <paramref name="alignment"/> says, as <c>string.Format</c> does.</summary>
    private void Align(int start, int alignment)
    {
        int width = Math.Abs(alignment);
        int length = _written - start;
        if (length >= width)
        {
            return;
        }

        int padding = width - length;
        Room(padding);
        Span<char> buffer = _buffer.AsSpan();
        if (alignment > 0)
        {
            buffer.Slice(start, length).CopyTo(buffer[(start + padding)..]);
            buffer.Slice(start, padding).Fill(' ');
        }
        else
        {
            buffer.Slice(_written, padding).Fill(' ');
        }

        _written += padding;
    }

    /// <summary>Makes room for <paramref name="more"/> characters, borrowing a bigger buffer where there is not.</summary>
    private void Room(int more)
    {
        if (_written + more <= _buffer.Length)
        {
            return;
        }

        char[] bigger = ArrayPool<char>.Shared.Rent(Math.Max(_buffer.Length * 2, _written + more));
        _buffer.AsSpan(0, _written).CopyTo(bigger);
        ArrayPool<char>.Shared.Return(_buffer);
        _buffer = bigger;
    }
}

/// <summary>
/// A UI document's class, half written by the build from the document: its elements by name, and a
/// <c>partial void</c> for each thing each can do, which the game's half fills in:
/// <c>partial void OnNewGameClicked() =&gt; StartGame();</c>.
/// </summary>
/// <remarks>
/// One is made for each document shown and dropped as it goes. Its code runs between frames on the engine
/// thread, so it may spawn, load and await; an await pending when the game stops never comes back. A
/// misspelt handler, or one whose element was renamed, is a compile error.
/// </remarks>
public abstract class UiView
{
    private GameUi? _ui;
    private Dictionary<ulong, UiElement> _elements = [];
    private UiElement _root = UiElement.None;
    private bool _shown;

    /// <summary>The world the document is shown in.</summary>
    /// <exception cref="InvalidOperationException">The document is not shown yet.</exception>
    public World World => _ui?.World ?? throw new InvalidOperationException("The document is not shown yet.");

    /// <summary>The entity at the top of the document shown.</summary>
    public ulong Root { get; private set; }

    /// <summary>The entity that shows it: the one its UI Document is on.</summary>
    public ulong Owner { get; private set; }

    /// <summary>Whether it is shown: attached to its elements, and not taken away since.</summary>
    public bool IsShown => _ui is not null && _shown;

    /// <summary>
    /// Takes this template's instance away, its class told it is hidden, and every instance made in
    /// it with it. Whether it was one: a document a UI Document shows goes as its UI Document does.
    /// </summary>
    public bool Remove() => _ui is { } ui && ui.Remove(this);

    /// <summary>The identity the document gave its top element: written by the build.</summary>
    protected virtual ulong RootId => 0;

    /// <summary>The identity the document gave its top element, as what shows it reads it.</summary>
    internal ulong TopId => RootId;

    /// <summary>
    /// The class of the template placed in the document as the element it gave the identity
    /// <paramref name="id"/>, made for it as the document is shown: written by the build.
    /// </summary>
    /// <exception cref="InvalidOperationException">None is shown there: the document is not shown, or not as the game plays.</exception>
    protected T Template<T>(ulong id)
        where T : UiView =>
        _ui?.PlacedAt(Element(id).Entity) as T
        ?? throw new InvalidOperationException($"No {typeof(T).Name} is shown there: the document is not shown, or not as the game plays.");

    /// <summary>The element the document gave the identity <paramref name="id"/>; none where it has no such element.</summary>
    protected UiElement Element(ulong id)
    {
        // The top of an instance carries the instance's mark rather than its identity in the document.
        if (id != 0 && id == RootId)
        {
            return _root;
        }

        return _elements.GetValueOrDefault(id, UiElement.None);
    }

    /// <summary>Hears what an element did; written by the build.</summary>
    /// <param name="element">The identity the document gave the element.</param>
    /// <param name="kind">What it did.</param>
    /// <param name="value">A value it carries: zero for a click.</param>
    protected internal virtual void Dispatch(ulong element, UiEventKind kind, float value)
    {
    }

    /// <summary>The document was shown; written by the build.</summary>
    protected internal virtual void Shown()
    {
    }

    /// <summary>The document goes; written by the build.</summary>
    protected internal virtual void Hidden()
    {
    }

    internal void Attach(GameUi ui, ulong root, ulong owner, IReadOnlyDictionary<ulong, ulong> elements)
    {
        _ui = ui;
        Root = root;
        Owner = owner;
        _root = new UiElement(ui, root);
        _elements = elements.ToDictionary(element => element.Key, element => new UiElement(ui, element.Value));
        _shown = true;
    }

    /// <summary>Takes it from its elements, as it goes: what it finds of them after is none.</summary>
    internal void Detach()
    {
        _shown = false;
        _root = UiElement.None;
        _elements = [];
    }
}

/// <summary>
/// A game's interface as it plays: the documents its UI Documents show, each given the class the build made
/// of it, and what their elements do, heard; see <see cref="World.Ui"/>.
/// </summary>
/// <remarks>
/// Between frames every UI Document is looked at: a document not shown yet is loaded as a prefab is and
/// shown apart from the scene, one whose UI Document is gone or names another goes, and what elements did
/// is heard in order (the class's handlers, <see cref="UiElement.WasClicked"/>). All go as the game stops.
/// A template placed in a document gets its own class, made first, hearing its own elements.
/// </remarks>
public sealed unsafe class GameUi
{
    private const string LogSource = "ui";

    private readonly Dictionary<AssetGuid, Func<UiView>> _classes = [];
    private readonly Dictionary<Type, AssetGuid> _documents = [];
    private readonly Dictionary<AssetGuid, PrefabId> _loaded = [];
    private readonly Dictionary<ulong, Shown> _shown = [];
    private readonly List<Instance> _instances = [];
    private readonly Dictionary<ulong, (Held Holder, ulong Id)> _byEntity = [];
    private readonly Dictionary<ulong, UiBinding> _bindings = [];
    private readonly HashSet<ulong> _clicked = [];
    private readonly HashSet<ulong> _pressed = [];

    /// <summary>Whether the world has no interface at all: one with no assets, which shows nothing.</summary>
    private bool _none;

    internal GameUi(World world) => World = world;

    /// <summary>The world it is the interface of.</summary>
    public World World { get; }

    /// <summary>How many documents are shown.</summary>
    public int ShownCount => _shown.Values.Count(shown => shown.View is not null || shown.Attached);

    /// <summary>
    /// Whether the game is on a touch screen: every document's top has the class <c>touch</c> while it is, so a
    /// sheet can make what a finger presses bigger (<c>.touch .button { padding: 16px; }</c>), and a dropdown set to
    /// suit the screen opens in the middle. The platform's at first; set, the game's.
    /// </summary>
    public bool Touch
    {
        get => World.UiTouch(2);
        set => World.UiTouch(value ? 1u : 0u);
    }

    /// <summary>
    /// Mirrors interface the game built in code, a node and what is under it, while the game reads right to
    /// left, as a document is: laid out right to left, left and right swapped in position, margins and
    /// paddings, text aligned the other way; borders and corners stay as drawn. Given back as the language
    /// reads left to right, except what code set since. A document needs none.
    /// </summary>
    /// <param name="entity">A node of the interface the game spawned.</param>
    /// <param name="mirrored">Whether to mirror it; false to stop.</param>
    /// <exception cref="AbyssException">The entity is gone, or is no node of an interface.</exception>
    public void Mirror(ulong entity, bool mirrored = true) => World.UiMirror(entity, mirrored);

    /// <summary>
    /// Says which class to make for the document of identity <paramref name="document"/> as it is
    /// shown: what the build writes into a game for each of its documents.
    /// </summary>
    public void Register(AssetGuid document, Func<UiView> make)
    {
        ArgumentNullException.ThrowIfNull(make);
        _classes[document] = make;
    }

    /// <summary>
    /// Says which class to make for the document of identity <paramref name="document"/> as it is
    /// shown, or as an instance of it is made under an element (<see cref="UiElement.Add{T}"/>), by
    /// its type: what the build writes into a game for each of its documents. The document is loaded
    /// then, so an instance of it made as the game plays is shown at once.
    /// </summary>
    public void Register<T>(AssetGuid document, Func<T> make)
        where T : UiView
    {
        ArgumentNullException.ThrowIfNull(make);
        Register(document, (Func<UiView>)(() => make()));

        // The class of a build the game's scripts were loaded again in place of is let go of, so
        // the build it was in can be unloaded.
        foreach (Type stale in _documents.Where(each => each.Value == document && each.Key != typeof(T)).Select(each => each.Key).ToArray())
        {
            _documents.Remove(stale);
        }

        _documents[typeof(T)] = document;
        Preload(document);
    }

    /// <summary>The element <paramref name="entity"/> is, to be read and changed as a document's class reads and changes its own: one of a document's, found by a query or kept from before.</summary>
    public UiElement ElementOf(ulong entity) => new(this, entity);

    /// <summary>Whether a class is made for the document of identity <paramref name="document"/> as it is shown; see <see cref="Register"/>.</summary>
    public bool HasClassFor(AssetGuid document) => _classes.ContainsKey(document);

    /// <summary>The class shown for the document <typeparamref name="T"/>, where one is: the first, where several are.</summary>
    public T? Find<T>()
        where T : UiView => _shown.Values.Select(shown => shown.View).OfType<T>().FirstOrDefault();

    /// <summary>
    /// The class shown for the document <typeparamref name="T"/> by the UI Document of the entity
    /// <paramref name="owner"/>, or the document opened as <paramref name="owner"/>; null where it
    /// shows another document, or none yet.
    /// </summary>
    public T? Find<T>(ulong owner)
        where T : UiView => _shown.TryGetValue(owner, out Shown? shown) ? shown.View as T : null;

    /// <summary>
    /// Where the pointer is over the game's picture, in its documents' units - the reference
    /// resolution's - so an element moved there (<see cref="UiElement.MoveTo"/>) is under it; null
    /// while the mouse is not the game's or is off its picture.
    /// </summary>
    public System.Numerics.Vector2? Pointer => _none ? null : World.UiPointer();

    /// <summary>
    /// Shows the document of identity <paramref name="document"/> as the game plays, on an entity of its own, as a
    /// UI Document shows one: drawn by the game's last camera above lower <paramref name="sortOrder"/>s, and where
    /// <paramref name="modal"/>, holding the game (only the UI input map on, focus kept in it, Cancel its class's
    /// <c>OnCancel</c>): an inventory, a pause menu. Shown from the next frame; <see cref="Close"/> takes it away.
    /// </summary>
    /// <returns>The entity that shows it.</returns>
    /// <exception cref="AbyssException"><see cref="AbyssStatus.InvalidUiRequest"/> for <see cref="AssetGuid.None"/>.</exception>
    public ulong Open(AssetGuid document, bool modal = false, int sortOrder = 0) => World.OpenUi(document, modal, sortOrder);

    /// <summary>Shows the document whose class is <typeparamref name="T"/>; see <see cref="Open(AssetGuid, bool, int)"/>.</summary>
    /// <exception cref="InvalidOperationException">No document's class is <typeparamref name="T"/>: the build registers each document's.</exception>
    public ulong Open<T>(bool modal = false, int sortOrder = 0)
        where T : UiView =>
        _documents.TryGetValue(typeof(T), out AssetGuid document)
            ? Open(document, modal, sortOrder)
            : throw new InvalidOperationException($"{typeof(T).Name} is no document's class: a document's is registered by the game's build.");

    /// <summary>
    /// Takes away a document <see cref="Open(AssetGuid, bool, int)"/> showed, by the entity it gave:
    /// the entity goes, and with it the document, its class hearing <c>OnHidden</c>. Nothing for an
    /// entity that is gone already.
    /// </summary>
    public void Close(ulong owner)
    {
        if (owner == 0)
        {
            return;
        }

        CommandBuffer commands = World.CreateCommandBuffer();
        commands.Despawn(owner);
        World.Apply(commands);
    }

    /// <summary>The panel in the world keys and a gamepad are in, as its entity; zero for none. See <see cref="Engage"/>.</summary>
    public ulong Engaged => World.UiEngage(0);

    /// <summary>
    /// The panel in the world in front of the player, as its entity, zero for none: the one the
    /// middle of the screen looks at, or else the one seen whose middle is drawn nearest it, facing
    /// the camera and not hidden. The one Submit engages, and one a game can say it can be used.
    /// </summary>
    public ulong PanelInFront => World.UiPanelInFront();

    /// <summary>
    /// Engages the panel in the world <paramref name="panel"/>, as Submit with nothing focused engages the one in
    /// front: its first element that can have focus (one ticked Focus First, else the first) given it, the UI
    /// map on and the game's others off, until Cancel or <see cref="Release"/>. For using what the player walked up
    /// to by an action of the game's own.
    /// </summary>
    /// <returns>
    /// Whether it is engaged: not where it is no panel showing a document with an element that can
    /// have focus, nor while a modal document is shown.
    /// </returns>
    public bool Engage(ulong panel) => panel != 0 && World.UiEngage(panel) == panel;

    /// <summary>
    /// Lets go of the panel engaged, as Cancel does but for its document hearing it: focus given back
    /// to what had it before, and the game's maps as they were. Whether one was engaged.
    /// </summary>
    public bool Release() => World.UiRelease();

    internal bool WasClicked(ulong entity) => _clicked.Contains(entity);

    internal bool WasPressed(ulong entity) => _pressed.Contains(entity);

    /// <summary>Whether <paramref name="type"/> is a UI document's class, an instance of whose document an element can be given; see <see cref="Register{T}"/>.</summary>
    internal bool IsTemplate(Type type) => _documents.TryGetValue(type, out AssetGuid document) && _classes.ContainsKey(document);

    /// <summary>Whether the document of identity <paramref name="document"/> is loaded and held for its class, as <see cref="Register{T}"/> loads it.</summary>
    internal bool HoldsLoaded(AssetGuid document) => _loaded.ContainsKey(document);

    /// <summary>Shows what is wanted, takes away what is not and hears what the elements did: one frame of the game's.</summary>
    internal void Step()
    {
        if (_none)
        {
            return;
        }

        try
        {
            Show();
        }
        catch (AbyssException refused) when (refused.Status == AbyssStatus.AssetsNotEnabled)
        {
            _none = true;
            return;
        }

        // A preview hears nothing: what was said of it is let go of.
        if (World.GameMode == GameMode.Editing)
        {
            _ = World.UiEvents();
            _clicked.Clear();
            _pressed.Clear();
            return;
        }

        Hear();
        Poll();
    }

    /// <summary>Binds an element, letting go of the binding it had, and shows it as what it is bound to says at once.</summary>
    internal void Bind(UiBinding binding)
    {
        ulong entity = binding.Element.Entity;
        if (!_byEntity.ContainsKey(entity))
        {
            throw new InvalidOperationException("The element is part of no document shown: what is bound is an element of one.");
        }

        Unbind(entity);
        _bindings[entity] = binding;
        try
        {
            binding.Poll();
        }
        catch
        {
            Unbind(entity);
            throw;
        }
    }

    /// <summary>Lets go of the binding of <paramref name="entity"/>; whether it had one.</summary>
    internal bool Unbind(ulong entity)
    {
        if (!_bindings.Remove(entity, out UiBinding? was))
        {
            return false;
        }

        was.Gone = true;
        return true;
    }

    /// <summary>Brings each bound element to what it is bound to, where that says otherwise: once a frame, after what the elements did is heard.</summary>
    private void Poll()
    {
        if (_bindings.Count == 0)
        {
            return;
        }

        // What a binding does may take away a card bound itself, so the bindings are read as they were.
        foreach (UiBinding binding in _bindings.Values.ToArray())
        {
            if (binding.Gone)
            {
                continue;
            }

            try
            {
                binding.Poll();
            }
            catch (Exception failed)
            {
                Log.Write(LogSeverity.Error, LogSource, $"a binding of the element {binding.Element.Entity} failed as it was read: {failed}");
            }
        }
    }

    /// <summary>Puts the top of <paramref name="view"/>'s instance last under <paramref name="under"/>: a bound list's cards put in its order.</summary>
    internal void PutLast(UiView view, ulong under)
    {
        if (_instances.Find(instance => instance.View == view) is not { } instance)
        {
            return;
        }

        try
        {
            World.Place(instance.Root, under, 0, keepWorld: false);
        }
        catch (AbyssException)
        {
            // Not built yet: built after what is under the element, as it is made.
        }
    }

    /// <summary>
    /// Shows every document afresh, from its file as it is now: each taken away, its class told it is
    /// hidden, and built again in the next frame. What the editor does as a document's file is written
    /// while the game is not playing, so its preview is what was saved.
    /// </summary>
    public void ShowAgain() => End(despawn: true);

    /// <summary>
    /// Shows every document of identity <paramref name="document"/> afresh from its file as it is now, the others as
    /// they are: taken away, its class told, and built again next frame with a new class. What the editor does
    /// as a document's file is written; what was typed into it, or its class kept, is gone.
    /// </summary>
    public void ShowAgain(AssetGuid document)
    {
        // And every document a template of it is placed in, as the game shows it: in its file, or in
        // an instance made in it.
        var again = new HashSet<AssetGuid> { document };
        foreach (Shown shown in _shown.Values.ToArray())
        {
            Instance[] made = [.. _instances.Where(instance => instance.Host == shown && instance.Placed.Exists(placed => placed.Document == document))];
            if (shown.Document != document && !shown.Placed.Exists(placed => placed.Document == document) && made.Length == 0)
            {
                continue;
            }

            again.Add(shown.Document);
            again.UnionWith(made.Select(instance => instance.Document));
            Drop(shown, despawn: true);
            _shown.Remove(shown.Owner);
        }

        // Loaded again, so what is made of it from now on is the file as it is now.
        foreach (AssetGuid each in again)
        {
            if (_loaded.Remove(each, out PrefabId held))
            {
                World.Release(held);
                Preload(each);
            }
        }
    }

    /// <summary>
    /// Lets go of every document, each class told it is hidden, and of every template the classes held
    /// loaded: the game stopped.
    /// </summary>
    /// <param name="despawn">
    /// Whether every document goes from the world too, so the editor shows each afresh as a preview;
    /// not as the world itself is disposed.
    /// </param>
    internal void End(bool despawn)
    {
        foreach (Shown shown in _shown.Values.ToArray())
        {
            Drop(shown, despawn);
        }

        // The templates are loaded again as the next play's classes are registered. Kept, they named
        // loads that Stop then forgot (SceneLoader.Forget), and a document's file written after a Stop
        // gave one back that was gone, which ended the editor.
        if (!World.LoopEnded)
        {
            foreach (PrefabId held in _loaded.Values)
            {
                World.Release(held);
            }
        }

        _loaded.Clear();

        // An instance still to be built is shown as nothing now: the world is put back, where it is
        // not gone.
        if (_shown.Count > 0 && !World.LoopEnded)
        {
            World.ExpectUiDocument(0, 0);
        }

        _shown.Clear();
        _instances.Clear();
        _byEntity.Clear();
        foreach (UiBinding binding in _bindings.Values)
        {
            binding.Gone = true;
        }

        _bindings.Clear();
        _clicked.Clear();
        _pressed.Clear();
    }

    private void Show()
    {
        UiWantedRecord[] wanted = World.UiWanted();
        var owners = new HashSet<ulong>();
        foreach (UiWantedRecord want in wanted)
        {
            owners.Add(want.Owner);
            AssetGuid document = want.Document;
            _shown.TryGetValue(want.Owner, out Shown? shown);

            // Another document named, or the one shown gone with it: let go of what was.
            if (shown is not null && (shown.Document != document || (shown.Attached && want.Root != shown.Root)))
            {
                Drop(shown, despawn: !shown.Attached);
                _shown.Remove(want.Owner);
                shown = null;
            }

            if (shown is null && document.Known)
            {
                shown = Start(want.Owner, document);
                if (shown is not null)
                {
                    _shown[want.Owner] = shown;
                }
            }

            if (shown is { Attached: false })
            {
                Attach(shown);
            }

            // A preview's class is made as the game starts to play.
            if (shown is { Attached: true, Made: false } && World.GameMode != GameMode.Editing)
            {
                Make(shown);
            }
        }

        foreach (Shown gone in _shown.Values.Where(shown => !owners.Contains(shown.Owner)).ToArray())
        {
            Drop(gone, despawn: !gone.Attached);
            _shown.Remove(gone.Owner);
        }

        foreach (Instance waiting in _instances.Where(instance => !instance.Attached).ToArray())
        {
            Attach(waiting);
        }
    }

    /// <summary>Loads a document a class is registered for and holds it, so an instance made of it is built at once; nothing in a world with no assets.</summary>
    private void Preload(AssetGuid document)
    {
        if (_none || _loaded.ContainsKey(document))
        {
            return;
        }

        try
        {
            _loaded[document] = World.LoadPrefab(document);
        }
        catch (Exception refused) when (refused is ArgumentException or InvalidOperationException or AbyssException)
        {
            // A world with no assets, or a document not in this one: made, if ever, as it is asked for.
        }
    }

    /// <summary>Makes an instance of <typeparamref name="T"/>'s document under <paramref name="under"/>; see <see cref="UiElement.Add{T}"/>.</summary>
    internal T Add<T>(UiElement under)
        where T : UiView
    {
        if (!_byEntity.TryGetValue(under.Entity, out (Held Holder, ulong Id) found))
        {
            throw new InvalidOperationException("The element is part of no document shown: a template is made under an element of one.");
        }

        if (!_documents.TryGetValue(typeof(T), out AssetGuid document) || !_classes.TryGetValue(document, out Func<UiView>? make))
        {
            throw new InvalidOperationException($"{typeof(T).Name} is no UI document's class: a template's is written by the build of its .ui file.");
        }

        Shown host = found.Holder switch
        {
            Instance instance => instance.Host,
            Shown shown => shown,
            Placed placed => placed.Host,
            _ => throw new InvalidOperationException("The element is part of no document shown."),
        };
        PrefabId prefab = World.LoadPrefab(document);
        ulong root = World.Instantiate(prefab, System.Numerics.Vector3.Zero, System.Numerics.Quaternion.Identity, under.Entity);
        var view = (T)make();
        var made = new Instance(host, under.Entity, document, prefab, root) { View = view };
        _instances.Add(made);
        Attach(made);
        return view;
    }

    /// <summary>The template instances made under <paramref name="under"/>, in the order they were made.</summary>
    internal IReadOnlyList<UiView> ItemsUnder(ulong under) =>
        [.. _instances.Where(instance => instance.Under == under).Select(instance => instance.View!)];

    /// <summary>Takes every template instance made under <paramref name="under"/> away.</summary>
    internal void ClearUnder(ulong under)
    {
        foreach (Instance instance in _instances.Where(instance => instance.Under == under).ToArray())
        {
            Take(instance, despawn: true);
        }
    }

    /// <summary>Takes the template instance whose class is <paramref name="view"/> away; whether it is one.</summary>
    internal bool Remove(UiView view)
    {
        if (_instances.Find(instance => instance.View == view) is not { } instance)
        {
            return false;
        }

        Take(instance, despawn: true);
        return true;
    }

    /// <summary>
    /// Lets go of a template's instance and of every instance made in it, each class told it is
    /// hidden: despawned, or left to go with the document it is in.
    /// </summary>
    private void Take(Instance instance, bool despawn)
    {
        if (!_instances.Remove(instance))
        {
            return;
        }

        foreach (Instance inner in _instances.Where(each => instance.Parts.Contains(each.Under)).ToArray())
        {
            Take(inner, despawn: false);
        }

        foreach (ulong part in instance.Parts)
        {
            _byEntity.Remove(part);
            Unbind(part);
        }

        if (instance.Attached)
        {
            try
            {
                instance.View!.Hidden();
            }
            catch (Exception failed)
            {
                Log.Write(LogSeverity.Error, LogSource, $"the UI document {instance.Document}'s class failed as it was hidden: {failed}");
            }

            HidePlaced(instance);
        }

        instance.View!.Detach();
        if (World.LoopEnded)
        {
            return;
        }

        if (despawn)
        {
            CommandBuffer commands = World.CreateCommandBuffer();
            commands.Despawn(instance.Root);
            World.Apply(commands);
        }

        World.Release(instance.Prefab);
    }

    /// <summary>Takes a template's instance that is built into the document it was made in, and tells its class it is shown.</summary>
    private void Attach(Instance instance)
    {
        if (World.StateOf(instance.Prefab) == AssetState.Failed)
        {
            return;
        }

        // Built once its top carries the instance's mark, or, built from a pack, the identity its
        // document gave it: a world playing from a pack registers no such mark, as its images carry
        // the identities instead, so the mark is looked for only where there is one.
        if (World.ComponentByName(nameof(SceneEntityId)) is not { } sceneId
            || !(Holds(instance.Root, sceneId) || (World.ComponentByName(nameof(PrefabInstance)) is { } mark && Holds(instance.Root, mark))))
        {
            return;
        }

        World.ShowUiTemplate(instance.Root);
        instance.Attached = true;
        Collect(instance, instance.Host, instance.Root, sceneId);
        MakePlaced(instance, instance.Host.Owner);

        // Its top carries the instance's mark rather than the identity its document gave it, which is
        // what its class hears it by.
        _byEntity[instance.Root] = (instance, instance.View!.TopId);
        try
        {
            instance.View!.Attach(this, instance.Root, instance.Host.Owner, instance.Elements);
            instance.View.Shown();
        }
        catch (Exception failed)
        {
            Log.Write(LogSeverity.Error, LogSource, $"the UI document {instance.Document}'s class failed as it was shown: {failed}");
        }
    }

    /// <summary>Starts loading a document and asks for its instance.</summary>
    private Shown? Start(ulong owner, AssetGuid document)
    {
        try
        {
            PrefabId prefab = World.LoadPrefab(document);
            ulong root = World.Instantiate(prefab, System.Numerics.Vector3.Zero, System.Numerics.Quaternion.Identity);

            // Shown by the engine in the frame it is built, before it is drawn as anything else.
            World.ExpectUiDocument(root, owner);
            return new Shown(owner, document, prefab, root);
        }
        catch (Exception refused) when (refused is ArgumentException or InvalidOperationException or AbyssException)
        {
            Log.Write(LogSeverity.Warning, LogSource, $"the UI document {document} could not be shown: {refused.Message}");
            return null;
        }
    }

    /// <summary>Shows a document whose instance is built, and makes its class.</summary>
    private void Attach(Shown shown)
    {
        if (World.StateOf(shown.Prefab) == AssetState.Failed)
        {
            return;
        }

        // Built once its top carries the instance's mark, or, built from a pack, the identity the
        // document gave it; what is under it carries the identities the document gave its elements.
        if (World.ComponentByName(nameof(SceneEntityId)) is not { } sceneId
            || !(Holds(shown.Root, sceneId) || (World.ComponentByName(nameof(PrefabInstance)) is { } instance && Holds(shown.Root, instance))))
        {
            return;
        }

        World.ShowUiDocument(shown.Root, shown.Owner);
        shown.Attached = true;
        Collect(shown, shown, shown.Root, sceneId);
    }

    /// <summary>
    /// Finds the elements of the document or instance <paramref name="holder"/> under
    /// <paramref name="root"/> by the identities their documents gave them, each heard by what holds
    /// it: the holder, or a template placed in it as its file has it, which holds what is under its
    /// top. The top of one is the holder's element, by the identity the holder's file gave it.
    /// </summary>
    private void Collect(Held holder, Shown host, ulong root, ComponentId sceneId)
    {
        // Marked as a template a prefab's file placed; or, of a document read out of a pack, which is
        // its own file, as an instance.
        ComponentId? template = World.ComponentByName(nameof(UiTemplate));
        ComponentId? instance = World.ComponentByName(nameof(PrefabInstance));
        var inside = new Dictionary<ulong, Held> { [root] = holder };
        Span<byte> bytes = stackalloc byte[16];
        foreach (ulong part in World.UiParts(root))
        {
            Held owner = part != root && World.ParentOf(part) is ulong parent && inside.TryGetValue(parent, out Held? found) ? found : holder;
            holder.Parts.Add(part);
            if (Holds(part, sceneId))
            {
                World.ReadComponent(part, sceneId, bytes[..8]);
                ulong id = MemoryMarshal.Read<SceneEntityId>(bytes).Id;
                owner.Elements[id] = part;
                _byEntity[part] = (owner, id);
            }

            if (part == root)
            {
                continue;
            }

            AssetGuid placed = template is { } marked && Holds(part, marked) && World.ReadComponent(part, marked, bytes) > 0
                ? MemoryMarshal.Read<UiTemplate>(bytes).Document
                : instance is { } built && Holds(part, built) && World.ReadComponent(part, built, bytes) > 0
                    ? MemoryMarshal.Read<PrefabInstance>(bytes).Prefab
                    : AssetGuid.None;
            if (placed.Known)
            {
                var made = new Placed(host, placed, part);
                holder.Placed.Add(made);
                inside[part] = made;
            }
            else
            {
                inside[part] = owner;
            }
        }
    }

    /// <summary>
    /// Makes the class of each template placed in <paramref name="holder"/> whose document has one,
    /// innermost first, and tells it it is shown: what its top does is heard by it from then on.
    /// </summary>
    private void MakePlaced(Held holder, ulong owner)
    {
        for (int at = holder.Placed.Count - 1; at >= 0; at--)
        {
            Placed placed = holder.Placed[at];
            if (!_classes.TryGetValue(placed.Document, out Func<UiView>? make))
            {
                continue;
            }

            try
            {
                UiView view = make();
                view.Attach(this, placed.Root, owner, placed.Elements);
                placed.View = view;
                _byEntity[placed.Root] = (placed, view.TopId);
                view.Shown();
            }
            catch (Exception failed)
            {
                Log.Write(LogSeverity.Error, LogSource, $"the UI document {placed.Document}'s class failed as it was shown: {failed}");
            }
        }
    }

    /// <summary>Tells the class of each template placed in <paramref name="holder"/> it is hidden, outermost first.</summary>
    private void HidePlaced(Held holder)
    {
        foreach (Placed placed in holder.Placed)
        {
            if (placed.View is not { } view)
            {
                continue;
            }

            try
            {
                view.Hidden();
            }
            catch (Exception failed)
            {
                Log.Write(LogSeverity.Error, LogSource, $"the UI document {placed.Document}'s class failed as it was hidden: {failed}");
            }

            view.Detach();
        }
    }

    /// <summary>The class of the template placed with its top at <paramref name="entity"/>, made as its document is shown; null for none.</summary>
    internal UiView? PlacedAt(ulong entity) =>
        _byEntity.TryGetValue(entity, out (Held Holder, ulong Id) found) && found.Holder is Placed placed && placed.Root == entity ? placed.View : null;

    /// <summary>Makes a shown document's class, where the game has one, and tells it it is shown: once, as the game plays.</summary>
    private void Make(Shown shown)
    {
        shown.Made = true;
        if (!_classes.TryGetValue(shown.Document, out Func<UiView>? make))
        {
            MakePlaced(shown, shown.Owner);
            return;
        }

        MakePlaced(shown, shown.Owner);
        try
        {
            UiView view = make();
            view.Attach(this, shown.Root, shown.Owner, shown.Elements);
            shown.View = view;

            // Its top, built from the document's folder, carries the instance's mark rather than the
            // identity the document gave it.
            _byEntity[shown.Root] = (shown, view.TopId);
            view.Shown();
        }
        catch (Exception failed)
        {
            Log.Write(LogSeverity.Error, LogSource, $"the UI document {shown.Document}'s class failed as it was shown: {failed}");
        }
    }

    /// <summary>Whether an entity is there and carries the component.</summary>
    private bool Holds(ulong entity, ComponentId component)
    {
        try
        {
            return Array.Exists(World.ComponentsOf(entity), held => held.Value == component.Value);
        }
        catch (AbyssException)
        {
            return false;
        }
    }

    /// <summary>Lets go of a document, its class told it is hidden.</summary>
    /// <param name="shown">The document.</param>
    /// <param name="despawn">
    /// Whether its instance goes too: one not shown yet, which would otherwise be built into the scene
    /// once its prefab loaded. One shown is despawned by the engine as its UI Document goes or names
    /// another (<c>abyss_core::ui::document::place</c>), and the editor puts the world back at Stop.
    /// </param>
    private void Drop(Shown shown, bool despawn)
    {
        // The instances made in it go with it.
        foreach (Instance instance in _instances.Where(instance => instance.Host == shown).ToArray())
        {
            Take(instance, despawn: false);
        }

        foreach (ulong part in shown.Parts)
        {
            _byEntity.Remove(part);
            Unbind(part);
        }

        if (shown.View is { } view)
        {
            try
            {
                view.Hidden();
            }
            catch (Exception failed)
            {
                Log.Write(LogSeverity.Error, LogSource, $"the UI document {shown.Document}'s class failed as it was hidden: {failed}");
            }

            view.Detach();
        }

        HidePlaced(shown);

        // A world whose frame loop has ended is gone, its documents with it: the editor closed as
        // the game played. Its class told, there is nothing left to take away.
        if (World.LoopEnded)
        {
            return;
        }

        // Through a command, which cancels an instance still waiting for its prefab as well as
        // despawning a built one whole.
        if (despawn && shown.Root != 0)
        {
            World.ExpectUiDocument(shown.Root, 0);
            CommandBuffer commands = World.CreateCommandBuffer();
            commands.Despawn(shown.Root);
            World.Apply(commands);
        }

        World.Release(shown.Prefab);
    }

    private void Hear()
    {
        _clicked.Clear();
        _pressed.Clear();
        bool letGo = false;
        foreach (UiEventRecord happened in World.UiEvents())
        {
            letGo |= Route(happened.Entity, happened.Kind, happened.Value);
        }

        if (letGo)
        {
            SaveSettings();
        }
    }

    /// <summary>
    /// Hears one thing an element did, as a frame hears what the engine says: the element's binding
    /// told, then its class, and a setting it is bound to saved where it was let go of.
    /// </summary>
    internal void Heard(ulong entity, UiEventKind kind, float value)
    {
        if (Route(entity, kind, value))
        {
            SaveSettings();
        }
    }

    /// <summary>The element's binding told what it did, then its class: whether it was let go of.</summary>
    private bool Route(ulong entity, UiEventKind kind, float value)
    {
        if (kind == UiEventKind.Clicked)
        {
            _clicked.Add(entity);
        }
        else if (kind == UiEventKind.Pressed)
        {
            _pressed.Add(entity);
        }

        bool letGo = false;
        if (_bindings.TryGetValue(entity, out UiBinding? binding))
        {
            try
            {
                letGo = binding.Heard(kind, value);
            }
            catch (Exception failed)
            {
                Log.Write(LogSeverity.Error, LogSource, $"a binding of the element {entity} failed as it was written: {failed}");
            }
        }

        if (_byEntity.TryGetValue(entity, out (Held Holder, ulong Id) found) && found.Holder.View is { } view)
        {
            try
            {
                view.Dispatch(found.Id, kind, value);
            }
            catch (Exception failed)
            {
                Log.Write(LogSeverity.Error, LogSource, $"the UI document {found.Holder.Document}'s class failed as it heard an element: {failed}");
            }
        }

        return letGo;
    }

    /// <summary>Saves the settings the game shares where they changed: an element bound to one was let go of.</summary>
    private void SaveSettings()
    {
        try
        {
            World.Preferences.SaveUsed();
        }
        catch (AbyssException refused)
        {
            Log.Write(LogSeverity.Warning, LogSource, $"the player's settings could not be saved: {refused.Message}");
        }
    }

    /// <summary>
    /// What holds a class the elements it was attached to are heard by: a document shown, a template's
    /// instance made from code, or a template placed in either as its file has it.
    /// </summary>
    private abstract class Held(AssetGuid document)
    {
        public AssetGuid Document { get; } = document;

        public UiView? View { get; set; }

        /// <summary>Its elements' entities by the identities its document gave them, once attached.</summary>
        public Dictionary<ulong, ulong> Elements { get; } = [];

        /// <summary>Every entity of it, a template's placed in it included, once attached.</summary>
        public List<ulong> Parts { get; } = [];

        /// <summary>The templates placed in it as its file has it, at any depth, each before what is inside it.</summary>
        public List<Placed> Placed { get; } = [];
    }

    /// <summary>A template placed in a document's file, shown with what it is in.</summary>
    private sealed class Placed(Shown host, AssetGuid document, ulong root) : Held(document)
    {
        /// <summary>The document it is shown in: the one a UI Document shows.</summary>
        public Shown Host { get; } = host;

        public ulong Root { get; } = root;
    }

    /// <summary>A template's instance made under an element of a document shown, or on its way.</summary>
    private sealed class Instance(Shown host, ulong under, AssetGuid document, PrefabId prefab, ulong root) : Held(document)
    {
        /// <summary>The document it was made in: the one a UI Document shows, whichever instance it was made in.</summary>
        public Shown Host { get; } = host;

        /// <summary>The element it was made under.</summary>
        public ulong Under { get; } = under;

        public PrefabId Prefab { get; } = prefab;

        public ulong Root { get; } = root;

        public bool Attached { get; set; }
    }

    /// <summary>A document shown, or on its way.</summary>
    private sealed class Shown(ulong owner, AssetGuid document, PrefabId prefab, ulong root) : Held(document)
    {
        public ulong Owner { get; } = owner;

        public PrefabId Prefab { get; } = prefab;

        public ulong Root { get; } = root;

        public bool Attached { get; set; }

        /// <summary>Whether its class was made, or found to be none: as the game plays.</summary>
        public bool Made { get; set; }
    }
}

public sealed unsafe partial class World
{
    private GameUi? _ui;

    /// <summary>The game's interface as it plays: the documents its UI Documents show; see <see cref="GameUi"/>.</summary>
    public GameUi Ui => _ui ??= new GameUi(this);

    /// <summary>
    /// Lays the game's interface out for a screen <paramref name="width"/> by <paramref name="height"/>
    /// pixels big, and scales it with the screen it is drawn to from there: matching its width at
    /// <paramref name="matchHeight"/> zero, its height at one, and between them between.
    /// </summary>
    /// <param name="width">The reference screen's width.</param>
    /// <param name="height">The reference screen's height.</param>
    /// <param name="matchHeight">Zero to one.</param>
    /// <param name="scaled">Whether it is scaled at all; off, it is drawn at the window's own scale.</param>
    public void SetUiReference(float width, float height, float matchHeight = 1f, bool scaled = true)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_ui_set_reference(_handle, width, height, matchHeight, scaled ? 1u : 0u),
            nameof(AbyssFfi.abyss_ui_set_reference));
    }

    internal UiWantedRecord[] UiWanted()
    {
        ThrowIfDisposed();
        void* wanted;
        uint count;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_wanted(_handle, &wanted, &count), nameof(AbyssFfi.abyss_ui_wanted));
        return new ReadOnlySpan<UiWantedRecord>(wanted, (int)count).ToArray();
    }

    internal ulong[] UiParts(ulong root)
    {
        ThrowIfDisposed();
        ulong* parts;
        uint count;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_parts(_handle, root, &parts, &count), nameof(AbyssFfi.abyss_ui_parts));
        return new ReadOnlySpan<ulong>(parts, (int)count).ToArray();
    }

    internal UiEventRecord[] UiEvents()
    {
        ThrowIfDisposed();
        void* events;
        uint count;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_events(_handle, &events, &count), nameof(AbyssFfi.abyss_ui_events));
        return new ReadOnlySpan<UiEventRecord>(events, (int)count).ToArray();
    }

    /// <summary>Has the engine show the instance whose top is <paramref name="root"/> as <paramref name="owner"/>'s document as soon as it is built; owner zero forgets it, root zero forgets all.</summary>
    internal void ExpectUiDocument(ulong root, ulong owner)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_expect(_handle, root, owner), nameof(AbyssFfi.abyss_ui_expect));
    }

    internal void ShowUiDocument(ulong root, ulong owner)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_show(_handle, root, owner), nameof(AbyssFfi.abyss_ui_show));
        RefreshVersion();
    }

    /// <summary>Takes the template's instance built under <paramref name="root"/> into the document its parent element is part of; that document's root.</summary>
    internal ulong ShowUiTemplate(ulong root)
    {
        ThrowIfDisposed();
        ulong host;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_show_template(_handle, root, &host), nameof(AbyssFfi.abyss_ui_show_template));
        RefreshVersion();
        return host;
    }

    /// <summary>An element's text, or null where it has none.</summary>
    internal string? UiText(ulong entity)
    {
        ThrowIfDisposed();
        uint written;
        uint has;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_text(_handle, entity, null, 0, &written, &has), nameof(AbyssFfi.abyss_ui_text));
        if (has == 0)
        {
            return null;
        }

        byte[] bytes = new byte[written];
        fixed (byte* buffer = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_text(_handle, entity, buffer, written, &written, &has), nameof(AbyssFfi.abyss_ui_text));
        }

        return Encoding.UTF8.GetString(bytes);
    }

    /// <summary>Gives <paramref name="entity"/> the interface's focus, or with zero only asks; which element has it now.</summary>
    internal ulong UiFocus(ulong entity)
    {
        ThrowIfDisposed();
        ulong focused;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_focus(_handle, entity, &focused), nameof(AbyssFfi.abyss_ui_focus));
        return focused;
    }

    /// <summary>Engages the panel <paramref name="panel"/>, or with zero only asks; which panel is engaged now.</summary>
    internal ulong UiEngage(ulong panel)
    {
        ThrowIfDisposed();
        ulong engaged;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_engage(_handle, panel, &engaged), nameof(AbyssFfi.abyss_ui_engage));
        return engaged;
    }

    internal bool UiRelease()
    {
        ThrowIfDisposed();
        uint released;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_release(_handle, &released), nameof(AbyssFfi.abyss_ui_release));
        return released != 0;
    }

    internal ulong UiPanelInFront()
    {
        ThrowIfDisposed();
        ulong panel;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_panel_in_front(_handle, &panel), nameof(AbyssFfi.abyss_ui_panel_in_front));
        return panel;
    }

    internal void SimulateUiClick(ulong entity)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_simulate_click(_handle, entity), nameof(AbyssFfi.abyss_ui_simulate_click));
    }

    internal void SetUiText(ulong entity, scoped ReadOnlySpan<byte> utf8)
    {
        ThrowIfDisposed();
        fixed (byte* text = utf8)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_set_text(_handle, entity, text, (uint)utf8.Length), nameof(AbyssFfi.abyss_ui_set_text));
        }

        RefreshVersion();
    }

    internal void LocalizeUi(ulong entity, StringKey key, ReadOnlySpan<LocalizedArgument> arguments)
    {
        ThrowIfDisposed();
        byte[] packed = Abyss.Core.Localization.Packed(arguments);
        fixed (byte* given = packed)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_ui_localize(_handle, entity, key.Table.ToString(), key.Entry, key.Name ?? string.Empty, given, (ulong)packed.Length),
                nameof(AbyssFfi.abyss_ui_localize));
        }

        RefreshVersion();
    }

    internal void UnlocalizeUi(ulong entity)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_unlocalize(_handle, entity), nameof(AbyssFfi.abyss_ui_unlocalize));
        RefreshVersion();
    }

    internal void SetUiImage(ulong entity, ulong image, ImageRegion? region)
    {
        ThrowIfDisposed();
        if (region is ImageRegion asked)
        {
            float* sides = stackalloc float[4] { asked.Left, asked.Top, asked.Right, asked.Bottom };
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_set_image(_handle, entity, image, sides), nameof(AbyssFfi.abyss_ui_set_image));
        }
        else
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_set_image(_handle, entity, image, null), nameof(AbyssFfi.abyss_ui_set_image));
        }

        RefreshVersion();
    }

    internal void MoveUi(ulong entity, System.Numerics.Vector2 at)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_move(_handle, entity, at.X, at.Y), nameof(AbyssFfi.abyss_ui_move));
    }

    internal System.Numerics.Vector2? UiPointer()
    {
        ThrowIfDisposed();
        float* at = stackalloc float[2];
        uint on;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_pointer(_handle, at, &on), nameof(AbyssFfi.abyss_ui_pointer));
        return on != 0 ? new System.Numerics.Vector2(at[0], at[1]) : null;
    }

    internal ulong OpenUi(AssetGuid document, bool modal, int sortOrder)
    {
        ThrowIfDisposed();
        ulong owner;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_ui_open(
                _handle,
                document.Low,
                document.High,
                modal ? 1u : 0u,
                sortOrder,
                &owner),
            nameof(AbyssFfi.abyss_ui_open));
        RefreshVersion();
        return owner;
    }

    /// <summary>The value an element holds, and what holds it.</summary>
    internal (UiValueKind Kind, float Value) UiValue(ulong entity)
    {
        ThrowIfDisposed();
        float value;
        uint kind;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_value(_handle, entity, &value, &kind), nameof(AbyssFfi.abyss_ui_value));
        return ((UiValueKind)kind, value);
    }

    /// <summary>Sets the value an element holds; its class is not told.</summary>
    internal void SetUiValue(ulong entity, float value)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_set_value(_handle, entity, value), nameof(AbyssFfi.abyss_ui_set_value));
        RefreshVersion();
    }

    /// <summary>What ends each of a dropdown's options' words as they cross to the engine and back: the record separator.</summary>
    private const char OptionSeparator = (char)0x1E;

    /// <summary>The words of each of a dropdown's options, in order: what an inspector lists its Picked from.</summary>
    /// <exception cref="AbyssException">The entity is gone, or is no dropdown.</exception>
    public string[] UiDropdownOptions(ulong entity)
    {
        ThrowIfDisposed();
        uint written;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_dropdown_options(_handle, entity, null, 0, &written), nameof(AbyssFfi.abyss_ui_dropdown_options));
        byte[] bytes = new byte[written];
        fixed (byte* buffer = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_dropdown_options(_handle, entity, buffer, written, &written), nameof(AbyssFfi.abyss_ui_dropdown_options));
        }

        string joined = System.Text.Encoding.UTF8.GetString(bytes, 0, (int)Math.Min(written, (uint)bytes.Length));
        return joined.Length == 0 ? [] : joined[..^1].Split(OptionSeparator);
    }

    /// <summary>Gives a dropdown these options.</summary>
    internal void SetUiDropdownOptions(ulong entity, IEnumerable<string> options)
    {
        ThrowIfDisposed();
        string[] words = [.. options];
        if (words.Any(word => word is null || word.Contains(OptionSeparator, StringComparison.Ordinal)))
        {
            throw new ArgumentException("An option is null, or holds U+001E, which ends each option's words as they cross to the engine.", nameof(options));
        }

        byte[] utf8 = System.Text.Encoding.UTF8.GetBytes(string.Concat(words.Select(word => word + OptionSeparator)));
        fixed (byte* given = utf8)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_dropdown_set_options(_handle, entity, given, (uint)utf8.Length), nameof(AbyssFfi.abyss_ui_dropdown_set_options));
        }

        RefreshVersion();
    }

    /// <summary>Opens a dropdown's list for one, closes it for zero, or only asks for more; whether it is open after.</summary>
    internal bool UiDropdownOpen(ulong entity, uint open)
    {
        ThrowIfDisposed();
        uint now;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_dropdown_open(_handle, entity, open, &now), nameof(AbyssFfi.abyss_ui_dropdown_open));
        if (open <= 1)
        {
            RefreshVersion();
        }

        return now != 0;
    }

    /// <summary>Mirrors a node the game spawned, and what is under it, while the game is shown right to left; or no longer.</summary>
    internal void UiMirror(ulong entity, bool mirrored)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_mirror(_handle, entity, mirrored ? 1u : 0u), nameof(AbyssFfi.abyss_ui_mirror));
        RefreshVersion();
    }

    /// <summary>Says the game is on a touch screen for one, or not for zero, or only asks for more; whether it is taken to be after.</summary>
    internal bool UiTouch(uint touch)
    {
        ThrowIfDisposed();
        uint now;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_touch(_handle, touch, &now), nameof(AbyssFfi.abyss_ui_touch));
        if (touch <= 1)
        {
            RefreshVersion();
        }

        return now != 0;
    }

    /// <summary>Changes one of an element's classes, or asks after it; whether it has it after.</summary>
    internal bool ChangeUiClass(ulong entity, scoped ReadOnlySpan<byte> utf8, ClassChange change)
    {
        ThrowIfDisposed();
        uint has;
        fixed (byte* name = utf8)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_ui_class(_handle, entity, name, (uint)utf8.Length, (uint)change, &has),
                nameof(AbyssFfi.abyss_ui_class));
        }

        if (change != ClassChange.Has)
        {
            RefreshVersion();
        }

        return has != 0;
    }

    /// <summary>
    /// Gives the game's interface a theme: the stylesheet every document is styled by beneath its own,
    /// named as <see cref="UiSettings"/> keeps it, <c>{"css":"ui/theme.css","guid":"..."}</c>, or none
    /// for <c>null</c>.
    /// </summary>
    internal void SetUiTheme(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        ThrowIfDisposed();
        byte[] utf8 = Encoding.UTF8.GetBytes(json);
        fixed (byte* text = utf8)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_set_theme(_handle, text, (uint)utf8.Length), nameof(AbyssFfi.abyss_ui_set_theme));
        }
    }

    /// <summary>Reads the stylesheet at <paramref name="path"/>, under the assets folder, again, and restyles each document it styles: what the editor does as one is saved.</summary>
    public void ReloadStyleSheet(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        ThrowIfDisposed();
        byte[] utf8 = Encoding.UTF8.GetBytes(path);
        fixed (byte* text = utf8)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_ui_reload_style_sheet(_handle, text, (uint)utf8.Length),
                nameof(AbyssFfi.abyss_ui_reload_style_sheet));
        }
    }

    /// <summary>Checks the managed mirrors of the interface's records against the engine's.</summary>
    private static void CheckUiMirror()
    {
        uint eventSize;
        uint wantedSize;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_layout(&eventSize, &wantedSize), nameof(AbyssFfi.abyss_ui_layout));
        if (eventSize != (uint)sizeof(UiEventRecord) || wantedSize != (uint)sizeof(UiWantedRecord))
        {
            throw new InvalidOperationException(
                $"The engine's interface records are {eventSize} and {wantedSize} bytes, but this build's are " +
                $"{sizeof(UiEventRecord)} and {sizeof(UiWantedRecord)}; rebuild both sides.");
        }
    }
}
