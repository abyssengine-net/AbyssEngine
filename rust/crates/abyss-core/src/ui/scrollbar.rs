//! A scrollbar on each element whose overflow scrolls, as a web page draws one: a thin rounded
//! thumb along its far edge while its content is larger than it, dragged to scroll, its track
//! pressed to page. A sheet styles it with CSS's own properties, `scrollbar-color` and
//! `scrollbar-width` ([`UiScrollbar`]).
//!
//! # Drawn over the content
//!
//! Bevy lays out a scrolling element and scrolls it by the wheel (bevy_ui_widgets 0.20.1,
//! `src/scrollarea.rs:25-51`) but draws no bar: its `Scrollbar` widget is separate elements beside
//! the content, which every document would have to hold (`src/scrollbar.rs:47-87`), and only its
//! debug overlay outlines the gutter layout can reserve for one (bevy_ui_render 0.20.1,
//! `src/debug_overlay.rs:276-296`). So the engine draws a bar for every element that scrolls on an
//! axis and whose content is larger than it there: inside its border along the far edge, over its
//! content, with nothing laid out for it, so a document looks as it did, plus a bar where it
//! scrolls. It is handed to Bevy's renderer with the element's own drawing
//! (`src/lib.rs:408-416`), so it is clipped and faded with the element ([`super::opacity`]),
//! above everything in it.
//!
//! Bevy keeps what it drew of an element until one of its components changes, and redraws it then
//! (`src/lib.rs:437-480`): scrolling changes its `ComputedNode`. Whatever else moves a bar (a
//! sheet's new style, a thumb grabbed or released, the element's content laid out again) marks the
//! element's `ComputedNode` changed ([`redraw_bars`]).
//!
//! # Under the pointer
//!
//! A bar is over the element's content, so what the pointer is over there is the content, such as
//! a dropdown's option. Where Bevy's UI backend finds the topmost element inside a scrolling one
//! whose bar the pointer is over, the engine's backend reports the scrolling element as hit, a
//! quarter above the UI's order, so only it receives the press (bevy_ui 0.20.1,
//! `src/picking_backend.rs:242-275`; [`pick_bars`]). Something drawn over the element is topmost
//! there, and keeps the pointer. Dragged, the thumb follows the pointer; a press on the track
//! pages by the element's height toward it.

use bevy_asset::AssetId;
use bevy_camera::Camera;
use bevy_camera::visibility::InheritedVisibility;
use bevy_color::{Alpha, Color, LinearRgba};
use bevy_ecs::entity::EntityHashSet;
use bevy_ecs::message::{MessageCursor, Messages};
use bevy_ecs::prelude::*;
use bevy_flair::core::{ComponentProperties, PropertyValue, ReflectValue};
use bevy_flair::parser::cssparser::{Parser, Token, match_ignore_ascii_case};
use bevy_flair::parser::{CssError, CssErrorCode};
use bevy_math::{Affine2, Rect, Vec2};
use bevy_picking::backend::{HitData, PointerHits};
use bevy_picking::events::{
    PointerCancel, PointerDrag, PointerDragEnd, PointerPress, PointerRelease,
};
use bevy_picking::pointer::{PointerId, PointerLocation};
use bevy_reflect::{Reflect, std_traits::ReflectDefault};
use bevy_ui::{
    CalculatedClip, ComputedNode, ComputedStackIndex, ComputedUiTargetCamera, Node, Overflow,
    OverflowAxis, ResolvedBorderRadius, ScrollPosition, UiGlobalTransform,
};

#[cfg(test)]
mod tests;

/// How thick a bar is where a sheet says `auto`, or nothing, in logical pixels.
const AUTO: f32 = 6.0;
/// Where a sheet says `thin`.
const THIN: f32 = 4.0;
/// How far in from the element's border a bar is drawn, and how far past its track a press still
/// takes hold of it, in logical pixels.
const INSET: f32 = 2.0;
/// The shortest a thumb is drawn, so a long list's stays big enough to take hold of, in logical
/// pixels.
const SHORTEST: f32 = 24.0;
/// How much more opaque a thumb is drawn while it is held.
const HELD: f32 = 1.5;
/// How far above the topmost thing drawn inside the element a bar is drawn: past the text and the
/// inline images Bevy draws of an element above its background (bevy_ui_render 0.20.1,
/// `src/lib.rs:117-130`), short of the next element's shadow.
const ABOVE: f32 = 0.095;
/// How far above the UI's order the engine's backend says a bar is hit: the UI's is a camera's and
/// a half (bevy_ui 0.20.1, `src/picking_backend.rs:268-272`).
const OVER_THE_UI: f32 = 0.25;

/// The error a scrollbar's look the engine cannot read is.
const UNREAD: CssErrorCode = CssErrorCode::new_custom(9103, "scrollbar");

/// How thick a scrollbar is drawn, as CSS's `scrollbar-width` says: `auto`, `thin`, `none` or a
/// length in pixels.
#[derive(Reflect, Clone, Copy, Debug, Default, PartialEq)]
#[reflect(Default, Clone, PartialEq)]
pub enum ScrollbarWidth {
    /// The engine's: 6 pixels.
    #[default]
    Auto,
    /// 4 pixels.
    Thin,
    /// None drawn: the element still scrolls, by the wheel and by focus.
    None,
    /// So many logical pixels.
    Px(f32),
}

impl ScrollbarWidth {
    /// How thick a bar of this width is drawn, in logical pixels.
    pub fn thickness(self) -> f32 {
        match self {
            Self::Auto => AUTO,
            Self::Thin => THIN,
            Self::None => 0.0,
            Self::Px(pixels) => pixels.max(0.0),
        }
    }
}

/// The colors a scrollbar is drawn in, as CSS's `scrollbar-color` says: its thumb's, then its
/// track's.
#[derive(Reflect, Clone, Copy, Debug, PartialEq)]
#[reflect(Default, Clone, PartialEq)]
pub struct ScrollbarColor {
    /// The part that moves: a grey half seen through by default, which shows on a light list and a
    /// dark one.
    pub thumb: Color,
    /// What it moves along: none drawn by default.
    pub track: Color,
}

impl Default for ScrollbarColor {
    fn default() -> Self {
        Self { thumb: Color::srgba(0.5, 0.5, 0.5, 0.6), track: Color::NONE }
    }
}

/// How the scrollbars of an element whose overflow scrolls are drawn. Its CSS names are
/// `scrollbar-color` (`#1b1f2b66 transparent`) and `scrollbar-width` (`thin`, `8px`).
#[derive(Component, ComponentProperties, Reflect, Clone, Copy, Debug, Default, PartialEq)]
#[reflect(Component, Default, Clone)]
#[properties(auto_insert_remove)]
pub struct UiScrollbar {
    /// Its thumb's color and its track's.
    pub color: ScrollbarColor,
    /// How thick it is.
    pub width: ScrollbarWidth,
}

/// A thumb held by the pointer: which way it runs, and how far its element was scrolled that way
/// as it was taken hold of, in logical pixels.
#[derive(Component, Clone, Copy, Debug, PartialEq)]
pub(crate) struct ScrollbarHeld {
    axis: Axis,
    from: f32,
}

/// Which way a bar runs.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(crate) enum Axis {
    /// Down the element's right edge, for its content's height.
    Down,
    /// Across its bottom edge, for its content's width.
    Across,
}

/// One bar of a scrolling element, in the element's physical pixels from its middle, as Bevy places
/// what it draws of one: the track its thumb moves along, and the thumb.
#[derive(Clone, Copy, Debug, PartialEq)]
pub(crate) struct Bar {
    pub(crate) axis: Axis,
    pub(crate) track: Rect,
    pub(crate) thumb: Rect,
}

/// Registers [`UiScrollbar`] with bevy_flair, by its CSS names and how their values are read, the
/// engine's backend that finds a bar under the pointer and what a press and a drag on one do, and
/// what has a bar drawn again.
pub(crate) fn install(app: &mut bevy_app::App) {
    use bevy_flair::core::{
        CssPropertyRegistry, PropertyCanonicalName, PropertyPath, PropertyRegistry,
        RegisterComponentPropertiesExt,
    };

    app.register_type::<ScrollbarColor>();
    app.register_type::<ScrollbarWidth>();
    app.register_type::<UiScrollbar>();
    {
        let registry = app.world().resource::<bevy_ecs::reflect::AppTypeRegistry>().clone();
        let mut registry = registry.write();
        for (type_id, parse) in [
            (std::any::TypeId::of::<ScrollbarColor>(), parse_color as ParseCss),
            (std::any::TypeId::of::<ScrollbarWidth>(), parse_width as ParseCss),
        ] {
            if let Some(registration) = registry.get_mut(type_id)
                && !registration.contains::<bevy_flair::parser::ReflectParseCss>()
            {
                registration.insert(bevy_flair::parser::ReflectParseCss(parse));
            }
        }
    }
    app.register_component_properties::<UiScrollbar>();
    // A rule that says one of the two leaves the other at its default, as on the web.
    for (css, path) in [("scrollbar-color", ".color"), ("scrollbar-width", ".width")] {
        let name = PropertyCanonicalName::new(
            <UiScrollbar as bevy_reflect::TypePath>::type_path(),
            PropertyPath::parse(path),
        );
        app.world_mut()
            .resource_mut::<PropertyRegistry>()
            .set_unset_value(name.clone(), PropertyValue::Initial);
        app.world().resource::<CssPropertyRegistry>().register_property(css, name);
    }

    // After a panel engaged is let go of, which takes the world.
    app.add_systems(
        bevy_app::PreUpdate,
        pick_bars
            .in_set(bevy_picking::PickingSystems::Backend)
            .after(bevy_ui::picking_backend::ui_picking)
            .after(super::panel::let_go),
    );
    app.add_observer(press_bar);
    app.add_observer(drag_thumb);
    app.add_observer(let_go);
    app.add_observer(let_go_unmoved);
    app.add_observer(let_go_on_cancel);
    // After the frame's styles and layout, and after the faded elements are marked, which marks
    // them as this does.
    app.add_systems(bevy_app::Last, redraw_bars.after(super::opacity::find_faded));
}

/// Hands Bevy's renderer the bars of each scrolling element it draws again.
pub(crate) fn install_rendering(app: &mut bevy_app::App) {
    use bevy_render::{ExtractSchedule, RenderApp};
    use bevy_ui_render::RenderUiSystems;

    let Some(render) = app.get_sub_app_mut(RenderApp) else {
        return;
    };
    render.add_systems(
        ExtractSchedule,
        extract_bars
            .after(RenderUiSystems::ExtractChanges)
            .after(RenderUiSystems::ExtractCameraViews)
            .before(super::opacity::fade_extracted),
    );
}

/// How a property's value is read, as bevy_flair calls it.
type ParseCss = fn(&mut Parser) -> Result<PropertyValue, CssError>;

/// A `scrollbar-color`: `auto`, the engine's; or the thumb's color and the track's, the track none
/// where it is left out.
fn parse_color(parser: &mut Parser) -> Result<PropertyValue, CssError> {
    if parser.try_parse(|parser| parser.expect_ident_matching("auto")).is_ok() {
        return Ok(PropertyValue::Value(ReflectValue::new(ScrollbarColor::default())));
    }
    let thumb = bevy_flair::parser::parse_color(parser)?;
    let track = parser.try_parse(bevy_flair::parser::parse_color).unwrap_or(Color::NONE);
    Ok(PropertyValue::Value(ReflectValue::new(ScrollbarColor { thumb, track })))
}

/// A `scrollbar-width`: `auto`, `thin`, `none`, or a length in pixels.
fn parse_width(parser: &mut Parser) -> Result<PropertyValue, CssError> {
    let unread = |what: String| CssError::new_unlocated(UNREAD, what);
    let token =
        parser.next().map_err(|_| unread("a scrollbar-width says how thick".into()))?.clone();
    let width = match token {
        Token::Ident(word) => match_ignore_ascii_case! { word.as_ref(),
            "auto" => ScrollbarWidth::Auto,
            "thin" => ScrollbarWidth::Thin,
            "none" => ScrollbarWidth::None,
            _ => return Err(unread(format!("'{word}' is no scrollbar-width: auto, thin, none or pixels"))),
        },
        Token::Dimension { value, unit, .. } if unit.eq_ignore_ascii_case("px") => {
            ScrollbarWidth::Px(value.max(0.0))
        }
        Token::Number { value: 0.0, .. } => ScrollbarWidth::Px(0.0),
        other => {
            return Err(unread(format!(
                "'{other:?}' is no scrollbar-width: auto, thin, none or pixels"
            )));
        }
    };
    Ok(PropertyValue::Value(ReflectValue::new(width)))
}

/// Whether an element laid out as `overflow` says scrolls either way.
fn scrolls(overflow: Overflow) -> bool {
    overflow.x == OverflowAxis::Scroll || overflow.y == OverflowAxis::Scroll
}

/// How many physical pixels one of `node`'s logical ones is.
fn scale_of(node: &ComputedNode) -> f32 {
    if node.inverse_scale_factor > 0.0 { 1.0 / node.inverse_scale_factor } else { 1.0 }
}

/// The bars of an element laid out as `node`, overflowing as `overflow` says, `thickness` logical
/// pixels thick: one down where it scrolls down and its content is taller than it, one across
/// likewise, each inside its border along the far edge and short of the other's corner. None at a
/// thickness of none.
pub(crate) fn bars(node: &ComputedNode, overflow: Overflow, thickness: f32) -> Vec<Bar> {
    let scale = scale_of(node);
    let thick = thickness * scale;
    let mut found = Vec::new();
    if thick <= 0.0 {
        return found;
    }
    let (inset, shortest) = (INSET * scale, SHORTEST * scale);
    let range = (node.content_size - node.size).max(Vec2::ZERO);
    let down = overflow.y == OverflowAxis::Scroll && range.y >= 1.0;
    let across = overflow.x == OverflowAxis::Scroll && range.x >= 1.0;
    let inside = node.padding_box();
    if down {
        let short = if across { thick + inset } else { 0.0 };
        let track = Rect::new(
            inside.max.x - inset - thick,
            inside.min.y + inset,
            inside.max.x - inset,
            inside.max.y - inset - short,
        );
        let along = thumb_along(
            (track.min.y, track.max.y),
            (node.size.y, node.content_size.y),
            node.scroll_position.y,
            shortest,
        );
        if let Some((start, end)) = along {
            let thumb = Rect::new(track.min.x, start, track.max.x, end);
            found.push(Bar { axis: Axis::Down, track, thumb });
        }
    }
    if across {
        let short = if down { thick + inset } else { 0.0 };
        let track = Rect::new(
            inside.min.x + inset,
            inside.max.y - inset - thick,
            inside.max.x - inset - short,
            inside.max.y - inset,
        );
        let along = thumb_along(
            (track.min.x, track.max.x),
            (node.size.x, node.content_size.x),
            node.scroll_position.x,
            shortest,
        );
        if let Some((start, end)) = along {
            let thumb = Rect::new(start, track.min.y, end, track.max.y);
            found.push(Bar { axis: Axis::Across, track, thumb });
        }
    }
    found
}

/// Where a thumb starts and ends along a track from `track.0` to `track.1`: as long a share of it
/// as is `shown` of the `whole` content, none shorter than `shortest`, as far along as it is
/// `scrolled`. None where the track has no room, or all of the content is shown.
fn thumb_along(
    (start, end): (f32, f32),
    (shown, whole): (f32, f32),
    scrolled: f32,
    shortest: f32,
) -> Option<(f32, f32)> {
    let track = end - start;
    if track <= 0.0 || whole <= shown {
        return None;
    }
    let length = (track * shown / whole).max(shortest).min(track);
    let at = start + (track - length) * (scrolled / (whole - shown)).clamp(0.0, 1.0);
    Some((at, at + length))
}

/// Of `bars`, the one whose track `point` is on, or past it by no more than `reach`, and whether it
/// is on its thumb, along it.
fn bar_at(bars: &[Bar], point: Vec2, reach: f32) -> Option<(Bar, bool)> {
    bars.iter().find(|bar| bar.track.inflate(reach).contains(point)).map(|bar| {
        let on_thumb = match bar.axis {
            Axis::Down => (bar.thumb.min.y..=bar.thumb.max.y).contains(&point.y),
            Axis::Across => (bar.thumb.min.x..=bar.thumb.max.x).contains(&point.x),
        };
        (*bar, on_thumb)
    })
}

/// Where `position`, in the logical pixels of what `camera` draws to, is in what it draws, in its
/// physical pixels, as Bevy's UI backend finds it (bevy_ui 0.20.1,
/// `src/picking_backend.rs:128-139`).
fn drawn_at(camera: &Camera, position: Vec2) -> Vec2 {
    let mut physical = position * camera.target_scaling_factor().unwrap_or(1.0);
    if let Some(viewport) = camera.physical_viewport_rect() {
        physical -= viewport.min.as_vec2();
    }
    physical
}

/// The bar of the element laid out as `node` and placed by `transform` that `physical`, a point of
/// what its camera draws, is on, and whether on its thumb; none where it is clipped away there.
fn bar_under(
    (node, layout, transform, clip, look): (
        &ComputedNode,
        &Node,
        &UiGlobalTransform,
        Option<&CalculatedClip>,
        Option<&UiScrollbar>,
    ),
    physical: Vec2,
) -> Option<(Bar, bool)> {
    if clip.is_some_and(|clip| !clip.contains_point(physical)) {
        return None;
    }
    let thickness = look.copied().unwrap_or_default().width.thickness();
    let shown = bars(node, layout.overflow, thickness);
    let point = transform.try_inverse()?.transform_point2(physical);
    bar_at(&shown, point, INSET * scale_of(node))
}

/// What the engine's backend and a press read of a scrolling element.
pub(crate) type Scrolling<'a> = (
    &'a ComputedNode,
    &'a Node,
    &'a UiGlobalTransform,
    Option<&'a CalculatedClip>,
    Option<&'a UiScrollbar>,
);

/// Says a scrolling element is hit where the topmost element Bevy's UI backend found under a
/// pointer is in it, or is it, and the pointer is over its bar; see the module's notes. Read from
/// the UI's own hits this frame, which are a camera's order and a half.
#[allow(clippy::too_many_arguments, reason = "one parameter for each thing a hit is found from")]
fn pick_bars(
    mut hits: ResMut<Messages<PointerHits>>,
    mut read: Local<MessageCursor<PointerHits>>,
    pointers: Query<(&PointerId, &PointerLocation)>,
    cameras: Query<&Camera>,
    scrolling: Query<Scrolling>,
    visible: Query<&InheritedVisibility>,
    parents: Query<&ChildOf>,
) {
    let mut found = Vec::new();
    for ui in read.read(&hits) {
        if (ui.order - ui.order.floor() - 0.5).abs() > 0.01 {
            continue;
        }
        let Some((top, hit)) = ui.picks.first() else {
            continue;
        };
        let location = pointers
            .iter()
            .find(|(id, _)| **id == ui.pointer)
            .and_then(|(_, location)| location.location());
        let (Some(location), Ok(camera)) = (location, cameras.get(hit.camera)) else {
            continue;
        };
        let physical = drawn_at(camera, location.position);
        let mut at = Some(*top);
        while let Some(entity) = at {
            if let Ok(element) = scrolling.get(entity)
                && scrolls(element.1.overflow)
                && visible.get(entity).is_ok_and(|visible| visible.get())
                && bar_under(element, physical).is_some()
            {
                let picked = vec![(entity, HitData::new(hit.camera, 0.0, None, None))];
                found.push(PointerHits::new(ui.pointer, picked, ui.order + OVER_THE_UI));
                break;
            }
            at = parents.get(entity).ok().map(ChildOf::parent);
        }
    }
    for hit in found {
        hits.write(hit);
    }
}

/// The bar of the scrolling element `entity` the pointer at `position` is on, as a press or a drag
/// on it says, and whether on its thumb.
pub(crate) fn bar_pressed(
    entity: Entity,
    position: Vec2,
    camera: Entity,
    scrolling: &Query<Scrolling>,
    cameras: &Query<&Camera>,
) -> Option<(Bar, bool)> {
    let element = scrolling.get(entity).ok()?;
    let physical = drawn_at(cameras.get(camera).ok()?, position);
    bar_under(element, physical)
}

/// How far `node` scrolls each way, in logical pixels.
pub(crate) fn range_of(node: &ComputedNode) -> Vec2 {
    (node.content_size - node.size).max(Vec2::ZERO) * node.inverse_scale_factor
}

/// A press on a bar's thumb takes hold of it, to be dragged; one on its track pages its element by
/// its height, or width, toward the pointer. Neither is heard by what is under the bar.
///
/// The thumb is taken hold of as it is pressed, not as a drag starts: Bevy starts a drag at the
/// first move, saying where the pointer is after it, which may be past the thumb
/// (bevy_picking 0.20.1, `src/events.rs:1174-1190`), and measures the drag from the press
/// (`:1228`).
fn press_bar(
    mut press: On<PointerPress>,
    scrolling: Query<Scrolling>,
    cameras: Query<&Camera>,
    mut positions: Query<&mut ScrollPosition>,
    mut commands: Commands,
) {
    if press.entity != press.original_event_target() {
        return;
    }
    let pressed =
        bar_pressed(press.entity, press.pointer.position, press.hit.camera, &scrolling, &cameras);
    let Some((bar, on_thumb)) = pressed else {
        return;
    };
    press.propagate(false);
    if on_thumb {
        let scrolled = positions.get(press.entity).map_or(Vec2::ZERO, |position| position.0);
        let from = match bar.axis {
            Axis::Down => scrolled.y,
            Axis::Across => scrolled.x,
        };
        commands.entity(press.entity).insert(ScrollbarHeld { axis: bar.axis, from });
        return;
    }
    let (Ok((node, _, transform, ..)), Ok(camera)) =
        (scrolling.get(press.entity), cameras.get(press.hit.camera))
    else {
        return;
    };
    let Some(point) = transform
        .try_inverse()
        .map(|inverse| inverse.transform_point2(drawn_at(camera, press.pointer.position)))
    else {
        return;
    };
    let (Ok(mut position), range) = (positions.get_mut(press.entity), range_of(node)) else {
        return;
    };
    let page = node.size * node.inverse_scale_factor;
    match bar.axis {
        Axis::Down => {
            let toward = if point.y < bar.thumb.min.y { -page.y } else { page.y };
            position.y = (position.y + toward).clamp(0.0, range.y);
        }
        Axis::Across => {
            let toward = if point.x < bar.thumb.min.x { -page.x } else { page.x };
            position.x = (position.x + toward).clamp(0.0, range.x);
        }
    }
}

/// What a drag reads of an element whose thumb is held, and what it scrolls.
type Held<'a> = (
    &'a ScrollbarHeld,
    &'a ComputedNode,
    &'a Node,
    &'a ComputedUiTargetCamera,
    Option<&'a UiScrollbar>,
    &'a mut ScrollPosition,
);

/// A held thumb follows the pointer: its element scrolled by as much of its content as the pointer
/// has moved of the room its thumb has to move in.
fn drag_thumb(mut drag: On<PointerDrag>, mut held: Query<Held>, cameras: Query<&Camera>) {
    let Ok((hold, node, layout, target, look, mut position)) = held.get_mut(drag.entity) else {
        return;
    };
    drag.propagate(false);
    let thickness = look.copied().unwrap_or_default().width.thickness();
    let Some(bar) =
        bars(node, layout.overflow, thickness).into_iter().find(|bar| bar.axis == hold.axis)
    else {
        return;
    };
    let scale = target
        .get()
        .and_then(|camera| cameras.get(camera).ok())
        .and_then(Camera::target_scaling_factor)
        .unwrap_or(1.0);
    let moved = drag.distance * scale;
    let range = range_of(node);
    let room = |track: f32, thumb: f32| (track - thumb).max(1.0);
    match hold.axis {
        Axis::Down => {
            let room = room(bar.track.height(), bar.thumb.height());
            let by =
                moved.y * (node.content_size.y - node.size.y) / room * node.inverse_scale_factor;
            position.y = (hold.from + by).clamp(0.0, range.y);
        }
        Axis::Across => {
            let room = room(bar.track.width(), bar.thumb.width());
            let by =
                moved.x * (node.content_size.x - node.size.x) / room * node.inverse_scale_factor;
            position.x = (hold.from + by).clamp(0.0, range.x);
        }
    }
}

/// A drag let go of lets go of the thumb.
fn let_go(
    mut end: On<PointerDragEnd>,
    held: Query<(), With<ScrollbarHeld>>,
    mut commands: Commands,
) {
    if held.contains(end.entity) {
        end.propagate(false);
        commands.entity(end.entity).remove::<ScrollbarHeld>();
    }
}

/// A thumb pressed and let go of where it is, with no drag, is let go of.
fn let_go_unmoved(
    release: On<PointerRelease>,
    held: Query<(), With<ScrollbarHeld>>,
    mut commands: Commands,
) {
    if held.contains(release.entity) {
        commands.entity(release.entity).remove::<ScrollbarHeld>();
    }
}

/// A pointer gone lets go of the thumb it held.
fn let_go_on_cancel(
    cancel: On<PointerCancel>,
    held: Query<(), With<ScrollbarHeld>>,
    mut commands: Commands,
) {
    if held.contains(cancel.entity) {
        commands.entity(cancel.entity).remove::<ScrollbarHeld>();
    }
}

/// An element restyled, or its thumb just taken hold of.
type Restyled = Or<(Changed<UiScrollbar>, Added<ScrollbarHeld>)>;

/// Marks each scrolling element whose bars move other than by scrolling changed, by its
/// `ComputedNode`, which Bevy's renderer watches: restyled, its thumb taken hold of or let go, or
/// something in it stacked again, which the bar is drawn above. See the module's notes.
#[allow(clippy::too_many_arguments, reason = "one parameter for each thing that moves a bar")]
pub(crate) fn redraw_bars(
    restyled: Query<Entity, Restyled>,
    mut unstyled: RemovedComponents<UiScrollbar>,
    mut let_go: RemovedComponents<ScrollbarHeld>,
    restacked: Query<Entity, Changed<ComputedStackIndex>>,
    parents: Query<&ChildOf>,
    layouts: Query<&Node>,
    mut nodes: Query<&mut ComputedNode>,
) {
    let mut marked: EntityHashSet = restyled.iter().collect();
    marked.extend(unstyled.read());
    marked.extend(let_go.read());
    for entity in &restacked {
        for above in parents.iter_ancestors(entity) {
            if layouts.get(above).is_ok_and(|layout| scrolls(layout.overflow)) {
                marked.insert(above);
            }
        }
    }
    for entity in marked {
        if let Ok(mut node) = nodes.get_mut(entity) {
            node.set_changed();
        }
    }
}

/// What is drawn of `bars` looking as `look` says: each track that has a color, then each thumb, a
/// held one more opaque. In the element's physical pixels from its middle, with their colors.
pub(crate) fn shapes(bars: &[Bar], look: UiScrollbar, held: bool) -> Vec<(Rect, LinearRgba)> {
    let track = look.color.track.to_linear();
    let mut thumb = look.color.thumb.to_linear();
    if held {
        thumb.set_alpha((thumb.alpha() * HELD).min(1.0));
    }
    let tracks = bars.iter().filter(|_| track.alpha() > 0.0).map(|bar| (bar.track, track));
    let thumbs = bars.iter().map(|bar| (bar.thumb, thumb));
    tracks.chain(thumbs).collect()
}

/// The highest stack index of `entity` and everything in it: what the bar is drawn above.
fn topmost(
    entity: Entity,
    own: u32,
    children: &Query<&Children>,
    stacks: &Query<&ComputedStackIndex>,
) -> u32 {
    let mut most = own;
    let mut next = vec![entity];
    while let Some(at) = next.pop() {
        if let Ok(under) = children.get(at) {
            for child in under.iter() {
                if let Ok(stacked) = stacks.get(child) {
                    most = most.max(stacked.0);
                }
                next.push(child);
            }
        }
    }
    most
}

/// What Bevy's renderer is handed of each scrolling element it draws again: its bars, with the
/// element's clip and camera, above everything in it. See the module's notes.
#[allow(clippy::type_complexity, reason = "the query is what Bevy's own extraction reads")]
fn extract_bars(
    mut commands: Commands,
    mut extracted: ResMut<bevy_ui_render::ExtractedUiNodes>,
    elements: bevy_render::Extract<
        Query<(
            &ComputedNode,
            &Node,
            &ComputedStackIndex,
            &UiGlobalTransform,
            &InheritedVisibility,
            Option<&CalculatedClip>,
            &ComputedUiTargetCamera,
            Option<&UiScrollbar>,
            Has<ScrollbarHeld>,
        )>,
    >,
    children: bevy_render::Extract<Query<&Children>>,
    stacks: bevy_render::Extract<Query<&ComputedStackIndex>>,
    camera_map: bevy_render::Extract<bevy_ui_render::UiCameraMap>,
) {
    let mut cameras = camera_map.get_mapper();
    let changed: Vec<_> = extracted.changed.iter().copied().collect();
    for main in changed {
        let Ok((node, layout, stack, transform, visible, clip, target, look, held)) =
            elements.get(main.id())
        else {
            continue;
        };
        if !visible.get() || !scrolls(layout.overflow) {
            continue;
        }
        let look = look.copied().unwrap_or_default();
        let drawn = shapes(&bars(node, layout.overflow, look.width.thickness()), look, held);
        if drawn.is_empty() {
            continue;
        }
        let Some(camera) = cameras.map(target) else {
            continue;
        };
        let z_order = topmost(main.id(), stack.0, &children, &stacks) as f32 + ABOVE;
        let affine = transform.affine();
        let group =
            &mut extracted.uinodes.entry(main).or_insert_with(|| (camera, Default::default())).1;
        for (rect, color) in drawn {
            let radius = Vec2::splat(rect.size().min_element() / 2.0);
            group.insert(
                commands.spawn_empty().id(),
                bevy_ui_render::ExtractedUiNode {
                    z_order,
                    image: AssetId::default(),
                    clip: clip.cloned(),
                    transform: affine * Affine2::from_translation(rect.center()),
                    item: bevy_ui_render::ExtractedUiItem::Node {
                        color,
                        rect: Rect { min: Vec2::ZERO, max: rect.size() },
                        atlas_scaling: None,
                        flip_x: false,
                        flip_y: false,
                        border_radius: ResolvedBorderRadius {
                            top_left: radius,
                            top_right: radius,
                            bottom_right: radius,
                            bottom_left: radius,
                        },
                        border: bevy_ui::prelude::BorderRect::ZERO,
                        node_type: bevy_ui_render::NodeType::Rect,
                    },
                },
            );
        }
    }
}
