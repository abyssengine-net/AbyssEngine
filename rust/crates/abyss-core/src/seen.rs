//! What the Scene panel shows inside a rectangle of it: every entity visible there.
//!
//! # What it is for
//!
//! A rectangle dragged out in the editor's Scene panel selects what it shows of the scene. An
//! entity is visible in it where a pixel the rectangle covers shows that entity, nearer than
//! anything else drawn there; part of one is enough. What is hidden behind something else is not
//! visible, so the rectangle selects what the view shows, as a click selects the topmost thing
//! under the pointer.
//!
//! # What it tests
//!
//! What a click can hit, by the same rules (see [`crate::pick`]): every entity with a mesh the
//! engine's camera draws, and only the face sides its material draws. Each is rasterized into a
//! buffer of the rectangle's pixels by its screen-space triangles, as the outline rasterizes the
//! selection (see [`crate::gizmo`]), and keeps, at each pixel whose center it covers, whatever
//! is nearest: a depth buffer, as a renderer keeps one. The depth kept is its inverse, which is
//! linear across a triangle on screen where depth itself is not, or for an orthographic camera
//! the depth itself, which is (see [`View::nearness`]).
//!
//! A sprite is visible where its visible part is (see [`crate::sprite::world_triangles`]), and
//! over whatever 3D is there, as it is drawn over all of it; of two sprites, the one drawn over
//! the other is visible, by its sorting layer, its order and the project's axis (see
//! [`crate::pick`]). So sprites are rasterized after the meshes, in draw order, each over what is
//! there.
//!
//! Only the rectangle's own pixels are rasterized, so a query costs as much as the rectangle is
//! large and the meshes are many; the editor queries again whenever the rectangle changes.

use bevy_asset::Assets;
use bevy_camera::visibility::RenderLayers;
use bevy_ecs::entity::Entity;
use bevy_ecs::query::With;
use bevy_ecs::world::World;
use bevy_math::{Vec2, Vec3};
use bevy_mesh::{Mesh, Mesh3d};
use bevy_pbr::MeshMaterial3d;
use bevy_sprite::Sprite;
use bevy_transform::components::GlobalTransform;

use crate::gizmo::{Lens, View, clip_near, drawn, span};
use crate::pick::Sides;
use crate::surface::SurfaceMaterial;

/// The entities seen in the rectangle from `from` to `to`, two of its opposite corners, from the
/// view's top-left corner in the lens's units, through `lens`: each once, as [`Entity::to_bits`]
/// packs it, in no order. None where nothing is drawn there, for a rectangle that holds the middle
/// of no pixel of the view, and for a lens that sees nothing.
pub fn seen_in(world: &mut World, lens: &Lens, from: Vec2, to: Vec2) -> Vec<u64> {
    let Some(view) = View::new(lens) else {
        return Vec::new();
    };

    let Some(mut picture) = Picture::new(&view, from.min(to), from.max(to)) else {
        return Vec::new();
    };

    // Not a Terrain's patch, whose grid is lifted on the GPU alone: the Terrain is seen, below.
    let mut query = world.query_filtered::<(
        Entity,
        &Mesh3d,
        &GlobalTransform,
        Option<&RenderLayers>,
        Option<&MeshMaterial3d<SurfaceMaterial>>,
        Option<&crate::ui::PanelSurface>,
    ), bevy_ecs::query::Without<crate::terrain::TerrainPatch>>();
    let mut sprites =
        world.query_filtered::<(Entity, &GlobalTransform, Option<&RenderLayers>), (With<Sprite>, bevy_ecs::query::Without<crate::engine::EngineOwned>)>();
    // A flat panel's surface, drawn among the sprites through a 2D camera.
    let mut flats = world.query_filtered::<
        (Entity, &GlobalTransform, Option<&RenderLayers>),
        (With<crate::ui::PanelSurface>, With<bevy_mesh::Mesh2d>),
    >();
    // A Terrain's ground, which its patches draw from its heights on the GPU alone.
    let mut terrains =
        world.query_filtered::<(Entity, Option<&RenderLayers>), With<crate::terrain::Terrain>>();
    // A Tilemap's squares of tiles, drawn among the sprites, each seen as its Tilemap.
    let mut tiles = world.query_filtered::<
        (Entity, &GlobalTransform, Option<&RenderLayers>),
        With<crate::tilemap::TileChunk>,
    >();

    let world = &*world;
    let seen = crate::pick::seen(world);
    let unlayered = RenderLayers::default();

    let meshes = world.get_resource::<Assets<Mesh>>();
    let materials = world.get_resource::<Assets<SurfaceMaterial>>();

    let mut entities = Vec::new();
    for (entity, mesh, transform, layers, material, surface) in query.iter(world) {
        if !layers.unwrap_or(&unlayered).intersects(&seen) || !crate::pick::shown(world, entity) {
            continue;
        }

        let Some(triangles) = meshes
            .and_then(|meshes| meshes.get(&mesh.0))
            .and_then(|mesh| crate::pick::world_triangles(world, entity, mesh, transform))
        else {
            continue;
        };

        // A panel's surface, drawn from the front alone, is seen as its panel.
        let sides = match surface {
            Some(_) => Sides::Front,
            None => material
                .and_then(|material| materials?.get(&material.0))
                .map_or(Sides::Both, |material| {
                    Sides::drawn_through(material.base.cull_mode, transform)
                }),
        };

        let owner = entities.len() as u32;
        entities.push(surface.map_or(entity, |surface| surface.panel));
        fill_triangles(&mut picture, &view, triangles, sides, owner);
    }

    // A Terrain's ground as its patches are drawn around this camera, each at its level, without
    // the sliding between levels; from above, as its back faces are not drawn.
    let eye = Vec3::from(lens.position);
    for (entity, layers) in terrains.iter(world) {
        if !layers.unwrap_or(&unlayered).intersects(&seen) || !crate::pick::shown(world, entity) {
            continue;
        }
        let Some(triangles) = crate::terrain::drawn_triangles(world, entity, eye) else {
            continue;
        };
        let owner = entities.len() as u32;
        entities.push(entity);
        fill_triangles(&mut picture, &view, triangles, Sides::Front, owner);
    }

    let mut over: Vec<(crate::sprite::DrawOrder, Entity)> = sprites
        .iter(world)
        .chain(flats.iter(world))
        .chain(tiles.iter(world))
        .filter(|(entity, _, layers)| {
            // A square of tiles is shown as its Tilemap is.
            let shown_as = world
                .get::<crate::tilemap::TileChunk>(*entity)
                .map_or(*entity, |chunk| chunk.tilemap);
            layers.unwrap_or(&unlayered).intersects(&seen) && crate::pick::shown(world, shown_as)
        })
        .map(|(entity, transform, _)| {
            let key = crate::sprite::draw_order(world, entity)
                .unwrap_or_else(|| crate::sprite::DrawOrder::plain(transform.translation().z));
            (key, entity)
        })
        .collect();
    over.sort_by(|a, b| a.0.compare(&b.0));

    for (_, entity) in over {
        // A flat panel's surface is seen as its panel, its rectangle what it draws; a square of
        // tiles as its Tilemap, where its tiles are.
        let chunk = world.get::<crate::tilemap::TileChunk>(entity);
        let (seen_as, triangles) = match (world.get::<crate::ui::PanelSurface>(entity), chunk) {
            (Some(surface), _) => {
                let Some(flat) = crate::ui::panel::flat_triangles(world, entity) else {
                    continue;
                };
                (surface.panel, flat.to_vec())
            }
            (None, Some(chunk)) => {
                let Some(triangles) = world
                    .get::<bevy_mesh::Mesh2d>(entity)
                    .zip(world.get::<GlobalTransform>(entity))
                    .and_then(|(mesh, transform)| {
                        let mesh = meshes?.get(&mesh.0)?;
                        crate::pick::world_triangles(world, entity, mesh, transform)
                    })
                else {
                    continue;
                };
                (chunk.tilemap, triangles.collect::<Vec<_>>())
            }
            (None, None) => {
                if picture.misses(&view, world, entity) {
                    continue;
                }
                let Some(triangles) = crate::sprite::world_triangles(world, entity) else {
                    continue;
                };
                (entity, triangles.into_iter().map(|(triangle, _)| triangle).collect::<Vec<_>>())
            }
        };

        // A Tilemap's squares are one owner, so it is said once however many of them are seen.
        let owner = match entities.iter().position(|&known| chunk.is_some() && known == seen_as) {
            Some(at) => at as u32,
            None => {
                entities.push(seen_as);
                (entities.len() - 1) as u32
            }
        };

        for triangle in triangles {
            let corners = triangle.map(|corner| view.to_view(corner));
            if let Some(shape) = clip_near(corners, view.near) {
                let on_screen = shape.corners.map(|corner| view.to_screen(corner));
                for i in 1..shape.count - 1 {
                    picture.fill(
                        [on_screen[0], on_screen[i], on_screen[i + 1]],
                        [f32::INFINITY; 3],
                        owner,
                    );
                }
            }
        }
    }

    let mut found = vec![false; entities.len()];
    for &owner in &picture.owners {
        if owner != NOBODY {
            found[owner as usize] = true;
        }
    }

    entities
        .iter()
        .zip(found)
        .filter_map(|(entity, found)| found.then_some(entity.to_bits()))
        .collect()
}

/// What a pixel no entity is seen at holds.
const NOBODY: u32 = u32::MAX;

/// Fills `picture` with `triangles`, in the world, as `owner`'s, where `view` sees their `sides`
/// and they are nearer than what is there.
fn fill_triangles(
    picture: &mut Picture,
    view: &View,
    triangles: impl IntoIterator<Item = [Vec3; 3]>,
    sides: Sides,
    owner: u32,
) {
    for triangle in triangles {
        let corners = triangle.map(|corner| view.to_view(corner));
        if !drawn(view, corners, sides) {
            continue;
        }

        if let Some(shape) = clip_near(corners, view.near) {
            let on_screen = shape.corners.map(|corner| view.to_screen(corner));
            let nearness = shape.corners.map(|corner: Vec3| view.nearness(corner));

            for i in 1..shape.count - 1 {
                picture.fill(
                    [on_screen[0], on_screen[i], on_screen[i + 1]],
                    [nearness[0], nearness[i], nearness[i + 1]],
                    owner,
                );
            }
        }
    }
}

/// The pixels of the view whose middles are in a rectangle: at each, how near the nearest thing
/// drawn there is, as [`View::nearness`] says, and whose it is.
struct Picture {
    /// The first column, and the first row, of the view in the picture.
    first: (usize, usize),
    width: usize,
    height: usize,
    nearness: Vec<f32>,
    owners: Vec<u32>,
}

impl Picture {
    /// The pixels of `view` whose middles are from `low` to `high`; none where there are none.
    fn new(view: &View, low: Vec2, high: Vec2) -> Option<Self> {
        let (columns, rows) = (view.size.x.ceil() as usize, view.size.y.ceil() as usize);
        let (left, right) = span(low.x, high.x, columns)?;
        let (top, bottom) = span(low.y, high.y, rows)?;
        let (width, height) = (right - left + 1, bottom - top + 1);

        Some(Self {
            first: (left, top),
            width,
            height,
            nearness: vec![f32::NEG_INFINITY; width * height],
            owners: vec![NOBODY; width * height],
        })
    }

    /// Whether an entity's sprite is nowhere in the picture: its rectangle wholly in front of the
    /// camera, and on the screen wholly beside the picture's pixels. Asked before its shape is laid
    /// on, so the many sprites a scene can hold cost little where the rectangle is not.
    fn misses(&self, view: &View, world: &World, entity: Entity) -> bool {
        let (Some((middle, half)), Some(transform)) =
            (crate::sprite::local_bounds(world, entity), world.get::<GlobalTransform>(entity))
        else {
            return false;
        };

        let corners = [(-1.0, -1.0), (1.0, -1.0), (1.0, 1.0), (-1.0, 1.0)].map(|(x, y)| {
            view.to_view(transform.transform_point(middle + half * Vec3::new(x, y, 0.0)))
        });
        if corners.iter().any(|corner| corner.z > -view.near || !corner.is_finite()) {
            return false;
        }

        let on_screen = corners.map(|corner| view.to_screen(corner));
        let low = on_screen.iter().fold(Vec2::INFINITY, |low, &corner| low.min(corner));
        let high = on_screen.iter().fold(Vec2::NEG_INFINITY, |high, &corner| high.max(corner));
        let (first, last) = (
            Vec2::new(self.first.0 as f32, self.first.1 as f32),
            Vec2::new((self.first.0 + self.width) as f32, (self.first.1 + self.height) as f32),
        );
        high.cmplt(first).any() || low.cmpgt(last).any()
    }

    /// Marks each pixel whose middle a triangle on the screen covers as `owner`'s, where the
    /// triangle is nearer there than what the pixel holds; `nearness` is each corner's, as
    /// [`View::nearness`] says, or infinite at all three for one laid over whatever is there.
    fn fill(&mut self, corners: [Vec2; 3], nearness: [f32; 3], owner: u32) {
        let [a, b, c] = corners;
        let area = (b - a).perp_dot(c - a);

        // Laid over what is there, as a sprite is: not worked out across it, where a share of none
        // of what is infinite is not a number.
        let over = nearness.iter().all(|&near| near == f32::INFINITY);
        if area == 0.0 || !area.is_finite() {
            return;
        }

        let low = a.min(b).min(c) - Vec2::new(self.first.0 as f32, self.first.1 as f32);
        let high = a.max(b).max(c) - Vec2::new(self.first.0 as f32, self.first.1 as f32);
        let (Some((left, right)), Some((top, bottom))) =
            (span(low.x, high.x, self.width), span(low.y, high.y, self.height))
        else {
            return;
        };

        for row in top..=bottom {
            for column in left..=right {
                let middle = Vec2::new(
                    (self.first.0 + column) as f32 + 0.5,
                    (self.first.1 + row) as f32 + 0.5,
                );

                // How much of the triangle each corner is at the pixel's middle: all three at
                // least none where it is inside, the corner's share of the whole across from it.
                let shares = [
                    (c - b).perp_dot(middle - b) / area,
                    (a - c).perp_dot(middle - c) / area,
                    (b - a).perp_dot(middle - a) / area,
                ];

                if shares.iter().any(|&share| share < 0.0) {
                    continue;
                }

                let near = if over {
                    f32::INFINITY
                } else {
                    shares[0] * nearness[0] + shares[1] * nearness[1] + shares[2] * nearness[2]
                };
                let at = row * self.width + column;
                if near > self.nearness[at] || over {
                    self.nearness[at] = near;
                    self.owners[at] = owner;
                }
            }
        }
    }
}

#[cfg(test)]
mod tests;
