//! The physics packages' colliders, as particles and cameras cast against them.

use super::*;

impl AbyssWorld {
    /// Registers a provider of colliders, in place of one with the same id; see
    /// [`crate::colliders`].
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidColliders`] for a version other than the engine's and for an empty id,
    /// and what [`try_bevy_world_mut`](Self::try_bevy_world_mut) says where the world cannot be
    /// reached.
    ///
    /// # Safety
    ///
    /// `cast` must be callable with `context` from the engine's thread until the provider is
    /// unregistered or another takes its place.
    pub unsafe fn register_colliders(
        &mut self,
        id: &str,
        name: &str,
        flat: bool,
        version: u32,
        cast: crate::colliders::ColliderCastFn,
        context: *mut std::ffi::c_void,
    ) -> AbyssResult<()> {
        let world = self.try_bevy_world_mut()?;
        let mut colliders = world.get_resource_or_init::<crate::colliders::Colliders>();
        // SAFETY: forwarded to the caller's obligation.
        unsafe { colliders.register(id, name, flat, version, cast, context) }
    }

    /// Unregisters the provider of colliders `id`: whether there was one.
    pub fn unregister_colliders(&mut self, id: &str) -> bool {
        self.try_bevy_world_mut()
            .ok()
            .and_then(|world| world.get_resource_mut::<crate::colliders::Colliders>())
            .is_some_and(|mut colliders| colliders.unregister(id))
    }

    /// The providers of colliders registered, as JSON: an array of `{"id", "name", "flat"}`, in the
    /// order they were.
    pub fn colliders_json(&self) -> String {
        let listed: Vec<serde_json::Value> = self
            .try_bevy_world()
            .ok()
            .and_then(|world| world.get_resource::<crate::colliders::Colliders>())
            .map(|colliders| {
                colliders
                    .providers()
                    .iter()
                    .map(|provider| {
                        serde_json::json!({ "id": provider.id, "name": provider.name, "flat": provider.flat })
                    })
                    .collect()
            })
            .unwrap_or_default();
        serde_json::Value::Array(listed).to_string()
    }
}
