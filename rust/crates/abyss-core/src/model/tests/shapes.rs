//! A model's blend shapes, glTF's morph targets and FBX's blend shapes: imported with their names
//! and the weights the file starts them at, their changes turned, scaled and gathered as the
//! vertices are, written into the import and read back into Bevy's mesh; and left out when asked.

use bevy_math::Vec3;
use bevy_mesh::Mesh;

use super::super::scene::description_of;
use super::super::scene::{Description, ShapeEntry};
use super::super::{contents, fbx};
use super::{Part, folder, imported, square, welded_cube, write_gltf};
use crate::import::{ImportAxes, ImportNormals, ImportSettings, ImportShapeNormals};

/// The square with two morph targets: `thin`, which lifts its far corner a meter and turns its
/// normal, and `angle`, which moves its first corner along X; the mesh starting `thin` at a
/// quarter.
fn shaped_square() -> Part {
    let mut lift = vec![[0.0; 3]; 4];
    lift[2] = [0.0, 1.0, 0.0];
    let mut turn = vec![[0.0; 3]; 4];
    turn[2] = [0.5, 0.0, 0.0];
    let mut slide = vec![[0.0; 3]; 4];
    slide[0] = [0.25, 0.0, 0.0];
    Part {
        targets: vec![(lift, Some(turn)), (slide, None)],
        shape_names: vec!["thin", "angle"],
        weights: vec![0.25, 0.0],
        ..square()
    }
}

/// What an import wrote of its model beside `source`.
fn described(source: &std::path::Path) -> Description {
    let text = std::fs::read_to_string(description_of(&source.with_extension("abymesh"))).unwrap();
    Description::from_json(&text).unwrap()
}

/// Each blend shape's change at each vertex of a mesh read back, shape after shape.
fn changes(mesh: &Mesh) -> Vec<bevy_mesh::morph::MorphAttributes> {
    mesh.get_morph_targets().expect("blend shapes").to_vec()
}

fn near(got: Vec3, want: [f32; 3]) {
    assert!(got.abs_diff_eq(Vec3::from(want), 1e-5), "{got} is not {want:?}");
}

/// A glTF's morph targets are its mesh's blend shapes: named as its extras name them, starting at
/// the weights the mesh gives, each one's change at every vertex read back into Bevy's mesh, which
/// knows them by their names; the import counts them.
#[test]
fn a_gltfs_morph_targets_are_imported_with_their_names_and_weights() {
    let root = folder("shapes-gltf");
    let source = root.join("square.gltf");
    write_gltf(&source, &[("Square", vec![shaped_square()])], false);

    let (made, meshes) = imported(&source, &ImportSettings::default());
    assert_eq!(made.shapes, 2);
    assert_eq!(
        described(&source).meshes[0].shapes,
        [
            ShapeEntry { name: "thin".into(), weight: 0.25 },
            ShapeEntry { name: "angle".into(), weight: 0.0 }
        ]
    );

    let [(_, mesh)] = &meshes[..] else { panic!("one mesh") };
    assert_eq!(mesh.morph_target_names().unwrap(), ["thin", "angle"]);
    let changes = changes(mesh);
    assert_eq!(changes.len(), 2 * 4);
    near(changes[2].position, [0.0, 1.0, 0.0]);
    near(changes[2].normal, [0.5, 0.0, 0.0]);
    near(changes[4].position, [0.25, 0.0, 0.0]);
    near(changes[1].position, [0.0; 3]);

    let artifact = source.with_extension("abymesh");
    assert_eq!(contents(&artifact).unwrap().meshes[0].shapes, ["thin", "angle"]);
}

/// A morph target the mesh names not is named as its changes are, where they are, as some exporters
/// name it; and otherwise `Shape` and its place.
#[test]
fn a_shape_the_file_names_not_is_named_by_its_place() {
    let root = folder("shapes-unnamed");
    let source = root.join("square.gltf");
    write_gltf(
        &source,
        &[("Square", vec![Part { shape_names: Vec::new(), ..shaped_square() }])],
        false,
    );

    imported(&source, &ImportSettings::default());
    let names: Vec<String> =
        described(&source).meshes[0].shapes.iter().map(|shape| shape.name.clone()).collect();
    assert_eq!(names, ["Shape0", "Shape1"]);

    let mut document: serde_json::Value =
        serde_json::from_str(&std::fs::read_to_string(&source).unwrap()).unwrap();
    let changes =
        document["meshes"][0]["primitives"][0]["targets"][0]["POSITION"].as_u64().unwrap();
    document["accessors"][changes as usize]["name"] = "thin".into();
    std::fs::write(&source, document.to_string()).unwrap();
    imported(&source, &ImportSettings::default());
    let names: Vec<String> =
        described(&source).meshes[0].shapes.iter().map(|shape| shape.name.clone()).collect();
    assert_eq!(names, ["thin", "Shape1"]);
}

/// The Scale Factor moves a shape's vertices as far as it moves the mesh's, and the axes turn its
/// changes as they turn the mesh.
#[test]
fn the_scale_and_the_axes_turn_and_move_a_shapes_changes() {
    let root = folder("shapes-scaled");
    let source = root.join("square.gltf");
    write_gltf(&source, &[("Square", vec![shaped_square()])], false);

    let settings = ImportSettings {
        scale: 2.0f32.to_bits(),
        axes: ImportAxes::Convert as u32,
        ..Default::default()
    };
    let (_, meshes) = imported(&source, &settings);
    let changes = changes(&meshes[0].1);
    near(changes[2].position, [0.0, 2.0, 0.0]);
    near(changes[2].normal, [-0.5, 0.0, 0.0]);
    near(changes[4].position, [-0.5, 0.0, 0.0]);
}

/// Normals the import calculates split the mesh's vertices, and a shape's changes are gathered as
/// they are, each new vertex with its own; its turns of the normals are calculated with the mesh's:
/// none where nothing it moves touches, nor on the sides the corner moves along, and the top's turned.
#[test]
fn calculated_normals_gather_a_shapes_changes_with_their_vertices() {
    let root = folder("shapes-calculated");
    let source = root.join("cube.gltf");
    let mut lift = vec![[0.0; 3]; 8];
    lift[7] = [0.0, 1.0, 0.0];
    let cube = Part { targets: vec![(lift, None)], shape_names: vec!["corner"], ..welded_cube() };
    write_gltf(&source, &[("Cube", vec![cube])], false);

    let settings = ImportSettings {
        normals: ImportNormals::Calculate as u32,
        smoothing_angle: 61,
        ..Default::default()
    };
    let (_, meshes) = imported(&source, &settings);
    let mesh = &meshes[0].1;
    let vertices = mesh.count_vertices();
    assert!(vertices > 8, "the cube's corners split by its sharp edges");
    let changes = changes(mesh);
    assert_eq!(changes.len(), vertices);

    let positions = super::float3(mesh, Mesh::ATTRIBUTE_POSITION);
    for (position, change) in positions.iter().zip(&changes) {
        let lifted = *position == [1.0, 1.0, 1.0];
        near(change.position, if lifted { [0.0, 1.0, 0.0] } else { [0.0; 3] });
        if *position == [0.0, 0.0, 0.0] {
            near(change.normal, [0.0; 3]);
        }
    }
    let turned: Vec<Vec3> = positions
        .iter()
        .zip(&changes)
        .filter(|(position, _)| **position == [1.0, 1.0, 1.0])
        .map(|(_, change)| change.normal)
        .collect();
    assert_eq!(turned.len(), 3, "a corner for each side");
    assert_eq!(
        turned.iter().filter(|normal| normal.length() > 0.1).count(),
        1,
        "the top alone: {turned:?}"
    );
}

/// The square with two shapes lifting its far corner a meter: `thin`, whose turn of the corner's
/// normal the file gives, and `raise`, whose it does not.
fn raised_square() -> super::Part {
    let mut lift = vec![[0.0; 3]; 4];
    lift[2] = [0.0, 1.0, 0.0];
    let mut turn = vec![[0.0; 3]; 4];
    turn[2] = [0.5, 0.0, 0.0];
    super::Part {
        targets: vec![(lift.clone(), Some(turn)), (lift, None)],
        shape_names: vec!["thin", "raise"],
        weights: vec![0.0, 0.0],
        ..square()
    }
}

/// Blend Shape Normals: Import keeps the file's turns of the normals and calculates a shape's it
/// gives none of, from the faces the shape tilts, smoothed as the mesh's are; Calculate calculates
/// every shape's; None leaves every shape lit as the mesh is.
#[test]
fn blend_shape_normals_are_the_files_calculated_or_none() {
    let root = folder("shapes-normals");
    let source = root.join("square.gltf");
    write_gltf(&source, &[("Square", vec![raised_square()])], false);

    // Lifted to (1, 1, 1), the triangle (0, 2, 1) faces (0, 1, -1) and (0, 3, 2) faces (-1, 1, 0);
    // the far and the near corner, each in both, the two together, as alike as their corners are.
    let half = core::f32::consts::FRAC_1_SQRT_2;
    let both = Vec3::new(-1.0, 2.0, -1.0).normalize();
    let calculated = |changes: &[bevy_mesh::morph::MorphAttributes]| {
        near(changes[1].normal + Vec3::Y, [0.0, half, -half]);
        near(changes[3].normal + Vec3::Y, [-half, half, 0.0]);
        near(changes[2].normal + Vec3::Y, both.to_array());
        near(changes[0].normal + Vec3::Y, both.to_array());
    };

    let (_, meshes) = imported(&source, &ImportSettings::default());
    let shapes = changes(&meshes[0].1);
    near(shapes[2].normal, [0.5, 0.0, 0.0]);
    near(shapes[1].normal, [0.0; 3]);
    calculated(&shapes[4..]);

    let asked = |normals: ImportShapeNormals| ImportSettings {
        blend_shape_normals: normals as u32,
        ..Default::default()
    };
    let (_, meshes) = imported(&source, &asked(ImportShapeNormals::Calculate));
    let shapes = changes(&meshes[0].1);
    calculated(&shapes[..4]);
    calculated(&shapes[4..]);

    let (_, meshes) = imported(&source, &asked(ImportShapeNormals::None));
    assert!(changes(&meshes[0].1).iter().all(|change| change.normal == Vec3::ZERO));
}

/// Import Blend Shapes off, a model's meshes have none: in its description, its file and Bevy's mesh.
#[test]
fn blend_shapes_are_left_out_when_asked() {
    let root = folder("shapes-left-out");
    let source = root.join("square.gltf");
    write_gltf(&source, &[("Square", vec![shaped_square()])], false);

    let (made, meshes) =
        imported(&source, &ImportSettings { blend_shapes: 2, ..Default::default() });
    assert_eq!(made.shapes, 0);
    assert!(described(&source).meshes[0].shapes.is_empty());
    assert!(!meshes[0].1.has_morph_targets());
    assert!(contents(&source.with_extension("abymesh")).unwrap().meshes[0].shapes.is_empty());
}

/// An FBX's blend shape is a blend shape of its mesh, named as its channel is and starting at its
/// weight, its offset at the file's vertex moved into meters and turned up as the mesh is.
#[test]
fn an_fbxs_blend_shape_is_imported_as_its_channel_names_it() {
    let root = folder("shapes-fbx");
    let source = root.join("rig.fbx");
    std::fs::write(&source, super::fbx::RIG).unwrap();

    let read = fbx::read(&source, None).unwrap();
    assert_eq!(
        read.description.meshes[0].shapes,
        [ShapeEntry { name: "Raised".into(), weight: 0.0 }]
    );
    let shapes = &read.primitives[0].shapes;
    assert_eq!((shapes.count, shapes.changes.len()), (1, 4));
    near(shapes.changes[3].position, [0.0, 0.1, 0.0]);
    near(shapes.changes[0].position, [0.0; 3]);
}

/// The square of [`shaped_square`], its node's weights moved by a clip, Smile: both at none, then a
/// second in `thin` whole and `angle` at a half.
fn smiling(name: &str) -> std::path::PathBuf {
    let root = folder(name);
    let source = root.join("square.gltf");
    write_gltf(&source, &[("Square", vec![shaped_square()])], false);

    let floats: [f32; 6] = [0.0, 1.0, 0.0, 0.0, 1.0, 0.5];
    let bytes: Vec<u8> = floats.iter().flat_map(|float| float.to_le_bytes()).collect();
    let uri = format!(
        "data:application/octet-stream;base64,{}",
        base64::Engine::encode(&base64::engine::general_purpose::STANDARD, &bytes)
    );
    let mut document: serde_json::Value =
        serde_json::from_str(&std::fs::read_to_string(&source).unwrap()).unwrap();
    document["buffers"]
        .as_array_mut()
        .unwrap()
        .push(serde_json::json!({ "byteLength": 24, "uri": uri }));
    let views = document["bufferViews"].as_array_mut().unwrap();
    views.push(serde_json::json!({ "buffer": 1, "byteOffset": 0, "byteLength": 8 }));
    views.push(serde_json::json!({ "buffer": 1, "byteOffset": 8, "byteLength": 16 }));
    let (times, weights) = (views.len() - 2, views.len() - 1);
    let accessors = document["accessors"].as_array_mut().unwrap();
    accessors.push(serde_json::json!({ "bufferView": times, "componentType": 5126, "count": 2,
        "type": "SCALAR", "min": [0.0], "max": [1.0] }));
    accessors.push(serde_json::json!({ "bufferView": weights, "componentType": 5126, "count": 4,
        "type": "SCALAR" }));
    let (input, output) = (accessors.len() - 2, accessors.len() - 1);
    document["animations"] = serde_json::json!([{ "name": "Smile",
        "samplers": [{ "input": input, "output": output, "interpolation": "LINEAR" }],
        "channels": [{ "sampler": 0, "target": { "node": 0, "path": "weights" } }] }]);
    std::fs::write(&source, document.to_string()).unwrap();
    source
}

/// A clip moving a mesh's weights is a channel of them, a weight of each shape a key, written into
/// the import and read back, and played by Bevy as weights; with Import Blend Shapes off, it is
/// left out and counted.
#[test]
fn a_clip_of_a_meshs_weights_is_imported_and_played_as_weights() {
    use crate::model::animation::{AnimationImport, Property, animation_of, read_bytes};

    let source = smiling("shapes-clip");
    imported(&source, &ImportSettings::default());
    let artifact = source.with_extension("abymesh");
    let file = read_bytes("test", &std::fs::read(animation_of(&artifact)).unwrap()).unwrap();
    let [clip] = &file.clips[..] else { panic!("one clip") };
    let [channel] = &clip.channels[..] else { panic!("one channel") };
    assert_eq!((channel.property, channel.width()), (Property::Weights, 2));
    assert_eq!(
        (channel.times.as_slice(), channel.values.as_slice()),
        (&[0.0, 1.0][..], &[0.0, 0.0, 1.0, 0.5][..])
    );
    assert_eq!(clip.duration, 1.0);
    assert_eq!(clip.to_bevy().curves().len(), 1, "a curve of the node's weights");

    let relative = clip.relative();
    assert_eq!(relative.channels[0].values, [0.0, 0.0, 1.0, 0.5], "moved away from none");

    let off = smiling("shapes-clip-off");
    let settings = ImportSettings { blend_shapes: 2, ..Default::default() };
    crate::model::import(
        &off,
        &settings,
        &AnimationImport::default(),
        &off.with_extension("abymesh"),
    )
    .unwrap();
    assert_eq!(described(&off).morph_channels, 1);
}

/// `text` with the first `old` after `marker` made `new`.
fn after(text: &str, marker: &str, old: &str, new: &str) -> String {
    let at = text.find(marker).unwrap_or_else(|| panic!("{marker}"));
    let from = at + text[at..].find(old).unwrap_or_else(|| panic!("{old} after {marker}"));
    format!("{}{new}{}", &text[..from], &text[from + old.len()..])
}

/// [`super::fbx::RIG`] with in-betweens on its channel, Raised: a frame at 50 that is not half of
/// its full shape, raising the corner 8 cm where it raises it 10, and one at -100 lowering it 20
/// cm; its Deform Percent keyed from -100 to 100 over Raise.
fn rig_with_in_betweens() -> String {
    let shapes = "\tGeometry: 1002, \"Geometry::Lowered\", \"Shape\" {\n\t\tVersion: 100\n\t\tIndexes: *1 {\n\t\t\ta: 3\n\t\t}\n\t\tVertices: *3 {\n\t\t\ta: 0,0,-20\n\t\t}\n\t\tNormals: *3 {\n\t\t\ta: 0,0,0\n\t\t}\n\t}\n\tGeometry: 1003, \"Geometry::Half\", \"Shape\" {\n\t\tVersion: 100\n\t\tIndexes: *1 {\n\t\t\ta: 3\n\t\t}\n\t\tVertices: *3 {\n\t\t\ta: 0,0,8\n\t\t}\n\t\tNormals: *3 {\n\t\t\ta: 0,0,0\n\t\t}\n\t}\n\tModel: 2000, \"Model::Body\"";
    let rig = after(super::fbx::RIG, "Objects:", "\tModel: 2000, \"Model::Body\"", shapes);
    let rig = after(&rig, "\"SubDeformer::Raised\"", "FullWeights: *1 {", "FullWeights: *3 {");
    let rig = after(&rig, "\"SubDeformer::Raised\"", "a: 100", "a: -100,50,100");
    let rig = after(&rig, "AnimationCurve: 6007", "a: 0,100", "a: -100,100");
    after(
        &rig,
        "Connections:",
        "C: \"OO\",1001,5101",
        "C: \"OO\",1002,5101\n\tC: \"OO\",1003,5101\n\tC: \"OO\",1001,5101",
    )
}

/// An FBX shape's in-betweens, -1 among them, are drawn as the file draws them: its frames, ordered
/// out from 0 on each side, are each a target of the change from the frame before, named by the
/// shape and the frame's weight; the shape is one weight, which moves the corner straight between
/// frames and on past the last; and its clip's keys are its targets' weights, a key more where its
/// weight passes 0 and the frame at a half.
#[test]
fn an_fbxs_in_betweens_are_drawn_as_the_file_draws_them() {
    use crate::model::animation::{Property, animation_of, read_bytes};
    use crate::shapes::{FRAME, Targets};

    let root = folder("shapes-fbx-in-betweens");
    let source = root.join("rig.fbx");
    std::fs::write(&source, rig_with_in_betweens()).unwrap();

    let read = fbx::read(&source, None).unwrap();
    assert_eq!(
        read.description.meshes[0].shapes,
        [ShapeEntry { name: "Raised".into(), weight: 0.0 }]
    );
    assert_eq!(read.primitives[0].shapes.frames, [(0, 0.5), (0, 1.0), (0, -1.0)]);

    let (made, meshes) = imported(&source, &ImportSettings::default());
    assert_eq!(made.shapes, 1);
    let mesh = &meshes[0].1;
    let names = mesh.morph_target_names().unwrap();
    assert_eq!(
        names,
        [format!("Raised{FRAME}0.5"), format!("Raised{FRAME}1"), format!("Raised{FRAME}-1")]
    );
    let targets = Targets(names);
    assert_eq!(targets.names().collect::<Vec<_>>(), ["Raised"]);
    let listed: serde_json::Value =
        serde_json::from_str(&contents(&source.with_extension("abymesh")).unwrap().to_json())
            .unwrap();
    assert_eq!(
        listed["meshes"][0]["shapes"],
        serde_json::json!(["Raised"]),
        "one shape, listed once"
    );

    let changes = changes(mesh);
    let vertices = mesh.count_vertices();
    let corner = (0..vertices).find(|&vertex| changes[vertex].position != Vec3::ZERO).unwrap();
    let raised = |target: usize| changes[target * vertices + corner].position;
    near(raised(0), [0.0, 0.08, 0.0]);
    near(raised(1), [0.0, 0.02, 0.0]);
    near(raised(2), [0.0, -0.2, 0.0]);
    for (weight, height) in [
        (0.25, 0.04),
        (0.5, 0.08),
        (0.75, 0.09),
        (1.0, 0.1),
        (1.5, 0.12),
        (-0.5, -0.1),
        (-1.0, -0.2),
        (-1.5, -0.3),
    ] {
        let moved: f32 = targets
            .spread(&[weight])
            .iter()
            .enumerate()
            .map(|(target, by)| by * raised(target).y)
            .sum();
        assert!((moved - height).abs() < 1e-5, "at {weight}: {moved}, not {height}");
    }

    let file = read_bytes(
        "test",
        &std::fs::read(animation_of(&source.with_extension("abymesh"))).unwrap(),
    )
    .unwrap();
    let clip = file.clips.iter().find(|clip| clip.name == "Raise").unwrap();
    let [channel] = &clip.channels[..] else { panic!("Raised's weights") };
    assert_eq!((channel.property, channel.width()), (Property::Weights, 3));
    assert_eq!(channel.times, [0.0, 0.5, 0.75, 1.0]);
    assert_eq!(channel.values, [0.0, 0.0, 1.0, 0.0, 0.0, 0.0, 1.0, 0.0, 0.0, 1.0, 1.0, 0.0]);
}
