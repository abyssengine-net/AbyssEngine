//! Declaring component types at runtime, from a language that Rust knows nothing about.
//!
//! A component authored in C# has no Rust type, so it cannot go through the usual
//! `World::register_component::<T>()` path. Bevy supports exactly this case through
//! [`ComponentDescriptor::new_with_layout`], which describes a component by its memory layout
//! rather than its type.
//!
//! # Plain-data invariant
//!
//! Every component registered this way is declared with `drop: None`. Rust will therefore never
//! run a destructor for it. That is sound only if the component really is plain data, which is
//! the contract AbyssEngine imposes on script-side components: they must be blittable, own no
//! heap allocations, and hold no handles that need releasing. C# enforces the same rule from its
//! side through the `unmanaged` generic constraint.

use core::alloc::Layout;

use bevy_ecs::component::{ComponentCloneBehavior, ComponentDescriptor, StorageType};

use crate::error::{AbyssError, AbyssResult};

/// Whether `component` is `T`'s, by the type the world registered it for; never one declared by its
/// layout alone, as a game's is.
pub(crate) fn is_component<T: 'static>(
    world: &bevy_ecs::world::World,
    component: bevy_ecs::component::ComponentId,
) -> bool {
    world.components().get_info(component).and_then(|info| info.type_id())
        == Some(core::any::TypeId::of::<T>())
}

/// A component type declared by a scripting language, described only by name and memory layout.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct ComponentSpec {
    /// Display name, used in Bevy diagnostics and the future editor inspector.
    pub name: String,
    /// Size in bytes. May be zero for a marker component.
    pub size: u32,
    /// Alignment in bytes. Must be a non-zero power of two.
    pub align: u32,
}

impl ComponentSpec {
    /// Creates a spec.
    pub fn new(name: impl Into<String>, size: u32, align: u32) -> Self {
        Self { name: name.into(), size, align }
    }

    /// Validates the spec and converts it into a [`Layout`].
    ///
    /// Rejects anything Bevy would panic on. `ComponentDescriptor::new_with_layout` asserts
    /// `layout.pad_to_align() == layout` (bevy_ecs 0.20.1, `src/component/info.rs:306`), so a
    /// size that is not a multiple of the alignment must be rejected here, where it can be
    /// reported to the caller as an error instead of unwinding out of the boundary.
    pub fn layout(&self) -> AbyssResult<Layout> {
        let invalid = || AbyssError::InvalidLayout { size: self.size, align: self.align };

        let layout = Layout::from_size_align(self.size as usize, self.align as usize)
            .map_err(|_| invalid())?;

        if layout.pad_to_align() != layout {
            return Err(invalid());
        }

        Ok(layout)
    }

    /// Builds the Bevy descriptor for this spec.
    pub(crate) fn descriptor(&self) -> AbyssResult<ComponentDescriptor> {
        let layout = self.layout()?;

        // SAFETY: the three obligations of `ComponentDescriptor::new_with_layout`
        // (bevy_ecs 0.20.1, `src/component/info.rs:296`) are discharged as follows:
        // - `drop` is `None`, so there is no drop fn that could be applied to a wrong layout.
        //   This is sound because of the plain-data invariant documented at the module level.
        // - The component is plain data with no interior pointers, so it is trivially `Send`
        //   and `Sync`.
        // - `relationship_accessor` is `None`, which is always valid.
        let descriptor = unsafe {
            ComponentDescriptor::new_with_layout(
                self.name.clone(),
                StorageType::Table,
                layout,
                None,
                true,
                false,
                ComponentCloneBehavior::Default,
                None,
            )
        };

        Ok(descriptor)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn accepts_ordinary_layouts() {
        assert!(ComponentSpec::new("Position", 12, 4).layout().is_ok());
        assert!(ComponentSpec::new("Transform", 64, 16).layout().is_ok());
    }

    #[test]
    fn accepts_zero_sized_markers() {
        let layout = ComponentSpec::new("Player", 0, 1).layout().unwrap();
        assert_eq!(layout.size(), 0);
    }

    #[test]
    fn rejects_size_not_multiple_of_align() {
        // Bevy would assert on this, so the engine makes it an error.
        let err = ComponentSpec::new("Bad", 12, 8).layout().unwrap_err();
        assert_eq!(err, AbyssError::InvalidLayout { size: 12, align: 8 });
    }

    #[test]
    fn rejects_non_power_of_two_align() {
        assert!(ComponentSpec::new("Bad", 12, 3).layout().is_err());
    }

    #[test]
    fn rejects_zero_align() {
        assert!(ComponentSpec::new("Bad", 4, 0).layout().is_err());
    }
}
