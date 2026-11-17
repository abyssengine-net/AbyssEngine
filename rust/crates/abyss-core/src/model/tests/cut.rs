//! A take cut into clips: each channel's keys between the cut's times kept, a key made at either
//! end on the curve as it was, and a model's settings renaming, cutting and looping its clips by
//! their own names.

use std::path::{Path, PathBuf};

use bevy_math::Quat;

use super::super::animation::{
    AnimationImport, Channel, ClipCut, Interpolation, Property, animation_of, read_bytes,
};
use super::super::cut::{at, cut};
use super::super::import;
use super::super::scene::description_of;
use crate::import::ImportSettings;

fn channel(
    property: Property,
    interpolation: Interpolation,
    times: &[f32],
    values: &[f32],
) -> Channel {
    Channel {
        target: vec!["Bone".to_owned()],
        property,
        interpolation,
        times: times.to_vec(),
        values: values.to_vec(),
    }
}

fn near(got: &[f32], want: &[f32], what: &str) {
    assert_eq!(got.len(), want.len(), "{what}: {got:?} is not {want:?}");
    assert!(
        got.iter().zip(want).all(|(a, b)| (a - b).abs() < 1e-4),
        "{what}: {got:?} is not {want:?}"
    );
}

/// A straight line cut between its keys: the keys inside kept, moved to start at zero, and a key
/// made at either end on the line. A cut on a key keeps that key as it is. A step holds its key
/// before; a channel with no key inside is given its values at both ends.
#[test]
fn a_line_is_cut_where_it_is() {
    let line = channel(
        Property::Translation,
        Interpolation::Linear,
        &[0.0, 1.0, 2.0],
        &[0.0, 0.0, 0.0, 1.0, 2.0, 3.0, 2.0, 4.0, 6.0],
    );
    let [piece] = <[Channel; 1]>::try_from(cut(std::slice::from_ref(&line), 0.5, 1.5)).unwrap();
    near(&piece.times, &[0.0, 0.5, 1.0], "times");
    near(&piece.values, &[0.5, 1.0, 1.5, 1.0, 2.0, 3.0, 1.5, 3.0, 4.5], "values");

    let [on] = <[Channel; 1]>::try_from(cut(std::slice::from_ref(&line), 1.0, 2.0)).unwrap();
    near(&on.times, &[0.0, 1.0], "times on keys");
    near(&on.values, &[1.0, 2.0, 3.0, 2.0, 4.0, 6.0], "values on keys");

    let step =
        channel(Property::Scale, Interpolation::Step, &[0.0, 1.0], &[1.0, 1.0, 1.0, 2.0, 2.0, 2.0]);
    let [held] = <[Channel; 1]>::try_from(cut(&[step], 0.25, 0.75)).unwrap();
    near(&held.times, &[0.0, 0.5], "a step's times");
    near(&held.values, &[1.0, 1.0, 1.0, 1.0, 1.0, 1.0], "a step's values");
}

/// A rotation cut between two keys turns along the arc between them, as Bevy turns it.
#[test]
fn a_rotation_is_cut_on_its_arc() {
    let quarter = Quat::from_rotation_y(std::f32::consts::FRAC_PI_2);
    let turn = channel(
        Property::Rotation,
        Interpolation::Linear,
        &[0.0, 1.0],
        &[0.0, 0.0, 0.0, 1.0, quarter.x, quarter.y, quarter.z, quarter.w],
    );
    let [piece] = <[Channel; 1]>::try_from(cut(&[turn], 0.5, 1.0)).unwrap();
    let eighth = Quat::from_rotation_y(std::f32::consts::FRAC_PI_4);
    near(&piece.values[..4], &eighth.to_array(), "half way round");
}

/// A cubic spline cut anywhere is the same curve: every moment of the piece where the whole had it,
/// the keys made at its ends given the spline's value and slope.
#[test]
fn a_cubic_spline_cut_is_the_same_curve() {
    // Three keys of a value going up and back down, each in-tangent, value, out-tangent.
    let spline = channel(
        Property::Weights,
        Interpolation::CubicSpline,
        &[0.0, 0.8, 2.0],
        &[0.0, 0.0, 1.5, 0.4, 1.0, 0.4, -2.0, 0.0, 0.0],
    );
    for (from, to) in [(0.3, 1.7), (0.0, 0.5), (0.8, 2.0), (1.1, 1.3)] {
        let [piece] =
            <[Channel; 1]>::try_from(cut(std::slice::from_ref(&spline), from, to)).unwrap();
        assert_eq!(piece.interpolation, Interpolation::CubicSpline);
        for step in 0..=20 {
            let time = from + (to - from) * step as f32 / 20.0;
            let (want, _) = at(&spline, 1, time);
            let (got, _) = at(&piece, 1, time - from);
            near(&got, &want, &format!("{from}..{to} at {time}"));
        }
    }
}

/// The settings list each clip by its name, the take it is cut from, and where it starts and ends,
/// either end left out for the take's own; a clip with no name or no take, or a time that is none,
/// is refused.
#[test]
fn the_settings_list_the_clips() {
    let read = AnimationImport::parse(Some(
        r#"{"clips": [{"name": "Walk", "take": "Take 001", "from": 0.0333, "to": 2.2}, {"name": "Idle", "take": "Take 001"}]}"#,
    ))
    .unwrap();
    assert_eq!(
        read.cuts,
        [
            ClipCut {
                name: "Walk".into(),
                take: "Take 001".into(),
                from: Some(0.0333),
                to: Some(2.2)
            },
            ClipCut { name: "Idle".into(), take: "Take 001".into(), from: None, to: None },
        ]
    );
    for wrong in [
        r#"{"clips": [{"take": "Take 001"}]}"#,
        r#"{"clips": [{"name": "Walk"}]}"#,
        r#"{"clips": [{"name": "Walk", "take": "T", "from": -1}]}"#,
        r#"{"clips": [{"name": "Walk", "take": "T", "to": "end"}]}"#,
        r#"{"clips": {"Walk": "T"}}"#,
    ] {
        assert!(AnimationImport::parse(Some(wrong)).is_err(), "{wrong}");
    }
}

fn door() -> PathBuf {
    Path::new(env!("CARGO_MANIFEST_DIR"))
        .join("../../../dotnet/samples/Abyss.Orbit/assets/models/door.gltf")
}

/// The door's Open cut into two clips and its Close renamed, whole: each clip by its own name, as
/// long as its cut, looping by that name; Open's second half starting where the take was at its
/// cut. The description lists the takes and each clip's take and times.
#[test]
fn a_model_s_takes_are_renamed_and_cut() {
    let root = super::folder("cut-door");
    let artifact = root.join("door.abymesh");
    let settings = AnimationImport {
        looped: vec!["Shut".into()],
        cuts: vec![
            ClipCut { name: "Swing".into(), take: "Open".into(), from: None, to: Some(0.4) },
            ClipCut { name: "Settle".into(), take: "Open".into(), from: Some(0.4), to: None },
            ClipCut { name: "Shut".into(), take: "Close".into(), from: None, to: None },
        ],
        ..AnimationImport::default()
    };
    import(&door(), &ImportSettings::default(), &AnimationImport::default(), &artifact).unwrap();
    let whole = read_bytes("door", &std::fs::read(animation_of(&artifact)).unwrap()).unwrap();
    import(&door(), &ImportSettings::default(), &settings, &artifact).unwrap();
    let file = read_bytes("door", &std::fs::read(animation_of(&artifact)).unwrap()).unwrap();

    let names: Vec<&str> = file.clips.iter().map(|clip| clip.name.as_str()).collect();
    assert_eq!(names, ["Swing", "Settle", "Shut"]);
    let open = &whole.clips[0];
    assert!((file.clips[0].duration - 0.4).abs() < 1e-5);
    assert!((file.clips[1].duration - (open.duration - 0.4)).abs() < 1e-5);
    assert_eq!(file.clips[2].channels, whole.clips[1].channels, "renamed whole, not cut");
    assert_eq!(file.clips.iter().map(|clip| clip.looped).collect::<Vec<_>>(), [false, false, true]);

    let hinge = |clip: &super::super::animation::Clip| {
        clip.channels.iter().find(|channel| channel.property == Property::Rotation).unwrap().clone()
    };
    let (want, _) = at(&hinge(open), 4, 0.4);
    let (got, _) = at(&hinge(&file.clips[1]), 4, 0.0);
    near(&got, &want, "Settle starts where Open was at 0.4");

    let description: serde_json::Value =
        serde_json::from_str(&std::fs::read_to_string(description_of(&artifact)).unwrap()).unwrap();
    assert_eq!(description["takes"][0]["name"], "Open");
    assert_eq!(description["takes"][1]["name"], "Close");
    assert!(description["takes"][0]["rate"].as_f64().unwrap() > 0.0);
    assert_eq!(description["clips"][1]["take"], "Open");
    assert!((description["clips"][1]["from"].as_f64().unwrap() - 0.4).abs() < 1e-5);
    assert_eq!(description["clips"][2]["name"], "Shut");
    assert_eq!(description["clips"][2]["take"], "Close");
}
