//! What shows of a sprite: where a ray meets one and whether it shows there, and its shape as
//! triangles, whose edges are the outline round it - worked out from its image's alpha, so a sprite
//! is picked, outlined and seen by a rectangle by what shows of it.
//!
//! # What shows
//!
//! A texel shows where its alpha is above a tenth, as Bevy's own sprite picking has it by default
//! (bevy_sprite 0.19.1, `src/picking_backend.rs:71` and `:265`). A sprite's image is drawn once
//! across its rectangle - its rectangle of the image, or its cell of an atlas, stretched to the
//! size it is given - mirrored as it is flipped, as Bevy maps a point of a sprite to a texel of its
//! image (`src/sprite.rs:83-148`, `compute_pixel_space_point`).
//!
//! The image's alpha is read once, from its first level - decoded from its blocks where it is
//! compressed, as an imported image is ([`crate::texture::alpha_of`]) - and kept, with the shapes
//! traced from it, until the image changes ([`SpriteAlpha`]).
//!
//! # Its shape
//!
//! The outline and a rectangle dragged out go by triangles, as they go by a mesh's. A sprite's are
//! the shape of what shows of it, traced by marching squares ([`march`]) - the square's case of W.
//! E. Lorensen and H. E. Cline's marching cubes ("Marching Cubes: A High Resolution 3D Surface
//! Construction Algorithm", *Computer Graphics* 21(4), 1987), written from the paper - over a grid
//! of its rectangle at most [`CELLS`] cells a side, the alpha at each corner of a cell taken
//! between the four texels round it. Each side of a cell between a corner that shows and one that
//! does not is crossed where the alpha reaches a tenth along it, and what shows of the cell is a
//! convex piece, cut into triangles from its first corner. Each triangle says which of its sides is
//! on the edge of the shape: from a crossing to a crossing, or along the sprite's own edge, and
//! never a side two cells share. Where the two corners across a cell from each other show and the
//! other two do not, the alpha in the cell's middle decides whether they are joined. A row's cells
//! that show whole, one after another, are one rectangle, so an image that shows whole is two
//! triangles a row.
//!
//! # Drawn whole, its rectangle
//!
//! A sprite drawn Sliced, Tiled or Scaled draws its image other than once across its rectangle,
//! which Bevy's own mapping does not follow either (`src/sprite.rs:141`), so its shape is its
//! rectangle; and so is one whose image is not read yet, or not one that can be read, as Bevy's
//! picking takes a sprite with no image to show everywhere (`src/picking_backend.rs:241-245`).

use std::sync::{Arc, Mutex};

use bevy_asset::{AssetEvent, AssetId, Assets, Handle};
use bevy_ecs::message::MessageReader;
use bevy_ecs::prelude::*;
use bevy_image::{Image, TextureAtlasLayout};
use bevy_math::{Dir3, Rect, Vec2, Vec3};
use bevy_platform::collections::HashMap;
use bevy_sprite::{Sprite, SpriteImageMode};
use bevy_transform::components::GlobalTransform;

/// The alpha a texel shows above, out of 255: a tenth.
pub(crate) const SHOWN: f32 = 25.5;

/// The most cells a side of the grid a sprite's shape is traced over has: fewer where its image is
/// smaller, a cell a texel.
pub(crate) const CELLS: u32 = 96;

/// A triangle of what shows of a sprite, and whether each of its sides - its first corner to its
/// second, its second to its third, its third to its first - is on the edge of what shows.
pub(crate) type Piece<T> = ([T; 3], [bool; 3]);

/// An image's alpha, a byte a texel, row by row from the top left.
#[derive(PartialEq, Eq)]
pub(crate) struct AlphaMask {
    width: u32,
    height: u32,
    alpha: Vec<u8>,
}

impl AlphaMask {
    /// How many texels it is across and down.
    pub(crate) fn size(&self) -> bevy_math::UVec2 {
        bevy_math::UVec2::new(self.width, self.height)
    }

    /// Whether the texel `(x, y)` falls in shows, its alpha above a tenth, from the top left; the
    /// nearest at the edges.
    pub(crate) fn shows(&self, x: f32, y: f32) -> bool {
        self.at(x, y) > SHOWN
    }

    /// The alpha of the texel `(x, y)` falls in, from the top left; the nearest at the edges.
    fn at(&self, x: f32, y: f32) -> f32 {
        self.texel(x.floor() as i64, y.floor() as i64)
    }

    /// The alpha at `(x, y)` taken between the four texels whose middles are round it, each as much
    /// as it is near; the nearest at the image's edges.
    fn between(&self, x: f32, y: f32) -> f32 {
        let (x, y) = (x - 0.5, y - 0.5);
        let (left, top) = (x.floor(), y.floor());
        let (right_share, bottom_share) = (x - left, y - top);
        let (left, top) = (left as i64, top as i64);

        let upper =
            self.texel(left, top) * (1.0 - right_share) + self.texel(left + 1, top) * right_share;
        let lower = self.texel(left, top + 1) * (1.0 - right_share)
            + self.texel(left + 1, top + 1) * right_share;
        upper * (1.0 - bottom_share) + lower * bottom_share
    }

    fn texel(&self, column: i64, row: i64) -> f32 {
        let column = column.clamp(0, i64::from(self.width) - 1) as usize;
        let row = row.clamp(0, i64::from(self.height) - 1) as usize;
        f32::from(self.alpha[row * self.width as usize + column])
    }
}

/// Which shape of an image a sprite draws: the image, the part of it drawn, and which ways that is
/// mirrored, as their bits.
type ShapeKey = (AssetId<Image>, [u32; 4], bool, bool);

/// Each image's alpha, read the first time it is asked for, and the shapes traced from it, each the
/// first time it is drawn that way; each kept until the image changes.
#[derive(Resource, Default)]
pub(crate) struct SpriteAlpha {
    masks: Mutex<HashMap<AssetId<Image>, Arc<AlphaMask>>>,
    shapes: Mutex<HashMap<ShapeKey, Arc<Vec<Piece<Vec2>>>>>,
}

/// Lets go of what was kept of every image that changed, or went, since the last frame.
pub(crate) fn forget_changed(
    mut events: MessageReader<AssetEvent<Image>>,
    alpha: Res<SpriteAlpha>,
) {
    let (Ok(mut masks), Ok(mut shapes)) = (alpha.masks.lock(), alpha.shapes.lock()) else {
        return;
    };

    for event in events.read() {
        let (AssetEvent::Added { id }
        | AssetEvent::Modified { id }
        | AssetEvent::Removed { id }
        | AssetEvent::Unused { id }
        | AssetEvent::LoadedWithDependencies { id }) = event;
        masks.remove(id);
        shapes.retain(|key, _| key.0 != *id);
    }
}

/// An image's alpha: kept where the world keeps them, read now where it does not; `None` for an
/// image not read yet, or not one that can be read.
pub(crate) fn mask(world: &World, image: &Handle<Image>) -> Option<Arc<AlphaMask>> {
    let images = world.get_resource::<Assets<Image>>()?;
    let read = || {
        let (width, height, alpha) = crate::texture::alpha_of(images.get(image)?)?;
        Some(Arc::new(AlphaMask { width, height, alpha }))
    };

    let Some(kept) = world.get_resource::<SpriteAlpha>() else {
        return read();
    };
    let mut masks = kept.masks.lock().ok()?;
    if let Some(found) = masks.get(&image.id()) {
        return Some(found.clone());
    }

    let made = read()?;
    masks.insert(image.id(), made.clone());
    Some(made)
}

/// The part of a sprite's image it draws, in texels from the image's top left: its rectangle of
/// it, its cell of an atlas, or the whole of it, as Bevy works it out (`src/sprite.rs:95-110`).
fn texture_rect(world: &World, sprite: &Sprite, mask: &AlphaMask) -> Rect {
    let atlas = sprite.texture_atlas.as_ref().and_then(|atlas| {
        atlas
            .texture_rect(world.get_resource::<Assets<TextureAtlasLayout>>()?)
            .map(|rect| rect.as_rect())
    });

    match (atlas, sprite.rect) {
        (None, None) => Rect::new(0.0, 0.0, mask.width as f32, mask.height as f32),
        (None, Some(rect)) => rect,
        (Some(atlas), None) => atlas,
        (Some(atlas), Some(mut rect)) => {
            rect.min += atlas.min;
            rect.max += atlas.min;
            rect
        }
    }
}

/// A sprite as it is drawn in its own space, on its plane: its rectangle, and the image drawn once
/// across the whole of it, where one is.
struct Drawn {
    /// Its bottom left corner.
    low: Vec2,
    size: Vec2,
    image: Option<Pictured>,
}

/// The image drawn across a sprite: its alpha, the part of it drawn, and which ways it is mirrored.
struct Pictured {
    id: AssetId<Image>,
    mask: Arc<AlphaMask>,
    rect: Rect,
    flip_x: bool,
    flip_y: bool,
}

impl Pictured {
    /// Where `across`, from the left and the bottom of the sprite as fractions of it, is in the
    /// image, in texels from its top left: its rows go down, where the sprite's space goes up.
    fn texel(&self, across: Vec2) -> (f32, f32) {
        let u = if self.flip_x { 1.0 - across.x } else { across.x };
        let v = if self.flip_y { across.y } else { 1.0 - across.y };
        (self.rect.min.x + u * self.rect.width(), self.rect.min.y + v * self.rect.height())
    }
}

impl Drawn {
    /// How a sprite is drawn, or `None` for an entity with no sprite or one with no size.
    fn of(world: &World, entity: Entity) -> Option<Self> {
        let sprite = world.get::<Sprite>(entity)?;
        let (middle, half) = super::local_bounds(world, entity)?;
        let (low, size) = (middle.truncate() - half.truncate(), half.truncate() * 2.0);
        if size.x <= 0.0 || size.y <= 0.0 {
            return None;
        }

        let image = matches!(sprite.image_mode, SpriteImageMode::Auto)
            .then(|| mask(world, &sprite.image))
            .flatten()
            .map(|mask| Pictured {
                id: sprite.image.id(),
                rect: texture_rect(world, sprite, &mask),
                mask,
                flip_x: sprite.flip_x,
                flip_y: sprite.flip_y,
            });

        Some(Self { low, size, image })
    }

    /// Whether it shows at `local`, a point in its own space on its plane: in its rectangle, where
    /// the texel drawn there shows, or anywhere in it where no image is.
    fn shows(&self, local: Vec2) -> bool {
        let across = (local - self.low) / self.size;
        if !(across.cmpge(Vec2::ZERO).all() && across.cmple(Vec2::ONE).all()) {
            return false;
        }

        self.image.as_ref().is_none_or(|image| {
            let (x, y) = image.texel(across);
            image.mask.at(x, y) > SHOWN
        })
    }

    /// Its shape, as fractions of its rectangle: traced from its image, kept where the world keeps
    /// them, or its rectangle where no image is.
    fn shape(&self, world: &World) -> Arc<Vec<Piece<Vec2>>> {
        let Some(image) = &self.image else {
            return Arc::new(march(1, 1, |_, _| f32::MAX));
        };

        let trace = || {
            let cells = |texels: f32| (texels.abs().round() as u32).clamp(1, CELLS) as usize;
            let (across, down) = (cells(image.rect.width()), cells(image.rect.height()));
            Arc::new(march(across, down, |column, row| {
                let (x, y) = image.texel(Vec2::new(column / across as f32, row / down as f32));
                image.mask.between(x, y)
            }))
        };

        let key = (
            image.id,
            [image.rect.min.x, image.rect.min.y, image.rect.max.x, image.rect.max.y]
                .map(f32::to_bits),
            image.flip_x,
            image.flip_y,
        );
        let Some(Ok(mut shapes)) =
            world.get_resource::<SpriteAlpha>().map(|kept| kept.shapes.lock())
        else {
            return trace();
        };
        shapes.entry(key).or_insert_with(trace).clone()
    }

    /// A point given as fractions of its rectangle, in its own space.
    fn local(&self, across: Vec2) -> Vec2 {
        self.low + across * self.size
    }
}

/// Whether an entity's sprite shows at `local`, a point in its own space on its plane: false for an
/// entity with no sprite.
pub fn shows_at(world: &World, entity: Entity, local: Vec2) -> bool {
    Drawn::of(world, entity).is_some_and(|drawn| drawn.shows(local))
}

/// Where a ray from `origin` along `direction`, of length one, meets an entity's sprite where it
/// shows: how far along, and the point. None where it meets its plane nowhere ahead, or where
/// nothing of it shows there.
pub(crate) fn hit(
    world: &World,
    entity: Entity,
    transform: &GlobalTransform,
    origin: Vec3,
    direction: Dir3,
) -> Option<(f32, Vec3)> {
    let drawn = Drawn::of(world, entity)?;

    // In the sprite's own space, where how far along the ray is the same as in the world, as for a
    // mesh (see `crate::pick`): the direction is carried over, not made of length one again.
    let to_local = transform.affine().inverse();
    let (from, along) = (to_local.transform_point3(origin), to_local.transform_vector3(*direction));
    if along.z == 0.0 || !from.is_finite() || !along.is_finite() {
        return None;
    }

    let distance = -from.z / along.z;
    if distance < 0.0 || !distance.is_finite() {
        return None;
    }

    drawn
        .shows((from + along * distance).truncate())
        .then(|| (distance, origin + *direction * distance))
}

/// The triangles of what shows of an entity's sprite, in the world, each with which of its sides
/// are on the edge of what shows; see the module's notes. `None` for an entity with no sprite, one
/// with no size, or no world transform.
pub fn world_triangles(world: &World, entity: Entity) -> Option<Vec<Piece<Vec3>>> {
    let affine = world.get::<GlobalTransform>(entity)?.affine();
    let drawn = Drawn::of(world, entity)?;
    Some(
        drawn
            .shape(world)
            .iter()
            .map(|&(corners, edge)| {
                (
                    corners.map(|corner| affine.transform_point3(drawn.local(corner).extend(0.0))),
                    edge,
                )
            })
            .collect(),
    )
}

/// Where a corner of a piece is: one of a cell's own corners, or a crossing on one of its sides,
/// each numbered going round it the way the sprite's space turns - bottom, right, top, left.
#[derive(Clone, Copy, PartialEq)]
enum On {
    Corner(usize),
    Crossing(usize),
}

impl On {
    /// Whether it is on side `side` of its cell: a corner is on the sides it starts and ends.
    fn on(self, side: usize) -> bool {
        match self {
            Self::Corner(corner) => corner == side || (corner + 3) % 4 == side,
            Self::Crossing(crossed) => crossed == side,
        }
    }
}

/// The triangles of what shows over a grid `across` cells wide and `down` high, as fractions of it
/// from its bottom left, each with which of its sides are on the edge of what shows, by marching
/// squares; `alpha` is the alpha at each corner of a cell, by its column and its row from the
/// bottom left, out of 255. See the module's notes.
pub(crate) fn march(
    across: usize,
    down: usize,
    alpha: impl Fn(f32, f32) -> f32,
) -> Vec<Piece<Vec2>> {
    let at = |column: usize, row: usize| {
        Vec2::new(column as f32 / across as f32, row as f32 / down as f32)
    };

    let values: Vec<f32> = (0..=down)
        .flat_map(|row| (0..=across).map(move |column| (column, row)))
        .map(|(column, row)| alpha(column as f32, row as f32))
        .collect();
    let value = |column: usize, row: usize| values[row * (across + 1) + column];

    let mut triangles = Vec::new();

    // Its corners round it the way the space turns - bottom left, bottom right, top right, top
    // left - each with which side of its cell it starts, and which of its sides are its edge.
    let mut add = |shape: &[(Vec2, On)], border: [bool; 4]| {
        let edge: Vec<bool> = (0..shape.len())
            .map(|at| {
                let (from, to) = (shape[at].1, shape[(at + 1) % shape.len()].1);
                match (0..4).find(|&side| from.on(side) && to.on(side)) {
                    Some(side) => border[side],
                    None => true,
                }
            })
            .collect();

        // From its first corner: every piece is convex, so every triangle is inside it.
        let last = shape.len() - 1;
        for at in 1..last {
            triangles.push((
                [shape[0].0, shape[at].0, shape[at + 1].0],
                [at == 1 && edge[0], edge[at], at + 1 == last && edge[last]],
            ));
        }
    };

    for row in 0..down {
        let mut whole: Option<usize> = None;

        for column in 0..=across {
            let corners = (column < across).then(|| {
                [
                    value(column, row),
                    value(column + 1, row),
                    value(column + 1, row + 1),
                    value(column, row + 1),
                ]
            });

            // A cell that shows whole adds to the rectangle the row is making; any other ends it.
            if let Some(values) = corners
                && values.iter().all(|&value| value > SHOWN)
            {
                whole.get_or_insert(column);
                continue;
            }

            if let Some(first) = whole.take() {
                let rectangle =
                    [at(first, row), at(column, row), at(column, row + 1), at(first, row + 1)];
                add(
                    &[
                        (rectangle[0], On::Corner(0)),
                        (rectangle[1], On::Corner(1)),
                        (rectangle[2], On::Corner(2)),
                        (rectangle[3], On::Corner(3)),
                    ],
                    [row == 0, column == across, row + 1 == down, first == 0],
                );
            }

            let Some(values) = corners else {
                continue;
            };
            let shown = values.map(|value| value > SHOWN);
            if !shown.iter().any(|&each| each) {
                continue;
            }

            let places = [
                at(column, row),
                at(column + 1, row),
                at(column + 1, row + 1),
                at(column, row + 1),
            ];
            let border = [row == 0, column + 1 == across, row + 1 == down, column == 0];
            let crossing = |side: usize| {
                let (from, to) = (side, (side + 1) % 4);
                let along = ((SHOWN - values[from]) / (values[to] - values[from])).clamp(0.0, 1.0);
                (places[from] + (places[to] - places[from]) * along, On::Crossing(side))
            };

            // Two corners across from each other that show, and two that do not, are one piece
            // where the cell's middle shows, and two where it does not.
            let middle = alpha(column as f32 + 0.5, row as f32 + 0.5);
            let apart = (shown == [true, false, true, false]
                || shown == [false, true, false, true])
                && middle <= SHOWN;

            if apart {
                for each in (0..4).filter(|&each| shown[each]) {
                    let piece = [
                        crossing((each + 3) % 4),
                        (places[each], On::Corner(each)),
                        crossing(each),
                    ];
                    add(&piece, border);
                }
                continue;
            }

            let mut shape = Vec::with_capacity(6);
            for side in 0..4 {
                if shown[side] {
                    shape.push((places[side], On::Corner(side)));
                }
                if shown[side] != shown[(side + 1) % 4] {
                    shape.push(crossing(side));
                }
            }
            add(&shape, border);
        }
    }

    triangles
}

#[cfg(test)]
mod tests;
