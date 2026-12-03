//! Triangles over the scene: textured, clipped to a rectangle, drawn in submission order.
//!
//! A frame of drawing arrives as three spans: [`PaintVertex`]es, indices into them, and
//! [`PaintBatch`]es naming a run of indices, one texture and one clip rectangle. There are no
//! controls, layout or interaction: what crosses is what any immediate-mode library produces, so
//! the engine knows nothing of Dear ImGui, and another library, a game overlay or a debug view
//! could draw through here unchanged. A panel with two hundred controls is one call with three
//! spans, already batched, so the boundary cost is constant, as for input, commands and chunks.
//!
//! # Clipping on the CPU
//!
//! A scissor rectangle per batch would need a custom render node inside `bevy_render`, maintained
//! against every Bevy release. Clipping the geometry is exact for axis-aligned rectangles, costs a
//! few microseconds a frame and needs no render-graph code, so [`plan`] clips each triangle against
//! its batch's rectangle with Sutherland-Hodgman, interpolating texture coordinates and color. A
//! render node could replace it later without changing what crosses.
//!
//! # Submission order
//!
//! An immediate-mode interface is a painter's algorithm. Batches sharing a texture merge into one
//! mesh, where index order is draw order, and each run gets an entity slightly nearer the camera
//! than the last, so Bevy's back-to-front transparency sort reproduces submission order. A frame
//! with one texture is one mesh and one draw call.
//!
//! # Color
//!
//! [`PaintVertex::color`] is four bytes, red first, as immediate-mode libraries pack it and people
//! write it. Bevy's shaders take vertex color as linear, so it goes through
//! [`Srgba::gamma_function`]; without that an interface is visibly too dark and no theme can fix
//! it.

use std::collections::HashMap;

use bevy_asset::{Assets, Handle, RenderAssetUsages};
use bevy_camera::visibility::{NoFrustumCulling, RenderLayers, Visibility};
use bevy_camera::{Camera, Camera3d, ClearColorConfig, OrthographicProjection, Projection};
use bevy_color::Srgba;
use bevy_ecs::entity::Entity;
use bevy_ecs::prelude::Component;
use bevy_ecs::world::World;
use bevy_image::Image;
use bevy_material::AlphaMode;
use bevy_mesh::{Indices, Mesh, Mesh3d, PrimitiveTopology, VertexAttributeValues};
use bevy_pbr::{MeshMaterial3d, StandardMaterial};
use bevy_render::render_resource::{Extent3d, TextureDimension, TextureFormat, TextureUsages};
use bevy_transform::components::Transform;

use crate::error::{AbyssError, AbyssResult};

/// The render layer painted geometry lives on; see [`crate::render_layers::PAINT`].
///
/// Its own: two cameras on one layer would each draw the other's meshes, and painting has a camera
/// of its own that composites over everything the game draws.
pub const PAINT_RENDER_LAYER: usize = crate::render_layers::PAINT;

/// The surface painting lays itself out against when there is no window.
const NOMINAL_SURFACE: (f32, f32) = (1280.0, 720.0);

/// The texture id that always exists: a single white pixel.
///
/// Created by [`enable`] so that a caller drawing untextured triangles has something to name.
/// Every batch names a texture - an unknown id is refused rather than guessed at - and this is
/// what makes that rule cost nothing.
pub const WHITE_TEXTURE: u32 = 0;

/// How far apart successive runs sit along the camera's axis.
///
/// Small enough that a few hundred of them stay inside the orthographic near and far planes, and
/// large enough that the depth sort can tell two apart.
const RUN_DEPTH: f32 = 0.001;

/// The texture id a pooled layer holds when it is not drawing anything this frame.
///
/// Not a valid texture id: ids are handed out by the caller and [`WHITE_TEXTURE`] is zero, so the
/// top of the range is the one value that cannot collide with one.
const NOTHING: u32 = u32::MAX;

/// Marks an entity carrying painted geometry.
///
/// It is a `Mesh3d` like any other, which would otherwise make it indistinguishable from the
/// game's geometry to anything counting what was drawn. See [`crate::render::visible_count`].
#[derive(Component, Debug, Clone, Copy, Default)]
pub struct PaintSurface;

/// One vertex of a painted frame.
///
/// `#[repr(C)]`, 20 bytes, and mirrored in C#. Position and texture coordinate are what they
/// always are; the color is four bytes with red in the least significant one.
///
/// **Positions are in logical pixels from the top left of the surface**, not in clip space. That
/// is the space every immediate-mode library lays out in and the space a clip rectangle is
/// written in, so converting earlier would mean converting the rectangles too and comparing
/// numbers in a space neither side thinks in.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct PaintVertex {
    /// Horizontal position, in logical pixels from the left of the surface.
    pub x: f32,
    /// Vertical position, in logical pixels from the top of the surface.
    pub y: f32,
    /// Horizontal texture coordinate, zero at the left of the texture.
    pub u: f32,
    /// Vertical texture coordinate, zero at the top of the texture - which is the way round Bevy
    /// reads a UV map as well, so nothing needs flipping.
    pub v: f32,
    /// Red, green, blue and alpha, one byte each, least significant byte first.
    pub color: u32,
}

/// A run of indices drawn with one texture, clipped to one rectangle.
///
/// `#[repr(C)]`, 32 bytes, and mirrored in C#. The clip rectangle is in the same logical pixels
/// [`PaintVertex`] positions are.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct PaintBatch {
    /// Left edge of the clip rectangle.
    pub clip_min_x: f32,
    /// Top edge of the clip rectangle.
    pub clip_min_y: f32,
    /// Right edge of the clip rectangle.
    pub clip_max_x: f32,
    /// Bottom edge of the clip rectangle.
    pub clip_max_y: f32,
    /// Where this batch's indices start.
    pub index_offset: u32,
    /// How many indices it uses. A multiple of three.
    pub index_count: u32,
    /// Which texture to draw it with. [`WHITE_TEXTURE`] for none.
    pub texture: u32,
    /// Always zero. Present so the struct has no implicit tail padding to disagree about.
    pub reserved: u32,
}

/// A run of batches that share a texture, flattened into the buffers one mesh wants.
///
/// The output of [`plan`], and the reason the interesting half of this module needs no world: a
/// frame of drawing goes in and vertex buffers come out, with every clip rectangle already
/// resolved. Whether those buffers then reach a GPU is somebody else's problem.
#[derive(Debug, Default, PartialEq)]
pub struct PaintRun {
    /// The texture every triangle in this run is drawn with.
    pub texture: u32,
    /// Clip-space positions.
    pub positions: Vec<[f32; 3]>,
    /// Face normals, all facing the camera. Present because the mesh layout has them.
    pub normals: Vec<[f32; 3]>,
    /// Texture coordinates.
    pub uvs: Vec<[f32; 2]>,
    /// Linear vertex colors.
    pub colors: Vec<[f32; 4]>,
    /// Triangle indices, in draw order.
    pub indices: Vec<u32>,
}

impl PaintRun {
    /// How many triangles this run draws.
    pub fn triangles(&self) -> u32 {
        (self.indices.len() / 3) as u32
    }
}

/// One vertex while it is being clipped.
///
/// Separate from [`PaintVertex`] because clipping interpolates color, and interpolating four
/// bytes would quantize every cut edge. The conversion happens once on the way in.
#[derive(Debug, Clone, Copy)]
struct Corner {
    x: f32,
    y: f32,
    u: f32,
    v: f32,
    color: [f32; 4],
}

impl Corner {
    fn of(vertex: &PaintVertex) -> Self {
        let packed = vertex.color;
        let channel = |shift: u32| ((packed >> shift) & 0xff) as f32 / 255.0;

        Self {
            x: vertex.x,
            y: vertex.y,
            u: vertex.u,
            v: vertex.v,
            // Alpha stays as it was written: coverage is not a color and has no transfer
            // function. Only the three color channels go through one.
            color: [
                Srgba::gamma_function(channel(0)),
                Srgba::gamma_function(channel(8)),
                Srgba::gamma_function(channel(16)),
                channel(24),
            ],
        }
    }

    /// The point `fraction` of the way from this corner to `other`.
    fn towards(&self, other: &Self, fraction: f32) -> Self {
        let mix = |a: f32, b: f32| a + (b - a) * fraction;

        Self {
            x: mix(self.x, other.x),
            y: mix(self.y, other.y),
            u: mix(self.u, other.u),
            v: mix(self.v, other.v),
            color: [
                mix(self.color[0], other.color[0]),
                mix(self.color[1], other.color[1]),
                mix(self.color[2], other.color[2]),
                mix(self.color[3], other.color[3]),
            ],
        }
    }
}

/// Clips `input` to one half-plane, writing the result into `output`.
///
/// Sutherland-Hodgman: walk the edges, keep the corners that are inside, and add a corner wherever
/// an edge crosses the boundary. A convex polygon stays convex and stays a single polygon, which
/// is why four passes of this clip a triangle to a rectangle exactly.
fn clip_half_plane(
    input: &[Corner],
    output: &mut Vec<Corner>,
    vertical: bool,
    limit: f32,
    keep_above: bool,
) {
    output.clear();

    if input.is_empty() {
        return;
    }

    let coordinate = |corner: &Corner| if vertical { corner.y } else { corner.x };
    let inside = |corner: &Corner| {
        if keep_above { coordinate(corner) >= limit } else { coordinate(corner) <= limit }
    };

    for index in 0..input.len() {
        let current = &input[index];
        let previous = &input[(index + input.len() - 1) % input.len()];

        if inside(current) != inside(previous) {
            let from = coordinate(previous);
            let span = coordinate(current) - from;

            // A zero span means both ends sit exactly on the boundary, and then they cannot be on
            // opposite sides of it - but floating point is floating point, and dividing by it here
            // would put a NaN in a vertex buffer.
            let fraction = if span == 0.0 { 0.0 } else { (limit - from) / span };
            output.push(previous.towards(current, fraction));
        }

        if inside(current) {
            output.push(*current);
        }
    }
}

/// Turns a frame of drawing into the runs of geometry that will be handed to meshes.
///
/// Pure: no world, no device, no window. Everything interesting about this module is in here, and
/// that is deliberate - see the module docs.
///
/// # Errors
///
/// [`AbyssError::InvalidPaintFrame`] if a batch names indices the frame does not have, an index
/// names a vertex the frame does not have, or a batch's index count is not a whole number of
/// triangles. A frame that is merely empty is not an error and produces no runs.
pub fn plan(
    vertices: &[PaintVertex],
    indices: &[u32],
    batches: &[PaintBatch],
    surface: (f32, f32),
) -> AbyssResult<Vec<PaintRun>> {
    let (width, height) = surface;
    if width <= 0.0 || height <= 0.0 {
        return Err(AbyssError::InvalidPaintFrame(format!(
            "the surface is {width} by {height}, which has no pixels to draw into"
        )));
    }

    let mut runs: Vec<PaintRun> = Vec::new();
    let mut polygon: Vec<Corner> = Vec::new();
    let mut scratch: Vec<Corner> = Vec::new();

    for (position, batch) in batches.iter().enumerate() {
        check(batch, position, vertices.len(), indices)?;

        // An empty or inverted rectangle means "nothing of this is visible", which is a thing an
        // interface says all the time - a collapsed panel, a row scrolled out of its list. It is
        // not a malformed frame.
        if batch.clip_max_x <= batch.clip_min_x || batch.clip_max_y <= batch.clip_min_y {
            continue;
        }

        let run = match runs.last_mut() {
            // Consecutive batches sharing a texture merge, because within one mesh index order is
            // draw order, so merging them costs nothing and saves a draw call.
            Some(last) if last.texture == batch.texture => last,
            _ => {
                runs.push(PaintRun { texture: batch.texture, ..Default::default() });
                runs.last_mut().expect("a run was just pushed")
            }
        };

        let start = batch.index_offset as usize;
        let end = start + batch.index_count as usize;

        for triangle in indices[start..end].as_chunks::<3>().0 {
            polygon.clear();
            polygon.extend(triangle.iter().map(|index| Corner::of(&vertices[*index as usize])));

            for (vertical, limit, keep_above) in [
                (false, batch.clip_min_x, true),
                (false, batch.clip_max_x, false),
                (true, batch.clip_min_y, true),
                (true, batch.clip_max_y, false),
            ] {
                clip_half_plane(&polygon, &mut scratch, vertical, limit, keep_above);
                core::mem::swap(&mut polygon, &mut scratch);

                if polygon.is_empty() {
                    break;
                }
            }

            if polygon.len() < 3 {
                continue;
            }

            let base = run.positions.len() as u32;

            for corner in &polygon {
                run.positions.push([
                    corner.x / width * 2.0 - 1.0,
                    1.0 - corner.y / height * 2.0,
                    0.0,
                ]);
                run.normals.push([0.0, 0.0, 1.0]);
                run.uvs.push([corner.u, corner.v]);
                run.colors.push(corner.color);
            }

            // A fan, because the result of clipping a triangle to a rectangle is convex and has
            // between three and seven corners.
            for corner in 1..polygon.len() as u32 - 1 {
                run.indices.extend_from_slice(&[base, base + corner, base + corner + 1]);
            }
        }
    }

    // A batch can clip everything it had away, which leaves a run naming a texture and drawing
    // nothing. Dropping it here is what keeps the number of entities equal to the number of draw
    // calls rather than to the number of textures that were mentioned.
    runs.retain(|run| !run.indices.is_empty());

    Ok(runs)
}

/// Refuses a batch that does not describe itself consistently.
///
/// Every index is checked against the vertex count here, once, rather than trusted at the point of
/// use: one past the end would be an out-of-bounds read on a buffer the managed side filled.
fn check(batch: &PaintBatch, position: usize, vertices: usize, indices: &[u32]) -> AbyssResult<()> {
    if !batch.index_count.is_multiple_of(3) {
        return Err(AbyssError::InvalidPaintFrame(format!(
            "batch {position} covers {} indices, which is not a whole number of triangles",
            batch.index_count
        )));
    }

    let start = batch.index_offset as usize;
    let end = start.saturating_add(batch.index_count as usize);

    if end > indices.len() {
        return Err(AbyssError::InvalidPaintFrame(format!(
            "batch {position} reaches index {end} of {}",
            indices.len()
        )));
    }

    if let Some(bad) = indices[start..end].iter().find(|index| **index as usize >= vertices) {
        return Err(AbyssError::InvalidPaintFrame(format!(
            "batch {position} uses vertex {bad} of {vertices}"
        )));
    }

    Ok(())
}

/// The first render layer a window besides the primary gets for its interface; see
/// [`crate::render_layers::FIRST_WINDOW`].
///
/// Each window's interface has to be on a layer no other window's camera looks at, or every window
/// would draw every other window's panels.
pub const FIRST_WINDOW_LAYER: usize = crate::render_layers::FIRST_WINDOW;

/// The cameras, textures and entity pools painted frames need.
///
/// Held by [`crate::AbyssWorld`] rather than as a Bevy resource for the same reason the asset
/// registry is: it holds strong handles to the meshes and images every frame draws with, and what
/// keeps those alive has to outlive any one frame.
///
/// # One surface per window, and one set of textures for all of them
///
/// A frame is drawn into a window by that window's camera from that window's pool of meshes, on a
/// render layer only that camera looks at - see [`attach`]. Textures and materials are shared: an
/// interface uses one font atlas whichever window a panel has been dragged into, and uploading it
/// once per window would be a copy of the same megabyte for every window somebody opens.
#[derive(Default)]
pub struct PaintRuntime {
    /// The primary window's surface, once [`enable`] has run.
    primary: Option<Surface>,
    /// Every other window's, by the window's entity.
    windows: HashMap<Entity, Surface>,
    textures: HashMap<u32, Handle<Image>>,
    materials: HashMap<u32, Handle<StandardMaterial>>,
    /// The window the engine's camera draws into, or `None` for the primary; see [`host_scene`].
    scene: Option<Entity>,
    /// Whether the engine's camera has been switched off, so draws into no window at all; see
    /// [`show_scene`]. The negative so that the default is a game that is drawn.
    scene_hidden: bool,
}

/// One window's camera and the pooled entities its interface is drawn into.
struct Surface {
    camera: Entity,
    render_layer: usize,
    layers: Vec<PaintLayer>,
    triangles: u32,
    /// What the window is cleared to while the game is not drawn in it. Unused for the primary,
    /// which is cleared to the world's own color.
    background: bevy_color::Color,
}

impl Surface {
    fn draw_calls(&self) -> u32 {
        self.layers.iter().filter(|layer| layer.texture != NOTHING).count() as u32
    }
}

/// One pooled entity, with the mesh a run is written into.
struct PaintLayer {
    entity: Entity,
    mesh: Handle<Mesh>,
    texture: u32,
}

impl PaintRuntime {
    /// Whether [`enable`] has run on this world.
    pub fn enabled(&self) -> bool {
        self.primary.is_some()
    }

    /// How many triangles the last frame submitted to the primary window drew.
    ///
    /// What reached a mesh, which is not what was submitted: a clip rectangle can remove triangles
    /// and can add them. Each window's own count is what [`submit_to`] returns.
    pub fn triangles(&self) -> u32 {
        self.primary.as_ref().map_or(0, |surface| surface.triangles)
    }

    /// How many draw calls the last frames needed, across every window.
    ///
    /// Across all of them because that is the cost: a panel dragged into a window of its own still
    /// costs a draw call, only in a different window.
    pub fn draw_calls(&self) -> u32 {
        self.primary.iter().chain(self.windows.values()).map(Surface::draw_calls).sum()
    }

    /// Whether a texture id has been set.
    pub fn has_texture(&self, id: u32) -> bool {
        self.textures.contains_key(&id)
    }

    /// The window the engine's camera draws into, or `None` for the primary.
    pub fn scene_window(&self) -> Option<Entity> {
        self.scene
    }

    /// Whether the game is drawn at all; see [`show_scene`].
    pub fn scene_shown(&self) -> bool {
        !self.scene_hidden
    }

    /// Whether the game is drawn into a window - `None` for the primary - so that its interface
    /// must not clear it.
    fn hosts(&self, window: Option<Entity>) -> bool {
        !self.scene_hidden && self.scene == window
    }
}

/// Installs the camera painted geometry is drawn by, and the white texture every caller can name.
///
/// Safe to call more than once; the second call returns the camera the first one made.
///
/// # Errors
///
/// [`AbyssError::AssetsNotEnabled`] if the asset collections are not installed, because there
/// would be nowhere to put a mesh or an image.
pub fn enable(world: &mut World, runtime: &mut PaintRuntime) -> AbyssResult<Entity> {
    if let Some(primary) = &runtime.primary {
        return Ok(primary.camera);
    }

    set_texture(world, runtime, WHITE_TEXTURE, 1, 1, &[0xff, 0xff, 0xff, 0xff])?;

    let clear =
        if runtime.hosts(None) { ClearColorConfig::None } else { ClearColorConfig::Default };
    let camera = spawn_camera(world, None, PAINT_RENDER_LAYER, clear);

    runtime.primary = Some(Surface {
        camera,
        render_layer: PAINT_RENDER_LAYER,
        layers: Vec::new(),
        triangles: 0,
        background: bevy_color::Color::BLACK,
    });

    Ok(camera)
}

/// The camera a window's interface is drawn by.
fn spawn_camera(
    world: &mut World,
    window: Option<Entity>,
    render_layer: usize,
    clear: ClearColorConfig,
) -> Entity {
    let target = match window {
        Some(window) => bevy_window::WindowRef::Entity(window),
        None => bevy_window::WindowRef::Primary,
    };

    world
        .spawn((
            Camera3d::default(),
            // An interface is authored in the colors it should appear in, so it must not be tone
            // mapped: a display transform exists to fit a scene's high dynamic range into a
            // screen, and there is no range here to fit. Nor dithered, which Bevy leaves out with
            // no tone mapping and says so of a camera asking for it (bevy_core_pipeline 0.20.1,
            // `src/tonemapping/mod.rs:129-138`); a Camera3d asks by default.
            bevy_core_pipeline::tonemapping::Tonemapping::None,
            bevy_core_pipeline::tonemapping::DebandDither::Disabled,
            Camera {
                // After the engine's cameras, which are 0 and 1 (`crate::sprite`), and after the
                // in-game interface's, which is 2. An editor composites over all of them.
                order: 3,
                clear_color: clear,
                ..Default::default()
            },
            bevy_camera::RenderTarget::Window(target),
            // Exactly normalized device coordinates, so a position in logical pixels becomes a
            // vertex with one division and no dependence on the aspect ratio.
            Projection::Orthographic(OrthographicProjection {
                scaling_mode: bevy_camera::ScalingMode::Fixed { width: 2.0, height: 2.0 },
                ..OrthographicProjection::default_3d()
            }),
            Transform::from_xyz(0.0, 0.0, 10.0),
            RenderLayers::layer(render_layer),
            crate::engine::EngineOwned,
        ))
        .id()
}

/// Gives a window besides the primary a camera and a pool of its own, so frames can be painted
/// into it with [`submit_to`].
///
/// `background` is what the window is cleared to, packed the way a [`PaintVertex`] color is. An
/// interface covers its whole window as a rule, but not always - a rounded corner, a panel still
/// being laid out - and what shows through should be the interface's own background rather than
/// whatever the swap chain held last.
///
/// Safe to call twice for the same window.
///
/// # Errors
///
/// [`AbyssError::PaintNotEnabled`] before [`enable`] has run, and
/// [`AbyssError::InvalidPaintFrame`] when every layer a window can have is another's.
pub fn attach(
    world: &mut World,
    runtime: &mut PaintRuntime,
    window: Entity,
    background: u32,
) -> AbyssResult<()> {
    if !runtime.enabled() {
        return Err(AbyssError::PaintNotEnabled);
    }

    if runtime.windows.contains_key(&window) {
        return Ok(());
    }

    // The lowest free one, so a window closed and another opened reuse the same layer rather than
    // walking up the range for as long as the editor runs; below the project's layers, which a
    // window's camera would otherwise draw.
    let render_layer = (FIRST_WINDOW_LAYER..crate::render_layers::FIRST_PROJECT)
        .find(|layer| !runtime.windows.values().any(|surface| surface.render_layer == *layer))
        .ok_or_else(|| {
            AbyssError::InvalidPaintFrame(format!(
                "{} windows are open, which is as many as have render layers of their own",
                runtime.windows.len()
            ))
        })?;

    let channel = |shift: u32| ((background >> shift) & 0xff) as u8;
    let background = bevy_color::Color::srgba_u8(channel(0), channel(8), channel(16), channel(24));

    let clear = if runtime.hosts(Some(window)) {
        ClearColorConfig::None
    } else {
        ClearColorConfig::Custom(background)
    };

    let camera = spawn_camera(world, Some(window), render_layer, clear);

    runtime.windows.insert(
        window,
        Surface { camera, render_layer, layers: Vec::new(), triangles: 0, background },
    );

    Ok(())
}

/// Takes down everything [`attach`] made for a window.
///
/// The window itself is not touched: it is the caller's to close, and doing it here would tie
/// closing a window to whether anything had ever been painted into it. A window that never had a
/// surface is not an error.
pub fn detach(world: &mut World, runtime: &mut PaintRuntime, window: Entity) {
    let Some(surface) = runtime.windows.remove(&window) else {
        return;
    };

    world.despawn(surface.camera);
    for layer in surface.layers {
        world.despawn(layer.entity);
    }

    if runtime.scene == Some(window) {
        host_scene(world, runtime, None);
    }
}

/// Records which window the engine's camera draws into, so that window's interface stops clearing
/// it.
///
/// A window's interface camera clears the window unless the game is drawn in it. Where the game is
/// drawn, the engine's camera renders first and the interface composites over it, so clearing
/// would erase the scene; elsewhere nothing renders before the interface, so it must clear, or the
/// area under a panel's rounded corner shows the previous frame. That includes the primary window:
/// a Scene panel dragged into its own window takes the engine's camera along and leaves the
/// primary with nothing clearing it, so its interface camera clears, to the world's color, since
/// it is the world's window. It also includes a game drawn nowhere because its camera is off: then
/// every window's interface clears; see [`show_scene`].
pub fn host_scene(world: &mut World, runtime: &mut PaintRuntime, window: Option<Entity>) {
    runtime.scene = window;
    apply_clears(world, runtime);
}

/// Says whether the engine's camera is drawing at all.
///
/// A game that is not drawn - an editor whose Scene panel is closed, or hidden behind another tab -
/// leaves every window with nothing underneath its interface, the one it was drawing into
/// included, so every interface camera clears; see [`host_scene`] for the rule. Where the camera
/// is pointed is kept, so switching it back on puts it back where it was.
pub fn show_scene(world: &mut World, runtime: &mut PaintRuntime, shown: bool) {
    runtime.scene_hidden = !shown;
    apply_clears(world, runtime);
}

/// Sets every interface camera's clear from where the game is drawn; see [`host_scene`].
fn apply_clears(world: &mut World, runtime: &PaintRuntime) {
    let mut clears: Vec<(Entity, ClearColorConfig)> = Vec::new();

    if let Some(primary) = &runtime.primary {
        let clear =
            if runtime.hosts(None) { ClearColorConfig::None } else { ClearColorConfig::Default };
        clears.push((primary.camera, clear));
    }

    for (entity, surface) in &runtime.windows {
        let clear = if runtime.hosts(Some(*entity)) {
            ClearColorConfig::None
        } else {
            ClearColorConfig::Custom(surface.background)
        };
        clears.push((surface.camera, clear));
    }

    for (camera, clear) in clears {
        if let Some(mut camera) = world.get_mut::<Camera>(camera) {
            camera.clear_color = clear;
        }
    }
}

/// Puts an RGBA image where batches naming `id` will find it.
///
/// Replacing an id that already exists keeps the handle, so the material and every mesh already
/// drawn with it stay valid - which is what lets a font atlas be rebuilt at a different size
/// without anything else noticing.
///
/// # Errors
///
/// [`AbyssError::AssetsNotEnabled`] if the asset collections are not installed, and
/// [`AbyssError::InvalidPaintFrame`] if the pixels do not describe an image of that size.
pub fn set_texture(
    world: &mut World,
    runtime: &mut PaintRuntime,
    id: u32,
    width: u32,
    height: u32,
    pixels: &[u8],
) -> AbyssResult<()> {
    set_texture_sampled(world, runtime, id, width, height, pixels, false)
}

/// [`set_texture`], its pixels sampled as they are - each a square however large it is drawn -
/// where `nearest` says so, rather than smoothed: an image whose Filter Mode is Point, drawn larger
/// in the Sprite Editor.
///
/// # Errors
///
/// As [`set_texture`].
pub fn set_texture_sampled(
    world: &mut World,
    runtime: &mut PaintRuntime,
    id: u32,
    width: u32,
    height: u32,
    pixels: &[u8],
    nearest: bool,
) -> AbyssResult<()> {
    if id == NOTHING {
        return Err(AbyssError::InvalidPaintFrame(format!(
            "texture id {NOTHING} is reserved for a layer that is drawing nothing"
        )));
    }

    if width == 0 || height == 0 {
        return Err(AbyssError::InvalidPaintFrame(format!(
            "texture {id} is {width} by {height}, which has no pixels in it"
        )));
    }

    let wanted = width as usize * height as usize * 4;
    if pixels.len() != wanted {
        return Err(AbyssError::InvalidPaintFrame(format!(
            "texture {id} is {width} by {height}, which is {wanted} bytes of RGBA, and {} arrived",
            pixels.len()
        )));
    }

    let mut image = Image::new(
        Extent3d { width, height, depth_or_array_layers: 1 },
        TextureDimension::D2,
        pixels.to_vec(),
        // sRGB, because a font atlas and an icon are authored in the colors they should appear
        // in - the same argument the vertex colors make, and the reason the two agree on screen.
        TextureFormat::Rgba8UnormSrgb,
        RenderAssetUsages::default(),
    );
    if nearest {
        image.sampler = bevy_image::ImageSampler::nearest();
    }

    let mut images =
        world.get_resource_mut::<Assets<Image>>().ok_or(AbyssError::AssetsNotEnabled)?;

    let replaced = match runtime.textures.get(&id) {
        Some(handle) => {
            let mut existing = images.get_mut(handle).ok_or(AbyssError::AssetsNotEnabled)?;
            *existing = image;
            true
        }
        None => {
            let handle = images.add(image);
            runtime.textures.insert(id, handle);
            false
        }
    };

    if replaced {
        rebind(world, runtime, id);
    }

    Ok(())
}

/// Has texture `id` show `image`, an image of the world's, as it is at each frame: the picture a
/// render texture's camera draws, shown as it draws. Showing the image it shows already changes
/// nothing, so a caller may say it every frame.
///
/// The material painting with the id is pointed at the image, as a material holds the texture it
/// was bound to; and the image, made again, binds it again, as every material showing it is
/// (`crate::asset::rebind_users`).
///
/// # Errors
///
/// [`AbyssError::InvalidPaintFrame`] for the id kept for drawing nothing.
pub fn show_image(
    world: &mut World,
    runtime: &mut PaintRuntime,
    id: u32,
    image: Handle<Image>,
) -> AbyssResult<()> {
    if id == NOTHING {
        return Err(AbyssError::InvalidPaintFrame(format!(
            "texture id {NOTHING} is reserved for a layer that is drawing nothing"
        )));
    }
    if runtime.textures.get(&id) == Some(&image) {
        return Ok(());
    }
    runtime.textures.insert(id, image.clone());
    if let Some(material) = runtime.materials.get(&id)
        && let Some(mut materials) = world.get_resource_mut::<Assets<StandardMaterial>>()
        && let Some(mut shown) = materials.get_mut(material)
    {
        shown.base_color_texture = Some(image);
    }
    rebind(world, runtime, id);
    Ok(())
}

/// Marks the material painting texture `id` changed, so it is bound again to the texture its image
/// is now.
///
/// **A replaced image is a new texture whenever its size changes**, and a material keeps the
/// texture it was bound to until it changes, so it would paint the old one. Written through, as
/// only a mutable borrow marks a material changed and rebuilds its bindings.
///
/// Its alpha mode is the image's again, as an image that held pixels can become one a camera draws
/// into; see [`alpha_of`].
fn rebind(world: &mut World, runtime: &PaintRuntime, id: u32) {
    let alpha_mode = runtime
        .textures
        .get(&id)
        .and_then(|image| world.get_resource::<Assets<Image>>()?.get(image).map(alpha_of));

    if let Some(material) = runtime.materials.get(&id)
        && let Some(mut materials) = world.get_resource_mut::<Assets<StandardMaterial>>()
        && let Some(mut touched) = materials.get_mut(material)
    {
        let touched: &mut StandardMaterial = &mut touched;
        if let Some(alpha_mode) = alpha_mode {
            touched.alpha_mode = alpha_mode;
        }
    }
}

/// How a texture is laid over what was painted before it: by its alpha, as an interface's images
/// are, or whole where the GPU draws it, as a window shows what a camera draws.
///
/// **What a camera leaves in a pixel's alpha is never shown by a window**, so nothing makes it 1: a
/// game's shader writes what its arithmetic gave (a mipmap's 0.81 for a distant leaf), which
/// painted by alpha would speck the Game view with the panel's background. Drawn whole, the image
/// hides what was painted before it by its depth, and what comes after is drawn over it, so batch
/// order still holds.
fn alpha_of(image: &Image) -> AlphaMode {
    // Written on the GPU: drawn by a camera, or filled from one's picture, as a render texture
    // with mipmaps is (`crate::render_texture`).
    if image
        .texture_descriptor
        .usage
        .intersects(TextureUsages::RENDER_ATTACHMENT | TextureUsages::STORAGE_BINDING)
    {
        AlphaMode::Opaque
    } else {
        AlphaMode::Blend
    }
}

/// Makes texture `id` a render target `width` by `height` pixels and returns the image, so a
/// camera's output can be painted like anything else: an editor's Game view is the game's cameras
/// drawing into one and the panel painting it. See [`crate::render::GameView`]. It is painted
/// opaque, whatever alpha the camera left; see [`alpha_of`].
///
/// The same size again changes nothing, so a caller may set it every frame. A new size resizes the
/// same image: Bevy recreates the GPU texture, every camera drawing into it recomputes its size
/// from the change (bevy_render 0.20.1, `src/camera.rs:376-393`), and the painting material is
/// marked changed so it samples the new texture instead of the released one. Nothing is uploaded: a
/// camera writes every pixel before the texture is sampled, so the image holds no bytes of its own.
///
/// # Errors
///
/// As [`set_texture`] for the id and size, and [`AbyssError::AssetsNotEnabled`] if the asset
/// collections are not installed.
pub fn set_view_texture(
    world: &mut World,
    runtime: &mut PaintRuntime,
    id: u32,
    width: u32,
    height: u32,
) -> AbyssResult<Handle<Image>> {
    if id == NOTHING {
        return Err(AbyssError::InvalidPaintFrame(format!(
            "texture id {NOTHING} is reserved for a layer that is drawing nothing"
        )));
    }

    if width == 0 || height == 0 {
        return Err(AbyssError::InvalidPaintFrame(format!(
            "texture {id} is {width} by {height}, which has no pixels in it"
        )));
    }

    let size = Extent3d { width, height, depth_or_array_layers: 1 };
    let mut images =
        world.get_resource_mut::<Assets<Image>>().ok_or(AbyssError::AssetsNotEnabled)?;

    let Some(handle) = runtime.textures.get(&id).cloned() else {
        let handle = images.add(view_image(width, height));
        runtime.textures.insert(id, handle.clone());
        return Ok(handle);
    };

    let existing = images.get(&handle).ok_or(AbyssError::AssetsNotEnabled)?;
    let drawable = existing.texture_descriptor.usage.contains(TextureUsages::RENDER_ATTACHMENT);

    if drawable && existing.texture_descriptor.size == size {
        return Ok(handle);
    }

    *images.get_mut(&handle).ok_or(AbyssError::AssetsNotEnabled)? = view_image(width, height);
    rebind(world, runtime, id);

    Ok(handle)
}

/// An image a camera draws into and a material samples, with no bytes of its own.
///
/// sRGB, as every other texture painted here is, so what the game's cameras wrote comes out in the
/// colors they wrote it in; see [`set_texture`].
///
/// **Not copied when it is resized**, though Bevy's own constructor asks for it: it marks a target
/// `copy_on_resize` (bevy_image 0.20.1, `src/image.rs:1298`) without `COPY_SRC` (`:1265-1267`), so
/// the copy a resize makes (bevy_render 0.20.1, `src/texture/gpu_image.rs:110-140`) is refused by
/// wgpu and Bevy quits. Nothing is lost, as the cameras redraw every pixel before it is shown.
///
/// **Copied from**, as the editor's video recorder reads each picture back (`crate::record`):
/// `COPY_SRC` is among its usages.
pub(crate) fn view_image(width: u32, height: u32) -> Image {
    let mut image = Image::new_target_texture(width, height, TextureFormat::Rgba8UnormSrgb, None);
    image.data = None;
    image.copy_on_resize = false;
    image.texture_descriptor.usage |= TextureUsages::COPY_SRC;
    image
}

/// Draws one frame.
///
/// Returns how many triangles reached a mesh, which is what a caller with clip rectangles wants to
/// know and is not the number it submitted.
///
/// # Errors
///
/// [`AbyssError::PaintNotEnabled`] before [`enable`] has run, [`AbyssError::InvalidPaintFrame`]
/// for a frame that does not describe itself consistently or names a texture that was never set,
/// and [`AbyssError::AssetsNotEnabled`] if the asset collections have gone.
pub fn submit(
    world: &mut World,
    runtime: &mut PaintRuntime,
    vertices: &[PaintVertex],
    indices: &[u32],
    batches: &[PaintBatch],
) -> AbyssResult<u32> {
    if !runtime.enabled() {
        return Err(AbyssError::PaintNotEnabled);
    }

    check_textures(runtime, batches)?;

    let size = surface_size(world);

    let PaintRuntime { primary, textures, materials, .. } = runtime;
    let surface = primary.as_mut().ok_or(AbyssError::PaintNotEnabled)?;

    draw(world, surface, textures, materials, vertices, indices, batches, size)
}

/// Draws one frame into a window besides the primary, at a size the caller says.
///
/// **The size is the caller's**, unlike [`submit`]'s, which asks the primary window. A secondary
/// window's positions are in physical pixels (see `crate::window::spawn_secondary`) while the frame
/// is laid out in whatever unit its interface uses, and only the caller knows that unit: mapping
/// its own width to the window's edges is what makes the frame fill the window whatever the
/// monitor's scale.
///
/// # Errors
///
/// As [`submit`], and [`AbyssError::WindowNotFound`] for a window [`attach`] was never called for.
#[allow(clippy::too_many_arguments, reason = "a frame is three spans, a target and a size")]
pub fn submit_to(
    world: &mut World,
    runtime: &mut PaintRuntime,
    window: Entity,
    vertices: &[PaintVertex],
    indices: &[u32],
    batches: &[PaintBatch],
    size: (f32, f32),
) -> AbyssResult<u32> {
    if !runtime.enabled() {
        return Err(AbyssError::PaintNotEnabled);
    }

    check_textures(runtime, batches)?;

    let PaintRuntime { windows, textures, materials, .. } = runtime;
    let surface = windows.get_mut(&window).ok_or(AbyssError::WindowNotFound(window.to_bits()))?;

    draw(world, surface, textures, materials, vertices, indices, batches, size)
}

/// Refuses a frame naming a texture nobody set.
///
/// Before anything is built, so such a frame changes nothing at all rather than drawing half of
/// itself.
fn check_textures(runtime: &PaintRuntime, batches: &[PaintBatch]) -> AbyssResult<()> {
    for (position, batch) in batches.iter().enumerate() {
        if !runtime.textures.contains_key(&batch.texture) {
            return Err(AbyssError::InvalidPaintFrame(format!(
                "batch {position} draws with texture {}, which was never set",
                batch.texture
            )));
        }
    }

    Ok(())
}

/// Builds one frame into one surface's pool.
#[allow(clippy::too_many_arguments, reason = "the surface's half and the frame's half")]
fn draw(
    world: &mut World,
    surface: &mut Surface,
    textures: &HashMap<u32, Handle<Image>>,
    materials: &mut HashMap<u32, Handle<StandardMaterial>>,
    vertices: &[PaintVertex],
    indices: &[u32],
    batches: &[PaintBatch],
    size: (f32, f32),
) -> AbyssResult<u32> {
    // A window with no pixels is minimized, not broken: reporting it as a failure would make every
    // caller special-case the taskbar.
    //
    // Nothing is drawn, and what was drawn last is taken down rather than left: the alternative is
    // that restoring the window shows the frame from before it was minimized until a real one
    // replaces it. `plan` keeps refusing a surface like this, because it is handed one rather than
    // asking a world for it, and a caller passing zero to a pure function is passing nonsense.
    if size.0 <= 0.0 || size.1 <= 0.0 {
        surface.triangles = 0;
        hide_layers_from(world, surface, 0);
        return Ok(0);
    }

    let runs = plan(vertices, indices, batches, size)?;

    surface.triangles = runs.iter().map(PaintRun::triangles).sum();

    while surface.layers.len() < runs.len() {
        let layer = spawn_layer(world, surface.render_layer)?;
        surface.layers.push(layer);
    }

    for (index, run) in runs.iter().enumerate() {
        let handle = surface.layers[index].mesh.clone();
        {
            let mut meshes =
                world.get_resource_mut::<Assets<Mesh>>().ok_or(AbyssError::AssetsNotEnabled)?;
            let mut mesh = meshes.get_mut(&handle).ok_or(AbyssError::AssetsNotEnabled)?;
            write_into(&mut mesh, run);
        }

        let material = material_for(world, textures, materials, run.texture)?;
        let entity = surface.layers[index].entity;

        world.entity_mut(entity).insert((
            MeshMaterial3d(material),
            // Each run a little nearer the camera than the last, so Bevy's back-to-front sort for
            // transparent geometry reproduces the order the batches arrived in, and a camera's
            // image, drawn whole, hides only what arrived before it.
            Transform::from_xyz(0.0, 0.0, index as f32 * RUN_DEPTH),
            Visibility::Inherited,
        ));

        surface.layers[index].texture = run.texture;
    }

    hide_layers_from(world, surface, runs.len());

    Ok(surface.triangles)
}

/// Takes down every pooled entity from `first` onwards.
///
/// Hidden rather than despawned, because an interface's draw-call count moves by one or two
/// between frames and respawning an entity is a structural change - which would invalidate every
/// chunk pointer a system is holding, every frame, for nothing.
fn hide_layers_from(world: &mut World, surface: &mut Surface, first: usize) {
    for layer in surface.layers.iter_mut().skip(first) {
        if layer.texture == NOTHING {
            continue;
        }

        layer.texture = NOTHING;
        world.entity_mut(layer.entity).insert(Visibility::Hidden);
    }
}

/// Adds one pooled entity on a surface's render layer, with an empty mesh of the right shape.
fn spawn_layer(world: &mut World, render_layer: usize) -> AbyssResult<PaintLayer> {
    let mut meshes =
        world.get_resource_mut::<Assets<Mesh>>().ok_or(AbyssError::AssetsNotEnabled)?;
    let mesh = meshes.add(empty_mesh());

    let entity = world
        .spawn((
            Mesh3d(mesh.clone()),
            Transform::default(),
            // Hidden until a run is written into it, so a pool that grew this frame does not flash
            // an empty mesh first.
            Visibility::Hidden,
            RenderLayers::layer(render_layer),
            // The mesh is rebuilt every frame and its bounding box is computed once, so frustum
            // culling would be deciding with last frame's answer - and an interface that vanishes
            // when a panel grows is a memorable bug to chase.
            NoFrustumCulling,
            PaintSurface,
            crate::engine::EngineOwned,
        ))
        .id();

    Ok(PaintLayer { entity, mesh, texture: NOTHING })
}

/// The material that draws with one texture, made once and kept.
fn material_for(
    world: &mut World,
    textures: &HashMap<u32, Handle<Image>>,
    materials: &mut HashMap<u32, Handle<StandardMaterial>>,
    texture: u32,
) -> AbyssResult<Handle<StandardMaterial>> {
    if let Some(material) = materials.get(&texture) {
        return Ok(material.clone());
    }

    let image = textures
        .get(&texture)
        .cloned()
        .ok_or_else(|| AbyssError::InvalidPaintFrame(format!("texture {texture} was never set")))?;

    let alpha_mode = world
        .get_resource::<Assets<Image>>()
        .and_then(|images| images.get(&image))
        .map_or(AlphaMode::Blend, alpha_of);

    let mut assets =
        world.get_resource_mut::<Assets<StandardMaterial>>().ok_or(AbyssError::AssetsNotEnabled)?;

    let material = assets.add(StandardMaterial {
        // White, because every color is a vertex color: Bevy multiplies the two, so anything
        // else here would tint the whole interface.
        base_color: bevy_color::Color::WHITE,
        base_color_texture: Some(image),
        unlit: true,
        alpha_mode,
        // A quad has no back worth hiding, and culling one is a way to lose the interface to a
        // sign error that is invisible until it happens.
        cull_mode: None,
        ..Default::default()
    });

    materials.insert(texture, material.clone());
    Ok(material)
}

/// The mesh a layer starts with: the right attributes and no triangles.
///
/// Every attribute has to be present from the start, because a frame fills them by writing into
/// the vectors that are there rather than by inserting attributes.
fn empty_mesh() -> Mesh {
    let mut mesh = Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::default());
    mesh.insert_attribute(Mesh::ATTRIBUTE_POSITION, Vec::<[f32; 3]>::new());
    mesh.insert_attribute(Mesh::ATTRIBUTE_NORMAL, Vec::<[f32; 3]>::new());
    mesh.insert_attribute(Mesh::ATTRIBUTE_UV_0, Vec::<[f32; 2]>::new());
    mesh.insert_attribute(Mesh::ATTRIBUTE_COLOR, Vec::<[f32; 4]>::new());
    mesh.insert_indices(Indices::U32(Vec::new()));
    mesh
}

/// Copies a run's buffers into a mesh.
///
/// `clone_from` rather than assignment, because it reuses the allocation the mesh already has: an
/// interface that is not growing therefore allocates nothing per frame, which is the promise the
/// rest of the engine's per-frame paths make.
fn write_into(mesh: &mut Mesh, run: &PaintRun) {
    if let Some(VertexAttributeValues::Float32x3(values)) =
        mesh.attribute_mut(Mesh::ATTRIBUTE_POSITION)
    {
        values.clone_from(&run.positions);
    }
    if let Some(VertexAttributeValues::Float32x3(values)) =
        mesh.attribute_mut(Mesh::ATTRIBUTE_NORMAL)
    {
        values.clone_from(&run.normals);
    }
    if let Some(VertexAttributeValues::Float32x2(values)) = mesh.attribute_mut(Mesh::ATTRIBUTE_UV_0)
    {
        values.clone_from(&run.uvs);
    }
    if let Some(VertexAttributeValues::Float32x4(values)) =
        mesh.attribute_mut(Mesh::ATTRIBUTE_COLOR)
    {
        values.clone_from(&run.colors);
    }
    if let Some(Indices::U32(values)) = mesh.indices_mut() {
        values.clone_from(&run.indices);
    }
}

/// The window's logical size, or the nominal surface when there is no window.
///
/// A headless world can therefore exercise the whole path: clipping and vertex building are in
/// logical pixels and only the step to clip space needs a size.
fn surface_size(world: &mut World) -> (f32, f32) {
    let mut windows = world
        .query_filtered::<&bevy_window::Window, bevy_ecs::prelude::With<bevy_window::PrimaryWindow>>(
        );

    match windows.single(world) {
        Ok(window) => (window.width(), window.height()),
        Err(_) => NOMINAL_SURFACE,
    }
}

#[cfg(test)]
mod tests;
