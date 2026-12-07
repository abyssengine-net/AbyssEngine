//! A UI document being edited: its elements a draft that the editor's hierarchy and Inspector
//! edit and nothing else sees, and a copy drawn by an engine camera into a texture the editor
//! shows, styled as the document is shown in a game.
//!
//! # The draft
//!
//! A document opened for editing is built like a scene, into a scene marked [`DraftScene`], and
//! everything in such a scene is a [`UiDraft`]: a disabling component, like
//! [`crate::scene::Loading`], so every query skips the element (bevy_ecs 0.20.1,
//! `src/entity_disabling.rs:1-3`). Bevy's UI neither lays it out nor draws it, no stylesheet
//! styles it, and a game's systems never see it; the editor reaches it by entity, as it reaches
//! anything in a hierarchy, and the scene writer saves it like a scene.
//!
//! The draft is not drawn itself, because showing a document changes it: styling writes what its
//! rules say into its elements' components (`super::style`), so a drawn draft would be saved with
//! its stylesheets' values as its own. The draft keeps the elements' own values, and the drawn
//! copy is rebuilt from it as it changes.
//!
//! # The copy
//!
//! The copy is the draft's elements cloned (bevy_ecs 0.20.1,
//! `src/entity/clone_entities.rs:450-506`), one element at a time so each knows the one it is
//! drawn for ([`CanvasPart`]), and shown as a game shows a document (its controls set up and its
//! sheets composed), but drawn by the canvas's own camera and owned by nobody, so
//! `super::document::place` neither moves nor removes it.
//!
//! The copy is rebuilt whole, and kept until the new one is styled. Each change to the draft (any
//! component written, an element added, removed or moved) makes a new copy, which stays hidden
//! until its sheet is composed, as every styled document starts (`super::style::prepare`); the
//! previous copy is removed as the new one shows, so an edit never shows the document unstyled
//! for a frame, or twice.
//!
//! # Laid out for a screen it is not drawn at
//!
//! The canvas is a screen of a size the editor chose, say 1920 by 1080, drawn into a texture of
//! whatever size the editor shows it at. Bevy lays out a camera's UI over its target's size
//! divided by the target's scale and the world's `UiScale` (bevy_ui 0.20.1,
//! `src/update.rs:19-74`), so the camera's target gets the scale that lays the document out as
//! that screen would, at the scale the reference resolution gives that screen
//! (`super::pointer::UiReference`), whatever the world's `UiScale` is for the game's own
//! documents.

use std::collections::HashMap;

use bevy_asset::Handle;
use bevy_camera::visibility::{InheritedVisibility, RenderLayers, Visibility};
use bevy_camera::{
    Camera, Camera2d, ClearColorConfig, ImageRenderTarget, Projection, RenderTarget,
};
use bevy_color::Color;
use bevy_ecs::change_detection::{DetectChangesMut as _, Tick};
use bevy_ecs::component::ComponentId;
use bevy_ecs::entity::EntityCloner;
use bevy_ecs::hierarchy::{ChildOf, Children};
use bevy_ecs::lifecycle::Insert;
use bevy_ecs::observer::On;
use bevy_ecs::prelude::*;
use bevy_image::Image;
use bevy_math::Vec2;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_ui::{
    CalculatedClip, ComputedNode, ComputedStackIndex, Node, PositionType, UiGlobalTransform,
    UiScale, UiTargetCamera,
};

use bevy_flair::style::NodePseudoState;
use bevy_flair::style::components::StyleData;

use super::document::DocumentPart;
use super::pointer::UiReference;
use super::style::{UiClasses, UiPreviewClasses};
use crate::computed::ReflectComputed;
use crate::engine::EngineOwned;
use crate::error::{AbyssError, AbyssResult};
use crate::scene::{InScene, Loading, SceneEntities};

/// The render layer the canvas's camera is on, and nothing else is; see
/// [`crate::render_layers::CANVAS`]. Its interface is drawn whatever the layer; the layer keeps
/// the world's sprites out of it.
pub const CANVAS_RENDER_LAYER: usize = crate::render_layers::CANVAS;

/// What is behind a document that draws nothing over part of its screen: a gray a shade lighter
/// than the editor's panels, sRGB `#262a33`, so the screen's edge shows.
const BACKGROUND: Color = Color::srgb(0.149, 0.165, 0.2);

/// How many frames a new copy waits to be styled before it is shown anyway: a document whose own
/// root is hidden is never shown by its sheet.
const MOST_FRAMES_UNSTYLED: u32 = 30;

/// An element of a document being edited: left out of every query, so nothing but the editor's
/// hierarchy and inspector, which reach it by its entity, sees it. See the module's notes; the
/// engine keeps it, and no file does.
#[derive(Component, Clone, Copy, Debug, Default, Reflect)]
#[reflect(Component, Default, Computed)]
pub struct UiDraft;

/// On a scene that is a document being edited: everything in it is a [`UiDraft`].
#[derive(Component, Clone, Copy, Debug, Default, Reflect)]
#[reflect(Component, Default, Computed)]
pub struct DraftScene;

/// The states the editor holds an element of the draft in on the canvas, as a browser's tools do,
/// so what its sheets say for each is seen with nothing pointing at it: one bit a state.
pub mod held {
    /// `:hover`: as the pointer is over it.
    pub const HOVER: u32 = 1;
    /// `:focus` and `:focus-visible`: as the keyboard or a gamepad has it.
    pub const FOCUS: u32 = 2;
    /// `:active`: as it is pressed.
    pub const ACTIVE: u32 = 4;
    /// `:checked`: as a toggle that is on.
    pub const CHECKED: u32 = 8;
    /// A dropdown open: its list shown where it opens, with its classes, to be styled.
    pub const OPEN: u32 = 16;
    /// On the document's top: as on a phone, the top given the class `touch` and a dropdown that
    /// opens as the screen suits opening centered.
    pub const PHONE: u32 = 32;
}

/// An element drawn on the canvas, and the element of the draft it is drawn for.
#[derive(Component, Clone, Copy, Debug, PartialEq, Eq)]
pub struct CanvasPart {
    /// The element of the draft.
    pub draft: Entity,
}

/// The canvas: its camera, the document it draws and the copy of it drawn now.
#[derive(Resource, Debug)]
pub struct Canvas {
    camera: Entity,
    /// The draft scene drawn; none while the canvas is hidden.
    scene: Option<Entity>,
    /// The screen the document is laid out as, in pixels.
    screen: Vec2,
    /// The picture's size, in pixels.
    picture: Vec2,
    /// The roots of the copy drawn now.
    drawn: Vec<Entity>,
    /// Each element of the draft and the element drawn for it now.
    drawn_for: HashMap<Entity, Entity>,
    /// A copy made and not styled yet, which takes the drawn one's place as it is.
    coming: Option<Coming>,
    /// The draft as the last copy was made of it.
    seen: Seen,
    /// The states each element of the draft is held in; see [`held`].
    held: HashMap<Entity, u32>,
}

/// A copy made and waiting for its sheet.
#[derive(Debug)]
struct Coming {
    /// Each root, and the visibility it is given back as it is shown where the canvas hid it
    /// itself; none where its sheet hides it until it is styled.
    roots: Vec<(Entity, Option<Visibility>)>,
    drawn_for: HashMap<Entity, Entity>,
    frames: u32,
}

/// What the draft was as a copy was last made: its elements, the table each was in, and when.
#[derive(Debug, Default)]
struct Seen {
    elements: Vec<(Entity, u32)>,
    tick: Option<Tick>,
}

impl Canvas {
    /// The canvas's camera.
    pub fn camera(&self) -> Entity {
        self.camera
    }

    /// The draft scene drawn; none while the canvas is hidden.
    pub fn scene(&self) -> Option<Entity> {
        self.scene
    }

    /// The roots of the copy drawn now.
    pub fn drawn(&self) -> &[Entity] {
        &self.drawn
    }

    /// The element drawn now for an element of the draft.
    pub fn drawn_for(&self, draft: Entity) -> Option<Entity> {
        self.drawn_for.get(&draft).copied()
    }

    /// Each element of the draft drawn now, with the element drawn for it.
    pub fn drafts(&self) -> Vec<(Entity, Entity)> {
        self.drawn_for.iter().map(|(&draft, &drawn)| (draft, drawn)).collect()
    }

    /// Whether a copy is made and waiting for its sheet.
    pub fn is_styling(&self) -> bool {
        self.coming.is_some()
    }
}

/// Registers [`UiDraft`] as a disabling component and keeps it on whatever is in a draft scene.
///
/// Before the app runs anything, as `crate::scene::install` registers its own marker.
pub(crate) fn install(app: &mut bevy_app::App) {
    app.world_mut().register_disabling_component::<UiDraft>();
    app.register_type::<UiDraft>();
    app.register_type::<DraftScene>();
    app.add_observer(keep_drafted);
}

/// Put in a scene: a draft if the scene is a document being edited, and no draft otherwise.
fn keep_drafted(event: On<Insert<InScene>>, mut commands: Commands) {
    let entity = event.entity;
    commands.queue(move |world: &mut World| {
        let drafted = world
            .get::<InScene>(entity)
            .is_some_and(|member| world.get::<DraftScene>(member.scene()).is_some());
        draft(world, entity, drafted);
    });
}

/// Puts the draft's marker on an entity or takes it off.
fn draft(world: &mut World, entity: Entity, drafted: bool) {
    let Ok(mut found) = world.get_entity_mut(entity) else {
        return;
    };
    if found.contains::<UiDraft>() == drafted {
        return;
    }
    if drafted {
        found.insert(UiDraft);
    } else {
        found.remove::<UiDraft>();
    }
}

/// Makes a scene a document being edited, everything in it a draft and whatever is put in it
/// after; or makes it a scene again. Returns how many entities were in it.
///
/// # Errors
///
/// [`AbyssError::NotAScene`] for an entity that is not a scene.
pub fn set_draft(world: &mut World, scene: Entity, drafted: bool) -> AbyssResult<usize> {
    let members = crate::scene::entities_in(world, scene)?;
    if drafted {
        world.entity_mut(scene).insert(DraftScene);
    } else {
        world.entity_mut(scene).remove::<DraftScene>();
    }
    for &member in &members {
        draft(world, member, drafted);
    }
    Ok(members.len())
}

/// Draws the draft scene `scene` on the canvas: laid out as a screen `screen` pixels big and drawn
/// into `image`, `picture` pixels big. Making the canvas's camera the first time; said again at
/// every frame, it changes nothing until something it was given does.
///
/// # Errors
///
/// [`AbyssError::NotAScene`] for an entity that is not a draft scene, and
/// [`AbyssError::InvalidPaintFrame`] for a screen or a picture with no pixels.
pub fn show_in(
    world: &mut World,
    scene: Entity,
    image: Handle<Image>,
    picture: Vec2,
    screen: Vec2,
) -> AbyssResult<()> {
    if world.get::<DraftScene>(scene).is_none() {
        return Err(AbyssError::NotAScene(scene.to_bits()));
    }
    if !(picture.x >= 1.0 && picture.y >= 1.0 && screen.x >= 1.0 && screen.y >= 1.0) {
        return Err(AbyssError::InvalidPaintFrame(format!(
            "a canvas of {screen} drawn at {picture} has no size"
        )));
    }

    let camera = canvas(world).camera;
    let scale = scale_of(world, picture, screen);
    let mut held = world.entity_mut(camera);
    let already = matches!(
        held.get::<RenderTarget>(),
        Some(RenderTarget::Image(current)) if current.handle == image && current.scale_factor == scale
    );
    if !already {
        held.insert(RenderTarget::Image(ImageRenderTarget { handle: image, scale_factor: scale }));
        // Bevy does not notice a camera's target changing; see `crate::render::set_target`.
        if let Some(mut projection) = held.get_mut::<Projection>() {
            projection.set_changed();
        }
    }
    if let Some(mut camera) = held.get_mut::<Camera>()
        && !camera.is_active
    {
        camera.is_active = true;
    }

    let mut canvas = world.resource_mut::<Canvas>();
    canvas.picture = picture;
    canvas.screen = screen;
    if canvas.scene != Some(scene) {
        canvas.scene = Some(scene);
        canvas.seen = Seen::default();
    }
    Ok(())
}

/// Stops drawing the canvas, its copy taken away. Nothing, if it was never shown.
pub fn hide(world: &mut World) {
    let Some(mut canvas) = world.get_resource_mut::<Canvas>() else {
        return;
    };
    canvas.scene = None;
    canvas.seen = Seen::default();
    let camera = canvas.camera;
    let mut gone = std::mem::take(&mut canvas.drawn);
    gone.extend(
        canvas.coming.take().into_iter().flat_map(|coming| coming.roots).map(|(root, _)| root),
    );
    canvas.drawn_for.clear();
    canvas.held.clear();
    for root in gone {
        if let Ok(root) = world.get_entity_mut(root) {
            root.despawn();
        }
    }
    if let Some(mut camera) = world.get_mut::<Camera>(camera)
        && camera.is_active
    {
        camera.is_active = false;
    }
}

/// The scale the canvas's target is given: what lays its interface out over `screen` as the
/// reference resolution has it, drawn `picture` big, whatever the world's `UiScale`.
fn scale_of(world: &World, picture: Vec2, screen: Vec2) -> f32 {
    let reference =
        world.get_resource::<UiReference>().map_or(1.0, |reference| reference.scale_for(screen));
    let ui = world.get_resource::<UiScale>().map_or(1.0, |scale| scale.0);
    let scale = picture.x / screen.x * reference / if ui > 0.0 { ui } else { 1.0 };
    if scale.is_finite() && scale > 0.0 { scale } else { 1.0 }
}

/// The canvas, made the first time it is wanted.
fn canvas(world: &mut World) -> Mut<'_, Canvas> {
    if !world.contains_resource::<Canvas>() {
        let camera = world
            .spawn((
                Camera2d,
                Camera {
                    // Before the editor's interface, which paints what this one drew.
                    order: -2,
                    is_active: false,
                    clear_color: ClearColorConfig::Custom(BACKGROUND),
                    ..Default::default()
                },
                RenderLayers::layer(CANVAS_RENDER_LAYER),
                EngineOwned,
                Name::new("UI Canvas Camera"),
            ))
            .id();
        world.insert_resource(Canvas {
            camera,
            scene: None,
            screen: Vec2::new(1920.0, 1080.0),
            picture: Vec2::new(1920.0, 1080.0),
            drawn: Vec::new(),
            drawn_for: HashMap::new(),
            coming: None,
            seen: Seen::default(),
            held: HashMap::new(),
        });
    }
    world.resource_mut::<Canvas>()
}

/// Each frame the canvas is drawn: its target's scale kept as the world's `UiScale` moves, a copy
/// waiting for its sheet shown once it is styled, and a new one made as the draft changes. Before
/// the documents' sheets are composed, so a copy made is composed in the frame it is made.
pub(crate) fn follow(world: &mut World) {
    let Some(canvas) = world.get_resource::<Canvas>() else {
        return;
    };
    let Some(scene) = canvas.scene else {
        return;
    };
    let (camera, picture, screen) = (canvas.camera, canvas.picture, canvas.screen);

    // The world's scale moves as the game's documents come and go.
    let scale = scale_of(world, picture, screen);
    if let Some(mut target) = world.get_mut::<RenderTarget>(camera)
        && let RenderTarget::Image(image) = &mut *target
        && image.scale_factor != scale
    {
        image.scale_factor = scale;
        if let Some(mut projection) = world.get_mut::<Projection>(camera) {
            projection.set_changed();
        }
    }

    settle(world, true);

    let Ok(elements) = draft_elements(world, scene) else {
        hide(world);
        return;
    };
    let now = world.change_tick();
    let canvas = world.resource::<Canvas>();
    let changed = canvas.seen.tick.is_none_or(|seen| {
        canvas.seen.elements != elements || changed_since(world, &elements, seen, now)
    });
    if !changed || canvas.coming.is_some() {
        return;
    }

    let (roots, drawn_for) = copy(world, scene, camera);
    let mut canvas = world.resource_mut::<Canvas>();
    canvas.seen = Seen { elements, tick: Some(now) };
    canvas.coming = Some(Coming { roots, drawn_for, frames: 0 });
    // What is written after this is newer than what the copy was made of.
    world.increment_change_tick();
    settle(world, false);
}

/// Shows the copy waiting for its sheet once the sheet has styled it, in the frame it is styled:
/// after the stylesheets are applied and before the interface is laid out, so the copy it replaces
/// is never drawn beside it.
pub(crate) fn settle_styled(world: &mut World) {
    if world.get_resource::<Canvas>().is_some() {
        settle(world, false);
    }
}

/// Shows the copy waiting for its sheet once it is styled, taking away the one drawn until then: at
/// once where it had no sheet to wait for, and after [`MOST_FRAMES_UNSTYLED`] frames whatever it
/// had: a frame counted where `count`, as [`follow`] alone asks.
fn settle(world: &mut World, count: bool) {
    let Some(coming) = world.resource::<Canvas>().coming.as_ref() else {
        return;
    };
    let camera = world.resource::<Canvas>().camera;
    let ui = world.get_resource::<UiScale>().map_or(1.0, |scale| scale.0);
    let wanted =
        world.get::<Camera>(camera).and_then(Camera::target_scaling_factor).map(|scale| scale * ui);
    let ready = coming.roots.iter().all(|&(root, kept)| {
        // Laid out at the camera's scale, which Bevy gives a new root a frame late; and styled,
        // where its sheet hid it until it is, with every template placed in it.
        let laid_out = world.get::<ComputedNode>(root).is_some_and(|node| {
            wanted.is_some_and(|wanted| (node.inverse_scale_factor() * wanted - 1.0).abs() < 1e-4)
        });
        laid_out && styled(world, root, kept)
    });
    if !ready && coming.frames < MOST_FRAMES_UNSTYLED {
        if count && let Some(coming) = world.resource_mut::<Canvas>().coming.as_mut() {
            coming.frames += 1;
        }
        return;
    }
    let mut canvas = world.resource_mut::<Canvas>();
    let Some(coming) = canvas.coming.take() else {
        return;
    };
    let shown: Vec<(Entity, Option<Visibility>)> = coming.roots;
    let gone = std::mem::replace(&mut canvas.drawn, shown.iter().map(|&(root, _)| root).collect());
    canvas.drawn_for = coming.drawn_for;
    for (root, kept) in shown {
        if let Some(visibility) = kept {
            world.entity_mut(root).insert(visibility);
        }
    }
    for root in gone {
        if let Ok(root) = world.get_entity_mut(root) {
            root.despawn();
        }
    }
}

/// Whether the copy under `root` is styled: its sheet made, where it hid it until it was - or it
/// was hidden by the canvas itself, given back `kept` as it is shown - and every template placed in
/// it styled too.
pub(super) fn styled(world: &World, root: Entity, kept: Option<Visibility>) -> bool {
    (kept.is_some() || world.get::<Visibility>(root) != Some(&Visibility::Hidden))
        && !super::style::waiting_within(world, root)
}

/// The draft scene's elements in the order its tree has them, each with the table it is in: what
/// says an element was added, taken away, moved or given or relieved of a component.
fn draft_elements(world: &World, scene: Entity) -> AbyssResult<Vec<(Entity, u32)>> {
    if world.get::<DraftScene>(scene).is_none() {
        return Err(AbyssError::NotAScene(scene.to_bits()));
    }
    let mut elements = Vec::new();
    for root in roots_of(world, scene) {
        for element in super::document::tree(world, root) {
            let table =
                world.get_entity(element).map_or(0, |found| found.archetype().id().index() as u32);
            elements.push((element, table));
        }
    }
    Ok(elements)
}

/// The draft scene's elements under nothing, in the order the scene has them.
fn roots_of(world: &World, scene: Entity) -> Vec<Entity> {
    world
        .get::<SceneEntities>(scene)
        .map(|members| {
            let mut roots: Vec<Entity> = members
                .entities()
                .iter()
                .copied()
                .filter(|&member| world.get::<ChildOf>(member).is_none())
                .collect();
            // In the order the scene puts them, as the hierarchy lists them.
            let places = crate::order::positions(world);
            roots.sort_by_key(|root| places.get(root).copied().unwrap_or(u32::MAX));
            roots
        })
        .unwrap_or_default()
}

/// Whether any component of `elements` was added or changed since `seen`.
fn changed_since(world: &World, elements: &[(Entity, u32)], seen: Tick, now: Tick) -> bool {
    elements.iter().any(|&(element, _)| {
        let Ok(found) = world.get_entity(element) else {
            return true;
        };
        found.archetype().components().iter().any(|&component| {
            found.get_change_ticks_by_id(component).is_some_and(|ticks| ticks.is_changed(seen, now))
        })
    })
}

/// A copy made: each root with the visibility it is given back as it is shown, where the canvas hid
/// it itself; and each element of the draft with the element made for it.
type Copied = (Vec<(Entity, Option<Visibility>)>, HashMap<Entity, Entity>);

/// Makes a copy of the draft scene's elements, drawn by `camera` and readied as a document a game
/// shows is: its roots, and each element of the draft with the element made for it.
fn copy(world: &mut World, scene: Entity, camera: Entity) -> Copied {
    // What styling gives an element is given the copy afresh, not copied: flair's own components, a
    // type name among them, which it refuses to be given twice (bevy_flair_style 0.8.1,
    // `src/components.rs:385-397`). Those an element's own components require are made as they
    // require them, the rest as flair styles it (bevy_ecs 0.20.1,
    // `src/entity/clone_entities.rs:902-915`).
    let flair: Vec<bevy_ecs::component::ComponentId> = world
        .components()
        .iter_registered()
        .filter(|(_, info)| info.name().to_string().starts_with("bevy_flair"))
        .map(|(id, _)| id)
        .collect();
    let mut cloner = EntityCloner::build_opt_out(world);
    cloner.deny::<(UiDraft, InScene, ChildOf, Children, Loading, CanvasPart, DocumentPart)>();
    cloner.without_required_by_components(|cloner| {
        cloner.deny_by_ids(flair);
    });
    let mut cloner = cloner.finish();

    let mut roots = Vec::new();
    let mut drawn_for = HashMap::new();
    for root in roots_of(world, scene) {
        let parts = super::document::tree(world, root);
        let mut copies = Vec::with_capacity(parts.len());
        for &part in &parts {
            let made = cloner.spawn_clone(world, part);
            if let Some(parent) = world.get::<ChildOf>(part).map(ChildOf::parent)
                && let Some(&above) = drawn_for.get(&parent)
            {
                world.entity_mut(made).insert(ChildOf(above));
            }
            world.entity_mut(made).insert(CanvasPart { draft: part });
            drawn_for.insert(part, made);
            copies.push(made);
        }
        preview(world, root, &parts, &copies);
        let top = copies[0];
        for &made in &copies {
            world.entity_mut(made).insert(DocumentPart { root: top });
        }
        world.entity_mut(top).insert(UiTargetCamera(camera));
        super::controls::prepare(world, &copies);
        super::style::prepare(world, top, &copies, None);
        super::style::prepare_within(world, top, &copies);
        // Hidden until it is laid out, where its sheet does not hide it until it is styled; and
        // given back what it had as it is shown.
        let kept = match world.get::<Visibility>(top).copied() {
            Some(Visibility::Hidden) => None,
            own => {
                world.entity_mut(top).insert(Visibility::Hidden);
                Some(own.unwrap_or_default())
            }
        };
        roots.push((top, kept));
    }
    (roots, drawn_for)
}

/// What a placed template's elements are marked by, under the names the C# scene builder
/// registers them as (`dotnet/src/Abyss.Core/Scenes/Prefab.cs`): the top of a prefab's instance,
/// and each element its prefab supplied inside one.
const PLACED: [&str; 2] = ["PrefabInstance", "PrefabPart"];

/// Gives the copy of each element of the document's own its [`UiPreviewClasses`] beside its own
/// classes, before the copy is styled: the copy is never saved, so the draft keeps its classes as
/// they are. Not an element of a template placed in the document, whose preview is its own
/// document's to show.
fn preview(world: &mut World, root: Entity, parts: &[Entity], copies: &[Entity]) {
    let placed: Vec<ComponentId> = world
        .components()
        .iter_registered()
        .filter(|(_, info)| PLACED.contains(&info.name().to_string().as_str()))
        .map(|(id, _)| id)
        .collect();
    for (&part, &made) in parts.iter().zip(copies) {
        let Some(preview) = world.get::<UiPreviewClasses>(part).map(|classes| classes.0.clone())
        else {
            continue;
        };
        if preview.trim().is_empty() || in_placed(world, part, root, &placed) {
            continue;
        }
        let own = world.get::<UiClasses>(made).map_or(String::new(), |classes| classes.0.clone());
        world.entity_mut(made).insert(UiClasses(format!("{own} {preview}").trim().to_owned()));
    }
}

/// Whether `part`, under the document's top `root`, is a placed template's element: its top, or
/// under it.
fn in_placed(world: &World, part: Entity, root: Entity, placed: &[ComponentId]) -> bool {
    let mut at = part;
    while at != root {
        let Ok(found) = world.get_entity(at) else {
            return false;
        };
        if placed.iter().any(|&id| found.contains_id(id)) {
            return true;
        }
        let Some(parent) = found.get::<ChildOf>().map(ChildOf::parent) else {
            return false;
        };
        at = parent;
    }
    false
}

/// The elements of the draft drawn under the point `at` of the canvas's picture, as a share of
/// its width and its height, zero to one from its top left: the one drawn on top first, then each
/// drawn beneath it. As a share, so the editor need not know how many pixels it drew it with.
pub fn pick(world: &mut World, at: Vec2) -> Vec<Entity> {
    let Some(canvas) = world.get_resource::<Canvas>() else {
        return Vec::new();
    };
    let drawn: Vec<Entity> = canvas.drawn.clone();
    let at = at * canvas.picture;
    // By where it is stacked, and where that is not worked out yet - a copy made this frame - by
    // the order Bevy draws its tree in: an element, then what is under it, then what comes after it
    // (bevy_ui 0.20.1, `src/stack.rs`).
    let mut hits: Vec<(u32, usize, Entity)> = Vec::new();
    let mut place = 0;
    for root in drawn {
        let mut waiting = vec![root];
        while let Some(element) = waiting.pop() {
            place += 1;
            if let Some(children) = world.get::<Children>(element) {
                waiting.extend(children.iter().rev());
            }
            let Ok(found) = world.get_entity(element) else {
                continue;
            };
            let (Some(node), Some(transform), Some(part)) = (
                found.get::<ComputedNode>(),
                found.get::<UiGlobalTransform>(),
                found.get::<CanvasPart>(),
            ) else {
                continue;
            };
            if !found.get::<InheritedVisibility>().is_none_or(|visible| visible.get()) {
                continue;
            }
            if !node.contains_point(*transform, at) {
                continue;
            }
            if found.get::<CalculatedClip>().is_some_and(|clip| !clip.contains_point(at)) {
                continue;
            }
            let order = found.get::<ComputedStackIndex>().map_or(0, |index| index.0);
            hits.push((order, place, part.draft));
        }
    }
    hits.sort_by_key(|&(order, place, _)| std::cmp::Reverse((order, place)));
    hits.into_iter().map(|(_, _, draft)| draft).collect()
}

/// Where the element of the draft `draft` is drawn on the canvas: its corners as shares of the
/// picture's width and height, as [`pick`] takes a point, the top left first and going round
/// clockwise; none where it is not drawn.
pub fn corners(world: &World, draft: Entity) -> Option<[Vec2; 4]> {
    let canvas = world.get_resource::<Canvas>()?;
    let picture = canvas.picture;
    let drawn = canvas.drawn_for(draft)?;
    let found = world.get_entity(drawn).ok()?;
    let (node, transform) = (found.get::<ComputedNode>()?, found.get::<UiGlobalTransform>()?);
    let half = node.size() * 0.5;
    Some([
        transform.transform_point2(Vec2::new(-half.x, -half.y)) / picture,
        transform.transform_point2(Vec2::new(half.x, -half.y)) / picture,
        transform.transform_point2(Vec2::new(half.x, half.y)) / picture,
        transform.transform_point2(Vec2::new(-half.x, half.y)) / picture,
    ])
}

/// How an element of the draft is laid out on the canvas, in the document's own pixels: what the
/// editor drags it and sizes it by.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Laid {
    /// The element drawn for it, whose `Node` is the draft's as its sheets style it.
    pub drawn: Entity,
    /// Its size, to the outside of its border.
    pub size: Vec2,
    /// Where its top left corner is from the inside of its parent's border, where an absolute
    /// element's insets are measured from; from the screen's corner for a top element.
    pub offset: Vec2,
    /// What a share of its width, its height or its insets is of: the inside of its parent's border
    /// for an absolute element, its parent's content for one in the flow, and the screen for a top
    /// element (taffy 0.10.1, `src/compute/flexbox.rs:2143-2144`).
    pub within: Vec2,
    /// The screen's pixels to one of the document's: what the reference resolution scales it by.
    pub scale: f32,
}

impl Laid {
    /// Its numbers in the order the editor reads them: its width and height, its offset, what it is
    /// within, each `x` then `y`, and the scale.
    pub fn numbers(&self) -> [f32; 7] {
        [
            self.size.x,
            self.size.y,
            self.offset.x,
            self.offset.y,
            self.within.x,
            self.within.y,
            self.scale,
        ]
    }
}

/// How the element of the draft `draft` is laid out on the canvas, in the document's pixels; none
/// where it is not drawn.
pub fn laid(world: &World, draft: Entity) -> Option<Laid> {
    let canvas = world.get_resource::<Canvas>()?;
    let drawn = canvas.drawn_for(draft)?;
    let found = world.get_entity(drawn).ok()?;
    let (node, transform) = (found.get::<ComputedNode>()?, found.get::<UiGlobalTransform>()?);
    let logical = node.inverse_scale_factor;
    if !(logical.is_finite() && logical > 0.0) {
        return None;
    }
    let corner = transform.translation - node.size() * 0.5;
    let absolute =
        found.get::<Node>().is_some_and(|node| node.position_type == PositionType::Absolute);
    let parent = found.get::<ChildOf>().and_then(|child_of| {
        let parent = world.get_entity(child_of.parent()).ok()?;
        Some((parent.get::<ComputedNode>()?, parent.get::<UiGlobalTransform>()?))
    });
    let (from, within) = match parent {
        Some((parent, at)) => {
            let inside = parent.padding_box();
            let within = if absolute { inside } else { parent.content_box() };
            (at.translation + inside.min, within.size())
        }
        None => (Vec2::ZERO, canvas.picture),
    };
    Some(Laid {
        drawn,
        size: node.size() * logical,
        offset: (corner - from) * logical,
        within: within * logical,
        scale: canvas.screen.x / (canvas.picture.x * logical),
    })
}

/// Holds the element of the draft `draft` in `states` on the canvas, a bit of [`held`] each, or
/// lets it go with none: what its sheets say for each is what its copy is drawn by, each copy made
/// of it held so as it is made. Nothing while the canvas has never been shown.
pub fn hold(world: &mut World, draft: Entity, states: u32) {
    let Some(mut canvas) = world.get_resource_mut::<Canvas>() else {
        return;
    };
    if states == 0 {
        canvas.held.remove(&draft);
    } else {
        canvas.held.insert(draft, states);
    }
}

/// The states the element of the draft `draft` is held in; see [`held`].
pub fn held_states(world: &World, draft: Entity) -> u32 {
    world.get_resource::<Canvas>().and_then(|canvas| canvas.held.get(&draft).copied()).unwrap_or(0)
}

/// Opens each dropdown on the canvas held open and closes it as it is let go of, and gives a copy's
/// top the class `touch` while it is held as on a phone: what a held state is that is more than one
/// of flair's, a list shown and a class given (`super::dropdown`).
pub(crate) fn hold_open(world: &mut World) {
    let Some(canvas) = world.get_resource::<Canvas>() else {
        return;
    };
    let held = |draft: &Entity| canvas.held.get(draft).copied().unwrap_or(0);
    let mut copies: Vec<(Entity, u32)> =
        canvas.drawn_for.iter().map(|(draft, &copy)| (copy, held(draft))).collect();
    if let Some(coming) = &canvas.coming {
        copies.extend(coming.drawn_for.iter().map(|(draft, &copy)| (copy, held(draft))));
    }

    for (copy, states) in copies {
        let Ok(found) = world.get_entity(copy) else {
            continue;
        };
        if found.get::<ChildOf>().is_none() {
            let phone = states & held::PHONE != 0;
            let has = found.get::<super::style::StateClasses>().is_some_and(|state| {
                super::style::has_state(*state, super::style::StateClasses::TOUCH)
            });
            if phone != has {
                super::style::set_state_class(
                    world,
                    copy,
                    super::style::StateClasses::TOUCH,
                    phone,
                );
            }
        }

        let Ok(found) = world.get_entity(copy) else {
            continue;
        };
        if !found.contains::<super::dropdown::UiDropdown>() {
            continue;
        }
        let open = states & held::OPEN != 0;
        let mut holding = found.contains::<super::dropdown::HeldOpen>();
        // Held open as the canvas starts or stops showing a phone: opened again where it opens now.
        if open && holding && super::dropdown::opens_elsewhere(world, copy) {
            world.entity_mut(copy).remove::<super::dropdown::HeldOpen>();
            let _ = super::dropdown::close(world, copy, false);
            holding = false;
        }
        if open && !holding {
            // Opened to be looked at, the interface's focus left where it was.
            let focus =
                world.get_resource::<bevy_input_focus::InputFocus>().map(|focus| focus.get());
            let visible = world
                .get_resource::<bevy_input_focus::InputFocusVisible>()
                .map(|visible| visible.0);
            world.entity_mut(copy).insert(super::dropdown::HeldOpen);
            let _ = super::dropdown::open(world, copy, false);
            if let Some(focus) = focus {
                let mut now = world.resource_mut::<bevy_input_focus::InputFocus>();
                match focus {
                    Some(entity) => now.set(entity, bevy_input_focus::FocusCause::Navigated),
                    None => now.clear(),
                }
            }
            if let Some(visible) = visible {
                world.resource_mut::<bevy_input_focus::InputFocusVisible>().0 = visible;
            }
        } else if !open && holding {
            world.entity_mut(copy).remove::<super::dropdown::HeldOpen>();
            let _ = super::dropdown::close(world, copy, false);
        }
    }
}

/// Gives each copy on the canvas the states its element is held in, beside its own: after flair
/// reads an element's states from Bevy's and before it finds what needs styling again, so a state
/// held or let go is styled in the frame it changes (bevy_flair_style 0.9.0, `src/lib.rs:374-393`).
/// Written only where it changes, as flair restyles whatever is written (`src/systems.rs:462-514`).
///
/// Its own states are read as flair reads them (`src/systems.rs:305-369`, `src/lib.rs:421-447`): so
/// one let go has them back, which flair, writing only as Bevy's change, would not give it.
pub(crate) fn hold_states(world: &mut World) {
    let Some(canvas) = world.get_resource::<Canvas>() else {
        return;
    };
    let held = |draft: &Entity| canvas.held.get(draft).copied().unwrap_or(0);
    let mut copies: Vec<(Entity, u32)> =
        canvas.drawn_for.iter().map(|(draft, &copy)| (copy, held(draft))).collect();
    if let Some(coming) = &canvas.coming {
        copies.extend(coming.drawn_for.iter().map(|(draft, &copy)| (copy, held(draft))));
    }
    let focus = world.get_resource::<bevy_input_focus::InputFocus>().and_then(|focus| focus.get());
    let visible = world
        .get_resource::<bevy_input_focus::InputFocusVisible>()
        .is_some_and(|visible| visible.0);

    for (copy, states) in copies {
        let Ok(mut found) = world.get_entity_mut(copy) else {
            continue;
        };
        let focused = focus == Some(copy);
        let wanted = NodePseudoState {
            hovered: found.get::<bevy_picking::hover::Hovered>().is_some_and(|hovered| hovered.0)
                || states & held::HOVER != 0,
            pressed: found.contains::<bevy_ui::Pressed>() || states & held::ACTIVE != 0,
            focused: focused || states & held::FOCUS != 0,
            focused_and_visible: (focused && visible) || states & held::FOCUS != 0,
            disabled: found.contains::<bevy_ui::InteractionDisabled>(),
            checked: found.contains::<bevy_ui::Checked>()
                || found.contains::<bevy_ui::Selected>()
                || states & held::CHECKED != 0,
        };
        let Some(mut style) = found.get_mut::<StyleData>() else {
            continue;
        };
        if style.get_pseudo_state() != wanted {
            *style.get_pseudo_state_mut() = wanted;
        }
    }
}
