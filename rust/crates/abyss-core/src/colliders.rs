//! The world's colliders as the engine casts against them: the hook a physics package registers
//! with.
//!
//! # A provider
//!
//! Particles and cameras meet a physics package's colliders (the engine's Physics 2D and Physics
//! 3D, or a third party's) without the engine knowing the package: an emitter whose Collision
//! module is in World mode, and a Third Person shot that keeps out of walls
//! (`crate::camera_shots`). The package registers itself as a provider ([`Colliders::register`]):
//! a stable id, its package's own (`abyss.physics2d`), a display name (`Physics 2D`), whether it is
//! 2D, the version of this contract it was written against ([`COLLIDERS_VERSION`]), and a native
//! function with a context pointer. Registered again under the same id, it replaces what was
//! there, as a package does when it recreates its world; unregistered, nothing meets it.
//!
//! # The function
//!
//! The engine calls the function on its own thread with a batch of moves ([`ColliderCast`]: from
//! where to where in the world, and how wide) and the layers they meet, and the function writes for
//! each move what it met first ([`ColliderHit`]), as a ball (a circle in 2D, reading only X and Y)
//! swept along it: how far along, where its middle was, the surface normal there, and the entity it
//! is on. A ball that begins inside a collider and goes on out of it meets nothing as it leaves, so
//! a cast from inside the player outward is not stopped by the player. Native to native, one call
//! for all of an emitter's particles in a frame, or a camera's moves; a managed provider passes an
//! `UnmanagedCallersOnly` function the same way. It returns 0, or a negative number where it could
//! not cast, which the engine treats as no hit.
//!
//! # Which is used
//!
//! An emitter uses the one its module names by id (Collide With), or Auto: the first registered 2D
//! one for an emitter drawn flat, and the first non-2D one for an emitter drawn in 3D. A named one
//! that is not registered (its package not installed) meets nothing. A camera uses the first non-2D
//! one.

use std::ffi::c_void;

use bevy_app::App;
use bevy_ecs::prelude::*;

use crate::{AbyssError, AbyssResult};

/// The version of this contract: what [`ColliderCast`], [`ColliderHit`] and [`ColliderCastFn`]
/// are. A provider registers with the one it was written against, and one that differs is refused.
pub const COLLIDERS_VERSION: u32 = 1;

/// One move a provider is asked about, in the world: a ball swept from one place to another.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct ColliderCast {
    /// Where the ball's middle starts.
    pub from: [f32; 3],
    /// Where it would end.
    pub to: [f32; 3],
    /// How far from its middle it meets a collider: for a particle, half its size times Radius
    /// Scale; 0 for a ray.
    pub radius: f32,
}

/// What a provider says a move met first.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct ColliderHit {
    /// How far along the move it met it, from 0, where it started, to 1, where it would end.
    pub fraction: f32,
    /// Where the ball's middle was as it met it, in the world, left just clear of the surface.
    pub point: [f32; 3],
    /// The way the surface faces there, of length one.
    pub normal: [f32; 3],
    /// Whether it met something: one byte, as C's `bool` is in a provider's own mirror of this
    /// struct, then three of padding.
    pub met: bool,
    /// The entity it met, as `Entity::to_bits` packs it; 0 for none known.
    pub entity: u64,
}

/// A provider's function: for the `count` moves at `casts`, writes into the `count` hits at `hits`
/// what each met first among the colliders on `layers`, one bit a layer. Returns 0, or a negative
/// number where it could not cast. See the module's notes.
pub type ColliderCastFn = unsafe extern "C" fn(
    context: *mut c_void,
    casts: *const ColliderCast,
    count: u32,
    layers: u32,
    hits: *mut ColliderHit,
) -> i32;

/// A physics package's colliders, as the engine casts against them; see the module's notes.
#[derive(Debug, Clone)]
pub struct ColliderProvider {
    /// Its stable id: its package's.
    pub id: String,
    /// What it is shown as.
    pub name: String,
    /// Whether it is 2D, met by emitters drawn flat on Auto.
    pub flat: bool,
    cast: ColliderCastFn,
    context: usize,
}

impl ColliderProvider {
    /// What each of `casts` met first among the colliders on `layers`, written into `hits`, one
    /// for each; nothing met where the provider could not cast.
    pub(crate) fn cast(&self, casts: &[ColliderCast], layers: u32, hits: &mut [ColliderHit]) {
        debug_assert_eq!(casts.len(), hits.len());
        hits.fill(ColliderHit::default());
        if casts.is_empty() {
            return;
        }

        // A physics package's C#, as often as native code.
        crate::leaf::outside("a collider cast");

        // SAFETY: the provider promised, registering, that its function may be called with its
        // context from the engine's thread until it is unregistered, with `count` moves to read and
        // as many hits to write, which these slices are.
        let done = unsafe {
            (self.cast)(
                self.context as *mut c_void,
                casts.as_ptr(),
                casts.len() as u32,
                layers,
                hits.as_mut_ptr(),
            )
        };
        if done != 0 {
            hits.fill(ColliderHit::default());
        }
    }
}

/// The providers registered, in the order they were; see the module's notes.
#[derive(Resource, Debug, Default)]
pub struct Colliders {
    providers: Vec<ColliderProvider>,
}

impl Colliders {
    /// Registers a provider, in place of one with the same id.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidColliders`] for a `version` other than [`COLLIDERS_VERSION`], and for
    /// an empty id.
    ///
    /// # Safety
    ///
    /// `cast` must be callable with `context` from the engine's thread, as [`ColliderCastFn`]
    /// says, until the provider is unregistered or another takes its place.
    pub unsafe fn register(
        &mut self,
        id: &str,
        name: &str,
        flat: bool,
        version: u32,
        cast: ColliderCastFn,
        context: *mut c_void,
    ) -> AbyssResult<()> {
        if version != COLLIDERS_VERSION {
            return Err(AbyssError::InvalidColliders(format!(
                "version {version}, where the engine reads version {COLLIDERS_VERSION}"
            )));
        }
        if id.is_empty() {
            return Err(AbyssError::InvalidColliders("an empty id".to_owned()));
        }

        let provider = ColliderProvider {
            id: id.to_owned(),
            name: name.to_owned(),
            flat,
            cast,
            context: context as usize,
        };
        match self.providers.iter_mut().find(|known| known.id == id) {
            Some(known) => *known = provider,
            None => self.providers.push(provider),
        }
        Ok(())
    }

    /// Unregisters the provider `id`: whether there was one.
    pub fn unregister(&mut self, id: &str) -> bool {
        let before = self.providers.len();
        self.providers.retain(|known| known.id != id);
        self.providers.len() != before
    }

    /// Every provider registered, in the order they were.
    pub fn providers(&self) -> &[ColliderProvider] {
        &self.providers
    }

    /// The provider an emitter meets: the one `chosen` names, or on Auto, empty, the first that is
    /// 2D for an emitter drawn `flat`, and that is not for one drawn in 3D.
    pub(crate) fn chosen(&self, chosen: &str, flat: bool) -> Option<&ColliderProvider> {
        if chosen.is_empty() {
            self.providers.iter().find(|known| known.flat == flat)
        } else {
            self.providers.iter().find(|known| known.id == chosen)
        }
    }
}

/// Keeps the providers, in every world, drawn or not: what particles and cameras both cast against.
pub(crate) fn install(app: &mut App) {
    app.init_resource::<Colliders>();
}

#[cfg(test)]
pub(crate) mod tests {
    use std::sync::atomic::{AtomicU32, Ordering};

    use super::*;

    /// A provider whose world is a floor at Y nought facing up: each move reaching it within its
    /// radius from above met it, on entity 7; the layers it was last asked about kept in its
    /// context, an `AtomicU32`.
    pub(crate) unsafe extern "C" fn floor(
        context: *mut c_void,
        casts: *const ColliderCast,
        count: u32,
        layers: u32,
        hits: *mut ColliderHit,
    ) -> i32 {
        // SAFETY: the tests give an AtomicU32 that outlives the provider, and the engine as many
        // casts and hits as `count`.
        let (asked, casts, hits) = unsafe {
            (
                &*context.cast::<AtomicU32>(),
                std::slice::from_raw_parts(casts, count as usize),
                std::slice::from_raw_parts_mut(hits, count as usize),
            )
        };
        asked.store(layers, Ordering::Relaxed);
        for (cast, hit) in casts.iter().zip(hits) {
            let (from, to) = (cast.from[1] - cast.radius, cast.to[1] - cast.radius);
            if from >= 0.0 && to < 0.0 {
                let along = from / (from - to);
                let at =
                    |axis: usize| cast.from[axis] + ((cast.to[axis] - cast.from[axis]) * along);
                *hit = ColliderHit {
                    fraction: along,
                    point: [at(0), at(1), at(2)],
                    normal: [0.0, 1.0, 0.0],
                    met: true,
                    entity: 7,
                };
            }
        }
        0
    }

    /// A provider that cannot cast: what it writes is not heard.
    unsafe extern "C" fn refusing(
        _: *mut c_void,
        _: *const ColliderCast,
        count: u32,
        _: u32,
        hits: *mut ColliderHit,
    ) -> i32 {
        // SAFETY: as many hits as `count`.
        let hits = unsafe { std::slice::from_raw_parts_mut(hits, count as usize) };
        hits.fill(ColliderHit { met: true, normal: [0.0, 1.0, 0.0], ..ColliderHit::default() });
        -1
    }

    /// A provider is registered by its id, once, in place of what was there; refused for another
    /// version of the contract or no id; unregistered, gone. An emitter meets the one it names, or
    /// on Auto the first that suits it, 2D drawn flat and 3D not; none for one not registered.
    #[test]
    fn providers_are_registered_and_chosen_by_id_or_by_dimension() {
        let mut colliders = Colliders::default();
        let context = std::ptr::null_mut();
        // SAFETY: the functions here never read their context.
        unsafe {
            colliders
                .register("abyss.physics3d", "Physics 3D", false, 1, refusing, context)
                .unwrap();
            colliders
                .register("abyss.physics2d", "Physics 2D", true, 1, refusing, context)
                .unwrap();
            colliders.register("abyss.physics2d", "Physics 2D", true, 1, floor, context).unwrap();
            assert!(colliders.register("other", "Other", true, 2, floor, context).is_err());
            assert!(colliders.register("", "Nameless", true, 1, floor, context).is_err());
        }
        let ids: Vec<&str> = colliders.providers().iter().map(|known| known.id.as_str()).collect();
        assert_eq!(ids, ["abyss.physics3d", "abyss.physics2d"]);
        assert_eq!(
            colliders.providers()[1].cast as *const () as usize,
            floor as *const () as usize,
            "the one registered last"
        );

        let chosen = |colliders: &Colliders, chosen: &str, flat: bool| {
            colliders.chosen(chosen, flat).map(|known| known.id.clone())
        };
        assert_eq!(chosen(&colliders, "", true).as_deref(), Some("abyss.physics2d"));
        assert_eq!(chosen(&colliders, "", false).as_deref(), Some("abyss.physics3d"));
        assert_eq!(
            chosen(&colliders, "abyss.physics2d", false).as_deref(),
            Some("abyss.physics2d")
        );
        assert_eq!(chosen(&colliders, "acme.physics", false), None);

        assert!(
            colliders.unregister("abyss.physics3d") && !colliders.unregister("abyss.physics3d")
        );
        assert_eq!(chosen(&colliders, "", false), None);
    }

    /// What a provider writes is what was met; one that cannot cast met nothing.
    #[test]
    fn a_provider_says_what_each_move_met() {
        let asked = AtomicU32::new(0);
        let mut colliders = Colliders::default();
        // SAFETY: `asked` outlives the provider.
        unsafe {
            colliders
                .register("floor", "Floor", false, 1, floor, (&raw const asked).cast_mut().cast())
                .unwrap();
            colliders
                .register("refusing", "Refusing", true, 1, refusing, std::ptr::null_mut())
                .unwrap();
        }
        let casts = [
            ColliderCast { from: [0.0, 1.0, 0.0], to: [2.0, -1.0, 0.0], radius: 0.0 },
            ColliderCast { from: [0.0, 3.0, 0.0], to: [0.0, 2.0, 0.0], radius: 0.0 },
        ];
        let mut hits = [ColliderHit::default(); 2];
        colliders.providers()[0].cast(&casts, 0b101, &mut hits);
        assert_eq!(asked.load(Ordering::Relaxed), 0b101);
        assert_eq!((hits[0].met, hits[0].entity, hits[0].point), (true, 7, [1.0, 0.0, 0.0]));
        assert!(!hits[1].met);

        colliders.providers()[1].cast(&casts, 0, &mut hits);
        assert!(hits.iter().all(|hit| !hit.met), "a provider that could not cast met nothing");
    }

    /// A move and a hit are laid out as a provider's own mirrors of them are: the physics
    /// packages' C and C++ assert the same sizes, and C# the same numbers.
    #[test]
    fn a_move_and_a_hit_are_laid_out_as_providers_write_them() {
        use core::mem::{offset_of, size_of};

        assert_eq!((size_of::<ColliderCast>(), size_of::<ColliderHit>()), (28, 40));
        assert_eq!((offset_of!(ColliderHit, met), offset_of!(ColliderHit, entity)), (28, 32));
    }
}
