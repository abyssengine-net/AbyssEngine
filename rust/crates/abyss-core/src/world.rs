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
    /// is cleared before that system returns. It is used only while that reference is dormant —
    /// the system does nothing between parking the pointer and clearing it except call the host —
    /// so the two never alias in use.
    Lent(NonNull<World>),
    /// The runner returned and took the app with it. Terminal.
    Exited,
}

/// A Bevy app, plus a structural version counter.
///
/// # Why an `App` and not a bare `World`
///
/// Everything Bevy supplies above the ECS (windowing, rendering, assets, audio) is a `Plugin`, and a
/// plugin is installed only into an [`App`]. The world is one call away.
///
/// It does not change who drives: Bevy's schedule advances only when
/// [`update_bevy`](Self::update_bevy) is called, or once the loop is handed over with a window.
///
/// # The version counter
///
/// Column pointers handed to a scripting language are valid only until the world changes shape:
/// spawning, despawning or adding a component can move entities between tables and reallocate
/// columns. Every structural operation bumps `version`; a resolved query records the version it saw
/// and refuses its chunks once it is stale, so a read of freed memory becomes a named error.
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
    /// `World::new()` is not empty: on Bevy 0.19.1 it spawns one entity carrying internal
    /// components. Subtracting this baseline keeps [`entity_count`](AbyssWorld::entity_count)
    /// reporting what a game developer means by "how many entities are there".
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
    /// its constructor and handed over as bytes. See [`set_component_start`](Self::set_component_start).
    component_starts: HashMap<u32, Box<[u8]>>,

    /// Declared components by the name they were registered under.
    ///
    /// Bevy holds the name too, inside a `ComponentDescriptor`, and has no public way to search
    /// by it — `Components::get_id` wants a `TypeId`, which a component declared at runtime does
    /// not have. So the one direction nothing upstream answers is kept here, and it is the
    /// direction a scene file needs: a file names `Spin`, and something has to turn that into
    /// the id this world gave it.
    dynamic_names: HashMap<String, u32>,

    /// Where each component a move went onto is listed among an entity's: the place of the one it
    /// was moved from. See [`components_of`](AbyssWorld::components_of).
    places: HashMap<u32, u32>,

    /// Components taken off entities by [`AbyssWorld::take_components`], kept under the number
    /// the caller chose so they can be put back.
    kept: HashMap<u64, Vec<Kept>>,
    /// Entities taken out of the world by [`AbyssWorld::take_entities`], with everything under
    /// them, kept under the number the caller chose so they can be put back.
    pub(crate) taken: HashMap<u64, crate::snapshot::Taken>,
    /// Every text the world holds. Here rather than only in the [`crate::text::Texts`] resource,
    /// which shares it, so a text is made and read under the store's own lock, from any thread,
    /// without the Bevy world; see [`crate::text`].
    texts: crate::text::SharedStore,
}

/// One component taken off an entity, as it was.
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

/// A new value of `T` as its own `Default` makes it, at the offsets `fields` names, and zero between
/// them. Only the fields are copied: what lies between them in a value of `T` is padding, which
/// nothing initialized.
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
    /// own default where it has one — the transform is the identity — and zero where it has not.
    /// See [`AbyssWorld::start_value`].
    pub start: fn(&[crate::layout::FieldDescriptor], &mut [u8]),
}

/// What a world has from the moment it is made: a window, assets, a renderer.
///
/// # Why a world is set up when it is made
///
/// Because a game's plugins are installed last, and they find what is there. A Bevy app adds
/// Bevy's plugins first and the game's after them — `App::new().add_plugins(DefaultPlugins)`, then
/// the game — and a plugin's `build` runs the moment it is added (bevy_app 0.19.1,
/// `src/app.rs:558`), so what it asks of the app is answered by what came before it. Three things
/// a plugin commonly does depend on that answer:
///
/// - **It asks before adding one of Bevy's.** A plugin from Bevy's ecosystem that needs the clock
///   adds `TimePlugin` if `is_plugin_added` says it is not there. Asked before the renderer, which
///   is what brings the clock, it hears no and adds it; the engine's own addition then meets
///   Bevy's refusal of a plugin added twice (`src/app.rs:541-545`, `src/plugin.rs:146-153`).
/// - **It sets up its drawing if there is a renderer.** `MaterialPlugin` does its rendering half
///   only `if let Some(render_app) = app.get_sub_app_mut(RenderApp)` (bevy_pbr 0.19.1,
///   `src/material.rs:389`), so a game's own material, built before the renderer, is never drawn
///   and nothing says so.
/// - **What it adds to Bevy's schedules is the game's**, and runs only while the game plays (see
///   [`crate::game`]). Bevy's clock added from a game's plugin would stand still while the game is
///   edited, and Bevy would stop clearing its messages, which that plugin makes wait for its
///   fixed update (bevy_time 0.19.1, `src/lib.rs:94-98`).
///
/// So the parts are named here and put in before the game's plugins, and the game's plugins come
/// last, as after `DefaultPlugins`. Nothing adds any of them to a world afterwards.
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
    /// game's plugins — a parameter so a test can install plugins of its own in their place.
    pub(crate) fn built(setup: &WorldSetup, game: impl FnOnce(&mut App)) -> Self {
        // Before the app, so that whatever Bevy says while building it is kept; see `crate::log`.
        // Once per process: every world after the first finds it already there.
        crate::log::install();

        // `App::new()` is the minimal one: the `Main` schedule and the `AppExit` message, and no
        // window, renderer or runner. Bevy's own plugins are added on top of this when something
        // asks for them, so a headless world — every test, every benchmark, a dedicated server —
        // pays for none of them.
        let mut app = App::new();

        // Transform propagation. Installed for every world rather than on demand, because a
        // transform that is not propagated is not a transform — it is a local offset nothing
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
        crate::input::actions::install(&mut app);
        // Where a player's own data is kept, none until a game or an editor says.
        crate::preferences::install(&mut app);
        // How many frames a second are drawn, and no more than a game caps them at.
        crate::display::install(&mut app);
        // The project's layers, and every camera's mask of them: before a camera is made, as a
        // requirement is taken only then.
        crate::layer::install(&mut app);
        // What draws each camera's Skybox: Bevy's skybox, given while its cubemap is in hand.
        crate::skybox::install(&mut app);
        // What a project's Time settings say of the game's clock, Bevy's own until it says: there from
        // the start, as a resource is an entity, so the world's entities are counted without it.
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

            // Counted again, since a resource is an entity: what the setup and the game made — the
            // asset server, the window, the renderer's camera, the game's `GamePlay` and whatever
            // resources its plugins insert — is where a world starts, as what `App` made is,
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
    /// Names are not unique in general — two C# systems may share one — so this finds the first,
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
    /// Hot reload replaces whole assemblies of systems at once, so the registry is rebuilt, not edited.
    /// The engine's own systems come back at the same ids, registered first both times. Transform
    /// propagation is not in this registry: it is Bevy's `PostUpdate`; see
    /// [`crate::engine::install_transforms`].
    pub fn clear_systems(&mut self) {
        self.systems.clear();
        self.bevy_systems.clear();
        self.register_engine_systems();
    }

    /// Removes every system registered after the first `count`, and keeps those.
    ///
    /// What an editor does when the game stops: what the game registered at Play goes, and what
    /// was registered before it — the engine's own, and what always runs — keeps its ids, so a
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
    /// `System::initialize` returns the `FilteredAccessSet` Bevy computed from the system's parameters
    /// (bevy_ecs 0.19.1, `src/system/system.rs:162`), and that goes into the registry: a restated
    /// declaration could disagree with what the system touches, and a trusted wrong one is worse than
    /// none. It sits beside the C# systems, so the conflict analysis reconciles both kinds.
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
    /// # Deferred work is applied immediately
    ///
    /// Unlike a C# system, whose command buffer is applied at the end of the frame, a Bevy
    /// system's `Commands` are flushed here. The two differ because of who can be holding a
    /// pointer: a C# system hands spans to gameplay code that keeps iterating them, whereas this
    /// call owns the world for its duration and returns before anything else can resolve. The
    /// version stamp is bumped regardless, so any chunk resolved before this call is correctly
    /// treated as stale.
    ///
    /// # Errors
    ///
    /// A system whose parameters cannot be satisfied — a missing resource, say — reports
    /// [`AbyssError::NativeSystemFailed`] rather than panicking.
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
    /// Bevy's plugins have systems in Bevy's schedules; this runs them, called by the host. The engine's
    /// own systems are **not** here: they run through [`crate::system`] on the host's `Run`.
    ///
    /// # Plugins are finished on the way in
    ///
    /// A plugin is built when added but not *finished*, and `App::update` does neither; Bevy's runner
    /// finishes and cleans up before the first frame, so this does too, or a plugin silently does nothing.
    ///
    /// # The `false` return
    ///
    /// A plugin may still be initializing (the renderer's device is asynchronous), which Bevy reports as
    /// `PluginsState::Adding`; no frame runs against a half-built app, and the host tries next frame.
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

        // A Bevy frame can spawn, despawn and move entities between tables — a plugin's systems
        // are not something this engine can reason about — so every outstanding chunk pointer is
        // stale afterwards. The same rule, and the same reason, as `run_bevy_system`.
        self.invalidate();
        Ok(true)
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

    /// The operating system's handle for this world's window, and which kind it is.
    ///
    /// `None` until the window actually exists, which is after the loop has run a frame: see
    /// [`crate::window::window_handle`] for why an editor asks from inside its frame callback.
    pub fn window_handle(&self) -> Option<(u32, u64)> {
        crate::window::window_handle(self.try_bevy_world().ok()?)
    }

    /// How big the window is in logical pixels, and how many physical pixels one of those is.
    ///
    /// `None` until the window exists. See [`crate::window::window_size`] for why both halves are
    /// reported rather than either one.
    pub fn window_size(&self) -> Option<(f32, f32, f32)> {
        crate::window::window_size(self.try_bevy_world().ok()?)
    }

    /// Puts an icon on this world's window, and says whether there was a window to put it on.
    ///
    /// `false` means the window does not exist yet, which is every call before the first frame.
    /// See [`crate::window::set_icon`] for why an executable's icon is not its window's.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidWindowIcon`] if the file cannot be read or decoded.
    pub fn set_window_icon(&self, path: &str) -> AbyssResult<bool> {
        crate::window::set_icon(self.try_bevy_world()?, path)
    }

    // ------------------------------------------------------------------------------------------
    // Windows besides the primary
    // ------------------------------------------------------------------------------------------

    /// Opens a window beside the primary one, hidden, and returns its id.
    ///
    /// Position and size are the desktop's physical pixels; see
    /// [`crate::window::spawn_secondary`] for why. When painting is enabled the window also gets a
    /// camera and a pool of its own, cleared to `background` — packed as a painted vertex's color
    /// is — so a frame can be painted into it straight away with
    /// [`paint_window`](Self::paint_window).
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidWindowRequest`] for a window with no pixels in it.
    pub fn spawn_window(
        &mut self,
        position: (i32, i32),
        size: (u32, u32),
        flags: u32,
        background: u32,
        title: &str,
    ) -> AbyssResult<u64> {
        let mut paint = core::mem::take(&mut self.paint);

        let result = self.try_bevy_world_mut().and_then(|world| {
            let window = crate::window::spawn_secondary(world, position, size, flags, title)?;

            if paint.enabled()
                && let Err(error) = crate::paint::attach(world, &mut paint, window, background)
            {
                world.despawn(window);
                return Err(error);
            }

            Ok(window.to_bits())
        });

        self.paint = paint;
        self.invalidate();
        result
    }

    /// Closes a window opened with [`spawn_window`](Self::spawn_window), and everything drawing
    /// into it.
    ///
    /// **The engine's camera goes back to the primary first** if it was in this window, because a
    /// camera aimed at a window that has gone draws nowhere — and the frame after a Scene panel was
    /// docked back into the main window would show a hole where the scene had been.
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that is not a secondary window.
    pub fn despawn_window(&mut self, id: u64) -> AbyssResult<()> {
        let camera = self.render_entities.map(|entities| entities.camera);
        let mut paint = core::mem::take(&mut self.paint);

        let result = self.try_bevy_world_mut().and_then(|world| {
            let window = crate::window::secondary(world, id)?;

            if let Some(camera) = camera
                && crate::render::target(world, camera) == Some(window)
            {
                crate::render::set_target(world, camera, None)?;
            }

            crate::paint::detach(world, &mut paint, window);
            if paint.scene_window() == Some(window) {
                crate::paint::host_scene(world, &mut paint, None);
            }

            crate::window::despawn_secondary(world, id)
        });

        self.paint = paint;
        self.invalidate();
        result
    }

    /// Moves a secondary window's top left corner, in the desktop's physical pixels.
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that is not a secondary window.
    pub fn place_window(&mut self, id: u64, x: i32, y: i32) -> AbyssResult<()> {
        crate::window::place(self.try_bevy_world_mut()?, id, x, y)
    }

    /// Sizes a secondary window's client area, in physical pixels.
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that is not a secondary window, and
    /// [`AbyssError::InvalidWindowRequest`] for a size with no pixels in it.
    pub fn resize_window(&mut self, id: u64, width: u32, height: u32) -> AbyssResult<()> {
        crate::window::resize(self.try_bevy_world_mut()?, id, width, height)
    }

    /// Shows a secondary window, which opens hidden.
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that is not a secondary window.
    pub fn show_window(&mut self, id: u64) -> AbyssResult<()> {
        crate::window::show(self.try_bevy_world_mut()?, id)
    }

    /// Gives a secondary window the keyboard.
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that is not a secondary window.
    pub fn focus_window(&mut self, id: u64) -> AbyssResult<()> {
        crate::window::focus(self.try_bevy_world_mut()?, id)
    }

    /// Changes what a window is called: zero for the primary, or a secondary window's id.
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that is not a secondary window, or zero when there
    /// is no primary window.
    pub fn retitle_window(&mut self, id: u64, title: &str) -> AbyssResult<()> {
        crate::window::retitle(self.try_bevy_world_mut()?, id, title)
    }

    /// Says whether the platform's request to close the primary window is the caller's to answer.
    ///
    /// Held, the request is reported once through [`window_state`](Self::window_state), as a
    /// secondary window's is, and the window stays; see [`crate::window::HoldClose`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AppIsDriving`] / [`AbyssError::AppExited`] when the app is not the host's.
    pub fn hold_window_close(&mut self, held: bool) -> AbyssResult<()> {
        crate::window::hold_close(self.try_bevy_world_mut()?, held);
        Ok(())
    }

    /// What a window is doing: zero for the primary, or a secondary window's id.
    ///
    /// See [`crate::window::state`], including why a request to close is reported only once.
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that is not a secondary window, or zero when there
    /// is no primary window.
    pub fn window_state(&mut self, id: u64) -> AbyssResult<crate::window::WindowState> {
        crate::window::state(self.try_bevy_world_mut()?, id)
    }

    /// Sets the pointer's shape over a window: zero for the primary, or a secondary window's id.
    ///
    /// See [`crate::window::set_cursor`] for why it is the window's rather than the application's.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidWindowRequest`] for a number that is not a shape, and
    /// [`AbyssError::WindowNotFound`] for an id that names no window.
    pub fn set_window_cursor(&mut self, id: u64, shape: u32) -> AbyssResult<()> {
        crate::window::set_cursor(self.try_bevy_world_mut()?, id, shape)
    }

    /// The pointer's shape over a window; see [`set_window_cursor`](Self::set_window_cursor).
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that names no window.
    pub fn window_cursor(&self, id: u64) -> AbyssResult<u32> {
        crate::window::cursor(self.try_bevy_world()?, id)
    }

    /// Hides the pointer over a window and holds it there, or lets go of it where it was taken.
    ///
    /// See [`crate::window::capture_cursor`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that names no window.
    pub fn capture_window_cursor(&mut self, id: u64, captured: bool) -> AbyssResult<()> {
        crate::window::capture_cursor(self.try_bevy_world_mut()?, id, captured)
    }

    /// Shows or hides the pointer over a window, held or not; see
    /// [`crate::window::show_cursor`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that names no window.
    pub fn show_window_cursor(&mut self, id: u64, shown: bool) -> AbyssResult<()> {
        crate::window::show_cursor(self.try_bevy_world_mut()?, id, shown)
    }

    /// Whether the pointer over a window is held; see
    /// [`capture_window_cursor`](Self::capture_window_cursor).
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that names no window.
    pub fn window_cursor_captured(&self, id: u64) -> AbyssResult<bool> {
        crate::window::cursor_captured(self.try_bevy_world()?, id)
    }

    /// The operating system's handle for a secondary window, once it exists.
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for an id that is not a secondary window.
    pub fn secondary_window_handle(&self, id: u64) -> AbyssResult<Option<(u32, u64)>> {
        crate::window::secondary_handle(self.try_bevy_world()?, id)
    }

    /// Every monitor the platform reported, the primary first. Empty on a headless world.
    pub fn monitors(&mut self) -> Vec<crate::window::MonitorRow> {
        self.try_bevy_world_mut().map(crate::window::monitors).unwrap_or_default()
    }

    /// Draws one frame of triangles into a secondary window, laid out across `size`.
    ///
    /// See [`crate::paint::submit_to`] for why the size is the caller's to say.
    ///
    /// # Errors
    ///
    /// As [`paint`](Self::paint), and [`AbyssError::WindowNotFound`] for an id that is not a
    /// secondary window with a surface.
    pub fn paint_window(
        &mut self,
        id: u64,
        vertices: &[crate::paint::PaintVertex],
        indices: &[u32],
        batches: &[crate::paint::PaintBatch],
        size: (f32, f32),
    ) -> AbyssResult<u32> {
        let mut paint = core::mem::take(&mut self.paint);

        let result = self.try_bevy_world_mut().and_then(|world| {
            let window = crate::window::secondary(world, id)?;
            crate::paint::submit_to(world, &mut paint, window, vertices, indices, batches, size)
        });

        self.paint = paint;
        self.invalidate();
        result
    }

    /// Moves the engine's camera into a window: zero for the primary, or a secondary window's id.
    ///
    /// The rectangle within it is still [`set_camera_viewport`](Self::set_camera_viewport)'s, in
    /// that window's physical pixels. See [`crate::render::set_target`] for the one thing Bevy
    /// does not notice about a camera changing windows, and [`crate::paint::host_scene`] for why
    /// the interface cameras have to be told.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NoRenderer`] if rendering was never enabled, and
    /// [`AbyssError::WindowNotFound`] for an id that is not a secondary window.
    pub fn set_camera_window(&mut self, id: u64) -> AbyssResult<()> {
        let camera = self.render_entities.ok_or(AbyssError::NoRenderer)?.camera;
        let mut paint = core::mem::take(&mut self.paint);

        let result = self.try_bevy_world_mut().and_then(|world| {
            let window = if id == 0 { None } else { Some(crate::window::secondary(world, id)?) };

            crate::render::set_target(world, camera, window)?;

            if paint.scene_window() != window {
                crate::paint::host_scene(world, &mut paint, window);
            }

            Ok(())
        });

        self.paint = paint;
        result
    }

    /// Switches the engine's camera on or off.
    ///
    /// Off, the scene costs nothing to draw, and every window's interface clears what is under it,
    /// the window the camera was drawing into included — see [`crate::paint::show_scene`]. Which
    /// window it is pointed at and the rectangle it is confined to are kept, so switching it back
    /// on puts the game back where it was. An editor switches it off while nothing shows the
    /// game: its Scene panel closed, or behind another tab.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NoRenderer`] if rendering was never enabled.
    pub fn set_camera_active(&mut self, active: bool) -> AbyssResult<()> {
        let camera = self.render_entities.ok_or(AbyssError::NoRenderer)?.camera;
        let mut paint = core::mem::take(&mut self.paint);

        let result = self.try_bevy_world_mut().and_then(|world| {
            crate::render::set_active(world, camera, active)?;

            // What the camera standing aside for a game's own starts from, at the end of the frame;
            // see `crate::render::EngineCamera`.
            if let Some(mut engine) = world.get_resource_mut::<crate::render::EngineCamera>() {
                engine.shown = active;
            }

            if paint.scene_shown() != active {
                crate::paint::show_scene(world, &mut paint, active);
            }

            Ok(())
        });

        self.paint = paint;
        result
    }

    /// The camera and light the renderer spawned, so a game can move them.
    ///
    /// They are ordinary entities with ordinary transforms; see
    /// [`crate::render::RenderEntities`] for why that is the whole of the feature.
    pub fn render_entities(&self) -> Option<crate::render::RenderEntities> {
        self.render_entities
    }

    /// Draws the game's cameras into paint texture `texture`, `width` by `height` physical pixels
    /// at `scale`, rather than into a window: an editor's Game view. See
    /// [`crate::render::GameView`] and [`crate::paint::set_view_texture`].
    ///
    /// Said again at every frame costs nothing until the size or the scale changes.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NoRenderer`] if rendering was never enabled, and
    /// [`AbyssError::InvalidPaintFrame`] for a texture with no pixels, the reserved id, or a scale
    /// that is not a positive number.
    pub fn show_game_in(
        &mut self,
        texture: u32,
        width: u32,
        height: u32,
        scale: f32,
    ) -> AbyssResult<()> {
        if self.render_entities.is_none() {
            return Err(AbyssError::NoRenderer);
        }

        let mut paint = core::mem::take(&mut self.paint);

        let result = self.try_bevy_world_mut().and_then(|world| {
            let image = crate::paint::set_view_texture(world, &mut paint, texture, width, height)?;
            crate::render::show_game_in(world, image, scale)
        });

        self.paint = paint;
        self.invalidate();
        result
    }

    /// Asks for a screenshot of the game as the Game view draws it and gives the number
    /// [`World::finished_screenshot`] will say it by; see [`crate::capture::take`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::NoRenderer`] in a world that draws nothing, and as [`crate::capture::take`].
    #[cfg(feature = "editor")]
    pub fn take_screenshot(
        &mut self,
        width: u32,
        height: u32,
        supersample: u32,
        keeping: crate::capture::Keeping,
    ) -> AbyssResult<u32> {
        if self.render_entities.is_none() {
            return Err(AbyssError::NoRenderer);
        }

        crate::capture::take(self.try_bevy_world_mut()?, width, height, supersample, keeping)
    }

    /// The oldest screenshot taken since this was last asked, or `None` where none has been; see
    /// [`crate::capture::take_finished`].
    ///
    /// # Errors
    ///
    /// As [`World::try_bevy_world`].
    #[cfg(feature = "editor")]
    pub fn finished_screenshot(&self) -> AbyssResult<Option<crate::capture::Finished>> {
        Ok(crate::capture::take_finished(self.try_bevy_world()?))
    }

    /// Starts recording a video of the game as the Game view draws it and gives the number
    /// [`World::finished_recording`] will say it by; see [`crate::record::start`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::NoRenderer`] in a world that draws nothing, and as [`crate::record::start`].
    #[cfg(feature = "editor")]
    pub fn start_recording(&mut self, request: crate::record::Request) -> AbyssResult<u32> {
        if self.render_entities.is_none() {
            return Err(AbyssError::NoRenderer);
        }

        crate::record::start(self.try_bevy_world_mut()?, request)
    }

    /// Stops the video being recorded, which is finished once its last pictures are in; see
    /// [`crate::record::stop`].
    ///
    /// # Errors
    ///
    /// As [`World::try_bevy_world_mut`].
    #[cfg(feature = "editor")]
    pub fn stop_recording(&mut self) -> AbyssResult<()> {
        crate::record::stop(self.try_bevy_world_mut()?);
        Ok(())
    }

    /// Whether a video is being recorded, and how many seconds of it have been kept; see
    /// [`crate::record::state`].
    ///
    /// # Errors
    ///
    /// As [`World::try_bevy_world`].
    #[cfg(feature = "editor")]
    pub fn recording(&self) -> AbyssResult<(crate::record::State, f64)> {
        Ok(crate::record::state(self.try_bevy_world()?))
    }

    /// The oldest video written since this was last asked, or `None` where none has been; see
    /// [`crate::record::take_finished`].
    ///
    /// # Errors
    ///
    /// As [`World::try_bevy_world`].
    #[cfg(feature = "editor")]
    pub fn finished_recording(&self) -> AbyssResult<Option<crate::record::Finished>> {
        Ok(crate::record::take_finished(self.try_bevy_world()?))
    }

    /// Has the preview's camera draw into paint texture `texture`, `width` by `height` pixels at
    /// `scale` physical pixels to a logical one, for an editor to show a model in; see
    /// [`crate::preview`]. Asking again at the same size changes nothing.
    ///
    /// # Errors
    ///
    /// As [`show_game_in`](Self::show_game_in).
    #[cfg(feature = "editor")]
    pub fn show_preview_in(
        &mut self,
        texture: u32,
        width: u32,
        height: u32,
        scale: f32,
    ) -> AbyssResult<()> {
        if self.render_entities.is_none() {
            return Err(AbyssError::NoRenderer);
        }

        let mut paint = core::mem::take(&mut self.paint);

        let result = self.try_bevy_world_mut().and_then(|world| {
            let image = crate::paint::set_view_texture(world, &mut paint, texture, width, height)?;
            crate::preview::show_in(world, image, scale)
        });

        self.paint = paint;
        self.invalidate();
        result
    }

    /// Stops the preview's camera drawing; see [`crate::preview::hide`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::Poisoned`] for a world a panic left.
    #[cfg(feature = "editor")]
    pub fn hide_preview(&mut self) -> AbyssResult<()> {
        crate::preview::hide(self.try_bevy_world_mut()?);
        Ok(())
    }

    /// Makes the entity `root`, and what is under it, the model the preview shows, or none for
    /// `0`; see [`crate::preview::adopt`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`] for a root that is not
    /// there.
    #[cfg(feature = "editor")]
    pub fn adopt_preview(&mut self, root: u64) -> AbyssResult<()> {
        let root = match root {
            0 => None,
            bits => Some(Entity::try_from_bits(bits).ok_or(AbyssError::MalformedEntityId(bits))?),
        };
        crate::preview::adopt(self.try_bevy_world_mut()?, root)?;
        // Marking it puts every entity of it in another table.
        self.invalidate();
        Ok(())
    }

    /// Turns the preview's camera round its model; see [`crate::preview::Orbit`].
    ///
    /// # Errors
    ///
    /// As [`crate::preview::Orbit::checked`].
    #[cfg(feature = "editor")]
    pub fn orbit_preview(&mut self, yaw: f32, pitch: f32, zoom: f32) -> AbyssResult<()> {
        crate::preview::orbit(
            self.try_bevy_world_mut()?,
            crate::preview::Orbit { yaw, pitch, zoom },
        )
    }

    /// How many of the game's cameras are drawing; see [`crate::render::game_cameras`]. Zero
    /// without rendering.
    pub fn game_cameras(&mut self) -> u32 {
        if self.render_entities.is_none() {
            return 0;
        }

        self.try_bevy_world_mut().map(crate::render::game_cameras).unwrap_or(0)
    }

    /// How many of the game's sprites none of its cameras draws; see [`crate::sprite::unseen`].
    /// Zero without rendering.
    pub fn unseen_sprites(&mut self) -> u32 {
        if self.render_entities.is_none() {
            return 0;
        }

        self.try_bevy_world_mut().map(crate::sprite::unseen).unwrap_or(0)
    }

    /// The entities whose drawn meshes and sprites a ray passes through, topmost first; see
    /// [`crate::pick::cast_ray`]. None in a world with nothing drawn.
    pub fn cast_ray(&mut self, origin: [f32; 3], direction: [f32; 3]) -> Vec<crate::pick::RayHit> {
        self.try_bevy_world_mut()
            .map(|world| {
                crate::pick::cast_ray(
                    world,
                    bevy_math::Vec3::from(origin),
                    bevy_math::Vec3::from(direction),
                )
            })
            .unwrap_or_default()
    }

    /// Has the Scene panel drawn as `draw` says, and says how it is drawn: shaded where the GPU draws
    /// no lines, and in a world with no renderer; see [`crate::scene_draw::set_scene_draw`].
    #[cfg(feature = "editor")]
    pub fn set_scene_draw(
        &mut self,
        draw: crate::scene_draw::SceneDraw,
    ) -> crate::scene_draw::SceneDraw {
        self.try_bevy_world_mut()
            .map(|world| crate::scene_draw::set_scene_draw(world, draw))
            .unwrap_or_default()
    }

    /// Has the Scene panel's grid drawn, or not, upright on the XY plane for its 2D view or on the
    /// ground; see [`crate::scene_grid::set_scene_grid`]. Nothing in a world with no renderer.
    #[cfg(feature = "editor")]
    pub fn set_scene_grid(&mut self, shown: bool, upright: bool) {
        if let Ok(world) = self.try_bevy_world_mut() {
            crate::scene_grid::set_scene_grid(world, shown, upright);
        }
    }

    /// Draws `triangles` in `fill` and `lines` in `line_color` in the Scene panel under `name`,
    /// replacing what was drawn under it; see [`crate::scene_drawing`]. Nothing in a world with no
    /// renderer.
    #[cfg(feature = "editor")]
    pub fn set_scene_drawing(
        &mut self,
        name: &str,
        triangles: &[[f32; 3]],
        fill: [f32; 4],
        lines: &[[f32; 3]],
        line_color: [f32; 4],
    ) {
        if let Ok(world) = self.try_bevy_world_mut() {
            let corners = |at: &[[f32; 3]]| {
                at.iter().copied().map(bevy_math::Vec3::from_array).collect::<Vec<_>>()
            };
            crate::scene_drawing::set_scene_drawing(
                world,
                name,
                &corners(triangles),
                fill,
                &corners(lines),
                line_color,
            );
        }
    }

    /// Draws `triangles` in `fill` and `lines` in `line_color` flat in the Scene panel, on the
    /// XY plane at `depth`, over what a scene draws in 2D, under `name`, replacing what was drawn
    /// under it; see [`crate::scene_drawing::set_scene_drawing_2d`]. Nothing in a world with no
    /// renderer.
    #[cfg(feature = "editor")]
    pub fn set_scene_drawing_2d(
        &mut self,
        name: &str,
        triangles: &[[f32; 2]],
        fill: [f32; 4],
        lines: &[[f32; 2]],
        line_color: [f32; 4],
        depth: f32,
    ) {
        if let Ok(world) = self.try_bevy_world_mut() {
            let corners = |at: &[[f32; 2]]| {
                at.iter().copied().map(bevy_math::Vec2::from_array).collect::<Vec<_>>()
            };
            crate::scene_drawing::set_scene_drawing_2d(
                world,
                name,
                &corners(triangles),
                fill,
                &corners(lines),
                line_color,
                depth,
            );
        }
    }

    /// Takes away what was drawn in the Scene panel under `name`; see [`crate::scene_drawing`].
    #[cfg(feature = "editor")]
    pub fn forget_scene_drawing(&mut self, name: &str) {
        if let Ok(world) = self.try_bevy_world_mut() {
            crate::scene_drawing::forget_scene_drawing(world, name);
        }
    }

    /// Has the Scene panel lit by the scene's own lights, 2D lights included, or by the editor's,
    /// its art drawn as it is; see [`crate::scene_lighting`]. Nothing in a world with no renderer.
    #[cfg(feature = "editor")]
    pub fn set_scene_lighting(&mut self, shown: bool) {
        if let Ok(world) = self.try_bevy_world_mut() {
            crate::scene_lighting::set_scene_lighting(world, shown);
        }
    }

    /// Has the Scene panel draw the sky the game's camera draws, or its clear color; see
    /// [`crate::scene_sky`]. Nothing in a world with no renderer.
    #[cfg(feature = "editor")]
    pub fn set_scene_sky(&mut self, shown: bool) {
        if let Ok(world) = self.try_bevy_world_mut() {
            crate::scene_sky::set_scene_sky(world, shown);
        }
    }

    /// The entities seen in the rectangle from `from` to `to` of the view `lens` sees, each once;
    /// see [`crate::seen::seen_in`]. None in a world with no meshes.
    #[cfg(feature = "editor")]
    pub fn seen_in(&mut self, lens: &crate::gizmo::Lens, from: [f32; 2], to: [f32; 2]) -> Vec<u64> {
        self.try_bevy_world_mut()
            .map(|world| {
                crate::seen::seen_in(
                    world,
                    lens,
                    bevy_math::Vec2::from(from),
                    bevy_math::Vec2::from(to),
                )
            })
            .unwrap_or_default()
    }

    /// Every light and camera the editor's Scene panel marks; see
    /// [`crate::gizmo::scene_markers`]. None in a world with none.
    #[cfg(feature = "editor")]
    pub fn scene_markers(&mut self) -> Vec<crate::gizmo::SceneMarker> {
        self.try_bevy_world_mut().map(crate::gizmo::scene_markers).unwrap_or_default()
    }

    /// Every joint of every skin the editor's Scene panel draws the bones of; see
    /// [`crate::gizmo::scene_bones`]. None in a world with none.
    #[cfg(feature = "editor")]
    pub fn scene_bones(&mut self) -> Vec<crate::gizmo::SceneBone> {
        self.try_bevy_world_mut().map(crate::gizmo::scene_bones).unwrap_or_default()
    }

    /// The outline of what `picked` draws, and of what is under it, seen through `lens`; see
    /// [`crate::gizmo::outline`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity, and what
    /// [`Self::try_bevy_world`] says where the world cannot be reached.
    #[cfg(feature = "editor")]
    pub fn outline(
        &self,
        picked: &[u64],
        lens: &crate::gizmo::Lens,
    ) -> AbyssResult<Vec<crate::gizmo::OutlineEdge>> {
        let ids = picked
            .iter()
            .map(|&bits| Entity::try_from_bits(bits).ok_or(AbyssError::MalformedEntityId(bits)))
            .collect::<AbyssResult<Vec<_>>>()?;

        Ok(crate::gizmo::outline(self.try_bevy_world()?, &ids, lens))
    }

    /// Each of `picked` that the editor's handles can move, as they move it; see
    /// [`crate::handle::placements`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity, and what
    /// [`Self::try_bevy_world`] says where the world cannot be reached.
    pub fn placements(&self, picked: &[u64]) -> AbyssResult<Vec<crate::handle::Placement>> {
        let ids = picked
            .iter()
            .map(|&bits| Entity::try_from_bits(bits).ok_or(AbyssError::MalformedEntityId(bits)))
            .collect::<AbyssResult<Vec<_>>>()?;

        Ok(crate::handle::placements(self.try_bevy_world()?, &ids))
    }

    /// Gives each entity its transform, and works out at once where it and what is under it are;
    /// see [`crate::handle::place`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity, what
    /// [`crate::handle::place`] refuses, and what [`Self::try_bevy_world_mut`] says where the world
    /// cannot be reached. Nothing is written then.
    pub fn place(&mut self, moves: &[crate::handle::Placed]) -> AbyssResult<()> {
        let moves = moves
            .iter()
            .map(|placed| {
                Entity::try_from_bits(placed.entity)
                    .map(|entity| (entity, placed.transform()))
                    .ok_or(AbyssError::MalformedEntityId(placed.entity))
            })
            .collect::<AbyssResult<Vec<_>>>()?;

        crate::handle::place(self.try_bevy_world_mut()?, &moves)
    }

    /// The lines a game's gizmos last drew, for the editor to draw; see
    /// [`crate::game_gizmos::segments`].
    ///
    /// # Errors
    ///
    /// What [`Self::try_bevy_world`] says where the world cannot be reached.
    pub fn game_gizmos(&self) -> AbyssResult<Vec<crate::game_gizmos::GizmoSegment>> {
        Ok(crate::game_gizmos::segments(self.try_bevy_world()?))
    }

    /// Says what the editor has picked, for a game's systems to read, and gives back those of them in
    /// the world, each once; see [`crate::game_gizmos::select`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity, and what
    /// [`Self::try_bevy_world_mut`] says where the world cannot be reached. Nothing is said then.
    pub fn select(&mut self, picked: &[u64]) -> AbyssResult<Vec<u64>> {
        let ids = picked
            .iter()
            .map(|&bits| Entity::try_from_bits(bits).ok_or(AbyssError::MalformedEntityId(bits)))
            .collect::<AbyssResult<Vec<_>>>()?;

        let kept = crate::game_gizmos::select(self.try_bevy_world_mut()?, &ids);
        Ok(kept.into_iter().map(Entity::to_bits).collect())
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

    /// The keyboard and mouse, flattened into one snapshot.
    ///
    /// Read once per frame; see [`crate::input`] for why it is a snapshot. Everything is zero on a world
    /// with no window. Not cached: it reads Bevy's resources, and "pressed this frame" is Bevy's own
    /// bookkeeping, so two reads in a frame agree.
    pub fn input(&mut self) -> crate::input::InputState {
        match self.try_bevy_world_mut() {
            Ok(world) => crate::input::capture(world),
            Err(_) => crate::input::InputState::default(),
        }
    }

    /// Uses the game's input actions `json` says — the text of `settings/input.json` — from the
    /// next frame, every player starting again; see [`crate::input::actions`]. Returns how many
    /// actions there are, every map's one after another's.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidInputActions`] for text that is not actions, saying why, the world
    /// keeping the ones it had.
    pub fn use_input_actions(&mut self, json: &str) -> AbyssResult<u32> {
        let set = crate::input::actions::ActionSet::parse(json)?;
        let count = set.actions().len() as u32;
        self.input_actions()?.use_set(set);
        Ok(count)
    }

    /// Changes to the input actions `json` says as a game plays, each player keeping its maps and
    /// what it holds; see [`crate::input::actions::InputActions::change_set`]. Returns how many
    /// actions there are.
    ///
    /// # Errors
    ///
    /// As [`use_input_actions`](Self::use_input_actions).
    pub fn change_input_actions(&mut self, json: &str) -> AbyssResult<u32> {
        let set = crate::input::actions::ActionSet::parse(json)?;
        let count = set.actions().len() as u32;
        self.input_actions()?.change_set(set);
        Ok(count)
    }

    /// Says what of the devices the game has, and where its picture is: `window` (zero for the
    /// primary), the rectangle `x`, `y`, `width`, `height` of it in its logical pixels, and the
    /// size of the game it shows, `game_width` by `game_height` — its own where either is not
    /// above zero. See [`crate::input::actions::InputGate`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::WindowNotFound`] for a window there is not.
    pub fn set_input_gate(
        &mut self,
        keyboard_mouse: bool,
        pads: bool,
        cursor: bool,
        picture: Option<(u64, [f32; 6])>,
    ) -> AbyssResult<()> {
        use crate::input::actions::{GamePicture, InputGate};
        let picture = match picture {
            None => None,
            Some((window, [x, y, width, height, game_width, game_height])) => Some(GamePicture {
                window: if window == 0 {
                    None
                } else {
                    Some(crate::window::window_entity(self.try_bevy_world()?, window)?)
                },
                min: bevy_math::Vec2::new(x, y),
                size: bevy_math::Vec2::new(width, height),
                game: if game_width > 0.0 && game_height > 0.0 {
                    bevy_math::Vec2::new(game_width, game_height)
                } else {
                    bevy_math::Vec2::new(width, height)
                },
            }),
        };
        self.input_actions()?.set_gate(InputGate { keyboard_mouse, pads, picture, cursor });
        Ok(())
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

    /// Where the world keeps its player's data; see [`crate::preferences`].
    pub fn player_folder(&mut self) -> AbyssResult<&mut crate::preferences::PlayerFolder> {
        Ok(self
            .try_bevy_world_mut()?
            .resource_mut::<crate::preferences::PlayerFolder>()
            .into_inner())
    }

    /// Makes a scene a UI document being edited, everything in it a draft, or a scene again; see
    /// [`crate::ui::canvas::set_draft`]. Returns how many entities are in it.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NotAScene`] for an entity that is not a scene.
    pub fn set_scene_draft(&mut self, scene: u64, draft: bool) -> AbyssResult<usize> {
        let id = Entity::try_from_bits(scene).ok_or(AbyssError::NotAScene(scene))?;
        let count = crate::ui::canvas::set_draft(self.try_bevy_world_mut()?, id, draft)?;
        self.invalidate();
        Ok(count)
    }

    /// Draws the draft scene `scene` on the canvas, into paint texture `texture`, `width` by
    /// `height` physical pixels, laid out as a screen `screen_width` by `screen_height` pixels; see
    /// [`crate::ui::canvas::show_in`]. Said again at every frame, it changes nothing until something
    /// it was given does.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NoRenderer`] if rendering was never enabled, [`AbyssError::NotAScene`] for an
    /// entity that is not a draft scene, and [`AbyssError::InvalidPaintFrame`] for a texture or a
    /// screen with no pixels, or the reserved id.
    pub fn show_ui_canvas_in(
        &mut self,
        scene: u64,
        texture: u32,
        width: u32,
        height: u32,
        screen_width: f32,
        screen_height: f32,
    ) -> AbyssResult<()> {
        if self.render_entities.is_none() {
            return Err(AbyssError::NoRenderer);
        }
        let scene = Entity::try_from_bits(scene).ok_or(AbyssError::NotAScene(scene))?;

        let mut paint = core::mem::take(&mut self.paint);
        let result = self.try_bevy_world_mut().and_then(|world| {
            let image = crate::paint::set_view_texture(world, &mut paint, texture, width, height)?;
            crate::ui::canvas::show_in(
                world,
                scene,
                image,
                bevy_math::Vec2::new(width as f32, height as f32),
                bevy_math::Vec2::new(screen_width, screen_height),
            )
        });
        self.paint = paint;
        self.invalidate();
        result
    }

    /// Stops drawing the canvas, its copy taken away; see [`crate::ui::canvas::hide`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::Poisoned`] for a world a panic left.
    pub fn hide_ui_canvas(&mut self) -> AbyssResult<()> {
        crate::ui::canvas::hide(self.try_bevy_world_mut()?);
        self.invalidate();
        Ok(())
    }

    /// The elements of the draft drawn under the point `x`, `y` of the canvas's picture, as shares
    /// of its width and its height, the one on top first; see [`crate::ui::canvas::pick`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::Poisoned`] for a world a panic left.
    pub fn ui_canvas_pick(&mut self, x: f32, y: f32) -> AbyssResult<Vec<u64>> {
        let hits = crate::ui::canvas::pick(self.try_bevy_world_mut()?, bevy_math::Vec2::new(x, y));
        Ok(hits.into_iter().map(Entity::to_bits).collect())
    }

    /// Where the element of the draft `element` is drawn on the canvas, its corners as shares of
    /// the picture's width and height from the top left round clockwise, each `x` then `y`; none
    /// where it is not drawn. See [`crate::ui::canvas::corners`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity.
    pub fn ui_canvas_corners(&mut self, element: u64) -> AbyssResult<Option<[f32; 8]>> {
        let element =
            Entity::try_from_bits(element).ok_or(AbyssError::MalformedEntityId(element))?;
        let corners = crate::ui::canvas::corners(self.try_bevy_world_mut()?, element);
        Ok(corners
            .map(|at| [at[0].x, at[0].y, at[1].x, at[1].y, at[2].x, at[2].y, at[3].x, at[3].y]))
    }

    /// Each field of the element of the draft `element` a stylesheet's rule sets as it is drawn on
    /// the canvas, with the rule, its sheet read from the asset root; nothing where it is not drawn.
    /// See [`crate::ui::rules::of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity.
    pub fn ui_canvas_rules(&mut self, element: u64) -> AbyssResult<Vec<crate::ui::rules::Ruled>> {
        let element =
            Entity::try_from_bits(element).ok_or(AbyssError::MalformedEntityId(element))?;
        let roots = self.asset_registry.roots().clone();
        let world = self.try_bevy_world()?;
        let Some(drawn) = world
            .get_resource::<crate::ui::canvas::Canvas>()
            .and_then(|canvas| canvas.drawn_for(element))
        else {
            return Ok(Vec::new());
        };
        Ok(crate::ui::rules::of(world, drawn, &|sheet| {
            crate::ui::logical::sheet_text(sheet, |file| {
                std::fs::read_to_string(roots.asset_file(file).ok()?).ok()
            })
        }))
    }

    /// Every rule of the document's sheets applying to an element drawn on the canvas, as flair
    /// applies it now, with the elements of the draft it applies to. See
    /// [`crate::ui::rules::matched`]; nothing while the canvas is hidden.
    ///
    /// # Errors
    ///
    /// [`AbyssError::WorldPoisoned`] after a panic.
    pub fn ui_canvas_matched(&mut self) -> AbyssResult<Vec<crate::ui::rules::Matched>> {
        let roots = self.asset_registry.roots().clone();
        let world = self.try_bevy_world()?;
        let Some(canvas) = world.get_resource::<crate::ui::canvas::Canvas>() else {
            return Ok(Vec::new());
        };
        let drafts = canvas.drafts();
        Ok(crate::ui::rules::matched(world, &drafts, &|sheet| {
            crate::ui::logical::sheet_text(sheet, |file| {
                std::fs::read_to_string(roots.asset_file(file).ok()?).ok()
            })
        }))
    }

    /// What a selector can name the element of the draft `element` by, as flair styles it on the
    /// canvas: its kind, its name and its classes. None where it is not drawn.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity.
    pub fn ui_canvas_named(
        &mut self,
        element: u64,
    ) -> AbyssResult<Option<crate::ui::rules::Named>> {
        let element =
            Entity::try_from_bits(element).ok_or(AbyssError::MalformedEntityId(element))?;
        let world = self.try_bevy_world()?;
        let Some(drawn) = world
            .get_resource::<crate::ui::canvas::Canvas>()
            .and_then(|canvas| canvas.drawn_for(element))
        else {
            return Ok(None);
        };
        Ok(crate::ui::rules::named(world, drawn))
    }

    /// Holds the element of the draft `element` in `states` on the canvas, a bit of
    /// [`crate::ui::canvas::held`] each, or lets it go with none. See [`crate::ui::canvas::hold`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity.
    pub fn ui_canvas_hold(&mut self, element: u64, states: u32) -> AbyssResult<()> {
        let element =
            Entity::try_from_bits(element).ok_or(AbyssError::MalformedEntityId(element))?;
        crate::ui::canvas::hold(self.try_bevy_world_mut()?, element, states);
        Ok(())
    }

    /// How the element of the draft `element` is laid out on the canvas, in the document's pixels;
    /// none where it is not drawn. See [`crate::ui::canvas::laid`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity.
    pub fn ui_canvas_laid(&mut self, element: u64) -> AbyssResult<Option<crate::ui::canvas::Laid>> {
        let element =
            Entity::try_from_bits(element).ok_or(AbyssError::MalformedEntityId(element))?;
        Ok(crate::ui::canvas::laid(self.try_bevy_world_mut()?, element))
    }

    /// Shows the tree under `root` as the UI document `owner` shows; see [`crate::ui::show`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`] for bits that are no
    /// entity's, and [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn show_ui_document(&mut self, root: u64, owner: u64) -> AbyssResult<()> {
        let root = Entity::try_from_bits(root).ok_or(AbyssError::MalformedEntityId(root))?;
        let owner = Entity::try_from_bits(owner).ok_or(AbyssError::MalformedEntityId(owner))?;
        let world = self.ui_world()?;
        crate::ui::show(world, root, owner)?;
        self.invalidate();
        Ok(())
    }

    /// Takes the template's instance built under `root` into the document its parent element is
    /// part of; see [`crate::ui::template::show`]. The root of that document, as its bits.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`] for bits that are no
    /// entity's, [`AbyssError::InvalidPlacement`] for an instance under no element of a document
    /// shown, and [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn show_ui_template(&mut self, root: u64) -> AbyssResult<u64> {
        let root = Entity::try_from_bits(root).ok_or(AbyssError::MalformedEntityId(root))?;
        let world = self.ui_world()?;
        let host = crate::ui::template::show(world, root)?;
        self.invalidate();
        Ok(host.to_bits())
    }

    /// Shows the instance whose top is `root`, asked for and not built yet, as the document
    /// `owner`'s UI Document names as soon as it is built; with `owner` zero it is not expected
    /// any more, and with `root` zero, nothing is. See [`crate::ui::expect`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that are no entity's, and
    /// [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn expect_ui_document(&mut self, root: u64, owner: u64) -> AbyssResult<()> {
        let entity = |bits: u64| match bits {
            0 => Ok(None),
            bits => {
                Entity::try_from_bits(bits).map(Some).ok_or(AbyssError::MalformedEntityId(bits))
            }
        };
        let (root, owner) = (entity(root)?, entity(owner)?);
        crate::ui::expect(self.ui_world()?, root, owner);
        Ok(())
    }

    /// What the shown UI documents' elements did since the last time this was asked, oldest first,
    /// kept by the world until the next time; see [`crate::ui::UiEvents`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn take_ui_events(&mut self) -> AbyssResult<&[crate::ui::UiEvent]> {
        Ok(self.ui_world()?.resource_mut::<crate::ui::UiEvents>().into_inner().take())
    }

    /// Every UI Document and the root of the document shown for it, where one is; see
    /// [`crate::ui::wanted`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn ui_wanted(&mut self) -> AbyssResult<Vec<crate::ui::UiWanted>> {
        Ok(crate::ui::wanted(self.ui_world()?))
    }

    /// The entities of the document shown under `root`, as bits, `root` first; see
    /// [`crate::ui::parts`].
    ///
    /// # Errors
    ///
    /// As [`show_ui_document`](Self::show_ui_document).
    pub fn ui_parts(&mut self, root: u64) -> AbyssResult<Vec<u64>> {
        let root = Entity::try_from_bits(root).ok_or(AbyssError::MalformedEntityId(root))?;
        Ok(crate::ui::parts(self.ui_world()?, root).iter().map(|part| part.to_bits()).collect())
    }

    /// Gives an element the interface's focus; see [`crate::ui::focus`].
    ///
    /// # Errors
    ///
    /// As [`show_ui_document`](Self::show_ui_document).
    pub fn focus_ui(&mut self, entity: u64) -> AbyssResult<()> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        crate::ui::focus(self.ui_world()?, entity)
    }

    /// Presses an element as a click on it would; see [`crate::ui::click`].
    ///
    /// # Errors
    ///
    /// As [`show_ui_document`](Self::show_ui_document).
    pub fn click_ui(&mut self, entity: u64) -> AbyssResult<()> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        crate::ui::click(self.ui_world()?, entity)
    }

    /// The element the interface's focus is on, as its bits; zero for none.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn ui_focused(&mut self) -> AbyssResult<u64> {
        Ok(crate::ui::focused(self.ui_world()?).map_or(0, Entity::to_bits))
    }

    /// Engages the panel in the world `panel` names, or with zero only asks; the panel engaged
    /// now, as its bits, zero for none. See [`crate::ui::panel::engage`].
    ///
    /// # Errors
    ///
    /// As [`show_ui_document`](Self::show_ui_document).
    pub fn engage_ui_panel(&mut self, panel: u64) -> AbyssResult<u64> {
        let world = self.ui_world()?;
        if panel != 0 {
            let panel = Entity::try_from_bits(panel).ok_or(AbyssError::MalformedEntityId(panel))?;
            crate::ui::panel::engage(world, panel);
        }
        Ok(crate::ui::panel::engaged(world).map_or(0, Entity::to_bits))
    }

    /// Lets go of the panel in the world engaged; whether one was. See
    /// [`crate::ui::panel::release`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn release_ui_panel(&mut self) -> AbyssResult<bool> {
        Ok(crate::ui::panel::release(self.ui_world()?))
    }

    /// The panel in the world in front of the player, which Submit engages, as its bits; zero
    /// for none. See [`crate::ui::panel::in_front`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn ui_panel_in_front(&mut self) -> AbyssResult<u64> {
        Ok(crate::ui::panel::in_front(self.ui_world()?).map_or(0, Entity::to_bits))
    }

    /// Every property a stylesheet's rule can set, as JSON; see
    /// [`crate::ui::sheet::properties`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn ui_sheet_properties(&mut self) -> AbyssResult<String> {
        let world = self.ui_world()?;
        Ok(serde_json::to_string(&crate::ui::sheet::properties(world)).unwrap_or_default())
    }

    /// What the rule at `rule` among a sheet's rules sets, as JSON; see
    /// [`crate::ui::sheet::values`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn ui_sheet_values(&mut self, text: &str, rule: usize) -> AbyssResult<String> {
        let world = self.ui_world()?;
        Ok(serde_json::to_string(&crate::ui::sheet::values(world, text, rule)).unwrap_or_default())
    }

    /// A sheet's `text` with the edit `edit` says, as JSON, done to it — or why it cannot be; see
    /// [`crate::ui::sheet::edit_in`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn ui_sheet_edit(&mut self, text: &str, edit: &str) -> AbyssResult<Result<String, String>> {
        let world = self.ui_world()?;
        Ok(match serde_json::from_str::<crate::ui::sheet::Edit>(edit) {
            Ok(edit) => crate::ui::sheet::edit_in(world, text, &edit),
            Err(error) => Err(format!("no edit a sheet knows: {error}")),
        })
    }

    /// Why `value` is no value of the property `css` flair reads, or none where it is one; see
    /// [`crate::ui::sheet::value_problem`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn ui_sheet_value_problem(
        &mut self,
        css: &str,
        value: &str,
    ) -> AbyssResult<Option<String>> {
        let world = self.ui_world()?;
        Ok(crate::ui::sheet::value_problem(world, css, value))
    }

    /// An element's text, where it has one.
    ///
    /// # Errors
    ///
    /// As [`show_ui_document`](Self::show_ui_document).
    pub fn ui_text(&mut self, entity: u64) -> AbyssResult<Option<String>> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        crate::ui::text_of(self.ui_world()?, entity)
    }

    /// Gives an element `text`, making it a text element where it was none.
    ///
    /// # Errors
    ///
    /// As [`show_ui_document`](Self::show_ui_document).
    pub fn set_ui_text(&mut self, entity: u64, text: &str) -> AbyssResult<()> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let had = self.ui_world()?.get::<bevy_ui::widget::Text>(entity).is_some();
        crate::ui::set_text(self.ui_world()?, entity, text)?;
        if !had {
            self.invalidate();
        }
        Ok(())
    }

    /// Makes an element's text the entry `entry` of the string table whose identity a file writes
    /// as `table`, named `name`, filled with `arguments`: filled now, and again as the language
    /// changes; see [`crate::ui::localized::localize`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`] for no element.
    pub fn localize_ui(
        &mut self,
        entity: u64,
        table: &str,
        entry: u32,
        name: &str,
        arguments: Vec<(String, String, crate::localization::Kind)>,
    ) -> AbyssResult<()> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        crate::ui::localized::localize(self.ui_world()?, entity, table, entry, name, arguments)?;
        self.invalidate();
        Ok(())
    }

    /// Stops filling an element's text from the game's strings: it says its own words again, what
    /// it was written as. Nothing for one that was not.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`] for no element.
    pub fn unlocalize_ui(&mut self, entity: u64) -> AbyssResult<()> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let world = self.ui_world()?;
        let mut found = world
            .get_entity_mut(entity)
            .map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
        if found.take::<crate::ui::localized::LocalizedText>().is_some() {
            world.flush();
            self.invalidate();
        }
        Ok(())
    }

    /// Has an element draw the image of id `image`, or the rectangle `region` of it in its pixels;
    /// see [`crate::ui::image::set_image`].
    ///
    /// # Errors
    ///
    /// As [`crate::ui::image::set_image`], and as [`show_ui_document`](Self::show_ui_document).
    pub fn set_ui_image(
        &mut self,
        entity: u64,
        image: u64,
        region: Option<[f32; 4]>,
    ) -> AbyssResult<()> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let registry = core::mem::take(&mut self.asset_registry);
        let set = self.ui_world().and_then(|world| {
            let before = archetype_of(world, entity);
            crate::ui::image::set_image(world, &registry, entity, image, region)
                .map(|()| before != archetype_of(world, entity))
        });
        self.asset_registry = registry;

        // An image given where there was none, or an inline style holding it, moves the element to
        // another table.
        if set == Ok(true) {
            self.invalidate();
        }
        set.map(|_| ())
    }

    /// Puts an element at `(x, y)` in its document's units; see [`crate::ui::document::move_to`].
    ///
    /// # Errors
    ///
    /// As [`crate::ui::document::move_to`], and as [`show_ui_document`](Self::show_ui_document).
    pub fn move_ui(&mut self, entity: u64, x: f32, y: f32) -> AbyssResult<()> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let world = self.ui_world()?;
        let before = archetype_of(world, entity);
        crate::ui::document::move_to(world, entity, bevy_math::Vec2::new(x, y))?;

        // An inline style holding the place where there was none moves the element to another table.
        if before != archetype_of(world, entity) {
            self.invalidate();
        }
        Ok(())
    }

    /// Shows the game as `settings` say from the next frame; see [`crate::display::apply`].
    ///
    /// # Errors
    ///
    /// As [`crate::display::apply`].
    pub fn apply_display(&mut self, settings: &crate::display::DisplaySettings) -> AbyssResult<()> {
        crate::display::apply(self.try_bevy_world_mut()?, settings)
    }

    /// How the game is shown now; see [`crate::display::settings_of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AppExited`] once the app has exited.
    pub fn display(&mut self) -> AbyssResult<crate::display::DisplaySettings> {
        Ok(crate::display::settings_of(self.try_bevy_world_mut()?))
    }

    /// How many frames a second are drawn; see [`crate::display::frame_rate`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AppExited`] once the app has exited.
    pub fn frame_rate(&mut self) -> AbyssResult<f32> {
        Ok(crate::display::frame_rate(self.try_bevy_world_mut()?))
    }

    /// The part of the screen nothing covers, as how far in from each edge it starts; see
    /// [`crate::display::safe_area`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AppExited`] once the app has exited.
    pub fn safe_area(&mut self) -> AbyssResult<crate::display::SafeArea> {
        Ok(crate::display::safe_area(self.try_bevy_world_mut()?))
    }

    /// The refresh rates the game's display shows, and the one it shows now; see
    /// [`crate::display::refresh_rates`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AppExited`] once the app has exited.
    pub fn refresh_rates(&mut self) -> AbyssResult<crate::display::RefreshRates> {
        Ok(crate::display::refresh_rates(self.try_bevy_world_mut()?))
    }

    /// Where the pointer is over the game's picture, in its documents' units; see
    /// [`crate::ui::pointer::position`].
    ///
    /// # Errors
    ///
    /// As [`show_ui_document`](Self::show_ui_document).
    pub fn ui_pointer(&mut self) -> AbyssResult<Option<bevy_math::Vec2>> {
        Ok(crate::ui::pointer::position(self.ui_world()?))
    }

    /// Shows the document of identity `document` on an entity of its own, and gives the entity;
    /// see [`crate::ui::document::open`].
    ///
    /// # Errors
    ///
    /// As [`crate::ui::document::open`], and as [`show_ui_document`](Self::show_ui_document).
    pub fn open_ui(
        &mut self,
        document: [u64; 2],
        modal: bool,
        sort_order: i32,
    ) -> AbyssResult<u64> {
        let opened = crate::ui::document::open(self.ui_world()?, document, modal, sort_order)?;
        self.invalidate();
        Ok(opened.to_bits())
    }

    /// The value an element holds — a toggle's, one or zero, or a slider's — and what holds it;
    /// see [`crate::ui::controls::value_of`].
    ///
    /// # Errors
    ///
    /// As [`show_ui_document`](Self::show_ui_document).
    pub fn ui_value(&mut self, entity: u64) -> AbyssResult<(crate::ui::controls::ValueKind, f32)> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        crate::ui::controls::value_of(self.ui_world()?, entity)
    }

    /// Sets the value an element holds; see [`crate::ui::controls::set_value`].
    ///
    /// # Errors
    ///
    /// As [`show_ui_document`](Self::show_ui_document).
    pub fn set_ui_value(&mut self, entity: u64, value: f32) -> AbyssResult<()> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        crate::ui::controls::set_value(self.ui_world()?, entity, value)?;
        self.invalidate();
        Ok(())
    }

    /// The words of each of a dropdown's options, in order; see [`crate::ui::dropdown::options`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidUiRequest`] for an element that is no dropdown, and as
    /// [`show_ui_document`](Self::show_ui_document).
    pub fn ui_dropdown_options(&mut self, entity: u64) -> AbyssResult<Vec<String>> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        crate::ui::dropdown::options(self.ui_world()?, entity)
    }

    /// Gives a dropdown these options; see [`crate::ui::dropdown::set_options`].
    ///
    /// # Errors
    ///
    /// As [`ui_dropdown_options`](Self::ui_dropdown_options), and for a dropdown with no list.
    pub fn set_ui_dropdown_options(&mut self, entity: u64, words: &[&str]) -> AbyssResult<()> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        crate::ui::dropdown::set_options(self.ui_world()?, entity, words)?;
        self.invalidate();
        Ok(())
    }

    /// Whether a dropdown's list is open; see [`crate::ui::dropdown::is_open`].
    ///
    /// # Errors
    ///
    /// As [`ui_dropdown_options`](Self::ui_dropdown_options).
    pub fn ui_dropdown_is_open(&mut self, entity: u64) -> AbyssResult<bool> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        crate::ui::dropdown::is_open(self.ui_world()?, entity)
    }

    /// Opens a dropdown's list, or closes it, focus on its picked option or back on it; see
    /// [`crate::ui::dropdown::open`] and [`crate::ui::dropdown::close`].
    ///
    /// # Errors
    ///
    /// As [`ui_dropdown_options`](Self::ui_dropdown_options).
    pub fn open_ui_dropdown(&mut self, entity: u64, open: bool) -> AbyssResult<()> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let world = self.ui_world()?;
        if open {
            crate::ui::dropdown::open(world, entity, false)?;
        } else {
            crate::ui::dropdown::close(world, entity, true)?;
        }
        self.invalidate();
        Ok(())
    }

    /// Whether the game is taken to be on a touch screen, which gives every document the class
    /// `touch`; see [`crate::ui::UiTouch`].
    ///
    /// # Errors
    ///
    /// As [`show_ui_document`](Self::show_ui_document).
    pub fn ui_touch(&mut self) -> AbyssResult<bool> {
        Ok(self.ui_world()?.get_resource::<crate::ui::UiTouch>().is_some_and(|touch| touch.0))
    }

    /// Mirrors the node `entity`, one the game spawned, and what is under it, while the game is shown
    /// right to left, or no longer: see [`crate::ui::mirror`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity,
    /// [`AbyssError::EntityNotFound`] for one that is gone, and [`AbyssError::InvalidUiRequest`] for
    /// one that is no node of an interface.
    pub fn set_ui_mirror(&mut self, entity: u64, mirrored: bool) -> AbyssResult<()> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let mut found = self
            .ui_world()?
            .get_entity_mut(entity)
            .map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
        if !found.contains::<bevy_ui::Node>() {
            return Err(AbyssError::InvalidUiRequest(format!(
                "entity {} is no node of an interface, so there is nothing of it to mirror",
                entity.to_bits()
            )));
        }
        if mirrored {
            found.insert(crate::ui::UiMirror);
        } else {
            found.remove::<crate::ui::UiMirror>();
        }
        self.invalidate();
        Ok(())
    }

    /// Says whether the game is on a touch screen, over what its platform says: what the editor
    /// shows a phone's look by, or a game that knows better.
    ///
    /// # Errors
    ///
    /// As [`show_ui_document`](Self::show_ui_document).
    pub fn set_ui_touch(&mut self, touch: bool) -> AbyssResult<()> {
        let world = self.ui_world()?;
        if world.get_resource::<crate::ui::UiTouch>().is_none_or(|was| was.0 != touch) {
            world.insert_resource(crate::ui::UiTouch(touch));
        }
        self.invalidate();
        Ok(())
    }

    /// Adds, takes away or toggles one of an element's classes, or asks after it, and says whether
    /// it has it after; see [`crate::ui::style::change_class`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidUiClass`] for a name that is no class, and as
    /// [`show_ui_document`](Self::show_ui_document).
    pub fn change_ui_class(
        &mut self,
        entity: u64,
        name: &str,
        change: crate::ui::style::ClassChange,
    ) -> AbyssResult<bool> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let had = self.ui_world()?.get::<crate::ui::UiClasses>(entity).is_some();
        let has = crate::ui::style::change_class(self.ui_world()?, entity, name, change)?;
        if !had && self.ui_world()?.get::<crate::ui::UiClasses>(entity).is_some() {
            self.invalidate();
        }
        Ok(has)
    }

    /// The resolution a game's interface is laid out for; see [`crate::ui::UiReference`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no interface.
    pub fn set_ui_reference(&mut self, reference: crate::ui::UiReference) -> AbyssResult<()> {
        *self.ui_world()?.resource_mut::<crate::ui::UiReference>() = reference;
        Ok(())
    }

    /// The Bevy world, where it has an interface: a world with assets.
    fn ui_world(&mut self) -> AbyssResult<&mut World> {
        let world = self.try_bevy_world_mut()?;
        if world.contains_resource::<crate::ui::UiEvents>() {
            Ok(world)
        } else {
            Err(AbyssError::AssetsNotEnabled)
        }
    }

    /// The world's input actions and every player's states of them.
    pub fn input_actions(&mut self) -> AbyssResult<&mut crate::input::actions::InputActions> {
        Ok(self
            .try_bevy_world_mut()?
            .resource_mut::<crate::input::actions::InputActions>()
            .into_inner())
    }

    /// Writes the key numbered `key` going down or up, as a keyboard would; Bevy reads it on the
    /// next frame. For a test of a game's input.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidInputActions`] for a number that is no key's.
    pub fn inject_key(&mut self, key: u32, down: bool) -> AbyssResult<()> {
        let key = crate::input::Key::ALL.get(key as usize).copied().ok_or_else(|| {
            AbyssError::InvalidInputActions(format!("there is no key numbered {key}"))
        })?;
        crate::input::actions::inject_key(self.try_bevy_world_mut()?, key, down);
        Ok(())
    }

    /// Writes a mouse button, by its bit, going down or up; see
    /// [`crate::input::actions::inject_mouse_button`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidInputActions`] for a number that is not one button's bit.
    pub fn inject_mouse_button(&mut self, button: u32, down: bool) -> AbyssResult<()> {
        crate::input::actions::inject_mouse_button(self.try_bevy_world_mut()?, button, down)
    }

    /// Writes the mouse moving by `x` and `y`, down positive as the screen's pixels are.
    pub fn inject_mouse_motion(&mut self, x: f32, y: f32) -> AbyssResult<()> {
        let delta = bevy_math::Vec2::new(x, y);
        crate::input::actions::inject_mouse_motion(self.try_bevy_world_mut()?, delta);
        Ok(())
    }

    /// Writes the mouse's wheel turning by `x` and `y` lines.
    pub fn inject_scroll(&mut self, x: f32, y: f32) -> AbyssResult<()> {
        let delta = bevy_math::Vec2::new(x, y);
        crate::input::actions::inject_scroll(self.try_bevy_world_mut()?, delta);
        Ok(())
    }

    /// Connects a gamepad that is not there, a pad from the next frame, made by `vendor` where it
    /// says one; returns its entity's bits.
    pub fn inject_pad(&mut self, vendor: Option<u16>) -> AbyssResult<u64> {
        Ok(crate::input::actions::inject_pad(self.try_bevy_world_mut()?, vendor).to_bits())
    }

    /// Disconnects the gamepad `pad`, as one unplugged would be.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that are no entity's.
    pub fn inject_pad_gone(&mut self, pad: u64) -> AbyssResult<()> {
        let pad = Entity::try_from_bits(pad).ok_or(AbyssError::MalformedEntityId(pad))?;
        crate::input::actions::inject_pad_gone(self.try_bevy_world_mut()?, pad);
        Ok(())
    }

    /// Writes the gamepad `pad`'s button numbered `button` at `value`, zero to one.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that are no entity's;
    /// [`AbyssError::InvalidInputActions`] for a number that is no button's.
    pub fn inject_pad_button(&mut self, pad: u64, button: u32, value: f32) -> AbyssResult<()> {
        use crate::input::actions::PadButton;
        let pad = Entity::try_from_bits(pad).ok_or(AbyssError::MalformedEntityId(pad))?;
        let button = PadButton::from_number(button).ok_or_else(|| {
            AbyssError::InvalidInputActions(format!("there is no gamepad button numbered {button}"))
        })?;
        crate::input::actions::inject_pad_button(self.try_bevy_world_mut()?, pad, button, value);
        Ok(())
    }

    /// Writes the gamepad `pad`'s axis numbered `axis` at `value`, negative one to one.
    ///
    /// # Errors
    ///
    /// As [`inject_pad_button`](Self::inject_pad_button), for an axis.
    pub fn inject_pad_axis(&mut self, pad: u64, axis: u32, value: f32) -> AbyssResult<()> {
        use crate::input::actions::PadAxis;
        let pad = Entity::try_from_bits(pad).ok_or(AbyssError::MalformedEntityId(pad))?;
        let axis = PadAxis::from_number(axis).ok_or_else(|| {
            AbyssError::InvalidInputActions(format!("there is no gamepad axis numbered {axis}"))
        })?;
        crate::input::actions::inject_pad_axis(self.try_bevy_world_mut()?, pad, axis, value);
        Ok(())
    }

    /// Whether assets are available on this world.
    pub fn has_assets(&self) -> bool {
        self.assets
    }

    /// Creates a mesh from vertex data and returns the id the caller names it by.
    ///
    /// See [`crate::asset`] for why an id rather than a handle.
    pub fn create_mesh(&mut self, data: &crate::asset::MeshData) -> AbyssResult<u64> {
        // The registry has to be mutated while the world is borrowed, which `self` will not allow.
        // Taking it out for the duration keeps the two borrows disjoint; putting it back is
        // unconditional, including on the error path, so a rejected mesh loses nothing.
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result = self.try_bevy_world_mut().and_then(|world| registry.create_mesh(world, data));
        self.asset_registry = registry;
        result
    }

    /// Replaces a mesh made by code with other vertex data, whole, under the same id; see
    /// [`crate::asset::AssetRegistry::update_mesh`].
    pub fn update_mesh(&mut self, id: u64, data: &crate::asset::MeshData) -> AbyssResult<()> {
        // Taken out and put back unconditionally, as `create_mesh` does.
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result =
            self.try_bevy_world_mut().and_then(|world| registry.update_mesh(world, id, data));
        self.asset_registry = registry;
        result
    }

    /// How many times a mesh's data has been replaced since it was made; see
    /// [`crate::asset::AssetRegistry::mesh_revision`].
    pub fn mesh_revision(&self, id: u64) -> u32 {
        self.asset_registry.mesh_revision(id)
    }

    /// Starts loading an image from a file, relative to the asset root.
    ///
    /// Returns immediately with the id the image will be known by; ask
    /// [`asset_state`](Self::asset_state) whether it has arrived. See [`crate::asset`].
    pub fn load_image(&mut self, path: &str) -> AbyssResult<u64> {
        self.load_image_with(path, crate::import::ImportSettings::NOTHING_SAID)
    }

    /// Starts loading an image, read the way its own file says it should be read.
    ///
    /// See [`crate::import`] for why the settings belong to the file rather than to this call.
    pub fn load_image_with(
        &mut self,
        path: &str,
        settings: crate::import::ImportSettings,
    ) -> AbyssResult<u64> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result = self
            .try_bevy_world_mut()
            .and_then(|world| registry.load_image_with(world, path, settings));
        self.asset_registry = registry;
        result
    }

    /// Says how the project's image at `path` is read where it is read from its source; see
    /// [`crate::asset::AssetRegistry::use_image_settings`].
    pub fn use_image_settings(
        &mut self,
        path: &str,
        settings: crate::import::ImportSettings,
    ) -> AbyssResult<()> {
        self.asset_registry.use_image_settings(path, settings)
    }

    /// Says that the image at `path` has been imported into `artifact`, so every load of the path
    /// reads the import, and the image already loaded from it is the import from now on; see
    /// [`crate::asset::AssetRegistry::use_imported`].
    pub fn use_imported(
        &mut self,
        path: &str,
        artifact: &std::path::Path,
        settings: crate::import::ImportSettings,
    ) -> AbyssResult<()> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result = self
            .try_bevy_world_mut()
            .and_then(|world| registry.use_imported(world, path, artifact, settings));
        self.asset_registry = registry;
        result
    }

    /// Says that the model at `path` has been imported into `artifact`, so every mesh of it is read
    /// out of the import, and each already loaded is too, in place; see
    /// [`crate::asset::AssetRegistry::use_imported_model`].
    pub fn use_imported_model(
        &mut self,
        path: &str,
        artifact: &std::path::Path,
    ) -> AbyssResult<()> {
        self.try_bevy_world_mut()?;
        self.asset_registry.use_imported_model(path, artifact)
    }

    /// How far along the load of an asset is.
    pub fn asset_state(&self, id: u64) -> AbyssResult<crate::asset::AssetState> {
        self.asset_registry.state(self.try_bevy_world()?, id)
    }

    /// What file an image id was loaded from.
    pub fn asset_path(&self, id: u64) -> AbyssResult<&str> {
        self.asset_registry.asset_path(id)
    }

    /// Starts loading a mesh from a file and returns the id it will be known by.
    ///
    /// The path names a primitive inside a container — `models/pyramid.gltf#Mesh0/Primitive0` —
    /// because a glTF file does not contain *a* mesh. See
    /// [`crate::asset::AssetRegistry::load_mesh`].
    pub fn load_mesh(&mut self, path: &str) -> AbyssResult<u64> {
        self.load_mesh_with(path, crate::import::ImportSettings::NOTHING_SAID)
    }

    /// Starts loading a mesh, read the way its own file says it should be read.
    ///
    /// The setting a model has today is the axis conversion. See [`crate::import`].
    pub fn load_mesh_with(
        &mut self,
        path: &str,
        settings: crate::import::ImportSettings,
    ) -> AbyssResult<u64> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result = self
            .try_bevy_world_mut()
            .and_then(|world| registry.load_mesh_with(world, path, settings));
        self.asset_registry = registry;
        result
    }

    /// Starts loading a model's clip — `models/fox.gltf#Walk` — and gives the id it is known by. See
    /// [`crate::asset::AssetRegistry::load_clip`].
    pub fn load_clip(&mut self, path: &str) -> AbyssResult<u64> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result = self.try_bevy_world_mut().and_then(|world| registry.load_clip(world, path));
        self.asset_registry = registry;
        result
    }

    /// Starts loading the sound clip at `path` and gives the id it is known by. See
    /// [`crate::asset::AssetRegistry::load_audio`].
    pub fn load_audio(&mut self, path: &str) -> AbyssResult<u64> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result = self.try_bevy_world_mut().and_then(|world| registry.load_audio(world, path));
        self.asset_registry = registry;
        result
    }

    /// Says what the project's clip at `path` is played with; see
    /// [`crate::asset::AssetRegistry::use_audio_settings`].
    pub fn use_audio_settings(
        &mut self,
        path: &str,
        settings: crate::audio::AudioSettings,
    ) -> AbyssResult<()> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result = self
            .try_bevy_world_mut()
            .and_then(|world| registry.use_audio_settings(world, path, settings));
        self.asset_registry = registry;
        result
    }

    /// Asks for the clip `clip` names to be played from `place`, and says the sound it will be; see
    /// [`crate::audio`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] for an id that names no clip, and
    /// [`AbyssError::AssetsNotEnabled`] for a world with no sound.
    pub fn play_audio(
        &mut self,
        clip: u64,
        place: crate::audio::Place,
        options: crate::audio::PlayOptions,
    ) -> AbyssResult<crate::audio::Sound> {
        let handle = self.asset_registry.audio(clip)?;
        let world = self.try_bevy_world_mut()?;
        if let crate::audio::Place::On(entity) = place
            && world.get_entity(entity).is_err()
        {
            return Err(AbyssError::EntityNotFound(entity.to_bits()));
        }
        let requests = world
            .get_resource::<crate::audio::AudioRequests>()
            .ok_or(AbyssError::AssetsNotEnabled)?;
        Ok(requests.play(crate::audio::ClipRef::Handle(handle), place, options))
    }

    /// Asks a sound to stop, pause, resume or change; one that is over is asked nothing.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] for a world with no sound.
    pub fn control_audio(
        &mut self,
        sound: crate::audio::Sound,
        control: crate::audio::Control,
    ) -> AbyssResult<()> {
        let world = self.try_bevy_world_mut()?;
        world
            .get_resource::<crate::audio::AudioRequests>()
            .ok_or(AbyssError::AssetsNotEnabled)?
            .control(sound, control);
        Ok(())
    }

    /// How long a clip plays and how it is kept, once it has landed: `None` while it is on its way,
    /// and a kept load type of `None` for one that could not be read.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] for an id that names no clip.
    pub fn audio_info(
        &mut self,
        clip: u64,
    ) -> AbyssResult<Option<(f64, Option<crate::audio::AudioLoadType>)>> {
        let handle = self.asset_registry.audio(clip)?;
        let world = self.try_bevy_world_mut()?;
        Ok(world
            .get_resource::<bevy_asset::Assets<crate::audio::AudioClip>>()
            .and_then(|clips| clips.get(&handle))
            .map(|landed| (landed.duration(), landed.kept())))
    }

    /// Says the project's clip at `path` is read from its import at `artifact`, in place of its
    /// file, or from its file again for none; see [`crate::asset::AssetRegistry::use_imported_audio`].
    ///
    pub fn use_imported_audio(
        &mut self,
        path: &str,
        artifact: Option<&std::path::Path>,
    ) -> AbyssResult<()> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result = self
            .try_bevy_world_mut()
            .and_then(|world| registry.use_imported_audio(world, path, artifact));
        self.asset_registry = registry;
        result
    }

    /// Says the localized asset at `path` shows `file` from now on, or its default for `None`,
    /// and has what is loaded of it show it, in place; see
    /// [`crate::asset::AssetRegistry::use_localized`].
    pub fn use_localized(&mut self, path: &str, file: Option<&str>) -> AbyssResult<()> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result =
            self.try_bevy_world_mut().and_then(|world| registry.use_localized(world, path, file));
        self.asset_registry = registry;
        result
    }

    /// Asks the source on `entity` to play, what it was playing stopped, and says the sound it will
    /// be; see [`crate::audio::AudioSource`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and
    /// [`AbyssError::AssetsNotEnabled`] for a world with no sound.
    pub fn play_source(&mut self, entity: u64) -> AbyssResult<crate::audio::Sound> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let world = self.try_bevy_world_mut()?;
        let requests = world
            .get_resource::<crate::audio::AudioRequests>()
            .ok_or(AbyssError::AssetsNotEnabled)?;
        Ok(requests.play_source(target))
    }

    /// The sound the source on `entity` plays, or played last; none for one that has played none,
    /// and in a world with no sound.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity.
    pub fn sound_of(&mut self, entity: u64) -> AbyssResult<crate::audio::Sound> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        Ok(self
            .try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_resource::<crate::audio::AudioRequests>())
            .map_or_else(Default::default, |requests| requests.sound_of(target)))
    }

    /// Asks the emitter on `entity` to play, stop or emit on the next frame the game plays; see
    /// [`crate::particles`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and
    /// [`AbyssError::AssetsNotEnabled`] for a world with no particles.
    pub fn ask_particles(
        &mut self,
        entity: u64,
        request: crate::particles::ParticleRequest,
    ) -> AbyssResult<()> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let world = self.try_bevy_world_mut()?;
        let requests = world
            .get_resource::<crate::particles::ParticleRequests>()
            .ok_or(AbyssError::AssetsNotEnabled)?;
        requests.ask(target, request);
        Ok(())
    }

    /// How the emitter on `entity` was as of the last frame: none out and not playing for one the
    /// engine has not moved, and in a world with no particles.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity.
    pub fn particle_state(&mut self, entity: u64) -> AbyssResult<crate::particles::ParticleState> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        Ok(self
            .try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_resource::<crate::particles::ParticleRequests>())
            .map_or_else(Default::default, |requests| requests.state_of(target)))
    }

    /// Has the editor play the emitters on and under `picked` while the game is edited, held where
    /// they are while `paused`: from their start as what is picked changes, and none for none. Not
    /// in a world with no particles. See `crate::particles::ParticlePreview`.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity.
    pub fn preview_particles(&mut self, picked: &[u64], paused: bool) -> AbyssResult<()> {
        let picked = picked
            .iter()
            .map(|&bits| Entity::try_from_bits(bits).ok_or(AbyssError::MalformedEntityId(bits)))
            .collect::<AbyssResult<Vec<_>>>()?;
        if let Some(mut preview) = self
            .try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_resource_mut::<crate::particles::ParticlePreview>())
        {
            preview.show(picked, paused);
        }
        Ok(())
    }

    /// Starts what the editor plays again from nothing on the next frame; see
    /// [`preview_particles`](Self::preview_particles). Nothing in a world with no particles.
    pub fn restart_particle_preview(&mut self) {
        if let Some(mut preview) = self
            .try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_resource_mut::<crate::particles::ParticlePreview>())
        {
            preview.restart();
        }
    }

    /// How what the editor plays was on the last frame: nothing, in a world with no particles; see
    /// [`preview_particles`](Self::preview_particles).
    pub fn particle_preview(&mut self) -> crate::particles::PreviewState {
        self.try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_resource::<crate::particles::ParticlePreview>())
            .map(crate::particles::ParticlePreview::state)
            .unwrap_or_default()
    }

    /// The particles of the emitter on `entity` as of the last frame, in the world: none for one with
    /// none out, and in a world with no particles. See `crate::particles::ParticleView`.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity.
    pub fn particles_of(
        &mut self,
        entity: u64,
    ) -> AbyssResult<Vec<crate::particles::ParticleView>> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let Ok(world) = self.try_bevy_world_mut() else {
            return Ok(Vec::new());
        };
        let Some(run) = world
            .get_resource::<crate::particles::simulate::ParticleRuns>()
            .and_then(|runs| runs.get(target))
        else {
            return Ok(Vec::new());
        };

        let space = world
            .get::<crate::particles::ParticleEmitter>(target)
            .map_or(crate::particles::ParticleSpace::World, |emitter| emitter.simulation_space);
        let world_from_local = world
            .get::<bevy_transform::components::GlobalTransform>(target)
            .map_or(bevy_math::Affine3A::IDENTITY, |transform| transform.affine());
        Ok(run
            .particles
            .iter()
            .map(|particle| {
                let (position, velocity) = match space {
                    crate::particles::ParticleSpace::World => (particle.position, particle.moving),
                    crate::particles::ParticleSpace::Local => (
                        world_from_local.transform_point3(particle.position),
                        world_from_local.transform_vector3(particle.moving),
                    ),
                };
                crate::particles::ParticleView {
                    position: position.to_array(),
                    velocity: velocity.to_array(),
                    age: particle.age,
                    lifetime: particle.lifetime,
                    size: particle.size.to_array(),
                    color: particle.color.to_array(),
                }
            })
            .collect())
    }

    /// Lets go of every point the Trail on `entity` has left: its ribbon begins again from where its
    /// entity is, as one moved far at once wants. See [`crate::trail`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and
    /// [`AbyssError::AssetsNotEnabled`] for a world with no Trails.
    pub fn clear_trail(&mut self, entity: u64) -> AbyssResult<()> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        self.trail_runs()?.clear(target);
        Ok(())
    }

    /// Has the Trail on `entity` leave a point at `position`, in the world, now: its newest, lasting
    /// as each it leaves does.
    ///
    /// # Errors
    ///
    /// As [`clear_trail`](Self::clear_trail).
    pub fn add_trail_point(&mut self, entity: u64, position: [f32; 3]) -> AbyssResult<()> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        self.trail_runs()?.add_point(target, bevy_math::Vec3::from_array(position));
        Ok(())
    }

    /// The points the Trail on `entity` has left, the oldest first, in the world: none for one that has
    /// left none, and in a world with no Trails.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity.
    pub fn trail_points(&mut self, entity: u64) -> AbyssResult<Vec<bevy_math::Vec3>> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        Ok(self.trail_runs().map(|runs| runs.points(target)).unwrap_or_default())
    }

    /// Has the Trail on `entity` leave points as it moves, or stop; nothing for an entity with none.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity.
    pub fn set_trail_emitting(&mut self, entity: u64, emitting: bool) -> AbyssResult<()> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        if let Ok(world) = self.try_bevy_world_mut()
            && let Some(mut trail) = world.get_mut::<crate::trail::Trail>(target)
            && trail.emitting != emitting
        {
            trail.emitting = emitting;
        }
        Ok(())
    }

    /// Whether the Trail on `entity` leaves points as it moves: false for an entity with none.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity.
    pub fn trail_emitting(&self, entity: u64) -> AbyssResult<bool> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        Ok(self
            .try_bevy_world()
            .ok()
            .and_then(|world| world.get::<crate::trail::Trail>(target))
            .is_some_and(|trail| trail.emitting))
    }

    /// Gives the Line on `entity` the points `points`, in its entity's space or the world's as it
    /// says; see [`crate::line`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, [`AbyssError::EntityNotFound`]
    /// for an entity that is gone, and [`AbyssError::ComponentNotPresent`] for one with no Line.
    pub fn set_line_points(&mut self, entity: u64, points: &[[f32; 3]]) -> AbyssResult<()> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let points: Vec<bevy_math::Vec3> =
            points.iter().map(|&point| bevy_math::Vec3::from_array(point)).collect();
        crate::line::set_points(self.try_bevy_world_mut()?, target, &points)
    }

    /// Moves the Line on `entity`'s point `index` to `point`.
    ///
    /// # Errors
    ///
    /// [`AbyssError::LinePointOutOfRange`] for an index past its last point, and those of
    /// [`set_line_points`](Self::set_line_points).
    pub fn set_line_point(&mut self, entity: u64, index: u32, point: [f32; 3]) -> AbyssResult<()> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        crate::line::set_point(
            self.try_bevy_world_mut()?,
            target,
            index,
            bevy_math::Vec3::from_array(point),
        )
    }

    /// The points of the Line on `entity`, in its entity's space or the world's as it says: none for an
    /// entity with no Line.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity.
    pub fn line_points(&self, entity: u64) -> AbyssResult<Vec<[f32; 3]>> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        Ok(self
            .try_bevy_world()
            .ok()
            .and_then(|world| world.get::<crate::line::Line>(target))
            .map(|line| line.points.iter().map(|point| point.to_array()).collect())
            .unwrap_or_default())
    }

    /// Puts each of `cells` in its cell of the Tilemap on `entity`, writing its tiles' text once;
    /// see [`crate::tilemap`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::tilemap::set_tiles`] refuses.
    pub fn set_tiles(
        &mut self,
        entity: u64,
        cells: &[crate::tilemap::TileCell],
    ) -> AbyssResult<()> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let cells: Vec<_> = cells.iter().map(crate::tilemap::TileCell::placed).collect();
        crate::tilemap::set_tiles(self.try_bevy_world_mut()?, target, &cells)
    }

    /// Fills the cells of the Tilemap on `entity` joined to `cell`'s cell holding what it holds with
    /// what `cell` says, or empties them: how many changed.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::tilemap::fill_tiles`] refuses.
    pub fn fill_tiles(&mut self, entity: u64, cell: crate::tilemap::TileCell) -> AbyssResult<u32> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let (at, tile) = cell.placed();
        crate::tilemap::fill_tiles(self.try_bevy_world_mut()?, target, at, tile)
    }

    /// The outline of the Tilemap on `entity` as Physics 2D meets it, and its version; see
    /// [`crate::tilemap::outlines`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::tilemap::outlines`] refuses.
    pub fn tilemap_outlines(
        &mut self,
        entity: u64,
    ) -> AbyssResult<(u64, Vec<crate::tilemap::TileOutline>)> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        crate::tilemap::outlines(self.try_bevy_world_mut()?, target)
    }

    /// How lit the world's point `point` is by its 2D lights, linear: what multiplies what is drawn
    /// there, one as drawn; see [`crate::light2d::light_at`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidLight`] for a point that is not one.
    pub fn light_2d_at(&mut self, point: [f32; 2]) -> AbyssResult<[f32; 3]> {
        if !point.iter().all(|number| number.is_finite()) {
            return Err(AbyssError::InvalidLight("a point that is not one".into()));
        }
        let lit = crate::light2d::light_at(
            self.try_bevy_world_mut()?,
            bevy_math::Vec2::from_array(point),
        );
        Ok([lit.red, lit.green, lit.blue])
    }

    /// Shakes the camera on `camera` as far as `strength` units at most, fading over `seconds`;
    /// see [`crate::camera_follow::shake`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::camera_follow::shake`] refuses.
    pub fn shake_camera(&mut self, camera: u64, strength: f32, seconds: f32) -> AbyssResult<()> {
        let target = Entity::try_from_bits(camera).ok_or(AbyssError::MalformedEntityId(camera))?;
        crate::camera_follow::shake(self.try_bevy_world_mut()?, target, strength, seconds)
    }

    /// The point of the world on the XY plane under `at`, in logical pixels from the top left of
    /// where the camera on `camera` draws, through a Pixel Perfect Camera's enlargement; `None` where
    /// it sees none there. See [`crate::pixel_camera::screen_to_world`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and
    /// [`AbyssError::InvalidProjection`] for a point that is not one.
    pub fn screen_to_world(&mut self, camera: u64, at: [f32; 2]) -> AbyssResult<Option<[f32; 2]>> {
        let target = Entity::try_from_bits(camera).ok_or(AbyssError::MalformedEntityId(camera))?;
        if !at.iter().all(|number| number.is_finite()) {
            return Err(AbyssError::InvalidProjection(
                "a point of the screen that is not one".into(),
            ));
        }
        Ok(crate::pixel_camera::screen_to_world(
            self.try_bevy_world_mut()?,
            target,
            bevy_math::Vec2::from_array(at),
        )
        .map(|found| found.to_array()))
    }

    /// The ray the camera on `camera` sees along through `at`, logical pixels from the top left of
    /// where it draws, as where it starts and the way it goes; `None` where it sees nothing
    /// through it. See [`crate::pixel_camera::screen_ray`].
    ///
    /// # Errors
    ///
    /// As [`screen_to_world`](Self::screen_to_world) says.
    pub fn screen_ray(
        &mut self,
        camera: u64,
        at: [f32; 2],
    ) -> AbyssResult<Option<([f32; 3], [f32; 3])>> {
        let target = Entity::try_from_bits(camera).ok_or(AbyssError::MalformedEntityId(camera))?;
        if !at.iter().all(|number| number.is_finite()) {
            return Err(AbyssError::InvalidProjection(
                "a point of the screen that is not one".into(),
            ));
        }
        Ok(crate::pixel_camera::screen_ray(
            self.try_bevy_world_mut()?,
            target,
            bevy_math::Vec2::from_array(at),
        )
        .map(|(origin, direction)| (origin.to_array(), direction.to_array())))
    }

    /// Where the world's `point` is drawn, in logical pixels from the top left of where the camera
    /// on `camera` draws, through a Pixel Perfect Camera's enlargement; `None` where it does not
    /// see it. See [`crate::pixel_camera::world_to_screen`].
    ///
    /// # Errors
    ///
    /// As [`screen_to_world`](Self::screen_to_world) says.
    pub fn world_to_screen(
        &mut self,
        camera: u64,
        point: [f32; 3],
    ) -> AbyssResult<Option<[f32; 2]>> {
        let target = Entity::try_from_bits(camera).ok_or(AbyssError::MalformedEntityId(camera))?;
        if !point.iter().all(|number| number.is_finite()) {
            return Err(AbyssError::InvalidProjection(
                "a point of the world that is not one".into(),
            ));
        }
        Ok(crate::pixel_camera::world_to_screen(
            self.try_bevy_world_mut()?,
            target,
            bevy_math::Vec3::from_array(point),
        )
        .map(|found| found.to_array()))
    }

    /// The version of the outline of the Tilemap on `entity`, which changes only as the outline is
    /// made again; see [`crate::tilemap::outline_version`].
    ///
    /// # Errors
    ///
    /// As [`tilemap_outlines`](Self::tilemap_outlines) says.
    pub fn tilemap_outline_version(&mut self, entity: u64) -> AbyssResult<u64> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        crate::tilemap::outline_version(self.try_bevy_world_mut()?, target)
    }

    /// What the cell at `x`, `y` of the Tilemap on `entity` holds: a slice of zero for none.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::tilemap::tile_at`] refuses.
    pub fn tile_at(&self, entity: u64, x: i32, y: i32) -> AbyssResult<crate::tilemap::TileCell> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let cell = bevy_math::IVec2::new(x, y);
        let tile = crate::tilemap::tile_at(self.try_bevy_world()?, target, cell)?;
        Ok(crate::tilemap::TileCell::of(cell, tile))
    }

    /// Every cell of the Tilemap on `entity` holding a tile, and what it holds.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::tilemap::tiles_of`] refuses.
    pub fn tiles(&self, entity: u64) -> AbyssResult<Vec<crate::tilemap::TileCell>> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let tiles = crate::tilemap::tiles_of(self.try_bevy_world()?, target)?;
        Ok(tiles
            .into_iter()
            .map(|(cell, tile)| crate::tilemap::TileCell::of(cell, Some(tile)))
            .collect())
    }

    /// Takes every tile off the Tilemap on `entity`.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::tilemap::clear_tiles`] refuses.
    pub fn clear_tiles(&mut self, entity: u64) -> AbyssResult<()> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        crate::tilemap::clear_tiles(self.try_bevy_world_mut()?, target)
    }

    /// How wide and tall a tile of the Tilemap on `entity` is, in units: its Tile Size, or its tile
    /// set's own; see [`crate::tilemap::cell_size`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::tilemap::tile_size_of`] refuses.
    pub fn tilemap_tile_size(&self, entity: u64) -> AbyssResult<[f32; 2]> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        Ok(crate::tilemap::tile_size_of(self.try_bevy_world()?, target)?.to_array())
    }

    /// The cell of the Tilemap on `entity` the world's point `point` is over.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::tilemap::cell_at`] refuses.
    pub fn tilemap_cell_at(&self, entity: u64, point: [f32; 3]) -> AbyssResult<[i32; 2]> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let point = bevy_math::Vec3::from_array(point);
        Ok(crate::tilemap::cell_at(self.try_bevy_world()?, target, point)?.to_array())
    }

    /// Gives the Tilemap on `entity` the image `image` as its tile set, 0 for none.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::tilemap::set_tileset`] refuses.
    pub fn set_tileset(&mut self, entity: u64, image: u64) -> AbyssResult<()> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let registry = core::mem::take(&mut self.asset_registry);
        let set = self
            .try_bevy_world_mut()
            .and_then(|world| crate::tilemap::set_tileset(world, &registry, target, image));
        self.asset_registry = registry;
        set
    }

    /// The image the Tilemap on `entity` takes its tiles from: 0 for none, and for one the engine
    /// neither made nor read.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::tilemap::tileset_of`] refuses.
    pub fn tileset_of(&self, entity: u64) -> AbyssResult<u64> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        crate::tilemap::tileset_of(self.try_bevy_world()?, &self.asset_registry, target)
    }

    /// The identity of the slice called `name` of the tile set of the Tilemap on `entity`.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity, and what
    /// [`crate::tilemap::slice_named`] refuses.
    pub fn tileset_slice_named(&self, entity: u64, name: &str) -> AbyssResult<u64> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        crate::tilemap::slice_named(self.try_bevy_world()?, &self.asset_registry, target, name)
    }

    /// What every Trail has left, to change.
    fn trail_runs(
        &mut self,
    ) -> AbyssResult<bevy_ecs::change_detection::Mut<'_, crate::trail::TrailRuns>> {
        self.try_bevy_world_mut()?
            .get_resource_mut::<crate::trail::TrailRuns>()
            .ok_or(AbyssError::AssetsNotEnabled)
    }

    /// Registers a provider of particle colliders, in place of one with the same id; see
    /// `crate::particles::colliders`. Nothing in a world with no particles, which nothing meets in.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidParticleColliders`] for a version other than the engine's and for an
    /// empty id.
    ///
    /// # Safety
    ///
    /// `cast` must be callable with `context` from the engine's thread until the provider is
    /// unregistered or another takes its place.
    pub unsafe fn register_particle_colliders(
        &mut self,
        id: &str,
        name: &str,
        flat: bool,
        version: u32,
        cast: crate::particles::colliders::ParticleCastFn,
        context: *mut std::ffi::c_void,
    ) -> AbyssResult<()> {
        match self
            .try_bevy_world_mut()?
            .get_resource_mut::<crate::particles::colliders::ParticleColliders>()
        {
            // SAFETY: forwarded to the caller's obligation.
            Some(mut colliders) => unsafe {
                colliders.register(id, name, flat, version, cast, context)
            },
            None if version != crate::particles::colliders::PARTICLE_COLLIDERS_VERSION => {
                Err(AbyssError::InvalidParticleColliders(format!("version {version}")))
            }
            None => Ok(()),
        }
    }

    /// Unregisters the provider of particle colliders `id`: whether there was one. None in a world
    /// with no particles.
    pub fn unregister_particle_colliders(&mut self, id: &str) -> bool {
        self.try_bevy_world_mut()
            .ok()
            .and_then(|world| {
                world.get_resource_mut::<crate::particles::colliders::ParticleColliders>()
            })
            .is_some_and(|mut colliders| colliders.unregister(id))
    }

    /// The providers of particle colliders registered, as JSON: an array of `{"id", "name",
    /// "flat"}`, in the order they were.
    pub fn particle_colliders_json(&mut self) -> String {
        let listed: Vec<serde_json::Value> = self
            .try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_resource::<crate::particles::colliders::ParticleColliders>())
            .map(|colliders| {
                colliders
                    .providers()
                    .iter()
                    .map(|provider| {
                        serde_json::json!({ "id": provider.id, "name": provider.name, "flat": provider.flat })
                    })
                    .collect()
            })
            .unwrap_or_default();
        serde_json::Value::Array(listed).to_string()
    }

    /// The sub-emitters of the emitter on `entity`, as JSON: an array of `{"entity", "trigger"}`,
    /// in the order they are under it — each emitter under it with a Sub Emitter module whose
    /// nearest emitter above is it, as the engine fires them. Empty where it carries none.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits no entity has.
    pub fn sub_emitters_json(&mut self, entity: u64) -> AbyssResult<String> {
        use crate::particles::ParticleEmitter;

        /// Each emitter under `at`, down to the first on each way, that is a sub-emitter.
        fn gather(world: &bevy_ecs::world::World, at: Entity, found: &mut Vec<serde_json::Value>) {
            let Some(children) = world.get::<bevy_ecs::hierarchy::Children>(at) else {
                return;
            };
            for &child in children.iter() {
                match world.get::<ParticleEmitter>(child) {
                    Some(emitter) => {
                        if let Some(sub) = &emitter.sub_emitter {
                            let trigger = format!("{:?}", sub.trigger);
                            found.push(serde_json::json!({ "entity": child.to_bits(), "trigger": trigger }));
                        }
                    }
                    None => gather(world, child, found),
                }
            }
        }

        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let mut found = Vec::new();
        if let Ok(world) = self.try_bevy_world_mut()
            && world.get::<ParticleEmitter>(target).is_some()
        {
            gather(world, target, &mut found);
        }
        Ok(serde_json::Value::Array(found).to_string())
    }

    /// What the editor's Help ▸ About says of the engine, as JSON; see [`crate::render::about`].
    pub fn about_json(&self) -> String {
        crate::render::about(self.bevy_world())
    }

    /// Mutes every sound a game plays, or lifts the mute: the editor's Mute Audio. Nothing in a world
    /// with no sound.
    pub fn mute_audio(&mut self, muted: bool) {
        if let Some(requests) = self
            .try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_resource::<crate::audio::AudioRequests>())
        {
            requests.set_muted(muted);
        }
    }

    /// Whether every sound a game plays is muted; see [`mute_audio`](Self::mute_audio). Not in a
    /// world with no sound.
    pub fn audio_muted(&mut self) -> bool {
        self.try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_resource::<crate::audio::AudioRequests>())
            .is_some_and(crate::audio::AudioRequests::muted)
    }

    /// Sorts sprites by the project's sorting layers `json` says — `settings/sorting.json` — from
    /// the next frame drawn; see [`crate::sprite::SortingLayers`]. Kept in a world with no sprites,
    /// for a game's code to find a layer in by its name.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidSortingLayers`] for a list that cannot be read or used, saying why; the
    /// list the world had is kept.
    pub fn use_sorting_layers(&mut self, json: &str) -> AbyssResult<()> {
        let layers = crate::sprite::SortingLayers::parse(json)?;
        self.try_bevy_world_mut()?.insert_resource(layers);
        Ok(())
    }

    /// Gives the world the slices of the image at `path` — a sprite sheet, as its sidecar keeps it —
    /// or takes them away with none: every sprite drawing one moved to where its slice now is; see
    /// [`crate::sprite::sheet::use_sheet`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidSpriteSheet`] for slices that cannot be read, saying why, the slices the
    /// world had kept; [`AbyssError::AssetsNotEnabled`] for a world with no assets.
    pub fn use_sprite_sheet(&mut self, path: &str, json: Option<&str>) -> AbyssResult<()> {
        crate::asset::validate_path(path)?;
        crate::sprite::sheet::use_sheet(self.try_bevy_world_mut()?, path, json)
    }

    /// The identity of the sorting layer called `name` in the project's list, if there is one.
    pub fn sorting_layer_named(&mut self, name: &str) -> Option<u32> {
        self.try_bevy_world_mut()
            .ok()?
            .get_resource::<crate::sprite::SortingLayers>()
            .and_then(|layers| layers.named(name))
    }

    /// Plays the project's mix `json` says — `settings/audio.json` — from the next frame, what a
    /// game's code changed in it forgotten; see [`crate::audio::bus`]. Nothing in a world with no
    /// sound.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAudio`] for a mix that cannot be read or used, saying why.
    pub fn use_audio_mix(&mut self, json: &str) -> AbyssResult<()> {
        let layout = crate::audio::bus::BusLayout::parse(json)?;
        if let Ok(world) = self.try_bevy_world_mut()
            && let Some(requests) = world.get_resource::<crate::audio::AudioRequests>()
        {
            requests.use_mix(layout);
        }
        Ok(())
    }

    /// The bus called `name` in the project's mix, if there is one; none in a world with no sound.
    pub fn audio_bus_named(&mut self, name: &str) -> Option<u64> {
        self.try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_resource::<crate::audio::AudioRequests>())
            .and_then(|requests| requests.bus_named(name))
    }

    /// Asks a bus of the mix to change until play ends: a game's code's volume or mute. Nothing in a
    /// world with no sound.
    pub fn change_audio_bus(&mut self, bus: u64, change: crate::audio::bus::BusChange) {
        if let Some(requests) = self
            .try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_resource::<crate::audio::AudioRequests>())
        {
            requests.change_bus(bus, change);
        }
    }

    /// Each bus's loudest sample of each channel since this was last asked, as it leaves its fader:
    /// what the editor's meters show. None in a world with no sound.
    pub fn audio_bus_levels(&mut self) -> Vec<(u64, [f32; 2])> {
        self.try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_non_send::<crate::audio::AudioOutput>())
            .map(crate::audio::AudioOutput::levels)
            .unwrap_or_default()
    }

    /// How many seconds into its clip a sound is, playing or paused; zero for one that has not
    /// started or is over, and in a world with no sound.
    pub fn sound_position(&mut self, sound: crate::audio::Sound) -> f64 {
        // A sound stopped is kept a frame longer, where it was.
        if !matches!(
            self.sound_state(sound),
            crate::audio::SoundState::Playing | crate::audio::SoundState::Paused
        ) {
            return 0.0;
        }
        self.try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_non_send::<crate::audio::AudioOutput>())
            .and_then(|output| output.position(sound))
            .unwrap_or(0.0)
    }

    /// How far along a sound is; stopped in a world with no sound.
    pub fn sound_state(&mut self, sound: crate::audio::Sound) -> crate::audio::SoundState {
        self.try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_resource::<crate::audio::AudioRequests>())
            .map_or_else(Default::default, |requests| requests.state(sound))
    }

    /// Plays clip `clip` on the animator `entity`, faded in over `fade` seconds — at once for zero —
    /// looping or once as `looped` says, or as the clip's own setting says for none. See
    /// [`crate::animation::play`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`] for an entity that is not
    /// there, an id error for a clip id that names none, and [`AbyssError::InvalidAnimation`] for a
    /// fade that is not a time.
    pub fn play_clip(
        &mut self,
        entity: u64,
        clip: u64,
        fade: f32,
        looped: Option<bool>,
    ) -> AbyssResult<()> {
        self.play_action(entity, clip, fade, looped, 0, 0).map(|_| ())
    }

    /// Plays clip `clip` on the animator `entity` as [`play_clip`](Self::play_clip) does, as an
    /// action: on the layer `layer` names — by [`crate::animation::layer_key`] of its name, 0 for
    /// the first — of an animator a controller runs, at `priority`; and gives the action's id. On a
    /// layer that adds, the clip relative to its first frame plays. See
    /// [`crate::animation::play_action`].
    ///
    /// # Errors
    ///
    /// As [`play_clip`](Self::play_clip).
    pub fn play_action(
        &mut self,
        entity: u64,
        clip: u64,
        fade: f32,
        looped: Option<bool>,
        layer: u64,
        priority: i32,
    ) -> AbyssResult<u64> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let handle = self.asset_registry.clip(clip)?;
        let fade = crate::animation::fade(fade)?;
        // Which layers add is not known until the controller is read: any but the first may.
        let relative = if layer == 0 {
            None
        } else {
            let mut registry = core::mem::take(&mut self.asset_registry);
            let relative = self
                .try_bevy_world_mut()
                .and_then(|world| registry.relative_clip(world, clip))
                .and_then(|relative| registry.clip(relative));
            self.asset_registry = registry;
            Some(relative?)
        };
        let on = crate::animation::ActionOn { layer, priority, relative };
        crate::animation::play_action(
            self.try_bevy_world_mut()?,
            target,
            clip,
            &handle,
            fade,
            looped,
            on,
        )
    }

    /// How the action `action` played on the animator `entity` is getting on, or how it ended. See
    /// [`crate::animation::action_state`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`] for an entity that is not
    /// there.
    pub fn action_state(
        &self,
        entity: u64,
        action: u64,
    ) -> AbyssResult<crate::animation::ActionState> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        crate::animation::action_state(self.try_bevy_world()?, target, action)
    }

    /// Has the layer `layer` names — by [`crate::animation::layer_key`] of its name — of the
    /// animator `entity` weigh `weight`, going there over `fade` seconds. See
    /// [`crate::animation::set_layer_weight`].
    ///
    /// # Errors
    ///
    /// As [`play_clip`](Self::play_clip), and [`AbyssError::InvalidAnimation`] for a weight that
    /// is not a number, and an animator no controller runs.
    pub fn set_layer_weight(
        &mut self,
        entity: u64,
        layer: u64,
        weight: f32,
        fade: f32,
    ) -> AbyssResult<()> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let fade = crate::animation::fade(fade)?;
        crate::animation::set_layer_weight(self.try_bevy_world_mut()?, target, layer, weight, fade)
    }

    /// The events clips fired on the last frame, in the order they fired. See
    /// [`crate::animation::ClipEvents`].
    pub fn fired_events(&self) -> Vec<crate::animation::FiredEvent> {
        self.try_bevy_world()
            .ok()
            .and_then(|world| world.get_resource::<crate::animation::ClipEvents>())
            .map_or_else(Vec::new, |events| events.fired().to_vec())
    }

    /// The events on the clip `clip`, as JSON: `[{"time": seconds, "type": name, "fields": {..}}]`,
    /// in the order of their times; an empty list until it has landed.
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetNotFound`] or what the registry says of an id that names no clip.
    pub fn clip_events(&self, clip: u64) -> AbyssResult<String> {
        let events = self.asset_registry.clip_events(clip)?;
        let mut text = String::from("[");
        for (at, event) in events.iter().enumerate() {
            if at > 0 {
                text.push(',');
            }
            text.push_str(&format!(
                "{{\"time\":{},\"type\":{},\"fields\":{}}}",
                event.time,
                serde_json::json!(event.kind),
                event.fields
            ));
        }
        text.push(']');
        Ok(text)
    }

    /// Holds the animator `entity` `time` seconds into the clip `clip`, paused. See
    /// [`crate::animation::pose`].
    ///
    /// # Errors
    ///
    /// As [`play_clip`](Self::play_clip), and [`AbyssError::InvalidAnimation`] for a time that is
    /// not one.
    pub fn pose_clip(&mut self, entity: u64, clip: u64, time: f32) -> AbyssResult<()> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let handle = self.asset_registry.clip(clip)?;
        crate::animation::pose(self.try_bevy_world_mut()?, target, clip, &handle, time)
    }

    /// What a curve writing `field` — `BackgroundColor.a`, `Node.width` — would start from on
    /// `entity`, and the unit of a length: what is shown, the copy a UI document's canvas draws for
    /// an element of the draft among it. None where it carries no such component. See
    /// [`crate::animation::values`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for an id that is not one, and
    /// [`AbyssError::InvalidAnimation`] for a field a curve cannot write, saying why.
    pub fn curve_value(
        &self,
        entity: u64,
        field: &str,
    ) -> AbyssResult<Option<(f32, crate::model::animation::LengthUnit)>> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        crate::animation::values::shown(self.try_bevy_world()?, target, field)
            .map_err(AbyssError::InvalidAnimation)
    }

    /// Holds the copy a UI document's canvas draws for the draft's animator `entity` `time` seconds
    /// into the clip `clip`, as the Animation window's playhead shows it, its curves written into the
    /// copy alone; false where the canvas draws no copy of it. Asked each frame, as the copy is made
    /// again as the draft changes. See [`crate::ui::canvas`].
    ///
    /// # Errors
    ///
    /// As [`pose_clip`](Self::pose_clip).
    pub fn pose_canvas(&mut self, entity: u64, clip: u64, time: f32) -> AbyssResult<bool> {
        let Some(drawn) = self.canvas_copy(entity)? else {
            return Ok(false);
        };
        self.pose_clip(drawn, clip, time)?;
        Ok(true)
    }

    /// Shows the weights the clip `clip`'s curves give the blend shapes of the meshes under the
    /// animator `entity` `time` seconds in, in what is drawn alone, as the Animation window's
    /// playhead shows them; false where the clip sets none. See [`crate::shapes::pose`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`], and a clip the world has
    /// none of.
    pub fn pose_blend_shapes(&mut self, entity: u64, clip: u64, time: f32) -> AbyssResult<bool> {
        let animator =
            Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let handle = self.asset_registry.clip(clip)?;
        crate::shapes::pose(self.try_bevy_world_mut()?, animator, handle.id(), time)
    }

    /// Lets go of what [`pose_blend_shapes`](Self::pose_blend_shapes) showed under `entity`.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for an id that is not one.
    pub fn end_blend_shape_pose(&mut self, entity: u64) -> AbyssResult<()> {
        let animator =
            Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        crate::shapes::end_pose(self.try_bevy_world_mut()?, animator);
        Ok(())
    }

    /// Lets go of the copy [`pose_canvas`](Self::pose_canvas) held, its clips stopped and what they
    /// wrote put back; false where the canvas draws no copy of it.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for an id that is not one.
    pub fn end_canvas_pose(&mut self, entity: u64) -> AbyssResult<bool> {
        let Some(drawn) = self.canvas_copy(entity)? else {
            return Ok(false);
        };
        self.stop_clips(drawn)?;
        Ok(true)
    }

    /// The copy a UI document's canvas draws for the draft's element `entity`, carrying an animator.
    fn canvas_copy(&self, entity: u64) -> AbyssResult<Option<u64>> {
        let draft = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let world = self.try_bevy_world()?;
        Ok(world
            .get_resource::<crate::ui::canvas::Canvas>()
            .and_then(|canvas| canvas.drawn_for(draft))
            .filter(|&drawn| world.get::<crate::animation::Animator>(drawn).is_some())
            .map(Entity::to_bits))
    }

    /// Stops every clip the animator `entity` plays, at once. See [`crate::animation::stop`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`] for an entity that is not
    /// there.
    pub fn stop_clips(&mut self, entity: u64) -> AbyssResult<()> {
        self.stop_layer(entity, 0)
    }

    /// As [`stop_clips`](Self::stop_clips), and on an animator a controller runs, only what code
    /// played on the layer `layer` names by [`crate::animation::layer_key`]; 0 for every layer's.
    /// See [`crate::animation::stop_layer`].
    ///
    /// # Errors
    ///
    /// As [`stop_clips`](Self::stop_clips).
    pub fn stop_layer(&mut self, entity: u64, layer: u64) -> AbyssResult<()> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        crate::animation::stop_layer(self.try_bevy_world_mut()?, target, layer)
    }

    /// How far the animator `entity`'s clips moved it on the last frame, their root motion mixed:
    /// the travel in its own space as it stood, and the turning about its up axis, in radians; none
    /// for one that has played no clip with root motion. Worked out whether it moved the entity or
    /// not. See [`crate::animation::root`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`] for no such entity.
    pub fn root_motion(&self, entity: u64) -> AbyssResult<Option<(bevy_math::Vec3, f32)>> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let world = self.try_bevy_world()?;
        let found = world.get_entity(target).map_err(|_| AbyssError::EntityNotFound(entity))?;
        Ok(found.get::<crate::animation::root::RootMotion>().map(|step| (step.moved, step.turned)))
    }

    /// Makes the component `component` one that takes the root motion of an animator on an entity
    /// carrying it or under one: such an animator is not moved, and what it would have been is kept
    /// for [`take_root_motion`](Self::take_root_motion). A package's character controller, which
    /// moves its entity itself. Asked again, nothing changes.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotRegistered`] for an id this world never gave out.
    pub fn claim_root_motion(&mut self, component: u32) -> AbyssResult<()> {
        let world = self.try_bevy_world_mut()?;
        let id = ComponentId::new(component as usize);
        if world.components().get_info(id).is_none() {
            return Err(AbyssError::ComponentNotRegistered(component));
        }
        let mut claims = world.get_resource_or_init::<crate::animation::root::RootMotionClaims>();
        if !claims.0.contains(&id) {
            claims.0.push(id);
        }
        Ok(())
    }

    /// The root motion given to `entity` since it was last taken, as an entity carrying a component
    /// that takes it is given it ([`claim_root_motion`](Self::claim_root_motion)): the travel in the
    /// world and the turning about the up axis of every animator on it or under it, added up; none
    /// left after. Nothing for an entity given none.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] or [`AbyssError::EntityNotFound`] for no such entity.
    pub fn take_root_motion(&mut self, entity: u64) -> AbyssResult<(bevy_math::Vec3, f32)> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let world = self.try_bevy_world_mut()?;
        let mut found =
            world.get_entity_mut(target).map_err(|_| AbyssError::EntityNotFound(entity))?;
        Ok(found
            .get_mut::<crate::animation::root::ClaimedRootMotion>()
            .map(|mut claimed| {
                let taken = (claimed.moved, claimed.turned);
                *claimed = crate::animation::root::ClaimedRootMotion::default();
                taken
            })
            .unwrap_or((bevy_math::Vec3::ZERO, 0.0)))
    }

    /// Every clip the animator `entity` plays, the one last played first. See
    /// [`crate::animation::state`].
    ///
    /// # Errors
    ///
    /// As [`stop_clips`](Self::stop_clips), and [`AbyssError::InvalidAnimation`] for an entity with
    /// no animator.
    pub fn animator_state(&self, entity: u64) -> AbyssResult<Vec<crate::animation::ClipState>> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        crate::animation::state(self.try_bevy_world()?, target)
    }

    /// What the animator `entity` plays, layer by layer, as its controller runs it; see
    /// [`crate::animation::states::layers`].
    ///
    /// # Errors
    ///
    /// As [`animator_state`](Self::animator_state).
    pub fn animator_layers(&self, entity: u64) -> AbyssResult<crate::animation::states::Report> {
        let target = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        crate::animation::states::layers(self.try_bevy_world()?, target)
    }

    /// Reads the controller at `path` again for every animator naming it; see
    /// [`crate::asset::AssetRegistry::reload_controller`].
    ///
    /// # Errors
    ///
    /// As that, and [`AbyssError::AssetsNotEnabled`] in a world with no Bevy world.
    pub fn reload_controller(&mut self, path: &str) -> AbyssResult<()> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result =
            self.try_bevy_world_mut().and_then(|world| registry.reload_controller(world, path));
        self.asset_registry = registry;
        result
    }

    /// What a built game reads of the controller at `path`; see
    /// [`crate::asset::AssetRegistry::pack_controller`].
    ///
    /// # Errors
    ///
    /// As that.
    pub fn pack_controller(&self, path: &str) -> AbyssResult<Vec<u8>> {
        self.asset_registry.pack_controller(path)
    }

    /// Reads the clip file at `path` again into the clips loaded of it; see
    /// [`crate::asset::AssetRegistry::reload_clip_file`].
    ///
    /// # Errors
    ///
    /// As that, and [`AbyssError::AssetsNotEnabled`] in a world with no Bevy world.
    pub fn reload_clip_file(&mut self, path: &str) -> AbyssResult<()> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result =
            self.try_bevy_world_mut().and_then(|world| registry.reload_clip_file(world, path));
        self.asset_registry = registry;
        result
    }

    /// What a built game reads of the clip file at `path`; see
    /// [`crate::asset::AssetRegistry::pack_clip_file`].
    ///
    /// # Errors
    ///
    /// As that.
    pub fn pack_clip_file(&self, path: &str) -> AbyssResult<Vec<u8>> {
        self.asset_registry.pack_clip_file(path)
    }

    /// Whether `text` is a condition a controller's state can run in this world, or the mistake in
    /// it; see [`crate::animation::states::check_condition`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no Bevy world.
    pub fn check_condition(
        &self,
        text: &str,
    ) -> AbyssResult<Result<(), crate::animation::condition::Mistake>> {
        Ok(crate::animation::states::check_condition(self.try_bevy_world()?, text))
    }

    /// Every field a condition can read in this world; see
    /// [`crate::animation::states::readable_fields`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no Bevy world.
    pub fn condition_fields(
        &self,
    ) -> AbyssResult<Vec<(String, crate::animation::condition::Kind)>> {
        Ok(crate::animation::states::readable_fields(self.try_bevy_world()?))
    }

    /// The component a field's path names, `Abyss.Orbit.Wobble` in `Abyss.Orbit.Wobble.Speed`; see
    /// [`crate::animation::states::field_component`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::AssetsNotEnabled`] in a world with no Bevy world.
    pub fn field_component<'a>(&self, name: &'a str) -> AbyssResult<&'a str> {
        Ok(crate::animation::states::field_component(self.try_bevy_world()?, name))
    }

    /// How many images have been asked for.
    pub fn image_count(&self) -> u32 {
        self.asset_registry.image_count()
    }

    /// Creates a material and returns the id the caller names it by.
    pub fn create_material(&mut self, spec: &crate::asset::MaterialSpec) -> AbyssResult<u64> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result =
            self.try_bevy_world_mut().and_then(|world| registry.create_material(world, spec));
        self.asset_registry = registry;
        result
    }

    /// Starts loading a material from a file and returns the id it will be known by.
    ///
    /// The path names a material inside a container — `models/pyramid.gltf#Material0` — for the
    /// same reason a mesh's does. See [`crate::asset::AssetRegistry::load_material`].
    pub fn load_material(&mut self, path: &str) -> AbyssResult<u64> {
        self.load_material_with(path, crate::import::ImportSettings::NOTHING_SAID)
    }

    /// Starts loading a material, out of a file read the way that file says it should be read.
    ///
    /// No setting a file carries changes a material; they are passed for the reason
    /// [`crate::asset::AssetRegistry::load_material_with`] gives.
    pub fn load_material_with(
        &mut self,
        path: &str,
        settings: crate::import::ImportSettings,
    ) -> AbyssResult<u64> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result = self
            .try_bevy_world_mut()
            .and_then(|world| registry.load_material_with(world, path, settings));
        self.asset_registry = registry;
        result
    }

    /// What a material is, in the terms the engine can write down.
    ///
    /// Takes `&mut self` because describing a material read out of a file means giving its
    /// textures ids, and an id is a thing the registry has to remember. See
    /// [`crate::asset::AssetRegistry::material_spec`].
    pub fn material_spec(&mut self, id: u64) -> AbyssResult<crate::asset::MaterialSpec> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result = self.try_bevy_world().and_then(|world| registry.material_spec(world, id));
        self.asset_registry = registry;
        result
    }

    /// Changes a material that already exists, for everything drawn with it at once.
    ///
    /// The first write in the asset boundary, and the first anywhere in this engine that reaches
    /// more than one entity. See [`crate::asset::AssetRegistry::update_material`] for why editing
    /// a material loaded from a file makes it stop being that file's.
    pub fn update_material(
        &mut self,
        id: u64,
        spec: &crate::asset::MaterialSpec,
    ) -> AbyssResult<()> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result =
            self.try_bevy_world_mut().and_then(|world| registry.update_material(world, id, spec));
        self.asset_registry = registry;
        result
    }

    /// The material standing for a material file that is not there; see
    /// [`crate::asset::AssetRegistry::missing_material`].
    ///
    /// # Errors
    ///
    /// As [`crate::asset::AssetRegistry::missing_material`].
    pub fn missing_material(&mut self, path: &str) -> AbyssResult<u64> {
        let mut registry = self.take_asset_registry();
        let result =
            self.try_bevy_world_mut().and_then(|world| registry.missing_material(world, path));
        self.restore_asset_registry(registry);
        result
    }

    /// What was read from a material file deleted, or a folder of them, drawn as missing; see
    /// [`crate::asset::AssetRegistry::mark_missing`].
    pub fn mark_materials_missing(&mut self, path: &str) -> u32 {
        let mut registry = self.take_asset_registry();
        let count = self.try_bevy_world_mut().map_or(0, |world| registry.mark_missing(world, path));
        self.restore_asset_registry(registry);
        count
    }

    /// What was loaded from a file or folder renamed or moved, known by where it is now; see
    /// [`crate::asset::AssetRegistry::move_paths`].
    pub fn move_asset_paths(&mut self, from: &str, to: &str, shaders: bool) -> u32 {
        self.asset_registry.move_paths(from, to, shaders)
    }

    /// Makes a material that starts as another is; see
    /// [`crate::asset::AssetRegistry::copy_material`].
    pub fn copy_material(&mut self, id: u64) -> AbyssResult<u64> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result = self.try_bevy_world_mut().and_then(|world| registry.copy_material(world, id));
        self.asset_registry = registry;
        result
    }

    /// Makes an image from 8-bit RGBA pixels; see [`crate::asset::AssetRegistry::create_image`].
    pub fn create_image(
        &mut self,
        width: u32,
        height: u32,
        pixels: &[u8],
        color: crate::asset::ImageColor,
    ) -> AbyssResult<u64> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result = self
            .try_bevy_world_mut()
            .and_then(|world| registry.create_image(world, width, height, pixels, color));
        self.asset_registry = registry;
        result
    }

    /// Gives an image new pixels in place; see [`crate::asset::AssetRegistry::update_image`].
    pub fn update_image(
        &mut self,
        id: u64,
        width: u32,
        height: u32,
        pixels: &[u8],
    ) -> AbyssResult<()> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result = self
            .try_bevy_world_mut()
            .and_then(|world| registry.update_image(world, id, width, height, pixels));
        self.asset_registry = registry;
        result
    }

    /// Tells an image made from pixels how to be drawn, its mipmaps made; see
    /// [`crate::asset::AssetRegistry::set_image_sampling`].
    pub fn set_image_sampling(
        &mut self,
        id: u64,
        sampling: crate::asset::ImageSampling,
    ) -> AbyssResult<()> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result = self
            .try_bevy_world_mut()
            .and_then(|world| registry.set_image_sampling(world, id, sampling));
        self.asset_registry = registry;
        result
    }

    /// An image's pixels; see [`crate::asset::AssetRegistry::image_pixels`].
    pub fn image_pixels(&mut self, id: u64) -> AbyssResult<(u32, u32, Vec<u8>)> {
        let registry = core::mem::take(&mut self.asset_registry);
        let result = self.try_bevy_world_mut().and_then(|world| registry.image_pixels(world, id));
        self.asset_registry = registry;
        result
    }

    /// Lets go of an asset, which stays while anything else holds it; see
    /// [`crate::asset::AssetRegistry::release`].
    pub fn release_asset(&mut self, id: u64) -> AbyssResult<()> {
        self.asset_registry.release(id)
    }

    /// Reads a shader file out of the world's `shaders` folder; see
    /// [`crate::asset::AssetRegistry::load_shader`].
    pub fn load_shader(&mut self, path: &str) -> AbyssResult<u64> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result = self.try_bevy_world_mut().and_then(|world| registry.load_shader(world, path));
        self.asset_registry = registry;
        result
    }

    /// Reads a shader file again if it has been read, and says whether it had; see
    /// [`crate::asset::AssetRegistry::reload_shader`].
    pub fn reload_shader(&mut self, path: &str) -> AbyssResult<bool> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result =
            self.try_bevy_world_mut().and_then(|world| registry.reload_shader(world, path));
        self.asset_registry = registry;
        result
    }

    /// Every variant drawing has asked a shader for since they were last read; see
    /// [`crate::asset::AssetRegistry::drawn_variants`].
    pub fn drawn_variants(&mut self) -> &str {
        self.asset_registry.drawn_variants()
    }

    /// Says the variants [`drawn_variants`](Self::drawn_variants) gave were read.
    pub fn drawn_variants_read(&mut self) {
        self.asset_registry.drawn_variants_read();
    }

    /// Forgets which variants of a shader drawing has asked for; see
    /// [`crate::asset::AssetRegistry::forget_variants`].
    pub fn forget_variants(&mut self, path: &str) {
        self.asset_registry.forget_variants(path);
    }

    /// Draws every game shader from its compiled variants, or from its text again; see
    /// [`crate::asset::AssetRegistry::use_compiled_shaders`].
    pub fn use_compiled_shaders(&mut self, on: bool) -> AbyssResult<()> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result =
            self.try_bevy_world_mut().and_then(|world| registry.use_compiled_shaders(world, on));
        self.asset_registry = registry;
        result
    }

    /// Gives a shader the compiled variants it is drawn from; see
    /// [`crate::asset::AssetRegistry::use_compiled_variants`].
    pub fn use_compiled_variants(
        &mut self,
        path: &str,
        variants: &[(crate::shading::variants::Variant, std::path::PathBuf)],
    ) -> AbyssResult<bool> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result = self
            .try_bevy_world_mut()
            .and_then(|world| registry.use_compiled_variants(world, path, variants));
        self.asset_registry = registry;
        result
    }

    /// A compiler of the game's shaders as their files are now, for `target`; see
    /// [`crate::asset::AssetRegistry::shader_compiler`].
    pub fn shader_compiler(
        &self,
        target: crate::shading::variants::Target,
    ) -> AbyssResult<crate::shading::variants::Compiler> {
        self.try_bevy_world().and_then(|world| self.asset_registry.shader_compiler(world, target))
    }

    /// Reads a material file again if it has been read, and returns the id its material is known
    /// by now; see [`crate::asset::AssetRegistry::reload_material`].
    pub fn reload_material(&mut self, path: &str) -> AbyssResult<Option<u64>> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result =
            self.try_bevy_world_mut().and_then(|world| registry.reload_material(world, path));
        self.asset_registry = registry;
        result
    }

    /// A material as a material file says it; see
    /// [`crate::asset::AssetRegistry::material_file_text`].
    pub fn material_file_text(&mut self, id: u64) -> AbyssResult<String> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result = self.try_bevy_world().and_then(|world| registry.material_file_text(world, id));
        self.asset_registry = registry;
        result
    }

    /// Says where every file the engine may be asked for by its identity is now; see
    /// [`crate::asset::index`].
    pub fn use_asset_index(&mut self, index: crate::asset::index::AssetIndex) {
        self.asset_registry.use_asset_index(index);
    }

    /// The `.abymat` a material file packs into; see
    /// [`crate::asset::AssetRegistry::pack_material`].
    pub fn pack_material(&self, path: &str) -> AbyssResult<Vec<u8>> {
        self.asset_registry.pack_material(path)
    }

    /// Makes the material a packed `.abymat` says; see
    /// [`crate::asset::AssetRegistry::load_packed_material`].
    pub fn load_packed_material(&mut self, bytes: &[u8]) -> AbyssResult<u64> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result =
            self.try_bevy_world_mut().and_then(|world| registry.load_packed_material(world, bytes));
        self.asset_registry = registry;
        result
    }

    /// Makes a material that runs a shader; see
    /// [`crate::asset::AssetRegistry::create_shader_material`].
    pub fn create_shader_material(&mut self, shader: u64) -> AbyssResult<u64> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result = self
            .try_bevy_world_mut()
            .and_then(|world| registry.create_shader_material(world, shader));
        self.asset_registry = registry;
        result
    }

    /// Gives one of a material's values new words; see
    /// [`crate::asset::AssetRegistry::set_value`].
    pub fn set_value(&mut self, material: u64, name: &str, words: &[u32]) -> AbyssResult<()> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result = self
            .try_bevy_world_mut()
            .and_then(|world| registry.set_value(world, material, name, words));
        self.asset_registry = registry;
        result
    }

    /// The words one of a material's values holds; see [`crate::asset::AssetRegistry::get_value`].
    pub fn get_value(&self, material: u64, name: &str) -> AbyssResult<Vec<u32>> {
        self.asset_registry.get_value(self.try_bevy_world()?, material, name)
    }

    /// Says how a material running a shader is drawn over what is behind it; see
    /// [`crate::asset::AssetRegistry::set_shader_alpha`].
    pub fn set_shader_alpha(
        &mut self,
        material: u64,
        alpha: crate::asset::AlphaKind,
    ) -> AbyssResult<()> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result = self
            .try_bevy_world_mut()
            .and_then(|world| registry.set_shader_alpha(world, material, alpha));
        self.asset_registry = registry;
        result
    }

    /// How a material running a shader is drawn over what is behind it; see
    /// [`crate::asset::AssetRegistry::shader_alpha`].
    pub fn shader_alpha(&self, material: u64) -> AbyssResult<crate::asset::AlphaKind> {
        self.asset_registry.shader_alpha(self.try_bevy_world()?, material)
    }

    /// Says whether a material running a shader is drawn from both sides; see
    /// [`crate::asset::AssetRegistry::set_shader_double_sided`].
    pub fn set_shader_double_sided(&mut self, material: u64, on: bool) -> AbyssResult<()> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result = self
            .try_bevy_world_mut()
            .and_then(|world| registry.set_shader_double_sided(world, material, on));
        self.asset_registry = registry;
        result
    }

    /// Whether a material running a shader is drawn from both sides.
    pub fn shader_double_sided(&self, material: u64) -> AbyssResult<bool> {
        self.asset_registry.shader_double_sided(self.try_bevy_world()?, material)
    }

    /// Gives a material's texture slot an image; see [`crate::asset::AssetRegistry::set_texture`].
    pub fn set_texture(&mut self, material: u64, name: &str, image: u64) -> AbyssResult<()> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result = self
            .try_bevy_world_mut()
            .and_then(|world| registry.set_texture(world, material, name, image));
        self.asset_registry = registry;
        result
    }

    /// What a shader takes, or what a material's shader does, as JSON; see
    /// [`crate::shading::ShaderLayout::to_json`].
    pub fn shader_layout_json(&self, id: u64) -> AbyssResult<String> {
        self.asset_registry.shader_layout(id).map(crate::shading::ShaderLayout::to_json)
    }

    /// What a pack holds of a shader as its part 0: its layout, what each value starts as
    /// included; see [`crate::pack::layout_entry`].
    pub fn packed_shader_layout(&self, id: u64) -> AbyssResult<Vec<u8>> {
        self.asset_registry.shader_layout(id).map(crate::pack::layout_entry)
    }

    /// Takes away a pack mounted from `path`, and says whether one was; see
    /// [`crate::asset::AssetRegistry::unmount_pack`].
    pub fn unmount_pack(&mut self, path: &std::path::Path) -> bool {
        let unmounted = self.asset_registry.unmount_pack(path);
        if let Some(shared) = self.bevy_world().get_resource::<crate::pack::reader::SharedPacks>() {
            shared.set(self.asset_registry.packs());
        }
        unmounted
    }

    /// Mounts a pack over any mounted already, and says how many entries it holds; see
    /// [`crate::asset::AssetRegistry::mount_pack`].
    pub fn mount_pack(&mut self, path: &std::path::Path) -> AbyssResult<usize> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let result = self.try_bevy_world_mut().and_then(|world| registry.mount_pack(world, path));
        self.asset_registry = registry;
        result
    }

    /// The packs mounted; see [`mount_pack`](Self::mount_pack).
    pub fn packs(&self) -> &crate::pack::Packs {
        self.asset_registry.packs()
    }

    /// Says the package `id` is the folder `folder`, which holds its `assets` and `shaders`, so a
    /// path in it — `acme.physics://models/rock.glb` — is read from there from now on, in place of
    /// any folder it was. See [`crate::packages`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidPackage`] for an id that is not one.
    pub fn put_package(&mut self, id: &str, folder: &std::path::Path) -> AbyssResult<()> {
        self.asset_registry.packages().put(id, folder.to_path_buf())
    }

    /// Takes the package `id` out, so nothing more is read from it, and says whether there was
    /// one; what was read from it already stays as it is.
    pub fn take_out_package(&mut self, id: &str) -> bool {
        self.asset_registry.packages().take_out(id)
    }

    /// The shader a material runs, or `None` for Bevy's own surface.
    pub fn shader_of(&self, material: u64) -> AbyssResult<Option<u64>> {
        self.asset_registry.shader_of(material)
    }

    /// Gives a mesh a name; see [`crate::asset::AssetRegistry::name_mesh`] for why meshes only.
    pub fn name_mesh(&mut self, name: &str, id: u64) -> AbyssResult<()> {
        self.asset_registry.name_mesh(name, id)
    }

    /// The mesh a name refers to, if anything named one — or, for one of the engine's primitives,
    /// the engine's, made the first time it is asked for in a world with assets; see
    /// [`crate::primitive`].
    pub fn mesh_by_name(&mut self, name: &str) -> Option<u64> {
        // A primitive goes through the registry's own path even when it has been made, which keeps
        // one the engine let go of — Stop does, to one first asked for while a game played — for
        // good again.
        let Some(primitive) = crate::primitive::Primitive::named(name) else {
            return self.asset_registry.mesh_by_name(name);
        };

        let mut registry = core::mem::take(&mut self.asset_registry);
        let made = self
            .try_bevy_world_mut()
            .and_then(|world| registry.primitive_mesh(world, primitive))
            .ok();
        self.asset_registry = registry;
        made
    }

    /// What a mesh is called, if anything named it.
    pub fn mesh_name(&self, id: u64) -> Option<&str> {
        self.asset_registry.mesh_name(id)
    }

    /// The image of one of the engine's shapes, by its name, made the first time it is asked for in
    /// a world with assets; see [`crate::sprite::Shape`]. `None` for any other name.
    pub fn image_by_name(&mut self, name: &str) -> Option<u64> {
        let shape = crate::sprite::Shape::named(name)?;

        let mut registry = core::mem::take(&mut self.asset_registry);
        let made =
            self.try_bevy_world_mut().and_then(|world| registry.shape_image(world, shape)).ok();
        self.asset_registry = registry;
        made
    }

    /// What an image is called: the name of the engine's shape it is, if it is one.
    pub fn image_name(&self, id: u64) -> Option<&str> {
        self.asset_registry.image_name(id)
    }

    /// What image an entity's sprite draws, as the id the caller holds; see
    /// [`crate::asset::sprite_image`].
    pub fn sprite_image(&self, entity: u64) -> Option<u64> {
        let entity = Entity::try_from_bits(entity)?;
        crate::asset::sprite_image(self.try_bevy_world().ok()?, &self.asset_registry, entity)
    }

    /// The size an entity's sprite takes from its image, in pixels; see
    /// [`crate::sprite::natural_size`].
    pub fn sprite_natural_size(&self, entity: u64) -> Option<[f32; 2]> {
        let entity = Entity::try_from_bits(entity)?;
        crate::sprite::natural_size(self.try_bevy_world().ok()?, entity).map(|size| size.to_array())
    }

    /// Has an entity's sprite draw an image, giving it a sprite if it has none; see
    /// [`crate::asset::set_sprite_image`]. False where the entity is gone.
    ///
    /// # Errors
    ///
    /// As [`crate::asset::set_sprite_image`], and as [`try_bevy_world_mut`](Self::try_bevy_world_mut) for a
    /// world that cannot be reached.
    pub fn set_sprite_image(&mut self, entity: u64, image: u64) -> AbyssResult<bool> {
        let Some(entity) = Entity::try_from_bits(entity) else {
            return Ok(false);
        };

        let registry = core::mem::take(&mut self.asset_registry);
        let set = self.try_bevy_world_mut().and_then(|world| {
            let set = crate::asset::set_sprite_image(world, &registry, entity, image)?;

            // The file its image was read from, for its Pixels Per Unit, as a scene's image choice
            // names it: an image given by code is drawn at its file's size, as one a scene gives is,
            // not a hundred pixels a unit; and a slice of the image it had is let go of.
            if set && image != crate::asset::NO_ASSET {
                let path = registry.asset_path(image)?;
                if !path.is_empty() {
                    crate::sprite::sheet::show(world, entity, path, None);
                }
            }
            Ok(set)
        });
        self.asset_registry = registry;

        // A sprite given where there was none moves the entity to another table.
        if set == Ok(true) {
            self.invalidate();
        }
        set
    }

    /// Has an entity's sprite draw the slice called `name` of an image cut into slices, giving it a
    /// sprite if it has none; see [`crate::sprite::sheet::show_named`]. False where the entity is
    /// gone.
    ///
    /// # Errors
    ///
    /// As [`crate::sprite::sheet::show_named`], and as
    /// [`try_bevy_world_mut`](Self::try_bevy_world_mut) for a world that cannot be reached.
    pub fn set_sprite_slice(&mut self, entity: u64, image: u64, name: &str) -> AbyssResult<bool> {
        let Some(entity) = Entity::try_from_bits(entity) else {
            return Ok(false);
        };

        let registry = core::mem::take(&mut self.asset_registry);
        let set = self.try_bevy_world_mut().and_then(|world| {
            crate::sprite::sheet::show_named(world, &registry, entity, image, name)
        });
        self.asset_registry = registry;

        // A sprite given where there was none moves the entity to another table.
        if set == Ok(true) {
            self.invalidate();
        }
        set
    }

    /// Has an entity's sprite drawn at another frame — the image at `path`, and the slice of it of
    /// identity `slice` or the whole of it — by a stand-in that is never saved; see
    /// [`crate::sprite::preview`]. False where the entity is gone.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidAssetPath`] for a path outside the asset root, and what loading the
    /// image refuses.
    pub fn preview_sprite_frame(
        &mut self,
        entity: u64,
        path: &str,
        slice: Option<u64>,
    ) -> AbyssResult<bool> {
        crate::asset::validate_path(path)?;
        let Some(entity) = Entity::try_from_bits(entity) else {
            return Ok(false);
        };

        let mut registry = core::mem::take(&mut self.asset_registry);
        let shown = self.try_bevy_world_mut().and_then(|world| {
            crate::sprite::preview::show(world, &mut registry, entity, path, slice)
        });
        self.asset_registry = registry;
        shown
    }

    /// Stops drawing an entity's sprite at another frame; see [`crate::sprite::preview::end`].
    /// False where it was not.
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world_mut`](Self::try_bevy_world_mut) for a world that cannot be reached.
    pub fn end_sprite_preview(&mut self, entity: u64) -> AbyssResult<bool> {
        let Some(entity) = Entity::try_from_bits(entity) else {
            return Ok(false);
        };
        Ok(crate::sprite::preview::end(self.try_bevy_world_mut()?, entity))
    }

    /// The assets the engine has created for this world.
    pub fn assets(&self) -> &crate::asset::AssetRegistry {
        &self.asset_registry
    }

    /// Lends the registry out so it can be read while the world is being mutated.
    ///
    /// The same shape as [`register_system`](Self::register_system)'s treatment of the system
    /// registry, and for the same reason: two disjoint borrows the borrow checker cannot see
    /// through `self`. Every caller must put it back with
    /// [`restore_asset_registry`](Self::restore_asset_registry), including on an error path —
    /// a world whose registry was left empty would have lost every asset id the caller holds.
    pub(crate) fn take_asset_registry(&mut self) -> crate::asset::AssetRegistry {
        core::mem::take(&mut self.asset_registry)
    }

    /// Puts the registry back. The other half of [`take_asset_registry`](Self::take_asset_registry).
    pub(crate) fn restore_asset_registry(&mut self, registry: crate::asset::AssetRegistry) {
        self.asset_registry = registry;
    }

    /// [`crate::asset::AssetRegistry::follow_replaced`], after values were put back onto entities.
    pub(crate) fn follow_replaced_materials(&mut self) {
        let mut registry = self.take_asset_registry();
        if let Ok(world) = self.try_bevy_world_mut() {
            registry.follow_replaced(world);
        }
        self.restore_asset_registry(registry);
    }

    /// Starts preparing what a game will draw: each mesh of `draws` with its material, and the
    /// instance under each of `roots`, drawn once where nobody sees it so the pipelines they take
    /// are compiled before they are seen. Gives the batch, which [`prepared`](Self::prepared) asks
    /// after; the entities it is given are despawned as it is done. See [`crate::prepare`].
    ///
    /// # Errors
    ///
    /// What [`crate::asset::attach_meshes`] says of a mesh or a material, and
    /// [`AbyssError::EntityNotFound`] for a root that is not there; nothing is started then.
    pub fn prepare(&mut self, draws: &[(u64, u64)], roots: &[u64]) -> AbyssResult<u64> {
        let roots = roots
            .iter()
            .map(|&bits| Entity::try_from_bits(bits).ok_or(AbyssError::EntityNotFound(bits)))
            .collect::<AbyssResult<Vec<Entity>>>()?;
        let (meshes, materials): (Vec<u64>, Vec<u64>) = draws.iter().copied().unzip();

        let world = self.try_bevy_world_mut()?;
        let drawn: Vec<Entity> =
            draws.iter().map(|_| world.spawn(crate::engine::EngineOwned).id()).collect();
        let registry = self.take_asset_registry();
        let given = crate::asset::attach_meshes(
            self.bevy_world_mut(),
            &registry,
            &drawn,
            &meshes,
            &materials,
        );
        self.restore_asset_registry(registry);

        let begun =
            given.and_then(|_| crate::prepare::begin(self.bevy_world_mut(), drawn.clone(), &roots));
        if begun.is_err() {
            for entity in drawn {
                if let Ok(entity) = self.bevy_world_mut().get_entity_mut(entity) {
                    entity.despawn();
                }
            }
        }
        begun
    }

    /// Whether batch `batch` of [`prepare`](Self::prepare) is done: true once it is, and for one
    /// never begun.
    pub fn prepared(&self, batch: u64) -> bool {
        self.try_bevy_world().map_or(true, |world| crate::prepare::done(world, batch))
    }

    /// What mesh and material an entity is drawn with, as the ids the caller holds.
    pub fn mesh_of(&self, entity: Entity) -> Option<(u64, u64)> {
        crate::asset::mesh_of(self.try_bevy_world().ok()?, &self.asset_registry, entity)
    }

    /// What mesh an entity carries, as the id the caller holds, material or no material; see
    /// [`crate::asset::mesh_carried`].
    pub fn mesh_carried(&self, entity: Entity) -> Option<u64> {
        crate::asset::mesh_carried(self.try_bevy_world().ok()?, &self.asset_registry, entity)
    }

    /// A mesh's corners and triangles as the main world holds it, imported or made: what a collider
    /// of it is made of. `None` for a mesh not loaded yet, or one [`crate::asset::geometry`] cannot
    /// read.
    ///
    /// # Errors
    ///
    /// What [`crate::asset::AssetRegistry::mesh`] says of an id that names no mesh.
    pub fn mesh_geometry(&self, mesh: u64) -> AbyssResult<Option<crate::asset::Geometry>> {
        let handle = self.asset_registry.mesh(mesh)?;
        let world = self.try_bevy_world()?;
        Ok(world
            .get_resource::<bevy_asset::Assets<bevy_mesh::Mesh>>()
            .and_then(|meshes| meshes.get(&handle))
            .and_then(crate::asset::geometry))
    }

    /// What material an entity is drawn with, as the id the caller holds, mesh or no mesh.
    pub fn material_of(&self, entity: Entity) -> Option<u64> {
        crate::asset::material_of(self.try_bevy_world().ok()?, &self.asset_registry, entity)
    }

    /// Makes a scene called `name`, read from or to be written to `path`, with nothing in it, and
    /// returns its entity. See [`crate::scene`] for what one is.
    pub fn create_scene(&mut self, name: &str, path: &str) -> AbyssResult<u64> {
        let scene = crate::scene::create(self.try_bevy_world_mut()?, name, path);
        self.invalidate();
        Ok(scene.to_bits())
    }

    /// The scene an entity is in: zero for none, and for an entity that is gone, since the caller
    /// did not choose when it died.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity.
    pub fn scene_of(&self, entity: u64) -> AbyssResult<u64> {
        let id = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        Ok(crate::scene::scene_of(self.try_bevy_world()?, id).map_or(0, Entity::to_bits))
    }

    /// Everything in a scene, children included, in the order each joined it, or in tree order once
    /// [`Self::sort_scene_by_tree`] has put it so.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NotAScene`] for an entity that is not a scene.
    pub fn scene_entities(&self, scene: u64) -> AbyssResult<Vec<u64>> {
        let id = Entity::try_from_bits(scene).ok_or(AbyssError::NotAScene(scene))?;
        let found = crate::scene::entities_in(self.try_bevy_world()?, id)?;
        Ok(found.into_iter().map(Entity::to_bits).collect())
    }

    /// Every scene there is, in the order they were made.
    pub fn scenes(&self) -> AbyssResult<Vec<u64>> {
        let found = crate::scene::scenes(self.try_bevy_world()?);
        Ok(found.into_iter().map(Entity::to_bits).collect())
    }

    /// The file a scene was read from or last written to; empty for one never saved.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NotAScene`] for an entity that is not a scene.
    pub fn scene_path(&self, scene: u64) -> AbyssResult<&str> {
        let id = Entity::try_from_bits(scene).ok_or(AbyssError::NotAScene(scene))?;
        crate::scene::path_of(self.try_bevy_world()?, id)
    }

    /// Says a scene was written to `path`, and calls it `name` from now on.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NotAScene`] for an entity that is not a scene.
    pub fn scene_saved_as(&mut self, scene: u64, name: &str, path: &str) -> AbyssResult<()> {
        let id = Entity::try_from_bits(scene).ok_or(AbyssError::NotAScene(scene))?;
        crate::scene::saved_as(self.try_bevy_world_mut()?, id, name, path)
    }

    /// Puts an entity with no parent, and everything under it, in a scene; in none for zero.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity, and what
    /// [`crate::scene::move_to`] refuses.
    pub fn move_to_scene(&mut self, entity: u64, scene: u64) -> AbyssResult<()> {
        let id = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let into = match scene {
            0 => None,
            bits => Some(Entity::try_from_bits(bits).ok_or(AbyssError::NotAScene(bits))?),
        };

        crate::scene::move_to(self.try_bevy_world_mut()?, id, into)?;
        self.invalidate();
        Ok(())
    }

    /// Unloads a scene: despawns it and everything in it. Returns how many entities were in it.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NotAScene`] for an entity that is not a scene.
    pub fn unload_scene(&mut self, scene: u64) -> AbyssResult<usize> {
        let id = Entity::try_from_bits(scene).ok_or(AbyssError::NotAScene(scene))?;
        let count = crate::scene::unload(self.try_bevy_world_mut()?, id)?;
        self.invalidate();
        Ok(count)
    }

    /// Makes a scene at an id reserved for it, loading or not; see [`crate::scene::create_at`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for an id that is no entity's, and
    /// [`AbyssError::EntityAlreadyExists`] for one already spawned at.
    pub fn create_scene_at(
        &mut self,
        entity: u64,
        name: &str,
        path: &str,
        loading: bool,
    ) -> AbyssResult<()> {
        let id = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        crate::scene::create_at(self.try_bevy_world_mut()?, id, name, path, loading)?;
        self.invalidate();
        Ok(())
    }

    /// Whether a scene is loading; see [`crate::scene::is_loading`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::NotAScene`] for an entity that is not a scene.
    pub fn scene_is_loading(&self, scene: u64) -> AbyssResult<bool> {
        let id = Entity::try_from_bits(scene).ok_or(AbyssError::NotAScene(scene))?;
        crate::scene::is_loading(self.try_bevy_world()?, id)
    }

    /// Switches a scene to loading, or shows it; see [`crate::scene::set_loading`]. Returns how
    /// many entities are in it.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NotAScene`] for an entity that is not a scene.
    pub fn set_scene_loading(&mut self, scene: u64, loading: bool) -> AbyssResult<usize> {
        let id = Entity::try_from_bits(scene).ok_or(AbyssError::NotAScene(scene))?;
        let count = crate::scene::set_loading(self.try_bevy_world_mut()?, id, loading)?;
        self.invalidate();
        Ok(count)
    }

    /// Shows some entities of a loading scene ahead of the rest, with whatever above them is still
    /// loading; see [`crate::scene::show`]. Returns how many were shown.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity.
    pub fn show_scene_entities(&mut self, entities: &[u64]) -> AbyssResult<usize> {
        let ids = entities
            .iter()
            .map(|&bits| Entity::try_from_bits(bits).ok_or(AbyssError::MalformedEntityId(bits)))
            .collect::<AbyssResult<Vec<_>>>()?;
        let count = crate::scene::show(self.try_bevy_world_mut()?, &ids);
        self.invalidate();
        Ok(count)
    }

    /// Puts a scene's list of what is in it in tree order, so that it can be taken away from the
    /// end; see [`crate::scene::sort_by_tree`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::NotAScene`] for an entity that is not a scene.
    pub fn sort_scene_by_tree(&mut self, scene: u64) -> AbyssResult<()> {
        let id = Entity::try_from_bits(scene).ok_or(AbyssError::NotAScene(scene))?;
        crate::scene::sort_by_tree(self.try_bevy_world_mut()?, id)?;
        Ok(())
    }

    /// Gives an entity a name, or takes its name away when `name` is `None`.
    ///
    /// A call of its own because a name is a **`String`**, which owns a heap allocation, so copying its
    /// bytes into a row would make two owners. The engine owns the value and the boundary carries a
    /// copy of the text. Not a command: naming is authoring, outside chunk iteration; a system names
    /// an entity with [`crate::command::CommandKind::SetName`].
    ///
    /// Returns whether the entity was there to name.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity.
    pub fn set_entity_name(&mut self, entity: u64, name: Option<&str>) -> AbyssResult<bool> {
        let id = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let world = self.try_bevy_world_mut()?;

        let Ok(mut found) = world.get_entity_mut(id) else {
            // The rule every other call that names an entity somebody found follows: the caller
            // did not choose when it died.
            return Ok(false);
        };

        match name {
            Some(name) => {
                found.insert(bevy_ecs::name::Name::new(name.to_owned()));
            }
            None => {
                found.remove::<bevy_ecs::name::Name>();
            }
        }

        // Naming moves the entity between archetypes, so any chunk pointer anybody is holding is
        // now stale. Every other structural change stamps the version; so does this.
        self.invalidate();
        Ok(true)
    }

    /// Puts an entity under `parent`, zero for none, before `before`, zero for last, keeping where
    /// it is in the world with `keep_world`; see [`crate::order::place`]. Returns where it was: its
    /// parent and the sibling it came before, zero for none.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity, and what
    /// [`crate::order::place`] refuses.
    pub fn place_entity(
        &mut self,
        entity: u64,
        parent: u64,
        before: u64,
        keep_world: bool,
    ) -> AbyssResult<(u64, u64)> {
        let id = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let parent = optional_entity(parent)?;
        let before = optional_entity(before)?;
        let world = self.try_bevy_world_mut()?;

        let was = crate::order::place(world, id, parent, before, keep_world)?;

        // A parent given or taken away, and an order put on or taken off, move the entity between
        // archetypes; see `set_entity_name`.
        self.invalidate();
        Ok((was.parent.map_or(0, Entity::to_bits), was.before.map_or(0, Entity::to_bits)))
    }

    /// Puts `entities`, each with no parent, after the rest in the order given, as a load does a
    /// scene's; see [`crate::order::order_roots`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity, and what
    /// [`crate::order::order_roots`] refuses.
    pub fn order_roots(&mut self, entities: &[u64]) -> AbyssResult<()> {
        let ids = entities
            .iter()
            .map(|&bits| Entity::try_from_bits(bits).ok_or(AbyssError::MalformedEntityId(bits)))
            .collect::<AbyssResult<Vec<_>>>()?;
        let world = self.try_bevy_world_mut()?;

        crate::order::order_roots(world, &ids)?;
        self.invalidate();
        Ok(())
    }

    /// Sorts `entities` into the order a hierarchy lists them, in place; see
    /// [`crate::order::depth_first`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity.
    pub fn sort_as_hierarchy(&self, entities: &mut [u64]) -> AbyssResult<()> {
        let ids = entities
            .iter()
            .map(|&bits| Entity::try_from_bits(bits).ok_or(AbyssError::MalformedEntityId(bits)))
            .collect::<AbyssResult<Vec<_>>>()?;
        let world = self.try_bevy_world()?;

        for (slot, entity) in entities.iter_mut().zip(crate::order::depth_first(world, &ids)) {
            *slot = entity.to_bits();
        }

        Ok(())
    }

    /// What an entity is called, or `None` if nothing named it.
    pub fn entity_name(&self, entity: u64) -> AbyssResult<Option<&str>> {
        let id = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let world = self.try_bevy_world()?;

        let found = world.get_entity(id).map_err(|_| AbyssError::EntityNotFound(entity))?;

        Ok(found.get::<bevy_ecs::name::Name>().map(bevy_ecs::name::Name::as_str))
    }

    /// Which entity this one is a child of, if any.
    ///
    /// # Why this is not read as a component
    ///
    /// `ChildOf` holds an `Entity`, and an entity id is a niche-optimized integer where not every
    /// bit pattern is a valid value — so its one field is `FieldKind::Entity`, which C# reads and
    /// the write gate never lets through. This answers without a component lookup, for whoever
    /// wants one entity's parent rather than a column of them.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity, and
    /// [`AbyssError::EntityNotFound`] if the world does not hold it.
    pub fn parent_of(&self, entity: u64) -> AbyssResult<Option<u64>> {
        let id = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let world = self.try_bevy_world()?;

        let found = world.get_entity(id).map_err(|_| AbyssError::EntityNotFound(entity))?;

        Ok(found.get::<bevy_ecs::hierarchy::ChildOf>().map(|child| child.parent().to_bits()))
    }

    /// The entities under this one, in the order the hierarchy lists them; none for one with no
    /// children. Bevy's `Children`, kept as `ChildOf` is set; see [`crate::kin`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that do not pack an entity, and
    /// [`AbyssError::EntityNotFound`] if the world does not hold it.
    pub fn children_of(&self, entity: u64) -> AbyssResult<Vec<u64>> {
        let id = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let world = self.try_bevy_world()?;

        let found = world.get_entity(id).map_err(|_| AbyssError::EntityNotFound(entity))?;

        Ok(found.get::<bevy_ecs::hierarchy::Children>().map_or_else(Vec::new, |children| {
            children.iter().copied().map(Entity::to_bits).collect()
        }))
    }

    /// [`mesh_of`](Self::mesh_of), for a caller holding a packed id rather than an `Entity`.
    ///
    /// The FFI crate deliberately does not depend on `bevy_ecs` — everything it carries is plain
    /// data, and an `Entity` crosses as the `u64` it packs into — so the unpacking belongs here.
    pub fn mesh_of_bits(&self, entity: u64) -> Option<(u64, u64)> {
        self.mesh_of(Entity::try_from_bits(entity)?)
    }

    /// [`material_of`](Self::material_of), for a caller holding a packed id.
    pub fn material_of_bits(&self, entity: u64) -> Option<u64> {
        self.material_of(Entity::try_from_bits(entity)?)
    }

    /// [`mesh_carried`](Self::mesh_carried), for a caller holding a packed id.
    pub fn mesh_carried_bits(&self, entity: u64) -> Option<u64> {
        self.mesh_carried(Entity::try_from_bits(entity)?)
    }

    /// Changes the color the window is cleared to each frame, in sRGB as a person picks a color: the
    /// same numbers as a camera's fog make the sky and the fog one. Works while the loop runs.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NoRenderer`] if rendering was never enabled.
    pub fn set_clear_color(&mut self, color: [f32; 4]) -> AbyssResult<()> {
        if !self.rendering {
            return Err(AbyssError::NoRenderer);
        }

        // Deliberately through the world rather than the app: while Bevy drives the loop there is
        // no app here to reach, and this is a call a host makes from inside its frame.
        self.bevy_world_mut().insert_resource(bevy_camera::ClearColor(bevy_color::Color::srgba(
            color[0], color[1], color[2], color[3],
        )));
        Ok(())
    }

    /// Whether rendering has been installed.
    pub fn is_rendering(&self) -> bool {
        self.rendering
    }

    /// What the renderer is running on, or `None` until the GPU device is built.
    ///
    /// See [`crate::render::adapter_description`] for why this is worth asking.
    pub fn adapter_description(&self) -> Option<String> {
        if !self.rendering {
            return None;
        }

        crate::render::adapter_description(self.try_bevy_world().ok()?)
    }

    /// How many entities the renderer decided to draw on the last frame.
    ///
    /// Zero without rendering, which is the truth rather than an error. See
    /// [`crate::render::visible_count`] for why this is the evidence worth having.
    pub fn visible_count(&mut self) -> u32 {
        if !self.rendering {
            return 0;
        }

        match self.try_bevy_world_mut() {
            Ok(world) => crate::render::visible_count(world),
            Err(_) => 0,
        }
    }

    /// Has the engine's camera project as the editor's Scene panel asks; see
    /// [`crate::render::set_projection`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::NoRenderer`] if rendering was never enabled, and as
    /// [`crate::render::set_projection`] says.
    pub fn set_camera_projection(
        &mut self,
        projection: &crate::render::SceneProjection,
    ) -> AbyssResult<()> {
        let camera = self.render_entities.ok_or(AbyssError::NoRenderer)?.camera;

        self.try_bevy_world_mut()
            .and_then(|world| crate::render::set_projection(world, camera, projection))
    }

    /// Has a camera of the game's — an entity with a projection, a scene's camera — project as
    /// `projection` says; see [`crate::render::set_projection`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity,
    /// [`AbyssError::InvalidProjection`] for an entity that is no camera or a projection that
    /// projects nothing, and as [`crate::render::set_projection`] says.
    pub fn set_projection_of(
        &mut self,
        camera: u64,
        projection: &crate::render::SceneProjection,
    ) -> AbyssResult<()> {
        let entity = Entity::try_from_bits(camera).ok_or(AbyssError::MalformedEntityId(camera))?;
        let world = self.try_bevy_world_mut()?;
        if crate::render::projection_of(world, entity).is_err() {
            return Err(AbyssError::InvalidProjection(format!("entity {camera} is no camera")));
        }

        crate::render::set_projection(world, entity, projection)
    }

    /// How a camera of the game's projects; see [`crate::render::projection_of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and
    /// [`AbyssError::InvalidProjection`] for an entity that is no camera.
    pub fn projection_of(&mut self, camera: u64) -> AbyssResult<crate::render::SceneProjection> {
        let entity = Entity::try_from_bits(camera).ok_or(AbyssError::MalformedEntityId(camera))?;
        crate::render::projection_of(self.try_bevy_world()?, entity)
            .map_err(|_| AbyssError::InvalidProjection(format!("entity {camera} is no camera")))
    }

    /// Gives a light of the game's the color and strength `light` says; see
    /// [`crate::lighting::set_light`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and as
    /// [`crate::lighting::set_light`] says.
    pub fn set_light(
        &mut self,
        light: u64,
        value: &crate::lighting::SceneLight,
    ) -> AbyssResult<()> {
        let entity = Entity::try_from_bits(light).ok_or(AbyssError::MalformedEntityId(light))?;
        crate::lighting::set_light(self.try_bevy_world_mut()?, entity, value)
    }

    /// A light's kind, color and strength; see [`crate::lighting::light_of`].
    ///
    /// # Errors
    ///
    /// As [`Self::set_light`].
    pub fn light_of(&mut self, light: u64) -> AbyssResult<crate::lighting::SceneLight> {
        let entity = Entity::try_from_bits(light).ok_or(AbyssError::MalformedEntityId(light))?;
        crate::lighting::light_of(self.try_bevy_world()?, entity)
    }

    /// Lights what a camera of the game's sees by `ambient`, or by the world's ambient light for
    /// none; see [`crate::lighting::set_ambient`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and as
    /// [`crate::lighting::set_ambient`] says.
    pub fn set_ambient_of(
        &mut self,
        camera: u64,
        ambient: Option<&crate::lighting::AmbientLighting>,
    ) -> AbyssResult<()> {
        let entity = Entity::try_from_bits(camera).ok_or(AbyssError::MalformedEntityId(camera))?;
        crate::lighting::set_ambient(self.try_bevy_world_mut()?, entity, ambient)
    }

    /// The ambient light a camera of the game's sees by as its own; see
    /// [`crate::lighting::ambient_of`].
    ///
    /// # Errors
    ///
    /// As [`Self::set_ambient_of`].
    pub fn ambient_of(
        &mut self,
        camera: u64,
    ) -> AbyssResult<Option<crate::lighting::AmbientLighting>> {
        let entity = Entity::try_from_bits(camera).ok_or(AbyssError::MalformedEntityId(camera))?;
        crate::lighting::ambient_of(self.try_bevy_world()?, entity)
    }

    /// Fogs a camera of the game's as `fog` says, or clears it of fog; see
    /// [`crate::render::set_fog`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and as
    /// [`crate::render::set_fog`] says.
    pub fn set_fog_of(
        &mut self,
        camera: u64,
        fog: Option<&crate::render::CameraFog>,
    ) -> AbyssResult<()> {
        let entity = Entity::try_from_bits(camera).ok_or(AbyssError::MalformedEntityId(camera))?;
        crate::render::set_fog(self.try_bevy_world_mut()?, entity, fog)
    }

    /// How a camera of the game's is fogged; see [`crate::render::fog_of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and
    /// [`AbyssError::InvalidFog`] for an entity that is no camera.
    pub fn fog_of(&mut self, camera: u64) -> AbyssResult<Option<crate::render::CameraFog>> {
        let entity = Entity::try_from_bits(camera).ok_or(AbyssError::MalformedEntityId(camera))?;
        crate::render::fog_of(self.try_bevy_world()?, entity)
    }

    /// Gives a camera of the game's the sky `sky` says, or takes its sky away; see
    /// [`crate::sky::set_sky`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and as
    /// [`crate::sky::set_sky`] says.
    pub fn set_sky_of(
        &mut self,
        camera: u64,
        sky: Option<&crate::sky::CameraSky>,
    ) -> AbyssResult<()> {
        let entity = Entity::try_from_bits(camera).ok_or(AbyssError::MalformedEntityId(camera))?;
        crate::sky::set_sky(self.try_bevy_world_mut()?, entity, sky)
    }

    /// The sky a camera of the game's has; see [`crate::sky::sky_of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and
    /// [`AbyssError::InvalidSky`] for an entity that is no camera.
    pub fn sky_of(&mut self, camera: u64) -> AbyssResult<Option<crate::sky::CameraSky>> {
        let entity = Entity::try_from_bits(camera).ok_or(AbyssError::MalformedEntityId(camera))?;
        crate::sky::sky_of(self.try_bevy_world()?, entity)
    }

    /// Gives a camera of the game's the skybox `sky` says, or takes its skybox away; see
    /// [`crate::skybox::set_skybox`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and as
    /// [`crate::skybox::set_skybox`] says.
    pub fn set_skybox_of(
        &mut self,
        camera: u64,
        sky: Option<&crate::skybox::CameraSkybox>,
    ) -> AbyssResult<()> {
        let entity = Entity::try_from_bits(camera).ok_or(AbyssError::MalformedEntityId(camera))?;
        let registry = core::mem::take(&mut self.asset_registry);
        let set = self
            .try_bevy_world_mut()
            .and_then(|world| crate::skybox::set_skybox(world, &registry, entity, sky));
        self.asset_registry = registry;
        set
    }

    /// Starts loading the cubemap the image at `path` is imported as, a sky's, and returns its id;
    /// see [`crate::asset::AssetRegistry::load_cubemap`].
    ///
    /// # Errors
    ///
    /// As [`crate::asset::AssetRegistry::load_cubemap`] says.
    pub fn load_cubemap(&mut self, path: &str) -> AbyssResult<u64> {
        let mut registry = core::mem::take(&mut self.asset_registry);
        let loaded = self.try_bevy_world_mut().and_then(|world| registry.load_cubemap(world, path));
        self.asset_registry = registry;
        loaded
    }

    /// The skybox a camera of the game's has; see [`crate::skybox::skybox_of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and
    /// [`AbyssError::InvalidSky`] for an entity that is no camera.
    pub fn skybox_of(&self, camera: u64) -> AbyssResult<Option<crate::skybox::CameraSkybox>> {
        let entity = Entity::try_from_bits(camera).ok_or(AbyssError::MalformedEntityId(camera))?;
        crate::skybox::skybox_of(self.try_bevy_world()?, &self.asset_registry, entity)
    }

    /// Gives a camera of the game's the bloom `bloom` says, or takes it away; see
    /// [`crate::post::set_bloom`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and as
    /// [`crate::post::set_bloom`] says.
    pub fn set_bloom_of(
        &mut self,
        camera: u64,
        bloom: Option<&crate::post::CameraBloom>,
    ) -> AbyssResult<()> {
        let entity = Entity::try_from_bits(camera).ok_or(AbyssError::MalformedEntityId(camera))?;
        crate::post::set_bloom(self.try_bevy_world_mut()?, entity, bloom)
    }

    /// A camera of the game's bloom; see [`crate::post::bloom_of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and
    /// [`AbyssError::InvalidCameraEffect`] for an entity that is no camera.
    pub fn bloom_of(&mut self, camera: u64) -> AbyssResult<Option<crate::post::CameraBloom>> {
        let entity = Entity::try_from_bits(camera).ok_or(AbyssError::MalformedEntityId(camera))?;
        crate::post::bloom_of(self.try_bevy_world()?, entity)
    }

    /// Gives a camera of the game's the depth of field `depth` says, or takes it away; see
    /// [`crate::post::set_depth_of_field`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and as
    /// [`crate::post::set_depth_of_field`] says.
    pub fn set_depth_of_field_of(
        &mut self,
        camera: u64,
        depth: Option<&crate::post::CameraDepthOfField>,
    ) -> AbyssResult<()> {
        let entity = Entity::try_from_bits(camera).ok_or(AbyssError::MalformedEntityId(camera))?;
        crate::post::set_depth_of_field(self.try_bevy_world_mut()?, entity, depth)
    }

    /// A camera of the game's depth of field; see [`crate::post::depth_of_field_of`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that name no entity, and
    /// [`AbyssError::InvalidCameraEffect`] for an entity that is no camera.
    pub fn depth_of_field_of(
        &mut self,
        camera: u64,
    ) -> AbyssResult<Option<crate::post::CameraDepthOfField>> {
        let entity = Entity::try_from_bits(camera).ok_or(AbyssError::MalformedEntityId(camera))?;
        crate::post::depth_of_field_of(self.try_bevy_world()?, entity)
    }

    /// Confines the engine's camera to a rectangle of the window, in physical pixels.
    ///
    /// `None` fills the window. See [`crate::render::set_viewport`] for why an editor needs this
    /// and why the rectangle is in physical pixels rather than logical ones.
    ///
    /// # Errors
    ///
    /// [`AbyssError::NoRenderer`] if rendering was never enabled.
    pub fn set_camera_viewport(&mut self, rect: Option<(u32, u32, u32, u32)>) -> AbyssResult<()> {
        let camera = self.render_entities.ok_or(AbyssError::NoRenderer)?.camera;

        self.try_bevy_world_mut().and_then(|world| crate::render::set_viewport(world, camera, rect))
    }

    /// Reads everything typed since the last call.
    ///
    /// Unicode scalar values in the order they were typed. See [`crate::input::TextStream`] for
    /// why typing needs its own mechanism rather than more fields on the snapshot, and for what
    /// is deliberately left out of it.
    pub fn read_text(&mut self) -> &[u32] {
        // Taken out and put back for the same reason the asset registry and the paint runtime are:
        // the stream borrows itself mutably while the world is borrowed to read from.
        let mut text = core::mem::take(&mut self.text);

        if let Ok(world) = self.try_bevy_world() {
            text.read(world);
        }

        self.text = text;
        self.text.characters()
    }

    /// Reads every key that went down or came up since the last call, in the order it did.
    ///
    /// See [`crate::input::KeyStream`] for why the snapshot's "these keys moved this frame" is not
    /// enough for a shortcut.
    pub fn read_keys(&mut self) -> &[crate::input::KeyEvent] {
        let mut keys = core::mem::take(&mut self.keys);

        if let Ok(world) = self.try_bevy_world() {
            keys.read(world);
        }

        self.keys = keys;
        self.keys.events()
    }

    /// Reads every file dragged over a window or dropped on it since the last call, in order,
    /// with the UTF-8 their paths are in.
    ///
    /// See [`crate::input::FileDropStream`] for what the platform says of a drag and what it does
    /// not: which files, and not where they were let go of.
    pub fn read_file_drops(&mut self) -> (&[crate::input::FileDrop], &[u8]) {
        let mut drops = core::mem::take(&mut self.drops);

        if let Ok(world) = self.try_bevy_world() {
            drops.read(world);
        }

        self.drops = drops;
        self.drops.drops()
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
        let mut paint = core::mem::take(&mut self.paint);
        let result =
            self.try_bevy_world_mut().and_then(|world| crate::paint::enable(world, &mut paint));
        self.paint = paint;
        self.invalidate();
        result
    }

    /// Puts an RGBA image where batches naming `id` will find it.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidPaintFrame`] if the pixels do not describe an image of that size, and
    /// [`AbyssError::AssetsNotEnabled`] if assets were never enabled.
    pub fn set_paint_texture(
        &mut self,
        id: u32,
        width: u32,
        height: u32,
        pixels: &[u8],
    ) -> AbyssResult<()> {
        self.set_paint_texture_sampled(id, width, height, pixels, false)
    }

    /// [`Self::set_paint_texture`], its pixels drawn as squares however large, where `nearest`
    /// says so; see [`crate::paint::set_texture_sampled`].
    ///
    /// # Errors
    ///
    /// As [`Self::set_paint_texture`].
    pub fn set_paint_texture_sampled(
        &mut self,
        id: u32,
        width: u32,
        height: u32,
        pixels: &[u8],
        nearest: bool,
    ) -> AbyssResult<()> {
        let mut paint = core::mem::take(&mut self.paint);
        let result = self.try_bevy_world_mut().and_then(|world| {
            crate::paint::set_texture_sampled(world, &mut paint, id, width, height, pixels, nearest)
        });
        self.paint = paint;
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
        let mut paint = core::mem::take(&mut self.paint);
        let result = self
            .try_bevy_world_mut()
            .and_then(|world| crate::paint::submit(world, &mut paint, vertices, indices, batches));
        self.paint = paint;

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

    // ------------------------------------------------------------------------------------------
    // Inspection
    // ------------------------------------------------------------------------------------------

    /// Fills `out` with a page of this world's entities and returns `(written, total)`.
    ///
    /// Walks and sorts every entity in the world; see [`crate::inspect::entities`] for why, and
    /// for why this is not a per-frame call on a large one.
    pub fn entities(&self, skip: u32, out: &mut [crate::inspect::EntityRow]) -> (u32, u32) {
        match self.try_bevy_world() {
            Ok(world) => crate::inspect::entities(world, skip, out),
            Err(_) => (0, 0),
        }
    }

    /// The components an entity carries, by id, in the order an inspector lists them: the order
    /// the world registered them in, with a component loaded again where the one it replaced was.
    ///
    /// # A component loaded again
    ///
    /// A game's C# rebuilt with the editor open registers its components again, after everything else,
    /// and [`move_component`](Self::move_component) moves the values across. Listed by id, they would
    /// sink below the rest at every rebuild, so one a move went onto takes the place of the one it came
    /// from.
    ///
    /// # Errors
    ///
    /// [`AbyssError::EntityNotFound`] if the entity is gone or never existed.
    pub fn components_of(&self, entity: u64) -> AbyssResult<Vec<u32>> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let mut components = crate::inspect::components_of(self.try_bevy_world()?, entity)?;

        if !self.places.is_empty() {
            components.sort_by_key(|&component| (self.place_of(component), component));
        }

        Ok(components)
    }

    /// Where a component is listed among an entity's: at its own id, or where the one a move
    /// took its values from was.
    fn place_of(&self, component: u32) -> u32 {
        self.places.get(&component).copied().unwrap_or(component)
    }

    /// Lists `to` where `from` is listed from now on: what a move from one onto the other does.
    /// See [`components_of`](Self::components_of).
    pub(crate) fn take_place(&mut self, to: u32, from: u32) {
        let place = self.place_of(from);
        self.places.insert(to, place);
    }

    /// Stops a declared component's name finding it, if it still does: what a move off it and a
    /// strip do, since no code declares it any more. A name registered again since finds the new
    /// registration, and is left alone.
    ///
    /// The registration itself stays — a world cannot take one back — and so does what it is called
    /// ([`component_name`](Self::component_name)), which is how anything still holding its id says
    /// what it was.
    pub(crate) fn forget_declared_name(&mut self, component: u32) {
        self.dynamic_names.retain(|_, id| *id != component);
        if let Ok(world) = self.try_bevy_world_mut()
            && let Some(mut targets) = world.get_resource_mut::<crate::animation::CurveTargets>()
        {
            targets.retain(|_, (id, _)| id.index() as u32 != component);
        }
    }

    /// The components Bevy puts on an entity along with this one, by id: the components it
    /// requires, and theirs, in the order Bevy inserts them.
    ///
    /// Read from `ComponentInfo::required_components` (bevy_ecs 0.19.1,
    /// `src/component/info.rs:143`), whose ids include what is required of what is required
    /// (`src/component/required.rs:306-309`). An editor hides a marker that arrived this way, since
    /// it came with something shown and nobody sets it, and takes off only what nothing left on
    /// the entity requires.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotRegistered`] for an id that names nothing.
    pub fn required_components(&self, component: u32) -> AbyssResult<Vec<u32>> {
        let info = self
            .try_bevy_world()?
            .components()
            .get_info(ComponentId::new(component as usize))
            .ok_or(AbyssError::ComponentNotRegistered(component))?;

        Ok(info.required_components().iter_ids().map(|id| id.index() as u32).collect())
    }

    /// What a load would give each of `asked` by itself, field by field, were the entity built
    /// from `roots` the way a load builds it: what a scene need not write down. See
    /// [`crate::implied`].
    ///
    /// A root made from bytes starts as [`start_value`](Self::start_value) says, as a load spawns
    /// it; any other is added with its default, as Add Component adds it. Each answer follows the
    /// component's own field table ([`component_fields`](Self::component_fields)) and its enums
    /// ([`crate::choice::choices_of`]).
    ///
    /// Asks Bevy with an entity of its own that is taken away again, so every column pointer
    /// resolved before this is stale, as after any structural change.
    ///
    /// # Errors
    ///
    /// [`AbyssError::EntityNotFound`] for an entity that is gone, and
    /// [`AbyssError::ComponentNotRegistered`] for an id that names nothing.
    pub fn given(
        &mut self,
        entity: u64,
        roots: &[u32],
        asked: &[u32],
    ) -> AbyssResult<Vec<crate::implied::Given>> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;

        let known = |id: u32| {
            self.try_bevy_world()?
                .components()
                .get_info(ComponentId::new(id as usize))
                .map(|_| ComponentId::new(id as usize))
                .ok_or(AbyssError::ComponentNotRegistered(id))
        };

        let mut starts = Vec::with_capacity(roots.len());
        for &root in roots {
            let id = known(root)?;
            let start = if self.is_made_from_bytes(root) {
                let mut bytes = vec![0; self.component_size(root).unwrap_or(0) as usize];
                self.start_value(root, &mut bytes)?;
                crate::implied::Start::Bytes(bytes)
            } else if let Some(item) = self.list_item(root) {
                // Empty, so it owns nothing a copy would share.
                crate::implied::Start::Bytes(item.empty().as_bytes().to_vec())
            } else {
                crate::implied::Start::Default
            };
            starts.push((id, start));
        }

        let tables = asked
            .iter()
            .map(|&id| Ok((known(id)?, self.component_fields(id).unwrap_or_default().to_vec())))
            .collect::<AbyssResult<Vec<_>>>()?;
        let tables = tables.iter().map(|(id, fields)| (*id, fields.as_slice())).collect::<Vec<_>>();

        let answer = crate::implied::given(self.try_bevy_world_mut()?, entity, &starts, &tables)?;
        self.invalidate();
        Ok(answer)
    }

    /// Writes into `out` what a new value of a component made from bytes starts as: its own
    /// default where the engine declares it with one — a transform is the identity — and for one
    /// declared from C# what its declaration said (its field initializers; see
    /// [`set_component_start`](Self::set_component_start)), or zero. The same value Add Component
    /// gives it.
    ///
    /// What a scene load spawns it with, before it writes what the file says: a field the file
    /// leaves out then holds what [`given`](Self::given) compared it with.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotPlainData`] for a component not made from bytes, whose starting
    /// value its own type makes, and [`AbyssError::InvalidLayout`] for an `out` shorter than one
    /// value.
    pub fn start_value(&self, component: u32, out: &mut [u8]) -> AbyssResult<()> {
        // A list's is what a new item of it starts as.
        if let Some(item) = self.list_item(component) {
            let start = &item.start;
            if out.len() < start.len() {
                return Err(AbyssError::InvalidLayout { size: out.len() as u32, align: item.size });
            }
            out[..start.len()].copy_from_slice(start);
            return Ok(());
        }

        self.validate_made_from_bytes(component)?;

        let size =
            self.component_size(component).ok_or(AbyssError::ComponentNotRegistered(component))?;
        if out.len() < size as usize {
            return Err(AbyssError::InvalidLayout { size: out.len() as u32, align: size });
        }

        let out = &mut out[..size as usize];
        match self.engine_component_by_id(component) {
            Some(engine) => (engine.start)(engine.fields, out),
            None => match self.component_starts.get(&component) {
                Some(start) => out.copy_from_slice(start),
                None => out.fill(0),
            },
        }

        Ok(())
    }

    /// Says what a new value of a component a scripting language declared starts as: `start`, one
    /// value's bytes, which a C# struct's constructor made from its field initializers. What
    /// [`start_value`](Self::start_value) gives from then on — Add Component, and a scene load
    /// before it writes what the file says — and what [`spawn_batch`](Self::spawn_batch) and an
    /// insert give a new one. All zero is the same as saying nothing.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotRegistered`] for an id that names nothing, and
    /// [`AbyssError::InvalidLayout`] for a component the engine declares, whose start its own type
    /// makes, or bytes that are not one value of it.
    pub fn set_component_start(&mut self, component: u32, start: &[u8]) -> AbyssResult<()> {
        // A list's is what a new item of it starts as.
        if self.is_list(component) {
            return self.set_list_start(component, start);
        }

        let size =
            self.component_size(component).ok_or(AbyssError::ComponentNotRegistered(component))?;
        if !self.dynamic_components.contains(&component) || start.len() != size as usize {
            return Err(AbyssError::InvalidLayout { size: start.len() as u32, align: size });
        }

        if start.iter().all(|&byte| byte == 0) {
            self.component_starts.remove(&component);
        } else {
            self.component_starts.insert(component, start.into());
        }

        Ok(())
    }

    /// A new value of a plain-data component, as [`start_value`](Self::start_value) gives it for
    /// one declared with a start, and zero for any other.
    fn started_value(&self, id: ComponentId, layout: Layout) -> ZeroedValue {
        match self.component_starts.get(&(id.index() as u32)) {
            Some(start) => ZeroedValue::holding(layout, start),
            None => ZeroedValue::new(layout),
        }
    }

    /// The components every entity in one archetype carries, by id.
    ///
    /// See [`crate::inspect::archetype_components`] for why the answer never changes.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ArchetypeNotFound`] if the number names no archetype this world has built.
    pub fn archetype_components(&self, archetype: u32) -> AbyssResult<Vec<u32>> {
        crate::inspect::archetype_components(self.try_bevy_world()?, archetype)
            .ok_or(AbyssError::ArchetypeNotFound(archetype))
    }

    /// What a component is called: the shortest name that finds it again.
    ///
    /// Bevy's short name — `DirectionalLight` — unless that name finds something else, which
    /// happens two ways: a game declared a component of the same name, which
    /// [`component_by_name`](Self::component_by_name) finds first, or two Rust types share it and
    /// the registry will not guess. Then it is the full type path, which is what a scene file has
    /// to write for the name to come back as this component rather than the other one.
    pub fn component_name(&self, component: u32) -> Option<String> {
        let world = self.try_bevy_world().ok()?;
        let short = crate::inspect::component_name(world, component)?;

        if matches!(self.find_component(&short), Some(Named::Id(found)) if found == component) {
            return Some(short);
        }

        Some(
            crate::reflect::full_name(world, ComponentId::new(component as usize)).unwrap_or(short),
        )
    }

    /// What a component is, as a set of `COMPONENT_*` bits; `None` if the id names nothing.
    ///
    /// See [`crate::inspect::COMPONENT_IS_RUST`] and its neighbors for what each one decides.
    pub fn component_traits(&self, component: u32) -> Option<u32> {
        let info = self
            .try_bevy_world()
            .ok()?
            .components()
            .get_info(ComponentId::new(component as usize))?;

        let mut traits = 0;

        if info.type_id().is_some() {
            traits |= crate::inspect::COMPONENT_IS_RUST;
        }

        if self.is_made_from_bytes(component) {
            traits |= crate::inspect::COMPONENT_IS_PLAIN_DATA;
        }

        if self.is_engine_component(component) {
            traits |= crate::inspect::COMPONENT_IS_ENGINE;
        }

        let world = self.try_bevy_world().ok()?;
        let id = ComponentId::new(component as usize);

        if crate::computed::is_computed(world, id) {
            traits |= crate::inspect::COMPONENT_IS_COMPUTED;
        }

        if self.is_made_from_bytes(component)
            || crate::list::is_list(world, id)
            || crate::reflect::has_default(world, id)
        {
            traits |= crate::inspect::COMPONENT_CAN_BE_ADDED;
        }

        if crate::list::is_list(world, id) {
            traits |= crate::inspect::COMPONENT_IS_LIST;
        }

        if crate::implied::serializes_all_fields(world, id) {
            traits |= crate::inspect::COMPONENT_SERIALIZES_ALL_FIELDS;
        }

        // Asked only of what the registry describes: a table declared by hand, here or in C#,
        // says what it says, and whether its author left something out is not the engine's to
        // know.
        if !self.is_engine_component(component)
            && !self.dynamic_fields.contains_key(&component)
            && crate::reflect::registered_is_complete(world, id) == Some(false)
        {
            traits |= crate::inspect::COMPONENT_IS_PARTIAL;
        }

        Some(traits)
    }

    /// Whether a value of the component may be made from bytes — zeroed at a spawn, or copied in
    /// from a command buffer.
    ///
    /// Everything declared from C#, whose contract is plain data, and the engine's own components,
    /// which it declares plain. Never Bevy's or a plugin's: those hold handles, enums and entities,
    /// and a byte pattern is not a value of them — a zeroed `Mesh3d` is a reference count at
    /// address zero.
    pub fn is_made_from_bytes(&self, component: u32) -> bool {
        self.dynamic_components.contains(&component) || self.is_engine_component(component)
    }

    /// Refuses a component whose values cannot be made from bytes; see
    /// [`is_made_from_bytes`](Self::is_made_from_bytes).
    pub fn validate_made_from_bytes(&self, component: u32) -> AbyssResult<()> {
        if self.is_made_from_bytes(component) {
            Ok(())
        } else {
            Err(AbyssError::ComponentNotPlainData(component))
        }
    }

    /// Puts a component on an entity with a starting value, and reports whether it did.
    ///
    /// The starting value is the type's own default where it has a Rust type Bevy's registry can
    /// make — a light arrives lit and a transform arrives as the identity, with whatever the type
    /// requires alongside — and zero where it was declared from C#, whose values are plain data
    /// and have no constructor to call. That is what the inspector's *Add Component* puts on: the
    /// component, as its author said a new one should be.
    ///
    /// `Ok(false)` when the entity already carries it, which is left untouched.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentHasNoDefault`] for a Rust type the registry cannot make,
    /// [`AbyssError::EntityNotFound`] for an entity that is gone, and whatever
    /// [`validate_table_component`](Self::validate_table_component) says about the id.
    pub fn add_component(&mut self, entity: u64, component: u32) -> AbyssResult<bool> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        self.validate_table_component(component)?;

        let id = ComponentId::new(component as usize);
        let rust = self.try_bevy_world()?.components().get_info(id).and_then(|info| info.type_id());

        let added = if rust.is_some() {
            match crate::reflect::insert_default(self.try_bevy_world_mut()?, entity, id) {
                // The engine's own plain components do not all register a default — `LayoutProbe`
                // is reflected as no component at all — and zero is what the engine already says
                // they start as.
                Err(AbyssError::ComponentHasNoDefault(_))
                    if self.is_engine_component(component) =>
                {
                    self.insert_started(entity, id)?
                }
                other => other?,
            }
        } else {
            self.insert_started(entity, id)?
        };

        if added {
            // A component added moves the entity to another table, so every chunk pointer resolved
            // before this is stale — the same rule every structural change follows.
            self.invalidate();
        }

        Ok(added)
    }

    /// Takes a component off an entity, and reports whether it was there to take.
    ///
    /// Only that component. What it required stays: Bevy's `remove_with_requires` takes every
    /// required component whether or not something else on the entity still needs it (bevy_ecs
    /// 0.19.1, `src/world/entity_access/world_mut.rs:1337-1343`), and which of them may go is the
    /// editor's to decide. Hooks and observers run as they would for any removal, so taking
    /// [`Disabled`](bevy_ecs::entity_disabling::Disabled) off brings back what was under it.
    ///
    /// Any storage: unlike adding one, taking one off makes no value, so a sparse-set component
    /// goes the same way as a table one.
    ///
    /// # Errors
    ///
    /// [`AbyssError::EntityNotFound`] for an entity that is gone,
    /// [`AbyssError::NotAComponent`] for a resource's id, and
    /// [`AbyssError::ComponentNotRegistered`] for an id that names nothing.
    pub fn remove_component(&mut self, entity: u64, component: u32) -> AbyssResult<bool> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;

        // A resource is a component on a hidden entity; see `validate_table_component`.
        if self.resources.contains(&component) {
            return Err(AbyssError::NotAComponent(component));
        }

        let id = ComponentId::new(component as usize);
        if self.try_bevy_world()?.components().get_info(id).is_none() {
            return Err(AbyssError::ComponentNotRegistered(component));
        }

        let mut target = self
            .try_bevy_world_mut()?
            .get_entity_mut(entity)
            .map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;

        if !target.contains_id(id) {
            return Ok(false);
        }

        target.remove_by_id(id);

        // The entity moved to another table; see `add_component`.
        self.invalidate();
        Ok(true)
    }

    /// Every component that could be put on an entity with [`add_component`](Self::add_component),
    /// by the name that finds it again and the crate it comes from — what the inspector's Add
    /// Component list offers.
    ///
    /// Bevy's and every plugin's component types the registry can make a value of, whether or not
    /// this world has registered them yet, and every component declared from C#, whose values are
    /// plain data and start at zero. Not what Bevy works out for itself ([`crate::computed`]),
    /// which nobody adds, and not a type the registry cannot make. Sorted by name.
    ///
    /// # Errors
    ///
    /// Only for a world that has been handed to a host and is not reachable.
    pub fn addable_components(&self) -> AbyssResult<Vec<(String, String)>> {
        let world = self.try_bevy_world()?;
        let mut found: Vec<(String, String)> = Vec::new();

        for makeable in crate::reflect::makeable(world) {
            if crate::computed::is_computed_type(world, makeable.type_id) {
                continue;
            }

            // The name that finds this type again, as `component_name` chooses it: the short one
            // unless that finds something else.
            let name = if self.finds_type(makeable.short, makeable.type_id) {
                makeable.short
            } else {
                makeable.full
            };

            found.push((name.to_string(), makeable.module.to_string()));
        }

        for name in self.dynamic_names.keys() {
            found.push((name.clone(), "game".to_string()));
        }

        found.sort();
        found.dedup_by(|later, earlier| later.0 == earlier.0);
        Ok(found)
    }

    /// The enums a component holds, which its field table cannot describe; see [`crate::choice`].
    ///
    /// Empty for a component declared from C#, and for one Bevy's registry cannot reach.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotRegistered`] for an id that names nothing.
    pub fn component_choices(
        &self,
        component: u32,
    ) -> AbyssResult<std::sync::Arc<[crate::choice::Choice]>> {
        let world = self.try_bevy_world()?;
        let id = ComponentId::new(component as usize);
        if world.components().get_info(id).is_none() {
            return Err(AbyssError::ComponentNotRegistered(component));
        }

        Ok(crate::choice::choices_of(world, id))
    }

    /// What a component's fields say about themselves — how they are shown and what they were
    /// called before; see [`crate::hint`].
    ///
    /// Empty for a component declared from C#, which says all of it on its own side, and for one
    /// Bevy's registry cannot reach.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotRegistered`] for an id that names nothing.
    pub fn field_hints(
        &self,
        component: u32,
    ) -> AbyssResult<std::sync::Arc<[crate::hint::FieldHint]>> {
        let world = self.try_bevy_world()?;
        let id = ComponentId::new(component as usize);
        if world.components().get_info(id).is_none() {
            return Err(AbyssError::ComponentNotRegistered(component));
        }

        Ok(crate::hint::hints_of(world, id))
    }

    /// The value of every enum one entity's component holds, as `(path, JSON)`; see
    /// [`crate::choice::read`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotRegistered`], [`AbyssError::EntityNotFound`] and
    /// [`AbyssError::ComponentNotPresent`].
    pub fn read_choices(&self, entity: u64, component: u32) -> AbyssResult<Vec<(String, String)>> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let world = self.try_bevy_world()?;
        let id = ComponentId::new(component as usize);
        if world.components().get_info(id).is_none() {
            return Err(AbyssError::ComponentNotRegistered(component));
        }

        let mut values = crate::choice::read(world, entity, id)?;

        // A sprite's image, which the world keeps, knowing its file; see `crate::sprite`.
        if crate::sprite::is_sprite(world, id)
            && let Some(json) = crate::sprite::image_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::sprite::IMAGE_CHOICE.to_owned(), json));
        }

        // And a particle emitter's texture, kept as a sprite's image; see `crate::particles::texture`.
        if crate::particles::texture::is_emitter(world, id)
            && let Some(json) =
                crate::particles::texture::texture_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::particles::texture::TEXTURE_CHOICE.to_owned(), json));
        }
        if crate::particles::texture::is_emitter(world, id)
            && let Some(json) =
                crate::particles::material::material_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::particles::material::MATERIAL_CHOICE.to_owned(), json));
        }
        if crate::particles::texture::is_emitter(world, id)
            && let Some(json) =
                crate::particles::mesh::mesh_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::particles::mesh::MESH_CHOICE.to_owned(), json));
        }
        if crate::particles::texture::is_emitter(world, id)
            && let Some(json) =
                crate::particles::trails::trail_texture_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::particles::trails::TRAIL_TEXTURE_CHOICE.to_owned(), json));
        }
        if crate::particles::texture::is_emitter(world, id)
            && let Some(json) =
                crate::particles::trails::trail_material_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::particles::trails::TRAIL_MATERIAL_CHOICE.to_owned(), json));
        }

        // And a Trail's texture and material, kept as an emitter's are; see `crate::trail`.
        if crate::trail::is_trail(world, id)
            && let Some(json) = crate::trail::texture_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::trail::TEXTURE_CHOICE.to_owned(), json));
        }
        if crate::trail::is_trail(world, id)
            && let Some(json) = crate::trail::material_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::trail::MATERIAL_CHOICE.to_owned(), json));
        }

        // And a Line's, kept as a Trail's are; see `crate::line`.
        if crate::line::is_line(world, id)
            && let Some(json) = crate::line::texture_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::line::TEXTURE_CHOICE.to_owned(), json));
        }
        if crate::line::is_line(world, id)
            && let Some(json) = crate::line::material_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::line::MATERIAL_CHOICE.to_owned(), json));
        }

        // And a Tilemap's tile set, kept as a sprite's image is; see `crate::tilemap`.
        if crate::tilemap::is_tilemap(world, id)
            && let Some(json) = crate::tilemap::tileset_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::tilemap::TILESET_CHOICE.to_owned(), json));
        }

        // And a Skybox's cubemap, the same way; see `crate::skybox`.
        if crate::skybox::is_skybox(world, id)
            && let Some(json) = crate::skybox::image_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::skybox::IMAGE_CHOICE.to_owned(), json));
        }

        // And a UI element's, which it keeps as it keeps a sprite's; see `crate::ui::image`.
        if crate::ui::image::is_image_node(world, id)
            && let Some(json) = crate::ui::image::image_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::ui::image::IMAGE_CHOICE.to_owned(), json));
        }

        // And a UI element's material, which it keeps as it keeps an image; see `crate::ui::material`.
        if crate::ui::material::is_material_node(world, id)
            && let Some(json) =
                crate::ui::material::material_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::ui::material::MATERIAL_CHOICE.to_owned(), json));
        }

        // And a document's stylesheets, which it keeps as it keeps an image; see `crate::ui::style`.
        if crate::ui::style::is_style_sheets(world, id)
            && let Some(json) = crate::ui::style::sheets_choice(world, &self.asset_registry, entity)
        {
            values.push((crate::ui::style::SHEETS_CHOICE.to_owned(), json));
        }

        // And a localized text's words as they were written, not as the language in use fills
        // them; see `crate::ui::localized`.
        if world.components().component_id::<bevy_ui::widget::Text>() == Some(id)
            && let Some(written) = crate::ui::localized::written(world, entity)
            && let Some(said) = values.iter_mut().find(|(path, _)| path == "0")
        {
            said.1 = serde_json::to_string(written).unwrap_or_default();
        }

        Ok(values)
    }

    /// Sets the enum at `path` in one entity's component to a value written as JSON; see
    /// [`crate::choice::write`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::ChoiceNotFound`] for a path that names no enum, [`AbyssError::InvalidChoice`]
    /// for a value that is not one of it, and the entity errors [`read_choices`](Self::read_choices)
    /// has.
    pub fn write_choice(
        &mut self,
        entity: u64,
        component: u32,
        path: &str,
        json: &str,
    ) -> AbyssResult<()> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let world = self.try_bevy_world_mut()?;
        let id = ComponentId::new(component as usize);
        if world.components().get_info(id).is_none() {
            return Err(AbyssError::ComponentNotRegistered(component));
        }

        // A sprite's image, which the world keeps, finding the file it names; see `crate::sprite`.
        if path == crate::sprite::IMAGE_CHOICE && crate::sprite::is_sprite(world, id) {
            let mut registry = core::mem::take(&mut self.asset_registry);
            let chosen = self
                .try_bevy_world_mut()
                .and_then(|world| crate::sprite::choose_image(world, &mut registry, entity, json));
            self.asset_registry = registry;
            return chosen;
        }

        // And a particle emitter's mesh.
        if path == crate::particles::mesh::MESH_CHOICE
            && crate::particles::texture::is_emitter(world, id)
        {
            let mut registry = core::mem::take(&mut self.asset_registry);
            let chosen = self.try_bevy_world_mut().and_then(|world| {
                crate::particles::mesh::choose_mesh(world, &mut registry, entity, id, json)
            });
            self.asset_registry = registry;
            return chosen;
        }

        // And a particle emitter's material.
        if path == crate::particles::material::MATERIAL_CHOICE
            && crate::particles::texture::is_emitter(world, id)
        {
            let mut registry = core::mem::take(&mut self.asset_registry);
            let chosen = self.try_bevy_world_mut().and_then(|world| {
                crate::particles::material::choose_material(world, &mut registry, entity, id, json)
            });
            self.asset_registry = registry;
            return chosen;
        }

        // And a particle emitter's trails' texture, and their material.
        if path == crate::particles::trails::TRAIL_TEXTURE_CHOICE
            && crate::particles::texture::is_emitter(world, id)
        {
            let mut registry = core::mem::take(&mut self.asset_registry);
            let chosen = self.try_bevy_world_mut().and_then(|world| {
                crate::particles::trails::choose_trail_texture(
                    world,
                    &mut registry,
                    entity,
                    id,
                    json,
                )
            });
            self.asset_registry = registry;
            return chosen;
        }
        if path == crate::particles::trails::TRAIL_MATERIAL_CHOICE
            && crate::particles::texture::is_emitter(world, id)
        {
            let mut registry = core::mem::take(&mut self.asset_registry);
            let chosen = self.try_bevy_world_mut().and_then(|world| {
                crate::particles::trails::choose_trail_material(
                    world,
                    &mut registry,
                    entity,
                    id,
                    json,
                )
            });
            self.asset_registry = registry;
            return chosen;
        }

        // And a particle emitter's texture.
        if path == crate::particles::texture::TEXTURE_CHOICE
            && crate::particles::texture::is_emitter(world, id)
        {
            let mut registry = core::mem::take(&mut self.asset_registry);
            let chosen = self.try_bevy_world_mut().and_then(|world| {
                crate::particles::texture::choose_texture(world, &mut registry, entity, id, json)
            });
            self.asset_registry = registry;
            return chosen;
        }

        // And a Trail's texture, and its material.
        if path == crate::trail::TEXTURE_CHOICE && crate::trail::is_trail(world, id) {
            let mut registry = core::mem::take(&mut self.asset_registry);
            let chosen = self.try_bevy_world_mut().and_then(|world| {
                crate::trail::choose_texture(world, &mut registry, entity, id, json)
            });
            self.asset_registry = registry;
            return chosen;
        }
        if path == crate::trail::MATERIAL_CHOICE && crate::trail::is_trail(world, id) {
            let mut registry = core::mem::take(&mut self.asset_registry);
            let chosen = self.try_bevy_world_mut().and_then(|world| {
                crate::trail::choose_material(world, &mut registry, entity, id, json)
            });
            self.asset_registry = registry;
            return chosen;
        }

        // And a Line's texture, and its material.
        if path == crate::line::TEXTURE_CHOICE && crate::line::is_line(world, id) {
            let mut registry = core::mem::take(&mut self.asset_registry);
            let chosen = self.try_bevy_world_mut().and_then(|world| {
                crate::line::choose_texture(world, &mut registry, entity, id, json)
            });
            self.asset_registry = registry;
            return chosen;
        }
        if path == crate::line::MATERIAL_CHOICE && crate::line::is_line(world, id) {
            let mut registry = core::mem::take(&mut self.asset_registry);
            let chosen = self.try_bevy_world_mut().and_then(|world| {
                crate::line::choose_material(world, &mut registry, entity, id, json)
            });
            self.asset_registry = registry;
            return chosen;
        }

        // And a Tilemap's tile set.
        if path == crate::tilemap::TILESET_CHOICE && crate::tilemap::is_tilemap(world, id) {
            let mut registry = core::mem::take(&mut self.asset_registry);
            let chosen = self.try_bevy_world_mut().and_then(|world| {
                crate::tilemap::choose_tileset(world, &mut registry, entity, json)
            });
            self.asset_registry = registry;
            return chosen;
        }

        // And a Skybox's cubemap.
        if path == crate::skybox::IMAGE_CHOICE && crate::skybox::is_skybox(world, id) {
            let mut registry = core::mem::take(&mut self.asset_registry);
            let chosen = self
                .try_bevy_world_mut()
                .and_then(|world| crate::skybox::choose_image(world, &mut registry, entity, json));
            self.asset_registry = registry;
            return chosen;
        }

        // And a UI element's.
        if path == crate::ui::image::IMAGE_CHOICE && crate::ui::image::is_image_node(world, id) {
            let mut registry = core::mem::take(&mut self.asset_registry);
            let chosen = self.try_bevy_world_mut().and_then(|world| {
                crate::ui::image::choose_image(world, &mut registry, entity, json)
            });
            self.asset_registry = registry;
            return chosen;
        }

        // And a UI element's material.
        if path == crate::ui::material::MATERIAL_CHOICE
            && crate::ui::material::is_material_node(world, id)
        {
            let mut registry = core::mem::take(&mut self.asset_registry);
            let chosen = self.try_bevy_world_mut().and_then(|world| {
                crate::ui::material::choose_material(world, &mut registry, entity, json)
            });
            self.asset_registry = registry;
            return chosen;
        }

        // And a document's stylesheets.
        if path == crate::ui::style::SHEETS_CHOICE && crate::ui::style::is_style_sheets(world, id) {
            let registry = core::mem::take(&mut self.asset_registry);
            let chosen = self
                .try_bevy_world_mut()
                .and_then(|world| crate::ui::style::choose_sheets(world, &registry, entity, json));
            self.asset_registry = registry;
            return chosen;
        }

        crate::choice::write(world, entity, id, path, json)
    }

    /// Gives the project's interface a theme, the stylesheet every document is styled by beneath its
    /// own: the file `json` names, `{"css":"ui/theme.css","guid":"…"}`, or none for `null`. See
    /// [`crate::ui::style`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidChoice`] for JSON naming no sheet that way.
    pub fn set_ui_theme(&mut self, json: &str) -> AbyssResult<()> {
        let registry = core::mem::take(&mut self.asset_registry);
        let chosen = self
            .try_bevy_world_mut()
            .and_then(|world| crate::ui::style::choose_theme(world, &registry, json));
        self.asset_registry = registry;
        chosen
    }

    /// Reads the stylesheet at `path`, under the asset root, again, and restyles each document it
    /// styles once it is read: what the editor asks as a sheet is saved.
    ///
    /// # Errors
    ///
    /// The world's, where it is gone.
    pub fn reload_style_sheet(&mut self, path: &str) -> AbyssResult<()> {
        crate::ui::style::reload(self.try_bevy_world()?, path);
        Ok(())
    }

    /// Whether a name finds the given Rust type, as [`component_by_name`](Self::component_by_name)
    /// would look it up.
    fn finds_type(&self, name: &str, type_id: core::any::TypeId) -> bool {
        match self.find_component(name) {
            Some(Named::Id(id)) => {
                self.bevy_world()
                    .components()
                    .get_info(ComponentId::new(id as usize))
                    .and_then(|info| info.type_id())
                    == Some(type_id)
            }
            // The registry answered a short name because one type has it, or the engine prefers
            // one of the two that do.
            Some(Named::Unregistered(_)) => {
                crate::reflect::type_named(self.bevy_world(), name) == Some(type_id)
            }
            None => false,
        }
    }

    /// Takes components off an entity and keeps them, under `token`, so that
    /// [`restore_components`](Self::restore_components) can put them back as they were.
    ///
    /// What an undo of *Remove Component* needs: a component is not only numbers — a
    /// `Mesh3d` is an asset handle — so putting it back from what the inspector showed would put
    /// back a default. A value with a Rust type is kept through reflection: cloned if the type can
    /// clone itself (`PartialReflect::reflect_clone`), and otherwise as the dynamic value every
    /// reflected type can make (`to_dynamic`), which inserting rebuilds it from (bevy_reflect
    /// 0.19.1, `src/reflect.rs:312`). A plain-data value is kept as its bytes. A component with
    /// neither is taken off and not kept; the only ones are what Bevy works out, which it works out
    /// again.
    ///
    /// Components the entity does not carry are passed over. Keeping under a token already used
    /// replaces what was kept there: a redo takes the same components again.
    ///
    /// # Errors
    ///
    /// [`AbyssError::EntityNotFound`] for an entity that is gone.
    pub fn take_components(
        &mut self,
        entity: u64,
        components: &[u32],
        token: u64,
    ) -> AbyssResult<u32> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let plain: Vec<bool> =
            components.iter().map(|&component| self.is_made_from_bytes(component)).collect();

        let world = self.try_bevy_world()?;
        let found =
            world.get_entity(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
        let registry = world.get_resource::<bevy_ecs::reflect::AppTypeRegistry>().cloned();

        let mut kept = Vec::new();
        let mut taken = Vec::new();

        for (&component, &plain) in components.iter().zip(&plain) {
            let id = ComponentId::new(component as usize);
            if !found.contains_id(id) {
                continue;
            }

            taken.push(id);

            let info = world
                .components()
                .get_info(id)
                .ok_or(AbyssError::ComponentNotRegistered(component))?;
            let reflected = info.type_id().and_then(|type_id| {
                let registry = registry.as_ref()?.read();
                let reflect =
                    registry.get(type_id)?.data::<bevy_ecs::reflect::ReflectComponent>()?.clone();
                let value = reflect.reflect(found)?;
                let owned = match value.reflect_clone() {
                    Ok(cloned) => cloned.into_partial_reflect(),
                    Err(_) => value.to_dynamic().ok()?,
                };
                Some(Kept::Reflected(type_id, owned))
            });

            if let Some(value) = reflected {
                kept.push(value);
            } else if crate::list::is_list(world, id) {
                let items = crate::list::header(world, entity, id)?.items().to_vec();
                let texts = crate::text::pin_in_items(world, id, &items);
                kept.push(Kept::List(id, items, texts));
            } else if plain {
                let value = found.get_by_id(id).map_err(|_| AbyssError::ComponentNotPresent {
                    entity: entity.to_bits(),
                    component,
                })?;
                // SAFETY: `value` points at a live value of `id`, whose layout is `info.layout()`,
                // and plain data is valid to read as bytes.
                let bytes =
                    unsafe { core::slice::from_raw_parts(value.as_ptr(), info.layout().size()) }
                        .to_vec();
                let texts = crate::text::pin_in(world, id, &bytes);
                kept.push(Kept::Bytes(id, bytes, texts));
            }
        }

        let world = self.try_bevy_world_mut()?;
        let mut target = world.entity_mut(entity);
        for &id in &taken {
            target.remove_by_id(id);
        }

        self.kept.insert(token, kept);

        if !taken.is_empty() {
            // The entity moved to another table; see `add_component`.
            self.invalidate();
        }

        Ok(taken.len() as u32)
    }

    /// Puts back on an entity what [`take_components`](Self::take_components) kept under `token`,
    /// as it was, and keeps it for next time: an undo can be redone and undone again.
    ///
    /// In the reverse of the order they were taken, so that what one component required is back
    /// with its own value before that component is, and Bevy does not put a default there first. A
    /// component the entity already carries again is left as it is. `Ok(0)` for a token nothing is
    /// kept under.
    ///
    /// # Errors
    ///
    /// [`AbyssError::EntityNotFound`] for an entity that is gone.
    pub fn restore_components(&mut self, entity: u64, token: u64) -> AbyssResult<u32> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        let Some(kept) = self.kept.remove(&token) else {
            return Ok(0);
        };

        let restored = self.put_back(entity, &kept);
        self.kept.insert(token, kept);
        let restored = restored?;

        if restored > 0 {
            self.follow_replaced_materials();
            self.invalidate();
        }

        Ok(restored)
    }

    fn put_back(&mut self, entity: Entity, kept: &[Kept]) -> AbyssResult<u32> {
        let world = self.try_bevy_world_mut()?;
        let registry = world.get_resource::<bevy_ecs::reflect::AppTypeRegistry>().cloned();
        let mut restored = 0;

        for value in kept.iter().rev() {
            match value {
                Kept::Reflected(type_id, value) => {
                    let Some(registry) = registry.as_ref() else {
                        continue;
                    };
                    let registry = registry.read();
                    let Some(reflect) = registry.get(*type_id).and_then(|registration| {
                        registration.data::<bevy_ecs::reflect::ReflectComponent>()
                    }) else {
                        continue;
                    };

                    let present = world.components().get_id(*type_id);
                    let mut target = world
                        .get_entity_mut(entity)
                        .map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;

                    if present.is_some_and(|id| target.contains_id(id)) {
                        continue;
                    }

                    reflect.insert(&mut target, value.as_ref(), &registry);
                    restored += 1;
                }
                Kept::Bytes(id, bytes, _) => {
                    let layout = world
                        .components()
                        .get_info(*id)
                        .ok_or(AbyssError::ComponentNotRegistered(id.index() as u32))?
                        .layout();
                    let mut target = world
                        .get_entity_mut(entity)
                        .map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;

                    if target.contains_id(*id) {
                        continue;
                    }

                    let owned = ZeroedValue::new(layout);
                    // SAFETY: `owned` holds `layout.size()` writable bytes, which is how many were
                    // read out of a value of this component, so the copy stays inside both.
                    unsafe {
                        core::ptr::copy_nonoverlapping(
                            bytes.as_ptr(),
                            owned.ptr.as_ptr(),
                            layout.size(),
                        );
                        // SAFETY: the bytes are a value of this plain-data component, copied out of
                        // one; see `insert_started` for the same insertion from a start.
                        target.insert_by_id(*id, owned.owning_ptr());
                    }
                    restored += 1;
                }
                Kept::List(id, items, _) => {
                    let mut header = crate::list::item_of(world, *id)
                        .ok_or(AbyssError::ComponentNotAList(id.index() as u32))?
                        .empty();
                    header.set(items)?;
                    if crate::list::insert(world, entity, *id, header)? {
                        restored += 1;
                    }
                }
            }
        }

        Ok(restored)
    }

    /// Inserts a new value of a plain-data component — what its declaration says it starts as, or
    /// zero — unless the entity already has one.
    fn insert_started(&mut self, entity: Entity, id: ComponentId) -> AbyssResult<bool> {
        if self.is_list(id.index() as u32) {
            return crate::list::insert_empty(self.try_bevy_world_mut()?, entity, id);
        }

        let layout = self
            .try_bevy_world()?
            .components()
            .get_info(id)
            .expect("validated by the caller")
            .layout();
        let value = self.started_value(id, layout);

        let mut target = self
            .try_bevy_world_mut()?
            .get_entity_mut(entity)
            .map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;

        if target.contains_id(id) {
            return Ok(false);
        }

        // SAFETY: `insert_by_id` requires the pointer to reference a valid, owned value of `id`'s
        // component type. The value was allocated with exactly that layout and holds zeroes or a
        // start of one value's bytes, and the caller only reaches here for a component whose
        // values are made from bytes — declared from C# as plain data, or one of the engine's own
        // plain components — for which every such pattern is a value.
        unsafe {
            target.insert_by_id(id, value.owning_ptr());
        }

        Ok(true)
    }

    /// How big one value of a component is, or `None` if the id names nothing.
    pub fn component_size(&self, component: u32) -> Option<u32> {
        crate::inspect::component_size(self.try_bevy_world().ok()?, component)
    }

    /// Finds an engine-owned component by the id Bevy gave it.
    ///
    /// The counterpart of [`engine_component`](Self::engine_component), for a caller that found an
    /// id on an entity and wants to know whether the engine can describe it.
    pub fn engine_component_by_id(&self, component_id: u32) -> Option<EngineComponent> {
        self.engine_components.iter().find(|component| component.id == component_id).copied()
    }

    /// Whether a component was registered through [`ComponentSpec`], and so is plain data.
    ///
    /// The contract that makes a whole-component write sound; see [`crate::inspect`].
    pub fn is_plain_data_component(&self, component_id: u32) -> bool {
        self.dynamic_components.contains(&component_id)
    }

    /// Copies one entity's component into `out` and returns how many bytes were written.
    pub fn read_component(&self, entity: u64, component: u32, out: &mut [u8]) -> AbyssResult<u32> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;
        crate::inspect::read_component(self.try_bevy_world()?, entity, component, out)
    }

    /// Writes `bytes` into one entity's component at `offset`.
    ///
    /// Refused unless the component is plain data by contract or the write lies inside a field the
    /// engine describes. See [`crate::inspect`] for why that rule is what it is.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotWritable`] when the gate refuses, plus the usual
    /// [`AbyssError::EntityNotFound`] and [`AbyssError::ComponentNotPresent`].
    pub fn write_component(
        &mut self,
        entity: u64,
        component: u32,
        offset: u32,
        bytes: &[u8],
    ) -> AbyssResult<()> {
        let entity = Entity::try_from_bits(entity).ok_or(AbyssError::MalformedEntityId(entity))?;

        let size =
            self.component_size(component).ok_or(AbyssError::ComponentNotRegistered(component))?;
        let plain_data = self.is_plain_data_component(component);
        let fields = self.component_fields(component);

        crate::inspect::check_write(
            component,
            size,
            offset,
            bytes.len() as u32,
            plain_data,
            fields,
        )?;
        crate::inspect::write_component(
            self.try_bevy_world_mut()?,
            entity,
            component,
            offset,
            bytes,
        )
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

    /// Mutably borrows the Bevy app, which is how a Bevy plugin is installed.
    ///
    /// # Why this is the whole plugin API
    ///
    /// A narrower `add_plugin` would have to be generic over Bevy's `Plugins` trait and would buy
    /// nothing: a plugin is installed with `app_mut().add_plugins(..)` either way, and everything
    /// else a caller might want — a system in `Update`, a resource, a schedule — is the same `App`
    /// method it would be in any Bevy program. Handing back the `App` keeps one vocabulary instead
    /// of a shadow of it.
    ///
    /// Callers that change the world's shape through here must call
    /// [`invalidate`](Self::invalidate) afterwards; [`update_bevy`](Self::update_bevy) already
    /// does.
    /// # Errors
    ///
    /// As [`app`](Self::app). A plugin cannot be installed into an app Bevy is already running,
    /// which is Bevy's rule rather than this engine's.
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
        match &mut self.hosted {
            Hosted::Owned(app) => Ok(app.world_mut()),
            // SAFETY: as `try_bevy_world`.
            Hosted::Lent(world) => Ok(unsafe { world.as_mut() }),
            Hosted::Driving => Err(AbyssError::AppIsDriving),
            Hosted::Exited => Err(AbyssError::AppExited),
        }
    }

    /// Borrows the underlying Bevy world.
    ///
    /// # Panics
    ///
    /// If the world is unreachable; see [`try_bevy_world`](Self::try_bevy_world). The FFI checks at the
    /// boundary instead; every engine call site runs while the host owns the app or inside a frame
    /// callback, where it cannot happen.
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
    /// the entity stays when the value is removed, for the next insertion to reuse (bevy_ecs
    /// 0.19.1, `src/world/mod.rs:3740-3750` and `:3054-3074`). So those entities are not counted,
    /// whether or not they hold a value.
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

    /// Registers a component type declared by a scripting language, returning its component id.
    pub fn register_component(&mut self, spec: &ComponentSpec) -> AbyssResult<u32> {
        self.register_component_described(spec, &[])
    }

    /// Registers a declared component that can also say where its fields are.
    ///
    /// Without a table a C# component is only a size and an alignment, stored and written whole with
    /// nothing to show; with one it is inspected as `Transform` is. The offsets are the managed
    /// compiler's, measured from a real value; see [`crate::layout::DeclaredField`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidFieldTable`] if the table does not fit the component it describes, and
    /// whatever [`ComponentSpec::layout`] rejects.
    pub fn register_component_described(
        &mut self,
        spec: &ComponentSpec,
        fields: &[crate::layout::DeclaredField],
    ) -> AbyssResult<u32> {
        // Validated before anything is registered, so a bad table leaves the world untouched
        // rather than half-way through a registration nobody can undo.
        crate::layout::validate_fields(fields, spec.size)?;
        let table = self.intern_fields(fields)?;

        let descriptor = spec.descriptor()?;
        let id =
            self.bevy_world_mut().register_component_with_descriptor(descriptor).index() as u32;
        self.hold_texts(id, &table, false);

        // Recorded so an inspector can know this component is plain data by contract; Bevy keeps
        // no such flag, and "has no destructor" is not the same question. See `crate::inspect`.
        self.dynamic_components.insert(id);

        // And by name, which is the only handle a file has on a component. Bevy gives every
        // registration a new id, the same name or not (bevy_ecs 0.19.1,
        // `src/component/register.rs:291`), so a name registered again — a game's scripts built
        // again — names the newest: the component as it is declared now.
        self.dynamic_names.insert(spec.name.clone(), id);

        // And for a clip's curves, which name a field by its component's name and its own; see
        // `crate::animation::CurveTargets`. Only where animation is installed: a resource is an
        // entity, which a world without it would count.
        if let Some(mut targets) =
            self.bevy_world_mut().get_resource_mut::<crate::animation::CurveTargets>()
        {
            targets.insert(
                spec.name.clone(),
                (bevy_ecs::component::ComponentId::new(id as usize), table.clone().into()),
            );
        }

        if !table.is_empty() {
            // Each registration is an id of its own, with a table of its own.
            self.dynamic_fields.insert(id, table);
        }

        Ok(id)
    }

    /// Finds a component by the name it is registered under, whoever declared it.
    ///
    /// **The lookup a file needs:** inside the process everything holds ids, but a saved scene says
    /// `Transform` and `Spin`, and the saving world's ids mean nothing here.
    ///
    /// Engine components first, so a game's own `Transform` does not take over the renderer's name;
    /// then C#-declared ones; then **every component Bevy's type registry knows**, Bevy's and any
    /// plugin's, by short name or full type path (see [`crate::reflect`]), found because it derives
    /// `Reflect`.
    ///
    /// Mutable because a registry type never stored here has no id yet, and is given one when found,
    /// so a query can be built over it before anything carries it.
    pub fn component_by_name(&mut self, name: &str) -> Option<u32> {
        match self.find_component(name)? {
            Named::Id(id) => Some(id),
            Named::Unregistered(reflect) => {
                let world = self.try_bevy_world_mut().ok()?;
                Some(reflect.register_component(world).index() as u32)
            }
        }
    }

    /// Every component of a Rust type that says it was called `name` before, in the order of their
    /// type paths: `#[reflect(@FormerlySerializedAs("Orbit"))]` on the type. See
    /// [`crate::hint::formerly_named`].
    ///
    /// **What a scene asks once nothing answers to a name it holds**: a file written before a
    /// component was renamed names it as it was. A component declared from C# says its old name on
    /// that side, which asks both. Mutable for the reason [`Self::component_by_name`] is: a type
    /// found this way that the world has not stored yet is given an id.
    pub fn components_formerly_named(&mut self, name: &str) -> Vec<u32> {
        let Ok(world) = self.try_bevy_world() else {
            return Vec::new();
        };
        let found = crate::hint::formerly_named(world, name);

        let Ok(world) = self.try_bevy_world_mut() else {
            return Vec::new();
        };
        found
            .into_iter()
            .map(|registered| match registered {
                crate::reflect::Registered::Id(id) => id.index() as u32,
                crate::reflect::Registered::Unregistered(reflect) => {
                    reflect.register_component(world).index() as u32
                }
            })
            .collect()
    }

    /// Finds a component by name, with its size and alignment; the lookup behind a binding.
    ///
    /// # Errors
    ///
    /// [`AbyssError::ComponentNotFound`] when nothing answers to the name.
    pub fn component_lookup(&mut self, name: &str) -> AbyssResult<(u32, u32, u32)> {
        let id = self
            .component_by_name(name)
            .ok_or_else(|| AbyssError::ComponentNotFound(name.to_string()))?;

        let layout = self
            .try_bevy_world()?
            .components()
            .get_info(ComponentId::new(id as usize))
            .ok_or(AbyssError::ComponentNotRegistered(id))?
            .layout();

        Ok((id, layout.size() as u32, layout.align() as u32))
    }

    /// What a name finds, without registering anything.
    fn find_component(&self, name: &str) -> Option<Named> {
        if let Ok(found) = self.engine_component(name) {
            return Some(Named::Id(found.id));
        }

        if let Some(&id) = self.dynamic_names.get(name) {
            return Some(Named::Id(id));
        }

        match crate::reflect::component_named(self.try_bevy_world().ok()?, name)? {
            crate::reflect::Registered::Id(id) => Some(Named::Id(id.index() as u32)),
            crate::reflect::Registered::Unregistered(reflect) => Some(Named::Unregistered(reflect)),
        }
    }

    /// Where a component's fields are, whoever declared it.
    ///
    /// Engine components carry a table from the Rust compiler, declared ones from the managed compiler,
    /// and anything else with a Rust type (Bevy's, a plugin's) one recovered through Bevy's type
    /// registry the first time it is asked. Everything downstream (the write gate, the inspector, the
    /// boundary) asks this and does not care which.
    pub fn component_fields(&self, component: u32) -> Option<&[crate::layout::FieldDescriptor]> {
        if let Some(found) = self.engine_component_by_id(component) {
            return Some(found.fields);
        }

        if let Some(found) = self.dynamic_fields.get(&component) {
            return Some(found);
        }

        let world = self.try_bevy_world().ok()?;
        crate::reflect::registered_fields(world, ComponentId::new(component as usize))
    }

    /// Checks that `component_id` is registered, table-stored, and not a resource.
    pub fn validate_table_component(&self, component_id: u32) -> AbyssResult<()> {
        // Resources are components on hidden entities in Bevy 0.19, so the id spaces overlap and
        // nothing upstream would stop a query from selecting a resource — it would match the
        // entity holding it. Rejecting the crossover here is the only place it can be caught.
        if self.resources.contains(&component_id) {
            return Err(AbyssError::NotAComponent(component_id));
        }

        let info = self
            .bevy_world()
            .components()
            .get_info(ComponentId::new(component_id as usize))
            .ok_or(AbyssError::ComponentNotRegistered(component_id))?;

        if info.storage_type() != StorageType::Table {
            return Err(AbyssError::ComponentNotTableStored(component_id));
        }

        Ok(())
    }

    // ------------------------------------------------------------------------------------------
    // Archetypes
    // ------------------------------------------------------------------------------------------

    /// The archetypes registered against this world.
    pub fn archetypes(&self) -> &ArchetypeRegistry {
        &self.archetypes
    }

    /// Registers a component set that entities can be created with, returning its id.
    ///
    /// Registered up front rather than named per command so the ids are validated at setup
    /// instead of mid-frame, and so the layout arithmetic is computed once.
    pub fn register_archetype(&mut self, components: &[u32]) -> AbyssResult<u32> {
        // The registry validates against `self` while `self.archetypes` is being mutated, which
        // the borrow checker will not allow through `self`. Taking it out keeps the two borrows
        // disjoint; putting it back is unconditional.
        let mut archetypes = core::mem::take(&mut self.archetypes);
        let result = archetypes.register(self, components);
        self.archetypes = archetypes;
        result
    }

    // ------------------------------------------------------------------------------------------
    // Resources
    // ------------------------------------------------------------------------------------------

    /// Registers a resource type, returning its id.
    ///
    /// Registration and insertion are separate because a system can declare access to a resource
    /// before anything has supplied a value, exactly as it can query a component no entity has
    /// yet. See [`crate::resource`] for why this shares the component id space.
    pub fn register_resource(&mut self, spec: &ComponentSpec) -> AbyssResult<u32> {
        let descriptor = spec.descriptor()?;
        let id =
            self.bevy_world_mut().register_component_with_descriptor(descriptor).index() as u32;
        self.resources.insert(id);
        Ok(id)
    }

    /// Checks that `resource_id` was registered as a resource.
    pub fn validate_resource(&self, resource_id: u32) -> AbyssResult<()> {
        if !self.resources.contains(&resource_id) {
            return Err(AbyssError::ResourceNotRegistered(resource_id));
        }

        Ok(())
    }

    /// Inserts a zero-initialized value for the resource, replacing any existing one.
    pub fn insert_resource(&mut self, resource_id: u32) -> AbyssResult<()> {
        self.validate_resource(resource_id)?;

        let id = ComponentId::new(resource_id as usize);
        let layout = self
            .bevy_world_mut()
            .components()
            .get_info(id)
            .expect("validated immediately above")
            .layout();

        let value = ZeroedValue::new(layout);

        // Bevy marks a resource by putting an `IsResource` component on the entity that holds the
        // value; hooks on `IsResource` are what maintain the id-to-entity map that
        // `get_resource_by_id` reads. Upstream documents that a custom resource must add
        // `IsResource` as a *required component* (bevy_ecs 0.19.1,
        // `src/component/register.rs:280`), but the only API for that is typed and needs
        // `R: Default`, which `IsResource` is not — it carries the resource's own id.
        //
        // So the marker is inserted by hand. Skipping it is not a cosmetic omission: without it
        // the value lands on an anonymous entity, the map is never updated, and every later read
        // reports the resource as absent.
        let existing = self.bevy_world_mut().resource_entities().get(id);
        let entity = existing.unwrap_or_else(|| self.bevy_world_mut().spawn_empty().id());

        let mut entity_mut = self.bevy_world_mut().entity_mut(entity);

        // SAFETY: `EntityWorldMut::insert_by_id` requires the pointer to reference a valid, owned
        // value of `id`'s component type. `ZeroedValue` was allocated with exactly that layout
        // and zero-filled, which is valid for the plain-data resources this engine allows.
        unsafe {
            entity_mut.insert_by_id(id, value.owning_ptr());
        }

        // Only on an entity not marked already. One that held the value before keeps the marker
        // when the value is taken away — Stop takes away what a game gave a resource, and the next
        // Play gives it one again — and marking it again replaces the marker, whose hook takes the
        // value off as the marker it replaces goes (bevy_ecs 0.19.1, `src/resource.rs:184-206`):
        // the value just written would be gone at the next flush.
        if existing.is_none() {
            entity_mut.insert(IsResource::new(id));
        }

        // Insertion spawns an entity to hold the value the first time, so the world's shape has
        // changed and outstanding pointers must be treated as stale.
        self.invalidate();
        Ok(())
    }

    /// Whether the resource currently holds a value.
    pub fn has_resource(&self, resource_id: u32) -> bool {
        self.bevy_world().contains_resource_by_id(ComponentId::new(resource_id as usize))
    }

    /// Removes the resource's value. Returns whether there was one.
    pub fn remove_resource(&mut self, resource_id: u32) -> AbyssResult<bool> {
        self.validate_resource(resource_id)?;

        let removed =
            self.bevy_world_mut().remove_resource_by_id(ComponentId::new(resource_id as usize));
        if removed {
            self.invalidate();
        }

        Ok(removed)
    }

    /// Removes the resource's value and the entity Bevy held it on: what a registration nothing
    /// will give a value again is let go of with, as the code that registered it is. Returns
    /// whether it had a value.
    ///
    /// [`remove_resource`](Self::remove_resource) leaves that entity, still marked as the
    /// resource's, for the next value to go on (bevy_ecs 0.19.1, `src/world/mod.rs:3740-3750`),
    /// which is what puts a value back where it was at Stop. A registration let go of would keep
    /// it for good: one more entity at every build of a game's scripts, for each resource they
    /// register. The marker goes first, which takes the resource out of Bevy's map of them
    /// (`src/resource.rs:184-201`), so the entity goes as any other does, where despawning a
    /// resource's own is warned of (`src/resource.rs:203-205`).
    pub fn forget_resource(&mut self, resource_id: u32) -> AbyssResult<bool> {
        let removed = self.remove_resource(resource_id)?;

        let world = self.bevy_world_mut();
        if let Some(entity) = world.resource_entities().get(ComponentId::new(resource_id as usize))
        {
            let mut held = world.entity_mut(entity);
            held.remove::<IsResource>();
            held.despawn();
            self.invalidate();
        }

        Ok(removed)
    }

    /// A raw pointer to the resource's value.
    ///
    /// Valid until the world changes shape, the same rule chunk pointers follow. Inserting a
    /// *different* resource is safe — each lands on its own entity — but removing and re-inserting
    /// this one is not, which is why the version counter covers resources too.
    pub fn resource_ptr(&self, resource_id: u32) -> AbyssResult<*mut u8> {
        self.validate_resource(resource_id)?;

        self.bevy_world()
            .get_resource_by_id(ComponentId::new(resource_id as usize))
            .map(|ptr| ptr.as_ptr().cast_mut())
            .ok_or(AbyssError::ResourceNotInserted(resource_id))
    }

    /// Fetches one pointer per term into `out`, taking the borrows those terms declare.
    ///
    /// The resource half of [`Query::resolve`](crate::Query::resolve): borrows are taken before the
    /// memory is touched and given back with [`release_resources`](Self::release_resources), a system
    /// run being the scope.
    ///
    /// Pointers are resolved *before* any borrow is taken and written only once all succeeded, so a
    /// missing resource leaves no borrows held and `out` is never half-filled; the second pass is a
    /// hash lookup per resource, with no scratch allocation.
    ///
    /// Reports [`AbyssError::ConflictingResourceBorrow`] when borrow checking is on and a term
    /// clashes with a borrow already outstanding.
    pub fn resource_pointers(
        &mut self,
        terms: &[ResourceTerm],
        out: &mut [*mut u8],
    ) -> AbyssResult<()> {
        debug_assert!(out.len() >= terms.len(), "caller must size the output for every term");

        for term in terms {
            self.resource_ptr(term.resource_id)?;
        }

        self.borrows.acquire_resources(terms)?;

        for (slot, term) in out.iter_mut().zip(terms) {
            *slot = self.resource_ptr(term.resource_id)?;
        }

        Ok(())
    }

    /// Gives back the borrows [`resource_pointers`](Self::resource_pointers) took.
    ///
    /// A no-op when borrow checking is off, and harmless when the borrows were never taken — the
    /// ledger is a diagnostic and must not become a second source of failure.
    pub fn release_resources(&mut self, terms: &[ResourceTerm]) {
        self.borrows.release_resources(terms);
    }

    /// Spawns `count` entities, each carrying every component in `component_ids`, each as its
    /// declaration says it starts — a C# struct's field initializers — or zero.
    ///
    /// Zero where nothing says otherwise, as a C#-declared component has no Rust type and no `Default`;
    /// see [`set_component_start`](Self::set_component_start). C# then writes the values through the
    /// chunk pointers.
    ///
    /// # Performance
    ///
    /// Bevy has no type-erased batch-spawn path, so this inserts one entity at a time: a load cost,
    /// not a per-frame one.
    pub fn spawn_batch(&mut self, component_ids: &[u32], count: u32) -> AbyssResult<Vec<Entity>> {
        for &id in component_ids {
            self.validate_table_component(id)?;
            // Zero is a value of plain data and not of anything else; see `is_made_from_bytes`.
            // An empty list owns nothing, so one copied into every entity is a list of each's own.
            if !self.is_list(id) {
                self.validate_made_from_bytes(id)?;
            }
        }

        let ids: Vec<ComponentId> =
            component_ids.iter().map(|&id| ComponentId::new(id as usize)).collect();

        // One source buffer per component, reused for every entity: its start where its declaration
        // gives one, and zeroes otherwise. `insert_by_ids` moves out of each pointer, but these
        // components have no drop and no interior pointers, so the buffer is indistinguishable from
        // a freshly made one every time.
        let mut scratch = Vec::with_capacity(ids.len());
        for &id in &ids {
            let layout = self
                .bevy_world_mut()
                .components()
                .get_info(id)
                .expect("validated immediately above")
                .layout();
            scratch.push(match self.list_item(id.index() as u32) {
                Some(item) => ZeroedValue::holding(layout, item.empty().as_bytes()),
                None => self.started_value(id, layout),
            });
        }

        let mut spawned = Vec::with_capacity(count as usize);
        for _ in 0..count {
            let mut entity = self.bevy_world_mut().spawn_empty();

            // SAFETY: `EntityWorldMut::insert_by_ids` (bevy_ecs 0.19.1,
            // `src/world/entity_access/world_mut.rs:1193`) requires each pointer to point to a
            // valid, owned value of the component at the same index in `ids`. Each `ZeroedValue`
            // was allocated with exactly that component's layout and zero-filled, which is a
            // valid value for the plain-data components this engine allows. The pointers are
            // distinct because `scratch` holds one allocation per component.
            unsafe {
                entity.insert_by_ids(&ids, scratch.iter().map(ZeroedValue::owning_ptr));
            }

            spawned.push(entity.id());
        }

        self.invalidate();
        Ok(spawned)
    }

    /// Despawns an entity, reporting whether there was one to despawn.
    ///
    /// The answer is the return value and not a warning as well, which is what Bevy's own
    /// `despawn` adds (bevy_ecs 0.19.1, `src/world/mod.rs:1598-1605`); see `crate::log`.
    pub fn despawn(&mut self, entity: Entity) -> bool {
        let despawned = self.bevy_world_mut().try_despawn(entity).is_ok();
        if despawned {
            self.invalidate();
        }
        despawned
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

        let mut registry = core::mem::take(&mut self.asset_registry);
        if let Ok(world) = self.try_bevy_world_mut() {
            registry.settle_imports(world);
        }
        self.asset_registry = registry;

        self.asset_registry.retire();
    }
}

/// An owned, zero-filled allocation matching a component's layout.
///
/// Exists so that `insert_by_ids` has something to move from. Handles the zero-sized case, where
/// the global allocator must not be called at all and a dangling but aligned pointer is the
/// correct representation.
pub(crate) struct ZeroedValue {
    ptr: NonNull<u8>,
    layout: Layout,
}

impl ZeroedValue {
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
        // is zero — which a copy of zero bytes allows — and `bytes` cannot overlap a fresh
        // allocation.
        unsafe { core::ptr::copy_nonoverlapping(bytes.as_ptr(), value.ptr.as_ptr(), length) };
        value
    }

    pub(crate) fn owning_ptr(&self) -> OwningPtr<'_> {
        // SAFETY: `self.ptr` is non-null, aligned for `self.layout`, and points to
        // `self.layout.size()` initialized (zero) bytes for as long as `self` is alive, which the
        // returned pointer's lifetime is tied to.
        unsafe { OwningPtr::new(self.ptr) }
    }
}

impl Drop for ZeroedValue {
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

    Entity::try_from_bits(bits).map(Some).ok_or(AbyssError::MalformedEntityId(bits))
}

/// The archetype `entity`'s components are kept by, which a component given or taken changes; `None`
/// for an entity that is gone.
fn archetype_of(world: &World, entity: Entity) -> Option<bevy_ecs::archetype::ArchetypeId> {
    world.get_entity(entity).ok().map(|found| found.archetype().id())
}

mod lists;
mod texts;

#[cfg(test)]
mod tests;
