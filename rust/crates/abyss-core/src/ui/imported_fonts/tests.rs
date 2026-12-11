//! A font imported from a file of another kind: read by its extension's loader, as its import.

use bevy_asset::{AssetServer, Assets, Handle, LoadState};

use super::*;
use crate::world::{AbyssWorld, WorldSetup};

/// A file of an extension a font is imported from is read, in the editor, as its import kept
/// elsewhere, and again as it is imported again; a font's own extensions are never taken.
#[test]
fn a_font_is_read_as_its_import() {
    let folder = std::env::temp_dir().join(format!("abyss-imported-fonts-{}", std::process::id()));
    let _ = std::fs::remove_dir_all(&folder);
    std::fs::create_dir_all(folder.join("assets/fonts")).unwrap();
    std::fs::write(folder.join("assets/fonts/pictures.fnt"), "info face=\"Pictures\"").unwrap();
    let kept = folder.join("pictures.ttf");
    std::fs::write(&kept, b"the first import").unwrap();

    let assets = folder.join("assets");
    let mut world = AbyssWorld::with(&WorldSetup::assets(Some(assets.to_str().unwrap()))).unwrap();
    let bevy = world.bevy_world_mut();
    read_as_font(bevy, ".ttf");
    assert!(!reads_as_font(bevy, "ttf"), "a font's own extension stays Bevy's");
    imported(bevy, "fonts/pictures.fnt", kept.clone());
    assert!(reads_as_font(bevy, ".FNT"));

    let handle: Handle<Font> = bevy.resource::<AssetServer>().load("fonts/pictures.fnt");
    let read = |world: &mut AbyssWorld, expected: &[u8]| {
        for _ in 0..400 {
            world.update_bevy().unwrap();
            let bevy = world.bevy_world();
            let state = bevy.resource::<AssetServer>().load_state(handle.id());
            assert!(!matches!(state, LoadState::Failed(_)), "{state:?}");
            if bevy
                .resource::<Assets<Font>>()
                .get(&handle)
                .is_some_and(|font| font.data.as_ref() == expected)
            {
                return;
            }
            std::thread::sleep(std::time::Duration::from_millis(2));
        }
        panic!("the font was never read as {expected:?}");
    };
    read(&mut world, b"the first import");

    std::fs::write(&kept, b"imported again").unwrap();
    imported(world.bevy_world_mut(), "fonts/pictures.fnt", kept);
    read(&mut world, b"imported again");
    drop(world);
    let _ = std::fs::remove_dir_all(folder);
}
