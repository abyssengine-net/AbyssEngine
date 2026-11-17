//! A game's own Rust: one component and the system that moves what carries it.
//!
//! This is what a game with a Rust plugin looks like. The crate, in the game's `rust` folder,
//! depends on `abyss-ffi`, writes an ordinary Bevy plugin, and names it with
//! [`abyss_ffi::plugin!`]. The build links it into the game's library with the engine; the game's
//! C# loads that library in place of the engine's own, and every world it makes has [`Orbit`] —
//! found by name, described, added from the inspector's list and kept in a scene, with nothing on
//! the C# side declaring it.
//!
//! Two plugins, because one part of it is for whoever edits the game as much as for playing it:
//! [`OrbitPlugin`] goes round only while the game plays, and [`OrbitPlacing`], named
//! `#[execute_always]`, puts each orbit on its circle while it is edited too, and draws the circle
//! with Bevy's `Gizmos` for the editor's Scene panel.

use core::f32::consts::TAU;

use abyss_ffi::{EditorSelection, Range, Tooltip};
use bevy_app::{App, Plugin, Update};
use bevy_color::Color;
use bevy_ecs::prelude::*;
use bevy_gizmos::gizmos::Gizmos;
use bevy_math::Vec3;
use bevy_reflect::prelude::*;
use bevy_time::Time;
use bevy_transform::components::{GlobalTransform, Transform};

/// Moves an entity round a circle in the ground plane, about its parent or the origin.
///
/// Requires a transform, so adding it to an entity without one brings one, as adding a light does.
/// Its fields say how the inspector shows them, as the game's C# `Wobble`'s do, with the same
/// names as Bevy's custom attributes.
#[derive(Component, Reflect, Debug, Clone, Copy, PartialEq)]
#[reflect(Component, Default)]
#[require(Transform)]
pub struct Orbit {
    /// How far from the center, in meters.
    #[reflect(@Tooltip("How far from the center, in meters."))]
    pub radius: f32,
    /// How fast it goes round, in radians a second.
    #[reflect(@Range(0.0, 10.0))]
    #[reflect(@Tooltip("How fast it goes round, in radians a second."))]
    pub speed: f32,
    /// Where it is on the circle, in radians from the X axis towards Z.
    #[reflect(@Tooltip("Where it is on the circle, in radians from the X axis towards Z."))]
    pub angle: f32,
}

impl Default for Orbit {
    fn default() -> Self {
        Self { radius: 1.0, speed: 1.0, angle: 0.0 }
    }
}

/// How far round everything has gone between them, in turns: the game's score, as far as it has
/// one.
///
/// A resource, so Stop puts it back as it was at Play, as it puts back where everything was.
#[derive(Resource, Reflect, Debug, Default, Clone, Copy, PartialEq)]
#[reflect(Resource, Default)]
pub struct Turns(pub f32);

/// How long the game has played, in seconds, by Bevy's clock: from zero at Play, and not while it
/// is paused.
///
/// Read from the clock rather than added up frame by frame, to show what the clock says.
#[derive(Resource, Reflect, Debug, Default, Clone, Copy, PartialEq)]
#[reflect(Resource, Default)]
pub struct Played(pub f32);

/// The plugin: the component, the system that moves it every Bevy frame the game plays, and how
/// far round and how long it has played.
pub struct OrbitPlugin;

impl Plugin for OrbitPlugin {
    fn build(&self, app: &mut App) {
        // Registered by the engine's `reflect_auto_register` already; said here as well so the
        // plugin does not depend on how the app it is added to was built.
        app.register_type::<Orbit>()
            .register_type::<Turns>()
            .register_type::<Played>()
            .init_resource::<Turns>()
            .init_resource::<Played>()
            .add_systems(Update, (orbit, played));
    }
}

abyss_ffi::plugin!(OrbitPlugin);

/// Puts what orbits where its orbit says, whenever the orbit changes — while the game is edited as
/// well as while it plays, as `#[execute_always]` below asks, so a radius or an angle typed into
/// the inspector moves it there and then — and draws each orbit's circle for whoever lays them out.
///
/// While the game plays, [`orbit`] has placed it already, and this places it again where it is.
pub struct OrbitPlacing;

impl Plugin for OrbitPlacing {
    fn build(&self, app: &mut App) {
        app.add_systems(Update, (place, draw).chain());
    }
}

abyss_ffi::plugin!(
    #[execute_always]
    OrbitPlacing
);

/// How long a frame is when the world has no clock.
///
/// A world has Bevy's clock only once it renders, and a headless one — a test, a server — steps
/// by frames. A sixtieth of a second each is what a game at its usual rate would see.
const FRAME_WITHOUT_A_CLOCK: f32 = 1.0 / 60.0;

fn orbit(
    time: Option<Res<Time>>,
    mut turns: ResMut<Turns>,
    mut orbiting: Query<(&mut Orbit, &mut Transform)>,
) {
    let step = time.map_or(FRAME_WITHOUT_A_CLOCK, |time| time.delta_secs());

    for (mut orbit, mut transform) in &mut orbiting {
        let by = orbit.speed * step;
        orbit.angle = (orbit.angle + by).rem_euclid(TAU);
        turns.0 += by.abs() / TAU;
        put(&orbit, &mut transform);
    }
}

fn played(time: Option<Res<Time>>, mut played: ResMut<Played>) {
    played.0 = time.map_or(played.0 + FRAME_WITHOUT_A_CLOCK, |time| time.elapsed_secs());
}

fn place(mut moved: Query<(&Orbit, &mut Transform), Changed<Orbit>>) {
    for (orbit, mut transform) in &mut moved {
        put(orbit, &mut transform);
    }
}

/// How many lines an orbit's circle is drawn with.
const CIRCLE_LINES: u16 = 64;

/// The color of an orbit's circle, and of one picked: a pale blue, faint until it is picked.
const RESTING: Color = Color::srgba(0.35, 0.8, 1.0, 0.4);
const PICKED: Color = Color::srgb(0.35, 0.8, 1.0);

/// Draws each orbit's circle round its center, at its height, and for one picked a line from the
/// center out to it.
fn draw(
    mut gizmos: Gizmos,
    selection: Res<EditorSelection>,
    orbits: Query<(Entity, &Orbit, &Transform, Option<&ChildOf>)>,
    parents: Query<&GlobalTransform>,
) {
    for (entity, orbit, transform, parent) in &orbits {
        // Its circle is in its parent's space, as its transform is.
        let around = parent
            .and_then(|parent| parents.get(parent.parent()).ok())
            .copied()
            .unwrap_or_default();
        let height = transform.translation.y;
        let at = |angle: f32| {
            around.transform_point(Vec3::new(
                orbit.radius * angle.cos(),
                height,
                orbit.radius * angle.sin(),
            ))
        };

        let picked = selection.is_selected(entity);
        let color = if picked { PICKED } else { RESTING };
        gizmos.linestrip(
            (0..=CIRCLE_LINES).map(|line| at(f32::from(line) / f32::from(CIRCLE_LINES) * TAU)),
            color,
        );

        if picked {
            gizmos.line(
                around.transform_point(Vec3::new(0.0, height, 0.0)),
                at(orbit.angle),
                color,
            );
        }
    }
}

/// Where on its circle an orbit is, across the ground; how high is left as it was.
fn put(orbit: &Orbit, transform: &mut Transform) {
    transform.translation.x = orbit.radius * orbit.angle.cos();
    transform.translation.z = orbit.radius * orbit.angle.sin();
}

#[cfg(test)]
mod tests {
    use abyss_core::AbyssWorld;
    use abyss_core::game::GameMode;

    use super::*;

    #[test]
    fn every_world_has_the_game_s_plugins() {
        let mut named: Vec<(&str, bool)> =
            abyss_core::game::plugins().map(|plugin| (plugin.name, plugin.always)).collect();
        named.sort();
        assert_eq!(named, [("OrbitPlacing", true), ("OrbitPlugin", false)]);

        let world = AbyssWorld::new();
        assert!(world.app().unwrap().is_plugin_added::<OrbitPlugin>());
        assert!(world.app().unwrap().is_plugin_added::<OrbitPlacing>());
    }
    #[test]
    fn its_component_is_found_by_name_and_brings_a_transform() {
        let mut world = AbyssWorld::new();
        let entity = world.bevy_world_mut().spawn_empty().id();

        let orbit = world.component_by_name("Orbit").expect("the plugin's component has a name");
        assert!(world.add_component(entity.to_bits(), orbit).unwrap());

        let added = world.bevy_world().entity(entity);
        assert_eq!(added.get::<Orbit>(), Some(&Orbit::default()));
        assert!(added.contains::<Transform>(), "adding it brings the transform it requires");
    }

    /// What its fields say reaches the engine: a tooltip on each, and a range on its speed.
    #[test]
    fn its_fields_say_how_they_are_shown() {
        let mut world = AbyssWorld::new();
        let orbit = world.component_by_name("Orbit").expect("the plugin's component has a name");
        let hints = world.field_hints(orbit).unwrap();

        let fields: Vec<&str> = hints.iter().map(|hint| hint.field.as_str()).collect();
        assert_eq!(fields, ["radius", "speed", "angle"]);
        assert!(hints.iter().all(|hint| hint.tooltip.is_some()), "{hints:?}");
        assert_eq!(hints[1].range, Some((0.0, 10.0)));
        assert_eq!(hints[0].range, None, "the radius is dragged below zero by the driven editor");
    }

    #[test]
    fn its_system_runs_on_a_bevy_frame() {
        let mut world = AbyssWorld::new();
        let entity =
            world.bevy_world_mut().spawn(Orbit { radius: 2.0, speed: TAU / 4.0, angle: 0.0 }).id();

        // A quarter of a turn a second, for one second's frames: from +X round to +Z.
        for _ in 0..60 {
            assert!(world.update_bevy().unwrap());
        }

        let transform = world.bevy_world().get::<Transform>(entity).unwrap();
        assert!(transform.translation.x.abs() < 1e-3, "{:?}", transform.translation);
        assert!((transform.translation.z - 2.0).abs() < 1e-3, "{:?}", transform.translation);
    }

    #[test]
    fn its_system_waits_while_the_game_is_edited_and_its_placing_does_not() {
        let mut world = AbyssWorld::new();
        let entity =
            world.bevy_world_mut().spawn(Orbit { radius: 2.0, speed: 1.0, angle: 0.0 }).id();

        // What an editor does before its first frame: the game is open and not playing.
        world.set_game_mode(GameMode::Editing).unwrap();
        for _ in 0..30 {
            assert!(world.update_bevy().unwrap());
        }

        let angle = |world: &AbyssWorld| world.bevy_world().get::<Orbit>(entity).unwrap().angle;
        let at =
            |world: &AbyssWorld| world.bevy_world().get::<Transform>(entity).unwrap().translation;
        assert_eq!(angle(&world), 0.0, "nothing of the game's moves anything while it is edited");
        assert_eq!(at(&world).x, 2.0, "but what always runs put it on its circle");

        // A quarter of the way round, typed into the inspector.
        world.bevy_world_mut().get_mut::<Orbit>(entity).unwrap().angle = TAU / 4.0;
        assert!(world.update_bevy().unwrap());
        assert!(at(&world).x.abs() < 1e-5 && (at(&world).z - 2.0).abs() < 1e-5, "{:?}", at(&world));
        assert_eq!(angle(&world), TAU / 4.0, "and still nothing goes round");

        world.set_game_mode(GameMode::Playing).unwrap();
        assert!(world.update_bevy().unwrap());
        assert!(angle(&world) > TAU / 4.0, "until it plays");
    }

    /// Stop puts the game's resources back as well as its entities: this crate named the game's
    /// plugins, so its types are the game's, and its score is one of them.
    #[test]
    fn stop_puts_the_turns_back() {
        assert_eq!(abyss_core::game::crates(), ["abyss_sample_orbit"]);

        let mut world = AbyssWorld::new();
        world.bevy_world_mut().spawn(Orbit { radius: 2.0, speed: TAU, angle: 0.0 });
        let turns = |world: &AbyssWorld| world.bevy_world().resource::<Turns>().0;

        let mut snapshot = world.snapshot(&[]).unwrap();
        assert_eq!(
            snapshot.resources(),
            2,
            "the game's score and its time, and none of the engine's"
        );

        for _ in 0..30 {
            assert!(world.update_bevy().unwrap());
        }
        assert!((turns(&world) - 0.5).abs() < 1e-3, "half a turn in half a second");

        world.restore(&mut snapshot).unwrap();
        assert_eq!(turns(&world), 0.0);
    }

    /// How long the game has played reads Bevy's clock from Play, not from when the world was
    /// made, and stands still while the game is paused.
    #[test]
    fn played_counts_from_play_and_not_while_paused() {
        use core::time::Duration;

        let mut world = AbyssWorld::new();
        world.app_mut().unwrap().add_plugins(bevy_time::TimePlugin).insert_resource(
            bevy_time::TimeUpdateStrategy::ManualDuration(Duration::from_millis(100)),
        );
        let played = |world: &AbyssWorld| world.bevy_world().resource::<Played>().0;

        // A second of the editor's, before anybody plays.
        world.set_game_mode(GameMode::Editing).unwrap();
        for _ in 0..11 {
            assert!(world.update_bevy().unwrap());
        }

        world.restart_game().unwrap();
        world.set_game_mode(GameMode::Playing).unwrap();
        for _ in 0..3 {
            assert!(world.update_bevy().unwrap());
        }
        assert!((played(&world) - 0.3).abs() < 1e-6, "{}", played(&world));

        world.set_game_mode(GameMode::Paused).unwrap();
        for _ in 0..5 {
            assert!(world.update_bevy().unwrap());
        }
        assert!((played(&world) - 0.3).abs() < 1e-6, "{}", played(&world));
    }

    /// While the game is edited, each orbit's circle is drawn for the editor, round its parent and at
    /// its height, faintly; picked, brightly, with a line from the center out to it.
    #[test]
    fn its_orbits_are_drawn_while_it_is_edited() {
        let mut world = AbyssWorld::new();
        world.set_game_mode(GameMode::Editing).unwrap();
        let center = world.bevy_world_mut().spawn(Transform::from_xyz(5.0, 0.0, 0.0)).id();
        let orbiting = world
            .bevy_world_mut()
            .spawn((
                Orbit { radius: 2.0, speed: 1.0, angle: 0.0 },
                Transform::from_xyz(0.0, 1.0, 0.0),
                ChildOf(center),
            ))
            .id();

        assert!(world.update_bevy().unwrap());
        assert!(world.update_bevy().unwrap());
        let drawn = world.game_gizmos().unwrap();
        assert_eq!(drawn.len(), usize::from(CIRCLE_LINES));
        for line in &drawn {
            let from = Vec3::from_array(line.from);
            assert!(
                (from.y - 1.0).abs() < 1e-5
                    && (from.distance(Vec3::new(5.0, 1.0, 0.0)) - 2.0).abs() < 1e-4,
                "{from}"
            );
            assert!((line.from_color[3] - 0.4).abs() < 1e-4, "{:?}", line.from_color);
        }

        world.select(&[orbiting.to_bits()]).unwrap();
        assert!(world.update_bevy().unwrap());
        assert!(world.update_bevy().unwrap());
        let drawn = world.game_gizmos().unwrap();
        assert_eq!(drawn.len(), usize::from(CIRCLE_LINES) + 1);
        assert!(drawn.iter().all(|line| line.from_color[3] == 1.0));
        let out =
            drawn.iter().find(|line| line.from == [5.0, 1.0, 0.0]).expect("a line from the center");
        assert!(Vec3::from_array(out.to).distance(Vec3::new(7.0, 1.0, 0.0)) < 1e-5, "{:?}", out.to);
    }
}
