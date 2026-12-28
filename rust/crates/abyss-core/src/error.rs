//! Error type shared by the engine core and the FFI boundary.
//!
//! Every variant maps to a stable negative integer code. The codes are part of the ABI: once
//! published they must not be reused for a different meaning, because compiled C# assemblies
//! carry them.

use core::fmt;

/// Success code returned across the FFI boundary.
pub const ABYSS_OK: i32 = 0;

/// Anything that can go wrong inside the engine core.
#[derive(Debug, Clone, PartialEq, Eq)]
#[non_exhaustive]
pub enum AbyssError {
    /// A required pointer argument was null.
    NullArgument(&'static str),
    /// A string argument was not valid UTF-8.
    InvalidUtf8,
    /// `size`/`align` do not describe a layout Bevy will accept.
    ///
    /// Bevy asserts `layout.pad_to_align() == layout`, so `size` must be a multiple of `align`,
    /// and `align` must be a non-zero power of two.
    InvalidLayout {
        /// Requested size in bytes.
        size: u32,
        /// Requested alignment in bytes.
        align: u32,
    },
    /// The component id is not registered in this world.
    ComponentNotRegistered(u32),
    /// The component exists but is not stored in a table, so it has no contiguous representation
    /// that can be handed out as a pointer.
    ComponentNotTableStored(u32),
    /// The same component id appeared twice in one query.
    DuplicateQueryTerm(u32),
    /// A filter contradicts the query it belongs to, so it could never match.
    ContradictoryFilter(u32),
    /// The id was registered as a resource and cannot be used as a component.
    NotAComponent(u32),
    /// The archetype id is not registered in this world.
    ArchetypeNotRegistered(u32),
    /// A recorded command used an unrecognized kind.
    UnknownCommand(u32),
    /// A spawn command carried an entity id that is not a valid id at all.
    MalformedEntityId(u64),
    /// A spawn command named an entity that already exists.
    EntityAlreadyExists(u64),
    /// A recorded command reaches outside the data buffer it was given.
    CommandOutOfBounds {
        /// The offending command's data offset.
        offset: u32,
    },
    /// No engine-owned component is registered under that name.
    EngineComponentNotFound(String),
    /// No engine system is registered under that name.
    EngineSystemNotFound(String),
    /// No native body is registered under that name.
    NativeBodyNotFound(String),
    /// The native body id does not exist.
    NativeBodyNotRegistered(u32),
    /// A hosted Bevy system refused to run, or returned an error.
    NativeSystemFailed(String),
    /// The system id names a system of the wrong kind for the operation.
    NotABevySystem(u32),
    /// The id is not registered as a resource in this world.
    ResourceNotRegistered(u32),
    /// The resource is registered but holds no value yet.
    ResourceNotInserted(u32),
    /// The system id is not registered in this world.
    SystemNotRegistered(u32),
    /// A column was borrowed in a way that conflicts with a borrow already outstanding.
    ConflictingBorrow {
        /// The component whose borrow clashed.
        component: u32,
        /// The table it clashed in. Borrows are per column, so two queries writing this component
        /// in different tables do not reach here at all.
        table: u32,
        /// Whether the *requested* borrow was a write.
        requested_write: bool,
    },
    /// A resource was borrowed in a way that conflicts with a borrow already outstanding.
    ///
    /// Distinct from [`ConflictingBorrow`](Self::ConflictingBorrow) because resources and
    /// components are numbered out of one id space but borrowed in two, so a shared code would
    /// report "id 4 is busy" without saying which of the two things called 4 is meant.
    ConflictingResourceBorrow {
        /// The resource whose borrow clashed.
        resource: u32,
        /// Whether the *requested* borrow was a write.
        requested_write: bool,
    },
    /// A world was asked for with a renderer and no window, so there would be nothing to present
    /// to.
    NoWindow,
    /// A rendering call was made on a world made without a renderer.
    NoRenderer,
    /// An asset call was made on a world made without assets.
    AssetsNotEnabled,
    /// An asset id named nothing the engine created.
    AssetNotFound(u64),
    /// An asset id named something let go of that has since gone, or was let go of twice; see
    /// `crate::asset::held`.
    ///
    /// Told apart from [`Self::AssetNotFound`] because it is a different mistake: the number was
    /// right, and whoever kept it misjudged how long what it named would last.
    AssetReleased(u64),
    /// Pixels a caller supplied could not make an image, or a file a texture is imported from or
    /// into could not be read or written; the message says which and how.
    InvalidImage(String),
    /// A shader file could not be read, or what it takes could not be; the message says how. See
    /// `crate::shading`.
    InvalidShader(String),
    /// Vertex data the caller supplied could not describe a mesh; the message says how.
    InvalidMesh(String),
    /// An entity id named nothing the world holds.
    EntityNotFound(u64),
    /// The entity exists and does not carry that component.
    ComponentNotPresent {
        /// The entity that was asked about.
        entity: u64,
        /// The component it does not have.
        component: u32,
    },
    /// A component whose bytes the engine will not let a caller write; see [`crate::inspect`].
    ComponentNotWritable(u32),
    /// An asset path that would resolve outside the asset root, or is otherwise unusable.
    InvalidAssetPath(String),
    /// A field table that does not describe the component it was handed in with.
    InvalidFieldTable(String),
    /// A name that cannot refer to an asset; the message says why.
    InvalidAssetName(String),
    /// A material description the engine cannot honor; the message says why.
    InvalidMaterial(String),
    /// An import setting this build does not name; the message says which field and which number.
    InvalidImportSettings(String),
    /// A painting call was made on a world where painting was never enabled.
    PaintNotEnabled,
    /// A frame of triangles did not describe itself consistently; the message says how.
    InvalidPaintFrame(String),
    /// An icon that could not be read, or that the window system refused; the message says which.
    InvalidWindowIcon(String),
    /// An archetype number named nothing this world has built.
    ArchetypeNotFound(u32),
    /// A window id named no window this engine opened beside the primary one - or, for zero, there
    /// is no primary window.
    WindowNotFound(u64),
    /// A request to open or change a window that cannot be honored; the message says why.
    InvalidWindowRequest(String),
    /// Nothing in this world answers to that name: not a component the engine declares, not one
    /// declared from C#, and not a type Bevy's registry knows as a component.
    ComponentNotFound(String),
    /// A value of the component was asked to be made from bytes - zeroed, or copied in - and the
    /// component has a Rust type the engine does not declare, so a byte pattern is not a value of
    /// it.
    ComponentNotPlainData(u32),
    /// The component's type has no default the engine can reach through Bevy's registry, so there
    /// is no value to give an entity; the type needs `#[reflect(Component, Default)]`.
    ComponentHasNoDefault(u32),
    /// A list was asked of a component that is no list; see [`crate::list`].
    ComponentNotAList(u32),
    /// A text's handle names none: its text was let go of, no component holding it, or it was
    /// never made. See [`crate::text`].
    TextGone(u64),
    /// Items of a list were read or written past what it holds: `end` bytes into one that holds
    /// `held`.
    ListOutOfRange {
        /// The list component.
        component: u32,
        /// Where the read or write would have ended, in bytes into the items.
        end: u32,
        /// How many bytes of items the list holds.
        held: u32,
    },
    /// A message was written to the log at a severity the ABI does not number.
    UnknownLogSeverity(u32),
    /// A path that names no enum the component holds, or a component whose type Bevy's registry
    /// cannot reach; the message says which.
    ChoiceNotFound(String),
    /// A value that is not one of the enum's, or that the enum would not take; the message says
    /// what was wrong with it.
    InvalidChoice(String),
    /// An entity put where it cannot go: under itself, before an entity that is not a sibling there,
    /// or one the engine owns; or given a transform that is not all numbers. The message says which.
    /// See `crate::order::place` and `crate::handle::place`.
    InvalidPlacement(String),
    /// A snapshot was put back into a world other than the one it was taken of, where its entities
    /// and its component ids mean nothing.
    SnapshotOfAnotherWorld,
    /// A game mode the ABI does not number; see `crate::game::GameMode`.
    UnknownGameMode(u32),
    /// A file or folder the platform would not put in its trash; the text says what it said.
    ///
    /// Nothing was deleted: the call either moves the whole of what it was given or leaves it
    /// where it was. See `crate::recycle`.
    NotTrashed(String),
    /// The platform's clipboard would not be read or written; the text says what it said. See
    /// `crate::clipboard`.
    ClipboardRefused(String),
    /// A way of drawing the Scene panel the ABI does not number; see `crate::scene_draw::SceneDraw`.
    UnknownSceneDraw(u32),
    /// An entity named as a scene is not one: it carries no `Scene`, or it is gone. See
    /// `crate::scene`.
    NotAScene(u64),
    /// An entity that cannot change scene: a child, which is always in its parent's, or a scene,
    /// which is in none. The message says which. See `crate::scene`.
    InvalidSceneMove(String),
    /// A pack that could not be written, opened or read, or that is not one this build reads; the
    /// message says which and why. See `crate::pack`.
    InvalidPack(String),
    /// A model's skins and clips that could not be read, a clip it does not have, or a clip played on
    /// an entity with no `Animator`; the message says which. See `crate::animation`.
    InvalidAnimation(String),
    /// A projection for the engine's camera that projects nothing: a field of view that is not
    /// one, planes in the wrong order, or what is not a number; the message says which. See
    /// `crate::render::set_projection`.
    InvalidProjection(String),
    /// A sound clip that could not be read as sound, settings for one that say what the engine does
    /// not have, or a sound asked for that cannot be played; the message says which. See
    /// `crate::audio`.
    InvalidAudio(String),
    /// A project's list of sorting layers that is not one: Default not first, two layers of one
    /// identity or name, a layer with no name, or an axis that is neither Z nor Y; the message says
    /// which. See `crate::sprite::SortingLayers`.
    InvalidSortingLayers(String),
    /// An image's slices that are not: a slice of nothing or reaching past the image, two of one
    /// identity, or a border wider than its slice; the message says which. See
    /// `crate::sprite::sheet`.
    InvalidSpriteSheet(String),
    /// A game's input actions that are not: a map, an action or a binding that is not one, or two of
    /// one name where names must differ; the message says which. See `crate::input::actions`.
    InvalidInputActions(String),
    /// A player's data that cannot be kept: no folder said for it, a name that is no file under
    /// it, or a file the platform will not write, read or delete; the message says which. See
    /// `crate::preferences`.
    InvalidPlayerData(String),
    /// A class of an element's that is not one - no name, or a name holding a space, which would be
    /// two - or a change to one that is none; the message says which. See `crate::ui::style`.
    InvalidUiClass(String),
    /// A package that is not one, or a path naming a package the project does not have; the message
    /// says which. See `crate::packages`.
    InvalidPackage(String),
    /// A project's Time settings that a clock cannot be given: a fixed step or a largest frame out of
    /// range, a largest frame shorter than a step, or a scale below 0; the message says which. See
    /// `crate::time`.
    InvalidTimeSettings(String),
    /// Something asked of a Particle Emitter the ABI does not number; see `crate::particles`.
    UnknownParticleRequest(u32),
    /// A physics package registered as a provider of colliders that cannot be: written against
    /// another version of the contract, or with no id; the message says which. See
    /// `crate::colliders`.
    InvalidColliders(String),
    /// A Line's point asked for by a place past its last; see `crate::line`.
    LinePointOutOfRange {
        /// The place asked for.
        index: u32,
        /// How many points it has.
        count: u32,
    },
    /// A camera's fog that fogs nothing as it is asked: a falloff there is none of, a linear one
    /// whose end is not past its start, a density that is not more than nothing, or what is not a
    /// number; or an entity that is no camera. See `crate::render::set_fog`.
    InvalidFog(String),
    /// What is asked of the interface that it cannot be: an image region that is no rectangle, a
    /// place that is no number, a document of no identity, or an entity that is no element. See
    /// `crate::ui::image::set_image`, `crate::ui::style::move_to` and `crate::ui::document::open`.
    InvalidUiRequest(String),
    /// How a game asks to be shown that it cannot be: a window mode there is none of, or a cap on the
    /// frames above the most. See `crate::display::apply`.
    InvalidDisplay(String),
    /// A light or an ambient light a game asked for that cannot be: an entity that is no light, or no
    /// camera, a strength less than nothing, or a number that is not one. See `crate::lighting`.
    InvalidLight(String),
    /// A camera's sky that cannot be drawn as it is asked: a horizon reaching less than a degree or
    /// past straight up, a glow's exponent below 1, or what is not a number; or an entity that is no
    /// camera. See `crate::sky::set_sky`.
    InvalidSky(String),
    /// A camera's bloom or depth of field that cannot be drawn as it is asked: a number outside what
    /// Bevy's effect takes, a mode there is none of, or what is not a number; or an entity that is no
    /// camera. See `crate::post`. Or a camera's shake that is no distance or lasts no time, or one
    /// asked of what is no camera; see `crate::camera_follow::shake`.
    InvalidCameraEffect(String),
    /// A Tilemap's tiles that cannot be read as a scene keeps them: text of no version this engine
    /// reads, a slice named by no identity, or a cell holding a slice the tiles do not name. See
    /// `crate::tilemap::Tiles::parse`.
    InvalidTiles(String),
    /// A link a game asked to open that is not a web page's - not `http` or `https`, naming no
    /// site, or holding a space - or one the platform could not hand on; see `crate::link`.
    InvalidLink(String),
    /// A call between a game's code and the page it plays on where there is no page: outside a
    /// browser, where a game's `[JSImport]` methods go to its stand-in instead; see `crate::page`.
    NoPage,
    /// A screenshot of the game that cannot be taken: no Game view, no camera of the game's drawing,
    /// a supersample there is none of, nowhere to keep it, or a picture wider or higher than the GPU
    /// draws; see `crate::capture`.
    InvalidScreenshot(String),
    /// A video of the game that cannot be recorded, or that failed as it was: no Game view, a size
    /// or rate it cannot be made at, nowhere to keep it, no encoder on the platform, or one that
    /// refused what it was given; see `crate::record`.
    InvalidRecording(String),
    /// A game's languages or strings that cannot be used: a code that is no language's, a default
    /// not among the languages, a language the game does not have, or strings not in the form they
    /// are read in; see `crate::localization`.
    InvalidStrings(String),
    /// A session that could not be begun on disk: its folder, its log or its marker could not be
    /// made; the message says which and why. See `crate::session`.
    InvalidSession(String),
    /// A call into Java where there is none: anywhere but on Android, where a game's
    /// `[JavaImport]` methods go to its stand-in instead; see `crate::java`.
    NoJava,
    /// What a call into Java threw, or why it could not be made - its class or its method not
    /// there - as Java says it; see `crate::java`.
    JavaException(String),
    /// An entry point only the editor calls, called in a game's executable, which is built without
    /// what it does; see `abyss-macros`. Names the entry point.
    NotInBuiltGame(&'static str),
    /// An entry point of an engine module a game's executable was built without, as it uses nothing of
    /// it, or the Profiler, as its build profile did not ask for it; see `abyss-macros`. Names the
    /// entry point and the module.
    LeftOutOfBuild(&'static str, &'static str),
    /// Data that cannot be encrypted or decrypted as it is asked: a key of the wrong length, a place
    /// to write it of the wrong size, or no random bytes from the platform; the message says which.
    /// Data that is not what was encrypted with the key is no error. See `crate::encryption`.
    InvalidEncryption(String),
    /// The network could not do what it was asked: a port another program serves on, an address
    /// that names no machine, a socket the system will not give or can no longer read; the message
    /// says which. See `crate::net`.
    Network(String),
    /// A video that cannot be played as it is asked: an entity with no Video Player, a sound track
    /// it has not, or a platform the engine has no decoder on; the message says which. See
    /// `crate::video`.
    Video(String),
    /// A font made from pictures of its letters that cannot be made as it is described: a size or
    /// a picture too large, a page that cannot be read, a letter not on its page; the message says
    /// which. See `crate::asset::image_font`.
    InvalidFont(String),
    /// A number that names no way a spline turns at a knot; see `crate::spline::KnotMode`.
    UnknownKnotMode(u32),
    /// A terrain's heights or weights that cannot be what is asked: a file that is no terrain's, of
    /// a version this engine does not read, or cut short; a resolution there is none of; heights from
    /// another tool's file that are no square; or a layer there is none of. See `crate::terrain`.
    InvalidTerrain(String),
    /// A camera's clouds that cannot be what is asked: an entity that is no camera, a number that is
    /// not one, a share outside 0 to 1, a size not above 0, a band out of reach or upside down, or a
    /// quality there is none of. See `crate::clouds`.
    InvalidClouds(String),
    /// The host's records of its side of the profile's frames that are not whole records of its
    /// kinds; the message says how. See `crate::profile`.
    InvalidProfile(String),
    /// An asset that exists and whose bytes have not arrived yet.
    ///
    /// **A fact about timing rather than a failure.** The id is real and usable - an entity can
    /// already be drawn with it - and what is not yet possible is describing what is in it. See
    /// `crate::asset::AssetRegistry::state` for how to wait.
    AssetNotReady(u64),
    /// Bevy's runner is driving the app, and this call needed the world outside a frame.
    ///
    /// Reachable only from a thread that is not the one running the frame callback, or from code
    /// that kept a world handle and used it after handing the loop over. Inside the callback the
    /// world *is* reachable, which is the whole point of lending it.
    AppIsDriving,
    /// The run loop finished, and Bevy's runner took the world with it.
    ///
    /// `App::run` moves the app into the runner and never gives it back - Bevy's contract is that
    /// a windowed app ends when its event loop does. So this is terminal rather than a state to
    /// recover from: the handle can only be destroyed.
    AppExited,
    /// A query was created with no terms.
    EmptyQuery,
    /// Chunk pointers were used after a structural change invalidated them.
    StalePointers {
        /// World version the chunks were resolved against.
        stamped: u64,
        /// World version now.
        current: u64,
    },
    /// A panic was caught at the FFI boundary.
    ///
    /// The world the call was using is poisoned by it: see [`AbyssError::Poisoned`].
    Panic,
    /// A panic in an earlier call left this world unusable, and it can only be destroyed.
    ///
    /// A panic means something the engine relies on broke part way through, and what it left is
    /// not known, so every later call on the world is refused rather than handed pointers into
    /// it. Holds what the panic said, where it was raised.
    Poisoned(String),
}

impl AbyssError {
    /// The stable ABI code for this error.
    pub const fn code(&self) -> i32 {
        match self {
            Self::NullArgument(_) => -1,
            Self::InvalidUtf8 => -2,
            Self::InvalidLayout { .. } => -3,
            Self::ComponentNotRegistered(_) => -4,
            Self::ComponentNotTableStored(_) => -5,
            Self::DuplicateQueryTerm(_) => -6,
            Self::EmptyQuery => -7,
            Self::StalePointers { .. } => -8,
            Self::ContradictoryFilter(_) => -9,
            Self::NotAComponent(_) => -12,
            Self::ArchetypeNotRegistered(_) => -15,
            Self::UnknownCommand(_) => -17,
            Self::CommandOutOfBounds { .. } => -18,
            Self::MalformedEntityId(_) => -19,
            Self::EntityAlreadyExists(_) => -20,
            Self::EngineComponentNotFound(_) => -25,
            Self::EngineSystemNotFound(_) => -26,
            Self::NativeBodyNotFound(_) => -21,
            Self::NativeBodyNotRegistered(_) => -22,
            Self::NativeSystemFailed(_) => -23,
            Self::NotABevySystem(_) => -24,
            Self::ResourceNotRegistered(_) => -13,
            Self::ResourceNotInserted(_) => -14,
            Self::SystemNotRegistered(_) => -10,
            Self::ConflictingBorrow { .. } => -11,
            Self::ConflictingResourceBorrow { .. } => -27,
            Self::NoWindow => -30,
            Self::NoRenderer => -31,
            Self::AssetsNotEnabled => -32,
            Self::AssetNotFound(_) => -33,
            Self::InvalidMesh(_) => -34,
            Self::EntityNotFound(_) => -37,
            Self::ComponentNotPresent { .. } => -38,
            Self::ComponentNotWritable(_) => -39,
            Self::InvalidFieldTable(_) => -40,
            Self::InvalidAssetPath(_) => -41,
            Self::InvalidAssetName(_) => -42,
            Self::InvalidMaterial(_) => -43,
            Self::AssetNotReady(_) => -44,
            Self::AssetReleased(_) => -65,
            Self::InvalidImage(_) => -66,
            Self::InvalidShader(_) => -67,
            Self::InvalidImportSettings(_) => -45,
            Self::PaintNotEnabled => -46,
            Self::InvalidPaintFrame(_) => -47,
            Self::InvalidWindowIcon(_) => -48,
            Self::ArchetypeNotFound(_) => -49,
            Self::WindowNotFound(_) => -50,
            Self::InvalidWindowRequest(_) => -51,
            Self::ComponentNotFound(_) => -52,
            Self::ComponentNotPlainData(_) => -53,
            Self::ComponentHasNoDefault(_) => -54,
            Self::ComponentNotAList(_) => -96,
            Self::ListOutOfRange { .. } => -97,
            Self::TextGone(_) => -98,
            Self::UnknownLogSeverity(_) => -55,
            Self::ChoiceNotFound(_) => -56,
            Self::InvalidChoice(_) => -57,
            Self::InvalidPlacement(_) => -62,
            Self::SnapshotOfAnotherWorld => -58,
            Self::UnknownGameMode(_) => -59,
            Self::NotTrashed(_) => -61,
            Self::ClipboardRefused(_) => -63,
            Self::UnknownSceneDraw(_) => -64,
            Self::NotAScene(_) => -68,
            Self::InvalidSceneMove(_) => -69,
            Self::InvalidPack(_) => -70,
            Self::InvalidAnimation(_) => -71,
            Self::InvalidProjection(_) => -72,
            Self::InvalidAudio(_) => -73,
            Self::InvalidSortingLayers(_) => -74,
            Self::InvalidSpriteSheet(_) => -75,
            Self::InvalidInputActions(_) => -76,
            Self::InvalidPlayerData(_) => -77,
            Self::InvalidUiClass(_) => -78,
            Self::InvalidPackage(_) => -79,
            Self::NotInBuiltGame(_) => -80,
            Self::InvalidTimeSettings(_) => -81,
            Self::UnknownParticleRequest(_) => -82,
            Self::InvalidColliders(_) => -83,
            Self::LinePointOutOfRange { .. } => -84,
            Self::InvalidFog(_) => -85,
            Self::InvalidUiRequest(_) => -86,
            Self::InvalidDisplay(_) => -87,
            Self::InvalidLight(_) => -88,
            Self::InvalidSky(_) => -89,
            Self::InvalidCameraEffect(_) => -90,
            Self::InvalidTiles(_) => -91,
            Self::InvalidLink(_) => -92,
            Self::NoPage => -93,
            Self::InvalidScreenshot(_) => -94,
            Self::InvalidRecording(_) => -95,
            Self::InvalidStrings(_) => -100,
            Self::InvalidSession(_) => -101,
            Self::NoJava => -102,
            Self::JavaException(_) => -103,
            Self::LeftOutOfBuild(..) => -104,
            Self::InvalidEncryption(_) => -105,
            Self::Network(_) => -106,
            Self::Video(_) => -107,
            Self::InvalidFont(_) => -108,
            Self::UnknownKnotMode(_) => -109,
            Self::InvalidTerrain(_) => -110,
            Self::InvalidClouds(_) => -111,
            Self::InvalidProfile(_) => -112,
            Self::AppIsDriving => -28,
            Self::AppExited => -29,
            Self::Panic => -99,
            Self::Poisoned(_) => -60,
        }
    }
}

impl fmt::Display for AbyssError {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            Self::NullArgument(name) => write!(f, "argument `{name}` was null"),
            Self::InvalidUtf8 => write!(f, "string argument was not valid UTF-8"),
            Self::InvalidLayout { size, align } => write!(
                f,
                "invalid component layout (size {size}, align {align}): align must be a non-zero \
                 power of two and size must be a multiple of align"
            ),
            Self::ComponentNotRegistered(id) => {
                write!(f, "component id {id} is not registered in this world")
            }
            Self::ComponentNotTableStored(id) => write!(
                f,
                "component id {id} is not table-stored and cannot be exposed as a column pointer"
            ),
            Self::DuplicateQueryTerm(id) => {
                write!(f, "component id {id} appears more than once in the query")
            }
            Self::EmptyQuery => write!(f, "a query must have at least one term"),
            Self::ContradictoryFilter(id) => write!(
                f,
                "the filter on component id {id} contradicts the query: a component the query \
                 already selects cannot also be constrained by With/Without, and the same \
                 component cannot be both With and Without"
            ),
            Self::NotAComponent(id) => write!(
                f,
                "id {id} was registered as a resource and cannot be used as a component; \
                 resources and components share an id space but not a purpose"
            ),
            Self::ArchetypeNotRegistered(id) => {
                write!(f, "archetype id {id} is not registered in this world")
            }
            Self::UnknownCommand(kind) => write!(
                f,
                "command kind {kind} is not recognized; the command buffer was built against a \
                 different ABI version"
            ),
            Self::MalformedEntityId(bits) => {
                write!(f, "0x{bits:016x} is not a valid entity id")
            }
            Self::EntityAlreadyExists(bits) => write!(
                f,
                "a spawn command named entity 0x{bits:016x}, which already exists; its id was \
                 reserved twice, or reused after the command that created it"
            ),
            Self::CommandOutOfBounds { offset } => write!(
                f,
                "the command at data offset {offset} reaches outside its buffer; no command in \
                 the buffer was applied"
            ),
            Self::EngineComponentNotFound(name) => write!(
                f,
                "no engine-owned component is named '{name}'; the engine declares Transform and \
                 GlobalTransform"
            ),
            Self::EngineSystemNotFound(name) => {
                write!(f, "no engine system is named '{name}'")
            }
            Self::NativeBodyNotFound(name) => write!(
                f,
                "no native body is registered under the name '{name}'; it must be registered \
                 before a schedule can add a system that runs it"
            ),
            Self::NativeBodyNotRegistered(id) => {
                write!(f, "native body id {id} does not exist")
            }
            Self::NativeSystemFailed(message) => {
                write!(f, "a hosted Bevy system did not run: {message}")
            }
            Self::NotABevySystem(id) => write!(
                f,
                "system id {id} is not a hosted Bevy system; only systems registered through \
                 `register_bevy_system` can be run by the engine itself"
            ),
            Self::ResourceNotRegistered(id) => {
                write!(f, "id {id} is not registered as a resource in this world")
            }
            Self::ResourceNotInserted(id) => write!(
                f,
                "resource id {id} is registered but holds no value; insert one before reading it"
            ),
            Self::SystemNotRegistered(id) => {
                write!(f, "system id {id} is not registered in this world")
            }
            Self::ConflictingBorrow { component, table, requested_write } => write!(
                f,
                "cannot take a {} borrow of component id {component} in table {table}: that \
                 column is already borrowed incompatibly. Either two queries are live over \
                 entities of the same shape at once, or a previous resolve was never released — \
                 dispose the chunk view, or run the query inside a registered system so its \
                 borrows are scoped automatically. Queries whose filters keep them to different \
                 shapes do not reach here, so this is a real overlap",
                if *requested_write { "write" } else { "read" }
            ),
            Self::ConflictingResourceBorrow { resource, requested_write } => write!(
                f,
                "cannot take a {} borrow of resource id {resource}: it is already borrowed \
                 incompatibly. Either a system holding it is still running, or a previous \
                 borrow was never released — dispose the borrow, or declare the resource on a \
                 system so its borrows are scoped automatically",
                if *requested_write { "write" } else { "read" }
            ),
            Self::NoWindow => write!(
                f,
                "rendering presents into a window's surface, and this world was asked for with a \
                 renderer and no window. Make it with one"
            ),
            Self::NoRenderer => write!(
                f,
                "rendering was never enabled on this world, so there is nothing to configure"
            ),
            Self::AssetsNotEnabled => write!(
                f,
                "this world was made without assets, so there is nowhere to put one. Make it with \
                 assets, or with a renderer, which brings them"
            ),
            Self::AssetNotFound(id) => {
                write!(f, "{} names nothing this world created", crate::asset::named(*id))
            }
            Self::AssetReleased(id) => write!(
                f,
                "{} was let go of, and has gone or was already let go of; keep it until nothing \
                 needs it, and let go of it once",
                crate::asset::named(*id)
            ),
            Self::InvalidImage(why) => write!(f, "the pixels cannot make an image: {why}"),
            Self::InvalidShader(why) => write!(f, "the shader cannot be used: {why}"),
            Self::InvalidMesh(why) => write!(f, "the mesh data cannot be used: {why}"),
            Self::EntityNotFound(bits) => {
                write!(f, "no entity with id {bits} is in this world")
            }
            Self::ComponentNotPresent { entity, component } => {
                write!(f, "entity {entity} does not carry component {component}")
            }
            Self::ComponentNotWritable(id) => write!(
                f,
                "component {id} cannot be written a byte at a time: it was not registered as \
                 plain data, and the write is not inside a field the engine describes. See \
                 abyss_core::inspect for why that rule is narrower than it looks"
            ),
            Self::InvalidFieldTable(why) => {
                write!(f, "the field table does not describe this component: {why}")
            }
            Self::InvalidAssetPath(why) => write!(f, "that asset path cannot be loaded: {why}"),
            Self::InvalidAssetName(why) => write!(f, "that asset name cannot be used: {why}"),
            Self::InvalidMaterial(why) => write!(f, "that material cannot be built: {why}"),
            Self::InvalidImportSettings(why) => {
                write!(f, "that file cannot be imported the way it was asked for: {why}")
            }
            Self::PaintNotEnabled => write!(
                f,
                "painting was never enabled on this world, so there is nowhere to draw into. \
                 Call EnablePainting first"
            ),
            Self::InvalidPaintFrame(why) => {
                write!(f, "that frame of triangles cannot be drawn: {why}")
            }
            Self::InvalidWindowIcon(why) => {
                write!(f, "that icon cannot be put on the window: {why}")
            }
            Self::ArchetypeNotFound(archetype) => {
                write!(f, "no archetype numbered {archetype} has been built in this world")
            }
            Self::WindowNotFound(0) => write!(f, "this world has no primary window"),
            Self::WindowNotFound(id) => {
                write!(f, "window {id} is not one this engine opened beside its primary window")
            }
            Self::InvalidWindowRequest(why) => write!(f, "that window cannot be made: {why}"),
            Self::ComponentNotFound(name) => write!(
                f,
                "nothing in this world is called '{name}': it is not a component the engine \
                 declares, not one declared from C#, and not a type Bevy's registry knows as a \
                 component — which needs #[derive(Reflect)] and #[reflect(Component)] on it"
            ),
            Self::ComponentNotPlainData(id) => write!(
                f,
                "component {id} cannot be made from bytes: it is declared in Rust, by Bevy or a \
                 plugin, and not every bit pattern is a value of it. Add it to an entity with its \
                 default value instead, and write the fields the engine describes"
            ),
            Self::ComponentNotAList(id) => {
                write!(
                    f,
                    "component {id} is not a list: only one declared with [AbyssList] holds items"
                )
            }
            Self::TextGone(text) => write!(
                f,
                "text {text:#x} is gone: nothing held it, so it was let go of. Keep a text in a \
                 component, or keep the string and make the text again"
            ),
            Self::ListOutOfRange { component, end, held } => write!(
                f,
                "list {component} holds {held} bytes of items, and this reaches {end} bytes in"
            ),
            Self::ComponentHasNoDefault(id) => write!(
                f,
                "component {id} has no default value the engine can reach, so there is nothing \
                 to give an entity; its type needs #[reflect(Component, Default)]"
            ),
            Self::UnknownLogSeverity(code) => {
                write!(f, "{code} is not a log severity; they run from 0 (trace) to 4 (error)")
            }
            Self::ChoiceNotFound(what) => write!(f, "no enum there: {what}"),
            Self::InvalidChoice(what) => write!(f, "not a value the enum takes: {what}"),
            Self::InvalidPlacement(what) => write!(f, "cannot put it there: {what}"),
            Self::SnapshotOfAnotherWorld => {
                write!(f, "a snapshot can only be put back into the world it was taken of")
            }
            Self::UnknownGameMode(code) => write!(
                f,
                "{code} is not a game mode; they are 0 (editing), 1 (playing) and 2 (paused)"
            ),
            Self::NotTrashed(why) => write!(f, "not put in the trash: {why}"),
            Self::ClipboardRefused(why) => write!(f, "the clipboard refused: {why}"),
            Self::InvalidColliders(why) => {
                write!(f, "a provider of colliders cannot be registered: {why}")
            }
            Self::LinePointOutOfRange { index, count } => {
                write!(
                    f,
                    "point {index} is not one of the Line's {count}; they are numbered from 0"
                )
            }
            Self::UnknownParticleRequest(code) => write!(
                f,
                "{code} asks a Particle Emitter nothing; it is asked 0 (play), 1 (stop) and 2 (emit)"
            ),
            Self::UnknownSceneDraw(code) => write!(
                f,
                "{code} is not a way of drawing the Scene panel; they are 0 (shaded), 1 (wireframe) and 2 (shaded wireframe)"
            ),
            Self::NotAScene(bits) => {
                write!(f, "entity {bits} is not a scene, so nothing can be put in it as one")
            }
            Self::InvalidSceneMove(what) => write!(f, "cannot move it to another scene: {what}"),
            Self::InvalidPack(why) => write!(f, "{why}"),
            Self::InvalidAnimation(why) => write!(f, "{why}"),
            Self::InvalidProjection(why) => write!(f, "that projection projects nothing: {why}"),
            Self::InvalidFog(why) => write!(f, "that fog fogs nothing: {why}"),
            Self::InvalidUiRequest(why) => write!(f, "{why}"),
            Self::InvalidDisplay(why) => write!(f, "{why}"),
            Self::InvalidLight(why) => write!(f, "{why}"),
            Self::InvalidSky(why) => write!(f, "that sky cannot be drawn: {why}"),
            Self::InvalidCameraEffect(why) => write!(f, "{why}"),
            Self::InvalidTiles(why) => write!(f, "a Tilemap's tiles cannot be read: {why}"),
            Self::InvalidLink(why) => write!(f, "{why}"),
            Self::NoPage => {
                write!(f, "there is no page to call: the game is not playing in a browser")
            }
            Self::InvalidScreenshot(why) => write!(f, "{why}"),
            Self::InvalidRecording(why) => write!(f, "{why}"),
            Self::InvalidStrings(why) => write!(f, "{why}"),
            Self::InvalidSession(why) => write!(f, "{why}"),
            Self::NoJava => {
                write!(f, "there is no Java to call: the game is not playing on Android")
            }
            Self::JavaException(thrown) => write!(f, "{thrown}"),
            // Not found in what a game uses, as the rest are: its build profile puts it in.
            Self::LeftOutOfBuild(entry, "profiler") => write!(
                f,
                "{entry} is the engine's Profiler, which this game was built without, as its build profile did not ask for it"
            ),
            Self::LeftOutOfBuild(entry, module) => write!(
                f,
                "{entry} is the engine's {module}, which this game was built without, as nothing in it used {module} when it was built"
            ),
            Self::InvalidAudio(why) => write!(f, "{why}"),
            Self::InvalidEncryption(why) => write!(f, "{why}"),
            Self::Network(why) => write!(f, "{why}"),
            Self::Video(why) => write!(f, "{why}"),
            Self::InvalidFont(why) => write!(f, "{why}"),
            Self::UnknownKnotMode(code) => write!(
                f,
                "{code} is not a way a spline turns at a knot; they are 0 (auto), 1 (mirrored), 2 (broken) and 3 (corner)"
            ),
            Self::InvalidTerrain(why) => write!(f, "that terrain cannot be: {why}"),
            Self::InvalidClouds(why) => write!(f, "those clouds cannot be: {why}"),
            Self::InvalidProfile(why) => {
                write!(f, "those profile records cannot be passed on: {why}")
            }
            Self::InvalidSortingLayers(why) => write!(f, "{why}"),
            Self::InvalidInputActions(why) => write!(f, "{why}"),
            Self::InvalidPlayerData(why) => write!(f, "{why}"),
            Self::InvalidUiClass(why) => write!(f, "{why}"),
            Self::InvalidPackage(why) | Self::InvalidTimeSettings(why) => write!(f, "{why}"),
            Self::NotInBuiltGame(entry) => write!(
                f,
                "{entry} is the editor's, and a built game is made without it: what it does is not in \
                 the executable"
            ),
            Self::InvalidSpriteSheet(why) => write!(f, "{why}"),
            Self::AssetNotReady(id) => write!(
                f,
                "{} has not finished loading, so there is nothing in it to describe yet",
                crate::asset::named(*id)
            ),
            Self::AppIsDriving => write!(
                f,
                "the world is unreachable: Bevy's runner is driving the app and is between \
                 frames. A world handle is usable from inside the frame callback, which is where \
                 gameplay code belongs once the loop has been handed over"
            ),
            Self::AppExited => write!(
                f,
                "the run loop has finished and took the world with it. `App::run` moves the app \
                 into its runner and never returns it, which is Bevy's contract for a windowed \
                 app, so this handle can only be destroyed"
            ),
            Self::StalePointers { stamped, current } => write!(
                f,
                "chunk pointers are stale: resolved at world version {stamped}, world is now at \
                 {current}; re-resolve the query after any structural change"
            ),
            Self::Panic => write!(f, "a panic was caught at the FFI boundary"),
            Self::Poisoned(panic) => write!(
                f,
                "this world was poisoned by a panic in an earlier call, and can only be \
                 destroyed. The panic: {panic}"
            ),
        }
    }
}

impl core::error::Error for AbyssError {}

/// Convenience alias used throughout the core.
pub type AbyssResult<T> = Result<T, AbyssError>;

#[cfg(test)]
mod tests {
    use super::*;

    /// A message written across several lines of source reads as one line: each break is a `\`
    /// continuation, and none is a newline with the next line's indentation after it. Two were,
    /// until a panic's message came out of the editor that way.
    #[test]
    fn a_message_written_across_lines_reads_as_one() {
        let continued = [
            AbyssError::InvalidLayout { size: 3, align: 0 },
            AbyssError::ContradictoryFilter(1),
            AbyssError::NotAComponent(1),
            AbyssError::UnknownCommand(9),
            AbyssError::EntityAlreadyExists(1),
            AbyssError::CommandOutOfBounds { offset: 4 },
            AbyssError::NativeBodyNotFound("body".into()),
            AbyssError::NotABevySystem(1),
            AbyssError::ConflictingBorrow { component: 1, table: 2, requested_write: true },
            AbyssError::ConflictingResourceBorrow { resource: 1, requested_write: false },
            AbyssError::NoWindow,
            AbyssError::AssetsNotEnabled,
            AbyssError::PaintNotEnabled,
            AbyssError::EngineComponentNotFound("Mesh".into()),
            AbyssError::ComponentNotWritable(1),
            AbyssError::ComponentNotFound("Orbit".into()),
            AbyssError::ComponentNotPlainData(1),
            AbyssError::ComponentHasNoDefault(1),
            AbyssError::ComponentNotAList(1),
            AbyssError::ListOutOfRange { component: 1, end: 8, held: 4 },
            AbyssError::TextGone(1),
            AbyssError::AppIsDriving,
            AbyssError::AppExited,
            AbyssError::StalePointers { stamped: 1, current: 2 },
            AbyssError::Poisoned("panic caught at the FFI boundary: broke".into()),
        ];

        for error in continued {
            let message = error.to_string();
            assert!(!message.contains('\n'), "{error:?} breaks its line: {message:?}");
            assert!(!message.contains("  "), "{error:?} has a gap in it: {message:?}");
        }
    }

    /// The list above names the messages somebody thought to check, and three were missing from it
    /// with the break in them. So the source is read for the break itself: an escaped newline
    /// followed by the indentation of the line it was meant to continue onto.
    #[test]
    fn no_message_is_continued_with_an_escaped_newline() {
        // Put together here rather than written out, so this test's own source does not hold it.
        let broken = format!("{}n{}", '\\', " ".repeat(8));

        for (number, line) in include_str!("error.rs").lines().enumerate() {
            assert!(!line.contains(&broken), "error.rs:{} breaks its message: {line}", number + 1);
        }
    }
}
