//! A material file naming what it names by identity as well as by path, and a material packed
//! into an `.abymat` and made again from it.

use std::path::{Path, PathBuf};

use serde_json::{Value, json};

use super::MaterialSpec;
use super::index::{AssetIndex, FileId};
use super::material_binary::{PackedMaterial, fingerprint, pack, read};
use super::material_file::MaterialFile;
use crate::error::AbyssError;
use crate::shading::layout;
use crate::world::{AbyssWorld, WorldSetup};

const CHECKER: &[u8] = include_bytes!("../../../../../assets/textures/checker.png");

const STONE: &str = "6d33cf113bfc4cd183855291b38be3c0";
const GLOW_ID: &str = "b612f1ee9f5e49a0b04e2e28e9f37485";

const GLOW: &str = "import bevy_pbr::render::forward_io::VertexOutput;

struct Params {
    @color color: vec4<f32>,
    @default(2) speed: f32,
    count: i32,
}

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;
@group(constants::MATERIAL_BIND_GROUP) @binding(1) var base_texture: texture_2d<f32>;
@group(constants::MATERIAL_BIND_GROUP) @binding(2) var base_sampler: sampler;

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    return params.color;
}
";

/// The same shader with a value put in before the rest, so every one of them is somewhere else.
const GLOW_AGAIN: &str = "import bevy_pbr::render::forward_io::VertexOutput;

struct Params {
    pulse: vec4<f32>,
    @color color: vec4<f32>,
    @default(2) speed: f32,
    count: i32,
}

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;
@group(constants::MATERIAL_BIND_GROUP) @binding(1) var base_texture: texture_2d<f32>;
@group(constants::MATERIAL_BIND_GROUP) @binding(2) var base_sampler: sampler;

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    return params.color;
}
";

fn id(text: &str) -> FileId {
    FileId::parse(text).unwrap()
}

/// A project of its own: `assets/textures/stone.png`, `assets/materials`, and `shaders/glow.wgsl`;
/// and the index saying where the stone and the shader are.
fn project(name: &str) -> (AbyssWorld, PathBuf, AssetIndex) {
    let root = std::env::temp_dir().join(format!("abyss-material-binary-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("assets/textures")).unwrap();
    std::fs::create_dir_all(root.join("assets/materials")).unwrap();
    std::fs::create_dir_all(root.join("shaders")).unwrap();
    std::fs::write(root.join("assets/textures/stone.png"), CHECKER).unwrap();
    std::fs::write(root.join("shaders/glow.wgsl"), GLOW).unwrap();

    let index =
        AssetIndex::parse(&format!("{STONE}\ttextures/stone.png\n{GLOW_ID}\tshaders/glow.wgsl\n"))
            .unwrap();
    let mut world =
        AbyssWorld::with(&WorldSetup::assets(Some(root.join("assets").to_str().unwrap()))).unwrap();
    world.use_asset_index(index.clone());
    (world, root, index)
}

fn write(root: &Path, name: &str, file: Value) {
    std::fs::write(root.join("assets/materials").join(name), file.to_string()).unwrap();
}

fn floats(world: &AbyssWorld, material: u64, name: &str) -> Vec<f32> {
    world.get_value(material, name).unwrap().into_iter().map(f32::from_bits).collect()
}

/// A file names each file it names by its identity as well, where the index knows one: a slot
/// with nothing in it now forgets the identity it had, and one the index does not know keeps its
/// own.
#[test]
fn a_file_names_what_it_names_by_identity_as_well() {
    let index =
        AssetIndex::parse(&format!("{STONE}\ttextures/stone.png\n{GLOW_ID}\tshaders/glow.wgsl\n"))
            .unwrap();
    let unknown = "0123456789abcdef0123456789abcdef";
    let mut file = MaterialFile::parse(
        "glow.mat",
        &json!({
            "abyssMaterial": 1,
            "shader": "shaders/glow.wgsl",
            "textures": { "base_texture": "textures/stone.png", "detail": "textures/lost.png" },
            "ids": { "gone": STONE, "detail": unknown },
        })
        .to_string(),
    )
    .unwrap();

    file.name_by_id(&index);
    assert_eq!(file.id("shader"), Some(id(GLOW_ID)));
    assert_eq!(file.id("base_texture"), Some(id(STONE)));
    assert_eq!(file.id("detail"), Some(id(unknown)), "one the index does not know keeps its own");
    assert_eq!(file.id("gone"), None, "a slot naming nothing forgets its identity");

    let text = file.to_text();
    assert!(text.contains("\"abyssMaterial\": 1"), "{text}");
    assert!(text.contains(&format!("\"base_texture\": \"{STONE}\"")), "{text}");
    assert_eq!(MaterialFile::parse("glow.mat", &text).unwrap(), file);
}

/// An identity that is not thirty-two hexadecimal digits is refused, naming its slot.
#[test]
fn an_identity_that_is_not_one_is_refused() {
    let text = json!({ "abyssMaterial": 1, "ids": { "base_color": "stone" } }).to_string();
    match MaterialFile::parse("red.mat", &text) {
        Err(AbyssError::InvalidMaterial(why)) => {
            assert!(why.contains("`base_color` the identity \"stone\""), "{why}");
        }
        other => panic!("refused, not {other:?}"),
    }
}

/// An image and a shader moved since the file was written are found by their identities; one
/// whose identity nothing knows is found by its path.
#[test]
fn an_identity_the_index_knows_wins_over_the_path() {
    let (mut world, root, _) = project("moved");
    write(
        &root,
        "red.mat",
        json!({
            "abyssMaterial": 1,
            "textures": { "base_color": "textures/old-stone.png", "normal_map": "textures/stone.png" },
            "ids": { "base_color": STONE, "normal_map": "0123456789abcdef0123456789abcdef" },
        }),
    );
    write(
        &root,
        "hot.mat",
        json!({
            "abyssMaterial": 1,
            "shader": "shaders/old-glow.wgsl",
            "textures": { "base_texture": "textures/old-stone.png" },
            "ids": { "shader": GLOW_ID, "base_texture": STONE },
            "values": { "speed": 7 },
        }),
    );

    let red = world.load_material("materials/red.mat").unwrap();
    let spec = world.material_spec(red).unwrap();
    assert_eq!(world.asset_path(spec.base_color_texture).unwrap(), "textures/stone.png");
    assert_eq!(world.asset_path(spec.normal_map_texture).unwrap(), "textures/stone.png");

    let hot = world.load_material("materials/hot.mat").unwrap();
    assert_eq!(floats(&world, hot, "speed"), [7.0], "glow's, found by its identity");

    // Written again, the file says where each is now, and by what.
    let text = world.material_file_text(red).unwrap();
    assert!(text.contains("\"base_color\": \"textures/stone.png\""), "{text}");
    assert!(text.contains(&format!("\"base_color\": \"{STONE}\"")), "{text}");
    let text = world.material_file_text(hot).unwrap();
    assert!(text.contains("\"shader\": \"shaders/glow.wgsl\""), "{text}");
    assert!(text.contains(&format!("\"shader\": \"{GLOW_ID}\"")), "{text}");

    // And a file naming its images by path alone is given their identities as it is written again.
    write(
        &root,
        "plain.mat",
        json!({ "abyssMaterial": 1, "textures": { "base_color": "textures/stone.png" } }),
    );
    let plain = world.load_material("materials/plain.mat").unwrap();
    let text = world.material_file_text(plain).unwrap();
    assert!(text.contains(&format!("\"base_color\": \"{STONE}\"")), "{text}");
    assert!(text.contains("\"abyssMaterial\": 1"), "{text}");
}

/// Bevy's own surface, packed, is its numbers and its images' identities, and made again from
/// them is the material its file makes.
#[test]
fn bevy_s_own_surface_packs_and_comes_back_as_its_file_says() {
    // A file whose image has moved since it was written packs it by its identity.
    let (moved, moved_root, _) = project("standard-moved");
    write(
        &moved_root,
        "red.mat",
        json!({
            "abyssMaterial": 1,
            "textures": { "base_color": "textures/old.png" },
            "ids": { "base_color": STONE },
        }),
    );
    let Ok(PackedMaterial::Standard { textures, .. }) =
        read(&moved.pack_material("materials/red.mat").unwrap())
    else {
        panic!("Bevy's own surface");
    };
    assert_eq!(textures[0], Some(id(STONE)), "by its identity, not where it was");

    let (mut world, root, _) = project("standard");
    write(
        &root,
        "red.mat",
        json!({
            "abyssMaterial": 1,
            "textures": { "base_color": "textures/stone.png" },
            "values": {
                "base_color": [0.8, 0.1, 0.1, 1], "metallic": 0.25, "perceptual_roughness": 0.75,
                "double_sided": true, "alpha_mode": "mask", "alpha_cutoff": 0.3,
                "tiling": [3, 2], "offset": [0.5, 0.25], "uv1_textures": ["occlusion"],
            },
        }),
    );

    let bytes = world.pack_material("materials/red.mat").unwrap();
    let PackedMaterial::Standard { spec, textures, .. } = read(&bytes).unwrap() else {
        panic!("Bevy's own surface");
    };
    assert_eq!(textures, [Some(id(STONE)), None, None, None, None]);
    assert_eq!((spec.metallic, spec.double_sided, spec.alpha_mode), (0.25, true, 1));
    assert_eq!((spec.tiling, spec.offset), ([3.0, 2.0], [0.5, 0.25]));
    assert_eq!(spec.uv1_textures, 16, "its occlusion laid by the second UV set");
    assert_eq!(spec.base_color_texture, 0, "its images are identities, not ids");

    let from_file = world.load_material("materials/red.mat").unwrap();
    let packed = world.load_packed_material(&bytes).unwrap();
    assert_ne!(packed, from_file, "a material of its own");
    let (a, b) = (world.material_spec(from_file).unwrap(), world.material_spec(packed).unwrap());
    assert_eq!(
        MaterialSpec { base_color_texture: 0, ..a },
        MaterialSpec { base_color_texture: 0, ..b }
    );
    assert_eq!(b.base_color_texture, a.base_color_texture, "one image, the stone");
}

/// A game's shader's material, packed, is its block as the GPU takes it and its layout beside
/// it; made again from them with the shader as it was, every value is the file's.
#[test]
fn a_shader_s_material_packs_its_block_and_comes_back_whole() {
    let (mut world, root, _) = project("shaded");
    write(
        &root,
        "hot.mat",
        json!({
            "abyssMaterial": 1,
            "shader": "shaders/glow.wgsl",
            "textures": { "base_texture": "textures/stone.png" },
            "values": { "color": [1, 0.5, 0.25, 1], "count": 3 },
        }),
    );

    let bytes = world.pack_material("materials/hot.mat").unwrap();
    let PackedMaterial::Shaded { shader, fingerprint: packed, params, textures, .. } =
        read(&bytes).unwrap()
    else {
        panic!("a game's shader");
    };
    assert_eq!(shader, id(GLOW_ID));
    assert_eq!(packed, fingerprint(&layout::read(GLOW).unwrap()));
    let names: Vec<&str> = params.iter().map(|param| param.name.as_str()).collect();
    assert_eq!(names, ["color", "speed", "count"]);
    assert_eq!(textures, [("base_texture".to_owned(), id(STONE))]);

    let from_file = world.load_material("materials/hot.mat").unwrap();
    let from_pack = world.load_packed_material(&bytes).unwrap();
    for name in ["color", "speed", "count"] {
        assert_eq!(
            world.get_value(from_pack, name).unwrap(),
            world.get_value(from_file, name).unwrap(),
            "{name}"
        );
    }
    assert_eq!(floats(&world, from_pack, "speed"), [2.0], "as the shader starts it");
    assert_eq!(world.shader_alpha(from_pack).unwrap(), super::AlphaKind::Opaque);
}

/// A shader's material packs how it blends and from which sides, and comes back drawn so.
#[test]
fn a_shader_s_material_packs_how_it_blends() {
    let (mut world, root, _) = project("shaded-alpha");
    write(
        &root,
        "leaves.mat",
        json!({ "abyssMaterial": 1, "shader": "shaders/glow.wgsl", "values": { "alpha_mode": "mask" } }),
    );

    let bytes = world.pack_material("materials/leaves.mat").unwrap();
    let PackedMaterial::Shaded { alpha, .. } = read(&bytes).unwrap() else {
        panic!("a game's shader");
    };
    assert_eq!(alpha, super::AlphaKind::Mask);

    let material = world.load_packed_material(&bytes).unwrap();
    assert_eq!(world.shader_alpha(material).unwrap(), super::AlphaKind::Mask);

    assert!(!world.shader_double_sided(material).unwrap());

    write(
        &root,
        "water.mat",
        json!({ "abyssMaterial": 1, "shader": "shaders/glow.wgsl", "values": { "alpha_mode": "blend", "double_sided": true } }),
    );
    let bytes = world.pack_material("materials/water.mat").unwrap();
    let PackedMaterial::Shaded { alpha, double_sided, .. } = read(&bytes).unwrap() else {
        panic!("a game's shader");
    };
    assert_eq!((alpha, double_sided), (super::AlphaKind::Blend, true));
    let material = world.load_packed_material(&bytes).unwrap();
    assert_eq!(world.shader_alpha(material).unwrap(), super::AlphaKind::Blend);
    assert!(world.shader_double_sided(material).unwrap());

    for word in [99u32, 1 << 9] {
        let mut broken = bytes.clone();
        broken[28..32].copy_from_slice(&word.to_le_bytes());
        assert!(matches!(read(&broken), Err(AbyssError::InvalidMaterial(_))), "{word}");
    }
}

/// A shader changed since its material was packed - every value somewhere else in its block -
/// takes each value it still has by name, and starts the one it gained as it says.
#[test]
fn a_shader_changed_since_the_pack_takes_its_values_by_name() {
    let (mut world, root, _) = project("changed");
    write(
        &root,
        "hot.mat",
        json!({
            "abyssMaterial": 1,
            "shader": "shaders/glow.wgsl",
            "values": { "color": [1, 0.5, 0.25, 1], "speed": 9, "count": 3 },
        }),
    );
    let bytes = world.pack_material("materials/hot.mat").unwrap();

    std::fs::write(root.join("shaders/glow.wgsl"), GLOW_AGAIN).unwrap();
    assert_ne!(
        fingerprint(&layout::read(GLOW).unwrap()),
        fingerprint(&layout::read(GLOW_AGAIN).unwrap())
    );

    let material = world.load_packed_material(&bytes).unwrap();
    let linear = crate::material_values::srgb_to_linear;
    assert_eq!(
        floats(&world, material, "color"),
        [1.0, linear(0.5), linear(0.25), 1.0],
        "a file's sRGB, held linear"
    );
    assert_eq!(floats(&world, material, "speed"), [9.0]);
    assert_eq!(world.get_value(material, "count").unwrap(), [3]);
    assert_eq!(floats(&world, material, "pulse"), [0.0; 4], "gained, as the shader starts it");
}

/// What a pack cannot name is refused, naming it: an image no identity is known for, a shader with
/// no layout to pack it with, a packed identity nothing knows.
#[test]
fn what_a_pack_cannot_name_is_refused() {
    let (mut world, root, index) = project("unnamed");
    write(
        &root,
        "lost.mat",
        json!({ "abyssMaterial": 1, "textures": { "base_color": "textures/lost.png" } }),
    );
    match world.pack_material("materials/lost.mat") {
        Err(AbyssError::InvalidMaterial(why)) => {
            assert!(why.contains("textures/lost.png"), "{why}")
        }
        other => panic!("refused, not {other:?}"),
    }

    let hot =
        MaterialFile::parse("hot.mat", r#"{ "abyssMaterial": 1, "shader": "shaders/glow.wgsl" }"#)
            .unwrap();
    match pack(&hot, "hot.mat", &index, None) {
        Err(AbyssError::InvalidMaterial(why)) => {
            assert!(why.contains("layout was not given"), "{why}")
        }
        other => panic!("refused, not {other:?}"),
    }

    write(
        &root,
        "red.mat",
        json!({ "abyssMaterial": 1, "textures": { "base_color": "textures/stone.png" } }),
    );
    let bytes = world.pack_material("materials/red.mat").unwrap();
    world.use_asset_index(AssetIndex::default());
    match world.load_packed_material(&bytes) {
        Err(AbyssError::InvalidMaterial(why)) => assert!(why.contains(STONE), "{why}"),
        other => panic!("refused, not {other:?}"),
    }
}

/// Bytes that are not an `.abymat` this build writes are refused, saying why.
#[test]
fn bytes_that_are_not_a_packed_material_are_refused() {
    let (world, root, _) = project("broken");
    write(
        &root,
        "red.mat",
        json!({ "abyssMaterial": 1, "textures": { "base_color": "textures/stone.png" } }),
    );
    let good = world.pack_material("materials/red.mat").unwrap();

    let refused = |bytes: &[u8], says: &str| match read(bytes) {
        Err(AbyssError::InvalidMaterial(why)) => assert!(why.contains(says), "{says}: {why}"),
        other => panic!("refused, saying {says}, not {other:?}"),
    };
    refused(b"ABYMESH\0 and the rest of a header, longer than one", "not an .abymat");
    refused(&good[..20], "not an .abymat");
    let mut other = good.clone();
    other[8] = 7;
    refused(&other, "layout 7");
    let mut other = good.clone();
    other[12] = 5;
    refused(&other, "kind 5");
    refused(&good[..good.len() - 1], "not as long as its counts say");
}

/// A layout's fingerprint is the same for the same layout and differs where a value is somewhere
/// else, is another kind, or a texture has another name.
#[test]
fn a_layout_s_fingerprint_follows_where_its_values_are() {
    let glow = layout::read(GLOW).unwrap();
    assert_eq!(fingerprint(&glow), fingerprint(&layout::read(GLOW).unwrap()));

    let mut moved = glow.clone();
    moved.params[1].offset += 4;
    let mut kind = glow.clone();
    kind.params[2].kind = crate::layout::FieldKind::U32;
    let mut renamed = glow.clone();
    renamed.textures[0] = Some("detail".into());
    for other in [moved, kind, renamed] {
        assert_ne!(fingerprint(&glow), fingerprint(&other));
    }
}
