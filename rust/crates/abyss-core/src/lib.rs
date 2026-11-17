//! # abyss-core
//!
//! The AbyssEngine core: a thin layer over [Bevy ECS](https://bevyengine.org) that exposes
//! component storage as contiguous memory a scripting language can write through directly.
//!
//! This crate contains no FFI. It is ordinary, testable Rust, and the C ABI lives in
//! `abyss-ffi` next door. That split keeps the interesting logic — chunk resolution, pointer
//! validity, dynamic component registration — reachable from `cargo test` without going through
//! a dynamic library boundary.
//!
//! ## The idea in one paragraph
//!
//! Gameplay code written in C# should not pay an FFI call per entity. Instead, a query is
//! resolved once per frame into a small set of [`Chunk`]s, each of which is a base pointer per
//! component plus a row count. C# turns those into `Span<T>` and runs a native loop. For a world
//! of 500,000 identically shaped entities that is a single boundary crossing per frame.
//!
//! ## Component contract
//!
//! Components declared through [`ComponentSpec`] are plain data: blittable, no heap ownership, no
//! destructor. Rust never runs a drop for them. See [`component`] for why that matters.
//!
//! ## Pointer validity
//!
//! Chunk pointers are invalidated by any structural change to the world. [`AbyssWorld`] tracks a
//! version counter and [`Query`] refuses to hand out stale chunks. See [`world`] for the
//! reasoning.
//!
//! ## What only the editor does
//!
//! The `editor` feature, on by default, is what the editor alone does: importing a model, a texture
//! or a sound (`model`, `texture`, `audio::import`), the trash (`recycle`), a game's icon made for
//! its executable (`icon`), the asset preview (`preview`) and the Scene panel's tools (`gizmo`,
//! `seen`, `scene_grid`, `scene_lighting`, `scene_sky`, `scene_draw`, `scene_drawing`). A game's
//! executable is built without it (see `abyss-player`), so it carries none of that, nor the crates
//! it is done with; what a game plays, the imports its pack holds, is read the same either way.
//! Picking stays, as the panels a game places in its world see by it what is in front of them; so
//! does what the handles read and write of a placement (`handle`), by which a prefab's instance is
//! put where it is asked to be; and so do Bevy's gizmos, which a game's systems draw with whoever
//! shows them.

#![deny(unsafe_op_in_unsafe_fn)]
#![warn(missing_docs, clippy::undocumented_unsafe_blocks)]

/// The engine's version: one number for its Rust and its C#, which says the same; what a project the
/// editor opens is stamped with.
pub const VERSION: &str = env!("CARGO_PKG_VERSION");

pub mod active;
pub mod animation;
pub mod app;
pub mod asset;
pub mod audio;
pub mod borrow;
pub mod camera_follow;
#[cfg(feature = "editor")]
pub mod capture;
pub mod caught;
pub mod choice;
pub mod chunk;
pub mod clipboard;
pub mod command;
pub mod component;
pub mod computed;
pub mod display;
pub mod engine;
pub mod error;
pub mod game;
pub mod game_gizmos;
#[cfg(feature = "editor")]
pub mod gizmo;
pub mod handle;
pub mod hint;
#[cfg(feature = "editor")]
pub mod icon;
pub mod implied;
pub mod import;
pub mod input;
pub mod inspect;
pub mod kin;
pub mod layer;
pub mod layout;
pub mod light2d;
pub mod lighting;
pub mod line;
pub mod link;
pub mod list;
pub mod localization;
pub mod log;
#[cfg(target_os = "android")]
pub mod logcat;
pub mod model;
pub mod native;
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
pub mod shapes;
pub mod shading;
pub mod sky;
pub mod skybox;
pub mod snapshot;
pub mod sprite;
pub mod system;
pub mod text;
pub mod texture;
pub mod tilemap;
pub mod time;
pub mod trail;
pub mod ui;
#[cfg(target_arch = "wasm32")]
pub mod web;

// A browser has an API to draw through only as the engine is told which.
#[cfg(all(target_arch = "wasm32", not(any(feature = "webgl2", feature = "webgpu"))))]
compile_error!("a build for the web needs the engine's `webgl2` or `webgpu` feature");
pub mod window;
pub mod world;

pub use borrow::BorrowLedger;
pub use chunk::{Access, Chunk, FilterKind, Query, QueryFilter, QueryTerm};
pub use command::{ArchetypeRegistry, ArchetypeSpec, CommandHeader, CommandKind, CommandOutcome};
pub use component::ComponentSpec;
pub use engine::{GlobalTransform, Transform};
pub use error::{ABYSS_OK, AbyssError, AbyssResult};
pub use layout::{DescribedLayout, FieldDescriptor, FieldKind};
pub use native::{NativeBody, NativeBodySpec, NativeColumn, NativeContext};
pub use reflect::ReflectedField;
pub use resource::ResourceTerm;
pub use system::{RegisteredSystem, SystemConflict, SystemKind, SystemRegistry, SystemSpec};
pub use world::{AbyssWorld, AssetSpec, EngineComponent, WorldSetup};

/// What [`plugin!`] expands to, reachable from the game's crate without it naming `inventory`.
#[doc(hidden)]
pub use inventory;
