//! A model imported into the project's cache: what the importer makes of a glTF file, the file it
//! writes and reads back; and a world reading meshes out of the import in place of the source.

use std::path::{Path, PathBuf};

use bevy_asset::Assets;
use bevy_mesh::{Indices, Mesh, PrimitiveTopology, VertexAttributeValues};

use super::file::Stream;
use super::{ImportedModel, contents, import, read_meshes};
use crate::asset::AssetState;
use crate::error::AbyssError;
use crate::import::{ImportAxes, ImportIndexFormat, ImportNormals, ImportSettings, ImportTangents};
use crate::world::{AbyssWorld, WorldSetup};

mod animation;
mod cameras;
mod cut;
mod fbx;
mod packed;
mod root_motion;
mod scene;
mod shapes;

/// The sample's pyramid, as the engine's other tests keep it.
const PYRAMID: &[u8] = include_bytes!("../../../../../assets/models/pyramid.gltf");

/// A folder of its own for one test, empty.
fn folder(name: &str) -> PathBuf {
    let root = std::env::temp_dir().join(format!("abyss-model-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(&root).expect("a temp directory");
    root
}

/// One primitive of a glTF file a test writes.
#[derive(Clone, Default)]
struct Part {
    positions: Vec<[f32; 3]>,
    normals: Option<Vec<[f32; 3]>>,
    uvs: Option<Vec<[f32; 2]>>,
    tangents: Option<Vec<[f32; 4]>>,
    /// Its first set of vertex colors, `COLOR_0`.
    colors: Option<Colors>,
    indices: Option<Vec<u32>>,
    /// Its indices four bytes each in the file rather than two.
    wide: bool,
    /// Its morph targets: each one's move of every vertex, and its turn of every normal or none.
    targets: Vec<Target>,
    /// What its mesh names its morph targets, in its extras' `targetNames`, and the weights its
    /// mesh starts them at: the first part's say its mesh's.
    shape_names: Vec<&'static str>,
    weights: Vec<f32>,
}

/// A primitive's vertex colors, as its file keeps them.
#[derive(Clone)]
enum Colors {
    /// Four floats a color.
    Floats(Vec<[f32; 4]>),
    /// Four bytes a color, each a fraction of 255.
    Bytes(Vec<[u8; 4]>),
    /// Three bytes a color, with no alpha: each padded to four in the file, as glTF starts every
    /// element of a vertex attribute on a multiple of four bytes.
    Rgb(Vec<[u8; 3]>),
}

/// A morph target: its move of every vertex, and its turn of every normal or none.
type Target = (Vec<[f32; 3]>, Option<Vec<[f32; 3]>>);

/// Writes a glTF file of `meshes`, each named and made of its parts, its one buffer as base64 in
/// the file or, `beside`, a `.bin` file next to it.
fn write_gltf(path: &Path, meshes: &[(&str, Vec<Part>)], beside: bool) {
    let mut buffer: Vec<u8> = Vec::new();
    let mut views = Vec::new();
    let mut accessors = Vec::new();
    let mut gltf_meshes = Vec::new();
    // The views whose elements are four bytes apart, more than each one's size.
    let mut padded = Vec::new();

    let mut view = |buffer: &mut Vec<u8>, bytes: &[u8]| {
        while !buffer.len().is_multiple_of(4) {
            buffer.push(0);
        }
        views.push(serde_json::json!({ "buffer": 0, "byteOffset": buffer.len(), "byteLength": bytes.len() }));
        buffer.extend_from_slice(bytes);
        views.len() - 1
    };

    for (name, parts) in meshes {
        let mut primitives = Vec::new();
        for part in parts {
            let mut attributes = serde_json::Map::new();
            let (min, max) = super::file::bounds(&part.positions);
            let at = view(&mut buffer, bytemuck::cast_slice(&part.positions));
            accessors.push(serde_json::json!({
                "bufferView": at, "componentType": 5126, "count": part.positions.len(), "type": "VEC3",
                "min": min, "max": max,
            }));
            attributes.insert("POSITION".into(), (accessors.len() - 1).into());

            if let Some(normals) = &part.normals {
                let at = view(&mut buffer, bytemuck::cast_slice(normals));
                accessors.push(serde_json::json!({
                    "bufferView": at, "componentType": 5126, "count": normals.len(), "type": "VEC3",
                }));
                attributes.insert("NORMAL".into(), (accessors.len() - 1).into());
            }
            if let Some(uvs) = &part.uvs {
                let at = view(&mut buffer, bytemuck::cast_slice(uvs));
                accessors.push(serde_json::json!({
                    "bufferView": at, "componentType": 5126, "count": uvs.len(), "type": "VEC2",
                }));
                attributes.insert("TEXCOORD_0".into(), (accessors.len() - 1).into());
            }
            if let Some(tangents) = &part.tangents {
                let at = view(&mut buffer, bytemuck::cast_slice(tangents));
                accessors.push(serde_json::json!({
                    "bufferView": at, "componentType": 5126, "count": tangents.len(), "type": "VEC4",
                }));
                attributes.insert("TANGENT".into(), (accessors.len() - 1).into());
            }
            if let Some(colors) = &part.colors {
                let (bytes, count, kind): (Vec<u8>, usize, &str) = match colors {
                    Colors::Floats(colors) => {
                        (bytemuck::cast_slice(colors).to_vec(), colors.len(), "VEC4")
                    }
                    Colors::Bytes(colors) => (colors.as_flattened().to_vec(), colors.len(), "VEC4"),
                    Colors::Rgb(colors) => (
                        colors.iter().flat_map(|&[r, g, b]| [r, g, b, 0]).collect(),
                        colors.len(),
                        "VEC3",
                    ),
                };
                let at = view(&mut buffer, &bytes);
                let mut accessor = serde_json::json!({
                    "bufferView": at, "componentType": 5126, "count": count, "type": kind,
                });
                if !matches!(colors, Colors::Floats(_)) {
                    accessor["componentType"] = 5121.into();
                    accessor["normalized"] = true.into();
                }
                if matches!(colors, Colors::Rgb(_)) {
                    padded.push(at);
                }
                accessors.push(accessor);
                attributes.insert("COLOR_0".into(), (accessors.len() - 1).into());
            }

            let mut primitive = serde_json::json!({ "attributes": attributes });
            if !part.targets.is_empty() {
                let mut targets = Vec::new();
                for (moves, turns) in &part.targets {
                    let mut target = serde_json::Map::new();
                    let at = view(&mut buffer, bytemuck::cast_slice(moves));
                    let (min, max) = super::file::bounds(moves);
                    accessors.push(serde_json::json!({
                        "bufferView": at, "componentType": 5126, "count": moves.len(), "type": "VEC3",
                        "min": min, "max": max,
                    }));
                    target.insert("POSITION".into(), (accessors.len() - 1).into());
                    if let Some(turns) = turns {
                        let at = view(&mut buffer, bytemuck::cast_slice(turns));
                        accessors.push(serde_json::json!({
                            "bufferView": at, "componentType": 5126, "count": turns.len(), "type": "VEC3",
                        }));
                        target.insert("NORMAL".into(), (accessors.len() - 1).into());
                    }
                    targets.push(serde_json::Value::Object(target));
                }
                primitive["targets"] = targets.into();
            }
            if let Some(indices) = &part.indices {
                let (bytes, component): (Vec<u8>, u32) = if part.wide {
                    (bytemuck::cast_slice(indices).to_vec(), 5125)
                } else {
                    let narrow: Vec<u16> = indices.iter().map(|&index| index as u16).collect();
                    (bytemuck::cast_slice(&narrow).to_vec(), 5123)
                };
                let at = view(&mut buffer, &bytes);
                accessors.push(serde_json::json!({
                    "bufferView": at, "componentType": component, "count": indices.len(), "type": "SCALAR",
                }));
                primitive["indices"] = (accessors.len() - 1).into();
            }
            primitives.push(primitive);
        }
        let mut mesh = serde_json::json!({ "name": name, "primitives": primitives });
        if let Some(first) = parts.first() {
            if !first.shape_names.is_empty() {
                mesh["extras"] = serde_json::json!({ "targetNames": first.shape_names });
            }
            if !first.weights.is_empty() {
                mesh["weights"] = first.weights.clone().into();
            }
        }
        gltf_meshes.push(mesh);
    }
    for at in padded {
        views[at]["byteStride"] = 4.into();
    }

    let uri = if beside {
        let bin = path.with_extension("bin");
        std::fs::write(&bin, &buffer).unwrap();
        bin.file_name().unwrap().to_str().unwrap().to_owned()
    } else {
        format!(
            "data:application/octet-stream;base64,{}",
            base64::Engine::encode(&base64::engine::general_purpose::STANDARD, &buffer)
        )
    };

    let nodes: Vec<_> = (0..meshes.len()).map(|mesh| serde_json::json!({ "mesh": mesh })).collect();
    let document = serde_json::json!({
        "asset": { "version": "2.0" },
        "scene": 0,
        "scenes": [{ "nodes": (0..meshes.len()).collect::<Vec<_>>() }],
        "nodes": nodes,
        "meshes": gltf_meshes,
        "accessors": accessors,
        "bufferViews": views,
        "buffers": [{ "byteLength": buffer.len(), "uri": uri }],
    });
    std::fs::create_dir_all(path.parent().unwrap()).unwrap();
    std::fs::write(path, serde_json::to_vec_pretty(&document).unwrap()).unwrap();
}

/// Two triangles making a square on the floor, one up, its corners shared and its texture
/// coordinates across it.
fn square() -> Part {
    Part {
        positions: vec![[0.0, 0.0, 0.0], [1.0, 0.0, 0.0], [1.0, 0.0, 1.0], [0.0, 0.0, 1.0]],
        normals: Some(vec![[0.0, 1.0, 0.0]; 4]),
        uvs: Some(vec![[0.0, 0.0], [1.0, 0.0], [1.0, 1.0], [0.0, 1.0]]),
        indices: Some(vec![0, 2, 1, 0, 3, 2]),
        ..Default::default()
    }
}

/// A unit cube with its eight corners shared by its twelve triangles, wound to face out, with no
/// normals: what a modeler's welded cube is.
fn welded_cube() -> Part {
    let positions = (0..8)
        .map(|corner| [(corner & 1) as f32, ((corner >> 1) & 1) as f32, ((corner >> 2) & 1) as f32])
        .collect();
    #[rustfmt::skip]
    let indices = vec![
        0, 2, 1, 1, 2, 3, // -Z
        4, 5, 6, 5, 7, 6, // +Z
        0, 1, 4, 1, 5, 4, // -Y
        2, 6, 3, 3, 6, 7, // +Y
        0, 4, 2, 2, 4, 6, // -X
        1, 3, 5, 3, 7, 5, // +X
    ];
    Part {
        positions,
        uvs: Some((0..8).map(|corner| [(corner & 1) as f32, ((corner >> 1) & 1) as f32]).collect()),
        indices: Some(indices),
        ..Default::default()
    }
}

/// Imports `source` with `settings` into a file beside it, and reads back every mesh it made.
fn imported(source: &Path, settings: &ImportSettings) -> (ImportedModel, Vec<(String, Mesh)>) {
    let artifact = source.with_extension("abymesh");
    let made =
        import(source, settings, &crate::model::animation::AnimationImport::default(), &artifact)
            .unwrap();
    let labels: Vec<String> =
        contents(&artifact).unwrap().meshes.into_iter().map(|row| row.label).collect();
    let meshes = read_meshes(&artifact, &labels)
        .unwrap()
        .into_iter()
        .map(|(label, mesh)| (label, mesh.unwrap()))
        .collect();
    (made, meshes)
}

fn float3(mesh: &Mesh, attribute: bevy_mesh::MeshVertexAttribute) -> Vec<[f32; 3]> {
    match mesh.attribute(attribute) {
        Some(VertexAttributeValues::Float32x3(values)) => values.clone(),
        other => panic!("{} as three floats, not {other:?}", attribute.name),
    }
}

fn float4(mesh: &Mesh, attribute: bevy_mesh::MeshVertexAttribute) -> Vec<[f32; 4]> {
    match mesh.attribute(attribute) {
        Some(VertexAttributeValues::Float32x4(values)) => values.clone(),
        other => panic!("{} as four floats, not {other:?}", attribute.name),
    }
}

fn bytes4(mesh: &Mesh, attribute: bevy_mesh::MeshVertexAttribute) -> Vec<[u8; 4]> {
    match mesh.attribute(attribute) {
        Some(VertexAttributeValues::Unorm8x4(values)) => values.clone(),
        other => panic!("{} as four bytes, not {other:?}", attribute.name),
    }
}

fn indices(mesh: &Mesh) -> Vec<u32> {
    mesh.indices().expect("indices").iter().map(|index| index as u32).collect()
}

/// The sample's pyramid imports as the meshes Bevy's glTF loader makes of it - every position,
/// normal, texture coordinate and index the same - with tangents added, and indices two bytes
/// each. The loader, which the engine does not install, is installed for this.
#[test]
fn the_pyramid_imports_as_bevy_s_loader_reads_it() {
    let root = folder("pyramid");
    std::fs::create_dir_all(root.join("assets/models")).unwrap();
    std::fs::write(root.join("assets/models/pyramid.gltf"), PYRAMID).unwrap();

    let (made, meshes) =
        imported(&root.join("assets/models/pyramid.gltf"), &ImportSettings::default());
    assert_eq!(made.meshes, 1);
    assert_eq!((made.vertices, made.triangles, made.without_tangents), (18, 6, 0));
    let (label, import) = &meshes[0];
    assert_eq!(label, "Mesh0/Primitive0");

    let mut world =
        AbyssWorld::with(&WorldSetup::assets(Some(root.join("assets").to_str().unwrap()))).unwrap();
    {
        use bevy_asset::AssetApp;
        // The loader builds a file's scenes whatever is asked of it, and fails without their type.
        let app = world.app_mut().unwrap();
        app.init_asset::<bevy_world_serialization::WorldAsset>();
        app.add_plugins(bevy_gltf::GltfPlugin::default());
    }
    let server = world.bevy_world().resource::<bevy_asset::AssetServer>().clone();
    let source: bevy_asset::Handle<Mesh> = server.load("models/pyramid.gltf#Mesh0/Primitive0");
    until(&mut world, |world| world.bevy_world().resource::<Assets<Mesh>>().contains(&source));
    let loaded = world.bevy_world().resource::<Assets<Mesh>>().get(&source).unwrap().clone();

    for attribute in [Mesh::ATTRIBUTE_POSITION, Mesh::ATTRIBUTE_NORMAL] {
        assert_eq!(float3(import, attribute), float3(&loaded, attribute), "{}", attribute.name);
    }
    assert_eq!(import.attribute(Mesh::ATTRIBUTE_UV_0), loaded.attribute(Mesh::ATTRIBUTE_UV_0));
    assert_eq!(indices(import), indices(&loaded));
    assert!(matches!(import.indices(), Some(Indices::U16(_))));
    assert!(import.attribute(Mesh::ATTRIBUTE_TANGENT).is_some(), "tangents, by default");
    assert!(loaded.attribute(Mesh::ATTRIBUTE_TANGENT).is_none(), "which Bevy's loader leaves out");

    // Its corners and triangles read straight out of the import, as a package bakes them.
    let artifact = root.join("assets/models/pyramid.abymesh");
    let geometry = crate::model::geometry_of(&artifact, "Mesh0/Primitive0").unwrap().unwrap();
    assert_eq!(geometry.positions, float3(import, Mesh::ATTRIBUTE_POSITION));
    assert_eq!(geometry.indices, indices(import));
    assert!(crate::model::geometry_of(&artifact, "Mesh9/Primitive0").is_err());
}

/// Every primitive of every mesh is imported, labeled as Bevy's loader labels it and named as
/// the file names its mesh; the file's tables say what each holds without its data being read.
#[test]
fn every_primitive_is_imported_under_the_loader_s_label() {
    let root = folder("many");
    let source = root.join("kit.gltf");
    let lifted = Part {
        positions: square().positions.iter().map(|p| [p[0], p[1] + 2.0, p[2]]).collect(),
        ..square()
    };
    write_gltf(&source, &[("Floor", vec![square()]), ("Shelf", vec![square(), lifted])], false);

    let (made, meshes) = imported(&source, &ImportSettings::default());
    assert_eq!((made.meshes, made.vertices, made.triangles), (3, 12, 6));
    let labels: Vec<&str> = meshes.iter().map(|(label, _)| label.as_str()).collect();
    assert_eq!(labels, ["Mesh0/Primitive0", "Mesh1/Primitive0", "Mesh1/Primitive1"]);

    let rows = contents(&source.with_extension("abymesh")).unwrap().meshes;
    let names: Vec<&str> = rows.iter().map(|row| row.name.as_str()).collect();
    assert_eq!(names, ["Floor", "Shelf", "Shelf"]);
    let shelf = &rows[2];
    assert_eq!((shelf.vertices, shelf.indices, shelf.index_bytes), (4, 6, 2));
    assert_eq!(shelf.topology, PrimitiveTopology::TriangleList);
    assert_eq!((shelf.min, shelf.max), ([0.0, 2.0, 0.0], [1.0, 2.0, 1.0]));
    let streams: Vec<Stream> = shelf.streams.iter().map(|stream| stream.stream).collect();
    assert_eq!(streams, [Stream::Position, Stream::Normal, Stream::Uv0, Stream::Tangent]);
    assert_eq!(shelf.bytes(), 4 * (12 + 12 + 8 + 16) + 6 * 2);
    assert_eq!(made.bytes, rows.iter().map(super::Row::bytes).sum::<u64>());
}

/// A buffer in a file beside the glTF is read as Bevy's loader reads one.
#[test]
fn a_buffer_beside_the_file_is_read() {
    let root = folder("beside");
    let source = root.join("floor.gltf");
    write_gltf(&source, &[("Floor", vec![square()])], true);
    assert!(root.join("floor.bin").exists());

    let (_, meshes) = imported(&source, &ImportSettings::default());
    assert_eq!(float3(&meshes[0].1, Mesh::ATTRIBUTE_POSITION), square().positions);
}

/// Colors a file keeps as bytes are imported as bytes, each as the file has it and with an alpha
/// of 255 where it has none, and read back so out of the import; colors it keeps as floats stay
/// floats.
#[test]
fn colors_kept_as_bytes_stay_bytes() {
    let root = folder("byte-colors");
    let source = root.join("painted.gltf");
    let bytes = vec![[255, 128, 0, 255], [0, 64, 255, 128], [10, 20, 30, 40], [1, 2, 3, 4]];
    let rgb = vec![[255, 128, 0], [0, 64, 255], [10, 20, 30], [1, 2, 3]];
    let floats = vec![[1.0, 0.5, 0.25, 1.0], [0.0, 1.0, 0.0, 0.5], [0.1; 4], [0.9; 4]];
    let painted = |colors| Part { colors: Some(colors), ..square() };
    write_gltf(
        &source,
        &[(
            "Painted",
            vec![
                painted(Colors::Bytes(bytes.clone())),
                painted(Colors::Rgb(rgb)),
                painted(Colors::Floats(floats.clone())),
            ],
        )],
        false,
    );

    let (_, meshes) = imported(&source, &ImportSettings::default());
    assert_eq!(bytes4(&meshes[0].1, Mesh::ATTRIBUTE_COLOR), bytes);
    assert_eq!(
        bytes4(&meshes[1].1, Mesh::ATTRIBUTE_COLOR),
        [[255, 128, 0, 255], [0, 64, 255, 255], [10, 20, 30, 255], [1, 2, 3, 255]]
    );
    assert_eq!(float4(&meshes[2].1, Mesh::ATTRIBUTE_COLOR), floats);
}

/// The Scale Factor multiplies every position, and converting the axes turns them as Bevy's
/// loader turns them, -X and -Z, its normals with them.
#[test]
fn the_scale_factor_and_the_axes_reshape_the_positions() {
    let root = folder("scale");
    let source = root.join("floor.gltf");
    write_gltf(&source, &[("Floor", vec![square()])], false);

    let settings = ImportSettings {
        scale: 2.5f32.to_bits(),
        axes: ImportAxes::Convert as u32,
        ..Default::default()
    };
    let (_, meshes) = imported(&source, &settings);
    let wanted: Vec<[f32; 3]> =
        square().positions.iter().map(|p| [-p[0] * 2.5, p[1] * 2.5, -p[2] * 2.5]).collect();
    assert_eq!(float3(&meshes[0].1, Mesh::ATTRIBUTE_POSITION), wanted);
    assert_eq!(float3(&meshes[0].1, Mesh::ATTRIBUTE_NORMAL), vec![[0.0, 1.0, 0.0]; 4]);
}

/// The normals and tangents a file gives are turned with its positions, -X and -Z, as Bevy's loader
/// turns them, a mirrored tangent's handedness kept; left as they are where the axes are kept.
#[test]
fn the_axes_turn_a_files_normals_and_tangents_too() {
    let root = folder("turned-normals");
    let source = root.join("slanted.gltf");
    let slanted = Part {
        normals: Some(vec![[0.6, 0.0, 0.8]; 4]),
        tangents: Some(vec![[0.8, 0.0, -0.6, -1.0]; 4]),
        ..square()
    };
    write_gltf(&source, &[("Slanted", vec![slanted])], false);

    let turned = imported(
        &source,
        &ImportSettings { axes: ImportAxes::Convert as u32, ..Default::default() },
    )
    .1;
    assert_eq!(float3(&turned[0].1, Mesh::ATTRIBUTE_NORMAL), vec![[-0.6, 0.0, -0.8]; 4]);
    assert_eq!(float4(&turned[0].1, Mesh::ATTRIBUTE_TANGENT), vec![[-0.8, 0.0, 0.6, -1.0]; 4]);

    let kept = imported(
        &source,
        &ImportSettings { axes: ImportAxes::AsFile as u32, ..Default::default() },
    )
    .1;
    assert_eq!(float3(&kept[0].1, Mesh::ATTRIBUTE_NORMAL), vec![[0.6, 0.0, 0.8]; 4]);
    assert_eq!(float4(&kept[0].1, Mesh::ATTRIBUTE_TANGENT), vec![[0.8, 0.0, -0.6, -1.0]; 4]);
}

/// Normals calculated at the default 60 degrees leave a welded cube's edges sharp - each corner split into
/// one vertex a face, facing along an axis - and at 180 degrees smooth it round: one vertex a corner,
/// facing out along its diagonal. Every vertex keeps what the file gave it.
#[test]
fn calculated_normals_are_sharp_past_the_smoothing_angle() {
    let root = folder("cube");
    let source = root.join("cube.gltf");
    write_gltf(&source, &[("Cube", vec![welded_cube()])], false);

    let calculate = |angle: u32| ImportSettings {
        normals: ImportNormals::Calculate as u32,
        smoothing_angle: angle + 1,
        ..Default::default()
    };

    let (sharp, meshes) = imported(&source, &calculate(60));
    let cube = &meshes[0].1;
    assert_eq!(sharp.vertices, 24, "three faces meet at each corner, each its own");
    let positions = float3(cube, Mesh::ATTRIBUTE_POSITION);
    for (normal, position) in float3(cube, Mesh::ATTRIBUTE_NORMAL).iter().zip(&positions) {
        let axes = normal.iter().filter(|value| value.abs() > 0.999).count();
        assert_eq!(axes, 1, "{normal:?} faces along an axis");
        let axis = normal.iter().position(|value| value.abs() > 0.999).unwrap();
        let side = if normal[axis] > 0.0 { 1.0 } else { 0.0 };
        assert_eq!(position[axis], side, "{normal:?} faces out of the face {position:?} is on");
    }

    let (round, meshes) = imported(&source, &calculate(180));
    let cube = &meshes[0].1;
    assert_eq!(round.vertices, 8, "every face smoothed with every other at a corner");
    let positions = float3(cube, Mesh::ATTRIBUTE_POSITION);
    for (normal, position) in float3(cube, Mesh::ATTRIBUTE_NORMAL).iter().zip(&positions) {
        for axis in 0..3 {
            let out = if position[axis] > 0.5 { 1.0 } else { -1.0 };
            assert!((normal[axis] - out / 3f32.sqrt()).abs() < 1e-5, "{normal:?} at {position:?}");
        }
    }
    assert_eq!(cube.attribute(Mesh::ATTRIBUTE_UV_0).unwrap().len(), 8, "the file's own kept");
}

/// Two faces meeting across a seam the file split, folded by less than the angle, are smoothed
/// together across it; folded by more, each keeps its own.
#[test]
fn a_seam_the_file_split_is_smoothed_across_when_it_is_flat_enough() {
    let fold = |rise: f32| Part {
        // Two triangles sharing the edge from (0,0,0) to (0,0,1), each with its own copies of it.
        positions: vec![
            [0.0, 0.0, 0.0],
            [0.0, 0.0, 1.0],
            [-1.0, 0.0, 0.0],
            // The second copy of the corner written with the other zero IEEE has, which is one place.
            [-0.0, 0.0, 0.0],
            [1.0, rise, 0.0],
            [0.0, 0.0, 1.0],
        ],
        uvs: Some(vec![[0.0, 0.0]; 6]),
        indices: Some(vec![0, 1, 2, 3, 4, 5]),
        ..Default::default()
    };
    let calculate =
        ImportSettings { normals: ImportNormals::Calculate as u32, ..Default::default() };

    let root = folder("seam");
    let gentle = root.join("gentle.gltf");
    write_gltf(&gentle, &[("Fold", vec![fold(0.2)])], false);
    let (made, meshes) = imported(&gentle, &calculate);
    assert_eq!(made.vertices, 6, "nothing the file split is merged");
    let normals = float3(&meshes[0].1, Mesh::ATTRIBUTE_NORMAL);
    assert_eq!(normals[0], normals[3], "the seam's two copies of a corner agree");
    assert_ne!(normals[0], normals[2], "and lean from either face's own");

    let steep = root.join("steep.gltf");
    write_gltf(&steep, &[("Fold", vec![fold(3.0)])], false);
    let (_, meshes) = imported(&steep, &calculate);
    let normals = float3(&meshes[0].1, Mesh::ATTRIBUTE_NORMAL);
    assert_eq!(normals[0], normals[2], "each face keeps its own past the angle");
    assert_ne!(normals[0], normals[3]);
}

/// A mesh the file gave no normals has them calculated even when they are to be imported; and is given
/// tangents, from its texture coordinates.
#[test]
fn a_mesh_with_no_normals_has_them_calculated_and_its_tangents_made() {
    let root = folder("bare");
    let source = root.join("bare.gltf");
    write_gltf(&source, &[("Bare", vec![Part { normals: None, ..square() }])], false);

    let (made, meshes) = imported(&source, &ImportSettings::default());
    assert_eq!(made.without_tangents, 0);
    assert_eq!(float3(&meshes[0].1, Mesh::ATTRIBUTE_NORMAL), vec![[0.0, 1.0, 0.0]; 4]);
    assert!(meshes[0].1.attribute(Mesh::ATTRIBUTE_TANGENT).is_some());
}

/// A file's own tangents are kept with its own normals, and made again with normals calculated:
/// against normals worked out here they would be wrong.
#[test]
fn a_file_s_tangents_go_with_its_normals() {
    let root = folder("file-tangents");
    let source = root.join("floor.gltf");
    let odd = [0.0, 0.0, 1.0, -1.0];
    write_gltf(
        &source,
        &[("Floor", vec![Part { tangents: Some(vec![odd; 4]), ..square() }])],
        false,
    );

    let (_, meshes) = imported(&source, &ImportSettings::default());
    assert_eq!(float4(&meshes[0].1, Mesh::ATTRIBUTE_TANGENT), vec![odd; 4], "the file's own");

    let calculate =
        ImportSettings { normals: ImportNormals::Calculate as u32, ..Default::default() };
    let (_, meshes) = imported(&source, &calculate);
    let made = float4(&meshes[0].1, Mesh::ATTRIBUTE_TANGENT);
    assert!((made[0][0] - 1.0).abs() < 1e-5, "along U, made again: {made:?}");
}

/// A mesh with no texture coordinates cannot have MikkTSpace's tangents, and the import counts it.
#[test]
fn a_mesh_with_no_texture_coordinates_is_counted_without_tangents() {
    let root = folder("no-uvs");
    let source = root.join("plain.gltf");
    write_gltf(&source, &[("Plain", vec![Part { uvs: None, ..square() }])], false);

    let (made, meshes) = imported(&source, &ImportSettings::default());
    assert_eq!(made.without_tangents, 1);
    assert!(meshes[0].1.attribute(Mesh::ATTRIBUTE_TANGENT).is_none());
}

/// Normals left out take tangents with them; tangents left out leave the normals.
#[test]
fn normals_and_tangents_are_left_out_when_asked() {
    let root = folder("left-out");
    let source = root.join("floor.gltf");
    write_gltf(&source, &[("Floor", vec![square()])], false);

    let none = ImportSettings { normals: ImportNormals::None as u32, ..Default::default() };
    let (made, meshes) = imported(&source, &none);
    assert!(meshes[0].1.attribute(Mesh::ATTRIBUTE_NORMAL).is_none());
    assert!(meshes[0].1.attribute(Mesh::ATTRIBUTE_TANGENT).is_none());
    assert_eq!(made.without_tangents, 0, "none were asked for");

    let none = ImportSettings { tangents: ImportTangents::None as u32, ..Default::default() };
    let (_, meshes) = imported(&source, &none);
    assert!(meshes[0].1.attribute(Mesh::ATTRIBUTE_NORMAL).is_some());
    assert!(meshes[0].1.attribute(Mesh::ATTRIBUTE_TANGENT).is_none());
}

/// Indices are two bytes each where they fit, whatever the file used, and four where they do not
/// or where four are asked for.
#[test]
fn indices_are_as_wide_as_the_index_format_says() {
    let root = folder("indices");
    let small = root.join("small.gltf");
    write_gltf(&small, &[("Floor", vec![Part { wide: true, ..square() }])], false);

    let (_, meshes) = imported(&small, &ImportSettings::default());
    assert!(matches!(meshes[0].1.indices(), Some(Indices::U16(_))), "narrowed from the file's");

    let four =
        ImportSettings { index_format: ImportIndexFormat::UInt32 as u32, ..Default::default() };
    let (_, meshes) = imported(&small, &four);
    assert!(matches!(meshes[0].1.indices(), Some(Indices::U32(_))));
    assert_eq!(indices(&meshes[0].1), square().indices.unwrap());

    // 70,002 vertices are more than two bytes can name: four, even asked for two.
    let count = 70_002u32;
    let strip = Part {
        positions: (0..count).map(|at| [(at / 2) as f32, 0.0, (at % 2) as f32]).collect(),
        uvs: Some((0..count).map(|at| [(at / 2) as f32, (at % 2) as f32]).collect()),
        normals: Some(vec![[0.0, 1.0, 0.0]; count as usize]),
        tangents: None,
        indices: Some(
            (0..count - 2)
                .flat_map(
                    |at| if at % 2 == 0 { [at, at + 1, at + 2] } else { [at, at + 2, at + 1] },
                )
                .collect(),
        ),
        wide: true,
        ..Default::default()
    };
    let big = root.join("big.gltf");
    write_gltf(&big, &[("Long", vec![strip])], true);
    let two =
        ImportSettings { index_format: ImportIndexFormat::UInt16 as u32, ..Default::default() };
    let (made, meshes) = imported(&big, &two);
    assert!(matches!(meshes[0].1.indices(), Some(Indices::U32(_))));
    assert_eq!(made.vertices, u64::from(count));
}

/// A file the build did not write, of another layout, or shorter than its tables say is refused,
/// saying so.
#[test]
fn a_file_that_is_not_one_this_build_wrote_is_refused() {
    let root = folder("refused");
    let source = root.join("floor.gltf");
    write_gltf(&source, &[("Floor", vec![square()])], false);
    let artifact = root.join("floor.abymesh");
    import(
        &source,
        &ImportSettings::default(),
        &crate::model::animation::AnimationImport::default(),
        &artifact,
    )
    .unwrap();
    let good = std::fs::read(&artifact).unwrap();

    let refused = |bytes: &[u8], says: &str| {
        let broken = root.join("broken.abymesh");
        std::fs::write(&broken, bytes).unwrap();
        match contents(&broken)
            .and_then(|_| read_meshes(&broken, &["Mesh0/Primitive0".into()]).map(|_| ()))
        {
            Err(AbyssError::InvalidMesh(why)) => assert!(why.contains(says), "{why}"),
            other => panic!("refused, saying {says}, not {other:?}"),
        }
    };

    refused(
        b"glTF and not ours, longer than a header is, longer than a header is, longer.",
        "not an .abymesh file",
    );
    let mut other = good.clone();
    other[8] = 9;
    refused(&other, "layout 9");
    refused(&good[..good.len() - 16], "past its end");
    refused(&good[..40], "not an .abymesh file");

    // A stream whose length is not its vertices'.
    let streams_at = u64::from_le_bytes(good[32..40].try_into().unwrap()) as usize;
    let length = u64::from_le_bytes(good[streams_at + 24..streams_at + 32].try_into().unwrap());
    let mut short = good.clone();
    short[streams_at + 24..streams_at + 32].copy_from_slice(&(length - 4).to_le_bytes());
    refused(&short, "not as long as its vertices");

    match read_meshes(&artifact, &["Mesh7/Primitive0".into()]).unwrap().remove(0).1 {
        Err(AbyssError::InvalidMesh(why)) => {
            assert!(why.contains("no mesh Mesh7/Primitive0"), "{why}")
        }
        other => panic!("a mesh it does not have, not {other:?}"),
    }
}

/// A source the importer cannot read is refused, naming the file.
#[test]
fn a_source_that_is_not_gltf_is_refused() {
    let root = folder("not-gltf");
    let source = root.join("notes.gltf");
    std::fs::write(&source, "nothing like a model").unwrap();

    match import(
        &source,
        &ImportSettings::default(),
        &crate::model::animation::AnimationImport::default(),
        &root.join("notes.abymesh"),
    ) {
        Err(AbyssError::InvalidMesh(why)) => assert!(why.contains("notes.gltf"), "{why}"),
        other => panic!("refused, not {other:?}"),
    }
    assert!(!root.join("notes.abymesh").exists(), "and nothing written");
}

// ---------------------------------------------------------------------------------------------
// A world reading meshes out of an import.

/// A world reading `models/floor.gltf` out of a project's assets, its import in the cache beside
/// them, made with `settings`.
fn project(name: &str, settings: &ImportSettings) -> (AbyssWorld, PathBuf) {
    let root = folder(name);
    write_gltf(&root.join("assets/models/floor.gltf"), &[("Floor", vec![square()])], false);
    let artifact = root.join("cache/models/fl/floor.abymesh");
    import(
        &root.join("assets/models/floor.gltf"),
        settings,
        &crate::model::animation::AnimationImport::default(),
        &artifact,
    )
    .unwrap();
    let world =
        AbyssWorld::with(&WorldSetup::assets(Some(root.join("assets").to_str().unwrap()))).unwrap();
    (world, artifact)
}

/// Runs frames, each with its tick, until a mesh reaches `want`, or long enough that it never
/// will.
fn settled(world: &mut AbyssWorld, mesh: u64, want: AssetState) {
    let deadline = std::time::Instant::now() + std::time::Duration::from_secs(10);
    while std::time::Instant::now() < deadline && world.asset_state(mesh).unwrap() != want {
        world.update_bevy().unwrap();
        world.tick();
        std::thread::sleep(std::time::Duration::from_millis(2));
    }
    assert_eq!(world.asset_state(mesh).unwrap(), want);
}

/// Runs frames until `done` says so of the world, or long enough that it never will.
fn until(world: &mut AbyssWorld, done: impl Fn(&AbyssWorld) -> bool) {
    let deadline = std::time::Instant::now() + std::time::Duration::from_secs(10);
    while std::time::Instant::now() < deadline && !done(world) {
        world.update_bevy().unwrap();
        world.tick();
        std::thread::sleep(std::time::Duration::from_millis(2));
    }
    assert!(done(world), "it never happened");
}

fn mesh_of(world: &AbyssWorld, mesh: u64) -> Mesh {
    let handle = world.assets().mesh(mesh).unwrap();
    world.bevy_world().resource::<Assets<Mesh>>().get(&handle).expect("the mesh").clone()
}

fn has_mesh(world: &AbyssWorld, mesh: u64) -> bool {
    let handle = world.assets().mesh(mesh).unwrap();
    world.bevy_world().resource::<Assets<Mesh>>().get(&handle).is_some()
}

/// A mesh of a model with an import is read out of it, off the main thread: on its way at once,
/// there a few frames later, with the import's tangents; and the same path is the same id.
#[test]
fn a_mesh_of_an_imported_model_is_read_out_of_its_import() {
    let (mut world, artifact) = project("world-read", &ImportSettings::default());
    world.use_imported_model("models/floor.gltf", &artifact).unwrap();

    let mesh = world.load_mesh("models/floor.gltf#Mesh0/Primitive0").unwrap();
    assert_eq!(world.asset_state(mesh).unwrap(), AssetState::Loading);
    assert_eq!(world.asset_path(mesh).unwrap(), "models/floor.gltf#Mesh0/Primitive0");
    settled(&mut world, mesh, AssetState::Loaded);

    let read = mesh_of(&world, mesh);
    assert_eq!(float3(&read, Mesh::ATTRIBUTE_POSITION), square().positions);
    assert!(read.attribute(Mesh::ATTRIBUTE_TANGENT).is_some(), "the import's, not the file's");
    assert_eq!(world.load_mesh("models/floor.gltf#Mesh0/Primitive0").unwrap(), mesh);
}

/// A mesh asked for before its model's import has landed is on its way with nothing drawn - a
/// model is never read from its source - and is the import once it lands; imported again, it is
/// the new import, in place: the same id and handle.
#[test]
fn a_mesh_waits_for_its_import_and_takes_each_one_in_place() {
    let (mut world, artifact) = project("world-swap", &ImportSettings::default());
    let mesh = world.load_mesh("models/floor.gltf#Mesh0/Primitive0").unwrap();
    for _ in 0..20 {
        world.update_bevy().unwrap();
        world.tick();
    }
    assert_eq!(world.asset_state(mesh).unwrap(), AssetState::Loading);
    assert!(!has_mesh(&world, mesh), "nothing drawn meanwhile");
    let handle = world.assets().mesh(mesh).unwrap();

    world.use_imported_model("models/floor.gltf", &artifact).unwrap();
    settled(&mut world, mesh, AssetState::Loaded);
    assert_eq!(float3(&mesh_of(&world, mesh), Mesh::ATTRIBUTE_POSITION), square().positions);

    // Imported again, twice the size.
    let source = artifact.ancestors().nth(4).unwrap().join("assets/models/floor.gltf");
    let twice = ImportSettings { scale: 2f32.to_bits(), ..Default::default() };
    import(&source, &twice, &crate::model::animation::AnimationImport::default(), &artifact)
        .unwrap();
    world.use_imported_model("models/floor.gltf", &artifact).unwrap();
    let doubled: Vec<[f32; 3]> =
        square().positions.iter().map(|p| [p[0] * 2.0, p[1] * 2.0, p[2] * 2.0]).collect();
    until(&mut world, |world| float3(&mesh_of(world, mesh), Mesh::ATTRIBUTE_POSITION) == doubled);

    assert_eq!(world.assets().mesh(mesh).unwrap(), handle, "the same handle");
    assert_eq!(world.asset_state(mesh).unwrap(), AssetState::Loaded);
}

/// A mesh asked for while its file is being read for another is read after that read, and both
/// arrive: a read is never set off over one still on its way, which would drop it.
///
/// Every one of Bevy's IO threads is held while the two are asked for, so the first read is
/// still waiting for a thread when the second is asked.
#[test]
fn a_mesh_asked_for_while_its_file_is_read_is_read_after() {
    use std::sync::Arc;
    use std::sync::atomic::{AtomicBool, AtomicUsize, Ordering};

    let root = folder("world-queued");
    let kit = vec![("Floor", vec![square()]), ("Shelf", vec![square()])];
    write_gltf(&root.join("assets/models/kit.gltf"), &kit, false);
    let artifact = root.join("cache/models/ki/kit.abymesh");
    import(
        &root.join("assets/models/kit.gltf"),
        &ImportSettings::default(),
        &crate::model::animation::AnimationImport::default(),
        &artifact,
    )
    .unwrap();
    let mut world =
        AbyssWorld::with(&WorldSetup::assets(Some(root.join("assets").to_str().unwrap()))).unwrap();
    world.use_imported_model("models/kit.gltf", &artifact).unwrap();

    let pool = bevy_tasks::IoTaskPool::get();
    let (started, released) = (Arc::new(AtomicUsize::new(0)), Arc::new(AtomicBool::new(false)));
    let held: Vec<_> = (0..pool.thread_num())
        .map(|_| {
            let (started, released) = (started.clone(), released.clone());
            pool.spawn(async move {
                started.fetch_add(1, Ordering::SeqCst);
                while !released.load(Ordering::SeqCst) {
                    std::thread::sleep(std::time::Duration::from_millis(1));
                }
            })
        })
        .collect();
    let deadline = std::time::Instant::now() + std::time::Duration::from_secs(10);
    while started.load(Ordering::SeqCst) < held.len() && std::time::Instant::now() < deadline {
        std::thread::sleep(std::time::Duration::from_millis(1));
    }

    let floor = world.load_mesh("models/kit.gltf#Mesh0/Primitive0").unwrap();
    world.tick();
    let shelf = world.load_mesh("models/kit.gltf#Mesh1/Primitive0").unwrap();
    world.tick();
    released.store(true, Ordering::SeqCst);
    for task in held {
        task.detach();
    }

    settled(&mut world, floor, AssetState::Loaded);
    settled(&mut world, shelf, AssetState::Loaded);
}

/// A model imported again with other settings is read again, in place.
#[test]
fn a_model_imported_again_is_read_again() {
    let (mut world, artifact) = project("world-again", &ImportSettings::default());
    world.use_imported_model("models/floor.gltf", &artifact).unwrap();
    let mesh = world.load_mesh("models/floor.gltf#Mesh0/Primitive0").unwrap();
    settled(&mut world, mesh, AssetState::Loaded);

    let source = artifact.parent().unwrap().parent().unwrap().parent().unwrap().parent().unwrap();
    let doubled = ImportSettings { scale: 2f32.to_bits(), ..Default::default() };
    import(
        &source.join("assets/models/floor.gltf"),
        &doubled,
        &crate::model::animation::AnimationImport::default(),
        &artifact,
    )
    .unwrap();
    world.use_imported_model("models/floor.gltf", &artifact).unwrap();

    until(&mut world, |world| {
        float3(&mesh_of(world, mesh), Mesh::ATTRIBUTE_POSITION)[2] == [2.0, 0.0, 2.0]
    });
    assert_eq!(world.asset_state(mesh).unwrap(), AssetState::Loaded, "drawn meanwhile");
}

/// A mesh its import does not have has failed; there is no source to draw instead.
#[test]
fn a_mesh_its_import_does_not_have_fails() {
    let (mut world, artifact) = project("world-missing", &ImportSettings::default());
    world.use_imported_model("models/floor.gltf", &artifact).unwrap();

    let mesh = world.load_mesh("models/floor.gltf#Mesh3/Primitive0").unwrap();
    settled(&mut world, mesh, AssetState::Failed);
    assert!(!has_mesh(&world, mesh));
}

/// An import is of a whole file inside the asset root, and one whose file cannot be read is
/// refused at once, leaving the path waiting for one that can be.
#[test]
fn an_import_of_a_part_or_of_nothing_is_refused() {
    let (mut world, artifact) = project("world-refused", &ImportSettings::default());

    assert!(matches!(
        world.use_imported_model("models/floor.gltf#Mesh0/Primitive0", &artifact),
        Err(AbyssError::InvalidAssetPath(_))
    ));
    assert!(matches!(
        world.use_imported_model("../floor.gltf", &artifact),
        Err(AbyssError::InvalidAssetPath(_))
    ));
    assert!(matches!(
        world.use_imported_model("models/floor.gltf", &artifact.with_extension("missing")),
        Err(AbyssError::InvalidMesh(_))
    ));

    let mesh = world.load_mesh("models/floor.gltf#Mesh0/Primitive0").unwrap();
    for _ in 0..20 {
        world.update_bevy().unwrap();
        world.tick();
    }
    assert_eq!(world.asset_state(mesh).unwrap(), AssetState::Loading);
    assert!(!has_mesh(&world, mesh));
}
