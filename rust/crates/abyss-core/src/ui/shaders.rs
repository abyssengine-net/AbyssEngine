//! The UI drawn by two engine shaders in place of Bevy's: its boxes, `shaders/ui.wesl`, and its
//! box shadows, `shaders/box_shadow.wesl`, each Bevy's own with less work per pixel and the same
//! pixels drawn; see each file's notes.
//!
//! # Why
//!
//! A phone's GPU fills a 2340 by 1080 screen a pixel at a time, and Bevy's UI spends about five
//! times what a sprite does on each pixel: on a two-core Mali-G68, 8 translucent full-screen boxes
//! ran at 32 frames a second, and as many sprites at 66. Most of a large box is far from its
//! corners and border, where the distances Bevy computes per pixel come to the box's color; and
//! a soft shadow whose corners are lost in its blur, or a hard one, needs none of the sums Bevy
//! computes per pixel. That halves a large card's shadow cost, identical to within one 8-bit
//! step.
//!
//! # Put in place once Bevy's are loaded
//!
//! Bevy loads each from its embedded assets, `ui.wesl` as a shader library when its plugin is
//! built (bevy_ui_render 0.20.1, `src/lib.rs:213`), and both when its pipelines are created
//! (`src/pipeline.rs:44`, `src/box_shadow.rs:125`). The engine puts its own in `Assets<Shader>`
//! under the same handle once Bevy's is there, as WESL at the same path, so it is the same
//! module, `bevy_ui_render::ui`, that Bevy's gradient and box shadow shaders import (bevy_shader
//! 0.20.1, `src/shader.rs:176-210`); and Bevy recompiles the pipelines using it when the shader
//! changes. Putting its bytes among the embedded assets first, as the Scene panel's wireframe
//! shader does (`crate::scene_draw`), would be too late for `ui.wesl`, which is read as the
//! plugin is built.

use bevy_asset::{AssetServer, Assets, Handle};
use bevy_ecs::prelude::*;
use bevy_shader::Shader;

/// Each of Bevy's shaders the engine draws with its own, by its path among Bevy's embedded assets,
/// and the engine's.
const REPLACED: [(&str, &str); 2] = [
    ("embedded://bevy_ui_render/ui.wesl", include_str!("shaders/ui.wesl")),
    ("embedded://bevy_ui_render/box_shadow.wesl", include_str!("shaders/box_shadow.wesl")),
];

/// How many of [`REPLACED`] there are to put in place: all with a renderer's world, and with none -
/// no GPU - only the boxes', which a game's own interface shaders import: Bevy adds its box
/// shadows' plugin, and their shader among its embedded assets, only with one (bevy_ui_render
/// 0.20.1, `src/lib.rs:213`, `:231-232`, `:307`).
#[derive(Resource)]
struct Replacing(usize);

/// Puts the engine's shaders in place of Bevy's as soon as Bevy's are loaded.
pub(crate) fn install_rendering(app: &mut bevy_app::App) {
    let replacing =
        if app.get_sub_app(bevy_render::RenderApp).is_some() { REPLACED.len() } else { 1 };
    app.insert_resource(Replacing(replacing));
    app.add_systems(bevy_app::First, put_in_place);
}

/// What [`put_in_place`] holds: a handle to each of Bevy's shaders while it waits for it, so it is
/// loaded once, and whether each is replaced.
#[derive(Default)]
struct Waiting {
    handles: Vec<Handle<Shader>>,
    done: [bool; REPLACED.len()],
}

/// Each shader of [`REPLACED`] Bevy has loaded put in its place, once; nothing once both are.
fn put_in_place(
    server: Option<Res<AssetServer>>,
    shaders: Option<ResMut<Assets<Shader>>>,
    replacing: Option<Res<Replacing>>,
    mut waiting: Local<Waiting>,
) {
    if waiting.done.iter().all(|done| *done) {
        return;
    }
    let (Some(server), Some(mut shaders)) = (server, shaders) else {
        return;
    };
    if waiting.handles.is_empty() {
        let count = replacing.map_or(REPLACED.len(), |replacing| replacing.0);
        waiting.handles = REPLACED.iter().take(count).map(|(path, _)| server.load(*path)).collect();
        waiting.done.iter_mut().skip(count).for_each(|done| *done = true);
    }
    let Waiting { handles, done } = &mut *waiting;
    for ((handle, (path, source)), done) in handles.iter().zip(REPLACED).zip(done.iter_mut()) {
        if !*done && shaders.get(handle).is_some() {
            *done = shaders.insert(handle.id(), Shader::from_wesl(source, path)).is_ok();
        }
    }
}

#[cfg(test)]
mod tests;
