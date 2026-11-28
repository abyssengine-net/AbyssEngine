//! Interface a game builds in code mirrored as a document is, where the game asks: a [`UiMirror`]
//! on a node it spawned mirrors that node and everything under it while the game is shown right to
//! left, and gives each back as it is no longer.
//!
//! A document's elements are mirrored in the sheet the engine composes for it (`super::style`);
//! nodes a game spawns itself have no sheet of the engine's, and Bevy's `direction` is not inherited
//! (bevy_ui 0.19.1, `src/ui_node.rs:643-646`), so each node is mirrored where it is: laid out right
//! to left, its sides changing places - its left and right, margins and paddings - and its text
//! aligned left aligned right. What it draws, its borders and rounded corners, stays as drawn, as a
//! document's element's does. Nothing is mirrored for a game that does not ask, which may have laid
//! a node out left to right on purpose.
//!
//! Each node mirrored keeps what it held before and what it was given ([`Mirrored`]), so as the
//! language reads left to right again a value is given back only where it is still what mirroring
//! gave it: one the game's code set since stays as the code set it, as a value code sets on a
//! document's element does. A node under a mirrored one that is a document's, or a document's top,
//! is left to its document.

use bevy_ecs::prelude::*;
use bevy_reflect::{Reflect, std_traits::ReflectDefault};
use bevy_text::{Justify, TextLayout};
use bevy_ui::{InlineDirection, Node, Val};

/// Mirrors the node it is on, and everything under it, while the game is shown right to left: laid
/// out right to left, its left and right sides changing places. For interface a game spawns itself;
/// a document is mirrored as it is.
#[derive(Component, Reflect, Clone, Copy, Debug, Default, PartialEq, Eq)]
#[reflect(Component, Default, Clone)]
pub struct UiMirror;

/// What a node mirrored held before, and what mirroring gave it.
#[derive(Component, Clone, Debug)]
pub(crate) struct Mirrored {
    before: Sides,
    after: Sides,
}

/// Of a node, what a right-to-left language shows otherwise.
#[derive(Clone, Copy, Debug, PartialEq)]
struct Sides {
    direction: InlineDirection,
    left: Val,
    right: Val,
    margin: (Val, Val),
    padding: (Val, Val),
    justify: Option<Justify>,
}

impl Sides {
    fn of(node: &Node, text: Option<&TextLayout>) -> Self {
        Self {
            direction: node.direction,
            left: node.left,
            right: node.right,
            margin: (node.margin.left, node.margin.right),
            padding: (node.padding.left, node.padding.right),
            justify: text.map(|text| text.justify),
        }
    }

    /// As a right-to-left language shows it.
    fn mirrored(&self) -> Self {
        let swap = |(left, right): (Val, Val)| (right, left);
        Self {
            direction: InlineDirection::Rtl,
            left: self.right,
            right: self.left,
            margin: swap(self.margin),
            padding: swap(self.padding),
            justify: self.justify.map(|justify| match justify {
                Justify::Left => Justify::Right,
                Justify::Right => Justify::Left,
                other => other,
            }),
        }
    }

    /// Each side of `now` that is still `given`, what `back` holds; the rest as `now` holds it.
    fn given_back(now: &Self, given: &Self, back: &Self) -> Self {
        fn pick<T: PartialEq + Copy>(now: T, given: T, back: T) -> T {
            if now == given { back } else { now }
        }
        fn pair<T: PartialEq + Copy>(now: (T, T), given: (T, T), back: (T, T)) -> (T, T) {
            (pick(now.0, given.0, back.0), pick(now.1, given.1, back.1))
        }
        Self {
            direction: pick(now.direction, given.direction, back.direction),
            left: pick(now.left, given.left, back.left),
            right: pick(now.right, given.right, back.right),
            margin: pair(now.margin, given.margin, back.margin),
            padding: pair(now.padding, given.padding, back.padding),
            justify: pick(now.justify, given.justify, back.justify),
        }
    }

    /// Writes it to the node, each only where it differs, so what is the same is no change.
    fn write(&self, node: &mut Mut<Node>, text: Option<&mut Mut<TextLayout>>) {
        if Self::of(node, None) != (Self { justify: None, ..*self }) {
            let node = &mut **node;
            node.direction = self.direction;
            node.left = self.left;
            node.right = self.right;
            (node.margin.left, node.margin.right) = self.margin;
            (node.padding.left, node.padding.right) = self.padding;
        }
        if let (Some(text), Some(justify)) = (text, self.justify)
            && text.justify != justify
        {
            text.justify = justify;
        }
    }
}

/// Mirrors each node under a [`UiMirror`] while the game is shown right to left, a node spawned
/// under one since as it is found; and gives back what it gave each as the game is shown left to
/// right again, or the node is no longer under one.
#[allow(clippy::type_complexity, reason = "what a document is: its top, or one of its elements")]
pub(crate) fn follow(
    mut commands: Commands,
    localization: Option<Res<crate::localization::Localization>>,
    roots: Query<Entity, With<UiMirror>>,
    any_mirrored: Query<(), With<Mirrored>>,
    children: Query<&Children>,
    documents: Query<(), Or<(With<super::style::DocumentStyle>, With<super::style::ElementBase>)>>,
    mut nodes: Query<(Entity, &mut Node, Option<&mut TextLayout>, Option<&Mirrored>)>,
) {
    if roots.is_empty() && any_mirrored.is_empty() {
        return;
    }
    let rtl = localization.is_some_and(|localization| localization.right_to_left());

    // What is under a mirror now, its documents left out.
    let mut under = std::collections::HashSet::new();
    if rtl {
        let mut stack: Vec<Entity> = roots.iter().collect();
        while let Some(at) = stack.pop() {
            if documents.contains(at) || !under.insert(at) {
                continue;
            }
            stack.extend(children.get(at).into_iter().flat_map(|children| children.iter()));
        }
    }

    for (node_entity, mut node, mut text, mirrored) in &mut nodes {
        let wanted = under.contains(&node_entity);
        match (wanted, mirrored) {
            (true, None) => {
                let before = Sides::of(&node, text.as_deref());
                let after = before.mirrored();
                after.write(&mut node, text.as_mut());
                commands.entity(node_entity).insert(Mirrored { before, after });
            }
            (false, Some(mirrored)) => {
                let now = Sides::of(&node, text.as_deref());
                let back = Sides::given_back(&now, &mirrored.after, &mirrored.before);
                back.write(&mut node, text.as_mut());
                commands.entity(node_entity).remove::<Mirrored>();
            }
            _ => {}
        }
    }
}

#[cfg(test)]
mod tests;
