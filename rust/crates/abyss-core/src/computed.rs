//! Which components Bevy computes itself, rather than a person setting them.
//!
//! Much of what an entity carries is computed by Bevy every frame from something else:
//! `ViewVisibility` is whether a camera saw the entity this frame, `InheritedVisibility` its
//! parent's visibility combined with its own, `Aabb` its mesh's bounds. Edited in the Inspector,
//! such a value is overwritten next frame; saved in a scene, it changes the file whenever the
//! camera moves. `Aabb` is worse: Bevy adds it to a mesh that lacks one and never updates it - "It
//! won't be updated automatically if the space occupied by the entity changes" (bevy_camera 0.20.1,
//! `src/primitives.rs:53`) - so saved bounds loaded after a reimport would cull the new model by
//! the old one's box.
//!
//! Bevy does not mark these: its own scene saving takes every reflected component and leaves
//! filtering to the caller (bevy_world_serialization 0.20.1, `src/dynamic_world_builder.rs:22`),
//! and nothing in the reflection data says "computed". So this module is a list, each entry cited
//! to Bevy's own statement that the component is maintained for you.
//!
//! # A plugin marks its own
//!
//! The list covers only Bevy. A plugin marks its computed components with type data, which is how
//! Bevy's reflection carries every other fact about a type:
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
//! `#[reflect(Computed)]` puts [`ReflectComputed`] on the type's registration, where
//! [`is_computed`] reads it. A game can mark another crate's type the same way, through the
//! registry, without editing the plugin.
//!
//! # What "computed" decides
//!
//! A scene omits the component without a note, since Bevy recreates it, and the Inspector shows it
//! read-only, since an edit would not last. Neither means writing it is unsafe: the write gate is
//! about bytes, this is about whose value it is. Play's snapshot keeps it where it can and says
//! nothing where it cannot, since nothing is lost (`crate::snapshot`).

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
/// All of them are 0.20.1:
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
/// | `Clusters` | "The cluster geometry generated by `ClusterConfig`" (bevy_light, `src/cluster/mod.rs:141`), which every `Camera3d` requires (`src/lib.rs:171`) |
/// | `PreviousViewData` | "View matrices from the previous frame" (bevy_core_pipeline, `src/prepass/mod.rs:98`), written each frame by `update_previous_view_data` (bevy_pbr, `src/prepass/mod.rs:196-211`) |
/// | `SyncToRenderWorld` | "automatically added as a required component by `ExtractComponentPlugin` and `SyncComponentPlugin`" (bevy_render, `src/sync_world.rs:113`) |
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
/// why the list holds types rather than type data: a type without a registration has nowhere to
/// carry a mark.
///
/// # Styling
///
/// bevy_flair keeps what it computes of an element's styles on the element (its type name, its
/// classes and attributes as read, its stylesheet, the matching rules and their values;
/// bevy_flair_style 0.8.1, `src/components.rs`) and rebuilds it whenever the element is styled. A
/// document keeps its classes and stylesheets in the engine's own components
/// ([`crate::ui::UiClasses`], [`crate::ui::UiStyleSheets`]), so all of flair's are computed,
/// matched by crate name, since there are too many to list and they change between releases.
///
/// # The engine's own entries
///
/// `RenderTarget`, where a camera draws, is a component every `Camera` requires
/// (bevy_camera 0.20.1, `src/camera.rs:377-384` and `:893`), and here whoever shows the world
/// decides it: a standalone game draws into its window, the default, and an editor points every
/// game camera at its Game view each frame (see [`crate::render::GameView`]). An Inspector edit
/// would last only until then, and a scene keeping it would keep the editor's texture. The cost is
/// that a camera cannot be saved drawing into a game image, which a scene could not name anyway.
///
/// `CameraRenderGraph`, the render graph a camera runs, follows from being a 3D or 2D camera
/// (bevy_core_pipeline 0.20.1, `src/core_3d/mod.rs:105-107`, `src/core_2d/mod.rs:52-54`), and is
/// not reflected. `RenderLayers` is computed by the engine from the entity's layer and the camera's
/// culling mask ([`crate::layer`]), which a scene keeps instead. Bevy's `Skybox` and
/// `EnvironmentMapLight` are given by the engine from its own [`Skybox`](crate::skybox::Skybox)
/// once its cubemap and light are loaded ([`crate::skybox`]), and a scene keeps the engine's, which
/// names its file. `CameraMainTextureUsages`, the GPU usage flags of a camera's main texture that
/// every `Camera` requires (bevy_camera 0.20.1, `src/camera.rs:377-384` and `:1046-1049`), is
/// filled by the renderer's defaults and opaque to reflection.
///
/// # Animation
///
/// Bevy's animation player, its graph and transitions, the target id and animator of each entity it
/// moves, a mesh's skin and the bounds that follow its joints are all given by the engine from an
/// [`Animator`](crate::animation::Animator) and the names below it ([`crate::animation`]), so a
/// scene keeps the animator and omits them; Bevy's glTF loader adds the same to a scene it spawns
/// (bevy_gltf 0.20.1, `src/loader/mod.rs:1105-1127` and `:1565-1571`). So are the engine's own
/// animator state (its clip graph, a clip played before it was an animator, and the markers that
/// let it find its targets and rebind a skin), none of which is reflected, so a save or a Play
/// would otherwise report them lost although the animator recreates them.
///
/// # UI panels
///
/// What the engine makes to show a [`UiPanel`](crate::ui::panel::UiPanel)'s document in the world
/// (its camera, images and what displays them) is kept on the panel
/// ([`PanelParts`](crate::ui::panel::PanelParts)) and remade for a panel without it, or whose
/// camera is gone. It holds the images and is not reflected, so otherwise every Play, Delete and
/// Duplicate of a panel would report it lost.
fn bevy_computed() -> [TypeId; 41] {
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
        // Worked out from an entity's layer and a camera's mask of them; see `crate::layer`.
        TypeId::of::<bevy_camera::visibility::RenderLayers>(),
        // Worked out from a camera's own Skybox; see `crate::skybox`.
        TypeId::of::<bevy_light::Skybox>(),
        TypeId::of::<bevy_light::EnvironmentMapLight>(),
    ]
}

/// The interface's entries of [`bevy_computed`]'s list, in a game built with it.
#[cfg(feature = "ui")]
fn ui_computed() -> [TypeId; 13] {
    [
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
    ]
}

/// None: a game built without the interface has none of its components.
#[cfg(not(feature = "ui"))]
fn ui_computed() -> [TypeId; 0] {
    []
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
    if bevy_computed().contains(&type_id) || ui_computed().contains(&type_id) {
        return true;
    }

    world.get_resource::<AppTypeRegistry>().is_some_and(|registry| {
        let registry = registry.read();
        registry.get_type_data::<ReflectComputed>(type_id).is_some()
            || registry.get(type_id).is_some_and(|known| is_flairs(known.type_info().type_path()))
    })
}

/// The fields Bevy computes inside a component a person sets, by path.
///
/// The list above is of whole components; this is the same question for a component holding both,
/// such as a camera, whose `is_active` and `order` are set by a person while Bevy computes the
/// fields beside them every frame.
///
/// | Component | Field | Upstream's own statement |
/// | :--- | :--- | :--- |
/// | `Camera` | `computed` | "Computed values for this camera, such as the projection matrix and the render target size" (bevy_camera 0.20.1, `src/camera.rs:393`) |
/// | `Projection` | `Perspective.aspect_ratio` | "Bevy's `camera_system` automatically updates this value when the aspect ratio of the associated window changes" (bevy_camera 0.20.1, `src/projection.rs:292-293`) |
/// | `Projection` | `Orthographic.area` | "Bevy's `camera_system` automatically updates this value when the viewport is resized ... `area` should not be manually modified" (`:628-630`) |
/// | `Sprite` | `custom_size` | The engine's own: the size a sprite is given, or its image's over its Pixels Per Unit (`crate::sprite::SpriteSize`) |
/// | `PixelPerfectCamera` | `scale` | The engine's own: how many of the screen's pixels each art pixel is drawn as, from where it is shown (`crate::pixel_camera`) |
///
/// A path covers everything under it, so `computed` also covers `computed.clip_from_view.x_axis.x`
/// and `computed.target_info`; see [`covers`]. A scene omits them without a note, as it omits a
/// computed component, and the Inspector shows them read-only, only in its Debug view.
///
/// A field inside an enum is named as a scene writes it: the enum's path, the variant's name, then
/// the field (`Perspective.aspect_ratio` in `Projection`, itself the enum, for
/// `{"Perspective":{"aspect_ratio":1.6}}`). It is computed only while the enum holds that variant;
/// see [`inside`]. Bevy does recompute both: `camera_system` updates a projection when its camera
/// is added and whenever the projection changes (bevy_render 0.20.1, `src/camera.rs:392-393` and
/// `:432`), so a hand-set value does not outlast the next frame.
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

    /// The flags of what the GPU may do with a camera's main texture, which every camera brings,
    /// are left to the renderer; a camera's exposure, which a person sets, is not.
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
