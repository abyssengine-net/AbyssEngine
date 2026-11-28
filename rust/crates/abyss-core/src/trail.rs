//! Trail: a ribbon left behind an entity as it moves - a sword's swing, a bullet, a dash, a comet.
//!
//! # What it says, and what it does
//!
//! [`Trail`] is what a person sets and a scene saves: how long each point it leaves lasts, how far its
//! entity goes before it leaves another, how wide it is and its color from its head to its tail, and
//! how it is drawn. What it does lives elsewhere: the points each Trail has left are kept by the world
//! ([`TrailRuns`]), which no scene saves, no Stop puts back and no Duplicate copies.
//!
//! # Its points
//!
//! While it is emitting, its entity leaves a point where it is each time it has gone Minimum
//! Vertex Distance from the last, and each lasts Time seconds. Its ribbon runs from the entity, its head,
//! through them from the newest to the oldest, its tail. One that stops emitting lets go of its head
//! and fades as its points go. They are where the entity was in the world, whatever its parent does
//! after: a trail behind a wheel stays on the road, not on the car.
//!
//! # While the game is edited
//!
//! A Trail is left as its entity is moved in the Scene panel too, so how it looks can be tried
//! without playing. Every Trail is begun again, empty, as play starts and as it stops, and is held
//! while the game is paused.
//!
//! # Drawn as an emitter's trails are
//!
//! Its ribbon is one mesh, made again each frame by what draws a Particle Emitter's trails
//! ([`crate::particles::trails::ribbon_mesh`], [`crate::particles::draw`]): in 3D facing the camera,
//! or lying in its entity's XZ plane, facing its +Y, as a Particle Plane does; flat among sprites by
//! its sorting layer and order. Its texture - a soft streak until it is given one - is stretched along
//! it or tiled, and blended as it says; in 3D a material file may say how it looks instead. Both are
//! kept among its choices as an emitter's are ([`TEXTURE_CHOICE`], [`MATERIAL_CHOICE`]).
//!
//! # From a game's code
//!
//! C# (`world.Trails`) and Rust ([`GameTrails`]) turn its emitting on and off, clear it - as its
//! entity is moved far at once, say - add points of their own, and read them.

use std::collections::VecDeque;

use bevy_app::{App, PostUpdate};
use bevy_asset::Handle;
use bevy_color::{Alpha, Color};
use bevy_ecs::component::ComponentId;
use bevy_ecs::prelude::*;
use bevy_ecs::system::SystemParam;
use bevy_image::Image;
use bevy_math::{Vec3, Vec4};
use bevy_mesh::Mesh;
use bevy_platform::collections::HashMap;
use bevy_reflect::Reflect;
use bevy_reflect::prelude::ReflectDefault;
use bevy_time::Time;
use bevy_transform::TransformSystems;
use bevy_transform::components::GlobalTransform;

use crate::asset::AssetRegistry;
use crate::engine::EngineOwned;
use crate::game::{GameMode, GamePlay};
use crate::hint::{SortingLayerRef, Tooltip};
use crate::particles::trails::{
    RibbonAlignment, RibbonFacing, RibbonPoint, RibbonShape, RibbonTexture, SOFT_STREAK,
    TrailPoint, TrailTextureMode,
};
use crate::particles::{
    EmitterMaterial, ParticleBlending, ParticleColor, ParticleColorKey, ParticleCurve,
    ParticleGradient, ParticleKey, ParticleNumber,
};
use crate::{AbyssError, AbyssResult};

#[cfg(test)]
mod tests;

/// Where a Trail keeps its texture among its choices.
pub const TEXTURE_CHOICE: &str = "texture";

/// Where a Trail keeps its material among its choices.
pub const MATERIAL_CHOICE: &str = "material";

/// A ribbon left behind its entity as it moves. See the module's notes.
#[derive(Component, Reflect, Clone, Debug, PartialEq)]
#[reflect(Component, Default, Clone)]
pub struct Trail {
    /// Whether its entity leaves points as it moves; off, the ribbon lets go of it and fades as its
    /// points go.
    #[reflect(@Tooltip("Leaves points as its entity moves. Off, the trail lets go of it and fades as its points go."))]
    pub emitting: bool,
    /// How long each point lasts, in seconds.
    #[reflect(@Tooltip("How long each point it leaves lasts, in seconds: how long the trail is behind a moving entity."))]
    pub time: f32,
    /// How far its entity goes before it leaves another point, in units.
    #[reflect(@Tooltip("How far its entity goes before it leaves another point, in units: less is smoother and costs more."))]
    pub minimum_vertex_distance: f32,
    /// How wide it is, in units, times Width over Trail.
    #[reflect(@Tooltip("How wide it is, in units, times Width over Trail."))]
    pub width: f32,
    /// How wide it is along it, from its head to its tail, times Width.
    #[reflect(@Tooltip("How wide it is along it, from its head to its tail, times Width."))]
    pub width_over_trail: ParticleNumber,
    /// Its color along it, from its head to its tail.
    #[reflect(@Tooltip("Its color along it, from its head to its tail."))]
    pub color_over_trail: ParticleColor,
    /// Which way it faces in 3D.
    #[reflect(@Tooltip("View: facing the camera. Local: lying in its entity's XZ plane, facing its +Y."))]
    pub alignment: RibbonAlignment,
    /// How many points round each corner it turns: none cuts it.
    #[reflect(@Tooltip("How many points round each corner it turns: 0 cuts it. A thin trail looks round with a few, a thick one wants more."))]
    pub corner_vertices: u32,
    /// How many points round each of its ends: none leaves it flat.
    #[reflect(@Tooltip("How many points round each of its ends: 0 leaves it flat."))]
    pub end_cap_vertices: u32,
    /// How its texture lies along it.
    #[reflect(@Tooltip("Stretch: once from its head to its tail. Tile: again and again, once every Tile Length units."))]
    pub texture_mode: TrailTextureMode,
    /// Tile: how far along it the texture goes once, in units.
    #[reflect(@Tooltip("Tile: how far along it the texture goes once, in units."))]
    pub tile_length: f32,
    /// How it is drawn over what is behind it.
    #[reflect(@Tooltip("Alpha: over what is behind it. Additive: added to it, so it glows. Opaque: solid, the nearest drawn wherever it crosses anything, itself too, its texture's see-through parts cut away."))]
    pub blending: ParticleBlending,
    /// Whether it is drawn flat, among sprites by a 2D camera, rather than in 3D.
    #[reflect(@Tooltip("Drawn among sprites by a 2D camera, rather than in 3D."))]
    pub flat: bool,
    /// The picture it is drawn with: [`SOFT_STREAK`] until it is given one. Kept by the world as one
    /// of its choices, as an emitter's texture is.
    pub texture: Handle<Image>,
    /// A material file it is drawn with in 3D, in place of its texture and blending. Kept by the world
    /// as one of its choices, as an emitter's material is.
    pub material: EmitterMaterial,
    /// Flat: its sorting layer, by the identity the project's list gives it, as a sprite's is.
    #[reflect(@SortingLayerRef)]
    #[reflect(@Tooltip("Flat: the sorting layer it is drawn in among sprites."))]
    pub sorting_layer: u32,
    /// Flat: its order in that layer, a higher one drawn over a lower one: under the sprites of its
    /// layer at theirs until it is given one, so it is drawn behind the sprite it follows.
    #[reflect(@Tooltip("Flat: its order in its layer; a higher one is drawn over a lower one. One under a sprite's is drawn behind it."))]
    pub order_in_layer: i32,
}

impl Default for Trail {
    /// A second long, a point every tenth of a unit, half a unit wide at its head and tapering to
    /// nothing at its tail, white fading out along it, its soft streak laid over what is behind it.
    fn default() -> Self {
        let clear = Color::WHITE.with_alpha(0.0);
        Self {
            emitting: true,
            time: 1.0,
            minimum_vertex_distance: 0.1,
            width: 0.5,
            width_over_trail: ParticleNumber::Curve(ParticleCurve {
                keys: vec![ParticleKey::at(0.0, 1.0), ParticleKey::at(1.0, 0.0)],
            }),
            color_over_trail: ParticleColor::Gradient(ParticleGradient {
                keys: vec![
                    ParticleColorKey { time: 0.0, color: Color::WHITE },
                    ParticleColorKey { time: 1.0, color: clear },
                ],
            }),
            alignment: RibbonAlignment::View,
            corner_vertices: 0,
            end_cap_vertices: 0,
            texture_mode: TrailTextureMode::Stretch,
            tile_length: 1.0,
            blending: ParticleBlending::Alpha,
            flat: false,
            texture: SOFT_STREAK,
            material: EmitterMaterial::None,
            sorting_layer: crate::sprite::DEFAULT_LAYER,
            order_in_layer: -1,
        }
    }
}

/// What one Trail has left behind: its points, the oldest first, and where its entity is and which
/// way is up for it as of the last frame.
#[derive(Debug, Clone, Default, PartialEq)]
pub struct TrailRun {
    /// Its points, the oldest first, each where its entity was in the world and when, in the trails'
    /// own time.
    pub points: VecDeque<TrailPoint>,
    /// Where its entity is in the world: its head, while it is emitting.
    pub head: Vec3,
    /// Its entity's +Y in the world: what a ribbon lying in its plane faces.
    pub up: Vec3,
}

/// What every Trail has left behind, by its entity, and the time they have run; see the module's
/// notes.
#[derive(Resource, Debug, Default)]
pub struct TrailRuns {
    runs: HashMap<Entity, TrailRun>,
    /// How long the trails have run, in seconds: what each point is stamped with.
    clock: f32,
    /// Whether these were left while the game was edited.
    editing: bool,
}

impl TrailRuns {
    /// What the Trail on `entity` has left; none before its first frame.
    pub fn get(&self, entity: Entity) -> Option<&TrailRun> {
        self.runs.get(&entity)
    }

    /// What every Trail has left, by its entity.
    pub fn iter(&self) -> impl Iterator<Item = (Entity, &TrailRun)> {
        self.runs.iter().map(|(entity, run)| (*entity, run))
    }

    /// The points the Trail on `entity` has left, the oldest first, where they are in the world.
    pub fn points(&self, entity: Entity) -> Vec<Vec3> {
        self.runs
            .get(&entity)
            .map(|run| run.points.iter().map(|point| point.position).collect())
            .unwrap_or_default()
    }

    /// Lets go of every point the Trail on `entity` has left: its ribbon begins again from where its
    /// entity is.
    pub fn clear(&mut self, entity: Entity) {
        if let Some(run) = self.runs.get_mut(&entity) {
            run.points.clear();
        }
    }

    /// Has the Trail on `entity` leave a point at `position`, in the world, now: its newest, lasting
    /// as each it leaves does.
    pub fn add_point(&mut self, entity: Entity, position: Vec3) {
        let born = self.clock;
        let run = self.runs.entry(entity).or_insert_with(|| TrailRun {
            points: VecDeque::new(),
            head: position,
            up: Vec3::Y,
        });
        run.points.push_back(TrailPoint { position, born });
    }
}

/// Leaves each Trail's points as its entity moves, and lets go of those that have lasted their time,
/// while the game plays and while it is edited; holds them while it is paused. Every Trail is begun
/// again as play starts and as it stops, and one whose Trail is gone goes with it.
pub(crate) fn follow(
    play: Option<Res<GamePlay>>,
    time: Option<Res<Time>>,
    mut runs: ResMut<TrailRuns>,
    trails: Query<(Entity, &Trail, &GlobalTransform), Without<EngineOwned>>,
) {
    let mode = play.map_or(GameMode::Playing, |play| play.mode());
    let editing = mode == GameMode::Editing;
    if runs.editing != editing {
        runs.runs.clear();
        runs.editing = editing;
    }
    if mode == GameMode::Paused {
        return;
    }

    runs.clock += time.map_or(1.0 / 60.0, |time| time.delta_secs());
    let now = runs.clock;
    let kept = &mut runs.runs;
    kept.retain(|entity, _| trails.contains(*entity));
    for (entity, trail, transform) in &trails {
        let run = kept.entry(entity).or_default();
        run.head = transform.translation();
        run.up = *transform.up();
        let far = run
            .points
            .back()
            .is_none_or(|last| last.position.distance(run.head) >= trail.minimum_vertex_distance);
        if trail.emitting && far {
            run.points.push_back(TrailPoint { position: run.head, born: now });
        }
        while run.points.front().is_some_and(|point| now - point.born > trail.time) {
            run.points.pop_front();
        }
    }
}

/// The ribbon `trail` draws through what it has left, `run`, from its head to its tail, in the world:
/// its entity first while it is emitting, then its points from the newest to the oldest, each as wide
/// and of the color Width over Trail and Color over Trail say for how far along it is; its numbers
/// between two picked by `lot`, its own. Empty with fewer than two points.
pub fn ribbon_of(trail: &Trail, run: &TrailRun, lot: f32) -> Vec<RibbonPoint> {
    let mut points: Vec<Vec3> = Vec::with_capacity(run.points.len() + 1);
    if trail.emitting {
        points.push(run.head);
    }
    for point in run.points.iter().rev() {
        if points.last().is_none_or(|last| last.distance(point.position) > 1e-5) {
            points.push(point.position);
        }
    }
    if points.len() < 2 {
        return Vec::new();
    }

    let ts = crate::particles::trails::along(&points);
    points
        .iter()
        .zip(ts)
        .map(|(&position, t)| {
            let color = trail.color_over_trail.at(t, lot);
            RibbonPoint {
                position,
                width: trail.width * trail.width_over_trail.at(t, lot).max(0.0),
                color: Vec4::new(color.red, color.green, color.blue, color.alpha),
            }
        })
        .collect()
}

/// The mesh of the ribbon `trail`, on `entity`, draws through `run`, from where the mesh stands at
/// `at`: flat, facing the camera or lying in its entity's plane, as it says. None with fewer than two
/// points.
pub fn mesh_of(trail: &Trail, run: &TrailRun, entity: Entity, at: Vec3) -> Option<Mesh> {
    let ribbon = ribbon_of(trail, run, crate::particles::trails::lot_of(entity.to_bits()));
    if ribbon.is_empty() {
        return None;
    }
    let facing = match (trail.flat, trail.alignment) {
        (true, _) => RibbonFacing::Flat,
        (false, RibbonAlignment::View) => RibbonFacing::Camera,
        (false, RibbonAlignment::Local) => RibbonFacing::Lying(run.up),
    };
    let texture = RibbonTexture { mode: trail.texture_mode, tile_length: trail.tile_length };
    let shape =
        RibbonShape { corners: trail.corner_vertices, caps: trail.end_cap_vertices, closed: false };
    Some(crate::particles::trails::ribbon_mesh(
        std::slice::from_ref(&ribbon),
        at,
        facing,
        texture,
        shape,
    ))
}

// ---- Kept among its choices -----------------------------------------------------------------------

/// Whether `component` is the Trail.
pub(crate) fn is_trail(world: &World, component: ComponentId) -> bool {
    world.components().get_info(component).and_then(|info| info.type_id())
        == Some(core::any::TypeId::of::<Trail>())
}

/// Whether two entities' Trails are drawn with the same texture, or neither has a Trail: what tells a
/// scene whether a load gives it its texture as it is (`crate::implied`).
pub(crate) fn same_texture(world: &World, entity: Entity, other: Entity) -> bool {
    let drawn = |entity| world.get::<Trail>(entity).map(|trail| &trail.texture);
    drawn(entity) == drawn(other)
}

/// Whether two entities' Trails are drawn with the same material, or neither has a Trail.
pub(crate) fn same_material(world: &World, entity: Entity, other: Entity) -> bool {
    let drawn = |entity| world.get::<Trail>(entity).map(|trail| &trail.material);
    drawn(entity) == drawn(other)
}

/// The texture a Trail is drawn with, as a scene keeps it: `null` for the soft streak, and an image as
/// a sprite's is written. `None` for an entity with no Trail, and for an image the engine neither made
/// nor read from a file.
pub(crate) fn texture_choice(
    world: &World,
    registry: &AssetRegistry,
    entity: Entity,
) -> Option<String> {
    let trail = world.get_entity(entity).ok()?.get::<Trail>()?;
    crate::sprite::image_written(registry, &trail.texture, &SOFT_STREAK)
        .map(|written| written.to_string())
}

/// Has a Trail drawn with the texture `json` names, as [`texture_choice`] writes one.
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`] for JSON naming no image that way, what reading the file refuses,
/// [`AbyssError::EntityNotFound`] for an entity that is gone, and
/// [`AbyssError::ComponentNotPresent`] for one with no Trail.
pub(crate) fn choose_texture(
    world: &mut World,
    registry: &mut AssetRegistry,
    entity: Entity,
    component: ComponentId,
    json: &str,
) -> AbyssResult<()> {
    let invalid = |why: &str| AbyssError::InvalidChoice(format!("a Trail's texture {why}: {json}"));
    let value: serde_json::Value =
        serde_json::from_str(json).map_err(|_| invalid("is not JSON"))?;
    let (image, _) = crate::sprite::image_named(world, registry, &value, &invalid)?;
    let handle =
        if image == crate::asset::NO_ASSET { SOFT_STREAK } else { registry.image(image)? };

    let mut trail = trail_mut(world, entity, component)?;
    if trail.texture != handle {
        trail.texture = handle;
    }
    Ok(())
}

/// The material a Trail is drawn with, as a scene keeps it: `null` for none, and a file by its path
/// and identity. `None` for an entity with no Trail, and for a material no file was read for.
pub(crate) fn material_choice(
    world: &World,
    registry: &AssetRegistry,
    entity: Entity,
) -> Option<String> {
    let trail = world.get_entity(entity).ok()?.get::<Trail>()?;
    crate::particles::material::material_written(registry, &trail.material)
}

/// Has a Trail drawn with the material `json` names, as [`material_choice`] writes one.
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`] for JSON naming no material that way, what reading the file refuses,
/// [`AbyssError::EntityNotFound`] for an entity that is gone, and
/// [`AbyssError::ComponentNotPresent`] for one with no Trail.
pub(crate) fn choose_material(
    world: &mut World,
    registry: &mut AssetRegistry,
    entity: Entity,
    component: ComponentId,
    json: &str,
) -> AbyssResult<()> {
    let invalid =
        |why: &str| AbyssError::InvalidChoice(format!("a Trail's material {why}: {json}"));
    let value: serde_json::Value =
        serde_json::from_str(json).map_err(|_| invalid("is not JSON"))?;
    let material = match &value {
        serde_json::Value::Null => EmitterMaterial::None,
        serde_json::Value::Object(named) => {
            crate::particles::material::material_named(world, registry, named, &invalid)?
        }
        _ => return Err(invalid("is neither none nor a file")),
    };

    let mut trail = trail_mut(world, entity, component)?;
    if trail.material != material {
        trail.material = material;
    }
    Ok(())
}

/// The Trail on `entity`, to change.
fn trail_mut(
    world: &mut World,
    entity: Entity,
    component: ComponentId,
) -> AbyssResult<Mut<'_, Trail>> {
    let found =
        world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    found.into_mut::<Trail>().ok_or(AbyssError::ComponentNotPresent {
        entity: entity.to_bits(),
        component: component.index() as u32,
    })
}

// ---- From a game's code ----------------------------------------------------------------------------

/// What a game's Rust systems do with Trails: turn one's emitting on and off, clear what it has left,
/// add points of their own, and read them.
///
/// ```ignore
/// fn on_teleport(mut trails: GameTrails, moved: MessageReader<Teleported>) {
///     for teleported in moved.read() {
///         trails.clear(teleported.entity);
///     }
/// }
/// ```
#[derive(SystemParam)]
pub struct GameTrails<'w, 's> {
    runs: ResMut<'w, TrailRuns>,
    trails: Query<'w, 's, &'static mut Trail>,
}

impl GameTrails<'_, '_> {
    /// Whether the Trail on `entity` leaves points as it moves; false for an entity with none.
    pub fn emitting(&self, entity: Entity) -> bool {
        self.trails.get(entity).is_ok_and(|trail| trail.emitting)
    }

    /// Has the Trail on `entity` leave points as it moves, or stop; nothing for an entity with none.
    pub fn set_emitting(&mut self, entity: Entity, emitting: bool) {
        if let Ok(mut trail) = self.trails.get_mut(entity)
            && trail.emitting != emitting
        {
            trail.emitting = emitting;
        }
    }

    /// Lets go of every point the Trail on `entity` has left.
    pub fn clear(&mut self, entity: Entity) {
        self.runs.clear(entity);
    }

    /// Has the Trail on `entity` leave a point at `position`, in the world, now.
    pub fn add_point(&mut self, entity: Entity, position: Vec3) {
        self.runs.add_point(entity, position);
    }

    /// The points the Trail on `entity` has left, the oldest first, in the world.
    pub fn points(&self, entity: Entity) -> Vec<Vec3> {
        self.runs.points(entity)
    }
}

/// Gives a world Trails: the component, what they leave and what leaves it, in a world with no
/// renderer as in a drawn one. Called with the assets.
pub fn install(app: &mut App) {
    app.register_type::<Trail>();
    app.register_type::<RibbonAlignment>();
    app.init_resource::<TrailRuns>();
    app.add_systems(PostUpdate, follow.after(TransformSystems::Propagate));
}
