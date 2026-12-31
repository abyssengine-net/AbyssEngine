//! Images that could not be read, and what is drawn with them drawn without them meanwhile.
//!
//! **A material is drawn only once every image it names is on the GPU**: one not there yet asks to
//! be tried again the next frame (bevy_render_macros 0.20.1, `src/as_bind_group.rs:587`), so an
//! image that never arrives, a file that is not where it is named or one that cannot be decoded,
//! leaves everything drawn with it undrawn however much else the material gives: a model's face
//! gone for want of its picture. So an image whose load fails is taken out of each material that
//! names it, which is drawn as a slot naming nothing is, and said once in the log; and put back as
//! the image arrives, put where it was named and imported or read again.
//!
//! **Only what is drawn changes**: a material file, and what the engine says a material is, still
//! name the image, and a slot changed since it was taken out keeps what it was changed to.

use bevy_app::App;
use bevy_asset::{AssetEvent, AssetId, AssetLoadFailedEvent, Assets, Handle};
use bevy_ecs::message::{MessageCursor, Messages};
use bevy_ecs::resource::Resource;
use bevy_ecs::system::{Res, ResMut};
use bevy_image::Image;
use bevy_pbr::StandardMaterial;
use bevy_platform::collections::HashSet;

use crate::shading::ShaderMaterial;
use crate::surface::SurfaceMaterial;

/// Draws a material without an image that could not be read: after `PostUpdate`, where Bevy says
/// what loaded, failed and changed (bevy_asset 0.20.1, `src/lib.rs:678-683`).
pub(crate) fn install(app: &mut App) {
    app.init_resource::<UnreadImages>();
    app.add_systems(bevy_app::Last, draw_without_unread);
}

/// The images whose loads failed and have not arrived since, and where each was taken out of.
#[derive(Resource, Default)]
pub(crate) struct UnreadImages {
    unread: HashSet<AssetId<Image>>,
    taken: Vec<Taken>,
    failed: MessageCursor<AssetLoadFailedEvent<Image>>,
    images: MessageCursor<AssetEvent<Image>>,
    standard: MessageCursor<AssetEvent<SurfaceMaterial>>,
    shaded: MessageCursor<AssetEvent<ShaderMaterial>>,
}

/// An image taken out of a material's slot, held to be put back as it arrives.
struct Taken {
    material: Drawn,
    slot: usize,
    image: Handle<Image>,
}

/// A material of either kind the engine draws with.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
enum Drawn {
    Standard(AssetId<SurfaceMaterial>),
    Shaded(AssetId<ShaderMaterial>),
}

/// The materials of both kinds the world has.
struct Materials<'a> {
    standard: Option<ResMut<'a, Assets<SurfaceMaterial>>>,
    shaded: Option<ResMut<'a, Assets<ShaderMaterial>>>,
}

/// Takes each image that failed out of what names it, and puts back each that arrived. Every frame.
fn draw_without_unread(
    failed_loads: Option<Res<Messages<AssetLoadFailedEvent<Image>>>>,
    image_events: Option<Res<Messages<AssetEvent<Image>>>>,
    standard_events: Option<Res<Messages<AssetEvent<SurfaceMaterial>>>>,
    shaded_events: Option<Res<Messages<AssetEvent<ShaderMaterial>>>>,
    standard: Option<ResMut<Assets<SurfaceMaterial>>>,
    shaded: Option<ResMut<Assets<ShaderMaterial>>>,
    mut state: ResMut<UnreadImages>,
) {
    let state = &mut *state;

    let mut failed = Vec::new();
    if let Some(messages) = &failed_loads {
        for event in state.failed.read(messages) {
            if state.unread.insert(event.id) {
                failed.push((event.id, event.path.to_string(), event.error.to_string()));
            }
        }
    }

    let mut arrived = Vec::new();
    if let Some(messages) = &image_events {
        for event in state.images.read(messages) {
            if let AssetEvent::Added { id }
            | AssetEvent::Modified { id }
            | AssetEvent::LoadedWithDependencies { id } = event
                && state.unread.remove(id)
            {
                arrived.push(*id);
            }
        }
    }

    let mut changed = Vec::new();
    let mut gone = Vec::new();
    if let Some(messages) = &standard_events {
        for event in state.standard.read(messages) {
            match event {
                AssetEvent::Added { id } | AssetEvent::Modified { id } => {
                    changed.push(Drawn::Standard(*id));
                }
                AssetEvent::Removed { id } | AssetEvent::Unused { id } => {
                    gone.push(Drawn::Standard(*id));
                }
                AssetEvent::LoadedWithDependencies { .. } => {}
            }
        }
    }
    if let Some(messages) = &shaded_events {
        for event in state.shaded.read(messages) {
            match event {
                AssetEvent::Added { id } | AssetEvent::Modified { id } => {
                    changed.push(Drawn::Shaded(*id));
                }
                AssetEvent::Removed { id } | AssetEvent::Unused { id } => {
                    gone.push(Drawn::Shaded(*id));
                }
                AssetEvent::LoadedWithDependencies { .. } => {}
            }
        }
    }

    let mut materials = Materials { standard, shaded };
    state.taken.retain(|taken| !gone.contains(&taken.material));
    if !arrived.is_empty() {
        put_back(&mut materials, state, &arrived);
    }

    if state.unread.is_empty() || (failed.is_empty() && changed.is_empty()) {
        return;
    }

    // A failure looks at every material, as any may name the image; a change only at what changed.
    let before = state.taken.len();
    take_out(&mut materials, state, &changed, !failed.is_empty());

    for (id, path, error) in failed {
        let without = state.taken[before..].iter().filter(|taken| taken.image.id() == id).count();
        if without > 0 {
            bevy_log::warn!(
                "{path} could not be read, so {} drawn without it until it can be: {error}",
                if without == 1 {
                    "a material is".to_owned()
                } else {
                    format!("{without} materials are")
                }
            );
        }
    }
}

/// Takes each unread image out of the slots that name it: of every material where `all`, or of
/// those `changed`.
fn take_out(materials: &mut Materials, state: &mut UnreadImages, changed: &[Drawn], all: bool) {
    let unread = |held: &Option<Handle<Image>>| {
        held.as_ref().filter(|image| state.unread.contains(&image.id())).cloned()
    };

    let mut found = Vec::new();
    if let Some(assets) = materials.standard.as_deref() {
        for (id, material) in assets.iter() {
            if all || changed.contains(&Drawn::Standard(id)) {
                for (slot, held) in standard_slots(&material.base).into_iter().enumerate() {
                    if let Some(image) = unread(held) {
                        found.push(Taken { material: Drawn::Standard(id), slot, image });
                    }
                }
            }
        }
    }
    if let Some(assets) = materials.shaded.as_deref() {
        for (id, material) in assets.iter() {
            if all || changed.contains(&Drawn::Shaded(id)) {
                for (slot, held) in shaded_slots(material).into_iter().enumerate() {
                    if let Some(image) = unread(held) {
                        found.push(Taken { material: Drawn::Shaded(id), slot, image });
                    }
                }
            }
        }
    }

    for taken in found {
        write_slot(materials, taken.material, taken.slot, None);
        state.taken.push(taken);
    }
}

/// Puts each image that `arrived` back in each slot it was taken out of that still names nothing.
fn put_back(materials: &mut Materials, state: &mut UnreadImages, arrived: &[AssetId<Image>]) {
    let (back, kept): (Vec<_>, Vec<_>) = std::mem::take(&mut state.taken)
        .into_iter()
        .partition(|taken| arrived.contains(&taken.image.id()));
    state.taken = kept;

    for taken in back {
        if slot_empty(materials, taken.material, taken.slot) {
            write_slot(materials, taken.material, taken.slot, Some(taken.image));
        }
    }
}

/// Whether a material's slot names nothing now.
fn slot_empty(materials: &Materials, material: Drawn, slot: usize) -> bool {
    match material {
        Drawn::Standard(id) => {
            materials.standard.as_deref().and_then(|assets| assets.get(id)).is_some_and(
                |material| {
                    standard_slots(&material.base).get(slot).is_some_and(|held| held.is_none())
                },
            )
        }
        Drawn::Shaded(id) => {
            materials.shaded.as_deref().and_then(|assets| assets.get(id)).is_some_and(|material| {
                shaded_slots(material).get(slot).is_some_and(|held| held.is_none())
            })
        }
    }
}

/// Writes a material's slot through `get_mut`, so the material is drawn again as it now is.
fn write_slot(
    materials: &mut Materials,
    material: Drawn,
    slot: usize,
    image: Option<Handle<Image>>,
) {
    match material {
        Drawn::Standard(id) => {
            let Some(mut material) =
                materials.standard.as_deref_mut().and_then(|assets| assets.get_mut(id))
            else {
                return;
            };
            let held = match slot {
                0 => &mut material.base.base_color_texture,
                1 => &mut material.base.emissive_texture,
                2 => &mut material.base.metallic_roughness_texture,
                3 => &mut material.base.normal_map_texture,
                4 => &mut material.base.occlusion_texture,
                _ => return,
            };
            *held = image;
        }
        Drawn::Shaded(id) => {
            let Some(mut material) =
                materials.shaded.as_deref_mut().and_then(|assets| assets.get_mut(id))
            else {
                return;
            };
            if let Some(held) = material.texture_mut(slot) {
                *held = image;
            }
        }
    }
}

/// The five images Bevy's own surface is drawn with that the engine gives it.
fn standard_slots(material: &StandardMaterial) -> [&Option<Handle<Image>>; 5] {
    [
        &material.base_color_texture,
        &material.emissive_texture,
        &material.metallic_roughness_texture,
        &material.normal_map_texture,
        &material.occlusion_texture,
    ]
}

/// The four images a material running a game's shader is drawn with.
fn shaded_slots(material: &ShaderMaterial) -> [&Option<Handle<Image>>; 4] {
    [&material.texture_0, &material.texture_1, &material.texture_2, &material.texture_3]
}
