//! What an import says of a model besides its meshes - its nodes, materials and textures, for the
//! editor's prefab of it - and the textures it carries, imported beside its meshes.

use std::path::Path;

use bevy_math::{Quat, Vec3};

use super::{Colors, PYRAMID, Part, folder, import, square, write_gltf};
use crate::error::AbyssResult;
use crate::import::{
    ImportAxes, ImportColor, ImportFilter, ImportSettings, ImportTextureType, ImportWrap,
};
use crate::model::scene::{Alpha, Description, settle};
use crate::model::{description_of, gltf, texture_of};

/// What `source` says besides its meshes, read with `settings`: as its reader describes it, then
/// turned and scaled as the import turns and scales it.
fn described(source: &Path, settings: &ImportSettings) -> AbyssResult<Description> {
    let mut described = gltf::describe(source, &gltf::open(source)?)?;
    settle(&mut described, &settings.model()?);
    Ok(described)
}

/// Rewrites a glTF file a test wrote, as `change` says.
pub(super) fn patch(path: &Path, change: impl FnOnce(&mut serde_json::Value)) {
    let mut document: serde_json::Value =
        serde_json::from_slice(&std::fs::read(path).unwrap()).unwrap();
    change(&mut document);
    std::fs::write(path, serde_json::to_vec_pretty(&document).unwrap()).unwrap();
}

/// A PNG of one color, four pixels a side.
pub(super) fn png(color: [u8; 4]) -> Vec<u8> {
    let mut bytes = std::io::Cursor::new(Vec::new());
    image::RgbaImage::from_pixel(4, 4, image::Rgba(color))
        .write_to(&mut bytes, image::ImageFormat::Png)
        .unwrap();
    bytes.into_inner()
}

/// `bytes` as a `data:` URI of the media type `kind`.
pub(super) fn data_uri(kind: &str, bytes: &[u8]) -> String {
    format!(
        "data:{kind};base64,{}",
        base64::Engine::encode(&base64::engine::general_purpose::STANDARD, bytes)
    )
}

/// The sample's pyramid is one node drawing one mesh in a stone material, its tiles a texture it
/// carries, all named and labeled as Bevy's loader names and labels them.
#[test]
fn the_pyramid_is_described_as_bevy_s_loader_spawns_it() {
    let root = folder("describe-pyramid");
    let source = root.join("pyramid.gltf");
    std::fs::write(&source, PYRAMID).unwrap();

    let described = described(&source, &ImportSettings::default()).unwrap();
    assert_eq!(described.scene.as_deref(), Some("Pyramid"));
    assert_eq!(described.roots, [0]);

    let node = &described.nodes[0];
    assert_eq!((node.name.as_str(), node.mesh), ("Pyramid", Some(0)));
    assert_eq!(
        (node.translation, node.rotation, node.scale),
        ([0.0; 3], [0.0, 0.0, 0.0, 1.0], [1.0; 3])
    );

    let primitive = &described.meshes[0].primitives[0];
    assert_eq!(
        (primitive.label.as_str(), primitive.name.as_str(), primitive.material),
        ("Mesh0/Primitive0", "Pyramid.Stone", Some(0))
    );

    let stone = &described.materials[0];
    assert_eq!((stone.name.as_deref(), stone.label.as_str()), (Some("Stone"), "Material0"));
    assert_eq!(stone.base_color, [0.82, 0.8, 0.76, 1.0]);
    assert_eq!((stone.metallic, stone.roughness), (0.0, 0.75));
    assert_eq!(stone.base_color_texture, Some(0));
    assert_eq!((stone.alpha, stone.double_sided, stone.unlit), (Alpha::Opaque, false, false));

    let tiles = &described.textures[0];
    assert_eq!((tiles.label.as_str(), tiles.file.as_deref()), ("Texture0", None));
    assert_eq!(tiles.settings.filter, ImportFilter::Trilinear as u32, "LINEAR_MIPMAP_LINEAR");
    assert_eq!(tiles.settings.wrap, ImportWrap::Default as u32, "REPEAT, which is nothing said");
    assert_eq!(tiles.settings.wrap_v, ImportWrap::Default as u32, "down as across");
    assert_eq!(tiles.settings.color, ImportColor::AsFormat as u32, "color, so sRGB");
}

/// A node the file does not name is named as the loader names it; its children are its own, and a
/// matrix is taken apart as Bevy takes it apart.
#[test]
fn nodes_are_named_and_placed_as_the_loader_places_them() {
    let root = folder("describe-nodes");
    let source = root.join("kit.gltf");
    write_gltf(&source, &[("Floor", vec![square()])], false);
    patch(&source, |document| {
        document["nodes"] = serde_json::json!([
            { "name": "Shelf", "children": [1], "translation": [1.0, 2.0, 3.0] },
            { "mesh": 0, "matrix": [2.0, 0.0, 0.0, 0.0, 0.0, 2.0, 0.0, 0.0, 0.0, 0.0, 2.0, 0.0, 5.0, 6.0, 7.0, 1.0] },
        ]);
        document["scenes"] = serde_json::json!([{ "nodes": [0] }]);
    });

    let described = described(&source, &ImportSettings::default()).unwrap();
    assert_eq!(described.scene, None);
    assert_eq!(described.roots, [0]);
    assert_eq!(described.nodes[0].children, [1]);
    assert_eq!(described.nodes[0].translation, [1.0, 2.0, 3.0]);

    let unnamed = &described.nodes[1];
    assert_eq!(unnamed.name, "GltfNode1");
    assert_eq!((unnamed.translation, unnamed.scale), ([5.0, 6.0, 7.0], [2.0; 3]));
}

/// A file with no scene spawns every node nobody parents, in its order.
#[test]
fn without_a_scene_every_node_nobody_parents_is_at_the_top() {
    let root = folder("describe-sceneless");
    let source = root.join("kit.gltf");
    write_gltf(&source, &[("Floor", vec![square()])], false);
    patch(&source, |document| {
        let object = document.as_object_mut().unwrap();
        object.remove("scene");
        object.remove("scenes");
        document["nodes"] =
            serde_json::json!([{ "mesh": 0 }, { "children": [0] }, { "name": "Lamp" }]);
    });

    assert_eq!(described(&source, &ImportSettings::default()).unwrap().roots, [1, 2]);
}

/// Turning the axes turns each node with its meshes, and the Scale Factor scales each translation
/// with every position: a point of the model lands where the whole model, half turned about Y and
/// scaled, puts it.
#[test]
fn the_axes_and_the_scale_factor_move_the_model_as_a_whole() {
    let root = folder("describe-axes");
    let source = root.join("arm.gltf");
    write_gltf(&source, &[("Floor", vec![square()])], false);

    let turn = Quat::from_euler(bevy_math::EulerRot::XYZ, 0.3, 0.7, 1.1);
    patch(&source, |document| {
        document["nodes"] = serde_json::json!([
            { "name": "Arm", "mesh": 0, "translation": [1.0, 2.0, 3.0], "rotation": turn.to_array() },
        ]);
        document["scenes"] = serde_json::json!([{ "nodes": [0] }]);
    });

    let settings = ImportSettings {
        axes: ImportAxes::Convert as u32,
        scale: 2.0f32.to_bits(),
        ..Default::default()
    };
    let arm = described(&source, &settings).unwrap().nodes.remove(0);
    assert_eq!(arm.translation, [-2.0, 4.0, -6.0]);

    // A corner of the floor, as the file places it and as the import does: the mesh's own corner
    // is turned and scaled as the import turns and scales positions.
    let corner = Vec3::new(1.0, 0.0, 1.0);
    let filed = Vec3::new(1.0, 2.0, 3.0) + turn * corner;
    let imported_corner = Vec3::new(-corner.x, corner.y, -corner.z) * 2.0;
    let placed = Vec3::from(arm.translation) + Quat::from_array(arm.rotation) * imported_corner;

    let whole = Quat::from_rotation_y(std::f32::consts::PI) * (filed * 2.0);
    assert!(placed.abs_diff_eq(whole, 1e-5), "{placed} where {whole} was wanted");
}

/// glTF's nodes are a tree; one reached twice is refused, as Bevy's loader refuses it.
#[test]
fn a_node_reached_twice_is_refused() {
    let root = folder("describe-twice");
    let source = root.join("kit.gltf");
    write_gltf(&source, &[("Floor", vec![square()])], false);
    patch(&source, |document| {
        document["nodes"] =
            serde_json::json!([{ "children": [2] }, { "children": [2] }, { "mesh": 0 }]);
        document["scenes"] = serde_json::json!([{ "nodes": [0, 1] }]);
    });

    let refused = described(&source, &ImportSettings::default()).unwrap_err().to_string();
    assert!(refused.contains("node 2 is reached twice"), "{refused}");
}

/// A material's numbers are Bevy's: its emissive color times its strength, its alpha's rule and
/// cutoff, both faces and no lighting where the file says; a primitive without one has none, and
/// is named after its mesh alone.
#[test]
fn materials_are_described_as_bevy_s_loader_makes_them() {
    let root = folder("describe-materials");
    let source = root.join("kit.gltf");
    write_gltf(&source, &[("Floor", vec![square(), square()])], false);
    patch(&source, |document| {
        document["meshes"][0]["primitives"][0]["material"] = 0.into();
        document["materials"] = serde_json::json!([{
            "name": "Glow",
            "emissiveFactor": [1.0, 0.5, 0.0],
            "alphaMode": "MASK",
            "alphaCutoff": 0.25,
            "doubleSided": true,
            "extensions": {
                "KHR_materials_emissive_strength": { "emissiveStrength": 4.0 },
                "KHR_materials_unlit": {},
            },
        }]);
        document["extensionsUsed"] =
            serde_json::json!(["KHR_materials_emissive_strength", "KHR_materials_unlit"]);
    });

    let described = described(&source, &ImportSettings::default()).unwrap();
    let glow = &described.materials[0];
    assert_eq!(glow.emissive, [4.0, 2.0, 0.0]);
    assert_eq!((glow.alpha, glow.alpha_cutoff), (Alpha::Mask, 0.25));
    assert_eq!((glow.double_sided, glow.unlit), (true, true));
    assert_eq!(glow.base_color, [1.0; 4], "glTF's default color");

    let primitives = &described.meshes[0].primitives;
    assert_eq!((primitives[0].name.as_str(), primitives[0].material), ("Floor.Glow", Some(0)));
    assert_eq!((primitives[1].name.as_str(), primitives[1].material), ("Floor", None));
}

/// Where a file moves its textures, KHR_texture_transform, is its material's tiling and offset:
/// the base color's, or where it has none another's; a material that moves none lays each once and
/// writes none into its description, which reads the same back.
#[test]
fn a_texture_transform_is_its_materials_tiling_and_offset() {
    let root = folder("describe-texture-transforms");
    let source = root.join("kit.gltf");
    write_gltf(&source, &[("Floor", vec![square()])], false);
    patch(&source, |document| {
        let moved = |scale: [f32; 2], offset: [f32; 2]| serde_json::json!({ "index": 0, "extensions": { "KHR_texture_transform": { "scale": scale, "offset": offset } } });
        document["materials"] = serde_json::json!([
            {
                "pbrMetallicRoughness": {
                    "baseColorTexture": moved([4.0, 2.0], [0.5, 0.25]),
                    "metallicRoughnessTexture": moved([8.0, 8.0], [0.0, 0.0]),
                },
            },
            { "pbrMetallicRoughness": { "baseColorTexture": { "index": 0 } } },
            { "emissiveTexture": moved([3.0, 3.0], [0.0, 0.5]) },
        ]);
        document["textures"] = serde_json::json!([{ "source": 0 }]);
        document["images"] =
            serde_json::json!([{ "uri": data_uri("image/png", &png([200, 100, 50, 255])) }]);
        document["extensionsUsed"] = serde_json::json!(["KHR_texture_transform"]);
    });

    let described = described(&source, &ImportSettings::default()).unwrap();
    let placed: Vec<_> =
        described.materials.iter().map(|material| (material.tiling, material.offset)).collect();
    assert_eq!(
        placed,
        [([4.0, 2.0], [0.5, 0.25]), ([1.0, 1.0], [0.0, 0.0]), ([3.0, 3.0], [0.0, 0.5])],
        "the base color's over the metallic-roughness', none, and the emissive's where it alone moves"
    );

    let json = described.to_json();
    let said: serde_json::Value = serde_json::from_str(&json).unwrap();
    assert_eq!(said["materials"][0]["tiling"], serde_json::json!([4.0, 2.0]));
    assert!(said["materials"][1].get("tiling").is_none(), "nothing said of a texture laid once");
    assert_eq!(Description::from_json(&json).unwrap().materials, described.materials);
}

/// A texture is read as numbers where a normal, occlusion or metallic-roughness map uses it, as a
/// normal map where a normal map does, and is filtered and wrapped as its sampler says; one in a
/// file of its own names the file.
#[test]
fn textures_are_read_as_their_use_and_sampled_as_their_sampler_says() {
    let root = folder("describe-textures");
    let source = root.join("kit.gltf");
    write_gltf(&source, &[("Floor", vec![square()])], false);
    patch(&source, |document| {
        document["meshes"][0]["primitives"][0]["material"] = 0.into();
        document["materials"] = serde_json::json!([{
            "pbrMetallicRoughness": {
                "baseColorTexture": { "index": 0 },
                "metallicRoughnessTexture": { "index": 2 },
            },
            "normalTexture": { "index": 1 },
            "occlusionTexture": { "index": 3 },
        }]);
        document["samplers"] = serde_json::json!([
            { "magFilter": 9728, "wrapS": 33071 },
            { "magFilter": 9729, "minFilter": 9987, "wrapS": 33648, "wrapT": 33648 },
        ]);
        document["textures"] = serde_json::json!([
            { "source": 0, "sampler": 0 },
            { "source": 0, "sampler": 1 },
            { "source": 1 },
            { "source": 0 },
        ]);
        document["images"] = serde_json::json!([
            { "uri": data_uri("image/png", &png([200, 100, 50, 255])) },
            { "uri": "textures/rough%20stone.png" },
        ]);
    });

    let described = described(&source, &ImportSettings::default()).unwrap();
    let [color, normal, packed, occlusion] = &described.textures[..] else {
        panic!("four textures")
    };

    assert_eq!(color.settings.texture_type, ImportTextureType::Default as u32);
    assert_eq!(color.settings.color, ImportColor::AsFormat as u32);
    assert_eq!(color.settings.filter, ImportFilter::Point as u32);
    assert_eq!(color.settings.wrap, ImportWrap::Clamp as u32);
    assert_eq!(color.settings.wrap_v, ImportWrap::Repeat as u32, "no wrapT is REPEAT");

    assert_eq!(normal.settings.texture_type, ImportTextureType::NormalMap as u32);
    assert_eq!(normal.settings.filter, ImportFilter::Trilinear as u32);
    assert_eq!(normal.settings.wrap, ImportWrap::Mirror as u32);
    assert_eq!(normal.settings.wrap_v, ImportWrap::Default as u32, "mirrored down as across");

    assert_eq!(packed.settings.color, ImportColor::Linear as u32);
    assert_eq!(packed.settings.filter, ImportFilter::Default as u32, "no sampler says nothing");
    assert_eq!(packed.file.as_deref(), Some("textures/rough stone.png"));
    assert_eq!(occlusion.settings.color, ImportColor::Linear as u32, "an occlusion map's numbers");
    assert_eq!(occlusion.settings.texture_type, ImportTextureType::Default as u32);
    assert_eq!((color.file.as_deref(), normal.file.as_deref()), (None, None));
}

/// A texture a file lays by its second set of UVs is said so, by its slot's bit; one naming a
/// set past the second is laid by the first, as Bevy's loader lays it. A material laying none so
/// says nothing of it.
#[test]
fn a_texture_laid_by_the_second_uv_set_is_said_so() {
    let root = folder("describe-uv1");
    let source = root.join("kit.gltf");
    write_gltf(&source, &[("Floor", vec![square()])], false);
    patch(&source, |document| {
        document["meshes"][0]["primitives"][0]["material"] = 0.into();
        document["materials"] = serde_json::json!([
            {
                "pbrMetallicRoughness": { "baseColorTexture": { "index": 0, "texCoord": 2 } },
                "normalTexture": { "index": 0, "texCoord": 1 },
                "occlusionTexture": { "index": 0, "texCoord": 1 },
            },
            { "pbrMetallicRoughness": { "baseColorTexture": { "index": 0 } } },
        ]);
        document["textures"] = serde_json::json!([{ "source": 0 }]);
        document["images"] =
            serde_json::json!([{ "uri": data_uri("image/png", &png([200, 100, 50, 255])) }]);
    });

    let described = described(&source, &ImportSettings::default()).unwrap();
    assert_eq!(described.materials[0].uv1_textures, 8 | 16, "its normal map's and occlusion's");
    assert_eq!(described.materials[1].uv1_textures, 0);

    let json = described.to_json();
    let said: serde_json::Value = serde_json::from_str(&json).unwrap();
    assert_eq!(said["materials"][0]["uv1Textures"], 24);
    assert!(said["materials"][1].get("uv1Textures").is_none());
    assert_eq!(Description::from_json(&json).unwrap().materials, described.materials);
}

/// A material drawing a primitive with vertex colors is said to be tinted by them, and the
/// default material so too when a primitive with none of its own has them; a material drawing
/// only primitives without them is not, nor the default of a model with no colors.
#[test]
fn a_material_drawing_vertex_colors_is_said_to_be_tinted_by_them() {
    let root = folder("describe-vertex-colors");
    let colored = Part { colors: Some(Colors::Floats(vec![[1.0, 0.5, 0.25, 1.0]; 4])), ..square() };
    let source = root.join("kit.gltf");
    write_gltf(&source, &[("Floor", vec![colored.clone(), square(), colored])], false);
    patch(&source, |document| {
        document["meshes"][0]["primitives"][0]["material"] = 0.into();
        document["meshes"][0]["primitives"][1]["material"] = 1.into();
        document["materials"] = serde_json::json!([{ "name": "Painted" }, { "name": "Plain" }]);
    });

    let described = described(&source, &ImportSettings::default()).unwrap();
    assert!(described.materials[0].vertex_colors);
    assert!(!described.materials[1].vertex_colors);
    assert!(described.default_vertex_colors, "its third primitive has colors and no material");

    let json = described.to_json();
    let said: serde_json::Value = serde_json::from_str(&json).unwrap();
    assert_eq!(said["materials"][0]["vertexColors"], true);
    assert_eq!(said["materials"][1]["vertexColors"], false);
    assert_eq!(said["defaultVertexColors"], true);
    let read = Description::from_json(&json).unwrap();
    assert_eq!((read.materials, read.default_vertex_colors), (described.materials, true));

    let plain = root.join("plain.gltf");
    write_gltf(&plain, &[("Floor", vec![square()])], false);
    assert!(!described_default(&plain));
}

/// Whether the default material of the model in `source` is said to be tinted by vertex colors.
fn described_default(source: &Path) -> bool {
    described(source, &ImportSettings::default()).unwrap().default_vertex_colors
}

/// An import writes the description beside its meshes and imports each texture the model carries -
/// in a buffer or as a data URI - beside them too; one it cannot decode is left out, why written
/// into its description, and the model imported all the same. A texture in a file of its own is
/// that file's to import.
#[test]
fn the_textures_a_model_carries_are_imported_beside_its_meshes() {
    let root = folder("describe-import");
    let source = root.join("kit.gltf");
    write_gltf(&source, &[("Floor", vec![square()])], false);

    let carried = png([10, 20, 30, 255]);
    patch(&source, |document| {
        document["buffers"]
            .as_array_mut()
            .unwrap()
            .push(serde_json::json!({ "byteLength": carried.len(), "uri": data_uri("application/octet-stream", &carried) }));
        document["bufferViews"]
            .as_array_mut()
            .unwrap()
            .push(serde_json::json!({ "buffer": 1, "byteOffset": 0, "byteLength": carried.len() }));
        let view = document["bufferViews"].as_array().unwrap().len() - 1;
        document["images"] = serde_json::json!([
            { "bufferView": view, "mimeType": "image/png" },
            { "uri": data_uri("image/png", &png([1, 2, 3, 255])) },
            { "uri": data_uri("image/jpeg", b"not a picture at all") },
            { "uri": "wood.png" },
        ]);
        document["textures"] =
            serde_json::json!([{ "source": 0 }, { "source": 1 }, { "source": 2 }, { "source": 3 }]);
    });

    let artifact = root.join("cache").join("kit.abymesh");
    std::fs::create_dir_all(artifact.parent().unwrap()).unwrap();
    let made = import(
        &source,
        &ImportSettings::default(),
        &crate::model::animation::AnimationImport::default(),
        &artifact,
    )
    .unwrap();
    assert_eq!((made.meshes, made.textures, made.textures_refused), (1, 2, 1));

    for at in [0, 1] {
        let preview = crate::texture::preview(
            &texture_of(&artifact, at),
            0,
            0,
            crate::texture::PreviewChannel::Rgb,
            4,
        )
        .unwrap();
        assert_eq!((preview.width, preview.height), (4, 4), "{at}");
    }
    assert!(!texture_of(&artifact, 2).exists());
    assert!(!texture_of(&artifact, 3).exists(), "the project's own file");
    assert_eq!(texture_of(&artifact, 0), root.join("cache").join("kit.Texture0.ktx2"));

    let written: serde_json::Value =
        serde_json::from_slice(&std::fs::read(description_of(&artifact)).unwrap()).unwrap();
    assert_eq!(written["importer"], crate::model::IMPORTER_VERSION);
    assert_eq!(written["nodes"][0]["mesh"], 0);
    assert_eq!(written["meshes"][0]["primitives"][0]["label"], "Meshes/Floor");
    assert_eq!(written["textures"][3]["file"], "wood.png");
    assert!(written["textures"][0]["problem"].is_null());
    let problem = written["textures"][2]["problem"].as_str().unwrap();
    assert!(problem.contains("kit.gltf#Textures/Texture2"), "{problem}");
}

/// Imported again for a phone, the textures a model carries are ASTC, beside an artifact of that
/// platform's cache where no mesh is: each the model's own import made, and the one it could not
/// make left out again, counted.
#[test]
fn the_textures_a_model_carries_are_imported_again_for_a_phone() {
    let root = folder("describe-phone");
    let source = root.join("kit.gltf");
    write_gltf(&source, &[("Floor", vec![square()])], false);
    patch(&source, |document| {
        document["images"] = serde_json::json!([
            { "uri": data_uri("image/png", &png([1, 2, 3, 255])) },
            { "uri": data_uri("image/jpeg", b"not a picture at all") },
        ]);
        document["textures"] = serde_json::json!([{ "source": 0 }, { "source": 1 }]);
    });

    let artifact = root.join("cache").join("android").join("kit.abymesh");
    let phone =
        crate::import::ImportTarget { gpu: crate::import::ImportGpu::Mobile as u32, format: 0 };
    let made = crate::model::import_textures_for(None, &source, &phone, &artifact).unwrap();
    assert_eq!(made, (1, 1));
    assert!(!artifact.exists(), "no mesh of its own");

    let bytes = std::fs::read(texture_of(&artifact, 0)).unwrap();
    let header = ktx2::Reader::new(&bytes[..]).unwrap().header();
    assert_eq!(header.format, Some(ktx2::Format::ASTC_6x6_SRGB_BLOCK));
    assert!(!texture_of(&artifact, 1).exists());

    let unknown = crate::import::ImportTarget { gpu: 5, format: 0 };
    assert!(crate::model::import_textures_for(None, &source, &unknown, &artifact).is_err());
}

/// A JPEG a model carries - glTF's other image format - is imported beside its meshes as a PNG is.
#[test]
fn a_jpeg_a_model_carries_is_imported_beside_its_meshes() {
    let root = folder("describe-jpeg");
    let source = root.join("kit.gltf");
    write_gltf(&source, &[("Floor", vec![square()])], false);

    let mut jpeg = Vec::new();
    image::DynamicImage::ImageRgb8(image::RgbImage::from_fn(8, 8, |_, _| {
        image::Rgb([200, 90, 40])
    }))
    .write_to(&mut std::io::Cursor::new(&mut jpeg), image::ImageFormat::Jpeg)
    .unwrap();
    patch(&source, |document| {
        document["images"] = serde_json::json!([{ "uri": data_uri("image/jpeg", &jpeg) }]);
        document["textures"] = serde_json::json!([{ "source": 0 }]);
    });

    let artifact = root.join("cache").join("kit.abymesh");
    std::fs::create_dir_all(artifact.parent().unwrap()).unwrap();
    let made = import(
        &source,
        &ImportSettings::default(),
        &crate::model::animation::AnimationImport::default(),
        &artifact,
    )
    .unwrap();
    assert_eq!((made.textures, made.textures_refused), (1, 0));

    let preview = crate::texture::preview(
        &texture_of(&artifact, 0),
        0,
        0,
        crate::texture::PreviewChannel::Rgb,
        8,
    )
    .unwrap();
    assert_eq!((preview.width, preview.height), (8, 8));
}

/// A texture inside a model is the model's import's: asked for before it has landed, it is on its
/// way with nothing drawn - a model is never read from its source - and it is the import once that
/// lands, under the id and handle it had.
#[test]
fn a_texture_inside_a_model_waits_for_its_import() {
    use crate::asset::AssetState;

    let root = folder("describe-texture-load");
    std::fs::create_dir_all(root.join("models")).unwrap();
    std::fs::write(root.join("models/pyramid.gltf"), PYRAMID).unwrap();
    let mut world = crate::world::AbyssWorld::with(&crate::world::WorldSetup::assets(Some(
        root.to_str().unwrap(),
    )))
    .unwrap();

    let tiles = world.load_image("models/pyramid.gltf#Textures/StoneTiles").unwrap();
    for _ in 0..20 {
        world.update_bevy().unwrap();
        world.tick();
    }
    assert_eq!(world.asset_state(tiles).unwrap(), AssetState::Loading);
    let handle = world.assets().image(tiles).unwrap();
    let images = |world: &crate::world::AbyssWorld| {
        world.bevy_world().resource::<bevy_asset::Assets<bevy_image::Image>>().get(&handle).cloned()
    };
    assert!(images(&world).is_none(), "nothing drawn meanwhile");

    crate::model::import_for_test(&mut world, &root, "models/pyramid.gltf", &Default::default());

    assert_eq!(world.asset_state(tiles).unwrap(), AssetState::Loaded);
    assert_eq!(world.assets().image(tiles).unwrap(), handle, "the same handle");
    assert_eq!(images(&world).expect("the import").width(), 64);
}
