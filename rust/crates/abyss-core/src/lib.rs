//! # abyss-core
//!
//! The AbyssEngine core: a thin layer over [Bevy ECS](https://bevyengine.org) that exposes
//! component storage as contiguous memory a scripting language can write through directly.
//!
//! This crate has no FFI. It is ordinary, testable Rust, and the C ABI lives in `abyss-ffi` next
//! door, so the core logic (chunk resolution, pointer validity, dynamic component registration)
//! is reachable from `cargo test` without a dynamic library boundary.
//!
//! ## The idea in one paragraph
//!
//! Gameplay code written in C# should not pay an FFI call per entity. Instead, a query is
//! resolved once per frame into a few [`Chunk`]s, each a base pointer per component plus a row
//! count. C# turns those into `Span<T>` and runs a native loop. For a world of 500,000
//! identically shaped entities that is one boundary crossing per frame.
//!
//! ## Component contract
//!
//! Components declared through [`ComponentSpec`] are plain data: blittable, with no heap
//! ownership and no destructor. Rust never runs a drop for them. See [`component`] for why that
//! matters.
//!
//! ## Pointer validity
//!
//! Any structural change to the world invalidates chunk pointers. [`AbyssWorld`] keeps a version
//! counter, and [`Query`] refuses to hand out stale chunks. See [`world`] for the reasoning.
//!
//! ## What only the editor does
//!
//! The `editor` feature, on by default, covers what only the editor does: importing a model, a
//! texture or a sound (`model`, `texture`, `audio::import`), the trash (`recycle`), a game's
//! executable icon (`icon`), the asset preview (`preview`) and the Scene panel's tools (`gizmo`,
//! `seen`, `scene_grid`, `scene_lighting`, `scene_sky`, `scene_draw`, `scene_drawing`). A game's
//! executable is built without it (see `abyss-player`), so it carries none of that, nor the
//! crates it uses; what a game plays, the imports its pack holds, is read the same either way.
//! Picking stays, since the panels a game places in its world use it to see what is in front of
//! them; so does what the placement handles read and write (`handle`), which puts a prefab
//! instance where it is asked to be; and so do Bevy's gizmos, which a game's systems draw with
//! whoever shows them.

#![deny(unsafe_op_in_unsafe_fn)]
#![warn(missing_docs, clippy::undocumented_unsafe_blocks)]

/// The engine's version: one number for its Rust and its C#, which says the same; what a project
/// the editor opens is stamped with.
pub const VERSION: &str = env!("CARGO_PKG_VERSION");

pub mod active;
pub mod air;
#[cfg(target_os = "android")]
pub(crate) mod android;
#[cfg(test)]
mod android_tests;
pub mod animation;
pub mod app;
pub mod asset;
pub mod audio;
pub mod background;
pub mod borrow;
pub mod camera_follow;
pub mod camera_shots;
#[cfg(feature = "editor")]
pub mod capture;
pub mod caught;
pub mod choice;
pub mod chunk;
pub mod clipboard;
pub mod clouds;
pub mod colliders;
pub mod command;
pub mod component;
pub mod computed;
pub mod display;
pub mod encryption;
pub mod engine;
pub mod error;
pub mod game;
pub mod game_gizmos;
#[cfg(feature = "editor")]
pub mod gizmo;
#[cfg(all(target_os = "linux", any(feature = "editor", feature = "video")))]
pub(crate) mod gstreamer;
pub mod handle;
pub mod hint;
#[cfg(feature = "editor")]
pub mod icon;
pub mod implied;
pub mod import;
pub mod input;
pub mod inspect;
// On Android, and in its tests on the desktop, against a JVM of their own.
#[cfg(any(target_os = "android", test))]
pub mod java;
pub mod kin;
pub mod layer;
pub mod layout;
pub mod leaf;
pub mod leave;
pub mod light2d;
pub mod lighting;
pub mod line;
pub mod link;
pub mod list;
pub mod localization;
pub mod log;
#[cfg(target_os = "android")]
pub mod logcat;
pub mod material_values;
#[cfg(all(windows, any(feature = "editor", feature = "video")))]
mod media_foundation;
pub mod mirror;
pub mod model;
pub mod moon;
pub mod native;
pub mod net;
pub mod order;
#[cfg(test)]
mod ordering_tests;
pub mod pack;
pub mod packages;
pub mod page;
pub mod paint;
pub mod parallax;
pub mod particles;
pub mod pick;
pub mod pixel_camera;
pub mod post;
pub mod preferences;
pub mod prepare;
#[cfg(feature = "editor")]
pub mod preview;
pub mod primitive;
pub mod profile;
#[cfg(feature = "editor")]
pub mod record;
#[cfg(feature = "editor")]
pub mod recycle;
pub mod reflect;
pub mod reload;
pub mod render;
pub mod render_errors;
pub mod render_layers;
pub mod render_texture;
pub mod resource;
pub mod scene;
#[cfg(feature = "editor")]
pub mod scene_draw;
#[cfg(feature = "editor")]
pub mod scene_drawing;
#[cfg(feature = "editor")]
pub mod scene_grid;
#[cfg(feature = "editor")]
pub mod scene_lighting;
#[cfg(feature = "editor")]
pub mod scene_sky;
#[cfg(feature = "editor")]
pub mod seen;
pub mod session;
pub mod shading;
pub mod shafts;
pub mod shapes;
pub mod sky;
pub mod skybox;
pub mod snapshot;
pub mod spline;
pub mod sprite;
pub mod sun;
pub mod surface;
pub mod system;
pub mod terrain;
pub mod text;
pub mod texture;
#[cfg(feature = "editor")]
pub mod thumbnail;
pub mod tilemap;
pub mod time;
pub mod trail;
pub mod tween;
pub mod ui;
pub mod video;
pub mod volumetric;
#[cfg(target_arch = "wasm32")]
pub mod web;

// A browser has an API to draw through only as the engine is told which.
#[cfg(all(target_arch = "wasm32", not(any(feature = "webgl2", feature = "webgpu"))))]
compile_error!("a build for the web needs the engine's `webgl2` or `webgpu` feature");
pub mod window;
pub mod world;

pub use chunk::{Chunk, Query, QueryFilter, QueryTerm};
pub use command::{CommandHeader, CommandOutcome};
pub use component::ComponentSpec;
pub use engine::{GlobalTransform, Transform};
pub use error::{AbyssError, AbyssResult};
pub use layout::FieldKind;
pub use resource::ResourceTerm;
pub use system::SystemSpec;
pub use world::{AbyssWorld, AssetSpec, WorldSetup};

/// What [`plugin!`] expands to, reachable from the game's crate without it naming `inventory`.
#[doc(hidden)]
pub use inventory;
