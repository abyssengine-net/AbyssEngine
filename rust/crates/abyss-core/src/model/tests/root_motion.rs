//! A clip's root motion taken out of it: the bone, put back by what was taken and what it kept,
//! where the clip had it, under a turned parent, travelling, bobbing and turning along cubic
//! curves; each part taken alone; the skeleton's top bone; the settings that ask for it; and the
//! root motion written into the file and read back.

use bevy_math::{Affine3A, Quat, Vec3, Vec4};
use bevy_platform::collections::HashMap;

use super::super::animation::{
    AnimationFile, AnimationImport, Channel, Clip, Interpolation, Property, RootParts, read_bytes,
    write,
};
use super::super::root_motion::{Rest, changes, extract, sample, top_bone};

/// A clip of a second whose `Hips`, under `Rig`, go 2 forward along Z with a bob up and down
/// between, and turn a quarter turn about Y while leaning a little about X: each a cubic spline of
/// three keys, the tangents those of a smooth curve.
fn walk() -> Clip {
    let hips = vec!["Rig".to_owned(), "Hips".to_owned()];
    let positions = [Vec3::new(0.0, 1.0, 0.0), Vec3::new(0.1, 1.2, 1.0), Vec3::new(0.0, 1.0, 2.0)];
    let turns = [
        Quat::IDENTITY,
        Quat::from_rotation_y(std::f32::consts::FRAC_PI_4) * Quat::from_rotation_x(0.2),
        Quat::from_rotation_y(std::f32::consts::FRAC_PI_2),
    ];
    let cubic3 = |values: &[Vec3]| -> Vec<f32> {
        values
            .iter()
            .enumerate()
            .flat_map(|(at, value)| {
                let slope = values[(at + 1).min(values.len() - 1)] - values[at.saturating_sub(1)];
                [slope * 0.5, *value, slope * 0.5].into_iter().flat_map(|part| part.to_array())
            })
            .collect()
    };
    let cubic4 = |values: &[Quat]| -> Vec<f32> {
        values
            .iter()
            .flat_map(|value| {
                [Vec4::ZERO, Vec4::from(*value), Vec4::ZERO]
                    .into_iter()
                    .flat_map(|part| part.to_array())
            })
            .collect()
    };
    Clip {
        name: "Walk".into(),
        duration: 1.0,
        looped: true,
        channels: vec![
            Channel {
                target: hips.clone(),
                property: Property::Translation,
                interpolation: Interpolation::CubicSpline,
                times: vec![0.0, 0.5, 1.0],
                values: cubic3(&positions),
            },
            Channel {
                target: hips,
                property: Property::Rotation,
                interpolation: Interpolation::CubicSpline,
                times: vec![0.0, 0.5, 1.0],
                values: cubic4(&turns),
            },
        ],
        events: Vec::new(),
        curves: Vec::new(),
        markers: Vec::new(),
        root: None,
        tracks: Vec::new(),
    }
}

/// `Rig` stands turned a sixth of a turn about Y and lifted, so the hips' motion in the animator's
/// space is not their motion in their parent's.
fn rest() -> HashMap<Vec<String>, Rest> {
    let mut rest = HashMap::default();
    rest.insert(
        vec!["Rig".to_owned()],
        Rest {
            translation: Vec3::new(0.5, 0.25, 0.0),
            rotation: Quat::from_rotation_y(std::f32::consts::FRAC_PI_3),
            scale: Vec3::ONE,
        },
    );
    rest.insert(
        vec!["Rig".to_owned(), "Hips".to_owned()],
        Rest { translation: Vec3::new(0.0, 1.0, 0.0), rotation: Quat::IDENTITY, scale: Vec3::ONE },
    );
    rest
}

/// Where a clip has the hips at `time`, in the animator's space: the rig as it stands, times the
/// hips as the clip moves them.
fn hips_at(clip: &Clip, time: f32) -> Affine3A {
    let rig = rest()[&vec!["Rig".to_owned()]];
    let channel = |property: Property| {
        clip.channels
            .iter()
            .find(|channel| channel.target.len() == 2 && channel.property == property)
            .unwrap()
    };
    let translation = sample(channel(Property::Translation), time).unwrap().truncate();
    let rotation = Quat::from_vec4(sample(channel(Property::Rotation), time).unwrap()).normalize();
    Affine3A::from_rotation_translation(rig.rotation, rig.translation)
        * Affine3A::from_rotation_translation(rotation, translation)
}

/// Each part taken out: what was taken, a frame moving with the hips, times what they kept, puts
/// them where the clip had them, at every moment, keys and between; the turning is the part about
/// Y alone, so the frame stays upright; and the hips keep no travel, height or turning where it
/// was taken.
#[test]
fn what_was_taken_and_what_the_bone_kept_put_it_where_the_clip_had_it() {
    let hips = vec!["Rig".to_owned(), "Hips".to_owned()];
    for parts in [
        RootParts { moves: true, turns: true, height: true },
        RootParts { moves: true, turns: false, height: false },
        RootParts { moves: false, turns: true, height: false },
        RootParts { moves: false, turns: false, height: true },
    ] {
        let original = walk();
        let mut taken = walk();
        let curve = extract(&mut taken, &hips, &rest(), parts).unwrap();
        assert_eq!((curve.times.first(), curve.times.last()), (Some(&0.0), Some(&1.0)));

        for step in 0..=40 {
            let time = step as f32 / 40.0;
            let (moved, turned) = curve.at(time);
            let frame = Affine3A::from_rotation_translation(Quat::from_rotation_y(turned), moved);
            let put = frame * hips_at(&taken, time);
            let want = hips_at(&original, time);
            assert!(
                (put.translation - want.translation).length() < 2e-3,
                "{parts:?} at {time}: put at {}, the clip had {}",
                put.translation,
                want.translation
            );
            let (_, put_turn, _) = put.to_scale_rotation_translation();
            let (_, want_turn, _) = want.to_scale_rotation_translation();
            assert!(
                put_turn.angle_between(want_turn) < 3e-3,
                "{parts:?} at {time}: turned otherwise"
            );

            assert!(parts.moves || (moved.x == 0.0 && moved.z == 0.0), "{parts:?} moved {moved}");
            assert!(parts.height || moved.y == 0.0, "{parts:?} rose {moved}");
            assert!(parts.turns || turned == 0.0, "{parts:?} turned {turned}");
        }

        // At its end, all that was taken: the hips went 2 forward in the rig's turned space.
        let (end, turned) = curve.at(1.0);
        let along = Quat::from_rotation_y(std::f32::consts::FRAC_PI_3) * Vec3::new(0.0, 0.0, 2.0);
        if parts.moves {
            assert!(
                (Vec3::new(end.x, 0.0, end.z) - Vec3::new(along.x, 0.0, along.z)).length() < 1e-3
            );
        }
        if parts.turns {
            assert!((turned - std::f32::consts::FRAC_PI_2).abs() < 1e-3, "turned {turned}");
        }
    }
}

/// Nothing taken where nothing is asked, or where the clip moves neither the bone nor anything
/// above it.
#[test]
fn nothing_is_taken_where_there_is_nothing_to_take() {
    let hips = vec!["Rig".to_owned(), "Hips".to_owned()];
    let all = RootParts { moves: true, turns: true, height: true };
    assert!(extract(&mut walk(), &hips, &rest(), RootParts::default()).is_none());
    assert!(extract(&mut walk(), &[], &rest(), all).is_none(), "the root is not moved");
    let mut still = walk();
    still.channels.clear();
    assert!(extract(&mut still, &hips, &rest(), all).is_none());
    assert!(still.channels.is_empty(), "no channel written");
}

/// Hips at the top of a file of clips alone, folded into the model's root: their channels are the
/// root's, of no path, and what is taken from them is said to be the top's, with nothing above.
#[test]
fn the_files_top_folded_into_the_root_gives_its_root_motion() {
    let mut folded = walk();
    for channel in &mut folded.channels {
        channel.target.clear();
    }
    let all = RootParts { moves: true, turns: true, height: false };
    let curve = extract(&mut folded, &[], &HashMap::default(), all).unwrap();
    assert!(curve.from_top);
    let (end, turned) = curve.at(1.0);
    assert!((end - Vec3::new(0.0, 0.0, 2.0)).length() < 1e-3, "went {end}");
    assert!((turned - std::f32::consts::FRAC_PI_2).abs() < 1e-3, "turned {turned}");
    assert!(folded.channels.iter().all(|channel| channel.target.is_empty()));
    assert!(
        !extract(&mut walk(), &["Rig".to_owned(), "Hips".to_owned()], &rest(), all)
            .unwrap()
            .from_top
    );
}

/// The skeleton's top bone is the joint nearest the model's root that a clip moves, a still joint
/// above it passed over, and with none moved the joint nearest the root, the first of those as
/// near. A node above the joints that is moved is the bone, hips a skin leaves out or the file's
/// top folded into the root. A translation or a rotation moves where a key is away from the first,
/// a cubic spline's tangents not counted, a rotation's negative the same rotation.
#[test]
fn the_top_bone_is_the_joint_nearest_the_root() {
    let path = |names: &[&str]| names.iter().map(|name| (*name).to_owned()).collect::<Vec<_>>();
    let joints = vec![
        path(&["Armature", "Hips", "Spine"]),
        path(&["Armature", "Hips"]),
        path(&["Armature", "Root"]),
    ];
    assert_eq!(top_bone(joints.clone(), &[]), Some(path(&["Armature", "Hips"])));
    let moving = [path(&["Armature", "Hips", "Spine"]), path(&["Prop"])];
    assert_eq!(top_bone(joints.clone(), &moving), Some(path(&["Armature", "Hips", "Spine"])));
    let folded = [path(&["Armature", "Hips", "Spine"]), path(&[])];
    assert_eq!(top_bone(joints.clone(), &folded), Some(path(&[])));
    assert_eq!(top_bone([path(&[])], &[path(&[])]), Some(path(&[])), "the top alone");
    assert_eq!(top_bone(Vec::<Vec<String>>::new(), &moving), None);
    // Hips a skin leaves out of its joints, no vertex weighted to them.
    let weighted = vec![path(&["Armature", "Hips", "Spine"]), path(&["Armature", "Hips", "Leg"])];
    let hips = [path(&["Armature", "Hips", "Leg"]), path(&["Armature", "Hips"])];
    assert_eq!(top_bone(weighted, &hips), Some(path(&["Armature", "Hips"])));

    let linear = Interpolation::Linear;
    assert!(!changes(Property::Translation, linear, &[1.0, 2.0, 3.0, 1.0, 2.0, 3.0]));
    assert!(changes(Property::Translation, linear, &[1.0, 2.0, 3.0, 1.0, 2.0, 3.5]));
    assert!(changes(Property::Rotation, linear, &[0.0, 0.0, 0.0, 1.0, 0.0, 1.0, 0.0, 0.0]));
    assert!(!changes(Property::Rotation, linear, &[0.0, 0.0, 0.0, 1.0, 0.0, 0.0, 0.0, -1.0]));
    assert!(!changes(Property::Scale, linear, &[1.0, 1.0, 1.0, 2.0, 2.0, 2.0]));
    let still_cubic =
        [9.0, 9.0, 9.0, 1.0, 2.0, 3.0, 8.0, 8.0, 8.0, 7.0, 7.0, 7.0, 1.0, 2.0, 3.0, 6.0, 6.0, 6.0];
    assert!(!changes(Property::Translation, Interpolation::CubicSpline, &still_cubic));
}

/// The settings name the bone by its path and each clip's parts by its name; a clip asking for no
/// part is left out; anything else is refused.
#[test]
fn root_motion_is_asked_for_by_the_settings() {
    let read = AnimationImport::parse(Some(
        r#"{"rootBone": ["Armature", "Hips"], "rootMotion": {"Walk": {"moves": true, "turns": true}, "Idle": {"moves": false}}}"#,
    ))
    .unwrap();
    assert_eq!(read.root_bone, Some(vec!["Armature".to_owned(), "Hips".to_owned()]));
    assert_eq!(
        read.root_motion.get("Walk"),
        Some(&RootParts { moves: true, turns: true, height: false })
    );
    assert!(!read.root_motion.contains_key("Idle"));
    assert!(AnimationImport::parse(Some(r#"{"rootBone": "Hips"}"#)).is_err());
    assert!(AnimationImport::parse(Some(r#"{"rootMotion": {"Walk": {"moves": 1}}}"#)).is_err());
}

/// A clip's root motion is written into the file after the clips, and read back as it was; a clip
/// with none reads back with none.
#[test]
fn root_motion_is_written_and_read_back() {
    let hips = vec!["Rig".to_owned(), "Hips".to_owned()];
    let mut walked = walk();
    walked.root =
        extract(&mut walked, &hips, &rest(), RootParts { moves: true, turns: true, height: false });
    let mut still = walk();
    still.name = "Still".into();
    let file = AnimationFile { top: None, skins: Vec::new(), clips: vec![walked.clone(), still] };

    let read = read_bytes("test", &write(19, &file)).unwrap();
    assert_eq!(read.clips[0].root, walked.root);
    assert!(read.clips[0].root.is_some());
    assert_eq!(read.clips[1].root, None);
    assert_eq!(read, file);
}
