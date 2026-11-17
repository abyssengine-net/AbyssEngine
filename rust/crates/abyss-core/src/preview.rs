//! An editor's picture of one model, apart from the world it is in: a camera and a light of the
//! preview's own, on a render layer nothing else is on, drawing into a paint texture an inspector
//! shows under a model's import settings.
//!
//! # Apart, in the same world
//!
//! The model is an instance of its prefab, spawned into no scene and then [`adopt`]ed: it and
//! everything under it is marked [`crate::engine::EngineOwned`], which keeps it out of the
//! hierarchy, out of what Play's snapshot keeps and away from the Game view's cameras, and put on
//! [`PREVIEW_RENDER_LAYER`]. Only the preview's camera sees that layer, and the Scene and Game
//! views' cameras see only the first, so neither draws the other's meshes; the editor's picking,
//! box selection and outline go by the Scene camera's layers, so the model is not picked either.
//!
//! The light is on the same layer, and a directional light lights only the views whose layers it
//! shares (bevy_pbr 0.19.1, `src/render/light.rs:1676-1686`): the preview's light does not reach
//! the scene, nor the scene's directional lights the preview. A scene's point and spot lights are
//! clustered on the GPU, which does not look at layers, so one near the origin can reach the
//! model too. The ambient light is the camera's own, an [`AmbientLight`] on it, and not the
//! world's.
//!
//! # Framed, and turned round it
//!
//! The camera looks at the middle of what the model draws and stands back far enough to see all of
//! it, from its meshes' bounds once they are there, worked out again only when more of them are; a
//! clip moving it after that does not move the camera. It turns round that middle by an [`Orbit`]
//! the editor sets as it is dragged, and the light turns with it, so the side the model is seen
//! from is always the lit one.

use bevy_asset::Handle;
use bevy_camera::primitives::Aabb;
use bevy_camera::visibility::RenderLayers;
use bevy_camera::{
    Camera, Camera3d, ClearColorConfig, ImageRenderTarget, PerspectiveProjection, Projection,
    RenderTarget,
};
use bevy_color::Color;
use bevy_ecs::entity::Entity;
use bevy_ecs::hierarchy::Children;
use bevy_ecs::query::With;
use bevy_ecs::resource::Resource;
use bevy_ecs::system::{Query, ResMut};
use bevy_ecs::world::World;
use bevy_image::Image;
use bevy_light::{AmbientLight, DirectionalLight};
use bevy_math::Vec3;
use bevy_mesh::Mesh3d;
use bevy_transform::components::{GlobalTransform, Transform};

use crate::error::{AbyssError, AbyssResult};

/// The render layer the preview's camera, light and model are on, and nothing else is: after the
/// in-game interface's (1) and the editor's own (2), and below the first torn-off window's (16).
pub const PREVIEW_RENDER_LAYER: usize = 3;

/// The color behind the model: the editor's darker panel gray, sRGB `#1b1e26`.
const BACKGROUND: Color = Color::srgb(0.106, 0.118, 0.149);

/// The preview's camera, its light, and the model it shows; see the module's notes.
#[derive(Resource, Debug)]
pub struct Preview {
    camera: Entity,
    light: Entity,
    root: Option<Entity>,
    orbit: Orbit,
    framed: Option<Framing>,
}

impl Preview {
    /// The preview's camera.
    pub fn camera(&self) -> Entity {
        self.camera
    }

    /// The preview's light.
    pub fn light(&self) -> Entity {
        self.light
    }

    /// The model it shows, if one has been [`adopt`]ed.
    pub fn root(&self) -> Option<Entity> {
        self.root
    }

    /// How it is turned round the model.
    pub fn orbit(&self) -> Orbit {
        self.orbit
    }
}

/// Where the camera stands round the model: turned `yaw` degrees about it, from in front, raised
/// `pitch` degrees above it, and `zoom` times as far away as it takes to see all of it.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Orbit {
    /// Degrees round the model, from in front of it (its −Z side, the way a model faces once its
    /// axes are converted), towards its right.
    pub yaw: f32,
    /// Degrees above it; from −89 to 89.
    pub pitch: f32,
    /// How many times as far as it takes to see all of it: from 0.2 to 5.
    pub zoom: f32,
}

impl Default for Orbit {
    /// A little to the side and above, as a model's picture is usually taken.
    fn default() -> Self {
        Self { yaw: 30.0, pitch: 15.0, zoom: 1.0 }
    }
}

impl Orbit {
    /// The orbit, or why not: every number finite, the pitch from −89 to 89 degrees and the zoom
    /// from 0.2 to 5.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidPaintFrame`] for any number outside them.
    pub fn checked(self) -> AbyssResult<Self> {
        let within = self.yaw.is_finite()
            && (-89.0..=89.0).contains(&self.pitch)
            && (0.2..=5.0).contains(&self.zoom);
        if within {
            Ok(self)
        } else {
            Err(AbyssError::InvalidPaintFrame(format!(
                "a preview turned {} degrees round, {} up and zoomed {} times is not one: the pitch is from -89 to 89 and the zoom from 0.2 to 5",
                self.yaw, self.pitch, self.zoom
            )))
        }
    }

    /// The direction from the middle of the model to the camera.
    fn direction(self) -> Vec3 {
        let (yaw, pitch) = (self.yaw.to_radians(), self.pitch.to_radians());
        Vec3::new(yaw.sin() * pitch.cos(), pitch.sin(), -yaw.cos() * pitch.cos())
    }
}

/// What the camera looks at: the middle of the model's meshes and how far out they reach, as many
/// of them as there were when it was worked out.
#[derive(Clone, Copy, Debug, PartialEq)]
struct Framing {
    center: Vec3,
    radius: f32,
    meshes: usize,
}

/// Installs the preview's placing of its camera and light. Safe to call more than once.
pub fn install(app: &mut bevy_app::App) {
    use bevy_ecs::schedule::IntoScheduleConfigs;

    if app.world().contains_resource::<Installed>() {
        return;
    }
    app.init_resource::<Installed>();
    // After the animators are done, so a model is framed as it is drawn, and in an order with
    // their systems, which have the whole world to themselves.
    app.add_systems(
        bevy_app::PostUpdate,
        place
            .after(crate::animation::AnimatorsSettled)
            .before(bevy_transform::TransformSystems::Propagate),
    );
}

/// That [`install`] has run.
#[derive(Resource, Default)]
struct Installed;

/// Has the preview's camera draw into `image`, at `scale` physical pixels to a logical one, making
/// the camera and its light the first time.
///
/// # Errors
///
/// [`AbyssError::InvalidPaintFrame`] for a scale that is not a positive number.
pub fn show_in(world: &mut World, image: Handle<Image>, scale: f32) -> AbyssResult<()> {
    use bevy_ecs::change_detection::DetectChangesMut;

    if !(scale.is_finite() && scale > 0.0) {
        return Err(AbyssError::InvalidPaintFrame(format!(
            "a preview drawn at a scale of {scale} has no size"
        )));
    }

    let camera = preview(world).camera;
    let mut held = world.entity_mut(camera);

    let already = matches!(
        held.get::<RenderTarget>(),
        Some(RenderTarget::Image(current)) if current.handle == image && current.scale_factor == scale
    );
    if !already {
        held.insert(RenderTarget::Image(ImageRenderTarget { handle: image, scale_factor: scale }));
        // Bevy does not notice a camera's target changing; see `crate::render::set_target`.
        if let Some(mut projection) = held.get_mut::<Projection>() {
            projection.set_changed();
        }
    }

    if let Some(mut camera) = held.get_mut::<Camera>()
        && !camera.is_active
    {
        camera.is_active = true;
    }
    Ok(())
}

/// Stops the preview's camera drawing, while nothing shows what it draws. Nothing, if it was never
/// shown.
pub fn hide(world: &mut World) {
    let Some(camera) = world.get_resource::<Preview>().map(|preview| preview.camera) else {
        return;
    };
    if let Some(mut camera) = world.get_mut::<Camera>(camera)
        && camera.is_active
    {
        camera.is_active = false;
    }
}

/// Makes `root`, and everything under it, the model the preview shows — the engine's, and on the
/// preview's layer — or, for none, shows none. The camera frames it afresh.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for a root that is not there.
pub fn adopt(world: &mut World, root: Option<Entity>) -> AbyssResult<()> {
    if let Some(root) = root {
        if world.get_entity(root).is_err() {
            return Err(AbyssError::EntityNotFound(root.to_bits()));
        }
        let mut waiting = vec![root];
        while let Some(entity) = waiting.pop() {
            if let Some(children) = world.get::<Children>(entity) {
                for &child in children {
                    waiting.push(child);
                }
            }
            world
                .entity_mut(entity)
                .insert((crate::engine::EngineOwned, RenderLayers::layer(PREVIEW_RENDER_LAYER)));
        }
    }

    let mut preview = preview(world);
    preview.root = root;
    preview.framed = None;
    Ok(())
}

/// Turns the camera round the model; see [`Orbit`].
///
/// # Errors
///
/// As [`Orbit::checked`].
pub fn orbit(world: &mut World, orbit: Orbit) -> AbyssResult<()> {
    let orbit = orbit.checked()?;
    preview(world).orbit = orbit;
    Ok(())
}

/// The preview's camera and light, made the first time they are wanted.
fn preview(world: &mut World) -> bevy_ecs::world::Mut<'_, Preview> {
    if !world.contains_resource::<Preview>() {
        let layer = RenderLayers::layer(PREVIEW_RENDER_LAYER);
        let camera = world
            .spawn((
                Camera3d::default(),
                Camera {
                    // Before the editor's interface, which paints what this one drew.
                    order: -1,
                    is_active: false,
                    clear_color: ClearColorConfig::Custom(BACKGROUND),
                    ..Default::default()
                },
                Projection::Perspective(PerspectiveProjection::default()),
                // Its own, so the model is seen as lit as the scene's ambient would not light it.
                AmbientLight { color: Color::WHITE, brightness: 250.0, ..Default::default() },
                Transform::default(),
                layer.clone(),
                crate::engine::EngineOwned,
                bevy_ecs::name::Name::new("Preview Camera"),
            ))
            .id();
        let light = world
            .spawn((
                DirectionalLight { illuminance: 10_000.0, ..Default::default() },
                Transform::default(),
                layer,
                crate::engine::EngineOwned,
                bevy_ecs::name::Name::new("Preview Light"),
            ))
            .id();
        world.insert_resource(Preview {
            camera,
            light,
            root: None,
            orbit: Orbit::default(),
            framed: None,
        });
    }
    world.resource_mut::<Preview>()
}

/// Frames the model once its meshes are there, and puts the camera and the light where the orbit
/// says; see the module's notes.
pub(crate) fn place(
    preview: Option<ResMut<Preview>>,
    children: Query<&Children>,
    meshes: Query<(&Aabb, &GlobalTransform), With<Mesh3d>>,
    mut placed: Query<(&mut Transform, Option<&mut Projection>)>,
) {
    let Some(mut preview) = preview else {
        return;
    };

    let bounds = preview.root.map(|root| {
        let mut low = Vec3::splat(f32::INFINITY);
        let mut high = Vec3::splat(f32::NEG_INFINITY);
        let mut count = 0;
        for entity in std::iter::once(root).chain(children.iter_descendants(root)) {
            let Ok((aabb, global)) = meshes.get(entity) else {
                continue;
            };
            count += 1;
            let (center, half) = (Vec3::from(aabb.center), Vec3::from(aabb.half_extents));
            for corner in 0..8 {
                let sign = Vec3::new(
                    if corner & 1 == 0 { -1.0 } else { 1.0 },
                    if corner & 2 == 0 { -1.0 } else { 1.0 },
                    if corner & 4 == 0 { -1.0 } else { 1.0 },
                );
                let point = global.transform_point(center + half * sign);
                low = low.min(point);
                high = high.max(point);
            }
        }
        (low, high, count)
    });

    match bounds {
        Some((low, high, count))
            if count > 0 && preview.framed.is_none_or(|framed| framed.meshes != count) =>
        {
            preview.framed = Some(Framing {
                center: (low + high) * 0.5,
                radius: ((high - low).length() * 0.5).max(0.01),
                meshes: count,
            });
        }
        None if preview.framed.is_some() => preview.framed = None,
        _ => {}
    }

    let framing = preview.framed.unwrap_or(Framing { center: Vec3::ZERO, radius: 1.0, meshes: 0 });
    let (camera, light, orbit) = (preview.camera, preview.light, preview.orbit);

    let Ok((mut transform, projection)) = placed.get_mut(camera) else {
        return;
    };
    let fov = match projection.as_deref() {
        Some(Projection::Perspective(perspective)) => perspective.fov,
        _ => core::f32::consts::FRAC_PI_4,
    };
    let distance = framing.radius / (fov * 0.5).sin() * orbit.zoom;
    let looking = Transform::from_translation(framing.center + orbit.direction() * distance)
        .looking_at(framing.center, Vec3::Y);
    if *transform != looking {
        *transform = looking;
    }
    if let Some(mut projection) = projection
        && let Projection::Perspective(perspective) = &mut *projection
    {
        let (near, far) = ((distance - framing.radius) * 0.5, (distance + framing.radius) * 4.0);
        let near = near.max(framing.radius * 0.001).max(0.001);
        if perspective.near != near || perspective.far != far {
            perspective.near = near;
            perspective.far = far;
        }
    }

    // From above the camera and to its left, towards the model, so the side seen is lit.
    let from = looking.rotation * Vec3::new(-1.0, 1.4, 1.0);
    let lit = Transform::from_translation(framing.center + from * distance)
        .looking_at(framing.center, Vec3::Y);
    if let Ok((mut transform, _)) = placed.get_mut(light)
        && *transform != lit
    {
        *transform = lit;
    }
}

#[cfg(test)]
mod tests;
