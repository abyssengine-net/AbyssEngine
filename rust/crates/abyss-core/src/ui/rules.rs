//! What a document's stylesheets set on an element: each field a rule sets, with the rule that
//! sets it (its sheet, its selector and the line it begins on) and the value it gives, for the
//! editor's Inspector to mark.
//!
//! # From flair, then from the sheet's text
//!
//! bevy_flair keeps, for each element it styles, the rule blocks that match it in the order they
//! apply (`StyleActiveBlocks`; bevy_flair_style 0.8.1, `src/components.rs:37-53`), and what a
//! block sets is read by resolving it alone (`src/style_block.rs:116-161`): the last block
//! setting a property is what sets it. A block read from a sheet file is an asset labeled with
//! its index among the file's blocks, `ui/theme.css#[3]` (`src/builder.rs:681-695`), and flair
//! keeps neither its selector nor where it was written (bevy_flair_css_parser 0.8.1,
//! `src/parser.rs:396-401`).
//!
//! So the file is read again here, with the CSS parser flair uses, and its blocks counted as
//! flair counts them: a rule's own declarations are a block, a rule nested in it a block of its
//! own, and the declarations after that another (`src/internal_loader.rs:122-171`); a rule whose
//! selector flair rejects, none; `@media` and `@layer`, the rules in them; and a block that sets
//! nothing flair knows is dropped (bevy_flair_style 0.8.1, `src/builder.rs:590-600`). A rule
//! found this way is named only where it declares the property: one counted otherwise names only
//! its sheet, never another rule.
//!
//! What has no file (the element's own values, kept beneath every rule; `super::style`) is no
//! rule, and is left out.

use std::collections::HashMap;
use std::sync::Arc;

use bevy_asset::{AssetId, AssetServer, Assets};
use bevy_color::{Color, Srgba};
use bevy_ecs::component::ComponentId;
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::prelude::*;
use bevy_ecs::reflect::AppTypeRegistry;
use bevy_flair::core::{
    ComponentPropertyId, CssPropertyRegistry, CssResolveResult, PropertyRegistry, PropertyValue,
};
use bevy_flair::parser::cssparser::{
    AtRuleParser, BasicParseErrorKind, CowRcStr, DeclarationParser, ParseError, Parser,
    ParserInput, ParserState, QualifiedRuleParser, RuleBodyItemParser, RuleBodyParser,
    StyleSheetParser,
};
use bevy_flair::style::components::{StyleActiveBlocks, StyleVars};
use bevy_flair::style::css_selector::CssSelector;
use bevy_flair::style::{StyleBlock, StyleResolver, ToCss, VarResolver, VarTokens};
use bevy_reflect::{PartialReflect, ReflectRef};

use super::sheet::kebab;

/// A field of an element a stylesheet's rule sets, and the rule.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Ruled {
    /// The component the field is in.
    pub component: ComponentId,
    /// The component's name, as the inspector names it.
    pub name: String,
    /// Where the field is in it, as the inspector's rows name it: `width`, `0`, `padding.left`.
    pub path: String,
    /// The property as CSS names it: `width`, `background-color`.
    pub css: String,
    /// What the rule gives it, as CSS would write it: `14px`, `#ffd877`, `center`.
    pub value: String,
    /// The sheet the rule is in, by its path under the assets.
    pub sheet: String,
    /// The rule's selector as the sheet writes it; none where its text says otherwise.
    pub selector: Option<String>,
    /// The line the rule begins on, from one; zero where its selector is not known.
    pub line: u32,
    /// Whether the element sets the field over the rule ([`super::UiInline`]), so its own value is
    /// what is drawn.
    pub overridden: bool,
}

/// Each field of `element` a stylesheet's rule sets, with the rule that sets it, in the order of
/// flair's properties; nothing for an element flair does not style. `text_of` gives a sheet's text
/// by its path under the assets.
pub fn of(world: &World, element: Entity, text_of: &dyn Fn(&str) -> Option<String>) -> Vec<Ruled> {
    let (Some(active), Some(blocks), Some(server), Some(properties), Some(css), Some(types)) = (
        world.get::<StyleActiveBlocks>(element),
        world.get_resource::<Assets<StyleBlock>>(),
        world.get_resource::<AssetServer>(),
        world.get_resource::<PropertyRegistry>(),
        world.get_resource::<CssPropertyRegistry>(),
        world.get_resource::<AppTypeRegistry>(),
    ) else {
        return Vec::new();
    };
    let vars = Vars { world, element };

    // The last block of a file's setting a property is the rule that sets it; one of no file's
    // after it - the element's inline style, the last flair applies - sets it over that rule.
    let mut setting = properties.create_property_map(None::<(AssetId<StyleBlock>, PropertyValue)>);
    let mut over = properties.create_property_map(false);
    for block in active {
        // Resolved alone, so a block flair no longer holds is passed over rather than unwrapped
        // (`src/style_block.rs:139-145`).
        if blocks.get(block).is_none() {
            continue;
        }
        let filed = placed(server, block).is_some();
        let mut values = properties.create_property_map(PropertyValue::None);
        let mut from = properties.create_property_map(None);
        StyleResolver::new(blocks, [block]).resolve_property_values(
            properties,
            &vars,
            &mut values,
            &mut from,
        );
        for (id, value) in &values {
            if matches!(value, PropertyValue::None) {
                continue;
            }
            if filed {
                setting[id] = Some((block, value.clone()));
                over[id] = false;
            } else if setting[id].is_some() {
                over[id] = true;
            }
        }
    }

    let types = types.read();
    let known = |name: &str, value: &str| knows(css, properties, &types, name, value);
    let mut scanned: HashMap<String, Vec<Scanned>> = HashMap::new();
    let mut ruled = Vec::new();
    for (id, set) in &setting {
        let Some((block, value)) = set else {
            continue;
        };
        let Some((sheet, index)) = placed(server, *block) else {
            continue;
        };
        let canonical = properties[id].canonical_name();
        let type_path = canonical.component();
        let Some(component) = types
            .get_with_type_path(type_path)
            .and_then(|registration| world.components().get_id(registration.type_id()))
        else {
            continue;
        };
        let field = canonical.path().to_string();
        let blocks = scanned
            .entry(sheet.clone())
            .or_insert_with(|| text_of(&sheet).map(|text| scan(&text, &known)).unwrap_or_default());
        let rule = blocks
            .get(index)
            .filter(|found| found.declared.iter().any(|name| declares(css, properties, name, id)));
        ruled.push(Ruled {
            component,
            name: type_path.rsplit("::").next().unwrap_or(type_path).to_owned(),
            path: field.strip_prefix('.').unwrap_or(&field).to_owned(),
            css: css
                .get_css_name_by_property_ref(canonical.clone())
                .map(|name| name.to_string())
                .unwrap_or_default(),
            value: written(value),
            sheet: super::logical::sheet_path(&sheet),
            selector: rule.map(|rule| rule.selector.clone()),
            line: rule.map_or(0, |rule| rule.line),
            overridden: over[id],
        });
    }
    ruled
}

/// The rules applying to elements on the canvas, each by its sheet and the line it begins on, with
/// the elements it applies to.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Matched {
    /// The sheet the rule is in, by its path under the assets.
    pub sheet: String,
    /// The line the rule begins on, from one.
    pub line: u32,
    /// The elements it applies to, as they were given, in the order of their bits.
    pub elements: Vec<Entity>,
}

/// Every rule applying to each of `elements` - a pair each, what it is told as and the element
/// flair styles - as flair applies it now: its states, held or not, and the screen it is laid out
/// for as they are. Ordered by sheet and line. A rule that sets nothing applies to nothing, as
/// flair keeps no block of it. `text_of` gives a sheet's text by its path under the assets.
pub fn matched(
    world: &World,
    elements: &[(Entity, Entity)],
    text_of: &dyn Fn(&str) -> Option<String>,
) -> Vec<Matched> {
    let (Some(server), Some(properties), Some(css), Some(types)) = (
        world.get_resource::<AssetServer>(),
        world.get_resource::<PropertyRegistry>(),
        world.get_resource::<CssPropertyRegistry>(),
        world.get_resource::<AppTypeRegistry>(),
    ) else {
        return Vec::new();
    };
    let types = types.read();
    let known = |name: &str, value: &str| knows(css, properties, &types, name, value);
    let mut scanned: HashMap<String, Vec<Scanned>> = HashMap::new();
    let mut found: Vec<Matched> = Vec::new();
    for &(told, styled) in elements {
        let Some(active) = world.get::<StyleActiveBlocks>(styled) else {
            continue;
        };
        for block in active {
            let Some((sheet, index)) = placed(server, block) else {
                continue;
            };
            let blocks = scanned.entry(sheet.clone()).or_insert_with(|| {
                text_of(&sheet).map(|text| scan(&text, &known)).unwrap_or_default()
            });
            let Some(line) = blocks.get(index).map(|block| block.line) else {
                continue;
            };
            let sheet = super::logical::sheet_path(&sheet);
            match found.iter_mut().find(|each| each.sheet == sheet && each.line == line) {
                Some(each) if !each.elements.contains(&told) => each.elements.push(told),
                Some(_) => {}
                None => found.push(Matched { sheet, line, elements: vec![told] }),
            }
        }
    }
    for each in &mut found {
        each.elements.sort_by_key(|element| element.to_bits());
    }
    found.sort_by(|a, b| (&a.sheet, a.line).cmp(&(&b.sheet, b.line)));
    found
}

/// What a selector can name an element by: its kind, its name and its classes, as flair keeps them
/// for its own selectors (bevy_flair_style 0.8.1, `src/components.rs:170-229`).
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct Named {
    /// Its kind, `button` or `text`; none for an element of no kind flair names.
    pub kind: Option<String>,
    /// Its name, which `#` selects; none where it has none.
    pub name: Option<String>,
    /// Its classes, in the order it has them.
    pub classes: Vec<String>,
}

/// What a selector can name `element` by; none for an element flair does not style.
pub fn named(world: &World, element: Entity) -> Option<Named> {
    let data = world.get::<bevy_flair::style::components::StyleData>(element)?;
    Some(Named {
        kind: data.get_type_name().map(str::to_owned),
        name: data.get_id().map(str::to_owned),
        classes: data.active_classes().iter().map(|class| class.to_string()).collect(),
    })
}

/// What an element is named by as the editor reads it: a JSON object of its kind, its name and its
/// classes, or `null`.
pub fn named_json(named: Option<&Named>) -> String {
    named
        .map_or(serde_json::Value::Null, |named| {
            serde_json::json!({ "kind": named.kind, "name": named.name, "classes": named.classes })
        })
        .to_string()
}

/// The rules as the editor reads them: a JSON array of objects, each the sheet, the line and the
/// elements' bits.
pub fn matched_json(found: &[Matched]) -> String {
    serde_json::Value::Array(
        found
            .iter()
            .map(|each| {
                let elements: Vec<u64> =
                    each.elements.iter().map(|element| element.to_bits()).collect();
                serde_json::json!({ "sheet": each.sheet, "line": each.line, "elements": elements })
            })
            .collect(),
    )
    .to_string()
}

/// The fields as the editor reads them: a JSON array of objects, each the component's number and
/// its name, the field's path, the property's CSS name, the value, the sheet, the selector or null,
/// the line, and whether the element sets it over the rule.
pub fn json(ruled: &[Ruled]) -> String {
    serde_json::Value::Array(
        ruled
            .iter()
            .map(|each| {
                serde_json::json!({
                    "component": each.component.index(),
                    "name": each.name,
                    "path": each.path,
                    "css": each.css,
                    "value": each.value,
                    "sheet": each.sheet,
                    "selector": each.selector,
                    "line": each.line,
                    "overridden": each.overridden,
                })
            })
            .collect(),
    )
    .to_string()
}

/// Where flair read a block from: the sheet, by its path as the engine names it - under the assets,
/// or a package's after its id - and its place among the sheet's blocks, from the label flair gives
/// it, `ui/theme.css#[3]` (bevy_flair_style 0.8.1, `src/builder.rs:681-695`). None for a block of
/// no file's, or of a sheet it imports.
fn placed(server: &AssetServer, block: AssetId<StyleBlock>) -> Option<(String, usize)> {
    let path = server.get_path(block)?;
    let index = path
        .label()
        .and_then(|label| label.strip_prefix('[')?.strip_suffix(']')?.parse::<usize>().ok())?;
    Some((crate::packages::from_bevy(&path), index))
}

/// Whether flair keeps a declaration of `name` given `value`: a property or a shorthand of them, a
/// variable, or how a transition or an animation runs; a property's value read by its own reader
/// where it has one and holds no variable. One with a variable given a fallback flair 0.8.1 does
/// not keep at all (bevy_flair_css_parser 0.8.1, `src/vars.rs:6-22`), nor the block it is alone in.
pub(crate) fn knows(
    css: &CssPropertyRegistry,
    properties: &PropertyRegistry,
    types: &bevy_reflect::TypeRegistry,
    name: &str,
    value: &str,
) -> bool {
    if super::sheet::falls_back(value) {
        return false;
    }
    if name.starts_with("--") || name.starts_with("transition") || name.starts_with("animation") {
        return true;
    }
    match css.resolve(name, properties) {
        Ok(CssResolveResult::Property(id)) => {
            value.contains("var(")
                || super::sheet::read_typed(types, properties[id].value_type_id(), value)
                    .is_none_or(|read| read.is_ok())
        }
        Ok(CssResolveResult::Shorthand(_)) => true,
        Err(_) => false,
    }
}

/// Whether a declaration of `name` sets the property `id`: is it, or a shorthand of it.
fn declares(
    css: &CssPropertyRegistry,
    properties: &PropertyRegistry,
    name: &str,
    id: ComponentPropertyId,
) -> bool {
    match css.resolve(name, properties) {
        Ok(CssResolveResult::Property(property)) => property == id,
        Ok(CssResolveResult::Shorthand(set)) => set.contains(&id),
        Err(_) => false,
    }
}

/// A value as CSS would write it: a length in its unit, a color in hex, a keyword in lower case
/// with its words joined by hyphens, and each of Bevy's interface and text types as a sheet writes
/// it (`written_bevy`); anything else as Rust writes it.
pub(crate) fn written(value: &PropertyValue) -> String {
    match value {
        PropertyValue::Value(value) => written_reflect(value.value_as_partial_reflect()),
        PropertyValue::Inherit => "inherit".to_owned(),
        PropertyValue::Initial => "initial".to_owned(),
        PropertyValue::Unset => "unset".to_owned(),
        PropertyValue::None => String::new(),
    }
}

pub(crate) fn written_reflect(value: &dyn PartialReflect) -> String {
    if let Some(length) = value.try_downcast_ref::<bevy_ui::Val>() {
        return length.to_css_string();
    }
    if let Some(number) = value.try_downcast_ref::<f32>() {
        return number.to_css_string();
    }
    if let Some(color) = value.try_downcast_ref::<Color>() {
        return Srgba::from(*color).to_hex().to_lowercase();
    }
    // A scrollbar's thumb's color, then its track's, one not drawn as CSS says it
    // (`super::scrollbar`).
    if let Some(colors) = value.try_downcast_ref::<super::scrollbar::ScrollbarColor>() {
        let written = |color: Color| {
            let srgba = Srgba::from(color);
            if srgba.alpha <= 0.0 {
                "transparent".to_owned()
            } else {
                srgba.to_hex().to_lowercase()
            }
        };
        return format!("{} {}", written(colors.thumb), written(colors.track));
    }
    // A corner's radius across, and down where it is another: `6px`, `6px 4px` (bevy_ui 0.20.1,
    // `src/geometry.rs:1282-1287`, its `y` `Auto` where it is `x`).
    if let Some(corner) = value.try_downcast_ref::<bevy_ui::CornerRadius>() {
        return if corner.y == bevy_ui::Val::Auto || corner.y == corner.x {
            corner.x.to_css_string()
        } else {
            format!("{} {}", corner.x.to_css_string(), corner.y.to_css_string())
        };
    }
    if let Some(written) = written_bevy(value) {
        return written;
    }
    // A sound, as a sheet writes one (`super::sound`): `none`, `tap`, `url("ui/tap.ogg")`.
    if let Some(sound) = value.try_downcast_ref::<super::sound::UiSound>() {
        return sound.to_string();
    }
    match value.reflect_ref() {
        // A size in a unit of the variant's name - `Px(20.0)` as `20px`, `Rem(1.5)` as `1.5rem` -
        // and a multiple of the font's size as the number alone.
        ReflectRef::Enum(variant) if variant.field_len() == 1 => {
            let field = variant.field_at(0);
            match field.and_then(|field| field.try_downcast_ref::<f32>()) {
                Some(number) if variant.variant_name() == "RelativeToFont" => {
                    number.to_css_string()
                }
                Some(number) => {
                    format!("{}{}", number.to_css_string(), variant.variant_name().to_lowercase())
                }
                // A keyword held by a variant of a kind, its word alone: a generic font family,
                // `FontSource::Generic(SansSerif)`, as `sans-serif` (bevy_text 0.20.1,
                // `src/text.rs:293-303`).
                None => match field.map(PartialReflect::reflect_ref) {
                    Some(ReflectRef::Enum(inner)) if inner.field_len() == 0 => {
                        kebab(inner.variant_name())
                    }
                    _ => format!("{value:?}"),
                },
            }
        }
        ReflectRef::Enum(variant) if variant.field_len() == 0 => kebab(variant.variant_name()),
        _ => format!("{value:?}"),
    }
}

/// A file's path as a sheet anywhere reads it: from the asset root, after a slash, and with `/`
/// between its folders, as bevy_flair reads a path relative to the sheet but one starting with a
/// slash (bevy_flair_style 0.9.0, `src/placeholder.rs:36-40`; bevy_asset 0.20.1,
/// `src/path.rs:363-367`); a package's as it is, by its source.
fn from_root(path: &bevy_asset::AssetPath) -> String {
    let written = path.to_string().replace('\\', "/");
    if written.contains("://") { written } else { format!("/{written}") }
}

/// A point of an element's box as a `transform-origin` names it: a side's word where it is on one
/// or in the middle, a length from the left or the top, `center` for the middle both ways
/// (`super::origin`).
fn written_origin(origin: &bevy_ui::UiPosition) -> String {
    let side = |anchor: f32, offset: bevy_ui::Val, [first, middle, last]: [&str; 3]| {
        let word = if anchor < 0.0 {
            first
        } else if anchor > 0.0 {
            last
        } else {
            middle
        };
        match offset {
            bevy_ui::Val::Px(0.0) => word.to_owned(),
            length if anchor < 0.0 => length.to_css_string(),
            length => format!("{word} {}", length.to_css_string()),
        }
    };
    let across = side(origin.anchor.x, origin.x, ["left", "center", "right"]);
    let down = side(origin.anchor.y, origin.y, ["top", "center", "bottom"]);
    if across == "center" && down == "center" { across } else { format!("{across} {down}") }
}

/// Bevy's interface and text types as a sheet writes them, where flair reads them so - `0 0`,
/// `0deg`, `padding-box 0`, `400`, `normal`, `2 / span 3` - and as CSS says them where it does not:
/// `none` for no shadow, gradient, image or tracks, `auto` for a grid item placed by the grid, the
/// font compiled into the engine by its name. None for any other.
fn written_bevy(value: &dyn PartialReflect) -> Option<String> {
    use bevy_math::{Rot2, Vec2};
    use bevy_text::{FontFeatures, FontSource, FontVariations, FontWeight, FontWidth};
    use bevy_ui::widget::TextShadow;
    use bevy_ui::{
        BackgroundGradient, BorderGradient, BoxShadow, GridPlacement, GridTrack,
        OverflowClipMargin, RepeatedGridTrack, Val2, ZIndex,
    };
    let pair = |x: String, y: String| if x == y { x } else { format!("{x} {y}") };
    if let Some(ZIndex(order)) = value.try_downcast_ref::<ZIndex>() {
        return Some(order.to_string());
    }
    if let Some(at) = value.try_downcast_ref::<Val2>() {
        return Some(pair(at.x.to_css_string(), at.y.to_css_string()));
    }
    if let Some(origin) = value.try_downcast_ref::<bevy_ui::UiPosition>() {
        return Some(written_origin(origin));
    }
    if let Some(scale) = value.try_downcast_ref::<Vec2>() {
        return Some(pair(scale.x.to_css_string(), scale.y.to_css_string()));
    }
    if let Some(turn) = value.try_downcast_ref::<Rot2>() {
        return Some(format!("{}deg", turn.as_degrees().to_css_string()));
    }
    if let Some(clip) = value.try_downcast_ref::<OverflowClipMargin>() {
        return Some(format!(
            "{} {}",
            written_reflect(&clip.visual_box),
            clip.margin.to_css_string()
        ));
    }
    if let Some(placed) = value.try_downcast_ref::<GridPlacement>() {
        let (start, span, end) = (placed.get_start(), placed.get_span(), placed.get_end());
        return Some(match (start, span, end) {
            (Some(start), _, Some(end)) => format!("{start} / {end}"),
            (Some(start), Some(span), None) if span != 1 => format!("{start} / span {span}"),
            (Some(start), _, None) => start.to_string(),
            (None, Some(span), Some(end)) => format!("span {span} / {end}"),
            (None, None, Some(end)) => format!("auto / {end}"),
            (None, Some(span), None) if span != 1 => format!("span {span}"),
            (None, _, None) => "auto".to_owned(),
        });
    }
    if let Some(BoxShadow(shadows)) = value.try_downcast_ref::<BoxShadow>() {
        if shadows.is_empty() {
            return Some("none".to_owned());
        }
        let each: Vec<String> = shadows
            .iter()
            .map(|shadow| {
                format!(
                    "{} {} {} {} {}",
                    shadow.x_offset.to_css_string(),
                    shadow.y_offset.to_css_string(),
                    shadow.blur_radius.to_css_string(),
                    shadow.spread_radius.to_css_string(),
                    written_reflect(&shadow.color)
                )
            })
            .collect();
        return Some(each.join(", "));
    }
    if let Some(shadow) = value.try_downcast_ref::<TextShadow>() {
        return Some(if bevy_color::Alpha::alpha(&shadow.color) == 0.0 {
            "none".to_owned()
        } else {
            format!(
                "{} {} {}",
                shadow.offset.x.to_css_string(),
                shadow.offset.y.to_css_string(),
                written_reflect(&shadow.color)
            )
        });
    }
    let none = value.try_downcast_ref::<BackgroundGradient>().is_some_and(|it| it.0.is_empty())
        || value.try_downcast_ref::<BorderGradient>().is_some_and(|it| it.0.is_empty())
        || value.try_downcast_ref::<Vec<GridTrack>>().is_some_and(Vec::is_empty)
        || value.try_downcast_ref::<Vec<RepeatedGridTrack>>().is_some_and(Vec::is_empty);
    if none {
        return Some("none".to_owned());
    }
    if let Some(image) = value.try_downcast_ref::<bevy_asset::Handle<bevy_image::Image>>() {
        return Some(match image.path() {
            // The image's file, not the name the engine reads it by (`super::sheet_image`).
            Some(path) => {
                let path = from_root(path);
                format!("\"{}\"", path.strip_suffix(super::sheet_image::SUFFIX).unwrap_or(&path))
            }
            // An image of no file: Bevy's own, drawing nothing of its own.
            None => "none".to_owned(),
        });
    }
    if let Some(FontSource::Handle(font)) = value.try_downcast_ref::<FontSource>() {
        return Some(match font.path() {
            Some(path) => format!("\"{}\"", from_root(path)),
            // What the engine puts in Bevy's default font: see `super` on Roboto.
            None if *font == bevy_asset::Handle::default() => super::DEFAULT_FONT_FAMILY.to_owned(),
            None => return None,
        });
    }
    if let Some(FontSource::Family(family)) = value.try_downcast_ref::<FontSource>() {
        return Some(format!("\"{family}\""));
    }
    if let Some(FontWeight(weight)) = value.try_downcast_ref::<FontWeight>() {
        return Some(weight.to_string());
    }
    if let Some(FontWidth(width)) = value.try_downcast_ref::<FontWidth>() {
        return Some(if (width - 1.0).abs() < 1e-4 {
            "normal".to_owned()
        } else {
            format!("{}%", (width * 100.0).to_css_string())
        });
    }
    let normal =
        value.try_downcast_ref::<FontFeatures>().is_some_and(|it| *it == FontFeatures::default())
            || value
                .try_downcast_ref::<FontVariations>()
                .is_some_and(|it| *it == FontVariations::default());
    normal.then(|| "normal".to_owned())
}

/// The variables an element is styled with: its own, then each it is under's.
struct Vars<'w> {
    world: &'w World,
    element: Entity,
}

impl Vars<'_> {
    fn up(&self) -> impl Iterator<Item = &StyleVars> {
        std::iter::successors(Some(self.element), |&at| {
            self.world.get::<ChildOf>(at).map(ChildOf::parent)
        })
        .filter_map(|at| self.world.get::<StyleVars>(at))
    }
}

impl VarResolver for Vars<'_> {
    fn get_all_names(&self) -> Vec<Arc<str>> {
        let mut names: Vec<Arc<str>> = self.up().flat_map(|vars| vars.keys().cloned()).collect();
        names.sort();
        names.dedup();
        names
    }

    fn get_var_tokens(&self, var_name: &str) -> Option<&'_ VarTokens> {
        self.up().find_map(|vars| vars.get(var_name))
    }
}

/// A block of a sheet's rules as flair counts them: the selector of the rule it is of, the line
/// that rule begins on, from one, and the names it declares that flair knows.
#[derive(Clone, Debug, PartialEq, Eq)]
pub(crate) struct Scanned {
    pub(crate) selector: String,
    pub(crate) line: u32,
    pub(crate) declared: Vec<String>,
}

/// The blocks of a sheet's `text` in the order flair numbers them, each declaring what `known`
/// says flair keeps of a declaration, by its name and its value.
pub(crate) fn scan(text: &str, known: &dyn Fn(&str, &str) -> bool) -> Vec<Scanned> {
    let mut input = ParserInput::new(text);
    let mut parser = Parser::new(&mut input);
    let mut blocks = Vec::new();
    for item in top_items(&mut parser) {
        number(item, known, &mut blocks);
    }
    blocks.retain(|block| !block.declared.is_empty());
    blocks
}

/// What a sheet is made of, as its text is read.
enum Item {
    Rule(Rule),
    /// `@media` or `@layer` with a block: the rules in it.
    Group(Vec<Item>),
    /// What makes no block of the sheet's own: `@import`, `@font-face`, `@keyframes`.
    Nothing,
}

/// A rule as its text is read: its selector as written - none for `@media` or `@layer` in a rule,
/// which selects what the rule does - where it begins, whether flair reads its selector, and what
/// is in it.
struct Rule {
    selector: Option<String>,
    line: u32,
    valid: bool,
    body: Vec<Body>,
}

enum Body {
    /// A declaration's name, and its value as written, `!important` left off.
    Declared(String, String),
    Nested(Rule),
}

/// Counts a sheet's item into `blocks` as flair does.
fn number(item: Item, known: &dyn Fn(&str, &str) -> bool, blocks: &mut Vec<Scanned>) {
    match item {
        Item::Rule(rule) => blocks_of(rule, None, known, blocks),
        Item::Group(items) => {
            for item in items {
                number(item, known, blocks);
            }
        }
        Item::Nothing => {}
    }
}

/// A rule's blocks: one for its declarations up to a rule nested in it, that rule's, and another
/// for what comes after it (bevy_flair_css_parser 0.8.1, `src/internal_loader.rs:122-171`).
fn blocks_of(
    rule: Rule,
    parent: Option<&str>,
    known: &dyn Fn(&str, &str) -> bool,
    blocks: &mut Vec<Scanned>,
) {
    if !rule.valid {
        return;
    }
    let selector = match (rule.selector, parent) {
        (None, Some(parent)) => parent.to_owned(),
        (None, None) => String::new(),
        (Some(own), Some(parent)) if own.contains('&') => own.replace('&', parent),
        (Some(own), Some(parent)) => format!("{parent} {own}"),
        (Some(own), None) => own,
    };
    let fresh = |blocks: &mut Vec<Scanned>| {
        blocks.push(Scanned { selector: selector.clone(), line: rule.line, declared: Vec::new() });
        blocks.len() - 1
    };
    let mut at = fresh(blocks);
    for body in rule.body {
        match body {
            Body::Declared(name, value) => {
                if known(&name, &value) {
                    blocks[at].declared.push(name);
                }
            }
            Body::Nested(nested) => {
                blocks_of(nested, Some(&selector), known, blocks);
                at = fresh(blocks);
            }
        }
    }
}

/// The items of a sheet, or of a group in it.
fn top_items(parser: &mut Parser<'_, '_>) -> Vec<Item> {
    StyleSheetParser::new(parser, &mut Top).filter_map(Result::ok).collect()
}

/// The text of what is left of a prelude, trimmed, and the line it begins on, from one.
fn prelude(input: &mut Parser<'_, '_>) -> (String, u32) {
    input.skip_whitespace();
    let line = input.current_source_location().line + 1;
    let start = input.position();
    while input.next().is_ok() {}
    (input.slice_from(start).trim().to_owned(), line)
}

/// Whether flair reads a selector: at the top of a sheet, or nested in a rule.
fn selectors_valid(text: &str, nested: bool) -> bool {
    let mut input = ParserInput::new(text);
    let mut parser = Parser::new(&mut input);
    if nested {
        CssSelector::parse_comma_separated_for_nested(&mut parser).is_ok()
    } else {
        CssSelector::parse_comma_separated(&mut parser).is_ok()
    }
}

/// Reads what is at the top of a sheet, or in a group.
struct Top;

/// What an at-rule at the top is: a group of rules, or nothing of the sheet's own.
enum AtKind {
    Group,
    Nothing,
}

impl<'i> QualifiedRuleParser<'i> for Top {
    type Prelude = (String, u32);
    type QualifiedRule = Item;
    type Error = ();

    fn parse_prelude<'t>(
        &mut self,
        input: &mut Parser<'i, 't>,
    ) -> Result<Self::Prelude, ParseError<'i, ()>> {
        Ok(prelude(input))
    }

    fn parse_block<'t>(
        &mut self,
        (selector, line): Self::Prelude,
        _start: &ParserState,
        input: &mut Parser<'i, 't>,
    ) -> Result<Item, ParseError<'i, ()>> {
        let valid = selectors_valid(&selector, false);
        Ok(Item::Rule(Rule { selector: Some(selector), line, valid, body: body(input) }))
    }
}

impl<'i> AtRuleParser<'i> for Top {
    type Prelude = AtKind;
    type AtRule = Item;
    type Error = ();

    fn parse_prelude<'t>(
        &mut self,
        name: CowRcStr<'i>,
        input: &mut Parser<'i, 't>,
    ) -> Result<AtKind, ParseError<'i, ()>> {
        let _ = prelude(input);
        if name.eq_ignore_ascii_case("media") || name.eq_ignore_ascii_case("layer") {
            Ok(AtKind::Group)
        } else if ["import", "font-face", "keyframes"]
            .iter()
            .any(|kind| name.eq_ignore_ascii_case(kind))
        {
            Ok(AtKind::Nothing)
        } else {
            Err(input.new_error(BasicParseErrorKind::AtRuleInvalid(name)))
        }
    }

    fn rule_without_block(&mut self, _: AtKind, _: &ParserState) -> Result<Item, ()> {
        Ok(Item::Nothing)
    }

    fn parse_block<'t>(
        &mut self,
        kind: AtKind,
        _start: &ParserState,
        input: &mut Parser<'i, 't>,
    ) -> Result<Item, ParseError<'i, ()>> {
        Ok(match kind {
            AtKind::Group => Item::Group(top_items(input)),
            AtKind::Nothing => Item::Nothing,
        })
    }
}

/// What a rule's block is made of.
fn body(input: &mut Parser<'_, '_>) -> Vec<Body> {
    RuleBodyParser::new(input, &mut InRule).filter_map(Result::ok).collect()
}

/// Reads what is in a rule.
struct InRule;

impl<'i> DeclarationParser<'i> for InRule {
    type Declaration = Body;
    type Error = ();

    fn parse_value<'t>(
        &mut self,
        name: CowRcStr<'i>,
        input: &mut Parser<'i, 't>,
        _start: &ParserState,
    ) -> Result<Body, ParseError<'i, ()>> {
        let start = input.position();
        while input.next().is_ok() {}
        let value = super::sheet::without_important(input.slice_from(start));
        Ok(Body::Declared(name.to_ascii_lowercase(), value.to_owned()))
    }
}

impl<'i> QualifiedRuleParser<'i> for InRule {
    type Prelude = (String, u32);
    type QualifiedRule = Body;
    type Error = ();

    fn parse_prelude<'t>(
        &mut self,
        input: &mut Parser<'i, 't>,
    ) -> Result<Self::Prelude, ParseError<'i, ()>> {
        Ok(prelude(input))
    }

    fn parse_block<'t>(
        &mut self,
        (selector, line): Self::Prelude,
        _start: &ParserState,
        input: &mut Parser<'i, 't>,
    ) -> Result<Body, ParseError<'i, ()>> {
        let valid = selectors_valid(&selector, true);
        Ok(Body::Nested(Rule { selector: Some(selector), line, valid, body: body(input) }))
    }
}

impl<'i> AtRuleParser<'i> for InRule {
    type Prelude = u32;
    type AtRule = Body;
    type Error = ();

    fn parse_prelude<'t>(
        &mut self,
        name: CowRcStr<'i>,
        input: &mut Parser<'i, 't>,
    ) -> Result<u32, ParseError<'i, ()>> {
        let line = input.current_source_location().line + 1;
        let _ = prelude(input);
        if name.eq_ignore_ascii_case("media") || name.eq_ignore_ascii_case("layer") {
            Ok(line)
        } else {
            Err(input.new_error(BasicParseErrorKind::AtRuleInvalid(name)))
        }
    }

    fn parse_block<'t>(
        &mut self,
        line: u32,
        _start: &ParserState,
        input: &mut Parser<'i, 't>,
    ) -> Result<Body, ParseError<'i, ()>> {
        Ok(Body::Nested(Rule { selector: None, line, valid: true, body: body(input) }))
    }
}

impl<'i> RuleBodyItemParser<'i, Body, ()> for InRule {
    fn parse_declarations(&self) -> bool {
        true
    }

    fn parse_qualified(&self) -> bool {
        true
    }
}
