//! Which components Bevy works out for itself, rather than a person setting them.
//!
//! # Why the engine has to say
//!
//! A scene is what somebody made, and an inspector is where they change it. But a good part of what
//! an entity carries is not anything anybody made: Bevy computes it every frame from something else. `ViewVisibility` is
//! whether a camera saw the entity this frame; `InheritedVisibility` is its parent's visibility
//! combined with its own; `Aabb` is its mesh's bounds. Edit one in the inspector and the next
//! frame puts it back. Save one in a scene and the file changes whenever the camera moves.
//!
//! **And one of them is worse than noise.** Bevy adds `Aabb` to a mesh that lacks one and never
//! touches it again - "It won't be updated automatically if the space occupied by the entity
//! changes" (bevy_camera 0.19.1, `src/primitives.rs:55`). A scene that saved the bounds and loaded
//! them back after the model was re-imported would cull the new model by the old one's box.
//!
//! Bevy does not mark these. Its own scene saving takes every reflected component and leaves
//! filtering to the caller (bevy_world_serialization 0.19.1, `src/dynamic_world_builder.rs:22`),
//! and nothing in the reflection data says "computed". So this module is a list, and it says so:
//! each entry is Bevy's own statement that the component is maintained for you, cited below.
//!
//! # A plugin says it the Bevy way
//!
//! The list can only cover Bevy. A plugin marks its own computed components with type data, which
//! is how Bevy's reflection carries every other fact about a type:
//!
//! ```
//! use abyss_core::computed::ReflectComputed;
//! # use bevy_ecs::{component::Component, reflect::ReflectComponent};
//! # use bevy_reflect::{Reflect, std_traits::ReflectDefault};
//!
//! #[derive(Component, Reflect, Default)]
//! #[reflect(Component, Default, Computed)]
//! struct ContactCount(u32);
//! ```
//!
//! `#[reflect(Computed)]` puts [`ReflectComputed`] on the type's registration, and
//! [`is_computed`] reads it there. A game can mark somebody else's type the same way, through the
//! registry, without anybody editing the plugin.
//!
//! # What "computed" decides
//!
//! A scene leaves the component out without a note, because nothing is lost - Bevy makes it
//! again. The inspector shows it and does not let it be edited, because an edit would not last.
//! Neither is a claim that writing it is unsafe: the write gate is about bytes, and this is about
//! whose value it is.
//!
//! And Play keeps it where it can and says nothing where it cannot: a snapshot that could not copy
//! one has lost nothing either (`crate::snapshot`).

use core::any::TypeId;

use bevy_ecs::component::ComponentId;
use bevy_ecs::reflect::AppTypeRegistry;
use bevy_ecs::world::World;
use bevy_reflect::CreateTypeData;

/// Type data saying a component is Bevy's or a plugin's to compute, not a person's to set.
///
/// Registered by `#[reflect(Computed)]`; see the module docs.
#[derive(Clone, Copy, Debug, Default)]
pub struct ReflectComputed;

impl<T> CreateTypeData<T> for ReflectComputed {
    fn create_type_data(_: ()) -> Self {
        ReflectComputed
    }
}

/// Bevy's components that Bevy maintains, each with where Bevy says so.
///
/// All of them are 0.19.1:
///
/// | Component | Upstream's own statement |
/// | :--- | :--- |
/// | `GlobalTransform` | "is managed by Bevy; it is computed by successively applying the `Transform` of each ancestor" (bevy_transform, `src/components/global_transform.rs:33`) |
/// | `TransformTreeChanged` | set by propagation to "mark all entities of the hierarchy as dirty" (bevy_transform, `src/components/transform.rs:659`) |
/// | `InheritedVisibility` | "This is a computed component that users should not change manually" (bevy_camera, `src/visibility/mod.rs:151`) |
/// | `ViewVisibility` | "Algorithmically computed indication of whether an entity is visible" (`:213`) |
/// | `VisibilityClass` | "automatically added by a hook on the `Mesh3d` and `Mesh2d` components" (`:202`) |
/// | `VisibleEntities` | "updated automatically by the `VisibilitySystems::CheckVisibility` system set" (`:336`) |
/// | `VisibleMeshEntities`, `CubemapVisibleEntities`, `CascadesVisibleEntities` | "updated automatically by `bevy_pbr::SimulationLightSystems`" (`:407`) |
/// | `Aabb` | "added automatically by the systems in `CalculateBounds`" (bevy_camera, `src/primitives.rs:50`) |
/// | `Frustum` | "usually updated automatically by `update_frusta`" (`:237`) |
/// | `Sphere` | "Bevy will automatically add this component to point and spot lights ... and keep this entity updated" (bevy_camera, `src/primitives.rs:190-193`), a frame after the light, from `update_point_light_bounding_spheres` (bevy_light, `src/point_light.rs:191-206`) |
/// | `CubemapFrusta`, `CascadesFrusta` | written by `update_point_light_frusta` and `update_directional_light_frusta` (bevy_light, `src/point_light.rs:212`, `src/directional_light.rs:217`) |
/// | `Cascades` | written by `build_directional_light_cascades` (bevy_light, `src/cascade.rs:195`) |
/// | `PreviousGlobalTransform` | last frame's `GlobalTransform`, written each frame for motion vectors (bevy_pbr, `src/prepass/mod.rs:237-242`) |
/// | `RenderEntity` | "added on the main world entities that are synced to the Render World" (bevy_render, `src/sync_world.rs:126`) |
/// | `Children` | "this data should not be directly manipulated ... modify the `ChildOf` components" (bevy_ecs, `src/hierarchy.rs:138`) |
/// | `Clusters` | "The cluster geometry generated by [`ClusterConfig`]" (bevy_light, `src/cluster/mod.rs:141`), which every `Camera3d` requires (`src/lib.rs:171`) |
/// | `PreviousViewData` | "View matrices from the previous frame" (bevy_core_pipeline, `src/prepass/mod.rs:98`), written each frame by `update_previous_view_data` (bevy_pbr, `src/prepass/mod.rs:196-211`) |
/// | `SyncToRenderWorld` | "automatically added as a required component by [`ExtractComponentPlugin`] and [`SyncComponentPlugin`]" (bevy_render, `src/sync_world.rs:113`) |
/// | `ComputedNode` | "the computed size and layout properties of the node ... should not be modified under most circumstances" (bevy_ui, `src/ui_node.rs:20-22`) |
/// | `ComputedStackIndex` | "Automatically calculated in `UiSystems::Stack`" (bevy_ui, `src/stack.rs:16`) |
/// | `ContentSize` | "a node where its size is based on its content", measured by the text and image systems (bevy_ui, `src/measurement.rs:137-141`) |
/// | `ImageNodeSize` | "The size of the image's texture ... updated automatically by `update_image_content_size_system`" (bevy_ui, `src/widget/image.rs:189-191`), which every `ImageNode` requires (`:17`) |
/// | `ComputedUiTargetCamera`, `ComputedUiRenderTargetInfo` | "Derived information about the camera target for this UI node ... Updated in `UiSystems::Prepare`" (bevy_ui, `src/ui_node.rs:3011-3016`, `:3035`) |
/// | `UiGlobalTransform` | "updated from `UiTransform` and `Node` in `ui_layout_system`" (bevy_ui, `src/ui_transform.rs:196-197`) |
/// | `CalculatedClip` | "The calculated clip of the node" (bevy_ui, `src/ui_node.rs:2406`) |
/// | `TextNodeFlags` | "Used internally by `measure_text_system` and `text_system`" (bevy_ui, `src/widget/text.rs:31`) |
/// | `ComputedTextBlock` | "Automatically updated by 2d and UI text systems" (bevy_text, `src/text.rs:36`) |
/// | `TextLayoutInfo` | "Generated via `TextPipeline::update_text_layout_info`" (bevy_text, `src/pipeline.rs:470`) |
/// | `Hovered` | whether the pointer is over the entity, kept "up to date" by picking (bevy_picking, `src/hover.rs:334`); a document's elements are each given one to be styled by `:hover` ([`crate::ui::style`]) |
///
/// `PreviousGlobalTransform`, `Clusters` and `PreviousViewData` do not derive `Reflect`, which is
/// why the list is of types rather than type data: a type with no registration has nowhere to carry
/// a mark.
///
/// # And what styles a document
///
/// bevy_flair keeps what it works out of an element's styles on the element - its type name, its
/// classes and attributes as it reads them, the sheet that styles it, the rules that apply and
/// the values they give (bevy_flair_style 0.8.1, `src/components.rs`) - and makes all of it again
/// as the element is styled. A document keeps its classes and its sheets in components of the
/// engine's own ([`crate::ui::UiClasses`], [`crate::ui::UiStyleSheets`]), so each of flair's is
/// computed: found by its crate's name, as there are too many to list and they change from one
/// release to the next.
///
/// # And one the engine decides
///
/// `RenderTarget` is on the list too, as the engine's statement rather than Bevy's. It is where a
/// camera draws, a component of its own that every `Camera` requires (bevy_camera 0.19.1,
/// `src/camera.rs:376-383` and `:892`), and in this engine whoever shows the world decides it: a
/// game on its own draws into the window it opened, which is the default, and an editor points
/// every one of the game's cameras at its Game view at every frame (see
/// [`crate::render::GameView`]). An edit in the inspector would last until that frame, and a scene
/// that kept it would keep the editor's texture. What it costs is a camera drawing into an image of
/// the game's own, which a scene could not hold anyway, having no way to name one.
///
/// `CameraRenderGraph` is too: which of Bevy's render graphs a camera runs, which its being a 3D or a
/// 2D camera gives it (bevy_core_pipeline 0.19.1, `src/core_3d/mod.rs:105-107`,
/// `src/core_2d/mod.rs:54-56`); a person picks it by picking the camera, and it is not reflected.
///
/// `RenderLayers` is the engine's statement too: what an entity is drawn on and a camera draws,
/// which the engine works out from the entity's layer and the camera's culling mask whenever either
/// changes ([`crate::layer`]), so a scene keeps those and leaves it out.
///
/// So are Bevy's `Skybox` and `EnvironmentMapLight`, which the engine gives a camera from its own
/// [`Skybox`](crate::skybox::Skybox) while its cubemap and its light are in hand
/// ([`crate::skybox`]): a scene keeps the engine's, which names its file.
///
/// `CameraMainTextureUsages` is the engine's statement too: what the GPU may do with a camera's
/// main texture, flags every `Camera` requires (bevy_camera 0.19.1, `src/camera.rs:376-383` and
/// `:1044-1047`) that the renderer's defaults fill in. Its type is opaque to reflection, so no
/// scene could hold it, and nothing a person picks in an inspector is in it.
///
/// # And what an animator is given
///
/// Bevy's animation player, its graph, its transitions, the id each entity under it is moved by
/// and the animator that moves it, a mesh's skin and the bounds that follow its joints: each is
/// what the engine gives an [`Animator`](crate::animation::Animator), and what is under it, from
/// the animator and the names below it ([`crate::animation`]), so a scene keeps the animator and
/// leaves them out. Bevy's own glTF loader adds the same for a scene it spawns (bevy_gltf 0.19.1,
/// `src/loader/mod.rs:1088-1110` and `:1554-1560`).
///
/// With them, what the engine keeps of an animator itself: the graph its clips are nodes of, a clip
/// played on it before it was one, and the marks that have it find what it moves and bind a skin
/// again. None of them is reflected, so a scene could not hold them and Play's snapshot could not
/// copy them; without them here, a save and every Play named them as lost, when the animator makes
/// them again.
///
/// # And what shows a panel
///
/// What the engine makes to show a [`UiPanel`](crate::ui::panel::UiPanel)'s document in the world -
/// the camera drawing it, its pictures and what shows them - is kept on the panel
/// ([`PanelParts`](crate::ui::panel::PanelParts)), and made again for a panel without it, or whose
/// camera is gone. It holds the pictures and is not reflected, so every Play named it as lost, and
/// every Delete and Duplicate of a panel, when nothing was.
fn bevy_computed() -> [TypeId; 54] {
    use bevy_camera::primitives::{Aabb, CascadesFrusta, CubemapFrusta, Frustum, Sphere};
    use bevy_camera::visibility::{
        CascadesVisibleEntities, CubemapVisibleEntities, InheritedVisibility, ViewVisibility,
        VisibilityClass, VisibleEntities, VisibleMeshEntities,
    };
    use bevy_transform::components::{GlobalTransform, TransformTreeChanged};

    [
        TypeId::of::<GlobalTransform>(),
        TypeId::of::<TransformTreeChanged>(),
        TypeId::of::<InheritedVisibility>(),
        TypeId::of::<ViewVisibility>(),
        TypeId::of::<VisibilityClass>(),
        TypeId::of::<VisibleEntities>(),
        TypeId::of::<VisibleMeshEntities>(),
        TypeId::of::<CubemapVisibleEntities>(),
        TypeId::of::<CascadesVisibleEntities>(),
        TypeId::of::<Aabb>(),
        TypeId::of::<Frustum>(),
        TypeId::of::<Sphere>(),
        TypeId::of::<CubemapFrusta>(),
        TypeId::of::<CascadesFrusta>(),
        TypeId::of::<bevy_light::Cascades>(),
        TypeId::of::<bevy_pbr::PreviousGlobalTransform>(),
        TypeId::of::<bevy_render::sync_world::RenderEntity>(),
        // Not `ChildOf`, which is the side of the hierarchy a person sets.
        TypeId::of::<bevy_ecs::hierarchy::Children>(),
        TypeId::of::<bevy_light::cluster::Clusters>(),
        TypeId::of::<bevy_core_pipeline::prepass::PreviousViewData>(),
        TypeId::of::<bevy_render::sync_world::SyncToRenderWorld>(),
        TypeId::of::<bevy_camera::RenderTarget>(),
        TypeId::of::<bevy_camera::CameraMainTextureUsages>(),
        TypeId::of::<bevy_render::camera::CameraRenderGraph>(),
        TypeId::of::<bevy_animation::AnimationPlayer>(),
        TypeId::of::<bevy_animation::graph::AnimationGraphHandle>(),
        TypeId::of::<bevy_animation::transition::AnimationTransitions>(),
        TypeId::of::<bevy_animation::AnimationTargetId>(),
        TypeId::of::<bevy_animation::AnimatedBy>(),
        TypeId::of::<bevy_mesh::skinning::SkinnedMesh>(),
        TypeId::of::<bevy_camera::visibility::DynamicSkinnedMeshBounds>(),
        // Bevy's weights of a model's blend shapes, kept to the engine's list of them; see
        // `crate::shapes`.
        TypeId::of::<bevy_mesh::morph::MorphWeights>(),
        TypeId::of::<bevy_mesh::morph::MeshMorphWeights>(),
        TypeId::of::<crate::shapes::ShapesLinked>(),
        TypeId::of::<crate::animation::Played>(),
        TypeId::of::<crate::animation::PlayLater>(),
        TypeId::of::<crate::animation::Retarget>(),
        TypeId::of::<crate::animation::SkinPending>(),
        TypeId::of::<crate::ui::panel::PanelParts>(),
        TypeId::of::<bevy_ui::ComputedNode>(),
        TypeId::of::<bevy_ui::ComputedStackIndex>(),
        TypeId::of::<bevy_ui::ContentSize>(),
        TypeId::of::<bevy_ui::widget::ImageNodeSize>(),
        TypeId::of::<bevy_ui::ComputedUiTargetCamera>(),
        TypeId::of::<bevy_ui::ComputedUiRenderTargetInfo>(),
        TypeId::of::<bevy_ui::UiGlobalTransform>(),
        TypeId::of::<bevy_ui::CalculatedClip>(),
        TypeId::of::<bevy_ui::widget::TextNodeFlags>(),
        TypeId::of::<bevy_text::ComputedTextBlock>(),
        TypeId::of::<bevy_text::TextLayoutInfo>(),
        TypeId::of::<bevy_picking::hover::Hovered>(),
        // Worked out from an entity's layer and a camera's mask of them; see `crate::layer`.
        TypeId::of::<bevy_camera::visibility::RenderLayers>(),
        // Worked out from a camera's own Skybox; see `crate::skybox`.
        TypeId::of::<bevy_light::Skybox>(),
        TypeId::of::<bevy_light::EnvironmentMapLight>(),
    ]
}

/// Whether a component is one of bevy_flair's, by its type's name: what it works out styling an
/// element (see the list's notes).
pub(crate) fn is_flairs(name: &str) -> bool {
    name.starts_with("bevy_flair")
}

/// Whether the component is one Bevy or a plugin works out for itself.
///
/// On Bevy's list above, or marked [`ReflectComputed`] in the world's type registry. `false` for
/// anything with no Rust type: a component declared from C# is the game's own, and a game that
/// computes one knows it does.
pub fn is_computed(world: &World, component: ComponentId) -> bool {
    let Some(info) = world.components().get_info(component) else {
        return false;
    };

    // And what bevy_flair keeps of an element's styles.
    info.type_id().is_some_and(|type_id| is_computed_type(world, type_id))
        || is_flairs(&info.name().to_string())
}

/// [`is_computed`], for a type this world may not have registered as a component yet - which is
/// what the list of components that can be added asks about.
pub fn is_computed_type(world: &World, type_id: TypeId) -> bool {
    if bevy_computed().contains(&type_id) {
        return true;
    }

    world.get_resource::<AppTypeRegistry>().is_some_and(|registry| {
        let registry = registry.read();
        registry.get_type_data::<ReflectComputed>(type_id).is_some()
            || registry.get(type_id).is_some_and(|known| is_flairs(known.type_info().type_path()))
    })
}

/// The fields inside a component a person sets that Bevy works out for itself, by path.
///
/// The list above is of whole components. This is the same question one level down, for a
/// component that holds both: a camera's `is_active` and `order` are somebody's to set, and beside
/// them sits what Bevy computes from them at every frame.
///
/// | Component | Field | Upstream's own statement |
/// | :--- | :--- | :--- |
/// | `Camera` | `computed` | "Computed values for this camera, such as the projection matrix and the render target size" (bevy_camera 0.19.1, `src/camera.rs:392`) |
/// | `Projection` | `Perspective.aspect_ratio` | "Bevy's `camera_system` automatically updates this value when the aspect ratio of the associated window changes" (bevy_camera 0.19.1, `src/projection.rs:291-292`) |
/// | `Projection` | `Orthographic.area` | "Bevy's `camera_system` automatically updates this value when the viewport is resized ... `area` should not be manually modified" (`:628-630`) |
/// | `Sprite` | `custom_size` | The engine's own: the size a sprite is given, or its image's over its Pixels Per Unit (`crate::sprite::SpriteSize`) |
/// | `PixelPerfectCamera` | `scale` | The engine's own: how many of the screen's pixels each art pixel is drawn as, from where it is shown (`crate::pixel_camera`) |
///
/// A path covers everything under it, so `computed` is also `computed.clip_from_view.x_axis.x` and
/// `computed.target_info`; see [`covers`]. A scene leaves them out without a note, for the reason
/// it leaves a computed component out, and the inspector shows them, without letting them be
/// edited, only in its Debug view.
///
/// **A field inside an enum is named as a scene writes it**: the enum's path, the variant's name,
/// then the field inside the variant - `Perspective.aspect_ratio` in `Projection`, which is the
/// enum itself, for `{"Perspective":{"aspect_ratio":1.6}}`. It is Bevy's only while the enum holds
/// that variant; see [`inside`]. And Bevy does work both out again: `camera_system` updates a
/// projection when its camera is added and whenever the projection changes (bevy_render 0.19.1,
/// `src/camera.rs:389-390` and `:429`), so a value set by hand does not outlast the next frame.
pub fn computed_fields(world: &World, component: ComponentId) -> &'static [&'static str] {
    let Some(type_id) = world.components().get_info(component).and_then(|info| info.type_id())
    else {
        return &[];
    };

    if type_id == TypeId::of::<bevy_camera::Camera>() {
        &["computed"]
    } else if type_id == TypeId::of::<bevy_camera::Projection>() {
        &["Perspective.aspect_ratio", "Orthographic.area"]
    } else if type_id == TypeId::of::<bevy_sprite::Sprite>() {
        // The engine's, not Bevy's: worked out at every frame from the size the sprite is given or
        // its image's Pixels Per Unit (`crate::sprite::SpriteSize`).
        &["custom_size"]
    } else if type_id == TypeId::of::<crate::pixel_camera::PixelPerfectCamera>() {
        // The engine's too: worked out from where the camera's picture is shown.
        &["scale"]
    } else {
        &[]
    }
}

/// Of `paths`, those inside the enum at `choice`, each as a path inside that enum's value - the
/// variant's name, then the field: `Perspective.aspect_ratio` for `Projection`, which is the enum
/// itself, and `Some.value` of `mode.Some.value` for an enum at `mode`.
pub fn inside<'a>(paths: &[&'a str], choice: &str) -> Vec<&'a str> {
    paths
        .iter()
        .filter_map(|path| {
            if choice.is_empty() {
                return Some(*path);
            }

            path.strip_prefix(choice)?.strip_prefix('.')
        })
        .filter(|path| path.contains('.'))
        .collect()
}

/// [`computed_fields`]' answer as a JSON array of paths, which is how it crosses the boundary.
pub fn fields_json(paths: &[&str]) -> String {
    serde_json::to_string(paths).expect("a list of strings always writes as JSON")
}

/// Whether a field's path is `prefix` or lies under it: `computed` covers `computed.target_info`
/// and not `computed_twice`.
pub fn covers(prefix: &str, path: &str) -> bool {
    path.strip_prefix(prefix).is_some_and(|rest| rest.is_empty() || rest.starts_with('.'))
}

#[cfg(test)]
mod tests {
    use super::*;

    /// The flags of what the GPU may do with a camera's main texture, which every camera brings, are
    /// left to the renderer; a camera's exposure, which a person sets, is not.
    #[test]
    fn a_cameras_texture_usages_are_the_renderers() {
        let world = World::new();
        assert!(is_computed_type(&world, TypeId::of::<bevy_camera::CameraMainTextureUsages>()));
        assert!(!is_computed_type(&world, TypeId::of::<bevy_camera::Exposure>()));
    }

    /// A camera's own values are somebody's and what Bevy works out from them is Bevy's, one level
    /// down from the whole components the list holds.
    #[test]
    fn a_camera_s_computed_values_are_bevy_s_and_the_rest_are_not() {
        let mut world = World::new();
        let camera = world.register_component::<bevy_camera::Camera>();
        let transform = world.register_component::<bevy_transform::components::Transform>();

        assert_eq!(computed_fields(&world, camera), ["computed"]);
        assert!(computed_fields(&world, transform).is_empty());
        let pixel = world.register_component::<crate::pixel_camera::PixelPerfectCamera>();
        assert_eq!(computed_fields(&world, pixel), ["scale"], "the engine's own");
        assert!(computed_fields(&world, ComponentId::new(usize::MAX)).is_empty());

        assert!(covers("computed", "computed"));
        assert!(covers("computed", "computed.clip_from_view.x_axis.x"));
        assert!(!covers("computed", "computed_twice"));
        assert!(!covers("computed", "is_active"));

        assert_eq!(fields_json(&["computed"]), r#"["computed"]"#);
        assert_eq!(fields_json(&[]), "[]");
    }

    /// A projection's shape is Bevy's while it is the variant Bevy shapes it in, and is named
    /// inside the enum as a scene writes it; what a choice at a path holds is found under it.
    #[test]
    fn a_projection_s_shape_is_bevy_s_inside_its_variant() {
        let mut world = World::new();
        let projection = world.register_component::<bevy_camera::Projection>();

        let paths = computed_fields(&world, projection);
        assert_eq!(paths, ["Perspective.aspect_ratio", "Orthographic.area"]);
        assert_eq!(inside(paths, ""), ["Perspective.aspect_ratio", "Orthographic.area"]);

        assert_eq!(inside(&["mode.Some.value", "mode", "moded.Some.x"], "mode"), ["Some.value"]);
        assert!(inside(&["computed"], "").is_empty());
        assert!(inside(&["computed"], "computed.target_info").is_empty());
    }

    /// The size of an element's image's texture is Bevy's to measure, so taking the image off takes
    /// it too; the image is somebody's.
    #[test]
    fn an_images_measured_size_is_bevy_s() {
        let mut world = World::new();
        let size = world.register_component::<bevy_ui::widget::ImageNodeSize>();
        let image = world.register_component::<bevy_ui::widget::ImageNode>();

        assert!(is_computed(&world, size));
        assert!(!is_computed(&world, image));
    }

    /// Where a camera draws is decided by whoever shows the world, so a scene does not keep it.
    #[test]
    fn where_a_camera_draws_is_not_a_scene_s() {
        let mut world = World::new();
        let target = world.register_component::<bevy_camera::RenderTarget>();
        let camera = world.register_component::<bevy_camera::Camera>();

        assert!(is_computed(&world, target));
        assert!(!is_computed(&world, camera));
    }
}
