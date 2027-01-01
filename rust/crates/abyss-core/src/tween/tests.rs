//! Tweens moving an entity's values: by their ease and their loops, a rotation whole, a color and a
//! UI length a part at a time, a game's own numbers and turns; one taking another's place, waiting
//! for its delay, stopped and completed, and ending as gone with its entity.

use core::time::Duration;

use bevy_color::Color;
use bevy_ecs::change_detection::DetectChanges;
use bevy_ecs::entity::Entity;
use bevy_math::{Quat, Vec3};
use bevy_time::TimeUpdateStrategy;
use bevy_transform::components::Transform;
use bevy_ui::{BackgroundColor, Node, Val};

use super::{Ease, TweenState, TweenTiming, eased, end_of, finished, start, state, stop, stop_all};
use crate::model::animation::LengthUnit;
use crate::world::{AbyssWorld, WorldSetup};

/// A frame of the game's clock: a tenth of a second.
const FRAME: Duration = Duration::from_millis(100);

/// A position's three numbers, as a typed key names them.
const POSITION: [&str; 3] =
    ["Transform.translation.x", "Transform.translation.y", "Transform.translation.z"];

fn world() -> AbyssWorld {
    let mut world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    world.bevy_world_mut().insert_resource(TimeUpdateStrategy::ManualDuration(FRAME));
    // The clock's first frame is its start, no time gone.
    frame(&mut world);
    world
}

fn frame(world: &mut AbyssWorld) {
    world.update_bevy().unwrap();
    world.tick();
}

fn frames(world: &mut AbyssWorld, count: usize) {
    for _ in 0..count {
        frame(world);
    }
}

fn timing(seconds: f32, ease: Ease) -> TweenTiming {
    TweenTiming { seconds, delay: 0.0, ease, loops: 1, ping_pong: false, unscaled: false }
}

fn at(world: &AbyssWorld, entity: Entity) -> Vec3 {
    world.bevy_world().get::<Transform>(entity).unwrap().translation
}

fn moved(world: &mut AbyssWorld, entity: Entity, to: Vec3, timing: TweenTiming) -> u64 {
    start(world.bevy_world_mut(), entity, &POSITION, &to.to_array(), None, LengthUnit::Px, timing)
        .unwrap()
}

fn close(a: f32, b: f32) -> bool {
    (a - b).abs() < 1e-4
}

/// Where a tween is, by its ease, back the other way every other time where it ping-pongs; one that
/// goes once is done after its seconds, one that goes on and on never.
#[test]
fn the_ease_and_the_loops_say_where_it_is() {
    let linear = timing(1.0, Ease::Linear);
    assert!(close(eased(&linear, 0.25), 0.25));
    assert!(close(eased(&timing(1.0, Ease::OutQuad), 0.5), 0.75), "out of a quad: fast, then slow");
    assert!(close(eased(&timing(1.0, Ease::InQuad), 0.5), 0.25));
    assert!(eased(&timing(1.0, Ease::OutBack), 0.7) > 1.0, "a back ease overshoots");

    let ping_pong = TweenTiming { loops: 2, ping_pong: true, ..linear };
    assert!(close(eased(&ping_pong, 1.25), 0.75), "on its way back");
    assert!(close(end_of(&ping_pong), 0.0), "back where it started after going twice");
    assert!(close(end_of(&TweenTiming { loops: 3, ..ping_pong }), 1.0));
    assert!(!finished(&ping_pong, 1.9));
    assert!(finished(&ping_pong, 2.0));
    assert!(!finished(&TweenTiming { loops: 0, ..linear }, 1000.0), "on and on");
    assert!(finished(&timing(0.0, Ease::Linear), 0.0), "no seconds: there at once");
}

/// An entity's first tween gives it its tweens, which moves it to another table: the world's
/// version changes, so chunks read before are refused. Another tween of it, and the same one asked
/// again, join the first in place and change nothing there.
#[test]
fn an_entity_s_first_tween_changes_the_world_s_version() {
    let mut world = world();
    let ship = world.bevy_world_mut().spawn(Transform::default()).id().to_bits();
    let changes = |world: &mut AbyssWorld, fields: &[&str], to: &[f32]| {
        let before = world.version();
        world
            .start_tween(ship, fields, to, None, LengthUnit::Px, timing(1.0, Ease::Linear))
            .unwrap();
        world.version() != before
    };
    assert!(changes(&mut world, &POSITION, &[1.0, 2.0, 3.0]), "its first tween moves it");
    let scale = ["Transform.scale.x", "Transform.scale.y", "Transform.scale.z"];
    assert!(!changes(&mut world, &scale, &[2.0, 2.0, 2.0]), "another tween of it");
    assert!(!changes(&mut world, &POSITION, &[4.0, 5.0, 6.0]), "the same one asked again");
}

/// A position goes from where it is to where it is sent, nearer each frame, by its ease, and stays
/// there once done, which the tween's state says.
#[test]
fn a_tween_moves_a_position_there_and_is_done() {
    let mut world = world();
    let entity = world.bevy_world_mut().spawn(Transform::from_xyz(1.0, 2.0, 3.0)).id();
    let id = moved(&mut world, entity, Vec3::new(11.0, 2.0, -7.0), timing(1.0, Ease::Linear));
    assert_eq!(state(world.bevy_world(), id), TweenState::Running);

    frames(&mut world, 5);
    let half = at(&world, entity);
    assert!(close(half.x, 6.0) && close(half.z, -2.0), "half way after half the time: {half}");
    assert!(close(half.y, 2.0));

    frames(&mut world, 5);
    assert_eq!(at(&world, entity), Vec3::new(11.0, 2.0, -7.0));
    assert_eq!(state(world.bevy_world(), id), TweenState::Done);
    frames(&mut world, 3);
    assert_eq!(at(&world, entity), Vec3::new(11.0, 2.0, -7.0), "it stays");
}

/// A rotation turns whole, along the shorter way round: half way there after half the time.
#[test]
fn a_rotation_turns_whole() {
    let mut world = world();
    let entity = world.bevy_world_mut().spawn(Transform::default()).id();
    let to = Quat::from_rotation_y(90f32.to_radians());
    start(
        world.bevy_world_mut(),
        entity,
        &["Transform.rotation"],
        &to.to_array(),
        None,
        LengthUnit::Px,
        timing(1.0, Ease::Linear),
    )
    .unwrap();

    frames(&mut world, 5);
    let half = world.bevy_world().get::<Transform>(entity).unwrap().rotation;
    assert!(half.angle_between(Quat::from_rotation_y(45f32.to_radians())) < 1e-3, "{half}");
    frames(&mut world, 5);
    let ended = world.bevy_world().get::<Transform>(entity).unwrap().rotation;
    assert!(ended.angle_between(to) < 1e-4);
}

/// A color moves a part at a time and a UI length in the unit it is sent in, each from where it is.
#[test]
fn a_color_and_a_length_move() {
    let mut world = world();
    let entity = world
        .bevy_world_mut()
        .spawn((
            Node { width: Val::Px(10.0), ..Node::default() },
            BackgroundColor(Color::srgba(1.0, 0.0, 0.0, 1.0)),
        ))
        .id();
    let parts =
        ["BackgroundColor.r", "BackgroundColor.g", "BackgroundColor.b", "BackgroundColor.a"];
    start(
        world.bevy_world_mut(),
        entity,
        &parts,
        &[0.0, 0.0, 1.0, 0.5],
        None,
        LengthUnit::Px,
        timing(1.0, Ease::Linear),
    )
    .unwrap();
    start(
        world.bevy_world_mut(),
        entity,
        &["Node.width"],
        &[110.0],
        None,
        LengthUnit::Px,
        timing(1.0, Ease::Linear),
    )
    .unwrap();

    frames(&mut world, 5);
    let color = world.bevy_world().get::<BackgroundColor>(entity).unwrap().0.to_srgba();
    assert!(
        close(color.red, 0.5) && close(color.blue, 0.5) && close(color.alpha, 0.75),
        "{color:?}"
    );
    assert_eq!(world.bevy_world().get::<Node>(entity).unwrap().width, Val::Px(60.0));

    frames(&mut world, 5);
    let color = world.bevy_world().get::<BackgroundColor>(entity).unwrap().0.to_srgba();
    assert!(close(color.red, 0.0) && close(color.blue, 1.0) && close(color.alpha, 0.5));
    assert_eq!(world.bevy_world().get::<Node>(entity).unwrap().width, Val::Px(110.0));
}

/// A game's own number moves as its field holds it, and a game's turn whole.
#[test]
fn a_games_number_and_turn_move() {
    let mut world = world();
    let spec = crate::component::ComponentSpec::new("Acme.Game.Gait", 20, 4);
    let field = |name: &str, offset: u32| crate::layout::DeclaredField {
        name: name.into(),
        offset,
        kind: crate::layout::FieldKind::F32,
        count: 1,
    };
    let gait = world
        .register_component_described(
            &spec,
            &[
                field("Speed", 0),
                field("Aim.X", 4),
                field("Aim.Y", 8),
                field("Aim.Z", 12),
                field("Aim.W", 16),
            ],
        )
        .unwrap();
    world.set_component_turns(gait, &["Aim".to_owned()]).unwrap();
    let entity = world.bevy_world_mut().spawn_empty().id();
    world.add_component(entity.to_bits(), gait).unwrap();
    let mut bytes = [0u8; 20];
    bytes[16..20].copy_from_slice(&1f32.to_le_bytes());
    world.write_component(entity.to_bits(), gait, 0, &bytes).unwrap();

    let to = Quat::from_rotation_z(90f32.to_radians());
    let mut sent = vec![8.0];
    sent.extend(to.to_array());
    start(
        world.bevy_world_mut(),
        entity,
        &["Acme.Game.Gait.Speed", "Acme.Game.Gait.Aim"],
        &sent,
        None,
        LengthUnit::Px,
        timing(1.0, Ease::Linear),
    )
    .unwrap();
    frames(&mut world, 10);

    world.read_component(entity.to_bits(), gait, &mut bytes).unwrap();
    let number = |at: usize| f32::from_le_bytes(bytes[at..at + 4].try_into().unwrap());
    assert!(close(number(0), 8.0));
    let aim = Quat::from_xyzw(number(4), number(8), number(12), number(16));
    assert!(aim.angle_between(to) < 1e-4, "{aim}");
}

/// A new tween of the same value takes the place of the one running, from where that one left it;
/// the same tween asked for again goes on as it was.
/// What tweens an entity is the engine's to keep: computed, so the Inspector leaves it out of its
/// normal view and a scene leaves it out of its file.
#[test]
fn the_tweens_on_an_entity_are_computed() {
    let mut world = world();
    let entity = world.bevy_world_mut().spawn(Transform::default()).id();
    moved(&mut world, entity, Vec3::X, timing(1.0, Ease::Linear));

    let tweens = world.bevy_world().component_id::<super::Tweens>().expect("on the entity");
    assert!(crate::computed::is_computed(world.bevy_world(), tweens));
}

#[test]
fn a_new_tween_of_the_same_value_takes_its_place() {
    let mut world = world();
    let entity = world.bevy_world_mut().spawn(Transform::default()).id();
    let first = moved(&mut world, entity, Vec3::X * 10.0, timing(1.0, Ease::Linear));
    let added = |world: &AbyssWorld| {
        world.bevy_world().entity(entity).get_ref::<super::Tweens>().unwrap().added()
    };
    let since = added(&world);
    frames(&mut world, 3);
    assert_eq!(
        moved(&mut world, entity, Vec3::X * 10.0, timing(1.0, Ease::Linear)),
        first,
        "asked again: the same"
    );
    frames(&mut world, 2);
    assert!(close(at(&world, entity).x, 5.0), "it went on as it was");
    assert_eq!(added(&world), since, "kept on the entity, not taken off and put back each time");

    let second = moved(&mut world, entity, Vec3::ZERO, timing(1.0, Ease::Linear));
    assert_ne!(second, first);
    assert_eq!(state(world.bevy_world(), first), TweenState::Replaced);
    frames(&mut world, 5);
    assert!(close(at(&world, entity).x, 2.5), "from where the first left it, half way back");
}

/// A tween waits for its delay, and starts from where the value is once it is over.
#[test]
fn a_delay_starts_it_from_where_the_value_is_then() {
    let mut world = world();
    let entity = world.bevy_world_mut().spawn(Transform::default()).id();
    moved(
        &mut world,
        entity,
        Vec3::X * 10.0,
        TweenTiming { delay: 0.5, ..timing(1.0, Ease::Linear) },
    );
    frames(&mut world, 3);
    assert_eq!(at(&world, entity), Vec3::ZERO, "still waiting");
    world.bevy_world_mut().get_mut::<Transform>(entity).unwrap().translation.x = 4.0;
    frames(&mut world, 7);
    assert!(close(at(&world, entity).x, 7.0), "half way from 4: {}", at(&world, entity));
}

/// Stopped, a value stays where the tween left it; completed, it goes where the tween went; every
/// tween of an entity stopped at once.
#[test]
fn a_stopped_tween_leaves_it_and_a_completed_one_puts_it_there() {
    let mut world = world();
    let entity = world.bevy_world_mut().spawn(Transform::default()).id();
    let id = moved(&mut world, entity, Vec3::X * 10.0, timing(1.0, Ease::Linear));
    frames(&mut world, 3);
    assert!(stop(world.bevy_world_mut(), id, false));
    assert_eq!(state(world.bevy_world(), id), TweenState::Stopped);
    frames(&mut world, 3);
    assert!(close(at(&world, entity).x, 3.0));
    assert!(!stop(world.bevy_world_mut(), id, false), "not running any more");

    let id = moved(&mut world, entity, Vec3::Y * 4.0, timing(1.0, Ease::Linear));
    assert!(stop(world.bevy_world_mut(), id, true));
    assert_eq!(state(world.bevy_world(), id), TweenState::Done);
    assert_eq!(at(&world, entity), Vec3::Y * 4.0, "where it went, at once, from where it was");

    let a = moved(&mut world, entity, Vec3::Z, timing(1.0, Ease::Linear));
    let b = start(
        world.bevy_world_mut(),
        entity,
        &["Transform.scale.x"],
        &[2.0],
        None,
        LengthUnit::Px,
        timing(1.0, Ease::Linear),
    )
    .unwrap();
    assert_eq!(stop_all(world.bevy_world_mut(), entity), 2);
    assert_eq!(
        (state(world.bevy_world(), a), state(world.bevy_world(), b)),
        (TweenState::Stopped, TweenState::Stopped)
    );
}

/// A tween of an entity that goes ends as gone.
#[test]
fn a_tween_of_an_entity_that_goes_ends_gone() {
    let mut world = world();
    let entity = world.bevy_world_mut().spawn(Transform::default()).id();
    let id = moved(&mut world, entity, Vec3::X, timing(1.0, Ease::Linear));
    world.bevy_world_mut().despawn(entity);
    frame(&mut world);
    assert_eq!(state(world.bevy_world(), id), TweenState::Gone);
    assert_eq!(state(world.bevy_world(), id + 100), TweenState::Unknown);
}

/// What a tween cannot do is refused, saying why: a field that is none, one the entity does not
/// carry, too few or too many numbers, seconds that are not.
#[test]
fn what_a_tween_cannot_do_is_refused() {
    let mut world = world();
    let entity = world.bevy_world_mut().spawn(Transform::default()).id();
    let refused = |world: &mut AbyssWorld, fields: &[&str], to: &[f32], timing: TweenTiming| {
        start(world.bevy_world_mut(), entity, fields, to, None, LengthUnit::Px, timing)
            .unwrap_err()
            .to_string()
    };
    let linear = timing(1.0, Ease::Linear);
    assert!(refused(&mut world, &["Transform.wobble"], &[1.0], linear).contains("no field wobble"));
    assert!(
        refused(&mut world, &["BackgroundColor.r"], &[1.0], linear).contains("carries nothing")
    );
    assert!(refused(&mut world, &POSITION, &[1.0, 2.0], linear).contains("too few"));
    assert!(refused(&mut world, &POSITION, &[1.0, 2.0, 3.0, 4.0], linear).contains("too many"));
    assert!(
        refused(&mut world, &POSITION, &[1.0, 2.0, 3.0], timing(f32::NAN, Ease::Linear))
            .contains("seconds")
    );
    assert!(refused(&mut world, &POSITION, &[1.0, f32::INFINITY, 3.0], linear).contains("not"));

    // A world made without assets has no clips, and no tweens either.
    let mut bare = AbyssWorld::new();
    let lone = bare.bevy_world_mut().spawn(Transform::default()).id();
    let refusal = start(
        bare.bevy_world_mut(),
        lone,
        &POSITION,
        &[1.0, 2.0, 3.0],
        None,
        LengthUnit::Px,
        linear,
    );
    assert!(matches!(refusal, Err(crate::error::AbyssError::AssetsNotEnabled)), "{refusal:?}");
    assert_eq!(state(bare.bevy_world(), 1), TweenState::Unknown);
    assert_eq!(stop_all(bare.bevy_world_mut(), lone), 0);
}

/// A system's command starts a tween as a call does, from where the value is or from where it says;
/// one of an entity that has gone is skipped, and a payload cut short of its names refused.
#[test]
fn a_command_starts_a_tween() {
    use crate::command::{CommandHeader, apply};

    let mut world = world();
    let entity = world.bevy_world_mut().spawn(Transform::default()).id();
    let gone = world.bevy_world_mut().spawn(Transform::default()).id();
    world.bevy_world_mut().despawn(gone);
    let command = |entity: Entity, to: &[f32], from: Option<&[f32]>, fields: &str| {
        let mut data = entity.to_bits().to_ne_bytes().to_vec();
        let flags = if from.is_some() { 4u32 } else { 0 };
        for word in [
            1f32.to_bits(),
            0f32.to_bits(),
            Ease::Linear as u32,
            1,
            flags,
            0,
            to.len() as u32,
            fields.len() as u32,
        ] {
            data.extend(word.to_ne_bytes());
        }
        for number in to.iter().chain(from.unwrap_or(&[])) {
            data.extend(number.to_ne_bytes());
        }
        data.extend(fields.as_bytes());
        data
    };
    let fields = POSITION.join("\n");
    let mut data = command(entity, &[10.0, 0.0, 0.0], Some(&[2.0, 0.0, 0.0]), &fields);
    let whole = data.len();
    data.resize(data.len().next_multiple_of(16), 0);
    let second = data.len() as u32;
    data.extend(command(gone, &[1.0, 1.0, 1.0], None, &fields));
    let headers = [
        CommandHeader { kind: 14, archetype: 0, count: 1, data_offset: 0 },
        CommandHeader { kind: 14, archetype: 0, count: 1, data_offset: second },
    ];
    // SAFETY: the buffer holds what each header says.
    let outcome = unsafe { apply(&mut world, &headers, data.as_ptr(), data.len()) }.unwrap();
    assert_eq!(outcome.added, 1, "the gone entity's skipped");

    frames(&mut world, 5);
    assert!(close(at(&world, entity).x, 6.0), "half way from 2: {}", at(&world, entity));

    let cut = &data[..whole - 1];
    let one = [CommandHeader { kind: 14, archetype: 0, count: 1, data_offset: 0 }];
    // SAFETY: the buffer is shorter than its head says; refused before anything is read past it.
    assert!(unsafe { apply(&mut world, &one, cut.as_ptr(), cut.len()) }.is_err());
}

/// A value of a material's is tweened to where it goes and stays there, the material itself
/// changed; asked again, the same tween goes on, and another of the same value takes its place.
#[test]
fn a_materials_value_is_tweened_and_stays() {
    let mut world = world();
    let material = world.create_material(&crate::asset::MaterialSpec::default()).unwrap();
    let metallic =
        |world: &AbyssWorld| f32::from_bits(world.get_value(material, "metallic").unwrap()[0]);
    world.set_value(material, "metallic", &[0.0f32.to_bits()]).unwrap();

    let linear = timing(0.4, Ease::Linear);
    let first = world.start_material_tween(material, "metallic", &[1.0], None, linear).unwrap();
    frames(&mut world, 2);
    assert!(close(metallic(&world), 0.5), "half way: {}", metallic(&world));
    assert_eq!(
        world.start_material_tween(material, "metallic", &[1.0], None, linear).unwrap(),
        first
    );

    let back = world.start_material_tween(material, "metallic", &[0.0], None, linear).unwrap();
    assert_eq!(state(world.bevy_world(), first), TweenState::Replaced);
    frames(&mut world, 5);
    assert!(close(metallic(&world), 0.0));
    assert_eq!(state(world.bevy_world(), back), TweenState::Done);

    let color = world
        .start_material_tween(
            material,
            "color",
            &[1.0, 0.0, 0.0, 0.5],
            Some(&[0.0, 0.0, 1.0, 1.0]),
            linear,
        )
        .unwrap();
    frames(&mut world, 5);
    let words = world.get_value(material, "color").unwrap();
    let held: Vec<f32> = words.into_iter().map(f32::from_bits).collect();
    assert!(close(held[0], 1.0) && close(held[2], 0.0) && close(held[3], 0.5), "{held:?}");
    assert_eq!(state(world.bevy_world(), color), TweenState::Done);
}

/// A material's tween is stopped where it is or completed, as an entity's is, and every tween of
/// a material is stopped at once.
#[test]
fn a_materials_tween_is_stopped_or_completed() {
    let mut world = world();
    let material = world.create_material(&crate::asset::MaterialSpec::default()).unwrap();
    world.set_value(material, "roughness", &[0.0f32.to_bits()]).unwrap();
    let roughness =
        |world: &AbyssWorld| f32::from_bits(world.get_value(material, "roughness").unwrap()[0]);

    let slow = timing(10.0, Ease::Linear);
    let rough = world.start_material_tween(material, "roughness", &[1.0], None, slow).unwrap();
    frames(&mut world, 1);
    assert!(world.stop_tween(rough, true).unwrap());
    assert!(close(roughness(&world), 1.0), "completed: where it goes");
    assert_eq!(state(world.bevy_world(), rough), TweenState::Done);

    world.start_material_tween(material, "roughness", &[0.0], None, slow).unwrap();
    world.start_material_tween(material, "metallic", &[1.0], None, slow).unwrap();
    frames(&mut world, 1);
    assert_eq!(world.stop_material_tweens(material).unwrap(), 2);
    let stopped_at = roughness(&world);
    frames(&mut world, 3);
    assert!(close(roughness(&world), stopped_at), "stopped where it was");
}

/// A tween of a material let go of ends as gone once the material is, and a name the material has
/// no value of, or numbers that do not fit it, are refused.
#[test]
fn a_materials_tween_ends_with_its_material() {
    let mut world = world();
    let material = world.create_material(&crate::asset::MaterialSpec::default()).unwrap();
    let id = world
        .start_material_tween(material, "metallic", &[1.0], None, timing(10.0, Ease::Linear))
        .unwrap();
    frames(&mut world, 1);
    world.release_asset(material).unwrap();
    frames(&mut world, 4);
    assert_eq!(state(world.bevy_world(), id), TweenState::Gone);

    let other = world.create_material(&crate::asset::MaterialSpec::default()).unwrap();
    assert!(matches!(
        world.start_material_tween(other, "speed", &[1.0], None, timing(1.0, Ease::Linear)),
        Err(crate::error::AbyssError::InvalidMaterial(_))
    ));
    assert!(matches!(
        world.start_material_tween(other, "color", &[1.0], None, timing(1.0, Ease::Linear)),
        Err(crate::error::AbyssError::InvalidAnimation(_))
    ));
}
