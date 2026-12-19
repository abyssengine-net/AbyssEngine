//! Splines, as a game's code reads them along and sets their knots.

use super::*;
use crate::spline::{KnotData, SplineKnot, SplinePoint};

impl AbyssWorld {
    /// Where the Spline on `entity` is `distance` along, and the way it goes there, in the world:
    /// stopped at its ends where it is open, round again where it is closed; see [`crate::spline`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity,
    /// [`AbyssError::EntityNotFound`] for an entity that is gone, and
    /// [`AbyssError::ComponentNotPresent`] for one with no Spline.
    pub fn spline_at(&mut self, entity: u64, distance: f32) -> AbyssResult<SplinePoint> {
        let target = entity_of(entity)?;
        crate::spline::read(self.try_bevy_world_mut()?, target, |table, affine| {
            table.at(distance, affine)
        })
    }

    /// How long the Spline on `entity` is, in the world's units.
    ///
    /// # Errors
    ///
    /// Those of [`spline_at`](Self::spline_at).
    pub fn spline_length(&mut self, entity: u64) -> AbyssResult<f32> {
        let target = entity_of(entity)?;
        crate::spline::read(self.try_bevy_world_mut()?, target, |table, _| table.length())
    }

    /// How far along the Spline on `entity` the place on it nearest `point` in the world is.
    ///
    /// # Errors
    ///
    /// Those of [`spline_at`](Self::spline_at).
    pub fn spline_nearest(&mut self, entity: u64, point: [f32; 3]) -> AbyssResult<f32> {
        let target = entity_of(entity)?;
        let point = bevy_math::Vec3::from_array(point);
        crate::spline::read(self.try_bevy_world_mut()?, target, |table, affine| {
            table.nearest(point, affine)
        })
    }

    /// Gives the Spline on `entity` the knots `knots`.
    ///
    /// # Errors
    ///
    /// [`AbyssError::UnknownKnotMode`] for a knot whose mode is no mode's number, and those of
    /// [`spline_at`](Self::spline_at).
    pub fn set_spline_knots(&mut self, entity: u64, knots: &[KnotData]) -> AbyssResult<()> {
        let target = entity_of(entity)?;
        let knots: Vec<SplineKnot> =
            knots.iter().map(KnotData::knot).collect::<AbyssResult<_>>()?;
        crate::spline::set_knots(self.try_bevy_world_mut()?, target, &knots)
    }

    /// The knots of the Spline on `entity`: none for an entity with no Spline.
    ///
    /// # Errors
    ///
    /// [`AbyssError::MalformedEntityId`] for bits that pack no entity.
    pub fn spline_knots(&self, entity: u64) -> AbyssResult<Vec<KnotData>> {
        let target = entity_of(entity)?;
        Ok(self
            .try_bevy_world()
            .ok()
            .and_then(|world| crate::spline::knots(world, target).ok())
            .map(|knots| knots.iter().map(KnotData::from).collect())
            .unwrap_or_default())
    }
}
