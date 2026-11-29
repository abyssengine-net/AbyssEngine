//! Text with a given width is as tall as it wraps at that width, however it is measured.
//!
//! Bevy measures a text element for Taffy by the space it is offered: offered a width, the text
//! wrapped there; offered its minimum or maximum, the height of its text broken at every word, or
//! never broken (bevy_ui 0.20.1, `src/widget/text.rs:234-267`). It does so even where the
//! element's width is already fixed by its style: asked its minimum, a 296-pixel-wide label
//! reports being as tall as its words stacked. And Taffy keeps what a node measured once its
//! width is known, whatever it was offered (taffy 0.10.1, `src/tree/cache.rs:131-143`), so a row
//! as wide as its content, which asks its children their minimum, can lay such a label out one
//! word per line tall, its text drawn at the top. Whether it does depends on whether the label's
//! width comes out a whole number of pixels, so a menu that is right in a window goes wrong in
//! fullscreen.
//!
//! A text whose style gives it a width, or a minimum width, is measured by the engine instead
//! ([`SettledText`]): Bevy's own measure, told the width is the space it is offered, laying out a
//! copy of the text as Bevy shaped it. Every other text is measured as Bevy measures it.

use bevy_ecs::prelude::*;
use bevy_math::Vec2;
use bevy_text::{ComputedTextBlock, FontCx, LineBreak, TextBounds, TextLayout, TextMeasureInfo};
use bevy_ui::widget::{Text, TextMeasure};
use bevy_ui::{AvailableSpace, ContentSize, Measure, MeasureArgs, Node, NodeMeasure, Val};

#[cfg(test)]
mod tests;

/// Marks a text the engine measures; see the module's notes.
#[derive(Component)]
pub(crate) struct Settled;

/// Bevy's measure of a text whose width is settled, given a copy of its shaped text to lay out, and
/// its width as the space it is offered.
struct SettledText {
    text: TextMeasure,
    block: ComputedTextBlock,
}

impl SettledText {
    fn of(entity: Entity, block: &ComputedTextBlock, fonts: &mut FontCx) -> Self {
        let mut block = block.clone();
        let info = measure_info(entity, &mut block, fonts);
        Self { text: TextMeasure { info }, block }
    }
}

impl Measure for SettledText {
    fn measure(&mut self, args: MeasureArgs<'_>) -> Vec2 {
        let available_width = match (args.resolve_width().effective, args.available_width) {
            (Some(width), AvailableSpace::MinContent | AvailableSpace::MaxContent) => {
                AvailableSpace::Definite(width)
            }
            (_, offered) => offered,
        };
        self.text.measure(MeasureArgs { available_width, buffer: Some(&mut self.block), ..args })
    }
}

/// The least and the most a shaped text takes, as Bevy works them out as it shapes it: broken at
/// every word, and never (bevy_text 0.20.1, `src/pipeline.rs:310-340`).
fn measure_info(
    entity: Entity,
    block: &mut ComputedTextBlock,
    fonts: &mut FontCx,
) -> TextMeasureInfo {
    let mut info = TextMeasureInfo { min: Vec2::ZERO, max: Vec2::ZERO, entity };
    info.min = info.compute_size(TextBounds::new_horizontal(0.0), block, fonts);
    info.max = info.compute_size(TextBounds::UNBOUNDED, block, fonts);
    info
}

/// Whether a text's width is settled by its style: a length, not left to its content, and nothing
/// of it a share of its parent's, which only the space it is offered would say.
fn settles(node: &Node) -> bool {
    let length = |value: Val| !matches!(value, Val::Auto | Val::Percent(_));
    let share = |value: Val| matches!(value, Val::Percent(_));
    (length(node.width) || length(node.min_width))
        && !share(node.min_width)
        && !share(node.max_width)
}

/// Gives each text whose width is settled the engine's measure, as Bevy measures it again or its
/// width comes to be settled, and Bevy's back as it stops being.
#[allow(clippy::type_complexity, reason = "a text, read as its style or Bevy's measure changes")]
pub(crate) fn measure(
    mut texts: Query<
        (Entity, &Node, &TextLayout, &ComputedTextBlock, &mut ContentSize, Has<Settled>),
        (With<Text>, Or<(Changed<Node>, Changed<ContentSize>)>),
    >,
    mut fonts: ResMut<FontCx>,
    mut commands: Commands,
) {
    for (entity, node, layout, block, mut content, settled) in &mut texts {
        // Bevy measures what never wraps as a size fixed by its text, which no width changes; a
        // text made so is measured again, as any change to its layout makes it.
        let wanted = layout.linebreak != LineBreak::NoWrap && settles(node);
        // Bevy's measure made again, as the text, its font or its scale changed.
        let measured = content.is_changed();
        if !wanted {
            if settled {
                if !measured {
                    let info = measure_info(entity, &mut block.clone(), &mut fonts);
                    content.set(NodeMeasure::Text(TextMeasure { info }));
                }
                commands.entity(entity).remove::<Settled>();
            }
            continue;
        }
        if measured || !settled {
            content.set(NodeMeasure::Custom(Box::new(SettledText::of(entity, block, &mut fonts))));
        }
        if !settled {
            commands.entity(entity).insert(Settled);
        }
    }
}
