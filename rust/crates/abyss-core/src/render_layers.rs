//! Every Bevy render layer the engine uses, each named here once, with its number.
//!
//! A camera draws only what shares one of its layers, and a directional light lights only the views
//! whose layers it shares (bevy_pbr 0.20.1, `src/render/light.rs:1762-1772`). So two uses on one
//! layer see each other's meshes, and each is lit by the other's lights: a layer is one use's alone.
//!
//! # The ranges
//!
//! - **0**, Bevy's default: a scene's entities on the project's Default layer.
//! - **The engine's own**, below [`FIRST_WINDOW`]: the constants here, each its own number. What
//!   is left between them and the windows' is free for a game to claim.
//! - **The torn-off windows'**, from [`FIRST_WINDOW`] up to [`FIRST_PROJECT`]: one each, the lowest
//!   free; see `crate::paint`.
//! - **The project's layers past Default**, from [`FIRST_PROJECT`] up: layer `n` is
//!   `FIRST_PROJECT + n`; see [`crate::layer`].
//!
//! # Checked
//!
//! That no two of the engine's own share a number, that none is 0 or reaches the windows', and that
//! the windows' end below the project's, is checked as the crate builds. A test checks that no other
//! source file of the crate names a layer by its number, so each new use is added here.

#[cfg(test)]
mod tests;

/// The editor's own interface, which painting draws with a camera of its own over everything the
/// game draws; see `crate::paint`.
pub const PAINT: usize = 2;

/// The Inspector's preview of a model or a material: its camera, its light and what it shows; see
/// `crate::preview`.
pub const PREVIEW: usize = 3;

/// The Scene panel's grid, which the engine's camera sees and no other; see `crate::scene_grid`.
pub const SCENE_GRID: usize = 4;

/// A UI document's canvas camera, which keeps the world's sprites out of it; see
/// `crate::ui::canvas`.
pub const CANVAS: usize = 5;

/// A UI panel's camera, which draws its document and nothing of the world; see `crate::ui::panel`.
pub const PANEL: usize = 6;

/// What is drawn once to be prepared, which only the copies of the cameras see; see
/// `crate::prepare`.
pub const PREPARE: usize = 7;

/// A pixel camera's presenter and its quad; see `crate::pixel_camera`.
pub const PIXEL: usize = 8;

/// The editor's lights, which the Scene panel's view alone is given while its lighting is off; see
/// `crate::scene_lighting`.
pub const SCENE_LIGHT: usize = 9;

/// The Project panel's material thumbnails: their camera, their light and the spheres they draw; see
/// `crate::thumbnail`.
pub const THUMBNAIL: usize = 10;

/// The Package Manager's preview of a store package's model: its camera, its light and what it
/// shows, apart from the Inspector's; see `crate::preview`.
pub const PACKAGE_PREVIEW: usize = 11;

/// The first torn-off window's interface; each window takes the lowest free layer from here up to
/// [`FIRST_PROJECT`].
pub const FIRST_WINDOW: usize = 16;

/// The project's first layer past Default: layer `n` is `FIRST_PROJECT + n`.
pub const FIRST_PROJECT: usize = 64;

/// Every one of the engine's own layers, below the windows'.
pub const ENGINE: [usize; 10] = [
    PAINT,
    PREVIEW,
    SCENE_GRID,
    CANVAS,
    PANEL,
    PREPARE,
    PIXEL,
    SCENE_LIGHT,
    THUMBNAIL,
    PACKAGE_PREVIEW,
];

const _: () = {
    let mut at = 0;
    while at < ENGINE.len() {
        assert!(ENGINE[at] != 0, "layer 0 is the scenes'");
        assert!(ENGINE[at] < FIRST_WINDOW, "an engine layer reaches the torn-off windows'");
        let mut other = at + 1;
        while other < ENGINE.len() {
            assert!(ENGINE[at] != ENGINE[other], "two engine layers share a number");
            other += 1;
        }
        at += 1;
    }
    assert!(FIRST_WINDOW < FIRST_PROJECT, "the windows' layers reach the project's");
};
