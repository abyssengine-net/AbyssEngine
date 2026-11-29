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

    /// <summary>A provider of particle colliders that cannot be registered: written against another version of the contract, or with no id.</summary>
    public const int InvalidParticleColliders = -83;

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
    /// each, an int's bits in the low half.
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
    public const uint ExpectedAbiVersion = 205;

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

    /// <summary>Says something into the engine's log. Both strings are UTF-8 of the given length.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_log_write(
        uint severity,
        byte* target,
        uint targetLength,
        byte* message,
        uint messageLength);

    /// <summary>
    /// Moves a file or a folder, and everything in it, to the platform's trash. The path is UTF-8 of
    /// the given length, and whole.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_trash_put(byte* path, uint pathLength);

    /// <summary>
    /// Reads the text on the platform's clipboard into <paramref name="text"/>, as null-terminated
    /// UTF-8, when <paramref name="capacity"/> holds it; <paramref name="outWritten"/> always gets the
    /// bytes it needs, and <paramref name="outFound"/> zero when there is no text.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_clipboard_text(byte* text, uint capacity, uint* outWritten, uint* outFound);

    /// <summary>Puts UTF-8 text of the given length on the platform's clipboard.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_clipboard_set_text(byte* text, uint textLength);

    /// <summary>Lets go of the platform's clipboard, handing what was copied on where the platform needs it to be.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_clipboard_release();

    /// <summary>Opens a web page's link: in the system's browser, or in a new tab where the game plays in a browser.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_open_link(string url);

    /// <summary>Says whether the browser asks before the game's page is left, nonzero for yes; nothing outside a browser.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_hold_leave(uint held);

    /// <summary>
    /// Calls <paramref name="function"/> of the game's <c>web/&lt;script&gt;.js</c> with <paramref name="args"/>,
    /// UTF-8 holding a JSON array, as call <paramref name="call"/>. <paramref name="outKind"/> gets what the
    /// page said: 0 a value, its JSON text 0 of <see cref="abyss_page_text"/>; 1 a promise, settled later
    /// (<see cref="abyss_page_take_settled"/>); 2 an error, its message text 0.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_page_call(string script, string function, byte* args, uint argsLength, uint call, int* outKind);

    /// <summary>Takes the oldest settled call to the page: its number, whether it was kept, its text 0 of <see cref="abyss_page_text"/>; <paramref name="outTaken"/> is zero when none has settled.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_page_take_settled(uint* outCall, int* outOk, int* outTaken);

    /// <summary>Takes the oldest call from the page to a <c>[JSExport]</c> method: its number, and its arguments, class and method as texts 0, 1 and 2 of <see cref="abyss_page_text"/>; <paramref name="outTaken"/> is zero when there is none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_page_take_call(uint* outCall, int* outTaken);

    /// <summary>Reads the page's text <paramref name="which"/> of the last call, settled call or call taken, as null-terminated UTF-8, in the two-call shape.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_page_text(uint which, byte* text, uint capacity, uint* outWritten);

    /// <summary>Answers the page's call <paramref name="call"/> to a <c>[JSExport]</c> method: UTF-8 JSON of what it gave where <paramref name="ok"/> is not zero, or why it failed.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_page_resolve(uint call, int ok, byte* text, uint textLength);

    /// <summary>Reads the sequence number of the newest entry in the log, or zero.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_log_latest(ulong* outSequence);

    /// <summary>
    /// Reads the first entry after <paramref name="after"/>, copying its target and message into
    /// <paramref name="text"/> when <paramref name="capacity"/> holds both.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_log_read(
        ulong after,
        NativeLogEntry* outEntry,
        byte* text,
        uint capacity,
        uint* outFound);

    /// <summary>
    /// Creates a world with what <c>setup</c> names, then the game's plugins. A null <c>setup</c> is
    /// a world with none of it.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_create(NativeWorldSetup* setup, nint* outWorld);

    /// <summary>Destroys a world. Null is a no-op.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void abyss_world_destroy(nint world);

    /// <summary>Reads the world's structural version.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_version(nint world, ulong* outVersion);

    /// <summary>Reads the live entity count. Diagnostic only; walks entity metadata.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_entity_count(nint world, uint* outCount);

    /// <summary>Advances the world's change tick.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_tick(nint world);

    /// <summary>Runs one frame of Bevy's own schedule; writes 0 if a plugin is still starting.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_bevy_update(nint world, int* outRan);

    /// <summary>Describes the GPU the renderer is running on; empty until the device is built.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_adapter(nint world, byte* buffer, uint capacity, uint* outWritten);

    /// <summary>Changes the color the window is cleared to.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_set_clear_color(nint world, float* color);

    /// <summary>Reports the shape of the input snapshot, so a mirror can be checked.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_layout(
        uint* outSize,
        uint* outAlign,
        uint* outKeyCount,
        uint* outKeyWords);

    /// <summary>Writes the keyboard and mouse state as the game has them.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_read(nint world, void* outState);

    /// <summary>Writes the primary window's keyboard and mouse state, whoever it is for.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_read_window(nint world, void* outState);

    /// <summary>Reports the size of an action's state and how many gamepad buttons and axes there are, so a mirror can be checked.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_action_layout(uint* outSize, uint* outPadButtons, uint* outPadAxes);

    /// <summary>Uses the game's input actions, the text of <c>settings/input.json</c>, from the next frame, every player starting again or, with <paramref name="keep"/>, keeping its maps and what it holds; says how many actions there are.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_use_actions(nint world, string json, uint keep, uint* outCount);

    /// <summary>Says what of the devices the game has, whether the engine puts its cursor on the window, and where its picture is and the size of the game it shows (its own where either is zero).</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_set_gate(nint world, uint keyboardMouse, uint pads, uint cursor, uint hasPicture, ulong window, float x, float y, float width, float height, float gameWidth, float gameHeight);

    /// <summary>Starts listening for the next key, mouse button, gamepad button or stick pushed past halfway, or stops.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_listen(nint world, uint on, uint mouse);

    /// <summary>What has been heard since listening began: a kind (zero for nothing), a number and, for a stick, a sign.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_listened(nint world, uint* outKind, uint* outNumber, int* outSign);

    /// <summary>Says what the game asks of the cursor: held, and hidden.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_set_cursor(nint world, uint locked, uint hidden);

    /// <summary>What the game asks of the cursor.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_cursor(nint world, uint* outLocked, uint* outHidden);

    /// <summary>Copies a player's actions this frame, as many as <paramref name="capacity"/> holds, says how many there are, and the device the player last used.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_action_states(nint world, uint player, void* outStates, uint capacity, uint* outCount, void* outDevice);

    /// <summary>Where the mouse's cursor is over the game's picture for a player, in the game's logical pixels, and whether it is over it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_pointer(nint world, uint player, float* outAt, uint* outOn);

    /// <summary>Uses a game's languages, a code a line, its default among them, and whether a string missing from the language in use is looked for in those it falls back to; none turns localization off.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_configure(nint world, string languages, string defaultLanguage, uint fallsBack);

    /// <summary>Puts a language's strings in, in the form the engine reads them, in place of what it had.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_set_strings(nint world, string language, byte* bytes, ulong length);

    /// <summary>Says the localized asset at <c>path</c> shows the file at <c>file</c>, or its default for null, in place.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localized_use(nint world, string path, string? file);

    /// <summary>Uses one of the game's languages.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_set_language(nint world, string code);

    /// <summary>The language in use as null-terminated UTF-8 where <paramref name="capacity"/> holds it, the bytes it needs, and how many times the language or any strings have changed.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_language(nint world, byte* outText, uint capacity, uint* outWritten, ulong* outVersion);

    /// <summary>A string of a table, by its identity's 16 bytes and its entry, filled in with its arguments, as the player is shown it; its UTF-8 where <paramref name="capacity"/> holds it, its length, and whether any language it is looked for in has it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_format(nint world, byte* table, uint entry, byte* arguments, ulong argumentsLength, byte* outText, uint capacity, uint* outWritten, uint* outFound);

    /// <summary>Makes an element's text a table's entry, the table by the identity a file writes, filled in with its arguments: now, and again as the language changes.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_localize(nint world, ulong entity, string table, uint entry, string name, byte* arguments, ulong argumentsLength);

    /// <summary>Stops filling an element's text from the game's strings: it says what it was written as again.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_unlocalize(nint world, ulong entity);

    /// <summary>The languages the engine knows by name, a line each, code, English name and own name apart by tabs, as null-terminated UTF-8 where <paramref name="capacity"/> holds it, and the bytes it needs.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_known(byte* outText, uint capacity, uint* outWritten);

    /// <summary>The language the system is set to, as null-terminated UTF-8 where <paramref name="capacity"/> holds it, empty where it does not say, and the bytes it needs.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_system(byte* outText, uint capacity, uint* outWritten);

    /// <summary>Which of the languages, a code a line, a wanted one is best given, by its place in them; -1 for none of the same language.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_best_match(string wanted, string languages, int* outIndex);

    /// <summary>A language's code as BCP 47 writes it, as null-terminated UTF-8 where <paramref name="capacity"/> holds it, the bytes it needs, and whether it is a code at all.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_canonical(string code, byte* outText, uint capacity, uint* outWritten, uint* outValid);

    /// <summary>Has numbers written in <paramref name="digits"/> (0 each language's, 1 Latin, 2 each language's own), and the game shown right to left whatever its language where <paramref name="pseudoRightToLeft"/> is not 0.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_set_options(nint world, uint digits, uint pseudoRightToLeft);

    /// <summary>Whether a language is written right to left.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_right_to_left(string code, uint* outRightToLeft);

    /// <summary>A value of a kind written as the language in use writes it in a style, as null-terminated UTF-8, and whether the style is one of its kind's.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_value(nint world, uint kind, string value, string style, byte* outText, uint capacity, uint* outWritten, uint* outFound);

    /// <summary>The plural categories a language has, a bit for each by its number.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_categories(string code, uint* outCategories);

    /// <summary>The plural category a number as written takes in a language, by its number.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_localization_select(string code, string number, uint* outCategory);

    /// <summary>Puts a player's own bindings in place of the game's from the next frame, as JSON says them.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_set_overrides(nint world, uint player, string json);

    /// <summary>Whether a player has a map, numbered as the maps are written, on.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_map_enabled(nint world, uint player, uint map, uint* outEnabled);

    /// <summary>Switches a player's map on or off from the next frame.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_set_map_enabled(nint world, uint player, uint map, uint enabled);

    /// <summary>Writes a key going down or up, as a keyboard would; read on the next frame.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_inject_key(nint world, uint key, uint down);

    /// <summary>Writes a mouse button, by its bit, going down or up.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_inject_mouse_button(nint world, uint button, uint down);

    /// <summary>Writes the mouse moving, down positive.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_inject_mouse_motion(nint world, float x, float y);

    /// <summary>Writes the mouse's wheel turning, in lines.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_inject_scroll(nint world, float x, float y);

    /// <summary>Connects a gamepad that is not there, made by a maker where it says one (zero for none), and says its entity.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_inject_pad(nint world, uint vendor, ulong* outPad);

    /// <summary>Disconnects a gamepad.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_inject_pad_gone(nint world, ulong pad);

    /// <summary>Writes a gamepad's button at a value, zero to one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_inject_pad_button(nint world, ulong pad, uint button, float value);

    /// <summary>Writes a gamepad's stick axis at a value, negative one to one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_inject_pad_axis(nint world, ulong pad, uint axis, float value);

    /// <summary>The sizes of the event and the wanted document a game's interface crosses in, so mirrors can be checked.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_layout(uint* outEventSize, uint* outWantedSize);

    /// <summary>Shows the tree under a root as the UI document an entity's UI Document shows.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_show(nint world, ulong root, ulong owner);

    /// <summary>Every UI Document and the root of the document shown for it; kept by the world until the next call.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_wanted(nint world, void** outWanted, uint* outCount);

    /// <summary>Makes a scene a UI document being edited, everything in it a draft no query sees, or a scene again; writes how many entities are in it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_set_draft(nint world, ulong scene, uint draft, uint* outCount);

    /// <summary>Draws a draft scene on the canvas: into a paint texture of a size, laid out as a screen of a size.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_canvas_show(nint world, ulong scene, uint texture, uint width, uint height, float screenWidth, float screenHeight);

    /// <summary>Stops drawing the canvas, its copy taken away.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_canvas_hide(nint world);

    /// <summary>The elements of the draft drawn under a point of the canvas's picture, as shares of its size, the one on top first; a null buffer asks how many.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_canvas_pick(nint world, float x, float y, ulong* outElements, uint capacity, uint* outWritten, uint* outTotal);

    /// <summary>Where an element of the draft is drawn on the canvas: its four corners as shares of the picture's size, and whether it is drawn.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_canvas_corners(nint world, ulong element, float* outCorners, uint* outDrawn);

    /// <summary>Each field of an element of the draft a stylesheet's rule sets as it is drawn on the canvas, with the rule, as JSON.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_canvas_rules(nint world, ulong element, byte* output, uint capacity, uint* written);

    /// <summary>Takes a template's instance built under an element into the document that element is part of, writing that document's root.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_show_template(nint world, ulong root, ulong* host);

    /// <summary>Every rule of the document's sheets applying to an element drawn on the canvas, with the elements of the draft it applies to, as JSON.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_canvas_matched(nint world, byte* output, uint capacity, uint* written);

    /// <summary>What a selector can name an element of the draft by on the canvas - its kind, its name, its classes - as JSON, or <c>null</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_canvas_named(nint world, ulong element, byte* output, uint capacity, uint* written);

    /// <summary>Holds an element of the draft in states on the canvas, a bit each, or lets it go with none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_canvas_hold(nint world, ulong element, uint states);

    /// <summary>How an element of the draft is laid out on the canvas, in the document's pixels: seven numbers, and the element drawn for it, zero where none is.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_canvas_laid(nint world, ulong element, float* outLaid, ulong* outDrawn);

    /// <summary>The entities of the UI document shown under a root, the root first; kept by the world until the next call.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_parts(nint world, ulong root, ulong** outParts, uint* outCount);

    /// <summary>What the shown UI documents' elements did since the last call; kept by the world until the next call.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_events(nint world, void** outEvents, uint* outCount);

    /// <summary>An element's text as UTF-8, copied where <paramref name="capacity"/> holds it; its length, and whether it has text.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_text(nint world, ulong entity, byte* outText, uint capacity, uint* outWritten, uint* outHas);

    /// <summary>Shows an instance asked for as a UI document in the frame it is built; owner zero forgets it, root zero forgets all.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_expect(nint world, ulong root, ulong owner);

    /// <summary>Gives an element the interface's focus (zero only asks), and says which has it now.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_focus(nint world, ulong entity, ulong* outFocused);

    /// <summary>Engages a panel in the world (zero only asks), and says which is engaged now.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_engage(nint world, ulong panel, ulong* outEngaged);

    /// <summary>Lets go of the panel in the world engaged; one where one was.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_release(nint world, uint* outReleased);

    /// <summary>The panel in the world in front of the player, which Submit engages; zero for none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_panel_in_front(nint world, ulong* outPanel);

    /// <summary>A stylesheet's rules, as JSON, each with where it and its declarations are written. Needs no world.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_sheet_outline(byte* text, uint length, byte* output, uint capacity, uint* outWritten);

    /// <summary>Why a selector is none flair reads, nested in a rule or not; empty where it is one. Needs no world.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_selector_problem(byte* selector, uint length, uint nested, byte* output, uint capacity, uint* outWritten);

    /// <summary>Every property a stylesheet's rule can set, as JSON.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_sheet_properties(nint world, byte* output, uint capacity, uint* outWritten);

    /// <summary>What a rule of a stylesheet sets, as JSON.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_sheet_values(nint world, byte* text, uint length, uint rule, byte* output, uint capacity, uint* outWritten);

    /// <summary>A stylesheet's text with an edit done to it, and one; or why it cannot be, and zero.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_sheet_edit(nint world, byte* text, uint length, byte* edit, uint editLength, byte* output, uint capacity, uint* outWritten, uint* outDone);

    /// <summary>Why a value is none flair reads for a property; empty where it is one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_sheet_value_problem(nint world, byte* css, uint cssLength, byte* value, uint valueLength, byte* output, uint capacity, uint* outWritten);

    /// <summary>Presses an element as a click on it would: for a test of a game's interface.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_simulate_click(nint world, ulong entity);

    /// <summary>Gives an element the <paramref name="length"/> bytes of UTF-8 at <paramref name="text"/>, making it a text element where it was none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_set_text(nint world, ulong entity, byte* text, uint length);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_set_image(nint world, ulong entity, ulong image, float* region);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_move(nint world, ulong entity, float x, float y);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_pointer(nint world, float* outAt, uint* outOn);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_open(nint world, ulong first, ulong last, uint modal, int sortOrder, ulong* outOwner);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_light_set(nint world, ulong entity, void* light);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_light(nint world, ulong entity, void* outLight);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_set_ambient(nint world, ulong camera, void* ambient);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_ambient(nint world, ulong camera, void* outAmbient, uint* outOwn);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_display_apply(nint world, void* settings);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_display(nint world, void* outSettings);

    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_display_frame_rate(nint world, float* outRate);

    /// <summary>The part of the screen nothing covers, as how far in from each edge it starts, in logical pixels, laid out as <c>abyss_core::display::SafeArea</c>: an iPhone's notch, rounded corners and home bar outside it; none on a desktop.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_display_safe_area(nint world, void* outSafe);

    /// <summary>The refresh rates the game's display shows, highest first: as many as <paramref name="capacity"/> to <paramref name="outRates"/>, how many there are, which may be more, and the one it shows now, 0 where it is not known.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_display_refresh_rates(nint world, float* outRates, uint capacity, uint* outCount, float* outNow);

    /// <summary>The ways the game's screen can be shown, largest first: as many as <paramref name="capacity"/> to <paramref name="outModes"/>, a <c>ScreenModeRecord</c> each, and how many there are, which may be more.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_display_screen_modes(nint world, void* outModes, uint capacity, uint* outCount);

    /// <summary>The screens the game can be shown on, the primary first: as many as <paramref name="capacity"/> to <paramref name="outScreens"/>, a <c>ScreenRecord</c> each, and how many there are; their names one after another to <paramref name="outNames"/> where all fit; and the place of the one it is on now, -1 for none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_display_screens(nint world, void* outScreens, uint capacity, uint* outCount, byte* outNames, uint namesCapacity, uint* outNamesLength, int* outNow);

    /// <summary>Adds (1), takes away (2) or toggles (3) one of an element's classes, its name the <paramref name="length"/> bytes of UTF-8 at <paramref name="name"/>, or asks after it (0); whether it has it after.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_class(nint world, ulong entity, byte* name, uint length, uint change, uint* outHas);

    /// <summary>The value an element holds - a toggle's, one or zero, a slider's, a dropdown's picked option's place - and what holds it: zero none, one a toggle, two a slider, three a dropdown.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_value(nint world, ulong entity, float* outValue, uint* outKind);

    /// <summary>Sets the value an element holds: a toggle on for anything but zero, a slider to it kept in its range; its class is not told.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_set_value(nint world, ulong entity, float value);

    /// <summary>A dropdown's options' words, in order, each ended by U+001E, as UTF-8 where <paramref name="capacity"/> bytes hold them; <paramref name="outWritten"/> how many bytes they are.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_dropdown_options(nint world, ulong entity, byte* outText, uint capacity, uint* outWritten);

    /// <summary>Gives a dropdown the options whose words are the <paramref name="length"/> bytes of UTF-8 at <paramref name="words"/>, each ended by U+001E.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_dropdown_set_options(nint world, ulong entity, byte* words, uint length);

    /// <summary>Opens a dropdown's list for one, closes it for zero, or only asks above one; writes whether it is open after.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_dropdown_open(nint world, ulong entity, uint open, uint* outOpen);

    /// <summary>Mirrors a node the game spawned, and what is under it, while the game is shown right to left, for not zero; or no longer, for zero.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_mirror(nint world, ulong entity, uint mirrored);

    /// <summary>Says the game is on a touch screen for one, or not for zero, or only asks above one; writes whether it is taken to be after.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_touch(nint world, uint touch, uint* outTouch);

    /// <summary>Gives the project's interface a theme: the stylesheet the <paramref name="length"/> bytes of JSON at <paramref name="json"/> name, or none for <c>null</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_set_theme(nint world, byte* json, uint length);

    /// <summary>Reads the stylesheet at the path of the <paramref name="length"/> bytes of UTF-8 at <paramref name="path"/> again, and restyles what it styles.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_reload_style_sheet(nint world, byte* path, uint length);

    /// <summary>Lays a game's interface out for a reference resolution, scaled with the screen from there.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_set_reference(nint world, float width, float height, float matchHeight, uint on);

    /// <summary>Keeps the player's data in a folder, or nowhere where it is null.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preferences_use_folder(nint world, string? folder);

    /// <summary>Keeps the player's data where a game of this company and product keeps it on this platform.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preferences_use_game(nint world, string company, string product);

    /// <summary>The player's folder as UTF-8, copied where <paramref name="capacity"/> holds it; its length, and whether there is one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preferences_folder(nint world, byte* outText, uint capacity, uint* outWritten, uint* outHas);

    /// <summary>Begins the process's session on disk in a folder: its log file, named by <paramref name="name"/>, and its marker.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_session_begin(string folder, string name, string version, uint keep);

    /// <summary>The sessions the begun one found had never ended, a line each, as UTF-8, copied where <paramref name="capacity"/> holds them; their length.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_session_ended(byte* outText, uint capacity, uint* outWritten);

    /// <summary>The session's log file as UTF-8, copied where <paramref name="capacity"/> holds it; its length, none while no session is begun.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_session_log(byte* outText, uint capacity, uint* outWritten);

    /// <summary>Writes what the session's log holds unwritten to its file now.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_session_flush();

    /// <summary>Ends the process's session well: its marker deleted.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_session_end();

    /// <summary>When a file was made, in nanoseconds since the Unix epoch, as its file system keeps it; found zero where it keeps none.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_file_made(string path, out long unixNanoseconds, out byte found);

    /// <summary>Writes bytes as a player's file, whole or not at all.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preferences_write(nint world, string name, byte* bytes, uint length);

    /// <summary>Reads a player's file: its bytes, kept by the world until the next read, or found zero.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preferences_read(nint world, string name, byte** outBytes, uint* outLength, uint* outFound);

    /// <summary>Deletes a player's file, saying whether there was one.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preferences_delete(nint world, string name, uint* outExisted);

    /// <summary>The ids of the camera and light the renderer spawned.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_entities(
        nint world,
        ulong* outCamera,
        ulong* outLight,
        uint* outFound);

    /// <summary>How many entities the renderer decided to draw on the last frame.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_visible_count(nint world, uint* outCount);

    /// <summary>Draws the game's cameras into a paint texture of a size, rather than into a window.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_show_game(nint world, uint texture, uint width, uint height, float scale);

    /// <summary>
    /// Asks for a screenshot of the game as the Game view draws it, at a size (the view's own where either is zero),
    /// supersampled, saved as a PNG at <paramref name="path"/> where it is not null and put on the clipboard where
    /// <paramref name="copy"/> is not zero; its number to <paramref name="outId"/>.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_screenshot_take(nint world, uint width, uint height, uint supersample, string? path, uint copy, uint* outId);

    /// <summary>Takes the oldest screenshot taken: its number and whether it was kept; <paramref name="outTaken"/> is zero when none has been.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_screenshot_finished(nint world, uint* outId, int* outKept, int* outTaken);

    /// <summary>
    /// Starts recording a video of the game as the Game view draws it into the MP4 at <paramref name="path"/>: so many pictures a
    /// second, of a quality (0 Low, 1 Medium, 2 High), its clock stepped where <paramref name="steady"/> is not zero, its sound kept
    /// where <paramref name="sound"/> is not zero; its number to <paramref name="outId"/>.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_record_start(nint world, string path, uint fps, uint quality, uint steady, uint sound, uint* outId);

    /// <summary>Stops the video being recorded, which is finished once its last pictures are in.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_record_stop(nint world);

    /// <summary>Whether a video is being recorded (0 none, 1 recording, 2 being finished), and how many seconds of it are kept.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_record_state(nint world, uint* outState, double* outSeconds);

    /// <summary>Takes the oldest video finished: its number, its pictures, whether it was written and its path; <paramref name="outTaken"/> is zero when none has been, or when its path needs more than <paramref name="capacity"/> bytes.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_record_finished(nint world, uint* outId, ulong* outPictures, int* outWritten, byte* outPath, uint capacity, uint* outPathWritten, int* outTaken);

    /// <summary>Has the preview's camera draw into a paint texture of a size: an editor's picture of one model.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preview_show(nint world, uint texture, uint width, uint height, float scale);

    /// <summary>Stops the preview's camera drawing.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preview_hide(nint world);

    /// <summary>Makes an entity and everything under it the model the preview shows, or none for 0.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preview_adopt(nint world, ulong root);

    /// <summary>Turns the preview's camera round its model.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_preview_orbit(nint world, float yaw, float pitch, float zoom);

    /// <summary>How many of the game's cameras are drawing: active, and not the engine's.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_game_cameras(nint world, uint* outCount);

    /// <summary>
    /// How many of the game's sprites none of its cameras draws: every one shown, where no 2D
    /// camera of the game's is drawing.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_unseen_sprites(nint world, uint* outCount);

    /// <summary>
    /// Fills a buffer of <c>Abyss.Core.RayHit</c>s with the entities whose drawn meshes and sprites
    /// a ray passes through, topmost first; <c>outTotal</c> says how many, so a null buffer asks.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_cast_ray(
        nint world,
        float ox,
        float oy,
        float oz,
        float dx,
        float dy,
        float dz,
        void* outHits,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>
    /// Fills a buffer of <c>Abyss.Core.SceneMarker</c>s with every light and camera the editor's
    /// Scene panel marks; <c>outTotal</c> says how many there are, so a null buffer asks.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_scene_markers(
        nint world,
        void* outMarkers,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>
    /// Fills a buffer of <c>Abyss.Core.SceneBone</c>s with every joint of every skin the editor's
    /// Scene panel draws the bones of; <c>outTotal</c> says how many there are, so a null buffer
    /// asks.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_scene_bones(
        nint world,
        void* outBones,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>
    /// Has the editor's Scene panel draw the scene shaded, as a wireframe or both, and writes how
    /// it is drawn: shaded where the GPU draws no lines.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_set_scene_draw(nint world, uint draw, uint* outDrawn);

    /// <summary>
    /// Has the editor's Scene panel draw its grid, or not, upright on the XY plane for its 2D view
    /// or on the ground; asked again the same, it writes nothing.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_set_scene_grid(nint world, uint shown, uint upright);

    /// <summary>Draws triangles and lines in the editor's Scene panel under a name, replacing what was drawn under it.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_set_scene_drawing(nint world, string name, float* triangles, uint triangleCorners, float* fill, float* lines, uint lineCorners, float* lineColor);

    /// <summary>Draws triangles and lines flat in the editor's Scene panel, on the XY plane at a depth over what a scene draws in 2D, under a name, replacing what was drawn under it.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_set_scene_drawing_2d(nint world, string name, float* triangles, uint triangleCorners, float* fill, float* lines, uint lineCorners, float* lineColor, float depth);

    /// <summary>Takes away what was drawn in the editor's Scene panel under a name.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_forget_scene_drawing(nint world, string name);

    /// <summary>
    /// Has the editor's Scene panel lit by the scene's own lights, or by the editor's; asked again the
    /// same, it writes nothing.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_set_scene_lighting(nint world, uint shown);

    /// <summary>
    /// Has the editor's Scene panel draw the sky the game's camera draws, or its clear color; asked
    /// again the same, it writes nothing.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_set_scene_sky(nint world, uint shown);

    /// <summary>
    /// Fills a buffer of packed entities with those seen in a rectangle of the view an
    /// <c>Abyss.Core.Lens</c> sees, each once; <c>outTotal</c> says how many there are, so a null
    /// buffer asks.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_seen_in(
        nint world,
        void* lens,
        float fromX,
        float fromY,
        float toX,
        float toY,
        ulong* outEntities,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>
    /// Fills a buffer of <c>Abyss.Core.OutlineEdge</c>s with the outline of what the picked entities
    /// draw, and of what is under them, seen through an <c>Abyss.Core.Lens</c>; <c>outTotal</c> says
    /// how many there are, so a null buffer asks.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_outline(
        nint world,
        ulong* picked,
        uint pickedCount,
        void* lens,
        void* outEdges,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>
    /// Fills a buffer of <c>Abyss.Core.Placement</c>s with each picked entity the editor's move,
    /// rotate and scale handles can move; never more than were picked, and <c>outTotal</c> says how
    /// many.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_placements(
        nint world,
        ulong* picked,
        uint pickedCount,
        void* outPlacements,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>
    /// Gives each entity of a buffer of <c>Abyss.Core.Placed</c>s its transform, working out at once
    /// where it and what is under it are; all of them or none.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_place(nint world, void* moves, uint count);

    /// <summary>
    /// Starts preparing what a game will draw: mesh <c>meshes[i]</c> with material <c>materials[i]</c>
    /// for each of <c>drawCount</c>, and the instance under each of <c>roots</c>, drawn once where
    /// nobody sees it; the batch goes to <c>outBatch</c>.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_prepare(
        nint world,
        ulong* meshes,
        ulong* materials,
        uint drawCount,
        ulong* roots,
        uint rootCount,
        ulong* outBatch);

    /// <summary>Writes 1 to <c>outDone</c> once a batch of <c>abyss_prepare</c> is done, 0 while it is being prepared.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_prepared(nint world, ulong batch, uint* outDone);

    /// <summary>
    /// Fills a buffer of <c>Abyss.Core.GizmoSegment</c>s with the lines a game's gizmos last drew; null
    /// with no capacity asks how many there are.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_game_gizmos(nint world, void* outSegments, uint capacity, uint* outWritten, uint* outTotal);

    /// <summary>
    /// Says which entities the editor has picked, for a game's systems to read, and writes back those of
    /// them in the world, each once; a buffer as long as what was picked holds them all.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_select(nint world, ulong* picked, uint pickedCount, ulong* outKept, uint* outKeptCount);

    /// <summary>
    /// Starts loading an image from a file and returns the id it will be known by.
    /// </summary>
    /// <remarks>
    /// <c>settings</c> is how the file says it should be read, and <b>null means nothing was
    /// said</b> - which is the load this engine has always made. It points at an
    /// <c>Abyss.Core.ImportSettings</c>, which is where that layout is written down.
    /// </remarks>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_asset_load_image(
        nint world,
        string path,
        void* settings,
        ulong* outImage);

    /// <summary>Starts loading the cubemap an image is imported as, a sky's, and returns the id it will be known by; see <c>abyss_core::asset::AssetRegistry::load_cubemap</c>.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_asset_load_cubemap(nint world, string path, ulong* outImage);

    /// <summary>Starts loading the 3D texture an image is imported as, a fog volume's density, and returns the id it will be known by; see <c>abyss_core::asset::AssetRegistry::load_volume</c>.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_asset_load_volume(nint world, string path, ulong* outImage);

    /// <summary>Starts loading a mesh from a file and returns the id it will be known by.</summary>
    /// <remarks><c>settings</c> may be null, meaning the file said nothing.</remarks>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_asset_load_mesh(
        nint world,
        string path,
        void* settings,
        ulong* outMesh);

    /// <summary><see cref="abyss_audio_control"/>: stop, fading out.</summary>
    public const uint AudioStop = 0;

    /// <summary><see cref="abyss_audio_control"/>: pause, fading out.</summary>
    public const uint AudioPause = 1;

    /// <summary><see cref="abyss_audio_control"/>: resume, fading in.</summary>
    public const uint AudioResume = 2;

    /// <summary><see cref="abyss_audio_control"/>: be so loud.</summary>
    public const uint AudioVolume = 3;

    /// <summary><see cref="abyss_audio_control"/>: be so fast and high.</summary>
    public const uint AudioPitch = 4;

    /// <summary><see cref="abyss_audio_control"/>: loop from now on for a value that is not zero, or end where its clip does.</summary>
    public const uint AudioLoop = 5;

    /// <summary><c>abyss_audio_change_bus</c>'s change: be <c>value</c> decibels.</summary>
    public const uint BusVolume = 0;

    /// <summary><c>abyss_audio_change_bus</c>'s change: be muted for a <c>value</c> that is not zero.</summary>
    public const uint BusMute = 1;

    /// <summary><c>abyss_audio_change_bus</c>'s change: have its effects bypassed for a <c>value</c> that is not zero.</summary>
    public const uint BusBypass = 2;

    /// <summary><c>abyss_audio_change_bus_effect</c>'s value that ticks the effect on, for an amount that is not zero, or off.</summary>
    public const uint EffectOn = uint.MaxValue;

    /// <summary>Starts loading a sound clip and returns the id it will be known by.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_load(nint world, string path, ulong* outClip);

    /// <summary>Says what the project's clip at <c>path</c> is played with: an <c>Abyss.Core.AudioSettings</c>.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_use_settings(nint world, string path, void* settings);

    /// <summary>
    /// Asks for a clip to be played nowhere (0), at <c>position</c> (1) or on <c>entity</c> (2), with
    /// options laid out as <c>AbyssPlayOptions</c>, or the default ones for null; writes the sound.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_play(
        nint world,
        ulong clip,
        uint place,
        float* position,
        ulong entity,
        void* options,
        ulong* outSound);

    /// <summary>Asks a sound to stop, pause, resume or change, as <c>control</c> says, over <c>fade</c> seconds.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_control(nint world, ulong sound, uint control, float value, float fade);

    /// <summary>Writes how long a clip plays and how it is kept, once it has landed: 16 bytes, a <c>double</c> then two <c>uint</c>s.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_clip_info(nint world, ulong clip, void* outInfo);

    /// <summary>Asks the Audio Source on <c>entity</c> to play, what it played stopped, and writes the sound it will be.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_play_source(nint world, ulong entity, ulong* outSound);

    /// <summary>Writes the sound the Audio Source on <c>entity</c> plays, or played last: zero for none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_sound_of(nint world, ulong entity, ulong* outSound);

    /// <summary>Asks the Particle Emitter on <c>entity</c> to do something on the next frame the game plays: <c>what</c> 0 plays it, 1 stops it, its particles taken away too for a <c>count</c> that is not zero, and 2 sends <c>count</c> particles out.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_particles_ask(nint world, ulong entity, uint what, uint count);

    /// <summary>Writes how many particles the Particle Emitter on <c>entity</c> had as of the last frame, and whether it was playing, 1 or 0.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_particles_state(nint world, ulong entity, uint* outCount, uint* outPlaying);

    /// <summary>Has the editor play the emitters on and under the <c>count</c> entities at <c>picked</c> while the game is edited, held where they are for a <c>paused</c> that is not zero.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_particles_preview(nint world, ulong* picked, uint count, uint paused);

    /// <summary>Starts what the editor plays again from nothing on the next frame.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_particles_preview_restart(nint world);

    /// <summary>Writes how what the editor plays was on the last frame: how long it has played, how many emitters play, how many particles they have out, and whether any is in a cycle, 1 or 0.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_particles_preview_state(nint world, float* outSeconds, uint* outEmitters, uint* outCount, uint* outPlaying);

    /// <summary>Writes the particles of the emitter on <c>entity</c> as of the last frame, in the world, as many as <c>capacity</c> holds, and how many there are.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_particles_read(nint world, ulong entity, void* output, uint capacity, uint* outCount);

    /// <summary>Lets go of every point the Trail on <c>entity</c> has left.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_trails_clear(nint world, ulong entity);

    /// <summary>Has the Trail on <c>entity</c> leave a point at <c>x</c>, <c>y</c>, <c>z</c>, in the world, now.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_trails_add_point(nint world, ulong entity, float x, float y, float z);

    /// <summary>Writes the points the Trail on <c>entity</c> has left, the oldest first, each its X, Y and Z in the world, as many as <c>capacity</c> holds, and how many there are.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_trails_points(nint world, ulong entity, void* output, uint capacity, uint* outCount);

    /// <summary>Has the Trail on <c>entity</c> leave points as it moves, <c>emitting</c> not zero, or stop.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_trails_set_emitting(nint world, ulong entity, uint emitting);

    /// <summary>Writes whether the Trail on <c>entity</c> leaves points as it moves, 1 or 0.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_trails_emitting(nint world, ulong entity, uint* outEmitting);

    /// <summary>Gives the Line on <c>entity</c> the <c>count</c> points at <c>points</c>, each its X, Y and Z, in its entity's space or the world's as it says.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_lines_set_points(nint world, ulong entity, void* points, uint count);

    /// <summary>Moves the Line on <c>entity</c>'s point <c>index</c> to <c>x</c>, <c>y</c>, <c>z</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_lines_set_point(nint world, ulong entity, uint index, float x, float y, float z);

    /// <summary>Writes the points of the Line on <c>entity</c>, each its X, Y and Z, as many as <c>capacity</c> holds, and how many there are.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_lines_points(nint world, ulong entity, void* output, uint capacity, uint* outCount);

    /// <summary>Puts each of the <c>count</c> cells at <c>cells</c> in its cell of the Tilemap on <c>entity</c>, writing its tiles' text once.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tilemaps_set_tiles(nint world, ulong entity, NativeTileCell* cells, uint count);

    /// <summary>Writes what the cell at <c>x</c>, <c>y</c> of the Tilemap on <c>entity</c> holds: a slice of zero for none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tilemaps_tile(nint world, ulong entity, int x, int y, NativeTileCell* output);

    /// <summary>Writes every cell of the Tilemap on <c>entity</c> holding a tile, as many as <c>capacity</c> holds, and how many there are: called first with no room to learn how many.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tilemaps_tiles(nint world, ulong entity, NativeTileCell* output, uint capacity, uint* count);

    /// <summary>Fills the cells of the Tilemap on <c>entity</c> joined by their sides to the cell <c>cell</c> says, holding what it holds, with its slice - 0 empties them - and writes how many changed.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tilemaps_fill(nint world, ulong entity, NativeTileCell* cell, uint* outCount);

    /// <summary>Writes the version of the outline of the Tilemap on <c>entity</c> as Physics 2D meets it, made again first where it is stale.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tilemaps_outline_version(nint world, ulong entity, ulong* outVersion);

    /// <summary>Shakes the camera on <c>camera</c> as far as <c>strength</c> units at most, fading over <c>seconds</c>; a stronger shake takes over and a weaker one does nothing.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_shake(nint world, ulong camera, float strength, float seconds);

    /// <summary>Writes the point of the world on the XY plane under <c>x</c>, <c>y</c>, logical pixels from the top left of where the camera on <c>camera</c> draws, through a Pixel Perfect Camera's enlargement, and one to <c>outFound</c> where it sees one there.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_screen_to_world(nint world, ulong camera, float x, float y, float* outPoint, uint* outFound);

    /// <summary>Writes where the world's <c>point</c> is drawn, logical pixels from the top left of where the camera on <c>camera</c> draws, through a Pixel Perfect Camera's enlargement, and one to <c>outFound</c> where it sees it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_world_to_screen(nint world, ulong camera, float* point, float* outAt, uint* outFound);

    /// <summary>Writes the ray the camera on <c>camera</c> sees along through a point of where it draws, where it starts and the way it goes, and one to <c>outFound</c> where it sees anything through it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_screen_ray(nint world, ulong camera, float x, float y, float* outOrigin, float* outDirection, uint* outFound);

    /// <summary>Writes how lit the world's point <c>x</c>, <c>y</c> is by its 2D lights: linear red, green and blue, what multiplies what is drawn there, one as drawn.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_lights2d_light_at(nint world, float x, float y, float* outLight);

    /// <summary>Writes the outline of the Tilemap on <c>entity</c> as Physics 2D meets it: its version, its lines' corners and where each line is among them, as many as each buffer holds, and how many there are.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tilemaps_outlines(nint world, ulong entity, ulong* outVersion, void* points, uint pointsCapacity, uint* outPointCount, NativeTileOutlinePath* paths, uint pathsCapacity, uint* outPathCount);

    /// <summary>Takes every tile off the Tilemap on <c>entity</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tilemaps_clear(nint world, ulong entity);

    /// <summary>Writes how wide and tall a tile of the Tilemap on <c>entity</c> is, in units: its Tile Size, or its tile set's own.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tilemaps_tile_size(nint world, ulong entity, float* outSize);

    /// <summary>Writes the cell of the Tilemap on <c>entity</c> the world's point <c>x</c>, <c>y</c>, <c>z</c> is over.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tilemaps_cell_at(nint world, ulong entity, float x, float y, float z, int* outX, int* outY);

    /// <summary>Gives the Tilemap on <c>entity</c> an image as its tile set, 0 for none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tilemaps_set_tileset(nint world, ulong entity, ulong image);

    /// <summary>Writes the image the Tilemap on <c>entity</c> takes its tiles from: 0 for none, and for one the engine neither made nor read.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tilemaps_tileset(nint world, ulong entity, ulong* outImage);

    /// <summary>Writes the identity of the slice called a name of the tile set of the Tilemap on <c>entity</c>.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_tilemaps_slice_named(nint world, ulong entity, string name, ulong* outSlice);

    /// <summary>The version of the particle colliders' contract the engine reads.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial uint abyss_particle_colliders_version();

    /// <summary>Registers a physics package's colliders for particles to meet, in place of one with the same id.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_particle_colliders_register(nint world, byte* id, uint idLen, byte* name, uint nameLen, uint flat, uint version, nint cast, nint context);

    /// <summary>Unregisters a provider of particle colliders by its id; writes whether there was one, 1 or 0.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_particle_colliders_unregister(nint world, byte* id, uint idLen, uint* outFound);

    /// <summary>Writes the providers of particle colliders registered as JSON: an array of <c>{"id", "name", "flat"}</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_particle_colliders(nint world, byte* output, uint capacity, uint* written);

    /// <summary>Writes what the editor's Help > About says of the engine as JSON: <c>{"bevy", "adapter", "backend"}</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_about(nint world, byte* output, uint capacity, uint* written);

    /// <summary>Writes the sub-emitters of the emitter on <c>entity</c> as JSON: an array of <c>{"entity", "trigger"}</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_particle_sub_emitters(nint world, ulong entity, byte* output, uint capacity, uint* written);

    /// <summary>Mutes every sound a game plays, for a <c>muted</c> that is not zero, or lifts the mute.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_mute(nint world, uint muted);

    /// <summary>Writes whether every sound a game plays is muted: one for muted, zero for not.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_muted(nint world, uint* outMuted);

    /// <summary>Writes how many seconds into its clip a sound is: zero for one that has not started or is over.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_position(nint world, ulong sound, double* outSeconds);

    /// <summary>Sorts sprites by the project's sorting layers from the next frame drawn: the text of <c>settings/sorting.json</c>.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_sprite_use_sorting_layers(nint world, string json);

    /// <summary>Gives the world an image's slices, as its sidecar keeps them, or takes them away with <c>json</c> null.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_sprite_use_sheet(nint world, string path, string? json);

    /// <summary>
    /// Writes the rectangles round each island of an image file that is not clear, four numbers each,
    /// as many as <c>capacity</c>, how many there are and the image's size. Takes no world.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_sprite_islands(string source, uint least, uint* rects, uint capacity, uint* outCount, uint* outWidth, uint* outHeight);

    /// <summary>
    /// Writes the loops round what shows of a slice of a picture, as a Traced tile of it is met: each
    /// loop's corners, two numbers each from the slice's top left down, one loop after another, as
    /// many as <c>pointCapacity</c>; how many corners each has, as many as <c>countCapacity</c>; and how
    /// many corners and loops there are. <c>sizes</c> is the picture's width and height and its
    /// source's, <c>rect</c> the slice's x, y, width and height in the source. Takes no world.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_sprite_trace(byte* pixels, uint* sizes, uint* rect, float smoothing, float* points, uint pointCapacity, uint* counts, uint countCapacity, uint* outPoints, uint* outLoops);

    /// <summary>Writes the identity of the project's sorting layer called <c>name</c>, and one to <c>outFound</c> where there is one.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_sprite_sorting_layer_named(nint world, string name, uint* outLayer, byte* outFound);

    /// <summary>Plays the project's mix from the next frame: the text of <c>settings/audio.json</c>.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_use_mix(nint world, string json);

    /// <summary>Writes the identity of the mix's bus called <c>name</c>, and one to <c>outFound</c> where there is one.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_bus_named(nint world, string name, ulong* outBus, uint* outFound);

    /// <summary>Asks a bus to change until play ends, as <c>change</c> says: <see cref="BusVolume"/> or <see cref="BusMute"/>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_change_bus(nint world, ulong bus, uint change, float value);

    /// <summary>
    /// Asks a bus's effect <c>index</c> to change until play ends: its setting <c>value</c> to
    /// <c>amount</c> over <c>fade</c> seconds, or, for <see cref="EffectOn"/>, ticked on or off.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_change_bus_effect(nint world, ulong bus, uint index, uint value, float amount, float fade);

    /// <summary>Writes every kind of bus effect and its settings, as JSON. No world; any thread.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_effects(byte* output, uint capacity, uint* written);

    /// <summary>
    /// Writes each bus's loudest sample of each channel since this was last asked, sixteen bytes a
    /// bus - its identity, then its left and its right - as many as <c>capacity</c> holds, and how
    /// many buses there are.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_bus_levels(nint world, void* outLevels, uint capacity, uint* outCount);

    /// <summary>
    /// Reads the sound file <c>file</c> whole and writes what it holds - twenty-four bytes laid out as
    /// <c>AudioShape</c> - and its waveform, <c>columns</c> wide: each channel's lowest and highest
    /// sample of each column, two floats a column. No world; any thread.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_peaks(string file, uint columns, float* outPeaks, uint capacity, void* outShape);

    /// <summary>Writes the sound clip importer's version: a cache holding a clip imported by any other imports it again.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_importer_version(uint* outVersion);

    /// <summary>
    /// Imports the sound file <c>source</c> as <c>settings</c> say - sixteen bytes laid out as
    /// <c>AudioImportSettings</c> - into <c>artifact</c>, and writes what it made, thirty-two bytes. No world; any thread.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_import(string source, void* settings, string artifact, void* outMade);

    /// <summary>Says the project's clip at <c>path</c> is read from its import at <c>artifact</c>, or from its file again for null.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_use_imported(nint world, string path, string? artifact);

    /// <summary>Writes how far along a sound is: stopped, waiting, playing or paused.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_audio_sound_state(nint world, ulong sound, uint* outState);

    /// <summary>Starts loading a model's clip - <c>models/fox.gltf#Walk</c> - and returns the id it will be known by.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_clip_load(nint world, string path, ulong* outClip);

    /// <summary>
    /// Plays a clip on an animator, faded in over <c>fade</c> seconds, looping as <c>looped</c> says:
    /// 0 as the clip says, 1 looping, 2 once; on the layer <c>layer</c> keys, 0 for the first, at
    /// <c>priority</c>. <c>outAction</c> receives the action's id.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_animator_play(nint world, ulong entity, ulong clip, float fade, uint looped, ulong layer, int priority, ulong* outAction);

    /// <summary>How an action played on an animator is getting on, or how it ended: 0 unknown, 1 playing, 2 played, 3 stopped, 4 replaced, 5 refused.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_animator_action(nint world, ulong entity, ulong action, uint* outState);

    /// <summary>Has the layer <c>layer</c> keys of an animator a controller runs weigh <c>weight</c>, going there over <c>fade</c> seconds.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_animator_layer_weight(nint world, ulong entity, ulong layer, float weight, float fade);

    /// <summary>Holds an animator a time into a clip, paused there.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_animator_pose(nint world, ulong entity, ulong clip, float time);

    /// <summary>What a curve writing a field would start from on an entity, as it is shown: its number, the unit of a length, and whether the entity carries it.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_curve_value(nint world, ulong entity, string field, float* outValue, uint* outUnit, uint* outFound);

    /// <summary>Holds the copy a UI document's canvas draws for a draft's animator a time into a clip.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_canvas_pose(nint world, ulong entity, ulong clip, float time, uint* outFound);

    /// <summary>Lets go of the copy held a time into a clip.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_ui_canvas_pose_end(nint world, ulong entity, uint* outFound);

    /// <summary>Shows the scene's objects under an animator a time into a clip, in what is drawn alone; <paramref name="outShows"/> is zero where the clip writes nothing a pose shows.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_pose(nint world, ulong entity, ulong clip, float time, uint* outShows);

    /// <summary>Lets go of the scene's objects shown a time into a clip.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_pose_end(nint world, ulong entity);

    /// <summary>Copies the events clips fired on the last frame, and says how many there were.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static unsafe partial int abyss_animation_fired(nint world, NativeFiredEvent* output, uint capacity, uint* count);

    /// <summary>A clip's events, as JSON, in the two-call shape every call handing out text has.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static unsafe partial int abyss_clip_events(nint world, ulong clip, byte* output, uint capacity, uint* written);

    /// <summary>Stops every clip an animator plays; on one a controller runs, what code played on the layer <c>layer</c> keys, 0 for every layer's.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_animator_stop(nint world, ulong entity, ulong layer);

    /// <summary>How far an animator's clips moved it on the last frame, in its own space as it stood, and turned it about its up axis; <c>outFound</c> zero where it has played no clip with root motion.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static unsafe partial int abyss_root_motion(nint world, ulong entity, float* outMoved, float* outTurned, uint* outFound);

    /// <summary>Makes a component one that takes the root motion of an animator on an entity carrying it, or under one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_root_motion_claim(nint world, uint component);

    /// <summary>The root motion given to an entity since it was last taken, its travel in the world and its turning about the up axis, leaving none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static unsafe partial int abyss_root_motion_take(nint world, ulong entity, float* outMoved, float* outTurned);

    /// <summary>
    /// Fills a buffer of <see cref="NativeClipState"/>s with every clip an animator plays, the one
    /// last played first; <c>outTotal</c> says how many there are.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_animator_state(nint world, ulong entity, NativeClipState* outClips, uint capacity, uint* outWritten, uint* outTotal);

    /// <summary>
    /// Fills a buffer of <see cref="NativeLayerReport"/>s, one of <see cref="NativeStateReport"/>s and
    /// one of its blend spaces' points' shares with what an animator plays as its controller runs it,
    /// each with its count written and its total; nothing for an animator no controller runs.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_animator_layers(
        nint world,
        ulong entity,
        NativeLayerReport* outLayers,
        uint layerCapacity,
        uint* outLayersWritten,
        uint* outLayersTotal,
        NativeStateReport* outStates,
        uint stateCapacity,
        uint* outStatesWritten,
        uint* outStatesTotal,
        float* outShares,
        uint shareCapacity,
        uint* outSharesWritten,
        uint* outSharesTotal);

    /// <summary>
    /// Fills a buffer of triangles, three point places each, with those a blend space on a plane joins
    /// its points into, given as pairs of numbers; with the count written and the total. Needs no world.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_blend_triangles(float* points, uint count, uint* outTriangles, uint capacity, uint* outWritten, uint* outTotal);

    /// <summary>
    /// Writes each of a blend space's points' share of the mix where its fields are, given as pairs of
    /// numbers: on a plane where <c>plane</c> is not 0, else on a line along <c>x</c>. Needs no world.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_blend_shares(float* points, uint count, uint plane, float x, float y, float* outShares);

    /// <summary>Reads an animator controller again for every animator naming it.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_controller_reload(nint world, string path);

    /// <summary>Writes what a built game reads of an animator controller. Two calls, as for <see cref="abyss_material_pack"/>.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_controller_pack(nint world, string path, byte* output, uint capacity, uint* outWritten);

    /// <summary>Reads a clip file again into the clips loaded of it.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_clip_file_reload(nint world, string path);

    /// <summary>Writes what a built game reads of a clip file. Two calls, as for <see cref="abyss_material_pack"/>.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_clip_file_pack(nint world, string path, byte* output, uint capacity, uint* outWritten);

    /// <summary>
    /// Writes the mistake in a controller state's condition, nothing for none, and where it is in
    /// bytes. Two calls, as for <see cref="abyss_material_file"/>.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_condition_check(nint world, string text, byte* outText, uint capacity, uint* outWritten, uint* outAt);

    /// <summary>
    /// Writes every field a controller state's condition can read: a line each, the field, a tab, and
    /// 1 for one true or false or 0 for a number. Two calls, as for <see cref="abyss_material_file"/>.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_condition_fields(nint world, byte* outText, uint capacity, uint* outWritten);

    /// <summary>Starts loading a material from a file and returns the id it will be known by.</summary>
    /// <remarks><c>settings</c> may be null, meaning the file said nothing.</remarks>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_asset_load_material(
        nint world,
        string path,
        void* settings,
        ulong* outMaterial);

    /// <summary>Reports how far along an asset load is.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_asset_state(nint world, ulong asset, uint* outState);

    /// <summary>Writes the path an image id was loaded from, as null-terminated UTF-8.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_asset_path(nint world, ulong asset, byte* outPath, uint capacity, uint* outWritten);

    /// <summary>Creates a mesh from vertex data and returns the id it is known by.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_mesh_create(
        nint world,
        float* positions,
        uint positionCount,
        float* normals,
        uint normalCount,
        float* uvs,
        uint uvCount,
        float* colors,
        uint colorCount,
        uint* colors32,
        uint color32Count,
        uint* indices,
        uint indexCount,
        ulong* outMesh);

    /// <summary>Replaces a mesh made by code with other vertex data, whole, under the same id.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_mesh_update(
        nint world,
        ulong mesh,
        float* positions,
        uint positionCount,
        float* normals,
        uint normalCount,
        float* uvs,
        uint uvCount,
        float* colors,
        uint colorCount,
        uint* colors32,
        uint color32Count,
        uint* indices,
        uint indexCount);

    /// <summary>How many times a mesh's data has been replaced since it was made.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_mesh_revision(nint world, ulong mesh, uint* outRevision);

    /// <summary>Creates a material and returns the id it is known by.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_create(nint world, void* spec, ulong* outMaterial);

    /// <summary>Reads what a material was created from.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_spec(nint world, ulong material, void* outSpec);

    /// <summary>Changes a material that already exists, for everything drawn with it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_update(nint world, ulong material, void* spec);

    /// <summary>Makes a material that starts as another is.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_copy(nint world, ulong material, ulong* outMaterial);

    /// <summary>Makes an image from 8-bit RGBA pixels.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_image_create(
        nint world,
        uint width,
        uint height,
        byte* pixels,
        ulong length,
        uint color,
        ulong* outImage);

    /// <summary>Gives an image new 8-bit RGBA pixels, in place.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_image_update(
        nint world,
        ulong image,
        uint width,
        uint height,
        byte* pixels,
        ulong length);

    /// <summary>Tells an image made from pixels how to be drawn, its mipmaps made of its pixels.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_image_set_sampling(
        nint world,
        ulong image,
        uint filter,
        uint wrap,
        uint aniso,
        uint mipLevels);

    /// <summary>An image's pixels, four bytes a texel, of its first level; a first call with no buffer asks its size.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_image_pixels(
        nint world,
        ulong image,
        byte* output,
        uint capacity,
        uint* outWritten,
        uint* outWidth,
        uint* outHeight);

    /// <summary>Lets go of an asset, which stays while anything else holds it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_asset_release(nint world, ulong asset);

    /// <summary>Reads a shader file out of the world's <c>shaders</c> folder.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_load(nint world, string path, ulong* outShader);

    /// <summary>Reads a shader file again if it has been read.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_reload(nint world, string path, uint* outReloaded);

    /// <summary>Writes what a shader takes as JSON; ask with a null buffer for the size.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_layout(nint world, ulong id, byte* outJson, uint capacity, uint* outWritten);

    /// <summary>Writes the variants drawing has asked shaders for since they were last read, a line each; ask with a null buffer for the size.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_variants_drawn(nint world, byte* outText, uint capacity, uint* outWritten);

    /// <summary>Forgets which variants of a shader drawing has asked for.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_variants_forget(nint world, string path);

    /// <summary>Draws every game shader from its compiled variants, or from its text again.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_use_compiled(nint world, uint on);

    /// <summary>Gives a shader the compiled variants it is drawn from: a line each, its switches, a tab, its file.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_compiled_variants(nint world, string path, string variants, uint* outUsed);

    /// <summary>Makes a compiler of the game's shaders as their files are now, for a target: 0 a desktop's GPU, 1 WebGL2, 2 WebGPU, 3 a phone's GPU.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_compiler_create_for(nint world, uint target, nint* outCompiler);

    /// <summary>Writes the variants a target asks a shader for in place of one collected on this GPU, a line each; ask with a null buffer for the size.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_variants_for(uint target, string variant, byte* outText, uint capacity, uint* outWritten);

    /// <summary>Writes what a shader's variants are compiled from, as one hash; ask with a null buffer for the size.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_compiler_stamp(nint compiler, string path, byte* outText, uint capacity, uint* outWritten);

    /// <summary>Compiles one variant of a shader into a SPIR-V file. Any thread, one compiler at a time.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_compile(nint compiler, string path, string variant, string artifact, void* outCompiled);

    /// <summary>Destroys a shader compiler. Zero is a no-op.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void abyss_shader_compiler_destroy(nint compiler);

    /// <summary>Makes a material that runs a shader.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_create_shaded(nint world, ulong shader, ulong* outMaterial);

    /// <summary>Says how a shader's material is drawn over what is behind it, as a material spec's alpha mode numbers it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_set_alpha_mode(nint world, ulong material, uint alpha);

    /// <summary>How a shader's material is drawn over what is behind it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_alpha_mode(nint world, ulong material, uint* outAlpha);

    /// <summary>Says whether a shader's material is drawn from both sides: nonzero for its back faces drawn too.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_set_double_sided(nint world, ulong material, uint on);

    /// <summary>Whether a shader's material is drawn from both sides: 1 if it is.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_double_sided(nint world, ulong material, uint* outOn);

    /// <summary>Gives one of a shader's material's values new words, by name.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_set_value(nint world, ulong material, string name, uint* words, uint count);

    /// <summary>Reads the words one of a shader's material's values holds, by name.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_value(nint world, ulong material, string name, uint* outWords, uint capacity, uint* outCount);

    /// <summary>Gives a shader's material's texture slot an image, by name; zero empties it.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_set_texture(nint world, ulong material, string name, ulong image);

    /// <summary>Reads the shader a material runs, if it runs one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_shader(nint world, ulong material, ulong* outShader, uint* outFound);

    /// <summary>Reads a material file again if it has been read; writes the id its material is known by now, or zero.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_reload(nint world, string path, ulong* outMaterial);

    /// <summary>Writes a material as a material file says it; ask with a null buffer for the size.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_file(nint world, ulong material, byte* outText, uint capacity, uint* outWritten);

    /// <summary>Writes the texture importer's version: a texture imported by any other is imported again.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_texture_importer_version(uint* outVersion);

    /// <summary>
    /// Imports an image file into a KTX2 file, writing what it made. Takes no world: any thread.
    /// </summary>
    /// <remarks>
    /// <c>settings</c> points at an <c>Abyss.Core.ImportSettings</c>, null for nothing said,
    /// <c>target</c> at an <c>Abyss.Core.ImportTarget</c>, null for a desktop's, and
    /// <c>outTexture</c> at an <c>Abyss.Core.ImportedTexture</c>.
    /// </remarks>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_texture_import(string source, void* settings, void* target, string artifact, void* outTexture);

    /// <summary>
    /// Writes an image file as it is, its alpha not multiplied in, no wider or taller than
    /// <c>largest</c>, with the size drawn and the source's own. Takes no world.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_texture_source(
        string source,
        uint largest,
        byte* pixels,
        uint capacity,
        uint* outWidth,
        uint* outHeight,
        uint* outSourceWidth,
        uint* outSourceHeight);

    /// <summary>
    /// Writes one mipmap of an imported texture, one slice of a 3D texture's, one channel or its
    /// color, as four bytes a pixel no wider or taller than <c>largest</c>. Takes no world.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_texture_preview(
        string artifact,
        uint level,
        uint slice,
        uint channel,
        uint largest,
        byte* pixels,
        uint capacity,
        uint* outWidth,
        uint* outHeight);

    /// <summary>
    /// Writes an imported 3D texture seen as a cube of smoke from <c>yaw</c> and <c>pitch</c>
    /// degrees, as four bytes a pixel, <c>largest</c> pixels square. Takes no world.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_texture_preview_volume(
        string artifact,
        uint channel,
        float yaw,
        float pitch,
        uint largest,
        byte* pixels,
        uint capacity,
        uint* outWidth,
        uint* outHeight);

    /// <summary>
    /// Says an image has been imported into a KTX2 file: every load of its path reads the import,
    /// and one already loaded is the import from now on.
    /// </summary>
    /// <remarks><c>settings</c> points at an <c>Abyss.Core.ImportSettings</c>, null for nothing said.</remarks>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_image_use_imported(nint world, string path, string artifact, void* settings);

    /// <summary>
    /// Says how an image is read, as its import settings say: every load of its path from its
    /// source from now on reads it so, whoever asks.
    /// </summary>
    /// <remarks><c>settings</c> points at an <c>Abyss.Core.ImportSettings</c>, null for nothing said.</remarks>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_image_use_settings(nint world, string path, void* settings);

    /// <summary>
    /// Tells a world every file's identity and where it is now, a line each - the identity's
    /// thirty-two hexadecimal digits, a tab, its path - replacing what it was told before.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_asset_index_set(nint world, string index);

    /// <summary>Has what was loaded from a file or folder renamed or moved known by where it is now; writes how many moved.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_asset_paths_move(nint world, string from, string to, uint shaders, uint* outMoved);

    /// <summary>The material standing for a material file that is not there, drawn magenta; one for each path.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_missing(nint world, string path, ulong* outMaterial);

    /// <summary>Has what was read from a material file deleted, or a folder of them, drawn as missing; writes how many.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_materials_mark_missing(nint world, string path, uint* outMarked);

    /// <summary>Writes the model importer's version: a model imported by any other is imported again.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_model_importer_version(uint* outVersion);

    /// <summary>
    /// Imports a glTF file's meshes into an <c>.abymesh</c> file, writing what it made. Takes no
    /// world: any thread.
    /// </summary>
    /// <remarks>
    /// <c>settings</c> points at an <c>Abyss.Core.ImportSettings</c>, null for nothing said, and
    /// <c>outModel</c> at an <c>Abyss.Core.ImportedModel</c>.
    /// </remarks>
    /// <remarks>
    /// <c>clips</c> is JSON - <c>{"import": false}</c> to leave the clips out, <c>"loop": [names]</c>
    /// for those that loop - or null for the defaults; the skins and clips go beside the meshes as an
    /// <c>.abyanim</c> file.
    /// </remarks>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_model_import(string source, void* settings, string? clips, string artifact, void* outModel);

    /// <summary>
    /// Writes each image a model's file carries inside it into a folder, as it carries it, named by
    /// its texture's label - <c>Texture0.png</c> - and how many it wrote. Takes no world.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_model_extract_images(string source, string folder, uint* written);

    /// <summary>
    /// Imports each texture a model's file carries inside it again, for the GPUs <c>target</c>
    /// names, beside <c>artifact</c> as its own import puts them, and how many were imported and how
    /// many could not be. Takes no world.
    /// </summary>
    /// <remarks><c>target</c> points at an <c>Abyss.Core.ImportTarget</c>, null for a desktop's.</remarks>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_model_import_textures(string source, void* target, string artifact, uint* made, uint* refused);

    /// <summary>
    /// Writes what an imported model holds, as JSON, from its tables alone; ask with a null buffer
    /// for the size. Takes no world.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_model_contents(string artifact, byte* outText, uint capacity, uint* outWritten);

    /// <summary>
    /// Copies the corners and triangles of one mesh of an imported model, by its label, as
    /// <see cref="abyss_mesh_geometry"/> does a loaded mesh's; ask with null buffers for the counts.
    /// Takes no world.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_model_geometry(
        string artifact,
        string label,
        float* outPositions,
        uint positionCapacity,
        uint* outPositionsWritten,
        uint* outPositionsTotal,
        uint* outIndices,
        uint indexCapacity,
        uint* outIndicesWritten,
        uint* outIndicesTotal,
        uint* outFound);

    /// <summary>
    /// Says a model has been imported into an <c>.abymesh</c> file: every mesh of its path is read
    /// out of the import, and each already loaded is too, in place.
    /// </summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_model_use_imported(nint world, string path, string artifact);

    /// <summary>Mounts a pack over any mounted already, so every load looks in it before the world's folder; writes how many entries it holds.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_pack_mount(nint world, string path, uint* outEntries);

    /// <summary>Takes away the pack mounted from a path; writes 1 if one was, 0 if none was.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_pack_unmount(nint world, string path, uint* outUnmounted);

    /// <summary>Says a package is a folder holding its <c>assets</c> and <c>shaders</c>, so a path in it, <c>acme.physics://models/rock.glb</c>, is read from there.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_package_put(nint world, string id, string folder);

    /// <summary>Takes a package out; writes 1 if there was one, 0 if there was none.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_package_take_out(nint world, string id, uint* outTaken);

    /// <summary>Opens a pack for reading from any thread; destroyed with <see cref="abyss_pack_destroy"/>.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_pack_open(string path, nint* outPack);

    /// <summary>Writes what a pack holds under a path: its kind, or zero for nothing, and how many bytes it holds.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_pack_find(nint pack, string name, uint* outKind, ulong* outLength);

    /// <summary>Reads an entry of a pack, made whole and checked, into a buffer that holds all of it.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_pack_read(nint pack, string name, byte* output, ulong capacity);

    /// <summary>Closes a pack. Null is a no-op.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void abyss_pack_destroy(nint pack);

    /// <summary>Starts a pack at a path, which it replaces, its identity sixteen bytes.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_pack_writer_create(string path, byte* id, nint* outWriter);

    /// <summary>Adds an entry to a pack: its bytes, under an identity and a part, at a path, needing the identities given.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_pack_writer_add(
        nint writer,
        byte* id,
        uint part,
        uint kind,
        string name,
        byte* bytes,
        ulong length,
        byte* needed,
        uint neededCount);

    /// <summary>Adds an image to a pack: its KTX2 import, with the settings it was imported with.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_pack_writer_add_image(
        nint writer,
        byte* id,
        uint part,
        string name,
        void* settings,
        byte* ktx2,
        ulong length);

    /// <summary>Adds a sound clip to a pack: its file's bytes, with the settings it is played with, never compressed.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_pack_writer_add_audio(
        nint writer,
        byte* id,
        string name,
        void* settings,
        byte* sound,
        ulong length);

    /// <summary>Adds a compiled variant of a game's shader to a pack: its switches and its SPIR-V.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_pack_writer_add_variant(
        nint writer,
        byte* id,
        uint part,
        string name,
        string switches,
        byte* spirv,
        ulong length);

    /// <summary>Makes a pack whole: writes its table, dependencies, names and header, and says what it holds.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_pack_writer_finish(nint writer, uint* outEntries, ulong* outLength, ulong* outStored);

    /// <summary>Destroys a pack writer. Null is a no-op.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void abyss_pack_writer_destroy(nint writer);

    /// <summary>Writes the <c>.abymat</c> a material file packs into. Two calls: the bytes needed always come back.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_material_pack(nint world, string path, byte* output, uint capacity, uint* outWritten);

    /// <summary>Writes what a pack holds of a shader as its part 0, its layout. Two calls, as for <see cref="abyss_material_pack"/>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_shader_packed_layout(nint world, ulong shader, byte* output, uint capacity, uint* outWritten);

    /// <summary>Gives a mesh a name, so something written to a file can refer to it.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_mesh_set_name(nint world, string name, ulong mesh);

    /// <summary>Finds the mesh a name refers to, if anything named one.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_mesh_by_name(nint world, string name, ulong* outMesh, uint* outFound);

    /// <summary>Writes what a mesh is called, as null-terminated UTF-8.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_mesh_name(nint world, ulong mesh, byte* outName, uint capacity, uint* outWritten);

    /// <summary>Finds the image of one of the engine's shapes by the name of its type, made the first time it is asked for.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_image_by_name(nint world, string name, ulong* outImage, uint* outFound);

    /// <summary>Writes what an image is called - the name of the engine's shape it is - as null-terminated UTF-8.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_image_name(nint world, ulong image, byte* outName, uint capacity, uint* outWritten);

    /// <summary>Reads what image an entity's sprite draws: 0 for one the engine did not make or load, or none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_sprite_image(nint world, ulong entity, ulong* outImage, uint* outFound);

    /// <summary>Reads the size an entity's sprite takes from its image, in pixels: its rectangle of it, its atlas cell, or the whole image.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_sprite_size(nint world, ulong entity, float* outSize, uint* outFound);

    /// <summary>Has an entity's sprite draw an image, 0 for none, giving it a sprite if it has none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_set_sprite_image(nint world, ulong entity, ulong image, uint* outFound);

    /// <summary>Has an entity's sprite draw the slice of an image called a name, giving it a sprite if it has none.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_set_sprite_slice(nint world, ulong entity, ulong image, string name, uint* outFound);

    /// <summary>Has an entity's sprite drawn at another frame by a stand-in that is never saved: an image, and a slice of it or 0 for the whole.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_sprite_preview_frame(nint world, ulong entity, string path, ulong slice, uint* outFound);

    /// <summary>Stops drawing an entity's sprite at another frame.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_sprite_preview_end(nint world, ulong entity, uint* outFound);

    /// <summary>Finds the component registered under a name, if one is.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_by_name(nint world, string name, uint* outComponent, uint* outFound);

    /// <summary>Lists every Rust component that says it was called a name before; ask with a null buffer for the count.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_formerly_named(
        nint world,
        string name,
        uint* outIds,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>Finds any component by name, with its size and alignment; an error if none.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_lookup(
        nint world,
        string name,
        uint* outComponent,
        uint* outSize,
        uint* outAlign);

    /// <summary>What a component is, as <c>COMPONENT_IS_*</c> bits.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_traits(nint world, uint component, uint* outTraits, uint* outFound);

    /// <summary>Puts a component on an entity with its starting value, unless it has one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_component_add(nint world, ulong entity, uint component, uint* outAdded);

    /// <summary>Writes every component that could be added, one to a line as name, tab, crate.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_components_addable(nint world, byte* output, uint capacity, uint* outWritten, uint* outCount);

    /// <summary>Writes the enums a component holds, as JSON: their paths, variants and starting values.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_choices(nint world, uint component, byte* output, uint capacity, uint* outWritten);

    /// <summary>Writes the paths of the fields in a component that Bevy works out, as a JSON array.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_computed_fields(nint world, uint component, byte* output, uint capacity, uint* outWritten);

    /// <summary>Writes what a component's fields say about themselves, as a JSON array of <c>{"field", "range"?, "tooltip"?, "hidden"?, "was"?}</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_hints(nint world, uint component, byte* output, uint capacity, uint* outWritten);

    /// <summary>Writes the value of every enum one entity's component holds, as a JSON object by path.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_choices(nint world, ulong entity, uint component, byte* output, uint capacity, uint* outWritten);

    /// <summary>Sets the enum at a path in one entity's component to a value written as JSON.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_choice_set(nint world, ulong entity, uint component, string path, string value);

    /// <summary>Writes how a move from one component declared from C# to another would carry each field, as JSON.</summary>
    /// <remarks><c>renamed</c> is a line per old name, a tab, and the field's name now; null for none.</remarks>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_mapping(nint world, uint from, uint to, string? renamed, byte* output, uint capacity, uint* outWritten);

    /// <summary>Moves every entity's component onto another by field name, or old name, and takes the first off.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_move(nint world, uint from, uint to, string? renamed, uint* outMoved);

    /// <summary>Takes a component declared from C# off every entity that carries it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_strip(nint world, uint component, uint* outStripped);

    /// <summary>Stops a component declared from C# being found by its name, leaving it on every entity that carries it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_undeclare(nint world, uint component, uint* outCarrying);

    /// <summary>Writes which of the game's systems run on the world's frames: 0 editing, 1 playing, 2 paused.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_game_mode(nint world, uint* outMode);

    /// <summary>Says which of the game's systems run on the world's frames, numbered as <see cref="abyss_game_mode"/> writes them.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_game_set_mode(nint world, uint mode);

    /// <summary>Makes the next frame the game runs its first again, its startup systems before it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_game_restart(nint world);

    /// <summary>Lets the game have the whole of the next frame, and holds it again at the start of the one after.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_game_step(nint world);

    /// <summary>Gives the game's clock a project's Time settings: the fixed step, the most a frame may move it on, and how fast it runs.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_time_use(nint world, double fixedStep, double maxDelta, double scale);

    /// <summary>How fast the game's clock runs from now on.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_time_set_scale(nint world, double scale);

    /// <summary>Keeps what every entity holds, except the engine's own and the ones named.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_snapshot(nint world, ulong* except, uint exceptCount, nint* outSnapshot);

    /// <summary>Puts every entity back as a snapshot has it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_snapshot_restore(nint world, nint snapshot);

    /// <summary>Writes 1 if the world holds anything otherwise than a snapshot kept it, and 0 if the same.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_snapshot_changed(nint world, nint snapshot, uint* outChanged);

    /// <summary>Writes what a snapshot holds and what its last restore did, as JSON.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_snapshot_report(nint snapshot, byte* output, uint capacity, uint* outWritten);

    /// <summary>Destroys a snapshot. Null is a no-op.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void abyss_snapshot_destroy(nint snapshot);

    /// <summary>Takes components off an entity and keeps them under a token.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_components_take(
        nint world,
        ulong entity,
        uint* components,
        uint count,
        ulong token,
        uint* outTaken);

    /// <summary>Puts back on an entity what was kept under a token.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_components_restore(nint world, ulong entity, ulong token, uint* outRestored);

    /// <summary>Takes an entity and everything under it out of the world, kept under a token; writes where it was and how many went.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entities_take(
        nint world,
        ulong entity,
        ulong token,
        ulong* outParent,
        ulong* outBefore,
        uint* outCount);

    /// <summary>Keeps an entity and everything under it under a token and leaves them in the world, to be put back as a copy; writes where it is and how many.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entities_keep(
        nint world,
        ulong entity,
        ulong token,
        ulong* outParent,
        ulong* outBefore,
        uint* outCount);

    /// <summary>Lets go of what is kept under a token, writing non-zero if anything was.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entities_forget(nint world, ulong token, uint* outForgotten);

    /// <summary>Puts back what was taken under a token, each as a new entity, writing each as its old id and its new one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entities_put_back(nint world, ulong token, ulong* outPairs, uint capacity, uint* outCount);

    /// <summary>Writes what is kept under a token, as JSON: what could not be kept, and every component the entities carried.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entities_taken_report(nint world, ulong token, byte* output, uint capacity, uint* outWritten);

    /// <summary>Takes a component off an entity, if it has it. Only that component; what it required stays.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_component_remove(nint world, ulong entity, uint component, uint* outRemoved);

    /// <summary>Gives an entity a name, or takes its name away when the name is null.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_set_name(nint world, ulong entity, string? name, uint* outFound);

    /// <summary>Gives an entity a name from UTF-8 bytes ending in a zero, made into nothing on the way; see <see cref="abyss_entity_set_name"/>.</summary>
    [LibraryImport(Library, EntryPoint = "abyss_entity_set_name")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_set_name_utf8(nint world, ulong entity, byte* name, uint* outFound);

    /// <summary>
    /// Puts an entity under a parent, or among those with none for zero, before a sibling, or last
    /// for zero, keeping where it is in the world when <paramref name="keepWorld"/> is not zero;
    /// writes where it was.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_place(
        nint world,
        ulong entity,
        ulong parent,
        ulong before,
        uint keepWorld,
        ulong* outParent,
        ulong* outBefore);

    /// <summary>Puts entities with no parent after the rest, in the order given, as a load does a scene's.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entities_order_roots(nint world, ulong* entities, uint count);

    /// <summary>Sorts entities in place into the order a hierarchy lists them.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entities_sort_as_hierarchy(nint world, ulong* entities, uint count);

    /// <summary>Reads what an entity is called, as null-terminated UTF-8.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_name(
        nint world,
        ulong entity,
        byte* outName,
        uint capacity,
        uint* outWritten,
        uint* outFound);

    /// <summary>Makes a scene with a name and a path, empty for none, and writes its entity.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_create(nint world, string name, string path, ulong* outScene);

    /// <summary>Writes the scene an entity is in, zero for none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_of(nint world, ulong entity, ulong* outScene);

    /// <summary>Fills a buffer with everything in a scene; <c>outTotal</c> says how big a buffer it asks.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_entities(
        nint world,
        ulong scene,
        ulong* outEntities,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>Fills a buffer with every scene, in the order they were made; <c>outTotal</c> as above.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scenes(nint world, ulong* outScenes, uint capacity, uint* outWritten, uint* outTotal);

    /// <summary>Writes the file a scene was read from or last written to, empty for none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_path(nint world, ulong scene, byte* outPath, uint capacity, uint* outWritten);

    /// <summary>Says a scene was written to a path, and calls it a name from now on.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_saved_as(nint world, ulong scene, string name, string path);

    /// <summary>Unloads a scene and everything in it, and writes how many entities were in it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_unload(nint world, ulong scene, uint* outCount);

    /// <summary>Makes a scene at an id reserved for it, loading if <paramref name="loading"/> is not zero.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_create_at(nint world, ulong scene, string name, string path, uint loading);

    /// <summary>Writes one if a scene is loading, and zero if it is shown.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_is_loading(nint world, ulong scene, uint* outLoading);

    /// <summary>Switches a scene to loading, or shows it, and writes how many entities are in it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_set_loading(nint world, ulong scene, uint loading, uint* outCount);

    /// <summary>Shows some entities of a loading scene, with whatever above them is still loading, and writes how many were shown.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_show(nint world, ulong* entities, uint count, uint* outCount);

    /// <summary>Puts a scene's list of what is in it in tree order, each entity before everything under it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_scene_sort_by_tree(nint world, ulong scene);

    /// <summary>Reads which entity an entity is a child of.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_parent(nint world, ulong entity, ulong* outParent, uint* outFound);

    /// <summary>Copies the entities under an entity, in the hierarchy's order, as many as there is room for, and says how many there are.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_children(nint world, ulong entity, ulong* outChildren, uint capacity, uint* outCount);

    /// <summary>Where the children a <c>Children</c> value in a column holds are, as entity ids, and how many: no world, any thread.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_children_at(byte* value, ulong** outItems, uint* outCount);

    /// <summary>Where the UTF-8 of a <c>Name</c> value in a column is, and how many bytes: no world, any thread.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_name_at(byte* value, byte** outBytes, uint* outLength);

    /// <summary>Reads what mesh and material an entity is drawn with.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_mesh(
        nint world,
        ulong entity,
        ulong* outMesh,
        ulong* outMaterial,
        uint* outFound);

    /// <summary>Reads what mesh an entity carries, material or no material: 0 for one the engine did not make, or none.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_mesh_carried(nint world, ulong entity, ulong* outMesh, uint* outFound);

    /// <summary>
    /// Copies a mesh's corners, three floats each, and its triangles' corners, as indices, as many of
    /// each as there is room for, and writes how many there are and whether its data could be read.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_mesh_geometry(
        nint world,
        ulong mesh,
        float* outPositions,
        uint positionCapacity,
        uint* outPositionsWritten,
        uint* outPositionsTotal,
        uint* outIndices,
        uint indexCapacity,
        uint* outIndicesWritten,
        uint* outIndicesTotal,
        uint* outFound);

    /// <summary>Reads what material an entity is drawn with, mesh or no mesh.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_material(nint world, ulong entity, ulong* outMaterial, uint* outFound);

    /// <summary>Has the engine's camera project as the Scene panel asks; see <c>abyss_core::render::set_projection</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_set_projection(nint world, void* projection);

    /// <summary>Has a camera of the game's project as asked; see <c>abyss_core::world::AbyssWorld::set_projection_of</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_set_projection(nint world, ulong camera, void* projection);

    /// <summary>Fogs a camera of the game's, or clears it of fog for a null fog; see <c>abyss_core::render::set_fog</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_set_fog(nint world, ulong camera, void* fog);

    /// <summary>How a camera of the game's is fogged, and whether it is.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_fog(nint world, ulong camera, void* outFog, uint* outFogged);

    /// <summary>Gives a 3D camera of the game's volumetric fog, or takes it off for a null fog; see <c>abyss_core::volumetric::set_volumetric_fog</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_set_volumetric_fog(nint world, ulong camera, void* fog);

    /// <summary>A 3D camera's volumetric fog, and whether it has one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_volumetric_fog(nint world, ulong camera, void* outFog, uint* outFogged);

    /// <summary>Makes an entity of the game's a box of fog, or takes its fog away for a null one; see <c>abyss_core::volumetric::set_fog_volume</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_fog_volume_set(nint world, ulong entity, void* volume);

    /// <summary>An entity's box of fog, and whether it is one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_fog_volume(nint world, ulong entity, void* outVolume, uint* outIs);

    /// <summary>Gives a camera of the game's a sky, or takes it away for a null sky; see <c>abyss_core::sky::set_sky</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_set_sky(nint world, ulong camera, void* sky);

    /// <summary>The sky a camera of the game's has, and whether it has one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_sky(nint world, ulong camera, void* outSky, uint* outHas);

    /// <summary>Gives a camera of the game's a skybox, or takes it away for a null one; see <c>abyss_core::skybox::set_skybox</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_set_skybox(nint world, ulong camera, void* sky);

    /// <summary>The skybox a camera of the game's has, and whether it has one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_skybox(nint world, ulong camera, void* outSky, uint* outHas);

    /// <summary>Gives a camera of the game's a bloom, in HDR, or takes it away for a null bloom; see <c>abyss_core::post::set_bloom</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_set_bloom(nint world, ulong camera, void* bloom);

    /// <summary>A camera of the game's bloom, and whether it has one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_bloom(nint world, ulong camera, void* outBloom, uint* outHas);

    /// <summary>Gives a camera of the game's a depth of field, or takes it away for a null one; see <c>abyss_core::post::set_depth_of_field</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_set_depth_of_field(nint world, ulong camera, void* depth);

    /// <summary>A camera of the game's depth of field, and whether it has one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_depth_of_field(nint world, ulong camera, void* outDepth, uint* outHas);

    /// <summary>How a camera of the game's projects.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_camera_projection(nint world, ulong camera, void* outProjection);

    /// <summary>Confines the game's camera to a rectangle of the window, in physical pixels.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_set_viewport(
        nint world,
        uint x,
        uint y,
        uint width,
        uint height,
        uint enabled);

    /// <summary>Reports everything typed for the game since the last call.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_text(nint world, uint** outCharacters, uint* outCount);

    /// <summary>Reports everything typed into the primary window since the last call, whoever it is for.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_text_window(nint world, uint** outCharacters, uint* outCount);

    /// <summary>Reports every key that went down or came up for the game since the last call, in order.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_keys(nint world, void** outEvents, uint* outCount);

    /// <summary>Reports every key that went down or came up in the primary window since the last call, in order.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_keys_window(nint world, void** outEvents, uint* outCount);

    /// <summary>
    /// Reports every file dragged over a window or dropped on it since the last call, in order, and
    /// the UTF-8 their paths are in; each entry is a <see cref="NativeFileDrop"/>.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_input_file_drops(
        nint world,
        NativeFileDrop** outDrops,
        uint* outCount,
        byte** outPaths,
        uint* outPathsLength);

    /// <summary>Reports the window's logical size and scale factor.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_size(
        nint world,
        float* outWidth,
        float* outHeight,
        float* outScale,
        uint* outFound);

    /// <summary>Puts an icon on the window, from a PNG file.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_set_icon(nint world, string path, uint* outApplied);

    /// <summary>Puts the executable's own icon on the window.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_set_icon_from_executable(nint world, uint* outApplied);

    /// <summary>A game's icon at one size, as a PNG.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_icon_png(string path, uint size, byte* output, uint capacity, uint* outWritten);

    /// <summary>A game's icon at one size, as four bytes a pixel.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_icon_pixels(string path, uint size, byte* output, uint capacity);

    /// <summary>A Mac app's icon at one size, its layers on Apple's plate, as a PNG: <c>background</c> null for <c>color</c>, <c>0xRRGGBBAA</c>.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_icon_mac_png(string? background, uint color, string? foreground, uint size, byte* output, uint capacity, uint* outWritten);

    /// <summary>A Mac app's icon at one size, as four bytes a pixel.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_icon_mac_pixels(string? background, uint color, string? foreground, uint size, byte* output, uint capacity);

    /// <summary>An iOS app's icon at one size, its layers filling an opaque square, as a PNG: <c>background</c> null for <c>color</c>, <c>0xRRGGBBAA</c>.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_icon_ios_png(string? background, uint color, string? foreground, uint size, byte* output, uint capacity, uint* outWritten);

    /// <summary>An iOS app's icon at one size, cut as a home screen shows it, as four bytes a pixel.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_icon_ios_pixels(string? background, uint color, string? foreground, uint size, byte* output, uint capacity);

    /// <summary>One layer of an Android app's adaptive icon at one density's size, as a PNG, <c>inset</c> not 0 to fill its middle 72 dp.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_icon_android_layer_png(string path, uint size, uint inset, byte* output, uint capacity, uint* outWritten);

    /// <summary>An Android app's adaptive icon as a launcher shows it, cut by a circle, as four bytes a pixel.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_icon_android_pixels(string? background, uint color, uint inset, string? foreground, uint size, byte* output, uint capacity);

    /// <summary>The engine's version, as UTF-8.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_engine_version(byte* output, uint capacity, uint* outWritten);

    /// <summary>Installs the camera painted triangles are drawn by, and the white texture.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_paint_enable(nint world, ulong* outCamera);

    /// <summary>Puts an RGBA image where batches naming an id will find it, its pixels drawn as squares however large where <c>nearest</c> is one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_paint_texture_sampled(
        nint world,
        uint id,
        uint width,
        uint height,
        byte* pixels,
        uint pixelsLength,
        byte nearest);

    /// <summary>Draws one frame of triangles and reports how many reached a mesh.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_paint_submit(
        nint world,
        void* vertices,
        uint vertexCount,
        uint* indices,
        uint indexCount,
        void* batches,
        uint batchCount,
        uint* outTriangles);

    /// <summary>How many draw calls the last painted frame needed.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_paint_draw_calls(nint world, uint* outCount);

    /// <summary>Fills a buffer with a page of the world's entities.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_entities(
        nint world,
        uint skip,
        void* outIds,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>Fills a buffer with the components Bevy puts on an entity along with this one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_requires(
        nint world,
        uint component,
        uint* outIds,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>
    /// Writes, for each asked component, whether a load built from the roots brings it, then for
    /// each of its fields and enums whether the entity holds what that load gives; and, as JSON, what
    /// a scene writes of each enum that differs. Structural: spawns and takes away an entity to ask.
    /// </summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_given(
        nint world,
        ulong entity,
        uint* roots,
        uint rootCount,
        uint* asked,
        uint askedCount,
        byte* outGiven,
        uint capacity,
        uint* outTotal,
        byte* outDifferences,
        uint differencesCapacity,
        uint* outDifferencesWritten);

    /// <summary>Writes what a new value of a component made from bytes starts as.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_start(
        nint world,
        uint component,
        byte* outBytes,
        uint capacity);

    /// <summary>Says what a new value of a component declared from C# starts as: one value's bytes, from its field initializers.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_set_start(
        nint world,
        uint component,
        byte* start,
        uint len);

    /// <summary>Fills a buffer with the component ids an entity carries.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_components(
        nint world,
        ulong entity,
        uint* outIds,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>Fills a buffer with the component ids every entity in one archetype carries.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_archetype_components(
        nint world,
        uint archetype,
        uint* outIds,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>Writes what a component is called, as UTF-8 with a trailing NUL.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_name(
        nint world,
        uint component,
        byte* buffer,
        uint capacity,
        uint* outWritten);

    /// <summary>Reports a component's size, and whether the id names anything.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_size(
        nint world,
        uint component,
        uint* outSize,
        uint* outFound);

    /// <summary>Fills a buffer with a component's field table, found by id.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_fields(
        nint world,
        uint component,
        NativeFieldDescriptor* outFields,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>Copies one entity's component into a buffer.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_component_read(
        nint world,
        ulong entity,
        uint component,
        byte* outBytes,
        uint capacity,
        uint* outWritten);

    /// <summary>Writes bytes into one entity's component, if the engine can vouch for them.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_component_write(
        nint world,
        ulong entity,
        uint component,
        uint offset,
        byte* bytes,
        uint length);

    /// <summary>The operating system handle for the engine's window, and which kind it is.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_handle(nint world, uint* outKind, ulong* outHandle);

    /// <summary>Opens a window beside the primary one, hidden, in physical pixels.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_spawn(
        nint world,
        int x,
        int y,
        uint width,
        uint height,
        uint flags,
        uint background,
        string? title,
        ulong* outId);

    /// <summary>Closes a window opened beside the primary one, and everything drawing into it.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_despawn(nint world, ulong id);

    /// <summary>Moves a secondary window's top left corner, in physical pixels.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_place(nint world, ulong id, int x, int y);

    /// <summary>Sizes a secondary window's client area, in physical pixels.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_resize(nint world, ulong id, uint width, uint height);

    /// <summary>Shows a secondary window, which opens hidden.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_show(nint world, ulong id);

    /// <summary>Gives a secondary window the keyboard.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_focus(nint world, ulong id);

    /// <summary>Changes what a window is called: zero for the primary, or a secondary window's id.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_retitle(nint world, ulong id, string? title);

    /// <summary>Says whether the platform's request to close the primary window is the caller's to answer.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_hold_close(nint world, uint held);

    /// <summary>What a window is doing: zero for the primary, or a secondary window's id.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_state(nint world, ulong id, void* outState);

    /// <summary>Sets the pointer's shape over a window: zero for the primary.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_set_cursor(nint world, ulong id, uint shape);

    /// <summary>The pointer's shape over a window: zero for the primary.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_cursor(nint world, ulong id, uint* outShape);

    /// <summary>Hides the pointer over a window and holds it there, or lets go of it where it was taken: zero for the primary.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_capture_cursor(nint world, ulong id, uint captured);

    /// <summary>Shows or hides the pointer over a window, held or not: zero for the primary.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_show_cursor(nint world, ulong id, uint shown);

    /// <summary>Whether the pointer over a window is held: zero for the primary.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_cursor_captured(nint world, ulong id, uint* outCaptured);

    /// <summary>The operating system's handle for a secondary window, once it exists.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_window_secondary_handle(
        nint world,
        ulong id,
        uint* outKind,
        ulong* outHandle);

    /// <summary>Fills a buffer with the monitors the platform reported, the primary first.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_monitors(
        nint world,
        void* outMonitors,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>Starts recording the engine's side of each frame's time, or stops it; see <c>abyss_core::profile</c>.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_profile_record(nint world, uint recording);

    /// <summary>The number of the frame being timed, and whether one is.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_profile_frame(nint world, ulong* outFrame, uint* outFound);

    /// <summary>Takes the frames timed and not read yet, oldest first, as many as fit.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_profile_frames(nint world, void* outFrames, uint capacity, uint* outWritten);

    /// <summary>Takes the render thread's drawings timed and not read yet, oldest first, as many as fit.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_profile_renders(nint world, void* outRenders, uint capacity, uint* outWritten);

    /// <summary>What a part of a profile is called: a frame's main schedule (kind 0) or a render thread's part (kind 1).</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_profile_part_name(nint world, uint kind, uint index, byte* outText, uint capacity, uint* outWritten);

    /// <summary>Draws one frame of triangles into a secondary window, at a size the caller says.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_paint_window(
        nint world,
        ulong id,
        void* vertices,
        uint vertexCount,
        uint* indices,
        uint indexCount,
        void* batches,
        uint batchCount,
        float width,
        float height,
        uint* outTriangles);

    /// <summary>Moves the game's camera into a window: zero for the primary.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_set_window(nint world, ulong id);

    /// <summary>Switches the game's camera on (non-zero) or off.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_render_set_active(nint world, uint active);

    /// <summary>
    /// Hands the frame loop to Bevy. Does not return until the loop ends, and the world is gone
    /// when it does.
    /// </summary>
    /// <remarks>
    /// The callback must not let an exception escape into Rust; the managed wrapper catches.
    /// </remarks>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_app_run(
        nint world,
        delegate* unmanaged[Cdecl]<nint, NativeFrameTime*, int> frame,
        delegate* unmanaged[Cdecl]<nint, NativeFrameTime*, int> fixedStep,
        nint userData,
        int* outExitCode);

    /// <summary>Registers a plain-data component type by name and memory layout.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_register(
        nint world,
        string name,
        uint size,
        uint align,
        uint* outComponentId);

    /// <summary>Registers a plain-data component type that also says where its fields are.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_register_described(
        nint world,
        string name,
        uint size,
        uint align,
        NativeFieldDescriptor* fields,
        uint fieldCount,
        uint* outComponentId);

    /// <summary>Says which fields of a declared component are turns, each the name its four numbers are under, one to a line.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_component_set_turns(nint world, uint component, string turns);

    /// <summary>Registers a list component: each entity's a list of items of this size and these fields.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_list_register(
        nint world,
        string name,
        uint itemSize,
        uint itemAlign,
        NativeFieldDescriptor* fields,
        uint fieldCount,
        uint* outComponentId);

    /// <summary>What one item of a list component is: its size, its alignment and its fields.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_list_item(
        nint world,
        uint component,
        uint* outSize,
        uint* outAlign,
        NativeFieldDescriptor* outFields,
        uint capacity,
        uint* outWritten,
        uint* outTotal);

    /// <summary>Makes room in one list for at least this many items. Takes no world, so a worker thread may call it for its own rows.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_list_reserve(NativeListHeader* header, uint capacity);

    /// <summary>How many items an entity's list holds.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_list_len(nint world, ulong entity, uint component, uint* outLen);

    /// <summary>Copies an entity's list's items out, as many as there is room for, and says how many it holds.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_list_read(
        nint world,
        ulong entity,
        uint component,
        byte* outBytes,
        uint capacity,
        uint* outCount);

    /// <summary>Writes bytes into an entity's list's items, at an offset into them.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_list_write(
        nint world,
        ulong entity,
        uint component,
        uint offset,
        byte* bytes,
        uint length);

    /// <summary>Gives an entity's list these bytes as its items.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_list_set(nint world, ulong entity, uint component, byte* bytes, uint length);

    /// <summary>Makes an entity's list hold this many items, each new one a copy of the last.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_list_resize(nint world, ulong entity, uint component, uint count);

    /// <summary>Where an entity's list's header is, to read and write its items in place until the next structural change.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_list_pointer(nint world, ulong entity, uint component, NativeListHeader** outHeader);

    /// <summary>Sets a blend shape's weight on every node at or under an entity whose mesh has it, looked for at a place first, -1 for none; how many it set.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_blend_shape_set(nint world, ulong entity, string name, int hint, float weight, uint* outSet);

    /// <summary>A blend shape's weight on the first node at or under an entity whose mesh has it, and whether one has.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_blend_shape_get(nint world, ulong entity, string name, int hint, float* outWeight, uint* outFound);

    /// <summary>Shows the weights a clip's curves give the blend shapes under an animator a time into it, in what is drawn alone; whether the clip sets any.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_blend_shapes_pose(nint world, ulong entity, ulong clip, float time, uint* outShown);

    /// <summary>Lets go of the blend shapes' weights shown under an animator: each mesh drawn with its list's again.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_blend_shapes_pose_end(nint world, ulong entity);

    /// <summary>The names of the blend shapes of the mesh a node is drawn with, each ended by a null byte; the two-call shape.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_blend_shape_names(nint world, ulong entity, byte* outNames, uint capacity, uint* outWritten);

    /// <summary>The weights each blend shape of the mesh a node is drawn with reaches from and to, two floats a shape; the two-call shape.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_blend_shape_ranges(nint world, ulong entity, byte* outRanges, uint capacity, uint* outWritten);

    /// <summary>The world's store of texts, held until given to <see cref="abyss_text_store_release"/>; made and read from any thread under its own lock.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_text_store(nint world, nint* outStore);

    /// <summary>Lets go of a store <see cref="abyss_text_store"/> gave.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_text_store_release(nint store);

    /// <summary>A handle to a text holding these bytes of UTF-8: the one held already for equal text, or a new one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_text_make(nint store, byte* text, uint length, ulong* outText);

    /// <summary>Copies the UTF-8 of the text a handle names, as much as there is room for, and says how long it is.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_text_read(nint store, ulong text, byte* outBytes, uint capacity, uint* outLength);

    /// <summary>How many sweeps have let go of a text: a handle read before the last of them may name none now.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_text_swept(nint store, ulong* outSwept);

    /// <summary>Spawns zero-initialized entities carrying every listed component.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entity_spawn_batch(
        nint world,
        uint* componentIds,
        uint componentCount,
        uint entityCount);

    /// <summary>Creates a query over the given terms.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_query_create(
        nint world,
        NativeQueryTerm* terms,
        uint termCount,
        NativeQueryFilter* filters,
        uint filterCount,
        nint* outQuery);

    /// <summary>Destroys a query. Null is a no-op.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void abyss_query_destroy(nint query);

    /// <summary>Resolves the query against the world's current shape.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_query_resolve(
        nint world,
        nint query,
        NativeChunk** outChunks,
        uint* outChunkCount,
        ulong* outVersion);

    /// <summary>Bumps change ticks for every write column in the resolved chunks.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_query_mark_changed(nint world, nint query);

    /// <summary>Releases the borrows a query holds. No-op when borrow checking is off.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_query_release(nint world, nint query);

    /// <summary>Turns development-time borrow checking on or off.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_set_borrow_checking(nint world, uint enabled);

    /// <summary>Reads whether borrow checking is active.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_world_borrow_checking(nint world, uint* outEnabled);

    /// <summary>Registers a component set that entities can be created with.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_archetype_register(
        nint world,
        uint* componentIds,
        uint count,
        uint* outArchetype);

    /// <summary>Reads the byte offsets and total size of a spawn payload.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_archetype_layout(
        nint world,
        uint archetype,
        uint entityCount,
        uint* outOffsets,
        uint* outTotalBytes);

    /// <summary>Reads how many components an archetype has.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_archetype_component_count(
        nint world,
        uint archetype,
        uint* outCount);

    /// <summary>Reserves entity ids that a later spawn command will create.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entities_reserve(nint world, uint count, ulong* outEntities);

    /// <summary>Returns reserved ids that will not be used.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_entities_release(nint world, ulong* entities, uint count);

    /// <summary>Looks up a component the engine declares itself, with the layout to check.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_engine_component_lookup(
        nint world,
        string name,
        uint* outComponentId,
        uint* outSize,
        uint* outAlign);

    /// <summary>Looks up a registered system by its display name.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_system_lookup(nint world, string name, uint* outSystemId);

    /// <summary>Runs a hosted Bevy system, applying its deferred buffers before returning.</summary>
    /// <remarks>
    /// This call owns the world for its duration, so no chunk pointer resolved from it may be in
    /// use on another thread. The schedule arranges that by making a hosted system a barrier.
    /// </remarks>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_system_run(nint world, uint systemId);

    /// <summary>Looks up a native body by name.</summary>
    /// <remarks>
    /// Takes no world handle, and neither does <see cref="abyss_native_body_run"/>: bodies are
    /// code, not world state. That is what lets a body run on a worker thread while other systems
    /// are resolving queries against the world - it touches nothing they touch.
    /// </remarks>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_native_body_lookup(string name, uint* outBody);

    /// <summary>Reads the columns a native body expects, in term order.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_native_body_columns(
        uint body,
        NativeColumn* outColumns,
        uint capacity,
        uint* outCount);

    /// <summary>Runs a native body over already-resolved chunks.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_native_body_run(
        uint body,
        NativeChunk* chunks,
        uint chunkCount,
        float deltaTime,
        ulong frame);

    /// <summary>Applies a recorded command buffer.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_commands_apply(
        nint world,
        NativeCommandHeader* headers,
        uint headerCount,
        byte* data,
        uint dataLength,
        NativeCommandOutcome* outOutcome);

    /// <summary>Registers a resource type by name and memory layout.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_resource_register(
        nint world,
        string name,
        uint size,
        uint align,
        uint* outResourceId);

    /// <summary>Gives the resource a zero-initialized value, replacing any existing one.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_resource_insert(nint world, uint resourceId);

    /// <summary>Removes the resource's value.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_resource_remove(nint world, uint resourceId, uint* outRemoved);

    /// <summary>Removes the resource's value and the entity it was held on, which a removal keeps for the next value.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_resource_forget(nint world, uint resourceId, uint* outRemoved);

    /// <summary>Reads whether the resource currently holds a value.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_resource_has(nint world, uint resourceId, uint* outPresent);

    /// <summary>
    /// Fetches pointers to several resources in one call, taking the borrows the terms declare.
    /// </summary>
    /// <remarks>
    /// Terms rather than bare ids because a borrow has to know whether it is shared or exclusive.
    /// Pair every successful call with <see cref="abyss_resource_release"/>.
    /// </remarks>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_resource_pointers(
        nint world,
        NativeResourceTerm* resources,
        uint count,
        byte** outPointers);

    /// <summary>Releases the borrows a resource fetch took for the same terms.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_resource_release(
        nint world,
        NativeResourceTerm* resources,
        uint count);

    /// <summary>Registers a system by the access it declares.</summary>
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_system_register(
        nint world,
        string name,
        NativeQueryTerm* terms,
        uint termCount,
        NativeQueryFilter* filters,
        uint filterCount,
        NativeResourceTerm* resources,
        uint resourceCount,
        uint* outSystemId);

    /// <summary>Removes every registered system.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_system_clear(nint world);

    /// <summary>Removes every system registered after the first <paramref name="count"/>, keeping those and the engine's own.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_system_clear_after(nint world, uint count);

    /// <summary>Reads the number of registered systems.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_system_count(nint world, uint* outCount);

    /// <summary>Reads whether two systems may be in flight at the same time.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_system_compatible(
        nint world,
        uint first,
        uint second,
        uint* outCompatible);

    /// <summary>Computes the conflict graph over every registered system.</summary>
    [LibraryImport(Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int abyss_schedule_conflicts(
        nint world,
        NativeSystemConflict** outConflicts,
        uint* outCount);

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
