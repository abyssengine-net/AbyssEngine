//! Splines: smooth paths through knots - a moving platform's route, an enemy's patrol, a rail, a
//! track - drawn in the Scene view and read by game code.
//!
//! # What it holds
//!
//! [`Spline`] is what a person sets and a scene saves: its knots, in its entity's own space (moved,
//! turned and scaled with it, as a Line's points are), and whether it goes on from its last knot
//! back to its first (Closed). Each [`SplineKnot`] is a place the path goes through, with two
//! handles: offsets from it, the In one toward where the path comes from and the Out one toward
//! where it goes. Its [`KnotMode`] says which of them count.
//!
//! Between two knots the path is a cubic Bezier curve: from the first knot, pulled toward the end of
//! its Out handle, then toward the end of the next knot's In handle, to the next knot (bevy_curve
//! 0.20.1, `src/cubic_splines/mod.rs:984`, `CubicSegment::new_bezier`). A closed spline also goes
//! from its last knot to its first.
//!
//! # Knot modes
//!
//! - **Auto**: smooth, its handles worked out from its neighbors ([`handles_of`]): along the line
//!   from the knot before it to the knot after, each a third as long as the way to the knot on its
//!   side, so the path neither overshoots a short span nor flattens a long one. An open spline's
//!   first and last knots aim at their neighbor's handle; two alone make a straight path.
//! - **Mirrored**: its handles in line and as long: the Out one as set, the In one its opposite.
//! - **Broken**: each handle as set, for a sharp turn that still curves.
//! - **Corner**: no handles: the path leaves it straight toward its neighbor's handle.
//!
//! # Along it
//!
//! A distance along a spline is in the world's units, however its entity is scaled. Its curve,
//! and its length at even steps of each span ([`SplineTable`]), turn a distance into a place: kept
//! by the world ([`SplineTables`]) and made again only when the spline changes or its entity is
//! scaled differently, so a still spline costs nothing per frame however much is read of it. An
//! open spline's distances stop at its ends; a closed one's go round.
//!
//! # From game code
//!
//! C# (`world.Splines`) and Rust ([`GameSplines`]) read the place and the way along it at a
//! distance, its length and the distance nearest a point, in the world, and set and read its
//! knots.
//!
//! # Following
//!
//! A [`SplineFollower`] moves its entity along a spline at an even speed while the game plays, with
//! no code: stopping, going round again or turning back at an end, and turned the way it goes if
//! asked; see [`follower`].
//!
//! # In the editor
//!
//! The Scene view draws every shown spline's curve, the selected ones brighter with the handles of
//! their knots that have any (`draw`), as a game's gizmos are drawn ([`crate::game_gizmos`]): only
//! there, never in the Game view or a built game. Its knots and handles are dragged with the
//! Inspector's Edit Spline.

use std::borrow::Cow;

use bevy_app::{App, PostUpdate};
use bevy_curve::CubicSegment;
use bevy_ecs::entity::EntityHashMap;
use bevy_ecs::prelude::*;
use bevy_ecs::system::SystemParam;
use bevy_math::{Affine3A, Mat3A, Vec3};
use bevy_reflect::Reflect;
use bevy_reflect::prelude::ReflectDefault;
use bevy_transform::TransformSystems;
use bevy_transform::components::{GlobalTransform, Transform};

use crate::hint::Tooltip;
use crate::{AbyssError, AbyssResult};

pub mod follower;
pub use follower::{FaceAlong, FollowEnd, Followers, SplineFollower, follow};

#[cfg(test)]
mod tests;

/// How many even steps of its parameter each span's length is measured in: enough that the path
/// read at a distance is within a thousandth of the way along a span of a tight turn.
pub const STEPS: usize = 32;

/// How a spline turns at a knot; see the module's notes.
#[derive(Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Default, Clone, PartialEq)]
#[repr(u32)]
pub enum KnotMode {
    /// Smooth through its neighbors, its handles worked out from where they are.
    #[default]
    Auto = 0,
    /// Its handles in line and as long: the Out one as set, the In one its opposite.
    Mirrored = 1,
    /// Each handle as set.
    Broken = 2,
    /// No handles: straight toward each neighbor.
    Corner = 3,
}

impl KnotMode {
    /// The mode the ABI numbers `code`, if it numbers one.
    pub fn from_code(code: u32) -> Option<Self> {
        [Self::Auto, Self::Mirrored, Self::Broken, Self::Corner]
            .into_iter()
            .find(|&mode| mode as u32 == code)
    }
}

/// One place a spline goes through, and how it turns there; see the module's notes.
#[derive(Reflect, Clone, Copy, Debug, Default, PartialEq)]
#[reflect(Default, Clone, PartialEq)]
pub struct SplineKnot {
    /// Where it is, in its spline's entity's space.
    pub position: Vec3,
    /// How the path turns at it.
    pub mode: KnotMode,
    /// Its In handle, from it toward where the path comes from: what Broken curves by.
    pub handle_in: Vec3,
    /// Its Out handle, from it toward where the path goes: what Mirrored and Broken curve by.
    pub handle_out: Vec3,
}

impl SplineKnot {
    /// An Auto knot at `position`.
    pub fn at(position: Vec3) -> Self {
        Self { position, ..Self::default() }
    }
}

/// A smooth path through knots. See the module's notes.
#[derive(Component, Reflect, Clone, Debug, PartialEq)]
#[reflect(Component, Default, Clone)]
#[require(Transform)]
pub struct Spline {
    /// Its knots, in order, in its entity's space.
    #[reflect(@Tooltip("The places it goes through, in order, in its entity's space, and how it turns at each. Edit Spline places them in the Scene view."))]
    pub knots: Vec<SplineKnot>,
    /// Whether it goes on from its last knot back to its first.
    #[reflect(@Tooltip("Goes on from its last knot back to its first: a loop, a race track."))]
    pub closed: bool,
}

impl Default for Spline {
    /// Three Auto knots on its entity's XY plane, from it four units along X, arching a unit up
    /// between.
    fn default() -> Self {
        Self {
            knots: vec![
                SplineKnot::at(Vec3::ZERO),
                SplineKnot::at(Vec3::new(2.0, 1.0, 0.0)),
                SplineKnot::at(Vec3::new(4.0, 0.0, 0.0)),
            ],
            closed: false,
        }
    }
}

/// A knot as a game's code says it across the C ABI: where it is, its mode by its number, and its
/// handles, each its X, Y and Z.
#[repr(C)]
#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct KnotData {
    /// Where it is, in its spline's entity's space.
    pub position: [f32; 3],
    /// How the path turns at it: [`KnotMode`]'s number.
    pub mode: u32,
    /// Its In handle.
    pub handle_in: [f32; 3],
    /// Its Out handle.
    pub handle_out: [f32; 3],
}

impl KnotData {
    /// The knot it says.
    ///
    /// # Errors
    ///
    /// [`AbyssError::UnknownKnotMode`] for a mode no [`KnotMode`] is numbered.
    pub fn knot(&self) -> AbyssResult<SplineKnot> {
        Ok(SplineKnot {
            position: Vec3::from_array(self.position),
            mode: KnotMode::from_code(self.mode).ok_or(AbyssError::UnknownKnotMode(self.mode))?,
            handle_in: Vec3::from_array(self.handle_in),
            handle_out: Vec3::from_array(self.handle_out),
        })
    }
}

impl From<&SplineKnot> for KnotData {
    fn from(knot: &SplineKnot) -> Self {
        Self {
            position: knot.position.to_array(),
            mode: knot.mode as u32,
            handle_in: knot.handle_in.to_array(),
            handle_out: knot.handle_out.to_array(),
        }
    }
}

/// A place on a spline, and the way it goes there, in the world.
#[repr(C)]
#[derive(Clone, Copy, Debug, Default, PartialEq)]
pub struct SplinePoint {
    /// Where it is.
    pub position: Vec3,
    /// The way the spline goes there, a unit long; zero on a spline with no length.
    pub direction: Vec3,
}

// ---- Its curve
// ------------------------------------------------------------------------------------

/// How many spans `count` knots make: one between each two, and with `closed` one from the last back
/// to the first; none with fewer than two.
pub fn span_count(count: usize, closed: bool) -> usize {
    match count {
        0 | 1 => 0,
        _ if closed => count,
        _ => count - 1,
    }
}

/// The handles each of `knots` is curved by, In then Out, as offsets from it, its mode applied:
/// what the path is drawn with. See the module's notes.
pub fn handles_of(knots: &[SplineKnot], closed: bool) -> Vec<(Vec3, Vec3)> {
    let count = knots.len();
    let loops = closed && count > 1;
    let before = |index: usize| match index {
        0 if loops => Some(count - 1),
        0 => None,
        _ => Some(index - 1),
    };
    let after = |index: usize| match index + 1 {
        next if next < count => Some(next),
        _ if loops => Some(0),
        _ => None,
    };

    // Every handle but an open end's Auto ones, which aim at a neighbor's and so come after.
    let mut handles: Vec<(Vec3, Vec3)> = knots
        .iter()
        .enumerate()
        .map(|(index, knot)| match knot.mode {
            KnotMode::Mirrored => (-knot.handle_out, knot.handle_out),
            KnotMode::Broken => (knot.handle_in, knot.handle_out),
            KnotMode::Corner => (Vec3::ZERO, Vec3::ZERO),
            KnotMode::Auto => match (before(index), after(index)) {
                (Some(from), Some(to)) => {
                    let way = (knots[to].position - knots[from].position).normalize_or_zero();
                    (
                        -way * knot.position.distance(knots[from].position) / 3.0,
                        way * knot.position.distance(knots[to].position) / 3.0,
                    )
                }
                _ => (Vec3::ZERO, Vec3::ZERO),
            },
        })
        .collect();

    // An open end: toward the end of its neighbor's handle, a third as long as the way to it. The
    // last aims at its neighbor's Out handle, which, with two knots alone, the first's has made
    // straight.
    if !loops && count > 1 {
        if knots[0].mode == KnotMode::Auto {
            let aim = knots[1].position + handles[1].0 - knots[0].position;
            handles[0].1 =
                aim.normalize_or_zero() * knots[0].position.distance(knots[1].position) / 3.0;
        }

        let last = count - 1;
        if knots[last].mode == KnotMode::Auto {
            let aim = knots[last - 1].position + handles[last - 1].1 - knots[last].position;
            handles[last].0 = aim.normalize_or_zero()
                * knots[last].position.distance(knots[last - 1].position)
                / 3.0;
        }
    }

    handles
}

/// The curve of each span of `knots`, in their space; see [`span_count`].
pub fn spans_of(knots: &[SplineKnot], closed: bool) -> Vec<CubicSegment<Vec3>> {
    let handles = handles_of(knots, closed);
    (0..span_count(knots.len(), closed))
        .map(|span| {
            let next = (span + 1) % knots.len();
            let (from, to) = (knots[span].position, knots[next].position);
            CubicSegment::new_bezier([from, from + handles[span].1, to + handles[next].0, to])
        })
        .collect()
}

/// The way `span` goes at `t`, in its own space: its velocity, or where that is nothing - leaving or
/// reaching a Corner knot - the way it goes a little on.
fn way_at(span: &CubicSegment<Vec3>, t: f32) -> Vec3 {
    let velocity = span.velocity(t);
    if velocity.length_squared() > 1e-12 {
        return velocity;
    }

    const NUDGE: f32 = 1e-3;
    if t < 0.5 {
        span.position(t + NUDGE) - span.position(t)
    } else {
        span.position(t) - span.position(t - NUDGE)
    }
}

/// The points `knots` make, `steps` to each span, from the first knot to the last (or back to the
/// first, closed), in their space: what the editor draws and picks the path by.
pub fn shape_of(knots: &[SplineKnot], closed: bool, steps: usize) -> Vec<Vec3> {
    let spans = spans_of(knots, closed);
    let steps = steps.max(1);
    let mut points = Vec::with_capacity(spans.len() * steps + 1);
    for span in &spans {
        points.extend((0..steps).map(|step| span.position(step as f32 / steps as f32)));
    }

    match (spans.last(), knots.first()) {
        (Some(last), _) => points.push(last.position(1.0)),
        (None, Some(alone)) => points.push(alone.position),
        (None, None) => {}
    }

    points
}

// ---- Along it
// -------------------------------------------------------------------------------------

/// A spline's curve, in its entity's space, and its length in the world's units at each of
/// [`STEPS`] even steps of each span's parameter: what turns a distance along it into a place.
#[derive(Clone, Debug)]
pub struct SplineTable {
    /// The spline it was made from.
    spline: Spline,
    /// How its entity stretched lengths when it was made: the transpose of its linear part times
    /// itself, which turning leaves as it is.
    metric: Mat3A,
    /// Its spans, in its entity's space.
    spans: Vec<CubicSegment<Vec3>>,
    /// Its points at each step, in its entity's space, from its start to its end.
    points: Vec<Vec3>,
    /// How far along it each of `points` is, in the world's units; the last is its length.
    lengths: Vec<f32>,
}

impl SplineTable {
    /// The table of `spline`, its entity where `world_from_local` says.
    pub fn new(spline: &Spline, world_from_local: &Affine3A) -> Self {
        let spans = spans_of(&spline.knots, spline.closed);
        let points = if spans.is_empty() {
            Vec::new()
        } else {
            shape_of(&spline.knots, spline.closed, STEPS)
        };
        let linear = world_from_local.matrix3;
        let mut lengths = Vec::with_capacity(points.len());
        let mut along = 0.0;
        for (index, point) in points.iter().enumerate() {
            if index > 0 {
                along += (linear * (*point - points[index - 1])).length();
            }
            lengths.push(along);
        }

        Self { spline: spline.clone(), metric: linear.transpose() * linear, spans, points, lengths }
    }

    /// Whether it is the table of `spline`, its entity where `world_from_local` says: made from the
    /// same, and the entity scaled as it was then, however it has moved or turned.
    pub fn fits(&self, spline: &Spline, world_from_local: &Affine3A) -> bool {
        let linear = world_from_local.matrix3;
        let metric = linear.transpose() * linear;
        let largest =
            self.metric.to_cols_array().iter().fold(0.0f32, |most, &each| most.max(each.abs()));
        self.spline == *spline && self.metric.abs_diff_eq(metric, 1e-5 * largest.max(1e-12))
    }

    /// How long it is, in the world's units.
    pub fn length(&self) -> f32 {
        self.lengths.last().copied().unwrap_or(0.0)
    }

    /// The span `distance` along it is on, and where on that span: stopped at its ends where it is
    /// open, round again where it is closed. None with no span.
    fn place(&self, distance: f32) -> Option<(usize, f32)> {
        let last_span = self.spans.len().checked_sub(1)?;
        let length = self.length();
        let distance = if !distance.is_finite() {
            0.0
        } else if self.spline.closed && length > 0.0 {
            distance.rem_euclid(length)
        } else {
            distance.clamp(0.0, length)
        };

        // The step it is in: the last that starts at it or before.
        let step = self.lengths.partition_point(|&along| along <= distance).saturating_sub(1);
        let step = step.min(self.lengths.len() - 2);
        let (from, to) = (self.lengths[step], self.lengths[step + 1]);
        let share = if to > from { ((distance - from) / (to - from)).clamp(0.0, 1.0) } else { 0.0 };
        let span = (step / STEPS).min(last_span);
        Some((span, ((step - span * STEPS) as f32 + share) / STEPS as f32))
    }

    /// Where it is `distance` along, and the way it goes there, in the world, its entity where
    /// `world_from_local` says. With no span, where its one knot or its entity is, going no way.
    pub fn at(&self, distance: f32, world_from_local: &Affine3A) -> SplinePoint {
        let Some((span, t)) = self.place(distance) else {
            let alone = self.spline.knots.first().map_or(Vec3::ZERO, |knot| knot.position);
            return SplinePoint {
                position: world_from_local.transform_point3(alone),
                direction: Vec3::ZERO,
            };
        };

        let curve = &self.spans[span];
        SplinePoint {
            position: world_from_local.transform_point3(curve.position(t)),
            direction: world_from_local.transform_vector3(way_at(curve, t)).normalize_or_zero(),
        }
    }

    /// How far along it the place on it nearest `point` in the world is, its entity where
    /// `world_from_local` says: zero with no span.
    pub fn nearest(&self, point: Vec3, world_from_local: &Affine3A) -> f32 {
        let mut best = (f32::INFINITY, 0.0);
        let mut from: Option<Vec3> = None;
        for (index, local) in self.points.iter().enumerate() {
            let to = world_from_local.transform_point3(*local);
            if let Some(start) = from {
                let piece = to - start;
                let length2 = piece.length_squared();
                let share = if length2 > 0.0 {
                    ((point - start).dot(piece) / length2).clamp(0.0, 1.0)
                } else {
                    0.0
                };
                let away = point.distance_squared(start + piece * share);
                if away < best.0 {
                    let (behind, ahead) = (self.lengths[index - 1], self.lengths[index]);
                    best = (away, behind + (ahead - behind) * share);
                }
            }
            from = Some(to);
        }

        best.1
    }

    /// Its points at each step, in its entity's space.
    pub fn points(&self) -> &[Vec3] {
        &self.points
    }
}

/// The table of every spline in the world, by its entity, as it was last made: see the module's
/// notes. Kept up by [`refresh`]; what reads one that no longer fits makes its own.
#[derive(Resource, Debug, Default)]
pub struct SplineTables(EntityHashMap<SplineTable>);

impl SplineTables {
    /// The table of the spline `spline` on `entity`, its entity where `world_from_local` says: the
    /// one kept where it fits, or a new one.
    pub fn of(
        &self,
        entity: Entity,
        spline: &Spline,
        world_from_local: &Affine3A,
    ) -> Cow<'_, SplineTable> {
        match self.0.get(&entity) {
            Some(kept) if kept.fits(spline, world_from_local) => Cow::Borrowed(kept),
            _ => Cow::Owned(SplineTable::new(spline, world_from_local)),
        }
    }
}

/// Makes the table of each spline again where it no longer fits, and forgets those of splines that
/// are gone: after Bevy has put each entity where it is this frame.
pub fn refresh(
    mut tables: ResMut<SplineTables>,
    splines: Query<(Entity, Ref<Spline>, Ref<GlobalTransform>)>,
    mut removed: RemovedComponents<Spline>,
) {
    for entity in removed.read() {
        tables.0.remove(&entity);
    }

    for (entity, spline, global) in &splines {
        let kept = tables.0.get(&entity);
        if kept.is_some() && !spline.is_changed() && !global.is_changed() {
            continue;
        }

        let affine = global.affine();
        if kept.is_none_or(|kept| !kept.fits(&spline, &affine)) {
            tables.0.insert(entity, SplineTable::new(&spline, &affine));
        }
    }
}

// ---- From a game's code
// ----------------------------------------------------------------------------

/// The Spline on `entity`, and where its entity is.
fn spline_of(world: &World, entity: Entity) -> AbyssResult<(&Spline, Affine3A)> {
    let found =
        world.get_entity(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    let missing = || AbyssError::ComponentNotPresent {
        entity: entity.to_bits(),
        component: world.component_id::<Spline>().map_or(u32::MAX, |id| id.index() as u32),
    };
    let spline = found.get::<Spline>().ok_or_else(missing)?;
    let affine = found.get::<GlobalTransform>().map_or(Affine3A::IDENTITY, GlobalTransform::affine);
    Ok((spline, affine))
}

/// What `read` makes of the table of the Spline on `entity`, and where its entity is: the world's,
/// made again first where it no longer fits.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone, and
/// [`AbyssError::ComponentNotPresent`] for one with no Spline.
pub fn read<R>(
    world: &mut World,
    entity: Entity,
    read: impl FnOnce(&SplineTable, &Affine3A) -> R,
) -> AbyssResult<R> {
    let (spline, affine) = spline_of(world, entity)?;
    let fits = world
        .get_resource::<SplineTables>()
        .and_then(|tables| tables.0.get(&entity))
        .is_some_and(|kept| kept.fits(spline, &affine));
    if !fits {
        let table = SplineTable::new(spline, &affine);
        world.get_resource_or_init::<SplineTables>().0.insert(entity, table);
    }

    let tables = world.resource::<SplineTables>();
    Ok(read(&tables.0[&entity], &affine))
}

/// Gives the Spline on `entity` the knots `knots`.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone, and
/// [`AbyssError::ComponentNotPresent`] for one with no Spline.
pub fn set_knots(world: &mut World, entity: Entity, knots: &[SplineKnot]) -> AbyssResult<()> {
    let component = world.register_component::<Spline>();
    let found =
        world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    let mut spline = found.into_mut::<Spline>().ok_or(AbyssError::ComponentNotPresent {
        entity: entity.to_bits(),
        component: component.index() as u32,
    })?;
    if spline.knots != knots {
        spline.knots = knots.to_vec();
    }
    Ok(())
}

/// The knots of the Spline on `entity`.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] for an entity that is gone, and
/// [`AbyssError::ComponentNotPresent`] for one with no Spline.
pub fn knots(world: &World, entity: Entity) -> AbyssResult<Vec<SplineKnot>> {
    spline_of(world, entity).map(|(spline, _)| spline.knots.clone())
}

/// What a game's Rust systems read of Splines, in the world - the place and the way along one at a
/// distance, its length, the distance nearest a point - and set of them: their knots.
///
/// ```ignore
/// fn ride(splines: GameSplines, mut carts: Query<(&mut Transform, &Cart)>, time: Res<Time>) {
///     for (mut transform, cart) in &mut carts {
///         let along = splines.at(cart.track, cart.speed * time.elapsed_secs());
///         if let Some(at) = along { transform.translation = at.position; }
///     }
/// }
/// ```
#[derive(SystemParam)]
pub struct GameSplines<'w, 's> {
    splines: Query<'w, 's, (&'static mut Spline, &'static GlobalTransform)>,
    tables: Option<Res<'w, SplineTables>>,
}

impl GameSplines<'_, '_> {
    /// What `read` makes of the table of the Spline on `entity`, and where its entity is; none for
    /// an entity with no Spline.
    fn read<R>(
        &self,
        entity: Entity,
        read: impl FnOnce(&SplineTable, &Affine3A) -> R,
    ) -> Option<R> {
        let (spline, global) = self.splines.get(entity).ok()?;
        let affine = global.affine();
        let table = match &self.tables {
            Some(tables) => tables.of(entity, spline, &affine),
            None => Cow::Owned(SplineTable::new(spline, &affine)),
        };
        Some(read(&table, &affine))
    }

    /// Where the Spline on `entity` is `distance` along, and the way it goes there, in the world:
    /// stopped at its ends where it is open, round again where it is closed. None for an entity with
    /// no Spline.
    pub fn at(&self, entity: Entity, distance: f32) -> Option<SplinePoint> {
        self.read(entity, |table, affine| table.at(distance, affine))
    }

    /// How long the Spline on `entity` is, in the world's units; zero for an entity with none.
    pub fn length(&self, entity: Entity) -> f32 {
        self.read(entity, |table, _| table.length()).unwrap_or(0.0)
    }

    /// How far along the Spline on `entity` the place on it nearest `point` in the world is; none
    /// for an entity with no Spline.
    pub fn nearest(&self, entity: Entity, point: Vec3) -> Option<f32> {
        self.read(entity, |table, affine| table.nearest(point, affine))
    }

    /// The knots of the Spline on `entity`; none for an entity with no Spline.
    pub fn knots(&self, entity: Entity) -> Vec<SplineKnot> {
        self.splines.get(entity).map(|(spline, _)| spline.knots.clone()).unwrap_or_default()
    }

    /// Gives the Spline on `entity` the knots `knots`; nothing for an entity with none.
    pub fn set_knots(&mut self, entity: Entity, knots: &[SplineKnot]) {
        if let Ok((mut spline, _)) = self.splines.get_mut(entity)
            && spline.knots != knots
        {
            spline.knots = knots.to_vec();
        }
    }
}

// ---- In the editor
// --------------------------------------------------------------------------------

/// What a spline's curve is drawn in in the Scene view: a light blue, faint where it is not
/// selected.
#[cfg(feature = "editor")]
const CURVE: bevy_color::Srgba = bevy_color::Srgba::rgb(0.39, 0.71, 1.0);

/// What a selected spline's handles are drawn in.
#[cfg(feature = "editor")]
const HANDLE: bevy_color::Srgba = bevy_color::Srgba::new(0.9, 0.92, 0.95, 0.7);

/// Draws each shown spline's curve as a game's gizmos are drawn, brighter where it is selected,
/// and the handles of a selected one's knots that have any; see the module's notes.
#[cfg(feature = "editor")]
fn draw(
    mut gizmos: bevy_gizmos::gizmos::Gizmos,
    selection: Option<Res<crate::game_gizmos::EditorSelection>>,
    tables: Res<SplineTables>,
    splines: Query<(Entity, &Spline, &GlobalTransform), Without<crate::engine::EngineOwned>>,
    visibilities: Query<&bevy_camera::visibility::Visibility>,
    parents: Query<&ChildOf>,
) {
    use bevy_camera::visibility::Visibility;
    use bevy_color::Alpha;

    for (entity, spline, global) in &splines {
        // Hidden as a click in the Scene view finds it hidden (`crate::pick::shown`).
        let shown = std::iter::once(entity)
            .chain(parents.iter_ancestors(entity))
            .find_map(|at| match visibilities.get(at) {
                Ok(Visibility::Hidden) => Some(false),
                Ok(Visibility::Visible) => Some(true),
                _ => None,
            })
            .unwrap_or(true);
        if !shown {
            continue;
        }

        let affine = global.affine();
        let table = tables.of(entity, spline, &affine);
        let selected = selection.as_ref().is_some_and(|selection| selection.is_selected(entity));
        let color = if selected { CURVE } else { CURVE.with_alpha(0.45) };
        gizmos.linestrip(table.points().iter().map(|&point| affine.transform_point3(point)), color);

        if selected {
            for knot in &spline.knots {
                if matches!(knot.mode, KnotMode::Mirrored | KnotMode::Broken) {
                    let at = affine.transform_point3(knot.position);
                    let handle_in = if knot.mode == KnotMode::Mirrored {
                        -knot.handle_out
                    } else {
                        knot.handle_in
                    };
                    gizmos.line(at, affine.transform_point3(knot.position + handle_in), HANDLE);
                    gizmos.line(
                        at,
                        affine.transform_point3(knot.position + knot.handle_out),
                        HANDLE,
                    );
                }
            }
        }
    }
}

/// Gives a world Splines: the component and its tables, kept up after Bevy has put each entity
/// where it is; and Spline Followers, moved along them before that. Called with the assets.
pub fn install(app: &mut App) {
    // A follower moves after the clips and the tweens that set its Distance, and before Bevy works
    // out where everything is from it. It takes the whole world, so it is ordered against every
    // system it may meet: before the interface is styled, as the tweens are, which puts it before
    // all of the interface's systems, so a document following it reads where it is this frame.
    let moved = follow
        .after(crate::animation::AnimatorsSettled)
        .after(crate::tween::advance)
        .before(TransformSystems::Propagate);
    #[cfg(feature = "ui")]
    let moved = moved.before(crate::ui::canvas::settle_styled);

    app.register_type::<Spline>()
        .register_type::<SplineKnot>()
        .register_type::<KnotMode>()
        .register_type::<SplineFollower>()
        .register_type::<FollowEnd>()
        .register_type::<FaceAlong>()
        .init_resource::<SplineTables>()
        .init_resource::<Followers>()
        .add_systems(PostUpdate, refresh.after(TransformSystems::Propagate))
        .add_systems(PostUpdate, moved);
}

/// Draws the curves of a world's Splines in the Scene view, with the gizmos
/// [`crate::game_gizmos::enable`] gives it; for a world that has both, once it has them.
#[cfg(feature = "editor")]
pub(crate) fn enable_drawing(app: &mut App) {
    app.add_systems(PostUpdate, draw.after(refresh));
}
