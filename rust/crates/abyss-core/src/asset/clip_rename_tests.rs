//! A model's clip renamed: what the world loaded by its old name, its copy for an additive layer
//! with it, is known by its new name, and another clip whose name starts with the old is left.

use super::AssetRegistry;

#[test]
fn a_clip_renamed_takes_its_relative_copy_with_it() {
    let mut registry = AssetRegistry::default();
    for (path, id) in [
        ("models/door.gltf#Open", 1),
        ("models/door.gltf#Open\0relative", 2),
        ("models/door.gltf#Opening", 3),
    ] {
        registry.loaded_clips.insert(path.to_owned(), id);
        registry.paths.insert(id, path.to_owned());
    }

    assert_eq!(registry.move_paths("models/door.gltf#Open", "models/door.gltf#Swing", false), 2);
    assert_eq!(registry.loaded_clips.get("models/door.gltf#Swing"), Some(&1));
    assert_eq!(registry.loaded_clips.get("models/door.gltf#Swing\0relative"), Some(&2));
    assert_eq!(registry.loaded_clips.get("models/door.gltf#Opening"), Some(&3));
    assert!(!registry.loaded_clips.contains_key("models/door.gltf#Open"));
    assert_eq!(registry.paths[&2], "models/door.gltf#Swing\0relative");
    assert_eq!(registry.paths[&3], "models/door.gltf#Opening");
}
