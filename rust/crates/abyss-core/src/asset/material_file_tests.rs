//! A material as a file of its own: what the file says, read and written; and a world reading
//! one, reading it again as it changes, and saying a material as one.

use bevy_asset::Assets;
use bevy_ecs::entity_disabling::Disabled;
use bevy_pbr::{MeshMaterial3d, StandardMaterial};
use serde_json::{Value, json};

use super::index::AssetIndex;
use super::material_file::{MaterialFile, is_material_file, value_of, words};
use super::{AlphaKind, AssetKind, AssetState, MaterialSpec};
use crate::command::{CommandHeader, apply};
use crate::error::AbyssError;
use crate::layout::FieldKind;
use crate::shading::{ShaderMaterial, ShaderParam};
use crate::world::{AbyssWorld, WorldSetup};

/// A new file is Bevy's own surface as it starts, and says only that.
#[test]
fn a_new_file_is_bevy_s_own_surface_as_it_starts() {
    let file = MaterialFile::new();

    assert_eq!(file.shader(), None);
    assert_eq!(
        file.standard("red.mat", &AssetIndex::default()).unwrap(),
        (MaterialSpec::default(), Default::default())
    );
    assert_eq!(file.to_text(), "{\n  \"abyssMaterial\": 1,\n  \"shader\": \"standard\"\n}\n");
    assert_eq!(MaterialFile::parse("red.mat", &file.to_text()).unwrap(), file);
}

/// What a file says of Bevy's own surface is read by the spec's names, and written back the same
/// way: a key a line, a color's numbers on one, and a tiling's and an offset's too.
#[test]
fn a_file_says_bevy_s_surface_by_its_names() {
    let file = MaterialFile::parse(
        "red.mat",
        r#"{ "abyssMaterial": 1, "shader": "standard",
             "values": { "base_color": [0.5, 0.25, 0, 1], "perceptual_roughness": 0.75,
                         "unlit": true, "alpha_mode": "mask", "alpha_cutoff": 0.25,
                         "tiling": [4, 2], "offset": [0.5, 0.25],
                         "uv1_textures": ["occlusion", "base_color"], "vertex_colors": true },
             "textures": { "base_color": "textures/wall.png", "normal_map": "textures/bumps.png" } }"#,
    )
    .unwrap();

    let (spec, textures) = file.standard("red.mat", &AssetIndex::default()).unwrap();
    assert_eq!(spec.base_color, [0.5, 0.25, 0.0, 1.0]);
    assert_eq!(spec.perceptual_roughness, 0.75);
    assert!(spec.unlit);
    assert_eq!(spec.alpha_mode, AlphaKind::Mask as u32);
    assert_eq!(spec.alpha_cutoff, 0.25);
    assert_eq!((spec.tiling, spec.offset), ([4.0, 2.0], [0.5, 0.25]));
    assert_eq!(spec.uv1_textures, 0b10001, "its base color's and its occlusion's bits");
    assert!(spec.vertex_colors);
    assert_eq!(
        spec.metallic,
        MaterialSpec::default().metallic,
        "what is not said starts as Bevy's"
    );
    assert_eq!(
        textures,
        [Some("textures/wall.png".into()), None, None, Some("textures/bumps.png".into()), None]
    );

    let mut written = MaterialFile::new();
    written.write_standard(&spec, textures);
    assert_eq!(
        written.to_text(),
        r#"{
  "abyssMaterial": 1,
  "shader": "standard",
  "textures": {
    "base_color": "textures/wall.png",
    "normal_map": "textures/bumps.png"
  },
  "values": {
    "alpha_cutoff": 0.25,
    "alpha_mode": "mask",
    "base_color": [0.5, 0.25, 0, 1],
    "double_sided": false,
    "emissive": [0, 0, 0, 1],
    "flip_normal_map_y": false,
    "metallic": 0,
    "offset": [0.5, 0.25],
    "perceptual_roughness": 0.75,
    "reflectance": 0.5,
    "tiling": [4, 2],
    "unlit": true,
    "uv1_textures": ["base_color", "occlusion"],
    "vertex_colors": true
  }
}
"#
    );
    assert_eq!(
        MaterialFile::parse("red.mat", &written.to_text())
            .unwrap()
            .standard("red.mat", &AssetIndex::default())
            .unwrap()
            .0,
        spec
    );

    // None on the second set says nothing of it.
    written.write_standard(&MaterialSpec { uv1_textures: 0, ..spec }, Default::default());
    assert!(!written.to_text().contains("uv1_textures"), "{}", written.to_text());
}

/// What is not a material file, or says what cannot be, is refused naming the file and what.
#[test]
fn what_a_file_cannot_say_is_refused_by_name() {
    let refused = |text: &str| match MaterialFile::parse("bad.mat", text) {
        Err(AbyssError::InvalidMaterial(why)) => why,
        other => panic!("{text} was not refused: {other:?}"),
    };

    assert!(refused("{ nope").contains("`bad.mat` is not JSON"));
    assert!(refused("[1, 2]").contains("not a JSON object"));
    assert!(
        refused(r#"{ "shader": "standard" }"#).contains(r#"does not say `"abyssMaterial": 1`"#)
    );
    assert!(
        refused(r#"{ "abyssMaterial": 9 }"#)
            .contains("version 9, and this build reads version 1 alone")
    );
    assert!(
        refused(r#"{ "abyssMaterial": 1, "shader": "glow.wgsl" }"#)
            .contains("neither `standard` nor a file of a `shaders` folder")
    );
    assert!(
        refused(r#"{ "abyssMaterial": 1, "values": [1] }"#)
            .contains("`values` that is not an object")
    );
    assert!(
        refused(r#"{ "abyssMaterial": 1, "textures": { "base_color": 4 } }"#)
            .contains("`base_color` as 4, not a path")
    );

    let standard = |values: Value| {
        let text = json!({ "abyssMaterial": 1, "values": values }).to_string();
        match MaterialFile::parse("bad.mat", &text)
            .unwrap()
            .standard("bad.mat", &AssetIndex::default())
        {
            Err(AbyssError::InvalidMaterial(why)) => why,
            other => panic!("{text} was not refused: {other:?}"),
        }
    };

    assert!(
        standard(json!({ "base_color": [1, 1, 1] }))
            .contains("`base_color` as something other than 4 numbers")
    );
    assert!(
        standard(json!({ "tiling": [2] })).contains("`tiling` as something other than 2 numbers")
    );
    assert!(
        standard(json!({ "offset": 0.5 })).contains("`offset` as something other than 2 numbers")
    );
    assert!(
        standard(json!({ "metallic": "shiny" }))
            .contains("`metallic` as something other than a number")
    );
    assert!(
        standard(json!({ "unlit": 1 })).contains("`unlit` as something other than true or false")
    );
    let slots = standard(json!({ "uv1_textures": ["occlusion", "albedo"] }));
    assert!(
        slots.contains(r#"naming "albedo", which is not one of `base_color`, `emissive`"#),
        "{slots}"
    );
    assert!(
        standard(json!({ "uv1_textures": "occlusion" }))
            .contains("`uv1_textures` as something other than a list of slots")
    );
    let rule = standard(json!({ "alpha_mode": "foggy" }));
    assert!(rule.contains("as `foggy`, which is not one of `opaque`, `mask`, `blend`"), "{rule}");
}

fn param(name: &str, kind: FieldKind, count: u32) -> ShaderParam {
    ShaderParam {
        name: name.into(),
        offset: 0,
        kind,
        count,
        color: false,
        hdr: false,
        range: None,
        start: vec![0; count as usize],
    }
}

/// A shader's value is read as the kind its shader gives it - a float's bits, an integer's - and
/// one of the wrong shape is not read at all.
#[test]
fn a_shader_s_value_is_read_as_its_kind() {
    let speed = param("speed", FieldKind::F32, 1);
    let tiling = param("tiling", FieldKind::F32, 2);
    let count = param("count", FieldKind::I32, 1);
    let mask = param("mask", FieldKind::U32, 1);

    assert_eq!(words(&speed, &json!(2.5)), Some(vec![2.5f32.to_bits()]));
    assert_eq!(words(&speed, &json!([2.5])), Some(vec![2.5f32.to_bits()]));
    assert_eq!(words(&tiling, &json!([2, 3])), Some(vec![2.0f32.to_bits(), 3.0f32.to_bits()]));
    assert_eq!(words(&count, &json!(-4)), Some(vec![(-4i32) as u32]));
    assert_eq!(words(&mask, &json!(7)), Some(vec![7]));

    assert_eq!(words(&tiling, &json!(2)), None, "two numbers, not one");
    assert_eq!(words(&tiling, &json!([1, 2, 3])), None);
    assert_eq!(words(&mask, &json!(-1)), None, "no negative unsigned number");
    assert_eq!(words(&count, &json!(1.5)), None, "a whole number");
    assert_eq!(words(&speed, &json!("fast")), None);

    assert_eq!(value_of(&speed, &[0.1f32.to_bits()]).to_string(), "0.1", "as short as says it");
    assert_eq!(value_of(&speed, &[3.0f32.to_bits()]).to_string(), "3");
    assert_eq!(value_of(&tiling, &[2.0f32.to_bits(), (-0.5f32).to_bits()]), json!([2, -0.5]));
    assert_eq!(value_of(&count, &[(-4i32) as u32]), json!(-4));
    assert_eq!(value_of(&mask, &[u32::MAX]), json!(u32::MAX));
}

/// What a file says that its shader does not take is kept and written back, so a material
/// switched from one shader to another and back keeps what the first took.
#[test]
fn what_a_shader_does_not_take_is_kept() {
    let mut file = MaterialFile::parse(
        "red.mat",
        r#"{ "abyssMaterial": 1, "shader": "shaders/glow.wgsl", "note": "kept",
             "values": { "speed": 4, "base_color": [1, 0, 0, 1] } }"#,
    )
    .unwrap();

    assert_eq!(file.shader().as_deref(), Some("glow.wgsl"));
    let given = file.shader_values("red.mat", &[param("speed", FieldKind::F32, 1)]).unwrap();
    assert_eq!(given.get("speed"), Some(&vec![4.0f32.to_bits()]));
    assert_eq!(given.len(), 1, "only what the shader takes");

    file.set_shader(None);
    assert_eq!(
        file.standard("red.mat", &AssetIndex::default()).unwrap().0.base_color,
        [1.0, 0.0, 0.0, 1.0]
    );

    let text = file.to_text();
    assert!(text.contains(r#""note": "kept""#), "{text}");
    assert!(text.contains(r#""speed": 4"#), "{text}");
    assert!(text.contains(r#""shader": "standard""#), "{text}");

    let Err(AbyssError::InvalidMaterial(why)) =
        file.shader_values("red.mat", &[param("speed", FieldKind::I32, 2)])
    else {
        panic!("a value of the wrong shape is refused");
    };
    assert!(
        why.contains("gives `speed` as 4, and its shader takes 2 of a whole number each"),
        "{why}"
    );
}

/// A material file is one by its extension, whatever its case.
#[test]
fn a_material_file_is_one_by_its_extension() {
    assert!(is_material_file("materials/red.mat"));
    assert!(is_material_file("RED.MAT"));
    assert!(!is_material_file("red.material"));
    assert!(!is_material_file("models/pyramid.gltf#Materials/Stone"));
    assert!(!is_material_file("mat"));
}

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

const RIM: &str = "import bevy_pbr::render::forward_io::VertexOutput;

struct Params {
    speed: f32,
}

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    return vec4<f32>(params.speed);
}
";

/// A world reading files from a project folder of its own: `assets/materials`, and `shaders`.
fn project(name: &str) -> (AbyssWorld, std::path::PathBuf) {
    let root = std::env::temp_dir().join(format!("abyss-material-file-{name}"));
    let _ = std::fs::remove_dir_all(&root);
    std::fs::create_dir_all(root.join("assets").join("materials")).expect("a temp directory");
    std::fs::create_dir_all(root.join("shaders")).expect("a temp directory");
    std::fs::write(root.join("shaders").join("glow.wgsl"), GLOW).expect("the fixture");
    std::fs::write(root.join("shaders").join("rim.wgsl"), RIM).expect("the fixture");

    let assets = root.join("assets");
    let world = AbyssWorld::with(&WorldSetup::assets(Some(assets.to_str().unwrap()))).unwrap();
    (world, root)
}

/// Writes `materials/<name>` in the project.
fn write(root: &std::path::Path, name: &str, file: Value) {
    std::fs::write(root.join("assets").join("materials").join(name), file.to_string())
        .expect("the fixture");
}

fn floats(world: &AbyssWorld, material: u64, name: &str) -> Vec<f32> {
    world.get_value(material, name).unwrap().into_iter().map(f32::from_bits).collect()
}

/// An entity drawn with `material`, through the command a system's buffer sends.
fn drawn_with(world: &mut AbyssWorld, material: u64) -> bevy_ecs::entity::Entity {
    let mesh = world.mesh_by_name("Cube").unwrap();
    let transform = world.engine_component("Transform").unwrap().id;
    let entity = world.spawn_batch(&[transform], 1).unwrap()[0];

    let mut data = entity.to_bits().to_ne_bytes().to_vec();
    data.extend_from_slice(&mesh.to_ne_bytes());
    data.extend_from_slice(&material.to_ne_bytes());
    let headers = [CommandHeader { kind: 6, archetype: 0, count: 1, data_offset: 0 }];
    // SAFETY: the payload holds one entity id and the mesh and material ids SetMesh takes.
    unsafe { apply(world, &headers, data.as_ptr(), data.len()) }.unwrap();
    entity
}

/// A material file is read at once and known by its path, once for one file; Bevy's own surface
/// is a material of that kind.
#[test]
fn a_material_file_is_read_and_known_by_its_path() {
    let (mut world, root) = project("read");
    write(
        &root,
        "red.mat",
        json!({ "abyssMaterial": 1, "values": { "base_color": [1, 0, 0, 1] } }),
    );

    let red = world.load_material("materials/red.mat").unwrap();

    assert_eq!(AssetKind::of(red), Some(AssetKind::Material));
    assert_eq!(world.material_spec(red).unwrap().base_color, [1.0, 0.0, 0.0, 1.0]);
    assert_eq!(world.asset_path(red).unwrap(), "materials/red.mat");
    assert_eq!(world.asset_state(red).unwrap(), AssetState::Loaded);
    assert_eq!(world.load_material("materials/red.mat").unwrap(), red, "one file, one id");

    let Err(AbyssError::InvalidMaterial(why)) = world.load_material("materials/none.mat") else {
        panic!("a file that is not there is refused");
    };
    assert!(why.contains("`materials/none.mat` cannot be read"), "{why}");
}

/// A material file naming a game's shader is a material running it, with the values and the
/// image the file gives and the rest as the shader starts them.
#[test]
fn a_material_file_runs_the_shader_it_names() {
    let (mut world, root) = project("shaded");
    write(
        &root,
        "hot.mat",
        json!({ "abyssMaterial": 1, "shader": "shaders/glow.wgsl",
                "values": { "color": [1, 0.5, 0, 1], "count": -3 },
                "textures": { "base_texture": "textures/stone.png" } }),
    );

    let hot = world.load_material("materials/hot.mat").unwrap();

    assert_eq!(AssetKind::of(hot), Some(AssetKind::ShaderMaterial));
    assert_eq!(world.shader_of(hot).unwrap(), Some(world.load_shader("glow.wgsl").unwrap()));
    let half = crate::material_values::srgb_to_linear(0.5);
    assert_eq!(floats(&world, hot, "color"), [1.0, half, 0.0, 1.0], "the file's sRGB, held linear");
    assert_eq!(floats(&world, hot, "speed"), [2.0], "as the shader starts it");
    assert_eq!(world.get_value(hot, "count").unwrap(), [(-3i32) as u32]);
    assert_eq!(world.asset_state(hot).unwrap(), AssetState::Loaded);

    let stone = world.load_image("textures/stone.png").unwrap();
    let materials = world.bevy_world().resource::<Assets<ShaderMaterial>>();
    let running = materials.get(&world.assets().shaded_handle(hot).unwrap()).unwrap();
    assert_eq!(running.texture_0, Some(world.assets().image(stone).unwrap()));

    write(
        &root,
        "bad.mat",
        json!({ "abyssMaterial": 1, "shader": "shaders/glow.wgsl", "values": { "count": 1.5 } }),
    );
    let Err(AbyssError::InvalidMaterial(why)) = world.load_material("materials/bad.mat") else {
        panic!("a value its shader cannot take is refused");
    };
    assert!(why.contains("`materials/bad.mat` gives `count` as 1.5"), "{why}");
}

/// A shader's material is drawn from both sides where its file's `double_sided` says so, and from
/// one where it says nothing, which is what it writes then; anything but true or false is refused.
#[test]
fn a_shader_s_material_is_drawn_from_the_sides_its_file_says() {
    let (mut world, root) = project("shaded-sides");
    write(
        &root,
        "water.mat",
        json!({ "abyssMaterial": 1, "shader": "shaders/glow.wgsl", "values": { "double_sided": true } }),
    );
    let water = world.load_material("materials/water.mat").unwrap();
    assert!(world.shader_double_sided(water).unwrap());
    assert!(world.material_file_text(water).unwrap().contains("\"double_sided\": true"));

    world.set_shader_double_sided(water, false).unwrap();
    assert!(
        !world.material_file_text(water).unwrap().contains("double_sided"),
        "one side says nothing"
    );

    write(
        &root,
        "bad.mat",
        json!({ "abyssMaterial": 1, "shader": "shaders/glow.wgsl", "values": { "double_sided": 1 } }),
    );
    let Err(AbyssError::InvalidMaterial(why)) = world.load_material("materials/bad.mat") else {
        panic!("a double_sided that is not true or false is refused");
    };
    assert!(why.contains("`materials/bad.mat` gives `double_sided` as 1"), "{why}");
}

/// A shader's material is drawn as its file's `alpha_mode` says, opaque where it says none, and
/// said with it again; a rule it does not name is refused, naming the file.
#[test]
fn a_shader_s_material_blends_as_its_file_says() {
    let (mut world, root) = project("shaded-alpha");
    write(
        &root,
        "leaves.mat",
        json!({ "abyssMaterial": 1, "shader": "shaders/glow.wgsl", "values": { "alpha_mode": "mask" } }),
    );
    let leaves = world.load_material("materials/leaves.mat").unwrap();
    assert_eq!(world.shader_alpha(leaves).unwrap(), AlphaKind::Mask);

    write(&root, "hot.mat", json!({ "abyssMaterial": 1, "shader": "shaders/glow.wgsl" }));
    let hot = world.load_material("materials/hot.mat").unwrap();
    assert_eq!(world.shader_alpha(hot).unwrap(), AlphaKind::Opaque);
    assert!(!world.material_file_text(hot).unwrap().contains("alpha_mode"), "opaque says nothing");

    world.set_shader_alpha(hot, AlphaKind::Blend).unwrap();
    let text = world.material_file_text(hot).unwrap();
    assert!(text.contains("\"alpha_mode\": \"blend\""), "{text}");
    assert_eq!(
        MaterialFile::parse("hot.mat", &text).unwrap().shader_alpha("hot.mat").unwrap(),
        AlphaKind::Blend
    );

    world.set_shader_alpha(leaves, AlphaKind::Opaque).unwrap();
    assert!(!world.material_file_text(leaves).unwrap().contains("alpha_mode"), "taken out again");

    write(
        &root,
        "hot.mat",
        json!({ "abyssMaterial": 1, "shader": "shaders/glow.wgsl", "values": { "alpha_mode": "add" } }),
    );
    assert_eq!(world.reload_material("materials/hot.mat").unwrap(), Some(hot));
    assert_eq!(world.shader_alpha(hot).unwrap(), AlphaKind::Add, "read again in place");

    for (rule, said) in [
        (json!("glass"), "`glass`, which is not one of"),
        (json!(1), "1, which is not a rule's name"),
    ] {
        write(
            &root,
            "bad.mat",
            json!({ "abyssMaterial": 1, "shader": "shaders/glow.wgsl", "values": { "alpha_mode": rule } }),
        );
        let Err(AbyssError::InvalidMaterial(why)) = world.load_material("materials/bad.mat") else {
            panic!("an alpha mode that names none is refused");
        };
        assert!(
            why.contains("`materials/bad.mat` gives `alpha_mode` as") && why.contains(said),
            "{why}"
        );
    }
}

/// A material file read again changes the material in place, for Bevy's own surface and for a
/// shader's - and from one shader to another, still in place.
#[test]
fn a_material_file_read_again_changes_in_place() {
    let (mut world, root) = project("again");
    write(&root, "red.mat", json!({ "abyssMaterial": 1, "values": { "metallic": 0.25 } }));
    write(
        &root,
        "hot.mat",
        json!({ "abyssMaterial": 1, "shader": "shaders/glow.wgsl", "values": { "speed": 5 } }),
    );
    let red = world.load_material("materials/red.mat").unwrap();
    let hot = world.load_material("materials/hot.mat").unwrap();

    write(&root, "red.mat", json!({ "abyssMaterial": 1, "values": { "metallic": 1 } }));
    assert_eq!(world.reload_material("materials/red.mat").unwrap(), Some(red));
    assert_eq!(world.material_spec(red).unwrap().metallic, 1.0);
    assert_eq!(world.asset_path(red).unwrap(), "materials/red.mat", "still the file's");

    write(&root, "hot.mat", json!({ "abyssMaterial": 1, "shader": "shaders/glow.wgsl" }));
    assert_eq!(world.reload_material("materials/hot.mat").unwrap(), Some(hot));
    assert_eq!(floats(&world, hot, "speed"), [2.0], "what the file no longer says starts over");

    write(
        &root,
        "hot.mat",
        json!({ "abyssMaterial": 1, "shader": "shaders/rim.wgsl", "values": { "speed": 7 } }),
    );
    assert_eq!(world.reload_material("materials/hot.mat").unwrap(), Some(hot));
    assert_eq!(world.shader_of(hot).unwrap(), Some(world.load_shader("rim.wgsl").unwrap()));
    assert_eq!(floats(&world, hot, "speed"), [7.0]);

    assert_eq!(world.reload_material("materials/never.mat").unwrap(), None, "never read");
    assert_eq!(world.reload_material("models/pyramid.gltf#Materials/Stone").unwrap(), None);
}

/// A file that cannot be read again leaves its material as it was.
#[test]
fn a_material_file_saved_half_typed_keeps_what_it_was() {
    let (mut world, root) = project("half");
    write(&root, "red.mat", json!({ "abyssMaterial": 1, "values": { "metallic": 0.25 } }));
    let red = world.load_material("materials/red.mat").unwrap();

    std::fs::write(
        root.join("assets/materials/red.mat"),
        "{ \"abyssMaterial\": 1, \"values\": { \"meta",
    )
    .unwrap();
    assert!(matches!(
        world.reload_material("materials/red.mat"),
        Err(AbyssError::InvalidMaterial(_))
    ));
    assert_eq!(world.material_spec(red).unwrap().metallic, 0.25);
    assert_eq!(world.load_material("materials/red.mat").unwrap(), red, "still the file's");
}

/// A file switched between Bevy's own surface and a shader is a new id, and everything drawn
/// with the old one - switched off or not - is drawn with the new one; the old one goes.
#[test]
fn a_file_switched_to_a_shader_moves_what_is_drawn_with_it() {
    let (mut world, root) = project("switch");
    write(
        &root,
        "red.mat",
        json!({ "abyssMaterial": 1, "values": { "base_color": [1, 0, 0, 1] } }),
    );
    let red = world.load_material("materials/red.mat").unwrap();
    let on = drawn_with(&mut world, red);
    let off = drawn_with(&mut world, red);
    world.bevy_world_mut().entity_mut(off).insert(Disabled);

    write(
        &root,
        "red.mat",
        json!({ "abyssMaterial": 1, "shader": "shaders/glow.wgsl", "values": { "base_color": [1, 0, 0, 1] } }),
    );
    let shaded = world.reload_material("materials/red.mat").unwrap().unwrap();

    assert_ne!(shaded, red);
    assert_eq!(AssetKind::of(shaded), Some(AssetKind::ShaderMaterial));
    assert_eq!(world.material_of(on), Some(shaded));
    assert_eq!(world.material_of(off), Some(shaded), "switched off, and moved too");
    assert!(world.bevy_world().get::<MeshMaterial3d<StandardMaterial>>(on).is_none());
    assert_eq!(world.asset_path(shaded).unwrap(), "materials/red.mat");
    assert_eq!(world.load_material("materials/red.mat").unwrap(), shaded);
    assert_eq!(world.asset_path(red).unwrap(), "", "no longer the file's");

    world.tick();
    world.update_bevy().unwrap();
    world.tick();
    assert_eq!(world.asset_state(red).unwrap(), AssetState::Unloaded, "nothing held it");

    // And back, keeping the color the shader did not take.
    write(
        &root,
        "red.mat",
        json!({ "abyssMaterial": 1, "values": { "base_color": [1, 0, 0, 1] } }),
    );
    let standard = world.reload_material("materials/red.mat").unwrap().unwrap();
    assert_eq!(AssetKind::of(standard), Some(AssetKind::Material));
    assert_eq!(world.material_of(on), Some(standard));
    assert_eq!(world.material_spec(standard).unwrap().base_color, [1.0, 0.0, 0.0, 1.0]);
}

/// A material is said as a file says it: its shader, what it holds now, and its images by their
/// paths - keeping what the file said that the shader does not take.
#[test]
fn a_material_is_said_as_its_file_says_it() {
    let (mut world, root) = project("text");
    write(
        &root,
        "red.mat",
        json!({ "abyssMaterial": 1, "values": { "metallic": 0.25, "speed": 9 } }),
    );
    let red = world.load_material("materials/red.mat").unwrap();

    let spec = MaterialSpec { metallic: 0.5, ..world.material_spec(red).unwrap() };
    world.update_material(red, &spec).unwrap();
    let text = world.material_file_text(red).unwrap();
    assert!(text.contains("\"metallic\": 0.5"), "{text}");
    assert!(text.contains("\"speed\": 9"), "kept: {text}");
    assert_eq!(
        MaterialFile::parse("red.mat", &text)
            .unwrap()
            .standard("red.mat", &AssetIndex::default())
            .unwrap()
            .0,
        spec
    );

    write(
        &root,
        "hot.mat",
        json!({ "abyssMaterial": 1, "shader": "shaders/glow.wgsl", "textures": { "base_texture": "textures/stone.png" } }),
    );
    let hot = world.load_material("materials/hot.mat").unwrap();
    world.set_value(hot, "count", &[(-2i32) as u32]).unwrap();
    let text = world.material_file_text(hot).unwrap();
    assert!(text.contains("\"shader\": \"shaders/glow.wgsl\""), "{text}");
    assert!(text.contains("\"count\": -2"), "{text}");
    assert!(text.contains("\"speed\": 2"), "{text}");
    assert!(text.contains("\"base_texture\": \"textures/stone.png\""), "{text}");

    // An image made from pixels has no path, so its slot is written empty.
    let made = world.create_image(1, 1, &[1, 2, 3, 255], crate::asset::ImageColor::Srgb).unwrap();
    world.set_texture(hot, "base_texture", made).unwrap();
    assert!(!world.material_file_text(hot).unwrap().contains("base_texture"));

    // One made in code is said as a new file for it would say it.
    let made = world.create_material(&MaterialSpec::default()).unwrap();
    let text = world.material_file_text(made).unwrap();
    assert_eq!(
        MaterialFile::parse("new.mat", &text)
            .unwrap()
            .standard("new.mat", &AssetIndex::default())
            .unwrap()
            .0,
        MaterialSpec::default()
    );
}

/// A copy of a file's material is not the file's: it has no path, and changing it leaves the
/// file's alone.
#[test]
fn a_copy_of_a_file_s_material_is_its_own() {
    let (mut world, root) = project("copy");
    write(&root, "red.mat", json!({ "abyssMaterial": 1, "values": { "metallic": 0.25 } }));
    let red = world.load_material("materials/red.mat").unwrap();

    let copy = world.copy_material(red).unwrap();
    assert_eq!(world.asset_path(copy).unwrap(), "");
    world
        .update_material(copy, &MaterialSpec { metallic: 1.0, ..MaterialSpec::default() })
        .unwrap();

    assert_eq!(world.material_spec(red).unwrap().metallic, 0.25);
    assert_eq!(world.load_material("materials/red.mat").unwrap(), red);
    assert_ne!(world.material_spec(copy).unwrap(), world.material_spec(red).unwrap());
}

/// A material file let go of and gone is read again by the next load of it, under a new id -
/// one running a shader as much as one of Bevy's own surface.
#[test]
fn a_material_file_let_go_of_and_gone_loads_again_as_a_new_id() {
    let (mut world, root) = project("gone");
    write(&root, "red.mat", json!({ "abyssMaterial": 1, "values": { "metallic": 0.25 } }));
    write(
        &root,
        "hot.mat",
        json!({ "abyssMaterial": 1, "shader": "shaders/glow.wgsl", "values": { "speed": 5 } }),
    );

    for path in ["materials/red.mat", "materials/hot.mat"] {
        let first = world.load_material(path).unwrap();
        world.release_asset(first).unwrap();
        world.tick();
        assert_eq!(world.asset_state(first).unwrap(), AssetState::Unloaded, "{path}");

        let again = world.load_material(path).unwrap();

        assert_ne!(again, first, "{path}");
        assert_eq!(AssetKind::of(again), AssetKind::of(first), "{path}");
        assert_eq!(world.asset_path(again).unwrap(), path);
        assert_eq!(world.asset_state(again).unwrap(), AssetState::Loaded, "{path}");
    }
    let hot = world.load_material("materials/hot.mat").unwrap();
    assert_eq!(floats(&world, hot, "speed"), [5.0], "read again, not started over");
}

/// A file names a package's shader by its path after the package's id and its `shaders` folder, and
/// is read as naming that shader in its package's folder; one set is written that way.
#[test]
fn a_file_names_a_packages_shader() {
    let file = MaterialFile::parse(
        "rock.mat",
        r#"{ "abyssMaterial": 1, "shader": "acme.demo://shaders/fx/stripes.wgsl" }"#,
    )
    .unwrap();
    assert_eq!(file.shader().as_deref(), Some("acme.demo://fx/stripes.wgsl"));

    let mut file = MaterialFile::parse("rock.mat", r#"{ "abyssMaterial": 1 }"#).unwrap();
    file.set_shader(Some("acme.demo://fx/stripes.wgsl"));
    assert!(
        file.to_text().contains(r#""shader": "acme.demo://shaders/fx/stripes.wgsl""#),
        "{}",
        file.to_text()
    );
    assert!(
        MaterialFile::parse(
            "rock.mat",
            r#"{ "abyssMaterial": 1, "shader": "acme.demo://fx.wgsl" }"#
        )
        .is_err()
    );
}

/// A package's material file runs its package's shader, each read from the package's folder by its
/// path there; the game has no shader of that name.
#[test]
fn a_packages_material_runs_its_packages_shader() {
    let (mut world, root) = project("package");
    let package = root.join("packages").join("acme.demo");
    std::fs::create_dir_all(package.join("assets").join("materials")).expect("a temp directory");
    std::fs::create_dir_all(package.join("shaders")).expect("a temp directory");
    std::fs::write(package.join("shaders").join("stripes.wgsl"), GLOW).expect("the fixture");
    std::fs::write(
        package.join("assets").join("materials").join("hot.mat"),
        json!({ "abyssMaterial": 1, "shader": "acme.demo://shaders/stripes.wgsl" }).to_string(),
    )
    .expect("the fixture");
    world.put_package("acme.demo", &package).unwrap();

    let hot = world.load_material("acme.demo://materials/hot.mat").unwrap();
    let stripes = world.load_shader("acme.demo://stripes.wgsl").unwrap();
    assert_eq!(world.shader_of(hot).unwrap(), Some(stripes));
    assert!(matches!(world.load_shader("stripes.wgsl"), Err(AbyssError::InvalidShader(_))));
}

/// A file switched to a shader while a game plays, and Stop: what was drawn with the file's
/// material is drawn with the file's material as it is now, the shader's, not the one Play's
/// snapshot held from before, which is no longer the file's - and an undo the same.
#[test]
fn stop_puts_back_a_files_material_as_the_file_is_now() {
    let (mut world, root) = project("switch-while-playing");
    write(
        &root,
        "red.mat",
        json!({ "abyssMaterial": 1, "values": { "base_color": [1, 0, 0, 1] } }),
    );
    let red = world.load_material("materials/red.mat").unwrap();
    let on = drawn_with(&mut world, red);
    let mut played = world.snapshot(&[]).unwrap();

    write(
        &root,
        "red.mat",
        json!({ "abyssMaterial": 1, "shader": "shaders/glow.wgsl", "values": { "base_color": [1, 0, 0, 1] } }),
    );
    let shaded = world.reload_material("materials/red.mat").unwrap().unwrap();
    assert_eq!(world.material_of(on), Some(shaded));

    world.restore(&mut played).unwrap();
    assert_eq!(world.material_of(on), Some(shaded), "the file's as it is now");
    assert!(world.bevy_world().get::<MeshMaterial3d<StandardMaterial>>(on).is_none());
    drop(played);
    world.tick();
    world.update_bevy().unwrap();
    world.tick();
    assert_eq!(world.asset_state(red).unwrap(), AssetState::Unloaded, "nothing holds the old one");
    assert_ne!(
        world.asset_state(shaded).unwrap(),
        AssetState::Unloaded,
        "the world holds the file's"
    );
    assert_eq!(world.load_material("materials/red.mat").unwrap(), shaded);

    // Switched back while the shader's was the file's: put back again, the file's once more.
    let mut undone = world.snapshot(&[]).unwrap();
    write(
        &root,
        "red.mat",
        json!({ "abyssMaterial": 1, "values": { "base_color": [1, 0, 0, 1] } }),
    );
    let standard = world.reload_material("materials/red.mat").unwrap().unwrap();
    world.restore(&mut undone).unwrap();
    assert_eq!(world.material_of(on), Some(standard));
    assert_eq!(world.asset_path(standard).unwrap(), "materials/red.mat");
}

/// What a game does to a material as it plays is put back as it stops: a material file's read again
/// from its file, which keeps what the Inspector saved to it meanwhile, and a material of no file's
/// as it was when play began; a tween of one still running is stopped, not left to move it on. An
/// undo's snapshot keeps no materials, and puts none back.
#[test]
fn stop_puts_back_what_the_game_did_to_a_material() {
    let (mut world, root) = project("played-values");
    let hot_file = |color: [f32; 4]| json!({ "abyssMaterial": 1, "shader": "shaders/glow.wgsl", "values": { "speed": 2, "color": color } });
    write(&root, "hot.mat", hot_file([1.0, 0.5, 0.0, 1.0]));
    write(
        &root,
        "red.mat",
        json!({ "abyssMaterial": 1, "values": { "base_color": [1, 0, 0, 1], "metallic": 0 } }),
    );
    let hot = world.load_material("materials/hot.mat").unwrap();
    let red = world.load_material("materials/red.mat").unwrap();
    let made = world.create_material(&MaterialSpec::default()).unwrap();
    world.set_value(made, "roughness", &[0.25f32.to_bits()]).unwrap();
    let bits = |numbers: &[f32]| numbers.iter().map(|number| number.to_bits()).collect::<Vec<_>>();
    let mut played = world.snapshot_for_play(&[]).unwrap();

    // The game sets values and tweens one as it plays...
    world.set_value(hot, "speed", &bits(&[9.0])).unwrap();
    world.set_value(red, "metallic", &bits(&[1.0])).unwrap();
    world.set_value(made, "roughness", &bits(&[1.0])).unwrap();
    let slow = crate::tween::TweenTiming {
        seconds: 100.0,
        delay: 0.0,
        ease: crate::tween::Ease::Linear,
        loops: 1,
        ping_pong: false,
        unscaled: true,
    };
    let tween = world.start_material_tween(red, "reflectance", &[1.0], Some(&[0.9]), slow).unwrap();
    world.update_bevy().unwrap();
    // ...and the Inspector saves a change of the file's color, which it gives the material too.
    write(&root, "hot.mat", hot_file([0.0, 1.0, 0.0, 1.0]));
    world.set_value(hot, "color", &bits(&[0.0, 1.0, 0.0, 1.0])).unwrap();
    assert!(floats(&world, red, "reflectance")[0] > 0.85, "the tween moved it");

    world.restore(&mut played).unwrap();
    assert_eq!(floats(&world, hot, "speed"), [2.0], "the file's");
    assert_eq!(
        floats(&world, hot, "color"),
        [0.0, 1.0, 0.0, 1.0],
        "what the Inspector saved stays"
    );
    assert_eq!(floats(&world, red, "metallic"), [0.0]);
    assert_eq!(floats(&world, made, "roughness"), [0.25], "a material of no file as it was");
    assert_eq!(crate::tween::state(world.bevy_world(), tween), crate::tween::TweenState::Stopped);
    world.update_bevy().unwrap();
    assert_eq!(
        floats(&world, red, "reflectance"),
        [0.5],
        "put back: Bevy's as the file does not say"
    );
    world.update_bevy().unwrap();
    assert_eq!(floats(&world, red, "reflectance"), [0.5], "and not moved on");

    let mut undo = world.snapshot(&[]).unwrap();
    world.set_value(made, "roughness", &bits(&[0.5])).unwrap();
    world.restore(&mut undo).unwrap();
    assert_eq!(floats(&world, made, "roughness"), [0.5], "an undo's keeps no materials");
}

/// A material file renamed, and then its folder moved, is known by where it is now: the same id,
/// named by its new path, found by it, and changed by an edit of the file there; a shader named
/// like it in the shaders' folder is not moved with it, nor with the folder.
#[test]
fn a_material_file_renamed_or_moved_is_known_where_it_is_now() {
    let (mut world, root) = project("renamed");
    write(
        &root,
        "red.mat",
        json!({ "abyssMaterial": 1, "values": { "base_color": [1, 0, 0, 1] } }),
    );
    let red = world.load_material("materials/red.mat").unwrap();
    let on = drawn_with(&mut world, red);
    let glow = world.load_shader("glow.wgsl").unwrap();

    let materials = root.join("assets").join("materials");
    std::fs::rename(materials.join("red.mat"), materials.join("crimson.mat")).unwrap();
    assert_eq!(world.move_asset_paths("materials/red.mat", "materials/crimson.mat", false), 1);
    assert_eq!(world.asset_path(red).unwrap(), "materials/crimson.mat");
    assert_eq!(world.material_of(on), Some(red));
    assert_eq!(world.load_material("materials/crimson.mat").unwrap(), red);

    // An edit of the file where it is now reaches the material.
    write(
        &root,
        "crimson.mat",
        json!({ "abyssMaterial": 1, "values": { "base_color": [0.5, 0, 0, 1] } }),
    );
    assert_eq!(world.reload_material("materials/crimson.mat").unwrap(), Some(red));
    assert_eq!(world.material_spec(red).unwrap().base_color, [0.5, 0.0, 0.0, 1.0]);
    assert_eq!(world.reload_material("materials/red.mat").unwrap(), None, "nothing there now");

    // Its folder moved, everything in it with it; and not a shader of a name like it.
    std::fs::rename(&materials, root.join("assets").join("surfaces")).unwrap();
    assert_eq!(world.move_asset_paths("materials", "surfaces", false), 1);
    assert_eq!(world.asset_path(red).unwrap(), "surfaces/crimson.mat");
    assert_eq!(
        world.move_asset_paths("glow", "shine", false),
        0,
        "only a whole name, and not a shader"
    );
    assert_eq!(world.move_asset_paths("glow.wgsl", "shine.wgsl", true), 1);
    assert_eq!(world.asset_path(glow).unwrap(), "shine.wgsl");
    assert_eq!(world.asset_path(red).unwrap(), "surfaces/crimson.mat");
}

/// A material file deleted while a mesh is drawn with it: the mesh is drawn magenta by a material
/// that keeps the file's path and says it is missing, which a load of the file now refuses; put
/// back, the file is read into it, the material it says again. Deleted while the game played, Stop
/// puts the missing one back; a file a scene names that was never there has one too, the same
/// for each asking.
#[test]
fn a_material_file_deleted_is_drawn_missing_until_it_is_back() {
    let (mut world, root) = project("missing");
    write(
        &root,
        "red.mat",
        json!({ "abyssMaterial": 1, "values": { "base_color": [1, 0, 0, 1] } }),
    );
    write(&root, "hot.mat", json!({ "abyssMaterial": 1, "shader": "shaders/glow.wgsl" }));
    let red = world.load_material("materials/red.mat").unwrap();
    let hot = world.load_material("materials/hot.mat").unwrap();
    let on = drawn_with(&mut world, red);
    let glowing = drawn_with(&mut world, hot);
    let mut played = world.snapshot(&[]).unwrap();

    let materials = root.join("assets").join("materials");
    std::fs::remove_file(materials.join("red.mat")).unwrap();
    assert_eq!(world.mark_materials_missing("materials/red.mat"), 1);
    let missing = world.material_of(on).unwrap();
    assert_ne!(missing, red);
    assert_eq!(world.asset_state(missing).unwrap(), AssetState::Missing);
    assert_eq!(world.asset_path(missing).unwrap(), "materials/red.mat");
    let magenta = world.material_spec(missing).unwrap();
    assert_eq!((magenta.base_color, magenta.unlit), ([1.0, 0.0, 1.0, 1.0], true));
    assert!(
        world.load_material("materials/red.mat").is_err(),
        "a load of a file that is not there"
    );
    assert_eq!(world.mark_materials_missing("materials/red.mat"), 0, "missing already");

    world.restore(&mut played).unwrap();
    assert_eq!(world.material_of(on), Some(missing), "Stop puts back the missing one");

    // Put back: read into it, the material it says again.
    write(
        &root,
        "red.mat",
        json!({ "abyssMaterial": 1, "values": { "base_color": [1, 0, 0, 1] } }),
    );
    assert_eq!(world.reload_material("materials/red.mat").unwrap(), Some(missing));
    assert_eq!(world.asset_state(missing).unwrap(), AssetState::Loaded);
    assert_eq!(world.material_spec(missing).unwrap().base_color, [1.0, 0.0, 0.0, 1.0]);
    assert_eq!(world.load_material("materials/red.mat").unwrap(), missing);

    // A folder deleted: the shader's material in it too, and back as a shader's.
    std::fs::remove_dir_all(&materials).unwrap();
    assert_eq!(world.mark_materials_missing("materials"), 2);
    let gone = world.material_of(glowing).unwrap();
    assert_eq!(world.asset_state(gone).unwrap(), AssetState::Missing);
    std::fs::create_dir_all(&materials).unwrap();
    write(&root, "hot.mat", json!({ "abyssMaterial": 1, "shader": "shaders/glow.wgsl" }));
    let back = world.reload_material("materials/hot.mat").unwrap().unwrap();
    assert_eq!(AssetKind::of(back), Some(AssetKind::ShaderMaterial));
    assert_eq!(world.material_of(glowing), Some(back));
    assert_eq!(world.asset_state(back).unwrap(), AssetState::Loaded);

    // Never there: one for the path, the same each time.
    let never = world.missing_material("materials/never.mat").unwrap();
    assert_eq!(world.missing_material("materials/never.mat").unwrap(), never);
    assert_eq!(world.asset_state(never).unwrap(), AssetState::Missing);
    assert!(world.missing_material("textures/stone.png").is_err());
}

/// A texture a slot names by its file's identity is found where the file is now, the piece of the
/// file it names kept: an image an importer made of a file that has moved.
#[test]
fn a_texture_of_a_piece_of_a_file_keeps_the_piece_where_the_file_moved() {
    let id = "b612f1ee9f5e49a0b04e2e28e9f37485";
    let text = format!(
        r#"{{ "abyssMaterial": 1, "shader": "standard", "textures": {{ "base_color_texture": "art/hero.ase#Sheet" }}, "ids": {{ "base_color_texture": "{id}" }} }}"#
    );
    let file = MaterialFile::parse("materials/hero.mat", &text).unwrap();
    let index = AssetIndex::parse(&format!("{id}\tart/moved/hero.ase\n")).unwrap();
    assert_eq!(
        file.texture_in("base_color_texture", &index).as_deref(),
        Some("art/moved/hero.ase#Sheet")
    );
    assert_eq!(
        file.texture_in("base_color_texture", &AssetIndex::default()).as_deref(),
        Some("art/hero.ase#Sheet")
    );
}
