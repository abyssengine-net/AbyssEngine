//! What a game will draw, drawn once where nobody sees it, so it is ready before it is seen.
//!
//! # Why
//!
//! A pipeline, what the GPU draws one kind of thing with, is compiled the first time something
//! needing it is drawn. On Windows, Linux and Android Bevy compiles one off the frame, and the
//! thing shows a frame or two late; on macOS and in a browser it compiles on the frame, which waits
//! (bevy_render 0.20.1, `src/render_resource/pipeline_cache.rs:1058-1090`). Chrome on Windows
//! draws WebGL through Direct3D 11, whose compiler can take seconds over one pipeline of Bevy's lit
//! surface, so a game freezes the first time it draws something new. A browser keeps what it
//! compiled, so it is the first visit that freezes, which is a new player's first look at the game.
//!
//! What decides a pipeline includes how the camera draws, its fog among it, so a batch prepared
//! before the game sets its cameras up is compiled for cameras it will not draw with.
//!
//! So a game names what it will draw, meshes with their materials and instances of prefabs, while
//! it loads ([`begin`]), and is told when every pipeline that took is compiled ([`done`]).
//!
//! # Drawn where nobody sees it
//!
//! Each camera drawing now is copied ([`PrepareCamera`]): a camera of the game's, or the engine's
//! where the game has none. A copy holds what decides which pipelines Bevy draws through a camera
//! with ([`copy_camera`]), its projection, MSAA, HDR, tone mapping, fog, shadow filtering and
//! prepasses, and none of what the game put on it; so what it draws compiles the very pipelines the
//! camera will. The copies draw into a picture nothing shows, and they alone see
//! [`PREPARE_RENDER_LAYER`], which what is prepared is put on, in front of the first copy. They and
//! it are the engine's ([`crate::engine::EngineOwned`]), so no hierarchy lists them, no snapshot
//! keeps them and an editor's Game view leaves them where they are.
//!
//! A prefab's particles are drawn only while there are some, so each emitter of an instance sends a
//! few out ([`PARTICLES`]). A game's lights light the project's layers alone (`crate::layer`), so
//! what is prepared casts no shadow: a shadow's pipeline is a small one, compiled in milliseconds.
//!
//! # Done
//!
//! A batch is done once the renderer has made no new pipeline and compiled none for [`FRAMES`]
//! frames running ([`Compiling`]), and the material file each of its emitters names is read: what
//! is drawn waits for what it needs, a particle whose material file is still being read is drawn
//! with another until it is, and each draws with a pipeline of its own. Or once it has been
//! prepared for [`MOST_FRAMES`], whatever is still missing. Then it is despawned, and the copies
//! with the last batch.

use std::sync::Arc;
use std::sync::atomic::{AtomicBool, AtomicUsize, Ordering};

use bevy_app::{App, Last};
use bevy_asset::{Assets, Handle};
use bevy_camera::visibility::RenderLayers;
use bevy_camera::{Camera, ClearColorConfig, ImageRenderTarget, RenderTarget};
use bevy_ecs::prelude::*;
use bevy_image::Image;
use bevy_math::Vec3;
use bevy_render::render_resource::{PipelineCache, TextureFormat};
use bevy_render::{Render, RenderApp, RenderSystems};
use bevy_transform::components::{GlobalTransform, Transform};

use crate::engine::EngineOwned;
use crate::error::{AbyssError, AbyssResult};

/// The render layer what is prepared is on, which only the copies of the cameras see: past the
/// engine's own (2 to 6) and below the first torn-off window's (16).
pub const PREPARE_RENDER_LAYER: usize = 7;

/// How many frames running a batch waits through with no pipeline made or compiling: one to be seen,
/// one for its material to reach the GPU, one to be drawn, and one to spare.
pub const FRAMES: u32 = 4;

/// The most frames a batch is prepared for, whatever it waits for, so one whose file is never read
/// is not waited for for ever.
pub const MOST_FRAMES: u32 = 600;

/// How many particles each emitter of a prepared instance sends out.
pub const PARTICLES: u32 = 8;

/// How far in front of the first copy what is prepared stands, in meters.
const AHEAD: f32 = 4.0;

/// The width and height of the picture the copies draw into.
const PICTURE: u32 = 64;

/// What is prepared, while it is. It is the engine's too ([`EngineOwned`]), which keeps it out of the
/// hierarchy, snapshots and the game's layers; what moves and draws the game's own and leaves the
/// engine's alone, particles, takes what carries this as the game's ([`GamesOrPrepared`]).
#[derive(Component, Debug, Clone, Copy)]
pub struct Prepared;

/// A query's filter for what is the game's own, or prepared: not the engine's, or [`Prepared`].
pub type GamesOrPrepared = Or<(Without<EngineOwned>, With<Prepared>)>;

/// A copy of a camera, drawing what is prepared.
#[derive(Component, Debug, Clone, Copy)]
pub struct PrepareCamera;

/// The batches being prepared, and the copies drawing them.
#[derive(Resource, Debug, Default)]
pub struct Preparing {
    next: u64,
    batches: Vec<Batch>,
    cameras: Vec<Entity>,
    picture: Option<Handle<Image>>,
    made: usize,
}

#[derive(Debug)]
struct Batch {
    id: u64,
    entities: Vec<Entity>,
    emitters: Vec<Entity>,
    frames: u32,
    age: u32,
}

/// Whether the renderer was compiling a pipeline as it last drew, and how many it had made: written
/// by the render world, read by the game's.
#[derive(Resource, Debug, Clone, Default)]
pub struct Compiling {
    waiting: Arc<AtomicBool>,
    made: Arc<AtomicUsize>,
}

impl Compiling {
    /// Whether it was compiling.
    pub fn now(&self) -> bool {
        self.waiting.load(Ordering::Acquire)
    }

    /// How many pipelines it had made.
    pub fn made(&self) -> usize {
        self.made.load(Ordering::Acquire)
    }
}

/// Gives a world preparing, with the assets: in a world with no renderer, a batch is done after its
/// frames, as nothing compiles there.
pub fn install(app: &mut App) {
    app.init_resource::<Preparing>();
    app.init_resource::<Compiling>();
    app.add_systems(Last, step);
}

/// What tells the game's world that the renderer is compiling: once the renderer has compiled what
/// was asked of it this frame and drawn (bevy_render 0.19.1, `src/lib.rs:427-434`), whether
/// anything is still waiting.
pub fn install_rendering(app: &mut App) {
    let compiling = app.world_mut().get_resource_or_init::<Compiling>().clone();
    if let Some(render_app) = app.get_sub_app_mut(RenderApp) {
        render_app.insert_resource(compiling);
        render_app.add_systems(Render, say_compiling.in_set(RenderSystems::Cleanup));
    }
}

fn say_compiling(cache: Res<PipelineCache>, compiling: Res<Compiling>) {
    compiling.waiting.store(cache.waiting_pipelines().next().is_some(), Ordering::Release);
    compiling.made.store(cache.pipelines().count(), Ordering::Release);
}

/// Starts preparing `drawn`, entities with a mesh and a material, and the instances under each of
/// `roots`: each made the engine's and put on [`PREPARE_RENDER_LAYER`] in front of the copies of
/// the cameras drawing now, which are made if there are none, each emitter among them sending
/// [`PARTICLES`] out. Gives the batch, which [`done`] asks after.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for a root that is not there; nothing is started then.
pub fn begin(world: &mut World, drawn: Vec<Entity>, roots: &[Entity]) -> AbyssResult<u64> {
    if let Some(&missing) = roots.iter().find(|&&root| world.get_entity(root).is_err()) {
        return Err(AbyssError::EntityNotFound(missing.to_bits()));
    }

    let at = cameras(world);
    let mut entities = drawn;
    entities.extend_from_slice(roots);
    bevy_log::info!(
        "preparing {} to draw for {} cameras",
        entities.len(),
        world.resource::<Preparing>().cameras.len()
    );

    let mut emitters = Vec::new();
    let mut waiting = entities.clone();
    while let Some(entity) = waiting.pop() {
        if let Some(children) = world.get::<Children>(entity) {
            waiting.extend(children.iter());
        }
        if world.get::<crate::particles::ParticleEmitter>(entity).is_some() {
            emitters.push(entity);
            world
                .resource::<crate::particles::ParticleRequests>()
                .ask(entity, crate::particles::ParticleRequest::Emit(PARTICLES));
        }
        world.entity_mut(entity).insert((
            EngineOwned,
            Prepared,
            RenderLayers::layer(PREPARE_RENDER_LAYER),
        ));
    }

    for &entity in &entities {
        let mut entity = world.entity_mut(entity);
        match entity.get_mut::<Transform>() {
            Some(mut transform) => transform.translation = at,
            None => {
                entity.insert(Transform::from_translation(at));
            }
        }
    }

    let mut preparing = world.resource_mut::<Preparing>();
    preparing.next += 1;
    let id = preparing.next;
    preparing.batches.push(Batch { id, entities, emitters, frames: 0, age: 0 });
    Ok(id)
}

/// Whether batch `id` is done: true once it is, and for one never begun.
pub fn done(world: &World, id: u64) -> bool {
    world
        .get_resource::<Preparing>()
        .is_none_or(|preparing| !preparing.batches.iter().any(|batch| batch.id == id))
}

/// Where what is prepared stands: in front of the first copy, made with the others where there are
/// none, from the cameras drawing now. The origin where none is.
fn cameras(world: &mut World) -> Vec3 {
    if world.resource::<Preparing>().cameras.is_empty() {
        let engine =
            world.get_resource::<crate::render::EngineCamera>().map(|engine| engine.entity);
        let mut drawing = world.query::<(Entity, &Camera, Has<EngineOwned>, Has<PrepareCamera>)>();
        let mut sources: Vec<(isize, Entity)> = drawing
            .iter(world)
            .filter(|(entity, camera, engine_owned, copy)| {
                camera.is_active && !copy && (!engine_owned || Some(*entity) == engine)
            })
            .map(|(entity, camera, _, _)| (camera.order, entity))
            .collect();
        sources.sort_by_key(|(order, _)| *order);

        if !sources.is_empty() {
            let picture =
                Image::new_target_texture(PICTURE, PICTURE, TextureFormat::Rgba8UnormSrgb, None);
            let picture = world.resource_mut::<Assets<Image>>().add(picture);
            let copies =
                sources.iter().map(|&(order, source)| copy_camera(world, source, order, &picture));
            let copies: Vec<Entity> = copies.collect();

            let mut preparing = world.resource_mut::<Preparing>();
            preparing.cameras = copies;
            preparing.picture = Some(picture);
        }
    }

    let first = world.resource::<Preparing>().cameras.first().copied();
    first
        .and_then(|camera| world.get::<GlobalTransform>(camera))
        .map_or(Vec3::ZERO, |seen_from| seen_from.transform_point(Vec3::NEG_Z * AHEAD))
}

/// A copy of camera `source` drawing [`PREPARE_RENDER_LAYER`] into `picture`, before the camera it
/// copies: what Bevy keys the pipelines it draws with by, as a camera of this engine's can carry
/// it, and nothing else of it; standing where it stands in the world, under no parent.
fn copy_camera(world: &mut World, source: Entity, order: isize, picture: &Handle<Image>) -> Entity {
    use bevy_core_pipeline::prepass::{
        DeferredPrepass, DepthPrepass, MotionVectorPrepass, NormalPrepass,
    };
    use bevy_core_pipeline::tonemapping::{DebandDither, Tonemapping};
    use bevy_post_process as post;

    let copy = world.entity_mut(source).clone_and_spawn_with_opt_in(|copied| {
        copied
            .allow::<(Camera, bevy_camera::Camera3d, bevy_camera::Camera2d, bevy_camera::Projection)>()
            .allow::<(bevy_render::view::Msaa, bevy_camera::Hdr, Tonemapping, DebandDither)>()
            .allow::<(bevy_render::view::ColorGrading, bevy_pbr::DistanceFog, crate::sky::Sky)>()
            .allow::<bevy_light::VolumetricFog>()
            .allow::<(post::bloom::Bloom, post::dof::DepthOfField, post::motion_blur::MotionBlur)>()
            .allow::<(post::effect_stack::ChromaticAberration, post::effect_stack::Vignette)>()
            .allow::<(post::effect_stack::LensDistortion, post::auto_exposure::AutoExposure)>()
            .allow::<(bevy_light::ShadowFilteringMethod, bevy_light::EnvironmentMapLight)>()
            .allow::<(DepthPrepass, NormalPrepass, MotionVectorPrepass, DeferredPrepass)>()
            .allow::<GlobalTransform>();
    });

    let mut entity = world.entity_mut(copy);
    if let Some(seen_from) = entity.get::<GlobalTransform>().copied() {
        entity.insert(seen_from.compute_transform());
    }
    if let Some(mut camera) = entity.get_mut::<Camera>() {
        camera.order = order - 1_000;
        camera.is_active = true;
        camera.viewport = None;
        camera.clear_color = ClearColorConfig::Default;
    }
    entity.insert((
        RenderTarget::Image(ImageRenderTarget { handle: picture.clone(), scale_factor: 1.0 }),
        RenderLayers::layer(PREPARE_RENDER_LAYER),
        EngineOwned,
        PrepareCamera,
        bevy_ecs::name::Name::new("Prepare Camera"),
    ));
    copy
}

/// A frame: each batch's frames counted, from none again while the renderer made or compiled a
/// pipeline or one of its emitters' files is not read, and one done despawned, with the copies and
/// their picture once none is left.
fn step(
    mut commands: Commands,
    mut preparing: ResMut<Preparing>,
    compiling: Option<Res<Compiling>>,
    emitters: Query<&crate::particles::ParticleEmitter>,
    standard: Option<Res<Assets<bevy_pbr::StandardMaterial>>>,
    shaded: Option<Res<Assets<crate::shading::ShaderMaterial>>>,
) {
    if preparing.batches.is_empty() {
        return;
    }

    let (compiling, made) =
        compiling.map_or((false, 0), |compiling| (compiling.now(), compiling.made()));
    let quiet = !compiling && made == preparing.made;
    preparing.made = made;

    let read = |emitter: Entity| {
        use crate::particles::EmitterMaterial;
        match emitters.get(emitter).map(|emitter| &emitter.material) {
            Ok(EmitterMaterial::Standard(file)) => {
                standard.as_ref().is_none_or(|read| read.contains(file))
            }
            Ok(EmitterMaterial::Shaded(file)) => {
                shaded.as_ref().is_none_or(|read| read.contains(file))
            }
            Ok(EmitterMaterial::None) | Err(_) => true,
        }
    };
    for batch in &mut preparing.batches {
        batch.age += 1;
        let ready = quiet && batch.emitters.iter().all(|&emitter| read(emitter));
        batch.frames = if ready { batch.frames + 1 } else { 0 };
    }

    let (over, going): (Vec<Batch>, Vec<Batch>) = std::mem::take(&mut preparing.batches)
        .into_iter()
        .partition(|batch| batch.frames >= FRAMES || batch.age >= MOST_FRAMES);
    preparing.batches = going;
    for entity in over.into_iter().flat_map(|batch| batch.entities) {
        commands.entity(entity).try_despawn();
    }

    // The copies with the last batch; their picture goes as the last hold of it does.
    if preparing.batches.is_empty() {
        for camera in std::mem::take(&mut preparing.cameras) {
            commands.entity(camera).try_despawn();
        }
        preparing.picture = None;
    }
}

#[cfg(test)]
mod tests;
