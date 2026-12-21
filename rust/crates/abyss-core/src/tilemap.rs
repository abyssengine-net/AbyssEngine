//! Tilemaps: a grid of tiles, each a slice of one image cut into a grid, drawn among sprites.
//!
//! # What it holds
//!
//! [`Tilemap`] is what a person sets and a scene saves: the tile size in units, the image its
//! tiles are slices of (its tile set), its tint, its sorting layer and order among sprites, and
//! its tiles. A level's layer is an entity with a Tilemap; a background, ground and foreground are
//! three, drawn in order by their layers and orders like sprites.
//!
//! # Its tiles, as text
//!
//! A cell is a whole number of tiles along X and up Y from its entity, the tile at `(0, 0)`
//! filling the square from the entity's origin to one tile along each. Each holds a slice of the
//! tile set, by the slice's id (so recutting the image or reordering its slices keeps every tile
//! on its slice), flipped horizontally or vertically, or nothing. They are kept in
//! [`Tilemap::tiles`] as a line of text a scene saves like any text ([`Tiles`]): the slices used,
//! then each [`CHUNK`] by [`CHUNK`] square of cells that holds any. The Inspector does not show
//! it; the editor paints it, and game code sets and reads tiles by position ([`set_tiles`],
//! [`tile_at`], [`GameTilemaps`]).
//!
//! The engine keeps each Tilemap's tiles as read, in step with its text whatever else changes it
//! (`TilemapDrawn`), so a tile is read without reading the text, and a change writes only the
//! squares it changed (`Tiles::rewrite`): a call costs the same on a large map as on a small one.
//!
//! # Drawn a square at a time
//!
//! Each square of cells holding tiles is one mesh, on an engine entity ([`TileChunk`]), drawn as a
//! Bevy 2D mesh with the engine's tile material ([`TileMaterial`]), the tile set tinted, among
//! sprites by the Tilemap's layer and order (`crate::sprite::sorting`). A square is rebuilt only
//! when its cells, the tile set, its slices or the tile size change, so a still Tilemap costs
//! nothing per frame. Each tile is its slice of the image, by the slice's rectangle in the source
//! as the image's sheet has it (`crate::sprite::sheet`), and never samples a texel past it
//! ([`TILE_SHADER`]); it is sampled as the image's import says, so a pixel-art tile set imported
//! with Point filtering stays crisp. A Tilemap whose tile set's slices the world does not have yet
//! waits for them.
//!
//! A square's entity is not a child of its Tilemap's, which would list it in the hierarchy and
//! save it in the scene: it follows its Tilemap's transform, visibility and render layers, as a
//! flat particle emitter's mesh follows its emitter. Bevy computes no bounds for a 2D mesh
//! (bevy_camera 0.20.1, `src/visibility/mod.rs:557-592` bounds 3D meshes only), so each square
//! gets its own, and one outside every camera's view is not drawn.
//!
//! # Its tile set, kept like a sprite's image
//!
//! [`Tilemap::tileset`] is a handle, which reflection cannot serialize. So, like a sprite's image
//! ([`crate::sprite`]), the engine keeps it among the Tilemap's choices, at [`TILESET_CHOICE`]:
//! `null` for none, and `{"image":"sprites/tiles.png","guid":"..."}` for a file.

use bevy_app::{App, PostUpdate};
use bevy_asset::{Asset, AssetServer, Assets, Handle, RenderAssetUsages};
use bevy_camera::primitives::MeshAabb;
use bevy_camera::visibility::{RenderLayers, Visibility, VisibilitySystems};
use bevy_color::{Color, ColorToComponents};
use std::collections::{BTreeMap, BTreeSet};
use std::ops::Range;
use std::sync::atomic::{AtomicU64, Ordering};

use bevy_ecs::change_detection::{CheckChangeTicks, Tick};
use bevy_ecs::component::ComponentId;
use bevy_ecs::prelude::*;
use bevy_ecs::system::{SystemChangeTick, SystemParam};
use bevy_image::Image;
use bevy_math::{IVec2, URect, UVec2, Vec2, Vec4};
use bevy_mesh::{Indices, Mesh, Mesh2d, PrimitiveTopology};
use bevy_platform::collections::{HashMap, HashSet};
use bevy_reflect::prelude::ReflectDefault;
use bevy_reflect::{Reflect, TypePath};
use bevy_render::render_resource::AsBindGroup;
use bevy_shader::{Shader, ShaderRef};
use bevy_sprite_render::{AlphaMode2d, Material2d, MeshMaterial2d};
use bevy_transform::components::{GlobalTransform, Transform};

use crate::asset::AssetRegistry;
use crate::engine::EngineOwned;
use crate::hint::{ColorUsage, HideInInspector, SortingLayerRef, Tooltip};
use crate::render::{Showing, Shown, seen_now};
use crate::sprite::SortingOrder;
use crate::sprite::sheet::{Sheet, SpriteSheets};
use crate::{AbyssError, AbyssResult};

mod outline;
#[cfg(test)]
mod tests;

pub use outline::{
    DEFAULT_SMOOTHING, SliceShape, TileShape, outline_of, shaped_outline_of, trace_picture,
};

/// Where a Tilemap keeps its tile set among its choices.
pub const TILESET_CHOICE: &str = "tileset";

/// How many cells a side of a square of them is, drawn as one mesh and written as one piece.
pub const CHUNK: i32 = 16;

/// The cells of a square.
const CELLS: usize = (CHUNK * CHUNK) as usize;

/// A cell's bit flipping its tile across.
const FLIP_X: u16 = 1 << 15;

/// A cell's bit flipping its tile up.
const FLIP_Y: u16 = 1 << 14;

/// A cell's bits saying which of the slices used it holds, one past its place in the list; zero
/// for none.
const INDEX: u16 = (1 << 14) - 1;

/// A grid of tiles, each a slice of its tile set. See the module's notes.
#[derive(Component, Reflect, Clone, Debug, PartialEq)]
#[reflect(Component, Default, Clone)]
#[require(Transform, Visibility)]
pub struct Tilemap {
    /// How wide and tall a tile is, in units; zero each way it is its tile set's own, a tile's
    /// pixels over its Pixels Per Unit ([`cell_size`]).
    #[reflect(@Tooltip("How wide and tall a tile is, in units; 0 for its tile set's own: a tile's pixels over its Pixels Per Unit, so a 16-pixel tile at 32 pixels per unit is half a unit."))]
    pub tile_size: Vec2,
    /// The image its tiles are slices of, cut into a grid in the Sprite Editor. Kept by the world
    /// as one of its choices, as a sprite's image is.
    pub tileset: Handle<Image>,
    /// What every tile is tinted.
    #[reflect(@ColorUsage(true, false))]
    #[reflect(@Tooltip("What every tile is tinted: white draws them as they are."))]
    pub color: Color,
    /// Its sorting layer, by the identity the project's list gives it, as a sprite's is.
    #[reflect(@SortingLayerRef)]
    #[reflect(@Tooltip("The sorting layer it is drawn in among sprites."))]
    pub sorting_layer: u32,
    /// Its order in that layer, a higher one drawn over a lower one.
    #[reflect(@Tooltip("Its order in its layer; a higher one is drawn over a lower one."))]
    pub order_in_layer: i32,
    /// Its tiles, as a scene keeps them ([`Tiles`]); painted in the editor and set from code.
    #[reflect(@HideInInspector)]
    pub tiles: String,
}

impl Default for Tilemap {
    /// Its tile set's own size a tile, no tile set, white, on the Default layer, and no tiles.
    fn default() -> Self {
        Self {
            tile_size: Vec2::ZERO,
            tileset: Handle::default(),
            color: Color::WHITE,
            sorting_layer: crate::sprite::DEFAULT_LAYER,
            order_in_layer: 0,
            tiles: String::new(),
        }
    }
}

/// What a cell holds: a slice of the tile set, by its identity, flipped across or up.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub struct Tile {
    /// The slice's identity.
    pub slice: u64,
    /// Whether it is flipped across, its left on the right.
    pub flip_x: bool,
    /// Whether it is flipped up, its top at the bottom.
    pub flip_y: bool,
}

impl Tile {
    /// The slice of identity `slice`, as it is.
    pub fn of(slice: u64) -> Self {
        Self { slice, flip_x: false, flip_y: false }
    }

    /// The tile a cell's bits say, among the slices `slices`; none for an empty cell.
    fn read(held: u16, slices: &[u64]) -> Option<Self> {
        let index = held & INDEX;
        (index != 0).then(|| Self {
            slice: slices[usize::from(index) - 1],
            flip_x: held & FLIP_X != 0,
            flip_y: held & FLIP_Y != 0,
        })
    }
}

/// A cell and what it holds, as a game's code says them across the C ABI: where it is, the slice's
/// identity, zero for none, and its flips, [`TileCell::FLIP_X`] and [`TileCell::FLIP_Y`].
#[repr(C)]
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct TileCell {
    /// How many tiles along X from the Tilemap's origin.
    pub x: i32,
    /// How many tiles up Y.
    pub y: i32,
    /// The slice's identity, zero for none.
    pub slice: u64,
    /// Its flips.
    pub flags: u32,
    /// Nothing: the layout's padding.
    pub reserved: u32,
}

impl TileCell {
    /// The flag flipping a tile across.
    pub const FLIP_X: u32 = 1;
    /// The flag flipping a tile up.
    pub const FLIP_Y: u32 = 1 << 1;

    /// The cell at `cell`, holding `tile`.
    pub fn of(cell: IVec2, tile: Option<Tile>) -> Self {
        let tile = tile.unwrap_or(Tile { slice: 0, flip_x: false, flip_y: false });
        Self {
            x: cell.x,
            y: cell.y,
            slice: tile.slice,
            flags: if tile.flip_x { Self::FLIP_X } else { 0 }
                | if tile.flip_y { Self::FLIP_Y } else { 0 },
            reserved: 0,
        }
    }

    /// Where it is and what it holds.
    pub fn placed(&self) -> (IVec2, Option<Tile>) {
        let tile = (self.slice != 0).then_some(Tile {
            slice: self.slice,
            flip_x: self.flags & Self::FLIP_X != 0,
            flip_y: self.flags & Self::FLIP_Y != 0,
        });
        (IVec2::new(self.x, self.y), tile)
    }
}

/// A Tilemap's tiles: the slices used, and each square of cells holding any, by where it is.
///
/// Written as text ([`Tiles::write`], [`Tiles::parse`]): nothing for none; otherwise `1`, the
/// slices used as sixteen hexadecimal digits each, and each square as where it is, in squares, and
/// its cells - a cell two bytes, little-endian, row by row from the bottom left: its top bit
/// flipping its tile across, the next flipping it up, the rest one past the slice's place among
/// those used, zero for none - in base64, all parted by `|`:
/// `1|014707d082460a1c,97e3ac76c99fa05f|0,0:AQACAA...|-1,0:...`.
#[derive(Clone, Debug, Default, PartialEq)]
pub struct Tiles {
    slices: Vec<u64>,
    chunks: std::collections::BTreeMap<(i32, i32), Box<[u16; CELLS]>>,
}

impl Tiles {
    /// The tiles `text` writes, as [`Tiles::write`] writes them.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidTiles`] for text that is not, saying why.
    pub fn parse(text: &str) -> AbyssResult<Self> {
        let invalid = |why: &str| AbyssError::InvalidTiles(why.to_owned());
        let mut tiles = Self::default();
        if text.is_empty() {
            return Ok(tiles);
        }

        let mut parts = text.split('|');
        if parts.next() != Some("1") {
            return Err(invalid("they are written as no version this engine reads"));
        }

        let slices = parts.next().ok_or_else(|| invalid("they name no slices"))?;
        for slice in slices.split(',').filter(|slice| !slice.is_empty()) {
            let id = crate::sprite::sheet::parse_id(slice)
                .ok_or_else(|| invalid("they name a slice by no identity"))?;
            tiles.slices.push(id);
        }

        for chunk in parts {
            let placed = chunk.split_once(':').and_then(|(at, cells)| {
                let (x, y) = at.split_once(',')?;
                Some(((x.parse::<i32>().ok()?, y.parse::<i32>().ok()?), cells))
            });
            let (place, cells) =
                placed.ok_or_else(|| invalid("a square of them is at no place"))?;
            let bytes =
                base64_decode(cells).ok_or_else(|| invalid("a square of them is not base64"))?;
            if bytes.len() != CELLS * 2 {
                return Err(invalid("a square of them holds the wrong number of cells"));
            }

            let mut square = Box::new([0u16; CELLS]);
            for (cell, pair) in square.iter_mut().zip(bytes.as_chunks::<2>().0) {
                *cell = u16::from_le_bytes(*pair);
                if usize::from(*cell & INDEX) > tiles.slices.len() {
                    return Err(invalid("a cell holds a slice they do not name"));
                }
            }
            tiles.chunks.insert(place, square);
        }

        Ok(tiles)
    }

    /// The text these tiles are kept as: the slices still held, in the order first held, and the
    /// squares holding any.
    pub fn write(&self) -> String {
        self.text(&Written::of(self))
    }

    /// The text these tiles are as `written` says: the slices it names, and each square it holds.
    fn text(&self, written: &Written) -> String {
        if written.squares.is_empty() {
            return String::new();
        }

        let numbers = written.numbers(self.slices.len());
        let ids: Vec<String> = written
            .named
            .iter()
            .map(|&index| crate::sprite::sheet::id_text(self.slices[usize::from(index) - 1]))
            .collect();
        let mut text = format!("1|{}", ids.join(","));
        for &place in written.squares.keys() {
            self.push_square(&mut text, place, &numbers);
        }
        text
    }

    /// Writes the square at `place` onto `text`, its slices by the numbers `numbers` gives them.
    fn push_square(&self, text: &mut String, place: (i32, i32), numbers: &[u16]) {
        let mut bytes = Vec::with_capacity(CELLS * 2);
        for &cell in self.chunks[&place].iter() {
            let index = cell & INDEX;
            let written =
                if index == 0 { 0 } else { (cell & !INDEX) | numbers[usize::from(index)] };
            bytes.extend_from_slice(&written.to_le_bytes());
        }
        let (x, y) = place;
        text.push_str(&format!("|{x},{y}:{}", base64_encode(&bytes)));
    }

    /// What makes `text` - which [`Tiles::write`] wrote as `written` says before the squares at
    /// `changed` changed - what it writes now: those squares alone, where the slices the text names
    /// are still the same, and the whole of it otherwise, or where `written` is not known.
    /// `written` is made what the text is then.
    fn rewrite(
        &self,
        text: &str,
        written: &mut Option<Written>,
        changed: &BTreeSet<(i32, i32)>,
    ) -> Rewrite {
        let Some(was) = written.as_mut() else {
            let now = Written::of(self);
            let whole = self.text(&now);
            *written = Some(now);
            return Rewrite::Whole(whole);
        };

        // Where each changed square is in the text as it is, or would go, and how long it is
        // there: a square is `|x,y:` and its cells, every square's the same length.
        let named_end = text.get(2..).and_then(|rest| rest.find('|')).map(|at| at + 2);
        let mut found = Vec::with_capacity(changed.len());
        let mut next = changed.iter().copied().peekable();
        let mut at = named_end.unwrap_or(text.len());
        for &place in was.squares.keys() {
            while let Some(before) = next.next_if(|&changed| changed < place) {
                found.push((before, at..at));
            }
            let length = square_len(place);
            if next.next_if_eq(&place).is_some() {
                found.push((place, at..at + length));
            }
            at += length;
        }
        found.extend(next.map(|after| (after, at..at)));

        for &place in changed {
            match self.chunks.get(&place).map(|square| held_in(square)) {
                Some(held) if !held.is_empty() => was.squares.insert(place, held),
                _ => was.squares.remove(&place),
            };
        }
        let named = named_by(&was.squares);
        if named != was.named || was.squares.is_empty() || named_end.is_none() {
            was.named = named;
            return Rewrite::Whole(self.text(was));
        }

        let numbers = was.numbers(self.slices.len());
        let squares = found
            .into_iter()
            .rev()
            .map(|(place, range)| {
                let mut square = String::new();
                if was.squares.contains_key(&place) {
                    self.push_square(&mut square, place, &numbers);
                }
                (range, square)
            })
            .collect();
        Rewrite::Squares(squares)
    }

    /// What the cell at `cell` holds.
    pub fn get(&self, cell: IVec2) -> Option<Tile> {
        let (place, at) = split(cell);
        Tile::read(self.chunks.get(&place)?[at], &self.slices)
    }

    /// Puts `tile` in the cell at `cell`, or nothing there: the square it is in, where that changed
    /// it.
    pub fn set(&mut self, cell: IVec2, tile: Option<Tile>) -> Option<(i32, i32)> {
        let (place, at) = split(cell);
        let written = match tile {
            None => 0,
            Some(tile) => {
                let index = match self.slices.iter().position(|&id| id == tile.slice) {
                    Some(found) => found + 1,
                    None => {
                        self.slices.push(tile.slice);
                        self.slices.len()
                    }
                };
                (index as u16 & INDEX)
                    | if tile.flip_x { FLIP_X } else { 0 }
                    | if tile.flip_y { FLIP_Y } else { 0 }
            }
        };

        let square = match self.chunks.get_mut(&place) {
            Some(square) => square,
            None if written == 0 => return None,
            None => self.chunks.entry(place).or_insert_with(|| Box::new([0; CELLS])),
        };
        if square[at] == written {
            return None;
        }
        square[at] = written;
        Some(place)
    }

    /// Every cell holding a tile, and its tile, a square at a time.
    pub fn iter(&self) -> impl Iterator<Item = (IVec2, Tile)> + '_ {
        self.chunks.keys().flat_map(move |&place| {
            let corner = IVec2::new(place.0, place.1) * CHUNK;
            self.square(place).map(move |(cell, tile)| (corner + cell, tile))
        })
    }

    /// Whether no cell holds a tile.
    pub fn is_empty(&self) -> bool {
        self.chunks.values().all(|square| square.iter().all(|&cell| cell & INDEX == 0))
    }

    /// The squares holding cells, by where each is.
    fn squares(&self) -> impl Iterator<Item = (i32, i32)> + '_ {
        self.chunks.keys().copied()
    }

    /// The cells of the square at `place` holding tiles, each by where it is in the square, and its
    /// tile.
    fn square(&self, place: (i32, i32)) -> impl Iterator<Item = (IVec2, Tile)> + '_ {
        self.chunks.get(&place).into_iter().flat_map(move |square| {
            square.iter().enumerate().filter_map(move |(at, &held)| {
                let cell = IVec2::new(at as i32 % CHUNK, at as i32 / CHUNK);
                Tile::read(held, &self.slices).map(|tile| (cell, tile))
            })
        })
    }
}

/// The square a cell is in, and its place in the square, row by row from the bottom left.
fn split(cell: IVec2) -> ((i32, i32), usize) {
    let place = (cell.x.div_euclid(CHUNK), cell.y.div_euclid(CHUNK));
    let at = cell.y.rem_euclid(CHUNK) * CHUNK + cell.x.rem_euclid(CHUNK);
    (place, at as usize)
}

/// How tiles are written as text ([`Tiles::write`]), kept so that a change writes again only the
/// squares it changed: each square written, with the slices it holds in the order they first
/// appear in it, and the slices the text names, in the order they first appear in the text - each
/// slice by its place among [`Tiles`]' own, from one.
#[derive(Clone, Debug, Default, PartialEq)]
struct Written {
    squares: BTreeMap<(i32, i32), Vec<u16>>,
    named: Vec<u16>,
}

impl Written {
    /// How `tiles` are written.
    fn of(tiles: &Tiles) -> Self {
        let squares: BTreeMap<(i32, i32), Vec<u16>> = tiles
            .chunks
            .iter()
            .map(|(&place, square)| (place, held_in(square)))
            .filter(|(_, held)| !held.is_empty())
            .collect();
        let named = named_by(&squares);
        Self { squares, named }
    }

    /// Each slice's number in the text, from one, by its place among the tiles' `slices`: zero
    /// for one the text does not name.
    fn numbers(&self, slices: usize) -> Vec<u16> {
        let mut numbers = vec![0; slices + 1];
        for (number, &index) in self.named.iter().enumerate() {
            numbers[usize::from(index)] = number as u16 + 1;
        }
        numbers
    }
}

/// The slices a square holds, by their places among its tiles' slices, in the order they first
/// appear in it.
fn held_in(square: &[u16; CELLS]) -> Vec<u16> {
    let mut held = Vec::new();
    for &cell in square {
        let index = cell & INDEX;
        if index != 0 && !held.contains(&index) {
            held.push(index);
        }
    }
    held
}

/// The slices text holding `squares` names, in the order they first appear in it.
fn named_by(squares: &BTreeMap<(i32, i32), Vec<u16>>) -> Vec<u16> {
    let mut seen: HashSet<u16> = HashSet::default();
    squares.values().flatten().copied().filter(|&index| seen.insert(index)).collect()
}

/// How long the square at `place` is written: `|x,y:` and its cells in base64.
fn square_len(place: (i32, i32)) -> usize {
    let digits = |number: i32| number.unsigned_abs().checked_ilog10().map_or(1, |log| log + 1);
    let sign = |number: i32| u32::from(number < 0);
    let place = 3 + digits(place.0) + sign(place.0) + digits(place.1) + sign(place.1);
    place as usize + (CELLS * 2).div_ceil(3) * 4
}

/// What a change to tiles makes of their text: the whole of it written again, or squares of it,
/// each a range of the text and what goes there in its place, from the last.
#[derive(Debug, PartialEq)]
enum Rewrite {
    Whole(String),
    Squares(Vec<(Range<usize>, String)>),
}

impl Rewrite {
    /// Makes `text` what it says.
    fn apply(&self, text: &mut String) {
        match self {
            Self::Whole(whole) => text.clone_from(whole),
            Self::Squares(squares) => {
                for (range, square) in squares {
                    text.replace_range(range.clone(), square);
                }
            }
        }
    }
}

const BASE64: &[u8; 64] = b"ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";

fn base64_encode(bytes: &[u8]) -> String {
    let mut text = String::with_capacity(bytes.len().div_ceil(3) * 4);
    for group in bytes.chunks(3) {
        let n = (u32::from(group[0]) << 16)
            | (u32::from(*group.get(1).unwrap_or(&0)) << 8)
            | u32::from(*group.get(2).unwrap_or(&0));
        for (i, shift) in [18, 12, 6, 0].into_iter().enumerate() {
            text.push(if i <= group.len() {
                BASE64[(n >> shift & 63) as usize] as char
            } else {
                '='
            });
        }
    }
    text
}

fn base64_decode(text: &str) -> Option<Vec<u8>> {
    let text = text.as_bytes();
    if !text.len().is_multiple_of(4) {
        return None;
    }
    let value = |c: u8| BASE64.iter().position(|&b| b == c).map(|v| v as u32);
    let mut bytes = Vec::with_capacity(text.len() / 4 * 3);
    for group in text.chunks(4) {
        let padding = group.iter().rev().take_while(|&&c| c == b'=').count();
        if padding > 2 {
            return None;
        }
        let mut n = 0u32;
        for &c in group {
            n = (n << 6) | if c == b'=' { 0 } else { value(c)? };
        }
        let made = [(n >> 16) as u8, (n >> 8) as u8, n as u8];
        bytes.extend_from_slice(&made[..3 - padding]);
    }
    Some(bytes)
}

// ---- Drawn -------------------------------------------------------------------------------------

/// One square of a Tilemap's cells, drawn: an entity of the engine's, where its Tilemap is,
/// carrying the square's mesh. See the module's notes.
#[derive(Component, Clone, Copy, Debug, PartialEq, Eq)]
pub struct TileChunk {
    /// The entity whose Tilemap it draws a square of.
    pub tilemap: Entity,
    /// Which square, in squares from the Tilemap's origin.
    pub place: IVec2,
}

/// What a Tilemap's squares are drawn with: its tile set, tinted by its color, each tile kept to
/// its slice by [`TILE_SHADER`].
#[derive(Asset, AsBindGroup, TypePath, Clone, Debug)]
pub struct TileMaterial {
    /// What every tile is tinted, in linear light.
    #[uniform(0)]
    pub tint: Vec4,
    /// The tile set.
    #[texture(1)]
    #[sampler(2)]
    pub tileset: Handle<Image>,
}

impl Material2d for TileMaterial {
    fn fragment_shader() -> ShaderRef {
        ShaderRef::Handle(TILE_SHADER)
    }

    fn alpha_mode(&self) -> AlphaMode2d {
        AlphaMode2d::Blend
    }
}

/// The engine's shader for tiles: a tile's slice of its tile set, tinted, and mapped as Bevy's
/// color material maps a 2D mesh for a camera that is not in HDR.
///
/// A pixel on a tile's edge is shaded where its middle is, which with MSAA may be past the tile:
/// its UV runs on into the next slice of the tile set, which showed as a line of a wall's edge
/// between two tiles of ground. So each tile's corners carry its slice's rectangle of the tile set
/// as their color, which Bevy's 2D vertex stage passes on as it is (bevy_sprite_render 0.20.1,
/// `src/mesh2d/mesh2d.wesl:42`), and the UV is kept to the middle of the slice's edge texels.
pub const TILE_SHADER: Handle<Shader> =
    bevy_asset::uuid_handle!("5d2b8e14-7a63-4f09-b8c1-3e6a9d0f2c57");

const TILE_SHADER_SOURCE: &str = "import bevy_sprite_render::mesh2d::{
    vertex_output::VertexOutput,
    view_bindings::view,
};
@if(TONEMAP_IN_SHADER)
import bevy_core_pipeline::tonemapping;
@if(SRGB_OUTPUT)
import bevy_render::color_operations::linear_to_srgb;
@if(OKLAB_OUTPUT)
import bevy_render::color_operations::linear_rgb_to_oklab;

@group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> tint: vec4<f32>;
@group(constants::MATERIAL_BIND_GROUP) @binding(1) var tileset: texture_2d<f32>;
@group(constants::MATERIAL_BIND_GROUP) @binding(2) var tileset_sampler: sampler;

@fragment
fn fragment(in: VertexOutput) -> @location(0) vec4<f32> {
    var uv = in.uv;
    @if(VERTEX_COLORS) {
        // The slice's least corner and its greatest, as UVs.
        let half = vec2<f32>(0.5) / vec2<f32>(textureDimensions(tileset));
        uv = clamp(uv, in.color.xy + half, in.color.zw - half);
    }
    var color = textureSample(tileset, tileset_sampler, uv) * tint;
    @if(TONEMAP_IN_SHADER)
    color = tonemapping::tone_mapping(color, view.color_grading);
    @if(SRGB_OUTPUT)
    color = vec4(linear_to_srgb(color.rgb), color.a);
    @if(OKLAB_OUTPUT)
    color = vec4(linear_rgb_to_oklab(color.rgb), color.a);
    return color;
}
";

/// Puts the tile shader where [`TileMaterial`] finds it, last, after every plugin that might have
/// made the collection again; as the particles' shaders are put.
struct TileShaders;

impl bevy_app::Plugin for TileShaders {
    fn build(&self, _: &mut App) {}

    fn finish(&self, app: &mut App) {
        if let Some(mut shaders) = app.world_mut().get_resource_mut::<Assets<Shader>>() {
            shaders
                .insert(
                    TILE_SHADER.id(),
                    Shader::from_wesl(TILE_SHADER_SOURCE, "embedded://abyss_core/tile.wesl"),
                )
                .ok();
        }
    }
}

/// What the engine keeps of each Tilemap, by its entity: its tiles as read, so that a tile is read
/// and set without reading or writing its whole text, and what it draws of one. Beside the entities
/// rather than on them, so a Tilemap carries nothing the person did not give it - nothing the
/// inspector cannot describe, and no move to another table as it is first drawn.
#[derive(Resource, Default)]
pub(crate) struct DrawnTilemaps(HashMap<Entity, TilemapDrawn>);

/// What the engine keeps of a Tilemap: its tiles and the text they are, in step with its own -
/// whatever else changes it, a change to the Tilemap after `synced` has the texts compared, and the
/// tiles read again where they differ - and as it draws it, the squares to make again, those drawn
/// and the material they share, and what they were made with.
#[derive(Default)]
pub(crate) struct TilemapDrawn {
    /// The text the tiles were read from or written as.
    source: String,
    tiles: Tiles,
    /// Why `source` cannot be read, where it cannot: the tiles are then those read before it.
    unreadable: Option<String>,
    /// The Tilemap's change tick once `source` was last its text. Any change after it has a tick
    /// newer: one made in a system is the system's own tick, and after a change made outside one,
    /// the world's tick is moved on ([`with_kept`]).
    synced: Tick,
    /// How `source` is written, once the engine has written it, so that a change to the tiles
    /// writes only the squares it changed.
    written: Option<Written>,
    /// Which tiles these are: another number each time they change, never one the engine gave
    /// before, which what is made of them is kept by ([`KeptOutline`]).
    generation: u64,
    /// The squares made again at the next frame drawn.
    stale: HashSet<(i32, i32)>,
    /// Each square drawn, by where it is: its entity and its mesh.
    chunks: HashMap<(i32, i32), (Entity, Handle<Mesh>)>,
    material: Handle<TileMaterial>,
    /// The tile set's slices the squares were made with, as rectangles of a source this many pixels
    /// across; none until they are known.
    sheet: Option<(UVec2, Vec<(u64, URect)>)>,
    /// The tile size and tile set the squares were made for.
    made_for: Option<(Vec2, bevy_asset::AssetId<Image>)>,
}

/// The next of the numbers [`TilemapDrawn::generation`] is: one count for every world, so that no
/// two tiles the engine keeps are numbered alike.
static GENERATIONS: AtomicU64 = AtomicU64::new(1);

impl TilemapDrawn {
    /// What the engine keeps of a Tilemap whose text is `text`, last changed at `changed`.
    fn of(text: &str, changed: Tick) -> Self {
        let mut kept = Self::default();
        kept.read(text);
        kept.synced = changed;
        kept
    }

    /// Reads `text` as the tiles, every square of the old and the new made again: whether it could
    /// be, the tiles kept as they were where it could not.
    fn read(&mut self, text: &str) -> bool {
        let read = match Tiles::parse(text) {
            Ok(tiles) => {
                self.stale.extend(self.tiles.squares());
                self.stale.extend(tiles.squares());
                self.tiles = tiles;
                self.unreadable = None;
                true
            }
            Err(AbyssError::InvalidTiles(why)) => {
                self.unreadable = Some(why);
                false
            }
            Err(other) => {
                self.unreadable = Some(other.to_string());
                false
            }
        };
        text.clone_into(&mut self.source);
        self.written = None;
        self.generation = GENERATIONS.fetch_add(1, Ordering::Relaxed);
        read
    }

    /// Brought in step with the Tilemap's text, `text`, which a change at `changed` made last, as of
    /// `now`: read again where something changed it, and it is not the text the tiles are. Whether
    /// it was read again and could not be.
    fn follow(&mut self, text: &str, changed: Tick, now: Tick) -> bool {
        if !changed.is_newer_than(self.synced, now) {
            return false;
        }
        let unread = self.source != text && !self.read(text);
        self.synced = changed;
        unread
    }

    /// Why its text cannot be read, as an error: its tiles are not that text's.
    fn readable(&self) -> AbyssResult<()> {
        match &self.unreadable {
            Some(why) => Err(AbyssError::InvalidTiles(why.clone())),
            None => Ok(()),
        }
    }
}

/// What the engine keeps of the Tilemap on `entity` in `kept`, in step with it as of `now`, made
/// where there is none: refused where its text cannot be read.
fn kept_in_step<'a>(
    kept: &'a mut HashMap<Entity, TilemapDrawn>,
    entity: Entity,
    tilemap: &Tilemap,
    changed: Tick,
    now: Tick,
) -> AbyssResult<&'a mut TilemapDrawn> {
    let kept = kept
        .entry(entity)
        .and_modify(|kept| {
            kept.follow(&tilemap.tiles, changed, now);
        })
        .or_insert_with(|| TilemapDrawn::of(&tilemap.tiles, changed));
    kept.readable()?;
    Ok(kept)
}

/// Gives a world Tilemaps: the component, which a world with no renderer holds and saves as a drawn
/// one does, what the engine keeps of each, and what keeps the outline Physics 2D meets each by.
pub fn install(app: &mut App) {
    app.register_type::<Tilemap>();
    // Made here rather than as they are first asked for: a resource is an entity, and the first ask
    // comes from a game's system, in the middle of its chunks.
    app.init_resource::<KeptOutlines>();
    app.init_resource::<DrawnTilemaps>();
    app.add_systems(PostUpdate, (forget_tilemaps, read_tiles).chain().in_set(TilesRead));
    // Where drawing them reads them: after what places and animates every entity, whose systems
    // reach every component.
    app.configure_sets(
        PostUpdate,
        TilesRead
            .after(bevy_transform::TransformSystems::Propagate)
            .after(crate::parallax::ParallaxShift)
            .before(bevy_asset::AssetEventSystems),
    );
    app.add_observer(keep_ticks);
}

/// Where each Tilemap's tiles are read again, as their text changed, before they are drawn.
#[derive(SystemSet, Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub(crate) struct TilesRead;

/// Lets go of what the engine kept of each Tilemap it no longer finds: gone, its Tilemap taken off,
/// or left out of the world's queries as it is turned off or its scene unloads.
fn forget_tilemaps(tilemaps: Query<(), With<Tilemap>>, mut kept: ResMut<DrawnTilemaps>) {
    kept.0.retain(|entity, _| tilemaps.contains(*entity));
}

/// Keeps each Tilemap's tick from growing so old that it would read as newer than a change, as
/// Bevy keeps those of components (bevy_ecs 0.20.1, `src/change_detection/tick.rs:80`).
fn keep_ticks(check: On<CheckChangeTicks>, kept: Option<ResMut<DrawnTilemaps>>) {
    if let Some(mut kept) = kept {
        for drawn in kept.0.values_mut() {
            drawn.synced.check_tick(*check);
        }
    }
}

/// Gives a drawn world what draws its Tilemaps: their material and its shader, and [`drawing`].
pub(crate) fn install_rendering(app: &mut App) {
    if !app.is_plugin_added::<bevy_sprite_render::Material2dPlugin<TileMaterial>>() {
        app.add_plugins(bevy_sprite_render::Material2dPlugin::<TileMaterial>::default());
    }
    app.add_plugins(TileShaders);
    drawing(app);
}

/// What keeps each Tilemap's squares: after Bevy has placed every entity, so a square is where its
/// Tilemap is this frame, and before it says which meshes changed, so the renderer takes each mesh
/// the frame it is made (as `crate::particles::draw` says).
///
/// And before Bevy carries each entity's visibility to what it culls by, so a square made or shown
/// this frame is seen this frame: the two would otherwise run in either order, and a square made
/// would be culled for a frame as hidden.
fn drawing(app: &mut App) {
    app.add_systems(
        PostUpdate,
        (forget_chunks, draw_tiles)
            .chain()
            .after(TilesRead)
            .after(bevy_transform::TransformSystems::Propagate)
            .after(crate::parallax::ParallaxShift)
            .before(bevy_asset::AssetEventSystems)
            .before(VisibilitySystems::VisibilityPropagate),
    );
}

/// Takes away each square no Tilemap keeps, its Tilemap's kept tiles let go of
/// ([`forget_tilemaps`]), and the outlines of Tilemaps gone.
fn forget_chunks(
    mut commands: Commands,
    chunks: Query<(Entity, &TileChunk)>,
    tilemaps: Query<(), With<Tilemap>>,
    drawn: Res<DrawnTilemaps>,
    outlines: Option<ResMut<KeptOutlines>>,
) {
    if let Some(mut outlines) = outlines
        && outlines.kept.keys().any(|entity| !tilemaps.contains(*entity))
    {
        outlines.kept.retain(|entity, _| tilemaps.contains(*entity));
    }
    for (chunk, of) in &chunks {
        let kept = drawn.0.get(&of.tilemap).is_some_and(|drawn| {
            drawn.chunks.get(&(of.place.x, of.place.y)).is_some_and(|(kept, _)| *kept == chunk)
        });
        if !kept {
            commands.entity(chunk).try_despawn();
        }
    }
}

/// Reads each Tilemap's tiles again where its text changed, and those of a Tilemap new to the
/// engine; one whose text cannot be read keeps the tiles it had, which the log says.
fn read_tiles(
    tilemaps: Query<(Entity, Ref<Tilemap>)>,
    mut drawn: ResMut<DrawnTilemaps>,
    ticks: SystemChangeTick,
) {
    for (entity, tilemap) in &tilemaps {
        let unread = match drawn.0.get_mut(&entity) {
            Some(kept) => kept.follow(&tilemap.tiles, tilemap.last_changed(), ticks.this_run()),
            None => {
                let kept = TilemapDrawn::of(&tilemap.tiles, tilemap.last_changed());
                let unread = kept.unreadable.is_some();
                drawn.0.insert(entity, kept);
                unread
            }
        };
        if unread && let Some(Err(why)) = drawn.0.get(&entity).map(TilemapDrawn::readable) {
            bevy_log::warn!("entity {} keeps the tiles it had: {why}", entity.to_bits());
        }
    }
}

/// What drawing Tilemaps reads and changes besides them and their squares.
#[derive(SystemParam)]
struct Drawing<'w, 's> {
    commands: Commands<'w, 's>,
    meshes: ResMut<'w, Assets<Mesh>>,
    materials: ResMut<'w, Assets<TileMaterial>>,
    sheets: Option<Res<'w, SpriteSheets>>,
    server: Option<Res<'w, AssetServer>>,
    images: Res<'w, Assets<Image>>,
}

/// A Tilemap as its squares follow it: its place and its render layers.
type Followed = (Entity, &'static Tilemap, &'static GlobalTransform, Option<&'static RenderLayers>);

/// A square as it follows its Tilemap.
type Following = (
    &'static mut SortingOrder,
    &'static mut Transform,
    &'static mut GlobalTransform,
    &'static mut Visibility,
    Option<&'static RenderLayers>,
);

/// Keeps each Tilemap's material and squares as it says: the material's tile set and tint, each
/// square where it is, seen as it is, in its render layers and drawn at its layer and order; and
/// makes again each square that changed, and every one of a Tilemap whose tile size, tile set or
/// slices changed.
fn draw_tiles(
    mut drawing: Drawing,
    tilemaps: Query<Followed>,
    shown: Query<Shown, Showing<TileChunk>>,
    mut chunks: Query<Following, (With<TileChunk>, Without<Tilemap>)>,
    mut drawn_tilemaps: ResMut<DrawnTilemaps>,
) {
    for (entity, tilemap, global, layers) in &tilemaps {
        let Some(drawn) = drawn_tilemaps.0.get_mut(&entity) else {
            continue;
        };
        keep_material(&mut drawing, drawn, tilemap);

        // The slices, as rectangles of the source, and the source's size: none until both are
        // known.
        let sheet = drawing
            .sheets
            .as_deref()
            .and_then(|sheets| sheet_of(sheets, drawing.server.as_deref(), tilemap.tileset.id()));
        let size = sheet.and_then(|sheet| {
            (sheet.size != UVec2::ZERO)
                .then_some(sheet.size)
                .or_else(|| drawing.images.get(&tilemap.tileset).map(Image::size))
        });
        let now = sheet.zip(size);
        let cell = cell_size(tilemap.tile_size, sheet);
        let made_for = Some((cell, tilemap.tileset.id()));
        if !same_sheet(drawn.sheet.as_ref(), now) || made_for != drawn.made_for {
            drawn.sheet = now.map(|(sheet, size)| {
                (size, sheet.slices.iter().map(|slice| (slice.id, slice.rect)).collect())
            });
            drawn.made_for = made_for;
            drawn.stale.extend(drawn.tiles.squares());
            drawn.stale.extend(drawn.chunks.keys().copied());
        }

        // Each square where its Tilemap is, seen as it is, in its layers and at its layer and
        // order.
        let sorting = SortingOrder { layer: tilemap.sorting_layer, order: tilemap.order_in_layer };
        let seen =
            if seen_now(entity, &shown) { Visibility::Inherited } else { Visibility::Hidden };
        let place = global.compute_transform();
        let mut lost = Vec::new();
        for (&at, &(chunk, _)) in &drawn.chunks {
            let Ok((mut order, mut transform, mut chunk_global, mut visibility, chunk_layers)) =
                chunks.get_mut(chunk)
            else {
                lost.push(at);
                continue;
            };
            if *order != sorting {
                *order = sorting;
            }
            if *chunk_global != *global {
                *transform = place;
                *chunk_global = *global;
            }
            if *visibility != seen {
                *visibility = seen;
            }
            if chunk_layers != layers {
                match layers {
                    Some(layers) => drawing.commands.entity(chunk).try_insert(layers.clone()),
                    None => drawing.commands.entity(chunk).try_remove::<RenderLayers>(),
                };
            }
        }
        // A square taken away while its Tilemap was out of the world's queries, made again.
        for at in lost {
            drawn.chunks.remove(&at);
            drawn.stale.insert(at);
        }

        let TilemapDrawn { tiles, stale, chunks: kept, material, sheet, .. } = drawn;
        let Some((size, slices)) = sheet.as_ref() else {
            continue;
        };
        for at in stale.drain() {
            let mesh = square_mesh(tiles, at, cell, *size, slices);
            match (mesh, kept.get(&at)) {
                (None, Some(&(chunk, _))) => {
                    drawing.commands.entity(chunk).try_despawn();
                    kept.remove(&at);
                }
                (None, None) => {}
                (Some(mesh), Some((chunk, handle))) => {
                    if let Some(bounds) = mesh.get_aabb() {
                        drawing.commands.entity(*chunk).try_insert(bounds);
                    }
                    drawing.meshes.insert(handle.id(), mesh).ok();
                }
                (Some(mesh), None) => {
                    let bounds = mesh.get_aabb().unwrap_or_default();
                    let handle = drawing.meshes.add(mesh);
                    let mut spawned = drawing.commands.spawn((
                        TileChunk { tilemap: entity, place: IVec2::new(at.0, at.1) },
                        Mesh2d(handle.clone()),
                        MeshMaterial2d(material.clone()),
                        place,
                        *global,
                        seen,
                        sorting,
                        bounds,
                        EngineOwned,
                        Name::new("Tiles"),
                    ));
                    if let Some(layers) = layers {
                        spawned.insert(layers.clone());
                    }
                    kept.insert(at, (spawned.id(), handle));
                }
            }
        }
    }
}

/// Keeps the material a Tilemap's squares share as it says: its tile set, tinted by its color.
fn keep_material(drawing: &mut Drawing, drawn: &mut TilemapDrawn, tilemap: &Tilemap) {
    let tint = tilemap.color.to_linear().to_vec4();
    let kept = drawing.materials.get(&drawn.material);
    if kept.is_some_and(|kept| kept.tint == tint && kept.tileset == tilemap.tileset) {
        return;
    }

    if let Some(mut kept) = drawing.materials.get_mut(&drawn.material) {
        kept.tint = tint;
        kept.tileset = tilemap.tileset.clone();
        return;
    }

    drawn.material = drawing.materials.add(TileMaterial { tint, tileset: tilemap.tileset.clone() });
    for (chunk, _) in drawn.chunks.values() {
        drawing.commands.entity(*chunk).try_insert(MeshMaterial2d(drawn.material.clone()));
    }
}

/// How wide and tall a tile is, in units, of a Tilemap whose Tile Size is `tile_size` and whose
/// tile set's slices are `sheet`: its Tile Size each way it says one; its tile set's own each way
/// it says zero - the size most of its slices are, in the source's pixels, over its Pixels Per
/// Unit, as a sprite of one would be drawn, the smallest of those as many; and a unit while the
/// tile set's slices are not known.
pub fn cell_size(tile_size: Vec2, sheet: Option<&Sheet>) -> Vec2 {
    let own = sheet
        .filter(|sheet| sheet.pixels_per_unit.is_finite() && sheet.pixels_per_unit > 0.0)
        .and_then(|sheet| {
            let mut counted: HashMap<UVec2, usize> = HashMap::default();
            for slice in &sheet.slices {
                *counted.entry(slice.rect.size()).or_default() += 1;
            }
            counted
                .into_iter()
                .max_by_key(|&(size, count)| (count, core::cmp::Reverse(size.x * size.y)))
                .map(|(size, _)| size.as_vec2() / sheet.pixels_per_unit)
        })
        .unwrap_or(Vec2::ONE);
    Vec2::new(
        if tile_size.x > 0.0 { tile_size.x } else { own.x },
        if tile_size.y > 0.0 { tile_size.y } else { own.y },
    )
}

/// How wide and tall a tile of the Tilemap on `entity` is, in units; see [`cell_size`].
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone and
/// [`AbyssError::ComponentNotPresent`] for one with no Tilemap.
pub fn tile_size_of(world: &World, entity: Entity) -> AbyssResult<Vec2> {
    let tilemap = tilemap_ref(world, entity)?;
    let sheet = world.get_resource::<SpriteSheets>().and_then(|sheets| {
        sheet_of(sheets, world.get_resource::<AssetServer>(), tilemap.tileset.id())
    });
    Ok(cell_size(tilemap.tile_size, sheet))
}

/// The slices of `image`, by the file a sprite or a Tilemap named it as, or the file Bevy read it
/// from.
fn sheet_of<'a>(
    sheets: &'a SpriteSheets,
    server: Option<&AssetServer>,
    image: bevy_asset::AssetId<Image>,
) -> Option<&'a Sheet> {
    if let Some(path) = sheets.path_of_image(image) {
        return sheets.sheet(path);
    }
    let path = server?.get_path(image)?;
    sheets.sheet(&path.path().to_string_lossy().replace('\\', "/"))
}

/// Whether the slices a Tilemap's squares were made with are a sheet's now.
fn same_sheet(kept: Option<&(UVec2, Vec<(u64, URect)>)>, now: Option<(&Sheet, UVec2)>) -> bool {
    match (kept, now) {
        (None, None) => true,
        (Some((kept_size, kept)), Some((sheet, size))) => {
            *kept_size == size
                && kept.len() == sheet.slices.len()
                && kept
                    .iter()
                    .zip(&sheet.slices)
                    .all(|((id, rect), slice)| *id == slice.id && *rect == slice.rect)
        }
        _ => false,
    }
}

/// The mesh of the square at `place` of `tiles`: a quad each cell holding a tile of a slice in
/// `slices`, `tile_size` across, in its Tilemap's space; each its slice of a source `size` pixels
/// across, flipped as it says, its corners carrying the slice's rectangle as UVs, least corner
/// then greatest, as their color ([`TILE_SHADER`]). None for a square holding nothing drawn.
fn square_mesh(
    tiles: &Tiles,
    place: (i32, i32),
    tile_size: Vec2,
    size: UVec2,
    slices: &[(u64, URect)],
) -> Option<Mesh> {
    let mut positions: Vec<[f32; 3]> = Vec::new();
    let mut uvs: Vec<[f32; 2]> = Vec::new();
    let mut rectangles: Vec<[f32; 4]> = Vec::new();
    let mut indices: Vec<u32> = Vec::new();
    let source = size.as_vec2().max(Vec2::ONE);
    let corner = IVec2::new(place.0, place.1) * CHUNK;

    for (cell, tile) in tiles.square(place) {
        let Some(&(_, rect)) = slices.iter().find(|(id, _)| *id == tile.slice) else {
            continue;
        };
        let min = (corner + cell).as_vec2() * tile_size;
        let max = min + tile_size;
        let least = rect.min.as_vec2() / source;
        let greatest = rect.max.as_vec2() / source;
        let (mut left, mut right) = (least.x, greatest.x);
        // An image's rows run down from its top, so a tile's top is its rectangle's least row.
        let (mut top, mut bottom) = (least.y, greatest.y);
        if tile.flip_x {
            core::mem::swap(&mut left, &mut right);
        }
        if tile.flip_y {
            core::mem::swap(&mut top, &mut bottom);
        }

        let first = positions.len() as u32;
        positions.extend([
            [min.x, min.y, 0.0],
            [max.x, min.y, 0.0],
            [max.x, max.y, 0.0],
            [min.x, max.y, 0.0],
        ]);
        uvs.extend([[left, bottom], [right, bottom], [right, top], [left, top]]);
        rectangles.extend([[least.x, least.y, greatest.x, greatest.y]; 4]);
        indices.extend([first, first + 1, first + 2, first, first + 2, first + 3]);
    }

    if positions.is_empty() {
        return None;
    }

    let normals = vec![[0.0, 0.0, 1.0]; positions.len()];
    let mut mesh = Mesh::new(PrimitiveTopology::TriangleList, RenderAssetUsages::default());
    mesh.insert_attribute(Mesh::ATTRIBUTE_POSITION, positions);
    mesh.insert_attribute(Mesh::ATTRIBUTE_NORMAL, normals);
    mesh.insert_attribute(Mesh::ATTRIBUTE_UV_0, uvs);
    mesh.insert_attribute(Mesh::ATTRIBUTE_COLOR, rectangles);
    mesh.insert_indices(Indices::U32(indices));
    Some(mesh)
}

// ---- Met by Physics 2D --------------------------------------------------------------------------

/// How Physics 2D's Tilemap Collider 2D meets a tile of a slice: as solid ground, not at all, or as
/// a one-way platform met from above alone. Kept with the slice in its image's sidecar, as
/// `"collision"`: `"none"` or `"oneWay"`, and nothing for solid.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq, Hash, serde::Deserialize)]
#[serde(rename_all = "camelCase")]
pub enum TileCollision {
    /// Met from every side: ground, a wall.
    #[default]
    Solid,
    /// Not met at all: a background tile, grass, a torch.
    None,
    /// Met from above alone: a platform jumped up through and landed on.
    OneWay,
}

/// One line of the outline Physics 2D meets a Tilemap's tiles by, in the Tilemap's own units: a
/// loop round a region of solid tiles, or the top of a row of one-way tiles.
#[derive(Clone, Debug, PartialEq)]
pub struct TileOutline {
    /// Its corners, in order; a loop's last joined to its first.
    pub points: Vec<Vec2>,
    /// Whether it is a loop.
    pub closed: bool,
    /// Whether it is the top of one-way tiles, met from above alone.
    pub one_way: bool,
}

/// Where a line of a Tilemap's outline is among its corners, as the C ABI writes them: its first
/// corner, how many it has, and whether it is a loop ([`TileOutlinePath::CLOSED`]) and the top of
/// one-way tiles ([`TileOutlinePath::ONE_WAY`]).
#[repr(C)]
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct TileOutlinePath {
    /// Its first corner, among all the lines'.
    pub first: u32,
    /// How many corners it has.
    pub count: u32,
    /// What it is.
    pub flags: u32,
    /// Nothing: the layout's padding.
    pub reserved: u32,
}

impl TileOutlinePath {
    /// The flag of a loop.
    pub const CLOSED: u32 = 1;
    /// The flag of the top of one-way tiles.
    pub const ONE_WAY: u32 = 1 << 1;
}

/// The outline each Tilemap was last asked for, kept until its tiles, its tile set's slices or its
/// tile size change: by the entity.
#[derive(Resource, Default)]
pub(crate) struct KeptOutlines {
    /// The version the next outline made is.
    next: u64,
    kept: HashMap<Entity, KeptOutline>,
}

/// One Tilemap's outline, and what it was made of: its tiles by their
/// [`TilemapDrawn::generation`].
struct KeptOutline {
    generation: u64,
    slices: Option<MetSlices>,
    tile_size: Vec2,
    version: u64,
    outlines: Vec<TileOutline>,
}

/// What of a tile set's slices an outline is made of: each slice's identity, how it is met, its
/// shape and where it is in the source; the source's size; and the image's alpha, where a slice is
/// traced from it and it has been read.
#[derive(Clone)]
struct MetSlices {
    slices: Vec<(u64, TileCollision, TileShape, URect)>,
    size: UVec2,
    alpha: Option<std::sync::Arc<crate::sprite::shape::AlphaMask>>,
}

impl PartialEq for MetSlices {
    fn eq(&self, other: &Self) -> bool {
        self.slices == other.slices
            && self.size == other.size
            && match (&self.alpha, &other.alpha) {
                (None, None) => true,
                (Some(kept), Some(now)) => std::sync::Arc::ptr_eq(kept, now) || kept == now,
                _ => false,
            }
    }
}

impl MetSlices {
    /// The shape a tile of each slice not Full fills, by its identity: one Traced whose image's
    /// alpha has not been read fills its whole cell, as a sprite's shape is its rectangle until
    /// then.
    fn shapes(&self) -> HashMap<u64, SliceShape> {
        self.slices
            .iter()
            .filter_map(|(id, _, shape, rect)| {
                let made = match shape {
                    TileShape::Full => return None,
                    TileShape::Drawn(shapes) => SliceShape::drawn(shapes, rect.size()),
                    TileShape::Traced { smoothing } => {
                        let alpha = self.alpha.as_ref()?;
                        let scale = if self.size == UVec2::ZERO {
                            Vec2::ONE
                        } else {
                            alpha.size().as_vec2() / self.size.as_vec2()
                        };
                        SliceShape::traced(
                            |column, row| {
                                let at = (Vec2::new(
                                    (rect.min.x + column) as f32,
                                    (rect.min.y + row) as f32,
                                ) + 0.5)
                                    * scale;
                                alpha.shows(at.x, at.y)
                            },
                            rect.size(),
                            *smoothing,
                        )
                    }
                };
                Some((*id, made))
            })
            .collect()
    }
}

/// The outline of the Tilemap on `entity` as Physics 2D meets it, and its version, which changes
/// only as the outline is made again: as its tiles, its tile set's slices - their collisions and
/// shapes, and for one traced, the image - or its tile size change. A tile of a slice its tile set
/// has not is met by nothing; while the world knows none of the tile set's slices, every tile is
/// solid and fills its cell.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone, [`AbyssError::ComponentNotPresent`]
/// for one with no Tilemap, and [`AbyssError::InvalidTiles`] for one whose tiles cannot be read.
pub fn outlines(world: &mut World, entity: Entity) -> AbyssResult<(u64, Vec<TileOutline>)> {
    kept_outline(world, entity, |version, outlines| (version, outlines.to_vec()))
}

/// The version of the outline of the Tilemap on `entity`, made again first where it is stale; see
/// [`outlines`].
///
/// # Errors
///
/// As [`outlines`] says.
pub fn outline_version(world: &mut World, entity: Entity) -> AbyssResult<u64> {
    kept_outline(world, entity, |version, _| version)
}

/// Does `read` with the outline of the Tilemap on `entity`, made again first where what it was made
/// of is not what the Tilemap is now.
fn kept_outline<T>(
    world: &mut World,
    entity: Entity,
    read: impl FnOnce(u64, &[TileOutline]) -> T,
) -> AbyssResult<T> {
    let tilemap = tilemap_ref(world, entity)?;
    let tile_size = tile_size_of(world, entity)?;
    let slices = world.get_resource::<SpriteSheets>().and_then(|sheets| {
        let server = world.get_resource::<AssetServer>();
        let sheet = sheet_of(sheets, server, tilemap.tileset.id())?;
        let traced =
            sheet.slices.iter().any(|slice| matches!(slice.shape, TileShape::Traced { .. }));
        Some(MetSlices {
            slices: sheet
                .slices
                .iter()
                .map(|slice| (slice.id, slice.collision, slice.shape.clone(), slice.rect))
                .collect(),
            size: sheet.size,
            alpha: traced.then(|| crate::sprite::shape::mask(world, &tilemap.tileset)).flatten(),
        })
    });

    // In a world no install gave one: what a test's bare world is.
    if !world.contains_resource::<KeptOutlines>() {
        world.init_resource::<KeptOutlines>();
    }
    let generation = with_kept(world, entity, |_, kept| Ok(kept.generation))?;
    let fresh = world.resource::<KeptOutlines>().kept.get(&entity).is_some_and(|kept| {
        kept.tile_size == tile_size && kept.slices == slices && kept.generation == generation
    });

    if fresh {
        // The alpha read again alike, kept, so the next ask finds it the same one at once.
        if let Some(kept) = world.resource_mut::<KeptOutlines>().kept.get_mut(&entity) {
            kept.slices = slices;
        }
    } else {
        let shapes = slices.as_ref().map(MetSlices::shapes).unwrap_or_default();
        let made = with_kept(world, entity, |_, kept| {
            Ok(shaped_outline_of(
                &kept.tiles,
                |slice| match &slices {
                    Some(known) => known
                        .slices
                        .iter()
                        .find(|(id, ..)| *id == slice)
                        .map_or((TileCollision::None, None), |(_, collision, ..)| {
                            (*collision, shapes.get(&slice))
                        }),
                    None => (TileCollision::Solid, None),
                },
                tile_size,
            ))
        })?;
        let mut kept = world.resource_mut::<KeptOutlines>();
        kept.next += 1;
        let version = kept.next;
        kept.kept
            .insert(entity, KeptOutline { generation, slices, tile_size, version, outlines: made });
    }

    let kept = &world.resource::<KeptOutlines>().kept[&entity];
    Ok(read(kept.version, &kept.outlines))
}

// ---- Kept among its choices --------------------------------------------------------------------

/// Whether `component` is the Tilemap.
pub(crate) fn is_tilemap(world: &World, component: ComponentId) -> bool {
    crate::component::is_component::<Tilemap>(world, component)
}

/// Whether two entities' Tilemaps have the same tile set, or neither has a Tilemap
/// (`crate::implied`).
pub(crate) fn same_tileset(world: &World, entity: Entity, other: Entity) -> bool {
    let drawn = |entity| world.get::<Tilemap>(entity).map(|tilemap| &tilemap.tileset);
    drawn(entity) == drawn(other)
}

/// The tile set a Tilemap's tiles are slices of, as a scene keeps it: `null` for none, and an image
/// as a sprite's is written. `None` for an entity with no Tilemap, and for an image the engine
/// neither made nor read from a file.
pub(crate) fn tileset_choice(
    world: &World,
    registry: &AssetRegistry,
    entity: Entity,
) -> Option<String> {
    let tilemap = world.get_entity(entity).ok()?.get::<Tilemap>()?;
    crate::sprite::image_written(registry, &tilemap.tileset, &Handle::default())
        .map(|written| written.to_string())
}

/// Gives a Tilemap the tile set `json` names, as [`tileset_choice`] writes one.
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`] for JSON naming no image that way, what reading the file refuses,
/// and what [`set_tileset`] refuses.
pub(crate) fn choose_tileset(
    world: &mut World,
    registry: &mut AssetRegistry,
    entity: Entity,
    json: &str,
) -> AbyssResult<()> {
    let invalid =
        |why: &str| AbyssError::InvalidChoice(format!("a Tilemap's tile set {why}: {json}"));
    let value: serde_json::Value =
        serde_json::from_str(json).map_err(|_| invalid("is not JSON"))?;
    let (image, _) = crate::sprite::image_named(world, registry, &value, &invalid)?;
    set_tileset(world, registry, entity, image)
}

/// Gives the Tilemap on `entity` the image `image` as its tile set, [`NO_ASSET`] for none.
///
/// [`NO_ASSET`]: crate::asset::NO_ASSET
///
/// # Errors
///
/// [`AbyssError::AssetNotFound`] or [`AbyssError::AssetReleased`] for an id that names no image,
/// [`AbyssError::EntityNotFound`] for an entity that is gone, and
/// [`AbyssError::ComponentNotPresent`] for one with no Tilemap.
pub fn set_tileset(
    world: &mut World,
    registry: &AssetRegistry,
    entity: Entity,
    image: u64,
) -> AbyssResult<()> {
    let handle =
        if image == crate::asset::NO_ASSET { Handle::default() } else { registry.image(image)? };
    tilemap_mut(world, entity)?;

    // The file it is, by which its slices are found, as a sprite's image says it.
    if image != crate::asset::NO_ASSET
        && let Ok(path) = registry.asset_path(image)
        && !path.is_empty()
        && let Some(mut sheets) = world.get_resource_mut::<SpriteSheets>()
    {
        sheets.name_path(handle.id(), path);
    }

    let mut tilemap = tilemap_mut(world, entity)?;
    if tilemap.tileset != handle {
        tilemap.tileset = handle;
    }
    Ok(())
}

/// The image the Tilemap on `entity` takes its tiles from, as the id a caller holds:
/// [`NO_ASSET`] for none, and for one the engine neither made nor read.
///
/// [`NO_ASSET`]: crate::asset::NO_ASSET
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone, and
/// [`AbyssError::ComponentNotPresent`] for one with no Tilemap.
pub fn tileset_of(world: &World, registry: &AssetRegistry, entity: Entity) -> AbyssResult<u64> {
    let tilemap = tilemap_ref(world, entity)?;
    Ok(registry.image_id(&tilemap.tileset).unwrap_or(crate::asset::NO_ASSET))
}

/// The Tilemap on `entity`.
fn tilemap_ref(world: &World, entity: Entity) -> AbyssResult<&Tilemap> {
    let found =
        world.get_entity(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    found.get::<Tilemap>().ok_or_else(|| not_present(world, entity))
}

/// The Tilemap on `entity`, to change.
fn tilemap_mut(world: &mut World, entity: Entity) -> AbyssResult<Mut<'_, Tilemap>> {
    let found =
        world.get_entity(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    if !found.contains::<Tilemap>() {
        return Err(not_present(world, entity));
    }
    Ok(world.get_mut::<Tilemap>(entity).expect("the entity was just seen to carry a Tilemap"))
}

/// That `entity` carries no Tilemap.
fn not_present(world: &World, entity: Entity) -> AbyssError {
    AbyssError::ComponentNotPresent {
        entity: entity.to_bits(),
        component: world.component_id::<Tilemap>().map_or(u32::MAX, |id| id.index() as u32),
    }
}

// ---- From a game's code ------------------------------------------------------------------------

/// Puts each tile of `cells` in its cell of the Tilemap on `entity`, or nothing there, writing its
/// tiles' text once.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone, [`AbyssError::ComponentNotPresent`]
/// for one with no Tilemap, and [`AbyssError::InvalidTiles`] for one whose tiles cannot be read.
pub fn set_tiles(
    world: &mut World,
    entity: Entity,
    cells: &[(IVec2, Option<Tile>)],
) -> AbyssResult<()> {
    with_kept(world, entity, |tilemap, kept| {
        put(tilemap, kept, cells);
        Ok(())
    })
}

/// Fills the cells of the Tilemap on `entity` joined to `cell` by their sides, holding what it
/// holds, with `tile`, or empties them, writing its tiles' text once: how many changed. Empty cells
/// are joined no further than the smallest rectangle round the Tilemap's tiles and `cell`, so a
/// fill outside its tiles does not go on for ever.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone, [`AbyssError::ComponentNotPresent`]
/// for one with no Tilemap, and [`AbyssError::InvalidTiles`] for one whose tiles cannot be read.
pub fn fill_tiles(
    world: &mut World,
    entity: Entity,
    cell: IVec2,
    tile: Option<Tile>,
) -> AbyssResult<u32> {
    with_kept(world, entity, |tilemap, kept| Ok(fill(tilemap, kept, cell, tile)))
}

/// Does `work` with the Tilemap on `entity`, to change, and what the world keeps of it, brought in
/// step with its text first: refused for text that cannot be read.
fn with_kept<T>(
    world: &mut World,
    entity: Entity,
    work: impl FnOnce(&mut Mut<Tilemap>, &mut TilemapDrawn) -> AbyssResult<T>,
) -> AbyssResult<T> {
    tilemap_ref(world, entity)?;
    // In a world no install gave one: what a test's bare world is.
    if !world.contains_resource::<DrawnTilemaps>() {
        world.init_resource::<DrawnTilemaps>();
    }
    let (done, synced) = world.resource_scope(|world, mut drawn: Mut<DrawnTilemaps>| {
        let now = world.change_tick();
        let mut tilemap = tilemap_mut(world, entity)?;
        let changed = tilemap.last_changed();
        let kept = kept_in_step(&mut drawn.0, entity, &tilemap, changed, now);
        let done = kept.and_then(|kept| {
            let done = work(&mut tilemap, kept);
            kept.synced = tilemap.last_changed();
            done
        });
        AbyssResult::Ok((done, tilemap.last_changed()))
    })?;
    // A change made after this one at the same tick - outside a system, before anything moves the
    // world's tick on - would read as no newer than what the kept tiles are in step with.
    if synced == world.change_tick() {
        world.increment_change_tick();
    }
    done
}

/// Takes every tile off the Tilemap on `entity`.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone, and
/// [`AbyssError::ComponentNotPresent`] for one with no Tilemap.
pub fn clear_tiles(world: &mut World, entity: Entity) -> AbyssResult<()> {
    let mut tilemap = tilemap_mut(world, entity)?;
    if !tilemap.tiles.is_empty() {
        tilemap.tiles.clear();
    }
    Ok(())
}

/// What the cell at `cell` of the Tilemap on `entity` holds.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone, [`AbyssError::ComponentNotPresent`]
/// for one with no Tilemap, and [`AbyssError::InvalidTiles`] for one whose tiles cannot be read.
pub fn tile_at(world: &mut World, entity: Entity, cell: IVec2) -> AbyssResult<Option<Tile>> {
    with_kept(world, entity, |_, kept| Ok(kept.tiles.get(cell)))
}

/// Every cell of the Tilemap on `entity` holding a tile, and its tile, a square of cells at a time.
///
/// # Errors
///
/// As [`tile_at`] says.
pub fn tiles_of(world: &mut World, entity: Entity) -> AbyssResult<Vec<(IVec2, Tile)>> {
    with_kept(world, entity, |_, kept| Ok(kept.tiles.iter().collect()))
}

/// The cell of the Tilemap on `entity` the point `point` of the world is over, along its plane.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone, [`AbyssError::ComponentNotPresent`]
/// for one with no Tilemap, and [`AbyssError::InvalidTiles`] for one whose tiles are no size
/// across ([`cell_size`]).
pub fn cell_at(world: &World, entity: Entity, point: bevy_math::Vec3) -> AbyssResult<IVec2> {
    let cell = tile_size_of(world, entity)?;
    if !(cell.x > 0.0 && cell.y > 0.0 && cell.is_finite()) {
        return Err(AbyssError::InvalidTiles(format!(
            "its tiles are {} by {} units, so it has no cells",
            cell.x, cell.y
        )));
    }
    let global = world.get::<GlobalTransform>(entity).copied().unwrap_or_default();
    let local = global.affine().inverse().transform_point3(point);
    Ok((local.truncate() / cell).floor().as_ivec2())
}

/// The identity of the slice called `name` of the tile set of the Tilemap on `entity`: what a
/// game's code puts in a cell.
///
/// # Errors
///
/// [`AbyssError::InvalidSpriteSheet`] for a Tilemap with no tile set from a file, one whose slices
/// the world has not been given, and one with no slice of that name, saying which it has; and
/// [`AbyssError::EntityNotFound`] or [`AbyssError::ComponentNotPresent`] as [`tile_at`] says.
pub fn slice_named(
    world: &World,
    registry: &AssetRegistry,
    entity: Entity,
    name: &str,
) -> AbyssResult<u64> {
    let tilemap = tilemap_ref(world, entity)?;
    let image = registry.image_id(&tilemap.tileset).unwrap_or(crate::asset::NO_ASSET);
    let path =
        registry.asset_path(image).ok().filter(|path| !path.is_empty()).ok_or_else(|| {
            AbyssError::InvalidSpriteSheet(format!(
                "The Tilemap's tile set is no file's, so it has no slice called `{name}`"
            ))
        })?;
    crate::sprite::sheet::slice_named(world, path, name)
}

/// Puts each tile of `cells` in its cell of `tilemap`, kept in step as `kept`, the squares changed
/// marked to be made again; and where any changed, writes those squares of its text, or the whole
/// of it where the slices it names are no longer the same ([`Tiles::rewrite`]).
fn put(tilemap: &mut Mut<Tilemap>, kept: &mut TilemapDrawn, cells: &[(IVec2, Option<Tile>)]) {
    let mut changed = BTreeSet::new();
    for &(cell, tile) in cells {
        if let Some(place) = kept.tiles.set(cell, tile) {
            kept.stale.insert(place);
            changed.insert(place);
        }
    }
    if changed.is_empty() {
        return;
    }

    let rewrite = kept.tiles.rewrite(&kept.source, &mut kept.written, &changed);
    rewrite.apply(&mut kept.source);
    rewrite.apply(&mut tilemap.tiles);
    kept.generation = GENERATIONS.fetch_add(1, Ordering::Relaxed);
}

/// Fills the cells of `tilemap`, kept in step as `kept`, joined to `cell` holding what it holds
/// with `tile`, as [`fill_tiles`] says: how many changed.
fn fill(
    tilemap: &mut Mut<Tilemap>,
    kept: &mut TilemapDrawn,
    cell: IVec2,
    tile: Option<Tile>,
) -> u32 {
    if kept.tiles.get(cell) == tile {
        return 0;
    }
    let cells: Vec<(IVec2, Option<Tile>)> =
        joined(&kept.tiles, cell).into_iter().map(|at| (at, tile)).collect();
    put(tilemap, kept, &cells);
    cells.len() as u32
}

/// The cells joined to `cell` by their sides that hold what it holds, itself among them: none of
/// them past the smallest rectangle round `tiles` and `cell`.
fn joined(tiles: &Tiles, cell: IVec2) -> Vec<IVec2> {
    let held = tiles.get(cell);
    let (mut low, mut high) = (cell, cell);
    for (at, _) in tiles.iter() {
        low = low.min(at);
        high = high.max(at);
    }

    let mut found = Vec::new();
    let mut seen: HashSet<IVec2> = HashSet::default();
    let mut waiting = vec![cell];
    seen.insert(cell);
    while let Some(at) = waiting.pop() {
        found.push(at);
        for step in [IVec2::X, IVec2::NEG_X, IVec2::Y, IVec2::NEG_Y] {
            let next = at + step;
            if next.cmpge(low).all()
                && next.cmple(high).all()
                && tiles.get(next) == held
                && seen.insert(next)
            {
                waiting.push(next);
            }
        }
    }
    found
}

/// What a game's Rust systems do with Tilemaps: set and read their tiles by where they are.
///
/// ```ignore
/// fn dig(mut tilemaps: GameTilemaps, ground: Single<Entity, With<Ground>>, dug: Res<Dug>) {
///     tilemaps.set_tile(*ground, dug.cell, None);
/// }
/// ```
#[derive(SystemParam)]
pub struct GameTilemaps<'w, 's> {
    tilemaps: Query<'w, 's, &'static mut Tilemap>,
    kept: Option<ResMut<'w, DrawnTilemaps>>,
    ticks: SystemChangeTick,
}

impl GameTilemaps<'_, '_> {
    /// What the cell at `cell` of the Tilemap on `entity` holds; none for an entity with no
    /// Tilemap, or one whose tiles cannot be read.
    pub fn tile(&mut self, entity: Entity, cell: IVec2) -> Option<Tile> {
        self.with_kept(entity, |_, kept| kept.tiles.get(cell)).flatten()
    }

    /// Puts `tile` in the cell at `cell` of the Tilemap on `entity`, or nothing there; nothing for
    /// an entity with no Tilemap, or one whose tiles cannot be read.
    pub fn set_tile(&mut self, entity: Entity, cell: IVec2, tile: Option<Tile>) {
        self.set_tiles(entity, &[(cell, tile)]);
    }

    /// Puts each tile of `cells` in its cell of the Tilemap on `entity`, or nothing there, writing
    /// its tiles' text once; nothing for an entity with no Tilemap, or one whose tiles cannot be
    /// read.
    pub fn set_tiles(&mut self, entity: Entity, cells: &[(IVec2, Option<Tile>)]) {
        self.with_kept(entity, |tilemap, kept| put(tilemap, kept, cells));
    }

    /// Fills the cells of the Tilemap on `entity` joined to `cell` holding what it holds with
    /// `tile`, or empties them, as [`fill_tiles`] says: how many changed; none for an entity with
    /// no Tilemap, or one whose tiles cannot be read.
    pub fn fill(&mut self, entity: Entity, cell: IVec2, tile: Option<Tile>) -> u32 {
        self.with_kept(entity, |tilemap, kept| fill(tilemap, kept, cell, tile)).unwrap_or(0)
    }

    /// Does `work` with the Tilemap on `entity` and what the world keeps of it, in step with it -
    /// kept for this system alone in a world no install gave any: none for an entity with no
    /// Tilemap, or one whose tiles cannot be read.
    fn with_kept<T>(
        &mut self,
        entity: Entity,
        work: impl FnOnce(&mut Mut<Tilemap>, &mut TilemapDrawn) -> T,
    ) -> Option<T> {
        let mut tilemap = self.tilemaps.get_mut(entity).ok()?;
        let mut alone = HashMap::default();
        let kept = self.kept.as_deref_mut().map_or(&mut alone, |kept| &mut kept.0);
        let changed = tilemap.last_changed();
        let kept = kept_in_step(kept, entity, &tilemap, changed, self.ticks.this_run()).ok()?;
        let done = work(&mut tilemap, kept);
        // The system's own tick, which every change after this system is newer than.
        kept.synced = tilemap.last_changed();
        Some(done)
    }
}
