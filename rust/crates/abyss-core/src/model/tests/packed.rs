//! A material's roughness and metalness maps, in images of their own, packed into one image the
//! model carries: roughness in green and metalness in blue, as the standard material reads them.

use std::path::Path;

use super::fbx::{Fbx, write_fbx};
use super::folder;
use crate::import::{ImportColor, ImportSettings};
use crate::model::fbx;
use crate::model::scene::{Description, texture_of};
use crate::model::source::Source;

/// A gray PNG, `side` texels square, every one `value`.
fn gray(value: u8, side: u32) -> Vec<u8> {
    let mut bytes = Vec::new();
    image::GrayImage::from_pixel(side, side, image::Luma([value]))
        .write_to(&mut std::io::Cursor::new(&mut bytes), image::ImageFormat::Png)
        .expect("a PNG");
    bytes
}

/// An OBJ square at `obj`, drawn with one material, `Rock`, which `mtl` goes on to say.
fn write_square(obj: &Path, mtl: &str) {
    let square = "mtllib square.mtl
v 0 0 0
v 1 0 0
v 1 1 0
v 0 1 0
vt 0 0
vt 1 0
vt 1 1
vt 0 1
vn 0 0 1
usemtl Rock
f 1/1/1 2/2/1 3/3/1 4/4/1
";
    std::fs::write(obj, square).expect("the OBJ");
    std::fs::write(obj.with_file_name("square.mtl"), format!("newmtl Rock\nKd 1 1 1\n{mtl}"))
        .expect("its MTL");
}

/// The first texel of the image `read` carries for its texture `at`, red first, and how wide it is.
fn texel(read: &Source, at: usize) -> ([u8; 4], u32) {
    let Some(Some(Ok(bytes))) = read.carried.get(at) else {
        panic!("the model carries texture {at}");
    };
    let image = image::load_from_memory(bytes).expect("an image").to_rgba8();
    (image.get_pixel(0, 0).0, image.width())
}

/// The texture of `described` that names `file`, by its index.
fn named(described: &Description, file: &str) -> usize {
    described
        .textures
        .iter()
        .position(|texture| texture.file.as_deref() == Some(file))
        .unwrap_or_else(|| panic!("a texture names {file}"))
}

/// An OBJ's `map_Pr` and `map_Pm`, two gray images of their own, are packed into one image the
/// model carries, its own texture after the file's: roughness in green, metalness in blue, red and
/// alpha one, as large as the larger. The material's metallic-roughness texture is that one, and its
/// numbers for both are one, the maps saying it all. Its description says what it was packed from,
/// and keeps it written and read; and its import imports it beside the model's meshes.
#[test]
fn an_objs_roughness_and_metalness_maps_are_packed_into_one_it_carries() {
    let root = folder("packed-maps");
    let obj = root.join("square.obj");
    write_square(&obj, "Pr 0.5\nPm 0\nmap_Pr rough.png\nmap_Pm metal.png\n");
    std::fs::write(root.join("rough.png"), gray(64, 8)).unwrap();
    std::fs::write(root.join("metal.png"), gray(200, 4)).unwrap();

    let read = fbx::read(&obj, None).unwrap();
    let described = &read.description;
    let rock = &described.materials[0];
    let at = rock.metallic_roughness_texture.expect("a metallic-roughness texture");
    let packed = &described.textures[at];
    assert_eq!(packed.label, format!("Texture{at}"));
    assert_eq!((packed.file.as_deref(), packed.problem.as_deref()), (None, None));
    assert_eq!(packed.settings.color, ImportColor::Linear as u32, "numbers, not colors");
    let from = vec![named(described, "rough.png"), named(described, "metal.png")];
    assert_eq!(packed.packed_from, from);
    assert_eq!(texel(&read, at), ([255, 64, 200, 255], 8));
    assert_eq!((rock.roughness, rock.metallic), (1.0, 1.0));

    let again = Description::from_json(&described.to_json()).expect("its description read");
    assert_eq!(again.textures[at].packed_from, from);
    assert!(
        again
            .textures
            .iter()
            .filter(|texture| texture.file.is_some())
            .all(|texture| texture.packed_from.is_empty())
    );

    let artifact = root.join("cache").join("square.abymesh");
    let made = crate::model::import(
        &obj,
        &ImportSettings::default(),
        &crate::model::animation::AnimationImport::default(),
        &artifact,
    )
    .unwrap();
    assert_eq!(made.textures, 1, "the packed one");
    assert!(texture_of(&artifact, at).is_file());

    // Labeled by the maps it is packed from, which the file names by their images.
    let imported = std::fs::read_to_string(crate::model::scene::description_of(&artifact)).unwrap();
    let imported = Description::from_json(&imported).expect("its description read");
    assert_eq!(imported.textures[at].label, "Textures/rough+metal");
}

/// A map of shininess, as an OBJ's `map_Ns` is, is turned over into roughness; a map not linked is
/// one in its channel, and the material keeps its own number for it.
#[test]
fn a_shininess_map_is_turned_over_and_a_missing_map_keeps_its_number() {
    let root = folder("packed-shininess");
    let obj = root.join("square.obj");
    write_square(&obj, "Ns 100\nPm 0.25\nmap_Ns gloss.png\n");
    std::fs::write(root.join("gloss.png"), gray(200, 4)).unwrap();

    let read = fbx::read(&obj, None).unwrap();
    let rock = &read.description.materials[0];
    let at = rock.metallic_roughness_texture.expect("a metallic-roughness texture");
    assert_eq!(
        read.description.textures[at].packed_from,
        vec![named(&read.description, "gloss.png")]
    );
    assert_eq!(texel(&read, at).0, [255, 55, 255, 255]);
    assert_eq!((rock.roughness, rock.metallic), (1.0, 0.25));
}

/// A map in an image found neither where the file says nor beside the model is found by its name
/// nearest the model under the asset root, as the editor finds one - a folder up and one down before
/// one up and two down - and its texture names where; looked for nowhere else, it is not packed, the
/// material keeps its number, and the texture it would be is listed all the same, saying why, with
/// what it is packed from, which the model carries no image for.
#[test]
fn a_map_elsewhere_in_the_project_is_found_by_its_name() {
    let root = folder("packed-elsewhere");
    for folder in ["models", "textures", "other/deep"] {
        std::fs::create_dir_all(root.join(folder)).unwrap();
    }
    let obj = root.join("models").join("square.obj");
    write_square(&obj, "Pr 0.5\nmap_Pr maps/Rough.png\n");
    std::fs::write(root.join("textures/rough.png"), gray(64, 4)).unwrap();
    std::fs::write(root.join("other/deep/rough.png"), gray(10, 4)).unwrap();

    let alone = fbx::read(&obj, None).unwrap();
    assert_eq!(alone.description.materials[0].metallic_roughness_texture, None);
    assert_eq!(alone.description.materials[0].roughness, 0.5);
    let unread = alone.description.textures.last().expect("the texture it would be");
    assert_eq!(unread.packed_from, vec![named(&alone.description, "Rough.png")]);
    assert!(unread.problem.is_some(), "why it is not");
    assert!(alone.carried.last().is_some_and(Option::is_none), "no image carried for it");

    let read = fbx::read(&obj, Some(&root)).unwrap();
    let described = &read.description;
    let at = described.materials[0].metallic_roughness_texture.expect("packed");
    let rough = named(described, "../textures/rough.png");
    assert_eq!(described.textures[rough].problem, None);
    assert_eq!(described.textures[at].packed_from, vec![rough]);
    assert_eq!(texel(&read, at).0, [255, 64, 255, 255]);
}

/// An FBX that carries its map inside it is packed from the image it carries; a Phong's map of its
/// shininess, as an exporter writes a glossiness map, is turned over.
#[test]
fn a_map_an_fbx_carries_is_packed_from_what_it_carries() {
    let root = folder("packed-fbx");
    let source = root.join("quad.fbx");
    let gloss = gray(200, 4);
    write_fbx(
        &source,
        &Fbx {
            texture: "gloss.png",
            carried: Some(&gloss),
            linked: "ShininessExponent",
            ..Fbx::default()
        },
    );

    let read = fbx::read(&source, None).unwrap();
    let paint = &read.description.materials[0];
    let at = paint.metallic_roughness_texture.expect("a metallic-roughness texture");
    assert_eq!(read.description.textures[at].packed_from, vec![0]);
    assert_eq!(texel(&read, at).0, [255, 55, 255, 255]);
    assert_eq!(paint.roughness, 1.0);
}
