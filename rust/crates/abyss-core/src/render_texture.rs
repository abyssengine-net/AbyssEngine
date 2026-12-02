//! A render texture: a picture a camera draws into each frame, which a material, an interface's
//! image or a sprite shows as it shows any image - a monitor in the level, a minimap, a portrait.
//!
//! # A file of settings
//!
//! A `.rtex` file says how big the picture is - so many pixels across and down, or a share
//! of the screen - whether it holds HDR colors, and how it is sampled ([`RenderTextureFile`]). Its
//! pixels are never kept: the file names the picture, so a material file and a camera in a scene
//! name the same one by its identity, as they name an image, and a build packs the settings alone.
//! Loaded as an image is (`crate::asset`), it is a picture of that size made to be drawn into,
//! empty until a camera draws ([`picture`]).
//!
//! # A camera's Target Texture
//!
//! A camera with a [`TargetTexture`] draws into the picture its file names rather than the screen,
//! from the frame the file is read, while the editor edits as well as while the game plays. A
//! game's code points a camera at a picture made at runtime, with no file, instead ([`DrawsInto`]
//! alone). Either way the camera draws into a picture, which leaves it out of what draws the
//! screen: the editor's Game view does not take it (`crate::render`), an interface that names no
//! camera is drawn by another (`crate::ui::document`), and sound is not heard from it
//! (`crate::audio`). A document on the camera itself is drawn into its picture.
//!
//! # A share of the screen
//!
//! A picture sized by the screen is made again as the screen changes size: the window in a game,
//! the Game view in the editor ([`fit_to_screen`]). Until the screen's size is known it is
//! [`UNKNOWN_SCREEN`].

use bevy_app::{App, PostUpdate};
use bevy_asset::{AssetEventSystems, AssetId, Assets, Handle, RenderAssetUsages};
use bevy_camera::{Camera, CameraUpdateSystems, ImageRenderTarget, Projection, RenderTarget};
use bevy_ecs::prelude::*;
use bevy_image::{Image, ImageSampler};
use bevy_math::UVec2;
use bevy_platform::collections::{HashMap, HashSet};
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_render::render_resource::{Extent3d, TextureDimension, TextureFormat, TextureUsages};
use bevy_window::{PrimaryWindow, Window};
use serde::{Deserialize, Serialize};

use crate::error::{AbyssError, AbyssResult};
use crate::hint::{AssetRef, Tooltip};

/// The extension of a render texture's file, without its dot.
pub const EXTENSION: &str = "rtex";

/// The longest side a render texture is made with, in pixels: what every GPU the engine runs on
/// draws into (wgpu's default `max_texture_dimension_2d`).
pub const LARGEST: u32 = 8192;

/// The screen a picture sized by the screen is made for until the screen's size is known: a world
/// with no window, or before the Game view has a size.
pub const UNKNOWN_SCREEN: UVec2 = UVec2::new(1280, 720);

/// Whether the file at `path` is a render texture's.
pub fn is_render_texture(path: &str) -> bool {
    std::path::Path::new(path)
        .extension()
        .and_then(|extension| extension.to_str())
        .is_some_and(|extension| extension.eq_ignore_ascii_case(EXTENSION))
}

/// How a render texture is sized.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub enum RenderTextureSize {
    /// So many pixels across and down.
    #[default]
    Fixed,
    /// A share of the screen's size, made again as it changes.
    Screen,
}

/// How a render texture is sampled where it is drawn larger or smaller than it is.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub enum RenderTextureFilter {
    /// Its pixels blended.
    #[default]
    Linear,
    /// Each pixel as it is, square: pixel art.
    Nearest,
}

/// What a render texture's file says; see the module's notes. A field the file leaves out is as
/// [`Default`] has it.
#[derive(Clone, Copy, Debug, PartialEq, Serialize, Deserialize)]
#[serde(default, rename_all = "camelCase")]
pub struct RenderTextureFile {
    /// The file's format, 1.
    #[serde(rename = "abyssRenderTexture")]
    pub version: u32,
    /// How it is sized.
    pub size: RenderTextureSize,
    /// How many pixels across, where it is [`RenderTextureSize::Fixed`].
    pub width: u32,
    /// How many pixels down, where it is [`RenderTextureSize::Fixed`].
    pub height: u32,
    /// What share of the screen's size it is, where it is [`RenderTextureSize::Screen`]: 1 the
    /// whole of it, 0.5 half across and half down.
    pub scale: f32,
    /// Whether it holds colors brighter than white, 16 bits a channel, for a material that
    /// glows by them or a bloom after; 8 bits a channel in sRGB otherwise.
    pub hdr: bool,
    /// How it is sampled.
    pub filter: RenderTextureFilter,
}

impl Default for RenderTextureFile {
    fn default() -> Self {
        Self {
            version: 1,
            size: RenderTextureSize::Fixed,
            width: 512,
            height: 512,
            scale: 1.0,
            hdr: false,
            filter: RenderTextureFilter::Linear,
        }
    }
}

impl RenderTextureFile {
    /// Reads the file at `path`, whose text is `text`.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidImage`] for text that is no render texture's.
    pub fn parse(path: &str, text: &str) -> AbyssResult<Self> {
        serde_json::from_str(text).map_err(|why| {
            AbyssError::InvalidImage(format!("the render texture `{path}` cannot be read: {why}"))
        })
    }

    /// How big its picture is, in pixels, on a screen `screen` pixels across and down where it is
    /// sized by the screen: a pixel at least each way, and no more than [`LARGEST`].
    pub fn size_on(&self, screen: UVec2) -> UVec2 {
        let wanted = match self.size {
            RenderTextureSize::Fixed => UVec2::new(self.width, self.height),
            RenderTextureSize::Screen => {
                let scale = if self.scale.is_finite() { self.scale.max(0.0) } else { 1.0 };
                // Rounded, so a half of an odd screen is the nearer whole pixel.
                #[allow(
                    clippy::cast_possible_truncation,
                    clippy::cast_sign_loss,
                    reason = "a screen's pixels times a share no less than zero, clamped below"
                )]
                let scaled = |side: u32| (side as f32 * scale).round().min(LARGEST as f32) as u32;
                UVec2::new(scaled(screen.x), scaled(screen.y))
            }
        };
        wanted.clamp(UVec2::ONE, UVec2::splat(LARGEST))
    }
}

/// A picture `size` pixels across and down for a camera to draw into and a material to show, as
/// `file` says it holds and is sampled. Its pixels are only on the GPU: nothing of it is read back.
pub fn picture(file: &RenderTextureFile, size: UVec2) -> Image {
    let format = if file.hdr { TextureFormat::Rgba16Float } else { TextureFormat::Rgba8UnormSrgb };
    let mut image = Image::new_uninit(
        Extent3d { width: size.x, height: size.y, depth_or_array_layers: 1 },
        TextureDimension::D2,
        format,
        RenderAssetUsages::RENDER_WORLD,
    );
    image.texture_descriptor.usage = TextureUsages::RENDER_ATTACHMENT
        | TextureUsages::TEXTURE_BINDING
        | TextureUsages::COPY_SRC
        | TextureUsages::COPY_DST;
    image.sampler = match file.filter {
        RenderTextureFilter::Linear => ImageSampler::linear(),
        RenderTextureFilter::Nearest => ImageSampler::nearest(),
    };
    image
}

/// What a camera draws into in place of the screen: the render texture a file names. See the
/// module's notes.
#[derive(Component, Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Component, Default, Clone)]
pub struct TargetTexture {
    /// The render texture, by its file's identity: its first eight bytes and its last, as C#'s
    /// `PrefabRef` holds one. Both zero for none, the screen.
    #[reflect(@AssetRef("rendertexture"))]
    #[reflect(@Tooltip("The render texture it draws into, in place of the screen."))]
    pub texture: [u64; 2],
}

/// The picture a camera draws into in place of the screen: its [`TargetTexture`]'s, or one a
/// game's code gave it. The engine's, and never kept by a scene.
#[derive(Component, Clone, Debug, PartialEq)]
pub struct DrawsInto(pub Handle<Image>);

/// A camera a game's code pointed at its picture: its [`DrawsInto`] is the code's, which its Target
/// Texture neither gives nor takes away until the code points it at the screen again.
#[derive(Component, Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct AimedByCode;

/// The render textures the cameras' [`TargetTexture`]s name, by their files' identities: those
/// asked for and not read yet, which the asset registry reads at its next tick; those read; and
/// those no file is. And each picture sized by the screen, with what its file says.
#[derive(Resource, Default)]
pub struct TargetTextures {
    wanted: HashSet<[u8; 16]>,
    landed: HashMap<[u8; 16], Handle<Image>>,
    unknown: HashSet<[u8; 16]>,
    /// By the picture's identity alone, so a picture let go of is not kept: what is gone is passed
    /// over and forgotten.
    screen_sized: HashMap<AssetId<Image>, RenderTextureFile>,
}

impl TargetTextures {
    /// The files asked for since the last tick, taken.
    pub(crate) fn take_wanted(&mut self) -> Vec<[u8; 16]> {
        self.wanted.drain().collect()
    }

    /// Says the render texture of `file` is read, as `handle`.
    pub(crate) fn landed(&mut self, file: [u8; 16], handle: Handle<Image>) {
        self.unknown.remove(&file);
        self.landed.insert(file, handle);
    }

    /// Says `file` names no render texture that can be read, so it is not asked for again until
    /// it is reloaded.
    pub(crate) fn unknown(&mut self, file: [u8; 16]) {
        self.unknown.insert(file);
    }

    /// Forgets that `file` could not be read, so a camera naming it asks again.
    pub(crate) fn forget_unknown(&mut self, file: [u8; 16]) {
        self.unknown.remove(&file);
    }

    /// Keeps `handle`'s picture the size `file` says on the screen as it changes, or no longer
    /// where it is a fixed size.
    pub(crate) fn size_by_screen(&mut self, handle: &Handle<Image>, file: RenderTextureFile) {
        if file.size == RenderTextureSize::Screen {
            self.screen_sized.insert(handle.id(), file);
        } else {
            self.screen_sized.remove(&handle.id());
        }
    }
}

/// Registers [`TargetTexture`], and points each camera that draws into a picture at it, before Bevy
/// works out its cameras' targets.
pub(crate) fn install(app: &mut App) {
    app.register_type::<TargetTexture>();
    app.init_resource::<TargetTextures>();
    app.add_systems(
        PostUpdate,
        (aim, draw_into, fit_to_screen.before(AssetEventSystems))
            .chain()
            // Before what readies the animators, which takes the world as it settles their clips.
            .before(crate::animation::AnimatorsPrepared)
            .before(CameraUpdateSystems),
    );
}

/// The cameras a [`TargetTexture`] aims: those the game's code has not pointed itself.
type AimedByFile = (With<Camera>, Without<AimedByCode>);

/// Gives each camera with a [`TargetTexture`] the picture its file names, once it is read, asking
/// for it where it is not; and takes it from one whose Target Texture names none, or is gone. A
/// camera the game's code pointed is the code's ([`AimedByCode`]).
fn aim(
    mut commands: Commands,
    mut textures: ResMut<TargetTextures>,
    cameras: Query<(Entity, &TargetTexture, Option<&DrawsInto>), AimedByFile>,
    mut removed: RemovedComponents<TargetTexture>,
    drawing: Query<(), (With<DrawsInto>, Without<AimedByCode>)>,
) {
    for (camera, target, drawn) in &cameras {
        if target.texture == [0, 0] {
            if drawn.is_some() {
                commands.entity(camera).remove::<DrawsInto>();
            }
            continue;
        }
        let file = crate::audio::file_of(target.texture);
        match textures.landed.get(&file) {
            Some(handle) => {
                if drawn.map(|drawn| &drawn.0) != Some(handle) {
                    commands.entity(camera).insert(DrawsInto(handle.clone()));
                }
            }
            None => {
                if !textures.unknown.contains(&file) {
                    textures.wanted.insert(file);
                }
            }
        }
    }
    for camera in removed.read() {
        if drawing.contains(camera)
            && let Ok(mut found) = commands.get_entity(camera)
        {
            found.remove::<DrawsInto>();
        }
    }
}

/// Points each camera that draws into a picture at it, and one that no longer does at the screen
/// again, its projection marked changed so Bevy works out its size for the new target.
fn draw_into(
    mut cameras: Query<(&DrawsInto, &mut RenderTarget, Option<&mut Projection>)>,
    mut stopped: RemovedComponents<DrawsInto>,
    mut targets: Query<(&mut RenderTarget, Option<&mut Projection>), Without<DrawsInto>>,
) {
    for (into, mut target, projection) in &mut cameras {
        let already = matches!(
            &*target,
            RenderTarget::Image(current) if current.handle == into.0 && current.scale_factor == 1.0
        );
        if already {
            continue;
        }
        *target =
            RenderTarget::Image(ImageRenderTarget { handle: into.0.clone(), scale_factor: 1.0 });
        if let Some(mut projection) = projection {
            projection.set_changed();
        }
    }
    // The screen again: the window, which the editor points at its Game view in turn.
    for camera in stopped.read() {
        if let Ok((mut target, projection)) = targets.get_mut(camera) {
            *target = RenderTarget::default();
            if let Some(mut projection) = projection {
                projection.set_changed();
            }
        }
    }
}

/// The size of the screen the game is shown on, in its pixels: the editor's Game view where there
/// is one, else the primary window; none where neither is known.
fn screen_size(world: &World) -> Option<UVec2> {
    if let Some(view) = world.get_resource::<crate::render::GameView>()
        && let Some(target) = view.target()
    {
        return world.get_resource::<Assets<Image>>()?.get(&target.handle).map(Image::size);
    }
    let mut windows = world.try_query_filtered::<&Window, With<PrimaryWindow>>()?;
    windows.iter(world).next().map(Window::physical_size)
}

/// Makes each picture sized by the screen again where the screen's size has changed; see the
/// module's notes.
fn fit_to_screen(world: &mut World) {
    let sized: Vec<(AssetId<Image>, RenderTextureFile)> =
        match world.get_resource::<TargetTextures>() {
            Some(textures) if !textures.screen_sized.is_empty() => {
                textures.screen_sized.iter().map(|(id, file)| (*id, *file)).collect()
            }
            _ => return,
        };
    let screen = screen_now(world);
    let mut gone = Vec::new();
    let Some(mut images) = world.get_resource_mut::<Assets<Image>>() else {
        return;
    };
    for (id, file) in sized {
        let wanted = file.size_on(screen);
        match images.get(id) {
            Some(made) if made.size() != wanted => {
                let _ = images.insert(id, picture(&file, wanted));
            }
            Some(_) => {}
            None => gone.push(id),
        }
    }
    let mut textures = world.resource_mut::<TargetTextures>();
    for id in gone {
        textures.screen_sized.remove(&id);
    }
}

/// The screen's size for a picture made now: as [`fit_to_screen`] finds it, or
/// [`UNKNOWN_SCREEN`].
pub(crate) fn screen_now(world: &World) -> UVec2 {
    screen_size(world).filter(|size| size.x > 0 && size.y > 0).unwrap_or(UNKNOWN_SCREEN)
}

#[cfg(test)]
mod tests;
