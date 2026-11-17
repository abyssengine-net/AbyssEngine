//! A model's cameras: a glTF's and an FBX's read with how they project and what they clip, scaled
//! with the model, and each one's node turned so that the engine's camera on it looks where the
//! file's looked, with Bake Axis Conversion and without, its children and a clip's keys of it
//! turned with it; and left out when asked.

use bevy_math::{Quat, Vec3};

use super::super::animation::{AnimationImport, Property, animation_of, read_bytes};
use super::super::scene::{Description, Node, description_of};
use super::{Part, folder, square, write_gltf};
use crate::import::{ImportAxes, ImportSettings};

/// What an import wrote of its model beside `source`.
fn described(source: &std::path::Path) -> Description {
    let text = std::fs::read_to_string(description_of(&source.with_extension("abymesh"))).unwrap();
    Description::from_json(&text).unwrap()
}

fn node<'a>(described: &'a Description, name: &str) -> &'a Node {
    described.nodes.iter().find(|node| node.name == name).unwrap()
}

/// Where the engine's camera on `node` looks: down its -Z.
fn looking(node: &Node) -> Vec3 {
    Quat::from_array(node.rotation) * Vec3::NEG_Z
}

/// Where a child of a root node is, in the world.
fn placed(parent: &Node, child: &Node) -> Vec3 {
    Vec3::from_array(parent.translation)
        + Quat::from_array(parent.rotation)
            * (Vec3::from_array(parent.scale) * Vec3::from_array(child.translation))
}

fn near(got: Vec3, want: [f32; 3]) {
    assert!(got.abs_diff_eq(Vec3::from(want), 1e-5), "{got} is not {want:?}");
}

/// The square, and beside it Lens, a camera at (0, 1, 5) looking down -Z, 0.8 radians from foot to
/// head, clipping at a quarter and a hundred; under it Tip, a meter in front of it; and a clip,
/// Pan, turning Lens a quarter about Y in a second.
fn lensed(name: &str) -> std::path::PathBuf {
    let root = folder(name);
    let source = root.join("lens.gltf");
    write_gltf(&source, &[("Square", vec![Part { ..square() }])], false);

    let half = core::f32::consts::FRAC_1_SQRT_2;
    let floats: [f32; 10] = [0.0, 1.0, 0.0, 0.0, 0.0, 1.0, 0.0, half, 0.0, half];
    let bytes: Vec<u8> = floats.iter().flat_map(|float| float.to_le_bytes()).collect();
    let uri = format!(
        "data:application/octet-stream;base64,{}",
        base64::Engine::encode(&base64::engine::general_purpose::STANDARD, &bytes)
    );
    let mut document: serde_json::Value =
        serde_json::from_str(&std::fs::read_to_string(&source).unwrap()).unwrap();
    document["nodes"].as_array_mut().unwrap().extend([
        serde_json::json!({ "name": "Lens", "camera": 0, "translation": [0.0, 1.0, 5.0], "children": [2] }),
        serde_json::json!({ "name": "Tip", "translation": [0.0, 0.0, -1.0] }),
    ]);
    document["scenes"][0]["nodes"] = serde_json::json!([0, 1]);
    document["cameras"] = serde_json::json!([{ "type": "perspective",
        "perspective": { "yfov": 0.8, "znear": 0.25, "zfar": 100.0 } }]);
    document["buffers"]
        .as_array_mut()
        .unwrap()
        .push(serde_json::json!({ "byteLength": 40, "uri": uri }));
    let views = document["bufferViews"].as_array_mut().unwrap();
    views.push(serde_json::json!({ "buffer": 1, "byteOffset": 0, "byteLength": 8 }));
    views.push(serde_json::json!({ "buffer": 1, "byteOffset": 8, "byteLength": 32 }));
    let (times, turns) = (views.len() - 2, views.len() - 1);
    let accessors = document["accessors"].as_array_mut().unwrap();
    accessors.push(serde_json::json!({ "bufferView": times, "componentType": 5126, "count": 2,
        "type": "SCALAR", "min": [0.0], "max": [1.0] }));
    accessors.push(serde_json::json!({ "bufferView": turns, "componentType": 5126, "count": 2,
        "type": "VEC4" }));
    let (input, output) = (accessors.len() - 2, accessors.len() - 1);
    document["animations"] = serde_json::json!([{ "name": "Pan",
        "samplers": [{ "input": input, "output": output, "interpolation": "LINEAR" }],
        "channels": [{ "sampler": 0, "target": { "node": 1, "path": "rotation" } }] }]);
    std::fs::write(&source, document.to_string()).unwrap();
    source
}

fn import(source: &std::path::Path, settings: &ImportSettings) {
    crate::model::import(
        source,
        settings,
        &AnimationImport::default(),
        &source.with_extension("abymesh"),
    )
    .unwrap();
}

/// A glTF's camera is read with its field of view and its planes, and its node looks where it did;
/// at twice the size and turned about, its planes twice as far, and its node turned so that it
/// still looks where the turned model's camera did, its child where it was, and a clip's key of
/// it turned as its node is.
#[test]
fn a_gltfs_camera_looks_where_it_did_turned_and_scaled() {
    let source = lensed("cameras-gltf");
    import(&source, &ImportSettings::default());
    let plain = described(&source);
    let lens = node(&plain, "Lens");
    let camera = lens.camera.as_ref().expect("a camera");
    assert_eq!((camera.fov, camera.near, camera.far), (Some(0.8), 0.25, 100.0));
    near(looking(lens), [0.0, 0.0, -1.0]);
    near(placed(lens, node(&plain, "Tip")), [0.0, 1.0, 4.0]);

    let settings = ImportSettings {
        scale: 2.0f32.to_bits(),
        axes: ImportAxes::Convert as u32,
        ..Default::default()
    };
    import(&source, &settings);
    let turned = described(&source);
    let lens = node(&turned, "Lens");
    let camera = lens.camera.as_ref().unwrap();
    assert_eq!((camera.near, camera.far), (0.5, 200.0));
    near(Vec3::from_array(lens.translation), [0.0, 2.0, -10.0]);
    near(looking(lens), [0.0, 0.0, 1.0]);
    near(placed(lens, node(&turned, "Tip")), [0.0, 2.0, -8.0]);

    // Panned a quarter about Y, the file's camera looks along -X, which the half turn makes +X.
    let file = read_bytes(
        "test",
        &std::fs::read(animation_of(&source.with_extension("abymesh"))).unwrap(),
    )
    .unwrap();
    let pan = file.clips[0]
        .channels
        .iter()
        .find(|channel| channel.property == Property::Rotation)
        .unwrap();
    let [first, last] = pan.values.as_chunks::<4>().0 else { panic!("two keys") };
    near(Quat::from_array(*first) * Vec3::NEG_Z, [0.0, 0.0, 1.0]);
    near(Quat::from_array(*last) * Vec3::NEG_Z, [1.0, 0.0, 0.0]);

    let left_out = ImportSettings { import_cameras: 2, ..settings };
    import(&source, &left_out);
    assert!(node(&described(&source), "Lens").camera.is_none());
}

/// A file of a camera, Lens, at (0, 1, 5) in meters with +Y up, looking along the file's +X as an
/// FBX camera does, a 35 mm lens clipping at a half and two hundred, its film's size and its
/// aspect left unsaid, as a file saying little leaves them; and under it Ahead, a meter
/// along its +X, in front of it.
const LENS: &str = r#"; FBX 7.4.0 project file
FBXHeaderExtension:  {
	FBXHeaderVersion: 1003
	FBXVersion: 7400
}
GlobalSettings:  {
	Version: 1000
	Properties70:  {
		P: "UpAxis", "int", "Integer", "",1
		P: "UpAxisSign", "int", "Integer", "",1
		P: "FrontAxis", "int", "Integer", "",2
		P: "FrontAxisSign", "int", "Integer", "",1
		P: "CoordAxis", "int", "Integer", "",0
		P: "CoordAxisSign", "int", "Integer", "",1
		P: "UnitScaleFactor", "double", "Number", "",100
		P: "OriginalUnitScaleFactor", "double", "Number", "",100
	}
}
Objects:  {
	Geometry: 1000, "Geometry::Floor", "Mesh" {
		Vertices: *12 {
			a: 0,0,0,1,0,0,1,0,1,0,0,1
		}
		PolygonVertexIndex: *4 {
			a: 0,1,2,-4
		}
		GeometryVersion: 124
	}
	Model: 2000, "Model::Floor", "Mesh" {
		Version: 232
	}
	NodeAttribute: 3000, "NodeAttribute::Lens", "Camera" {
		Properties70:  {
			P: "FocalLength", "Number", "", "A",35
			P: "NearPlane", "double", "Number", "",0.5
			P: "FarPlane", "double", "Number", "",200
		}
		TypeFlags: "Camera"
		GeometryVersion: 124
	}
	Model: 3001, "Model::Lens", "Camera" {
		Version: 232
		Properties70:  {
			P: "Lcl Translation", "Lcl Translation", "", "A",0,1,5
		}
	}
	Model: 3002, "Model::Ahead", "Null" {
		Version: 232
		Properties70:  {
			P: "Lcl Translation", "Lcl Translation", "", "A",1,0,0
		}
	}
}
Connections:  {
	C: "OO",2000,0
	C: "OO",1000,2000
	C: "OO",3001,0
	C: "OO",3000,3001
	C: "OO",3002,3001
}
"#;

/// An FBX's camera, which looks along its node's +X, is on a node turned to look there down -Z,
/// its child where it was; turned about, still where the turned model's camera looks.
#[test]
fn an_fbxs_camera_looks_along_its_nodes_x() {
    let root = folder("cameras-fbx");
    let source = root.join("lens.fbx");
    std::fs::write(&source, LENS).unwrap();

    import(&source, &ImportSettings::default());
    let plain = described(&source);
    let lens = node(&plain, "Lens");
    let camera = lens.camera.as_ref().expect("a camera");
    assert!((camera.near - 0.5).abs() < 1e-5 && (camera.far - 200.0).abs() < 1e-3, "{camera:?}");
    let fov = camera.fov.expect("in perspective").to_degrees();
    assert!((20.0..60.0).contains(&fov), "a 35 mm lens: {fov}°");
    let film = 0.945f32 * 25.4;
    let thirty_fives = 2.0 * (film * 0.5 / 35.0f32).atan();
    assert!(fov > 0.0 && (camera.fov.unwrap() - thirty_fives).abs() < 0.2, "{fov}°");
    near(looking(lens), [1.0, 0.0, 0.0]);
    near(placed(lens, node(&plain, "Ahead")), [1.0, 1.0, 5.0]);

    import(&source, &ImportSettings { axes: ImportAxes::Convert as u32, ..Default::default() });
    let turned = described(&source);
    let lens = node(&turned, "Lens");
    near(looking(lens), [-1.0, 0.0, 0.0]);
    near(placed(lens, node(&turned, "Ahead")), [-1.0, 1.0, -5.0]);
}
