//! A conic gradient's angles as a sheet writes them, past 180 degrees too.
//!
//! bevy_flair reads each angle of a `conic-gradient()` as a rotation and keeps the rotation's
//! angle (bevy_flair_css_parser 0.8.1, `src/reflect/gradient.rs:210-223`, `:334-343`,
//! `:532-537`), which is never more than 180 degrees either way: a stop at `270deg` landed at -90
//! degrees, before the gradient's start, and one at `360deg` at 0, so a ring filled three quarters
//! around was filled a quarter. So the engine has flair read each gradient a sheet writes, then
//! rereads a conic one's angles (`from` and each stop's) from what the sheet wrote and sets them
//! as written ([`gradient`]).
//!
//! The properties that are only gradients, `-bevy-background-gradient` and `border-image`, are
//! read this way by the engine's own readers of them, given to flair in place of its own
//! ([`install`]). Flair reads `background` and `background-image` in its own code, which nothing
//! else can reach (`src/shorthand.rs:677-720`); so a declaration of either that may hold a conic
//! gradient or an image is renamed, as the asset server reads its sheet, to the engine's twin of
//! it ([`twin`], used by [`super::logical::physical`]), read as flair reads it but with each
//! gradient read this way and its image named as the engine reads it (`super::sheet_image`).

use bevy_ecs::reflect::AppTypeRegistry;
use bevy_flair::core::{PropertyValue, ReflectValue};
use bevy_flair::parser::cssparser::{
    Delimiter, Parser, ParserInput, Token, match_ignore_ascii_case,
};
use bevy_flair::parser::{
    CalcOptions, CalcValue, CssError, CssErrorCode, CssRef, ParserExt, ReflectParseCss,
    ShorthandParseResult, ShorthandPropertyRegistry, parse_calc_with_options, parse_color,
    parse_property_value_with,
};
use bevy_reflect::CreateTypeData;
use bevy_ui::{BackgroundGradient, BorderGradient, ConicGradient, Gradient};

/// What the engine says of a gradient or an angle it cannot read.
const UNREAD: CssErrorCode = CssErrorCode::new_custom(9102, "gradient");

/// The engine's twin of one of flair's shorthands that hold gradients.
struct Twin {
    /// The shorthand's CSS name.
    shorthand: &'static str,
    /// The twin's.
    twin: &'static str,
    /// What both set, by their CSS names.
    sets: &'static [&'static str],
    /// How the engine reads it.
    read: fn(&mut Parser) -> ShorthandParseResult,
}

/// The engine's twin of each of flair's shorthands that hold gradients.
const TWINS: [Twin; 2] = [
    Twin {
        shorthand: "background",
        twin: "-abyss-background",
        sets: &[BACKGROUND_COLOR, BACKGROUND_IMAGE, BACKGROUND_GRADIENT],
        read: background,
    },
    Twin {
        shorthand: "background-image",
        twin: "-abyss-background-image",
        sets: &[BACKGROUND_IMAGE, BACKGROUND_GRADIENT],
        read: background_image,
    },
];

/// The CSS names of what `background` sets, as flair names them (`src/shorthand.rs:671-675`).
const BACKGROUND_COLOR: &str = "background-color";
const BACKGROUND_IMAGE: &str = "-bevy-image";
const BACKGROUND_GRADIENT: &str = "-bevy-background-gradient";

/// Gives flair the engine's reading of the properties that are gradients and of its twins of the
/// shorthands that hold them, before flair's loader of sheets is made with what it has.
pub(crate) fn install(app: &mut bevy_app::App) {
    {
        let registry = app.world().resource::<AppTypeRegistry>().clone();
        let mut registry = registry.write();
        if let Some(registration) = registry.get_mut(std::any::TypeId::of::<BackgroundGradient>()) {
            registration.insert(ReflectParseCss(background_gradient));
        }
        if let Some(registration) = registry.get_mut(std::any::TypeId::of::<BorderGradient>()) {
            registration.insert(ReflectParseCss(border_gradient));
        }
    }
    let mut shorthands = app.world_mut().resource_mut::<ShorthandPropertyRegistry>();
    for Twin { twin, sets, read, .. } in TWINS {
        shorthands.register_new(twin, sets.iter().copied(), read);
    }
}

/// The name a declaration of `name` is read by: the engine's twin of a shorthand flair reads
/// gradients and images in itself where its `value` may hold a conic gradient or an image, written
/// or by a variable; `None` where it is read by its own.
pub(crate) fn twin(name: &str, value: &str) -> Option<&'static str> {
    let found = TWINS.iter().find(|twin| twin.shorthand.eq_ignore_ascii_case(name))?;
    let value = value.to_ascii_lowercase();
    let held = ["conic-gradient", "var(", "url(", "\"", "'"];
    held.iter().any(|holds| value.contains(holds)).then_some(found.twin)
}

/// `message` with each of the engine's twins named as the sheet wrote it, `-abyss-background-image`
/// as `background-image`; `None` where it names none. The longer twin first, as the shorter is the
/// start of it.
///
/// A line of the sheet a report quotes, after its number and a bar (flair's reports, drawn by
/// ariadne, `src/error.rs`), keeps its length: the name written is put where the twin was with
/// spaces before it, so the marks drawn under the line still stand under what they point at.
pub(crate) fn as_written(message: &str) -> Option<String> {
    if !TWINS.iter().any(|twin| message.contains(twin.twin)) {
        return None;
    }
    let mut twins: Vec<&Twin> = TWINS.iter().collect();
    twins.sort_by_key(|twin| std::cmp::Reverse(twin.twin.len()));
    let mut written = String::with_capacity(message.len());
    for (at, line) in message.split('\n').enumerate() {
        if at > 0 {
            written.push('\n');
        }
        let quoted = line.contains('\u{2502}');
        let line = twins.iter().fold(line.to_owned(), |line, twin| {
            let name = if quoted {
                format!("{:>width$}", twin.shorthand, width = twin.twin.len())
            } else {
                twin.shorthand.to_owned()
            };
            line.replace(twin.twin, &name)
        });
        written.push_str(&line);
    }
    Some(written)
}

/// Reads a `-bevy-background-gradient` as flair does, each conic gradient's angles as written.
fn background_gradient(parser: &mut Parser) -> Result<PropertyValue, CssError> {
    parse_property_value_with(parser, |parser| {
        Ok(ReflectValue::new(BackgroundGradient(parser.parse_comma_separated_with(gradient)?)))
    })
}

/// Reads a `border-image` as flair does, each conic gradient's angles as written.
fn border_gradient(parser: &mut Parser) -> Result<PropertyValue, CssError> {
    parse_property_value_with(parser, |parser| {
        Ok(ReflectValue::new(BorderGradient(parser.parse_comma_separated_with(gradient)?)))
    })
}

/// Reads `background` as flair does (`src/shorthand.rs:711-720`): a color, then its images.
fn background(parser: &mut Parser) -> ShorthandParseResult {
    let mut result = Vec::new();
    if let Ok(color) =
        parser.try_parse_with(|parser| parse_property_value_with(parser, parse_color))
    {
        result.push((CssRef::new(BACKGROUND_COLOR), color.map(ReflectValue::new)));
    }
    images(parser, &mut result)?;
    Ok(result)
}

/// Reads `background-image` as flair does (`src/shorthand.rs:705-709`).
fn background_image(parser: &mut Parser) -> ShorthandParseResult {
    let mut result = Vec::new();
    images(parser, &mut result)?;
    Ok(result)
}

/// Reads a background's images and gradients as flair does (`src/shorthand.rs:677-703`): the last
/// image, named as the engine reads it, and every gradient, each conic one's angles as written.
fn images(parser: &mut Parser, result: &mut Vec<(CssRef, PropertyValue)>) -> Result<(), CssError> {
    let mut gradients = Vec::new();
    let mut image = PropertyValue::None;
    let _ = parser.parse_comma_separated_with(|parser| {
        if let Ok(parsed) = parser.try_parse_with(super::sheet_image::path) {
            image = PropertyValue::Value(parsed);
        } else if let Ok(parsed) = parser.try_parse_with(gradient) {
            gradients.push(parsed);
        }
        Ok(())
    })?;
    if image != PropertyValue::None {
        result.push((CssRef::new(BACKGROUND_IMAGE), image));
    }
    if !gradients.is_empty() {
        result.push((
            CssRef::new(BACKGROUND_GRADIENT),
            PropertyValue::Value(ReflectValue::new(BackgroundGradient(gradients))),
        ));
    }
    Ok(())
}

/// One gradient, to the comma after it, read by flair; a conic one with its angles then read again
/// from what is written and put in it. Where they cannot be, it is as flair read it.
///
/// A conic gradient placing its stops at percentages of the turn, as CSS lets it
/// (`conic-gradient(red 25%, blue 75%)`), is refused by flair, which reads a stop's place as an
/// angle alone (bevy_flair_css_parser 0.9.0, `src/reflect/gradient.rs:209-221`). It is read again
/// as written with each such place an angle, `90deg` for `25%`, by flair as any other
/// ([`in_angles`]).
pub(crate) fn gradient(parser: &mut Parser) -> Result<Gradient, CssError> {
    let start = parser.state();
    let mut gradient = match flair_gradient(parser) {
        Ok(gradient) => gradient,
        Err(refused) => {
            parser.reset(&start);
            let Ok(turned) = parser.parse_until_before(Delimiter::Comma, |parser| {
                in_angles(parser).map_err(CssError::into_parse_error)
            }) else {
                return Err(refused);
            };
            let mut input = ParserInput::new(&turned);
            let mut again = Parser::new(&mut input);
            return match gradient(&mut again) {
                Ok(read) if again.is_exhausted() => Ok(read),
                _ => Err(refused),
            };
        }
    };
    if let Gradient::Conic(conic) = &mut gradient {
        let end = parser.state();
        parser.reset(&start);
        if let Ok(written) = parser.parse_until_before(Delimiter::Comma, |parser| {
            written(parser).map_err(CssError::into_parse_error)
        }) {
            put(conic, &written);
        }
        parser.reset(&end);
    }
    Ok(gradient)
}

/// A `conic-gradient()` as written, with each place of a stop written as a percentage of the turn
/// written as that many degrees instead: what flair reads. Only a place after a stop's color is
/// one: where the gradient is centered (`at 25% 75%`), a color's own percentages
/// (`rgb(100% 0% 0%)`), and a hint between two stops (`red, 50%, blue`) are as written. An error
/// where it is no conic gradient or places no stop at a percentage, so nothing is read twice as
/// it is.
fn in_angles(parser: &mut Parser) -> Result<String, CssError> {
    let name = parser.expect_located_function()?;
    if !name.eq_ignore_ascii_case("conic-gradient") {
        return Err(CssError::new_unlocated(UNREAD, "Not a conic gradient"));
    }
    let mut turned = false;
    let items = parser.parse_nested_block_with(|parser| {
        let mut items: Vec<String> = Vec::new();
        let mut first = true;
        parser.parse_comma_separated_with(|parser| {
            let how = std::mem::take(&mut first) && starts_with_how(parser);
            let mut item = String::new();
            let mut before_it = 0;
            loop {
                // To the comma, which flair's reading of a list leaves the item to stop before.
                let state = parser.state();
                let at = parser.position();
                let Ok(token) = parser.next_including_whitespace().cloned() else {
                    break;
                };
                if matches!(token, Token::Comma) {
                    parser.reset(&state);
                    break;
                }
                match &token {
                    Token::Percentage { unit_value, .. } if !how && before_it > 0 => {
                        item.push_str(&format!("{}deg", unit_value * 360.0));
                        turned = true;
                    }
                    Token::Function(_)
                    | Token::ParenthesisBlock
                    | Token::SquareBracketBlock
                    | Token::CurlyBracketBlock => {
                        parser.parse_nested_block_with(|nested| {
                            while nested.next().is_ok() {}
                            Ok(())
                        })?;
                        item.push_str(parser.slice_from(at));
                    }
                    _ => item.push_str(parser.slice_from(at)),
                }
                if !matches!(token, Token::WhiteSpace(_)) {
                    before_it += 1;
                }
            }
            items.push(item);
            Ok(())
        })?;
        Ok(items)
    })?;
    if !turned {
        return Err(CssError::new_unlocated(UNREAD, "No stop at a percentage of the turn"));
    }
    Ok(format!("conic-gradient({})", items.join(",")))
}

/// One gradient, to the comma after it, as flair reads it: by its reading of a background's list
/// of them, a list of one.
fn flair_gradient(parser: &mut Parser) -> Result<Gradient, CssError> {
    let read = <ReflectParseCss as CreateTypeData<BackgroundGradient>>::create_type_data(()).0;
    let value = parser
        .parse_until_before(Delimiter::Comma, |parser| {
            read(parser).map_err(CssError::into_parse_error)
        })
        .map_err(CssError::from)?;
    let one = match value {
        PropertyValue::Value(value) => value.downcast_value::<BackgroundGradient>().ok(),
        _ => None,
    }
    .and_then(|BackgroundGradient(mut gradients)| {
        (gradients.len() == 1).then(|| gradients.remove(0))
    });
    one.ok_or_else(|| CssError::new_unlocated(UNREAD, "Not one gradient"))
}

/// The angles a conic gradient writes.
#[derive(Debug, Default, PartialEq)]
pub(crate) struct Written {
    /// Its `from`, in radians, where it writes one.
    pub(crate) from: Option<f32>,
    /// Each stop's angle, in radians, where it writes one, a stop for each angle as flair makes
    /// them: a color with none is one stop, a color with two is two.
    pub(crate) stops: Vec<Option<f32>>,
}

/// What a `conic-gradient()` writes of its angles, read as flair reads the gradient
/// (`src/reflect/gradient.rs:487-538`): its first item where that starts with `from`, `at` or
/// `in`, then its stops and hints.
pub(crate) fn written(parser: &mut Parser) -> Result<Written, CssError> {
    let name = parser.expect_located_function()?;
    if !name.eq_ignore_ascii_case("conic-gradient") {
        return Err(CssError::new_unlocated(UNREAD, "Not a conic gradient"));
    }
    parser.parse_nested_block_with(|parser| {
        let mut written = Written::default();
        let mut first = true;
        parser.parse_comma_separated_with(|parser| {
            if std::mem::take(&mut first) && starts_with_how(parser) {
                written.from = from(parser)?;
                return Ok(());
            }
            if !written.stops.is_empty()
                && parser.try_parse(|parser| parser.expect_percentage()).is_ok()
            {
                return Ok(());
            }
            parse_color(parser)?;
            let at = written.stops.len();
            while let Ok(angle) = parser.try_parse_with(angle) {
                written.stops.push(Some(angle));
            }
            if written.stops.len() == at {
                written.stops.push(None);
            }
            Ok(())
        })?;
        Ok(written)
    })
}

/// Whether what is next is how a conic gradient is drawn, not a stop: a word saying where it
/// starts, where its middle is, or what it mixes in.
fn starts_with_how(parser: &mut Parser) -> bool {
    matches!(parser.peek(), Ok(Token::Ident(word))
        if ["from", "at", "in"].iter().any(|how| word.eq_ignore_ascii_case(how)))
}

/// The angle a conic gradient's first item says it starts at, after `from`; past where its middle
/// is and what it mixes in, to the comma.
fn from(parser: &mut Parser) -> Result<Option<f32>, CssError> {
    let mut from = None;
    loop {
        let state = parser.state();
        let word = match parser.next() {
            Ok(Token::Comma) | Err(_) => {
                parser.reset(&state);
                return Ok(from);
            }
            Ok(Token::Ident(word)) => word.eq_ignore_ascii_case("from"),
            Ok(_) => false,
        };
        if word {
            from = Some(angle(parser)?);
        }
    }
}

/// An angle, in radians, as big as it is written: `270deg`, `0.75turn`, `300grad`, `4.7rad`, `0`,
/// or `calc()` of them.
pub(crate) fn angle(parser: &mut Parser) -> Result<f32, CssError> {
    // Every unit of an angle in degrees as flair reads it, so a calc() of several adds up.
    let options = CalcOptions::new().with_convert_dimension(in_degrees);
    parse_calc_with_options(
        parser,
        |value| match value {
            CalcValue::Number(number) if *number == 0.0 => Ok(0.0),
            CalcValue::Dimension { value, dim } if dim.eq_ignore_ascii_case("deg") => {
                Ok(value.to_radians())
            }
            _ => Err("Not an angle"),
        },
        options,
    )
}

/// An angle in a unit of CSS's in degrees; none for what is no angle.
fn in_degrees(value: f32, unit: &str) -> Option<(f32, smol_str::SmolStr)> {
    let degrees = match_ignore_ascii_case! { unit,
        "deg" => value,
        "grad" => value * 0.9,
        "rad" => value.to_degrees(),
        "turn" => value * 360.0,
        _ => return None,
    };
    Some((degrees, "deg".into()))
}

/// Puts the angles a conic gradient writes in it, as flair read it: flair's stop at 0 before the
/// first, which it adds where that one is elsewhere, made again from the angle written. Stops that
/// are not those written leave it as it is.
pub(crate) fn put(conic: &mut ConicGradient, written: &Written) {
    let stops = &mut conic.stops;
    let added = stops.len() == written.stops.len() + 1;
    if stops.len() != written.stops.len() && !added {
        return;
    }
    if added {
        stops.remove(0);
    }
    for (stop, angle) in stops.iter_mut().zip(&written.stops) {
        stop.angle = *angle;
    }
    if let Some(first) = stops.first()
        && first.angle.is_some_and(|angle| angle != 0.0)
    {
        let mut zero = *first;
        zero.angle = Some(0.0);
        stops.insert(0, zero);
    }
    if let Some(from) = written.from {
        conic.start = from;
    }
}

#[cfg(test)]
mod tests;
