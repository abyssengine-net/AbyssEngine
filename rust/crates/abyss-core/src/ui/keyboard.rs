//! A phone's on-screen keyboard: shown for the text or number field that has focus, of the kind
//! its field takes, and the interface moved up above it while it covers that field.
//!
//! # Shown and typed into
//!
//! Bevy turns the window's input method on while a field has focus (bevy_ui_widgets 0.20.1,
//! `src/text_input.rs:624-650`), which on a phone is what shows its keyboard: winit asks Android's
//! GameActivity to show it (winit 0.30.13, `src/platform_impl/android/mod.rs:918-924`), and makes
//! its view on iOS the first responder (`src/platform_impl/ios/window.rs:385-395`). On iOS what the
//! keyboard types comes as keys, which the field hears as a hardware keyboard's (`ios`, built for
//! iOS alone, where the keyboard's kind is told to the engine's patch of winit). On Android
//! what the keyboard types does not come back as keys: GameActivity's keyboard edits a text of its
//! own, and winit drops the event that says it changed (`:476`). So the engine keeps that text and
//! the field's the same (`android`, built for Android alone): what the keyboard changes is given to
//! the field, and what changes the field otherwise - a hardware keyboard's key, the game's code, an
//! edit the field refuses - is given back to the keyboard, which so sees the field's own text, for
//! its suggestions and its capitals. A browser on a touch screen shows its keyboard only for a field
//! of the page's, so the page keeps one, hidden, which is kept in step with the field the same way
//! (`web`, built for the web alone).
//!
//! # Moved up above it
//!
//! While the keyboard covers the field that has focus, what is in every document drawn on the
//! screen is moved up together, just far enough to show the field above it, and back as the
//! keyboard closes or focus leaves. Where the platform tells the keyboard's height at each frame of
//! its own animation, as Android does and the engine's patch of winit follows on iOS (`ios`), the
//! documents slide with it at the phone's own speed. A document's root stays: it is the screen the
//! document is drawn on, as a page's root element is in a browser, whose background covers the
//! whole page, so the root's background still covers what a keyboard split in two leaves uncovered
//! beside it, and nothing is guessed from what an element looks like. It is moved after Bevy lays
//! the interface out, on the transforms Bevy works out again for every node each frame (bevy_ui
//! 0.20.1, `src/layout/mod.rs:215-292`), so a frame never adds to the last one's. Not a world-space
//! panel (`super::panel`), whose texture would not come into view for it, nor a document that
//! follows an entity (`super::follow`), which would leave the entity: a game moves those itself, by
//! [`ScreenKeyboard`].
//!
//! # Kept open
//!
//! A press on nothing that takes focus lets go of it, as Bevy has it (bevy_input_focus 0.20.1,
//! `src/lib.rs:299-312`), which closes a keyboard. On a phone a press on a document keeps a text or
//! number field's focus instead, as a native app keeps its keyboard open, so a finger landing just
//! beside a field does not close it ([`PressKeepsField`]). The keyboard closes with its Done key,
//! the system's Back, a press on another control, or one on the game outside every document.
//!
//! # Another's keyboard
//!
//! A keyboard the engine does not show itself - Steam's floating one on a Steam Deck, or a game's
//! own - is shown by what [`typing`] says: the field that has focus, the keys it takes, where it is
//! drawn, so the keyboard leaves it in view, and a number that changes each time a keyboard is
//! asked for ([`Typing::asked`]). One is asked for as focus comes to a field, and as the field that
//! has it is pressed again, as a phone's keyboard is shown again for a field pressed while it is
//! closed (`android`, `ios`).

use bevy_ecs::prelude::*;
use bevy_input_focus::{AcquireFocus, InputFocus};
use bevy_picking::events::PointerPress;
use bevy_ui::{ComputedNode, UiGlobalTransform};
use bevy_window::{PrimaryWindow, Window};

pub use super::entry::{Keys, Typing};

use super::controls::TypedInto;
use super::document::{DocumentPart, DocumentRoot};
use super::follow::UiFollow;
use super::panel::UiPanel;

#[cfg(target_os = "android")]
mod android;
#[cfg(target_os = "ios")]
mod ios;
#[cfg(all(target_arch = "wasm32", not(test)))]
mod web;

/// How far up from the bottom of the screen the on-screen keyboard reaches, in logical pixels, as
/// [`crate::display::SafeArea`]'s are: none while none is shown, and where the platform has none.
/// While the keyboard slides in or out, also where it is going and how far along it is.
#[derive(Resource, Clone, Copy, Debug, PartialEq)]
pub struct ScreenKeyboard {
    /// From the bottom edge, now.
    pub bottom: f32,
    /// From the bottom edge, where the keyboard is sliding to; `bottom` while it is still.
    pub to: f32,
    /// How far along its slide the keyboard is, along its own curve: 0 as it starts, 1 at its end
    /// and while it is still.
    pub progress: f32,
}

impl Default for ScreenKeyboard {
    fn default() -> Self {
        Self { bottom: 0.0, to: 0.0, progress: 1.0 }
    }
}

/// How far the documents were moved up as the keyboard began its slide, in physical pixels, and
/// where that slide goes, as [`ScreenKeyboard::to`] said it; how far they are moved up now.
#[derive(Default)]
pub(crate) struct Slide {
    from: f32,
    going_to: Option<f32>,
    shown: f32,
}

/// Whether a press on a document where nothing takes focus keeps a text or number field's focus:
/// on a phone, as a native app keeps its keyboard open; on a desktop a click away lets go of it, as
/// a browser does.
#[derive(Resource, Clone, Copy, Debug, PartialEq, Eq)]
pub struct PressKeepsField(pub bool);

#[allow(clippy::derivable_impls, reason = "true on a phone, which a derive would not say")]
impl Default for PressKeepsField {
    fn default() -> Self {
        // A browser on a touch screen too, whose keyboard is the page's own (`web`).
        Self(
            cfg!(any(target_os = "android", target_os = "ios"))
                || (cfg!(target_arch = "wasm32") && super::style::UiTouch::default().0),
        )
    }
}

/// How far above the keyboard a field moved up to show it ends, in logical pixels.
const ABOVE: f32 = 12.0;

/// Adds the keyboard to a world with an interface.
pub(crate) fn install(app: &mut bevy_app::App) {
    app.init_resource::<ScreenKeyboard>();
    app.init_resource::<PressKeepsField>();
    app.init_resource::<Asks>();
    app.add_observer(keep_field_on_press);
    app.add_observer(note_press);
    // After Bevy lays the interface out, and before it clips what it laid out (bevy_ui 0.20.1,
    // `src/lib.rs:158-205`); after an element is turned about its own origin, which the move
    // carries with the rest (`super::origin`).
    app.add_systems(
        bevy_app::PostUpdate,
        move_up
            .after(bevy_ui::UiSystems::Layout)
            .after(super::origin::shift)
            .before(bevy_ui::UiSystems::PostLayout),
    );
    // Once all that moves focus in a frame has: a press, a direction, the game's code.
    app.add_systems(bevy_app::Last, count_asks);
    #[cfg(target_os = "android")]
    android::install(app);
    #[cfg(target_os = "ios")]
    ios::install(app);
    #[cfg(all(target_arch = "wasm32", not(test)))]
    web::install(app);
}

/// How many times a keyboard was asked for, [`Typing::asked`], and what [`count_asks`] goes by.
#[derive(Resource, Default)]
pub(crate) struct Asks {
    count: u32,
    /// The field that had focus as the asks were last counted.
    focused: Option<Entity>,
    /// A field pressed since then.
    pressed: Option<Entity>,
}

/// Notes a press on a field, which asks for a keyboard again where the field has focus already.
fn note_press(press: On<PointerPress>, fields: Query<(), TypedInto>, mut asks: ResMut<Asks>) {
    if fields.contains(press.event_target()) {
        asks.pressed = Some(press.event_target());
    }
}

/// Counts a keyboard asked for: focus come to a field, or the field that has it pressed again. A
/// press that brings focus to a field is one ask, not two.
pub(crate) fn count_asks(
    focus: Option<Res<InputFocus>>,
    fields: Query<(), TypedInto>,
    mut asks: ResMut<Asks>,
) {
    let now = focus.and_then(|focus| focus.get()).filter(|&field| fields.contains(field));
    let pressed = asks.pressed.take();
    let asked = if now == asks.focused { now.is_some() && pressed == now } else { now.is_some() };
    asks.focused = now;
    if asked {
        asks.count = asks.count.wrapping_add(1);
    }
}

/// The text or number field being typed into, where one has focus: see [`Typing`]. Reads one
/// entity's data and two resources, so a leaf may call it (`crate::leaf`).
pub fn typing(world: &World) -> Option<Typing> {
    let field = world.get_resource::<InputFocus>()?.get()?;
    let keys = keys_for(world, field)?;
    let on_panel = world
        .get::<DocumentPart>(field)
        .and_then(|part| world.get::<DocumentRoot>(part.root))
        .is_some_and(|root| world.get::<UiPanel>(root.owner).is_some());
    // Where Bevy lays a node out is its middle, and its size, both in physical pixels of what the
    // camera drawing it draws to (bevy_ui 0.20.1, `src/ui_node.rs:73-78`; `move_up` reads the
    // same).
    let rect = match (world.get::<UiGlobalTransform>(field), world.get::<ComputedNode>(field)) {
        (Some(at), Some(node)) if !on_panel => {
            let corner = at.translation - node.size() / 2.0;
            [corner.x, corner.y, node.size().x, node.size().y]
        }
        _ => [0.0; 4],
    };
    let asked = world.get_resource::<Asks>().map_or(0, |asks| asks.count);
    Some(Typing { field, keys, rect, asked })
}

#[cfg(any(test, target_arch = "wasm32"))]
impl Keys {
    /// What the page calls these keys as it dresses its keyboard's field for them (`abyss-web.js`,
    /// `abyssKeyboardFocus`).
    pub(crate) fn page_name(self) -> &'static str {
        match self {
            Self::Text => "text",
            Self::Digits => "digits",
            Self::Decimal => "decimal",
            Self::Signed => "signed",
            Self::Phone => "phone",
            Self::Email => "email",
            Self::Url => "url",
            Self::Password => "password",
            Self::Pin => "pin",
        }
    }
}

/// Where a field is on the page, left, top, width and height in the page's pixels, from its middle
/// and size in the window's, which are the page's times the window's scale.
#[cfg(any(test, target_arch = "wasm32"))]
pub(crate) fn page_rect(middle: bevy_math::Vec2, size: bevy_math::Vec2, scale: f32) -> [f64; 4] {
    let scale = scale.max(f32::EPSILON);
    let corner = (middle - size / 2.0) / scale;
    let size = size / scale;
    [f64::from(corner.x), f64::from(corner.y), f64::from(size.x), f64::from(size.y)]
}

/// The byte offset in `text` of what is `units` UTF-16 units in, as Java's and JavaScript's string
/// indices count; its end past it.
#[cfg(any(test, target_os = "android", target_arch = "wasm32"))]
pub(crate) fn bytes_at(text: &str, units: usize) -> usize {
    let mut counted = 0;
    for (at, c) in text.char_indices() {
        if counted >= units {
            return at;
        }
        counted += c.len_utf16();
    }
    text.len()
}

/// How many UTF-16 units of `text` are before its byte offset `bytes`.
#[cfg(any(test, target_os = "android", target_arch = "wasm32"))]
pub(crate) fn units_at(text: &str, bytes: usize) -> usize {
    text.get(..bytes).unwrap_or(text).chars().map(char::len_utf16).sum()
}

/// The keys a field asks for; none for what is no field.
pub(crate) fn keys_for(world: &World, field: Entity) -> Option<Keys> {
    use super::controls::{UiNumberContent, UiNumberField, UiTextContent, UiTextField};

    if let Some(text) = world.get::<UiTextField>(field) {
        // A phone has a password keyboard of digits and one of letters, so a password field of any
        // other Content gets the letters.
        if text.password {
            return Some(match text.content {
                UiTextContent::Digits => Keys::Pin,
                _ => Keys::Password,
            });
        }
        return Some(match text.content {
            UiTextContent::Text => Keys::Text,
            UiTextContent::Digits => Keys::Digits,
            UiTextContent::Phone => Keys::Phone,
            UiTextContent::Email => Keys::Email,
            UiTextContent::Url => Keys::Url,
        });
    }
    let number = world.get::<UiNumberField>(field)?;
    Some(if super::controls::signed(number) {
        Keys::Signed
    } else if number.content == UiNumberContent::Decimal {
        Keys::Decimal
    } else {
        Keys::Digits
    })
}

/// Whether a key is an on-screen keyboard's return key, or the Done that stands for it: Enter with
/// no key of a keyboard under it, as the engine's patch of winit gives them on iOS
/// (`rust/patches/winit/src/platform_impl/ios/view.rs`, `handle_return`). The UI map's Submit is
/// the Enter key itself, so the two never both submit a field.
#[cfg(any(test, target_os = "ios"))]
pub(crate) fn is_screen_return(input: &bevy_input::keyboard::KeyboardInput) -> bool {
    matches!(input.logical_key, bevy_input::keyboard::Key::Enter)
        && matches!(input.key_code, bevy_input::keyboard::KeyCode::Unidentified(_))
}

/// Moves every document drawn on the screen up as far as the field that has focus needs to show
/// above the keyboard; see the module's notes. While the keyboard slides, the documents go from
/// where they were as it began to where its end needs them, as far along as it is, so they move
/// all the way through its slide, along its curve, and not only while its edge passes the field.
#[allow(clippy::too_many_arguments, reason = "one parameter for each thing moving up reads")]
#[allow(clippy::type_complexity, reason = "what a document's owner keeps where it is")]
pub(crate) fn move_up(
    keyboard: Res<ScreenKeyboard>,
    focus: Option<Res<InputFocus>>,
    fields: Query<(&DocumentPart, &ComputedNode), TypedInto>,
    roots: Query<(Entity, &DocumentRoot)>,
    kept: Query<(), Or<(With<UiPanel>, With<UiFollow>)>>,
    windows: Query<&Window, With<PrimaryWindow>>,
    children: Query<&Children>,
    (mut transforms, mut slide): (Query<&mut UiGlobalTransform>, Local<Slide>),
) {
    let field = focus.and_then(|focus| focus.get()).and_then(|field| {
        let (part, node) = fields.get(field).ok()?;
        let shown = roots.get(part.root).ok()?.1;
        (!kept.contains(shown.owner)).then_some((node.size().y / 2.0, transforms.get(field).ok()?))
    });
    let window = windows.single().ok();
    // How far up the documents go with the keyboard `high` logical pixels up: none for no field.
    let needed = |high: f32| match (field, window) {
        (Some((half, at)), Some(window)) if high > 0.0 => {
            let scale = window.scale_factor();
            let keyboard_top = window.physical_height() as f32 - high * scale;
            let (top, bottom) = (at.translation.y - half, at.translation.y + half);
            // Not past the top of the screen, for a field taller than the room the keyboard leaves.
            (bottom + ABOVE * scale - keyboard_top).min(top).max(0.0)
        }
        _ => 0.0,
    };
    let by = if keyboard.progress >= 1.0 {
        slide.going_to = None;
        needed(keyboard.bottom)
    } else {
        if slide.going_to != Some(keyboard.to) {
            slide.from = slide.shown;
            slide.going_to = Some(keyboard.to);
        }
        let progress = keyboard.progress.clamp(0.0, 1.0);
        slide.from + (needed(keyboard.to) - slide.from) * progress
    };
    slide.shown = by;
    if by <= 0.0 {
        return;
    }
    for (root, shown) in &roots {
        if kept.contains(shown.owner) {
            continue;
        }
        for node in children.iter_descendants(root) {
            if let Ok(mut transform) = transforms.get_mut(node) {
                let mut moved = transform.affine();
                moved.translation.y -= by;
                *transform = moved.into();
            }
        }
    }
}

/// Keeps a text or number field's focus as a press on a document comes up to the document's root
/// with nothing on the way taking focus: from there it would go on to the window, which lets go of
/// focus (bevy_input_focus 0.20.1, `src/lib.rs:299-312`). Where [`PressKeepsField`] says so alone.
fn keep_field_on_press(
    mut press: On<AcquireFocus>,
    kept: Res<PressKeepsField>,
    roots: Query<(), With<DocumentRoot>>,
    focus: Res<InputFocus>,
    fields: Query<(), TypedInto>,
) {
    if kept.0
        && roots.contains(press.focused_entity)
        && focus.get().is_some_and(|field| fields.contains(field))
    {
        press.propagate(false);
    }
}
