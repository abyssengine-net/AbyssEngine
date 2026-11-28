//! A transition's color and turn, moved as CSS moves them.

use bevy_color::{Alpha, Color, Mix, Oklaba, Srgba};
use bevy_ecs::reflect::AppTypeRegistry;
use bevy_flair::core::ReflectValue;
use bevy_flair::style::animations::ReflectAnimatable;
use bevy_math::Rot2;

use super::*;
use crate::world::{AbyssWorld, WorldSetup};

/// How far `turn` is from `angle` degrees, round the circle.
fn off(turn: Rot2, angle: f32) -> f32 {
    let by = (turn.as_degrees() - angle).rem_euclid(360.0);
    by.min(360.0 - by)
}

fn degrees(turn: Rot2) -> f32 {
    turn.as_degrees().rem_euclid(360.0)
}

/// From nothing to a color, each step is that color more seen, never a grey between; between two
/// colors seen whole, Oklab's own mix.
#[test]
fn a_color_from_none_is_never_grey_on_the_way() {
    let mist = Color::Srgba(Srgba::hex("edf4f5").unwrap());
    let halfway = Oklaba::from(mixed(Color::NONE, mist, 0.5));
    let own = Oklaba::from(mist);
    assert!((halfway.alpha - 0.5).abs() < 1e-5);
    assert!((halfway.lightness - own.lightness).abs() < 1e-4, "{halfway:?}");
    assert_eq!(Oklaba::from(mixed(mist, Color::NONE, 1.0)).alpha, 0.0);

    let (red, blue) =
        (Oklaba::from(Color::srgb(1.0, 0.0, 0.0)), Oklaba::from(Color::srgb(0.0, 0.0, 1.0)));
    let plain = red.mix(&blue, 0.3);
    let ours = Oklaba::from(mixed(Color::Oklaba(red), Color::Oklaba(blue), 0.3));
    assert!((ours.lightness - plain.lightness).abs() < 1e-5 && (ours.a - plain.a).abs() < 1e-5);
    assert!((ours.b - plain.b).abs() < 1e-5 && (ours.alpha - 1.0).abs() < 1e-5);
    assert!(mixed(Color::NONE, mist, 1.3).alpha() <= 1.0, "an overshoot is seen at most whole");
}

/// A turn goes the shorter way, past where it ends for an easing that overshoots; half a turn goes
/// the way its angles go, from 45 degrees to 225 degrees clockwise and back the other way.
#[test]
fn half_a_turn_goes_the_way_its_angles_go() {
    let (down, up) = (Rot2::degrees(45.0), Rot2::degrees(225.0));
    assert!((degrees(turned(down, up, 0.25)) - 90.0).abs() < 1e-3);
    assert!((degrees(turned(up, down, 0.25)) - 180.0).abs() < 1e-3);
    assert!((degrees(turned(down, up, 1.1)) - 243.0).abs() < 1e-3, "past its end");
    assert!(off(turned(Rot2::degrees(350.0), Rot2::degrees(10.0), 0.5), 0.0) < 1e-3);
    assert!(off(turned(Rot2::degrees(10.0), Rot2::degrees(350.0), 0.5), 0.0) < 1e-3);
}

/// A world's transitions of a color and of a turn are moved the engine's way.
#[test]
fn a_worlds_transitions_move_as_css_moves_them() {
    let world = AbyssWorld::with(&WorldSetup::assets(None)).unwrap();
    let registry = world.bevy_world().resource::<AppTypeRegistry>().clone();
    let registry = registry.read();
    let animatable =
        |type_id| registry.get_type_data::<ReflectAnimatable>(type_id).unwrap().clone();

    let colors = animatable(std::any::TypeId::of::<Color>());
    let mist = Color::Srgba(Srgba::hex("edf4f5").unwrap());
    let curve = colors.create_property_transition_curve(
        Some(ReflectValue::new(Color::NONE)),
        ReflectValue::new(mist),
    );
    let halfway = curve.sample(0.5).unwrap().downcast_value::<Color>().unwrap();
    assert!((Oklaba::from(halfway).lightness - Oklaba::from(mist).lightness).abs() < 1e-4);

    let turns = animatable(std::any::TypeId::of::<Rot2>());
    let curve = turns.create_property_transition_curve(
        Some(ReflectValue::new(Rot2::degrees(225.0))),
        ReflectValue::new(Rot2::degrees(45.0)),
    );
    let quarter = curve.sample(0.25).unwrap().downcast_value::<Rot2>().unwrap();
    assert!((degrees(quarter) - 180.0).abs() < 1e-3);
}
