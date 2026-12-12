//! An element that blurs, recolors or bends what the camera drew behind it: CSS's
//! `backdrop-filter`, a [`BackdropFilter`] set by a stylesheet, the Inspector or code, and moved by
//! a transition, `@keyframes` or a tween like any number.
//!
//! # What is behind
//!
//! Neither Bevy's UI nor bevy_flair has one (bevy_ui 0.20.1; bevy_flair_core 0.8.1,
//! `src/impls.rs`). What an element shows is everything drawn behind it, as on the web: the
//! camera's picture as its effects left it, and the interface drawn under it. Over the scene alone
//! it reads the camera's own chain - that picture copied and halved once a frame, before any
//! interface is drawn ([`draw`]). Where something of the interface is under it, the interface is
//! drawn in parts, and the area it reads copied and halved into a chain of its own just before it
//! is drawn ([`layers`]): that costs a copy of the area, made only there. An element whose sheet
//! says `-abyss-backdrop-source: scene` ([`BackdropSource::Scene`]), or every element where the
//! game's player settings say so ([`BackdropSettings`]), shows the scene alone, the interface under
//! it covered. Nothing is copied for a camera no such element is drawn by.
//!
//! # In a sheet
//!
//! `backdrop-filter: blur(16px) saturate(180%) brightness(80%)`, as on the web, and the engine's
//! own `liquid(20px)`: a rim that bends the picture like the rounded edge of a slab of glass, lit
//! from the top left. Each function at most once, in any order; `none` sets each back. The
//! element's own background color, drawn over it, is its tint. The shorthand sets one property for
//! each field ([`BLUR`], [`SATURATION`], [`BRIGHTNESS`], [`LIQUID`]), so a transition moves each.
//! `-abyss-backdrop-source: all | scene` ([`SOURCE`]) says what it shows, `all` unless it is set.

use bevy_ecs::prelude::*;
use bevy_flair::core::{ComponentProperties, PropertyValue, ReflectValue};
use bevy_flair::parser::cssparser::{Parser, Token};
use bevy_flair::parser::{CssError, CssErrorCode, CssRef, ParserExt, ShorthandParseResult};
use bevy_reflect::{Reflect, std_traits::ReflectDefault};

pub(crate) mod draw;
pub(crate) mod layers;

/// What an element does to the picture behind it, as CSS's `backdrop-filter` and the engine's
/// liquid glass say: blurred, recolored, brightened or darkened, and bent at a rounded rim. At its
/// default it does nothing.
#[derive(Component, ComponentProperties, Reflect, Clone, Copy, Debug, PartialEq)]
#[reflect(Component, Default, Clone)]
#[properties(auto_insert_remove)]
pub struct BackdropFilter {
    /// How far the picture behind is blurred: the standard deviation of a Gaussian, in the
    /// interface's pixels, as CSS's `blur()` names it; 0 not at all.
    pub blur: f32,
    /// How colorful it is: 1 as it is, 0 gray, more than 1 more colorful.
    pub saturation: f32,
    /// How bright it is: 1 as it is, less darker, more brighter.
    pub brightness: f32,
    /// How wide the rounded rim of liquid glass is, in the interface's pixels: 0 flat, no glass.
    pub liquid: f32,
    /// What it shows behind it: everything, the interface under it too, or the scene alone, which
    /// costs nothing more.
    pub source: BackdropSource,
}

impl Default for BackdropFilter {
    fn default() -> Self {
        Self {
            blur: 0.0,
            saturation: 1.0,
            brightness: 1.0,
            liquid: 0.0,
            source: BackdropSource::All,
        }
    }
}

/// What an element with a [`BackdropFilter`] shows behind it, as `-abyss-backdrop-source` says.
#[derive(Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Default, Clone, PartialEq)]
pub enum BackdropSource {
    /// Everything behind it, as CSS's `backdrop-filter` shows it: the scene and the interface drawn
    /// under it. Showing the interface costs a copy of the area it reads, made only where something
    /// of the interface is drawn there ([`layers`]); over the scene alone it costs nothing more.
    #[default]
    All,
    /// The scene alone, the interface under it covered: the cheaper, whatever is under it.
    Scene,
}

/// Whether elements whose [`BackdropFilter`] shows everything behind them show the interface under
/// them: a game's player settings say, so a build for a phone can show the scene alone everywhere,
/// at no cost, whatever its sheets say. On by default.
#[derive(Resource, Clone, Copy, Debug, PartialEq, Eq)]
pub struct BackdropSettings {
    /// Whether the interface under such an element is shown.
    pub shows_interface: bool,
}

impl Default for BackdropSettings {
    fn default() -> Self {
        Self { shows_interface: true }
    }
}

impl BackdropFilter {
    /// Whether it leaves the picture behind as it is, so nothing is drawn for it.
    pub fn is_nothing(&self) -> bool {
        self.blur <= 0.0 && self.liquid <= 0.0 && self.saturation == 1.0 && self.brightness == 1.0
    }
}

/// The CSS name of [`BackdropFilter::blur`], which `backdrop-filter` sets.
pub const BLUR: &str = "-abyss-backdrop-blur";
/// The CSS name of [`BackdropFilter::saturation`], which `backdrop-filter` sets.
pub const SATURATION: &str = "-abyss-backdrop-saturation";
/// The CSS name of [`BackdropFilter::brightness`], which `backdrop-filter` sets.
pub const BRIGHTNESS: &str = "-abyss-backdrop-brightness";
/// The CSS name of [`BackdropFilter::liquid`], which `backdrop-filter` sets.
pub const LIQUID: &str = "-abyss-backdrop-liquid";
/// The CSS name of [`BackdropFilter::source`]: `all` or `scene`, which `backdrop-filter` leaves.
pub const SOURCE: &str = "-abyss-backdrop-source";

/// What the engine says of a `backdrop-filter` it cannot read.
const UNREAD: CssErrorCode = CssErrorCode::new_custom(9105, "backdrop-filter");

/// Registers [`BackdropFilter`] with bevy_flair: a property for each of its fields, and
/// `backdrop-filter`, which sets them all.
pub(crate) fn install(app: &mut bevy_app::App) {
    use bevy_flair::core::{
        CssPropertyRegistry, PropertyCanonicalName, PropertyPath, RegisterComponentPropertiesExt,
    };
    use bevy_flair::parser::ShorthandPropertyRegistry;

    app.register_type::<BackdropFilter>();
    app.register_type::<BackdropSource>();
    app.init_resource::<BackdropSettings>();
    {
        let registry = app.world().resource::<bevy_ecs::reflect::AppTypeRegistry>().clone();
        let mut registry = registry.write();
        if let Some(registration) = registry.get_mut(std::any::TypeId::of::<BackdropSource>()) {
            registration.insert(bevy_flair::parser::ReflectParseCss(source));
        }
    }
    app.register_component_properties::<BackdropFilter>();
    let path = <BackdropFilter as bevy_reflect::TypePath>::type_path();
    for (css, field) in [
        (BLUR, ".blur"),
        (SATURATION, ".saturation"),
        (BRIGHTNESS, ".brightness"),
        (LIQUID, ".liquid"),
        (SOURCE, ".source"),
    ] {
        let name = PropertyCanonicalName::new(path, PropertyPath::parse(field));
        app.world().resource::<CssPropertyRegistry>().register_property(css, name);
    }
    app.world_mut().resource_mut::<ShorthandPropertyRegistry>().register_new(
        "backdrop-filter",
        [BLUR, SATURATION, BRIGHTNESS, LIQUID],
        read,
    );
}

/// Reads `backdrop-filter` into the four properties it sets.
fn read(parser: &mut Parser) -> ShorthandParseResult {
    let filter = filter(parser)?;
    let value = |number: f32| PropertyValue::Value(ReflectValue::Float(number));
    Ok(vec![
        (CssRef::new(BLUR), value(filter.blur)),
        (CssRef::new(SATURATION), value(filter.saturation)),
        (CssRef::new(BRIGHTNESS), value(filter.brightness)),
        (CssRef::new(LIQUID), value(filter.liquid)),
    ])
}

/// What a `backdrop-filter` says: `none`, or its functions - `blur()` and `liquid()` of a length in
/// pixels, `saturate()` and `brightness()` of a number or a percentage - each at most once, in any
/// order. What it does not name is as it is by default.
///
/// # Errors
///
/// A function it does not know, one written twice, a value of the wrong kind or below 0, and none
/// at all.
pub(crate) fn filter(parser: &mut Parser) -> Result<BackdropFilter, CssError> {
    let mut filter = BackdropFilter::default();
    if parser.try_parse(|parser| parser.expect_ident_matching("none")).is_ok() {
        return Ok(filter);
    }
    let mut seen = [false; 4];
    while let Ok(name) = parser.try_parse_with(|parser| parser.expect_located_function()) {
        let (at, value): (usize, Reader) = if name.eq_ignore_ascii_case("blur") {
            (0, length)
        } else if name.eq_ignore_ascii_case("saturate") {
            (1, amount)
        } else if name.eq_ignore_ascii_case("brightness") {
            (2, amount)
        } else if name.eq_ignore_ascii_case("liquid") {
            (3, length)
        } else {
            return Err(CssError::new_unlocated(
                UNREAD,
                "Not blur(), saturate(), brightness() or liquid()",
            ));
        };
        if std::mem::replace(&mut seen[at], true) {
            return Err(CssError::new_unlocated(UNREAD, "A function written twice"));
        }
        let read = parser.parse_nested_block_with(|parser| {
            let read = value(parser)?;
            parser.expect_exhausted()?;
            Ok(read)
        })?;
        match at {
            0 => filter.blur = read,
            1 => filter.saturation = read,
            2 => filter.brightness = read,
            _ => filter.liquid = read,
        }
    }
    if !seen.contains(&true) {
        return Err(CssError::new_unlocated(UNREAD, "Neither none nor a filter"));
    }
    Ok(filter)
}

/// Reads `-abyss-backdrop-source`: `all` or `scene`.
fn source(parser: &mut Parser) -> Result<PropertyValue, CssError> {
    bevy_flair::parser::parse_property_value_with(parser, |parser| {
        let word = parser.expect_ident()?.clone();
        let read = if word.eq_ignore_ascii_case("all") {
            BackdropSource::All
        } else if word.eq_ignore_ascii_case("scene") {
            BackdropSource::Scene
        } else {
            return Err(CssError::new_unlocated(UNREAD, "Neither all nor scene"));
        };
        Ok(ReflectValue::new(read))
    })
}

/// What reads one function's value.
type Reader = fn(&mut Parser) -> Result<f32, CssError>;

/// A length in pixels, `16px`, or `0`; none below 0.
fn length(parser: &mut Parser) -> Result<f32, CssError> {
    let read = match parser.next()? {
        Token::Dimension { value, unit, .. } if unit.eq_ignore_ascii_case("px") => *value,
        Token::Number { value, .. } if *value == 0.0 => 0.0,
        _ => return Err(CssError::new_unlocated(UNREAD, "Not a length in pixels")),
    };
    if read < 0.0 {
        return Err(CssError::new_unlocated(UNREAD, "A length below 0"));
    }
    Ok(read)
}

/// How much, as a number, `1.8`, or a percentage, `180%`; none below 0.
fn amount(parser: &mut Parser) -> Result<f32, CssError> {
    let read = match parser.next()? {
        Token::Number { value, .. } => *value,
        Token::Percentage { unit_value, .. } => *unit_value,
        _ => return Err(CssError::new_unlocated(UNREAD, "Not a number or a percentage")),
    };
    if read < 0.0 {
        return Err(CssError::new_unlocated(UNREAD, "An amount below 0"));
    }
    Ok(read)
}

#[cfg(test)]
mod tests;
