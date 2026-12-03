//! A UI document shown: the entity whose [`UiDocument`] names it, the root its elements are under,
//! the camera that draws it and the clicks it receives.
//!
//! # Apart from the scene
//!
//! A document's elements are entities, built from its file like a prefab, but they are not the
//! scene's: a root that game code shows is taken out from under whatever it was built beneath,
//! every entity of it marked a [`DocumentPart`] (which the hierarchy hides), and it goes when the
//! entity showing it does. A root with a parent is no root to Bevy's UI, which lays out only a
//! `Node` without one (bevy_ui 0.20.1, `src/experimental/ghost_hierarchy.rs:39-40`).
//!
//! # Drawn by a camera the engine names
//!
//! Bevy draws a root without a `UiTargetCamera` in the highest-order camera that draws to the
//! primary window (bevy_ui 0.20.1, `src/ui_node.rs:3416-3479`), active or not. In the editor that
//! is the camera Dear ImGui is painted with, so a game's menu would be drawn over the whole
//! editor; in a standalone game it is the engine's 2D camera, which is off while the game has its
//! own camera, so the menu would not be drawn at all. So the engine always names one: the camera
//! the document's [`UiDocument`] is on, where that is a camera, and otherwise the game's last (the
//! highest-order active camera the engine did not spawn, which draws over the others). With none,
//! the root targets the entity showing it, which draws nothing, rather than being left to Bevy's
//! choice. A Pixel Perfect Camera's document is drawn by the camera showing its texture, at the
//! screen's own pixels (`crate::pixel_camera`).

use bevy_camera::{Camera, Camera2d, Camera3d};
use bevy_ecs::prelude::*;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_ui::{GlobalZIndex, UiTargetCamera};

use crate::engine::EngineOwned;
use crate::hint::{AssetRef, Tooltip};
use crate::{AbyssError, AbyssResult};

/// Shows a UI document: on a camera, drawn by that camera; on anything else, by the game's last.
#[derive(Component, Reflect, Clone, Debug, PartialEq, Default)]
#[reflect(Component, Default, Clone)]
pub struct UiDocument {
    /// The document, by its file's identity: its first eight bytes and its last, as C#'s
    /// `PrefabRef` holds one. Both zero for none.
    #[reflect(@AssetRef("ui"))]
    #[reflect(@Tooltip("The UI document shown: one of the project's .ui files."))]
    pub document: [u64; 2],
    /// Which of two documents drawn by one camera is drawn above: the higher.
    #[reflect(@Tooltip("Of two documents drawn by one camera, the one of the higher order is drawn above."))]
    pub sort_order: i32,
    /// Whether it holds what is under it while it is shown: focus kept in it, what is under it
    /// out of reach, the UI map on and the game's others off, and Cancel heard as its own. See
    /// `crate::ui::navigation`.
    #[reflect(@Tooltip("Holds the game and what is under it while shown: focus stays in it, the game's own input maps are off and Cancel calls OnCancel."))]
    pub modal: bool,
}

/// The root of a document shown, and the entity whose [`UiDocument`] shows it.
#[derive(Component, Clone, Copy, Debug, PartialEq, Eq)]
pub struct DocumentRoot {
    /// The entity that shows it; the document goes when it does, and when the document its
    /// [`UiDocument`] names is another.
    pub owner: Entity,
    /// The document it is, as its owner named it when it was shown.
    pub document: [u64; 2],
}

/// An entity of a shown document, its root included: what the hierarchy leaves out.
#[derive(Component, Clone, Copy, Debug, PartialEq, Eq)]
pub struct DocumentPart {
    /// The document's root.
    pub root: Entity,
}

/// Shows the tree under `root` as the document `owner` shows: taken out from under its parent,
/// every entity of it marked a [`DocumentPart`], drawn by the camera [`place`] names from the next
/// frame and above the documents of a lower order.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] when either is no entity.
pub fn show(world: &mut World, root: Entity, owner: Entity) -> AbyssResult<()> {
    for entity in [root, owner] {
        if world.get_entity(entity).is_err() {
            return Err(AbyssError::EntityNotFound(entity.to_bits()));
        }
    }

    let (document, order) = world
        .get::<UiDocument>(owner)
        .map_or(([0, 0], 0), |shown| (shown.document, shown.sort_order));
    world
        .entity_mut(root)
        .remove::<ChildOf>()
        .insert((DocumentRoot { owner, document }, GlobalZIndex(order)));

    let parts = tree(world, root);
    for &part in &parts {
        world.entity_mut(part).insert(DocumentPart { root });
    }
    super::controls::prepare(world, &parts);
    super::navigation::prepare(world, root, owner, &parts);
    super::style::prepare(world, root, &parts, None);
    super::style::prepare_within(world, root, &parts);
    Ok(())
}

/// `root` and everything under it, `root` first and each entity before what is under it.
pub(crate) fn tree(world: &World, root: Entity) -> Vec<Entity> {
    let mut parts = vec![root];
    let mut at = 0;
    while at < parts.len() {
        if let Some(children) = world.get::<Children>(parts[at]) {
            parts.extend(children.iter());
        }
        at += 1;
    }
    parts
}

/// The entities of the document shown under `root`, or of the template's instance taken into one
/// there, `root` first; none where it is neither: what the game's code finds each element by.
pub fn parts(world: &World, root: Entity) -> Vec<Entity> {
    let shown = world.get::<DocumentRoot>(root).is_some()
        || world.get::<super::template::TemplateRoot>(root).is_some();
    if shown { tree(world, root) } else { Vec::new() }
}

/// An entity's [`UiDocument`] and the document shown for it now: what the game's code shows and
/// takes away. `#[repr(C)]`.
#[repr(C)]
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct UiWanted {
    /// The entity the [`UiDocument`] is on, as its bits.
    pub owner: u64,
    /// The document it names: the first eight bytes of its identity and the last; both zero for
    /// none.
    pub document: [u64; 2],
    /// The root of that document shown for it, as its bits; zero while none is.
    pub root: u64,
}

/// Every [`UiDocument`] in the world and the root of the document shown for it, where one is: in no
/// order a caller should keep.
pub fn wanted(world: &mut World) -> Vec<UiWanted> {
    let mut shown = std::collections::HashMap::new();
    let mut roots = world.query::<(Entity, &DocumentRoot)>();
    for (root, document) in roots.iter(world) {
        shown.insert((document.owner, document.document), root);
    }
    let mut owners = world.query::<(Entity, &UiDocument)>();
    owners
        .iter(world)
        .map(|(owner, document)| UiWanted {
            owner: owner.to_bits(),
            document: document.document,
            root: shown.get(&(owner, document.document)).map_or(0, |root| root.to_bits()),
        })
        .collect()
}

/// Takes the document under `root` away, every element of it, its top's `sound-leave` played: a
/// menu's close (`super::sound`).
///
/// # Returns
///
/// Whether `root` was a shown document's.
pub fn hide(world: &mut World, root: Entity) -> bool {
    if world.get::<DocumentRoot>(root).is_none() {
        return false;
    }
    super::sound::play_moment(world, root, super::sound::Moment::Leave);
    world.entity_mut(root).despawn();
    true
}

/// Instances of documents asked for and not built yet - each top's entity, reserved as it was
/// asked for, and the entity whose [`UiDocument`] shows it - shown by [`adopt`] in the frame each
/// is built.
///
/// An instance is built when its prefab has loaded, part way through a frame. Shown only when the
/// game's code next looked, it would be drawn for that frame as a root no document named, in the
/// camera Bevy picks for one - over the whole editor, at the wrong scale.
#[derive(Resource, Default, Debug)]
pub struct Expected(Vec<(Entity, Entity)>);

impl Expected {
    /// How many instances are expected and not built yet.
    pub fn len(&self) -> usize {
        self.0.len()
    }

    /// Whether none is.
    pub fn is_empty(&self) -> bool {
        self.0.is_empty()
    }
}

/// Shows the instance whose top is `root` as the document `owner`'s [`UiDocument`] names as soon as
/// it is built; with `owner` none, it is not expected any more, and with `root` none, nothing is.
pub fn expect(world: &mut World, root: Option<Entity>, owner: Option<Entity>) {
    let mut expected = world.get_resource_or_init::<Expected>();
    match (root, owner) {
        (Some(root), Some(owner)) => {
            expected.0.retain(|(was, _)| *was != root);
            expected.0.push((root, owner));
        }
        (Some(root), None) => expected.0.retain(|(was, _)| *was != root),
        (None, _) => expected.0.clear(),
    }
}

/// Shows each instance [`expect`]ed that is built now; those still to be built wait, and one whose
/// owner is gone is let go of, as [`place`] would take it away. Before [`place`], so a document is
/// drawn by its camera from its first frame.
///
/// Shown through a command, which the systems chained after it see applied: no more of the world
/// is borrowed than the list, so it is ordered against nothing else.
pub(crate) fn adopt(mut expected: ResMut<Expected>, there: Query<()>, mut commands: Commands) {
    if expected.0.is_empty() {
        return;
    }
    expected.0.retain(|&(root, owner)| {
        if !there.contains(root) {
            return true;
        }
        // Built: shown, unless what shows it is gone, which `show` refuses, and `place` would take
        // it away all the same.
        commands.queue(move |world: &mut World| {
            let _ = show(world, root, owner);
        });
        false
    });
}

/// The cameras a document may be drawn by: those that draw an interface, the engine's own or not.
type DrawingCamera<'w, 's> = Query<
    'w,
    's,
    (
        Entity,
        &'static Camera,
        Has<EngineOwned>,
        Has<crate::render_texture::DrawsInto>,
        Has<crate::render_texture::DrawWhen>,
    ),
    Or<(With<Camera2d>, With<Camera3d>)>,
>;

/// Names each shown document's camera and order, and takes away a document whose owner is gone;
/// see the module's notes.
pub(crate) fn place(
    mut commands: Commands,
    roots: Query<(Entity, &DocumentRoot, Option<&UiTargetCamera>, Option<&GlobalZIndex>)>,
    owners: Query<Option<&UiDocument>>,
    panels: Query<&super::panel::PanelParts>,
    cameras: DrawingCamera,
    pixels: Option<Res<crate::pixel_camera::PixelCameras>>,
) {
    let last = cameras
        .iter()
        // One that draws into a render texture, or waits for its picture, draws no screen: a
        // document is drawn into its picture only where the camera is the document's own.
        .filter(|(_, camera, engine, into, waits)| camera.is_active && !engine && !into && !waits)
        .max_by_key(|(entity, camera, ..)| (camera.order, entity.index()))
        .map(|(entity, ..)| entity);

    for (root, document, target, order) in &roots {
        // Gone with its owner, with its owner's component, and as its owner names another.
        let Ok(Some(shown)) = owners.get(document.owner) else {
            commands.entity(root).despawn();
            continue;
        };
        if shown.document != document.document {
            commands.entity(root).despawn();
            continue;
        }

        // A panel's by the camera drawing its picture; see `super::panel`.
        let camera = if let Ok(parts) = panels.get(document.owner) {
            parts.camera
        } else if cameras.contains(document.owner) {
            document.owner
        } else {
            last.unwrap_or(document.owner)
        };
        let camera =
            pixels.as_ref().and_then(|pixels| pixels.presenter_of(camera)).unwrap_or(camera);
        if target.map(|target| target.0) != Some(camera) {
            commands.entity(root).insert(UiTargetCamera(camera));
        }

        if order.map(|order| order.0) != Some(shown.sort_order) {
            commands.entity(root).insert(GlobalZIndex(shown.sort_order));
        }
    }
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
}

/// The events of the frames since the game's code last asked.
#[derive(Resource, Default, Debug)]
pub struct UiEvents {
    pending: Vec<UiEvent>,
    taken: Vec<UiEvent>,
}

impl UiEvents {
    /// What happened since the last time this was asked, oldest first; kept until the next time.
    pub fn take(&mut self) -> &[UiEvent] {
        std::mem::swap(&mut self.pending, &mut self.taken);
        self.pending.clear();
        &self.taken
    }

    pub(crate) fn push(&mut self, event: UiEvent) {
        self.pending.push(event);
    }
}

/// Hears a button of a shown document pressed.
pub(crate) fn heard_activate(
    activate: On<bevy_ui_widgets::Activate>,
    parts: Query<(), With<DocumentPart>>,
    mut events: ResMut<UiEvents>,
) {
    if parts.contains(activate.entity) {
        events.push(UiEvent {
            entity: activate.entity.to_bits(),
            kind: ui_event_kind::CLICKED,
            value: 0.0,
        });
    }
}

/// Hears a button of a shown document pressed down by the pointer's primary button, as Bevy's
/// press comes up through the elements under the pointer: at the button, so a press on its icon or
/// its label is the button's. Once a press, before it is let go of, wherever it is let go of: a
/// click is heard as well as it comes up again over the button. A disabled button is not pressed,
/// and a press from the keyboard or a gamepad is a click alone.
#[allow(clippy::type_complexity, reason = "a document's button that is not disabled")]
pub(crate) fn heard_press(
    press: On<bevy_picking::events::PointerPress>,
    buttons: Query<
        (),
        (With<DocumentPart>, With<bevy_ui_widgets::Button>, Without<bevy_ui::InteractionDisabled>),
    >,
    mut events: ResMut<UiEvents>,
) {
    if press.button == bevy_picking::pointer::PointerButton::Primary
        && buttons.contains(press.entity)
    {
        events.push(UiEvent {
            entity: press.entity.to_bits(),
            kind: ui_event_kind::PRESSED,
            value: 0.0,
        });
    }
}

/// Gives an element the interface's focus, as the keyboard and the gamepad move it: what a key
/// pressed is heard by - Enter presses a button that has it.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] when `entity` is none.
pub fn focus(world: &mut World, entity: Entity) -> AbyssResult<()> {
    if world.get_entity(entity).is_err() {
        return Err(AbyssError::EntityNotFound(entity.to_bits()));
    }
    if let Some(mut focus) = world.get_resource_mut::<bevy_input_focus::InputFocus>() {
        focus.set(entity, bevy_input_focus::FocusCause::Navigated);
    }
    Ok(())
}

/// Presses `entity` as a click on it would, sending the `Activate` a button sends, turning a
/// toggle, opening or closing a dropdown and picking an option of an open one: for a test of a
/// game's interface, which has no window to click in.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] when `entity` is none.
pub fn click(world: &mut World, entity: Entity) -> AbyssResult<()> {
    let Ok(found) = world.get_entity(entity) else {
        return Err(AbyssError::EntityNotFound(entity.to_bits()));
    };
    // A toggle is turned, as a click on it would turn it; anything else activated.
    if found.contains::<bevy_ui_widgets::Checkbox>() {
        world.trigger(bevy_ui_widgets::ToggleChecked { entity });
    } else if found.contains::<super::dropdown::UiDropdown>() {
        super::dropdown::toggle(world, entity);
    } else if found.contains::<super::dropdown::UiDropdownOption>() {
        super::dropdown::pick_option(world, entity);
    } else {
        world.trigger(bevy_ui_widgets::Activate { entity });
    }
    Ok(())
}

/// The element the interface's focus is on, where one is.
pub fn focused(world: &World) -> Option<Entity> {
    world.get_resource::<bevy_input_focus::InputFocus>()?.get()
}

/// An element's text, where it has one: a Digits or Phone field's with its digits 0 to 9, so a code
/// typed in Arabic digits reads as the same code, and a password field's as typed, not as the
/// bullets it shows.
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] when `entity` is none.
pub fn text_of(world: &World, entity: Entity) -> AbyssResult<Option<String>> {
    use super::controls::{UiTextContent, UiTextField};
    let found =
        world.get_entity(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    if let Some(text) = super::controls::field_text(found) {
        let digits = found.get::<UiTextField>().is_some_and(|field| {
            matches!(field.content, UiTextContent::Digits | UiTextContent::Phone)
        });
        return Ok(Some(if digits { super::entry::latin_digits(&text) } else { text }));
    }
    Ok(found.get::<bevy_ui::widget::Text>().map(|text| text.0.clone()))
}

/// Gives an element `text`, making it a text element where it was none and one filled from the
/// game's strings no longer (see [`super::localized`]).
///
/// # Errors
///
/// [`AbyssError::EntityNotFound`] when `entity` is none.
pub fn set_text(world: &mut World, entity: Entity, text: &str) -> AbyssResult<()> {
    let mut found =
        world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    // Text given is the element's own, no longer filled from the game's strings.
    found.remove::<super::localized::LocalizedText>();
    // A text field's text is its editor's, or a password field's own.
    if found.contains::<bevy_text::EditableText>() {
        if super::controls::field_text(found.as_readonly()).as_deref() != Some(text) {
            super::controls::give_field_text(&mut found, text);
        }
        return Ok(());
    }
    match found.get_mut::<bevy_ui::widget::Text>() {
        Some(mut written) if written.0 != text => text.clone_into(&mut written.0),
        Some(_) => {}
        None => {
            found.insert(bevy_ui::widget::Text::new(text));
        }
    }
    Ok(())
}

/// Puts an element at `at` from its parent's top-left, in its document's units, the reference
/// resolution's: its `left` and `top`, which place it where its sheet places it absolutely - a
/// stack carried under the pointer, a tooltip by what it tells of. Where it is already is no
/// change. On an element shown, held over its sheets' rules ([`super::style::hold`]), so its
/// document's place is not put back.
///
/// # Errors
///
/// [`AbyssError::InvalidUiRequest`] for a place that is no number, or an entity that is no
/// element; [`AbyssError::EntityNotFound`] for one that is gone.
pub fn move_to(world: &mut World, entity: Entity, at: bevy_math::Vec2) -> AbyssResult<()> {
    if !at.is_finite() {
        return Err(AbyssError::InvalidUiRequest(format!(
            "an element is put at a place of two numbers: {at} is none"
        )));
    }
    let mut found =
        world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    let Some(mut node) = found.get_mut::<bevy_ui::Node>() else {
        return Err(AbyssError::InvalidUiRequest(format!(
            "entity {} is no element of an interface, so it has no place in one",
            entity.to_bits()
        )));
    };
    let (left, top) = (bevy_ui::Val::Px(at.x), bevy_ui::Val::Px(at.y));
    let changed = node.left != left || node.top != top;
    if changed {
        node.left = left;
        node.top = top;
    }
    super::style::hold(world, entity, &["left", "top"], changed);
    Ok(())
}

/// Shows the document of identity `document` - its file's first eight bytes and its last - on an
/// entity of its own, as a [`UiDocument`] in a scene does: drawn by the game's last camera, above
/// the documents of a lower `sort_order`, holding the game while it is shown where `modal`. The
/// entity is what is returned, and despawning it takes the document away; the document is shown
/// from the next frame, as one a scene names is.
///
/// # Errors
///
/// [`AbyssError::InvalidUiRequest`] for an identity of nothing, both halves zero.
pub fn open(
    world: &mut World,
    document: [u64; 2],
    modal: bool,
    sort_order: i32,
) -> AbyssResult<Entity> {
    if document == [0, 0] {
        return Err(AbyssError::InvalidUiRequest(
            "a document is opened by its file's identity, and none was given".to_owned(),
        ));
    }
    Ok(world.spawn(UiDocument { document, sort_order, modal }).id())
}
