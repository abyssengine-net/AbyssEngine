//! A document shown in the world: a [`UiPanel`] on an entity draws the document its [`UiDocument`]
//! names on a quad (or flat, for a 2D camera) a given number of world units across, and the
//! engine's pointer uses it where the cursor's ray meets it.
//!
//! # Drawn into a texture
//!
//! A panel's document is drawn by its own engine camera into a texture, as Bevy draws UI onto a
//! texture (bevy 0.19.1, `examples/ui/render_ui_to_texture.rs`), and the quad shows the texture.
//! The camera draws nothing of the world: it looks at a render layer nothing else is on
//! ([`PANEL_RENDER_LAYER`]), and UI is drawn by the camera its root names, whatever its layers.
//! The document is laid out for the reference resolution, as one on screen is, over a texture
//! `size x pixels_per_unit` pixels big: Pixels Per Unit sets how sharp it is up close, not how
//! big its elements are.
//!
//! # With mipmaps
//!
//! Distant text fades instead of shimmering because the texture has mipmaps, regenerated each
//! frame it is drawn. A camera cannot draw into a texture with more than one level (a render
//! attachment is one mip of one layer), so it draws into a separate one, which is copied into the
//! texture's first level once drawn, and Bevy's downsampler makes the rest from it
//! (bevy_core_pipeline 0.20.1, `src/mip_generation/mod.rs:223-250`): each panel in its own phase,
//! in its camera's turn, after the camera has drawn and before any later camera draws the world.
//! Where the device cannot run the downsampler, the texture keeps only its first level.
//!
//! # Behind what is in front of it
//!
//! The quad is drawn with the world, so what is in front of it hides it; Always On Top draws it
//! regardless, with a depth test that always passes. Its colors are premultiplied, as UI leaves
//! them in a texture cleared to transparent, and it is drawn unlit.
//!
//! # The pointer
//!
//! Where the cursor's ray, from the camera drawing the screen, meets a panel's front (the nearest
//! panel, and before anything drawn in front of it unless it is Always On Top), and no visible
//! element of a screen document is under the cursor, the engine's pointer is moved onto the
//! panel's texture instead of the screen ([`route`]). So it is hovered, clicked, dragged and
//! scrolled like anything on screen, by Bevy's own picking, with the same pointer, whose hover a
//! sheet's `:hover` reads. While a button is held the pointer stays on the panel it was pressed
//! on: a slider dragged off the panel's edge keeps following the cursor across the panel's plane.
//!
//! # Keys and a gamepad
//!
//! Nothing on a panel gets focus when it is shown, from a direction with nothing focused, or from
//! Tab: a player engages the panel in front (by Submit, or by game code), and keys and a gamepad
//! navigate it, with the game's other input maps off, until Cancel releases it
//! ([`engage`](fn@engage)).

use bevy_asset::{Asset, Assets, Handle, RenderAssetUsages};
use bevy_camera::visibility::{InheritedVisibility, RenderLayers, Visibility};
use bevy_camera::{
    Camera, Camera2d, ClearColorConfig, ImageRenderTarget, NormalizedRenderTarget, Projection,
    RenderTarget,
};
use bevy_color::{Alpha, Color};
use bevy_core_pipeline::tonemapping::Tonemapping;
use bevy_ecs::prelude::*;
use bevy_image::{Image, ImageSampler, ImageSamplerDescriptor};
use bevy_light::NotShadowCaster;
use bevy_material::AlphaMode;
use bevy_math::{UVec2, Vec2, Vec3};
use bevy_mesh::{Mesh, Mesh2d, Mesh3d, MeshVertexBufferLayoutRef};
use bevy_pbr::{Material, MaterialPipeline, MaterialPipelineKey, MeshMaterial3d};
use bevy_reflect::{Reflect, TypePath, std_traits::ReflectDefault};
use bevy_render::render_resource::{
    AsBindGroup, BlendState, CompareFunction, Extent3d, RenderPipelineDescriptor,
    SpecializedMeshPipelineError, TextureDimension, TextureFormat, TextureUsages,
};
use bevy_shader::{Shader, ShaderRef};
use bevy_shape::Rectangle;
use bevy_sprite_render::{
    AlphaMode2d, Material2d, Material2dKey, Material2dPipeline, MeshMaterial2d,
};
use bevy_transform::components::{GlobalTransform, Transform};
use bevy_ui::{
    BackgroundColor, BorderColor, ComputedNode, UiGlobalTransform, UiScale, UiTargetCamera,
};

use super::document::{DocumentPart, DocumentRoot, UiDocument};
use super::pointer::UiReference;
pub use super::shared::PanelSurface;
use crate::engine::EngineOwned;
use crate::hint::Tooltip;

mod engage;

pub(crate) use engage::{PanelEngaged, engage_by_keys, let_go};
pub use engage::{engage, engaged, in_front, release};

/// The render layer a panel's camera looks at, which nothing else is on: it draws its document and
/// nothing of the world; see [`crate::render_layers::PANEL`].
pub const PANEL_RENDER_LAYER: usize = crate::render_layers::PANEL;

/// The most pixels a panel's picture is across, either way.
pub const MOST_PIXELS: u32 = 4096;

/// The order a panel's camera draws in: before the game's cameras, which draw the picture it made.
const PANEL_ORDER: isize = -3;

/// The format of a panel's pictures: one Bevy's downsampler writes, with room for a dark gradient.
const PICTURE_FORMAT: TextureFormat = TextureFormat::Rgba16Float;

/// Shows its entity's UI Document in the world rather than on the screen: drawn on a quad a 3D
/// camera draws, or flat for a 2D camera, facing along its entity's Z; see the module's notes.
#[derive(Component, Reflect, Clone, Debug, PartialEq)]
#[reflect(Component, Default, Clone)]
#[require(UiDocument, Transform, Visibility)]
pub struct UiPanel {
    /// How big it is in the world, in world units: its width and its height.
    #[reflect(@Tooltip("How big the panel is in the world, in world units: its width and its height."))]
    pub size: Vec2,
    /// How many of its picture's pixels a world unit holds.
    #[reflect(@Tooltip("How many of the document's pixels a world unit holds: how sharp it is up close. The document is laid out for the reference resolution whatever it is."))]
    pub pixels_per_unit: f32,
    /// Whether it is drawn whatever is in front of it, and used through it.
    #[reflect(@Tooltip("Drawn over everything, whatever is in front of it, and used through it."))]
    pub always_on_top: bool,
    /// Whether it is drawn for a 2D camera, flat in its entity's XY plane as a sprite is.
    #[reflect(@Tooltip("Drawn for a 2D camera, flat in its XY plane as a sprite is, rather than as a quad a 3D camera draws."))]
    pub flat: bool,
}

impl Default for UiPanel {
    fn default() -> Self {
        Self {
            size: Vec2::new(1.6, 0.9),
            pixels_per_unit: 400.0,
            always_on_top: false,
            flat: false,
        }
    }
}

/// How many pixels a panel's picture is, each way: its size by its pixels per unit, one at least
/// and [`MOST_PIXELS`] at most.
#[must_use]
pub fn pixels_of(panel: &UiPanel) -> UVec2 {
    let wanted = panel.size * panel.pixels_per_unit;
    let side = |length: f32| {
        if length.is_finite() { length.round().clamp(1.0, MOST_PIXELS as f32) as u32 } else { 1 }
    };
    UVec2::new(side(wanted.x), side(wanted.y))
}

/// Where on a panel's picture a point of its own plane is, in the picture's share of its width and
/// height from its top left - the plane's middle half way across - or none for a size of nothing.
fn share_of(panel: &UiPanel, local: Vec3) -> Option<Vec2> {
    (panel.size.x > 0.0 && panel.size.y > 0.0)
        .then(|| Vec2::new(local.x / panel.size.x + 0.5, 0.5 - local.y / panel.size.y))
}

/// What the engine made to show a panel: the picture its camera draws into and the picture with
/// mipmaps the world shows, the camera, and what shows it in the world. Kept on the panel, and made
/// again as the panel changes.
#[derive(Component, Clone, Debug)]
pub struct PanelParts {
    /// The camera drawing the document.
    pub camera: Entity,
    /// What shows the picture in the world: a quad, or a flat mesh for a 2D camera.
    pub surface: Entity,
    /// The picture the camera draws into.
    pub drawn: Handle<Image>,
    /// The picture the world shows, its first level the drawn one and the rest made from it.
    pub picture: Handle<Image>,
    /// How many pixels the pictures are.
    pub pixels: UVec2,
    /// How the panel was when they were made, to tell what to make again.
    made: UiPanel,
}

/// The camera drawing a panel's document, carried to the render world: the picture it draws into,
/// the one with mipmaps that is copied to, and the phase its mipmaps are made in.
#[derive(Component, Clone, Debug, bevy_render::extract_component::ExtractComponent)]
#[extract_app(bevy_render::RenderApp)]
pub struct PanelCamera {
    /// The panel it draws.
    pub panel: Entity,
    /// The picture it draws into.
    pub drawn: Handle<Image>,
    /// The picture with mipmaps.
    pub picture: Handle<Image>,
    /// The mipmap phase the picture is made in: the camera's own.
    pub phase: u32,
}

/// The two triangles a flat panel's surface draws, in the world, its front counter-clockwise seen
/// from its +Z: the panel's rectangle, where the surface is. None for what is no surface of a
/// panel.
#[cfg(feature = "editor")]
pub(crate) fn flat_triangles(world: &World, surface: Entity) -> Option<[[Vec3; 3]; 2]> {
    let panel = world.get::<PanelSurface>(surface)?.panel;
    let half = world.get::<UiPanel>(panel)?.size / 2.0;
    let affine = world.get::<GlobalTransform>(surface)?.affine();
    let corner = |x: f32, y: f32| affine.transform_point3(Vec3::new(x * half.x, y * half.y, 0.0));
    let (a, b, c, d) = (corner(-1.0, -1.0), corner(1.0, -1.0), corner(1.0, 1.0), corner(-1.0, 1.0));
    Some([[a, b, c], [a, c, d]])
}

/// Where a ray from `origin` along `direction`, of length one, meets a flat panel's surface: how
/// far along, and the point. None where it meets it nowhere ahead.
pub(crate) fn hit_flat(
    world: &World,
    surface: Entity,
    origin: Vec3,
    direction: bevy_math::Dir3,
) -> Option<(f32, Vec3)> {
    let panel = world.get::<PanelSurface>(surface)?.panel;
    let size = world.get::<UiPanel>(panel)?.size;
    let to_local = world.get::<GlobalTransform>(surface)?.affine().inverse();
    let (from, along) = (to_local.transform_point3(origin), to_local.transform_vector3(*direction));
    if along.z == 0.0 || !from.is_finite() || !along.is_finite() {
        return None;
    }
    let distance = -from.z / along.z;
    if distance < 0.0 || !distance.is_finite() {
        return None;
    }
    let local = (from + along * distance).truncate();
    (local.x.abs() <= size.x / 2.0 && local.y.abs() <= size.y / 2.0)
        .then(|| (distance, origin + *direction * distance))
}

/// The shader a panel's quad is drawn with: its picture, as it is.
pub const PANEL_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("4a7c2e91-5d3b-4f06-8e2a-9b1c7d5f3e20");

const PANEL_SHADER_SOURCE: &str = "import bevy_pbr::render::forward_io::VertexOutput;

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var picture: texture_2d<f32>;
@group(constants::MATERIAL_BIND_GROUP) @binding(1) var picture_sampler: sampler;

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    @if(VERTEX_UVS_A) {
        return textureSample(picture, picture_sampler, in.uv);
    } @else {
        return vec4<f32>(0.0);
    }
}
";

/// The shader a flat panel is drawn with: the same, through a 2D camera.
pub const FLAT_PANEL_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("b3e8f0a2-71c4-4d9e-a65b-2f0d8c4e1b37");

const FLAT_PANEL_SHADER_SOURCE: &str =
    "import bevy_sprite_render::mesh2d::vertex_output::VertexOutput;

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var picture: texture_2d<f32>;
@group(constants::MATERIAL_BIND_GROUP) @binding(1) var picture_sampler: sampler;

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    return textureSample(picture, picture_sampler, in.uv);
}
";

/// A panel's quad: its picture, premultiplied, unlit, and drawn whatever is in front of it where
/// it is Always On Top.
#[derive(Asset, AsBindGroup, TypePath, Clone, Debug)]
#[bind_group_data(PanelKey)]
pub struct PanelMaterial {
    /// The picture.
    #[texture(0)]
    #[sampler(1)]
    pub picture: Handle<Image>,
    /// Whether it is drawn whatever is in front of it.
    pub on_top: bool,
}

/// What a [`PanelMaterial`]'s pipelines are told apart by.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
pub struct PanelKey {
    on_top: bool,
}

impl From<&PanelMaterial> for PanelKey {
    fn from(material: &PanelMaterial) -> Self {
        Self { on_top: material.on_top }
    }
}

impl Material for PanelMaterial {
    fn fragment_shader() -> ShaderRef {
        ShaderRef::Handle(PANEL_SHADER)
    }

    fn alpha_mode(&self) -> AlphaMode {
        AlphaMode::Premultiplied
    }

    fn enable_shadows() -> bool {
        false
    }

    fn specialize(
        _: &MaterialPipeline,
        descriptor: &mut RenderPipelineDescriptor,
        _: &MeshVertexBufferLayoutRef,
        key: MaterialPipelineKey<Self>,
    ) -> Result<(), SpecializedMeshPipelineError> {
        if key.bind_group_data.on_top
            && let Some(depth) = descriptor.depth_stencil.as_mut()
        {
            depth.depth_compare = Some(CompareFunction::Always);
            depth.depth_write_enabled = Some(false);
        }
        Ok(())
    }
}

/// A flat panel's mesh: its picture, premultiplied, through a 2D camera.
#[derive(Asset, AsBindGroup, TypePath, Clone, Debug)]
pub struct FlatPanelMaterial {
    /// The picture.
    #[texture(0)]
    #[sampler(1)]
    pub picture: Handle<Image>,
}

impl Material2d for FlatPanelMaterial {
    fn fragment_shader() -> ShaderRef {
        ShaderRef::Handle(FLAT_PANEL_SHADER)
    }

    fn alpha_mode(&self) -> AlphaMode2d {
        AlphaMode2d::Blend
    }

    fn specialize(
        _: &Material2dPipeline,
        descriptor: &mut RenderPipelineDescriptor,
        _: &MeshVertexBufferLayoutRef,
        _: Material2dKey<Self>,
    ) -> Result<(), SpecializedMeshPipelineError> {
        if let Some(fragment) = descriptor.fragment.as_mut() {
            for target in fragment.targets.iter_mut().flatten() {
                target.blend = Some(BlendState::PREMULTIPLIED_ALPHA_BLENDING);
            }
        }
        Ok(())
    }
}

/// Makes what shows each panel, and makes it again as the panel changes: its pictures, its camera
/// and its surface; and takes away what showed a panel that is gone or is no panel any more. Each
/// panel's camera given the scale its document is laid out at. See the module's notes.
pub(crate) fn make(world: &mut World) {
    // What was made for what is no panel any more.
    let mut orphans = world.query_filtered::<(Entity, &PanelParts), Without<UiPanel>>();
    let gone: Vec<(Entity, PanelParts)> =
        orphans.iter(world).map(|(entity, parts)| (entity, parts.clone())).collect();
    for (entity, parts) in gone {
        unmake(world, &parts);
        world.entity_mut(entity).remove::<PanelParts>();
    }
    let mut cameras = world.query::<(Entity, &PanelCamera)>();
    let lost: Vec<Entity> = cameras
        .iter(world)
        .filter(|(_, camera)| world.get_entity(camera.panel).is_err())
        .map(|(entity, _)| entity)
        .collect();
    for camera in lost {
        world.despawn(camera);
    }

    let mut panels = world.query::<(Entity, &UiPanel, Option<&PanelParts>)>();
    let wanted: Vec<(Entity, UiPanel, Option<PanelParts>)> = panels
        .iter(world)
        .filter(|(_, panel, parts)| parts.is_none_or(|parts| parts.made != **panel))
        .map(|(entity, panel, parts)| (entity, panel.clone(), parts.cloned()))
        .collect();
    for (entity, panel, parts) in wanted {
        if let Some(parts) = &parts {
            unmake(world, parts);
        }
        let parts = build(world, entity, &panel);
        world.entity_mut(entity).insert(parts);
    }

    // Each camera laid out for the reference resolution over its picture, whatever the world's
    // own `UiScale` is, which every interface's scale is multiplied by.
    let reference = world.get_resource::<UiReference>().copied().unwrap_or_default();
    let ui = world.get_resource::<UiScale>().map_or(1.0, |scale| scale.0);
    let mut scaled = world.query::<(&PanelParts, &UiPanel)>();
    let scales: Vec<(Entity, Handle<Image>, f32)> = scaled
        .iter(world)
        .map(|(parts, _)| {
            let wanted =
                reference.scale_for(parts.pixels.as_vec2()) / if ui > 0.0 { ui } else { 1.0 };
            (
                parts.camera,
                parts.drawn.clone(),
                if wanted.is_finite() && wanted > 0.0 { wanted } else { 1.0 },
            )
        })
        .collect();
    for (camera, drawn, scale) in scales {
        let Some(mut target) = world.get_mut::<RenderTarget>(camera) else {
            continue;
        };
        let already = matches!(&*target, RenderTarget::Image(image)
            if image.handle == drawn && (image.scale_factor - scale).abs() < 1e-6);
        if !already {
            *target = RenderTarget::Image(ImageRenderTarget { handle: drawn, scale_factor: scale });
            // Bevy does not notice a camera's target changing, so the document would stay laid out
            // at the scale before; see `crate::render::set_target`.
            if let Some(mut projection) = world.get_mut::<Projection>(camera) {
                projection.set_changed();
            }
        }
    }
}

/// Makes a panel's pictures, camera and surface.
fn build(world: &mut World, panel: Entity, shown: &UiPanel) -> PanelParts {
    let pixels = pixels_of(shown);
    let size = Extent3d { width: pixels.x, height: pixels.y, depth_or_array_layers: 1 };
    let mut drawn = Image::new_uninit(
        size,
        TextureDimension::D2,
        PICTURE_FORMAT,
        RenderAssetUsages::RENDER_WORLD,
    );
    drawn.texture_descriptor.usage =
        TextureUsages::RENDER_ATTACHMENT | TextureUsages::TEXTURE_BINDING | TextureUsages::COPY_SRC;
    // Neither holds anything on the processor: the camera draws one and the GPU fills the other,
    // every level of it, which data for one level alone would be refused for.
    let mut picture = Image::new_uninit(
        size,
        TextureDimension::D2,
        PICTURE_FORMAT,
        RenderAssetUsages::RENDER_WORLD,
    );
    picture.texture_descriptor.mip_level_count = pixels.max_element().max(1).ilog2() + 1;
    picture.texture_descriptor.usage =
        TextureUsages::TEXTURE_BINDING | TextureUsages::COPY_DST | TextureUsages::STORAGE_BINDING;
    picture.sampler = ImageSampler::Descriptor(ImageSamplerDescriptor::linear());
    let (drawn, picture) = {
        let mut images = world.resource_mut::<Assets<Image>>();
        (images.add(drawn), images.add(picture))
    };

    let camera = world
        .spawn((
            Camera2d,
            Camera {
                order: PANEL_ORDER,
                clear_color: ClearColorConfig::Custom(Color::NONE),
                ..Default::default()
            },
            RenderTarget::Image(ImageRenderTarget { handle: drawn.clone(), scale_factor: 1.0 }),
            RenderLayers::layer(PANEL_RENDER_LAYER),
            Tonemapping::None,
            bevy_render::view::Msaa::Off,
            EngineOwned,
            bevy_ecs::name::Name::new("UI Panel Camera"),
        ))
        .id();
    let phase = camera.index_u32();
    world.entity_mut(camera).insert(PanelCamera {
        panel,
        drawn: drawn.clone(),
        picture: picture.clone(),
        phase,
    });

    let mesh = world
        .get_resource_mut::<Assets<Mesh>>()
        .map(|mut meshes| meshes.add(Rectangle::new(shown.size.x, shown.size.y)));
    let mut surface = world.spawn((
        PanelSurface { panel },
        Transform::IDENTITY,
        Visibility::Inherited,
        EngineOwned,
        NotShadowCaster,
        bevy_ecs::name::Name::new("UI Panel Surface"),
        ChildOf(panel),
    ));
    if let Some(mesh) = mesh {
        if shown.flat {
            surface.insert(Mesh2d(mesh));
        } else {
            surface.insert(Mesh3d(mesh));
        }
    }
    let surface = surface.id();
    if shown.flat {
        let material = world
            .get_resource_mut::<Assets<FlatPanelMaterial>>()
            .map(|mut materials| materials.add(FlatPanelMaterial { picture: picture.clone() }));
        if let Some(material) = material {
            world.entity_mut(surface).insert(MeshMaterial2d(material));
        }
    } else {
        let material = world.get_resource_mut::<Assets<PanelMaterial>>().map(|mut materials| {
            materials.add(PanelMaterial { picture: picture.clone(), on_top: shown.always_on_top })
        });
        if let Some(material) = material {
            world.entity_mut(surface).insert(MeshMaterial3d(material));
        }
    }

    PanelParts { camera, surface, drawn, picture, pixels, made: shown.clone() }
}

/// Takes away a panel's camera and surface; its pictures go as nothing holds them.
fn unmake(world: &mut World, parts: &PanelParts) {
    for entity in [parts.camera, parts.surface] {
        if world.get_entity(entity).is_ok() {
            world.despawn(entity);
        }
    }
}

/// Where the engine's pointer is put this frame, where the cursor's ray meets a panel; see the
/// module's notes.
#[derive(Resource, Default, Debug)]
pub(crate) struct PanelRoute {
    /// The panel the pointer is on, the target its picture is, and where on it, in the picture's
    /// logical pixels; none for the screen.
    pub(crate) on: Option<(Entity, NormalizedRenderTarget, Vec2)>,
    /// The panel the pointer was on as a button was pressed, which keeps it while any is held;
    /// `Some(None)` for the screen.
    held: Option<Option<Entity>>,
}

/// Works out where the engine's pointer goes this frame: onto the panel the cursor's ray meets
/// first, from the camera drawing the screen, where nothing on the screen is under the cursor;
/// the screen otherwise. While a button is held, where it was pressed. See the module's notes.
pub(crate) fn route(world: &mut World) {
    let devices = world
        .get_resource::<crate::input::actions::InputActions>()
        .map(crate::input::actions::InputActions::game_devices);
    let Some(devices) = devices else {
        return;
    };
    let held = devices.mouse != 0;
    let kept = world.get_resource::<PanelRoute>().and_then(|route| route.held);

    // Held since an earlier frame: where it was pressed. Pressed this frame, or not at all: where
    // the cursor is, which a press this frame keeps.
    let on = devices.cursor.and_then(|cursor| match (held, kept) {
        (true, Some(Some(panel))) => onto(world, cursor, Some(panel)),
        (true, Some(None)) => None,
        _ => onto(world, cursor, None),
    });
    let held_now = held.then(|| kept.unwrap_or(on.as_ref().map(|(panel, ..)| *panel)));
    let mut route = world.get_resource_or_insert_with(PanelRoute::default);
    route.held = held_now;
    route.on = on;
}

/// The panel the cursor's ray meets first, and where on its picture: `kept` alone, wherever on its
/// plane the ray meets it, while a button pressed on it is held.
fn onto(
    world: &mut World,
    cursor: Vec2,
    kept: Option<Entity>,
) -> Option<(Entity, NormalizedRenderTarget, Vec2)> {
    let (camera, eye) = screen_camera(world)?;
    let ray = camera.viewport_to_world(&eye, cursor).ok()?;
    let (origin, direction) = (ray.origin, *ray.direction);
    let met = met(world, origin, direction, kept)?;

    if kept.is_none() {
        // Something drawn in front of it hides it from the pointer, unless it is on top of all.
        if !met.on_top && !met.flat && blocked(world, origin, direction, met.distance) {
            return None;
        }
        if screen_shows(world, cursor) {
            return None;
        }
    }

    let parts = world.get::<PanelParts>(met.panel)?;
    let camera = world.get::<Camera>(parts.camera)?;
    let target = world.get::<RenderTarget>(parts.camera)?.normalize(None)?;
    let size = camera.logical_target_size().unwrap_or_else(|| parts.pixels.as_vec2());
    Some((met.panel, target, met.share * size))
}

/// A panel a ray meets: how far along it, where on its picture, and how it is drawn.
#[derive(Clone, Copy, Debug)]
struct Met {
    panel: Entity,
    distance: f32,
    share: Vec2,
    on_top: bool,
    flat: bool,
}

/// The panel a ray from `origin` meets first, of those made and shown, facing it: inside its edges,
/// or `kept` alone anywhere on its plane.
fn met(world: &mut World, origin: Vec3, direction: Vec3, kept: Option<Entity>) -> Option<Met> {
    // Panels made already: one not made yet has no picture to be put on.
    let mut query = world.query_filtered::<
        (Entity, &UiPanel, &GlobalTransform, Option<&InheritedVisibility>),
        With<PanelParts>,
    >();
    let mut best: Option<Met> = None;
    for (entity, panel, placed, shown) in query.iter(world) {
        if kept.is_some_and(|kept| kept != entity) || shown.is_some_and(|shown| !shown.get()) {
            continue;
        }
        // The quad's plane, facing along its Z.
        let normal = placed.affine().transform_vector3(Vec3::Z).normalize_or_zero();
        let facing = direction.dot(normal);
        if facing >= 0.0 {
            continue;
        }
        let distance = (placed.translation() - origin).dot(normal) / facing;
        if distance.is_nan() || distance <= 0.0 {
            continue;
        }
        let local = placed.affine().inverse().transform_point3(origin + direction * distance);
        let Some(share) = share_of(panel, local) else {
            continue;
        };
        let inside = (0.0..=1.0).contains(&share.x) && (0.0..=1.0).contains(&share.y);
        if (inside || kept.is_some()) && best.is_none_or(|nearest| distance < nearest.distance) {
            best = Some(Met {
                panel: entity,
                distance,
                share,
                on_top: panel.always_on_top,
                flat: panel.flat,
            });
        }
    }
    best
}

/// Whether something drawn stands on a ray from `origin` before what is `distance` along it:
/// another panel facing the ray too, as `crate::pick` hits a panel's surface from the front alone;
/// the panel's own surface, as far along as the panel, is not before it.
fn blocked(world: &mut World, origin: Vec3, direction: Vec3, distance: f32) -> bool {
    crate::pick::cast_ray(world, origin, direction).iter().any(|hit| hit.distance < distance - 1e-3)
}

/// The camera drawing the screen - the game's last, as a document on the screen is drawn by - and
/// where it is.
fn screen_camera(world: &mut World) -> Option<(Camera, GlobalTransform)> {
    let mut cameras =
        world.query_filtered::<(Entity, &Camera, &GlobalTransform), Without<EngineOwned>>();
    cameras
        .iter(world)
        .filter(|(_, camera, _)| camera.is_active)
        .max_by_key(|(entity, camera, _)| (camera.order, entity.index()))
        .map(|(_, camera, placed)| (camera.clone(), *placed))
}

/// Whether an element of a document on the screen that shows anything is under the cursor: one
/// with a color, a border, an image or text, or one a player uses, which takes the pointer from a
/// panel behind it. One Bevy's picking passes over is passed over.
fn screen_shows(world: &mut World, cursor: Vec2) -> bool {
    let Some((camera, _)) = screen_camera(world) else {
        return false;
    };
    let scale = camera.target_scaling_factor().unwrap_or(1.0);
    let point = cursor * scale;
    let mut parts = world.query_filtered::<(
        Entity,
        &ComputedNode,
        &UiGlobalTransform,
        Option<&InheritedVisibility>,
        &DocumentPart,
    ), ()>();
    let found: Vec<Entity> = parts
        .iter(world)
        .filter(|(_, node, placed, shown, _)| {
            shown.is_none_or(|shown| shown.get()) && node.contains_point(**placed, point)
        })
        .filter(|(_, _, _, _, part)| on_screen(world, part.root))
        .map(|(entity, ..)| entity)
        .collect();
    found.into_iter().any(|entity| shows(world, entity))
}

/// Whether a document's root is drawn on the screen, not on a panel.
fn on_screen(world: &World, root: Entity) -> bool {
    let Some(document) = world.get::<DocumentRoot>(root) else {
        return false;
    };
    world.get::<UiPanel>(document.owner).is_none()
        && world
            .get::<UiTargetCamera>(root)
            .is_some_and(|camera| world.get::<PanelCamera>(camera.0).is_none())
}

/// Whether an element shows anything, or is one a player uses.
fn shows(world: &World, entity: Entity) -> bool {
    let Ok(element) = world.get_entity(entity) else {
        return false;
    };
    if element
        .get::<bevy_picking::Pickable>()
        .is_some_and(|pickable| !pickable.is_hoverable && !pickable.should_block_lower)
    {
        return false;
    }
    let colored = element.get::<BackgroundColor>().is_some_and(|color| color.0.alpha() > 0.0);
    let bordered = element.get::<BorderColor>().is_some_and(|color| {
        [color.top, color.right, color.bottom, color.left].iter().any(|side| side.alpha() > 0.0)
    }) && element.get::<ComputedNode>().is_some_and(|node| {
        let border = node.border();
        border.min_inset.max_element() > 0.0 || border.max_inset.max_element() > 0.0
    });
    colored
        || bordered
        || element.contains::<bevy_ui::widget::ImageNode>()
        || element.contains::<bevy_ui::widget::Text>()
        || element.contains::<bevy_ui_widgets::Button>()
}

/// Installs the panel and what makes what shows it, for a world with or without a renderer.
pub(crate) fn install(app: &mut bevy_app::App) {
    use bevy_asset::AssetApp;
    app.register_type::<UiPanel>();
    app.init_asset::<PanelMaterial>();
    app.init_asset::<FlatPanelMaterial>();
    app.init_resource::<PanelRoute>();
    app.init_resource::<PanelEngaged>();
}

/// Installs what draws a panel: its materials, its camera carried to the render world, and its
/// picture's mipmaps made in its camera's turn.
pub(crate) fn install_rendering(app: &mut bevy_app::App) {
    // A panel in 3D is drawn on Bevy's renderer of meshes, which a game built without 3D has none
    // of; a flat one among sprites is drawn as ever.
    #[cfg(feature = "3d")]
    if !app.is_plugin_added::<bevy_pbr::MaterialPlugin<PanelMaterial>>() {
        app.add_plugins(bevy_pbr::MaterialPlugin::<PanelMaterial>::default());
    }
    if !app.is_plugin_added::<bevy_sprite_render::Material2dPlugin<FlatPanelMaterial>>() {
        app.add_plugins(bevy_sprite_render::Material2dPlugin::<FlatPanelMaterial>::default());
    }
    app.add_plugins(
        bevy_render::extract_component::ExtractComponentPlugin::<PanelCamera>::default(),
    );
    app.add_plugins(PanelShaders);
    rendering::install(app);
}

/// Puts the panels' shaders where their materials find them, last, after every plugin that might
/// have made the collection again; as `crate::shading` puts its placeholders.
struct PanelShaders;

impl bevy_app::Plugin for PanelShaders {
    fn build(&self, _: &mut bevy_app::App) {}

    fn finish(&self, app: &mut bevy_app::App) {
        let mut shaders = app.world_mut().resource_mut::<Assets<Shader>>();
        shaders
            .insert(
                PANEL_SHADER.id(),
                Shader::from_wesl(PANEL_SHADER_SOURCE, "embedded://abyss_core/ui_panel.wesl"),
            )
            .ok();
        shaders
            .insert(
                FLAT_PANEL_SHADER.id(),
                Shader::from_wesl(
                    FLAT_PANEL_SHADER_SOURCE,
                    "embedded://abyss_core/ui_flat_panel.wesl",
                ),
            )
            .ok();
    }
}

/// What the render world does with a panel's pictures: the drawn one copied into the first level
/// of the one with mipmaps, and the rest made from it, in the panel's camera's own turn.
mod rendering {
    use bevy_core_pipeline::mip_generation::{
        MipGenerationJobs, MipGenerationPhaseId, MipGenerationPipelines, generate_mips_for_phase,
    };
    use bevy_core_pipeline::schedule::Core2d;
    use bevy_ecs::prelude::*;
    use bevy_render::diagnostic::RecordDiagnostics;
    use bevy_render::render_asset::RenderAssets;
    use bevy_render::render_resource::{Extent3d, PipelineCache};
    use bevy_render::renderer::{RenderContext, ViewQuery};
    use bevy_render::texture::GpuImage;
    use bevy_render::{Extract, ExtractSchedule, RenderApp};

    use super::PanelCamera;

    pub(super) fn install(app: &mut bevy_app::App) {
        let Some(render) = app.get_sub_app_mut(RenderApp) else {
            return;
        };
        render.add_systems(ExtractSchedule, ask_for_mipmaps);
        render.add_systems(Core2d, copy_and_mip.after(bevy_core_pipeline::upscaling::upscaling));
    }

    /// Asks for each panel's picture's mipmaps, each in its camera's own phase.
    fn ask_for_mipmaps(cameras: Extract<Query<&PanelCamera>>, mut jobs: ResMut<MipGenerationJobs>) {
        for camera in &cameras {
            jobs.add(MipGenerationPhaseId(camera.phase), camera.picture.id());
        }
    }

    /// Once a panel's camera has drawn: what it drew copied into its picture's first level, and
    /// the rest made from it.
    fn copy_and_mip(
        view: ViewQuery<&PanelCamera>,
        images: Res<RenderAssets<GpuImage>>,
        jobs: Res<MipGenerationJobs>,
        cache: Res<PipelineCache>,
        pipelines: Option<Res<MipGenerationPipelines>>,
        mut ctx: RenderContext,
    ) {
        let panel = view.into_inner();
        let (Some(drawn), Some(picture)) = (images.get(&panel.drawn), images.get(&panel.picture))
        else {
            return;
        };
        let size = drawn.texture_descriptor.size;
        if size != picture.texture_descriptor.size {
            return;
        }
        let diagnostics = ctx.diagnostic_recorder();
        let diagnostics = diagnostics.as_deref();
        let span = diagnostics.time_span(ctx.command_encoder(), "abyss_ui_panel_mips");
        ctx.command_encoder().copy_texture_to_texture(
            drawn.texture.as_image_copy(),
            picture.texture.as_image_copy(),
            Extent3d { width: size.width, height: size.height, depth_or_array_layers: 1 },
        );
        if let Some(pipelines) = pipelines {
            generate_mips_for_phase(
                MipGenerationPhaseId(panel.phase),
                &jobs,
                &cache,
                &pipelines,
                &images,
                &mut ctx,
            );
        }
        span.end(ctx.command_encoder());
    }
}

#[cfg(test)]
mod tests;
