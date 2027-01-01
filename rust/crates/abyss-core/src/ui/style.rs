//! A document's look from stylesheets: CSS read and applied by bevy_flair, composed per document
//! shown.
//!
//! bevy_flair parses a sheet as CSS with Servo's parsers and writes what its rules say into the
//! components of the elements under the entity whose `Styled` names it (bevy_flair_style 0.8.1,
//! `src/components.rs:262-277`): layout into `Node`, colors into `BackgroundColor`, font size into
//! `TextFont`, and so on. Element state comes from what Bevy already keeps (hovered from picking's
//! `Hovered`, pressed from bevy_ui's `Pressed`, focused from input focus, disabled and checked from
//! their markers; `src/lib.rs:410-431`), so a document's elements get a `Hovered` when shown and
//! the engine's pointer does the rest. Classes are an element's [`UiClasses`], which a document
//! stores as text.
//!
//! # Composed per document
//!
//! A shown document is styled by one sheet the engine builds from three, lowest first:
//!
//! - The element's own values, as its document gives them, recorded when it is shown: one rule per
//!   element, in its own layer ([`BASE_LAYER`]), selecting only it. Flair leaves a property no rule
//!   sets any more at its last value, with a warning
//!   (`src/systems/apply_computed_values.rs:60-75`), so a button its document makes yellow and its
//!   sheet lights on hover would stay lit after the hover; with its own values as a rule beneath
//!   everything, the yellow returns.
//! - The project's theme ([`UiTheme`]), then the document's own sheets ([`UiStyleSheets`]) in
//!   order, unlayered, so they beat the element's own values (CSS puts unlayered rules above every
//!   layer), and the document's beat the theme's at equal specificity.
//!
//! Above all of them is what an element sets over its sheets ([`UiInline`]): its own values of the
//! properties it names, as flair's inline style, which flair applies after every matching rule
//! (bevy_flair_style 0.8.1, `src/systems/calculate_styles.rs:197-198`), as a browser applies a
//! style attribute. That is what the editor's Inspector sets where a rule sets the property. What
//! game code sets on a shown element (an image, a position, where a tween left a value; [`hold`])
//! goes in its inline style too, as a browser script setting a style does, since its own values
//! were recorded when shown, and flair's first styling, or any later rule, would restore the
//! document's. It is drawn as the code set it, a sheet's transition of it included
//! ([`keep_held`]), until the code gives it back ([`clear`]).
//!
//! The document is hidden until its sheet is built, so it is never seen unstyled, and rebuilt
//! whenever any of its sheets is reread.
//!
//! # Named, then read
//!
//! A document and the theme name their sheets by path, and the combined sheet is assembled as the
//! frame runs, which is when the asset server is asked for them. Bevy's plugins finish during a
//! world's first frame (`crate::world`), and flair registers its sheet loader and writes the
//! shorthand tables it parses with when it finishes (bevy_flair_css_parser 0.8.1,
//! `src/lib.rs:259-276`, `src/shorthand.rs:1157-1176`): a sheet read earlier could be read between
//! the two, and flair would panic on the lock it found held (bevy_flair_core 0.8.1,
//! `src/registry.rs:579-592`).

use bevy_asset::{AssetEvent, AssetId, AssetServer, Assets, Handle, VisitAssetDependencies};
use bevy_ecs::component::ComponentId;
use bevy_ecs::prelude::*;
use bevy_ecs::reflect::{AppTypeRegistry, ReflectComponent};
use bevy_flair::core::{
    ComponentPropertyId, ComponentPropertyRef, CssPropertyRegistry, PropertyMap, PropertyRegistry,
    PropertyValue, ReflectValue,
};
use bevy_flair::style::asset_loader::StyleAssetLoader;
use bevy_flair::style::components::{
    AttributeList, ClassList, RawInlineStyle, StyleProperties, Styled,
};
use bevy_flair::style::css_selector::CssSelector;
use bevy_flair::style::{
    BlockBuilder, StyleBlock, StyleBlockBuilder, StyleBuilderProperty, StyleSheet,
    StyleSheetBuilder, VarToken, VarTokens,
};
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use rustc_hash::FxHashMap;

use crate::asset::AssetRegistry;
use crate::hint::Tooltip;
use crate::{AbyssError, AbyssResult};

/// The layer an element's own values are in, beneath every rule of a sheet.
pub const BASE_LAYER: &str = "abyss-base";

/// The attribute an element of a shown document is told apart by, for the rule of its own values.
pub const ELEMENT_ATTRIBUTE: &str = "abyss-element";

/// Where a [`UiStyleSheets`] keeps its sheets among its choices: the files, as a document names
/// them.
pub const SHEETS_CHOICE: &str = "sheets";

/// The classes an element is given, by their names apart by spaces, as an HTML element's are: what
/// a sheet's `.class` selects.
#[derive(Component, Reflect, Clone, Debug, Default, PartialEq, Eq)]
#[reflect(Component, Default, Clone)]
pub struct UiClasses(
    #[reflect(@Tooltip("Its classes, apart by spaces: what a stylesheet's .class selects."))]
    pub  String,
);

/// Classes the editor gives an element beside its own while its document is open on its own, by
/// their names apart by spaces: the state its game's code puts it in, such as a panel's `open`, so
/// a document whose sheets hide it until then is seen as it is edited. A game never gives them, nor
/// does a document a template is placed in give the template's (`super::canvas`).
#[derive(Component, Reflect, Clone, Debug, Default, PartialEq, Eq)]
#[reflect(Component, Default, Clone)]
pub struct UiPreviewClasses(
    #[reflect(@Tooltip("Classes it has only while its document is open in the editor, as the game's code would give them: a panel's open. The game never has them."))]
    pub String,
);

/// What an element sets over the rules of its sheets, as CSS property names separated by spaces
/// (`background-color width`), as a style attribute does: its own values of those apply above
/// every rule that selects it, while the rest of its own values are beneath them all. What the
/// editor's inspector names as a value is set on an element a rule sets it on too; see the module's
/// notes. A name flair does not know is passed over.
#[derive(Component, Reflect, Clone, Debug, Default, PartialEq, Eq)]
#[reflect(Component, Default, Clone)]
pub struct UiInline(
    #[reflect(@Tooltip("What it sets over its stylesheets' rules, by their CSS names apart by spaces: its own values of those are drawn."))]
    pub String,
);

/// The stylesheets a document's top element names, in order, under which the document is styled
/// above the project's theme; on an element inside a document - a template's top, placed in it -
/// what that element and what is under it are styled by after the document's. Kept by the world as
/// a document's choice, by each file's path and identity; see [`SHEETS_CHOICE`].
#[derive(Component, Reflect, Clone, Debug, Default, PartialEq, Eq)]
#[reflect(Component, Default, Clone)]
pub struct UiStyleSheets {
    /// The sheets, in order, by their paths under the asset root: a later one's rule is above an
    /// earlier one's as specific.
    pub sheets: Vec<String>,
}

/// The project's theme: the sheet every document shown is styled by, under its own, by its path
/// under the asset root.
#[derive(Resource, Default, Debug, Clone, PartialEq, Eq)]
pub struct UiTheme(pub Option<String>);

/// An element's own values, as its document gave them as it was shown, by flair's properties; its
/// number among the document's elements, which the rule of them selects it by; and the top of what
/// it was readied with - a document, or a template's instance in one - whose sheet holds that rule;
/// and what its [`UiInline`] names, as its document gave it, held over every rule.
#[derive(Component, Clone)]
pub(crate) struct ElementBase {
    index: usize,
    values: Vec<(ComponentPropertyId, ReflectValue)>,
    root: Entity,
    inline: Vec<(ComponentPropertyId, ReflectValue)>,
}

/// What the game's code set on an element readied to be styled, by flair's properties, as it set
/// them: held over every rule that selects it ([`hold`]) until the code gives it back ([`clear`]).
/// Only on an element holding something, so what writes them again over flair's goes through those
/// alone ([`keep_held`]).
#[derive(Component, Clone, Default)]
pub(crate) struct HeldStyle(Vec<(ComponentPropertyId, ReflectValue)>);

/// A shown document's sheet as the engine made it, and of what; and the sheets it is made of, by
/// their paths, held while it is shown.
#[derive(Component, Default)]
pub(crate) struct DocumentStyle {
    composed: Option<Handle<StyleSheet>>,
    made_of: Vec<AssetId<StyleSheet>>,
    named: Vec<String>,
    sources: Vec<Handle<StyleSheet>>,
    /// The sounds of the sheets it is made of, in the same order (`super::sound`).
    sounds: Vec<Handle<super::sound::SheetSounds>>,
    /// For a template's instance, the top whose sheets come before its own: what it was made in.
    host: Option<Entity>,
    /// Whether it was hidden until its sheet is made.
    hid: bool,
    /// Whether its sheet was made mirrored, as a right-to-left language shows it: its elements' own
    /// values read right to left, and its top given the class [`RIGHT_TO_LEFT_CLASS`].
    mirrored: bool,
    /// Whether its sheets were asked for as their right-to-left twins, their logical sides read so
    /// (`super::logical`).
    twins: bool,
    /// The safe area its sheet was made with, as its top's variables, in its own pixels
    /// ([`compose`]).
    insets: crate::display::SafeArea,
}

impl DocumentStyle {
    /// The sounds of the sheets it is styled by, in order.
    pub(crate) fn sounds(&self) -> &[Handle<super::sound::SheetSounds>] {
        &self.sounds
    }

    /// Whether its sheet is made, and applied from the frame it was made in.
    pub(crate) fn is_composed(&self) -> bool {
        self.composed.is_some()
    }
}

/// The class every shown document's top has while the game is shown right to left, so a sheet can
/// keep a part as it is, `.rtl .clock { direction: ltr; }`, or show it otherwise.
pub const RIGHT_TO_LEFT_CLASS: &str = "rtl";

/// The sides an element's own values change places between as a right-to-left language shows it, by
/// flair's CSS names of them: where it is laid out, its left and right, margins and paddings. What
/// it draws, its borders, their colors and its rounded corners, stays as drawn, as a sheet's
/// physical sides do: a shape of two borders a sheet turns, as a dropdown's arrow is, would be
/// turned into another shape, its borders mirrored and its turn not.
const SIDES: [(&str, &str); 3] =
    [("left", "right"), ("margin-left", "margin-right"), ("padding-left", "padding-right")];

/// Each property of [`SIDES`] and the one on its other side, both ways.
fn other_sides(
    properties: &PropertyRegistry,
    css: &CssPropertyRegistry,
) -> FxHashMap<ComponentPropertyId, ComponentPropertyId> {
    let mut sides = FxHashMap::default();
    for (one, other) in SIDES {
        if let (Ok(one), Ok(other)) =
            (css.resolve_property(one, properties), css.resolve_property(other, properties))
        {
            sides.insert(one, other);
            sides.insert(other, one);
        }
    }
    sides
}

/// An element's own value of the property `id` as a right-to-left language shows it, by
/// `sides` ([`other_sides`]): given to the property on the other side, and itself [`mirrored`].
fn mirrored_own(
    id: ComponentPropertyId,
    value: &ReflectValue,
    sides: &FxHashMap<ComponentPropertyId, ComponentPropertyId>,
) -> (ComponentPropertyId, ReflectValue) {
    (sides.get(&id).copied().unwrap_or(id), mirrored(value))
}

/// An element's own value as a right-to-left language shows it: laid out right to left, and its
/// text aligned left aligned right and right left. Every other value as it is.
fn mirrored(value: &ReflectValue) -> ReflectValue {
    if value.downcast_value_ref::<bevy_ui::InlineDirection>().is_some() {
        return ReflectValue::new(bevy_ui::InlineDirection::Rtl);
    }
    match value.downcast_value_ref::<bevy_text::Justify>() {
        Some(bevy_text::Justify::Left) => ReflectValue::new(bevy_text::Justify::Right),
        Some(bevy_text::Justify::Right) => ReflectValue::new(bevy_text::Justify::Left),
        _ => value.clone(),
    }
}

/// The class every shown document's top has on a phone or a tablet - Android, iOS, or a browser
/// whose pointer is a finger - so a sheet can make what a finger presses bigger, `.touch .button {
/// padding: 16px; }`. [`UiTouch`] says whether the game is on one.
pub const TOUCH_CLASS: &str = "touch";

/// Whether the game is on a touch screen: what [`TOUCH_CLASS`] is given by, and where a dropdown
/// set to open as the screen suits opens its list (`super::dropdown`). The platform's at first; the
/// game's code or the editor may say otherwise.
#[derive(Resource, Clone, Copy, Debug, PartialEq, Eq)]
pub struct UiTouch(pub bool);

impl Default for UiTouch {
    fn default() -> Self {
        Self(touch_screen())
    }
}

/// Whether the platform is touched rather than pointed at: Android and iOS, and a browser whose
/// page says its pointer is coarse.
fn touch_screen() -> bool {
    #[cfg(all(not(test), target_arch = "wasm32"))]
    {
        page::touch_screen().unwrap_or(false)
    }
    #[cfg(not(all(not(test), target_arch = "wasm32")))]
    {
        cfg!(any(target_os = "android", target_os = "ios"))
    }
}

/// The page's own answer, from `abyss-web.js`: whether its primary pointer is coarse, a finger, as
/// CSS's `(pointer: coarse)` says. A page older than the function says nothing, and the game is
/// taken to be pointed at.
#[cfg(all(not(test), target_arch = "wasm32"))]
mod page {
    use wasm_bindgen::prelude::{JsValue, wasm_bindgen};

    #[wasm_bindgen]
    extern "C" {
        #[wasm_bindgen(catch, js_name = abyssTouchScreen)]
        pub fn touch_screen() -> Result<bool, JsValue>;
    }
}

/// Classes the engine gives an element beside its own as its state is, never written into its
/// [`UiClasses`] nor kept by a file: [`RIGHT_TO_LEFT_CLASS`] and [`TOUCH_CLASS`] on a shown
/// document's top, and an open dropdown's (`super::dropdown`).
#[derive(Component, Clone, Copy, Debug, Default, PartialEq, Eq)]
pub(crate) struct StateClasses(u8);

impl StateClasses {
    /// [`RIGHT_TO_LEFT_CLASS`].
    pub(crate) const RIGHT_TO_LEFT: u8 = 1;
    /// [`TOUCH_CLASS`].
    pub(crate) const TOUCH: u8 = 2;
    /// A dropdown whose list is open.
    pub(crate) const OPEN: u8 = 4;
    /// A dropdown's list open under it.
    pub(crate) const UNDER: u8 = 8;
    /// A dropdown's list open in the middle of the screen.
    pub(crate) const CENTERED: u8 = 16;

    const NAMES: [(u8, &'static str); 5] = [
        (Self::RIGHT_TO_LEFT, RIGHT_TO_LEFT_CLASS),
        (Self::TOUCH, TOUCH_CLASS),
        (Self::OPEN, "open"),
        (Self::UNDER, "under"),
        (Self::CENTERED, "centered"),
    ];
}

/// `classes` with `flag` on or off.
pub(crate) fn with_state(classes: StateClasses, flag: u8, on: bool) -> StateClasses {
    StateClasses(if on { classes.0 | flag } else { classes.0 & !flag })
}

/// Whether `flag` is on in `classes`.
pub(crate) fn has_state(classes: StateClasses, flag: u8) -> bool {
    classes.0 & flag != 0
}

/// Turns one of an element's [`StateClasses`] on or off, its classes given to flair at once.
pub(crate) fn set_state_class(world: &mut World, entity: Entity, flag: u8, on: bool) {
    let Ok(mut found) = world.get_entity_mut(entity) else {
        return;
    };
    let was = found.get::<StateClasses>().copied().unwrap_or_default();
    let now = with_state(was, flag, on);
    if now != was {
        let list = class_list(found.get::<UiClasses>(), now);
        found.insert((now, list));
    }
}

/// An element's classes as flair is given them: its own, and those the engine gives it as its state
/// is ([`StateClasses`]).
fn class_list(own: Option<&UiClasses>, state: StateClasses) -> ClassList {
    let mut written = own.map_or(String::new(), |classes| classes.0.clone());
    for (flag, name) in StateClasses::NAMES {
        if has_state(state, flag) {
            written.push(' ');
            written.push_str(name);
        }
    }
    written.parse().unwrap_or_default()
}

/// Gives each shown document's top [`TOUCH_CLASS`] while the game is on a touch screen, as it is
/// shown and as [`UiTouch`] changes; but a copy on the editor's canvas, which has it as the canvas
/// shows a phone (`super::canvas::hold_open`).
#[allow(clippy::type_complexity, reason = "a document's top, but a canvas's copy")]
pub(crate) fn mark_touch(
    mut commands: Commands,
    touch: Res<UiTouch>,
    tops: Query<
        (Entity, Option<&StateClasses>, Option<&UiClasses>, Ref<DocumentStyle>),
        Without<super::canvas::CanvasPart>,
    >,
) {
    for (top, state, own, style) in &tops {
        if !touch.is_changed() && !style.is_added() {
            continue;
        }
        let was = state.copied().unwrap_or_default();
        let now = with_state(was, StateClasses::TOUCH, touch.0);
        if now != was {
            commands.entity(top).insert((now, class_list(own, now)));
        }
    }
}

/// Whether the game is shown right to left now: its language is written so, or the editor's Pseudo
/// RTL is on.
fn right_to_left(localization: Option<&crate::localization::Localization>) -> bool {
    localization.is_some_and(crate::localization::Localization::right_to_left)
}

/// Readies a document shown under `root` to be styled: each element given a `Hovered`, so picking
/// says when the pointer is over it, and its own values kept, with an attribute telling it apart;
/// and the document hidden until its sheet is made, where it has sheets to be made of - seen as it
/// was as that sheet is applied, its own visibility among the values kept beneath every rule.
/// `parts` are the document's elements, `root` first and each before what is under it.
///
/// Once: a document shown again (as its instance is built, and as the game's code makes its class)
/// is ready already, and read again it would record itself as hidden, as it was seen, and the
/// values its sheets gave it as its own.
///
/// A template's instance made in a document is readied so too, with `host` the top of what it was
/// made in: its sheet is made of that one's sheets and then its own, so what it was made in can say
/// how it is laid out, and its own rules reach nothing outside it (`super::template`).
pub(crate) fn prepare(world: &mut World, root: Entity, parts: &[Entity], host: Option<Entity>) {
    if world.get::<DocumentStyle>(root).is_some() {
        return;
    }
    let Some(reading) = reading(world) else {
        return;
    };
    let mut own = own_values(world, &reading, parts);
    for (index, &part) in parts.iter().enumerate() {
        let values = std::mem::take(&mut own[index]);
        let mut element = world.entity_mut(part);
        let base = ElementBase { index, values, root, inline: Vec::new() };
        element.insert((bevy_picking::hover::Hovered::default(), base));
        let mut attributes = element.take::<AttributeList>().unwrap_or_default();
        attributes.set_attribute(ELEMENT_ATTRIBUTE, index.to_string());
        element.insert(attributes);
    }

    // What an element sets over its sheets, as flair's inline style of it: kept as the document
    // gave it, so it is mirrored from that and never from what was drawn.
    for &part in parts {
        let named = inline_names(world, part);
        let given = live_values(world, &reading, part, &named);
        if let Some(mut base) = world.get_mut::<ElementBase>(part) {
            base.inline = given;
        }
        if let Some(block) = inline_block(world, part) {
            world.entity_mut(part).insert(RawInlineStyle::new(block));
        }
    }

    let styled = world.get::<UiStyleSheets>(root).is_some_and(|sheets| !sheets.sheets.is_empty())
        || world.get_resource::<UiTheme>().is_some_and(|theme| theme.0.is_some())
        || host
            .and_then(|host| world.get::<DocumentStyle>(host))
            .is_some_and(|style| style.composed.is_some() || !style.named.is_empty());
    let style = DocumentStyle { host, hid: styled, ..DocumentStyle::default() };
    let mut top = world.entity_mut(root);
    if styled {
        top.insert(bevy_camera::visibility::Visibility::Hidden);
    }
    top.insert(style);
}

/// Readies each element of the document readied under `root` that names stylesheets of its own -
/// the top of a template placed in it, as its file has it - as a template's instance is readied:
/// styled by the sheets of the nearest above it that has any, then its own, which reach nothing
/// outside it. `parts` as [`prepare`] has them, so one inside another is readied after it.
///
/// Once, as [`prepare`] is: a document shown again has its tops ready already.
pub(crate) fn prepare_within(world: &mut World, root: Entity, parts: &[Entity]) {
    for &part in parts.iter().filter(|&&part| part != root) {
        let own = world.get::<UiStyleSheets>(part).is_some_and(|sheets| !sheets.sheets.is_empty());
        if !own {
            continue;
        }
        let host = styled_above(world, part);
        let inner = super::document::tree(world, part);
        prepare(world, part, &inner, host);
    }
}

/// The nearest above `entity` styled by a sheet of the engine's: a document, or a template's
/// instance in one. Bounded by the entities there are, so a parent chain that somehow looped would
/// stop.
pub(crate) fn styled_above(world: &World, entity: Entity) -> Option<Entity> {
    let mut above = world.get::<ChildOf>(entity).map(ChildOf::parent);
    for _ in 0..world.entities().len() {
        let at = above?;
        if world.get::<DocumentStyle>(at).is_some() {
            return Some(at);
        }
        above = world.get::<ChildOf>(at).map(ChildOf::parent);
    }
    None
}

/// Whether a top readied inside the document under `root` ([`prepare_within`]) is still hidden
/// until its sheet is made.
pub(crate) fn waiting_within(world: &World, root: Entity) -> bool {
    super::document::tree(world, root).into_iter().filter(|&part| part != root).any(|part| {
        world.get::<DocumentStyle>(part).is_some_and(|style| style.hid && style.composed.is_none())
    })
}

/// The values each of a document's elements is recorded with, by flair property, read from its
/// current components: `parts` in order, `root` first and each before its descendants.
///
/// Of non-inherited properties, an element records everything it holds, default or not, since no
/// rule beneath it would restore it. Of what text inherits (color, font, line height and spacing;
/// bevy_flair_core 0.8.1, `src/impls.rs:270-277`), the root records everything any element of the
/// document holds, as held or at its default, so descendants have it to inherit when a rule on the
/// root stops; a descendant records only what differs from what it would inherit, so a sheet's
/// `color` on a text container reaches text the document left uncolored, but not text it colored.
///
/// What no element holds is not the document's: given to the root, flair would add the component,
/// including its own `TextDecoration`, which asks for what it brings to be removed from an entity
/// being despawned (`src/helper_components/text.rs:79-86`), and the log would report it for each
/// element as the document goes.
///
/// The exception is what draws nothing when absent (an outline, a shadow, a gradient), which an
/// element without one records as one drawing nothing, so a rule that adds one (a ring for
/// `:focus-visible`, say) removes it again when it stops. With nothing beneath, flair would leave
/// the ring drawn and log that it could not reset it
/// (`src/systems/apply_computed_values.rs:64-75`), and its own `initial` is Bevy's default outline,
/// a one-pixel white line.
fn own_values(
    world: &World,
    reading: &Reading,
    parts: &[Entity],
) -> Vec<Vec<(ComponentPropertyId, ReflectValue)>> {
    let Some(properties) = world.get_resource::<PropertyRegistry>() else {
        return vec![Vec::new(); parts.len()];
    };
    let at: std::collections::HashMap<Entity, usize> =
        parts.iter().enumerate().map(|(index, &part)| (part, index)).collect();

    // What each element holds of each property, by the property's number, and what any element
    // does: each component it holds read once, for all of its properties.
    let mut anywhere = vec![false; reading.of.len()];
    let mut held: Vec<Vec<Option<ReflectValue>>> = parts
        .iter()
        .map(|&part| {
            let mut values = vec![None; reading.of.len()];
            let Ok(found) = world.get_entity(part) else {
                return values;
            };
            for styled in &reading.components {
                let Some(component) = styled.read(found) else {
                    continue;
                };
                for &id in &styled.properties {
                    let value = properties[id].get_value(component).reflect_clone();
                    if let Ok(value) = value {
                        values[usize::from(id)] = Some(ReflectValue::new_from_box(value));
                        anywhere[usize::from(id)] = true;
                    }
                }
            }
            values
        })
        .collect();

    // What each element passes on to what is under it, of what is inherited.
    let mut passed: Vec<PropertyMap<ReflectValue>> = Vec::with_capacity(parts.len());
    let mut own = Vec::with_capacity(parts.len());
    for (index, &part) in parts.iter().enumerate() {
        let parent = world.get::<ChildOf>(part).and_then(|parent| at.get(&parent.parent()));
        let mut passes =
            parent.map_or_else(|| reading.initial.clone(), |&parent| passed[parent].clone());
        let mut values = Vec::new();
        for (id, _) in properties.iter() {
            let number = usize::from(id);
            let held = held[index][number].take();
            if !reading.inherited[number] {
                values.extend(held.map(|value| (id, value)));
            } else if parent.is_none() {
                let given = held.or_else(|| anywhere[number].then(|| reading.initial[id].clone()));
                if let Some(value) = given {
                    passes[id] = value.clone();
                    values.push((id, value));
                }
            } else if let Some(value) = held.filter(|value| *value != passes[id]) {
                passes[id] = value.clone();
                values.push((id, value));
            }
        }
        passed.push(passes);
        own.push(values);
    }
    own
}

/// What reading an element's own values takes of flair's properties ([`own_values`]), worked out
/// once rather than for every element shown: each component flair styles, with its properties and
/// how it is read off an entity, flair's initial values, and which properties text inherits.
/// Flair's registry is filled as the app is built, and cannot change once shared
/// (bevy_flair_core 0.9.0, `src/registry.rs:262-265`); this is made again all the same where it
/// has more properties than when this was made.
#[derive(Resource, Clone)]
pub(crate) struct StyleReading(pub(crate) std::sync::Arc<Reading>);

/// See [`StyleReading`].
pub(crate) struct Reading {
    /// The components flair styles, in its registry's order.
    components: Vec<StyledComponent>,
    /// Which of [`Self::components`] each property is of, by the property's number.
    of: Vec<usize>,
    /// What each property is where nothing sets it.
    initial: PropertyMap<ReflectValue>,
    /// Whether text inherits each property, by its number: those flair unsets by inheriting.
    inherited: Vec<bool>,
}

/// A component flair styles, as [`Reading`] reads it.
struct StyledComponent {
    /// How it is read off an entity; none for a type nothing registered for reflection.
    reflect: Option<ReflectComponent>,
    /// Its properties.
    properties: Vec<ComponentPropertyId>,
    /// What an element without one holds of it, where that draws nothing ([`drawing_nothing`]).
    nothing: Option<Box<dyn bevy_reflect::PartialReflect>>,
}

impl StyledComponent {
    /// What `found` holds of it, to read its properties from: its component, or one drawing
    /// nothing where it holds none and none draws nothing; none otherwise.
    fn read<'a>(&'a self, found: EntityRef<'a>) -> Option<&'a dyn bevy_reflect::PartialReflect> {
        let held = self.reflect.as_ref().and_then(|reflect| reflect.reflect(found));
        held.map(|held| held.as_partial_reflect()).or(self.nothing.as_deref())
    }
}

impl Reading {
    fn new(properties: &PropertyRegistry, types: &bevy_reflect::TypeRegistry) -> Self {
        let mut nothing: Vec<_> = drawing_nothing().into_iter().collect();
        let mut of = vec![usize::MAX; properties.iter().count()];
        let registrations = properties.get_component_registrations();
        let components = registrations
            .iter()
            .enumerate()
            .map(|(index, registration)| {
                let ids: Vec<ComponentPropertyId> = registration.iter_properties().collect();
                for &id in &ids {
                    of[usize::from(id)] = index;
                }
                let path = registration.component_type_path();
                StyledComponent {
                    reflect: types
                        .get(registration.component_type_id())
                        .and_then(|registered| registered.data::<ReflectComponent>())
                        .cloned(),
                    properties: ids,
                    nothing: nothing
                        .iter()
                        .position(|(named, _)| *named == path)
                        .map(|at| nothing.swap_remove(at).1),
                }
            })
            .collect();
        let unset = properties.create_unset_values_map();
        let inherited =
            properties.iter().map(|(id, _)| matches!(unset[id], PropertyValue::Inherit)).collect();
        Self { components, of, initial: properties.create_initial_values_map(), inherited }
    }

    /// The component `id` is of, as [`Self::components`] has it.
    fn component_of(&self, id: ComponentPropertyId) -> Option<&StyledComponent> {
        self.of.get(usize::from(id)).and_then(|&at| self.components.get(at))
    }
}

/// What reading elements' own values takes ([`StyleReading`]): kept, or made where none is or
/// flair has registered more properties since. None in a world without flair.
fn reading(world: &mut World) -> Option<std::sync::Arc<Reading>> {
    let count = world.get_resource::<PropertyRegistry>()?.iter().count();
    if let Some(kept) = world.get_resource::<StyleReading>().filter(|kept| kept.0.of.len() == count)
    {
        return Some(kept.0.clone());
    }
    let made = {
        let properties = world.get_resource::<PropertyRegistry>()?;
        let types = world.get_resource::<AppTypeRegistry>()?.read();
        std::sync::Arc::new(Reading::new(properties, &types))
    };
    world.insert_resource(StyleReading(made.clone()));
    Some(made)
}

/// Holds what the game's code set of the properties `names`, by their CSS names, on an element
/// readied to be styled, over every rule that selects it: its values of them as they are now, in
/// its inline style with what its [`UiInline`] names, so neither the first styling of it nor a
/// rule after puts back what its document gave it. Read again where they `changed` or one is not
/// held yet, so the latest is what is drawn, and a set of what is held already is no change. An
/// element not readied is passed over: as it is, its values are its own as it is shown.
pub(crate) fn hold(world: &mut World, part: Entity, names: &[&str], changed: bool) {
    let ids = property_ids(world, names);
    hold_properties(world, part, &ids, changed);
}

/// Holds what a tween wrote of an element readied to be styled at `places`, as it ended or was
/// stopped, as [`hold`] holds what the game's code set: each property flair styles that a place is
/// in, or that is in one, as a border's one color is every side's ([`properties_at`]). A place
/// that is no such property, as a game's own number is, is passed over.
pub(crate) fn hold_places(
    world: &mut World,
    part: Entity,
    places: &[&crate::animation::values::Place],
) {
    if world.get::<ElementBase>(part).is_none() {
        return;
    }
    let mut ids = Vec::new();
    for place in places {
        for id in properties_at(world, place) {
            if !ids.contains(&id) {
                ids.push(id);
            }
        }
    }
    hold_properties(world, part, &ids, true);
}

/// [`hold`], by flair's properties.
fn hold_properties(world: &mut World, part: Entity, ids: &[ComponentPropertyId], changed: bool) {
    if ids.is_empty() || world.get::<ElementBase>(part).is_none() {
        return;
    }
    let held = world.get::<HeldStyle>(part);
    let more = ids.iter().any(|id| held.is_none_or(|held| held.0.iter().all(|(at, _)| at != id)));
    if !changed && !more {
        return;
    }
    let Some(reading) = reading(world) else {
        return;
    };
    let now = live_values(world, &reading, part, ids);
    let mut held = world.get::<HeldStyle>(part).cloned().unwrap_or_default();
    let mut moved = false;
    for (id, value) in now {
        match held.0.iter_mut().find(|(at, _)| *at == id) {
            Some((_, kept)) if *kept == value => {}
            Some((_, kept)) => {
                *kept = value;
                moved = true;
            }
            None => {
                held.0.push((id, value));
                moved = true;
            }
        }
    }
    if !moved {
        return;
    }
    world.entity_mut(part).insert(held);
    if let Some(block) = inline_block(world, part) {
        world.entity_mut(part).insert(RawInlineStyle::new(block));
    }
}

/// Lets go of what [`hold`] held of the properties `names`, by their CSS names, so the rules that
/// select the element, or its document's values beneath them, apply to those again. Nothing where
/// none of them is held.
pub(crate) fn release(world: &mut World, part: Entity, names: &[&str]) {
    let ids = property_ids(world, names);
    release_properties(world, part, &ids);
}

/// Gives back to `entity`'s stylesheets what the game's code set on it of what `fields` name -
/// each a clip's name of a number, as a tween names it: `Node.width`, `BackgroundColor.r` - so
/// the rules that select it, or its document's values beneath them, are drawn again, as a
/// browser's script removing a property from an element's style does: a sheet's transition of it
/// from what was held, and in a document with no sheet, at once. What a tween or
/// [`super::document::move_to`] held of them; nothing where none of them is held. A tween still
/// moving one holds it again as it ends.
///
/// # Errors
///
/// [`AbyssError::InvalidUiRequest`] for a field that names nothing of the interface's or a
/// plugin's, and [`AbyssError::EntityNotFound`] for an entity that is gone.
pub fn clear(world: &mut World, entity: Entity, fields: &[&str]) -> AbyssResult<()> {
    if world.get_entity(entity).is_err() {
        return Err(AbyssError::EntityNotFound(entity.to_bits()));
    }
    let mut ids = Vec::new();
    for field in fields {
        let place = crate::animation::values::find(world, field).map_err(|why| {
            AbyssError::InvalidUiRequest(format!("a style is given back by a field: {why}"))
        })?;
        for id in properties_at(world, &place) {
            if !ids.contains(&id) {
                ids.push(id);
            }
        }
    }
    release_properties(world, entity, &ids);
    Ok(())
}

/// [`release`], by flair's properties.
fn release_properties(world: &mut World, part: Entity, ids: &[ComponentPropertyId]) {
    let Some(mut held) = world.get_mut::<HeldStyle>(part) else {
        return;
    };
    let was = held.0.len();
    held.0.retain(|(id, _)| !ids.contains(id));
    if held.0.len() == was {
        return;
    }
    if held.0.is_empty() {
        world.entity_mut(part).remove::<HeldStyle>();
    }
    // A document never styled is left alone by flair ([`compose`]), which would put back what the
    // document gave the element: that is written back here, at once.
    let base = world.get::<ElementBase>(part);
    let styled = base
        .and_then(|base| world.get::<DocumentStyle>(base.root))
        .is_some_and(|style| style.composed.is_some());
    let given: Vec<(ComponentPropertyId, ReflectValue)> = base
        .map_or(&[][..], |base| &base.values)
        .iter()
        .filter(|(id, _)| ids.contains(id))
        .cloned()
        .collect();
    if !styled && let Some(reading) = reading(world) {
        world.resource_scope(|world, properties: Mut<PropertyRegistry>| {
            for (id, value) in &given {
                put(world, &reading, &properties, part, *id, value);
            }
        });
    }
    // An element holding nothing over its rules any more is given an empty block, not none, so flair
    // styles it again without what it held.
    let block = inline_block(world, part).or_else(|| {
        let empty =
            StyleBlockBuilder::new().build(world.get_resource::<PropertyRegistry>()?).ok()?;
        Some(world.resource_mut::<Assets<StyleBlock>>().add(empty))
    });
    if let Some(block) = block {
        world.entity_mut(part).insert(RawInlineStyle::new(block));
    }
}

/// The properties flair knows of those named by their CSS names.
fn property_ids(world: &World, names: &[&str]) -> Vec<ComponentPropertyId> {
    let (Some(properties), Some(css)) =
        (world.get_resource::<PropertyRegistry>(), world.get_resource::<CssPropertyRegistry>())
    else {
        return Vec::new();
    };
    names.iter().filter_map(|name| css.resolve_property(name, properties).ok()).collect()
}

/// The properties flair styles of what `place` names: the one it is in - a color's part is in the
/// color, `BackgroundColor.r` in `background-color` - or each one in it, as every side's color of
/// a `BorderColor` is in the one a tween moves; by their component and the path to them in it
/// (bevy_flair_core 0.9.0, `src/impls.rs:345-380`).
pub(crate) fn properties_at(
    world: &World,
    place: &crate::animation::values::Place,
) -> Vec<ComponentPropertyId> {
    let Some(properties) = world.get_resource::<PropertyRegistry>() else {
        return Vec::new();
    };
    let (component, path) = (place.type_path(), place.path());
    // Down to a step, not a letter: `.margin` holds `.margin.left`, and `.max` nothing of `.max_width`.
    let under = |inner: &str, outer: &str| {
        inner.strip_prefix(outer).is_some_and(|rest| rest.is_empty() || rest.starts_with('.'))
    };
    properties
        .iter()
        .filter(|(_, property)| {
            let name = property.canonical_name();
            let at = name.path().to_string();
            name.component() == component && (under(&path, &at) || under(&at, &path))
        })
        .map(|(id, _)| id)
        .collect()
}

/// An element's own values of the properties its [`UiInline`] names, as its document gave them and,
/// while it is mirrored, as a right-to-left language shows them ([`mirrored_own`]); and of those
/// the game's code set on it ([`hold`]), as it set them. As one block of flair's, to be applied
/// above every rule that selects it; none for an element with none of them flair knows.
fn inline_block(world: &mut World, part: Entity) -> Option<Handle<StyleBlock>> {
    let block = {
        let (Some(properties), Some(css)) =
            (world.get_resource::<PropertyRegistry>(), world.get_resource::<CssPropertyRegistry>())
        else {
            return None;
        };
        let base = world.get::<ElementBase>(part);
        let mirrored = base
            .and_then(|base| world.get::<DocumentStyle>(base.root))
            .is_some_and(|style| style.mirrored);
        let sides = if mirrored { other_sides(properties, css) } else { FxHashMap::default() };
        let held = world.get::<HeldStyle>(part).map_or_else(Vec::new, |held| held.0.clone());
        let mut values: Vec<(ComponentPropertyId, ReflectValue)> = base
            .map_or(&[][..], |base| &base.inline)
            .iter()
            .map(
                |(id, value)| {
                    if mirrored { mirrored_own(*id, value, &sides) } else { (*id, value.clone()) }
                },
            )
            .collect();
        // After, so what the code set is applied over what the document gave: flair applies a
        // block's declarations in order, a later one of a property over an earlier.
        values.extend(held);
        if values.is_empty() {
            return None;
        }
        let mut builder = StyleBlockBuilder::new();
        for (id, value) in values {
            builder.add_property(StyleBuilderProperty::Specific {
                property_ref: ComponentPropertyRef::Id(id),
                value: PropertyValue::Value(value),
            });
        }
        builder.build(properties).ok()?
    };
    Some(world.resource_mut::<Assets<StyleBlock>>().add(block))
}

/// The properties `part`'s [`UiInline`] names, of those flair knows.
fn inline_names(world: &World, part: Entity) -> Vec<ComponentPropertyId> {
    let (Some(properties), Some(css), Some(names)) = (
        world.get_resource::<PropertyRegistry>(),
        world.get_resource::<CssPropertyRegistry>(),
        world.get::<UiInline>(part),
    ) else {
        return Vec::new();
    };
    let named = names.0.split_whitespace();
    named.filter_map(|name| css.resolve_property(name, properties).ok()).collect()
}

/// What `part` holds now of each of `ids`, read as [`own_values`] reads it: what it holds, or what
/// draws nothing where it holds none; a property it has nothing of is left out.
fn live_values(
    world: &World,
    reading: &Reading,
    part: Entity,
    ids: &[ComponentPropertyId],
) -> Vec<(ComponentPropertyId, ReflectValue)> {
    let (Some(properties), Ok(found)) =
        (world.get_resource::<PropertyRegistry>(), world.get_entity(part))
    else {
        return Vec::new();
    };
    let mut values = Vec::new();
    for &id in ids {
        let Some(component) = reading.component_of(id).and_then(|styled| styled.read(found)) else {
            continue;
        };
        let Ok(value) = properties[id].get_value(component).reflect_clone() else {
            continue;
        };
        values.push((id, ReflectValue::new_from_box(value)));
    }
    values
}

/// Makes each element's inline style of the document under `root` again ([`inline_block`]), as
/// the document is mirrored or no longer: what its Inspector holds over its sheets changes sides
/// with the rest.
fn inline_again(world: &mut World, root: Entity) {
    let mut parts = world.query::<(Entity, &ElementBase)>();
    let parts: Vec<Entity> =
        parts.iter(world).filter(|(_, base)| base.root == root).map(|(part, _)| part).collect();
    for part in parts {
        if let Some(block) = inline_block(world, part) {
            world.entity_mut(part).insert(RawInlineStyle::new(block));
        }
    }
}

/// Writes again what the game's code holds on each element ([`HeldStyle`]) where flair wrote over it
/// as it styled the element this frame, so it is drawn as the code set it: a transition of its
/// sheets, which flair starts from what it worked out last and not from what is drawn
/// (bevy_flair_style 0.9.0, `src/components/properties.rs:216-300`), would move a value a tween
/// left back to the rule's and then to it again, as the rule gave way to it; and an animation of
/// its sheets would move it. Only the elements flair styled this frame are read, as their
/// `StyleProperties` say; the interface installs it after flair has written theirs.
pub(crate) fn keep_held(
    world: &mut World,
    elements: &mut QueryState<(Entity, Ref<StyleProperties>), With<HeldStyle>>,
) {
    let restyled: Vec<Entity> = elements
        .iter(world)
        .filter(|(_, properties)| properties.is_changed())
        .map(|(part, _)| part)
        .collect();
    if restyled.is_empty() {
        return;
    }
    let Some(reading) = reading(world) else {
        return;
    };
    world.resource_scope(|world, properties: Mut<PropertyRegistry>| {
        for part in restyled {
            let Some(held) = world.get::<HeldStyle>(part).cloned() else {
                continue;
            };
            for (id, value) in &held.0 {
                put(world, &reading, &properties, part, *id, value);
            }
        }
    });
}

/// Writes `value` into `part`'s property `id`, as flair writes it, where it holds another: one it
/// holds already is left unmarked, so the layout is not told of a change. Nothing where it has no
/// such component.
fn put(
    world: &mut World,
    reading: &Reading,
    properties: &PropertyRegistry,
    part: Entity,
    id: ComponentPropertyId,
    value: &ReflectValue,
) {
    let Some(reflect) = reading.component_of(id).and_then(|styled| styled.reflect.as_ref()) else {
        return;
    };
    let Ok(found) = world.get_entity_mut(part) else {
        return;
    };
    let Some(mut component) = reflect.reflect_mut(found) else {
        return;
    };
    let property = &properties[id];
    let value = value.value_as_partial_reflect();
    if property.get_value(component.as_partial_reflect()).reflect_partial_eq(value) == Some(true) {
        return;
    }
    // Read of the property itself, so of its own type: it applies.
    let _ = property.apply_value(component.as_partial_reflect_mut(), value);
}

/// What an element with none of each holds of it, by its type's path: an outline, a shadow and the
/// gradients, each drawing nothing; see [`own_values`].
fn drawing_nothing() -> [(&'static str, Box<dyn bevy_reflect::PartialReflect>); 4] {
    use bevy_reflect::TypePath;
    use bevy_ui::{BackgroundGradient, BorderGradient, BoxShadow, Outline, Val};
    let outline =
        Outline { width: Val::Px(0.0), offset: Val::Px(0.0), color: bevy_color::Color::NONE };
    [
        (Outline::type_path(), Box::new(outline)),
        (BoxShadow::type_path(), Box::new(BoxShadow(Vec::new()))),
        (BackgroundGradient::type_path(), Box::new(BackgroundGradient(Vec::new()))),
        (BorderGradient::type_path(), Box::new(BorderGradient(Vec::new()))),
    ]
}

/// Gives the elements whose [`UiClasses`] changed the classes flair selects by, and takes them from
/// those that lost theirs: by an empty list, as flair hears a list change and not one go
/// (bevy_flair_style 0.8.1, `src/systems.rs:263-270`).
pub(crate) fn apply_classes(
    mut commands: Commands,
    changed: Query<(Entity, &UiClasses, Option<&StateClasses>), Changed<UiClasses>>,
    mut removed: RemovedComponents<UiClasses>,
    states: Query<&StateClasses>,
) {
    for (entity, classes, state) in &changed {
        commands
            .entity(entity)
            .insert(class_list(Some(classes), state.copied().unwrap_or_default()));
    }
    for entity in removed.read() {
        if let Ok(mut found) = commands.get_entity(entity) {
            found.insert(class_list(None, states.get(entity).copied().unwrap_or_default()));
        }
    }
}

/// Makes the sheet each shown document is styled by, of its elements' own values, the theme and
/// its own sheets, as they are all read; and again as any of them is read again, or changes. A
/// document whose sheets are still being read stays hidden; one that cannot be read is left out.
///
/// Its top is given the screen's safe area as four variables, `--safe-area-inset-top`, `-right`,
/// `-bottom` and `-left`, in the document's own pixels as the reference resolution scales them
/// (`bevy_ui::UiScale`), so they pad by the screen's points: as a web page's
/// `env(safe-area-inset-top)` and the rest are, which its sheets read as the same (`super::sheet`):
/// beneath every rule, as its elements' own values are, so a sheet can set them itself; and made
/// again as the safe area moves, the phone turned ([`crate::display::SafeArea`]), or a view of the
/// game's own over the screen, as a banner ad, covers more or less of it
/// ([`crate::display::CoveredSides`]).
#[allow(
    clippy::too_many_arguments,
    clippy::type_complexity,
    reason = "one parameter for each thing a sheet is made of, the documents in one query"
)]
pub(crate) fn compose(
    mut commands: Commands,
    mut events: MessageReader<AssetEvent<StyleSheet>>,
    theme: Res<UiTheme>,
    server: Res<AssetServer>,
    mut sheets: ResMut<Assets<StyleSheet>>,
    mut blocks: ResMut<Assets<StyleBlock>>,
    types: Res<AppTypeRegistry>,
    properties: Res<PropertyRegistry>,
    css: Res<CssPropertyRegistry>,
    mut roots: Query<(
        Entity,
        &mut DocumentStyle,
        Option<&UiStyleSheets>,
        Option<&UiClasses>,
        Option<&StateClasses>,
    )>,
    parts: Query<&ElementBase>,
    localization: Option<Res<crate::localization::Localization>>,
    safe: Option<Res<crate::display::SafeArea>>,
    covered: Option<Res<crate::display::CoveredSides>>,
    ui_scale: Option<Res<bevy_ui::UiScale>>,
) {
    let rtl = right_to_left(localization.as_deref());
    // The device's, kept clear of the game's own views over it, as `crate::display::safe_area`
    // says it; in the document's own pixels, as the reference resolution scales it.
    let device = safe.as_deref().copied().unwrap_or_default();
    let insets = covered
        .as_deref()
        .map_or(device, |covered| covered.around(device))
        .in_interface(ui_scale.as_deref().map_or(1.0, |scale| scale.0));
    let sides = if rtl { other_sides(&properties, &css) } else { FxHashMap::default() };
    let read_again: Vec<AssetId<StyleSheet>> = events
        .read()
        .filter_map(|event| match event {
            AssetEvent::Modified { id } | AssetEvent::LoadedWithDependencies { id } => Some(*id),
            _ => None,
        })
        .collect();

    // What each top is styled by: the theme, then the sheets of what it was made in, outermost
    // first, then its own.
    let sheets_of: std::collections::HashMap<Entity, (Option<Entity>, Vec<String>)> = roots
        .iter()
        .map(|(root, style, own, _, _)| {
            (root, (style.host, own.map(|own| own.sheets.clone()).unwrap_or_default()))
        })
        .collect();
    let chain = |root: Entity| {
        let mut chain = Vec::new();
        let mut at = Some(root);
        // Bounded by the tops there are, so hosts that somehow looped would stop.
        for _ in 0..=sheets_of.len() {
            let Some((host, own)) = at.and_then(|at| sheets_of.get(&at)) else {
                break;
            };
            chain.splice(0..0, own.iter().cloned());
            at = *host;
        }
        theme.0.iter().cloned().chain(chain).collect::<Vec<String>>()
    };

    for (root, mut style, _, classes, state) in &mut roots {
        let named = chain(root);
        // A document never styled is left alone until it has a sheet, or is mirrored; one styled
        // keeps its own values as its last sheet goes, made of them alone.
        if style.composed.is_none() && named.is_empty() && !rtl {
            continue;
        }
        if style.named != named || style.twins != rtl {
            style.sources = named
                .iter()
                .map(|path| {
                    let path =
                        if rtl { super::logical::right_to_left_path(path) } else { path.clone() };
                    server.load(crate::packages::to_bevy(&path))
                })
                .collect();
            // From each sheet's own file, as a twin is the same sheet read right to left.
            style.sounds = named
                .iter()
                .map(|path| server.load(crate::packages::to_bevy(&super::sound::named(path))))
                .collect();
            style.named = named;
            style.twins = rtl;
        }
        let sources = style.sources.clone();
        let ids: Vec<AssetId<StyleSheet>> = sources.iter().map(Handle::id).collect();
        let stale = style.composed.is_none()
            || style.made_of != ids
            || style.mirrored != rtl
            || style.insets != insets
            || ids.iter().any(|id| read_again.contains(id));
        if !stale {
            continue;
        }

        // Waits for what is still being read, and for what it reads in turn: the fonts its
        // `@font-face` rules name, and its images; and its sounds, so its top's sound plays as it
        // is first seen. A document is so first seen in its own fonts - made before its font was
        // read, its text was drawn a frame in the default one at the default size, a font's size
        // waiting with its face. Leaves out what cannot be read.
        let reading = |id: bevy_asset::UntypedAssetId| {
            server.is_managed(id)
                && (server.load_state(id).is_loading()
                    || server.recursive_dependency_load_state(id).is_loading())
        };
        if sources.iter().any(|sheet| reading(sheet.id().untyped()))
            || style.sounds.iter().any(|sounds| reading(sounds.id().untyped()))
        {
            continue;
        }

        let mut builder = StyleSheetBuilder::new();
        builder.define_layers(&[BASE_LAYER]);
        for base in &parts {
            if base.root != root {
                continue;
            }
            let Ok(selector) =
                CssSelector::parse_single(&format!("[{ELEMENT_ATTRIBUTE}=\"{}\"]", base.index))
            else {
                continue;
            };
            let mut rules = builder.new_ruleset();
            rules.add_css_selector(selector.with_layer(BASE_LAYER.to_owned()));
            for (id, value) in &base.values {
                let (id, value) =
                    if rtl { mirrored_own(*id, value, &sides) } else { (*id, value.clone()) };
                rules.add_property(StyleBuilderProperty::Specific {
                    property_ref: ComponentPropertyRef::Id(id),
                    value: PropertyValue::Value(value),
                });
            }
        }

        // The safe area, on the top, which `prepare` numbers first.
        if let Ok(selector) = CssSelector::parse_single(&format!("[{ELEMENT_ATTRIBUTE}=\"0\"]")) {
            let mut rules = builder.new_ruleset();
            rules.add_css_selector(selector.with_layer(BASE_LAYER.to_owned()));
            for (side, inset) in safe_sides(insets) {
                let pixels = VarToken::Dimension { value: inset, unit: "px".into() };
                rules
                    .add_var(format!("{SAFE_AREA_VARIABLE}{side}"), VarTokens::from_iter([pixels]));
            }
        }

        for source in &sources {
            let Some(sheet) = sheets.get(source.id()).cloned() else {
                continue;
            };
            let mut mapping = FxHashMap::default();
            sheet.visit_dependencies(&mut |id| {
                if let Ok(block) = id.try_typed::<StyleBlock>()
                    && let Some(handle) = blocks.get_strong_handle(block)
                {
                    mapping.insert(block, handle);
                }
            });
            builder.embed_style_sheet(sheet, &mapping, None);
        }

        let built =
            builder.build(&types.read(), &properties, StyleAssetLoader::from_asset_server(&server));
        let composed = match built {
            Ok(composed) => sheets.add(composed),
            Err(refused) => {
                bevy_log::error!("a document's stylesheets could not be put together: {refused}");
                continue;
            }
        };

        commands.entity(root).insert(Styled::StyleSheet(composed.clone()));
        if style.mirrored != rtl {
            let state =
                with_state(state.copied().unwrap_or_default(), StateClasses::RIGHT_TO_LEFT, rtl);
            commands.entity(root).insert((state, class_list(classes, state)));
            commands.queue(move |world: &mut World| inline_again(world, root));
        }
        style.composed = Some(composed);
        style.made_of = ids;
        style.mirrored = rtl;
        style.insets = insets;
    }
}

/// What the safe area's variables are called before their side, as a web page's `env()` names
/// them: `--safe-area-inset-top`, flair keeping a variable's name without its dashes.
pub(crate) const SAFE_AREA_VARIABLE: &str = "safe-area-inset-";

/// Each side of a safe area by the name its variable ends in, as CSS orders sides.
fn safe_sides(safe: crate::display::SafeArea) -> [(&'static str, f32); 4] {
    [("top", safe.top), ("right", safe.right), ("bottom", safe.bottom), ("left", safe.left)]
}

/// Reads the sheet at `path` again, and its right-to-left twin and its sounds where they were read,
/// and restyles every document styled by either once it is read: what the editor does as a sheet
/// is saved.
pub(crate) fn reload(world: &World, path: &str) {
    let server = world.resource::<AssetServer>();
    server.reload(crate::packages::to_bevy(path));
    for other in [super::logical::right_to_left_path(path), super::sound::named(path)] {
        let other = crate::packages::to_bevy(&other);
        if server.get_handle_untyped(&other).is_some() {
            server.reload(other);
        }
    }
}

/// Whether `component` is [`UiStyleSheets`].
pub(crate) fn is_style_sheets(world: &World, component: ComponentId) -> bool {
    crate::component::is_component::<UiStyleSheets>(world, component)
}

/// A sheet as a document and the project's settings name it: the file, by its path and the identity
/// the asset index knows it by.
pub(crate) fn sheet_written(registry: &AssetRegistry, path: &str) -> serde_json::Value {
    match registry.asset_index().id_of(path) {
        Some(id) => serde_json::json!({ "css": path, "guid": id.text() }),
        None => serde_json::json!({ "css": path }),
    }
}

/// The path of the sheet `value` names, as [`sheet_written`] writes one: found by its identity
/// where the asset index knows it, and by its path where it does not.
///
/// # Errors
///
/// What `invalid` makes of why `value` names no sheet that way.
pub(crate) fn sheet_named(
    registry: &AssetRegistry,
    value: &serde_json::Value,
    invalid: &dyn Fn(&str) -> AbyssError,
) -> AbyssResult<String> {
    let named = value.as_object().ok_or_else(|| invalid("is not a file"))?;
    let known = named
        .get("guid")
        .and_then(serde_json::Value::as_str)
        .and_then(crate::asset::index::FileId::parse)
        .and_then(|id| registry.asset_index().path_of(id).map(str::to_owned));
    known
        .or_else(|| named.get("css").and_then(serde_json::Value::as_str).map(str::to_owned))
        .filter(|path| !path.is_empty())
        .ok_or_else(|| invalid("names no file"))
}

/// The sheets a document's top element names, as a document keeps them: a list of files in order,
/// each as [`sheet_written`] writes it, and `null` for none - a list of nothing would read as a
/// list of no numbers. `None` for an entity with no [`UiStyleSheets`].
pub(crate) fn sheets_choice(
    world: &World,
    registry: &AssetRegistry,
    entity: Entity,
) -> Option<String> {
    let sheets = world.get_entity(entity).ok()?.get::<UiStyleSheets>()?;
    let written: Vec<serde_json::Value> =
        sheets.sheets.iter().map(|sheet| sheet_written(registry, sheet)).collect();
    Some(if written.is_empty() {
        "null".to_owned()
    } else {
        serde_json::Value::Array(written).to_string()
    })
}

/// Has a document's top element name the sheets `json` lists, as [`sheets_choice`] writes them:
/// none for `null`.
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`] for JSON listing no sheets that way, and
/// [`AbyssError::EntityNotFound`] for an entity that is gone.
pub(crate) fn choose_sheets(
    world: &mut World,
    registry: &AssetRegistry,
    entity: Entity,
    json: &str,
) -> AbyssResult<()> {
    let invalid = |why: &str| AbyssError::InvalidChoice(format!("a stylesheet {why}: {json}"));
    let value: serde_json::Value =
        serde_json::from_str(json).map_err(|_| invalid("list is not JSON"))?;
    let listed = match &value {
        serde_json::Value::Null => &Vec::new(),
        serde_json::Value::Array(listed) => listed,
        _ => return Err(invalid("list is not a list")),
    };
    let sheets = listed
        .iter()
        .map(|sheet| sheet_named(registry, sheet, &invalid))
        .collect::<AbyssResult<Vec<_>>>()?;

    let mut found =
        world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    match found.get_mut::<UiStyleSheets>() {
        Some(mut held) if held.sheets != sheets => held.sheets = sheets,
        Some(_) => {}
        None => {
            found.insert(UiStyleSheets { sheets });
        }
    }
    Ok(())
}

/// Gives the project a theme: the sheet `json` names, as [`sheet_written`] writes one, or none for
/// `null`.
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`] for JSON naming no sheet that way.
pub(crate) fn choose_theme(
    world: &mut World,
    registry: &AssetRegistry,
    json: &str,
) -> AbyssResult<()> {
    let invalid = |why: &str| AbyssError::InvalidChoice(format!("a theme {why}: {json}"));
    let value: serde_json::Value =
        serde_json::from_str(json).map_err(|_| invalid("is not JSON"))?;
    let theme = match value {
        serde_json::Value::Null => None,
        named => Some(sheet_named(registry, &named, &invalid)?),
    };
    world.insert_resource(UiTheme(theme));
    Ok(())
}

/// Whether two entities name the same sheets, in the same order, or neither names any.
pub(crate) fn same_sheets(world: &World, entity: Entity, other: Entity) -> bool {
    world.get::<UiStyleSheets>(entity) == world.get::<UiStyleSheets>(other)
}

/// What a game's code does with one of an element's classes. `#[repr(u32)]`.
#[repr(u32)]
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum ClassChange {
    /// Asks whether the element has it.
    Has = 0,
    /// Gives it the class, where it has it not.
    Add = 1,
    /// Takes the class away, where it has it.
    Remove = 2,
    /// Gives it the class where it has it not, and takes it away where it has.
    Toggle = 3,
}

impl ClassChange {
    /// The change a number names, or `None`.
    pub fn from_u32(value: u32) -> Option<Self> {
        Some(match value {
            0 => Self::Has,
            1 => Self::Add,
            2 => Self::Remove,
            3 => Self::Toggle,
            _ => return None,
        })
    }
}

/// Adds, takes away or toggles one of an element's classes, or asks after it, and says whether the
/// element has it after: what a game's code does to restyle an element. An element given a class it
/// had none of is given a [`UiClasses`]; one asked after is left as it is, and has a class the
/// engine gives it too ([`StateClasses`]: `rtl`, `touch`, `open`), which code neither adds nor
/// takes away.
///
/// # Errors
///
/// [`AbyssError::InvalidUiClass`] for a name that is no class, and [`AbyssError::EntityNotFound`]
/// for an entity that is gone.
pub fn change_class(
    world: &mut World,
    entity: Entity,
    name: &str,
    change: ClassChange,
) -> AbyssResult<bool> {
    if name.is_empty() || name.contains(char::is_whitespace) {
        return Err(AbyssError::InvalidUiClass(format!(
            "'{name}' is no class: a class is one word"
        )));
    }
    let mut found =
        world.get_entity_mut(entity).map_err(|_| AbyssError::EntityNotFound(entity.to_bits()))?;
    let has = found
        .get::<UiClasses>()
        .is_some_and(|classes| classes.0.split_whitespace().any(|class| class == name));
    let given = found.get::<StateClasses>().is_some_and(|state| {
        StateClasses::NAMES.iter().any(|&(flag, class)| class == name && has_state(*state, flag))
    });
    let wanted = match change {
        ClassChange::Has => return Ok(has || given),
        ClassChange::Add => true,
        ClassChange::Remove => false,
        ClassChange::Toggle => !has,
    };
    if wanted == has {
        return Ok(has);
    }

    // Its other classes as they were, apart by one space.
    match found.get_mut::<UiClasses>() {
        Some(mut classes) => {
            let mut kept: Vec<&str> =
                classes.0.split_whitespace().filter(|class| *class != name).collect();
            if wanted {
                kept.push(name);
            }
            classes.0 = kept.join(" ");
        }
        None => {
            found.insert(UiClasses(name.to_owned()));
        }
    }
    Ok(wanted)
}

/// Writes a transition's end value as it finishes. Flair lets go of a transition in the frame it
/// finishes, before the frame's values are written (bevy_flair_style 0.8.1,
/// `src/systems.rs:637-648`, `:560-584`; `src/components/properties.rs:625-631`), so what moved
/// would be left where the frame before put it - a button's hover color nine-tenths of the way
/// there, for good.
pub(crate) fn finish_transition(
    finished: On<bevy_flair::style::TransitionEvent>,
    mut commands: Commands,
) {
    if finished.event_type != bevy_flair::style::TransitionEventType::Finished {
        return;
    }

    let (entity, id, to) = (finished.entity, finished.property_id, finished.to.clone());
    commands.queue(move |world: &mut World| {
        let (Some(properties), Some(types)) = (
            world.get_resource::<PropertyRegistry>().cloned(),
            world.get_resource::<AppTypeRegistry>().cloned(),
        ) else {
            return;
        };
        let property = &properties[id];
        let types = types.read();
        let Some(reflect) = types
            .get_with_type_path(property.canonical_name().component())
            .and_then(|registration| registration.data::<ReflectComponent>())
        else {
            return;
        };
        let Ok(mut found) = world.get_entity_mut(entity) else {
            return;
        };
        if let Some(mut component) = reflect.reflect_mut(&mut found) {
            let _ = property
                .apply_value(component.as_partial_reflect_mut(), to.value_as_partial_reflect());
        }
    });
}
