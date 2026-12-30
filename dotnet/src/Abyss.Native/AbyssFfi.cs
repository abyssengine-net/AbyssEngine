using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

// Runtime marshalling is switched off for the whole assembly. Every type that crosses the
// boundary is blittable by construction, so there is nothing for the runtime to convert, and
// disabling it guarantees no hidden allocation or copying creeps into the per-frame path.
// `LibraryImport` still generates compile-time marshalling for the few string arguments.
[assembly: DisableRuntimeMarshalling]

namespace Abyss.Native;

/// <summary>Status codes returned by every <c>abyss_*</c> entry point.</summary>
/// <remarks>
/// These mirror <c>AbyssError::code</c> in <c>rust/crates/abyss-core/src/error.rs</c>. The values
/// are part of the ABI: once shipped, a code never changes meaning.
/// </remarks>
public static class AbyssStatus
{
    /// <summary>The call succeeded.</summary>
    public const int Ok = 0;

    /// <summary>A required pointer argument was null.</summary>
    public const int NullArgument = -1;

    /// <summary>A string argument was not valid UTF-8.</summary>
    public const int InvalidUtf8 = -2;

    /// <summary>The component's size/alignment pair is not one Bevy will accept.</summary>
    public const int InvalidLayout = -3;

    /// <summary>The component id is not registered in this world.</summary>
    public const int ComponentNotRegistered = -4;

    /// <summary>The component is not table-stored and has no contiguous representation.</summary>
    public const int ComponentNotTableStored = -5;

    /// <summary>The same component appeared twice in one query.</summary>
    public const int DuplicateQueryTerm = -6;

    /// <summary>A query was created with no terms.</summary>
    public const int EmptyQuery = -7;

    /// <summary>Chunk pointers were used after a structural change invalidated them.</summary>
    public const int StalePointers = -8;

    /// <summary>A filter contradicts the query it belongs to, so it could never match.</summary>
    public const int ContradictoryFilter = -9;

    /// <summary>The system id is not registered in this world.</summary>
    public const int SystemNotRegistered = -10;

    /// <summary>A column was borrowed in a way that conflicts with an outstanding borrow.</summary>
    public const int ConflictingBorrow = -11;

    /// <summary>The id was registered as a resource and cannot be used as a component.</summary>
    public const int NotAComponent = -12;

    /// <summary>The id is not registered as a resource in this world.</summary>
    public const int ResourceNotRegistered = -13;

    /// <summary>The resource is registered but holds no value yet.</summary>
    public const int ResourceNotInserted = -14;

    /// <summary>The archetype id is not registered in this world.</summary>
    public const int ArchetypeNotRegistered = -15;

    /// <summary>A recorded command used an unrecognized kind.</summary>
    public const int UnknownCommand = -17;

    /// <summary>A recorded command reaches outside its data buffer.</summary>
    public const int CommandOutOfBounds = -18;

    /// <summary>A spawn command carried an id that is not a valid entity id.</summary>
    public const int MalformedEntityId = -19;

    /// <summary>A spawn command named an entity that already exists.</summary>
    public const int EntityAlreadyExists = -20;

    /// <summary>No engine-owned component is registered under that name.</summary>
    public const int EngineComponentNotFound = -25;

    /// <summary>No engine system is registered under that name.</summary>
    public const int EngineSystemNotFound = -26;

    /// <summary>No native body is registered under that name.</summary>
    public const int NativeBodyNotFound = -21;

    /// <summary>The native body id does not exist.</summary>
    public const int NativeBodyNotRegistered = -22;

    /// <summary>A hosted Bevy system refused to run, or returned an error.</summary>
    public const int NativeSystemFailed = -23;

    /// <summary>The system id names a system of the wrong kind for the operation.</summary>
    public const int NotABevySystem = -24;

    /// <summary>A resource was borrowed in a way that conflicts with an outstanding borrow.</summary>
    /// <remarks>
    /// Separate from <see cref="ConflictingBorrow"/> because resources and components are
    /// numbered out of one id space but borrowed in two, so one code could not say which of the
    /// two things called 4 was busy.
    /// </remarks>
    public const int ConflictingResourceBorrow = -27;

    /// <summary>
    /// Bevy's runner is driving the app and is between frames, so the world is unreachable.
    /// </summary>
    /// <remarks>
    /// Inside the frame callback the world <i>is</i> reachable, which is the point of handing the
    /// loop over at all. This is what a call from anywhere else gets.
    /// </remarks>
    public const int AppIsDriving = -28;

    /// <summary>The run loop finished and took the world with it. Terminal.</summary>
    public const int AppExited = -29;

    /// <summary>Rendering was asked for before a window existed.</summary>
    public const int NoWindow = -30;

    /// <summary>A rendering call was made on a world where rendering was never enabled.</summary>
    public const int NoRenderer = -31;

    /// <summary>An asset call was made on a world where assets were never enabled.</summary>
    public const int AssetsNotEnabled = -32;

    /// <summary>An asset id named nothing the engine created.</summary>
    public const int AssetNotFound = -33;

    /// <summary>An asset id named something let go of that has since gone, or was let go of twice.</summary>
    public const int AssetReleased = -65;

    /// <summary>Pixels could not make an image; the message says how.</summary>
    public const int InvalidImage = -66;

    /// <summary>A shader file could not be read, or what it takes could not be; the message says how.</summary>
    public const int InvalidShader = -67;

    /// <summary>An entity named as a scene is not one: it carries no scene, or it is gone.</summary>
    public const int NotAScene = -68;

    /// <summary>An entity that cannot change scene: a child, which is in its parent's, or a scene; the message says which.</summary>
    public const int InvalidSceneMove = -69;

    /// <summary>A pack that could not be written, opened or read, or is not one this build reads; the message says which and why.</summary>
    public const int InvalidPack = -70;

    /// <summary>A model's skins and clips could not be read, a clip it does not have, or a fade that is no time; the message says which.</summary>
    public const int InvalidAnimation = -71;

    /// <summary>A projection for the engine's camera that projects nothing: a field of view that is not one, planes in the wrong order, or what is not a number; the message says which.</summary>
    public const int InvalidProjection = -72;

    /// <summary>A sound clip that could not be read as sound, settings for one that say what the engine does not have, or a sound that cannot be played; the message says which.</summary>
    public const int InvalidAudio = -73;

    /// <summary>A project's list of sorting layers that is not one: Default not first, two layers of one identity or name, a layer with no name, or an axis neither Z nor Y; the message says which.</summary>
    public const int InvalidSortingLayers = -74;

    /// <summary>An image's slices that are not: a slice of nothing or reaching past the image, two of one identity, or a border wider than its slice; the message says which.</summary>
    public const int InvalidSpriteSheet = -75;

    /// <summary>A game's input actions that are not: a map, an action or a binding that is not one, or two of one name where names must differ; the message says which.</summary>
    public const int InvalidInputActions = -76;

    /// <summary>A player's data that cannot be kept: no folder said for it, a name that is no file under it, or a file the platform will not write, read or delete; the message says which.</summary>
    public const int InvalidPlayerData = -77;

    /// <summary>A class of an element's that is not one - no name, or a name holding a space, which would be two - or a change to one that is none; the message says which.</summary>
    public const int InvalidUiClass = -78;

    /// <summary>A package that is not one, or a path naming a package the project does not have; the message says which.</summary>
    public const int InvalidPackage = -79;

    /// <summary>
    /// An entry point only the editor calls - an importer, a preview, the trash, the Scene panel's
    /// tools - called in a game's executable, which is built without what it does; the message names it.
    /// </summary>
    public const int NotInBuiltGame = -80;

    /// <summary>A project's Time settings that a clock cannot be given: a fixed step or a largest frame out of range, a largest frame shorter than a step, or a scale below 0; the message says which.</summary>
    public const int InvalidTimeSettings = -81;

    /// <summary>Something asked of a Particle Emitter the ABI does not number: 0 plays, 1 stops and 2 emits.</summary>
    public const int UnknownParticleRequest = -82;

    /// <summary>A provider of colliders that cannot be registered: written against another version of the contract, or with no id.</summary>
    public const int InvalidColliders = -83;

    /// <summary>A Line's point asked for by a place past its last.</summary>
    public const int LinePointOutOfRange = -84;

    /// <summary>A camera's fog that fogs nothing, or asked of an entity that is no camera; the message says which.</summary>
    public const int InvalidFog = -85;

    /// <summary>What was asked of the interface it cannot be: an image region that is no rectangle, a place that is no number, a document of no identity, or an entity that is no element; the message says which.</summary>
    public const int InvalidUiRequest = -86;

    /// <summary>How a game asked to be shown that it cannot be: a window mode there is none of, or a frame cap above the most; the message says which.</summary>
    public const int InvalidDisplay = -87;

    /// <summary>A light or an ambient light asked for that cannot be: an entity that is no light, or no camera, a strength less than nothing, or a number that is not one; the message says which.</summary>
    public const int InvalidLight = -88;

    /// <summary>A camera's sky that cannot be drawn: a horizon reaching less than a degree or past straight up, a glow's exponent below 1, or a number that is not one; or an entity that is no camera; the message says which.</summary>
    public const int InvalidSky = -89;

    /// <summary>A camera's bloom or depth of field that cannot be drawn: a number outside what the effect takes, a mode there is none of, or a number that is not one; or an entity that is no camera; the message says which.</summary>
    public const int InvalidCameraEffect = -90;

    /// <summary>A Tilemap's tiles that cannot be read as a scene keeps them: text of no version this engine reads, a slice named by no identity, or a cell holding a slice the tiles do not name; the message says which.</summary>
    public const int InvalidTiles = -91;

    /// <summary>A link a game asked to open that is not a web page's - not http or https, naming no site, or holding a space - or one the platform could not hand on; the message says which.</summary>
    public const int InvalidLink = -92;

    /// <summary>A call between a game's code and the page it plays on where there is no page: outside a browser.</summary>
    public const int NoPage = -93;

    /// <summary>A screenshot of the game that cannot be taken: no Game view, no camera of the game's drawing, a supersample there is none of, nowhere to keep it, or a picture wider or higher than the GPU draws; the message says which.</summary>
    public const int InvalidScreenshot = -94;

    /// <summary>A video of the game that cannot be recorded, or that failed as it was: no Game view, a size or rate it cannot be made at, nowhere to keep it, no encoder on the platform, or one that refused what it was given; the message says which.</summary>
    public const int InvalidRecording = -95;

    /// <summary>A game's languages or strings that cannot be used: a code that is no language's, a default not among the languages, a language the game does not have, or strings not in the form they are read in; the message says which.</summary>
    public const int InvalidStrings = -100;

    /// <summary>A session that could not be begun on disk: its folder, its log or its marker could not be made; the message says which and why.</summary>
    public const int InvalidSession = -101;

    /// <summary>A call into Java where there is none: anywhere but on Android.</summary>
    public const int NoJava = -102;

    /// <summary>What a call into Java threw, or why it could not be made - its class or its method not there; the message is Java's.</summary>
    public const int JavaException = -103;

    /// <summary>
    /// An entry point of an engine module - audio, UI, 3D and so on - called in a game's executable built without
    /// it, as nothing in the game used it when it was built; the message names the entry point and the module.
    /// </summary>
    public const int LeftOutOfBuild = -104;

    /// <summary>Data that cannot be encrypted or decrypted as asked: a key of the wrong length, a place to write it of the wrong size, or no random bytes from the platform.</summary>
    public const int InvalidEncryption = -105;

    /// <summary>The network could not do what it was asked: a port another program serves on, an address that names no machine, a socket the system will not give or can no longer read.</summary>
    public const int Network = -106;

    /// <summary>A video that cannot be played as asked: an entity with no Video Player, a sound track it has not, or a platform the engine has no decoder on.</summary>
    public const int Video = -107;

    /// <summary>A font made from pictures of its letters that cannot be made as an importer describes it: a size or a picture too large, a page that cannot be read, a letter not on its page.</summary>
    public const int InvalidFont = -108;

    /// <summary>A number that names no way a spline turns at a knot: they are 0 (auto), 1 (mirrored), 2 (broken) and 3 (corner).</summary>
    public const int UnknownKnotMode = -109;

    /// <summary>A terrain's heights or weights that cannot be what is asked: a file that cannot be read, is no terrain's, is of a version this engine does not read, or is cut short; a resolution there is none of; heights from another tool's file that are no square; or a layer there is none of.</summary>
    public const int InvalidTerrain = -110;

    /// <summary>A camera's clouds that cannot be what is asked: an entity that is no camera, a number that is not one, a share outside 0 to 1, a size not above 0, a band out of reach or upside down, or a quality there is none of.</summary>
    public const int InvalidClouds = -111;

    /// <summary>The host's records of its side of the Profiler's frames that are not whole records of its kinds.</summary>
    public const int InvalidProfile = -112;

    /// <summary>Vertex data could not describe a mesh; the message says how.</summary>
    public const int InvalidMesh = -34;

    /// <summary>An entity id named nothing the world holds.</summary>
    public const int EntityNotFound = -37;

    /// <summary>The entity exists and does not carry that component.</summary>
    public const int ComponentNotPresent = -38;

    /// <summary>The engine will not let a caller write that component's bytes.</summary>
    public const int ComponentNotWritable = -39;

    /// <summary>A path an asset cannot be loaded from: outside the asset root, or not a file of the kind asked for.</summary>
    public const int InvalidAssetPath = -41;

    /// <summary>
    /// A name an asset cannot be given: an empty one, or one of the engine's own primitives' names,
    /// which a scene finds the engine's meshes by.
    /// </summary>
    public const int InvalidAssetName = -42;

    /// <summary>An archetype number named nothing this world has built.</summary>
    public const int ArchetypeNotFound = -49;

    /// <summary>A window id named no window the engine opened beside its primary one.</summary>
    public const int WindowNotFound = -50;

    /// <summary>A request to open or change a window that cannot be honored.</summary>
    public const int InvalidWindowRequest = -51;

    /// <summary>
    /// Nothing in the world answers to a name: not the engine's, not one declared from C#, and not
    /// a type Bevy's registry knows as a component.
    /// </summary>
    public const int ComponentNotFound = -52;

    /// <summary>
    /// A value of a component with a Rust type of its own was asked to be made from bytes, which
    /// are not a value of it.
    /// </summary>
    public const int ComponentNotPlainData = -53;

    /// <summary>The component's type has no default the engine can reach through Bevy's registry.</summary>
    public const int ComponentHasNoDefault = -54;

    /// <summary>A list was asked of a component that is no list: only one declared with [AbyssList] holds items.</summary>
    public const int ComponentNotAList = -96;

    /// <summary>Items of a list were read or written past what it holds.</summary>
    public const int ListOutOfRange = -97;

    /// <summary>A text's handle names none: nothing held it, so it was let go of.</summary>
    public const int TextGone = -98;

    /// <summary>A message was written to the log at a severity the ABI does not number.</summary>
    public const int UnknownLogSeverity = -55;

    /// <summary>A path that names no enum the component holds, or a component Bevy's registry cannot reach.</summary>
    public const int ChoiceNotFound = -56;

    /// <summary>A value that is not one of the enum's, or that the enum would not take.</summary>
    public const int InvalidChoice = -57;

    /// <summary>A snapshot was put back into a world other than the one it was taken of.</summary>
    public const int SnapshotOfAnotherWorld = -58;

    /// <summary>A game mode the ABI does not number.</summary>
    public const int UnknownGameMode = -59;

    /// <summary>
    /// A file or folder the platform would not put in its trash, or that was not there; nothing was
    /// deleted.
    /// </summary>
    public const int NotTrashed = -61;

    /// <summary>
    /// An entity put where it cannot go: under itself, before an entity that is not a sibling there,
    /// or one the engine owns.
    /// </summary>
    public const int InvalidPlacement = -62;

    /// <summary>
    /// The platform's clipboard would not be read or written: another program has it open, or there
    /// is none to reach. The message says what the platform said.
    /// </summary>
    public const int ClipboardRefused = -63;

    /// <summary>A way of drawing the Scene panel the ABI does not number.</summary>
    public const int UnknownSceneDraw = -64;

    /// <summary>
    /// A panic was caught at the boundary. The world the call was in is poisoned by it, and every
    /// later call on it fails with <see cref="Poisoned"/>.
    /// </summary>
    public const int Panic = -99;

    /// <summary>
    /// A panic in an earlier call left the world unusable: it can only be disposed of. The message
    /// says what the panic was and where it was raised.
    /// </summary>
    public const int Poisoned = -60;
}

/// <summary>
/// One argument of a call into Java, or what kind its result is. Layout must match
/// <c>abyss_ffi::AbyssJavaArgument</c>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct NativeJavaArgument
{
    /// <summary>Its kind: 0 a <c>boolean</c>, 1 an <c>int</c>, 2 a <c>long</c>, 3 a <c>float</c>, 4 a <c>double</c>, 5 a <c>String</c>, 6 a <c>byte[]</c>; for a result alone, 7 nothing.</summary>
    public uint Kind;

    /// <summary>1 for a null <c>String</c> or <c>byte[]</c>.</summary>
    public uint Null;

    /// <summary>A <c>boolean</c>, 0 or 1, an <c>int</c> or a <c>long</c>.</summary>
    public long Integer;

    /// <summary>A <c>float</c> or a <c>double</c>.</summary>
    public double Real;

    /// <summary>A <c>String</c>'s UTF-8 or a <c>byte[]</c>'s bytes.</summary>
    public byte* Data;

    /// <summary>How many bytes <see cref="Data"/> holds.</summary>
    public uint Length;
}

/// <summary>
/// One column a native body expects. Layout must match <c>abyss_core::native::NativeColumn</c>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct NativeColumn
{
    /// <summary>Size of one element in bytes.</summary>
    public uint Size;

    /// <summary>Non-zero when the body writes the column.</summary>
    public uint Write;
}

/// <summary>
/// The game's clock as one frame, or one fixed step, sees it. Layout must match
/// <c>abyss_core::time::FrameTime</c>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct NativeFrameTime
{
    /// <summary>Seconds of the game's time since it started.</summary>
    public double Elapsed;

    /// <summary>Seconds of the game's time this frame - scaled, none while paused - or in a fixed step the step.</summary>
    public float Delta;

    /// <summary>Seconds that really passed since the previous frame.</summary>
    public float UnscaledDelta;

    /// <summary>How fast the game's clock runs.</summary>
    public float Scale;

    /// <summary>Seconds between two fixed steps.</summary>
    public float FixedDelta;

    /// <summary>How far the clock is past its last fixed step, as a part of a step from 0 to 1.</summary>
    public float FixedOverstep;

    /// <summary>1 where the world has a clock of Bevy's.</summary>
    public uint Clocked;

    /// <summary>How many fixed steps the game has taken since it started; in a fixed step, this one's number, from 1.</summary>
    public ulong FixedSteps;
}

/// <summary>Whether a filter requires a component's presence or its absence.</summary>
public enum FilterKind : uint
{
    /// <summary>The entity must have the component. Bevy's <c>With&lt;T&gt;</c>.</summary>
    With = 0,

    /// <summary>The entity must not have the component. Bevy's <c>Without&lt;T&gt;</c>.</summary>
    Without = 1,
}

/// <summary>What a recorded command does.</summary>
public enum CommandKind : uint
{
    /// <summary>Create entities, taking initial values from the payload.</summary>
    Spawn = 0,

    /// <summary>Remove entities named by packed ids in the payload.</summary>
    Despawn = 1,

    /// <summary>
    /// Give existing entities the archetype's components, with values from the payload.
    /// </summary>
    AddComponents = 2,

    /// <summary>Take the archetype's components away from entities named in the payload.</summary>
    RemoveComponents = 3,

    /// <summary>Make entities children of others; child ids then parent ids in the payload.</summary>
    SetParent = 4,

    /// <summary>Detach entities from their parents, named by packed ids in the payload.</summary>
    ClearParent = 5,

    /// <summary>
    /// Give entities a mesh and a material: entity ids, then mesh ids, then material ids.
    /// </summary>
    /// <remarks>
    /// A command of its own rather than an <see cref="AddComponents"/> because the components it
    /// inserts carry asset handles, which are not bytes a caller can supply.
    /// </remarks>
    SetMesh = 6,

    /// <summary>Give entities a material, keeping their meshes: entity ids, then material ids.</summary>
    SetMaterial = 7,

    /// <summary>
    /// Put entities, and everything under each, in a scene or in none: entity ids, then a scene id
    /// for each, zero for none.
    /// </summary>
    SetScene = 8,

    /// <summary>
    /// Play a clip on animators: entity ids, then clip ids, then a play for each - the fade in
    /// seconds as a float's bits in its low half, and how it loops in its high half: 0 as the clip
    /// says, 1 looping, 2 once - then a layer's key for each, 0 for the first, then a priority for
    /// each, an int's bits in the low half, then the action each play is asked about by.
    /// </summary>
    PlayClip = 9,

    /// <summary>Stop what animators play: entity ids, then a layer's key for each, 0 for every layer.</summary>
    StopClips = 10,

    /// <summary>
    /// Set a layer's weight on animators a controller runs: entity ids, then a layer's key for each,
    /// then a weight for each - the weight as a float's bits in its low half, and the seconds it goes
    /// there over as a float's bits in its high half.
    /// </summary>
    SetLayerWeight = 11,

    /// <summary>
    /// Give one entity's list its items: the archetype field is the list component, the count 1,
    /// and the payload the entity's id, how many items as a <c>u64</c>, and their bytes.
    /// </summary>
    SetList = 12,

    /// <summary>
    /// Give one entity a name, or take its name away: the count 1, and the payload the entity's id,
    /// how many bytes the name is as a <c>u64</c>, and its UTF-8, none for no name.
    /// </summary>
    SetName = 13,

    /// <summary>
    /// Start a tween of one entity: the count 1, and the payload the entity's id, eight <c>u32</c>s (seconds and
    /// delay as floats, ease, loops, flags, unit, how many numbers, how many bytes of names), the numbers it goes
    /// to, as many it starts from where flag 4 says, and the fields' names in UTF-8, one to a line.
    /// </summary>
    Tween = 14,

    /// <summary>
    /// Start a tween of one material's value: laid out as <see cref="Tween"/> is, the material's id where the
    /// entity's is, the unit unused, and the value's name where the fields' names are.
    /// </summary>
    MaterialTween = 15,
}

/// <summary>
/// One entity's list as the engine keeps it in the entity's row. Layout must match
/// <c>abyss_core::list::ListHeader</c>.
/// </summary>
/// <remarks>
/// Read in place, never copied into another row: its items are its own, and the engine frees them
/// when the component goes. Only <see cref="Len"/> is written from C#, inside the room it has.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct NativeListHeader
{
    /// <summary>Where the items are, or null while there is no room.</summary>
    public byte* Data;

    /// <summary>How many items it holds.</summary>
    public uint Len;

    /// <summary>How many it has room for.</summary>
    public uint Capacity;

    /// <summary>How big one item is, in bytes.</summary>
    public uint ItemSize;

    /// <summary>How aligned one item is.</summary>
    public uint ItemAlign;
}

/// <summary>One clip an animator plays. Layout must match <c>abyss_core::animation::ClipState</c>, 24 bytes.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct NativeClipState
{
    /// <summary>The clip's id.</summary>
    public ulong Clip;

    /// <summary>How far into it it is, in seconds.</summary>
    public float Time;

    /// <summary>How long it is, in seconds; zero until it has landed.</summary>
    public float Duration;

    /// <summary>How much of what is drawn it is.</summary>
    public float Weight;

    /// <summary>1 the clip last played, 2 it loops, 4 it played once and is done.</summary>
    public uint Flags;
}

/// <summary>One layer of an animator a controller runs. Layout must match <c>abyss_core::animation::states::LayerReport</c>, 32 bytes.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct NativeLayerReport
{
    /// <summary>How many of the state reports that follow are this layer's.</summary>
    public uint States;

    /// <summary>The state it plays, by its place in the layer; -1 for none.</summary>
    public int Current;

    /// <summary>A clip played over it from code, by its id; 0 for none.</summary>
    public ulong Action;

    /// <summary>How much of what is drawn that clip is.</summary>
    public float ActionWeight;

    /// <summary>That clip's priority.</summary>
    public int Priority;

    /// <summary>How much of the layer is laid over the layers under it: its weight times how far it is there; 1 for the first.</summary>
    public float Weight;

    /// <summary>Nothing; the layout's padding.</summary>
    public uint Reserved;
}

/// <summary>One state of an animator's layer. Layout must match <c>abyss_core::animation::states::StateReport</c>, 20 bytes.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct NativeStateReport
{
    /// <summary>How much of what is drawn its clip, or its blend space, is.</summary>
    public float Weight;

    /// <summary>1 its condition held, 2 its layer plays it, 4 it waits to be left, 8 its condition cannot be run or its blend space placed.</summary>
    public uint Flags;

    /// <summary>How many of the shares that follow the states are its blend space's points'; 0 for a state that plays a clip.</summary>
    public uint Points;

    /// <summary>Where its blend space's first field is.</summary>
    public float AtX;

    /// <summary>Where its blend space's second field is, on a plane.</summary>
    public float AtY;
}

/// <summary>One event a clip fired on an animator. Layout must match <c>abyss_core::animation::FiredEvent</c>, 32 bytes.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct NativeFiredEvent
{
    /// <summary>The animator, as a packed entity id.</summary>
    public ulong Animator;

    /// <summary>The clip's id.</summary>
    public ulong Clip;

    /// <summary>The event's time on the clip, in seconds.</summary>
    public float Time;

    /// <summary>How much of what is drawn the clip was.</summary>
    public float Weight;

    /// <summary>Which of the clip's events, in the order of their times.</summary>
    public uint Index;

    /// <summary>Nothing: the layout's padding.</summary>
    public uint Reserved;
}

/// <summary>
/// A cell of a Tilemap and what it holds. Layout must match <c>abyss_core::tilemap::TileCell</c>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct NativeTileCell
{
    /// <summary>The flag flipping a tile across.</summary>
    public const uint FlipX = 1;

    /// <summary>The flag flipping a tile up.</summary>
    public const uint FlipY = 1 << 1;

    /// <summary>How many tiles along X from the Tilemap's origin.</summary>
    public int X;

    /// <summary>How many tiles up Y.</summary>
    public int Y;

    /// <summary>The slice's identity, zero for none.</summary>
    public ulong Slice;

    /// <summary>Its flips, <see cref="FlipX"/> and <see cref="FlipY"/>.</summary>
    public uint Flags;

    /// <summary>Nothing: the layout's padding.</summary>
    public uint Reserved;
}

/// <summary>
/// Where a line of a Tilemap's outline is among its corners. Layout must match
/// <c>abyss_core::tilemap::TileOutlinePath</c>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct NativeTileOutlinePath
{
    /// <summary>The flag of a loop.</summary>
    public const uint Closed = 1;

    /// <summary>The flag of the top of one-way tiles.</summary>
    public const uint OneWay = 1 << 1;

    /// <summary>Its first corner, among all the lines'.</summary>
    public uint First;

    /// <summary>How many corners it has.</summary>
    public uint Count;

    /// <summary>What it is: <see cref="Closed"/> and <see cref="OneWay"/>.</summary>
    public uint Flags;

    /// <summary>Nothing: the layout's padding.</summary>
    public uint Reserved;
}

/// <summary>One recorded command. Layout must match <c>abyss_core::CommandHeader</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct NativeCommandHeader
{
    /// <summary><see cref="CommandKind"/> as its ABI representation.</summary>
    public uint Kind;

    /// <summary>
    /// The component set this command creates, adds, or removes; ignored for a despawn.
    /// </summary>
    public uint Archetype;

    /// <summary>Number of entities affected.</summary>
    public uint Count;

    /// <summary>Byte offset into the data blob where this command's payload starts.</summary>
    public uint DataOffset;
}

/// <summary>What applying a buffer did. Layout must match <c>abyss_core::CommandOutcome</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct NativeCommandOutcome
{
    /// <summary>Entities created.</summary>
    public uint Spawned;

    /// <summary>Entities removed.</summary>
    public uint Despawned;

    /// <summary>Live entities an add reached.</summary>
    public uint Added;

    /// <summary>Live entities a remove reached.</summary>
    public uint Removed;
}

/// <summary>What kind of value a component field holds.</summary>
/// <remarks>Mirrors <c>abyss_core::FieldKind</c>; the values are part of the ABI.</remarks>
public enum NativeFieldKind : uint
{
    /// <summary>32-bit float.</summary>
    F32 = 0,

    /// <summary>64-bit float.</summary>
    F64 = 1,

    /// <summary>Signed 32-bit integer.</summary>
    I32 = 2,

    /// <summary>Unsigned 32-bit integer.</summary>
    U32 = 3,

    /// <summary>Signed 64-bit integer.</summary>
    I64 = 4,

    /// <summary>Unsigned 64-bit integer.</summary>
    U64 = 5,

    /// <summary>A byte.</summary>
    U8 = 6,

    /// <summary>A one-byte boolean.</summary>
    Bool = 7,

    /// <summary>An entity, its bits as <c>Entity::to_bits</c> gives them; read, never written.</summary>
    Entity = 8,

    /// <summary>Signed 8-bit integer.</summary>
    I8 = 9,

    /// <summary>Signed 16-bit integer.</summary>
    I16 = 10,

    /// <summary>Unsigned 16-bit integer.</summary>
    U16 = 11,

    /// <summary>A text, by the handle of a string the engine keeps.</summary>
    Text = 12,
}

/// <summary>
/// One field of a component. Layout must match <c>abyss_ffi::AbyssFieldDescriptor</c>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct NativeFieldDescriptor
{
    /// <summary>Null-terminated field name, owned by the native library.</summary>
    public byte* Name;

    /// <summary>Byte offset from the start of the component.</summary>
    public uint Offset;

    /// <summary><see cref="NativeFieldKind"/> as its ABI representation.</summary>
    public uint Kind;

    /// <summary>How many values: 1 for a scalar, N for an array.</summary>
    public uint Count;
}

/// <summary>A resource a system touches. Layout must match <c>abyss_core::ResourceTerm</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct NativeResourceTerm
{
    /// <summary>Bevy component id of the resource.</summary>
    public uint ResourceId;

    /// <summary><see cref="ComponentAccess"/> as its ABI representation.</summary>
    public uint Access;
}

/// <summary>A presence constraint. Layout must match <c>abyss_core::QueryFilter</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct NativeQueryFilter
{
    /// <summary>Bevy component id.</summary>
    public uint ComponentId;

    /// <summary><see cref="FilterKind"/> as its ABI representation.</summary>
    public uint Kind;
}

/// <summary>
/// One pair of systems that cannot be in flight at the same time. Layout must match
/// <c>abyss_ffi::AbyssSystemConflict</c>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct NativeSystemConflict
{
    /// <summary>Component ids responsible, <see cref="ComponentCount"/> of them.</summary>
    public uint* Components;

    /// <summary>Id of the lower-numbered system.</summary>
    public uint FirstSystem;

    /// <summary>Id of the higher-numbered system.</summary>
    public uint SecondSystem;

    /// <summary>Number of entries in <see cref="Components"/>.</summary>
    public uint ComponentCount;

    /// <summary>Non-zero when the systems conflict on everything rather than named components.</summary>
    public uint Total;
}

/// <summary>How a query term intends to access its component.</summary>
public enum ComponentAccess : uint
{
    /// <summary>Read-only.</summary>
    Read = 0,

    /// <summary>Read/write. Included when change ticks are bumped.</summary>
    Write = 1,
}

/// <summary>
/// One file dragged over a window or dropped on it, without its path. Layout must match
/// <c>abyss_core::input::FileDrop</c>: 16 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct NativeFileDrop
{
    /// <summary>0 hovered, 1 dropped, 2 canceled.</summary>
    public uint Kind;

    /// <summary>Where its path starts in the paths read with it, in bytes.</summary>
    public uint PathStart;

    /// <summary>Bytes of UTF-8 in its path; zero for a cancel.</summary>
    public uint PathLength;

    /// <summary>Always zero.</summary>
    public uint Reserved;
}

/// <summary>
/// One entry of the engine's log, without its text. Layout must match <c>AbyssLogEntry</c> in
/// <c>abyss-ffi</c>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct NativeLogEntry
{
    /// <summary>Its place in the stream, counting from one.</summary>
    public ulong Sequence;

    /// <summary>How many entries before it, after the one asked after, the engine let go of.</summary>
    public ulong Missed;

    /// <summary>When it was said, in milliseconds since the Unix epoch.</summary>
    public long UnixMilliseconds;

    /// <summary>0 trace, 1 debug, 2 info, 3 warning, 4 error.</summary>
    public uint Severity;

    /// <summary>Bytes of UTF-8 naming who said it, first in the buffer.</summary>
    public uint TargetLength;

    /// <summary>Bytes of UTF-8 saying what, after the target.</summary>
    public uint MessageLength;

    /// <summary>Always zero.</summary>
    public uint Reserved;
}

/// <summary>
/// What a world is made with. Layout must match <c>AbyssWorldSetup</c> in <c>abyss-ffi</c>; each
/// field is read only when the bit it belongs to is in <see cref="Parts"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct NativeWorldSetup
{
    /// <summary>A window, and Bevy's input with it.</summary>
    public const uint Window = 1 << 0;

    /// <summary>The window waits for vertical blank when it presents.</summary>
    public const uint VSync = 1 << 1;

    /// <summary>The window is going to be docked in another application's.</summary>
    public const uint Embedded = 1 << 2;

    /// <summary>The asset server and the asset types, from <see cref="AssetRoot"/>.</summary>
    public const uint Assets = 1 << 3;

    /// <summary>The renderer, which needs the window.</summary>
    public const uint Rendering = 1 << 4;

    /// <summary>The renderer clears to <see cref="ClearColor"/>.</summary>
    public const uint ClearColor = 1 << 5;

    /// <summary>The window fills the screen it opens on without a border.</summary>
    public const uint Borderless = 1 << 6;

    /// <summary>The window cannot be resized.</summary>
    public const uint FixedSize = 1 << 7;

    /// <summary>Sound is heard: played to the platform's output rather than to nothing.</summary>
    public const uint Audio = 1 << 8;

    /// <summary>The window opens with its client area at <see cref="X"/> and <see cref="Y"/>.</summary>
    public const uint Placed = 1 << 9;

    /// <summary>The window opens maximized.</summary>
    public const uint Maximized = 1 << 10;

    /// <summary>The renderer's cameras draw with <see cref="CameraMsaa"/> samples where they say none of their own.</summary>
    public const uint CameraSamples = 1 << 11;

    /// <summary>The renderer has no GPU: its shader library is loaded and nothing is drawn, so it needs no window.</summary>
    public const uint NoGpu = 1 << 12;

    /// <summary>The window's title, null-terminated UTF-8, or null for the engine's default.</summary>
    public byte* Title;

    /// <summary>Where assets are read from, null-terminated UTF-8, or null for Bevy's default.</summary>
    public byte* AssetRoot;

    /// <summary>The linear RGBA the renderer clears to.</summary>
    public fixed float Clear[4];

    /// <summary>Which parts the world has, as the constants above.</summary>
    public uint Parts;

    /// <summary>The window's width in logical pixels.</summary>
    public uint Width;

    /// <summary>The window's height in logical pixels.</summary>
    public uint Height;

    /// <summary>Where the window's client area's top left corner goes on the desktop, in physical pixels, across.</summary>
    public int X;

    /// <summary>The same, down.</summary>
    public int Y;

    /// <summary>How many samples a 2D or 3D camera draws with where it says none of its own: 1 for none, 2, 4 or 8.</summary>
    public uint CameraMsaa;
}

/// <summary>One component a query touches. Layout must match <c>abyss_core::QueryTerm</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct NativeQueryTerm
{
    /// <summary>Bevy component id.</summary>
    public uint ComponentId;

    /// <summary><see cref="ComponentAccess"/> as its ABI representation.</summary>
    public uint Access;
}

/// <summary>
/// One contiguous block of entities, with a base pointer per queried component. Layout must match
/// <c>abyss_core::Chunk</c>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct NativeChunk
{
    /// <summary>Entity ids for this chunk's rows, <see cref="Count"/> of them.</summary>
    public ulong* Entities;

    /// <summary>One base pointer per query term, in term order.</summary>
    public byte** Columns;

    /// <summary>Number of rows in this chunk.</summary>
    public uint Count;

    /// <summary>Reserved; always zero.</summary>
    public uint Reserved;
}

/// <summary>
/// Raw P/Invoke bindings for <c>abyss_ffi</c>. Nothing here validates anything; use
/// <c>Abyss.Core</c> unless you are extending the engine itself.
/// </summary>
public static unsafe partial class AbyssFfi
{
    /// <summary>Name of the native shared library, without platform prefix or extension.</summary>
    public const string Library = "abyss_ffi";

    /// <summary>
    /// ABI version this binding was written against. Checked once at world creation so that a
    /// mismatched native library is a clear startup error rather than memory corruption.
    /// </summary>
    public const uint ExpectedAbiVersion = 255;

    /// <summary>Returns the native library's ABI version.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial uint abyss_abi_version();

    /// <summary>
    /// Copies the calling thread's last error message into <paramref name="buffer"/> as UTF-8,
    /// returning the message's full byte length (which may exceed <paramref name="capacity"/>).
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_last_error_message(byte* buffer, uint capacity);

    /// <summary>Reads the calling thread's last error message.</summary>
    public static string LastErrorMessage()
    {
        int length = abyss_last_error_message(null, 0);
        if (length <= 0)
        {
            return string.Empty;
        }

        Span<byte> buffer = length <= 512 ? stackalloc byte[length] : new byte[length];
        fixed (byte* p = buffer)
        {
            int written = abyss_last_error_message(p, (uint)length);
            return System.Text.Encoding.UTF8.GetString(buffer[..Math.Min(written, length)]);
        }
    }

    /// <summary>Throws <see cref="AbyssException"/> unless <paramref name="status"/> is Ok.</summary>
    /// <param name="status">What the native call returned.</param>
    /// <param name="operation">
    /// What failed. Left out, it is the call passed as <paramref name="status"/>, so the message names the function
    /// actually called; name it where <paramref name="status"/> is a variable.
    /// </param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ThrowIfFailed(int status, [CallerArgumentExpression(nameof(status))] string operation = "")
    {
        if (status != AbyssStatus.Ok)
        {
            throw new AbyssException(status, FunctionOf(operation), LastErrorMessage());
        }
    }

    /// <summary>The function a call expression calls: <c>abyss_x</c> for <c>AbyssFfi.abyss_x(handle, ...)</c>; a plain name as it is.</summary>
    private static string FunctionOf(string operation)
    {
        int open = operation.IndexOf('(');
        string called = open > 0 ? operation[..open] : operation;
        return called[(called.LastIndexOf('.') + 1)..].Trim();
    }
}

/// <summary>An error reported by the native engine core.</summary>
public sealed class AbyssException : Exception
{
    internal AbyssException(int status, string operation, string detail)
        : base($"{operation} failed with status {status}: {detail}")
    {
        Status = status;
        Operation = operation;
        Detail = detail;
    }

    /// <summary>What the engine said went wrong, without the operation and status before it.</summary>
    public string Detail { get; }

    /// <summary>The <see cref="AbyssStatus"/> code the native call returned.</summary>
    public int Status { get; }

    /// <summary>The operation that failed.</summary>
    public string Operation { get; }
}
