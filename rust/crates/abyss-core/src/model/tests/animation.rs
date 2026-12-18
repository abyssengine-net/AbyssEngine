//! A model's skins and clips, imported: read as Bevy's glTF loader reads them, named by the paths
//! of names below the prefab's root, turned and scaled with the model, and written and read back.

use std::f32::consts::FRAC_1_SQRT_2;
use std::path::{Path, PathBuf};

use bevy_animation::animated_field;
use bevy_animation::animation_curves::AnimatedField;
use bevy_math::{Mat4, Quat, Vec3};
use bevy_transform::components::Transform;

use super::super::animation::{
    AnimationFile, AnimationImport, CurveKey, Interpolation, KeyEase, Property, animation_of,
    read_bytes, target_id, write,
};
use super::super::{IMPORTER_VERSION, import, scene::description_of};
use crate::import::{ImportAxes, ImportSettings};

/// The sample's models: the door the repository makes, and Khronos' Fox.
fn sample(file: &str) -> PathBuf {
    Path::new(env!("CARGO_MANIFEST_DIR"))
        .join("../../../dotnet/samples/Abyss.Orbit/assets/models")
        .join(file)
}

/// Imports `source` into a folder of the test's own and reads back the skins and clips beside it.
fn imported(
    name: &str,
    source: &Path,
    settings: &ImportSettings,
    clips: &AnimationImport,
) -> (AnimationFile, serde_json::Value) {
    let root = super::folder(&format!("animation-{name}"));
    let artifact = root.join("model.abymesh");
    import(source, settings, clips, &artifact).unwrap();
    let file = read_bytes("test", &std::fs::read(animation_of(&artifact)).unwrap()).unwrap();
    let description: serde_json::Value =
        serde_json::from_str(&std::fs::read_to_string(description_of(&artifact)).unwrap()).unwrap();
    (file, description)
}

fn names(path: &[&str]) -> Vec<String> {
    path.iter().map(|&name| name.to_owned()).collect()
}

/// The door's clips: Open a cubic spline of the hinge's rotation, three values a key, and Close a
/// linear one, each as long as its last key; no skin; and the hinge named below the door, which is
/// the file's one node at its top and so the prefab's root, unless Preserve Hierarchy keeps a root
/// above it. Its description lists them, with what each moves and each node's path.
#[test]
fn the_door_s_clips_are_read_as_the_loader_reads_them() {
    let (file, description) = imported(
        "door",
        &sample("door.gltf"),
        &ImportSettings::default(),
        &AnimationImport::default(),
    );

    assert!(file.skins.is_empty());
    assert_eq!(
        file.clips.iter().map(|clip| clip.name.as_str()).collect::<Vec<_>>(),
        ["Open", "Close"]
    );

    let open = &file.clips[0];
    assert!((open.duration - 0.8).abs() < 1e-6);
    assert!(!open.looped, "a clip plays once until it is ticked to loop");
    let channel = &open.channels[0];
    assert_eq!(
        (channel.target.clone(), channel.property, channel.interpolation),
        (names(&["Hinge"]), Property::Rotation, Interpolation::CubicSpline)
    );
    assert_eq!(channel.times, [0.0, 0.8]);
    assert_eq!(
        channel.values.len(),
        2 * 3 * 4,
        "an in-tangent, the value and an out-tangent a key"
    );
    assert_eq!(&channel.values[4..8], &[0.0, 0.0, 0.0, 1.0], "the first key's value, shut");

    let close = &file.clips[1];
    assert!((close.duration - 0.6).abs() < 1e-6);
    assert_eq!(close.channels[0].interpolation, Interpolation::Linear);
    assert_eq!(close.channels[0].values.len(), 2 * 4);

    assert_eq!(description["clips"][0]["name"], "Open");
    assert_eq!(description["clips"][0]["channels"], 1);
    assert_eq!(description["clips"][0]["keys"], 2);
    assert_eq!(description["clips"][0]["loop"], false);
    assert_eq!(description["clips"][0]["targets"], serde_json::json!([["Hinge"]]), "what it moves");
    assert_eq!(description["skins"].as_array().unwrap().len(), 0);
    let paths = description["paths"].as_array().unwrap();
    assert_eq!(paths.len(), description["nodes"].as_array().unwrap().len(), "a path a node");
    assert!(paths.contains(&serde_json::json!([])), "the door, the prefab's root");
    assert!(paths.contains(&serde_json::json!(["Hinge", "Panel"])), "{paths:?}");

    let kept = ImportSettings { preserve_hierarchy: 1, ..ImportSettings::default() };
    let (file, kept_description) =
        imported("door-kept", &sample("door.gltf"), &kept, &AnimationImport::default());
    assert!(
        kept_description["paths"]
            .as_array()
            .unwrap()
            .contains(&serde_json::json!(["Door", "Hinge", "Panel"]))
    );
    assert_eq!(
        file.clips[0].channels[0].target,
        names(&["Door", "Hinge"]),
        "below a root of the prefab's own"
    );
}

/// A model of one node and no mesh, made here: Latch, a step of its rotation from shut to a quarter
/// turn at half a second, and Hold, one key of its translation a quarter of a second in.
fn stepped(name: &str) -> PathBuf {
    let root = super::folder(&format!("animation-{name}"));
    let floats: [f32; 14] =
        [0.0, 0.5, 0.0, 0.0, 0.0, 1.0, 0.0, FRAC_1_SQRT_2, 0.0, FRAC_1_SQRT_2, 0.25, 1.0, 2.0, 3.0];
    let bytes: Vec<u8> = floats.iter().flat_map(|float| float.to_le_bytes()).collect();
    std::fs::write(root.join("steps.bin"), bytes).unwrap();
    let gltf = serde_json::json!({
        "asset": { "version": "2.0" },
        "scene": 0,
        "scenes": [{ "nodes": [0] }],
        "nodes": [{ "name": "Hinge" }],
        "buffers": [{ "uri": "steps.bin", "byteLength": 56 }],
        "bufferViews": [
            { "buffer": 0, "byteOffset": 0, "byteLength": 8 },
            { "buffer": 0, "byteOffset": 8, "byteLength": 32 },
            { "buffer": 0, "byteOffset": 40, "byteLength": 4 },
            { "buffer": 0, "byteOffset": 44, "byteLength": 12 }
        ],
        "accessors": [
            { "bufferView": 0, "componentType": 5126, "count": 2, "type": "SCALAR",
              "min": [0.0], "max": [0.5] },
            { "bufferView": 1, "componentType": 5126, "count": 2, "type": "VEC4" },
            { "bufferView": 2, "componentType": 5126, "count": 1, "type": "SCALAR",
              "min": [0.25], "max": [0.25] },
            { "bufferView": 3, "componentType": 5126, "count": 1, "type": "VEC3" }
        ],
        "animations": [
            { "name": "Latch",
              "samplers": [{ "input": 0, "output": 1, "interpolation": "STEP" }],
              "channels": [{ "sampler": 0, "target": { "node": 0, "path": "rotation" } }] },
            { "name": "Hold",
              "samplers": [{ "input": 2, "output": 3, "interpolation": "LINEAR" }],
              "channels": [{ "sampler": 0, "target": { "node": 0, "path": "translation" } }] }
        ]
    });
    let source = root.join("steps.gltf");
    std::fs::write(&source, gltf.to_string()).unwrap();
    source
}

/// A step is read as one, and a clip whose one key is a quarter of a second in is a quarter of a
/// second long to Bevy too, though its curve is the same everywhere.
#[test]
fn a_step_and_a_clip_of_one_key_are_read_as_they_are() {
    let (file, _) = imported(
        "steps",
        &stepped("steps-source"),
        &ImportSettings::default(),
        &AnimationImport::default(),
    );
    let latch = &file.clips[0];
    assert_eq!(latch.name, "Latch");
    assert_eq!(latch.channels[0].interpolation, Interpolation::Step);

    let hold = &file.clips[1];
    assert_eq!((hold.name.as_str(), hold.channels[0].times.as_slice()), ("Hold", &[0.25][..]));
    assert!((hold.duration - 0.25).abs() < 1e-6);
    assert!((hold.to_bevy().duration() - 0.25).abs() < 1e-6);
}

/// A file that names no scene has its clips move the nodes its prefab is made of - those at no
/// other's foot, as its description's top is - where they once named nothing and moved nothing.
#[test]
fn a_file_with_no_scene_has_its_clips_move_its_top_nodes() {
    let source = stepped("no-scene-source");
    let mut document: serde_json::Value =
        serde_json::from_slice(&std::fs::read(&source).unwrap()).unwrap();
    let object = document.as_object_mut().unwrap();
    object.remove("scene");
    object.remove("scenes");
    std::fs::write(&source, document.to_string()).unwrap();

    let (file, description) =
        imported("no-scene", &source, &ImportSettings::default(), &AnimationImport::default());
    assert_eq!(description["roots"], serde_json::json!([0]));
    assert_eq!(file.clips.len(), 2);
    assert!(file.clips.iter().all(|clip| clip.channels.len() == 1), "{:?}", file.clips);
    assert_eq!(
        file.clips[0].channels[0].target,
        Vec::<String>::new(),
        "the one node at the top is the root"
    );
}

/// A clip the settings say loops does, and events, curves and sync markers go on the clip they are
/// listed under; a clip left out leaves the skins; and what was written is what is read back.
#[test]
fn the_settings_say_which_clips_loop_and_whether_any_are_imported() {
    let looping =
        AnimationImport { skip: false, looped: vec!["Close".into()], ..AnimationImport::default() };
    let (file, description) =
        imported("door-loop", &sample("door.gltf"), &ImportSettings::default(), &looping);
    assert_eq!(file.clips.iter().map(|clip| clip.looped).collect::<Vec<_>>(), [false, true]);
    assert_eq!(description["clips"][1]["loop"], true);
    assert_eq!(read_bytes("again", &write(IMPORTER_VERSION, &file)).unwrap(), file);

    // Events go on the clip they are listed under, and come back as they went.
    let evented = AnimationImport::parse(Some(
        r#"{"events": {"Open": [{"time": 0.4, "type": "Creak", "fields": {"Pitch": 2}}]}}"#,
    ))
    .unwrap();
    let (file, _) =
        imported("door-events", &sample("door.gltf"), &ImportSettings::default(), &evented);
    assert_eq!(
        file.clips[0].events,
        [crate::model::animation::ClipEvent {
            time: 0.4,
            kind: "Creak".into(),
            fields: r#"{"Pitch":2}"#.into()
        }]
    );
    assert!(file.clips[1].events.is_empty());
    assert_eq!(read_bytes("again", &write(IMPORTER_VERSION, &file)).unwrap(), file);

    // And curves.
    let curved = AnimationImport::parse(Some(
        r#"{"curves": {"Close": [{"field": "Hinged.Open", "smooth": true, "keys": [{ "time": 0, "value": 1 }, { "time": 0.6, "value": 0 }]}]}}"#,
    ))
    .unwrap();
    let (file, _) =
        imported("door-curves", &sample("door.gltf"), &ImportSettings::default(), &curved);
    assert!(file.clips[0].curves.is_empty());
    assert_eq!(file.clips[1].curves[0].keys, [CurveKey::at(0.0, 1.0), CurveKey::at(0.6, 0.0)]);
    assert!(file.clips[1].curves[0].smooth);
    assert_eq!(read_bytes("again", &write(IMPORTER_VERSION, &file)).unwrap(), file);

    // And sync markers.
    let marked = AnimationImport::parse(Some(
        r#"{"markers": {"Open": [{"time": 0.6, "name": "Wide"}, {"time": 0.2, "name": "Ajar"}]}}"#,
    ))
    .unwrap();
    let (file, _) =
        imported("door-markers", &sample("door.gltf"), &ImportSettings::default(), &marked);
    assert_eq!(
        file.clips[0]
            .markers
            .iter()
            .map(|marker| (marker.time, marker.name.as_str()))
            .collect::<Vec<_>>(),
        [(0.2, "Ajar"), (0.6, "Wide")]
    );
    assert!(file.clips[1].markers.is_empty());
    assert_eq!(read_bytes("again", &write(IMPORTER_VERSION, &file)).unwrap(), file);

    let skipped = AnimationImport { skip: true, looped: Vec::new(), ..AnimationImport::default() };
    let (fox, _) =
        imported("fox-skip", &sample("fox/fox.glb"), &ImportSettings::default(), &skipped);
    assert!(fox.clips.is_empty());
    assert_eq!(fox.skins.len(), 1, "a skin is how its mesh is drawn, clips or not");
}

/// The Fox: one skin of 24 joints, named from the top of its file, since it has two nodes there
/// and the prefab keeps a root of its own above them, drawing its one mesh; and Survey, Walk and
/// Run, as long as Khronos' sample says, each moving 21 of them.
#[test]
fn the_fox_s_skin_and_clips_are_read() {
    let (file, description) = imported(
        "fox",
        &sample("fox/fox.glb"),
        &ImportSettings::default(),
        &AnimationImport::default(),
    );

    let skin = &file.skins[0];
    assert_eq!(skin.joints.len(), 24);
    assert_eq!(skin.joints[0], names(&["root", "_rootJoint"]));
    assert_eq!(skin.joints[1], names(&["root", "_rootJoint", "b_Root_00"]));
    assert_eq!(skin.meshes, ["Mesh0/Primitive0"]);
    assert_eq!(description["skins"][0]["joints"], 24);

    let lengths: Vec<(&str, f32, usize)> = file
        .clips
        .iter()
        .map(|clip| (clip.name.as_str(), clip.duration, clip.channels.len()))
        .collect();
    assert_eq!(
        lengths.iter().map(|(name, _, channels)| (*name, *channels)).collect::<Vec<_>>(),
        [("Survey", 21), ("Walk", 21), ("Run", 21)]
    );
    for ((_, duration, _), want) in lengths.iter().zip([3.416_666_7, 0.708_333_3, 1.158_333_3]) {
        assert!((duration - want).abs() < 1e-4, "{duration} for {want}");
    }
}

/// Turned and scaled with the model: every key of every translation `(-x, y, -z)` times the scale,
/// of every rotation `(-x, y, -z, w)`, and each inverse bind matrix `S C M C S^-1`.
#[test]
fn the_curves_and_the_binds_are_turned_and_scaled_with_the_model() {
    let plain = ImportSettings::default();
    let turned = ImportSettings {
        axes: ImportAxes::Convert as u32,
        scale: 0.01f32.to_bits(),
        ..ImportSettings::default()
    };
    let (asked, _) =
        imported("fox-plain", &sample("fox/fox.glb"), &plain, &AnimationImport::default());
    let (made, _) =
        imported("fox-turned", &sample("fox/fox.glb"), &turned, &AnimationImport::default());

    let (mut flipped, mut compared) = (0, 0);
    for (plain, turned) in asked.clips.iter().zip(&made.clips) {
        for (was, is) in plain.channels.iter().zip(&turned.channels) {
            assert_eq!((was.property, &was.target), (is.property, &is.target));
            let signs: &[f32] = match was.property {
                Property::Translation => &[-0.01, 0.01, -0.01],
                Property::Rotation => &[-1.0, 1.0, -1.0, 1.0],
                Property::Scale | Property::Weights => &[1.0, 1.0, 1.0],
            };
            for (at, (t, u)) in was.values.iter().zip(&is.values).enumerate() {
                let want = signs[at % signs.len()] * t;
                assert!((u - want).abs() <= 1e-6 * (1.0 + want.abs()), "{u} is not {want}");
                compared += 1;
                if signs[at % signs.len()] < 0.0 && t.abs() > 1e-3 {
                    flipped += 1;
                }
            }
        }
    }
    assert!(compared > 0 && flipped > 0, "nothing was turned to compare");

    let turn = Mat4::from_scale(Vec3::new(-1.0, 1.0, -1.0));
    let want = Mat4::from_scale(Vec3::splat(0.01))
        * turn
        * Mat4::from_cols_array(&asked.skins[0].inverse_binds[3])
        * turn
        * Mat4::from_scale(Vec3::splat(100.0));
    assert!(Mat4::from_cols_array(&made.skins[0].inverse_binds[3]).abs_diff_eq(want, 1e-5));
}

/// What Bevy plays: a curve for each channel, under the id its path hashes to as Bevy's loader
/// hashes one, and the door's eased Open halfway round at its middle.
#[test]
fn a_clip_is_bevy_s_with_a_curve_for_each_channel() {
    let (file, _) = imported(
        "door-bevy",
        &sample("door.gltf"),
        &ImportSettings::default(),
        &AnimationImport::default(),
    );
    let open = file.clips[0].to_bevy();
    let hinge = target_id(&names(&["Hinge"]));

    assert!((open.duration() - 0.8).abs() < 1e-6);
    assert_eq!(open.curves_for_target(hinge).map(Vec::len), Some(1));
    assert_eq!(hinge, bevy_animation::AnimationTargetId::from_iter(["Hinge"]));

    let property: AnimatedField<Transform, Quat, _> = animated_field!(Transform::rotation);
    let middle = open.sample_clamped(property, hinge, 0.4).unwrap();
    let quarter = Quat::from_rotation_y(-std::f32::consts::FRAC_PI_4);
    assert!(middle.angle_between(quarter) < 1e-3, "{middle} is not {quarter}");
    let end = file.clips[0]
        .to_bevy()
        .sample_clamped(animated_field!(Transform::rotation), hinge, 0.8)
        .unwrap();
    assert!(end.angle_between(Quat::from_rotation_y(-std::f32::consts::FRAC_PI_2)) < 1e-3);
}

/// What the editor sends is read: nothing for the defaults, and the clips that loop and whether any
/// are imported; and anything else refused.
#[test]
fn the_clip_settings_are_read_from_what_the_editor_sends() {
    assert_eq!(AnimationImport::parse(None).unwrap(), AnimationImport::default());
    assert_eq!(AnimationImport::parse(Some("  ")).unwrap(), AnimationImport::default());
    assert_eq!(
        AnimationImport::parse(Some(r#"{"import": false, "loop": ["Walk", "Run"]}"#)).unwrap(),
        AnimationImport {
            skip: true,
            looped: vec!["Walk".into(), "Run".into()],
            ..AnimationImport::default()
        }
    );
    let evented = AnimationImport::parse(Some(
        r#"{"events": {"Walk": [{"time": 0.5, "type": "Footstep", "fields": {"Foot": "Right"}},
            {"time": 0.1, "type": "Footstep", "fields": {"Foot": "Left", "Volume": 0.8}},
            {"time": 0.3, "type": "Breath"}]}}"#,
    ))
    .unwrap();
    let walk = &evented.events["Walk"];
    assert_eq!(
        walk.iter().map(|event| (event.time, event.kind.as_str())).collect::<Vec<_>>(),
        [(0.1, "Footstep"), (0.3, "Breath"), (0.5, "Footstep")],
        "in the order of their times"
    );
    assert_eq!(walk[0].fields, r#"{"Foot":"Left","Volume":0.8}"#);
    assert_eq!(walk[1].fields, "{}", "no fields is none");

    let curved = AnimationImport::parse(Some(
        r#"{"curves": {"Walk": [{"field": "Footing.Plant", "smooth": true, "keys": [{ "time": 0.5, "value": 0 }, { "time": 0, "value": 1 }]}]}}"#,
    ))
    .unwrap();
    assert_eq!(
        curved.curves["Walk"],
        [crate::model::animation::ClipCurve {
            path: Vec::new(),
            field: "Footing.Plant".into(),
            unit: crate::model::animation::LengthUnit::Px,
            smooth: true,
            keys: vec![CurveKey::at(0.0, 1.0), CurveKey::at(0.5, 0.0)]
        }],
        "its keys in the order of their times"
    );

    let marked = AnimationImport::parse(Some(
        r#"{"markers": {"Walk": [{"time": 0.45, "name": "RightDown"}, {"time": 0.1, "name": "LeftDown"}]}}"#,
    ))
    .unwrap();
    assert_eq!(
        marked.markers["Walk"],
        [
            crate::model::animation::ClipMarker { time: 0.1, name: "LeftDown".into() },
            crate::model::animation::ClipMarker { time: 0.45, name: "RightDown".into() }
        ],
        "in the order of their times"
    );

    for refused in [
        r#"[]"#,
        r#"{"import": 1}"#,
        r#"{"loop": "Walk"}"#,
        r#"{"loop": [1]}"#,
        "not json",
        r#"{"events": []}"#,
        r#"{"events": {"Walk": {}}}"#,
        r#"{"events": {"Walk": [{"time": -1, "type": "Footstep"}]}}"#,
        r#"{"events": {"Walk": [{"time": 0.1}]}}"#,
        r#"{"events": {"Walk": [{"time": 0.1, "type": "Footstep", "fields": 3}]}}"#,
        r#"{"curves": []}"#,
        r#"{"curves": {"Walk": [{"field": "Plant", "keys": [{ "time": 0, "value": 1 }]}]}}"#,
        r#"{"curves": {"Walk": [{"field": ".Plant", "keys": [{ "time": 0, "value": 1 }]}]}}"#,
        r#"{"markers": []}"#,
        r#"{"markers": {"Walk": {}}}"#,
        r#"{"markers": {"Walk": [{"time": -1, "name": "LeftDown"}]}}"#,
        r#"{"markers": {"Walk": [{"time": 0.1}]}}"#,
        r#"{"markers": {"Walk": [{"time": 0.1, "name": " "}]}}"#,
        r#"{"markers": {"Walk": [{"name": "LeftDown"}]}}"#,
        r#"{"curves": {"Walk": [{"field": "Footing.Plant", "keys": []}]}}"#,
        r#"{"curves": {"Walk": [{"field": "Footing.Plant", "keys": [{ "time": -1, "value": 1 }]}]}}"#,
        r#"{"curves": {"Walk": [{"field": "Footing.Plant", "keys": [{ "time": 0, "value": 1, "ease": 2 }]}]}}"#,
        r#"{"curves": {"Walk": [{"field": "Footing.Plant", "keys": [{ "time": 0, "value": 1, "ease": "eased" }]}]}}"#,
        r#"{"curves": {"Walk": [{"field": "Footing.Plant", "smooth": 1, "keys": [{ "time": 0, "value": 1 }]}]}}"#,
    ] {
        assert!(AnimationImport::parse(Some(refused)).is_err(), "{refused}");
    }
}

/// A curve's value: its first key's before it and its last's after, a straight line between two
/// keys, and, smooth, a cubic through its keys that rises past the line where the keys round a top;
/// a curve of one key is that key everywhere.
#[test]
fn a_curve_is_sampled_between_its_keys() {
    let mut curve = crate::model::animation::ClipCurve {
        path: Vec::new(),
        field: "Footing.Plant".into(),
        unit: crate::model::animation::LengthUnit::Px,
        smooth: false,
        keys: vec![CurveKey::at(0.0, 0.0), CurveKey::at(1.0, 1.0), CurveKey::at(2.0, 0.0)],
    };
    for (time, value) in [(-1.0, 0.0), (0.0, 0.0), (0.5, 0.5), (1.0, 1.0), (1.25, 0.75), (3.0, 0.0)]
    {
        assert!((curve.sample(time) - value).abs() < 1e-6, "{time}: {}", curve.sample(time));
    }

    curve.smooth = true;
    for (time, value) in [(0.0, 0.0), (1.0, 1.0), (2.0, 0.0)] {
        assert!((curve.sample(time) - value).abs() < 1e-6, "through its keys at {time}");
    }
    assert!((curve.sample(0.5) - 0.625).abs() < 1e-6, "{}", curve.sample(0.5));
    assert!((curve.sample(1.5) - 0.625).abs() < 1e-6, "{}", curve.sample(1.5));

    curve.keys = vec![CurveKey::at(0.3, 4.0)];
    assert_eq!((curve.sample(0.0), curve.sample(9.0)), (4.0, 4.0));
}

/// Between two keys the curve goes on as the first says: its value held to the next, which it then
/// jumps to; a straight line; or a cubic, in a curve that is straight elsewhere. A key that says
/// nothing goes on as its curve does.
#[test]
fn a_curve_goes_on_from_each_key_as_the_key_says() {
    let eased = CurveKey::eased;
    let mut curve = crate::model::animation::ClipCurve {
        path: Vec::new(),
        field: "Footing.Plant".into(),
        unit: crate::model::animation::LengthUnit::Px,
        smooth: false,
        keys: vec![
            eased(0.0, 0.0, KeyEase::Constant),
            eased(1.0, 1.0, KeyEase::Smooth),
            CurveKey::at(2.0, 0.0),
            eased(3.0, 0.0, KeyEase::Linear),
            CurveKey::at(4.0, 2.0),
        ],
    };
    for (time, value) in
        [(0.0, 0.0), (0.99, 0.0), (1.0, 1.0), (1.5, 0.5625), (2.5, 0.0), (3.5, 1.0), (4.0, 2.0)]
    {
        assert!((curve.sample(time) - value).abs() < 1e-5, "{time}: {}", curve.sample(time));
    }
    assert_eq!(curve.ease_of(&curve.keys[2]), KeyEase::Linear, "as its straight curve");

    curve.smooth = true;
    assert_eq!(curve.ease_of(&curve.keys[2]), KeyEase::Smooth, "as its smooth curve");
    assert!(
        (curve.sample(2.5) - 0.0).abs() > 1e-3,
        "smooth where it says nothing: {}",
        curve.sample(2.5)
    );
    assert!((curve.sample(3.5) - 1.0).abs() < 1e-5, "straight where it says so");
    assert!((curve.sample(0.5) - 0.0).abs() < 1e-5, "held where it says so");
}

/// A key's slopes shape a smooth curve: flat at both ends it eases in and out, slower than a straight
/// line at a quarter of the way and as fast at the half; one steeper leaving the first key overshoots;
/// a slope set at one end leaves the other the curve's own, the slope between its neighbors.
#[test]
fn a_keys_slopes_shape_the_curve_between_keys() {
    let curve = |keys: Vec<CurveKey>| crate::model::animation::ClipCurve {
        path: Vec::new(),
        field: "Footing.Plant".into(),
        unit: crate::model::animation::LengthUnit::Px,
        smooth: true,
        keys,
    };
    let flat = |time: f32, value: f32| CurveKey {
        slope_in: Some(0.0),
        slope_out: Some(0.0),
        ..CurveKey::at(time, value)
    };

    let eased = curve(vec![flat(0.0, 0.0), flat(1.0, 1.0)]);
    assert!((eased.sample(0.25) - 0.15625).abs() < 1e-5, "{}", eased.sample(0.25));
    assert!((eased.sample(0.5) - 0.5).abs() < 1e-5);
    let straight = curve(vec![CurveKey::at(0.0, 0.0), CurveKey::at(1.0, 1.0)]);
    assert!(
        (straight.sample(0.25) - 0.25).abs() < 1e-5,
        "the curve's own: a line between two keys"
    );

    let thrown = curve(vec![
        CurveKey { slope_out: Some(6.0), ..CurveKey::at(0.0, 0.0) },
        CurveKey { slope_in: Some(0.0), ..CurveKey::at(1.0, 1.0) },
    ]);
    assert!((0.0..1.0).any_above(|time| thrown.sample(time), 1.0), "overshoots past its last key");

    // Only the second key's slope in set: the first leaves at the slope to its one neighbor.
    let half = curve(vec![
        CurveKey::at(0.0, 0.0),
        CurveKey { slope_in: Some(0.0), ..CurveKey::at(1.0, 1.0) },
    ]);
    assert_eq!(half.auto_slope(0), 1.0);
    let expected = (-2.0 * 0.125) + (3.0 * 0.25) + (0.125 - 0.5 + 0.5);
    assert!((half.sample(0.5) - expected).abs() < 1e-5, "{} for {expected}", half.sample(0.5));
}

/// What tells whether a sampled curve goes above a value somewhere in a span, a hundredth at a time.
trait AnyAbove {
    fn any_above(self, sampled: impl Fn(f32) -> f32, above: f32) -> bool;
}

impl AnyAbove for core::ops::Range<f32> {
    fn any_above(self, sampled: impl Fn(f32) -> f32, above: f32) -> bool {
        (0..=100)
            .map(|step| self.start + ((self.end - self.start) * step as f32 / 100.0))
            .any(|time| sampled(time) > above)
    }
}

/// A key is an object of its time and value, and where it says them, its ease, its slopes and whether
/// they are moved apart; anything else, or a key of another shape, refuses its curve. Packed, the
/// slopes read back as they were, one set and one not.
#[test]
fn a_key_is_its_time_value_ease_and_slopes() {
    let read = AnimationImport::parse(Some(
        r#"{"curves": {"Walk": [{"field": "Footing.Plant", "keys": [
            { "time": 0, "value": 1, "ease": "smooth", "in": -2, "out": 0.5, "broken": true },
            { "time": 1, "value": 0, "out": 3 }
        ]}]}}"#,
    ))
    .unwrap();
    let keys = &read.curves["Walk"][0].keys;
    assert_eq!(
        keys[0],
        CurveKey {
            slope_in: Some(-2.0),
            slope_out: Some(0.5),
            ..CurveKey::eased(0.0, 1.0, KeyEase::Smooth)
        }
    );
    assert_eq!(keys[1], CurveKey { slope_out: Some(3.0), ..CurveKey::at(1.0, 0.0) });

    for refused in [
        r#"[0, 1]"#,
        r#"{ "time": 0 }"#,
        r#"{ "value": 1 }"#,
        r#"{ "time": 0, "value": 1, "in": "flat" }"#,
        r#"{ "time": 0, "value": 1, "broken": 1 }"#,
        r#"{ "time": 0, "value": 1, "weight": 0.3 }"#,
    ] {
        let text = format!(
            r#"{{"curves": {{"Walk": [{{"field": "Footing.Plant", "keys": [{refused}]}}]}}}}"#
        );
        assert!(AnimationImport::parse(Some(&text)).is_err(), "{refused}");
    }

    let clip = crate::model::animation::Clip {
        name: "Walk".into(),
        duration: 1.0,
        looped: false,
        channels: Vec::new(),
        events: Vec::new(),
        curves: read.curves["Walk"].clone(),
        markers: Vec::new(),
        root: None,
        tracks: Vec::new(),
    };
    let mut bytes = Vec::new();
    crate::model::animation::put_clip(&mut bytes, &clip);
    let mut reading = crate::model::animation::Reading::new("walk", &bytes, "a clip");
    assert_eq!(reading.clip().unwrap().curves, clip.curves, "packed as they were");
}

/// A file that is not one this build writes is refused, saying how: not one at all, another layout,
/// cut short, longer than its clips, or counting more than the bytes left after the count.
#[test]
fn a_file_that_is_not_one_is_refused() {
    let (file, _) = imported(
        "door-broken",
        &sample("door.gltf"),
        &ImportSettings::default(),
        &AnimationImport::default(),
    );
    let bytes = write(IMPORTER_VERSION, &file);

    let refused = |bytes: &[u8]| read_bytes("broken.abyanim", bytes).unwrap_err().to_string();
    assert!(refused(b"ABYMESH\0\x01\0\0\0").contains("not an .abyanim file"));
    let mut later = bytes.clone();
    later[8] = 11;
    assert!(refused(&later).contains("version 11"));
    assert!(refused(&bytes[..bytes.len() - 3]).contains("part way through"));
    let mut longer = bytes.clone();
    longer.push(0);
    assert!(refused(&longer).contains("past its last clip"));
    // The skins' count, after the header and the name of the top node folded into the door: more
    // than is left, though less than the whole file.
    assert_eq!(file.top.as_deref(), Some("Door"));
    let at = 16 + 4 + 4 + "Door".len();
    let mut counted = bytes.clone();
    let more = bytes.len() as u32 - 18;
    counted[at..at + 4].copy_from_slice(&more.to_le_bytes());
    assert!(refused(&counted).contains(&format!("it says {more} of something it has no room for")));
    assert!(refused(&bytes[..12]).contains("broken.abyanim"));
}

/// A model with neither skins nor clips has no file beside it, and an import that leaves its clips
/// out of one that had them takes the old file away only when nothing is left.
#[test]
fn a_model_with_nothing_to_animate_has_no_file() {
    let root = super::folder("animation-none");
    let artifact = root.join("model.abymesh");
    std::fs::write(root.join("pyramid.gltf"), super::PYRAMID).unwrap();
    import(
        &root.join("pyramid.gltf"),
        &ImportSettings::default(),
        &AnimationImport::default(),
        &artifact,
    )
    .unwrap();
    assert!(!animation_of(&artifact).exists());

    let door = root.join("door.abymesh");
    import(&sample("door.gltf"), &ImportSettings::default(), &AnimationImport::default(), &door)
        .unwrap();
    assert!(animation_of(&door).exists());
    import(
        &sample("door.gltf"),
        &ImportSettings::default(),
        &AnimationImport { skip: true, looped: Vec::new(), ..AnimationImport::default() },
        &door,
    )
    .unwrap();
    assert!(!animation_of(&door).exists(), "no skins and no clips left");
}

/// A clip made relative is each channel's movement away from its first key: nothing at its first,
/// a translation's and a scale's less the first's - a smooth one's tangents left as they are - and
/// a rotation turned back by the first's from the left, so that laid over its first frame it is
/// itself. What else it has is as it was.
#[test]
fn a_clip_made_relative_moves_away_from_its_first_key() {
    use super::super::animation::{Channel, Clip, ClipMarker};

    let target = vec!["Hinge".to_owned()];
    let first = Quat::from_rotation_y(0.5);
    let turn = Quat::from_rotation_x(0.3);
    let clip = Clip {
        name: "Swing".into(),
        duration: 1.0,
        looped: true,
        channels: vec![
            Channel {
                target: target.clone(),
                property: Property::Translation,
                interpolation: Interpolation::Linear,
                times: vec![0.0, 1.0],
                values: vec![1.0, 2.0, 3.0, 4.0, 6.0, 8.0],
            },
            Channel {
                target: target.clone(),
                property: Property::Rotation,
                interpolation: Interpolation::Step,
                times: vec![0.0, 1.0],
                values: [first.to_array(), (turn * first).to_array()].concat(),
            },
            Channel {
                target,
                property: Property::Scale,
                interpolation: Interpolation::CubicSpline,
                times: vec![0.0, 1.0],
                values: vec![
                    0.1, 0.1, 0.1, 2.0, 2.0, 2.0, 0.2, 0.2, 0.2, 0.3, 0.3, 0.3, 3.0, 3.5, 4.0, 0.4,
                    0.4, 0.4,
                ],
            },
        ],
        events: Vec::new(),
        curves: Vec::new(),
        markers: vec![ClipMarker { time: 0.5, name: "Half".into() }],
        root: None,
        tracks: Vec::new(),
    };

    let relative = clip.relative();
    assert_eq!(relative.channels[0].values, [0.0, 0.0, 0.0, 3.0, 4.0, 5.0]);
    let turned: Vec<Quat> = relative.channels[1]
        .values
        .as_chunks::<4>()
        .0
        .iter()
        .map(|&q| Quat::from_array(q))
        .collect();
    assert!(turned[0].angle_between(Quat::IDENTITY) < 1e-5, "nothing at the first key");
    assert!(turned[1].angle_between(turn) < 1e-5, "the turn from the first: {:?}", turned[1]);
    assert!((turned[1] * first).angle_between(turn * first) < 1e-5, "itself over its first frame");
    assert_eq!(
        relative.channels[2].values,
        [0.1, 0.1, 0.1, 0.0, 0.0, 0.0, 0.2, 0.2, 0.2, 0.3, 0.3, 0.3, 1.0, 1.5, 2.0, 0.4, 0.4, 0.4]
    );
    assert_eq!(
        (relative.name.as_str(), relative.looped, relative.markers.len()),
        ("Swing", true, 1)
    );
    assert_eq!(clip.relative().relative().channels[0].values, relative.channels[0].values);
}

/// A clip of a file whose lone top node was folded into the model lands on a model of the same
/// skeleton whose top was kept, and the other way about: each channel on the bone whose path is its
/// own with the top added or taken away, the left foot on the left one; a channel the skeleton has
/// as it is, the root among them, on itself; one no bone is named as, or that two bones' paths agree
/// with as far, landing nowhere; under a top named otherwise, the one bone of its name.
#[test]
fn a_clip_is_fitted_to_a_skeleton_named_one_level_apart() {
    let kept: Vec<Vec<String>> = vec![
        Vec::new(),
        names(&["Mesh"]),
        names(&["Mesh", "Body"]),
        names(&["Root"]),
        names(&["Root", "Dino_Center"]),
        names(&["Root", "Dino_Center", "Spine1"]),
        names(&["Root", "Dino_Center", "LegL1", "Foot"]),
        names(&["Root", "Dino_Center", "LegR1", "Foot"]),
    ];
    let folded: Vec<Vec<String>> = vec![
        Vec::new(),
        names(&["Dino_Center"]),
        names(&["Dino_Center", "Spine1"]),
        names(&["Dino_Center", "LegL1", "Foot"]),
        names(&["Dino_Center", "Tail9"]),
    ];
    let fit = super::super::animation::fit;

    assert_eq!(
        fit(&folded, &kept),
        [Some(0), Some(4), Some(5), Some(6), None],
        "no bone named Tail9"
    );
    assert_eq!(
        fit(&kept[3..], &folded),
        [None, Some(1), Some(2), Some(3), None],
        "Root itself nowhere, and the right foot not on the skeleton's one left foot"
    );
    assert_eq!(fit(&kept, &kept), (0..kept.len()).map(Some).collect::<Vec<_>>(), "each on itself");
    assert_eq!(
        fit(&[names(&["Foot"])], &[names(&["L", "Foot"]), names(&["R", "Foot"])]),
        [None],
        "two feet whose paths are the channel's: neither"
    );
    assert_eq!(
        fit(&[names(&["Armature", "Hips"])], &[names(&["Root"]), names(&["Root", "Hips"])]),
        [Some(1)],
        "under a top named otherwise, the one bone of its name"
    );
}
