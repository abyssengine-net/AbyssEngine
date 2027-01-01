//! What an import labels a model's meshes, materials and textures: by their names, so a part
//! keeps its label whatever the rest of its file does.

use std::path::Path;

use super::scene::{data_uri, patch, png};
use super::{Part, folder, square, write_gltf};

/// The labels `source` is read with: of its mesh parts, as its description and its primitives
/// both say, of its materials and of its textures.
fn labels(source: &Path) -> (Vec<String>, Vec<String>, Vec<String>) {
    let read = crate::model::read(source, None).unwrap();
    let described = &read.description;
    let parts: Vec<String> = described
        .meshes
        .iter()
        .flat_map(|mesh| &mesh.primitives)
        .map(|primitive| primitive.label.clone())
        .collect();
    let read_parts: Vec<String> =
        read.primitives.iter().map(|primitive| primitive.label.clone()).collect();
    assert_eq!(parts, read_parts, "the meshes the import writes are labeled as described");
    (
        parts,
        described.materials.iter().map(|material| material.label.clone()).collect(),
        described.textures.iter().map(|texture| texture.label.clone()).collect(),
    )
}

/// Writes `meshes`, each part drawn with the material of the number given, into a glTF file of
/// `materials`, named as given.
fn write(source: &Path, meshes: &[(&str, Vec<Option<usize>>)], materials: &[Option<&str>]) {
    let parts: Vec<(&str, Vec<Part>)> =
        meshes.iter().map(|(name, drawn)| (*name, vec![square(); drawn.len()])).collect();
    write_gltf(source, &parts, false);
    patch(source, |document| {
        for (at, (_, drawn)) in meshes.iter().enumerate() {
            for (part, material) in drawn.iter().enumerate() {
                if let Some(material) = material {
                    document["meshes"][at]["primitives"][part]["material"] = (*material).into();
                }
            }
        }
        document["materials"] = materials
            .iter()
            .map(|name| {
                name.map_or_else(
                    || serde_json::json!({}),
                    |name| serde_json::json!({ "name": name }),
                )
            })
            .collect();
    });
}

/// A mesh and a material added before the others, as a modeling program adds them, leave every
/// other part labeled as it was: a label is a name, never a place in the file.
#[test]
fn a_mesh_added_before_the_others_leaves_their_labels() {
    let root = folder("labels-added");
    let source = root.join("room.gltf");
    write(
        &source,
        &[("Floor", vec![Some(0)]), ("Shelf", vec![Some(1)])],
        &[Some("Wood"), Some("Stone")],
    );
    let before = labels(&source);
    assert_eq!(before.0, ["Meshes/Floor", "Meshes/Shelf"]);
    assert_eq!(before.1, ["Materials/Wood", "Materials/Stone"]);

    write(
        &source,
        &[("Lamp", vec![Some(0)]), ("Floor", vec![Some(1)]), ("Shelf", vec![Some(2)])],
        &[Some("Glass"), Some("Wood"), Some("Stone")],
    );
    let after = labels(&source);
    assert_eq!(after.0, ["Meshes/Lamp", "Meshes/Floor", "Meshes/Shelf"]);
    assert_eq!(after.1, ["Materials/Glass", "Materials/Wood", "Materials/Stone"]);
}

/// Each part of a mesh drawn with several materials is labeled by its material's name, or by its
/// place on the mesh where it is drawn with none.
#[test]
fn a_mesh_drawn_with_several_materials_is_labeled_by_each() {
    let root = folder("labels-parts");
    let source = root.join("body.gltf");
    write(&source, &[("Body", vec![Some(1), Some(0), None])], &[Some("Cloth"), Some("Skin")]);

    let (parts, _, _) = labels(&source);
    assert_eq!(parts, ["Meshes/Body/Skin", "Meshes/Body/Cloth", "Meshes/Body/Primitive2"]);
}

/// Two parts of one name are numbered in the file's order, from 2; a part the file names nothing
/// is labeled by its place, as nothing else tells it apart.
#[test]
fn parts_named_alike_are_numbered_and_unnamed_ones_placed() {
    let root = folder("labels-alike");
    let source = root.join("cart.gltf");
    write(
        &source,
        &[
            ("Wheel", vec![Some(0)]),
            ("Wheel", vec![Some(0)]),
            ("", vec![Some(2)]),
            ("Seat", vec![Some(1), Some(1)]),
        ],
        &[Some("Paint"), Some("Paint"), None],
    );

    let (parts, materials, _) = labels(&source);
    assert_eq!(
        parts,
        [
            "Meshes/Wheel",
            "Meshes/Wheel2",
            "Meshes/Mesh2",
            "Meshes/Seat/Paint",
            "Meshes/Seat/Paint2"
        ]
    );
    assert_eq!(materials, ["Materials/Paint", "Materials/Paint2", "Materials/Material2"]);
}

/// A texture is labeled by its name in the file, or its image's, or its image's file without its
/// extension; one with none of them by its place.
#[test]
fn a_texture_is_labeled_by_its_name_or_its_image_s() {
    let root = folder("labels-textures");
    let source = root.join("crate.gltf");
    std::fs::create_dir_all(root.join("maps")).unwrap();
    std::fs::write(root.join("maps/planks.png"), png([120, 80, 40, 255])).unwrap();
    write(&source, &[("Crate", vec![Some(0)])], &[Some("Wood")]);
    let embedded = data_uri("image/png", &png([255; 4]));
    patch(&source, |document| {
        document["materials"][0]["pbrMetallicRoughness"] =
            serde_json::json!({ "baseColorTexture": { "index": 0 } });
        document["images"] = serde_json::json!([
            { "uri": embedded },
            { "uri": embedded, "name": "Grain" },
            { "uri": "maps/planks.png" },
            { "uri": embedded, "name": "" },
        ]);
        document["textures"] = serde_json::json!([
            { "source": 0, "name": "Bark" },
            { "source": 1 },
            { "source": 2 },
            { "source": 3, "name": "" },
        ]);
    });

    let (_, _, textures) = labels(&source);
    assert_eq!(
        textures,
        ["Textures/Bark", "Textures/Grain", "Textures/planks", "Textures/Texture3"]
    );
}

/// The file's stem, whichever way its folders are written.
#[test]
fn a_file_name_is_its_path_s_last_part_without_its_extension() {
    use crate::model::labels::file_name;
    assert_eq!(file_name("textures/bark.png").as_deref(), Some("bark"));
    assert_eq!(file_name("C:\\maps\\rock.tga").as_deref(), Some("rock"));
    assert_eq!(file_name("plain").as_deref(), Some("plain"));
    assert_eq!(file_name("maps/.png"), None);
    assert_eq!(file_name("maps/"), None);
}
