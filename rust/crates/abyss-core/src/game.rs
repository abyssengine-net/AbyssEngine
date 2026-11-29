//! A game's own Rust plugins, and the one place they are installed.
//!
//! # How a game brings one
//!
//! A game that needs Rust - a system too hot for C#, a crate from Bevy's ecosystem, a component
//! with a handle in it - writes a Bevy [`Plugin`](bevy_app::Plugin) in a crate of its own. That
//! crate is a library that depends on `abyss-ffi`, linked by the game's build into the engine's own
//! library, and names its plugin once:
//!
//! ```ignore
//! abyss_ffi::plugin!(OrbitPlugin);
//! ```
//!
//! The library it builds is the engine *and* the game: every `abyss_*` entry point comes along
//! from `abyss-ffi`, so C# loads it in place of the engine's own library and nothing else about
//! the boundary changes. Every world the engine makes then has the plugin installed - last, after
//! the window, assets and renderer the world was made with, as a Bevy game's plugins come after
//! `DefaultPlugins` (see [`WorldSetup`](crate::WorldSetup)). What it registers is reached as any of
//! Bevy's components are: by name, described, added, written and kept in a scene.
//!
//! # Why one library, and not a plugin loaded beside the engine
//!
//! Loading a second Rust library at run time is what Bevy's own `bevy_dynamic_plugin` did, and
//! Bevy withdrew it as unsound: "Rust does not have a stable ABI and may produce incompatible
//! libraries across Rust versions, or even subsequent compilations" (bevy_dynamic_plugin 0.14.2,
//! `src/lib.rs:12-24`, its last version). A plugin passes Rust types (an `App`, a `World`) across
//! that line, and a second library would carry a second copy of every Bevy static, component
//! registrations included. Linked into one library: one compiler, one Bevy, one set of type ids.
//! The cost is that a game with a Rust plugin builds its native library itself.
//!
//! # Why a list filled at link time
//!
//! The engine cannot call the game's code (the game depends on the engine), and a library has no
//! `main`. So each [`plugin!`](crate::plugin!) leaves an entry in a list the linker assembles:
//! `inventory`, as `bevy_reflect` fills Bevy's type registry under `reflect_auto_register`, on the
//! same platforms (inventory 0.3.24, `src/lib.rs:534-565`: `.init_array` on Linux and the BSDs,
//! `__mod_init_func` on macOS, `.CRT$XCU` on Windows). Nothing has to run first.
//!
//! # Playing, and not
//!
//! An editor has the game open without playing it: the game's entities are there to be edited,
//! and nothing of the game's moves them. **So what a game's plugins put in Bevy's own schedules is
//! kept out of them**, in schedules of the game's, run straight after the engine's schedule of the
//! same name only while [`GamePlay`] says the game is playing. A game on its own always plays; an
//! editor holds it in [`GameMode::Editing`] from before its first frame and plays it at Play.
//!
//! Kept out, not switched off with a run condition: a plugin adds its systems itself, and Bevy has
//! no condition for a whole schedule. Nor can the engine skip `Update` while editing, as its own
//! frame and Bevy's run there (see `crate::app`). So while the plugins are installed, the schedules
//! Bevy runs by name (every label in `MainScheduleOrder` and `FixedMainScheduleOrder`, and the
//! startup ones) are taken out of the world, what the plugins add lands in fresh ones of the same
//! names, and those are the game's. The engine's go back where they were.
//!
//! The game's startup schedules run once, before the first of its frames - at the first frame for
//! a game on its own, and at every Play in an editor, since [`restart`] makes the next frame the
//! game runs its first again. Bevy runs its own startup schedules the same way, once, before the
//! first frame's (bevy_app 0.20.1, `src/main_schedule.rs:290-305`).
//!
//! **What it cannot keep out**: a schedule a plugin adds and runs itself (inserting its own label
//! into `MainScheduleOrder`) runs whether the game plays or not; a game system ordered against one
//! of the engine's (`.after(TransformSystems::Propagate)`) is ordered against nothing, the game's
//! `PostUpdate` running after all of the engine's. And what one of Bevy's plugins adds when a
//! game's plugin adds it is the game's: a plugin the world was not made with (Bevy's UI, its
//! states, a gizmo group of the game's) runs only while the game plays, unless added from a plugin
//! that always runs.
//!
//! # What always runs
//!
//! Some of a game is for the editor as much as for playing - something placed from numbers the
//! inspector edits, a trajectory drawn for whoever lays out a level. A plugin named
//! `plugin!(#[execute_always] Placing)` runs while the game is edited as well as while it plays,
//! on every frame the editor draws.
//!
//! Its schedules are kept apart from the rest of the game's the same way the game's are kept from
//! the engine's, and each runs just before the game's schedule of the same name. Its startup runs
//! once, before the first frame the world has, and not again at every Play: what it made while the
//! game was edited is still there when the game plays. **Pause holds it too**, since a paused game
//! is a game in Play mode, held whole, and a step is one frame of all of it. What it changes while
//! the game is edited stays changed, and what it changes during Play is put back at Stop with
//! everything else.
//!
//! # The game's clock
//!
//! Bevy's clock (`Time`, read in `Update` and after, and `Time<Fixed>`, which `FixedUpdate` runs on)
//! is the game's. An editor's world has run it since the editor opened, so **it starts again from
//! zero at every Play** ([`restart`]): a game's time counts from its start. Its speed and the most
//! one frame may move it are kept.
//!
//! **Pause holds it**, and a step moves it on by one frame. So a step is a whole frame of the
//! engine's, begun before Bevy moves the clock on
//! ([`AbyssWorld::step_game`](crate::world::AbyssWorld::step_game)). While the game is edited the
//! clock runs, for what always runs. `Time<Real>`, the real time since the engine started, is left
//! alone.
//!
//! # A panic
//!
//! **In the editor.** A game's executable is built to abort on a panic (dotnet/build/player*/
//! Cargo.toml.in), where nothing unwinds and so nothing here catches: the engine's hook writes what
//! the panic said, where and its stack to the log (`crate::caught`), and the game ends. The editor's
//! library unwinds, and what follows is what it does with a game being edited there.
//!
//! A system of the game's that panics is reported in the log, and the frame goes on, as it does
//! for a C# system that throws (`Schedule.RunSystem`). Each of the game's schedules runs inside a
//! `catch_unwind`, so a panic goes no further than its schedule; otherwise it would end the loop
//! Bevy runs frames in (see `crate::app`), and a panic in what always runs would keep the game from
//! opening in the editor at all.
//!
//! **How much of that schedule it takes with it is the executor's to say.** The engine's Bevy runs
//! a schedule's systems several at once - its `bevy_ecs` is built with `multi_threaded`, so the
//! default executor is the multi-threaded one (bevy_ecs 0.19.1, `src/schedule/executor/mod.rs:
//! 45-66`) - and that one goes on starting the schedule's other systems and hands the panic on
//! once they are done (`multi_threaded.rs:323-349` and `:305-309`), so only the system that
//! panicked misses the frame, as only a C# system that throws does. The single-threaded executor,
//! which a game can choose for a schedule, stops at a panic, so the systems after it in the
//! schedule wait for the next frame (`single_threaded.rs:151-154`). Catching each system on its own
//! is not open to the engine: a schedule's systems are Bevy's to reach (`src/schedule/node.rs:
//! 36-42`), and so is what an executor would need to run them (`executor/mod.rs:74-107`).
//!
//! The system that panicked runs again next frame, and panics again for as long as whatever made
//! it panic is still there: Bevy counts a system as having run only once it returns
//! (`src/system/function_system.rs:696-698`), so a `Changed` filter goes on matching what it was
//! looking at. So the log says it once in full, with where it was raised, and after that once for
//! every hundred frames in a row. A plugin that panics while it is installed is reported the same
//! way, and the world is made without the rest of that plugin.
//!
//! **What it does not reach**: a system in a schedule the game runs itself, or in the render
//! world, still ends the loop; and a hook or an observer of the game's set off by something the
//! engine is asked to do rather than by one of the game's systems (a component's `on_add`, when the
//! inspector adds it) panics inside the engine's own call, which poisons the world (`abyss_ffi`,
//! *Poisoning*).

use std::panic::{AssertUnwindSafe, catch_unwind};
use std::sync::Once;

pub use bevy_app::App;
use bevy_app::{FixedMainScheduleOrder, MainScheduleOrder};
use bevy_ecs::change_detection::CheckChangeTicks;
use bevy_ecs::prelude::*;
use bevy_ecs::schedule::{InternedScheduleLabel, ScheduleLabel, Schedules};
use bevy_platform::collections::HashMap;
use bevy_time::{Fixed, Time, Virtual};

use crate::caught::Caught;

/// One plugin a game brings, as [`plugin!`](crate::plugin!) writes it down.
pub struct GamePlugin {
    /// What the game called it: the expression given to [`plugin!`](crate::plugin!), as written.
    pub name: &'static str,
    /// The module [`plugin!`](crate::plugin!) was written in, whose crate is the game's: what
    /// tells a resource of the game's from the engine's and Bevy's (see [`crates`]).
    pub module: &'static str,
    /// Adds a fresh value of it to an app.
    pub install: fn(&mut App),
    /// Whether it runs while the game is edited, as well as while it plays: named with
    /// `#[execute_always]`. See the module's *What always runs*.
    pub always: bool,
}

inventory::collect!(GamePlugin);

/// Names a plugin to be installed into every world the engine makes.
///
/// The argument is an expression evaluated once per world, so each world gets a plugin of its
/// own: a unit struct, a struct with settings, or a tuple of plugins that have to be added in a
/// particular order. Plugins named by separate calls are installed in no particular order, which
/// is what a tuple is for.
///
/// **It is installed last, as a Bevy game's plugins come after `DefaultPlugins`**, so what it asks of
/// the app (whether one of Bevy's plugins is there, whether there is a renderer) is answered by the
/// world's window, assets and renderer (see [`WorldSetup`](crate::WorldSetup)). Ask before adding
/// one of Bevy's: one the world has is refused, as Bevy refuses any plugin added twice (bevy_app
/// 0.19.1, `src/app.rs:541-545`), logged, and that plugin's installation ends there (see
/// [`install_one`]); a headless world has no clock until a plugin adds it. What one of Bevy's
/// plugins adds to Bevy's schedules when a game's plugin adds it is the game's, like the rest.
///
/// Its systems run only while the game is playing; see the module's *Playing, and not*. Named with
/// `#[execute_always]` in front, its systems run while the game is edited too; see *What always
/// runs*.
///
/// ```ignore
/// abyss_ffi::plugin!(OrbitPlugin);
/// abyss_ffi::plugin!((PhysicsPlugin { gravity: -9.8 }, AfterPhysicsPlugin));
/// abyss_ffi::plugin!(#[execute_always] OrbitPlacing);
/// ```
#[macro_export]
macro_rules! plugin {
    (#[execute_always] $plugin:expr) => {
        $crate::plugin!(@named $plugin, true);
    };
    (@named $plugin:expr, $always:literal) => {
        $crate::inventory::submit! {
            $crate::game::GamePlugin {
                name: ::core::stringify!($plugin),
                module: ::core::module_path!(),
                install: |app: &mut $crate::game::App| {
                    app.add_plugins($plugin);
                },
                always: $always,
            }
        }
    };
    ($plugin:expr) => {
        $crate::plugin!(@named $plugin, false);
    };
}

/// Every plugin the game named, in no particular order.
pub fn plugins() -> impl Iterator<Item = &'static GamePlugin> {
    inventory::iter::<GamePlugin>.into_iter()
}

/// The crates the game's plugins were named in, once each: whose types are the game's.
///
/// What Stop puts back of a world's resources is the game's, and a resource's type says where it
/// was declared - `abyss_sample_orbit::Turns` - so a resource of a type from one of these crates
/// is the game's; see `crate::snapshot`.
pub fn crates() -> Vec<&'static str> {
    let mut crates: Vec<&'static str> =
        plugins().filter_map(|plugin| plugin.module.split("::").next()).collect();
    crates.sort_unstable();
    crates.dedup();
    crates
}

/// Which of a game's systems run on the world's frames.
///
/// Numbered as the ABI numbers them.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
#[repr(u32)]
pub enum GameMode {
    /// The game is open in an editor and not playing: only what always runs does.
    Editing = 0,
    /// All of it runs. A game on its own is always playing.
    Playing = 1,
    /// None of it runs, what always runs included: a game held in Play mode.
    Paused = 2,
}

impl GameMode {
    /// The mode the ABI numbers `code`, if it numbers one.
    pub fn from_code(code: u32) -> Option<Self> {
        [Self::Editing, Self::Playing, Self::Paused].into_iter().find(|&mode| mode as u32 == code)
    }
}

/// Whether the game is playing: which of its plugins' systems run on the world's frames.
///
/// Every world has one. It says [`GameMode::Playing`], so a game on its own plays from its first
/// frame; an editor says [`GameMode::Editing`] before that frame, and changes it when somebody
/// plays, pauses or stops. See the module's *Playing, and not*.
///
/// A system that runs always reads it to tell editing from playing.
#[derive(Resource, Debug, Clone, Copy, PartialEq, Eq)]
pub struct GamePlay {
    mode: GameMode,
    started: bool,
    always_started: bool,
    stepping: Stepping,
}

/// Where a step of a paused game is; see [`AbyssWorld::step_game`](crate::world::AbyssWorld::step_game).
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
enum Stepping {
    /// No step asked for.
    #[default]
    None,
    /// Asked for: the next frame is it.
    Asked,
    /// This frame is it; the game is held again at the start of the next.
    Taking,
}

impl Default for GamePlay {
    fn default() -> Self {
        Self {
            mode: GameMode::Playing,
            started: false,
            always_started: false,
            stepping: Stepping::None,
        }
    }
}

impl GamePlay {
    /// Which of the game's systems run on the next frame.
    pub fn mode(&self) -> GameMode {
        self.mode
    }

    /// Whether all of the game's systems run on the next frame.
    pub fn is_playing(&self) -> bool {
        self.mode == GameMode::Playing
    }

    /// Whether the game's startup systems have run since it last started.
    pub fn has_started(&self) -> bool {
        self.started
    }
}

/// The schedules a game's plugins put systems in, kept apart from the engine's.
#[derive(Resource, Default)]
struct GameSchedules {
    /// What always runs: the plugins named `#[execute_always]`.
    always: Part,
    /// The rest of the game, which runs only while it plays.
    playing: Part,
}

/// One part of the game's schedules.
#[derive(Default)]
struct Part {
    /// Each by the label of the engine's schedule it runs after.
    schedules: HashMap<InternedScheduleLabel, Kept>,
    /// Its startup schedules, in the order Bevy runs its own.
    startup: Vec<InternedScheduleLabel>,
    /// Whether it is what always runs, which a panic's report says.
    always: bool,
}

/// One of the game's schedules, and how many of its runs in a row a panic has cut short.
struct Kept {
    schedule: Schedule,
    panicked: u32,
}

impl Part {
    fn new(schedules: Vec<Schedule>, startup: &[InternedScheduleLabel], always: bool) -> Self {
        let schedules: HashMap<InternedScheduleLabel, Kept> = schedules
            .into_iter()
            .map(|schedule| (schedule.label(), Kept { schedule, panicked: 0 }))
            .collect();
        let startup =
            startup.iter().copied().filter(|label| schedules.contains_key(label)).collect();

        Self { schedules, startup, always }
    }

    fn has(&self, label: InternedScheduleLabel) -> bool {
        self.schedules.contains_key(&label)
    }

    fn start(&mut self, world: &mut World) {
        for at in 0..self.startup.len() {
            let start = self.startup[at];
            self.run(world, start);
        }
    }

    /// Runs its schedule with this label, if it has one, and reports a panic in it rather than
    /// letting it end the frame; see the module's *A panic*.
    fn run(&mut self, world: &mut World, label: InternedScheduleLabel) {
        let Some(kept) = self.schedules.get_mut(&label) else {
            return;
        };

        // `AssertUnwindSafe`, because what a panicking system leaves is the world as far as the
        // system got - which is what an exception in a C# system leaves, and which Rust promises
        // is still sound to use. What Bevy leaves wrong is its executor's bookkeeping, put right
        // below.
        let Err(payload) = catch_unwind(AssertUnwindSafe(|| kept.schedule.run(world))) else {
            kept.panicked = 0;
            return;
        };

        // Bevy's executors clear what they noted during a run - which systems completed, were
        // skipped, had their conditions evaluated - at the end of it, and a panic skips the end
        // (bevy_ecs 0.19.1, `src/schedule/executor/single_threaded.rs:151-154` and
        // `multi_threaded.rs:305-315`): run again as it is, the schedule would pass over systems
        // it thinks it has already run. Its executor is set up afresh when the schedule is next
        // built (`src/schedule/schedule.rs:601-633`, and `init`, `single_threaded.rs:41-48` and
        // `multi_threaded.rs:151-165`, making every one of those anew), and configuring a set
        // marks it to be built again (`schedule.rs:934-944` and `:1082-1083`). Not `set_executor`,
        // which would do it too, because that would replace an executor the game chose with one
        // it did not.
        kept.schedule.configure_sets(AfterAPanic);

        kept.panicked += 1;
        report(self.always, label, kept.panicked, &Caught::of(&*payload));
    }
}

/// Configured on a game's schedule after a panic in it, for what configuring a set does rather
/// than for the set, which has nothing in it: the schedule is built again, and its executor set up
/// afresh. See [`Part::run`]. Configured again after the next panic, it is the same set, not
/// another (bevy_ecs 0.20.1, `src/schedule/node.rs:821-837`).
#[derive(SystemSet, Debug, Clone, PartialEq, Eq, Hash)]
struct AfterAPanic;

/// Says in the log that one of the game's schedules panicked: the first time in full, and after
/// that one line for every hundred runs in a row, as a C# system that throws is reported.
fn report(always: bool, label: InternedScheduleLabel, times: u32, caught: &Caught) {
    let system =
        if always { "a system that always runs, in the game's" } else { "a system in the game's" };

    if times == 1 {
        bevy_log::error!("{system} {label:?} panicked {caught}");
    } else if times.is_multiple_of(100) {
        bevy_log::error!(
            "{system} {label:?} has now panicked {times} frames in a row: {}",
            caught.message
        );
    }
}

/// Where a game's schedule runs: straight after the engine's schedule with the label inside.
#[derive(ScheduleLabel, Debug, Clone, PartialEq, Eq, Hash)]
struct GameStep(InternedScheduleLabel);

/// Installs every plugin the game named into an app.
///
/// Called for every world, after the engine's own setup and what the world was made with, so a
/// plugin finds the transform, everything else a world always has, and the window, assets and
/// renderer this one has. What the game installed is said once per process in the log, rather
/// than once per world - a test suite makes hundreds.
pub(crate) fn install(app: &mut App) {
    static SAID: Once = Once::new();

    let installed = install_plugins(app, plugins());

    if !installed.is_empty() {
        SAID.call_once(|| {
            let names: Vec<String> = installed
                .iter()
                .map(|plugin| {
                    if plugin.always {
                        format!("{} (always)", plugin.name)
                    } else {
                        plugin.name.to_string()
                    }
                })
                .collect();
            bevy_log::info!("the game's plugins: {}", names.join(", "));
        });
    }
}

/// Installs these plugins, keeping what they add to Bevy's own schedules apart; see the module's
/// *Playing, and not* and *What always runs*. Returns them in the order they were installed: what
/// always runs first, so the rest of the game finds it installed, as it does in an editor.
fn install_plugins<'a>(
    app: &mut App,
    plugins: impl IntoIterator<Item = &'a GamePlugin>,
) -> Vec<&'a GamePlugin> {
    crate::caught::install();
    app.init_resource::<GamePlay>();

    // In the engine's `First`, before Bevy moves its clock on, and in every world: the editor's
    // own demo steps with no game plugins at all.
    app.add_systems(bevy_app::First, stepping.before(bevy_time::TimeSystems));

    let main = app.world().resource::<MainScheduleOrder>();
    let (labels, startup) = (main.labels.clone(), main.startup_labels.clone());
    let fixed = app.world().resource::<FixedMainScheduleOrder>().labels.clone();
    let named: Vec<InternedScheduleLabel> =
        startup.iter().chain(&labels).chain(&fixed).copied().collect();

    let (always, playing): (Vec<&GamePlugin>, Vec<&GamePlugin>) =
        plugins.into_iter().partition(|plugin| plugin.always);

    let engine = take(app, &named);

    for plugin in &always {
        install_one(app, plugin);
    }
    let always_made = take(app, &named);

    for plugin in &playing {
        install_one(app, plugin);
    }
    let playing_made = take(app, &named);

    let mut schedules = app.world_mut().resource_mut::<Schedules>();
    for schedule in engine {
        schedules.insert(schedule);
    }

    let installed: Vec<&GamePlugin> = always.into_iter().chain(playing).collect();

    if always_made.is_empty() && playing_made.is_empty() {
        return installed;
    }

    let game = GameSchedules {
        always: Part::new(always_made, &startup, true),
        playing: Part::new(playing_made, &startup, false),
    };
    let either =
        |label: &InternedScheduleLabel| game.always.has(*label) || game.playing.has(*label);

    // A step after every schedule of the engine's that the game has one of. The game's startup
    // runs inside whichever step comes first, so a game with only startup systems still needs one.
    let mut steps: Vec<InternedScheduleLabel> = labels.iter().copied().filter(either).collect();
    let fixed_steps: Vec<InternedScheduleLabel> = fixed.iter().copied().filter(either).collect();

    if steps.is_empty() && fixed_steps.is_empty() {
        steps.push(bevy_app::Update.intern());
    }

    // Straight into the lists rather than through `insert_after`, which finds its place by
    // comparing labels and would be comparing an interned one with Bevy's own types.
    let mut order = app.world_mut().resource_mut::<MainScheduleOrder>();
    for &label in &steps {
        after(&mut order.labels, label);
    }

    let mut order = app.world_mut().resource_mut::<FixedMainScheduleOrder>();
    for &label in &fixed_steps {
        after(&mut order.labels, label);
    }

    for label in steps.into_iter().chain(fixed_steps) {
        app.add_systems(GameStep(label), move |world: &mut World| step(world, label));
    }

    app.insert_resource(game);

    // Schedules kept anywhere but the world's own `Schedules` are not aged by Bevy, and a system
    // whose ticks are never aged sees changes that are not there after long enough. Bevy's answer
    // for a schedule kept in a resource is this observer (bevy_ecs 0.20.1,
    // `src/change_detection/tick.rs:151-171`).
    app.add_observer(|check: On<CheckChangeTicks>, mut game: ResMut<GameSchedules>| {
        let game = &mut *game;
        for part in [&mut game.always, &mut game.playing] {
            for kept in part.schedules.values_mut() {
                kept.schedule.check_change_ticks(*check);
            }
        }
    });

    installed
}

/// Installs one of the game's plugins, and reports a panic in it rather than letting it end the
/// world being made.
///
/// Bevy keeps an app whole through a plugin that panics while it is built - it takes back its
/// count of plugins being built and leaves a placeholder where the plugin would have been, and
/// only then hands the panic on (bevy_app 0.20.1, `src/app.rs:535-563`) - so the app is caught in
/// the state the plugin left it: what it added before the panic is there, and nothing after.
fn install_one(app: &mut App, plugin: &GamePlugin) {
    if let Err(payload) = catch_unwind(AssertUnwindSafe(|| (plugin.install)(app))) {
        bevy_log::error!(
            "the game's plugin {} panicked while it was installed, {}; what it added before that \
             is kept, and nothing after",
            plugin.name,
            Caught::of(&*payload)
        );
    }
}

/// Takes every schedule with one of these labels out of the app's world.
fn take(app: &mut App, labels: &[InternedScheduleLabel]) -> Vec<Schedule> {
    let mut schedules = app.world_mut().resource_mut::<Schedules>();
    labels.iter().filter_map(|&label| schedules.remove(label)).collect()
}

/// Puts the game's step for `label` straight after it in an order.
fn after(order: &mut Vec<InternedScheduleLabel>, label: InternedScheduleLabel) {
    if let Some(at) = order.iter().position(|&current| current == label) {
        order.insert(at + 1, GameStep(label).intern());
    }
}

/// Runs the game's schedules with this label: what always runs unless the game is paused, and the
/// rest only while it plays - each one's startup first, if this is its first frame.
///
/// What always runs goes first, startup and frame alike, so the rest of the game sees what it did
/// that frame - the same order in an editor, where it has been running since the game was opened,
/// and in a game on its own.
fn step(world: &mut World, label: InternedScheduleLabel) {
    let mode = world.resource::<GamePlay>().mode;
    if mode == GameMode::Paused {
        return;
    }

    // Marked before the startup runs rather than after, so a startup system that fails is not run
    // again every frame.
    let playing = mode == GameMode::Playing;
    let mut play = world.resource_mut::<GamePlay>();
    let start_always = !play.always_started;
    let start_playing = playing && !play.started;
    play.always_started = true;
    play.started |= playing;

    world.resource_scope(|world, mut game: Mut<GameSchedules>| {
        if start_always {
            game.always.start(world);
        }
        if start_playing {
            game.playing.start(world);
        }

        game.always.run(world, label);
        if playing {
            game.playing.run(world, label);
        }
    });
}

/// Says which of the game's systems run, and holds its clock or lets it go with it; see
/// [`AbyssWorld::set_game_mode`](crate::world::AbyssWorld::set_game_mode).
pub(crate) fn set_mode(world: &mut World, mode: GameMode) {
    let mut play = world.get_resource_or_init::<GamePlay>();
    play.mode = mode;
    play.stepping = Stepping::None;
    hold_clock(world, mode == GameMode::Paused);
}

/// Makes the next frame the game plays its first again, its clock at zero; see
/// [`AbyssWorld::restart_game`](crate::world::AbyssWorld::restart_game).
fn restart(world: &mut World) {
    world.get_resource_or_init::<GamePlay>().started = false;
    restart_clock(world);
}

/// Asks for the next frame to be one step of the game; see
/// [`AbyssWorld::step_game`](crate::world::AbyssWorld::step_game).
fn step_next(world: &mut World) {
    world.get_resource_or_init::<GamePlay>().stepping = Stepping::Asked;
}

/// Starts and ends a step of a paused game, at the start of a frame and before Bevy moves its
/// clock on; see [`AbyssWorld::step_game`](crate::world::AbyssWorld::step_game).
pub(crate) fn stepping(world: &mut World) {
    let mut play = world.resource_mut::<GamePlay>();

    match play.stepping {
        Stepping::None => {}
        Stepping::Asked => {
            play.mode = GameMode::Playing;
            play.stepping = Stepping::Taking;

            // A game that has not started plays its first frame at time zero, as the first frame
            // after Play does; one that has is let have a frame of its time.
            if play.started {
                hold_clock(world, false);
            }
        }
        Stepping::Taking => {
            play.mode = GameMode::Paused;
            play.stepping = Stepping::None;
            hold_clock(world, true);
        }
    }
}

/// Holds the game's clock, or lets it go. Nothing to do in a world with no clock.
///
/// The clock is Bevy's virtual time: what `Time` reads in `Update` and after, and what moves
/// `Time<Fixed>`, and so `FixedUpdate`, on. Held, it moves on by nothing each frame.
fn hold_clock(world: &mut World, held: bool) {
    if let Some(mut clock) = world.get_resource_mut::<Time<Virtual>>() {
        if held {
            clock.pause();
        } else {
            clock.unpause();
        }
    }
}

/// Puts the game's clock back to zero: `Time`, and `Time<Fixed>`, which `FixedUpdate` reads.
///
/// Keeps how fast it runs, how far one frame may move it, and whether it is held. `Time` is set
/// too, since Bevy set it from the clock at the start of the frame, and the game's systems read it
/// for the rest of this one.
fn restart_clock(world: &mut World) {
    if let Some(mut clock) = world.get_resource_mut::<Time<Virtual>>() {
        let mut fresh = Time::<Virtual>::from_max_delta(clock.max_delta());
        fresh.set_relative_speed_f64(clock.relative_speed_f64());
        if clock.is_paused() {
            fresh.pause();
        }
        *clock = fresh;

        if let Some(mut time) = world.get_resource_mut::<Time>() {
            *time = fresh.as_generic();
        }
    }

    if let Some(mut fixed) = world.get_resource_mut::<Time<Fixed>>() {
        let timestep = fixed.timestep();
        *fixed = Time::<Fixed>::from_duration(timestep);
    }
}

impl crate::world::AbyssWorld {
    /// Which of the game's systems run on this world's frames; see [`GamePlay`].
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world`](Self::try_bevy_world).
    pub fn game_mode(&self) -> crate::AbyssResult<GameMode> {
        Ok(self
            .try_bevy_world()?
            .get_resource::<GamePlay>()
            .map_or(GameMode::Playing, GamePlay::mode))
    }

    /// Says which of the game's systems run on this world's frames.
    ///
    /// Takes effect from the next of the game's schedules to run, which may be later in this very
    /// frame: set from inside the engine's `Update`, the game's `Update` and what follows it run in
    /// the same frame.
    ///
    /// The game's clock goes with it: held while the game is paused, and running otherwise. See the
    /// module's *The game's clock*. A step asked for and not yet over is forgotten.
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world_mut`](Self::try_bevy_world_mut).
    pub fn set_game_mode(&mut self, mode: GameMode) -> crate::AbyssResult<()> {
        set_mode(self.try_bevy_world_mut()?, mode);
        Ok(())
    }

    /// Makes the next frame the game plays its first again: its startup systems run before it, as
    /// they did before its first, and its clock starts again from zero. What an editor does at
    /// every Play. What always runs is not started again; it has been running all along.
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world_mut`](Self::try_bevy_world_mut).
    pub fn restart_game(&mut self) -> crate::AbyssResult<()> {
        restart(self.try_bevy_world_mut()?);
        Ok(())
    }

    /// Lets the game have the whole of the next frame, and holds it again at the start of the one
    /// after: what Step does, moving a paused game forward by one frame.
    ///
    /// **The whole of a frame, from its start**, so the game's clock moves on by that frame, as it
    /// would have had the game been playing. Started from the middle of a frame, from the editor's
    /// `Update`, Bevy would already have moved a held clock on by nothing, and the game's `Update`
    /// would see a frame no time passed in. A game not yet started, stepped from the scene, plays
    /// its first frame at time zero, as the first frame after Play does.
    ///
    /// Asked while the game plays, it is held after the next frame. Setting the mode forgets it.
    ///
    /// # Errors
    ///
    /// As [`try_bevy_world_mut`](Self::try_bevy_world_mut).
    pub fn step_game(&mut self) -> crate::AbyssResult<()> {
        step_next(self.try_bevy_world_mut()?);
        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use core::time::Duration;

    use bevy_app::{PostUpdate, Startup, Update};

    use super::*;

    /// How many times each of a counting plugin's systems has run.
    #[derive(Resource, Default, Debug, PartialEq, Eq)]
    struct Ran {
        startup: u32,
        update: u32,
        post_update: u32,
    }

    /// Counts its frames in three schedules.
    const COUNTING: GamePlugin = GamePlugin {
        name: "Counting",
        module: module_path!(),
        install: |app| {
            app.init_resource::<Ran>()
                .add_systems(Startup, |mut ran: ResMut<Ran>| ran.startup += 1)
                .add_systems(Update, |mut ran: ResMut<Ran>| ran.update += 1)
                .add_systems(PostUpdate, |mut ran: ResMut<Ran>| ran.post_update += 1);
        },
        always: false,
    };

    /// How many times each of an always-running plugin's systems has run, and what the rest of
    /// the game had counted when its `Update` ran.
    #[derive(Resource, Default, Debug, PartialEq, Eq)]
    struct Tooled {
        startup: u32,
        update: u32,
        game_updates_seen: Vec<u32>,
    }

    /// Counts its frames, running always.
    const TOOLING: GamePlugin = GamePlugin {
        name: "Tooling",
        module: module_path!(),
        install: |app| {
            app.init_resource::<Tooled>()
                .add_systems(Startup, |mut tooled: ResMut<Tooled>| tooled.startup += 1)
                .add_systems(Update, |mut tooled: ResMut<Tooled>, ran: Option<Res<Ran>>| {
                    tooled.update += 1;
                    tooled.game_updates_seen.push(ran.map_or(0, |ran| ran.update));
                });
        },
        always: true,
    };

    /// Counts the engine's own frames, in the engine's `Update`.
    #[derive(Resource, Default)]
    struct EngineFrames(u32);

    fn app_with(plugins: &[GamePlugin]) -> App {
        let mut app = App::new();
        app.init_resource::<EngineFrames>()
            .add_systems(Update, |mut frames: ResMut<EngineFrames>| frames.0 += 1);
        install_plugins(&mut app, plugins);
        app
    }

    fn ran(app: &App) -> (u32, u32, u32) {
        let ran = app.world().resource::<Ran>();
        (ran.startup, ran.update, ran.post_update)
    }

    fn tooled(app: &App) -> (u32, u32) {
        let tooled = app.world().resource::<Tooled>();
        (tooled.startup, tooled.update)
    }

    fn set_mode(app: &mut App, mode: GameMode) {
        super::set_mode(app.world_mut(), mode);
    }

    fn frames(app: &mut App, count: usize) {
        for _ in 0..count {
            app.update();
        }
    }

    /// What a panicking system says when it panics; nothing, and it does not.
    #[derive(Resource, Default)]
    struct Says(Option<&'static str>);

    /// How many times each of a panicking plugin's systems was started: the one that panics, and
    /// one each side of it.
    #[derive(Resource, Default, Debug, PartialEq, Eq)]
    struct Panicky {
        before: u32,
        tried: u32,
        after: u32,
    }

    fn panicky(app: &mut App) {
        app.init_resource::<Says>().init_resource::<Panicky>().add_systems(
            Update,
            (
                |mut panicky: ResMut<Panicky>| panicky.before += 1,
                |mut panicky: ResMut<Panicky>, says: Res<Says>| {
                    panicky.tried += 1;
                    if let Some(said) = says.0 {
                        panic!("{said}");
                    }
                },
                |mut panicky: ResMut<Panicky>| panicky.after += 1,
            )
                .chain(),
        );
    }

    /// Panics in its `Update` whenever [`Says`] has something to say, between two that do not.
    const PANICKING: GamePlugin =
        GamePlugin { name: "Panicking", module: module_path!(), install: panicky, always: false };

    /// The same, on the executor that runs one system at a time, which a game can choose.
    const PANICKING_ONE_AT_A_TIME: GamePlugin = GamePlugin {
        name: "PanickingOneAtATime",
        module: module_path!(),
        install: |app| {
            panicky(app);
            app.edit_schedule(Update, |schedule| {
                schedule.set_executor(bevy_ecs::schedule::SingleThreadedExecutor::new());
            });
        },
        always: false,
    };

    /// The same, on the executor that runs several at once: the engine's own.
    const PANICKING_SEVERAL_AT_ONCE: GamePlugin = GamePlugin {
        name: "PanickingSeveralAtOnce",
        module: module_path!(),
        install: |app| {
            panicky(app);
            app.edit_schedule(Update, |schedule| {
                schedule.set_executor(bevy_ecs::schedule::MultiThreadedExecutor::new());
            });
        },
        always: false,
    };

    /// The same, running always.
    const PANICKING_ALWAYS: GamePlugin = GamePlugin {
        name: "PanickingAlways",
        module: module_path!(),
        install: panicky,
        always: true,
    };

    /// An app whose game panics with this message, and where the log was when it was made.
    fn panicking_app(plugins: &[GamePlugin], says: &'static str) -> (App, u64) {
        crate::log::install();
        let from = crate::log::latest();

        let mut app = app_with(plugins);
        app.insert_resource(Says(Some(says)));
        (app, from)
    }

    fn panicky_counts(app: &App) -> (u32, u32, u32) {
        let panicky = app.world().resource::<Panicky>();
        (panicky.before, panicky.tried, panicky.after)
    }

    /// What the log has said since `from` that has `text` in it.
    ///
    /// Other tests write to the same log at the same time, so each looks for what only it says.
    fn said_since(from: u64, text: &str) -> Vec<(crate::log::Severity, String)> {
        let mut found = Vec::new();
        let mut after = from;

        while let Some((sequence, said)) = crate::log::read_after(after, |entry, _| {
            (entry.sequence, (entry.severity, entry.message.clone()))
        }) {
            after = sequence;
            if said.1.contains(text) {
                found.push(said);
            }
        }

        found
    }

    #[test]
    fn a_panic_in_a_game_s_system_is_reported_and_the_frame_goes_on() {
        let (mut app, from) = panicking_app(&[PANICKING], "the game's own panic, every frame");

        frames(&mut app, 5);

        // Whether what comes after it in the same schedule runs is the executor's to say; see the
        // two tests after this one.
        let (before, tried, _) = panicky_counts(&app);
        assert_eq!((before, tried), (5, 5), "every frame, the one that panics included");
        assert_eq!(app.world().resource::<EngineFrames>().0, 5, "and the engine's frame with it");

        let said = said_since(from, "the game's own panic, every frame");
        assert_eq!(said.len(), 1, "said once, not every frame: {said:?}");
        let (severity, message) = &said[0];
        assert_eq!(*severity, crate::log::Severity::Error);
        assert!(
            message.starts_with(&format!("a system in the game's Update panicked at {}:", file!())),
            "with where it was raised: {message}",
        );
        assert!(message.ends_with(": the game's own panic, every frame"), "{message}");
    }

    /// The single-threaded executor leaves what it noted during a run behind when a system
    /// panics, and would pass over every system it thinks it ran on the next frame. And the
    /// executor set up afresh is the one the game chose: the engine's would run what comes after
    /// the panic.
    #[test]
    fn one_at_a_time_a_panic_ends_its_schedule_s_frame_and_the_next_starts_afresh() {
        let (mut app, from) =
            panicking_app(&[PANICKING_ONE_AT_A_TIME], "one at a time, panicking every frame");

        frames(&mut app, 5);

        assert_eq!(
            panicky_counts(&app),
            (5, 5, 0),
            "all five frames from the start, and nothing after the panic in any of them",
        );
        assert_eq!(said_since(from, "one at a time, panicking every frame").len(), 1);
    }

    /// The multi-threaded executor goes on with the rest of the schedule, and leaves what it noted
    /// behind too.
    #[test]
    fn several_at_once_a_panic_ends_only_the_system_and_the_executor_is_the_game_s_still() {
        let (mut app, from) =
            panicking_app(&[PANICKING_SEVERAL_AT_ONCE], "several at once, panicking every frame");

        frames(&mut app, 5);

        assert_eq!(panicky_counts(&app), (5, 5, 5), "every system, every frame");
        let said = said_since(from, "several at once, panicking every frame");
        assert_eq!(said.len(), 1, "{said:?}");
        assert!(
            said[0]
                .1
                .starts_with(&format!("a system in the game's Update panicked at {}:", file!())),
            "found where it was raised, on the task pool's thread: {said:?}"
        );
    }

    #[test]
    fn a_system_that_goes_on_panicking_is_said_once_a_hundred_frames() {
        let says = "a panic that goes on and on";
        let (mut app, from) = panicking_app(&[PANICKING], says);

        frames(&mut app, 250);
        let said: Vec<String> = said_since(from, says).into_iter().map(|(_, text)| text).collect();
        assert_eq!(said.len(), 3, "{said:#?}");
        assert!(said[0].contains("panicked at"));
        assert_eq!(
            said[1..],
            [
                format!(
                    "a system in the game's Update has now panicked 100 frames in a row: {says}"
                ),
                format!(
                    "a system in the game's Update has now panicked 200 frames in a row: {says}"
                ),
            ],
        );

        // A frame without one, and the count starts again: the next is said in full.
        app.insert_resource(Says(None));
        app.update();
        app.insert_resource(Says(Some(says)));
        frames(&mut app, 99);
        let said = said_since(from, says);
        assert_eq!(said.len(), 4, "{said:#?}");
        assert!(said[3].1.contains("panicked at"), "{said:#?}");
    }

    #[test]
    fn a_panic_in_what_always_runs_leaves_the_rest_of_the_game_to_run() {
        let (mut app, from) =
            panicking_app(&[PANICKING_ALWAYS, COUNTING], "always running, always panicking");
        set_mode(&mut app, GameMode::Editing);
        frames(&mut app, 3);

        set_mode(&mut app, GameMode::Playing);
        frames(&mut app, 3);

        let (before, tried, _) = panicky_counts(&app);
        assert_eq!((before, tried), (6, 6));
        assert_eq!(ran(&app), (1, 3, 3), "the rest of the game started and ran every frame");

        let said = said_since(from, "always running, always panicking");
        assert_eq!(said.len(), 1, "{said:?}");
        assert!(
            said[0].1.starts_with("a system that always runs, in the game's Update panicked at"),
            "{said:?}"
        );
    }

    /// Counts its startup, and panics in it.
    const STARTUP_PANICKING: GamePlugin = GamePlugin {
        name: "StartupPanicking",
        module: module_path!(),
        install: |app| {
            app.init_resource::<Ran>().add_systems(Startup, |mut ran: ResMut<Ran>| {
                ran.startup += 1;
                panic!("a startup that panics, started once");
            });
        },
        always: false,
    };

    #[test]
    fn a_startup_that_panics_is_said_and_not_run_again() {
        crate::log::install();
        let from = crate::log::latest();
        let mut app = app_with(&[STARTUP_PANICKING]);

        frames(&mut app, 3);

        assert_eq!(ran(&app).0, 1);
        assert_eq!(app.world().resource::<EngineFrames>().0, 3);
        let said = said_since(from, "a startup that panics, started once");
        assert_eq!(said.len(), 1, "{said:?}");
        assert!(said[0].1.starts_with("a system in the game's Startup panicked at"), "{said:?}");
    }

    /// What a plugin that panics while it is built had added by then.
    #[derive(Resource, Default)]
    struct Halfway;

    /// Adds [`Halfway`], panics, and would have added a system after.
    struct Breaks;

    impl bevy_app::Plugin for Breaks {
        fn build(&self, app: &mut App) {
            app.init_resource::<Halfway>();
            panic!("a plugin that breaks halfway");
        }
    }

    const BREAKING: GamePlugin = GamePlugin {
        name: "Breaks",
        module: module_path!(),
        install: |app| {
            app.add_plugins(Breaks);
        },
        always: false,
    };

    #[test]
    fn a_plugin_that_panics_while_it_is_installed_is_said_and_the_rest_are_installed() {
        crate::log::install();
        let from = crate::log::latest();
        let mut app = App::new();
        app.init_resource::<EngineFrames>();

        let installed = install_plugins(&mut app, &[BREAKING, COUNTING]);
        assert_eq!(installed.len(), 2);

        // Bevy's own last steps for a plugin pass over the one that panicked.
        app.finish();
        app.cleanup();
        frames(&mut app, 2);

        assert!(app.world().contains_resource::<Halfway>(), "what it added before is kept");
        assert_eq!(ran(&app), (1, 2, 2), "and the rest of the game runs");

        let said = said_since(from, "a plugin that breaks halfway");
        assert_eq!(said.len(), 1, "{said:?}");
        assert!(
            said[0].1.starts_with(&format!(
                "the game's plugin Breaks panicked while it was installed, at {}:",
                file!()
            )),
            "{said:?}"
        );
    }

    // -----------------------------------------------------------------------------------------
    // What a world is made with, which a game's plugins find
    // -----------------------------------------------------------------------------------------

    /// What a game's plugin found of the app it was installed into.
    #[derive(Resource)]
    struct Found {
        asset_plugin: bool,
        asset_server: bool,
    }

    /// Looks for Bevy's asset plugin, and says what it found.
    const LOOKING: GamePlugin = GamePlugin {
        name: "Looking",
        module: module_path!(),
        install: |app| {
            let found = Found {
                asset_plugin: app.is_plugin_added::<bevy_asset::AssetPlugin>(),
                asset_server: app.world().contains_resource::<bevy_asset::AssetServer>(),
            };
            app.insert_resource(found);
        },
        always: false,
    };

    /// Put in by a plugin once it is past adding Bevy's asset plugin.
    #[derive(Resource, Default)]
    struct PastIt;

    /// Adds Bevy's asset plugin if it is not there, as a plugin from Bevy's ecosystem does.
    const ASKING: GamePlugin = GamePlugin {
        name: "Asking",
        module: module_path!(),
        install: |app| {
            if !app.is_plugin_added::<bevy_asset::AssetPlugin>() {
                app.add_plugins(bevy_asset::AssetPlugin::default());
            }
            app.init_resource::<PastIt>();
        },
        always: false,
    };

    /// Adds Bevy's asset plugin without asking.
    const ADDING: GamePlugin = GamePlugin {
        name: "Adding",
        module: module_path!(),
        install: |app| {
            app.add_plugins(bevy_asset::AssetPlugin::default());
            app.init_resource::<PastIt>();
        },
        always: false,
    };

    /// A world made with `setup`, with these plugins as the game's.
    fn made(setup: &crate::WorldSetup, plugins: &'static [GamePlugin]) -> crate::AbyssWorld {
        crate::AbyssWorld::built(setup, |app| {
            install_plugins(app, plugins);
        })
    }

    /// Where the world's asset server reads from, as the plugin that made it was told.
    fn asset_root(world: &crate::AbyssWorld) -> Vec<String> {
        let app = world.app().expect("the host still owns the app");
        app.get_added_plugins::<bevy_asset::AssetPlugin>()
            .iter()
            .map(|plugin| plugin.file_path.clone())
            .collect()
    }

    #[test]
    fn a_game_s_plugin_finds_what_the_world_was_made_with() {
        let world = made(&crate::WorldSetup::assets(None), &[LOOKING]);
        let found = world.bevy_world().resource::<Found>();
        assert!(found.asset_plugin, "the asset plugin was in before the game's");
        assert!(found.asset_server, "and so was what it made");

        let world = made(&crate::WorldSetup::default(), &[LOOKING]);
        let found = world.bevy_world().resource::<Found>();
        assert!(!found.asset_plugin && !found.asset_server, "and nothing it was not made with");
    }

    #[test]
    fn a_game_s_plugin_that_asks_first_leaves_the_world_s_own_in_place() {
        let world = made(&crate::WorldSetup::assets(Some("the-game")), &[ASKING]);

        assert!(world.bevy_world().contains_resource::<PastIt>());
        assert_eq!(asset_root(&world), ["the-game"], "one asset plugin, and the world's");

        // With nothing to find, it adds its own, as it would in any Bevy app.
        let world = made(&crate::WorldSetup::default(), &[ASKING]);
        assert!(world.bevy_world().contains_resource::<PastIt>());
        assert_eq!(asset_root(&world), [bevy_asset::AssetPlugin::default().file_path]);
    }

    #[test]
    fn a_game_s_plugin_that_adds_one_the_world_has_is_refused_as_bevy_refuses_it() {
        crate::log::install();
        let from = crate::log::latest();

        let world = made(&crate::WorldSetup::assets(Some("the-game")), &[ADDING]);

        assert!(!world.bevy_world().contains_resource::<PastIt>(), "its installation ends there");
        assert_eq!(asset_root(&world), ["the-game"], "and the world's asset plugin is untouched");

        let said = said_since(from, "the game's plugin Adding panicked while it was installed");
        assert_eq!(said.len(), 1, "{said:?}");
        assert!(said[0].1.contains("plugin was already added in application"), "{said:?}");
    }

    #[test]
    fn a_game_on_its_own_plays_from_its_first_frame() {
        let mut app = app_with(&[COUNTING]);

        frames(&mut app, 3);

        assert_eq!(ran(&app), (1, 3, 3), "startup once, then every frame");
        assert_eq!(app.world().resource::<EngineFrames>().0, 3);
    }

    #[test]
    fn a_game_being_edited_runs_nothing_and_the_engine_runs_regardless() {
        let mut app = app_with(&[COUNTING]);
        set_mode(&mut app, GameMode::Editing);

        frames(&mut app, 3);

        assert_eq!(ran(&app), (0, 0, 0), "not even its startup");
        assert_eq!(app.world().resource::<EngineFrames>().0, 3, "the engine's Update is its own");
        assert!(!app.world().resource::<GamePlay>().has_started());
    }

    #[test]
    fn a_game_started_later_runs_its_startup_first_and_a_pause_keeps_it_started() {
        let mut app = app_with(&[COUNTING]);
        set_mode(&mut app, GameMode::Editing);
        app.update();

        set_mode(&mut app, GameMode::Playing);
        frames(&mut app, 2);
        assert_eq!(ran(&app), (1, 2, 2));

        set_mode(&mut app, GameMode::Paused);
        app.update();
        set_mode(&mut app, GameMode::Playing);
        app.update();
        assert_eq!(ran(&app), (1, 3, 3), "a pause is not a restart");
    }

    #[test]
    fn a_restarted_game_runs_its_startup_again() {
        let mut app = app_with(&[COUNTING]);
        app.update();

        app.world_mut().resource_mut::<GamePlay>().started = false;
        app.update();

        assert_eq!(ran(&app), (2, 2, 2));
    }

    #[test]
    fn what_always_runs_runs_while_the_game_is_edited_and_the_rest_waits() {
        let mut app = app_with(&[COUNTING, TOOLING]);
        set_mode(&mut app, GameMode::Editing);

        frames(&mut app, 3);

        assert_eq!(tooled(&app), (1, 3), "started once, then every frame");
        assert_eq!(ran(&app), (0, 0, 0));
    }

    #[test]
    fn playing_runs_what_always_runs_first_and_does_not_start_it_again() {
        let mut app = app_with(&[COUNTING, TOOLING]);
        set_mode(&mut app, GameMode::Editing);
        frames(&mut app, 2);

        // What an editor does at Play.
        app.world_mut().resource_mut::<GamePlay>().started = false;
        set_mode(&mut app, GameMode::Playing);
        frames(&mut app, 2);

        assert_eq!(ran(&app), (1, 2, 2));
        assert_eq!(tooled(&app), (1, 4), "running all along, and started once");
        assert_eq!(
            app.world().resource::<Tooled>().game_updates_seen,
            [0, 0, 0, 1],
            "each frame before the rest of the game's",
        );

        // And at the next Play, after a Stop.
        set_mode(&mut app, GameMode::Editing);
        app.update();
        app.world_mut().resource_mut::<GamePlay>().started = false;
        set_mode(&mut app, GameMode::Playing);
        app.update();

        assert_eq!(ran(&app).0, 2, "the game starts again");
        assert_eq!(tooled(&app), (1, 6), "and what always runs does not");
    }

    #[test]
    fn a_pause_holds_what_always_runs_too() {
        let mut app = app_with(&[COUNTING, TOOLING]);
        app.update();

        set_mode(&mut app, GameMode::Paused);
        frames(&mut app, 2);

        assert_eq!(tooled(&app), (1, 1));
        assert_eq!(ran(&app), (1, 1, 1));
        assert_eq!(app.world().resource::<EngineFrames>().0, 3, "the engine is never held");
    }

    #[test]
    fn a_game_on_its_own_runs_what_always_runs_with_the_rest() {
        let mut app = app_with(&[TOOLING]);

        frames(&mut app, 3);

        assert_eq!(tooled(&app), (1, 3));
    }

    #[test]
    fn the_game_s_schedules_are_its_own_and_the_engine_s_are_untouched() {
        let mut app = App::new();
        app.init_resource::<EngineFrames>()
            .add_systems(Update, |mut frames: ResMut<EngineFrames>| frames.0 += 1);

        let installed: Vec<&str> = install_plugins(&mut app, &[COUNTING, TOOLING])
            .into_iter()
            .map(|plugin| plugin.name)
            .collect();
        assert_eq!(installed, ["Tooling", "Counting"], "what always runs first");

        let game = app.world().resource::<GameSchedules>();
        let kept = |part: &Part| {
            let mut kept: Vec<String> =
                part.schedules.keys().map(|label| format!("{label:?}")).collect();
            kept.sort();
            kept
        };
        assert_eq!(kept(&game.playing), ["PostUpdate", "Startup", "Update"]);
        assert_eq!(kept(&game.always), ["Startup", "Update"], "each part holds its own");

        // The engine's Update holds the engine's one system and nothing of the game's.
        let schedules = app.world().resource::<Schedules>();
        assert_eq!(schedules.get(Update).unwrap().systems_len(), 1);
        assert!(schedules.get(Startup).is_none(), "the engine had none, and still has none");

        // Each of the game's straight after the engine's of the same name.
        let order = &app.world().resource::<MainScheduleOrder>().labels;
        let at = |label: InternedScheduleLabel| order.iter().position(|&l| l == label).unwrap();
        assert_eq!(at(GameStep(Update.intern()).intern()), at(Update.intern()) + 1);
        assert_eq!(at(GameStep(PostUpdate.intern()).intern()), at(PostUpdate.intern()) + 1);
    }

    #[test]
    fn with_no_game_nothing_changes() {
        let app = app_with(&[]);

        assert!(app.world().get_resource::<GameSchedules>().is_none());
        assert_eq!(
            app.world().resource::<MainScheduleOrder>().labels,
            MainScheduleOrder::default().labels,
        );
        assert!(app.world().resource::<GamePlay>().is_playing());
    }

    #[test]
    fn the_modes_are_numbered_as_the_abi_numbers_them() {
        for mode in [GameMode::Editing, GameMode::Playing, GameMode::Paused] {
            assert_eq!(GameMode::from_code(mode as u32), Some(mode));
        }
        assert_eq!(GameMode::from_code(3), None);
    }

    /// What the game's `Update` read of its clock, frame by frame: how far along, and by how much.
    #[derive(Resource, Default)]
    struct Clocked(Vec<(Duration, Duration)>);

    /// Reads the clock in the game's `Update`.
    const CLOCKED: GamePlugin = GamePlugin {
        name: "Clocked",
        module: module_path!(),
        install: |app| {
            app.init_resource::<Clocked>().add_systems(
                Update,
                |time: Res<Time>, mut clocked: ResMut<Clocked>| {
                    clocked.0.push((time.elapsed(), time.delta()));
                },
            );
        },
        always: false,
    };

    /// A tenth of a second a frame, whatever the machine does.
    const TICK: Duration = Duration::from_millis(100);

    fn ticks(count: u32) -> Duration {
        TICK * count
    }

    /// A game being edited, with Bevy's clock moving on by [`TICK`] a frame.
    ///
    /// Its first frame has been, since Bevy's first frame moves the clock on by nothing: it has
    /// no frame before it to measure from.
    fn clocked() -> App {
        let mut app = app_with(&[CLOCKED]);
        app.add_plugins(bevy_time::TimePlugin)
            .insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(TICK));
        set_mode(&mut app, GameMode::Editing);
        frames(&mut app, 1);
        app
    }

    /// Play, as an editor presses it: the game made to start again, and let run.
    fn play(app: &mut App) {
        restart(app.world_mut());
        set_mode(app, GameMode::Playing);
    }

    fn read(app: &App) -> Vec<(Duration, Duration)> {
        app.world().resource::<Clocked>().0.clone()
    }

    fn clock(app: &App) -> Duration {
        app.world().resource::<Time<Virtual>>().elapsed()
    }

    /// The game's clock starts from zero at every Play, rather than reading how long the editor has
    /// been open, and keeps how fast it runs.
    #[test]
    fn the_game_s_clock_starts_from_zero_at_every_play() {
        let mut app = clocked();
        frames(&mut app, 5);
        assert_eq!(clock(&app), ticks(5), "the editor's time");
        assert!(read(&app).is_empty(), "nothing of the game runs while it is edited");

        play(&mut app);
        assert_eq!(
            app.world().resource::<Time>().elapsed(),
            Duration::ZERO,
            "for the rest of this frame"
        );
        frames(&mut app, 3);
        assert_eq!(read(&app), [(ticks(1), TICK), (ticks(2), TICK), (ticks(3), TICK)]);

        // Stopped, edited a while at double speed, and played again.
        set_mode(&mut app, GameMode::Editing);
        app.world_mut().resource_mut::<Time<Virtual>>().set_relative_speed(2.0);
        frames(&mut app, 4);
        play(&mut app);
        frames(&mut app, 2);
        assert_eq!(read(&app)[3..], [(ticks(2), ticks(2)), (ticks(4), ticks(2))]);
    }

    /// `FixedUpdate`'s clock starts from zero at Play too, keeping its step.
    #[test]
    fn the_fixed_clock_starts_from_zero_at_play() {
        let mut app = clocked();
        frames(&mut app, 6);
        let step = app.world().resource::<Time<Fixed>>().timestep();
        assert!(app.world().resource::<Time<Fixed>>().elapsed() > Duration::ZERO);

        play(&mut app);

        let fixed = app.world().resource::<Time<Fixed>>();
        assert_eq!(
            (fixed.elapsed(), fixed.overstep(), fixed.timestep()),
            (Duration::ZERO, Duration::ZERO, step)
        );
    }

    /// Pause holds the game's clock, and letting go goes on from where it was.
    #[test]
    fn pause_holds_the_game_s_clock() {
        let mut app = clocked();
        play(&mut app);
        frames(&mut app, 3);

        set_mode(&mut app, GameMode::Paused);
        frames(&mut app, 4);
        assert_eq!(clock(&app), ticks(3));
        assert_eq!(read(&app).len(), 3);

        set_mode(&mut app, GameMode::Playing);
        frames(&mut app, 2);
        assert_eq!(read(&app)[3..], [(ticks(4), TICK), (ticks(5), TICK)]);
    }

    /// A step is the whole of the next frame, and the game's clock moves on by that frame; the
    /// game is held again from the start of the one after.
    #[test]
    fn a_step_is_one_frame_of_the_game_and_of_its_clock() {
        let mut app = clocked();
        play(&mut app);
        frames(&mut app, 3);
        set_mode(&mut app, GameMode::Paused);
        frames(&mut app, 2);

        step_next(app.world_mut());
        assert_eq!(
            app.world().resource::<GamePlay>().mode(),
            GameMode::Paused,
            "until the next frame"
        );

        frames(&mut app, 1);
        assert_eq!(read(&app)[3..], [(ticks(4), TICK)]);

        frames(&mut app, 3);
        assert_eq!(read(&app).len(), 4, "held again");
        assert_eq!(clock(&app), ticks(4));
        assert_eq!(app.world().resource::<GamePlay>().mode(), GameMode::Paused);
    }

    /// A game stepped from the scene plays its first frame, and plays it at time zero.
    #[test]
    fn a_game_stepped_from_the_scene_plays_its_first_frame_at_zero() {
        let mut app = clocked();
        frames(&mut app, 4);

        play(&mut app);
        set_mode(&mut app, GameMode::Paused);
        step_next(app.world_mut());
        frames(&mut app, 3);

        assert_eq!(read(&app), [(Duration::ZERO, Duration::ZERO)]);
        assert_eq!(app.world().resource::<GamePlay>().mode(), GameMode::Paused);
    }

    /// Starting the game again from zero keeps a held clock held: its mode says paused.
    #[test]
    fn starting_again_keeps_a_held_clock_held() {
        let mut app = clocked();
        play(&mut app);
        frames(&mut app, 2);
        set_mode(&mut app, GameMode::Paused);

        restart(app.world_mut());
        frames(&mut app, 3);

        assert_eq!(clock(&app), Duration::ZERO);
        assert!(app.world().resource::<Time<Virtual>>().is_paused());
    }

    /// Setting the mode forgets a step not yet taken.
    #[test]
    fn setting_the_mode_forgets_a_step() {
        let mut app = clocked();
        play(&mut app);
        set_mode(&mut app, GameMode::Paused);

        step_next(app.world_mut());
        set_mode(&mut app, GameMode::Paused);
        frames(&mut app, 3);

        assert!(read(&app).is_empty());
    }
}
