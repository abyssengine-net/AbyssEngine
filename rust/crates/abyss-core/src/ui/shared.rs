//! What a game's interface shares with its C# in every build, the engine's interface built in or
//! not: the events and the documents its code polls each frame, and the resolution every game says
//! it is laid out for as it starts (`Abyss.Core/Player.cs`); and what marks a document's entities,
//! which a snapshot and the hierarchy leave out, and a panel's surface, which a ray hits as its
//! panel. Without the interface they are only data, none to
//! hear, nothing laid out and nothing marked.

use bevy_ecs::component::Component;
use bevy_ecs::entity::Entity;
use bevy_ecs::resource::Resource;
use bevy_math::Vec2;

/// An entity of a shown document, its root included: what the hierarchy leaves out.
#[derive(Component, Clone, Copy, Debug, PartialEq, Eq)]
pub struct DocumentPart {
    /// The document's root.
    pub root: Entity,
}

/// What shows a panel's picture in the world, the engine's: told from the rest of what is drawn,
/// which can stand in front of a panel, and hit as its panel (`crate::pick`), which a game and the
/// editor know of, not the engine's surface.
#[derive(Component, Clone, Copy, Debug)]
pub struct PanelSurface {
    /// The panel it shows.
    pub panel: Entity,
}

/// An entity's [`UiDocument`](super::UiDocument) and the document shown for it now: what the game's code shows and
/// takes away. `#[repr(C)]`.
#[repr(C)]
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct UiWanted {
    /// The entity the [`UiDocument`](super::UiDocument) is on, as its bits.
    pub owner: u64,
    /// The document it names: the first eight bytes of its identity and the last; both zero for
    /// none.
    pub document: [u64; 2],
    /// The root of that document shown for it, as its bits; zero while none is.
    pub root: u64,
}

/// What a document's element did, for the game's code to hear: one a frame's worth at a time,
/// crossing to C# in one call. `#[repr(C)]`.
#[repr(C)]
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct UiEvent {
    /// The element's entity, as its bits.
    pub entity: u64,
    /// See [`ui_event_kind`].
    pub kind: u32,
    /// A value the event carries: zero for a click.
    pub value: f32,
}

/// What a [`UiEvent`] says happened.
pub mod ui_event_kind {
    /// A button was pressed and let go of over itself, or pressed from the keyboard or a gamepad.
    pub const CLICKED: u32 = 1;
    /// A toggle was turned on, the value one, or off, zero.
    pub const TOGGLED: u32 = 2;
    /// A slider moved, to the value.
    pub const CHANGED: u32 = 3;
    /// A slider was let go of, or stepped by a key, at the value.
    pub const CHANGE_ENDED: u32 = 4;
    /// A text field's text changed.
    pub const TEXT_CHANGED: u32 = 5;
    /// A text field was submitted: the UI map's Submit while it had focus.
    pub const SUBMITTED: u32 = 6;
    /// A modal document heard the UI map's Cancel: the event is its root's.
    pub const CANCELED: u32 = 7;
    /// A button was pressed down by the pointer's primary button, before it is let go of anywhere:
    /// what a slot of an inventory picks a stack up on, as the genre has it.
    pub const PRESSED: u32 = 8;
    /// A text's typewriter showed its last letter (`super::super::text_effects`).
    pub const REVEALED: u32 = 9;
}

/// The resolution a game's interface is laid out for; see `super::pointer`'s notes.
#[derive(Resource, Clone, Copy, Debug, PartialEq)]
pub struct UiReference {
    /// How big a screen the interface is laid out for, in pixels.
    pub size: Vec2,
    /// How far towards matching the height the scale is: zero matches the width, one the
    /// height.
    pub match_height: f32,
    /// Whether the interface is scaled at all; off, it is drawn at the window's own scale.
    pub on: bool,
}

impl Default for UiReference {
    fn default() -> Self {
        Self { size: Vec2::new(1920.0, 1080.0), match_height: 1.0, on: true }
    }
}

impl UiReference {
    /// Laid out for a screen `width` by `height` pixels big, matching its height by `match_height`
    /// (zero its width, one its height), and scaled at all only where `on`.
    pub fn new(width: f32, height: f32, match_height: f32, on: bool) -> Self {
        Self { size: Vec2::new(width, height), match_height, on }
    }

    /// The scale an interface is drawn at on a target `size` logical pixels big.
    pub fn scale_for(&self, size: Vec2) -> f32 {
        if !self.on || size.x <= 0.0 || size.y <= 0.0 || self.size.x <= 0.0 || self.size.y <= 0.0 {
            return 1.0;
        }
        let width = (size.x / self.size.x).log2();
        let height = (size.y / self.size.y).log2();
        let blend = self.match_height.clamp(0.0, 1.0);
        (width + (height - width) * blend).exp2()
    }
}
