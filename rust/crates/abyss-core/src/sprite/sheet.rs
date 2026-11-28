//! Sprite sheets: an image cut into slices, each a rectangle of it with a name, a pivot and a
//! border, which any sprite draws by the slice's identity.
//!
//! # Bevy's atlas, made from the project's slices
//!
//! Bevy draws a part of an image through a sprite's `TextureAtlas`: a layout of rectangles, and
//! which of them it shows (bevy_image 0.19.1, `src/texture_atlas.rs:104-110` and `:214-219`), its
//! size, bounds and picture all taken from that rectangle (bevy_sprite 0.19.1, `src/lib.rs`,
//! `calculate_bounds_2d`). The project keeps its slices in each image's sidecar; the editor gives
//! them to the world ([`use_sheet`]), and a built game reads them from its pack beside the image,
//! and the world makes one `TextureAtlasLayout` for each image, its rectangles in the order the
//! slices are listed.
//!
//! # A slice is found by its identity
//!
//! A sprite's image is a choice ([`crate::sprite::IMAGE_CHOICE`]), and a slice is one more part of
//! it: `"slice"`, the slice's identity, sixteen hexadecimal digits. A scene keeps that, so a slice
//! renamed, the image cut again or its slices put in another order leaves every sprite on its
//! slice: as the slices change, each sprite drawing one is moved to where its slice now is in the
//! layout. A slice taken away leaves its sprites drawing the whole image, and the log says so,
//! once. A sprite asked for a slice of an image whose slices the world has not been given yet waits
//! for them, and says the slice it waits for when it is written down.
//!
//! # Its pivot and its border are the slice's
//!
//! Each frame of a sheet keeps its own pivot, so a sprite drawing a slice is placed by it: its
//! `Anchor` is the slice's, and set again whenever the sprite or the slices change. A sprite drawn
//! Sliced takes the slice's border as its slicer's.
//!
//! # In the image's pixels, fitted to its import
//!
//! A slice is kept in the source image's pixels, from its top left corner. An import can be smaller
//! than its source - its Max Size, or a compressed image grown to a multiple of four - so the layout
//! is fitted to the image as it is loaded, each rectangle and border scaled by as much as the image
//! was, as soon as a sprite drawing it shows it is loaded.
//!
//! # Islands
//!
//! [`islands`] finds the rectangles round each island of pixels that are not clear, for the editor
//! to cut an image automatically: eight-way neighbors one island, islands whose rectangles overlap
//! one, and none smaller than a few pixels each way kept, in rows from the top, each from the left.

use bevy_asset::{AssetId, Assets, Handle};
use bevy_ecs::prelude::*;
use bevy_image::{Image, TextureAtlas, TextureAtlasLayout};
use bevy_math::{URect, UVec2, Vec2};
use bevy_platform::collections::{HashMap, HashSet};
use bevy_sprite::{Anchor, Sprite, SpriteImageMode};
use serde::Deserialize;

use crate::error::{AbyssError, AbyssResult};

#[cfg(test)]
mod tests;

/// What follows an image's path in the name of its slices' entry in a pack.
pub const PACKED: &str = "#slices";

/// One slice of an image: its identity, its name, its rectangle of the source image in pixels from
/// its top left corner, its pivot - as Bevy's `Anchor` says one, zero at its middle and a half at
/// an edge, up being up - and its border in pixels, left, top, right and bottom.
#[derive(Clone, Debug, PartialEq)]
pub struct Slice {
    /// What finds it, whatever it is called and wherever it is in the list.
    pub id: u64,
    /// What it is called.
    pub name: String,
    /// Where it is in the source image.
    pub rect: URect,
    /// What it turns about and is placed by.
    pub pivot: Vec2,
    /// How far in from each side a Sliced sprite's corners reach: left, top, right, bottom.
    pub border: [f32; 4],
    /// How Physics 2D's Tilemap Collider 2D meets a tile of it: solid, not at all, or from above
    /// alone (`crate::tilemap`).
    pub collision: crate::tilemap::TileCollision,
    /// What of its cell a tile of it fills, as Physics 2D meets it and a Shadow Caster 2D casts
    /// from it: all of it, what of its art shows, or shapes drawn on it (`crate::tilemap`).
    pub shape: crate::tilemap::TileShape,
}

/// An image's slices, the size of the source image they were cut from, and how many of its pixels
/// make a world unit.
#[derive(Clone, Debug, PartialEq)]
pub struct Sheet {
    /// The source image's size, in pixels; zero where it is not known, which is the size it loads.
    pub size: UVec2,
    /// The slices, in the order the layout lists them.
    pub slices: Vec<Slice>,
    /// How many of the source's pixels make one world unit as a sprite draws it.
    pub pixels_per_unit: f32,
}

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct SheetFile {
    #[serde(default)]
    size: Option<[u32; 2]>,
    #[serde(default, rename = "pixelsPerUnit")]
    pixels_per_unit: Option<f32>,
    #[serde(default)]
    slices: Vec<SliceFile>,
}

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct SliceFile {
    id: String,
    name: String,
    rect: [u32; 4],
    #[serde(default)]
    pivot: [f32; 2],
    #[serde(default)]
    border: [f32; 4],
    #[serde(default)]
    collision: crate::tilemap::TileCollision,
    #[serde(default)]
    shape: ShapeFile,
}

/// A slice's shape as its sidecar keeps it: `"full"`, `{"traced": {"smoothing": 1}}` or
/// `{"drawn": [[[x, y], ...], ...]}`, its corners in the slice's pixels from its top left corner.
#[derive(Default, Deserialize)]
#[serde(rename_all = "camelCase")]
enum ShapeFile {
    #[default]
    Full,
    Traced {
        #[serde(default = "default_smoothing")]
        smoothing: f32,
    },
    Drawn(Vec<Vec<[f32; 2]>>),
}

fn default_smoothing() -> f32 {
    crate::tilemap::DEFAULT_SMOOTHING
}

impl Sheet {
    /// The slices `json` describes, as the editor writes them into an image's sidecar:
    /// `{"size": [w, h], "slices": [{"id": "...", "name": "...", "rect": [x, y, w, h], "pivot": [x, y],
    /// "border": [l, t, r, b], "collision": "oneWay", "shape": {"traced": {"smoothing": 1}}}],
    /// "pixelsPerUnit": 100}` - a slice's collision `"solid"`, `"none"` or `"oneWay"`, solid where
    /// it says none, and its shape `"full"`, traced or drawn ([`ShapeFile`]), full where it says
    /// none, a drawn corner past the slice taken to its side - an image of the Sprite type not cut its
    /// Pixels Per Unit alone, and its size where that is known; a part left out says what is left
    /// out, but slices with no size.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidSpriteSheet`] for text that is not one, saying why: a size of nothing,
    /// slices with no size, pixels per unit at or below zero, a slice of nothing or reaching past
    /// the image, two of one identity, an identity that is not sixteen hexadecimal digits or is
    /// zero, a pivot that is not a number, a border below zero or wider than its slice, a smoothing
    /// not a number at or above zero, or a drawn shape of fewer than three corners or a corner not
    /// a number.
    pub fn parse(json: &str) -> AbyssResult<Self> {
        let invalid = |why: String| AbyssError::InvalidSpriteSheet(why);
        let file: SheetFile = serde_json::from_str(json)
            .map_err(|why| invalid(format!("an image's slices cannot be read: {why}")))?;

        let pixels_per_unit = file.pixels_per_unit.unwrap_or(super::PIXELS_PER_UNIT);
        if !pixels_per_unit.is_finite() || pixels_per_unit <= 0.0 {
            return Err(invalid(format!(
                "an image has {pixels_per_unit} pixels per unit, which is not a number above zero"
            )));
        }

        let size = match file.size {
            Some(size) => UVec2::from(size),
            None if file.slices.is_empty() => UVec2::ZERO,
            None => {
                return Err(invalid(
                    "an image's slices say no size of the image they were cut from".to_owned(),
                ));
            }
        };
        if file.size.is_some() && (size.x == 0 || size.y == 0) {
            return Err(invalid(format!("an image's slices are of an image of no size, {size}")));
        }

        let mut seen = HashSet::new();
        let mut slices = Vec::with_capacity(file.slices.len());
        for slice in file.slices {
            let id = parse_id(&slice.id).ok_or_else(|| {
                invalid(format!(
                    "the slice {} has an identity that is not sixteen hexadecimal digits, or is zero: {}",
                    slice.name, slice.id
                ))
            })?;
            if !seen.insert(id) {
                return Err(invalid(format!("two slices have the identity {}", slice.id)));
            }

            let [x, y, w, h] = slice.rect;
            let reaches = UVec2::new(x.saturating_add(w), y.saturating_add(h));
            if w == 0 || h == 0 || reaches.x > size.x || reaches.y > size.y {
                return Err(invalid(format!(
                    "the slice {} is {w} by {h} at {x}, {y}, which is nothing or reaches past an image of {} by {}",
                    slice.name, size.x, size.y
                )));
            }

            let pivot = Vec2::from(slice.pivot);
            if !pivot.is_finite() {
                return Err(invalid(format!(
                    "the slice {} has a pivot that is not a number",
                    slice.name
                )));
            }

            let [left, top, right, bottom] = slice.border;
            let border_fits = slice.border.iter().all(|side| side.is_finite() && *side >= 0.0)
                && left + right <= w as f32
                && top + bottom <= h as f32;
            if !border_fits {
                return Err(invalid(format!(
                    "the slice {} has a border below zero or wider than it is",
                    slice.name
                )));
            }

            let shape = match slice.shape {
                ShapeFile::Full => crate::tilemap::TileShape::Full,
                ShapeFile::Traced { smoothing } if smoothing.is_finite() && smoothing >= 0.0 => {
                    crate::tilemap::TileShape::Traced { smoothing }
                }
                ShapeFile::Traced { .. } => {
                    return Err(invalid(format!(
                        "the slice {} is smoothed by what is not a number at or above zero",
                        slice.name
                    )));
                }
                ShapeFile::Drawn(shapes) => {
                    let most = Vec2::new(w as f32, h as f32);
                    let mut drawn = Vec::with_capacity(shapes.len());
                    for corners in shapes {
                        let corners: Vec<Vec2> = corners.into_iter().map(Vec2::from).collect();
                        if corners.len() < 3 || !corners.iter().all(|corner| corner.is_finite()) {
                            return Err(invalid(format!(
                                "the slice {} has a shape drawn of fewer than three corners, or a corner that is not a number",
                                slice.name
                            )));
                        }
                        drawn.push(
                            corners
                                .into_iter()
                                .map(|corner| corner.clamp(Vec2::ZERO, most))
                                .collect(),
                        );
                    }
                    crate::tilemap::TileShape::Drawn(drawn)
                }
            };

            slices.push(Slice {
                id,
                name: slice.name,
                rect: URect::new(x, y, x + w, y + h),
                pivot,
                border: slice.border,
                collision: slice.collision,
                shape,
            });
        }

        Ok(Self { size, slices, pixels_per_unit })
    }

    /// How many world units one pixel of the image is, each way, as it is loaded at `loaded` pixels:
    /// a pixel of the source is one over its Pixels Per Unit, and an import made smaller than its
    /// source - its Max Size - counts each of its pixels as the source's it stands for, so the
    /// sprite is drawn at the size it would be anyway.
    pub fn units_per_pixel(&self, loaded: Vec2) -> Vec2 {
        let shrunk = if self.size == UVec2::ZERO || loaded.cmple(Vec2::ZERO).any() {
            Vec2::ONE
        } else {
            self.size.as_vec2() / loaded
        };
        shrunk / self.pixels_per_unit
    }

    /// Where the slice of identity `id` is in the list, if it is there.
    pub fn index_of(&self, id: u64) -> Option<usize> {
        self.slices.iter().position(|slice| slice.id == id)
    }

    /// The layout Bevy draws its slices through, for an image of `fitted` pixels: each rectangle
    /// scaled by as much as the image is from the source, rounded to whole pixels.
    pub fn layout(&self, fitted: UVec2) -> TextureAtlasLayout {
        let scale = self.scale(fitted);
        let scaled = |at: UVec2| (at.as_vec2() * scale).round().as_uvec2().min(fitted);

        TextureAtlasLayout {
            size: fitted,
            textures: self
                .slices
                .iter()
                .map(|slice| URect::from_corners(scaled(slice.rect.min), scaled(slice.rect.max)))
                .collect(),
        }
    }

    /// How much an image of `fitted` pixels is of the source, each way: all of it where the source's
    /// size is not known.
    pub fn scale(&self, fitted: UVec2) -> Vec2 {
        if self.size == UVec2::ZERO {
            return Vec2::ONE;
        }
        fitted.as_vec2() / self.size.as_vec2()
    }
}

/// The identity sixteen hexadecimal digits write, if they do and it is not zero.
pub fn parse_id(text: &str) -> Option<u64> {
    if text.len() != 16 {
        return None;
    }
    u64::from_str_radix(text, 16).ok().filter(|id| *id != 0)
}

/// An identity as a scene and a sidecar write it: sixteen hexadecimal digits.
pub fn id_text(id: u64) -> String {
    format!("{id:016x}")
}

/// One image's slices as the world keeps them: the sheet, Bevy's layout made from it, and the size
/// it was last fitted to.
struct Kept {
    sheet: Sheet,
    layout: Handle<TextureAtlasLayout>,
    fitted: UVec2,
}

/// Every image's slices the world has been given, by the image's path, and what waits for them.
#[derive(Resource, Default)]
pub struct SpriteSheets {
    by_path: HashMap<String, Kept>,
    by_layout: HashMap<AssetId<TextureAtlasLayout>, String>,
    /// Sprites asked for a slice of an image whose slices have not been given: the image's path and
    /// the slice's identity.
    waiting: HashMap<Entity, (String, u64)>,
    /// A slice asked for that its image does not have, said in the log once.
    said: HashSet<(String, u64)>,
    /// The path of each image a sprite has been given from a file, by the image: what finds its
    /// sheet for a sprite drawing it whole, which has no layout to find it by.
    image_paths: HashMap<AssetId<Image>, String>,
    /// How many of each of the engine's own images' pixels make a unit: its shapes, one unit across.
    made: HashMap<AssetId<Image>, f32>,
}

impl SpriteSheets {
    /// Says how many of the pixels of an image the engine made itself make a world unit.
    pub fn name_made(&mut self, image: AssetId<Image>, pixels_per_unit: f32) {
        self.made.insert(image, pixels_per_unit);
    }

    /// How many world units one pixel of `image`, loaded at `loaded` pixels, is each way: as the
    /// engine made it, as its sheet says, or a hundred pixels a unit.
    pub fn units_per_pixel(&self, image: AssetId<Image>, loaded: Vec2) -> Vec2 {
        if let Some(pixels_per_unit) = self.made.get(&image) {
            return Vec2::splat(1.0 / pixels_per_unit);
        }

        self.image_paths
            .get(&image)
            .and_then(|path| self.by_path.get(path))
            .map_or(Vec2::splat(1.0 / super::PIXELS_PER_UNIT), |kept| {
                kept.sheet.units_per_pixel(loaded)
            })
    }

    /// The path of the image whose slices `layout` was made from, if it was.
    pub fn path_of(&self, layout: &Handle<TextureAtlasLayout>) -> Option<&str> {
        self.by_layout.get(&layout.id()).map(String::as_str)
    }

    /// Says that `image` was read from the file at `path`: what finds its slices for what draws it
    /// with no layout to find them by, a Tilemap's tile set (`crate::tilemap`).
    pub(crate) fn name_path(&mut self, image: AssetId<Image>, path: &str) {
        if self.image_paths.get(&image).is_none_or(|named| named != path) {
            self.image_paths.insert(image, path.to_owned());
        }
    }

    /// The file `image` was read from, where a sprite or a Tilemap given it said.
    pub fn path_of_image(&self, image: AssetId<Image>) -> Option<&str> {
        self.image_paths.get(&image).map(String::as_str)
    }

    /// The slices of the image at `path`, if the world has them.
    pub fn sheet(&self, path: &str) -> Option<&Sheet> {
        self.by_path.get(path).map(|kept| &kept.sheet)
    }

    /// What a sprite showing the slice of identity `id` of the image at `path` draws through - the
    /// image's layout and the slice's place in it - and the slice's pivot; none where the image has
    /// no such slice, or its slices are not known yet.
    pub fn atlas_of(&self, path: &str, id: u64) -> Option<(TextureAtlas, Vec2)> {
        let kept = self.by_path.get(path)?;
        let index = kept.sheet.index_of(id)?;
        let pivot = kept.sheet.slices[index].pivot;
        Some((TextureAtlas { layout: kept.layout.clone(), index }, pivot))
    }

    /// The slice a sprite's atlas shows, if its layout is one of the sheets': the image's path and
    /// the slice.
    pub fn slice_of(&self, atlas: &TextureAtlas) -> Option<(&str, &Slice)> {
        let path = self.path_of(&atlas.layout)?;
        let slice = self.by_path.get(path)?.sheet.slices.get(atlas.index)?;
        Some((path, slice))
    }

    /// The slice `entity` waits for, if it waits for one: the image's path and its identity.
    pub fn waiting_for(&self, entity: Entity) -> Option<(&str, u64)> {
        self.waiting.get(&entity).map(|(path, id)| (path.as_str(), *id))
    }

    /// The slice and the scale of the layout a sprite's atlas shows, for its pivot and its border.
    fn shown(&self, atlas: &TextureAtlas) -> Option<(&Slice, Vec2)> {
        let kept = self.by_path.get(self.path_of(&atlas.layout)?)?;
        Some((kept.sheet.slices.get(atlas.index)?, kept.sheet.scale(kept.fitted)))
    }
}

/// Adds sheets to every world with sprites: the slices given, a sprite's pivot and border kept the
/// slice's, and the layouts fitted to their images as they load. Once.
pub(crate) fn install(app: &mut bevy_app::App) {
    use bevy_ecs::schedule::IntoScheduleConfigs;

    if app.world().contains_resource::<SpriteSheets>() {
        return;
    }

    app.init_resource::<SpriteSheets>();
    app.add_systems(bevy_app::Last, (fit_layouts, follow_slices).chain());
}

/// Gives the world the slices of the image at `path`, as [`Sheet::parse`] reads `json`, or takes
/// them away with none: every sprite drawing one of its slices moved to where that slice now is, or
/// drawing the whole image where it is gone, and every sprite waiting for them given its slice.
///
/// # Errors
///
/// [`AbyssError::InvalidSpriteSheet`] for slices that cannot be read, the slices the world had
/// kept; [`AbyssError::AssetsNotEnabled`] for a world with no sprites.
pub fn use_sheet(world: &mut World, path: &str, json: Option<&str>) -> AbyssResult<()> {
    let sheet = json.map(Sheet::parse).transpose()?;
    if !world.contains_resource::<SpriteSheets>()
        || !world.contains_resource::<Assets<TextureAtlasLayout>>()
    {
        return Err(AbyssError::AssetsNotEnabled);
    }

    // What each sprite drawing a slice of it showed, by the slice's identity.
    let old_ids: Vec<u64> = world
        .resource::<SpriteSheets>()
        .by_path
        .get(path)
        .map(|kept| kept.sheet.slices.iter().map(|slice| slice.id).collect())
        .unwrap_or_default();

    let layout = match sheet {
        Some(sheet) => {
            let existing = world
                .resource::<SpriteSheets>()
                .by_path
                .get(path)
                .map(|kept| (kept.layout.clone(), kept.fitted));
            let (handle, fitted) = match existing {
                Some((handle, fitted)) => {
                    let fitted = if fitted == UVec2::ZERO { sheet.size } else { fitted };
                    // Kept where it is, so every sprite drawing it keeps its handle.
                    let made = sheet.layout(fitted);
                    let _ =
                        world.resource_mut::<Assets<TextureAtlasLayout>>().insert(&handle, made);
                    (handle, fitted)
                }
                None => {
                    let handle = world
                        .resource_mut::<Assets<TextureAtlasLayout>>()
                        .add(sheet.layout(sheet.size));
                    (handle, sheet.size)
                }
            };

            let mut sheets = world.resource_mut::<SpriteSheets>();
            sheets.by_layout.insert(handle.id(), path.to_owned());
            sheets.by_path.insert(path.to_owned(), Kept { sheet, layout: handle.clone(), fitted });
            sheets.said.retain(|(said, _)| said != path);
            Some(handle)
        }
        None => {
            let mut sheets = world.resource_mut::<SpriteSheets>();
            let gone = sheets.by_path.remove(path);
            if let Some(kept) = &gone {
                sheets.by_layout.remove(&kept.layout.id());
            }
            gone.map(|kept| kept.layout)
        }
    };

    let Some(layout) = layout else {
        return Ok(());
    };

    // Each sprite drawing one of its slices, moved to where that slice is now.
    let mut sprites = world.query::<(Entity, &mut Sprite)>();
    let mut lost = Vec::new();
    let new_index: HashMap<u64, usize> = world
        .resource::<SpriteSheets>()
        .by_path
        .get(path)
        .map(|kept| {
            kept.sheet.slices.iter().enumerate().map(|(at, slice)| (slice.id, at)).collect()
        })
        .unwrap_or_default();
    let still = world.resource::<SpriteSheets>().by_path.contains_key(path);

    for (entity, mut sprite) in sprites.iter_mut(world) {
        let Some(atlas) =
            sprite.texture_atlas.as_ref().filter(|atlas| atlas.layout.id() == layout.id())
        else {
            continue;
        };

        let id = old_ids.get(atlas.index).copied();
        match id.and_then(|id| new_index.get(&id).copied()) {
            Some(index) if still => {
                if atlas.index != index
                    && let Some(atlas) = sprite.texture_atlas.as_mut()
                {
                    atlas.index = index;
                }
            }
            _ => {
                sprite.texture_atlas = None;
                if let Some(id) = id.filter(|_| still) {
                    lost.push((entity, id));
                }
            }
        }
    }

    for (_, id) in lost {
        say_missing(world, path, id);
    }

    // Every sprite that waited for these slices given its slice.
    let waiting: Vec<(Entity, u64)> = world
        .resource::<SpriteSheets>()
        .waiting
        .iter()
        .filter(|(_, (wanted, _))| wanted == path)
        .map(|(entity, (_, id))| (*entity, *id))
        .collect();
    for (entity, id) in waiting {
        if still {
            world.resource_mut::<SpriteSheets>().waiting.remove(&entity);
            show(world, entity, path, Some(id));
        }
    }

    fit(world, path);
    follow_all(world);
    Ok(())
}

/// Has `entity`'s sprite show the slice of identity `slice` of the image at `path`, or the whole
/// image with none: as a sprite's image choice says ([`crate::sprite::choose_image`]). A slice of an
/// image whose slices the world does not have yet is waited for; one its image does not have is
/// said in the log, and the whole image drawn.
pub(crate) fn show(world: &mut World, entity: Entity, path: &str, slice: Option<u64>) {
    if !world.contains_resource::<SpriteSheets>() {
        return;
    }

    world.resource_mut::<SpriteSheets>().waiting.remove(&entity);

    // Which file its image is, for its Pixels Per Unit.
    if !path.is_empty()
        && let Some(image) = world.get::<Sprite>(entity).map(|sprite| sprite.image.id())
    {
        world.resource_mut::<SpriteSheets>().image_paths.insert(image, path.to_owned());
    }

    let found = slice.map(|id| {
        let sheets = world.resource::<SpriteSheets>();
        sheets.by_path.get(path).map(|kept| (kept.layout.clone(), kept.sheet.index_of(id)))
    });

    let atlas = match (slice, found) {
        (Some(_), Some(Some((layout, Some(index))))) => Some(TextureAtlas { layout, index }),
        (Some(id), Some(Some((_, None)))) => {
            say_missing(world, path, id);
            None
        }
        (Some(id), Some(None)) => {
            world.resource_mut::<SpriteSheets>().waiting.insert(entity, (path.to_owned(), id));
            None
        }
        _ => None,
    };

    let sheets_layout = |sprite: &Sprite, sheets: &SpriteSheets| {
        sprite.texture_atlas.as_ref().is_some_and(|atlas| sheets.path_of(&atlas.layout).is_some())
    };

    let ours = world
        .get::<Sprite>(entity)
        .is_some_and(|sprite| sheets_layout(sprite, world.resource::<SpriteSheets>()));
    let Some(mut sprite) = world.get_mut::<Sprite>(entity) else {
        return;
    };

    // A sprite drawing an atlas of a game's own is left with it unless a slice is asked for.
    if (atlas.is_some() || ours) && sprite.texture_atlas != atlas {
        sprite.texture_atlas = atlas;
    }

    fit(world, path);
    follow_one(world, entity);
}

/// The most slice names a mistake lists.
const MOST_NAMED: usize = 12;

/// Has an entity's sprite draw the slice called `name` of `image`, an image cut into slices, giving
/// it a sprite if it has none: what a game's code picks a slice by. False where the entity is gone.
///
/// # Errors
///
/// [`AbyssError::InvalidSpriteSheet`] for an image that is no file's, one not cut into slices, or
/// one with no slice of that name, saying which it has; and what giving the entity its image
/// refuses.
pub fn show_named(
    world: &mut World,
    registry: &crate::asset::AssetRegistry,
    entity: Entity,
    image: u64,
    name: &str,
) -> AbyssResult<bool> {
    let path = registry.asset_path(image)?.to_owned();
    if path.is_empty() {
        return Err(AbyssError::InvalidSpriteSheet(format!(
            "The image is no file's, so it has no slice called `{name}`"
        )));
    }
    let id = slice_named(world, &path, name)?;

    if !crate::asset::set_sprite_image(world, registry, entity, image)? {
        return Ok(false);
    }
    show(world, entity, &path, Some(id));
    Ok(true)
}

/// The identity of the slice called `name` of the image at `path`.
///
/// # Errors
///
/// [`AbyssError::InvalidSpriteSheet`] for an image not cut into slices, or one with no slice of
/// that name, saying which it has.
pub(crate) fn slice_named(world: &World, path: &str, name: &str) -> AbyssResult<u64> {
    let Some(sheet) = world.get_resource::<SpriteSheets>().and_then(|sheets| sheets.sheet(path))
    else {
        return Err(AbyssError::InvalidSpriteSheet(format!(
            "{path} is not cut into slices, so it has none called `{name}`"
        )));
    };
    sheet.slices.iter().find(|slice| slice.name == name).map(|slice| slice.id).ok_or_else(|| {
        let names: Vec<&str> =
            sheet.slices.iter().take(MOST_NAMED).map(|slice| slice.name.as_str()).collect();
        let more = sheet.slices.len().saturating_sub(MOST_NAMED);
        AbyssError::InvalidSpriteSheet(format!(
            "{path} has no slice called `{name}`; it has {}{}",
            if names.is_empty() { "none".to_owned() } else { names.join(", ") },
            if more > 0 { format!(" and {more} more") } else { String::new() }
        ))
    })
}

/// Says in the log that the image at `path` has no slice of identity `id`, once for each.
fn say_missing(world: &mut World, path: &str, id: u64) {
    if world.resource_mut::<SpriteSheets>().said.insert((path.to_owned(), id)) {
        bevy_log::warn!(
            "{path} has no slice {}, so a sprite that showed it draws the whole image",
            id_text(id)
        );
    }
}

/// Fits the layout of the image at `path` to the image, as loaded, from the size of any sprite
/// drawing it; nothing where none is, or its image is not loaded.
fn fit(world: &mut World, path: &str) {
    let Some(layout) =
        world.resource::<SpriteSheets>().by_path.get(path).map(|kept| kept.layout.id())
    else {
        return;
    };

    let mut sprites = world.query::<&Sprite>();
    let size = {
        let images = world.get_resource::<Assets<Image>>();
        sprites
            .iter(world)
            .filter(|sprite| {
                sprite.texture_atlas.as_ref().is_some_and(|atlas| atlas.layout.id() == layout)
            })
            .find_map(|sprite| images.and_then(|images| images.get(&sprite.image)).map(Image::size))
    };

    if let Some(size) = size {
        world.resource_scope(|world, mut sheets: Mut<SpriteSheets>| {
            refit(&mut sheets, &mut world.resource_mut::<Assets<TextureAtlasLayout>>(), path, size);
        });
    }
}

/// Makes the layout of the image at `path` again for an image of `size`, where it was made for
/// another; whether it did.
fn refit(
    sheets: &mut SpriteSheets,
    layouts: &mut Assets<TextureAtlasLayout>,
    path: &str,
    size: UVec2,
) -> bool {
    let Some(kept) = sheets.by_path.get_mut(path) else {
        return false;
    };
    if kept.fitted == size || size.x == 0 || size.y == 0 {
        return false;
    }

    kept.fitted = size;
    let _ = layouts.insert(&kept.layout, kept.sheet.layout(size));
    true
}

/// Fits each sheet's layout to its image as the image loads or is imported again: from the size of
/// the image of a sprite drawing it.
fn fit_layouts(
    sprites: Query<&Sprite>,
    images: Res<Assets<Image>>,
    mut sheets: ResMut<SpriteSheets>,
    mut layouts: ResMut<Assets<TextureAtlasLayout>>,
) {
    // Read first, and written only where one is fitted to another size, so the slices are not
    // marked changed at every frame.
    let mut unfit = HashMap::new();
    for sprite in &sprites {
        let Some(atlas) = &sprite.texture_atlas else {
            continue;
        };
        let Some(path) = sheets.path_of(&atlas.layout) else {
            continue;
        };
        if let Some(image) = images.get(&sprite.image)
            && sheets.by_path.get(path).is_some_and(|kept| kept.fitted != image.size())
        {
            unfit.insert(path.to_owned(), image.size());
        }
    }

    for (path, size) in unfit {
        refit(&mut sheets, &mut layouts, &path, size);
    }
}

/// Keeps each sprite drawing a slice placed by the slice's pivot, and a Sliced one by its border, as
/// the sprite changes, and every one as the slices do.
fn follow_slices(mut sprites: Query<(&mut Sprite, &mut Anchor)>, sheets: Res<SpriteSheets>) {
    let every = sheets.is_changed();
    for (mut sprite, mut anchor) in &mut sprites {
        if !every && !sprite.is_changed() {
            continue;
        }
        let Some((pivot, border)) = sprite
            .texture_atlas
            .as_ref()
            .and_then(|atlas| sheets.shown(atlas))
            .map(|(slice, scale)| (slice.pivot, border_of(slice, scale)))
        else {
            continue;
        };

        if anchor.as_vec() != pivot {
            *anchor = Anchor(pivot);
        }

        // Written only where it differs, so a sprite is not marked changed again at every frame.
        if matches!(&sprite.image_mode, SpriteImageMode::Sliced(slicer) if slicer.border != border)
            && let SpriteImageMode::Sliced(slicer) = &mut sprite.image_mode
        {
            slicer.border = border;
        }
    }
}

/// A slice's border as Bevy's slicer takes one, in the image's pixels as it is loaded.
fn border_of(slice: &Slice, scale: Vec2) -> bevy_sprite::BorderRect {
    let [left, top, right, bottom] = slice.border;
    bevy_sprite::BorderRect {
        min_inset: Vec2::new(left, top) * scale,
        max_inset: Vec2::new(right, bottom) * scale,
    }
}

/// [`follow_slices`] at once for one sprite, as its slice is chosen.
fn follow_one(world: &mut World, entity: Entity) {
    let shown = world
        .get::<Sprite>(entity)
        .and_then(|sprite| sprite.texture_atlas.as_ref())
        .and_then(|atlas| {
            world
                .resource::<SpriteSheets>()
                .shown(atlas)
                .map(|(slice, scale)| (slice.pivot, border_of(slice, scale)))
        });
    let Some((pivot, border)) = shown else {
        return;
    };

    if let Some(mut anchor) = world.get_mut::<Anchor>(entity)
        && anchor.as_vec() != pivot
    {
        *anchor = Anchor(pivot);
    }

    if let Some(mut sprite) = world.get_mut::<Sprite>(entity)
        && matches!(&sprite.image_mode, SpriteImageMode::Sliced(slicer) if slicer.border != border)
        && let SpriteImageMode::Sliced(slicer) = &mut sprite.image_mode
    {
        slicer.border = border;
    }
}

/// [`follow_slices`] at once for every sprite drawing a slice, as the slices change.
fn follow_all(world: &mut World) {
    let entities: Vec<Entity> =
        world.query_filtered::<Entity, With<Sprite>>().iter(world).collect();
    for entity in entities {
        follow_one(world, entity);
    }
}

/// The rectangles round each island of the image file at `source` that is not clear, as the
/// module's notes say: none narrower and shorter than `least` pixels, in rows from the top, each
/// from the left; and the image's size.
///
/// # Errors
///
/// [`AbyssError::InvalidImage`] for a file that cannot be read or decoded.
#[cfg(feature = "editor")]
pub fn islands(source: &std::path::Path, least: u32) -> AbyssResult<(Vec<URect>, UVec2)> {
    let decoded = image::ImageReader::open(source)
        .and_then(|reader| reader.with_guessed_format())
        .map_err(|why| {
            AbyssError::InvalidImage(format!("{} could not be read: {why}", source.display()))
        })?
        .decode()
        .map_err(|why| {
            AbyssError::InvalidImage(format!("{} could not be read: {why}", source.display()))
        })?
        .into_rgba8();

    let (width, height) = decoded.dimensions();
    let solid: Vec<bool> = decoded.pixels().map(|pixel| pixel.0[3] > 0).collect();
    Ok((islands_of(&solid, width, height, least), UVec2::new(width, height)))
}

/// [`islands`] of a mask of which pixels are not clear, a row at a time from the top.
#[cfg(feature = "editor")]
pub(crate) fn islands_of(solid: &[bool], width: u32, height: u32, least: u32) -> Vec<URect> {
    let (w, h) = (width as usize, height as usize);
    let mut seen = vec![false; solid.len()];
    let mut rects = Vec::new();
    let mut stack = Vec::new();

    for start in 0..solid.len() {
        if !solid[start] || seen[start] {
            continue;
        }

        seen[start] = true;
        stack.push(start);
        let (mut min, mut max) = (UVec2::MAX, UVec2::ZERO);
        while let Some(at) = stack.pop() {
            let (x, y) = (at % w, at / w);
            min = min.min(UVec2::new(x as u32, y as u32));
            max = max.max(UVec2::new(x as u32, y as u32));
            for dy in -1i64..=1 {
                for dx in -1i64..=1 {
                    let (nx, ny) = (x as i64 + dx, y as i64 + dy);
                    if nx < 0 || ny < 0 || nx >= w as i64 || ny >= h as i64 {
                        continue;
                    }
                    let next = ny as usize * w + nx as usize;
                    if solid[next] && !seen[next] {
                        seen[next] = true;
                        stack.push(next);
                    }
                }
            }
        }
        rects.push(URect::from_corners(min, max + UVec2::ONE));
    }

    // Islands whose rectangles overlap are one: a figure with a part apart from the rest. Each
    // pass takes into each rectangle every later one it overlaps, until a pass takes none.
    let mut merged = true;
    while merged {
        merged = false;
        let mut kept: Vec<URect> = Vec::with_capacity(rects.len());
        for rect in rects {
            match kept.iter_mut().find(|other| !other.intersect(rect).is_empty()) {
                Some(other) => {
                    *other = other.union(rect);
                    merged = true;
                }
                None => kept.push(rect),
            }
        }
        rects = kept;
    }

    rects.retain(|rect| rect.width() >= least || rect.height() >= least);

    // In rows: a rectangle reaching down into the row above is in it; each row from the left.
    rects.sort_by_key(|rect| (rect.min.y, rect.min.x));
    let mut rows: Vec<(u32, u32, Vec<URect>)> = Vec::new();
    for rect in rects {
        match rows.last_mut() {
            Some((_, bottom, row)) if rect.min.y < *bottom => {
                *bottom = (*bottom).max(rect.max.y);
                row.push(rect);
            }
            _ => rows.push((rect.min.y, rect.max.y, vec![rect])),
        }
    }

    rows.into_iter()
        .flat_map(|(_, _, mut row)| {
            row.sort_by_key(|rect| rect.min.x);
            row
        })
        .collect()
}
