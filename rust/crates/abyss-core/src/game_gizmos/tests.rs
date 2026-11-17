use bevy_app::Update;
use bevy_color::Color;
use bevy_gizmos::config::{DefaultGizmoConfigGroup, GizmoConfigStore};
use bevy_gizmos::gizmos::Gizmos;
use bevy_math::Vec3;

use super::*;
use crate::error::AbyssError;
use crate::world::{AbyssWorld, WorldSetup};

/// What the test's system draws on the next frame.
#[derive(Resource, Default)]
struct Drawing(Vec<(Vec3, Vec3, Color)>);

fn draw(drawing: Res<Drawing>, mut gizmos: Gizmos) {
    for &(from, to, color) in &drawing.0 {
        gizmos.line(from, to, color);
    }
}

/// A world with assets, as the editor's has, and a system of the engine's that draws what it is
/// told to.
fn drawing(lines: Vec<(Vec3, Vec3, Color)>) -> AbyssWorld {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    world.app_mut().unwrap().insert_resource(Drawing(lines)).add_systems(Update, draw);
    world
}

fn frame(world: &mut AbyssWorld) {
    assert!(world.update_bevy().unwrap());
}

fn near(a: [f32; 4], b: [f32; 4]) -> bool {
    a.iter().zip(b).all(|(a, b)| (a - b).abs() < 1e-4)
}

/// A line drawn with Bevy's `Gizmos` is kept for the editor once its frame is over, where it was
/// drawn, in the color it was drawn in as the screen shows it, at Bevy's width of two pixels; and
/// it is gone once nothing draws it.
#[test]
fn a_line_drawn_is_kept_for_the_editor() {
    let orange = Color::srgba(1.0, 0.5, 0.25, 0.75);
    let mut world = drawing(vec![(Vec3::new(1.0, 2.0, 3.0), Vec3::new(-1.0, 0.0, 4.0), orange)]);
    assert!(world.game_gizmos().unwrap().is_empty(), "nothing is drawn before a frame");

    frame(&mut world);
    let drawn = world.game_gizmos().unwrap();
    assert_eq!(drawn.len(), 1, "{drawn:?}");
    assert_eq!((drawn[0].from, drawn[0].to), ([1.0, 2.0, 3.0], [-1.0, 0.0, 4.0]));
    assert!(near(drawn[0].from_color, [1.0, 0.5, 0.25, 0.75]), "{:?}", drawn[0].from_color);
    assert!(near(drawn[0].to_color, [1.0, 0.5, 0.25, 0.75]), "{:?}", drawn[0].to_color);
    assert_eq!(drawn[0].width, 2.0);

    world.bevy_world_mut().resource_mut::<Drawing>().0.clear();
    frame(&mut world);
    assert!(world.game_gizmos().unwrap().is_empty());
}

/// A strip is a line from each of its points to the next, and a gradient keeps each end's color;
/// two strips are not joined, where Bevy breaks them.
#[test]
fn strips_are_lines_point_to_point_and_kept_apart() {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    world.app_mut().unwrap().add_systems(Update, |mut gizmos: Gizmos| {
        gizmos.linestrip([Vec3::ZERO, Vec3::X, Vec3::new(1.0, 1.0, 0.0)], Color::WHITE);
        gizmos.linestrip_gradient([
            (Vec3::Z, Color::BLACK),
            (Vec3::new(0.0, 0.0, 2.0), Color::WHITE),
        ]);
    });

    frame(&mut world);
    let drawn = world.game_gizmos().unwrap();
    let ends: Vec<([f32; 3], [f32; 3])> = drawn.iter().map(|line| (line.from, line.to)).collect();
    assert_eq!(
        ends,
        [
            ([0.0, 0.0, 0.0], [1.0, 0.0, 0.0]),
            ([1.0, 0.0, 0.0], [1.0, 1.0, 0.0]),
            ([0.0, 0.0, 1.0], [0.0, 0.0, 2.0]),
        ]
    );
    assert!(
        near(drawn[2].from_color, [0.0, 0.0, 0.0, 1.0]) && near(drawn[2].to_color, [1.0; 4]),
        "{:?}",
        drawn[2]
    );
}

/// A group switched off draws nothing, and a width set on it is the width its lines are drawn at.
#[test]
fn a_group_s_settings_are_kept() {
    let mut world = drawing(vec![(Vec3::ZERO, Vec3::Y, Color::WHITE)]);

    world
        .bevy_world_mut()
        .resource_mut::<GizmoConfigStore>()
        .config_mut::<DefaultGizmoConfigGroup>()
        .0
        .line
        .width = 5.0;
    frame(&mut world);
    assert_eq!(
        world.game_gizmos().unwrap().iter().map(|line| line.width).collect::<Vec<_>>(),
        [5.0]
    );

    world
        .bevy_world_mut()
        .resource_mut::<GizmoConfigStore>()
        .config_mut::<DefaultGizmoConfigGroup>()
        .0
        .enabled = false;
    frame(&mut world);
    assert!(world.game_gizmos().unwrap().is_empty());
}

/// A group switched off after it drew, in the same frame, draws nothing: what is handed on is
/// drawn as its group says then.
#[test]
fn a_group_switched_off_after_it_drew_draws_nothing() {
    let mut world = drawing(vec![(Vec3::ZERO, Vec3::Y, Color::WHITE)]);
    world.app_mut().unwrap().add_systems(
        bevy_app::PostUpdate,
        |mut configs: ResMut<GizmoConfigStore>| {
            configs.config_mut::<DefaultGizmoConfigGroup>().0.enabled = false;
        },
    );

    frame(&mut world);
    assert!(world.game_gizmos().unwrap().is_empty());
}

/// While the game is paused nothing of it runs, so what it drew last is kept; played or edited
/// again, what it draws now is shown.
#[test]
fn what_a_paused_game_drew_is_kept() {
    let mut world = drawing(vec![(Vec3::ZERO, Vec3::X, Color::WHITE)]);
    frame(&mut world);

    world.set_game_mode(GameMode::Paused).unwrap();
    world.bevy_world_mut().resource_mut::<Drawing>().0 = vec![(Vec3::ZERO, Vec3::Z, Color::WHITE)];
    frame(&mut world);
    assert_eq!(world.game_gizmos().unwrap()[0].to, [1.0, 0.0, 0.0]);

    for mode in [GameMode::Editing, GameMode::Playing] {
        world.set_game_mode(GameMode::Paused).unwrap();
        world.bevy_world_mut().resource_mut::<Drawing>().0 =
            vec![(Vec3::ZERO, Vec3::Y * (mode as u32 as f32 + 1.0), Color::WHITE)];
        world.set_game_mode(mode).unwrap();
        frame(&mut world);
        assert_eq!(
            world.game_gizmos().unwrap()[0].to,
            [0.0, mode as u32 as f32 + 1.0, 0.0],
            "{mode:?}"
        );
    }
}

/// A world without assets has `Gizmos` too, so a game's system that draws runs there, and what it
/// drew is kept.
#[test]
fn a_world_without_assets_draws_too() {
    let mut world = AbyssWorld::new();
    world
        .app_mut()
        .unwrap()
        .insert_resource(Drawing(vec![(Vec3::ZERO, Vec3::ONE, Color::srgb(1.0, 0.0, 0.0))]))
        .add_systems(Update, draw);

    frame(&mut world);
    let drawn = world.game_gizmos().unwrap();
    assert_eq!(drawn.len(), 1);
    assert!(near(drawn[0].from_color, [1.0, 0.0, 0.0, 1.0]));
}

/// What the editor picks is what `EditorSelection` says, in the order it was picked, each once and
/// only what is there; bits that are no entity are refused, and what was said stays.
#[test]
fn the_selection_is_what_the_editor_picked() {
    let mut world = AbyssWorld::new();
    let [a, b] = [(); 2].map(|()| world.bevy_world_mut().spawn_empty().id());
    let gone = world.bevy_world_mut().spawn_empty().id();
    world.bevy_world_mut().despawn(gone);

    assert!(world.bevy_world().resource::<EditorSelection>().is_empty());

    assert_eq!(
        world.select(&[b.to_bits(), gone.to_bits(), a.to_bits(), b.to_bits()]).unwrap(),
        [b.to_bits(), a.to_bits()]
    );
    let selection = world.bevy_world().resource::<EditorSelection>();
    assert_eq!(selection.selected().collect::<Vec<_>>(), [b, a]);
    assert!(selection.is_selected(a) && !selection.is_selected(gone));

    assert!(matches!(world.select(&[a.to_bits(), 0]), Err(AbyssError::MalformedEntityId(0))));
    assert_eq!(
        world.bevy_world().resource::<EditorSelection>().selected().collect::<Vec<_>>(),
        [b, a]
    );

    assert!(world.select(&[]).unwrap().is_empty());
    assert!(world.bevy_world().resource::<EditorSelection>().is_empty());
}

/// A game's system reads it as any resource, on the frame after it is said.
#[test]
fn a_system_reads_the_selection() {
    #[derive(Resource, Default)]
    struct Seen(Vec<Entity>);

    let mut world = AbyssWorld::new();
    world.app_mut().unwrap().init_resource::<Seen>().add_systems(
        Update,
        |selection: Res<EditorSelection>, mut seen: ResMut<Seen>| {
            seen.0 = selection.selected().collect()
        },
    );

    let picked = world.bevy_world_mut().spawn_empty().id();
    world.select(&[picked.to_bits()]).unwrap();
    frame(&mut world);
    assert_eq!(world.bevy_world().resource::<Seen>().0, [picked]);
}

/// The row is as big as the boundary says, and its fields where it says.
#[test]
fn the_row_s_layout() {
    use core::mem::{offset_of, size_of};

    assert_eq!(size_of::<GizmoSegment>(), 60);
    assert_eq!(
        [
            offset_of!(GizmoSegment, from),
            offset_of!(GizmoSegment, to),
            offset_of!(GizmoSegment, from_color),
            offset_of!(GizmoSegment, to_color),
            offset_of!(GizmoSegment, width),
        ],
        [0, 12, 24, 40, 56]
    );
}
