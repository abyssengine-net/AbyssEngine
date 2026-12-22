//! Terrains: ground made of heights on a grid, its surface blended from layers of textures, drawn
//! finely near the camera and coarsely far from it.
//!
//! # What it holds
//!
//! [`Terrain`] is what a person sets and a scene saves: how wide, high and long it is, the file its
//! heights and its layers' weights are kept in, and its layers. Its entity's origin is its middle,
//! at the ground's lowest; it spreads along X and Z and rises along Y, moved and turned with its
//! entity. Its heights and weights are [`data::TerrainData`], in a file of its own beside its
//! scene, a `.abyterrain` (as a baked navmesh is kept), which its `data` names by the file's
//! identity: a scene stays small and its changes readable however large the ground. A terrain
//! naming no file is flat, all of it its first layer, as one is made.
//!
//! # Its file, read once
//!
//! The world keeps each file's terrain as read ([`TerrainFiles`]), for every terrain naming it, in
//! every build: a game with no renderer reads heights as a drawn one does. A file not read yet is
//! read at the next tick, from the pack a built game plays from or from the project's folders
//! (`crate::asset::AssetRegistry`); one that cannot be is said in the log once. The editor, which
//! writes the file, hands the world what it wrote ([`hold`]), so nothing is read back; its brushes
//! change what the world holds in place ([`brush`]), each change kept as an [`Edit`] so what is
//! drawn is made again only where it changed.
//!
//! # Layers
//!
//! Each [`TerrainLayer`] is a surface - a color map, a normal map and a mask, and what stands for
//! any of them missing - and how large its textures are laid on the ground. Up to
//! [`data::MAX_LAYERS`] are blended by their weights at each place. A mask holds occlusion,
//! roughness and metallic in its red, green and blue, as glTF packs them, so a texture made for a
//! model serves a layer as it is; a layer without one has its Metallic and Roughness. The layers
//! name images, so, like a sprite's image, the world keeps them among the Terrain's choices, at
//! [`LAYERS_CHOICE`], each image as a sprite's is written.
//!
//! # Drawn
//!
//! In a build with 3D, as patches of one small grid lifted by the GPU from the heights, more finely
//! near each camera than far ([`lod`]), lit as every other surface: see `draw`.
//!
//! # From game code
//!
//! C# (`world.Terrains`) and Rust ([`GameTerrains`]) read the ground's height, which way is up, and
//! which layer is most there, at a place in the world. Physics 3D's Terrain Collider 3D and
//! Navigation's bakes read its whole ground and its version ([`ground`]), so a collider is made
//! again only as the ground changes.

use std::sync::Arc;

use bevy_app::{App, PostUpdate};
use bevy_asset::Handle;
use bevy_camera::visibility::Visibility;
use bevy_color::{Color, ColorToComponents, LinearRgba};
use bevy_ecs::component::ComponentId;
use bevy_ecs::prelude::*;
use bevy_ecs::system::SystemParam;
use bevy_image::Image;
use bevy_math::{Affine3A, Vec2, Vec3};
use bevy_platform::collections::{HashMap, HashSet};
use bevy_reflect::Reflect;
use bevy_reflect::prelude::ReflectDefault;
use bevy_transform::components::{GlobalTransform, Transform};

use crate::asset::AssetRegistry;
use crate::hint::{AssetRef, FileKind, Tooltip};
use crate::{AbyssError, AbyssResult};

#[cfg(feature = "editor")]
pub mod brush;
pub mod data;
#[cfg(feature = "3d")]
mod draw;
#[cfg(all(feature = "3d", feature = "editor"))]
pub mod grid;
pub mod lod;
#[cfg(test)]
mod tests;

pub use data::{Region, TerrainData};
#[cfg(feature = "3d")]
pub use draw::{TERRAIN_SHADER, TerrainMaterial};

/// Where a Terrain keeps its layers among its choices.
pub const LAYERS_CHOICE: &str = "layers";

/// Ground made of heights on a grid, its surface blended from layers. See the module's notes.
#[derive(Component, Reflect, Clone, Debug, PartialEq)]
#[reflect(Component, Default, Clone)]
#[require(Transform, Visibility)]
pub struct Terrain {
    /// Its width along X, the height its highest ground stands at, and its length along Z, in
    /// units.
    #[reflect(@Tooltip("How wide it is along X, how high its highest ground can stand, and how long it is along Z, in units."))]
    pub size: Vec3,
    /// The file its heights and its layers' weights are kept in, by its identity; none for flat
    /// ground, all of it its first layer.
    #[reflect(@AssetRef("file"), @FileKind(".abyterrain"))]
    #[reflect(@Tooltip("The file its heights and its layers' weights are kept in, beside its scene; none while it is flat and unpainted."))]
    pub data: [u64; 2],
    /// Its layers, the first under the rest. Kept by the world as one of its choices.
    pub layers: Vec<TerrainLayer>,
}

impl Default for Terrain {
    /// Flat ground 500 units across and long, rising up to 100, of one grassy layer.
    fn default() -> Self {
        Self {
            size: Vec3::new(500.0, 100.0, 500.0),
            data: [0; 2],
            layers: vec![TerrainLayer::default()],
        }
    }
}

/// A patch of a terrain, drawn: the terrain it is of. The engine's own, kept out of the
/// hierarchy and the scene, and made, moved and taken away as the terrain is drawn; picked and
/// seen as its terrain, never itself.
#[derive(Component, Clone, Copy, Debug, PartialEq, Eq)]
pub struct TerrainPatch {
    /// The terrain's entity.
    pub terrain: Entity,
}

/// One of a Terrain's surfaces. See the module's notes.
#[derive(Reflect, Clone, Debug, PartialEq)]
#[reflect(Default, Clone)]
pub struct TerrainLayer {
    /// Its colors, tinted by [`tint`](Self::tint); none for its tint alone.
    pub color_map: Handle<Image>,
    /// Which way its surface faces, in the tangent space normal maps are made in; none for the
    /// ground's own.
    pub normal_map: Handle<Image>,
    /// Its occlusion, roughness and metallic in red, green and blue; none for its
    /// [`metallic`](Self::metallic) and [`roughness`](Self::roughness), unoccluded.
    pub mask_map: Handle<Image>,
    /// What its color map is multiplied by, or its color where it has none.
    pub tint: Color,
    /// How wide and long its textures are laid on the ground, in units.
    pub tile_size: Vec2,
    /// How metallic it is where it has no mask, 0 to 1.
    pub metallic: f32,
    /// How rough it is where it has no mask, 0 to 1.
    pub roughness: f32,
}

impl Default for TerrainLayer {
    /// Grass green, ten units a tile, rough and not metallic.
    fn default() -> Self {
        Self {
            color_map: Handle::default(),
            normal_map: Handle::default(),
            mask_map: Handle::default(),
            tint: Color::srgb(0.42, 0.55, 0.28),
            tile_size: Vec2::splat(10.0),
            metallic: 0.0,
            roughness: 0.85,
        }
    }
}

/// The most edits a terrain held keeps: a terrain drawn takes its edits every frame, and one
/// further behind is made again whole.
pub const KEPT_EDITS: usize = 64;

/// What an edit in place changed of a terrain held: where, and whether its heights, its weights or
/// both.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Changed {
    /// The samples it changed.
    pub region: Region,
    /// Whether it changed heights there.
    pub heights: bool,
    /// Whether it changed weights there.
    pub weights: bool,
}

impl Changed {
    /// What the two changed together.
    #[must_use]
    pub fn union(self, other: Self) -> Self {
        Self {
            region: self.region.union(other.region),
            heights: self.heights || other.heights,
            weights: self.weights || other.weights,
        }
    }
}

/// An edit in place of a terrain held: the version it was made to, the one it made, and what it
/// changed.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Edit {
    /// The version it was made to.
    pub before: u64,
    /// The version it made.
    pub after: u64,
    /// What it changed.
    pub changed: Changed,
}

/// What the world keeps of a file's terrain: it, read or handed over, the bounds of its squares,
/// which version of it this is, newer each time one is held or edited, the version its heights
/// last changed at, and its edits since it was last held whole.
#[derive(Clone, Debug)]
pub struct Held {
    /// The heights and weights.
    pub data: Arc<TerrainData>,
    /// The lowest and highest heights of its squares at each level.
    pub bounds: Arc<lod::Bounds>,
    /// Its version, 0 for the flat ground of a terrain naming no file.
    pub version: u64,
    /// The version its heights last changed at: its own where it was held whole, or edited there
    /// since; what is made of its heights alone, such as a collider, is made again only by it.
    pub heights: u64,
    /// Its edits in place since it was held whole, the latest last, up to [`KEPT_EDITS`].
    pub edits: Arc<Vec<Edit>>,
}

impl Held {
    /// `data`, held as version `version`.
    fn of(data: TerrainData, version: u64) -> Self {
        let bounds = lod::Bounds::of(&data);
        Self {
            data: Arc::new(data),
            bounds: Arc::new(bounds),
            version,
            heights: version,
            edits: Arc::default(),
        }
    }

    /// What changed since version `version`: its edits since, together; `None` where it was
    /// held whole since, or not every edit since is kept, so all of it is to be made again.
    pub fn changed_since(&self, version: u64) -> Option<Changed> {
        let first = self.edits.iter().position(|edit| edit.before == version)?;
        self.edits[first..].iter().map(|edit| edit.changed).reduce(Changed::union)
    }
}

/// Each terrain file's terrain, as read; see the module's notes.
#[derive(Resource, Debug, Default)]
pub struct TerrainFiles {
    held: HashMap<[u64; 2], Held>,
    wanted: HashSet<[u64; 2]>,
    unknown: HashMap<[u64; 2], String>,
    flat: Option<Held>,
    versions: u64,
}

impl TerrainFiles {
    /// The terrain `file` holds, as kept: the flat ground of a terrain naming no file for none;
    /// `None` for a file not read yet, or one that cannot be.
    pub fn get(&mut self, file: [u64; 2]) -> Option<&Held> {
        if file == [0; 2] {
            return Some(self.flat.get_or_insert_with(|| {
                Held::of(
                    TerrainData::flat(data::DEFAULT_RESOLUTION).expect("the default resolution"),
                    0,
                )
            }));
        }
        self.held.get(&file)
    }

    /// [`get`](Self::get), from a world that only reads: `None` for the flat ground before any
    /// terrain naming no file was drawn or read.
    pub fn peek(&self, file: [u64; 2]) -> Option<&Held> {
        if file == [0; 2] { self.flat.as_ref() } else { self.held.get(&file) }
    }

    /// Asks for `file` to be read at the next tick, where it is not kept and was not found
    /// unreadable.
    pub fn want(&mut self, file: [u64; 2]) {
        if file != [0; 2] && !self.held.contains_key(&file) && !self.unknown.contains_key(&file) {
            self.wanted.insert(file);
        }
    }

    /// The files asked for since this was last asked.
    pub(crate) fn take_wanted(&mut self) -> Vec<[u64; 2]> {
        self.wanted.drain().collect()
    }

    /// Keeps `data` as what `file` holds, a version newer than any kept before.
    pub fn hold(&mut self, file: [u64; 2], data: TerrainData) {
        self.versions += 1;
        self.unknown.remove(&file);
        self.wanted.remove(&file);
        self.held.insert(file, Held::of(data, self.versions));
    }

    /// Changes the terrain `file` holds in place as `change` does, which says what it changed: its
    /// bounds made again there, and a version newer than any before, its edit kept. What changed,
    /// none where nothing did.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidTerrain`] for a file not held, and those of `change`.
    #[cfg(feature = "editor")]
    pub(crate) fn edit(
        &mut self,
        file: [u64; 2],
        change: impl FnOnce(&mut TerrainData) -> AbyssResult<Option<Changed>>,
    ) -> AbyssResult<Option<Changed>> {
        let held = self.held.get_mut(&file).ok_or_else(|| {
            AbyssError::InvalidTerrain(format!("its file {} is not read yet", file_text(file)))
        })?;
        let Some(changed) = change(Arc::make_mut(&mut held.data))? else {
            return Ok(None);
        };
        if changed.heights {
            Arc::make_mut(&mut held.bounds).update(&held.data, changed.region);
        }
        self.versions += 1;
        let edits = Arc::make_mut(&mut held.edits);
        edits.push(Edit { before: held.version, after: self.versions, changed });
        if edits.len() > KEPT_EDITS {
            edits.remove(0);
        }
        held.version = self.versions;
        if changed.heights {
            held.heights = self.versions;
        }
        Ok(Some(changed))
    }

    /// Says `file` cannot be read, and `why`, so it is not asked for or read again until it is
    /// forgotten or held.
    pub(crate) fn unknown(&mut self, file: [u64; 2], why: String) {
        self.unknown.insert(file, why);
    }

    /// Why `file` cannot be read, where it was found so.
    pub fn why_unreadable(&self, file: [u64; 2]) -> Option<&str> {
        self.unknown.get(&file).map(String::as_str)
    }

    /// Lets go of what `file` held, read again when a terrain next names it: after the file
    /// changed on the disk.
    pub fn forget(&mut self, file: [u64; 2]) {
        self.held.remove(&file);
        self.unknown.remove(&file);
    }
}

/// A Terrain's ground as Physics 3D meets it and Navigation bakes it: its size, its heights as the
/// world holds them, and its version ([`ground`]).
#[derive(Clone, Debug)]
pub struct Ground {
    /// Its version, never 0, which changes only as its heights, its size or the file it names do.
    pub version: u64,
    /// Its width along X, the height its highest ground stands at, and its length along Z, in
    /// units.
    pub size: Vec3,
    /// Its heights and weights.
    pub data: Arc<TerrainData>,
}

/// What each Terrain's ground was last asked for of, by its entity, and the version the next
/// change makes: so a Terrain whose ground did not change keeps its version ([`ground`]).
#[derive(Resource, Debug, Default)]
pub(crate) struct KeptGrounds {
    /// The version the last change made.
    last: u64,
    kept: HashMap<Entity, KeptGround>,
}

/// What one Terrain's ground was of as it was last asked for, and the version it was given: its
/// file, the version that file's heights last changed at, and its size, by its bits so a size that
/// is no number is the same as itself.
#[derive(Debug)]
struct KeptGround {
    file: [u64; 2],
    held: u64,
    size: [u32; 3],
    version: u64,
}

/// Gives a world Terrains: their type, and the keeping of their files' terrains.
pub fn install(app: &mut App) {
    app.register_type::<Terrain>();
    app.register_type::<TerrainLayer>();
    app.init_resource::<TerrainFiles>();
    app.init_resource::<KeptGrounds>();
    app.add_systems(PostUpdate, want_files.in_set(TerrainsRead));
    // After what places and animates every entity, whose systems reach every component, so a
    // terrain is read and drawn where it is this frame; before Bevy says which assets changed, so
    // the renderer takes what drawing it makes the frame it is made.
    app.configure_sets(
        PostUpdate,
        TerrainsRead
            .after(bevy_transform::TransformSystems::Propagate)
            .after(crate::parallax::ParallaxShift)
            .before(bevy_asset::AssetEventSystems),
    );
}

/// Where each Terrain's file is asked for and, with 3D, its patches drawn.
#[derive(SystemSet, Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub(crate) struct TerrainsRead;

/// Gives a drawn world what draws Terrains: their material and shaders, and the patches each is
/// drawn as. Only with 3D.
#[cfg(feature = "3d")]
pub(crate) fn install_rendering(app: &mut App) {
    draw::install(app);
}

/// Asks for each file a Terrain names that is not kept, so it is read at the next tick; makes the
/// flat ground of one naming none, so what only reads the world finds it; and forgets the grounds
/// of Terrains gone.
fn want_files(
    terrains: Query<&Terrain>,
    files: Option<ResMut<TerrainFiles>>,
    grounds: Option<ResMut<KeptGrounds>>,
) {
    if let Some(mut grounds) = grounds
        && grounds.kept.keys().any(|entity| !terrains.contains(*entity))
    {
        grounds.kept.retain(|entity, _| terrains.contains(*entity));
    }
    let Some(mut files) = files else {
        return;
    };
    for terrain in &terrains {
        if files.peek(terrain.data).is_none() {
            if terrain.data == [0; 2] {
                files.get(terrain.data);
            } else {
                files.want(terrain.data);
            }
        }
    }
}

/// The terrain the Terrain on `entity` names, as kept: the flat ground for none.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone,
/// [`AbyssError::ComponentNotPresent`] for one with no Terrain, and [`AbyssError::InvalidTerrain`]
/// for one whose file cannot be read, or is not read yet, asked for at the next tick.
pub fn held_of(world: &mut World, entity: Entity) -> AbyssResult<Held> {
    let file = terrain_ref(world, entity)?.data;
    // Read without changing anything where it is held, as a game reads it every frame.
    if let Some(held) = world.get_resource::<TerrainFiles>().and_then(|files| files.peek(file)) {
        return Ok(held.clone());
    }
    let mut files = world.get_resource_or_insert_with(TerrainFiles::default);
    if let Some(held) = files.get(file) {
        return Ok(held.clone());
    }
    if let Some(why) = files.why_unreadable(file) {
        return Err(AbyssError::InvalidTerrain(why.to_owned()));
    }
    files.want(file);
    Err(AbyssError::InvalidTerrain(format!("its file {} is not read yet", file_text(file))))
}

/// The ground of the Terrain on `entity` as it is now, and its version: the one it was last given
/// where its file, the version that file's heights last changed at and its size are as they were,
/// else a new one. Its weights and its own transform are not among it: painting leaves the ground
/// as it was, and what meets it places it as its entity is.
///
/// # Errors
///
/// Those of [`held_of`].
pub fn ground(world: &mut World, entity: Entity) -> AbyssResult<Ground> {
    let (_, size, file) = placed(world, entity)?;
    let held = held_of(world, entity)?;
    let bits = size.to_array().map(f32::to_bits);
    let mut grounds = world.get_resource_or_insert_with(KeptGrounds::default);
    let version = match grounds.kept.get(&entity) {
        Some(kept) if kept.file == file && kept.held == held.heights && kept.size == bits => {
            kept.version
        }
        _ => {
            grounds.last += 1;
            let version = grounds.last;
            grounds
                .kept
                .insert(entity, KeptGround { file, held: held.heights, size: bits, version });
            version
        }
    };
    Ok(Ground { version, size, data: held.data })
}

/// Keeps `bytes`, a terrain's file as [`TerrainData::written`] writes one, as what `file` holds:
/// what the editor does as it writes the file, so it is not read back.
///
/// # Errors
///
/// [`AbyssError::InvalidTerrain`] for bytes that are no terrain's file, and
/// [`AbyssError::InvalidTerrain`] for no file.
pub fn hold(world: &mut World, file: [u64; 2], bytes: &[u8]) -> AbyssResult<()> {
    if file == [0; 2] {
        return Err(AbyssError::InvalidTerrain("no file names it".into()));
    }
    let data = TerrainData::read(bytes)?;
    world.get_resource_or_insert_with(TerrainFiles::default).hold(file, data);
    Ok(())
}

/// Lets go of what `file` holds, read again as a terrain next names it.
pub fn forget(world: &mut World, file: [u64; 2]) {
    if let Some(mut files) = world.get_resource_mut::<TerrainFiles>() {
        files.forget(file);
    }
}

/// Where the Terrain on `entity` stands: its entity's transform, its size and its file.
fn placed(world: &World, entity: Entity) -> AbyssResult<(Affine3A, Vec3, [u64; 2])> {
    let terrain = terrain_ref(world, entity)?;
    let global = world.get::<GlobalTransform>(entity).copied().unwrap_or_default();
    Ok((global.affine(), terrain.size, terrain.data))
}

/// What a terrain is read at: a place in the world, in its own space, and in its cells.
struct Reading {
    affine: Affine3A,
    size: Vec3,
    cells: Vec2,
}

impl Reading {
    /// `point`, in the world, read on the terrain `affine` places, `size` across and `data` its
    /// heights.
    fn new(affine: Affine3A, size: Vec3, data: &TerrainData, point: Vec3) -> Self {
        let local = affine.inverse().transform_point3(point);
        let cells = data.cells() as f32;
        let at = Vec2::new(
            (local.x / size.x.max(f32::EPSILON) + 0.5) * cells,
            (local.z / size.z.max(f32::EPSILON) + 0.5) * cells,
        );
        Self { affine, size, cells: at }
    }
}

/// The height of the ground of the Terrain on `entity` under `point` in the world: where a line
/// straight up its own Y through the point meets it, in the world, kept to its edge off it.
///
/// # Errors
///
/// Those of [`held_of`].
pub fn height_at(world: &mut World, entity: Entity, point: Vec3) -> AbyssResult<f32> {
    let (affine, size, _) = placed(world, entity)?;
    let held = held_of(world, entity)?;
    Ok(ground_at(affine, size, &held.data, point).y)
}

/// Which way is up from the ground of the Terrain on `entity` under `point` in the world, in the
/// world.
///
/// # Errors
///
/// Those of [`held_of`].
pub fn normal_at(world: &mut World, entity: Entity, point: Vec3) -> AbyssResult<Vec3> {
    let (affine, size, _) = placed(world, entity)?;
    let held = held_of(world, entity)?;
    Ok(up_at(affine, size, &held.data, point))
}

/// Which of the Terrain on `entity`'s layers is most there under `point` in the world, the first
/// 0: of two as much, the earlier.
///
/// # Errors
///
/// Those of [`held_of`].
pub fn layer_at(world: &mut World, entity: Entity, point: Vec3) -> AbyssResult<u32> {
    let (affine, size, _) = placed(world, entity)?;
    let held = held_of(world, entity)?;
    Ok(most_at(affine, size, &held.data, point))
}

/// The point of the ground under `point`, in the world.
fn ground_at(affine: Affine3A, size: Vec3, data: &TerrainData, point: Vec3) -> Vec3 {
    let reading = Reading::new(affine, size, data, point);
    let cells = data.cells() as f32;
    let at = reading.cells.clamp(Vec2::ZERO, Vec2::splat(cells));
    let local = Vec3::new(
        (at.x / cells - 0.5) * reading.size.x,
        data.height_at(at) * reading.size.y,
        (at.y / cells - 0.5) * reading.size.z,
    );
    reading.affine.transform_point3(local)
}

/// Which way is up from the ground under `point`, in the world.
fn up_at(affine: Affine3A, size: Vec3, data: &TerrainData, point: Vec3) -> Vec3 {
    let reading = Reading::new(affine, size, data, point);
    let local = data.normal_at(reading.cells, reading.size);
    // A normal turns by the inverse transpose, so a terrain stretched more one way than another
    // still says which way its slopes face.
    let normal = Affine3A::from_mat3(affine.matrix3.inverse().transpose().into());
    normal.transform_vector3(local).normalize_or(Vec3::Y)
}

/// Which layer is most there under `point`.
fn most_at(affine: Affine3A, size: Vec3, data: &TerrainData, point: Vec3) -> u32 {
    let reading = Reading::new(affine, size, data, point);
    let weights = data.weights_at(reading.cells);
    let mut most = 0;
    for (layer, &weight) in weights.iter().enumerate() {
        if weight > weights[most] {
            most = layer;
        }
    }
    most as u32
}

/// Where a ray from `origin` going `direction`, in the world, first meets the ground of the
/// Terrain on `entity`: how far along it, in `direction`'s lengths, and the point, in the world;
/// `None` where it misses, or the terrain is not drawn or read yet.
pub fn ray_hit(
    world: &World,
    entity: Entity,
    origin: Vec3,
    direction: Vec3,
) -> Option<(f32, Vec3)> {
    let (affine, size, file) = placed(world, entity).ok()?;
    let held = world.get_resource::<TerrainFiles>()?.peek(file)?;
    let inverse = affine.inverse();
    let start = inverse.transform_point3(origin);
    let way = inverse.transform_vector3(direction);
    // The same line in either space, so the same distance along it in `direction`s.
    let t = held.data.ray_hit(start, way, size)?;
    Some((t, affine.transform_point3(start + way * t)))
}

/// The triangles the Terrain on `entity` is drawn as around `eye`, in the world: its patches as
/// [`lod::select`] chooses them, each its grid at its level without the sliding between levels,
/// facing up. `None` for a terrain not drawn or read yet. What the Scene panel's rectangle sees
/// of it (`crate::seen`).
#[cfg(feature = "editor")]
pub(crate) fn drawn_triangles(world: &World, entity: Entity, eye: Vec3) -> Option<Vec<[Vec3; 3]>> {
    let (affine, size, file) = placed(world, entity).ok()?;
    let held = world.get_resource::<TerrainFiles>()?.peek(file)?;
    let ground = lod::Ground { size, cells: held.data.cells() };
    let cells = held.data.cells() as f32;
    let center = affine.inverse().transform_point3(eye);
    let mut triangles = Vec::new();
    for patch in lod::select(ground, &held.bounds, &[center]) {
        let (first_x, first_z, side) = patch.cells();
        let step = side / lod::PATCH;
        let point = |x: u32, z: u32| {
            let (i, j) = (first_x + x * step, first_z + z * step);
            let height = f32::from(held.data.height(i64::from(i), i64::from(j)));
            affine.transform_point3(Vec3::new(
                (i as f32 / cells - 0.5) * size.x,
                height / f32::from(u16::MAX) * size.y,
                (j as f32 / cells - 0.5) * size.z,
            ))
        };
        for z in 0..lod::PATCH {
            for x in 0..lod::PATCH {
                let (corner, along) = (point(x, z), point(x + 1, z));
                let (across, far) = (point(x, z + 1), point(x + 1, z + 1));
                triangles.push([corner, far, along]);
                triangles.push([corner, across, far]);
            }
        }
    }
    Some(triangles)
}

/// The file the Terrain on `entity` names, by its identity; none for flat ground.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone, and
/// [`AbyssError::ComponentNotPresent`] for one with no Terrain.
pub(crate) fn file_of(world: &World, entity: Entity) -> AbyssResult<[u64; 2]> {
    terrain_ref(world, entity).map(|terrain| terrain.data)
}

/// The Terrain on `entity`.
fn terrain_ref(world: &World, entity: Entity) -> AbyssResult<&Terrain> {
    let found =
        world.get_entity(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    found.get::<Terrain>().ok_or_else(|| not_present(world, entity))
}

/// That `entity` has no Terrain.
fn not_present(world: &World, entity: Entity) -> AbyssError {
    AbyssError::ComponentNotPresent {
        entity: entity.to_bits(),
        component: world.component_id::<Terrain>().map_or(u32::MAX, |id| id.index() as u32),
    }
}

/// A file's identity as text, for a message.
fn file_text(file: [u64; 2]) -> String {
    crate::asset::index::FileId(crate::audio::file_of(file)).text()
}

// ---- Kept among its choices --------------------------------------------------------------------

/// Whether `component` is the Terrain.
pub(crate) fn is_terrain(world: &World, component: ComponentId) -> bool {
    crate::component::is_component::<Terrain>(world, component)
}

/// Whether two entities' Terrains have the same layers, or neither has a Terrain
/// (`crate::implied`).
pub(crate) fn same_layers(world: &World, entity: Entity, other: Entity) -> bool {
    let layers = |entity| world.get::<Terrain>(entity).map(|terrain| terrain.layers.as_slice());
    match (layers(entity), layers(other)) {
        (Some(layers), Some(others)) => alike(layers, others),
        (layers, others) => layers.is_none() && others.is_none(),
    }
}

/// Whether two lists of layers are the same, a tint by its color however it is held: one read
/// back from a scene is linear, and a new layer's is sRGB, which `Color` holds unequal.
fn alike(layers: &[TerrainLayer], others: &[TerrainLayer]) -> bool {
    layers.len() == others.len()
        && layers.iter().zip(others).all(|(layer, other)| {
            layer.color_map == other.color_map
                && layer.normal_map == other.normal_map
                && layer.mask_map == other.mask_map
                && LinearRgba::from(layer.tint) == LinearRgba::from(other.tint)
                && layer.tile_size == other.tile_size
                && layer.metallic == other.metallic
                && layer.roughness == other.roughness
        })
}

/// A Terrain's layers as a scene keeps them: a list, each a map of its images, as a sprite's is
/// written, and its numbers - `{"color": ..., "normal": ..., "mask": ..., "tint": [r, g, b, a],
/// "tileSize": [x, z], "metallic": m, "roughness": r}`, its tint linear - and `null` for none, as a
/// list of nothing would read as a list of no numbers. `None` for an entity with no Terrain, and
/// for an image the engine neither made nor read from a file.
pub(crate) fn layers_choice(
    world: &World,
    registry: &AssetRegistry,
    entity: Entity,
) -> Option<String> {
    let terrain = world.get_entity(entity).ok()?.get::<Terrain>()?;
    let none = Handle::default();
    let mut written = Vec::with_capacity(terrain.layers.len());
    for layer in &terrain.layers {
        let image = |handle: &Handle<Image>| crate::sprite::image_written(registry, handle, &none);
        let tint = LinearRgba::from(layer.tint).to_f32_array();
        written.push(serde_json::json!({
            "color": image(&layer.color_map)?,
            "normal": image(&layer.normal_map)?,
            "mask": image(&layer.mask_map)?,
            "tint": tint,
            "tileSize": [layer.tile_size.x, layer.tile_size.y],
            "metallic": layer.metallic,
            "roughness": layer.roughness,
        }));
    }
    Some(if written.is_empty() {
        "null".to_owned()
    } else {
        serde_json::Value::Array(written).to_string()
    })
}

/// Gives a Terrain the layers `json` lists, as [`layers_choice`] writes them: none for `null`; a
/// number left out is a new layer's.
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`] for JSON listing no layers that way, or more than
/// [`data::MAX_LAYERS`]; what reading an image refuses; [`AbyssError::EntityNotFound`] for an
/// entity that is gone, and [`AbyssError::ComponentNotPresent`] for one with no Terrain.
pub(crate) fn choose_layers(
    world: &mut World,
    registry: &mut AssetRegistry,
    entity: Entity,
    json: &str,
) -> AbyssResult<()> {
    let invalid = |why: &str| AbyssError::InvalidChoice(format!("a Terrain's layer {why}: {json}"));
    let value: serde_json::Value =
        serde_json::from_str(json).map_err(|_| invalid("list is not JSON"))?;
    let listed = match &value {
        serde_json::Value::Null => &Vec::new(),
        serde_json::Value::Array(listed) => listed,
        _ => return Err(invalid("list is not a list")),
    };
    if listed.len() > data::MAX_LAYERS {
        return Err(invalid(&format!(
            "list has {}, and a Terrain blends up to {}",
            listed.len(),
            data::MAX_LAYERS
        )));
    }

    let mut layers = Vec::with_capacity(listed.len());
    for written in listed {
        let fields = written.as_object().ok_or_else(|| invalid("is not a map"))?;
        let mut image = |key: &str| -> AbyssResult<Handle<Image>> {
            let named = fields.get(key).unwrap_or(&serde_json::Value::Null);
            let (id, _) = crate::sprite::image_named(world, registry, named, &invalid)?;
            if id == crate::asset::NO_ASSET { Ok(Handle::default()) } else { registry.image(id) }
        };
        let (color_map, normal_map, mask_map) = (image("color")?, image("normal")?, image("mask")?);
        let made = TerrainLayer::default();
        let number = |key: &str, otherwise: f32| -> AbyssResult<f32> {
            match fields.get(key) {
                None => Ok(otherwise),
                Some(value) => value
                    .as_f64()
                    .map(|number| number as f32)
                    .filter(|number| number.is_finite())
                    .ok_or_else(|| invalid(&format!("has a {key} that is no number"))),
            }
        };
        let numbers = |key: &str, count: usize| -> AbyssResult<Option<Vec<f32>>> {
            let Some(value) = fields.get(key) else {
                return Ok(None);
            };
            let listed = value
                .as_array()
                .filter(|listed| listed.len() == count)
                .ok_or_else(|| invalid(&format!("has a {key} that is not {count} numbers")))?;
            listed
                .iter()
                .map(|number| {
                    number
                        .as_f64()
                        .map(|number| number as f32)
                        .filter(|number| number.is_finite())
                        .ok_or_else(|| invalid(&format!("has a {key} that is not {count} numbers")))
                })
                .collect::<AbyssResult<Vec<f32>>>()
                .map(Some)
        };
        let tint = match numbers("tint", 4)? {
            Some(tint) => Color::LinearRgba(LinearRgba::new(tint[0], tint[1], tint[2], tint[3])),
            None => made.tint,
        };
        let tile_size = match numbers("tileSize", 2)? {
            Some(size) => Vec2::new(size[0], size[1]),
            None => made.tile_size,
        };
        layers.push(TerrainLayer {
            color_map,
            normal_map,
            mask_map,
            tint,
            tile_size,
            metallic: number("metallic", made.metallic)?.clamp(0.0, 1.0),
            roughness: number("roughness", made.roughness)?.clamp(0.0, 1.0),
        });
    }

    let absent = not_present(world, entity);
    let mut found =
        world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    let mut terrain = found.get_mut::<Terrain>().ok_or(absent)?;
    if !alike(&terrain.layers, &layers) {
        terrain.layers = layers;
    }
    Ok(())
}

// ---- From a game's Rust ------------------------------------------------------------------------

/// What a game's Rust systems read of Terrains: the ground's height, which way is up, and which
/// layer is most there, under a place in the world.
///
/// ```ignore
/// fn stand(terrains: GameTerrains, ground: Single<Entity, With<Ground>>, mut walkers: Query<&mut Transform, With<Walker>>) {
///     for mut place in &mut walkers {
///         if let Some(height) = terrains.height_at(*ground, place.translation) {
///             place.translation.y = height;
///         }
///     }
/// }
/// ```
#[derive(SystemParam)]
pub struct GameTerrains<'w, 's> {
    terrains: Query<'w, 's, (&'static Terrain, &'static GlobalTransform)>,
    files: Option<Res<'w, TerrainFiles>>,
}

impl GameTerrains<'_, '_> {
    /// The terrain and where it stands, where its file is read.
    fn read(&self, entity: Entity) -> Option<(Affine3A, Vec3, &TerrainData)> {
        let (terrain, global) = self.terrains.get(entity).ok()?;
        let held = self.files.as_deref()?.peek(terrain.data)?;
        Some((global.affine(), terrain.size, &held.data))
    }

    /// The height of the ground of the Terrain on `entity` under `point` in the world; none for an
    /// entity with no Terrain, or one whose file is not read yet.
    pub fn height_at(&self, entity: Entity, point: Vec3) -> Option<f32> {
        let (affine, size, data) = self.read(entity)?;
        Some(ground_at(affine, size, data, point).y)
    }

    /// Which way is up from the ground of the Terrain on `entity` under `point`, in the world; as
    /// [`height_at`](Self::height_at) says none.
    pub fn normal_at(&self, entity: Entity, point: Vec3) -> Option<Vec3> {
        let (affine, size, data) = self.read(entity)?;
        Some(up_at(affine, size, data, point))
    }

    /// Which of the Terrain on `entity`'s layers is most there under `point`; as
    /// [`height_at`](Self::height_at) says none.
    pub fn layer_at(&self, entity: Entity, point: Vec3) -> Option<u32> {
        let (affine, size, data) = self.read(entity)?;
        Some(most_at(affine, size, data, point))
    }
}
