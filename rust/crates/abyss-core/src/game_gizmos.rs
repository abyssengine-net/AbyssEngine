//! What a game's Rust draws for whoever edits it: Bevy's gizmos, and what is picked.
//!
//! # Bevy's gizmos, drawn by the editor
//!
//! A game's Rust draws lines, circles, spheres and boxes the way any Bevy code does, with the
//! `Gizmos` system parameter (bevy_gizmos 0.20.1, MIT OR Apache-2.0, `src/gizmos.rs:143-153`): the
//! engine installs Bevy's `GizmoPlugin` in every world that has assets, as Bevy's `DefaultPlugins`
//! do, so a game's plugin uses it and does not add it. What a frame's systems draw is collected in
//! Bevy's storage and handed on, in the frame's `Last`, as an asset holding the lines
//! (`src/lib.rs:289-320`); Bevy's renderer would draw that asset into every camera, and is not
//! installed. The editor draws it instead, over its Scene panel, as it draws the shapes of what is
//! picked: [`segments`] gives it the lines, each with its colors and the width its group draws at
//! (`src/config.rs:208-232` and `:268-270`), and a group switched off gives none.
//!
//! So a game's gizmos are for the editor: they show in the Scene panel and not in the Game panel nor
//! in a game on its own, where nothing draws them. The game's C# draws the same way, from its
//! systems, with the engine's `Gizmos` (`Abyss.Core.Gizmos`), and the editor draws those lines after
//! these.
//!
//! **When they are drawn is when the systems that draw them run.** A game's systems run while it
//! plays, and those of a plugin named `#[execute_always]` while it is edited too (see
//! [`crate::game`]); so what should show while a level is laid out is drawn from such a plugin.
//! While the game is paused none of its systems run, so what it drew last is kept and shown, rather
//! than nothing.
//!
//! **A world without assets** - a test, a server - has no asset server to register Bevy's asset
//! type with, so not Bevy's plugin either. It is given the storage alone and the collection the
//! asset goes in, which is all `Gizmos` and the handing on need, so a game's system that draws runs
//! there as anywhere else, and what it drew is kept the same way.
//!
//! # What is picked
//!
//! Something drawn only for what is picked - how far a picked light reaches, where a picked enemy is
//! headed - needs to know what is. [`EditorSelection`] says: the entities the editor has picked, a
//! resource like any other, read by the system that draws. The editor sets it every frame its Scene
//! panel is drawn ([`select`]), and the game's C# reads the same as `World.Selection`; in a game on
//! its own nothing is ever picked.

use bevy_app::{App, Last};
use bevy_asset::{AssetServer, Assets};
use bevy_color::{ColorToComponents, LinearRgba, Srgba};
use bevy_ecs::entity::Entity;
use bevy_ecs::resource::Resource;
use bevy_ecs::schedule::IntoScheduleConfigs;
use bevy_ecs::system::{Res, ResMut};
use bevy_ecs::world::World;
use bevy_gizmos::config::{DefaultGizmoConfigGroup, ErasedGizmoConfigGroup, GizmoConfigStore};
use bevy_gizmos::gizmos::GizmoBuffer;
use bevy_gizmos::{AppGizmoBuilder, GizmoAsset, GizmoHandles, GizmoMeshSystems, GizmoPlugin};
use bevy_math::Vec3;

use crate::game::{GameMode, GamePlay};

/// One line a game's gizmos drew, as the editor draws it.
///
/// Its colors are sRGB, as the editor's interface draws in: Bevy keeps a gizmo's colors linear
/// (`src/gizmos.rs:293-299`), and a line is drawn here as it would be on the screen.
#[repr(C)]
#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct GizmoSegment {
    /// Where it starts, in the world.
    pub from: [f32; 3],
    /// Where it ends, in the world.
    pub to: [f32; 3],
    /// Its color where it starts: red, green, blue and alpha, sRGB.
    pub from_color: [f32; 4],
    /// Its color where it ends.
    pub to_color: [f32; 4],
    /// How wide it is drawn, in pixels: its group's line width.
    pub width: f32,
}

/// The entities the editor has picked, for a game's systems to draw more for; empty in a game on its
/// own.
///
/// See the module's *What is picked*. A system reads it as any resource:
/// `selection: Res<EditorSelection>`.
#[derive(Resource, Debug, Default, Clone, PartialEq, Eq)]
pub struct EditorSelection {
    picked: Vec<Entity>,
}

impl EditorSelection {
    /// Whether `entity` is picked.
    pub fn is_selected(&self, entity: Entity) -> bool {
        self.picked.contains(&entity)
    }

    /// What is picked, in the order it was picked.
    pub fn selected(&self) -> impl Iterator<Item = Entity> + '_ {
        self.picked.iter().copied()
    }

    /// Whether nothing is picked.
    pub fn is_empty(&self) -> bool {
        self.picked.is_empty()
    }
}

/// The lines the game's gizmos last drew, kept from one frame to the next for the editor.
#[derive(Resource, Debug, Default)]
struct Drawn(Vec<GizmoSegment>);

/// Installs Bevy's gizmos and what the editor reads of them; see the module's documentation.
///
/// Before a game's plugins, so they find `Gizmos` there as a Bevy game finds it in
/// `DefaultPlugins`, and so its systems are the engine's and run whether the game plays or not.
pub fn enable(app: &mut App) {
    if app.world().contains_resource::<AssetServer>() {
        app.add_plugins(GizmoPlugin);
    } else {
        app.init_resource::<Assets<GizmoAsset>>()
            .init_resource::<GizmoHandles>()
            .init_gizmo_group::<DefaultGizmoConfigGroup>();
    }

    app.init_resource::<EditorSelection>()
        .init_resource::<Drawn>()
        .add_systems(Last, keep.after(GizmoMeshSystems));
}

/// Keeps the lines the frame's gizmos were handed on in, unless the game was held this frame.
fn keep(
    play: Option<Res<GamePlay>>,
    handles: Res<GizmoHandles>,
    assets: Res<Assets<GizmoAsset>>,
    configs: Res<GizmoConfigStore>,
    mut drawn: ResMut<Drawn>,
) {
    if play.is_some_and(|play| play.mode() == GameMode::Paused) {
        return;
    }

    drawn.0.clear();
    for (group, handle) in handles.handles() {
        let (Some(handle), Some((config, _))) = (handle, configs.get_config_dyn(group)) else {
            continue;
        };

        // Switched off by the time its lines are handed on, it draws none, as Bevy's renderer reads it
        // when it takes them (bevy_gizmos_render 0.19.1, `src/lib.rs:152-159`).
        if let Some(asset) = assets.get(handle).filter(|_| config.enabled) {
            lines(asset.buffer(), config.line.width, &mut drawn.0);
        }
    }
}

/// The lines of one group's buffer: its pairs, then its strips, which a point that is not a number
/// breaks (`src/gizmos.rs:593`).
fn lines(
    buffer: &GizmoBuffer<ErasedGizmoConfigGroup, ()>,
    width: f32,
    into: &mut Vec<GizmoSegment>,
) {
    let pairs = buffer.list_positions.as_chunks::<2>().0.iter();
    for (&[from, to], &[from_color, to_color]) in pairs.zip(buffer.list_colors.as_chunks::<2>().0) {
        into.push(segment(from, to, from_color, to_color, width));
    }

    let strips = buffer.strip_positions.windows(2).zip(buffer.strip_colors.windows(2));
    for (ends, colors) in strips {
        if ends[0].is_finite() && ends[1].is_finite() {
            into.push(segment(ends[0], ends[1], colors[0], colors[1], width));
        }
    }
}

fn segment(
    from: Vec3,
    to: Vec3,
    from_color: LinearRgba,
    to_color: LinearRgba,
    width: f32,
) -> GizmoSegment {
    GizmoSegment {
        from: from.to_array(),
        to: to.to_array(),
        from_color: Srgba::from(from_color).to_f32_array(),
        to_color: Srgba::from(to_color).to_f32_array(),
        width,
    }
}

/// The lines the game's gizmos last drew, for the editor to draw; none in a world without them.
pub fn segments(world: &World) -> Vec<GizmoSegment> {
    world.get_resource::<Drawn>().map(|drawn| drawn.0.clone()).unwrap_or_default()
}

/// Says what the editor has picked, for [`EditorSelection`]: those of `picked` that are entities of
/// the world, in that order, each once; and those, for the game's C# to be told the same.
pub fn select(world: &mut World, picked: &[Entity]) -> Vec<Entity> {
    let mut kept: Vec<Entity> = Vec::with_capacity(picked.len());
    for &entity in picked {
        if world.get_entity(entity).is_ok() && !kept.contains(&entity) {
            kept.push(entity);
        }
    }

    let mut selection = world.get_resource_or_init::<EditorSelection>();
    if selection.picked != kept {
        selection.picked.clone_from(&kept);
    }
    kept
}

#[cfg(test)]
mod tests;
