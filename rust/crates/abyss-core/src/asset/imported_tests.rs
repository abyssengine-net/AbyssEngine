//! Meshes, materials and clips a package's or the game's importer made: a mesh written to a mesh
//! file of its own, read where the editor says it is kept and read again as it is imported again,
//! or out of a pack by its own name and its file's; a material read as the material file the
//! editor keeps; a clip read as the clip file the editor keeps, and out of a pack.

use bevy_mesh::{Mesh, VertexAttributeValues};

use super::AssetState;
use crate::asset::index::FileId;
use crate::asset::{MeshColors, MeshData};
use crate::pack::{EntryKind, MAIN, PackWriter};
use crate::world::{AbyssWorld, WorldSetup};

/// A folder of the test's own, emptied, with an `assets` folder in it.
fn folder(name: &str) -> std::path::PathBuf {
    let root = std::env::temp_dir().join(format!("abyss-imported-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("assets")).unwrap();
    root
}

/// A world reading `root`'s assets.
fn world(root: &std::path::Path) -> AbyssWorld {
    let assets = root.join("assets");
    AbyssWorld::with(&WorldSetup::assets(Some(assets.to_str().unwrap()))).unwrap()
}

/// Runs frames until `done` says so, or long enough that it never will.
fn until(world: &mut AbyssWorld, done: impl Fn(&AbyssWorld) -> bool) {
    let deadline = std::time::Instant::now() + std::time::Duration::from_secs(10);
    while std::time::Instant::now() < deadline && !done(world) {
        world.update_bevy().unwrap();
        world.tick();
        std::thread::sleep(std::time::Duration::from_millis(2));
    }
}

/// Writes a mesh file holding a fan of `corners` triangles under `label`, red, with no normals.
fn written(artifact: &std::path::Path, label: &str, corners: u32) {
    let positions: Vec<[f32; 3]> = (0..corners + 1)
        .map(|at| if at == 0 { [0.0, 0.0, 0.0] } else { [at as f32, 1.0, 0.0] })
        .collect();
    let indices: Vec<u32> = (1..corners).flat_map(|at| [0, at, at + 1]).collect();
    let colors = vec![[1.0, 0.0, 0.0, 1.0]; positions.len()];
    crate::model::write_made(
        label,
        &MeshData {
            positions: &positions,
            normals: None,
            uvs: None,
            colors: Some(MeshColors::Floats(&colors)),
            indices: &indices,
        },
        artifact,
    )
    .unwrap();
}

/// How many corners a mesh the world holds has, once it is in.
fn corners(world: &AbyssWorld, mesh: u64) -> usize {
    world.mesh_geometry(mesh).unwrap().map_or(0, |geometry| geometry.positions.len())
}

/// A mesh an importer made is written alone under its label, its normals worked out and its colors
/// kept; the world reads it where the editor says it is kept, by its path and by its file's own,
/// and reads it again as it is imported again.
#[test]
fn an_importers_mesh_is_kept_read_and_read_again() {
    let root = folder("mesh");
    let artifact = root.join("rock.abymesh");
    written(&artifact, "Rock", 3);

    let read = crate::model::read_meshes(&artifact, &["Rock".to_owned()]).unwrap();
    let mesh: &Mesh = read[0].1.as_ref().unwrap();
    assert!(
        matches!(mesh.attribute(Mesh::ATTRIBUTE_NORMAL), Some(VertexAttributeValues::Float32x3(normals)) if normals.iter().all(|normal| (normal[2].abs() - 1.0).abs() < 1e-4))
    );
    assert!(mesh.attribute(Mesh::ATTRIBUTE_COLOR).is_some());

    let mut world = world(&root);
    world.use_imported_mesh("rocks.vox#Rock", &artifact, "Rock").unwrap();
    world.use_imported_mesh("rocks.vox", &artifact, "Rock").unwrap();
    let by_label = world.load_mesh("rocks.vox#Rock").unwrap();
    let by_file = world.load_mesh("rocks.vox").unwrap();
    until(&mut world, |world| {
        world.asset_state(by_label).unwrap() == AssetState::Loaded
            && world.asset_state(by_file).unwrap() == AssetState::Loaded
    });
    assert_eq!((corners(&world, by_label), corners(&world, by_file)), (4, 4));

    written(&artifact, "Rock", 5);
    world.use_imported_mesh("rocks.vox#Rock", &artifact, "Rock").unwrap();
    until(&mut world, |world| corners(world, by_label) == 6);
    assert_eq!(corners(&world, by_label), 6);
}

/// A mesh an importer made is packed under its own name, `rocks.vox#Rock`, and the file's own path
/// stands for it: a game reads it by either, and a second mesh of the file by its own name.
#[test]
fn an_importers_mesh_is_read_from_a_pack_by_its_name_and_its_file() {
    let root = folder("packed-mesh");
    written(&root.join("rock.abymesh"), "Rock", 3);
    written(&root.join("pebble.abymesh"), "Pebble", 2);
    let path = root.join(MAIN);
    let mut writer = PackWriter::create(&path, crate::pack::Codec::Lz4).unwrap();
    let rock = std::fs::read(root.join("rock.abymesh")).unwrap();
    let pebble = std::fs::read(root.join("pebble.abymesh")).unwrap();
    writer.add(FileId([1; 16]), 0, EntryKind::Mesh, "rocks.vox#Rock", &rock, &[]).unwrap();
    writer.add(FileId([2; 16]), 0, EntryKind::Mesh, "rocks.vox#Pebble", &pebble, &[]).unwrap();
    writer.add(FileId([3; 16]), 0, EntryKind::Alias, "rocks.vox", b"rocks.vox#Rock", &[]).unwrap();
    writer.finish().unwrap();

    let mut world = world(&root);
    world.mount_pack(&path).unwrap();
    let rock = world.load_mesh("rocks.vox#Rock").unwrap();
    let own = world.load_mesh("rocks.vox").unwrap();
    let pebble = world.load_mesh("rocks.vox#Pebble").unwrap();
    until(&mut world, |world| {
        [rock, own, pebble]
            .iter()
            .all(|&mesh| world.asset_state(mesh).unwrap() == AssetState::Loaded)
    });
    assert_eq!((corners(&world, rock), corners(&world, own), corners(&world, pebble)), (4, 4, 3));
}

/// A material an importer made is read as the material file the editor keeps it as, wherever that
/// is, and read again as it is imported again.
#[test]
fn an_importers_material_is_read_as_the_file_the_editor_keeps() {
    let root = folder("material");
    let kept = root.join("stone.mat");
    std::fs::write(
        &kept,
        r#"{ "abyssMaterial": 1, "shader": "standard", "values": { "base_color": [1, 0, 0, 1] } }"#,
    )
    .unwrap();

    let mut world = world(&root);
    world.use_imported_material("rocks.vox#Stone", &kept).unwrap();
    let stone = world.load_material("rocks.vox#Stone").unwrap();
    let spec = world.material_spec(stone).unwrap();
    assert_eq!((spec.base_color[0], spec.base_color[1]), (1.0, 0.0));

    std::fs::write(
        &kept,
        r#"{ "abyssMaterial": 1, "shader": "standard", "values": { "base_color": [0, 1, 0, 1] } }"#,
    )
    .unwrap();
    world.use_imported_material("rocks.vox#Stone", &kept).unwrap();
    let spec = world.material_spec(stone).unwrap();
    assert_eq!((spec.base_color[0], spec.base_color[1]), (0.0, 1.0));
}

/// A packed material names an image an importer made by its file's identity and its label, which a
/// game reads back as the piece of the file it was: what the editor packs a material naming one
/// as.
#[test]
fn a_packed_material_names_an_image_an_importer_made_by_its_file_and_label() {
    let root = folder("packed-material");
    let file = crate::asset::material_file::MaterialFile::parse(
        "rocks.vox#Stone",
        r#"{ "abyssMaterial": 1, "shader": "standard", "textures": { "base_color": "rocks.vox#Atlas" } }"#,
    )
    .unwrap();
    let index =
        crate::asset::index::AssetIndex::parse("0123456789abcdef0123456789abcdef\trocks.vox\n")
            .unwrap();
    let bytes =
        crate::asset::material_binary::pack(&file, "rocks.vox#Stone", &index, None).unwrap();
    let crate::asset::material_binary::PackedMaterial::Standard { textures, labels, .. } =
        crate::asset::material_binary::read(&bytes).unwrap()
    else {
        panic!("Bevy's own surface");
    };
    assert_eq!(
        (textures[0], labels[0].as_deref()),
        (FileId::parse("0123456789abcdef0123456789abcdef"), Some("Atlas"))
    );

    let mut world = world(&root);
    world.use_asset_index(index);
    let stone = world.load_packed_material(&bytes).unwrap();
    let image = world.material_spec(stone).unwrap().base_color_texture;
    assert_eq!(world.asset_path(image).unwrap(), "rocks.vox#Atlas");
}

/// Writes a clip file whose one event, half a second in, is of `kind`.
fn clip(file: &std::path::Path, kind: &str) {
    let text = format!(
        r#"{{ "abyssClip": 1, "samples": 12, "events": [ {{ "time": 0.5, "type": "{kind}", "fields": {{}} }} ] }}"#
    );
    std::fs::write(file, text).unwrap();
}

/// A clip an importer made is read as the clip file the editor keeps it as - by its path, named as
/// a model's clip is, and by its file's own - and read again as it is imported again.
#[test]
fn an_importers_clip_is_read_as_the_file_the_editor_keeps_and_read_again() {
    let root = folder("clip");
    let kept = root.join("walk.anim");
    clip(&kept, "Step");

    let mut world = world(&root);
    world.use_imported_clip("hero.ase#Walk", &kept).unwrap();
    world.use_imported_clip("hero.ase", &kept).unwrap();
    let by_label = world.load_clip("hero.ase#Walk").unwrap();
    let by_file = world.load_clip("hero.ase").unwrap();
    assert!(world.clip_events(by_label).unwrap().contains("\"Step\""));
    assert!(world.clip_events(by_file).unwrap().contains("\"Step\""));

    clip(&kept, "Leap");
    world.use_imported_clip("hero.ase#Walk", &kept).unwrap();
    assert!(world.clip_events(by_label).unwrap().contains("\"Leap\""));
}

/// A clip an importer made is packed as a clip file is, under its own name, `hero.ase#Walk`, and the
/// file's own path stands for it: a game reads it by either.
#[test]
fn an_importers_clip_is_read_from_a_pack_by_its_name_and_its_file() {
    let root = folder("packed-clip");
    let kept = root.join("walk.anim");
    clip(&kept, "Step");
    let mut editor = world(&root);
    editor.use_imported_clip("hero.ase#Walk", &kept).unwrap();
    let packed = editor.pack_clip_file("hero.ase#Walk").unwrap();

    let path = root.join(MAIN);
    let mut writer = PackWriter::create(&path, crate::pack::Codec::Lz4).unwrap();
    writer
        .add(FileId([1; 16]), 0, EntryKind::AnimationClip, "hero.ase#Walk", &packed, &[])
        .unwrap();
    writer.add(FileId([2; 16]), 0, EntryKind::Alias, "hero.ase", b"hero.ase#Walk", &[]).unwrap();
    writer.finish().unwrap();

    let mut game = world(&root);
    game.mount_pack(&path).unwrap();
    let walk = game.load_clip("hero.ase#Walk").unwrap();
    let own = game.load_clip("hero.ase").unwrap();
    assert!(game.clip_events(walk).unwrap().contains("\"Step\""));
    assert!(game.clip_events(own).unwrap().contains("\"Step\""));
}
