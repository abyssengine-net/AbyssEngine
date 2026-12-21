//! The world wrapper: a Bevy `App` plus the bookkeeping the shared-memory boundary needs.

use core::alloc::Layout;
use core::ptr::NonNull;
use std::alloc;
use std::collections::{HashMap, HashSet};

use bevy_app::{App, PluginsState};
use bevy_ecs::component::{ComponentId, StorageType};
use bevy_ecs::entity::Entity;
use bevy_ecs::resource::IsResource;
use bevy_ecs::system::{BoxedSystem, IntoSystem, System};
use bevy_ecs::world::World;
use bevy_ptr::OwningPtr;

use crate::borrow::BorrowLedger;
use crate::command::ArchetypeRegistry;
use crate::component::ComponentSpec;
use crate::engine;
use crate::error::{AbyssError, AbyssResult};
use crate::resource::ResourceTerm;
use crate::system::{SystemRegistry, SystemSpec};

/// Where the Bevy world is, which is not always here.
///
/// While the host drives, this owns the app and the world is inside it. `App::run` **moves** the
/// app into the runner for good, so the world is then reachable only inside the host's frame
/// callback, where Bevy has lent a `&mut World` to an exclusive system. A state machine says which,
/// where a nullable pointer would make every error say the same thing.
// Clippy is right that `Owned(App)` dwarfs the other variants (about 1.6 KB against a pointer), but
// one exists per world, already behind a `Box`; boxing would add an indirection on every access.
#[allow(clippy::large_enum_variant)]
pub(crate) enum Hosted {
    /// The host drives, and this type owns the app.
    Owned(App),
    /// Bevy's runner drives, and is between frames. Nothing can reach the world right now.
    Driving,
    /// Inside the host's frame callback: the world Bevy lent for the duration of this call.
    ///
    /// # Safety
    ///
    /// The pointer is derived from the `&mut World` held by the exclusive system that set it, and
    /// is cleared before that system returns. It is used only while that reference is dormant -
    /// the system does nothing between parking the pointer and clearing it except call the host -
    /// so the two never alias in use.
    Lent(NonNull<World>),
    /// The runner returned and took the app with it. Terminal.
    Exited,
}

/// The world `hosted` holds, if it can be reached now: apart from [`AbyssWorld`], so its other
/// fields can be borrowed beside the world.
fn hosted_world_mut(hosted: &mut Hosted) -> AbyssResult<&mut World> {
    match hosted {
        Hosted::Owned(app) => Ok(app.world_mut()),
        // SAFETY: see `Hosted::Lent`; as `try_bevy_world`.
        Hosted::Lent(world) => Ok(unsafe { world.as_mut() }),
        Hosted::Driving => Err(AbyssError::AppIsDriving),
        Hosted::Exited => Err(AbyssError::AppExited),
    }
}

/// The entity `bits` name, or [`AbyssError::MalformedEntityId`] where they name none.
pub(crate) fn entity_of(bits: u64) -> AbyssResult<Entity> {
    Entity::try_from_bits(bits).ok_or(AbyssError::MalformedEntityId(bits))
}

/// A Bevy app, plus a structural version counter.
///
/// It is an `App`, not a bare `World`, because everything Bevy adds above the ECS (windowing,
/// rendering, assets, audio) is a `Plugin`, and plugins are installed only into an [`App`]; the
/// world is one call away. It does not change who drives: Bevy's schedule advances only when
/// [`update_bevy`](Self::update_bevy) is called, or once the loop is handed over with a window.
///
/// Column pointers handed to a scripting language are valid only until the world changes shape,
/// since spawning, despawning or adding a component can move entities between tables and
/// reallocate columns. Every structural operation bumps `version`; a resolved query records the
/// version it saw and refuses its chunks once stale, so a read of freed memory becomes a named
/// error.
pub struct AbyssWorld {
    hosted: Hosted,
    version: u64,
    /// Development-time aliasing checks. Disabled by default; see [`crate::borrow`].
    borrows: BorrowLedger,
    /// Systems declared against this world, and their access sets.
    systems: SystemRegistry,
    /// Hosted `bevy_ecs` systems, by the id they hold in [`systems`](Self::systems).
    ///
    /// Sparse: only the ids registered through
    /// [`register_bevy_system`](Self::register_bevy_system) appear, because every other system is
    /// run by the caller rather than by the engine.
    bevy_systems: HashMap<u32, BoxedSystem>,
    /// How many of the systems are the engine's own, which are registered first and never go.
    engine_systems: u32,
    /// Component sets entities can be created with; see [`crate::command`].
    archetypes: ArchetypeRegistry,
    /// Ids registered as resources, so the component/resource crossover can be rejected.
    resources: HashSet<u32>,
    /// Components the engine itself declares, by the name C# binds to them with.
    ///
    /// Kept explicitly rather than looked up through Bevy's own type names: those are full Rust
    /// paths (`abyss_core::engine::Transform`) and are not part of any contract, so building the
    /// managed binding on them would break on a refactor that renamed a module.
    engine_components: Vec<EngineComponent>,
    /// Entities Bevy spawns for its own bookkeeping when a `World` is created.
    ///
    /// `World::new()` is not empty: a resource is an entity, and Bevy inserts its own as it makes a
    /// world (bevy_ecs 0.20.1, `src/world/mod.rs:161-185`). Subtracting this baseline keeps
    /// [`entity_count`](AbyssWorld::entity_count) reporting what a game developer means by "how
    /// many entities are there".
    internal_entities: u32,
    /// Whether windowing has been installed, and so whether the runner is already claimed.
    windowed: bool,
    /// Whether rendering has been installed.
    rendering: bool,
    /// Whether the asset server and the asset types are installed.
    assets: bool,
    /// The camera and light the renderer spawned, if it has been enabled.
    render_entities: Option<crate::render::RenderEntities>,
    /// Every asset the engine created for a caller, and the number each is known by.
    ///
    /// Kept here rather than as a Bevy resource because it holds strong handles, and what keeps
    /// them alive has to outlive any one frame; see [`crate::asset`].
    asset_registry: crate::asset::AssetRegistry,
    /// The camera, textures and pooled meshes a painted frame is drawn into.
    ///
    /// Here rather than as a Bevy resource for the same reason the asset registry is:
    /// it holds strong handles to the meshes and images every frame draws
    /// with, and what keeps those alive has to outlive any one frame.
    paint: crate::paint::PaintRuntime,
    /// A position in the keyboard message buffer, so typed characters are reported once each.
    ///
    /// Here rather than as a Bevy resource because it is the *host's* position: two readers would
    /// want two cursors, and the one that matters belongs to whoever is driving the frame.
    text: crate::input::TextStream,
    /// The host's position in the keys that went down and came up, in order; see
    /// [`crate::input::KeyStream`].
    keys: crate::input::KeyStream,
    /// The game's own positions in what is typed and in the keys, apart from the host's, so an
    /// editor and the game it plays each read every character once; see [`Self::read_text`].
    game_text: crate::input::TextStream,
    game_keys: crate::input::KeyStream,
    /// The host's position in the files dragged in from the desktop; see
    /// [`crate::input::FileDropStream`].
    drops: crate::input::FileDropStream,
    /// Component ids registered through [`ComponentSpec`], and so plain data by contract.
    ///
    /// Recorded because an inspector writing bytes into a component needs to know that every
    /// bit pattern is a valid value, and Bevy has no way to ask. See [`crate::inspect`].
    dynamic_components: HashSet<u32>,

    /// Field tables for components a scripting language declared, by component id.
    ///
    /// Engine components carry their table in [`EngineComponent`] because a Rust type has one
    /// table for the life of the program. A declared component does not: the table arrives with
    /// the registration, so it belongs to the world that registration happened in.
    dynamic_fields: HashMap<u32, Vec<crate::layout::FieldDescriptor>>,

    /// What a new value of a component a scripting language declared starts as, by component id,
    /// where its declaration gives one other than zero: a C# struct's field initializers, run by
    /// its constructor and handed over as bytes. See
    /// [`set_component_start`](Self::set_component_start).
    component_starts: HashMap<u32, Box<[u8]>>,

    /// Declared components by the name they were registered under.
    ///
    /// Bevy holds the name too, inside a `ComponentDescriptor`, and has no public way to search
    /// by it - `Components::get_id` wants a `TypeId`, which a component declared at runtime does
    /// not have. So the one direction nothing upstream answers is kept here, and it is the
    /// direction a scene file needs: a file names `Spin`, and something has to turn that into
    /// the id this world gave it.
    dynamic_names: HashMap<String, u32>,

    /// Where each component a move went onto is listed among an entity's: the place of the one it
    /// was moved from. See [`components_of`](AbyssWorld::components_of).
    places: HashMap<u32, u32>,

    /// Components taken off entities by [`AbyssWorld::take_components`], or their values before
    /// [`AbyssWorld::reset_components`], kept under the number the caller chose so they can be
    /// put back.
    kept: HashMap<u64, Vec<Kept>>,
    /// Entities taken out of the world by [`AbyssWorld::take_entities`], with everything under
    /// them, kept under the number the caller chose so they can be put back.
    pub(crate) taken: HashMap<u64, crate::snapshot::Taken>,
    /// Every text the world holds. Here rather than only in the [`crate::text::Texts`] resource,
    /// which shares it, so a text is made and read under the store's own lock, from any thread,
    /// without the Bevy world; see [`crate::text`].
    texts: crate::text::SharedStore,
}

/// One component's value as it was, taken off an entity or reset.
enum Kept {
    /// A value reflection can rebuild: Bevy's, a plugin's, or the engine's reflected ones.
    Reflected(core::any::TypeId, Box<dyn bevy_reflect::PartialReflect>),
    /// A plain-data value, declared from C# or by the engine: its bytes are all of it, and the
    /// texts it holds held while it is kept; see [`crate::text`].
    Bytes(
        ComponentId,
        Vec<u8>,
        #[expect(dead_code, reason = "held to hold its texts")] Option<crate::text::Pinned>,
    ),
    /// A list's items, as bytes, and the texts they hold; see [`crate::list`].
    List(
        ComponentId,
        Vec<u8>,
        #[expect(dead_code, reason = "held to hold its texts")] Option<crate::text::Pinned>,
    ),
}

impl Default for AbyssWorld {
    fn default() -> Self {
        Self::new()
    }
}

/// Registers one engine-owned component and records the layout C# has to mirror.
///
/// The size and alignment come from Bevy's own `ComponentInfo` rather than from `size_of` here, so
/// what crosses the boundary is what the storage actually uses.
fn engine_component<T: bevy_ecs::component::Component + crate::layout::DescribedLayout>(
    world: &mut World,
    name: &'static str,
) -> EngineComponent {
    let id = world.register_component::<T>();
    let layout =
        world.components().get_info(id).expect("a component just registered has info").layout();

    EngineComponent {
        name,
        id: id.index() as u32,
        size: layout.size() as u32,
        align: layout.align() as u32,
        fields: T::fields(),
        start: zeroed_start,
    }
}

/// Registers one engine-owned component whose field table is recovered by reflection.
///
/// [`engine_component`] but for the line that produces `fields`: nothing here knows its layout; see
/// [`crate::reflect`]. What comes out of the FFI is the same.
fn reflected_component<T: bevy_ecs::component::Component + bevy_reflect::Reflect + Default>(
    world: &mut World,
    name: &'static str,
) -> EngineComponent {
    let id = world.register_component::<T>();
    let layout =
        world.components().get_info(id).expect("a component just registered has info").layout();

    EngineComponent {
        name,
        id: id.index() as u32,
        size: layout.size() as u32,
        align: layout.align() as u32,
        fields: crate::reflect::fields_of::<T>(),
        start: default_start::<T>,
    }
}

/// A new value of an engine component with no default of its own: zero, as one declared from C#
/// starts.
fn zeroed_start(_: &[crate::layout::FieldDescriptor], out: &mut [u8]) {
    out.fill(0);
}

/// A new value of `T` as its own `Default` makes it, at the offsets `fields` names, and zero
/// between them. Only the fields are copied: what lies between them in a value of `T` is padding,
/// which nothing initialized.
fn default_start<T: Default>(fields: &[crate::layout::FieldDescriptor], out: &mut [u8]) {
    out.fill(0);

    let value = T::default();
    let base = (&raw const value).cast::<u8>();

    for field in fields {
        let (start, size) = (field.offset as usize, field.size() as usize);

        if start + size > out.len().min(size_of::<T>()) {
            continue;
        }

        // SAFETY: the range was checked to lie inside a value of `T`, and a described field is a
        // number or an array of numbers, every byte of which `T::default()` initialized.
        let bytes = unsafe { core::slice::from_raw_parts(base.add(start), size) };
        out[start..start + size].copy_from_slice(bytes);
    }
}

/// What a component name finds, before anything has been registered for it.
enum Named {
    /// A component this world already has an id for.
    Id(u32),
    /// A type Bevy's registry knows as a component and this world has never stored.
    Unregistered(bevy_ecs::reflect::ReflectComponent),
}

/// One component the engine declares itself, and the layout C# must mirror to use it.
#[derive(Debug, Clone, Copy)]
pub struct EngineComponent {
    /// The name C# binds to it by.
    pub name: &'static str,
    /// Bevy `ComponentId` index.
    pub id: u32,
    /// Size of one value in bytes.
    pub size: u32,
    /// Required alignment in bytes.
    pub align: u32,
    /// Where each field sits, derived from the compiler rather than assumed.
    ///
    /// See [`crate::layout`]: this is what lets C# read a component whose layout it could not
    /// safely mirror.
    pub fields: &'static [crate::layout::FieldDescriptor],
    /// Writes what a new value starts as into a buffer of `size` bytes, given `fields`: the type's
    /// own default where it has one - the transform is the identity - and zero where it has not.
    /// See [`AbyssWorld::start_value`].
    pub start: fn(&[crate::layout::FieldDescriptor], &mut [u8]),
}

/// What a world has from the moment it is created: a window, assets, a renderer.
///
/// A game's plugins are installed last and find what is already there, as a Bevy app adds
/// Bevy's plugins first (`App::new().add_plugins(DefaultPlugins)`) and the game's after. A
/// plugin's `build` runs when it is added (bevy_app 0.20.1, `src/app.rs:545`), so what it asks of
/// the app is answered by what came before. Three common plugin behaviors depend on that:
///
/// - It checks before adding a Bevy plugin. An ecosystem plugin needing the clock adds
///   `TimePlugin` if `is_plugin_added` says it is missing; checked before the renderer, which
///   brings the clock, it adds one, and the engine's own addition then hits Bevy's refusal of a
///   plugin added twice (`src/app.rs:528-532`, `src/plugin.rs:146-153`).
/// - It sets up drawing only if there is a renderer. `MaterialPlugin` sets up its rendering half
///   only `if let Some(render_app) = app.get_sub_app_mut(RenderApp)` (bevy_pbr 0.20.1,
///   `src/material.rs:460`), so a game material built before the renderer is never drawn, with
///   no error.
/// - What it adds to Bevy's schedules belongs to the game and runs only during play (see
///   [`crate::game`]). Bevy's clock added from a game plugin would stand still during editing,
///   and Bevy would stop clearing its messages, which that plugin ties to its fixed update
///   (bevy_time 0.20.1, `src/lib.rs:100-104`).
///
/// So these parts are named here and installed before the game's plugins, which come last, as
/// after `DefaultPlugins`. Nothing adds them to a world later.
#[derive(Debug, Clone, Default)]
pub struct WorldSetup {
    /// A window, and Bevy's input with it; see [`crate::window`]. Opening one hands the frame loop
    /// to the platform: see [`crate::app::run`].
    pub window: Option<crate::window::WindowSpec>,
    /// The asset server and the asset types; see [`crate::render::enable_assets`]. A renderer
    /// brings them too, from Bevy's default root, when this says nothing.
    pub assets: Option<AssetSpec>,
    /// The renderer, and the camera and light it starts with; see [`crate::render`]. Presents into
    /// the window, so it needs one.
    pub rendering: Option<crate::render::RenderSpec>,
    /// Whether sound is heard: played to the platform's output rather than to nothing. A world with
    /// assets plays sound either way; see [`crate::audio`].
    pub audio: bool,
}

impl WorldSetup {
    /// Assets and nothing else: what a world that holds meshes and materials without drawing them
    /// needs, which is every test that does.
    pub fn assets(root: Option<&str>) -> Self {
        Self { assets: Some(AssetSpec { root: root.map(str::to_owned) }), ..Self::default() }
    }
}

/// Where a world's assets are read from.
#[derive(Debug, Clone, Default)]
pub struct AssetSpec {
    /// The directory every loaded path is resolved against, or `None` for Bevy's own default of
    /// `assets` beside the executable. The only boundary between a path from a script and the rest
    /// of the disk.
    pub root: Option<String>,
}

impl AbyssWorld {
    /// Creates an empty world: no window, no assets, no renderer, and the game's plugins.
    ///
    /// The engine's own components and systems are registered here rather than on demand, so their
    /// ids are the same in every world and a lookup by name never has to ask whether something has
    /// been set up yet.
    pub fn new() -> Self {
        Self::built(&WorldSetup::default(), crate::game::install)
    }

    /// Creates a world with what `setup` names, and then the game's plugins; see [`WorldSetup`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::NoWindow`] if it names a renderer and no window, since a renderer presents
    /// into one.
    ///
    /// # Panics
    ///
    /// From `winit`, if it names a window and this is not the process's main thread.
    pub fn with(setup: &WorldSetup) -> AbyssResult<Self> {
        if setup.rendering.as_ref().is_some_and(|rendering| rendering.gpu) && setup.window.is_none()
        {
            return Err(AbyssError::NoWindow);
        }

        Ok(Self::built(setup, crate::game::install))
    }

    /// Builds a world with what `setup` names, then hands it to `game`, which is what installs the
    /// game's plugins - a parameter so a test can install plugins of its own in their place.
    pub(crate) fn built(setup: &WorldSetup, game: impl FnOnce(&mut App)) -> Self {
        // Before the app, so that whatever Bevy says while building it is kept; see `crate::log`.
        // Once per process: every world after the first finds it already there.
        crate::log::install();

        // `App::new()` is the minimal one: the `Main` schedule and the `AppExit` message, and no
        // window, renderer or runner. Bevy's own plugins are added on top of this when something
        // asks for them, so a headless world - every test, every benchmark, a dedicated server -
        // pays for none of them.
        let mut app = App::new();

        // Transform propagation. Installed for every world rather than on demand, because a
        // transform that is not propagated is not a transform - it is a local offset nothing
        // resolves. It costs three systems in `PostUpdate` and a resource; a world whose entities
        // carry no transform runs them over an empty query.
        engine::install_transforms(&mut app);

        // Switching an entity off takes what is under it with it. Before anything builds a query,
        // which is when a query learns what to leave out; see `crate::active`.
        crate::active::install(&mut app);
        crate::order::install(&mut app);
        crate::scene::install(&mut app);
        // Bevy's input and the game's actions read from it, in every world: one with no window
        // has no devices, and a test writes into it what a device would.
        crate::input::install(&mut app);
        // Where a player's own data is kept, none until a game or an editor says.
        crate::preferences::install(&mut app);
        // When each frame begins and ends, which the session's watchdog reads; see
        // `crate::session`.
        crate::session::install(&mut app);
        // How many frames a second are drawn, and no more than a game caps them at.
        crate::display::install(&mut app);
        // How many fixed steps the game has taken, counted as each begins.
        crate::time::install(&mut app);
        // The project's layers, and every camera's mask of them: before a camera is made, as a
        // requirement is taken only then.
        crate::layer::install(&mut app);
        // What draws each camera's Skybox: Bevy's skybox, given while its cubemap is in hand.
        crate::skybox::install(&mut app);
        // What marks an entity a server copies to its players, for the Inspector to add.
        app.register_type::<crate::net::replication::Networked>();
        // A player's fixed clock, kept ahead of its server's; nothing for a game alone.
        crate::net::install(&mut app);
        // What a project's Time settings say of the game's clock, Bevy's own until it says: there
        // from the start, as a resource is an entity, so the world's entities are counted without
        // it.
        app.init_resource::<crate::time::TimeSettings>();
        // A game's languages and strings, none until a project with languages says; see
        // `crate::localization`.
        app.init_resource::<crate::localization::Localization>();

        let world = app.world_mut();

        let engine_components = vec![
            // Bevy's transform is `#[repr(Rust)]` and the compiler really does reorder it, so
            // these two go through the reflected path rather than a hand-written table. That is
            // the whole reason `crate::reflect` exists, cashed in on the components it was written
            // for; see `crate::engine` for what the recovered layout turned out to be.
            reflected_component::<engine::Transform>(world, "Transform"),
            reflected_component::<engine::GlobalTransform>(world, "GlobalTransform"),
            engine_component::<engine::LayoutProbe>(world, "LayoutProbe"),
            reflected_component::<crate::net::replication::Networked>(world, "Networked"),
            // `ReflectProbe` is not here: it stands in for a plugin's component, so it is reached
            // as one is, through Bevy's type registry.
        ];

        // Counted after the app is built, not after `World::new()`, so whatever `App` spawns for
        // its own bookkeeping is part of the baseline rather than showing up as somebody's
        // entities.
        let internal_entities = world.entities().count_spawned();
        let mut this = Self {
            hosted: Hosted::Owned(app),
            version: 1,
            borrows: BorrowLedger::new(),
            systems: SystemRegistry::new(),
            bevy_systems: HashMap::new(),
            engine_systems: 0,
            archetypes: ArchetypeRegistry::new(),
            resources: HashSet::new(),
            engine_components,
            internal_entities,
            windowed: false,
            rendering: false,
            assets: false,
            render_entities: None,
            asset_registry: crate::asset::AssetRegistry::default(),
            paint: crate::paint::PaintRuntime::default(),
            text: crate::input::TextStream::default(),
            keys: crate::input::KeyStream::default(),
            game_text: crate::input::TextStream::default(),
            game_keys: crate::input::KeyStream::default(),
            drops: crate::input::FileDropStream::default(),
            dynamic_components: HashSet::new(),
            dynamic_fields: HashMap::new(),
            component_starts: HashMap::new(),
            dynamic_names: HashMap::new(),
            places: HashMap::new(),
            kept: HashMap::new(),
            taken: HashMap::new(),
            texts: crate::text::SharedStore::default(),
        };

        this.register_engine_systems();
        this.engine_systems = this.systems.len() as u32;

        if let Hosted::Owned(app) = &mut this.hosted {
            // The window, then the asset server, then the renderer, which reads the asset server
            // as it builds (see `crate::render::enable_rendering`).
            if let Some(window) = &setup.window {
                crate::window::open_window(app, window);
                this.windowed = true;
            }

            if setup.assets.is_some() || setup.rendering.is_some() {
                let root = setup.assets.as_ref().and_then(|assets| assets.root.as_deref());
                crate::render::enable_assets(app, root);
                crate::audio::install(app, setup.audio);
                this.asset_registry.set_shader_folder(crate::shading::folder(root));
                this.asset_registry.set_asset_folder(crate::asset::folder(root));
                if let Some(packages) = app.world().get_resource::<crate::packages::Packages>() {
                    this.asset_registry.set_packages(packages.clone());
                }
                this.assets = true;
            }

            if let Some(rendering) = &setup.rendering {
                this.render_entities = Some(crate::render::enable_rendering(app, rendering));
                // Without a GPU nothing is drawn, so nothing the editor draws over is added.
                this.rendering = rendering.gpu;
            }

            // Bevy's gizmos, for a game to draw with and the editor to show, after the assets
            // their lines are handed on in; see `crate::game_gizmos`.
            crate::game_gizmos::enable(app);
            // And the editor's drawing of the Splines' curves with them, where the assets brought
            // Splines; see `crate::spline`.
            #[cfg(feature = "editor")]
            if this.assets {
                crate::spline::enable_drawing(app);
            }

            // Last, so the game's plugins find everything the world was made with, as a Bevy
            // game's find `DefaultPlugins` (see `WorldSetup`), and so the engine's own components
            // have the same ids with a game's plugin or without.
            game(app);

            // After the game's, so Bevy's wireframe is added only where a game has not added it,
            // as Bevy's examples do; see `crate::scene_draw`. The Scene panel's, so not in a game.
            #[cfg(feature = "editor")]
            if this.rendering {
                crate::scene_draw::enable(app);
            }

            // Counted again, since a resource is an entity: what the setup and the game made - the
            // asset server, the window, the renderer's camera, the game's `GamePlay` and whatever
            // resources its plugins insert - is where a world starts, as what `App` made is,
            // rather than somebody's entities.
            this.internal_entities = app.world().entities().count_spawned();
        }

        this
    }

    /// The components the engine declares itself.
    pub fn engine_components(&self) -> &[EngineComponent] {
        &self.engine_components
    }

    /// Finds an engine-owned component by the name C# binds to it with.
    pub fn engine_component(&self, name: &str) -> AbyssResult<EngineComponent> {
        self.engine_components
            .iter()
            .find(|component| component.name == name)
            .copied()
            .ok_or_else(|| AbyssError::EngineComponentNotFound(name.to_string()))
    }

    /// Whether the component id is one the engine declares itself.
    ///
    /// The caller needs this to know whether writes have to be published through Bevy's change
    /// ticks: the engine's own systems use change detection, and a write they cannot see is a
    /// write that silently does nothing.
    pub fn is_engine_component(&self, component_id: u32) -> bool {
        self.engine_components.iter().any(|component| component.id == component_id)
    }

    /// Finds a registered system by its display name.
    ///
    /// Names are not unique in general - two C# systems may share one - so this finds the first,
    /// which is what makes it useful only for the engine's own systems, registered before any
    /// caller's.
    pub fn system_by_name(&self, name: &str) -> AbyssResult<u32> {
        (0..self.systems.len() as u32)
            .find(|&id| self.systems.get(id).is_ok_and(|system| system.name() == name))
            .ok_or_else(|| AbyssError::EngineSystemNotFound(name.to_string()))
    }

    /// The borrow ledger backing development-time aliasing checks.
    pub fn borrows(&self) -> &BorrowLedger {
        &self.borrows
    }

    /// Mutably borrows the ledger.
    pub fn borrows_mut(&mut self) -> &mut BorrowLedger {
        &mut self.borrows
    }

    /// The systems declared against this world.
    pub fn systems(&self) -> &SystemRegistry {
        &self.systems
    }

    /// Registers a system, returning its id.
    pub fn register_system(&mut self, spec: &SystemSpec) -> AbyssResult<u32> {
        // The registry needs `&AbyssWorld` to validate the spec while `self.systems` is being
        // mutated, which the borrow checker will not allow through `self`. Taking the registry
        // out for the duration keeps both borrows disjoint, and putting it back is unconditional.
        let mut systems = core::mem::take(&mut self.systems);
        let result = systems.register(self, spec);
        self.systems = systems;
        result
    }

    /// Removes every system the caller registered.
    ///
    /// Hot reload replaces whole assemblies of systems at once, so the registry is rebuilt, not
    /// edited. The engine's own systems come back at the same ids, registered first both times.
    /// Transform propagation is not in this registry: it is Bevy's `PostUpdate`; see
    /// [`crate::engine::install_transforms`].
    pub fn clear_systems(&mut self) {
        self.systems.clear();
        self.bevy_systems.clear();
        self.register_engine_systems();
    }

    /// Removes every system registered after the first `count`, and keeps those.
    ///
    /// What an editor does when the game stops: what the game registered at Play goes, and what
    /// was registered before it - the engine's own, and what always runs - keeps its ids, so a
    /// schedule built over those still names them. A `count` below the engine's own systems keeps
    /// them anyway.
    pub fn clear_systems_after(&mut self, count: u32) {
        let kept = count.max(self.engine_systems);
        self.systems.truncate(kept as usize);
        self.bevy_systems.retain(|&id, _| id < kept);
    }

    fn register_engine_systems(&mut self) {
        self.register_bevy_system(engine::RESOLVE_TRANSFORMS, engine::resolve_transforms);
    }

    /// Registers a real `bevy_ecs` system, returning its id in the shared system id space.
    ///
    /// How a Bevy plugin's systems join an AbyssEngine frame; the shipped library has none yet.
    ///
    /// # Why the access is not declared here
    ///
    /// `System::initialize` returns the `FilteredAccessSet` Bevy computed from the system's
    /// parameters (bevy_ecs 0.20.1, `src/system/system.rs:141`), and that goes into the registry: a
    /// restated declaration could disagree with what the system touches, and a trusted wrong one is
    /// worse than none. It sits beside the C# systems, so the conflict analysis reconciles both
    /// kinds.
    pub fn register_bevy_system<M>(
        &mut self,
        name: impl Into<String>,
        system: impl IntoSystem<(), (), M>,
    ) -> u32 {
        let mut system = IntoSystem::into_system(system);
        let access = match system.initialize(self.bevy_world_mut()) {
            bevy_ecs::system::SystemAccess::None => bevy_ecs::query::FilteredAccessSet::default(),
            bevy_ecs::system::SystemAccess::Shared(access) => access,
            // A system that takes the whole world writes everything, which is what conflicts with
            // every other.
            bevy_ecs::system::SystemAccess::Exclusive => {
                let mut all = bevy_ecs::query::FilteredAccessSet::default();
                all.write_all();
                all
            }
        };

        let id = self.systems.register_with_access(name, access);
        self.bevy_systems.insert(id, Box::new(system));
        id
    }

    /// Runs a hosted Bevy system, applying its deferred buffers before returning.
    ///
    /// Unlike a C# system, whose command buffer is applied at the end of the frame, a Bevy system's
    /// `Commands` are flushed here. The difference is who may hold a pointer: a C# system hands
    /// spans to gameplay code that keeps iterating them, while this call owns the world and returns
    /// before anything else can resolve. The version is bumped regardless, so a chunk resolved
    /// before this call is treated as stale.
    ///
    /// # Errors
    ///
    /// A system whose parameters cannot be satisfied (a missing resource, say) reports
    /// [`AbyssError::NativeSystemFailed`] instead of panicking.
    pub fn run_bevy_system(&mut self, id: u32) -> AbyssResult<()> {
        // Taken out for the duration because running it needs `&mut World`, which cannot be held
        // at the same time as a borrow of the map that owns it. Putting it back is unconditional,
        // including on the error path, so a failing system stays registered and runnable.
        let mut system = self.bevy_systems.remove(&id).ok_or(AbyssError::NotABevySystem(id))?;

        let result = system.run((), self.bevy_world_mut());
        self.bevy_systems.insert(id, system);

        // Bevy's `Commands` can spawn, despawn, and move entities between tables, so every
        // outstanding chunk pointer has to be treated as stale whether or not this system used
        // them. Stamping unconditionally is cheaper than asking what it did.
        self.invalidate();

        result.map(|_| ()).map_err(|error| AbyssError::NativeSystemFailed(error.to_string()))
    }

    /// Whether the id names a hosted Bevy system.
    pub fn is_bevy_system(&self, id: u32) -> bool {
        self.bevy_systems.contains_key(&id)
    }

    /// Advances Bevy's own schedule by one frame, and reports whether it ran.
    ///
    /// Bevy's plugins have systems in Bevy's schedules; this runs them, called by the host. The
    /// engine's own systems are **not** here: they run through [`crate::system`] on the host's
    /// `Run`.
    ///
    /// # Plugins are finished on the way in
    ///
    /// A plugin is built when added but not *finished*, and `App::update` does neither; Bevy's
    /// runner finishes and cleans up before the first frame, so this does too, or a plugin silently
    /// does nothing.
    ///
    /// # The `false` return
    ///
    /// A plugin may still be initializing (the renderer's device is asynchronous), which Bevy
    /// reports as `PluginsState::Adding`; no frame runs against a half-built app, and the host
    /// tries next frame.
    pub fn update_bevy(&mut self) -> AbyssResult<bool> {
        let app = self.app_mut()?;

        if app.plugins_state() == PluginsState::Adding {
            return Ok(false);
        }

        if app.plugins_state() != PluginsState::Cleaned {
            app.finish();
            app.cleanup();
        }

        app.update();
        self.take_in_clip_materials();

        // A Bevy frame can spawn, despawn and move entities between tables - a plugin's systems
        // are not something this engine can reason about - so every outstanding chunk pointer is
        // stale afterwards. The same rule, and the same reason, as `run_bevy_system`.
        self.invalidate();
        Ok(true)
    }

    /// Gives ids to the copies of materials clips made in the frame before, so game code asking
    /// what an object is drawn with is given its copy; called as a frame begins, before any game
    /// code. See [`crate::animation::material`].
    pub(crate) fn take_in_clip_materials(&mut self) {
        // A world that cannot be reached has no frame to take them in for.
        let _ = self.with_registry(|world, registry| {
            crate::animation::material::take_in(world, registry);
            Ok(())
        });
    }

    /// Takes the app out so a runner can own it, leaving this world in [`Hosted::Driving`].
    ///
    /// The caller is responsible for the app from here: `App::run` moves it into the runner and
    /// never returns it, so there is nothing to give back and [`exited`](Self::exited) is what
    /// closes the state machine afterwards.
    pub fn detach_app(&mut self) -> AbyssResult<App> {
        match core::mem::replace(&mut self.hosted, Hosted::Driving) {
            Hosted::Owned(app) => Ok(app),
            other => {
                let error = match other {
                    Hosted::Exited => AbyssError::AppExited,
                    _ => AbyssError::AppIsDriving,
                };
                self.hosted = other;
                Err(error)
            }
        }
    }

    /// Records that the runner has returned and the world is gone for good.
    pub fn exited(&mut self) {
        self.hosted = Hosted::Exited;
    }

    /// The paths of the fields inside a component that Bevy works out for itself; see
    /// [`crate::computed::computed_fields`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotRegistered`] for an id this world never gave out.
    pub fn computed_fields(&self, component: u32) -> AbyssResult<&'static [&'static str]> {
        let world = self.try_bevy_world()?;
        let id = ComponentId::new(component as usize);

        if world.components().get_info(id).is_none() {
            return Err(AbyssError::ComponentNotRegistered(component));
        }

        Ok(crate::computed::computed_fields(world, id))
    }

    /// The game's languages and strings, and the language the player uses; see
    /// [`crate::localization`].
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world_mut`](Self::try_bevy_world_mut).
    pub fn localization(&mut self) -> AbyssResult<&mut crate::localization::Localization> {
        Ok(self
            .try_bevy_world_mut()?
            .resource_mut::<crate::localization::Localization>()
            .into_inner())
    }

    /// What the localization's [`version`](crate::localization::Localization::version) is, read
    /// without telling Bevy of a change: zero in a world with none.
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world`](Self::try_bevy_world).
    pub fn localization_version(&self) -> AbyssResult<u64> {
        Ok(self
            .try_bevy_world()?
            .get_resource::<crate::localization::Localization>()
            .map_or(0, crate::localization::Localization::version))
    }

    /// Where the world keeps its player's data; see [`crate::preferences`].
    pub fn player_folder(&mut self) -> AbyssResult<&mut crate::preferences::PlayerFolder> {
        Ok(self
            .try_bevy_world_mut()?
            .resource_mut::<crate::preferences::PlayerFolder>()
            .into_inner())
    }

    /// What the editor's Help > About says of the engine, as JSON; see [`crate::render::about`].
    pub fn about_json(&self) -> String {
        crate::render::about(self.bevy_world())
    }

    // ------------------------------------------------------------------------------------------
    // Painting
    // ------------------------------------------------------------------------------------------

    /// Installs the camera painted triangles are drawn by, and the white texture.
    ///
    /// Needs assets and not a renderer:
    /// with no GPU the camera is inert and the meshes are geometry nobody looks at, and the
    /// clipping and the vertex building all still happen. See [`crate::paint`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] if assets were never enabled, or the usual
    /// [`AbyssError::AppIsDriving`] / [`AbyssError::AppExited`] when the app is not the host's.
    pub fn enable_painting(&mut self) -> AbyssResult<Entity> {
        let result = self.with_paint(crate::paint::enable);
        self.invalidate();
        result
    }

    /// Puts an RGBA image where batches naming `id` will find it, its pixels drawn as squares
    /// however large where `nearest` says so; see [`crate::paint::set_texture_sampled`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidPaintFrame`] if the pixels do not describe an image of that size, and
    /// [`AbyssError::AssetsNotEnabled`] if assets were never enabled.
    pub fn set_paint_texture_sampled(
        &mut self,
        id: u32,
        width: u32,
        height: u32,
        pixels: &[u8],
        nearest: bool,
    ) -> AbyssResult<()> {
        let result = self.with_paint(|world, paint| {
            crate::paint::set_texture_sampled(world, paint, id, width, height, pixels, nearest)
        });
        self.invalidate();
        result
    }

    /// Has paint texture `id` show the image `image`, as it is at each frame; see
    /// [`crate::paint::show_image`].
    ///
    /// # Errors
    ///
    /// As [`crate::paint::show_image`], and what [`crate::asset::AssetRegistry::image`] says of an id
    /// naming no image.
    pub fn show_paint_image(&mut self, id: u32, image: u64) -> AbyssResult<()> {
        let handle = self.asset_registry.image(image)?;
        let result =
            self.with_paint(|world, paint| crate::paint::show_image(world, paint, id, handle));
        self.invalidate();
        result
    }

    /// Draws one frame of triangles, returning how many reached a mesh.
    ///
    /// # Errors
    ///
    /// [`AbyssError::PaintNotEnabled`] before [`enable_painting`](Self::enable_painting), or
    /// [`AbyssError::InvalidPaintFrame`] if the frame does not describe itself consistently.
    pub fn paint(
        &mut self,
        vertices: &[crate::paint::PaintVertex],
        indices: &[u32],
        batches: &[crate::paint::PaintBatch],
    ) -> AbyssResult<u32> {
        // The same two-disjoint-borrows problem the asset registry has, and the same answer: take
        // it out for the duration and put it back unconditionally, so a rejected frame loses
        // neither the entity pool nor the textures that were already uploaded.
        let result = self.with_paint(|world, paint| {
            crate::paint::submit(world, paint, vertices, indices, batches)
        });

        // A frame can add a pooled entity, which is a structural change like any other.
        self.invalidate();
        result
    }

    /// How many triangles the last painted frame drew.
    ///
    /// What reached a mesh, which is not what was submitted: clipping removes triangles and can
    /// add them. The painted interface's answer to the question
    /// [`visible_count`](Self::visible_count) answers for the scene.
    pub fn painted_triangles(&self) -> u32 {
        self.paint.triangles()
    }

    /// How many draw calls the last painted frame needed.
    pub fn paint_draw_calls(&self) -> u32 {
        self.paint.draw_calls()
    }

    /// Whether a painted texture id has been set.
    pub fn has_paint_texture(&self, id: u32) -> bool {
        self.paint.has_texture(id)
    }

    /// Whether a window has been opened, and so whether something has claimed the runner.
    ///
    /// Asked by [`crate::app::run`], which installs a headless loop only when nothing else will
    /// provide one. Bevy has no way to ask an `App` whether its runner has been set, so the engine
    /// has to remember that it did this.
    pub fn is_windowed(&self) -> bool {
        self.windowed
    }

    /// Parks `world` as the lent world, returning the state to restore afterwards.
    ///
    /// Private to the crate and used only by [`crate::app::with_lent_world`], which is where the
    /// obligation that makes it sound is discharged. Anything else calling this would be claiming
    /// a `&mut World` is dormant without being the code that made it so.
    pub(crate) fn begin_lend(&mut self, world: &mut World) -> Hosted {
        core::mem::replace(&mut self.hosted, Hosted::Lent(NonNull::from(world)))
    }

    /// Undoes [`begin_lend`](Self::begin_lend).
    pub(crate) fn end_lend(&mut self, previous: Hosted) {
        self.hosted = previous;
    }

    /// Borrows the Bevy app.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AppIsDriving`] or [`AbyssError::AppExited`] once the loop has been handed
    /// over: the app then belongs to Bevy's runner and there is nothing here to lend.
    pub fn app(&self) -> AbyssResult<&App> {
        match &self.hosted {
            Hosted::Owned(app) => Ok(app),
            Hosted::Driving | Hosted::Lent(_) => Err(AbyssError::AppIsDriving),
            Hosted::Exited => Err(AbyssError::AppExited),
        }
    }

    /// Borrows the Bevy app mutably, which is how a Bevy plugin is installed.
    ///
    /// A narrower `add_plugin` would have to be generic over Bevy's `Plugins` trait and gain
    /// nothing: a plugin is installed with `app_mut().add_plugins(..)` either way, and anything
    /// else a caller might want (a system in `Update`, a resource, a schedule) is the same `App`
    /// method as in any Bevy program. Callers that change the world's shape through it must call
    /// [`invalidate`](Self::invalidate) afterward; [`update_bevy`](Self::update_bevy) already does.
    ///
    /// # Errors
    ///
    /// As [`app`](Self::app). A plugin cannot be installed into an app Bevy is already running,
    /// which is Bevy's rule.
    pub fn app_mut(&mut self) -> AbyssResult<&mut App> {
        match &mut self.hosted {
            Hosted::Owned(app) => Ok(app),
            Hosted::Driving | Hosted::Lent(_) => Err(AbyssError::AppIsDriving),
            Hosted::Exited => Err(AbyssError::AppExited),
        }
    }

    /// Borrows the underlying Bevy world, if it is reachable.
    ///
    /// Reachable means one of two things: this type owns the app, or Bevy has lent the world for
    /// the duration of a frame callback. Between frames of a Bevy-driven loop it is neither, and
    /// the error says which.
    pub fn try_bevy_world(&self) -> AbyssResult<&World> {
        match &self.hosted {
            Hosted::Owned(app) => Ok(app.world()),
            // SAFETY: see `Hosted::Lent`. The pointer came from a `&mut World` that is dormant for
            // exactly as long as this variant is set, and is cleared before that reference is used
            // again.
            Hosted::Lent(world) => Ok(unsafe { world.as_ref() }),
            Hosted::Driving => Err(AbyssError::AppIsDriving),
            Hosted::Exited => Err(AbyssError::AppExited),
        }
    }

    /// Mutably borrows the underlying Bevy world, if it is reachable.
    ///
    /// Callers that change the world's shape must call [`invalidate`](Self::invalidate)
    /// afterwards, or outstanding chunk pointers will not be detected as stale.
    pub fn try_bevy_world_mut(&mut self) -> AbyssResult<&mut World> {
        hosted_world_mut(&mut self.hosted)
    }

    /// Runs `work` with the Bevy world and the asset registry, each borrowed on its own; an
    /// unreachable world as [`try_bevy_world_mut`](Self::try_bevy_world_mut) says.
    pub(crate) fn with_registry<T>(
        &mut self,
        work: impl FnOnce(&mut World, &mut crate::asset::AssetRegistry) -> AbyssResult<T>,
    ) -> AbyssResult<T> {
        work(hosted_world_mut(&mut self.hosted)?, &mut self.asset_registry)
    }

    /// Runs `change`, which may give `entity` a component or take one away, as
    /// [`with_registry`](Self::with_registry) does; and marks chunk pointers stale where it did, as
    /// every structural change does. A value written in place moves no row, so a system that sets
    /// a camera's fog in its chunk loop every frame keeps its chunks.
    fn reshaping<T>(
        &mut self,
        entity: Entity,
        change: impl FnOnce(&mut World, &mut crate::asset::AssetRegistry) -> AbyssResult<T>,
    ) -> AbyssResult<T> {
        let world = hosted_world_mut(&mut self.hosted)?;
        let at = |world: &World| world.get_entity(entity).ok().map(|found| found.location());
        let before = at(world);
        let done = change(world, &mut self.asset_registry);
        let moved = at(world) != before;
        if moved {
            self.invalidate();
        }
        done
    }

    /// Runs `work` with the Bevy world and the paint runtime, each borrowed on its own; an
    /// unreachable world as [`try_bevy_world_mut`](Self::try_bevy_world_mut) says.
    fn with_paint<T>(
        &mut self,
        work: impl FnOnce(&mut World, &mut crate::paint::PaintRuntime) -> AbyssResult<T>,
    ) -> AbyssResult<T> {
        work(hosted_world_mut(&mut self.hosted)?, &mut self.paint)
    }

    /// Borrows the underlying Bevy world.
    ///
    /// # Panics
    ///
    /// If the world is unreachable; see [`try_bevy_world`](Self::try_bevy_world). The FFI checks at
    /// the boundary instead; every engine call site runs while the host owns the app or inside a
    /// frame callback, where it cannot happen.
    pub fn bevy_world(&self) -> &World {
        self.try_bevy_world()
            .expect("the world is unreachable; the FFI checks this at the boundary")
    }

    /// Mutably borrows the underlying Bevy world.
    ///
    /// # Panics
    ///
    /// As [`bevy_world`](Self::bevy_world).
    pub fn bevy_world_mut(&mut self) -> &mut World {
        self.try_bevy_world_mut()
            .expect("the world is unreachable; the FFI checks this at the boundary")
    }

    /// Whether the world can be reached right now.
    pub fn is_reachable(&self) -> bool {
        matches!(self.hosted, Hosted::Owned(_) | Hosted::Lent(_))
    }

    /// Why the world cannot be reached, or `Ok(())` if it can.
    ///
    /// The boundary check: one call at the top of every FFI entry point, so a caller that kept a
    /// handle across `run` gets a named error instead of a panic.
    pub fn reachable(&self) -> AbyssResult<()> {
        match &self.hosted {
            Hosted::Owned(_) | Hosted::Lent(_) => Ok(()),
            Hosted::Driving => Err(AbyssError::AppIsDriving),
            Hosted::Exited => Err(AbyssError::AppExited),
        }
    }

    /// The current structural version.
    pub fn version(&self) -> u64 {
        self.version
    }

    /// Bumps the structural version, marking every outstanding chunk pointer stale.
    pub fn invalidate(&mut self) {
        self.version = self.version.wrapping_add(1);
    }

    /// Counts `count` more entities as the engine's own, not somebody's: what a loop's clock, given
    /// to a world with none as its loop starts, holds its resources on; see [`crate::app::run`].
    pub(crate) fn count_as_internal(&mut self, count: u32) {
        self.internal_entities += count;
    }

    /// Number of live entities, excluding Bevy's own internal bookkeeping entities.
    ///
    /// Note this is built on `count_spawned`, not `Entities::len`: the latter reports allocated
    /// entity *indices*, which Bevy hands out in blocks, so it overshoots (spawning 100 entities
    /// leaves `len` at 128). `count_spawned` scans the entity metadata, so this is O(allocated
    /// indices) and belongs in diagnostics and tests, not in a per-frame path.
    ///
    /// A resource declared from C# is held on an entity of its own from its first insertion, and
    /// the entity stays when the value is removed, for the next insertion to reuse
    /// (bevy_ecs 0.20.1, `src/world/mod.rs:3819-3829` and `:3080-3103`). So those entities are not
    /// counted, whether or not they hold a value.
    pub fn entity_count(&self) -> u32 {
        let world = self.bevy_world();
        let resources = self
            .resources
            .iter()
            .filter(|&&id| world.resource_entities().get(ComponentId::new(id as usize)).is_some())
            .count();

        world
            .entities()
            .count_spawned()
            .saturating_sub(self.internal_entities)
            .saturating_sub(resources as u32)
    }

    /// Advances Bevy's change tick, delimiting one frame, and drops every asset let go of that
    /// nothing holds any more.
    ///
    /// Here because this is the edge of a frame: every command buffer has been applied, so an
    /// asset a script let go of in the same breath as it put it on an entity is held by the entity
    /// by now. See [`crate::asset::held`].
    pub fn tick(&mut self) {
        self.bevy_world_mut().increment_change_tick();

        // What no component holds of the texts made before the last sweep; see `crate::text`.
        crate::text::sweep(self.bevy_world(), &self.texts);

        if let Ok(world) = hosted_world_mut(&mut self.hosted) {
            self.asset_registry.settle_imports(world);
        }

        self.asset_registry.retire();
    }
}

/// An owned allocation matching a component's layout: zeros, or the bytes it was made
/// [`holding`](Self::holding).
///
/// Exists so that `insert_by_ids` has something to move from. Handles the zero-sized case, where
/// the global allocator must not be called at all and a dangling but aligned pointer is the
/// correct representation.
pub(crate) struct OwnedValue {
    ptr: NonNull<u8>,
    layout: Layout,
}

impl OwnedValue {
    pub(crate) fn new(layout: Layout) -> Self {
        let ptr = if layout.size() == 0 {
            // `alloc` with a zero-size layout is undefined behavior; a dangling pointer with
            // the right alignment is the canonical stand-in for a zero-sized value.
            NonNull::<u8>::dangling()
        } else {
            // SAFETY: `layout.size()` is non-zero, which is `alloc_zeroed`'s only requirement.
            let raw = unsafe { alloc::alloc_zeroed(layout) };
            NonNull::new(raw).unwrap_or_else(|| alloc::handle_alloc_error(layout))
        };

        Self { ptr, layout }
    }

    /// A value of `layout` holding `bytes`, as many of them as it has room for: for giving a plain
    /// component back the value it had.
    pub(crate) fn holding(layout: Layout, bytes: &[u8]) -> Self {
        let value = Self::new(layout);
        let length = bytes.len().min(layout.size());

        // SAFETY: `value.ptr` is valid for `layout.size()` bytes, or dangling and aligned when that
        // is zero - which a copy of zero bytes allows - and `bytes` cannot overlap a fresh
        // allocation.
        unsafe { core::ptr::copy_nonoverlapping(bytes.as_ptr(), value.ptr.as_ptr(), length) };
        value
    }

    pub(crate) fn owning_ptr(&self) -> OwningPtr<'_> {
        // SAFETY: `self.ptr` is non-null, aligned for `self.layout`, and points to
        // `self.layout.size()` initialized bytes for as long as `self` is alive, which the returned
        // pointer's lifetime is tied to.
        unsafe { OwningPtr::new(self.ptr) }
    }
}

impl Drop for OwnedValue {
    fn drop(&mut self) {
        if self.layout.size() != 0 {
            // SAFETY: `self.ptr` came from `alloc_zeroed` with `self.layout` and has not been
            // freed, because only `Drop` frees it and it runs once.
            unsafe { alloc::dealloc(self.ptr.as_ptr(), self.layout) };
        }
    }
}

/// The entity `bits` packs, or `None` for zero, which is no entity: a generation of zero never
/// occurs.
fn optional_entity(bits: u64) -> AbyssResult<Option<Entity>> {
    if bits == 0 {
        return Ok(None);
    }

    entity_of(bits).map(Some)
}

/// The archetype `entity`'s components are kept by, which a component given or taken changes;
/// `None` for an entity that is gone.
#[cfg(feature = "ui")]
fn archetype_of(world: &World, entity: Entity) -> Option<bevy_ecs::archetype::ArchetypeId> {
    world.get_entity(entity).ok().map(|found| found.archetype().id())
}

mod lists;
mod texts;

mod animation;
mod assets;
mod audio;
mod colliders;
mod components;
mod editor;
mod effects;
mod input;
mod inspection;
mod scenes;
mod splines;
mod structural;
mod terrains;
#[cfg(feature = "video")]
mod video;
#[cfg(feature = "video")]
pub use video::{VideoStatus, VideoTrackStatus};
#[cfg(test)]
mod tests;
#[cfg(feature = "ui")]
mod ui;
#[cfg(not(feature = "ui"))]
mod ui_left_out;
mod view;
mod windows;
