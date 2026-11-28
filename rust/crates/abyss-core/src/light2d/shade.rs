//! What a light reaches past what casts shadows: the polygon round it no caster's edge hides, and
//! whether a line from it to a point is crossed by one.
//!
//! # Which edges cast
//!
//! A caster is edges with what it is made of on their left ([`Edge`]), as a Tilemap's outline is
//! (`crate::tilemap::outline_of`), or a line met from both sides, as its one-way tiles' tops are.
//! An edge casts a shadow only from the far side of its caster as the light sees it - where the
//! light is on its left, behind it - so the faces turned to a light are lit, and so is the caster
//! itself, and the shadow begins where the light leaves it. A line met from both sides always casts.
//!
//! # The polygon
//!
//! A ray goes out from the light at every corner of every edge it might meet, and either side of
//! each a hair round ([`TURN`]), and at [`RAYS`] steps all the way round between them for the edge
//! of its reach. Each stops at the nearest edge it meets, or at the reach; joined in the order they
//! go round, where they stop is the polygon, each of its triangles with the light at a corner. The
//! two rays round a corner are what turn the polygon past it: one stops on the edge, the other goes
//! on past it, so a shadow's side is the line from the light through the corner.

use bevy_math::Vec2;

/// How many rays go all the way round, between the corners: the polygon's edge where nothing stops
/// them, a chord of a 64th of a turn, at its most a thousandth of the reach inside it - where the
/// light has fallen off to nothing.
pub(crate) const RAYS: usize = 64;

/// How far round either side of a corner its two rays go, in radians: a ten-thousandth, a
/// thousandth of a unit at ten units out.
const TURN: f32 = 1.0e-4;

/// An edge of a caster, from `from` to `to`, what it is made of on its left; or a line met from
/// both sides.
#[derive(Debug, Clone, Copy, PartialEq)]
pub(crate) struct Edge {
    pub from: Vec2,
    pub to: Vec2,
    /// Whether it is a line, met from both sides, rather than the side of something.
    pub both_sides: bool,
}

impl Edge {
    /// The side of something, from `from` to `to`, what it is made of on its left.
    pub fn side(from: Vec2, to: Vec2) -> Self {
        Self { from, to, both_sides: false }
    }

    /// A line, met from both sides.
    pub fn line(from: Vec2, to: Vec2) -> Self {
        Self { from, to, both_sides: true }
    }

    /// Whether it casts a shadow from a light at `light`: a line always, a side where the light is
    /// behind it, on its left; see the module's notes.
    pub fn casts_from(&self, light: Vec2) -> bool {
        self.both_sides || (self.to - self.from).perp_dot(light - self.from) > 0.0
    }

    /// Whether any of it is within `reach` of `point`.
    pub fn within(&self, point: Vec2, reach: f32) -> bool {
        let along = self.to - self.from;
        let length = along.length_squared();
        let share = if length > 0.0 {
            ((point - self.from).dot(along) / length).clamp(0.0, 1.0)
        } else {
            0.0
        };
        (self.from + along * share).distance_squared(point) <= reach * reach
    }

    /// How far along a ray from `origin` going `direction`, of length one, it meets this edge:
    /// none where it does not.
    fn met(&self, origin: Vec2, direction: Vec2) -> Option<f32> {
        let along = self.to - self.from;
        let across = direction.perp_dot(along);
        if across.abs() < 1.0e-12 {
            return None;
        }

        let to_start = self.from - origin;
        let distance = to_start.perp_dot(along) / across;
        let share = to_start.perp_dot(direction) / across;
        (distance >= 0.0 && (0.0..=1.0).contains(&share)).then_some(distance)
    }
}

/// The polygon a light at `origin` reaches, as far as `reach`, past `edges` - each of which casts,
/// as [`Edge::casts_from`] says the caller has already chosen - going round the way angles do; see
/// the module's notes.
pub(crate) fn reached(origin: Vec2, reach: f32, edges: &[Edge]) -> Vec<Vec2> {
    let mut angles: Vec<f32> = (0..RAYS)
        .map(|step| step as f32 / RAYS as f32 * std::f32::consts::TAU - std::f32::consts::PI)
        .collect();
    for edge in edges {
        for corner in [edge.from, edge.to] {
            let to = corner - origin;
            if to.length_squared() > 0.0 {
                let angle = to.y.atan2(to.x);
                angles.extend([angle - TURN, angle, angle + TURN]);
            }
        }
    }
    angles.sort_by(f32::total_cmp);
    angles.dedup_by(|later, earlier| *later - *earlier < 1.0e-7);

    angles
        .into_iter()
        .map(|angle| {
            let direction = Vec2::from_angle(angle);
            let distance =
                edges.iter().filter_map(|edge| edge.met(origin, direction)).fold(reach, f32::min);
            origin + direction * distance
        })
        .collect()
}

/// Whether a line from `from` to `to` is crossed by any of `edges` before it gets there.
pub(crate) fn hidden(from: Vec2, to: Vec2, edges: &[Edge]) -> bool {
    let along = to - from;
    let length = along.length();
    if length <= 0.0 {
        return false;
    }

    let direction = along / length;
    // Short of the point by a hair, so a point on an edge is not hidden by it.
    edges.iter().filter_map(|edge| edge.met(from, direction)).any(|met| met < length - 1.0e-5)
}

/// The triangles of a polygon going round `origin`, three corners each, `origin` the first of
/// each: what draws it.
pub(crate) fn fan(origin: Vec2, polygon: &[Vec2], into: &mut Vec<[f32; 2]>) {
    for (at, &corner) in polygon.iter().enumerate() {
        let next = polygon[(at + 1) % polygon.len()];
        into.extend([origin.to_array(), corner.to_array(), next.to_array()]);
    }
}
