using System.Buffers;
using System.Text;
using Abyss.Native;

namespace Abyss.Core;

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

    /// <summary>What it says; empty for one with no text; a Digits or Phone field's with its digits 0 to 9, whatever script the player typed them in; a <see cref="Password"/> field's as typed, not its dots. Set, it says that, and an element with no text is given some.</summary>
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
    /// Makes what it says a string of the game's, in the player's language: <c>Title.Localize(Strings.Menu.Play)</c>,
    /// and for a string with arguments, <c>Coins.Localize(Strings.Hud.Coins(coins))</c> (<see cref="Localize(in LocalizedText)"/>).
    /// The engine fills it now, and again as the language changes, with no code of the game's; given
    /// other arguments, it is filled with them.
    /// Text given it after, by <see cref="Text"/> or <see cref="SetText(ReadOnlySpan{char})"/>, is its
    /// own again; in a game that is not localized it keeps what it said. See <see cref="Abyss.Core.Localization"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">It is not there.</exception>
    public void Localize(StringKey key, params ReadOnlySpan<LocalizedArgument> arguments)
    {
        ThrowIfGone();
        _ui!.World.LocalizeUi(Entity, key, arguments);
    }

    /// <summary>
    /// Makes what it says a string of the game's with its arguments, as the build writes it with them:
    /// <c>Coins.Localize(Strings.Hud.Coins(coins))</c>. Asked every frame, it does nothing while the
    /// string and its arguments are the ones it shows; see <see cref="Localize(StringKey, ReadOnlySpan{LocalizedArgument})"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">It is not there.</exception>
    public void Localize(in LocalizedText text) => Localize(text.Key, text.Arguments);

    /// <summary>Stops filling it from the game's strings (<see cref="Localize(StringKey, ReadOnlySpan{LocalizedArgument})"/>): it says its own words again, what it was written as.</summary>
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

    /// <summary>
    /// Draws its text in the font <paramref name="font"/> names - a <c>.ttf</c>, an <c>.otf</c>, or what an
    /// importer made of a file, a bitmap font's <c>.fnt</c> - as its sheet's <c>font-family</c> would, over
    /// its stylesheets, as a style a page's script sets: <c>line.SetFont(Addresses.Fonts.Titans)</c>. Its
    /// runs' fonts, bold or slanted by their tags, follow it. What it draws in already is no change.
    /// </summary>
    /// <exception cref="InvalidOperationException">It is not there.</exception>
    public void SetFont(FontAddress font)
    {
        ArgumentNullException.ThrowIfNull(font);
        ThrowIfGone();
        _ui!.World.SetUiFont(Entity, _ui.World.PathOf(font));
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

    /// <summary>
    /// Gives <paramref name="field"/> back to its stylesheets: what the game's code set of it over them, where a tween
    /// left it or <see cref="MoveTo"/> put it, is drawn no more, and the rules that select it are, as a page's script
    /// removing a property from an element's style: <c>Button.ClearStyle(Fields.BackgroundColor.Color)</c> once a flash
    /// of it is over, so its <c>:hover</c> lights it again. A sheet's transition of it runs from where it was. What
    /// nothing holds is no change.
    /// </summary>
    /// <remarks>A tween still moving the field holds it again as it ends.</remarks>
    /// <exception cref="InvalidOperationException">It is not there.</exception>
    public void ClearStyle<T>(Field<T> field)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(field);
        ThrowIfGone();
        _ui!.World.ClearUiStyle(Entity, field.Names);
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
    /// A setting <see cref="Preferences.Use{T}"/> gave is saved as the slider is let go of. A number
    /// field is bound to a number as it is to a <see cref="double"/>.
    /// </summary>
    /// <remarks>
    /// One binding an element: binding it again lets go of the one before. A binding goes with its
    /// document, or with <see cref="Unbind"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">It is not there, is part of no document shown, or is neither a slider nor a number field.</exception>
    public void Bind(Func<float> read, Action<float>? write = null)
    {
        ArgumentNullException.ThrowIfNull(read);
        ThrowIfGone();
        switch (_ui!.World.UiValue(Entity).Kind)
        {
            case UiValueKind.Slider:
                _ui!.Bind(new SliderBinding(this, read, write));
                break;
            case UiValueKind.Number:
                _ui!.Bind(new NumberBinding(this, () => read(), write is null ? null : number => write((float)number)));
                break;
            default:
                throw new InvalidOperationException("The element is neither a slider nor a number field: a number is bound to the one's value or the other's number.");
        }
    }

    /// <summary>
    /// Binds a dropdown to what the game holds: its option at the place <paramref name="read"/> says
    /// picked where it says otherwise, and, given <paramref name="write"/>, the place of each option
    /// the player picks written - <c>Quality.Bind(() =&gt; settings.Quality, picked =&gt; settings.Quality = picked)</c>,
    /// saved as it is picked where it is a setting <see cref="Preferences.Use{T}"/> gave. A slider or
    /// a number field is bound to a whole number as to any number, its value rounded as it is written.
    /// </summary>
    /// <remarks>As <see cref="Bind(Func{float}, Action{float}?)"/>.</remarks>
    /// <exception cref="InvalidOperationException">It is not there, is part of no document shown, or is no dropdown, slider or number field.</exception>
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
            case UiValueKind.Number:
                _ui!.Bind(new NumberBinding(this, () => read(), write is null ? null : number => write(Whole(number))));
                break;
            default:
                throw new InvalidOperationException("The element is no dropdown, slider or number field: a whole number is bound to a pick, a value or a number.");
        }
    }

    /// <summary>
    /// Binds a number field to what the game holds: showing what <paramref name="read"/> says, written
    /// as the player's system writes numbers, where it says otherwise; and, given <paramref name="write"/>,
    /// each number in its range the player types written - <c>Price.Bind(() =&gt; shop.Price, price =&gt; shop.Price = price)</c> -
    /// saved as it is typed where it is a setting <see cref="Preferences.Use{T}"/> gave. A slider is
    /// bound to it as to a <see cref="float"/>.
    /// </summary>
    /// <remarks>As <see cref="Bind(Func{float}, Action{float}?)"/>.</remarks>
    /// <exception cref="InvalidOperationException">It is not there, is part of no document shown, or is neither a number field nor a slider.</exception>
    public void Bind(Func<double> read, Action<double>? write = null)
    {
        ArgumentNullException.ThrowIfNull(read);
        ThrowIfGone();
        switch (_ui!.World.UiValue(Entity).Kind)
        {
            case UiValueKind.Number:
                _ui!.Bind(new NumberBinding(this, read, write));
                break;
            case UiValueKind.Slider:
                _ui!.Bind(new SliderBinding(this, () => (float)read(), write is null ? null : value => write(value)));
                break;
            default:
                throw new InvalidOperationException("The element is neither a number field nor a slider: a number is bound to the one's number or the other's value.");
        }
    }

    /// <summary>A number rounded to the nearest whole one an <see cref="int"/> holds.</summary>
    private static int Whole(double number) => (int)Math.Clamp(Math.Round(number), int.MinValue, int.MaxValue);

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

    /// <summary>Whether its typewriter (<c>-abyss-text-reveal</c>) showed its last letter since the frame before: when a "next" arrow can appear.</summary>
    public bool WasTextRevealed => Exists && _ui!.WasTextRevealed(Entity);

    /// <summary>Whether all of its text is shown: its typewriter has shown its last letter, or it has none.</summary>
    public bool TextRevealed => !Exists || _ui!.World.UiTextRevealed(Entity);

    /// <summary>Shows all of its text at once where its typewriter is revealing it, as a player skipping a line asks; <see cref="WasTextRevealed"/> says so as it is next drawn.</summary>
    public void RevealText()
    {
        if (Exists)
        {
            _ui!.World.RevealUiText(Entity);
        }
    }

    /// <summary>Whether it has the interface's focus: what the keyboard and the gamepad press.</summary>
    public bool Focused => Exists && _ui!.World.UiFocus(0) == Entity;

    /// <summary>
    /// Whether it is on, for a toggle: set, it is turned on or off, and its class is not told - the
    /// code setting it knows. False for what is no toggle, which setting leaves as it is.
    /// </summary>
    /// <exception cref="InvalidOperationException">It is not there, as it is set.</exception>
    public bool Checked
    {
        get => Exists && _ui!.World.UiValue(Entity) is (UiValueKind.Toggle, not 0d);
        set
        {
            ThrowIfGone();
            _ui!.World.SetUiValue(Entity, value ? 1d : 0d);
        }
    }

    /// <summary>
    /// A slider's value: set, it is moved there, kept in its range, and its class is not told - the
    /// code setting it knows. Zero for what is no slider, which setting leaves as it is.
    /// </summary>
    /// <exception cref="InvalidOperationException">It is not there, as it is set.</exception>
    public float Value
    {
        get => Exists && _ui!.World.UiValue(Entity) is (UiValueKind.Slider, double value) ? (float)value : 0f;
        set
        {
            ThrowIfGone();
            _ui!.World.SetUiValue(Entity, value);
        }
    }

    /// <summary>
    /// A number field's number, which the game reads instead of its text: set, it is kept in the
    /// field's range - whole, for a field of whole numbers - and written as the player's system writes
    /// numbers, and its class is not told, the code setting it knows. A value that is no number (NaN,
    /// an infinity) is left out. Zero for what is no number field, which setting leaves as it is.
    /// </summary>
    /// <exception cref="InvalidOperationException">It is not there, as it is set.</exception>
    public double Number
    {
        get => Exists && _ui!.World.UiValue(Entity) is (UiValueKind.Number, double value) ? value : 0d;
        set
        {
            ThrowIfGone();
            if (_ui!.World.UiValue(Entity).Kind == UiValueKind.Number)
            {
                _ui!.World.SetUiValue(Entity, value);
            }
        }
    }

    /// <summary>
    /// Whether a text field shows a dot for each character, as a password field does; <see cref="Text"/>
    /// still reads what was typed. Set it false to show what was typed, as a show-password button
    /// does: the text stays as it is and its class is not told. False for what is no text field,
    /// which setting leaves as it is.
    /// </summary>
    /// <exception cref="InvalidOperationException">It is not there, as it is set.</exception>
    public bool Password
    {
        get => Exists && _ui!.World.UiPassword(Entity) == true;
        set
        {
            ThrowIfGone();
            if (_ui!.World.UiPassword(Entity) is not null)
            {
                _ui!.World.SetUiPassword(Entity, value);
            }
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
        get => Exists && _ui!.World.UiValue(Entity) is (UiValueKind.Dropdown, double value) ? (int)value : 0;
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
