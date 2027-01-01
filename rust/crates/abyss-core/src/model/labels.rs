//! What a model's meshes, materials and textures are labeled: by the names its file gives them.
//!
//! A scene, a prefab, a material and a game's key name a part of a model after its path,
//! `models/door.glb#Meshes/Frame`, so a label is what the part is known by for good. It is made of
//! names alone, never of where a part is in the file: a mesh added, taken away or moved in the
//! modeling program leaves every other part's label as it was. One renamed there is missing under
//! its old label, which a build refuses, as a game's code refuses a key it lost.
//!
//! - A mesh drawn with one material, `Meshes/Frame`; each part of one drawn with several,
//!   `Meshes/Body/Skin`, by its material's name, or `Primitive1`, its place on the mesh, for a part
//!   drawn with none.
//! - A material, `Materials/Stone`.
//! - A texture, `Textures/Bark`: its name in the file, or its image's file without its extension;
//!   one the import packs from a material's maps, by theirs, `Textures/Rough+Metal`.
//!
//! A part the file names nothing is labeled by its place, `Meshes/Mesh3`, `Materials/Material0`,
//! `Textures/Texture2`, as nothing else tells it apart. Two of one label are numbered in the file's
//! order, `Meshes/Wheel` then `Meshes/Wheel2`, so a part of another name changes neither.
//!
//! Only the file is read: the same file is labeled the same on every machine, at every import,
//! whatever an earlier import made of it.

use std::collections::{HashMap, HashSet};

use super::source::Source;

/// What a mesh part's label starts with.
pub const MESHES: &str = "Meshes/";
/// What a material's label starts with.
pub const MATERIALS: &str = "Materials/";
/// What a texture's label starts with.
pub const TEXTURES: &str = "Textures/";

/// Each mesh part, material and texture `source` read labeled by its names, as the module says,
/// and each skin's meshes by the labels of their parts.
pub(crate) fn name(source: &mut Source) {
    let described = &mut source.description;

    // A material's name, or its place: what its own label is made of, and a part's drawn with it.
    let materials: Vec<String> = described
        .materials
        .iter()
        .enumerate()
        .map(|(at, material)| named(material.name.as_deref(), "Material", at))
        .collect();
    let mut taken = HashSet::new();
    for (material, name) in described.materials.iter_mut().zip(&materials) {
        material.label = unique(&mut taken, format!("{MATERIALS}{name}"));
    }

    // A packed texture's maps come before it, so theirs are known by then.
    let mut textures: Vec<String> = Vec::with_capacity(described.textures.len());
    for (at, texture) in described.textures.iter().enumerate() {
        let name = if texture.name.is_none() && !texture.packed_from.is_empty() {
            let maps: Vec<&str> = texture
                .packed_from
                .iter()
                .filter_map(|&from| textures.get(from).map(String::as_str))
                .collect();
            maps.join("+")
        } else {
            named(texture.name.as_deref(), "Texture", at)
        };
        textures.push(if name.is_empty() { format!("Texture{at}") } else { name });
    }
    let mut taken = HashSet::new();
    for (texture, name) in described.textures.iter_mut().zip(&textures) {
        texture.label = unique(&mut taken, format!("{TEXTURES}{name}"));
    }

    // The readers label a part by its place; what each of those becomes, for the primitives and
    // the skins, which name parts by the same labels.
    let mut renamed = HashMap::new();
    let mut taken = HashSet::new();
    for (at, mesh) in described.meshes.iter_mut().enumerate() {
        let base = named(mesh.name.as_deref(), "Mesh", at);
        let several = mesh.primitives.len() > 1;
        for (part, primitive) in mesh.primitives.iter_mut().enumerate() {
            let wanted = if several {
                let drawn = primitive
                    .material
                    .and_then(|material| materials.get(material))
                    .cloned()
                    .unwrap_or_else(|| format!("Primitive{part}"));
                format!("{MESHES}{base}/{drawn}")
            } else {
                format!("{MESHES}{base}")
            };
            let label = unique(&mut taken, wanted);
            renamed.insert(std::mem::replace(&mut primitive.label, label.clone()), label);
        }
    }

    for primitive in &mut source.primitives {
        if let Some(label) = renamed.get(&primitive.label) {
            primitive.label.clone_from(label);
        }
    }
    for mesh in source.skins.iter_mut().flat_map(|skin| skin.meshes.iter_mut()) {
        if let Some(label) = renamed.get(mesh) {
            mesh.clone_from(label);
        }
    }
}

/// The file `path` names, without its folders or its extension: `bark` of `textures/bark.png`;
/// none for a path that names none.
pub(crate) fn file_name(path: &str) -> Option<String> {
    let file = path.rsplit(['/', '\\']).next()?;
    let stem = file.rsplit_once('.').map_or(file, |(stem, _)| stem);
    (!stem.is_empty()).then(|| stem.to_owned())
}

/// `name`, or `kind` and `at` where the file names it nothing: `Mesh3`.
fn named(name: Option<&str>, kind: &str, at: usize) -> String {
    match name {
        Some(name) if !name.is_empty() => name.to_owned(),
        _ => format!("{kind}{at}"),
    }
}

/// `wanted`, or it and the first number from 2 after it that no earlier label took; taken from
/// then on.
fn unique(taken: &mut HashSet<String>, wanted: String) -> String {
    if taken.insert(wanted.clone()) {
        return wanted;
    }

    (2..)
        .map(|number| format!("{wanted}{number}"))
        .find(|attempt| taken.insert(attempt.clone()))
        .expect("a number no label took")
}
