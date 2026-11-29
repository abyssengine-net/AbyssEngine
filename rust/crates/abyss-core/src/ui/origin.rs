//! The point a UI element is scaled and turned around, as CSS's `transform-origin` names it: a
//! [`UiTransformOrigin`], so a dropdown's list unfolds from its top and a menu grows from the
//! corner it opens at.
//!
//! Bevy turns and scales an element around its middle (bevy_ui 0.20.1,
//! `src/ui_transform.rs:194-207`, `src/layout/mod.rs:356-409`), and keeps nothing that says
//! otherwise. Scaled and turned around another point, an element is where Bevy puts it moved by
//! that point less where the scale and the turn take it, which moves everything under it the same;
//! so after Bevy's layout the engine moves each element with an origin, and its tree, by that much,
//! before what is under the pointer and what clips what are found from where it is ([`shift`]).
//! Layout puts each element back where Bevy has it every frame, so each frame it is moved again
//! from there, and never twice.

use bevy_ecs::prelude::*;
use bevy_flair::core::{ComponentProperties, PropertyValue, ReflectValue};
use bevy_flair::parser::cssparser::{Parser, Token, match_ignore_ascii_case};
use bevy_flair::parser::{CssError, CssErrorCode};
use bevy_math::{Mat2, Rot2, Vec2};
use bevy_reflect::{Reflect, std_traits::ReflectDefault};
use bevy_ui::{
    ComputedNode, ComputedUiRenderTargetInfo, UiGlobalTransform, UiPosition, UiTransform, Val,
};

/// The point an element is scaled and turned around, of its own box: its middle unless it says
/// otherwise. Its CSS name is `transform-origin`: `top`, `top right`, `0 50%`, `12px 8px`.
#[derive(Component, ComponentProperties, Reflect, Clone, Copy, Debug, Default, PartialEq)]
#[reflect(Component, Default, Clone)]
#[properties(auto_insert_remove)]
pub struct UiTransformOrigin {
    /// The point, from a side or corner of the element's box, as a gradient's middle is placed.
    pub origin: UiPosition,
}

/// Registers [`UiTransformOrigin`] with bevy_flair, by its CSS name and how its value is read, and
/// moves what is scaled or turned around another point than its middle, after layout.
pub(crate) fn install(app: &mut bevy_app::App) {
    use bevy_flair::core::RegisterComponentPropertiesExt;

    app.register_type::<UiPosition>();
    app.register_type::<UiTransformOrigin>();
    app.register_component_properties::<UiTransformOrigin>();
    {
        let registry = app.world().resource::<bevy_ecs::reflect::AppTypeRegistry>().clone();
        let mut registry = registry.write();
        if let Some(registration) = registry.get_mut(std::any::TypeId::of::<UiPosition>())
            && !registration.contains::<bevy_flair::parser::ReflectParseCss>()
        {
            registration.insert(bevy_flair::parser::ReflectParseCss(parse_origin));
        }
    }
    let css = app.world().resource::<bevy_flair::core::CssPropertyRegistry>();
    css.register_property(
        "transform-origin",
        bevy_flair::core::PropertyCanonicalName::new(
            <UiTransformOrigin as bevy_reflect::TypePath>::type_path(),
            bevy_flair::core::PropertyPath::parse(".origin"),
        ),
    );
    app.add_systems(
        bevy_app::PostUpdate,
        shift.after(bevy_ui::UiSystems::Layout).before(bevy_ui::UiSystems::PostLayout),
    );
}

/// What a word or a length of a `transform-origin` names.
#[derive(Clone, Copy, Debug, PartialEq)]
enum Side {
    Left,
    Right,
    Top,
    Bottom,
    Center,
    /// So far from the left, or the top.
    Length(Val),
}

/// The error a `transform-origin` the engine cannot read is.
const UNREAD: CssErrorCode = CssErrorCode::new_custom(9101, "transform-origin");

/// A `transform-origin`: one or two of `left`, `center`, `right`, `top`, `bottom` and a length or a
/// percentage of the element's size, the across before the down where both are lengths.
fn parse_origin(parser: &mut Parser) -> Result<PropertyValue, CssError> {
    let first = side(parser)?;
    let second = parser.try_parse(side).ok();
    let origin = place(first, second).ok_or_else(|| {
        CssError::new_unlocated(
            UNREAD,
            "a transform-origin is one or two of left, center, right, top, bottom, or lengths",
        )
    })?;
    Ok(PropertyValue::Value(ReflectValue::new(origin)))
}

/// The next word or length of a `transform-origin`.
fn side(parser: &mut Parser) -> Result<Side, CssError> {
    let unread = |what: String| CssError::new_unlocated(UNREAD, what);
    let token = parser.next().map_err(|_| unread("a transform-origin ends early".into()))?.clone();
    Ok(match token {
        Token::Ident(word) => match_ignore_ascii_case! { word.as_ref(),
            "left" => Side::Left,
            "right" => Side::Right,
            "top" => Side::Top,
            "bottom" => Side::Bottom,
            "center" => Side::Center,
            _ => return Err(unread(format!("'{word}' is no side of a transform-origin"))),
        },
        Token::Number { value, .. } => Side::Length(Val::Px(value)),
        Token::Percentage { unit_value, .. } => Side::Length(Val::Percent(unit_value * 100.0)),
        Token::Dimension { value, unit, .. } => {
            Side::Length(match_ignore_ascii_case! { unit.as_ref(),
                "px" => Val::Px(value),
                "vw" => Val::Vw(value),
                "vh" => Val::Vh(value),
                "vmin" => Val::VMin(value),
                "vmax" => Val::VMax(value),
                _ => return Err(unread(format!("'{unit}' is no unit of a transform-origin"))),
            })
        }
        other => return Err(unread(format!("'{other:?}' is no side of a transform-origin"))),
    })
}

/// The point `first` and `second` name, or none where they name no point: a word of either axis in
/// either order, a length across before one down.
fn place(first: Side, second: Option<Side>) -> Option<UiPosition> {
    let down_word = |side: Side| matches!(side, Side::Top | Side::Bottom);
    let across_word = |side: Side| matches!(side, Side::Left | Side::Right);
    let (across, down) = match second {
        None if down_word(first) => (Side::Center, first),
        None => (first, Side::Center),
        // `top left` and `center right`: the down axis's word first, or the across axis's second.
        Some(second) if down_word(first) || across_word(second) => (second, first),
        Some(second) => (first, second),
    };
    let x = match across {
        Side::Left => (-0.5, Val::ZERO),
        Side::Center => (0.0, Val::ZERO),
        Side::Right => (0.5, Val::ZERO),
        Side::Length(length) => (-0.5, length),
        Side::Top | Side::Bottom => return None,
    };
    let y = match down {
        Side::Top => (-0.5, Val::ZERO),
        Side::Center => (0.0, Val::ZERO),
        Side::Bottom => (0.5, Val::ZERO),
        Side::Length(length) => (-0.5, length),
        Side::Left | Side::Right => return None,
    };
    Some(UiPosition::new(Vec2::new(x.0, y.0), x.1, y.1))
}

/// Moves each element scaled or turned around a point other than its middle, and everything under
/// it, from where layout put it to where it is turned around that point.
#[allow(clippy::type_complexity, reason = "an element, its origin and what it is turned by")]
pub(crate) fn shift(
    origins: Query<(
        Entity,
        &UiTransformOrigin,
        &UiTransform,
        &ComputedNode,
        Option<&ChildOf>,
        Option<&ComputedUiRenderTargetInfo>,
        Option<&bevy_text::EmSize>,
    )>,
    mut globals: Query<&mut UiGlobalTransform>,
    children: Query<&Children>,
    rem: Option<Res<bevy_text::RemSize>>,
) {
    // A length in em by the element's font size, in rem by the root's, as Bevy lays them out.
    let rem = rem.as_deref().copied().unwrap_or_default();
    for (entity, origin, transform, node, parent, target, em) in &origins {
        if origin.origin == UiPosition::CENTER
            || (transform.scale == Vec2::ONE && transform.rotation == Rot2::IDENTITY)
        {
            continue;
        }
        let scale_factor = node.inverse_scale_factor.recip();
        let target_size = target.map_or(Vec2::ZERO, |target| target.logical_size() * scale_factor);
        let at = origin.origin.resolve(
            scale_factor,
            node.size,
            target_size,
            em.copied().unwrap_or_default(),
            rem,
        );
        let turned = Mat2::from(transform.rotation) * Mat2::from_diagonal(transform.scale);
        let above = parent
            .and_then(|parent| globals.get(parent.parent()).ok())
            .map_or(Mat2::IDENTITY, |global| global.matrix2);
        let by = above * (at - turned * at);
        if by == Vec2::ZERO || !by.is_finite() {
            continue;
        }
        let mut stack = vec![entity];
        while let Some(at) = stack.pop() {
            if let Ok(mut global) = globals.get_mut(at) {
                let mut moved = **global;
                moved.translation += by;
                *global = moved.into();
            }
            if let Ok(under) = children.get(at) {
                stack.extend(under.iter());
            }
        }
    }
}

#[cfg(test)]
mod tests;
