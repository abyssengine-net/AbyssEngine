use bevy_ecs::system::SystemState;
use bevy_math::{Quat, Vec3};

use super::*;
use crate::net::replication::{TRANSFORM_KEY, Values};

/// `prediction` drawing its eased copies in `world` at `now`, as the frame's system does.
fn draw(prediction: &mut Prediction, world: &mut World, now: Duration) {
    let mut state = SystemState::<Query<&mut Transform>>::new(world);
    prediction.draw(&mut state.get_mut(world).unwrap(), now);
}

/// `prediction` putting its eased copies in `world` back, those still `predicted`.
fn undraw(prediction: &mut Prediction, world: &mut World, predicted: bool) {
    let mut state = SystemState::<Query<&mut Transform>>::new(world);
    prediction.undraw(&mut state.get_mut(world).unwrap(), |_| predicted);
}

/// The values a copy has at `x` along, turned `degrees` about the up axis, with `health`.
fn at(x: f32, degrees: f32, health: u8) -> Values {
    let transform = Transform {
        translation: Vec3::new(x, 0.0, 0.0),
        rotation: Quat::from_rotation_y(degrees.to_radians()),
        scale: Vec3::ONE,
    };
    let bytes: Vec<u8> = transform
        .translation
        .to_array()
        .into_iter()
        .chain(transform.rotation.to_array())
        .chain(transform.scale.to_array())
        .flat_map(f32::to_le_bytes)
        .collect();
    vec![(TRANSFORM_KEY, bytes), (0xBEEF, vec![health])]
}

/// A copy is wrong of the server's where its Transform is more than a millimeter away or turned
/// more than a tenth of a degree, or any other value is not the same; less is the same.
#[test]
fn a_copy_is_wrong_past_a_millimeter_or_a_tenth_of_a_degree() {
    let server = at(1.0, 30.0, 9);
    assert!(!differ(&at(1.0, 30.0, 9), &server, &[]));
    assert!(!differ(&at(1.0009, 30.09, 9), &server, &[]));
    assert!(differ(&at(1.0011, 30.0, 9), &server, &[]));
    assert!(differ(&at(1.0, 30.11, 9), &server, &[]));
    assert!(differ(&at(1.0, 30.0, 8), &server, &[]));
    // Something of the server's the copy does not have at all.
    assert!(differ(&at(1.0, 30.0, 9)[..1].to_vec(), &server, &[]));
    // What the server did not say is no matter.
    assert!(!differ(&at(1.0, 30.0, 9), &server[..1].to_vec(), &[]));
    // Nor is a value copied for prediction only, however it differs, or if the copy lacks it.
    assert!(!differ(&at(1.0, 30.0, 8), &server, &[0xBEEF]));
    assert!(!differ(&at(1.0, 30.0, 9)[..1].to_vec(), &server, &[0xBEEF]));
    assert!(differ(&at(1.0011, 30.0, 8), &server, &[0xBEEF]));
}

/// A correction is due where what was kept of the server's step is wrong, and where nothing was
/// kept of it; none where it is right. A replay runs the steps kept after it again, by this copy's
/// own numbers.
#[test]
fn a_wrong_step_puts_right_from_it_and_runs_the_steps_since_again() {
    let mut prediction = Prediction::default();
    for local in 10..20u64 {
        let shared = local + 100;
        prediction.inputs(shared, local, &[local as u8]);
        prediction.keep(shared, local, vec![(7, at(shared as f32, 0.0, 1))]);
    }
    let now = Duration::from_secs(5);

    let right = at(113.0, 0.0, 1);
    prediction.check(113, &[7], |_| Some(&right), &[]);
    assert_eq!(prediction.take_due(now), None);

    let wrong = at(113.5, 0.0, 1);
    prediction.check(113, &[7], |_| Some(&wrong), &[]);
    // A newer step heard right before the next step begins: nothing to put right.
    let right = at(115.0, 0.0, 1);
    prediction.check(115, &[7], |_| Some(&right), &[]);
    assert_eq!(prediction.take_due(now), None);

    prediction.check(113, &[7], |_| Some(&wrong), &[]);
    assert_eq!(prediction.take_due(now), Some(113));
    assert_eq!(prediction.replay(113), (14, 6));
    assert!(prediction.replaying());
    assert_eq!(prediction.inputs_of(14), Some(&[14u8][..]));

    // Kept again as the replay takes each step; numbered as it was.
    prediction.kept_again(14, vec![(7, at(0.0, 0.0, 1))]);
    assert_eq!(prediction.shared_of(14), Some(114));

    // A step never kept: too old, or not taken yet.
    prediction.check(130, &[7], |_| Some(&right), &[]);
    assert_eq!(prediction.take_due(now), Some(130));
    assert_eq!(prediction.replay(130), (0, 0));
    assert_eq!(prediction.corrections(now), 2);
    assert_eq!(prediction.corrections(now + Duration::from_secs(2)), 0);
}

/// A step numbered again, the clock set back, takes the place of what was kept of those numbered
/// after it; and no more than a round trip's steps are kept.
#[test]
fn a_step_numbered_again_takes_the_place_of_those_after_it() {
    let mut prediction = Prediction::default();
    for local in 0..5u64 {
        prediction.keep(local + 50, local, Vec::new());
    }
    prediction.keep(52, 5, Vec::new());
    assert_eq!(prediction.shared_of(2), None);
    assert_eq!(prediction.shared_of(1), Some(51));
    assert_eq!(prediction.shared_of(5), Some(52));

    for local in 6..(6 + KEPT_STEPS as u64) {
        prediction.keep(local + 50, local, Vec::new());
    }
    assert_eq!(prediction.shared_of(5), None);
    assert_eq!(prediction.shared_of(6), Some(56));
}

/// A copy put right is drawn where it was and slides to where it is over a tenth of a second, its
/// Transform put back to the last digit after each frame drawn; one moved further than two meters
/// is drawn there at once.
#[test]
fn a_copy_put_right_slides_there() {
    let mut world = World::new();
    let near = world.spawn(Transform::from_xyz(1.0, 0.0, 0.0)).id();
    let far = world.spawn(Transform::from_xyz(5.0, 0.0, 0.0)).id();
    let mut prediction = Prediction::default();
    prediction.note_shown(&world, [near, far]);
    let is = Transform::from_xyz(1.5, 0.0, 0.0).with_rotation(Quat::from_rotation_y(0.3));
    *world.get_mut::<Transform>(near).unwrap() = is;
    world.get_mut::<Transform>(far).unwrap().translation.x = 0.0;
    prediction.settle(&world);

    let x = |world: &World, entity| world.get::<Transform>(entity).unwrap().translation.x;
    let start = Duration::from_secs(1);
    draw(&mut prediction, &mut world, start);
    assert!((x(&world, near) - 1.0).abs() < 1e-6, "drawn where it was");
    assert_eq!(x(&world, far), 0.0);
    let mut drawn = vec![x(&world, near)];
    undraw(&mut prediction, &mut world, true);
    assert_eq!(*world.get::<Transform>(near).unwrap(), is, "its steps run from where it is");

    // Six frames of 16 ms: still short of the tenth of a second.
    for frame in 1..=6u32 {
        draw(&mut prediction, &mut world, start + Duration::from_millis(u64::from(frame) * 16));
        drawn.push(x(&world, near));
        undraw(&mut prediction, &mut world, true);
        assert_eq!(*world.get::<Transform>(near).unwrap(), is);
    }
    assert!(drawn.windows(2).all(|pair| pair[1] > pair[0]), "it slid back: {drawn:?}");

    // Put right again as it slides: drawn on from where it was drawn last.
    prediction.note_shown(&world, [near]);
    prediction.settle(&world);
    let last = start + Duration::from_millis(96);
    draw(&mut prediction, &mut world, last);
    assert!((x(&world, near) - drawn[6]).abs() < 1e-6, "{} after {}", x(&world, near), drawn[6]);

    // Moved by something else as it was drawn: less its easing.
    world.get_mut::<Transform>(near).unwrap().translation.x += 1.0;
    undraw(&mut prediction, &mut world, true);
    assert!((x(&world, near) - 2.5).abs() < 1e-6, "{}", x(&world, near));
    world.get_mut::<Transform>(near).unwrap().translation.x = 1.5;

    draw(&mut prediction, &mut world, last + Duration::from_millis(200));
    assert_eq!(x(&world, near), 1.5);
    undraw(&mut prediction, &mut world, true);
    assert_eq!(x(&world, near), 1.5);
    assert!(prediction.eased.is_empty(), "let go once there");
}

/// A copy drawn eased that is no longer predicted is let go, its Transform put back first.
#[test]
fn a_copy_no_longer_predicted_is_drawn_where_it_is() {
    let mut world = World::new();
    let copy = world.spawn(Transform::from_xyz(1.0, 0.0, 0.0)).id();
    let mut prediction = Prediction::default();
    prediction.note_shown(&world, [copy]);
    world.get_mut::<Transform>(copy).unwrap().translation.x = 1.5;
    prediction.settle(&world);

    draw(&mut prediction, &mut world, Duration::from_secs(1));
    undraw(&mut prediction, &mut world, false);
    assert_eq!(world.get::<Transform>(copy).unwrap().translation.x, 1.5);
    assert!(prediction.eased.is_empty());
    draw(&mut prediction, &mut world, Duration::from_secs(1));
    assert_eq!(world.get::<Transform>(copy).unwrap().translation.x, 1.5);
}
