//! A world reading what a mounted pack holds, from a folder with nothing in it: every kind of entry,
//! as a built game reads them.

use std::path::{Path, PathBuf};

use bevy_asset::Assets;
use bevy_mesh::Mesh;
use serde_json::json;

use super::*;
use crate::asset::AssetState;
use crate::asset::index::AssetIndex;
use crate::import::{ImportCompression, ImportSettings};
use crate::shading::variants::Target;
use crate::world::{AbyssWorld, WorldSetup};

const CHECKER: &[u8] = include_bytes!("../../../../../assets/textures/checker.png");
const PYRAMID: &[u8] = include_bytes!("../../../../../assets/models/pyramid.gltf");

const STONE: &str = "6d33cf113bfc4cd183855291b38be3c0";
const SHAPE: &str = "b612f1ee9f5e49a0b04e2e28e9f37485";
const RED: &str = "0f1e2d3c4b5a69788796a5b4c3d2e1f0";
const GLOW: &str = "aaaabbbbccccddddeeeeffff00001111";

const GLOW_TEXT: &str = "import bevy_pbr::render::forward_io::VertexOutput;

struct Params {
    @color color: vec4<f32>,
    @default(2) speed: f32,
}

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    return params.color;
}
";

fn id(text: &str) -> FileId {
    FileId::parse(text).unwrap()
}

/// A folder of this test's own, emptied.
fn folder(name: &str) -> PathBuf {
    let root =
        std::env::temp_dir().join(format!("abyss-pack-loading-{name}-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(&root).unwrap();
    root
}

fn settings() -> ImportSettings {
    ImportSettings { compression: ImportCompression::Uncompressed as u32, ..Default::default() }
}

/// A pack of a project, made as the editor makes one: its stone imported, its pyramid's meshes
/// imported, its red material packed, and its glow shader's layout with one compiled variant.
fn packed(root: &Path) -> PathBuf {
    let assets = root.join("project/assets");
    for folder in ["textures", "models", "materials"] {
        std::fs::create_dir_all(assets.join(folder)).unwrap();
    }
    std::fs::create_dir_all(root.join("project/shaders")).unwrap();
    std::fs::create_dir_all(root.join("cache")).unwrap();
    std::fs::write(assets.join("textures/stone.png"), CHECKER).unwrap();
    std::fs::write(assets.join("models/pyramid.gltf"), PYRAMID).unwrap();
    std::fs::write(root.join("project/shaders/glow.wgsl"), GLOW_TEXT).unwrap();
    std::fs::write(
        assets.join("materials/red.mat"),
        json!({
            "abyssMaterial": 1,
            "textures": { "base_color": "textures/stone.png" },
            "values": { "base_color": [0.8, 0.1, 0.1, 1], "metallic": 0.25 },
        })
        .to_string(),
    )
    .unwrap();

    crate::texture::import(
        &assets.join("textures/stone.png"),
        &settings(),
        &root.join("cache/stone.ktx2"),
    )
    .unwrap();
    crate::model::import(
        &assets.join("models/pyramid.gltf"),
        &ImportSettings::default(),
        &crate::model::animation::AnimationImport::default(),
        &root.join("cache/pyramid.abymesh"),
    )
    .unwrap();

    let mut project =
        AbyssWorld::with(&WorldSetup::assets(Some(assets.to_str().unwrap()))).unwrap();
    project.use_asset_index(
        AssetIndex::parse(&format!(
            "{STONE}\ttextures/stone.png\n{SHAPE}\tmodels/pyramid.gltf\n{RED}\tmaterials/red.mat\n{GLOW}\tshaders/glow.wgsl\n"
        ))
        .unwrap(),
    );
    let material = project.pack_material("materials/red.mat").unwrap();
    let shader = project.load_shader("glow.wgsl").unwrap();
    let layout = project.packed_shader_layout(shader).unwrap();

    let path = root.join(MAIN);
    let mut writer = PackWriter::create(&path, crate::pack::Codec::Lz4).unwrap();
    let ktx2 = std::fs::read(root.join("cache/stone.ktx2")).unwrap();
    writer
        .add(
            id(STONE),
            0,
            EntryKind::Image,
            "textures/stone.png",
            &image_entry(settings(), &ktx2).unwrap(),
            &[],
        )
        .unwrap();
    let meshes = std::fs::read(root.join("cache/pyramid.abymesh")).unwrap();
    writer.add(id(SHAPE), 0, EntryKind::Mesh, "models/pyramid.gltf", &meshes, &[]).unwrap();
    writer
        .add(id(RED), 0, EntryKind::Material, "materials/red.mat", &material, &[id(STONE)])
        .unwrap();
    writer.add(id(GLOW), 0, EntryKind::Shader, "shaders/glow.wgsl", &layout, &[]).unwrap();
    writer
        .add(
            id(GLOW),
            1,
            EntryKind::Shader,
            "shaders/glow.wgsl#1",
            &variant_entry(Target::Native, "VERTEX_UVS", &[3, 2, 35, 7, 0, 0, 1, 0]).unwrap(),
            &[id(GLOW)],
        )
        .unwrap();
    // One compiled for a browser, which a desktop's build of the game leaves out.
    writer
        .add(
            id(GLOW),
            2,
            EntryKind::Shader,
            "shaders/glow.wgsl#2",
            &variant_entry(Target::WebGl2, "VERTEX_UVS WEBGL2", &[1, 2, 3, 4]).unwrap(),
            &[id(GLOW)],
        )
        .unwrap();
    // The build's settings, which are no asset: under the identity none has.
    writer
        .add(
            FileId([0; 16]),
            0,
            EntryKind::Settings,
            "settings/build.json",
            br#"{ "abyssBuild": 1, "scenes": [] }"#,
            &[],
        )
        .unwrap();
    writer.finish().unwrap();
    path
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

/// A world whose folder holds nothing reads everything from the pack mounted on it: the stone at
/// once, as its import, drawn as it was imported; the pyramid's mesh off the main thread, as its
/// import; the red material, its image the stone by its identity; and the glow shader, its layout
/// and its compiled variant, drawn from those only, not the one compiled for a browser. Every
/// identity the pack holds is known.
#[test]
fn a_world_reads_what_its_pack_holds() {
    let root = folder("reads");
    let pack = packed(&root);
    let empty = root.join("game/assets");
    std::fs::create_dir_all(&empty).unwrap();

    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(empty.to_str().unwrap()))).unwrap();
    assert_eq!(world.mount_pack(&pack).unwrap(), 7);
    assert!(world.assets().uses_compiled_shaders(), "on as the pack is mounted");

    let stone = world.load_image("textures/stone.png").unwrap();
    assert_eq!(world.asset_state(stone).unwrap(), AssetState::Loaded, "at once");

    let mesh = world.load_mesh("models/pyramid.gltf#Meshes/Pyramid").unwrap();
    until(&mut world, |world| world.asset_state(mesh).unwrap() == AssetState::Loaded);
    let handle = world.assets().mesh(mesh).unwrap();
    let read = world.bevy_world().resource::<Assets<Mesh>>().get(&handle).unwrap().count_vertices();
    assert_eq!(read, 18);

    let red = world.load_material("materials/red.mat").unwrap();
    let spec = world.material_spec(red).unwrap();
    assert_eq!((spec.metallic, spec.base_color_texture), (0.25, stone));

    let glow = world.load_shader("glow.wgsl").unwrap();
    let names: Vec<String> = world
        .assets()
        .shader_layout(glow)
        .unwrap()
        .params
        .iter()
        .map(|param| param.name.clone())
        .collect();
    assert_eq!(names, ["color", "speed"]);
    assert!(world.assets().uses_compiled_shaders());
    assert_eq!(
        world.assets().compiled_variants("glow.wgsl").unwrap().len(),
        1,
        "the browser's variant left out"
    );

    assert_eq!(world.assets().asset_index().path_of(id(RED)), Some("materials/red.mat"));
    assert_eq!(world.assets().asset_index().path_of(id(GLOW)), Some("shaders/glow.wgsl"));
    assert_eq!(
        world.assets().asset_index().path_of(FileId([0; 16])),
        None,
        "the settings are no asset"
    );
}

/// A model's own material in a built game is what its packed description says, as the cache's is in
/// a project; one the model's Materials section draws as a material file is that file, packed
/// under the model's material's name, which is read before any description.
#[test]
fn a_model_s_materials_are_read_from_its_pack() {
    let root = folder("model-materials");
    let main = packed(&root);
    let described = std::fs::read(root.join("cache/pyramid.json")).unwrap();
    let red = Pack::open(&main).unwrap();
    let red = red.read(red.named("materials/red.mat").unwrap()).unwrap();

    // What the project draws it as, from the import in its cache.
    let assets = root.join("project/assets");
    let mut project =
        AbyssWorld::with(&WorldSetup::assets(Some(assets.to_str().unwrap()))).unwrap();
    project.use_imported_model("models/pyramid.gltf", &root.join("cache/pyramid.abymesh")).unwrap();
    let own = project.load_material("models/pyramid.gltf#Materials/Stone").unwrap();
    until(&mut project, |world| world.asset_state(own).unwrap() == AssetState::Loaded);
    let drawn = project.material_spec(own).unwrap();

    let write = |name: &str, remapped: bool| {
        let path = root.join(name);
        let mut writer = PackWriter::create(&path, crate::pack::Codec::Lz4).unwrap();
        writer
            .add(
                id(SHAPE),
                3,
                EntryKind::ModelDescription,
                &format!("models/pyramid.gltf{MODEL_DESCRIPTION}"),
                &described,
                &[],
            )
            .unwrap();
        if remapped {
            writer
                .add(
                    id(SHAPE),
                    4,
                    EntryKind::Material,
                    "models/pyramid.gltf#Materials/Stone",
                    &red,
                    &[id(STONE)],
                )
                .unwrap();
        }
        writer.finish().unwrap();
        path
    };

    let empty = root.join("game/assets");
    std::fs::create_dir_all(&empty).unwrap();
    let mut game = AbyssWorld::with(&WorldSetup::assets(Some(empty.to_str().unwrap()))).unwrap();
    game.mount_pack(&main).unwrap();
    game.mount_pack(&write("described.abypack", false)).unwrap();
    let packed_own = game.load_material("models/pyramid.gltf#Materials/Stone").unwrap();
    let spec = game.material_spec(packed_own).unwrap();
    assert_eq!(
        (spec.base_color, spec.metallic, spec.perceptual_roughness),
        (drawn.base_color, drawn.metallic, drawn.perceptual_roughness),
        "as the project draws it"
    );
    assert_eq!(game.asset_state(packed_own).unwrap(), AssetState::Loaded);

    let mut remapped =
        AbyssWorld::with(&WorldSetup::assets(Some(empty.to_str().unwrap()))).unwrap();
    remapped.mount_pack(&main).unwrap();
    remapped.mount_pack(&write("remapped.abypack", true)).unwrap();
    let file = remapped.load_material("models/pyramid.gltf#Materials/Stone").unwrap();
    let stone = remapped.load_image("textures/stone.png").unwrap();
    let spec = remapped.material_spec(file).unwrap();
    assert_eq!(
        (spec.metallic, spec.base_color_texture),
        (0.25, stone),
        "red.mat's, its image by its identity"
    );

    // With neither, the model is no file of the folder's, and its material is drawn white.
    let mut bare = AbyssWorld::with(&WorldSetup::assets(Some(empty.to_str().unwrap()))).unwrap();
    bare.mount_pack(&main).unwrap();
    let white = bare.load_material("models/pyramid.gltf#Materials/Stone").unwrap();
    assert_eq!(bare.asset_state(white).unwrap(), AssetState::Failed);
}

/// A path no pack holds is read from the folder as ever, and what is not a pack is refused.
#[test]
fn what_no_pack_holds_is_the_folder_s() {
    let root = folder("folder");
    let pack = packed(&root);
    let assets = root.join("project/assets");

    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(assets.to_str().unwrap()))).unwrap();
    world.mount_pack(&pack).unwrap();
    std::fs::copy(assets.join("textures/stone.png"), assets.join("textures/sand.png")).unwrap();

    let sand = world.load_image("textures/sand.png").unwrap();
    until(&mut world, |world| world.asset_state(sand).unwrap() == AssetState::Loaded);
    assert_eq!(world.asset_state(sand).unwrap(), AssetState::Loaded);

    assert!(matches!(
        world.mount_pack(&assets.join("textures/stone.png")),
        Err(AbyssError::InvalidPack(why)) if why.contains("ABYPACK")
    ));
}

/// A sound, a data asset, a clip and a prefab an importer made are named by their labels under
/// identities of their own, which a slot, a reference and a key name them by: mounted, each identity
/// is known; a piece of a file named by its label under the file's identity is not.
#[test]
fn what_an_importer_made_is_known_by_its_own_identity() {
    let root = folder("importer-parts");
    std::fs::create_dir_all(root.join("assets")).unwrap();
    let path = root.join(MAIN);
    let mut writer = PackWriter::create(&path, crate::pack::Codec::Lz4).unwrap();
    let sound = crate::pack::audio_entry(crate::audio::AudioSettings::DEFAULT, b"RIFF").unwrap();
    writer
        .add_stored(FileId([1; 16]), 0, EntryKind::Audio, "sfx/ui.bleeps#High", &sound, &[])
        .unwrap();
    writer
        .add(FileId([2; 16]), 0, EntryKind::DataAsset, "items/shop.items#Axe", b"ABDA", &[])
        .unwrap();
    writer
        .add(FileId([3; 16]), 0, EntryKind::Image, "sprites/hero.ase#Sheet", b"image", &[])
        .unwrap();
    writer
        .add(FileId([4; 16]), 0, EntryKind::AnimationClip, "sprites/hero.ase#Walk", b"clip", &[])
        .unwrap();
    writer
        .add(FileId([5; 16]), 0, EntryKind::Prefab, "levels/one.tmx#Level", b"prefab", &[])
        .unwrap();
    writer.finish().unwrap();

    let assets = root.join("assets");
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(assets.to_str().unwrap()))).unwrap();
    world.mount_pack(&path).unwrap();
    let index = world.assets().asset_index();
    assert_eq!(index.path_of(FileId([1; 16])), Some("sfx/ui.bleeps#High"));
    assert_eq!(index.path_of(FileId([2; 16])), Some("items/shop.items#Axe"));
    assert_eq!(index.path_of(FileId([3; 16])), None);
    assert_eq!(index.path_of(FileId([4; 16])), Some("sprites/hero.ase#Walk"));
    assert_eq!(index.path_of(FileId([5; 16])), Some("levels/one.tmx#Level"));
}

/// A pack's catalog, which the engine's C# reads for addresses, is no asset: mounted at the first
/// part, under the identity none has, nothing is known by that identity, and the kind is read back.
#[test]
fn a_catalog_is_no_asset() {
    let root = folder("catalog");
    std::fs::create_dir_all(root.join("assets")).unwrap();
    let path = root.join(MAIN);
    let mut writer = PackWriter::create(&path, crate::pack::Codec::Lz4).unwrap();
    writer
        .add(FileId([0; 16]), 0, EntryKind::Catalog, "catalog", br#"{ "abyssCatalog": 1 }"#, &[])
        .unwrap();
    writer.finish().unwrap();

    let assets = root.join("assets");
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(assets.to_str().unwrap()))).unwrap();
    assert_eq!(world.mount_pack(&path).unwrap(), 1);
    assert_eq!(world.assets().asset_index().path_of(FileId([0; 16])), None);
    assert_eq!(EntryKind::from_u32(8), Some(EntryKind::Catalog));
    assert_eq!(EntryKind::from_u32(9), Some(EntryKind::Animation));
    assert_eq!(EntryKind::from_u32(10), Some(EntryKind::Audio));
    assert_eq!(EntryKind::from_u32(11), Some(EntryKind::Controller));
    assert_eq!(EntryKind::from_u32(12), Some(EntryKind::SpriteSheet));
    assert_eq!(EntryKind::from_u32(13), Some(EntryKind::AnimationClip));
    assert_eq!(EntryKind::from_u32(14), Some(EntryKind::StyleSheet));
    assert_eq!(EntryKind::from_u32(15), Some(EntryKind::ModelDescription));
    assert_eq!(EntryKind::from_u32(16), Some(EntryKind::DataAsset));
    assert_eq!(EntryKind::from_u32(17), Some(EntryKind::Baked));
    assert_eq!(EntryKind::from_u32(18), Some(EntryKind::Font));
    assert_eq!(EntryKind::from_u32(19), Some(EntryKind::File));
    assert_eq!(EntryKind::from_u32(20), Some(EntryKind::Strings));
    assert_eq!(EntryKind::from_u32(21), Some(EntryKind::Localized));
    assert_eq!(EntryKind::from_u32(22), Some(EntryKind::RenderTexture));
    assert_eq!(EntryKind::from_u32(23), Some(EntryKind::Video));
    assert_eq!(EntryKind::from_u32(24), Some(EntryKind::Alias));
    assert_eq!(EntryKind::from_u32(25), None);
}

/// A pack unmounted is read no more: what was loaded from it stays loaded, what is loaded after is
/// looked for in what is left, and one never mounted, or unmounted already, is no pack to take away.
#[test]
fn a_pack_unmounted_is_read_no_more() {
    let root = folder("unmount");
    let pack = packed(&root);
    let empty = root.join("game/assets");
    std::fs::create_dir_all(&empty).unwrap();

    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(empty.to_str().unwrap()))).unwrap();
    world.mount_pack(&pack).unwrap();
    world.mount_pack(&pack).unwrap();
    let stone = world.load_image("textures/stone.png").unwrap();
    assert_eq!(world.asset_state(stone).unwrap(), AssetState::Loaded);

    assert!(world.unmount_pack(&pack));
    assert_eq!(world.assets().packs().mounted().len(), 1, "the last mounted of the two");
    assert!(world.unmount_pack(&pack));
    assert!(world.assets().packs().is_empty());
    assert!(!world.unmount_pack(&pack));
    assert!(!world.unmount_pack(&root.join("never.abypack")));

    assert_eq!(world.asset_state(stone).unwrap(), AssetState::Loaded, "what was loaded stays");
    let red = world.load_material("materials/red.mat");
    assert!(red.is_err() || world.asset_state(red.unwrap()).unwrap() != AssetState::Loaded);
}

/// A package's files a pack holds are read by their names after its id, with no package put into
/// the world that reads them: its image at once, as its import, and its shader from its layout and
/// its compiled variant, by its path in the package.
#[test]
fn a_world_reads_a_packages_files_from_its_pack() {
    let root = folder("package");
    let package = root.join("acme.demo");
    std::fs::create_dir_all(package.join("shaders")).unwrap();
    std::fs::write(package.join("shaders/glow.wgsl"), GLOW_TEXT).unwrap();
    std::fs::write(root.join("stone.png"), CHECKER).unwrap();
    crate::texture::import(&root.join("stone.png"), &settings(), &root.join("stone.ktx2")).unwrap();
    let project_assets = root.join("project/assets");
    std::fs::create_dir_all(&project_assets).unwrap();
    let mut project =
        AbyssWorld::with(&WorldSetup::assets(Some(project_assets.to_str().unwrap()))).unwrap();
    project.put_package("acme.demo", &package).unwrap();
    let shader = project.load_shader("acme.demo://glow.wgsl").unwrap();
    let layout = project.packed_shader_layout(shader).unwrap();

    let path = root.join(MAIN);
    let mut writer = PackWriter::create(&path, crate::pack::Codec::Lz4).unwrap();
    let ktx2 = std::fs::read(root.join("stone.ktx2")).unwrap();
    let stone = "acme.demo://textures/stone.png";
    writer
        .add(id(STONE), 0, EntryKind::Image, stone, &image_entry(settings(), &ktx2).unwrap(), &[])
        .unwrap();
    writer
        .add(id(GLOW), 0, EntryKind::Shader, "acme.demo://shaders/glow.wgsl", &layout, &[])
        .unwrap();
    writer
        .add(
            id(GLOW),
            1,
            EntryKind::Shader,
            "acme.demo://shaders/glow.wgsl#1",
            &variant_entry(Target::Native, "VERTEX_UVS", &[3, 2, 35, 7, 0, 0, 1, 0]).unwrap(),
            &[id(GLOW)],
        )
        .unwrap();
    writer.finish().unwrap();

    let empty = root.join("game/assets");
    std::fs::create_dir_all(&empty).unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(empty.to_str().unwrap()))).unwrap();
    world.mount_pack(&path).unwrap();
    let image = world.load_image(stone).unwrap();
    assert_eq!(world.asset_state(image).unwrap(), AssetState::Loaded, "at once");
    let glow = world.load_shader("acme.demo://glow.wgsl").unwrap();
    let names: Vec<String> = world
        .assets()
        .shader_layout(glow)
        .unwrap()
        .params
        .iter()
        .map(|param| param.name.clone())
        .collect();
    assert_eq!(names, ["color", "speed"]);
    assert_eq!(world.assets().compiled_variants("acme.demo://glow.wgsl").unwrap().len(), 1);
}

/// A 3D texture a pack holds is read as one, at once, by what draws a volume, under an id of its own;
/// what draws a flat image is refused it, saying what it is, so a material set to the same file
/// never binds a volume.
#[test]
fn a_volume_is_read_from_its_pack() {
    use crate::import::{ImportShape, ImportTextureType};

    let root = folder("volume");
    let source = root.join("smoke.png");
    image::GrayImage::from_fn(16, 16, |x, y| image::Luma([((x / 4 + y / 4 * 4) * 16) as u8]))
        .save(&source)
        .unwrap();
    let volume = ImportSettings {
        shape: ImportShape::Volume as u32,
        columns: 4,
        rows: 4,
        texture_type: ImportTextureType::SingleChannel as u32,
        ..Default::default()
    };
    let artifact = root.join("smoke.ktx2");
    crate::texture::import(&source, &volume, &artifact).unwrap();
    let path = root.join(MAIN);
    let mut writer = PackWriter::create(&path, crate::pack::Codec::Lz4).unwrap();
    let ktx2 = std::fs::read(&artifact).unwrap();
    writer
        .add(
            id(STONE),
            0,
            EntryKind::Image,
            "volumes/smoke.png",
            &image_entry(volume, &ktx2).unwrap(),
            &[],
        )
        .unwrap();
    writer.finish().unwrap();

    let empty = root.join("game/assets");
    std::fs::create_dir_all(&empty).unwrap();
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(empty.to_str().unwrap()))).unwrap();
    world.mount_pack(&path).unwrap();

    let smoke = world.load_volume("volumes/smoke.png").unwrap();
    assert_eq!(world.asset_state(smoke).unwrap(), AssetState::Loaded, "at once");
    let handle = world.assets().image(smoke).unwrap();
    let read = world.bevy_world().resource::<Assets<bevy_image::Image>>().get(&handle).unwrap();
    assert!(crate::texture::is_volume(read));
    assert_eq!(read.texture_descriptor.size.depth_or_array_layers, 16);

    match world.load_image("volumes/smoke.png") {
        Err(crate::error::AbyssError::InvalidImage(why)) => assert!(why.contains("3D"), "{why}"),
        other => panic!("refused, not {other:?}"),
    }
}
