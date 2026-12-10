//! A render texture: a picture a camera draws into each frame, which a material, an interface's
//! image or a sprite shows as it shows any image - a monitor in the level, a minimap, a portrait.
//!
//! # A file of settings
//!
//! A `.rtex` file says how big the picture is - so many pixels across and down, or a share
//! of the screen - whether it holds HDR colors, whether it has mipmaps, and how it is sampled
//! ([`RenderTextureFile`]). Its pixels are never kept: the file names the picture, so a material
//! file and a camera in a scene name the same one by its identity, as they name an image, and a
//! build packs the settings alone. Loaded as an image is (`crate::asset`), it is a picture of that
//! size made to be drawn into, empty until a camera draws ([`picture`]).
//!
//! # A camera's Target Texture
//!
//! A camera with a [`TargetTexture`] draws into the picture its file names rather than the screen,
//! from the frame the file is read, while the editor edits as well as while the game plays; until
//! then it draws nothing. A game's code points a camera at a picture made at runtime, with no
//! file, instead ([`DrawsInto`] alone). Either way the camera draws into a picture, which leaves
//! it out of what draws the screen: the editor's Game view does not take it (`crate::render`), an
//! interface that names no camera is drawn by another (`crate::ui::document`), and sound is not
//! heard from it (`crate::audio`). A document on the camera itself is drawn into its picture.
//!
//! # At every frame, or when asked
//!
//! A camera draws into its picture at every frame unless its Target Texture, or the code that
//! pointed it, says otherwise. Then it draws when it is given the picture, when the picture is
//! made again, when an editor plays the game or stops it, and when the game's code asks
//! ([`redraw`]), and the picture keeps what it drew between. Bevy compiles what it draws with off the frame on most platforms, and leaves out what
//! is not compiled yet, so such a camera draws until it has drawn the picture [`WHOLE_AFTER`]
//! frames running with nothing compiling. Between, the render world leaves it out as Bevy leaves
//! out a camera that is not active (`rendering`), so its Is Active, which a person sets, is left
//! as it is.
//!
//! # With mipmaps
//!
//! A camera cannot draw into a texture with more than one level, as Bevy makes its target a view
//! of the whole texture and a render attachment is one level of one layer. So a picture with
//! mipmaps has a [`twin`] of one level that its cameras draw into, which is copied into the
//! picture's first level once drawn, and Bevy's downsampler makes the other levels from it, in the
//! camera's turn, as a UI panel's picture is filled (`crate::ui::panel`). Both are 16 bits a
//! channel, which the downsampler writes. A Video Player, which makes its own view, draws into the
//! first level itself (`crate::video`). Where the device cannot run the downsampler, the picture is
//! made without mipmaps.
//!
//! # Seen by its own camera
//!
//! A camera that sees something showing its own picture sees the picture as it last drew it, a
//! frame behind, as a mirror facing a mirror. Bevy draws a camera's scene into textures of its own
//! and writes the camera's target only as it finishes (bevy_core_pipeline 0.20.1,
//! `src/upscaling/node.rs:63`), so the picture is read and written in different passes, which the
//! GPU allows.
//!
//! # A share of the screen
//!
//! A picture sized by the screen is made again as the screen changes size: the window in a game,
//! the Game view in the editor ([`fit_to_screen`]). Until the screen's size is known it is
//! [`UNKNOWN_SCREEN`]. A picture made again is a new texture, so every material showing it is
//! bound to it again ([`remake`]).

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
use bevy_render::renderer::RenderDevice;
use bevy_window::{PrimaryWindow, Window};
use serde::{Deserialize, Serialize};

use crate::error::{AbyssError, AbyssResult};
use crate::hint::{AssetRef, Tooltip};

mod rendering;

/// The extension of a render texture's file, without its dot.
pub const EXTENSION: &str = "rtex";

/// The longest side a render texture is made with, in pixels: what every GPU the engine runs on
/// draws into (wgpu's default `max_texture_dimension_2d`).
pub const LARGEST: u32 = 8192;

/// The screen a picture sized by the screen is made for until the screen's size is known: a world
/// with no window, or before the Game view has a size.
pub const UNKNOWN_SCREEN: UVec2 = UVec2::new(1280, 720);

/// How many frames running a camera that draws only when asked draws its picture with nothing
/// compiling before the picture is whole: one for what it shows to be seen, one for its materials
/// to reach the GPU and one to draw them, as `crate::prepare` waits for a batch.
pub const WHOLE_AFTER: u32 = 3;

/// The format of a picture with mipmaps and of its twin, whatever HDR says: one Bevy's downsampler
/// writes (bevy_core_pipeline 0.20.1, `src/mip_generation/mod.rs:192-218`), in which an sRGB
/// format is not.
const MIPPED_FORMAT: TextureFormat = TextureFormat::Rgba16Float;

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
    /// Whether it has mipmaps, made again from each picture its cameras draw, so it is smooth
    /// rather than grainy where it is shown small or far away; 16 bits a channel then.
    pub mipmaps: bool,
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
            mipmaps: false,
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
/// With mipmaps it has every level down to a pixel, and a camera fills it from its [`twin`].
pub fn picture(file: &RenderTextureFile, size: UVec2) -> Image {
    let format = if file.mipmaps {
        MIPPED_FORMAT
    } else if file.hdr {
        TextureFormat::Rgba16Float
    } else {
        TextureFormat::Rgba8UnormSrgb
    };
    let mut image = Image::new_uninit(
        Extent3d { width: size.x, height: size.y, depth_or_array_layers: 1 },
        TextureDimension::D2,
        format,
        RenderAssetUsages::RENDER_WORLD,
    );
    if file.mipmaps {
        image.texture_descriptor.mip_level_count = size.max_element().max(1).ilog2() + 1;
        // Its first level copied or drawn into, and the downsampler's writes into the rest.
        image.texture_descriptor.usage = TextureUsages::RENDER_ATTACHMENT
            | TextureUsages::TEXTURE_BINDING
            | TextureUsages::STORAGE_BINDING
            | TextureUsages::COPY_SRC
            | TextureUsages::COPY_DST;
    } else {
        image.texture_descriptor.usage = TextureUsages::RENDER_ATTACHMENT
            | TextureUsages::TEXTURE_BINDING
            | TextureUsages::COPY_SRC
            | TextureUsages::COPY_DST;
    }
    image.sampler = match file.filter {
        RenderTextureFilter::Linear => ImageSampler::linear(),
        RenderTextureFilter::Nearest => ImageSampler::nearest(),
    };
    image
}

/// What a camera draws into for a picture with mipmaps `size` pixels, which it cannot draw into
/// itself: one level, copied into the picture's first once drawn. See the module's notes.
pub fn twin(size: UVec2) -> Image {
    let mut image = Image::new_uninit(
        Extent3d { width: size.x, height: size.y, depth_or_array_layers: 1 },
        TextureDimension::D2,
        MIPPED_FORMAT,
        RenderAssetUsages::RENDER_WORLD,
    );
    image.texture_descriptor.usage =
        TextureUsages::RENDER_ATTACHMENT | TextureUsages::TEXTURE_BINDING | TextureUsages::COPY_SRC;
    image
}

/// What a camera draws into in place of the screen: the render texture a file names. See the
/// module's notes.
#[derive(Component, Reflect, Clone, Copy, Debug, PartialEq, Eq)]
#[reflect(Component, Default, Clone)]
pub struct TargetTexture {
    /// The render texture, by its file's identity: its first eight bytes and its last, as C#'s
    /// `PrefabRef` holds one. Both zero for none, the screen.
    #[reflect(@AssetRef("rendertexture"))]
    #[reflect(@Tooltip("The render texture it draws into, in place of the screen."))]
    pub texture: [u64; 2],
    /// Whether it draws at every frame; otherwise when it is given its picture, when the picture
    /// is made again, when an editor plays the game or stops it and when the game's code asks,
    /// keeping the picture between.
    #[reflect(@Tooltip("Draws at every frame. Off, it draws once it has its picture, and again when code asks, and keeps the picture between."))]
    pub every_frame: bool,
}

impl Default for TargetTexture {
    fn default() -> Self {
        Self { texture: [0, 0], every_frame: true }
    }
}

/// The picture a camera draws into in place of the screen: its [`TargetTexture`]'s, or one a
/// game's code gave it. The engine's, and never kept by a scene.
#[derive(Component, Clone, Debug, PartialEq)]
pub struct DrawsInto(pub Handle<Image>);

/// A camera a game's code pointed at its picture: its [`DrawsInto`] is the code's, which its Target
/// Texture neither gives nor takes away until the code points it at the screen again.
#[derive(Component, Clone, Copy, Debug, PartialEq, Eq)]
pub struct AimedByCode {
    /// Whether it draws at every frame, as [`TargetTexture::every_frame`] says for a file's.
    pub every_frame: bool,
}

/// When a camera drawing into a picture draws: the engine's, worked out from its Target Texture or
/// the code that pointed it, and carried to the render world, which leaves the camera out between.
#[derive(Component, Clone, Copy, Debug, PartialEq, Eq)]
pub enum DrawWhen {
    /// Not at all: its Target Texture names a picture not made yet, or one that cannot be.
    Never,
    /// At every frame.
    EveryFrame,
    /// Until its picture is whole, for the ask numbered so; then not until it is asked again.
    Asked(u32),
}

/// A camera drawing into a picture with mipmaps, carried to the render world: the twin it draws
/// into, the picture the twin is copied into, and the phase the picture's mipmaps are made in, the
/// camera's own.
#[derive(Component, Clone, Debug, PartialEq, bevy_render::extract_component::ExtractComponent)]
#[extract_app(bevy_render::RenderApp)]
pub struct Mipmapped {
    /// The twin the camera draws into.
    pub drawn: Handle<Image>,
    /// The picture with mipmaps.
    pub picture: Handle<Image>,
    /// The mipmap phase the picture is made in.
    pub phase: u32,
}

/// The render textures the cameras' [`TargetTexture`]s name, by their files' identities: those
/// asked for and not read yet, which the asset registry reads at its next tick; those read; and
/// those no file is. And the pictures made, each by its own identity, so one let go of is not kept:
/// what is gone is passed over and forgotten.
#[derive(Resource, Default)]
pub struct TargetTextures {
    wanted: HashSet<[u8; 16]>,
    landed: HashMap<[u8; 16], Handle<Image>>,
    unknown: HashSet<[u8; 16]>,
    /// Each picture sized by the screen, with what its file says.
    screen_sized: HashMap<AssetId<Image>, RenderTextureFile>,
    /// The twin of each picture with mipmaps, which its cameras draw into.
    twins: HashMap<AssetId<Image>, Handle<Image>>,
    /// The pictures made again since the cameras were last paced, which a camera drawing only when
    /// asked draws again.
    remade: HashSet<AssetId<Image>>,
    /// The last ask given, so each is told from the one before; see [`DrawWhen::Asked`].
    asks: u32,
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

    /// The picture of the render texture `file` names, for what draws into it other than a
    /// camera, such as a video; asked for where it is not read yet, and none until it is, or where
    /// no render texture that can be read is the file.
    #[cfg(feature = "video")]
    pub(crate) fn picture_named(&mut self, file: [u8; 16]) -> Option<Handle<Image>> {
        if let Some(handle) = self.landed.get(&file) {
            return Some(handle.clone());
        }
        if !self.unknown.contains(&file) {
            self.wanted.insert(file);
        }
        None
    }

    /// Says the picture `id` was made as `file` says, with `twin` where it has mipmaps: kept the
    /// size the file says on the screen as it changes, drawn into by way of its twin, and drawn
    /// again by a camera drawing only when asked.
    fn made(&mut self, id: AssetId<Image>, file: RenderTextureFile, twin: Option<Handle<Image>>) {
        if file.size == RenderTextureSize::Screen {
            self.screen_sized.insert(id, file);
        } else {
            self.screen_sized.remove(&id);
        }
        match twin {
            Some(twin) => self.twins.insert(id, twin),
            None => self.twins.remove(&id),
        };
        self.remade.insert(id);
    }

    /// A new ask, told from every one before.
    fn ask(&mut self) -> u32 {
        self.asks = self.asks.wrapping_add(1);
        self.asks
    }
}

/// What `file` makes on this device at `size`: with no mipmaps where there is no level below the
/// first, or where the device cannot run Bevy's downsampler, a compute shader writing storage
/// textures, which WebGL2 allows none of. A world with no renderer makes them as asked.
fn as_drawn(world: &World, file: RenderTextureFile, size: UVec2) -> RenderTextureFile {
    let downsamples = world.get_resource::<RenderDevice>().is_none_or(|device| {
        let limits = device.limits();
        limits.max_storage_textures_per_shader_stage > 0
            && limits.max_compute_invocations_per_workgroup > 0
    });
    RenderTextureFile { mipmaps: file.mipmaps && downsamples && size.max_element() > 1, ..file }
}

/// Makes the picture `file` says, for the screen as it is now, with its twin where it has
/// mipmaps, and keeps it the size the file says on the screen as it changes.
///
/// # Errors
///
/// [`AbyssError::AssetsNotEnabled`] with no images in the world.
pub(crate) fn make(world: &mut World, file: RenderTextureFile) -> AbyssResult<Handle<Image>> {
    let size = file.size_on(screen_now(world));
    let drawn = as_drawn(world, file, size);
    let mut images =
        world.get_resource_mut::<Assets<Image>>().ok_or(AbyssError::AssetsNotEnabled)?;
    let handle = images.add(picture(&drawn, size));
    let made_twin = drawn.mipmaps.then(|| images.add(twin(size)));
    if let Some(mut textures) = world.get_resource_mut::<TargetTextures>() {
        textures.made(handle.id(), file, made_twin);
    }
    Ok(handle)
}

/// Makes the picture `id` again in place as `file` says, for the screen as it is now, with a new
/// twin where it has mipmaps, and binds every material showing it to it again: a material keeps
/// the texture it was bound to until it changes, and a picture made again is a new texture
/// (`crate::asset::rebind_users`).
///
/// # Errors
///
/// [`AbyssError::AssetsNotEnabled`] with no images in the world.
pub(crate) fn remake(
    world: &mut World,
    id: AssetId<Image>,
    file: RenderTextureFile,
) -> AbyssResult<()> {
    let size = file.size_on(screen_now(world));
    let drawn = as_drawn(world, file, size);
    let mut images =
        world.get_resource_mut::<Assets<Image>>().ok_or(AbyssError::AssetsNotEnabled)?;
    let _ = images.insert(id, picture(&drawn, size));
    let made_twin = drawn.mipmaps.then(|| images.add(twin(size)));
    if let Some(mut textures) = world.get_resource_mut::<TargetTextures>() {
        textures.made(id, file, made_twin);
    }
    crate::asset::rebind_users(world, id);
    Ok(())
}

/// Has the camera `camera`, drawing into its picture only when asked, draw it again from the next
/// frame until it is whole. A camera drawing at every frame, or into the screen, draws as it did.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for no entity, and [`AbyssError::InvalidImage`] for an entity
/// that is no camera.
pub fn redraw(world: &mut World, camera: Entity) -> AbyssResult<()> {
    let found =
        world.get_entity(camera).map_err(|_| AbyssError::EntityNotFound(camera.to_bits()))?;
    if !found.contains::<Camera>() {
        return Err(AbyssError::InvalidImage(format!(
            "entity {} is no camera, so it draws nothing again",
            camera.to_bits()
        )));
    }
    if !matches!(found.get::<DrawWhen>(), Some(DrawWhen::Asked(_))) {
        return Ok(());
    }
    let ask = world.get_resource_or_init::<TargetTextures>().ask();
    world.entity_mut(camera).insert(DrawWhen::Asked(ask));
    Ok(())
}

/// Registers [`TargetTexture`], and points each camera that draws into a picture at it, before Bevy
/// works out its cameras' targets.
pub(crate) fn install(app: &mut App) {
    app.register_type::<TargetTexture>();
    app.init_resource::<TargetTextures>();
    app.add_systems(
        PostUpdate,
        (aim, fit_to_screen.before(AssetEventSystems), draw_into, pace)
            .chain()
            // Before what readies the animators, which takes the world as it settles their clips.
            .before(crate::animation::AnimatorsPrepared)
            .before(CameraUpdateSystems)
            .in_set(Paced),
    );
}

/// Where the cameras drawing into pictures are pointed at them and paced: what points the game's
/// cameras at the screen runs after it, so it leaves them out from their first frame.
#[derive(SystemSet, Clone, Debug, PartialEq, Eq, Hash)]
pub(crate) struct Paced;

/// Carries the cameras drawing into pictures to the render world, which leaves out one that is not
/// to draw and fills a picture with mipmaps from its twin; see `rendering`.
pub(crate) fn install_rendering(app: &mut App) {
    app.add_plugins(bevy_render::extract_component::ExtractComponentPlugin::<Mipmapped>::default());
    rendering::install(app);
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

/// A camera drawing into a picture: which, where it draws, its projection, and what the render world
/// fills its picture by.
type DrawingInto = (
    Entity,
    &'static DrawsInto,
    &'static mut RenderTarget,
    Option<&'static mut Projection>,
    Option<&'static Mipmapped>,
);

/// Points each camera that draws into a picture at it, or at its twin where it has mipmaps, with
/// what the render world fills the picture from the twin by ([`Mipmapped`]); and one that no
/// longer draws into a picture at the screen again. Its projection is marked changed, so Bevy
/// works out its size for the new target.
fn draw_into(
    mut commands: Commands,
    textures: Res<TargetTextures>,
    mut cameras: Query<DrawingInto>,
    mut stopped: RemovedComponents<DrawsInto>,
    mut targets: Query<(&mut RenderTarget, Option<&mut Projection>), Without<DrawsInto>>,
) {
    for (camera, into, mut target, projection, mipmapped) in &mut cameras {
        let twin = textures.twins.get(&into.0.id());
        let wanted = twin.map(|twin| Mipmapped {
            drawn: twin.clone(),
            picture: into.0.clone(),
            phase: camera.index_u32(),
        });
        if mipmapped != wanted.as_ref() {
            match wanted {
                Some(wanted) => {
                    commands.entity(camera).insert(wanted);
                }
                None => {
                    commands.entity(camera).remove::<Mipmapped>();
                }
            }
        }
        let drawn = twin.unwrap_or(&into.0);
        let already = matches!(
            &*target,
            RenderTarget::Image(current) if current.handle == *drawn && current.scale_factor == 1.0
        );
        if already {
            continue;
        }
        *target =
            RenderTarget::Image(ImageRenderTarget { handle: drawn.clone(), scale_factor: 1.0 });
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
            commands.entity(camera).remove::<Mipmapped>();
        }
    }
}

/// A camera that may draw into a picture: its Target Texture, its picture, the code that pointed it,
/// and when it draws now.
type Paceable = (
    Entity,
    Option<&'static TargetTexture>,
    Option<Ref<'static, DrawsInto>>,
    Option<&'static AimedByCode>,
    Option<&'static DrawWhen>,
);

/// Works out when each camera drawing into a picture draws ([`DrawWhen`]): never while its
/// Target Texture's picture is not made, at every frame, or for an ask, a new one when it is given
/// a picture, when its picture is made again, and when an editor plays the game or stops it.
///
/// **Play and Stop**, as the camera drew its picture while the scene was edited, and a game playing
/// it would otherwise start with that, never drawing what its start puts before the camera, as a
/// game on its own draws as its scene loads; and Stop would leave what the game last drew in edit
/// mode. Pausing and going on are not either.
fn pace(
    mut commands: Commands,
    mut textures: ResMut<TargetTextures>,
    play: Option<Res<crate::game::GamePlay>>,
    mut was_editing: Local<Option<bool>>,
    cameras: Query<Paceable, With<Camera>>,
) {
    let remade = std::mem::take(&mut textures.remade);
    let editing = play.is_some_and(|play| play.mode() == crate::game::GameMode::Editing);
    let played_or_stopped = was_editing.replace(editing).is_some_and(|was| was != editing);
    for (camera, target, into, code, now) in &cameras {
        let every_frame = code.map_or_else(
            || target.is_none_or(|target| target.every_frame),
            |code| code.every_frame,
        );
        let wanted = match into {
            Some(_) if every_frame => Some(DrawWhen::EveryFrame),
            Some(into) => match now {
                Some(&DrawWhen::Asked(ask))
                    if !played_or_stopped
                        && !into.is_changed()
                        && !remade.contains(&into.0.id()) =>
                {
                    Some(DrawWhen::Asked(ask))
                }
                _ => Some(DrawWhen::Asked(textures.ask())),
            },
            None if target.is_some_and(|target| target.texture != [0, 0]) => Some(DrawWhen::Never),
            None => None,
        };
        if wanted.as_ref() != now {
            match wanted {
                Some(when) => {
                    commands.entity(camera).insert(when);
                }
                None => {
                    commands.entity(camera).remove::<DrawWhen>();
                }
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

/// Makes each picture sized by the screen again where the screen's size has changed, see the
/// module's notes; and forgets the pictures let go of, with their twins.
fn fit_to_screen(world: &mut World) {
    let Some(textures) = world.get_resource::<TargetTextures>() else {
        return;
    };
    if textures.screen_sized.is_empty() && textures.twins.is_empty() {
        return;
    }
    let sized: Vec<(AssetId<Image>, RenderTextureFile)> =
        textures.screen_sized.iter().map(|(id, file)| (*id, *file)).collect();
    let twinned: Vec<AssetId<Image>> = textures.twins.keys().copied().collect();
    let screen = screen_now(world);
    let Some(images) = world.get_resource::<Assets<Image>>() else {
        return;
    };
    let gone: Vec<AssetId<Image>> = sized
        .iter()
        .map(|(id, _)| *id)
        .chain(twinned)
        .filter(|id| images.get(*id).is_none())
        .collect();
    let resized: Vec<(AssetId<Image>, RenderTextureFile)> = sized
        .into_iter()
        .filter(|(id, file)| {
            images.get(*id).is_some_and(|made| made.size() != file.size_on(screen))
        })
        .collect();
    for (id, file) in resized {
        let _ = remake(world, id, file);
    }
    let mut textures = world.resource_mut::<TargetTextures>();
    for id in gone {
        textures.screen_sized.remove(&id);
        textures.twins.remove(&id);
        textures.remade.remove(&id);
    }
}

/// The screen's size for a picture made now: as [`fit_to_screen`] finds it, or
/// [`UNKNOWN_SCREEN`].
pub(crate) fn screen_now(world: &World) -> UVec2 {
    screen_size(world).filter(|size| size.x > 0 && size.y > 0).unwrap_or(UNKNOWN_SCREEN)
}

#[cfg(test)]
mod tests;
