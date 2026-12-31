//! Pictures the editor's Project panel shows on a material's tile: the material drawn on a sphere,
//! once, and kept as a PNG.
//!
//! # Apart, in the same world
//!
//! As the preview's model is ([`crate::preview`]): the sphere the editor makes for a material is
//! the engine's and on [`THUMBNAIL_RENDER_LAYER`], which only the thumbnails' camera sees, lit by a
//! light of its own on that layer and by the preview's studio. It stands at [`STAGE`], far below
//! the origin, out of reach of a scene's point and spot lights, which the GPU clusters whatever
//! layer they are on.
//!
//! # One at a time, once it can be drawn
//!
//! Spheres asked for wait their turn hidden. One is drawn once its mesh, its material and every
//! image the material reads are loaded, or once it has waited [`LONGEST_WAIT`] frames for them, and
//! then for [`SETTLE_FRAMES`] more, for the render world to have them. A picture with nothing
//! drawn in it - a pipeline still compiling, which Bevy draws nothing with meanwhile, as a blended
//! material's is the first time - is taken again [`RETRY_FRAMES`] frames on, up to [`MOST_TRIES`]
//! times, and then given up on. The camera draws only while one is being drawn.
//!
//! # A sprite
//!
//! A material running a sprite's shader is drawn on a sprite, which only a 2D camera draws, so the
//! thumbnails keep one beside their 3D camera, as the preview does (`crate::preview`): on the same
//! layer, looking at [`STAGE`] and drawing into the same picture after the 3D camera clears it, on
//! while a sprite is drawn. A sprite waits for its image and its material as a sphere waits for
//! its mesh and material.
//!
//! # A UI element
//!
//! A material running a UI shader is drawn on a UI element, which the 3D camera draws over what it
//! cleared, as the preview's does (`crate::preview`): a square in the middle, as much of the
//! picture as a sprite is. It waits for its material as a sprite does, and is not moved to
//! [`STAGE`], as nothing but the camera it names draws it.
//!
//! # Read back as a screenshot
//!
//! By Bevy's `Screenshot`, as [`crate::capture`] takes one (bevy_render 0.20.1,
//! `src/view/window/screenshot.rs`), from an image [`SIDE`] pixels square that is see-through where
//! nothing is drawn, so the tile's own color shows round the sphere. Its edges, blended with that
//! nothing, are made their own color again, their alpha kept, before the PNG is written.

#[cfg(test)]
mod tests;

use std::collections::VecDeque;
use std::path::{Path, PathBuf};

use bevy_asset::{Asset, AssetId, Assets, Handle};
use bevy_camera::visibility::{RenderLayers, Visibility};
use bevy_camera::{
    Camera, Camera3d, ClearColorConfig, ImageRenderTarget, PerspectiveProjection, Projection,
    RenderTarget,
};
use bevy_color::{Color, Srgba};
use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::Children;
use bevy_ecs::observer::On;
use bevy_ecs::resource::Resource;
use bevy_ecs::system::ResMut;
use bevy_ecs::world::World;
use bevy_image::Image;
use bevy_light::{AmbientLight, DirectionalLight};
use bevy_math::Vec3;
use bevy_mesh::{Mesh, Mesh3d};
use bevy_pbr::MeshMaterial3d;
use bevy_render::render_resource::TextureFormat;
use bevy_render::view::screenshot::{Screenshot, ScreenshotCaptured};
use bevy_transform::components::Transform;

use crate::error::{AbyssError, AbyssResult};
use crate::shading::ShaderMaterial;
use crate::surface::SurfaceMaterial;

/// The render layer the thumbnails' camera and light, and the spheres they draw, are on, and
/// nothing else is; see [`crate::render_layers::THUMBNAIL`]. No camera of the editor's sees it, so
/// neither does the thumbnails' light light what one draws.
pub const THUMBNAIL_RENDER_LAYER: usize = crate::render_layers::THUMBNAIL;

/// How wide and how high a thumbnail is, in pixels: the largest picture the Project panel keeps.
pub const SIDE: u32 = 128;

/// Where a sphere is drawn: ten kilometers below the origin, where a scene's lights do not reach.
pub const STAGE: Vec3 = Vec3::new(0.0, -10_000.0, 0.0);

/// The radius of the sphere drawn, in meters: the engine's sphere, one across.
const RADIUS: f32 = 0.5;

/// How much room is left round the sphere: the camera stands back far enough to see this many
/// times its radius.
const MARGIN: f32 = 1.1;

/// The most frames a sphere waits for its mesh, its material and their images before it is drawn
/// all the same: two seconds at sixty frames a second.
pub const LONGEST_WAIT: u32 = 120;

/// The frames a sphere is drawn before its picture is taken, once what it is drawn with is
/// loaded: one for the render world, which runs a frame behind (bevy_render 0.20.1,
/// `src/pipelined_rendering.rs:111-135`), to have it, and two for what it prepares a frame after.
pub const SETTLE_FRAMES: u32 = 3;

/// How many pictures with nothing drawn in them are taken before a sphere is given up on: with
/// [`RETRY_FRAMES`] between them, about six seconds at sixty frames a second, which a pipeline
/// compiled the first time takes less than.
pub const MOST_TRIES: u32 = 20;

/// The frames waited after a picture with nothing drawn in it before the next is taken.
pub const RETRY_FRAMES: u32 = 15;

/// The most frames a screenshot asked for may take to come back before it is asked for again.
const SHOT_WAIT: u32 = 30;

/// The thumbnails' camera and light, the image it draws into, and the spheres asked for.
#[derive(Resource)]
pub struct Thumbnails {
    camera: Entity,
    /// The 2D camera, which draws a sprite; see the module docs.
    sprites: Entity,
    light: Entity,
    target: Handle<Image>,
    waiting: VecDeque<Wanted>,
    drawing: Option<Drawing>,
    finished: VecDeque<Finished>,
}

impl Thumbnails {
    /// The thumbnails' camera.
    pub fn camera(&self) -> Entity {
        self.camera
    }

    /// The thumbnails' 2D camera, which draws a sprite.
    pub fn sprite_camera(&self) -> Entity {
        self.sprites
    }

    /// The thumbnails' light.
    pub fn light(&self) -> Entity {
        self.light
    }
}

/// A sphere asked for, and where its picture goes.
struct Wanted {
    root: Entity,
    file: PathBuf,
}

/// The sphere being drawn, and how far it has got.
struct Drawing {
    wanted: Wanted,
    /// Frames since its turn came.
    frames: u32,
    /// The frame what it is drawn with was loaded in, or it was drawn all the same.
    ready: Option<u32>,
    /// Pictures taken of it with nothing drawn.
    tries: u32,
    /// The screenshot asked for, and the frame it was asked in.
    shot: Option<(Entity, u32)>,
}

/// A thumbnail done with: drawn and written, or given up on, which the log says why.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Finished {
    /// The sphere it was drawn of, which the editor made and takes away.
    pub root: Entity,
    /// Whether its PNG was written.
    pub written: bool,
}

/// Has the thumbnails drawn, in an app that draws.
pub fn install_rendering(app: &mut bevy_app::App) {
    // Before the frame's transforms and visibility are worked out, so a sphere shown or a camera
    // switched on is drawn the same frame.
    app.add_systems(bevy_app::PreUpdate, advance);
}

/// Asks for the picture of `root`, and what is under it, to be drawn and written to `file`, a PNG,
/// its folder made: once the spheres asked for before it are done. It is the engine's from now on,
/// on the thumbnails' layer and hidden until its turn, and stands at [`STAGE`], or, a UI element,
/// is drawn by the thumbnails' camera (see the module docs). [`take_finished`] says when it is
/// done, after which the editor takes it away.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for a root that is not there, and
/// [`AbyssError::AssetsNotEnabled`] for a world keeping no images.
pub fn take(world: &mut World, root: Entity, file: &Path) -> AbyssResult<()> {
    if world.get_entity(root).is_err() {
        return Err(AbyssError::EntityNotFound(root.to_bits()));
    }
    if !world.contains_resource::<Assets<Image>>() {
        return Err(AbyssError::AssetsNotEnabled);
    }

    let mut waiting = vec![root];
    while let Some(entity) = waiting.pop() {
        if let Some(children) = world.get::<Children>(entity) {
            waiting.extend(children.iter());
        }
        world
            .entity_mut(entity)
            .insert((crate::engine::EngineOwned, RenderLayers::layer(THUMBNAIL_RENDER_LAYER)));
    }
    let camera = thumbnails(world).camera;
    world.entity_mut(root).insert(Visibility::Hidden);
    if world.get::<bevy_ui::Node>(root).is_some() {
        crate::preview::frame_element(world, root, camera, 100.0 / MARGIN);
    } else {
        let mut held = world.entity_mut(root);
        match held.get_mut::<Transform>() {
            Some(mut transform) => transform.translation = STAGE,
            None => {
                held.insert(Transform::from_translation(STAGE));
            }
        }
    }

    thumbnails(world).waiting.push_back(Wanted { root, file: file.to_path_buf() });
    Ok(())
}

/// The oldest thumbnail done with since this was last asked, or none.
pub fn take_finished(world: &mut World) -> Option<Finished> {
    world.get_resource_mut::<Thumbnails>()?.finished.pop_front()
}

/// How many spheres are waiting or being drawn.
pub fn waiting(world: &World) -> usize {
    world.get_resource::<Thumbnails>().map_or(0, |thumbnails| {
        thumbnails.waiting.len() + usize::from(thumbnails.drawing.is_some())
    })
}

/// The thumbnails' camera and light, and the image it draws into, made the first time they are
/// wanted.
fn thumbnails(world: &mut World) -> bevy_ecs::world::Mut<'_, Thumbnails> {
    if !world.contains_resource::<Thumbnails>() {
        let layer = RenderLayers::layer(THUMBNAIL_RENDER_LAYER);
        let target =
            world.resource_mut::<Assets<Image>>().add(crate::paint::view_image(SIDE, SIDE));
        let studio = crate::preview::studio(world);

        let projection = PerspectiveProjection::default();
        let distance = RADIUS * MARGIN / (projection.fov * 0.5).sin();
        let (yaw, pitch) = (25f32.to_radians(), 20f32.to_radians());
        let toward = Vec3::new(yaw.sin() * pitch.cos(), pitch.sin(), -yaw.cos() * pitch.cos());
        let looking =
            Transform::from_translation(STAGE + toward * distance).looking_at(STAGE, Vec3::Y);

        let camera = world
            .spawn((
                Camera3d::default(),
                Camera {
                    // Before the preview's and the editor's interface.
                    order: -2,
                    is_active: false,
                    clear_color: ClearColorConfig::Custom(Color::NONE),
                    ..Default::default()
                },
                RenderTarget::Image(ImageRenderTarget {
                    handle: target.clone(),
                    scale_factor: 1.0,
                }),
                Projection::Perspective(PerspectiveProjection {
                    near: (distance - RADIUS) * 0.5,
                    far: (distance + RADIUS) * 4.0,
                    ..projection
                }),
                AmbientLight {
                    color: Color::WHITE,
                    brightness: if studio.is_some() {
                        0.0
                    } else {
                        crate::preview::AMBIENT_BRIGHTNESS
                    },
                    ..Default::default()
                },
                looking,
                layer.clone(),
                crate::engine::EngineOwned,
                bevy_ecs::name::Name::new("Thumbnail Camera"),
            ))
            .id();
        if let Some(mut studio) = studio {
            // Laid out round the camera, as the preview's is.
            studio.rotation = looking.rotation;
            world.entity_mut(camera).insert(studio);
        }

        let sprites = world
            .spawn((
                bevy_camera::Camera2d,
                Camera {
                    // After the 3D camera, over what it cleared.
                    order: -1,
                    is_active: false,
                    clear_color: ClearColorConfig::None,
                    msaa_writeback: bevy_camera::MsaaWriteback::Off,
                    ..Default::default()
                },
                RenderTarget::Image(ImageRenderTarget {
                    handle: target.clone(),
                    scale_factor: 1.0,
                }),
                Projection::Orthographic(bevy_camera::OrthographicProjection {
                    scaling_mode: bevy_camera::ScalingMode::FixedVertical {
                        viewport_height: 2.0 * RADIUS * MARGIN,
                    },
                    ..bevy_camera::OrthographicProjection::default_2d()
                }),
                Transform::from_translation(STAGE),
                layer.clone(),
                crate::engine::EngineOwned,
                bevy_ecs::name::Name::new("Thumbnail Camera 2D"),
            ))
            .id();

        // From above the camera and to its left, as the preview's light is.
        let from = looking.rotation * Vec3::new(-1.0, 1.4, 1.0);
        let light = world
            .spawn((
                DirectionalLight { illuminance: crate::preview::LIGHT_LUX, ..Default::default() },
                Transform::from_translation(STAGE + from * distance).looking_at(STAGE, Vec3::Y),
                layer,
                crate::engine::EngineOwned,
                bevy_ecs::name::Name::new("Thumbnail Light"),
            ))
            .id();

        world.insert_resource(Thumbnails {
            camera,
            sprites,
            light,
            target,
            waiting: VecDeque::new(),
            drawing: None,
            finished: VecDeque::new(),
        });
    }
    world.resource_mut::<Thumbnails>()
}

/// Moves the drawing of thumbnails on by a frame: the next sphere's turn, its picture asked for once
/// what it is drawn with is loaded and drawn, and the camera on only while one is drawn.
pub(crate) fn advance(world: &mut World) {
    let Some(mut thumbnails) = world.get_resource_mut::<Thumbnails>() else {
        return;
    };

    if thumbnails.drawing.is_none() {
        let Some(next) = thumbnails.waiting.pop_front() else {
            active(world, None);
            return;
        };
        let root = next.root;
        thumbnails.drawing =
            Some(Drawing { wanted: next, frames: 0, ready: None, tries: 0, shot: None });
        if let Ok(mut held) = world.get_entity_mut(root) {
            held.insert(Visibility::Inherited);
        }
        active(world, Some(root));
    }

    let root = world.resource::<Thumbnails>().drawing.as_ref().map(|drawing| drawing.wanted.root);
    let Some(root) = root else {
        return;
    };
    if world.get_entity(root).is_err() {
        bevy_log::warn!("A thumbnail was not drawn: its sphere was taken away first");
        finish(world, false);
        return;
    }

    let loaded = loaded(world, root);
    let mut thumbnails = world.resource_mut::<Thumbnails>();
    let target = thumbnails.target.clone();
    let Some(drawing) = thumbnails.drawing.as_mut() else {
        return;
    };
    drawing.frames += 1;

    if let Some((_, asked)) = drawing.shot {
        // Lost, as a screenshot of a frame that was never drawn is: asked for again.
        if drawing.frames - asked > SHOT_WAIT {
            drawing.shot = None;
        }
        return;
    }

    if drawing.ready.is_none() && (loaded || drawing.frames >= LONGEST_WAIT) {
        drawing.ready = Some(drawing.frames);
    }
    if drawing.ready.is_some_and(|ready| drawing.frames >= ready + SETTLE_FRAMES) {
        let frames = drawing.frames;
        let shot = world
            .spawn(Screenshot(RenderTarget::Image(ImageRenderTarget {
                handle: target,
                scale_factor: 1.0,
            })))
            .observe(captured)
            .id();
        if let Some(drawing) = world.resource_mut::<Thumbnails>().drawing.as_mut() {
            drawing.shot = Some((shot, frames));
        }
    }
}

/// Switches the thumbnails' cameras on while `drawn` is being drawn, the 2D one only while it is a
/// sprite, and off while nothing is, where they are not already.
fn active(world: &mut World, drawn: Option<Entity>) {
    let Some(thumbnails) = world.get_resource::<Thumbnails>() else {
        return;
    };
    let (camera, sprites) = (thumbnails.camera, thumbnails.sprites);
    let sprite = drawn.is_some_and(|root| world.get::<bevy_sprite::Sprite>(root).is_some());
    for (held, on) in [(camera, drawn.is_some()), (sprites, sprite)] {
        if let Some(mut held) = world.get_mut::<Camera>(held)
            && held.is_active != on
        {
            held.is_active = on;
        }
    }
}

/// Whether everything `root` and what is under it are drawn with is loaded: each mesh, each
/// material, each image a material reads, a sprite's image and the material it is drawn with, and
/// a UI element's material.
pub(crate) fn loaded(world: &World, root: Entity) -> bool {
    let mut waiting = vec![root];
    while let Some(entity) = waiting.pop() {
        if let Some(children) = world.get::<Children>(entity) {
            waiting.extend(children.iter());
        }
        if let Some(mesh) = world.get::<Mesh3d>(entity)
            && !world
                .get_resource::<Assets<Mesh>>()
                .is_some_and(|meshes| meshes.contains(mesh.id()))
        {
            return false;
        }
        if let Some(material) = world.get::<MeshMaterial3d<SurfaceMaterial>>(entity)
            && !material_loaded(world, material.id(), |surface, read| {
                // Each image its base has, as its fields say it depends on them: Bevy's
                // `ExtendedMaterial` names none of its own (bevy_pbr extended_material.rs:148).
                bevy_asset::VisitAssetDependencies::visit_dependencies(&surface.base, &mut |id| {
                    if let Ok(image) = id.try_typed::<Image>() {
                        read(image);
                    }
                });
            })
        {
            return false;
        }
        if let Some(material) = world.get::<MeshMaterial3d<ShaderMaterial>>(entity)
            && !material_loaded(world, material.id(), |shaded, read| {
                (0..4).filter_map(|slot| shaded.texture(slot)).for_each(|image| read(image.id()));
            })
        {
            return false;
        }
        if let Some(sprite) = world.get::<bevy_sprite::Sprite>(entity)
            && sprite.image != Handle::default()
            && !world
                .get_resource::<Assets<Image>>()
                .is_some_and(|images| images.contains(&sprite.image))
        {
            return false;
        }
        if let Some(shading) = world.get::<crate::sprite::material::SpriteShading>(entity)
            && shading.material != Handle::default()
            && !material_loaded(world, shading.material.id(), |shaded, read| {
                (0..4).filter_map(|slot| shaded.texture(slot)).for_each(|image| read(image.id()));
            })
        {
            return false;
        }
        if let Some(node) =
            world.get::<bevy_ui_render::ui_material::MaterialNode<ShaderMaterial>>(entity)
            && !material_loaded(world, node.0.id(), |shaded, read| {
                (0..4).filter_map(|slot| shaded.texture(slot)).for_each(|image| read(image.id()));
            })
        {
            return false;
        }
    }
    true
}

/// Whether the material `id` is loaded, and each image `images` says it reads.
fn material_loaded<M: Asset>(
    world: &World,
    id: AssetId<M>,
    images: impl Fn(&M, &mut dyn FnMut(AssetId<Image>)),
) -> bool {
    let Some(material) = world.get_resource::<Assets<M>>().and_then(|materials| materials.get(id))
    else {
        return false;
    };
    let Some(kept) = world.get_resource::<Assets<Image>>() else {
        return false;
    };
    let mut all = true;
    images(material, &mut |image| all &= kept.contains(image));
    all
}

/// Bevy has the picture: written where it was asked for where something was drawn in it, and
/// otherwise taken again [`RETRY_FRAMES`] frames on, or given up on.
fn captured(mut captured: On<ScreenshotCaptured>, mut thumbnails: ResMut<Thumbnails>) {
    let shot = captured.event().entity;
    let Some(drawing) = thumbnails.drawing.as_mut() else {
        return;
    };
    if drawing.shot.is_none_or(|(asked, _)| asked != shot) {
        return;
    }

    let image = &mut captured.event_mut().image;
    let format = image.texture_descriptor.format;
    let pixels = image.data.take().unwrap_or_default();
    let picture = match picture(&pixels, format) {
        Ok(picture) if drawn(&picture) => picture,
        Ok(_) if drawing.tries + 1 < MOST_TRIES => {
            drawing.tries += 1;
            drawing.shot = None;
            drawing.ready = Some(drawing.frames + RETRY_FRAMES);
            return;
        }
        Ok(_) => {
            bevy_log::warn!(
                "A thumbnail was not drawn: nothing was drawn in {MOST_TRIES} pictures of it"
            );
            finished(&mut thumbnails, false);
            return;
        }
        Err(why) => {
            bevy_log::warn!("A thumbnail was not drawn: {why}");
            finished(&mut thumbnails, false);
            return;
        }
    };

    let file = drawing.wanted.file.clone();
    let written = save(&picture, &file);
    if let Err(why) = &written {
        bevy_log::warn!("A thumbnail was not kept: {why}");
    }
    finished(&mut thumbnails, written.is_ok());
}

/// The sphere being drawn done with, as `written` says, from a system with the world.
fn finish(world: &mut World, written: bool) {
    let mut thumbnails = world.resource_mut::<Thumbnails>();
    finished(&mut thumbnails, written);
}

/// The sphere being drawn done with, as `written` says: said in [`take_finished`]. The editor
/// hides and takes it away.
fn finished(thumbnails: &mut Thumbnails, written: bool) {
    if let Some(drawing) = thumbnails.drawing.take() {
        thumbnails.finished.push_back(Finished { root: drawing.wanted.root, written });
    }
}

/// The picture as RGBA, sRGB, from what the camera drew in `format`: each pixel its own color where
/// it was blended with the see-through nothing round the sphere, a color made weaker by its alpha,
/// as it was drawn into nothing and as its edges were averaged with it; its alpha kept.
///
/// A pixel brighter than its alpha, in linear light, is light added to the nothing, as an additive
/// material's is, which leaves the alpha behind it as it was (bevy_material 0.20.1,
/// `AlphaMode::Add`): its alpha is its brightest channel, so it shows as a glow. A pixel blended
/// any other way is never brighter than its alpha.
pub(crate) fn picture(pixels: &[u8], format: TextureFormat) -> Result<Vec<u8>, String> {
    let count = (SIDE * SIDE) as usize;
    if pixels.len() != count * 4 {
        return Err(format!("{} bytes came back for a {SIDE} x {SIDE} picture", pixels.len()));
    }
    let order: [usize; 3] = match format {
        TextureFormat::Rgba8UnormSrgb => [0, 1, 2],
        TextureFormat::Bgra8UnormSrgb => [2, 1, 0],
        other => return Err(format!("a picture drawn as {other:?} cannot be kept")),
    };

    Ok(pixels
        .as_chunks::<4>()
        .0
        .iter()
        .flat_map(|pixel| {
            let [red, green, blue] = order.map(|at| pixel[at]);
            if pixel[3] == u8::MAX {
                return [red, green, blue, u8::MAX];
            }
            // Made weaker in linear light, as blending and averaging work in it.
            let linear =
                [red, green, blue].map(|value| Srgba::gamma_function(f32::from(value) / 255.0));
            let share = (f32::from(pixel[3]) / 255.0).max(linear[0].max(linear[1]).max(linear[2]));
            if share <= 0.0 {
                return [0, 0, 0, 0];
            }
            let own = |linear: f32| {
                (Srgba::gamma_function_inverse((linear / share).min(1.0)) * 255.0).round() as u8
            };
            [own(linear[0]), own(linear[1]), own(linear[2]), (share * 255.0).round() as u8]
        })
        .collect())
}

/// Whether anything was drawn in a picture: a pixel that is not see-through.
pub(crate) fn drawn(picture: &[u8]) -> bool {
    picture.as_chunks::<4>().0.iter().any(|pixel| pixel[3] > 0)
}

/// Writes `picture` as the PNG `file`, its folder made.
fn save(picture: &[u8], file: &Path) -> Result<(), String> {
    if let Some(folder) = file.parent().filter(|folder| !folder.as_os_str().is_empty()) {
        std::fs::create_dir_all(folder)
            .map_err(|why| format!("its folder {} could not be made: {why}", folder.display()))?;
    }
    image::save_buffer_with_format(
        file,
        picture,
        SIDE,
        SIDE,
        image::ExtendedColorType::Rgba8,
        image::ImageFormat::Png,
    )
    .map_err(|why| format!("{} could not be written: {why}", file.display()))
}
