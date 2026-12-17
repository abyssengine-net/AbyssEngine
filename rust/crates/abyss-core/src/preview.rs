//! An editor's image of one model, apart from the world it is in: the preview's own camera and
//! light, on a render layer nothing else is on, drawing into a paint texture the Inspector shows
//! under a model's import settings, or the Package Manager under a store package's pictures.
//!
//! # Two stages
//!
//! The Inspector's preview and the Package Manager's are two [`Stage`]s, each with its own
//! cameras, light, model and orbit on a render layer of its own ([`Stage::layer`]): both windows
//! can be on screen, and each shows its model while the other does, its camera seeing nothing of
//! the other's and its model lit by its own light alone. A stage's cameras and light are made the
//! first time it is wanted.
//!
//! # Apart, in the same world
//!
//! The model is an instance of its prefab, spawned into no scene and then [`adopt`]ed: it and
//! everything under it is marked [`crate::engine::EngineOwned`], which keeps it out of the
//! hierarchy, out of Play's snapshot and away from the Game view's cameras, and put on its
//! stage's layer. Only that stage's camera sees that layer, and the Scene and Game
//! views' cameras see only the first, so neither draws the other's meshes; the editor's picking,
//! rectangle selection and outline use the Scene camera's layers, so the model is not picked
//! either.
//!
//! The light is on the same layer, and a directional light lights only the views whose layers it
//! shares (bevy_pbr 0.20.1, `src/render/light.rs:1762-1772`): the preview's light does not reach
//! the scene, nor the scene's directional lights the preview. A scene's point and spot lights are
//! clustered on the GPU, which ignores layers, so one near the origin can reach the model too.
//! The ambient light is the camera's own, an [`AmbientLight`] on it, not the world's.
//!
//! # Framed, and orbited
//!
//! The camera looks at the center of what the model draws and stands back far enough to see all
//! of it, from its meshes' bounds once loaded, recomputed when more of them load, when one is read
//! again (as an import of another scale lands in place), or when asked ([`reframe`]); each of
//! those, and adopting a model, frames it afresh for a few frames, while its bounds and transforms
//! catch up. A clip moving it afterwards does not move the camera. It orbits that center by an [`Orbit`] the
//! editor sets while it is dragged, and the light rotates with it, so the side the model is seen
//! from is always lit.
//!
//! # In a studio
//!
//! The camera's environment is a studio's light (`crate::texture::studio`), which a metal
//! reflects, turned with the camera as the light is; it lights in place of a flat ambient light,
//! which Bevy would add on top. The light can be switched off ([`light`]), to see what the studio
//! alone lights, or what glows by itself. A world keeping no images, a test's, has the flat
//! ambient light alone.
//!
//! # A material too
//!
//! What is shown is any entity tree: a model's instance, or one of the engine's shapes drawn with
//! a material the editor inspects.
//!
//! # A sprite
//!
//! Only a 2D camera draws a sprite (bevy_core_pipeline 0.20.1, `src/core_2d/mod.rs:396`), so the
//! preview keeps a 2D camera beside its 3D one, on its layer and drawing into its picture after it
//! and clearing nothing, as the Scene panel's does (`crate::sprite`): on while the preview draws
//! and what it shows is a sprite, such as one drawn with a sprite's material. It looks at the
//! origin from in front, a unit and a little more of the world high, nearer as the orbit zooms in;
//! it does not turn.
//!
//! # A UI element
//!
//! A UI element is drawn by the camera its root names, and a root naming none by the highest-order
//! camera drawing to the primary window (bevy_ui 0.20.1, `src/ui_node.rs:3403-3405`), so an
//! element shown is given the preview's camera, which draws it over the model's picture, as the
//! game's camera draws its interface. A root is laid out in a grid as large as the picture
//! (`src/layout/ui_surface.rs:204-217`), so its auto margins put it in the middle: it is made a
//! square as much of the picture's shorter side as a sprite is of the 2D camera's view
//! ([`frame_element`]), larger as the orbit zooms in, and never turned.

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

/// Which of the editor's previews; see the module's notes.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub enum Stage {
    /// The Inspector's, of a model or a material picked in the project.
    Inspector,
    /// The Package Manager's, of a model a store package shows.
    Packages,
}

impl Stage {
    /// The stage numbered `number`, as the editor names them: 0 the Inspector's, 1 the Package
    /// Manager's.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidPaintFrame`] for any other number.
    pub fn numbered(number: u32) -> AbyssResult<Self> {
        match number {
            0 => Ok(Self::Inspector),
            1 => Ok(Self::Packages),
            _ => Err(AbyssError::InvalidPaintFrame(format!(
                "there is no preview numbered {number}: the Inspector's is 0 and the Package Manager's 1"
            ))),
        }
    }

    /// The render layer its cameras, light and model are on, and nothing else is.
    pub fn layer(self) -> usize {
        match self {
            Self::Inspector => crate::render_layers::PREVIEW,
            Self::Packages => crate::render_layers::PACKAGE_PREVIEW,
        }
    }

    /// What its cameras and its light are named by, before which each is.
    fn named(self) -> &'static str {
        match self {
            Self::Inspector => "Preview",
            Self::Packages => "Package Preview",
        }
    }
}

/// The color behind the model: the editor's darker panel gray, sRGB `#1b1e26`.
const BACKGROUND: Color = Color::srgb(0.106, 0.118, 0.149);

/// How much of the world the 2D camera sees from top to bottom, in units, unzoomed: a sprite a
/// unit high and a margin round it.
pub(crate) const SPRITE_VIEW: f32 = 1.25;

/// How strong the preview's light is, in lux: a bright day, a little under the daylight the
/// camera's exposure, Bevy's default, is set for, so a light surface is not washed out.
pub(crate) const LIGHT_LUX: f32 = 7_500.0;

/// How bright the studio is, in cd/m^2, for each one its light holds: its walls hold about a
/// third, the middle of its soft lights six.
const STUDIO_BRIGHTNESS: f32 = 800.0;

/// How many frames the camera frames the model afresh after it is adopted or a mesh of its is read
/// again: what its bounds and its transforms take to catch up.
const SETTLE_FRAMES: u8 = 3;

/// How bright the flat ambient light is where there is no studio, in cd/m^2.
pub(crate) const AMBIENT_BRIGHTNESS: f32 = 250.0;

/// The editor's previews, each made the first time it is wanted; see the module's notes.
#[derive(Resource, Debug, Default)]
pub struct Previews {
    inspector: Option<Preview>,
    packages: Option<Preview>,
}

impl Previews {
    /// The stage's preview, once it has been made.
    pub fn get(&self, stage: Stage) -> Option<&Preview> {
        match stage {
            Stage::Inspector => self.inspector.as_ref(),
            Stage::Packages => self.packages.as_ref(),
        }
    }

    fn slot(&mut self, stage: Stage) -> &mut Option<Preview> {
        match stage {
            Stage::Inspector => &mut self.inspector,
            Stage::Packages => &mut self.packages,
        }
    }
}

/// A stage's camera, its light, and the model it shows; see the module's notes.
#[derive(Debug)]
pub struct Preview {
    camera: Entity,
    /// The 2D camera, which draws a sprite shown; see the module's notes.
    sprites: Entity,
    light: Entity,
    root: Option<Entity>,
    orbit: Orbit,
    framed: Option<Framing>,
    /// How many more frames it is framed afresh; see [`SETTLE_FRAMES`].
    settling: u8,
}

impl Preview {
    /// The preview's camera.
    pub fn camera(&self) -> Entity {
        self.camera
    }

    /// The preview's 2D camera, which draws a sprite shown.
    pub fn sprite_camera(&self) -> Entity {
        self.sprites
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
    /// Degrees round the model, from in front of it (its -Z side, the way a model faces once its
    /// axes are converted), towards its right.
    pub yaw: f32,
    /// Degrees above it; from -89 to 89.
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
    /// The orbit, or why not: every number finite, the pitch from -89 to 89 degrees and the zoom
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

/// Has the stage's camera draw into `image`, at `scale` physical pixels to a logical one, making
/// the camera and its light the first time.
///
/// # Errors
///
/// [`AbyssError::InvalidPaintFrame`] for a scale that is not a positive number.
pub fn show_in(
    world: &mut World,
    stage: Stage,
    image: Handle<Image>,
    scale: f32,
) -> AbyssResult<()> {
    use bevy_ecs::change_detection::DetectChangesMut;

    if !(scale.is_finite() && scale > 0.0) {
        return Err(AbyssError::InvalidPaintFrame(format!(
            "a preview drawn at a scale of {scale} has no size"
        )));
    }

    let (camera, sprites) = {
        let preview = preview(world, stage);
        (preview.camera, preview.sprites)
    };
    for drawing in [camera, sprites] {
        let mut held = world.entity_mut(drawing);
        let already = matches!(
            held.get::<RenderTarget>(),
            Some(RenderTarget::Image(current)) if current.handle == image && current.scale_factor == scale
        );
        if !already {
            held.insert(RenderTarget::Image(ImageRenderTarget {
                handle: image.clone(),
                scale_factor: scale,
            }));
            // Bevy does not notice a camera's target changing; see `crate::render::set_target`.
            if let Some(mut projection) = held.get_mut::<Projection>() {
                projection.set_changed();
            }
        }
    }

    if let Some(mut camera) = world.get_mut::<Camera>(camera)
        && !camera.is_active
    {
        camera.is_active = true;
    }
    draw_sprites(world, stage);
    Ok(())
}

/// Has the stage's 2D camera draw while the stage does and what it shows is a sprite, and not
/// otherwise; see the module's notes.
fn draw_sprites(world: &mut World, stage: Stage) {
    let Some(preview) = world.get_resource::<Previews>().and_then(|previews| previews.get(stage))
    else {
        return;
    };
    let (camera, sprites, root) = (preview.camera, preview.sprites, preview.root);
    let drawing = world.get::<Camera>(camera).is_some_and(|camera| camera.is_active);
    let sprite = root.is_some_and(|root| world.get::<bevy_sprite::Sprite>(root).is_some());
    if let Some(mut held) = world.get_mut::<Camera>(sprites)
        && held.is_active != (drawing && sprite)
    {
        held.is_active = drawing && sprite;
    }
}

/// Stops the stage's camera drawing, while nothing shows what it draws. Nothing, if it was never
/// shown.
pub fn hide(world: &mut World, stage: Stage) {
    let Some(camera) = world
        .get_resource::<Previews>()
        .and_then(|previews| previews.get(stage))
        .map(|preview| preview.camera)
    else {
        return;
    };
    if let Some(mut camera) = world.get_mut::<Camera>(camera)
        && camera.is_active
    {
        camera.is_active = false;
    }
    draw_sprites(world, stage);
}

/// Makes `root`, and everything under it, the model the stage shows - the engine's, and on the
/// stage's layer - or, for none, shows none. The camera frames it afresh.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for a root that is not there.
pub fn adopt(world: &mut World, stage: Stage, root: Option<Entity>) -> AbyssResult<()> {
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
                .insert((crate::engine::EngineOwned, RenderLayers::layer(stage.layer())));
        }
    }

    let (camera, zoom) = {
        let mut preview = preview(world, stage);
        preview.root = root;
        preview.framed = None;
        preview.settling = SETTLE_FRAMES;
        (preview.camera, preview.orbit.zoom)
    };
    if let Some(root) = root {
        frame_element(world, root, camera, ELEMENT_SIDE / zoom);
    }
    draw_sprites(world, stage);
    Ok(())
}

/// How much of the picture's shorter side a UI element shown takes, in percent, unzoomed: as much
/// as a sprite takes of the 2D camera's view.
const ELEMENT_SIDE: f32 = 100.0 / SPRITE_VIEW;

/// Has `camera` draw `element`, where it is the root of a UI element, as a square in the middle of
/// its picture, `side` percent of the picture's shorter side; see the module's notes. A text, which
/// a text's material draws the letters of, is as large as its letters, as high as the square would
/// be. Nothing for anything else.
pub(crate) fn frame_element(world: &mut World, element: Entity, camera: Entity, side: f32) {
    use bevy_ui::{UiRect, UiTargetCamera, Val};

    let margin = UiRect::all(Val::Auto);
    let mut held = world.entity_mut(element);
    let text = held.contains::<bevy_ui::widget::Text>();
    let size = if text { Val::Auto } else { Val::VMin(side) };
    let letters = bevy_text::FontSize::VMin(side * 0.75);
    // Written only where it differs, as Bevy lays out again whatever is written.
    if text
        && let Some(mut font) = held.get_mut::<bevy_text::TextFont>()
        && font.font_size != letters
    {
        font.font_size = letters;
    }
    let Some(node) = held.get::<bevy_ui::Node>() else {
        return;
    };
    let differs = node.width != size || node.height != size || node.margin != margin;
    if differs && let Some(mut node) = held.get_mut::<bevy_ui::Node>() {
        node.width = size;
        node.height = size;
        node.margin = margin;
    }
    if held.get::<UiTargetCamera>().is_none_or(|target| target.0 != camera) {
        held.insert(UiTargetCamera(camera));
    }
}

/// Frames the model afresh, from its meshes' bounds as they are now: what a camera reset asks once
/// the model has changed under it.
pub fn reframe(world: &mut World, stage: Stage) {
    let mut preview = preview(world, stage);
    preview.framed = None;
    preview.settling = SETTLE_FRAMES;
}

/// Turns the camera round the model; see [`Orbit`].
///
/// # Errors
///
/// As [`Orbit::checked`].
pub fn orbit(world: &mut World, stage: Stage, orbit: Orbit) -> AbyssResult<()> {
    let orbit = orbit.checked()?;
    let (camera, sprites, root) = {
        let mut preview = preview(world, stage);
        preview.orbit = orbit;
        (preview.camera, preview.sprites, preview.root)
    };
    // Nor is a UI element, which is drawn larger as the orbit zooms in.
    if let Some(root) = root
        && world.get_entity(root).is_ok()
    {
        frame_element(world, root, camera, ELEMENT_SIDE / orbit.zoom);
    }
    // A sprite is not turned round, only seen nearer or further.
    if let Some(mut projection) = world.get_mut::<Projection>(sprites)
        && let Projection::Orthographic(seen) = &mut *projection
        && seen.scale != orbit.zoom
    {
        seen.scale = orbit.zoom;
    }
    Ok(())
}

/// Switches the stage's light on or off; off, the studio alone lights what is shown.
pub fn light(world: &mut World, stage: Stage, on: bool) {
    let light = preview(world, stage).light;
    let lux = if on { LIGHT_LUX } else { 0.0 };
    if let Some(mut held) = world.get_mut::<DirectionalLight>(light)
        && held.illuminance != lux
    {
        held.illuminance = lux;
    }
}

/// Whether the stage's light is on.
pub fn lit(world: &World, stage: Stage) -> bool {
    world
        .get_resource::<Previews>()
        .and_then(|previews| previews.get(stage))
        .and_then(|preview| world.get::<DirectionalLight>(preview.light))
        .is_none_or(|light| light.illuminance > 0.0)
}

/// The stage's camera and light, made the first time they are wanted.
fn preview(world: &mut World, stage: Stage) -> bevy_ecs::world::Mut<'_, Preview> {
    let made = world.get_resource::<Previews>().and_then(|previews| previews.get(stage)).is_some();
    if !made {
        let layer = RenderLayers::layer(stage.layer());
        let studio = studio(world);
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
                // Its own, so the model is seen as lit as the scene's ambient would not light it:
                // none where the studio lights it, which Bevy would add it on top of.
                AmbientLight {
                    color: Color::WHITE,
                    brightness: if studio.is_some() { 0.0 } else { AMBIENT_BRIGHTNESS },
                    ..Default::default()
                },
                Transform::default(),
                layer.clone(),
                crate::engine::EngineOwned,
                bevy_ecs::name::Name::new(format!("{} Camera", stage.named())),
            ))
            .id();
        if let Some(studio) = studio {
            world.entity_mut(camera).insert(studio);
        }
        let sprites = world
            .spawn((
                bevy_camera::Camera2d,
                Camera {
                    // After the 3D camera, over what it drew, which clearing would wipe.
                    order: 0,
                    is_active: false,
                    clear_color: ClearColorConfig::None,
                    msaa_writeback: bevy_camera::MsaaWriteback::Off,
                    ..Default::default()
                },
                Projection::Orthographic(bevy_camera::OrthographicProjection {
                    scaling_mode: bevy_camera::ScalingMode::FixedVertical {
                        viewport_height: SPRITE_VIEW,
                    },
                    ..bevy_camera::OrthographicProjection::default_2d()
                }),
                Transform::default(),
                layer.clone(),
                crate::engine::EngineOwned,
                bevy_ecs::name::Name::new(format!("{} Camera 2D", stage.named())),
            ))
            .id();
        let light = world
            .spawn((
                DirectionalLight { illuminance: LIGHT_LUX, ..Default::default() },
                Transform::default(),
                layer,
                crate::engine::EngineOwned,
                bevy_ecs::name::Name::new(format!("{} Light", stage.named())),
            ))
            .id();
        *world.get_resource_or_init::<Previews>().slot(stage) = Some(Preview {
            camera,
            sprites,
            light,
            root: None,
            orbit: Orbit::default(),
            framed: None,
            settling: 0,
        });
    }
    world
        .resource_mut::<Previews>()
        .map_unchanged(|previews| previews.slot(stage).as_mut().expect("made above"))
}

/// The studio's light for a camera that stands in it - the preview's, and the thumbnails'
/// (`crate::thumbnail`) - its cubes kept with the world's images, made the first time and the
/// same cubes after; none for a world keeping no images, or where the studio could not be made,
/// which is said.
pub(crate) fn studio(world: &mut World) -> Option<bevy_light::EnvironmentMapLight> {
    if let Some(made) = world.get_resource::<Studio>() {
        return made.0.clone();
    }
    let mut images = world.get_resource_mut::<bevy_asset::Assets<Image>>()?;
    let made = crate::texture::studio::light()
        .inspect_err(|why| bevy_log::warn!("The preview is lit without its studio: {why}"))
        .ok()
        .map(|[diffuse, specular]| bevy_light::EnvironmentMapLight {
            diffuse_map: images.add(diffuse),
            specular_map: images.add(specular),
            intensity: STUDIO_BRIGHTNESS,
            ..Default::default()
        });
    world.insert_resource(Studio(made.clone()));
    made
}

/// The studio's light once made, or none where it could not be: what [`studio`] gives every
/// camera after the first.
#[derive(Resource)]
struct Studio(Option<bevy_light::EnvironmentMapLight>);

/// Frames each stage's model once its meshes are there, and puts its camera and its light where
/// its orbit says; see the module's notes.
pub(crate) fn place(
    previews: Option<ResMut<Previews>>,
    children: Query<&Children>,
    meshes: Query<(&Aabb, &GlobalTransform), With<Mesh3d>>,
    reread: Query<(), (With<Mesh3d>, bevy_asset::asset_changed::AssetChanged<Mesh3d>)>,
    mut placed: Query<(&mut Transform, Option<&mut Projection>)>,
    mut studios: Query<&mut bevy_light::EnvironmentMapLight>,
) {
    let Some(mut previews) = previews else {
        return;
    };
    let Previews { inspector, packages } = &mut *previews;
    for preview in [inspector, packages].into_iter().flatten() {
        place_stage(preview, &children, &meshes, &reread, &mut placed, &mut studios);
    }
}

/// [`place`], for one stage.
fn place_stage(
    preview: &mut Preview,
    children: &Query<&Children>,
    meshes: &Query<(&Aabb, &GlobalTransform), With<Mesh3d>>,
    reread: &Query<(), (With<Mesh3d>, bevy_asset::asset_changed::AssetChanged<Mesh3d>)>,
    placed: &mut Query<(&mut Transform, Option<&mut Projection>)>,
    studios: &mut Query<&mut bevy_light::EnvironmentMapLight>,
) {
    // A mesh of the model read again - an import of another scale lands its meshes in place after
    // the model was framed with what they were - is framed afresh, as a model just adopted is,
    // until its bounds and transforms have caught up.
    if let Some(root) = preview.root
        && std::iter::once(root)
            .chain(children.iter_descendants(root))
            .any(|entity| reread.contains(entity))
    {
        preview.settling = SETTLE_FRAMES;
    }
    if preview.settling > 0 {
        preview.settling -= 1;
        preview.framed = None;
    }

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

    // The studio laid out round the camera, as its light is.
    if let Ok(mut studio) = studios.get_mut(camera)
        && studio.rotation != looking.rotation
    {
        studio.rotation = looking.rotation;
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
