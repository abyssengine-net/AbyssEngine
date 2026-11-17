//! An animator run by a controller: the first state whose condition holds plays, faded into along
//! its layer's curve, left only as its `leaves` allows; a blend space's clips mixed by its fields
//! and kept in step; layers laid over each other, masked, weighed, added and let go of; a clip
//! played from code over the list; fields read up through the parents; mistakes said; only while a
//! game plays.

use core::time::Duration;
use std::path::{Path, PathBuf};

use bevy_animation::AnimationPlayer;
use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::name::Name;
use bevy_math::Quat;
use bevy_transform::components::Transform;

use super::{Report, StateReport};
use crate::animation::{ActionState, Animator, ClipState, layer_key};
use crate::asset::AssetState;
use crate::asset::index::{AssetIndex, FileId};
use crate::component::ComponentSpec;
use crate::error::AbyssError;
use crate::game::GameMode;
use crate::layout::{DeclaredField, FieldKind};
use crate::model::animation::AnimationImport;
use crate::world::{AbyssWorld, WorldSetup};

/// A frame of the game's clock: a tenth of a second.
const FRAME: Duration = Duration::from_millis(100);

/// The controller's file, and its identity.
const CONTROLLER: &str = "animators/door.controller";
const CONTROLLER_ID: &str = "0f1e2d3c4b5a69788796a5b4c3d2e1f0";
const DOOR_ID: &str = "6d33cf113bfc4cd183855291b38be3c0";

/// A door run by a controller, and the C# component on it whose fields its conditions read: `Gate`,
/// with `Want` (a number), `Shut` (true or false) and `Lean` (a number).
struct Gated {
    world: AbyssWorld,
    root: Entity,
    hinge: Entity,
    gate: u32,
    folder: PathBuf,
}

fn door_model() -> PathBuf {
    Path::new(env!("CARGO_MANIFEST_DIR"))
        .join("../../../dotnet/samples/Abyss.Orbit/assets/models/door.gltf")
}

/// The halves an animator's `controller` holds of a file's identity: what `file_of` reads back.
fn halves(file: FileId) -> [u64; 2] {
    let id = file.0;
    let mut held = id;
    held[..4].copy_from_slice(&[id[3], id[2], id[1], id[0]]);
    held[4..6].copy_from_slice(&[id[5], id[4]]);
    held[6..8].copy_from_slice(&[id[7], id[6]]);
    [
        u64::from_le_bytes(held[..8].try_into().unwrap()),
        u64::from_le_bytes(held[8..].try_into().unwrap()),
    ]
}

/// The door, its controller saying `controller`, with Open looping where `open_loops`.
fn gated(name: &str, controller: &str, open_loops: bool) -> Gated {
    let root = std::env::temp_dir().join(format!("abyss-states-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    let source = root.join("assets/models/door.gltf");
    std::fs::create_dir_all(source.parent().unwrap()).unwrap();
    std::fs::copy(door_model(), &source).unwrap();
    let artifact = root.join("cache/models/xx/model.abymesh");
    let clips = AnimationImport {
        looped: if open_loops { vec!["Open".into(), "Close".into()] } else { Vec::new() },
        ..AnimationImport::default()
    };
    crate::model::import(&source, &crate::import::ImportSettings::default(), &clips, &artifact)
        .unwrap();

    let folder = root.join("assets");
    std::fs::create_dir_all(folder.join("animators")).unwrap();
    std::fs::write(folder.join(CONTROLLER), controller).unwrap();

    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(folder.to_str().unwrap()))).unwrap();
    world.bevy_world_mut().insert_resource(bevy_time::TimeUpdateStrategy::ManualDuration(FRAME));
    world.use_imported_model("models/door.gltf", &artifact).unwrap();
    let mut index = AssetIndex::default();
    index.insert(FileId::parse(CONTROLLER_ID).unwrap(), CONTROLLER);
    index.insert(FileId::parse(DOOR_ID).unwrap(), "models/door.gltf");
    world.use_asset_index(index);

    let spec = ComponentSpec::new("Gate", 12, 4);
    let fields = [
        DeclaredField { name: "Want".into(), offset: 0, kind: FieldKind::F32, count: 1 },
        DeclaredField { name: "Shut".into(), offset: 4, kind: FieldKind::Bool, count: 1 },
        DeclaredField { name: "Lean".into(), offset: 8, kind: FieldKind::F32, count: 1 },
    ];
    let gate = world.register_component_described(&spec, &fields).unwrap();

    let animator = Animator {
        speed: 1.0,
        controller: halves(FileId::parse(CONTROLLER_ID).unwrap()),
        ..Animator::default()
    };
    let bevy = world.bevy_world_mut();
    let door = bevy.spawn((Name::new("Door"), Transform::default(), animator)).id();
    bevy.spawn((Name::new("Frame"), Transform::default(), ChildOf(door)));
    let hinge =
        bevy.spawn((Name::new("Hinge"), Transform::from_xyz(-0.5, 0.0, 0.0), ChildOf(door))).id();
    bevy.spawn((Name::new("Panel"), Transform::default(), ChildOf(hinge)));
    world.add_component(door.to_bits(), gate).unwrap();
    Gated { world, root: door, hinge, gate, folder }
}

impl Gated {
    fn frame(&mut self) {
        self.world.update_bevy().unwrap();
        self.world.tick();
    }

    fn frames(&mut self, count: usize) {
        for _ in 0..count {
            self.frame();
        }
    }

    /// Runs frames until `done`, or long enough that it never will.
    fn until(&mut self, done: impl Fn(&Self) -> bool) {
        let deadline = std::time::Instant::now() + std::time::Duration::from_secs(10);
        while std::time::Instant::now() < deadline && !done(self) {
            self.frame();
            std::thread::sleep(std::time::Duration::from_millis(1));
        }
        assert!(done(self), "it never happened: {:?}", self.report());
    }

    fn want(&mut self, value: f32) {
        self.world
            .write_component(self.root.to_bits(), self.gate, 0, &value.to_le_bytes())
            .unwrap();
    }

    fn report(&self) -> Report {
        self.world.animator_layers(self.root.to_bits()).unwrap()
    }

    fn shut(&mut self, shut: bool) {
        self.world.write_component(self.root.to_bits(), self.gate, 4, &[u8::from(shut)]).unwrap();
    }

    fn lean(&mut self, value: f32) {
        self.world
            .write_component(self.root.to_bits(), self.gate, 8, &value.to_le_bytes())
            .unwrap();
    }

    /// The id of one of the door's clips, `Open` or `Close`.
    fn clip(&mut self, name: &str) -> u64 {
        self.world.load_clip(&format!("models/door.gltf#{name}")).unwrap()
    }

    /// The clip `clip` as it plays: none where it does not.
    fn playing(&self, clip: u64) -> Option<ClipState> {
        let states = self.world.animator_state(self.root.to_bits()).unwrap();
        states.into_iter().find(|state| state.clip == clip)
    }

    /// How much of what is drawn the clip `clip` is.
    fn drawn(&self, clip: u64) -> f32 {
        self.playing(clip).map_or(0.0, |state| state.weight)
    }

    /// The state the first layer plays, by its place; -1 for none.
    fn current(&self) -> i32 {
        self.report().0.first().map_or(-1, |layer| layer.current)
    }

    fn weights(&self) -> Vec<f32> {
        self.report().1.iter().map(|state| state.weight).collect()
    }

    fn flags(&self, state: usize) -> u32 {
        self.report().1[state].flags
    }

    /// Runs until both clips have landed and the first state is playing.
    fn settled(&mut self) {
        self.until(|gated| {
            gated.current() >= 0 && gated.weights().iter().any(|&weight| weight > 0.99)
        });
    }

    fn rewrite(&mut self, controller: &str) {
        std::fs::write(self.folder.join(CONTROLLER), controller).unwrap();
        self.world.reload_controller(CONTROLLER).unwrap();
    }
}

fn controller(fade: &str, states: &str) -> String {
    format!(
        r#"{{ "abyssController": 2, "layers": [ {{ "name": "Base", {fade} "states": [ {states} ] }} ] }}"#
    )
}

const OPEN_CLOSE: &str = r#"
    { "name": "Open", "when": "Gate.Want > 0.5", "clip": "models/door.gltf#Open", "model": "6d33cf113bfc4cd183855291b38be3c0" },
    { "name": "Close", "clip": "models/door.gltf#Close" }"#;

/// Nothing holds above Close, so it plays, cut to as the first state; Want past a half and Open
/// does, faded in over the layer's time while Close fades out; both clips' weights adding up to
/// one all the way, and Close stopped once it is out.
#[test]
fn the_first_state_whose_condition_holds_plays() {
    let mut door = gated("first", &controller(r#""fade": 0.4,"#, OPEN_CLOSE), true);
    door.until(|door| door.current() >= 0);
    assert_eq!(door.weights(), [0.0, 1.0], "cut to on its first frame, though the layer fades");
    door.settled();
    assert_eq!(door.current(), 1, "Close: nothing above it holds");
    assert_eq!(door.weights(), [0.0, 1.0], "cut to");
    assert_eq!(door.flags(1), StateReport::HOLDS | StateReport::PLAYS);
    assert_eq!(door.flags(0), 0);

    door.want(1.0);
    door.frame();
    assert_eq!(door.current(), 0, "Open, the first that holds");
    assert_eq!(door.flags(0), StateReport::HOLDS | StateReport::PLAYS);
    let weights = door.weights();
    assert!(
        (weights[0] - 0.25).abs() < 1e-4 && (weights[1] - 0.75).abs() < 1e-4,
        "a quarter of 0.4 s: {weights:?}"
    );
    door.frame();
    let weights = door.weights();
    assert!(
        (weights[0] - 0.5).abs() < 1e-4 && (weights[0] + weights[1] - 1.0).abs() < 1e-4,
        "{weights:?}"
    );
    door.frames(2);
    assert_eq!(door.weights(), [1.0, 0.0]);
    let player = door.world.bevy_world().get::<AnimationPlayer>(door.root).unwrap();
    assert_eq!(player.playing_animations().count(), 1, "Close stopped once it was out");
}

/// A smooth fade starts and ends slowly; a fade one change is given wins over the layer's own.
#[test]
fn a_fade_goes_along_its_curve_and_a_change_given_its_own_takes_it() {
    let mut smooth =
        gated("smooth", &controller(r#""fade": 0.4, "curve": "smooth","#, OPEN_CLOSE), true);
    smooth.settled();
    smooth.want(1.0);
    smooth.frame();
    let first = smooth.weights()[0];
    assert!((first - 0.15625).abs() < 1e-4, "a quarter of the way along smooth: {first}");

    let ruled = controller(
        r#""fade": 0.4, "fades": [ { "from": "Close", "to": "Open", "seconds": 0.2 } ],"#,
        OPEN_CLOSE,
    );
    let mut door = gated("ruled", &ruled, true);
    door.settled();
    door.want(1.0);
    door.frame();
    assert!((door.weights()[0] - 0.5).abs() < 1e-4, "half of 0.2 s: {:?}", door.weights());
}

/// A state that leaves when its clip ends stays though another is wanted — and says it waits —
/// until its clip is done; then the list goes on.
#[test]
fn a_state_that_leaves_at_its_end_waits_for_its_clip() {
    let states = r#"
        { "name": "Open", "when": "Gate.Want > 0.5", "clip": "models/door.gltf#Open", "leaves": "end" },
        { "name": "Close", "clip": "models/door.gltf#Close" }"#;
    let mut door = gated("end", &controller(r#""fade": 0.1,"#, states), false);
    door.want(1.0);
    door.settled();
    assert_eq!(door.current(), 0);

    door.want(0.0);
    door.frame();
    assert_eq!(door.current(), 0, "Open has not ended");
    assert_eq!(door.flags(0), StateReport::PLAYS | StateReport::WAITS);
    assert_eq!(door.flags(1), StateReport::HOLDS);
    door.until(|door| door.current() == 1);
    let player = door.world.bevy_world().get::<AnimationPlayer>(door.root).unwrap();
    assert!(player.playing_animations().all(|(_, playing)| playing.weight() <= 1.0));
}

/// A state that leaves when its clip ends, on a clip that loops, leaves at the end of a lap.
#[test]
fn a_state_that_leaves_at_its_end_on_a_loop_leaves_at_a_laps_end() {
    let states = r#"
        { "name": "Open", "when": "Gate.Want > 0.5", "clip": "models/door.gltf#Open", "leaves": "end" },
        { "name": "Close", "clip": "models/door.gltf#Close" }"#;
    let mut door = gated("lap", &controller(r#""fade": 0.0,"#, states), true);
    door.settled();
    door.want(1.0);
    door.frame();
    assert_eq!(door.current(), 0);

    door.want(0.0);
    door.frame();
    assert_eq!(door.flags(0), StateReport::PLAYS | StateReport::WAITS, "within its first lap");
    let mut frames = 0;
    while door.current() == 0 {
        door.frame();
        frames += 1;
        assert!(frames < 40, "a lap of the door's Open is shorter than four seconds");
    }
    assert_eq!(door.current(), 1);
}

/// A state that leaves after some time stays at least that long, however soon its condition fails.
#[test]
fn a_state_that_leaves_after_a_time_stays_that_long() {
    let states = r#"
        { "name": "Open", "when": "Gate.Want > 0.5", "clip": "models/door.gltf#Open", "leaves": { "after": 0.5 } },
        { "name": "Close", "clip": "models/door.gltf#Close" }"#;
    let mut door = gated("after", &controller(r#""fade": 0.0,"#, states), true);
    door.settled();
    door.want(1.0);
    door.frame();
    assert_eq!(door.current(), 0);
    door.want(0.0);
    let mut waited = 0;
    while door.current() == 0 {
        door.frame();
        waited += 1;
        assert!(waited < 20, "never left");
    }
    assert_eq!(waited, 5, "half a second of tenths, counted from Open's first frame");
}

/// A field is read on the animator, else on the nearest parent carrying its component; and a
/// condition naming a flag, `!`, `&&`, holds as it says.
#[test]
fn a_condition_reads_up_through_the_parents() {
    let states = r#"
        { "name": "Open", "when": "!Gate.Shut && Gate.Want >= 1", "clip": "models/door.gltf#Open" },
        { "name": "Close", "clip": "models/door.gltf#Close" }"#;
    let mut door = gated("parents", &controller("", states), true);
    door.settled();
    // The gate moved to a parent the door is put under.
    let gate = door.gate;
    let parent = door.world.bevy_world_mut().spawn(Name::new("Character")).id();
    door.world.bevy_world_mut().entity_mut(door.root).insert(ChildOf(parent));
    door.world.remove_component(door.root.to_bits(), gate).unwrap();
    door.world.add_component(parent.to_bits(), gate).unwrap();
    door.world.write_component(parent.to_bits(), gate, 0, &1.0f32.to_le_bytes()).unwrap();
    door.frame();
    assert_eq!(door.current(), 0, "read on the parent");

    door.world.write_component(parent.to_bits(), gate, 4, &[1]).unwrap();
    door.frame();
    assert_eq!(door.current(), 1, "Shut, so Open does not hold");
}

/// A condition with a mistake, or naming a field nothing has, never plays, and says so; the file is
/// read all the same, and the list goes on past it.
#[test]
fn a_state_whose_condition_cannot_be_run_never_plays_and_says_so() {
    let states = r#"
        { "name": "Typo", "when": "Gate.Wnt > 0", "clip": "models/door.gltf#Open" },
        { "name": "Broken", "when": "Gate.Want >", "clip": "models/door.gltf#Open" },
        { "name": "Kinds", "when": "Gate.Want", "clip": "models/door.gltf#Open" },
        { "name": "Close", "clip": "models/door.gltf#Close" }"#;
    let mut door = gated("broken", &controller("", states), true);
    door.want(5.0);
    door.settled();
    assert_eq!(door.current(), 3);
    for broken in 0..3 {
        assert_eq!(door.flags(broken), StateReport::BROKEN, "state {broken}");
    }
}

/// A clip played from code plays over the list, held meanwhile with its conditions still run; once
/// the clip is done the list takes over again, faded in.
#[test]
fn a_clip_played_from_code_plays_over_the_list_until_it_is_done() {
    let mut door = gated("over", &controller(r#""fade": 0.2,"#, OPEN_CLOSE), false);
    door.settled();
    let open = door.world.load_clip("models/door.gltf#Open").unwrap();
    door.until(|door| door.world.asset_state(open).unwrap() == AssetState::Loaded);

    door.world.play_clip(door.root.to_bits(), open, 0.1, Some(false)).unwrap();
    door.frame();
    let (layers, ..) = door.report();
    assert_eq!(layers[0].action, open);
    assert!(layers[0].action_weight > 0.99, "a tenth of a second in: {layers:?}");
    let main = door.world.animator_state(door.root.to_bits()).unwrap();
    assert_eq!(main[0].clip, open, "what is drawn most comes first");
    assert_eq!(main[0].flags & ClipState::MAIN, ClipState::MAIN, "and is the main one");

    door.want(1.0);
    door.frame();
    assert_eq!(door.current(), 1, "held while the clip plays over it");
    assert_eq!(door.flags(0), StateReport::HOLDS, "its conditions still run");

    door.until(|door| door.report().0[0].action == 0);
    door.frame();
    assert_eq!(door.current(), 0, "the list takes over, and Open holds");
}

/// A looping clip played over the list plays until it is stopped, and then the list takes over,
/// faded in as the clip fades out; stopping an animator run by a controller stops only that.
#[test]
fn stopping_hands_the_animator_back_to_its_list() {
    let mut door = gated("stop", &controller(r#""fade": 0.2,"#, OPEN_CLOSE), true);
    door.settled();
    let open = door.world.load_clip("models/door.gltf#Open").unwrap();
    door.world.play_clip(door.root.to_bits(), open, 0.0, Some(true)).unwrap();
    door.frames(30);
    assert_eq!(door.report().0[0].action, open, "it loops");

    door.world.stop_clips(door.root.to_bits()).unwrap();
    door.frame();
    assert_eq!(door.report().0[0].action, 0);
    assert_eq!(door.current(), 1);
    assert!((door.weights()[1] - 0.5).abs() < 1e-4, "Close half back: {:?}", door.weights());
    let player = door.world.bevy_world().get::<AnimationPlayer>(door.root).unwrap();
    assert_eq!(player.playing_animations().count(), 2, "Open fading out, not cut");
    door.frames(2);
    assert!((door.weights()[1] - 1.0).abs() < 1e-4, "Close back: {:?}", door.weights());
}

/// Nothing runs while the game is edited, and what ran is forgotten; Play starts afresh.
#[test]
fn nothing_runs_while_the_game_is_edited() {
    let mut door = gated("editing", &controller("", OPEN_CLOSE), true);
    door.settled();
    door.world.set_game_mode(GameMode::Editing).unwrap();
    door.frame();
    assert!(door.report().0.is_empty(), "forgotten");
    door.want(1.0);
    door.frames(3);
    assert!(door.report().0.is_empty(), "not run");

    door.world.set_game_mode(GameMode::Playing).unwrap();
    door.frame();
    assert_eq!(door.current(), 0);
}

/// A held game runs no animator's controller but one on Unscaled Time, which fades on real time.
#[test]
fn a_held_game_runs_only_an_animator_on_unscaled_time() {
    let mut door = gated("held", &controller(r#""fade": 0.4,"#, OPEN_CLOSE), true);
    door.settled();
    door.world.set_game_mode(GameMode::Paused).unwrap();
    door.want(1.0);
    door.frames(2);
    assert_eq!(door.current(), 1, "held: Close still");

    door.world.bevy_world_mut().get_mut::<Animator>(door.root).unwrap().unscaled_time = true;
    door.frame();
    assert_eq!(door.current(), 0, "Open, on real time");
    let weights = door.weights();
    assert!((weights[0] - 0.25).abs() < 1e-4, "a quarter of 0.4 s: {weights:?}");
}

/// Read again, a controller's animators go on with the state they played where it still has it by
/// its name, though it moved; a state it no longer has is left as the list says.
#[test]
fn a_controller_read_again_keeps_the_state_playing_by_its_name() {
    let mut door = gated("reload", &controller("", OPEN_CLOSE), true);
    door.settled();
    assert_eq!(door.current(), 1);

    let reordered = r#"
        { "name": "Close", "when": "Gate.Want < 0.5", "clip": "models/door.gltf#Close" },
        { "name": "Open", "clip": "models/door.gltf#Open" }"#;
    door.rewrite(&controller("", reordered));
    door.frame();
    assert_eq!(door.current(), 0, "Close, now first");
    assert_eq!(door.flags(0), StateReport::HOLDS | StateReport::PLAYS);
}

/// An animator whose controller is taken away while the game plays is let go of: run no more, and
/// what it plays left as it is for a game's code. Named again, it starts afresh, and what it played
/// meanwhile goes as its first state is cut to.
#[test]
fn an_animator_no_longer_naming_a_controller_is_let_go() {
    let mut door = gated("unnamed", &controller("", OPEN_CLOSE), true);
    door.settled();
    assert!(!door.report().0.is_empty());
    door.world.bevy_world_mut().get_mut::<Animator>(door.root).unwrap().controller = [0, 0];
    door.frame();
    assert!(door.report().0.is_empty(), "run no more");
    let player = door.world.bevy_world().get::<AnimationPlayer>(door.root).unwrap();
    assert_eq!(player.playing_animations().count(), 1, "Close plays on");

    door.want(1.0);
    door.world.bevy_world_mut().get_mut::<Animator>(door.root).unwrap().controller =
        halves(FileId::parse(CONTROLLER_ID).unwrap());
    door.until(|door| door.current() == 0);
    let open = door.clip("Open");
    let player = door.world.bevy_world().get::<AnimationPlayer>(door.root).unwrap();
    assert_eq!(player.playing_animations().count(), 1, "Close, played meanwhile, gone");
    assert_eq!(door.drawn(open), 1.0);
}

/// An animator given another controller as the game plays fades into the new one's state from what
/// it drew: a blend space of the file it had is faded out as its clips, never taken for the new
/// file's state in the same place.
#[test]
fn an_animator_given_another_controller_fades_into_it() {
    let mut door = gated("another", &controller(r#""fade": 0.2,"#, &swing("", "")), true);
    door.want(0.25);
    door.settled();

    const OTHER: &str = "animators/other.controller";
    const OTHER_ID: &str = "1f1e2d3c4b5a69788796a5b4c3d2e1f0";
    let other = format!(
        r#"{}, {{ "name": "Never", "when": "Gate.Shut", "clip": "models/door.gltf#Open" }}"#,
        swing("", "").replace("Swing", "Sway")
    );
    std::fs::write(door.folder.join(OTHER), controller(r#""fade": 0.2,"#, &other)).unwrap();
    let mut index = AssetIndex::default();
    index.insert(FileId::parse(CONTROLLER_ID).unwrap(), CONTROLLER);
    index.insert(FileId::parse(OTHER_ID).unwrap(), OTHER);
    index.insert(FileId::parse(DOOR_ID).unwrap(), "models/door.gltf");
    door.world.use_asset_index(index);
    door.world.bevy_world_mut().get_mut::<Animator>(door.root).unwrap().controller =
        halves(FileId::parse(OTHER_ID).unwrap());

    door.until(|door| door.report().1.len() == 2);
    close_to(door.weights()[0], 0.5, "Sway fading in, not carried on as Swing");
    let (open, close) = (door.clip("Open"), door.clip("Close"));
    close_to(door.drawn(open) + door.drawn(close), 1.0, "all of what is drawn still");
    door.frames(2);
    close_to(door.weights()[0], 1.0, "and all of it");
}

/// A state's own speed is the animator's times its own.
#[test]
fn a_state_plays_at_its_own_speed_times_the_animators() {
    let states = r#"{ "name": "Close", "clip": "models/door.gltf#Close", "speed": 0.5 }"#;
    let mut door = gated("speed", &controller("", states), true);
    door.settled();
    let speed = |door: &Gated| {
        let player = door.world.bevy_world().get::<AnimationPlayer>(door.root).unwrap();
        player.playing_animations().next().unwrap().1.speed()
    };
    assert_eq!(speed(&door), 0.5);
    door.world.bevy_world_mut().get_mut::<Animator>(door.root).unwrap().speed = 3.0;
    door.frame();
    assert_eq!(speed(&door), 1.5);
}

/// A controller no file is, or one that cannot be read, is asked for once; the animator plays
/// nothing of it.
#[test]
fn a_controller_that_cannot_be_read_is_asked_for_once() {
    let mut door = gated("unread", "not json", true);
    door.frames(3);
    assert!(door.report().0.is_empty());
    let asked = door
        .world
        .bevy_world()
        .resource::<super::Controllers>()
        .tried(FileId::parse(CONTROLLER_ID).unwrap());
    assert!(asked);

    // Mended and read again, it runs.
    door.rewrite(&controller("", OPEN_CLOSE));
    door.settled();
    assert_eq!(door.current(), 1);
}

/// What the editor asks: whether a condition can be run in this world, or its mistake; and every
/// field one can read, numbers and flags.
#[test]
fn the_world_says_what_a_condition_can_read_and_what_is_wrong_with_one() {
    let door = gated("check", &controller("", OPEN_CLOSE), true);
    assert_eq!(door.world.check_condition("Gate.Want > 0.5 && !Gate.Shut").unwrap(), Ok(()));
    assert_eq!(door.world.check_condition("").unwrap(), Ok(()));
    let mistake = door.world.check_condition("Gate.Wnt > 0").unwrap().unwrap_err();
    assert_eq!(mistake.message, "Gate has no field called Wnt. It has Want, Shut, Lean");
    let mistake = door.world.check_condition("Gates.Want > 0").unwrap().unwrap_err();
    assert!(
        mistake.message.starts_with("No component is called Gates. A game's own are Gate"),
        "{}",
        mistake.message
    );
    let mistake = door.world.check_condition("Gate.Shut > 1").unwrap().unwrap_err();
    assert!(mistake.message.contains("> takes a number"), "{}", mistake.message);
    assert!(
        door.world.check_condition("Transform.translation.y < 0").unwrap().is_ok(),
        "a Rust component's"
    );

    let fields = door.world.condition_fields().unwrap();
    use crate::animation::condition::Kind;
    assert_eq!(
        fields[..2],
        [("Gate.Want".to_owned(), Kind::Number), ("Gate.Shut".to_owned(), Kind::Bool)]
    );
    assert!(
        fields
            .iter()
            .any(|(name, kind)| name == "Transform.translation.y" && *kind == Kind::Number),
        "{fields:?}"
    );
}

/// A parent is no number a condition compares: `ChildOf`'s entity is described for C# to read, and
/// a condition neither reads it nor offers it.
#[test]
fn a_condition_reads_no_entity() {
    let mut door = gated("check-parent", &controller("", OPEN_CLOSE), true);
    let parent = door.world.bevy_world_mut().spawn_empty().id();
    door.world.bevy_world_mut().spawn(bevy_ecs::hierarchy::ChildOf(parent));

    let mistake = door.world.check_condition("ChildOf.0 > 0").unwrap().unwrap_err();
    assert_eq!(mistake.message, "ChildOf has no fields a condition can read");
    let fields = door.world.condition_fields().unwrap();
    assert!(!fields.iter().any(|(name, _)| name.starts_with("ChildOf.")), "{fields:?}");
}

/// A game's component is named in full, and a condition reads its fields by its full name, or by
/// its last word while no other full name ends in it; the world says which part of a field's path
/// names its component.
#[test]
fn a_condition_names_a_game_s_component_in_full_or_by_its_last_word() {
    let mut door = gated("check-full", &controller("", OPEN_CLOSE), true);
    let fields = [DeclaredField { name: "Lift".into(), offset: 0, kind: FieldKind::F32, count: 1 }];
    let hatch = ComponentSpec::new("Acme.Game.Hatch", 4, 4);
    door.world.register_component_described(&hatch, &fields).unwrap();
    assert_eq!(door.world.check_condition("Acme.Game.Hatch.Lift > 0.5").unwrap(), Ok(()));
    assert_eq!(door.world.check_condition("Hatch.Lift > 0.5").unwrap(), Ok(()));
    let mistake = door.world.check_condition("Acme.Game.Hatch.Lft > 0").unwrap().unwrap_err();
    assert_eq!(mistake.message, "Acme.Game.Hatch has no field called Lft. It has Lift");
    assert!(
        door.world
            .condition_fields()
            .unwrap()
            .iter()
            .any(|(name, _)| name == "Acme.Game.Hatch.Lift"),
        "listed in full"
    );

    assert_eq!(door.world.field_component("Acme.Game.Hatch.Lift").unwrap(), "Acme.Game.Hatch");
    assert_eq!(door.world.field_component("Hatch.Lift").unwrap(), "Hatch");
    assert_eq!(door.world.field_component("Gate.Want").unwrap(), "Gate");
    assert_eq!(door.world.field_component("Transform.translation.y").unwrap(), "Transform");
    assert_eq!(door.world.field_component("Nothing").unwrap(), "Nothing");

    // Another full name ending in Hatch: the last word names neither.
    let other = ComponentSpec::new("Acme.Props.Hatch", 4, 4);
    door.world.register_component_described(&other, &fields).unwrap();
    let mistake = door.world.check_condition("Hatch.Lift > 0.5").unwrap().unwrap_err();
    assert!(mistake.message.starts_with("No component is called Hatch"), "{}", mistake.message);
    assert_eq!(door.world.check_condition("Acme.Props.Hatch.Lift > 0.5").unwrap(), Ok(()));
}

/// A controller packed names each clip where its model is now, by its identity.
#[test]
fn a_packed_controller_names_its_clips_where_their_models_are() {
    let mut door = gated("packed", &controller("", OPEN_CLOSE), true);
    let mut index = AssetIndex::default();
    index.insert(FileId::parse(CONTROLLER_ID).unwrap(), CONTROLLER);
    index.insert(FileId::parse(DOOR_ID).unwrap(), "models/moved/door.gltf");
    door.world.use_asset_index(index);
    let bytes = door.world.pack_controller(CONTROLLER).unwrap();
    let read = crate::animation::controller::read_packed(CONTROLLER, &bytes).unwrap();
    assert_eq!(read.layers[0].states[0].clip, "models/moved/door.gltf#Open");
    assert_eq!(read.layers[0].states[1].clip, "models/door.gltf#Close", "no identity, as written");
    assert!(door.world.pack_controller("animators/none.controller").is_err());
    assert!(door.world.pack_controller("models/door.gltf").is_err());
}

/// A controller in a package is read from its package by its path there, as the game's are; one in
/// a package the world has not is not read.
#[test]
fn a_packages_controller_is_read_from_its_package() {
    let mut door = gated("package", &controller("", OPEN_CLOSE), true);
    let package = door.folder.join("acme.demo");
    std::fs::create_dir_all(package.join("assets").join("animators")).unwrap();
    std::fs::copy(door.folder.join(CONTROLLER), package.join("assets").join(CONTROLLER)).unwrap();
    assert!(door.world.pack_controller("acme.demo://animators/door.controller").is_err());

    door.world.put_package("acme.demo", &package).unwrap();
    let packed = door.world.pack_controller("acme.demo://animators/door.controller").unwrap();
    assert_eq!(packed, door.world.pack_controller(CONTROLLER).unwrap());
}

/// How long running a thousand animators' controllers takes a frame, each of four states reading
/// two fields: a crowd. Not a test of a time,
/// which depends on the machine: run it by name with `--ignored --nocapture`, in release.
#[test]
#[ignore = "a measurement, run by hand"]
fn a_thousand_animators_run_by_controllers() {
    let states = r#"
        { "name": "Run", "when": "Gate.Want > 3 && !Gate.Shut", "clip": "models/door.gltf#Open" },
        { "name": "Walk", "when": "Gate.Want > 1 && !Gate.Shut", "clip": "models/door.gltf#Close" },
        { "name": "Turn", "when": "Gate.Want > 0.5 || Gate.Shut", "clip": "models/door.gltf#Open" },
        { "name": "Idle", "clip": "models/door.gltf#Close" }"#;
    let mut door = gated("crowd", &controller(r#""fade": 0.2,"#, states), true);
    door.settled();
    let animator = Animator {
        speed: 1.0,
        controller: halves(FileId::parse(CONTROLLER_ID).unwrap()),
        ..Animator::default()
    };
    let mut doors = vec![door.root];
    for at in 1..1000 {
        let bevy = door.world.bevy_world_mut();
        let root = bevy.spawn((Name::new("Door"), Transform::default(), animator.clone())).id();
        let hinge = bevy.spawn((Name::new("Hinge"), Transform::default(), ChildOf(root))).id();
        bevy.spawn((Name::new("Panel"), Transform::default(), ChildOf(hinge)));
        door.world.add_component(root.to_bits(), door.gate).unwrap();
        let want = (at % 5) as f32;
        door.world.write_component(root.to_bits(), door.gate, 0, &want.to_le_bytes()).unwrap();
        doors.push(root);
    }
    door.frames(5);

    let mut runs = Vec::new();
    for frame in 0..200 {
        if frame % 20 == 0 {
            for (at, &root) in doors.iter().enumerate() {
                let want = ((at + frame / 20) % 5) as f32;
                door.world
                    .write_component(root.to_bits(), door.gate, 0, &want.to_le_bytes())
                    .unwrap();
            }
        }
        let started = std::time::Instant::now();
        super::run(door.world.bevy_world_mut());
        runs.push(started.elapsed());
        door.frame();
    }
    runs.sort();
    let total: Duration = runs.iter().sum();
    eprintln!(
        "1,000 animators: {:.3} ms a frame on average, {:.3} ms at the median, {:.3} ms at the slowest",
        total.as_secs_f64() * 1000.0 / runs.len() as f64,
        runs[runs.len() / 2].as_secs_f64() * 1000.0,
        runs[runs.len() - 1].as_secs_f64() * 1000.0
    );
}

/// A blend space of Open at 0 and Close at 1, placed along `Gate.Want`, and the state it is.
fn swing(when: &str, leaves: &str) -> String {
    format!(
        r#"{{ "name": "Swing", {when} {leaves} "blend": {{ "along": "Gate.Want", "points": [
            {{ "clip": "models/door.gltf#Open", "at": 0 }},
            {{ "clip": "models/door.gltf#Close", "model": "{DOOR_ID}", "at": 1 }} ] }} }}"#
    )
}

fn close_to(got: f32, want: f32, what: &str) {
    assert!((got - want).abs() < 1e-3, "{what}: {got}, wanted {want}");
}

/// A blend space's clips are drawn as much as their shares where its field is: all Open at 0, a
/// quarter of the way to Close at 0.25, all Close past 1; the clip drawn most the main one.
#[test]
fn a_blend_space_mixes_its_clips_by_where_its_field_is() {
    let mut door = gated("blend-mix", &controller(r#""fade": 0.0,"#, &swing("", "")), true);
    door.settled();
    let (open, close) = (door.clip("Open"), door.clip("Close"));
    assert_eq!((door.drawn(open), door.drawn(close)), (1.0, 0.0), "all Open at 0");
    assert!(door.playing(close).is_some(), "Close plays, drawn not at all, to keep in step");

    door.want(0.25);
    door.frame();
    close_to(door.drawn(open), 0.75, "Open");
    close_to(door.drawn(close), 0.25, "Close");
    let (_, states, shares) = door.report();
    assert_eq!((states[0].points, states[0].at, states[0].weight), (2, [0.25, 0.0], 1.0));
    close_to(shares[0], 0.75, "Open's share");
    close_to(shares[1], 0.25, "Close's share");
    let main = door.world.animator_state(door.root.to_bits()).unwrap();
    assert_eq!((main[0].clip, main[0].flags & ClipState::MAIN), (open, ClipState::MAIN));

    door.want(4.0);
    door.frame();
    assert_eq!((door.drawn(open), door.drawn(close)), (0.0, 1.0), "all Close past its point");
}

/// Its clips go through one cycle together, each at the same fraction of its own length, the cycle
/// as long as their lengths by their shares.
#[test]
fn a_blend_spaces_clips_are_kept_in_step() {
    let mut door = gated("blend-step", &controller(r#""fade": 0.0,"#, &swing("", "")), true);
    door.settled();
    let (open, close) = (door.clip("Open"), door.clip("Close"));
    door.want(0.5);
    door.frames(3);

    let fraction = |door: &Gated, clip: u64| {
        let state = door.playing(clip).unwrap();
        state.time / state.duration
    };
    let (open_length, close_length) =
        (door.playing(open).unwrap().duration, door.playing(close).unwrap().duration);
    assert!(
        (open_length - close_length).abs() > 0.1,
        "lengths unlike: {open_length} {close_length}"
    );
    for _ in 0..12 {
        close_to(fraction(&door, open), fraction(&door, close), "in step");
        let before = fraction(&door, open);
        door.frame();
        let cycle = 0.5 * open_length + 0.5 * close_length;
        close_to(
            fraction(&door, open),
            (before + 0.1 / cycle).rem_euclid(1.0),
            "a frame of the cycle",
        );
    }
}

/// A blend space is faded into and out of as a state is: its clips drawn as much as its weight
/// times their shares, and stopped once it is out.
#[test]
fn a_blend_space_fades_in_and_out_as_a_state() {
    let states = format!(
        r#"{{ "name": "Shut", "when": "Gate.Shut", "clip": "models/door.gltf#Close" }}, {}"#,
        swing("", "")
    );
    let mut door = gated("blend-fade", &controller(r#""fade": 0.4,"#, &states), true);
    door.settled();
    assert_eq!(door.current(), 1, "Swing");
    let (open, close) = (door.clip("Open"), door.clip("Close"));

    door.shut(true);
    door.frame();
    let weights = door.weights();
    close_to(weights[0], 0.25, "Shut fading in");
    close_to(weights[1], 0.75, "Swing fading out");
    close_to(door.drawn(open), 0.75, "Open, all of Swing at 0");
    close_to(door.drawn(close), 0.25, "Close, all Shut's");

    door.frames(3);
    assert_eq!(door.weights(), [1.0, 0.0]);
    assert!(door.playing(open).is_none(), "Open stopped once Swing was out");

    door.shut(false);
    door.frame();
    close_to(door.weights()[1], 0.25, "Swing back, from nothing");
}

/// A blend space that leaves at its end waits for its cycle to come round.
#[test]
fn a_blend_space_that_leaves_at_its_end_waits_for_its_cycle() {
    let states = format!(
        r#"{}, {{ "name": "Close", "clip": "models/door.gltf#Close" }}"#,
        swing(r#""when": "Gate.Shut","#, r#""leaves": "end","#)
    );
    let mut door = gated("blend-end", &controller(r#""fade": 0.0,"#, &states), true);
    door.settled();
    door.shut(true);
    door.frame();
    assert_eq!(door.current(), 0);
    door.shut(false);
    door.frame();
    assert_eq!(door.flags(0), StateReport::PLAYS | StateReport::WAITS, "within its cycle");
    let mut frames = 0;
    while door.current() == 0 {
        door.frame();
        frames += 1;
        assert!(frames < 20, "a cycle of all Open is shorter than two seconds");
    }
}

/// A blend space placed along a field the world has not, along one that is true or false, or along
/// none yet never plays, and says so.
#[test]
fn a_blend_space_placed_along_no_number_never_plays() {
    for (name, along) in [("nope", "Gate.Nope"), ("flag", "Gate.Shut"), ("none", "")] {
        let states = format!(
            r#"{{ "name": "Swing", "blend": {{ "along": "{along}", "points": [ {{ "clip": "models/door.gltf#Open" }} ] }} }},
            {{ "name": "Close", "clip": "models/door.gltf#Close" }}"#
        );
        let mut door =
            gated(&format!("blend-{name}"), &controller(r#""fade": 0.0,"#, &states), true);
        door.settled();
        assert_eq!(door.current(), 1, "{along}: Close");
        assert_eq!(door.flags(0), StateReport::BROKEN, "{along}");
    }
}

/// On a plane, a blend space's clips are mixed by where both its fields are among its points.
#[test]
fn a_blend_space_on_a_plane_mixes_by_both_fields() {
    let states = r#"{ "name": "Lean", "blend": { "along": ["Gate.Want", "Gate.Lean"], "points": [
        { "clip": "models/door.gltf#Open", "at": [0, 0] },
        { "clip": "models/door.gltf#Close", "at": [1, 0] },
        { "clip": "models/door.gltf#Close", "at": [0, 1] } ] } }"#;
    let mut door = gated("blend-plane", &controller(r#""fade": 0.0,"#, states), true);
    door.settled();
    let (open, close) = (door.clip("Open"), door.clip("Close"));
    door.want(0.25);
    door.lean(0.25);
    door.frame();
    close_to(door.drawn(open), 0.5, "Open");
    close_to(door.drawn(close), 0.5, "Close, a quarter from each of its points");
    let (_, states, shares) = door.report();
    assert_eq!((states[0].points, states[0].at), (3, [0.25, 0.25]));
    for (share, want) in shares.iter().zip([0.5, 0.25, 0.25]) {
        close_to(*share, want, "a share");
    }
}

/// A state that played a clip and plays a blend space once its file is read again is faded into
/// anew; one changed only in its points takes them as it plays.
#[test]
fn a_state_given_a_blend_space_as_the_game_plays_is_faded_into_anew() {
    let close = r#"{ "name": "Swing", "clip": "models/door.gltf#Close" }"#;
    let mut door = gated("blend-reload", &controller(r#""fade": 0.2,"#, close), true);
    door.settled();
    let (open, shut) = (door.clip("Open"), door.clip("Close"));
    assert_eq!(door.drawn(shut), 1.0);

    door.rewrite(&controller(r#""fade": 0.2,"#, &swing("", "")));
    door.frame();
    close_to(door.drawn(open), 0.5, "Open half in, all Swing's at 0");
    door.frames(2);
    close_to(door.drawn(open), 1.0, "and all");

    let moved = swing("", "").replace(r#""at": 0 }"#, r#""at": 2 }"#);
    door.rewrite(&controller(r#""fade": 0.2,"#, &moved));
    door.frame();
    close_to(door.drawn(shut), 1.0, "Open moved past Close: all Close at 0");

    let opened = swing("", "").replace("#Close", "#Open");
    door.rewrite(&controller(r#""fade": 0.2,"#, &opened));
    door.frame();
    assert!(door.playing(shut).is_none(), "Close, no point's clip now, stopped");
    close_to(door.drawn(open), 1.0, "all Open");
}

/// A blend space faded into from one of its own clips carries that clip on where it is.
#[test]
fn a_blend_space_faded_into_from_its_own_clip_carries_it_on() {
    let states = format!(
        r#"{}, {{ "name": "Close", "clip": "models/door.gltf#Close" }}"#,
        swing(r#""when": "Gate.Shut","#, "")
    );
    let mut door = gated("blend-carry", &controller(r#""fade": 0.3,"#, &states), true);
    door.want(1.0);
    door.settled();
    door.frames(2);
    let close = door.clip("Close");
    let before = door.playing(close).unwrap();

    door.shut(true);
    door.frame();
    assert_eq!(door.current(), 0);
    let after = door.playing(close).unwrap();
    close_to(after.time, (before.time + 0.1).rem_euclid(before.duration), "Close carried on");
    close_to(
        after.weight,
        1.0,
        "all Close: Swing's share of it fading in as Close's own fades out",
    );
    let open = door.clip("Open");
    let open = door.playing(open).unwrap();
    close_to(open.time / open.duration, after.time / after.duration, "Open put in step with it");
}

/// A state that played nothing and plays a blend space once its file is read again fades it in,
/// though its clip, none, is the same.
#[test]
fn a_state_that_played_nothing_given_a_blend_space_fades_it_in() {
    let nothing = r#"{ "name": "Swing" }"#;
    let mut door = gated("blend-nothing", &controller(r#""fade": 0.2,"#, nothing), true);
    door.until(|door| door.current() == 0);
    door.rewrite(&controller(r#""fade": 0.2,"#, &swing("", "")));
    door.frame();
    let open = door.clip("Open");
    close_to(door.drawn(open), 0.5, "Open half in, all Swing's at 0");
}

/// The door's first layer: Close, always, cut to.
const UNDER: &str = r#"{ "name": "Base", "fade": 0.0, "states": [ { "name": "Close", "clip": "models/door.gltf#Close" } ] }"#;

/// A controller of the door's first layer and `upper` over it.
fn two_layers(upper: &str) -> String {
    format!(r#"{{ "abyssController": 3, "layers": [ {UNDER}, {upper} ] }}"#)
}

impl Gated {
    /// A door of its own beside it in the same world, with no controller: what a clip posed shows.
    fn beside(&mut self, name: &str) -> (Entity, Entity) {
        let bevy = self.world.bevy_world_mut();
        let door = bevy
            .spawn((Name::new(name.to_owned()), Transform::default(), Animator::default()))
            .id();
        bevy.spawn((Name::new("Frame"), Transform::default(), ChildOf(door)));
        let hinge = bevy
            .spawn((Name::new("Hinge"), Transform::from_xyz(-0.5, 0.0, 0.0), ChildOf(door)))
            .id();
        bevy.spawn((Name::new("Panel"), Transform::default(), ChildOf(hinge)));
        (door, hinge)
    }

    /// How the hinge `hinge` is turned now.
    fn turned(&self, hinge: Entity) -> Quat {
        self.world.bevy_world().get::<Transform>(hinge).unwrap().rotation
    }

    /// Runs until both of the door's clips play, have landed and have moved on, and holds every clip
    /// where it is: then the time of the clip `clip` and of the other, Close.
    fn held(&mut self, clip: u64) -> (f32, f32) {
        let close = self.clip("Close");
        self.until(|door| {
            let states = door.world.animator_state(door.root.to_bits()).unwrap();
            states.len() >= 2 && states.iter().all(|state| state.duration > 0.0 && state.time > 0.0)
        });
        self.world.bevy_world_mut().get_mut::<Animator>(self.root).unwrap().speed = 0.0;
        self.frames(2);
        let states = self.world.animator_state(self.root.to_bits()).unwrap();
        let time = |wanted: &dyn Fn(u64) -> bool| {
            states.iter().find(|state| wanted(state.clip)).map(|state| state.time).unwrap()
        };
        (time(&|each| each == clip || (clip == 0 && each != close)), time(&|each| each == close))
    }

    /// The hinge of a door beside it with `clip` posed at `time`.
    fn posed(&mut self, name: &str, clip: u64, time: f32) -> Entity {
        let (door, hinge) = self.beside(name);
        self.frame();
        self.world.pose_clip(door.to_bits(), clip, time).unwrap();
        hinge
    }
}

/// Whether `got` turns within a thousandth of a radian of `want`, by the turn from one to the other.
/// Not by `Quat::angle_between`, whose arccosine of the two's dot product, near 1 when they are
/// alike, makes a rounding in the seventh place a thousandth of a radian: two that print alike, of
/// length 0.99999991 as an Apple M4 rounds them, were 1.2e-3 apart by it.
fn turned_alike(got: Quat, want: Quat, what: &str) {
    let between = got * want.conjugate();
    let angle = 2.0 * between.xyz().length().atan2(between.w.abs());
    assert!(angle < 1e-3, "{what}: {got:?}, wanted {want:?}");
}

/// A layer that overrides, of weight 1, masked to the hinge: the hinge turns as its clip says,
/// whatever the layer under it plays. Masked to the frame alone, the hinge turns as the layer under
/// it says.
#[test]
fn a_layer_overrides_the_bones_its_mask_names() {
    for (name, bones, shows_open) in
        [("mask-hinge", r#"["Hinge"]"#, true), ("mask-frame", r#"["Frame"]"#, false)]
    {
        let upper = format!(
            r#"{{ "name": "Over", "fade": 0.0, "mask": {{ "bones": {bones} }}, "states": [ {{ "name": "Open", "clip": "models/door.gltf#Open" }} ] }}"#
        );
        let mut door = gated(name, &two_layers(&upper), true);
        let (open, close) = (door.clip("Open"), door.clip("Close"));
        let (at_open, at_close) = door.held(open);
        let posed_open = door.posed("open", open, at_open);
        let posed_close = door.posed("close", close, at_close);
        door.frames(2);
        let want = if shows_open { door.turned(posed_open) } else { door.turned(posed_close) };
        turned_alike(door.turned(door.hinge), want, name);
        assert!(
            door.turned(posed_open).angle_between(door.turned(posed_close)) > 1e-2,
            "unlike poses"
        );
        assert_eq!(door.report().0[1].weight, 1.0, "all laid over");
    }
}

/// Half a layer's weight lays it over what is under it half way; a layer's weight read again is
/// laid over at once.
#[test]
fn a_layers_weight_is_how_far_it_is_laid_over_what_is_under_it() {
    let upper = r#"{ "name": "Over", "fade": 0.0, "weight": 0.5, "states": [ { "name": "Open", "clip": "models/door.gltf#Open" } ] }"#;
    let mut door = gated("layer-half", &two_layers(upper), true);
    let (open, close) = (door.clip("Open"), door.clip("Close"));
    let (at_open, at_close) = door.held(open);
    let posed_open = door.posed("open", open, at_open);
    let posed_close = door.posed("close", close, at_close);
    door.frames(2);
    let half = door.turned(posed_close).slerp(door.turned(posed_open), 0.5);
    turned_alike(door.turned(door.hinge), half, "half way");
    assert_eq!(door.report().0[1].weight, 0.5);

    door.rewrite(&two_layers(&upper.replace("0.5", "0.25")));
    door.frame();
    assert_eq!(door.report().0[1].weight, 0.25, "read again");
}

/// A layer that adds lays its clip's movement away from its first frame on top of what is under it:
/// the turn Open has made since its first frame, on top of Close.
#[test]
fn a_layer_that_adds_lays_its_clips_movement_on_top() {
    let upper = r#"{ "name": "Add", "fade": 0.0, "blending": "additive", "states": [ { "name": "Open", "clip": "models/door.gltf#Open" } ] }"#;
    let mut door = gated("layer-add", &two_layers(upper), true);
    let (open, close) = (door.clip("Open"), door.clip("Close"));
    let (at_open, at_close) = door.held(0);
    let posed_open = door.posed("open", open, at_open);
    let posed_first = door.posed("first", open, 0.0);
    let posed_close = door.posed("close", close, at_close);
    door.frames(2);
    let moved = door.turned(posed_open) * door.turned(posed_first).inverse();
    turned_alike(door.turned(door.hinge), moved * door.turned(posed_close), "on top of Close");
    assert!(moved.angle_between(Quat::IDENTITY) > 1e-2, "Open has moved since its first frame");
    let states = door.world.animator_state(door.root.to_bits()).unwrap();
    assert!(
        states.iter().all(|state| state.clip != open),
        "its own clip, relative, not Open itself"
    );
    let relative = states.iter().find(|state| state.clip != close).unwrap().clip;
    assert_eq!(door.world.asset_path(relative).unwrap(), "models/door.gltf#Open", "named as Open");
    assert_eq!(door.report().0[1].weight, 1.0);

    // At half its weight, half the movement.
    door.rewrite(&two_layers(&upper.replace(r#""blending""#, r#""weight": 0.5, "blending""#)));
    door.frames(2);
    let half = Quat::IDENTITY.slerp(moved, 0.5);
    turned_alike(door.turned(door.hinge), half * door.turned(posed_close), "half on top of Close");
    assert_eq!(door.report().0[1].weight, 0.5);
}

/// A layer above the first whose state holds from the animator's first frame is cut to, as the
/// first layer is, however long its fade.
#[test]
fn a_layer_whose_state_holds_from_the_first_frame_is_cut_to() {
    let upper = r#"{ "name": "Over", "fade": 0.4, "states": [ { "name": "Open", "clip": "models/door.gltf#Open" } ] }"#;
    let mut door = gated("layer-first", &two_layers(upper), true);
    door.until(|door| door.report().0.len() == 2 && door.report().0[1].current == 0);
    assert_eq!(door.report().0[1].weight, 1.0, "cut to");
}

/// A layer its file no longer has, read again, is let go of at once: its clips stopped.
#[test]
fn a_layer_gone_from_its_file_stops_its_clips() {
    let upper = r#"{ "name": "Over", "fade": 0.0, "states": [ { "name": "Open", "clip": "models/door.gltf#Open" } ] }"#;
    let mut door = gated("layer-gone", &two_layers(upper), true);
    door.until(|door| door.report().0.len() == 2 && door.report().0[1].current == 0);
    let open = door.clip("Open");
    assert!(door.playing(open).is_some());
    door.rewrite(&format!(r#"{{ "abyssController": 3, "layers": [ {UNDER} ] }}"#));
    door.frame();
    assert_eq!(door.report().0.len(), 1);
    assert!(door.playing(open).is_none(), "Open, the gone layer's, stopped");
}

/// A mask read again moves the bones it names now, and no longer those it named.
#[test]
fn a_mask_read_again_moves_the_bones_it_names_now() {
    let masked = |bones: &str| {
        two_layers(&format!(
            r#"{{ "name": "Over", "fade": 0.0, "mask": {{ "bones": {bones} }}, "states": [ {{ "name": "Open", "clip": "models/door.gltf#Open" }} ] }}"#
        ))
    };
    let mut door = gated("mask-again", &masked(r#"["Frame"]"#), true);
    let (open, close) = (door.clip("Open"), door.clip("Close"));
    let (at_open, at_close) = door.held(open);
    let posed_open = door.posed("open", open, at_open);
    let posed_close = door.posed("close", close, at_close);
    door.frames(2);
    turned_alike(door.turned(door.hinge), door.turned(posed_close), "the frame alone: Close");

    door.rewrite(&masked(r#"["Hinge"]"#));
    door.frames(2);
    turned_alike(door.turned(door.hinge), door.turned(posed_open), "the hinge now: Open");
}

/// A layer above the first where nothing holds lets go: it fades out over its fade, and what is
/// under it shows through; and fades in again as a state holds.
#[test]
fn a_layer_where_nothing_holds_lets_go() {
    let upper = r#"{ "name": "Over", "fade": 0.2, "states": [ { "name": "Open", "when": "Gate.Shut", "clip": "models/door.gltf#Open" } ] }"#;
    let mut door = gated("layer-go", &two_layers(upper), true);
    door.settled();
    let layer = |door: &Gated| door.report().0[1];
    assert_eq!((layer(&door).current, layer(&door).weight), (-1, 0.0), "nothing holds yet");

    door.shut(true);
    door.frame();
    assert_eq!(layer(&door).current, 0);
    assert!((layer(&door).weight - 0.5).abs() < 1e-4, "fading in: {:?}", layer(&door));
    door.frame();
    assert_eq!(layer(&door).weight, 1.0);

    door.shut(false);
    door.frame();
    assert_eq!(layer(&door).current, -1, "let go");
    assert!((layer(&door).weight - 0.5).abs() < 1e-4, "fading out: {:?}", layer(&door));
    door.frame();
    assert_eq!(layer(&door).weight, 0.0);
    let open = door.clip("Open");
    assert!(door.playing(open).is_none(), "its clip stopped once it was out");
}

/// A layer above the first that waits for its state's end before it lets go.
#[test]
fn a_layer_lets_go_only_as_its_state_may_be_left() {
    let upper = r#"{ "name": "Over", "fade": 0.0, "states": [ { "name": "Open", "when": "Gate.Shut", "clip": "models/door.gltf#Open", "leaves": { "after": 0.3 } } ] }"#;
    let mut door = gated("layer-wait", &two_layers(upper), true);
    door.settled();
    door.shut(true);
    door.frame();
    door.shut(false);
    door.frame();
    assert_eq!(door.report().0[1].current, 0, "it waits");
    assert_eq!(door.flags_of(1, 0), StateReport::PLAYS | StateReport::WAITS);
    door.frames(2);
    assert_eq!(door.report().0[1].current, -1, "then lets go");
}

impl Gated {
    /// The flags of the state `state` of the layer `layer`.
    fn flags_of(&self, layer: usize, state: usize) -> u32 {
        let (layers, states, _) = self.report();
        let before: usize = layers[..layer].iter().map(|each| each.states as usize).sum();
        states[before + state].flags
    }
}

/// A layer that adds a clip whose first frame is not where the bone rests adds only its movement
/// since: Close, which starts open, laid on Open as the turn it has made since its first frame.
#[test]
fn a_layer_that_adds_lays_a_clip_on_from_its_own_first_frame() {
    let under = r#"{ "name": "Base", "fade": 0.0, "states": [ { "name": "Open", "clip": "models/door.gltf#Open" } ] }"#;
    let upper = r#"{ "name": "Add", "fade": 0.0, "blending": "additive", "states": [ { "name": "Close", "clip": "models/door.gltf#Close" } ] }"#;
    let controller = format!(r#"{{ "abyssController": 3, "layers": [ {under}, {upper} ] }}"#);
    let mut door = gated("layer-add-close", &controller, true);
    let (open, close) = (door.clip("Open"), door.clip("Close"));
    door.until(|door| {
        let states = door.world.animator_state(door.root.to_bits()).unwrap();
        states.len() >= 2 && states.iter().all(|state| state.duration > 0.0 && state.time > 0.0)
    });
    door.world.bevy_world_mut().get_mut::<Animator>(door.root).unwrap().speed = 0.0;
    door.frames(2);
    let states = door.world.animator_state(door.root.to_bits()).unwrap();
    let at_open = states.iter().find(|state| state.clip == open).unwrap().time;
    let at_close = states.iter().find(|state| state.clip != open).unwrap().time;

    let posed_close = door.posed("close", close, at_close);
    let posed_first = door.posed("first", close, 0.0);
    let posed_open = door.posed("open", open, at_open);
    door.frames(2);
    let first = door.turned(posed_first);
    assert!(first.angle_between(Quat::IDENTITY) > 1e-2, "Close starts open");
    let moved = door.turned(posed_close) * first.inverse();
    turned_alike(door.turned(door.hinge), moved * door.turned(posed_open), "its movement on Open");
}

impl Gated {
    /// Plays `clip` from code on the layer named `layer` — the first for none — at `priority`.
    fn act(&mut self, clip: u64, layer: &str, priority: i32, looped: bool) -> u64 {
        let key = if layer.is_empty() { 0 } else { layer_key(layer) };
        self.world.play_action(self.root.to_bits(), clip, 0.0, Some(looped), key, priority).unwrap()
    }

    fn how(&self, action: u64) -> ActionState {
        self.world.action_state(self.root.to_bits(), action).unwrap()
    }

    fn weigh(&mut self, layer: &str, weight: f32, fade: f32) {
        self.world.set_layer_weight(self.root.to_bits(), layer_key(layer), weight, fade).unwrap();
    }

    /// Runs until the clip `clip` has landed.
    fn landed(&mut self, clip: u64) {
        self.until(|door| door.world.asset_state(clip).unwrap() == AssetState::Loaded);
    }
}

/// Over the first layer, where nothing of its own holds: the layer `Over`, which plays Open while
/// the gate is shut.
const OVER: &str = r#"{ "name": "Over", "fade": 0.0, "states": [ { "name": "Open", "when": "Gate.Shut", "clip": "models/door.gltf#Open" } ] }"#;

/// An action plays on the layer its name names, laid over though nothing of the layer's own holds,
/// until its clip is done, and the layer lets go again; one naming a layer the controller has not
/// plays on the first.
#[test]
fn an_action_plays_on_the_layer_its_name_names() {
    let mut door = gated("action-layer", &two_layers(OVER), false);
    door.settled();
    let open = door.clip("Open");
    door.landed(open);
    let action = door.act(open, "Over", 0, false);
    assert_eq!(door.how(action), ActionState::Playing);
    door.frame();
    let layers = door.report().0;
    assert_eq!((layers[0].action, layers[1].action), (0, open), "on the layer named");
    assert_eq!(layers[1].weight, 1.0, "laid over");

    door.until(|door| door.how(action) != ActionState::Playing);
    assert_eq!(door.how(action), ActionState::Played);
    door.frame();
    assert_eq!(door.report().0[1].action, 0);
    assert_eq!(door.report().0[1].weight, 0.0, "let go of again");

    let nowhere = door.act(open, "Nowhere", 0, true);
    door.frame();
    assert_eq!(door.report().0[0].action, open, "on the first");
    assert_eq!(door.how(nowhere), ActionState::Playing);
}

/// An action playing on a layer refuses one of a lower priority, and is replaced by one of its own
/// or higher; the same clip played again is carried on at the higher of the two priorities.
#[test]
fn an_action_is_replaced_only_by_one_of_its_priority_or_higher() {
    use ActionState::{Playing, Refused, Replaced};

    let mut door = gated("action-priority", &controller(r#""fade": 0.0,"#, OPEN_CLOSE), true);
    door.settled();
    let (open, close) = (door.clip("Open"), door.clip("Close"));
    door.landed(open);
    door.landed(close);
    let attack = door.act(open, "", 5, true);
    door.frame();
    let flinch = door.act(close, "", 4, true);
    assert_eq!((door.how(attack), door.how(flinch)), (Playing, Refused));
    door.frame();
    assert_eq!((door.report().0[0].action, door.report().0[0].priority), (open, 5));

    let again = door.act(open, "", 0, true);
    assert_eq!(door.how(again), Playing, "carried on");
    door.frame();
    assert_eq!(door.report().0[0].priority, 5, "at the higher");

    let flinch = door.act(close, "", 5, true);
    assert_eq!(
        (door.how(attack), door.how(again), door.how(flinch)),
        (Replaced, Replaced, Playing)
    );
    door.frame();
    assert_eq!(door.report().0[0].action, close);
}

/// Stopping a layer stops only what code played on it; stopping them all, every layer's.
#[test]
fn stopping_a_layer_stops_only_what_code_played_on_it() {
    let mut door = gated("action-stop", &two_layers(OVER), true);
    door.settled();
    let open = door.clip("Open");
    door.landed(open);
    let up = door.act(open, "Over", 0, true);
    let down = door.act(open, "", 0, true);
    door.frame();
    door.world.stop_layer(door.root.to_bits(), layer_key("Over")).unwrap();
    assert_eq!((door.how(up), door.how(down)), (ActionState::Stopped, ActionState::Playing));
    door.frame();
    assert_eq!((door.report().0[0].action, door.report().0[1].action), (open, 0));

    door.world.stop_clips(door.root.to_bits()).unwrap();
    assert_eq!(door.how(down), ActionState::Stopped);
}

/// A layer's weight set from code goes there from where it is over the time asked, and is kept
/// over its file's as the file is read again; numbers past 0 to 1 are held to it, and an animator
/// no controller runs, or a weight that is not a number, is refused.
#[test]
fn a_layers_weight_set_from_code_goes_there_over_its_time() {
    let upper = r#"{ "name": "Over", "fade": 0.0, "states": [ { "name": "Open", "clip": "models/door.gltf#Open" } ] }"#;
    let mut door = gated("action-weight", &two_layers(upper), true);
    door.until(|door| door.report().0.len() == 2 && door.report().0[1].weight == 1.0);
    door.weigh("Over", 0.5, 0.2);
    door.frame();
    close_to(door.report().0[1].weight, 0.75, "half way there");
    door.frame();
    close_to(door.report().0[1].weight, 0.5, "there");

    door.rewrite(&two_layers(&upper.replace(r#""fade""#, r#""weight": 0.25, "fade""#)));
    door.frame();
    close_to(door.report().0[1].weight, 0.5, "kept over the file's");
    door.weigh("Over", 2.0, 0.2);
    door.frame();
    close_to(door.report().0[1].weight, 0.75, "from where it was");
    door.frame();
    close_to(door.report().0[1].weight, 1.0, "held to one");
    door.weigh("Base", 0.0, 0.0);
    door.frame();
    assert_eq!(door.report().0[0].weight, 1.0, "the first is not weighed");

    let (plain, _) = door.beside("plain");
    door.frame();
    let world = &mut door.world;
    assert!(world.set_layer_weight(plain.to_bits(), layer_key("Over"), 0.5, 0.0).is_err());
    assert!(world.set_layer_weight(door.root.to_bits(), layer_key("Over"), f32::NAN, 0.0).is_err());
}

/// What code asks of an animator before its controller is read — an action on a layer, and the
/// layer's weight — is done once it is.
#[test]
fn what_code_asks_before_the_controller_is_read_is_done_once_it_is() {
    let mut door = gated("action-early", &two_layers(OVER), true);
    let (open, close) = (door.clip("Open"), door.clip("Close"));
    let root = door.root.to_bits();

    // Stopped as they wait, a layer's and then all: never played.
    let over = door.act(open, "Over", 0, true);
    let under = door.act(close, "", 0, true);
    door.world.stop_layer(root, layer_key("Over")).unwrap();
    assert_eq!((door.how(over), door.how(under)), (ActionState::Stopped, ActionState::Playing));
    let again = door.act(open, "Over", 0, true);
    door.world.stop_clips(root).unwrap();
    assert_eq!((door.how(under), door.how(again)), (ActionState::Stopped, ActionState::Stopped));

    let action = door.act(open, "Over", 0, true);
    door.weigh("Over", 0.5, 0.0);
    assert_eq!(door.how(action), ActionState::Playing, "waiting");
    door.until(|door| door.report().0.len() == 2 && door.report().0[1].action == open);
    door.frame();
    close_to(door.report().0[1].weight, 0.5, "weighed");
    assert_eq!(door.how(action), ActionState::Playing);
    assert_eq!(door.report().0[0].action, 0, "what was stopped never played");

    // Done once: weighed again, the weight asked before does not come back; stopped, neither does
    // the action.
    door.weigh("Over", 1.0, 0.0);
    door.frames(2);
    close_to(door.report().0[1].weight, 1.0, "weighed again");
    door.world.stop_layer(root, layer_key("Over")).unwrap();
    door.frames(2);
    assert_eq!(door.report().0[1].action, 0);
}

/// An action on a layer above the first holds its list: the layer does not let go as its state no
/// longer holds, until the action is stopped.
#[test]
fn an_action_holds_its_layers_list() {
    let mut door = gated("action-holds", &two_layers(OVER), true);
    door.settled();
    let close = door.clip("Close");
    door.landed(close);
    door.shut(true);
    door.until(|door| door.report().0[1].current == 0);
    door.act(close, "Over", 0, true);
    door.shut(false);
    door.frames(2);
    assert_eq!(door.report().0[1].current, 0, "held");
    assert_eq!(door.report().0[1].weight, 1.0);

    door.world.stop_layer(door.root.to_bits(), layer_key("Over")).unwrap();
    door.frame();
    assert_eq!(door.report().0[1].current, -1, "let go once it is stopped");
}

/// What code played on a layer, and the weight it gave it, go on as the controller is read again;
/// a layer gone from it stops what code played there.
#[test]
fn a_controller_read_again_keeps_what_code_asked_of_its_layers() {
    let mut door = gated("action-again", &two_layers(OVER), true);
    door.settled();
    let open = door.clip("Open");
    door.landed(open);
    let action = door.act(open, "Over", 0, true);
    door.weigh("Over", 0.5, 0.0);
    door.frames(2);
    door.rewrite(&two_layers(&OVER.replace("Gate.Shut", "Gate.Want > 2")));
    door.frame();
    assert_eq!(door.report().0[1].action, open);
    close_to(door.report().0[1].weight, 0.5, "its weight kept");

    door.rewrite(&format!(r#"{{ "abyssController": 3, "layers": [ {UNDER} ] }}"#));
    door.frame();
    assert_eq!(door.how(action), ActionState::Stopped);
}

/// An action on a layer that adds plays its clip relative to its first frame, as the layer's own
/// states do, as much as the layer's weight from code: Close, which starts open, laid on Open as the
/// turn it has made since its first frame, and half of it at half the weight.
#[test]
fn an_action_on_a_layer_that_adds_lays_on_its_clips_movement() {
    let under = r#"{ "name": "Base", "fade": 0.0, "states": [ { "name": "Open", "clip": "models/door.gltf#Open" } ] }"#;
    let upper = r#"{ "name": "Add", "fade": 0.0, "blending": "additive", "states": [ { "name": "Close", "when": "Gate.Shut", "clip": "models/door.gltf#Close" } ] }"#;
    let controller = format!(r#"{{ "abyssController": 3, "layers": [ {under}, {upper} ] }}"#);
    let mut door = gated("action-add", &controller, true);
    let (open, close) = (door.clip("Open"), door.clip("Close"));
    door.landed(close);
    door.act(close, "Add", 0, true);
    let (at_open, at_close) = door.held(open);
    let posed_close = door.posed("close", close, at_close);
    let posed_first = door.posed("first", close, 0.0);
    let posed_open = door.posed("open", open, at_open);
    door.frames(2);
    let first = door.turned(posed_first);
    assert!(first.angle_between(Quat::IDENTITY) > 1e-2, "Close starts open");
    let moved = door.turned(posed_close) * first.inverse();
    turned_alike(door.turned(door.hinge), moved * door.turned(posed_open), "its movement on Open");

    door.weigh("Add", 0.5, 0.0);
    door.frames(2);
    let half = Quat::IDENTITY.slerp(moved, 0.5);
    turned_alike(door.turned(door.hinge), half * door.turned(posed_open), "half on Open");
    let layer = door.report().0[1];
    assert_eq!((layer.weight, layer.action_weight), (0.5, 1.0), "all of the layer, half laid on");
}

/// The commands play on a layer at a priority, set a layer's weight and stop a layer.
#[test]
fn the_commands_play_on_a_layer_weigh_it_and_stop_it() {
    use crate::command::{CommandHeader, CommandKind, apply};

    let mut door = gated("action-commands", &two_layers(OVER), true);
    door.settled();
    let open = door.clip("Open");
    door.landed(open);
    let root = door.root.to_bits();
    let over = layer_key("Over");
    let run = |door: &mut Gated, kind: CommandKind, data: &[u64]| {
        let bytes: Vec<u8> = data.iter().flat_map(|value| value.to_le_bytes()).collect();
        let headers = [CommandHeader { kind: kind as u32, archetype: 0, count: 1, data_offset: 0 }];
        // SAFETY: `bytes` holds exactly the payload the header describes.
        unsafe { apply(&mut door.world, &headers, bytes.as_ptr(), bytes.len()) }.unwrap();
        door.frame();
    };

    // A payload short of what its command says is refused before any of it is read.
    for (kind, words) in
        [(CommandKind::PlayClip, 5), (CommandKind::StopClips, 2), (CommandKind::SetLayerWeight, 3)]
    {
        let bytes = vec![0u8; (words - 1) * 8];
        let headers = [CommandHeader { kind: kind as u32, archetype: 0, count: 1, data_offset: 0 }];
        // SAFETY: refused as too short before any of it is read.
        let applied = unsafe { apply(&mut door.world, &headers, bytes.as_ptr(), bytes.len()) };
        assert!(matches!(applied, Err(AbyssError::CommandOutOfBounds { .. })), "{kind:?}");
    }

    let play = u64::from(0f32.to_bits()) | (1 << 32);
    door.world.play_action(root, open, 0.0, Some(true), 0, 0).unwrap();
    run(&mut door, CommandKind::PlayClip, &[root, open, play, over, u64::from((-2i32) as u32)]);
    assert_eq!((door.report().0[1].action, door.report().0[1].priority), (open, -2));

    let weight = u64::from(0.5f32.to_bits()) | (u64::from(0.2f32.to_bits()) << 32);
    run(&mut door, CommandKind::SetLayerWeight, &[root, over, weight]);
    close_to(door.report().0[1].weight, 0.75, "half way there");

    run(&mut door, CommandKind::StopClips, &[root, over]);
    assert_eq!(
        (door.report().0[0].action, door.report().0[1].action),
        (open, 0),
        "the first's kept"
    );
}

/// The copy of a clip relative to its first frame, which a layer that adds plays in its place from
/// code, is loaded once for the clip and let go of with it.
#[test]
fn a_clips_relative_copy_is_loaded_once_and_let_go_of_with_it() {
    let mut door = gated(
        "action-relative",
        &format!(r#"{{ "abyssController": 3, "layers": [ {UNDER} ] }}"#),
        true,
    );
    let open = door.clip("Open");
    let mut registry = door.world.take_asset_registry();
    let first = registry.relative_clip(door.world.bevy_world_mut(), open);
    let again = registry.relative_clip(door.world.bevy_world_mut(), open);
    door.world.restore_asset_registry(registry);
    let (first, again) = (first.unwrap(), again.unwrap());
    assert_eq!(first, again, "once");
    assert_ne!(first, open);
    assert_eq!(door.world.asset_path(first).unwrap(), "models/door.gltf#Open");

    door.world.release_asset(open).unwrap();
    door.frames(2);
    assert!(door.world.asset_path(first).is_err(), "let go of with its clip");
}
