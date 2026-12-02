//! A Pixel Perfect Camera: a 2D camera that draws pixel art at the art's own size and shows it
//! enlarged, so every pixel of every sprite and tile is the same size on screen and nothing is
//! half a pixel off.
//!
//! # Drawn small
//!
//! A camera with a [`PixelPerfectCamera`] draws into its own texture as many pixels across as the
//! art pixels it shows (its Reference Resolution), plus one each way for the gliding below
//! ([`PixelCameras`]). Where a camera draws is its `RenderTarget`, which a scene does not save
//! (`crate::computed`), so nothing the person set is overwritten; the previous target is kept and
//! restored when the component is removed. It draws with one sample whatever its MSAA says, which
//! is left as the person set it and saved: four samples would soften the edges of what is rotated
//! within the art's pixels. The renderer is told so where it learns how the camera draws
//! ([`OneSample`]), after Bevy has given it the camera's MSAA.
//!
//! What it shows is set as its projection's area each frame, after Bevy has computed the
//! projection from what the person set (bevy_render 0.20.1, `src/camera.rs:432-436`): one texture
//! pixel per art pixel, its Pixels Per Unit per unit, and the texture's pixels on the art's grid
//! in the world wherever the camera is. The area is also a value Bevy computes and a scene leaves
//! out, and is written without marking the projection changed, so Bevy recomputes nothing for it;
//! its frustum follows from the area, as Bevy's own does ([`snap`]).
//!
//! # Shown large
//!
//! An engine camera of its own ([`PixelPresenter`]) draws the texture where the camera drew (the
//! window, or the editor's Game view), clearing it dark, on a quad on its own render layer
//! ([`PIXEL_RENDER_LAYER`]) over the rectangle the shown art pixels fill ([`fitted`]). It is
//! enlarged by the largest whole number that fits ([`PixelFit::Bars`]); or by that, showing more
//! of the level in the remaining room ([`PixelFit::MoreOfTheLevel`]); or as large as fits at any
//! scale ([`PixelFit::Stretch`]). A window smaller than the texture shrinks it to fit. The quad
//! shows the part of the texture that is the camera's view, from one pixel in: when gliding,
//! offset by the fraction of an art pixel the camera is between, rounded to the nearest screen
//! pixel, so the camera moves smoothly while everything it shows stays on the art's grid; when not
//! gliding, the camera is shown at its position rounded to the whole art pixel. A camera viewport
//! is not used, since Bevy confines its clear to the viewport and would leave the bars holding the
//! previous frame.
//!
//! # The UI over it
//!
//! A UI document the camera would draw is drawn by its presenter instead (`crate::ui::document`),
//! at the screen's own pixels, laid out over the whole area it is shown in.
//!
//! # A point on the screen
//!
//! [`screen_to_world`] and [`world_to_screen`] account for the enlargement, for any camera, so
//! game code finds what is under the pointer whether its camera draws small or not.

use bevy_app::{App, PostUpdate};
use bevy_asset::{AssetEventSystems, Assets, Handle, RenderAssetUsages};
use bevy_camera::visibility::{RenderLayers, Visibility, VisibilitySystems};
use bevy_camera::{
    Camera, Camera2d, CameraProjection, CameraUpdateSystems, ClearColorConfig, ImageRenderTarget,
    NormalizedRenderTarget, Projection, RenderTarget,
};
use bevy_color::Color;
use bevy_core_pipeline::tonemapping::Tonemapping;
use bevy_ecs::prelude::*;
use bevy_image::{Image, ImageSampler};
use bevy_math::{Affine2, Rect, UVec2, Vec2, Vec3};
use bevy_mesh::{Mesh, Mesh2d};
use bevy_platform::collections::HashMap;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_render::render_resource::{Extent3d, TextureDimension, TextureFormat, TextureUsages};
use bevy_render::sync_world::RenderEntity;
use bevy_render::view::Msaa;
use bevy_render::{Extract, ExtractSchedule, Render, RenderApp, RenderSystems};
use bevy_shape::Rectangle;
use bevy_sprite_render::{ColorMaterial, MeshMaterial2d};
use bevy_transform::TransformSystems;
use bevy_transform::components::{GlobalTransform, Transform};
use bevy_window::{PrimaryWindow, Window};

use crate::engine::EngineOwned;
use crate::hint::Tooltip;

#[cfg(test)]
mod tests;

/// The render layer a presenter and its quad are drawn in, which no other camera sees; see
/// [`crate::render_layers::PIXEL`].
pub const PIXEL_RENDER_LAYER: usize = crate::render_layers::PIXEL;

/// The picture's pixels: what an image of the Sprite type is read as, so colors come out as drawn.
const PICTURE_FORMAT: TextureFormat = TextureFormat::Rgba8UnormSrgb;

/// What a 2D camera drawing pixel art shows, and how; see the module's notes.
#[derive(Component, Reflect, Clone, Copy, Debug, PartialEq)]
#[reflect(Component, Default, Clone, PartialEq)]
pub struct PixelPerfectCamera {
    /// How many of the art's pixels make a unit, as its images' Pixels Per Unit says.
    #[reflect(@Tooltip("How many of the art's pixels make a unit, as its images' Pixels Per Unit says: each is drawn as one pixel of the camera's picture."))]
    pub pixels_per_unit: f32,
    /// How many of the art's pixels it shows, across and up.
    #[reflect(@Tooltip("How many of the art's pixels the camera shows, across and up. 640 by 360 is a whole number of times 720p, 1080p, 1440p and 4K."))]
    pub reference_resolution: UVec2,
    /// How its picture fits a window it is not a whole number of times.
    #[reflect(@Tooltip("How the picture fits a window it is not a whole number of times: Bars round it, More Of The Level in the room left, or Stretch to fill it at any size."))]
    pub fit: PixelFit,
    /// Whether it moves smoothly between the art's pixels, or a whole one at a time.
    #[reflect(@Tooltip("Whether the camera moves smoothly between the art's pixels, or a whole one at a time."))]
    pub glide: bool,
    /// How many of the screen's pixels each of the art's is drawn as now: worked out each frame.
    #[reflect(@Tooltip("How many of the screen's pixels each of the art's is drawn as now."))]
    pub scale: f32,
}

impl Default for PixelPerfectCamera {
    /// An image's Pixels Per Unit where nothing says otherwise, 640 by 360, bars and gliding.
    fn default() -> Self {
        Self {
            pixels_per_unit: crate::sprite::PIXELS_PER_UNIT,
            reference_resolution: UVec2::new(640, 360),
            fit: PixelFit::Bars,
            glide: true,
            scale: 1.0,
        }
    }
}

/// How a Pixel Perfect Camera's picture fits a window it is not a whole number of times.
#[derive(Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Default, PartialEq)]
pub enum PixelFit {
    /// Enlarged by the largest whole number that fits, the rest dark.
    #[default]
    Bars,
    /// Enlarged by the largest whole number that fits, the room left showing more of the level.
    MoreOfTheLevel,
    /// As large as fits at any size, its shape kept; its pixels come out uneven.
    Stretch,
}

/// A Pixel Perfect Camera's picture shown in a target: how many of the target's pixels an art pixel
/// is drawn as, how many art pixels show, and the rectangle they fill, in the target's pixels from
/// its top left.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Fitted {
    /// The target's pixels to an art pixel.
    pub scale: f32,
    /// How many art pixels show, across and up.
    pub shown: UVec2,
    /// Where the rectangle they fill starts.
    pub corner: UVec2,
    /// How big it is.
    pub size: UVec2,
}

/// How a picture of `reference` art pixels fits a target `target` pixels across, as `fit` says;
/// see the module's notes. `None` for a target or a reference of no size.
pub fn fitted(target: UVec2, reference: UVec2, fit: PixelFit) -> Option<Fitted> {
    if target.cmpeq(UVec2::ZERO).any() || reference.cmpeq(UVec2::ZERO).any() {
        return None;
    }
    let most = (target.as_vec2() / reference.as_vec2()).min_element();
    let whole = most.floor();
    let (scale, shown) = match fit {
        PixelFit::Stretch => (most, reference),
        _ if whole < 1.0 => (most, reference),
        PixelFit::Bars => (whole, reference),
        PixelFit::MoreOfTheLevel => (whole, (target.as_vec2() / whole).floor().as_uvec2()),
    };
    let size = (shown.as_vec2() * scale).round().as_uvec2().min(target);
    Some(Fitted { scale, shown, corner: (target - size) / 2, size })
}

/// Where a Pixel Perfect Camera at `at` in the world, `per_unit` art pixels a unit, shows its
/// picture of `shown` art pixels and one more each way: the picture's area in the camera's view,
/// in units, its pixels on the art's grid in the world; and the art pixels it is between, along and
/// up, `[0, 1)` each, which a gliding camera's picture is moved by.
pub fn view_area(at: Vec2, per_unit: f32, shown: UVec2) -> (Rect, Vec2) {
    let art = at * per_unit;
    let between = art - art.floor();
    let pictured = (shown + 2).as_vec2();
    let low = -(between + (pictured / 2.0).floor()) / per_unit;
    (Rect::from_corners(low, low + pictured / per_unit), between)
}

/// On what the renderer draws a Pixel Perfect Camera as: it draws with one sample, whatever its
/// MSAA says ([`one_sample`]).
#[derive(Component, Clone, Copy, Debug, Default)]
pub struct OneSample;

/// The engine's own camera showing a Pixel Perfect Camera's picture: the camera it shows.
#[derive(Component, Clone, Copy, Debug)]
pub struct PixelPresenter {
    /// The Pixel Perfect Camera.
    pub camera: Entity,
}

/// The quad a presenter shows a picture on.
#[derive(Component, Clone, Copy, Debug)]
pub struct PixelPicture {
    /// The Pixel Perfect Camera whose picture it is.
    pub camera: Entity,
}

/// Each Pixel Perfect Camera's picture and what shows it, by the camera.
#[derive(Resource, Default)]
pub struct PixelCameras {
    kept: HashMap<Entity, Presented>,
}

impl PixelCameras {
    /// The presenter showing `camera`'s picture, if it is a Pixel Perfect Camera being shown.
    pub fn presenter_of(&self, camera: Entity) -> Option<Entity> {
        self.kept.get(&camera).map(|kept| kept.presenter)
    }

    /// How many art pixels `camera` shows now, across and up, if it is a Pixel Perfect Camera being
    /// shown.
    pub fn shown_by(&self, camera: Entity) -> Option<UVec2> {
        self.kept.get(&camera).map(|kept| kept.fitted.shown)
    }

    /// Where `at`, a point of `camera`'s picture in its pixels from its top left, is drawn where it
    /// is shown, in the target's pixels from its top left.
    pub fn in_target(&self, camera: Entity, at: Vec2) -> Option<Vec2> {
        let kept = self.kept.get(&camera)?;
        Some(kept.origin + at * kept.fitted.scale)
    }
}

/// What a Pixel Perfect Camera shows of the world about it, in units, as a projection's area is:
/// its left, its bottom, its right and its top. `None` for an entity that is not one being shown.
pub fn shown_area(world: &World, camera: Entity) -> Option<[f32; 4]> {
    let shown = world.get_resource::<PixelCameras>()?.shown_by(camera)?;
    let per_unit = world.get::<PixelPerfectCamera>(camera)?.pixels_per_unit;
    if !(per_unit.is_finite() && per_unit > 0.0) {
        return None;
    }
    let half = shown.as_vec2() / 2.0 / per_unit;
    Some([-half.x, -half.y, half.x, half.y])
}

/// One Pixel Perfect Camera's picture and what shows it.
struct Presented {
    image: Handle<Image>,
    presenter: Entity,
    quad: Entity,
    material: Handle<ColorMaterial>,
    /// Where the camera drew before it drew small, given back as it stops.
    outer: RenderTarget,
    /// How big where it is shown is, in its own pixels.
    target: UVec2,
    /// How the picture fits there.
    fitted: Fitted,
    /// The target's own scale: its pixels to a logical pixel.
    target_scale: f32,
    /// Where the picture's top left pixel is drawn in the target, in its pixels.
    origin: Vec2,
}

/// Registers the component and keeps its pictures.
pub(crate) fn install(app: &mut App) {
    app.register_type::<PixelPerfectCamera>().register_type::<PixelFit>();
}

/// Draws each Pixel Perfect Camera small and shows it large: [`present`] before Bevy works out its
/// cameras and their pictures' assets, [`snap`] after it has and everything has moved.
pub(crate) fn install_rendering(app: &mut App) {
    app.init_resource::<PixelCameras>();
    app.add_systems(
        PostUpdate,
        (
            present.before(CameraUpdateSystems).before(AssetEventSystems),
            snap.after(CameraUpdateSystems)
                .after(TransformSystems::Propagate)
                .after(crate::camera_follow::CameraFollowSystems)
                .before(VisibilitySystems::UpdateFrusta),
        ),
    );
    // The renderer told which of what it draws are Pixel Perfect Cameras, to draw with one sample.
    if let Some(render_app) = app.get_sub_app_mut(RenderApp) {
        render_app.add_systems(ExtractSchedule, extract_one_sample).add_systems(
            Render,
            one_sample.after(RenderSystems::ExtractCommands).before(RenderSystems::PrepareAssets),
        );
    }
}

/// Marks what the renderer draws each Pixel Perfect Camera as with [`OneSample`], and nothing else.
#[allow(clippy::type_complexity, reason = "each camera's drawn entity, and whether it is one")]
fn extract_one_sample(
    mut commands: Commands,
    cameras: Extract<Query<(RenderEntity, Has<PixelPerfectCamera>), With<Camera>>>,
) {
    for (drawn, pixel) in &cameras {
        if pixel {
            commands.entity(drawn).try_insert(OneSample);
        } else {
            commands.entity(drawn).try_remove::<OneSample>();
        }
    }
}

/// Draws what is marked [`OneSample`] with one sample: after Bevy has given the renderer the
/// camera's MSAA, and before anything works out what its pipelines need (bevy_sprite_render 0.20.1,
/// `src/mesh2d/mesh.rs:112-114`, in `CreateViews`, after `PrepareAssets`) or its textures are made.
pub fn one_sample(mut views: Query<&mut Msaa, With<OneSample>>) {
    for mut msaa in &mut views {
        if *msaa != Msaa::Off {
            *msaa = Msaa::Off;
        }
    }
}

/// The world's primary window, if it has one.
fn primary(world: &World) -> Option<Entity> {
    world
        .try_query_filtered::<Entity, With<PrimaryWindow>>()
        .and_then(|mut query| query.iter(world).next())
}

/// Whether two targets are where the same thing is drawn.
fn same_target(world: &World, a: &RenderTarget, b: &RenderTarget) -> bool {
    let primary = primary(world);
    a.normalize(primary) == b.normalize(primary)
}

/// The size of what `target` is, in its own pixels, and its scale, where the world knows it.
fn target_size(world: &World, target: &RenderTarget) -> Option<(UVec2, f32)> {
    match target.normalize(primary(world))? {
        NormalizedRenderTarget::Window(window) => {
            let window = world.get::<Window>(window.entity())?;
            Some((window.physical_size(), window.scale_factor()))
        }
        NormalizedRenderTarget::Image(image) => {
            let size = world.get_resource::<Assets<Image>>()?.get(&image.handle)?.size();
            Some((size, image.scale_factor))
        }
        _ => None,
    }
}

/// A picture `size` pixels across for a camera to draw into and a presenter to read, nearest pixel.
fn picture(size: UVec2) -> Image {
    let mut image = Image::new_uninit(
        Extent3d { width: size.x, height: size.y, depth_or_array_layers: 1 },
        TextureDimension::D2,
        PICTURE_FORMAT,
        RenderAssetUsages::RENDER_WORLD,
    );
    image.texture_descriptor.usage =
        TextureUsages::RENDER_ATTACHMENT | TextureUsages::TEXTURE_BINDING | TextureUsages::COPY_DST;
    image.sampler = ImageSampler::nearest();
    image
}

/// Gives each Pixel Perfect Camera its picture, sized to what it shows where it is shown, and the
/// presenter and quad that show it; lets go of those of a camera that is gone or is one no more.
fn present(world: &mut World) {
    let cameras: Vec<(Entity, PixelPerfectCamera, bool, isize, RenderTarget)> = world
        .query_filtered::<(Entity, &PixelPerfectCamera, &Camera, &RenderTarget), Without<EngineOwned>>()
        .iter(world)
        .map(|(entity, pixel, camera, target)| {
            (entity, *pixel, camera.is_active, camera.order, target.clone())
        })
        .collect();

    // Those no longer Pixel Perfect Cameras: drawn where they drew before, their parts gone.
    let gone: Vec<Entity> = world
        .resource::<PixelCameras>()
        .kept
        .keys()
        .copied()
        .filter(|kept| !cameras.iter().any(|(entity, ..)| entity == kept))
        .collect();
    for camera in gone {
        let Some(kept) = world.resource_mut::<PixelCameras>().kept.remove(&camera) else {
            continue;
        };
        for part in [kept.presenter, kept.quad] {
            if let Ok(entity) = world.get_entity_mut(part) {
                entity.despawn();
            }
        }
        if let Ok(mut entity) = world.get_entity_mut(camera)
            && entity.contains::<Camera>()
        {
            entity.insert(kept.outer);
            if let Some(mut projection) = entity.get_mut::<Projection>() {
                projection.set_changed();
            }
        }
        world.resource_mut::<Assets<Image>>().remove(&kept.image);
    }

    let game_view =
        world.get_resource::<crate::render::GameView>().and_then(|view| view.target().cloned());
    for (camera, pixel, active, order, target) in cameras {
        let kept = world.resource::<PixelCameras>().kept.get(&camera).map(|kept| {
            (
                kept.image.clone(),
                kept.outer.clone(),
                kept.presenter,
                kept.quad,
                kept.material.clone(),
            )
        });
        let outer = kept.as_ref().map_or_else(|| target.clone(), |(_, outer, ..)| outer.clone());
        let shown_in = game_view.clone().map_or_else(|| outer.clone(), RenderTarget::Image);
        let Some((size, target_scale)) = target_size(world, &shown_in) else {
            continue;
        };
        let reference = pixel.reference_resolution.max(UVec2::ONE);
        let Some(fitted) = fitted(size, reference, pixel.fit) else {
            continue;
        };
        let pictured = fitted.shown + 2;

        // Its picture, made again only as what it shows changes.
        let image = match &kept {
            Some((image, ..)) => {
                let mut images = world.resource_mut::<Assets<Image>>();
                if images.get(image).is_some_and(|made| made.size() != pictured) {
                    let _ = images.insert(image, picture(pictured));
                }
                image.clone()
            }
            None => world.resource_mut::<Assets<Image>>().add(picture(pictured)),
        };

        // The camera drawing into it.
        let wanted =
            RenderTarget::Image(ImageRenderTarget { handle: image.clone(), scale_factor: 1.0 });
        if !same_target(world, &target, &wanted) {
            world.entity_mut(camera).insert(wanted);
            if let Some(mut projection) = world.get_mut::<Projection>(camera) {
                projection.set_changed();
            }
        }
        if let Some(mut own) = world.get_mut::<PixelPerfectCamera>(camera)
            && own.scale != fitted.scale
        {
            own.scale = fitted.scale;
        }

        let (presenter, quad, material) = match kept {
            Some((_, _, presenter, quad, material)) => (presenter, quad, material),
            None => {
                let mesh = world.resource_mut::<Assets<Mesh>>().add(Rectangle::new(1.0, 1.0));
                let material = world
                    .resource_mut::<Assets<ColorMaterial>>()
                    .add(ColorMaterial { texture: Some(image.clone()), ..Default::default() });
                let presenter = world
                    .spawn((
                        Camera2d,
                        Camera {
                            order: order.saturating_add(1),
                            clear_color: ClearColorConfig::Custom(Color::BLACK),
                            ..Default::default()
                        },
                        shown_in.clone(),
                        RenderLayers::layer(PIXEL_RENDER_LAYER),
                        Tonemapping::None,
                        bevy_render::view::Msaa::Off,
                        EngineOwned,
                        PixelPresenter { camera },
                        bevy_ecs::name::Name::new("Pixel Perfect Presenter"),
                    ))
                    .id();
                let quad = world
                    .spawn((
                        Mesh2d(mesh),
                        MeshMaterial2d(material.clone()),
                        Transform::IDENTITY,
                        Visibility::Inherited,
                        RenderLayers::layer(PIXEL_RENDER_LAYER),
                        EngineOwned,
                        PixelPicture { camera },
                        bevy_ecs::name::Name::new("Pixel Perfect Picture"),
                    ))
                    .id();
                (presenter, quad, material)
            }
        };

        // The presenter where the picture is shown, as active as its camera, just after it.
        if let Some(mut shown) = world.get_mut::<Camera>(presenter) {
            let order = order.saturating_add(1);
            if shown.is_active != active || shown.order != order {
                shown.is_active = active;
                shown.order = order;
            }
        }
        if !world
            .get::<RenderTarget>(presenter)
            .is_some_and(|now| same_target(world, now, &shown_in))
        {
            world.entity_mut(presenter).insert(shown_in);
            if let Some(mut projection) = world.get_mut::<Projection>(presenter) {
                projection.set_changed();
            }
        }

        let origin = world
            .resource::<PixelCameras>()
            .kept
            .get(&camera)
            .map_or(Vec2::ZERO, |kept| kept.origin);
        world.resource_mut::<PixelCameras>().kept.insert(
            camera,
            Presented {
                image,
                presenter,
                quad,
                material,
                outer,
                target: size,
                fitted,
                target_scale,
                origin,
            },
        );
    }
}

/// Sets what each Pixel Perfect Camera shows, where it is now: its projection's area and its
/// projection, its picture's pixels on the art's grid; and has its quad show the part of the
/// picture its view is, moved by the part of an art pixel it is between where it glides. After Bevy
/// has worked its cameras out and everything has moved, before the frusta are; see the module's
/// notes.
#[allow(clippy::type_complexity, reason = "the cameras and the quads, apart, read at once")]
fn snap(
    mut kept: ResMut<PixelCameras>,
    mut materials: ResMut<Assets<ColorMaterial>>,
    mut cameras: Query<
        (&PixelPerfectCamera, &GlobalTransform, &mut Camera, &mut Projection),
        Without<EngineOwned>,
    >,
    mut quads: Query<
        (&mut Transform, &mut GlobalTransform),
        (With<PixelPicture>, Without<PixelPerfectCamera>),
    >,
) {
    for (camera, presented) in &mut kept.kept {
        let Ok((pixel, placed, mut drawn, mut projection)) = cameras.get_mut(*camera) else {
            continue;
        };
        let per_unit = if pixel.pixels_per_unit.is_finite() && pixel.pixels_per_unit > 0.0 {
            pixel.pixels_per_unit
        } else {
            crate::sprite::PIXELS_PER_UNIT
        };
        let shown = presented.fitted.shown;
        let (area, between) = view_area(placed.translation().truncate(), per_unit, shown);
        if let Projection::Orthographic(orthographic) = projection.bypass_change_detection() {
            orthographic.area = area;
            drawn.bypass_change_detection().computed.clip_from_view =
                orthographic.get_clip_from_view();
        }

        // Where the shown art pixels start in the picture, from its top left: a pixel in, less
        // what of one the camera is past along, more what of one it is past up; or at the whole
        // pixel, not gliding.
        let between = if pixel.glide { between } else { Vec2::ZERO };
        let pictured = (shown + 2).as_vec2();
        let half = shown.as_vec2() / 2.0;
        let start = Vec2::new(
            (pictured.x / 2.0).floor() + between.x - half.x,
            (pictured.y / 2.0).ceil() - between.y - half.y,
        );
        let fitted = presented.fitted;
        let corner = fitted.corner.as_vec2();
        let moved = (start * fitted.scale).round();
        presented.origin = corner - moved;

        // That part of the picture shown on the quad.
        let showing = Affine2::from_scale_angle_translation(
            shown.as_vec2() / pictured,
            0.0,
            moved / fitted.scale / pictured,
        );
        if materials.get(&presented.material).is_some_and(|made| made.uv_transform != showing)
            && let Some(mut made) = materials.get_mut(&presented.material)
        {
            made.uv_transform = showing;
        }

        // The quad over the rectangle the shown art pixels fill, in the presenter's view: logical
        // pixels from the middle of the target, up being up.
        let scale = presented.target_scale.max(f32::EPSILON);
        let away =
            (corner + fitted.size.as_vec2() / 2.0 - presented.target.as_vec2() / 2.0) / scale;
        let wanted = Transform {
            translation: Vec3::new(away.x, -away.y, 0.0),
            scale: (fitted.size.as_vec2() / scale).extend(1.0),
            ..Transform::IDENTITY
        };
        if let Ok((mut transform, mut global)) = quads.get_mut(presented.quad)
            && *transform != wanted
        {
            *transform = wanted;
            *global = GlobalTransform::from(wanted);
        }
    }
}

/// The point of the world on the XY plane under `at`, in logical pixels from the top left of where
/// `camera` draws - its window, or for a Pixel Perfect Camera where its picture is shown - or
/// `None` for a camera that is not one, or a point it cannot see through.
pub fn screen_to_world(world: &World, camera: Entity, at: Vec2) -> Option<Vec2> {
    let drawn = world.get::<Camera>(camera)?;
    let placed = world.get::<GlobalTransform>(camera)?;
    drawn.viewport_to_world_2d(placed, drawn_at(world, camera, at)).ok()
}

/// The ray `camera` sees along through `at`, logical pixels from the top left of where it draws, as
/// where it starts, on the near plane, and the way it goes, a unit long: what is under the pointer
/// in a 3D world is what the ray meets first, as Bevy's own picking asks (bevy_camera 0.20.1,
/// `src/camera.rs`, `Camera::viewport_to_world`). Through a Pixel Perfect Camera's enlargement, as
/// [`screen_to_world`]; `None` for a camera that is not one, or a point it cannot see through.
pub fn screen_ray(world: &World, camera: Entity, at: Vec2) -> Option<(Vec3, Vec3)> {
    let drawn = world.get::<Camera>(camera)?;
    let placed = world.get::<GlobalTransform>(camera)?;
    let ray = drawn.viewport_to_world(placed, drawn_at(world, camera, at)).ok()?;
    Some((ray.origin, *ray.direction))
}

/// A point of where `camera` draws as its own viewport has it: through a Pixel Perfect Camera's
/// enlargement back to the picture it draws, and as it is for any other.
fn drawn_at(world: &World, camera: Entity, at: Vec2) -> Vec2 {
    match world.get_resource::<PixelCameras>().and_then(|kept| kept.kept.get(&camera)) {
        Some(presented) => {
            (at * presented.target_scale - presented.origin) / presented.fitted.scale
        }
        None => at,
    }
}

/// Where `point` of the world is drawn, in logical pixels from the top left of where `camera`
/// draws - its window, or for a Pixel Perfect Camera where its picture is shown - or `None` for a
/// camera that is not one, or a point it cannot see.
pub fn world_to_screen(world: &World, camera: Entity, point: Vec3) -> Option<Vec2> {
    let drawn = world.get::<Camera>(camera)?;
    let placed = world.get::<GlobalTransform>(camera)?;
    let at = drawn.world_to_viewport(placed, point).ok()?;
    Some(match world.get_resource::<PixelCameras>().and_then(|kept| kept.kept.get(&camera)) {
        Some(presented) => {
            (presented.origin + at * presented.fitted.scale) / presented.target_scale
        }
        None => at,
    })
}
