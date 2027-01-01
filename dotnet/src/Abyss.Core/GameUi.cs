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

    /// <summary>A text's typewriter showed its last letter (<c>-abyss-text-reveal</c>).</summary>
    Revealed = 9,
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

    /// <summary>A number field: its number.</summary>
    Number = 4,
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

/// <summary>The keys an on-screen keyboard shows for a field, by what the field takes; numbered as the engine numbers them.</summary>
public enum UiKeys : uint
{
    /// <summary>Letters, for any text.</summary>
    Text = 0,

    /// <summary>Digits alone: a Digits field, and a whole number none below zero.</summary>
    Digits = 1,

    /// <summary>Digits and the decimal separator: a decimal none below zero.</summary>
    Decimal = 2,

    /// <summary>Digits and punctuation, a minus among it: a number that takes one below zero.</summary>
    Signed = 3,

    /// <summary>A phone number's.</summary>
    Phone = 4,

    /// <summary>An email address's.</summary>
    Email = 5,

    /// <summary>A web address's.</summary>
    Url = 6,

    /// <summary>A password's letters, which suggest nothing and learn nothing typed.</summary>
    Password = 7,

    /// <summary>A PIN's digits alone, which learn nothing typed either.</summary>
    Pin = 8,
}

/// <summary>
/// The text or number field being typed into, as <see cref="GameUi.Typing"/> gives it: what a keyboard the engine
/// does not show itself needs, such as Steam's floating one on a Steam Deck or the game's own drawn for a gamepad.
/// </summary>
public readonly struct UiTyping
{
    internal UiTyping(UiElement element, UiKeys keys, int asked, float x, float y, float width, float height)
    {
        Element = element;
        Keys = keys;
        Asked = asked;
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    /// <summary>The field.</summary>
    public UiElement Element { get; }

    /// <summary>The keys it takes.</summary>
    public UiKeys Keys { get; }

    /// <summary>
    /// A number that changes each time a keyboard is asked for: as focus comes to a field, and as the field that has
    /// it is pressed again, as a player whose keyboard closed asks for it back. A keyboard is shown where it differs
    /// from the one it was last shown for.
    /// </summary>
    public int Asked { get; }

    /// <summary>
    /// Its left edge, in pixels from the left of the game's picture - the window in a built game - its physical
    /// pixels, not its documents' units; 0, as the rest, for a field on a UI panel in the world.
    /// </summary>
    public float X { get; }

    /// <summary>Its top edge, in pixels from the top of the game's picture, as <see cref="X"/> is.</summary>
    public float Y { get; }

    /// <summary>How wide it is, in pixels, as <see cref="X"/> is.</summary>
    public float Width { get; }

    /// <summary>How tall it is, in pixels, as <see cref="X"/> is.</summary>
    public float Height { get; }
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

    /// <summary>What the marks a load puts on are read into: as big as the biggest, an asset's identity.</summary>
    private const int MarkBytes = 16;

    /// <summary>What the Profiler calls the code of the bindings of a document with no class of its own.</summary>
    private static readonly ProfiledCode s_unowned = new("UI", null, ProfileRole.Async);
    private readonly Dictionary<AssetGuid, Func<UiView>> _classes = [];
    private readonly Dictionary<Type, AssetGuid> _documents = [];
    private readonly Dictionary<AssetGuid, PrefabId> _loaded = [];
    private readonly Dictionary<ulong, Shown> _shown = [];
    private readonly List<Instance> _instances = [];
    private readonly Dictionary<ulong, (Held Holder, ulong Id)> _byEntity = [];
    private readonly Dictionary<ulong, UiBinding> _bindings = [];
    private readonly HashSet<ulong> _clicked = [];
    private readonly HashSet<ulong> _pressed = [];
    private readonly HashSet<ulong> _revealed = [];

    /// <summary>Whether the world has no interface at all: one with no assets, which shows nothing.</summary>
    private bool _none;

    /// <summary>The field <see cref="Typing"/> last gave, kept so a field typed into for many frames is one element.</summary>
    private UiElement? _typing;

    // The marks a load puts on, once the world has them; see Marked.
    private ComponentId? _sceneId;
    private ComponentId? _instanceMark;
    private ComponentId? _templateMark;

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
    /// The text or number field being typed into - the one with focus - or null for none: for a keyboard the engine
    /// does not show itself, such as Steam's floating one on a Steam Deck or the game's own drawn for a gamepad. A
    /// phone's keyboard, and a browser's on a touch screen, the engine shows by itself.
    /// </summary>
    public UiTyping? Typing
    {
        get
        {
            (ulong entity, UiKeys keys, uint asked, float x, float y, float width, float height) = World.TypingNow();
            if (entity == 0)
            {
                return null;
            }

            if (_typing is null || _typing.Entity != entity)
            {
                _typing = ElementOf(entity);
            }

            return new UiTyping(_typing, keys, unchecked((int)asked), x, y, width, height);
        }
    }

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

    internal bool WasTextRevealed(ulong entity) => _revealed.Contains(entity);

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
            using (HostProfile.Part("Documents"))
            {
                Show();
            }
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
        _revealed.Clear();
            return;
        }

        using (HostProfile.Part("Events"))
        {
            Hear();
        }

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
        binding.Owner = _byEntity[entity].Holder.View?.GetType();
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

        using HostRun part = HostProfile.Part("Bindings");

        // What a binding does may take away a card bound itself, so the bindings are read as they were.
        foreach (UiBinding binding in _bindings.Values.ToArray())
        {
            if (binding.Gone)
            {
                continue;
            }

            try
            {
                using (Calling(binding, ProfileRole.Bound))
                {
                    binding.Poll();
                }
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
        _revealed.Clear();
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

            // A preview's class is made as the game starts to play, once the templates of the game's
            // classes have loaded: a preview is built before Play registers them, and a card made of one
            // still loading is not there to be written into as the class is told it is shown.
            if (shown is { Attached: true, Made: false } && World.GameMode != GameMode.Editing && TemplatesLoaded())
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

    /// <summary>
    /// Whether the document of every class registered for one is loaded and held, or failed to load: an instance
    /// made of one now is built at once. One let go of since its class was registered is loaded again first, as
    /// the editor's Play ends the game's interface, building what always runs again, after it registers them.
    /// </summary>
    private bool TemplatesLoaded()
    {
        foreach (AssetGuid document in _documents.Values)
        {
            Preload(document);
        }

        return _loaded.Values.All(prefab => World.StateOf(prefab) != AssetState.Loading);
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

        // The engine's work for the code that asked for it, told apart from that code's own.
        using HostRun part = HostProfile.Part("Templates made");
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
                using (Calling(instance.View!, ProfileRole.Hidden))
                {
                    instance.View!.Hidden();
                }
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
        Span<byte> bytes = stackalloc byte[MarkBytes];
        if (Marked(ref _sceneId, nameof(SceneEntityId)) is not { } sceneId
            || !(World.TryReadComponent(instance.Root, sceneId, bytes)
                || (Marked(ref _instanceMark, nameof(PrefabInstance)) is { } mark && World.TryReadComponent(instance.Root, mark, bytes))))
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
            using (Calling(instance.View, ProfileRole.Shown))
            {
                instance.View.Shown();
            }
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
        Span<byte> bytes = stackalloc byte[MarkBytes];
        if (Marked(ref _sceneId, nameof(SceneEntityId)) is not { } sceneId
            || !(World.TryReadComponent(shown.Root, sceneId, bytes)
                || (Marked(ref _instanceMark, nameof(PrefabInstance)) is { } instance && World.TryReadComponent(shown.Root, instance, bytes))))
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
        ComponentId? template = Marked(ref _templateMark, nameof(UiTemplate));
        ComponentId? instance = Marked(ref _instanceMark, nameof(PrefabInstance));
        var inside = new Dictionary<ulong, Held> { [root] = holder };
        Span<byte> bytes = stackalloc byte[MarkBytes];
        foreach (ulong part in World.UiParts(root))
        {
            Held owner = part != root && World.ParentOf(part) is ulong parent && inside.TryGetValue(parent, out Held? found) ? found : holder;
            holder.Parts.Add(part);
            if (World.TryReadComponent(part, sceneId, bytes))
            {
                ulong id = MemoryMarshal.Read<SceneEntityId>(bytes).Id;
                owner.Elements[id] = part;
                _byEntity[part] = (owner, id);
            }

            if (part == root)
            {
                continue;
            }

            AssetGuid placed = template is { } marked && World.TryReadComponent(part, marked, bytes)
                ? MemoryMarshal.Read<UiTemplate>(bytes).Document
                : instance is { } built && World.TryReadComponent(part, built, bytes)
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
                using (Calling(view, ProfileRole.Shown))
                {
                    view.Shown();
                }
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
                using (Calling(view, ProfileRole.Hidden))
                {
                    view.Hidden();
                }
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
            using (Calling(view, ProfileRole.Shown))
            {
                view.Shown();
            }
        }
        catch (Exception failed)
        {
            Log.Write(LogSeverity.Error, LogSource, $"the UI document {shown.Document}'s class failed as it was shown: {failed}");
        }
    }

    /// <summary>Times a UI class's code the engine calls as that class's, as <paramref name="role"/> says, while the Profiler records.</summary>
    private static HostRun Calling(UiView view, ProfileRole role) =>
        HostProfile.Timing ? HostProfile.Call(HostProfile.CodeOf(view.GetType()), role) : default;

    /// <summary>
    /// Times what a binding does as the code of the class whose element it binds, or of the
    /// interface's where that document has none, while the Profiler records: reading what it is
    /// bound to never awaits.
    /// </summary>
    private static HostRun Calling(UiBinding binding, ProfileRole role) =>
        HostProfile.Timing
            ? HostProfile.Call(binding.Owner is { } owner ? HostProfile.CodeOf(owner) : s_unowned, role, awaits: role != ProfileRole.Bound)
            : default;

    /// <summary>
    /// The mark a load puts on called <paramref name="name"/>, kept in <paramref name="kept"/> once
    /// there is one: a load registers each the first time a world needs it, and its id is the same
    /// for the world's life from then on, so it is asked for by name until then alone.
    /// </summary>
    private ComponentId? Marked(ref ComponentId? kept, string name) => kept ??= World.ComponentByName(name);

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
                using (Calling(view, ProfileRole.Hidden))
                {
                    view.Hidden();
                }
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
        _revealed.Clear();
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
        else if (kind == UiEventKind.Revealed)
        {
            _revealed.Add(entity);
        }

        bool letGo = false;
        if (_bindings.TryGetValue(entity, out UiBinding? binding))
        {
            try
            {
                using (Calling(binding, ProfileRole.Heard))
                {
                    letGo = binding.Heard(kind, value);
                }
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
                using (Calling(view, ProfileRole.Heard))
                {
                    view.Dispatch(found.Id, kind, value);
                }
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
            AbyssFfi.abyss_ui_set_reference(_handle, width, height, matchHeight, scaled ? 1u : 0u));
    }

    /// <summary>
    /// Whether glass - an element whose <c>backdrop-filter</c> shows everything behind it - shows the
    /// interface under it as well as the scene, or the scene alone, which costs nothing more: a game's
    /// Player says at its start (<see cref="PlayerSettings.GlassShowsInterface"/>), and a game may
    /// change it as it plays, from a quality setting of its own.
    /// </summary>
    /// <param name="showsInterface">Whether the interface under glass is shown; off, the scene alone.</param>
    public void SetUiGlass(bool showsInterface)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_set_glass(_handle, showsInterface ? 1u : 0u));
    }

    internal UiWantedRecord[] UiWanted()
    {
        ThrowIfDisposed();
        void* wanted;
        uint count;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_wanted(_handle, &wanted, &count));
        return new ReadOnlySpan<UiWantedRecord>(wanted, (int)count).ToArray();
    }

    internal ulong[] UiParts(ulong root)
    {
        ThrowIfDisposed();
        ulong* parts;
        uint count;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_parts(_handle, root, &parts, &count));
        return new ReadOnlySpan<ulong>(parts, (int)count).ToArray();
    }

    internal UiEventRecord[] UiEvents()
    {
        ThrowIfDisposed();
        void* events;
        uint count;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_events(_handle, &events, &count));
        return new ReadOnlySpan<UiEventRecord>(events, (int)count).ToArray();
    }

    /// <summary>Has the engine show the instance whose top is <paramref name="root"/> as <paramref name="owner"/>'s document as soon as it is built; owner zero forgets it, root zero forgets all.</summary>
    internal void ExpectUiDocument(ulong root, ulong owner)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_expect(_handle, root, owner));
    }

    internal void ShowUiDocument(ulong root, ulong owner)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_show(_handle, root, owner));
        RefreshVersion();
    }

    /// <summary>Takes the template's instance built under <paramref name="root"/> into the document its parent element is part of; that document's root.</summary>
    internal ulong ShowUiTemplate(ulong root)
    {
        ThrowIfDisposed();
        ulong host;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_show_template(_handle, root, &host));
        RefreshVersion();
        return host;
    }

    /// <summary>An element's text, or null where it has none.</summary>
    internal string? UiText(ulong entity)
    {
        ThrowIfDisposed();
        uint written;
        uint has;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_text(_handle, entity, null, 0, &written, &has));
        if (has == 0)
        {
            return null;
        }

        byte[] bytes = new byte[written];
        fixed (byte* buffer = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_text(_handle, entity, buffer, written, &written, &has));
        }

        return Encoding.UTF8.GetString(bytes);
    }

    /// <summary>Gives <paramref name="entity"/> the interface's focus, or with zero only asks; which element has it now.</summary>
    internal ulong UiFocus(ulong entity)
    {
        ThrowIfDisposed();
        ulong focused;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_focus(_handle, entity, &focused));
        return focused;
    }

    /// <summary>The field being typed into, zero for none, with the keys it takes, how many times a keyboard was asked for, and its rect.</summary>
    internal (ulong Field, UiKeys Keys, uint Asked, float X, float Y, float Width, float Height) TypingNow()
    {
        ThrowIfDisposed();
        ulong field;
        uint keys;
        uint asked;
        float* rect = stackalloc float[4];
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_typing(_handle, &field, &keys, &asked, rect));
        return field == 0 ? default : (field, (UiKeys)keys, asked, rect[0], rect[1], rect[2], rect[3]);
    }

    /// <summary>Engages the panel <paramref name="panel"/>, or with zero only asks; which panel is engaged now.</summary>
    internal ulong UiEngage(ulong panel)
    {
        ThrowIfDisposed();
        ulong engaged;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_engage(_handle, panel, &engaged));
        return engaged;
    }

    internal bool UiRelease()
    {
        ThrowIfDisposed();
        uint released;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_release(_handle, &released));
        return released != 0;
    }

    internal ulong UiPanelInFront()
    {
        ThrowIfDisposed();
        ulong panel;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_panel_in_front(_handle, &panel));
        return panel;
    }

    internal void SimulateUiClick(ulong entity)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_simulate_click(_handle, entity));
    }

    /// <summary>Whether an element's typewriter has shown its last letter, which one with none has.</summary>
    internal bool UiTextRevealed(ulong entity)
    {
        ThrowIfDisposed();
        uint revealed;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_text_revealed(_handle, entity, &revealed));
        return revealed != 0;
    }

    /// <summary>Shows all of an element's text at once where its typewriter is revealing it.</summary>
    internal void RevealUiText(ulong entity)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_reveal_text(_handle, entity));
        RefreshVersion();
    }

    internal void SetUiText(ulong entity, scoped ReadOnlySpan<byte> utf8)
    {
        ThrowIfDisposed();
        fixed (byte* text = utf8)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_set_text(_handle, entity, text, (uint)utf8.Length));
        }

        RefreshVersion();
    }

    internal void LocalizeUi(ulong entity, StringKey key, ReadOnlySpan<LocalizedArgument> arguments)
    {
        ThrowIfDisposed();
        using var packed = new PackedArguments(arguments, stackalloc byte[PackedArguments.Room]);
        Span<byte> table = stackalloc byte[16];
        key.Table.Value.TryWriteBytes(table);
        fixed (byte* identity = table)
        fixed (byte* given = packed.Bytes)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_ui_localize(_handle, entity, identity, key.Entry, key.Name ?? string.Empty, given, (ulong)packed.Bytes.Length));
        }

        RefreshVersion();
    }

    internal void UnlocalizeUi(ulong entity)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_unlocalize(_handle, entity));
        RefreshVersion();
    }

    internal void SetUiFont(ulong entity, string path)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_set_font(_handle, entity, path));
        RefreshVersion();
    }

    internal void SetUiImage(ulong entity, ulong image, ImageRegion? region)
    {
        ThrowIfDisposed();
        if (region is ImageRegion asked)
        {
            float* sides = stackalloc float[4] { asked.Left, asked.Top, asked.Right, asked.Bottom };
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_set_image(_handle, entity, image, sides));
        }
        else
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_set_image(_handle, entity, image, null));
        }

        RefreshVersion();
    }

    internal void MoveUi(ulong entity, System.Numerics.Vector2 at)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_move(_handle, entity, at.X, at.Y));
        RefreshVersion();
    }

    internal void ClearUiStyle(ulong entity, string fields)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_clear_style(_handle, entity, fields));
        RefreshVersion();
    }

    internal System.Numerics.Vector2? UiPointer()
    {
        ThrowIfDisposed();
        float* at = stackalloc float[2];
        uint on;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_pointer(_handle, at, &on));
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
                &owner));
        RefreshVersion();
        return owner;
    }

    /// <summary>The value an element holds, and what holds it.</summary>
    internal (UiValueKind Kind, double Value) UiValue(ulong entity)
    {
        ThrowIfDisposed();
        double value;
        uint kind;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_value(_handle, entity, &value, &kind));
        return ((UiValueKind)kind, value);
    }

    /// <summary>Sets the value an element holds; its class is not told.</summary>
    internal void SetUiValue(ulong entity, double value)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_set_value(_handle, entity, value));
        RefreshVersion();
    }

    /// <summary>Whether a text field shows a dot for each character; null for what is no text field.</summary>
    internal bool? UiPassword(ulong entity)
    {
        ThrowIfDisposed();
        byte password;
        int status = AbyssFfi.abyss_ui_password(_handle, entity, &password);
        if (status == AbyssStatus.InvalidUiRequest)
        {
            return null;
        }

        AbyssFfi.ThrowIfFailed(status);
        return password != 0;
    }

    /// <summary>Has a text field show a dot for each character, or its text again; its class is not told.</summary>
    internal void SetUiPassword(ulong entity, bool password)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_set_password(_handle, entity, password ? (byte)1 : (byte)0));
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
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_dropdown_options(_handle, entity, null, 0, &written));
        byte[] bytes = new byte[written];
        fixed (byte* buffer = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_dropdown_options(_handle, entity, buffer, written, &written));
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
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_dropdown_set_options(_handle, entity, given, (uint)utf8.Length));
        }

        RefreshVersion();
    }

    /// <summary>Opens a dropdown's list for one, closes it for zero, or only asks for more; whether it is open after.</summary>
    internal bool UiDropdownOpen(ulong entity, uint open)
    {
        ThrowIfDisposed();
        uint now;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_dropdown_open(_handle, entity, open, &now));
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
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_mirror(_handle, entity, mirrored ? 1u : 0u));
        RefreshVersion();
    }

    /// <summary>Says the game is on a touch screen for one, or not for zero, or only asks for more; whether it is taken to be after.</summary>
    internal bool UiTouch(uint touch)
    {
        ThrowIfDisposed();
        uint now;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_touch(_handle, touch, &now));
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
                AbyssFfi.abyss_ui_class(_handle, entity, name, (uint)utf8.Length, (uint)change, &has));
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
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_set_theme(_handle, text, (uint)utf8.Length));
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
                AbyssFfi.abyss_ui_reload_style_sheet(_handle, text, (uint)utf8.Length));
        }
    }

    /// <summary>Checks the managed mirrors of the interface's records against the engine's.</summary>
    private static void CheckUiMirror()
    {
        uint eventSize;
        uint wantedSize;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_ui_layout(&eventSize, &wantedSize));
        if (eventSize != (uint)sizeof(UiEventRecord) || wantedSize != (uint)sizeof(UiWantedRecord))
        {
            throw new InvalidOperationException(
                $"The engine's interface records are {eventSize} and {wantedSize} bytes, but this build's are " +
                $"{sizeof(UiEventRecord)} and {sizeof(UiWantedRecord)}; rebuild both sides.");
        }
    }
}
