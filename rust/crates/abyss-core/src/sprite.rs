//! 2D: Bevy's sprites, drawn by a 2D camera (a game's, and one the engine keeps beside the Scene
//! panel's), and the white shapes a sprite can be made with before there is art for it.
//!
//! # Bevy's own
//!
//! A sprite is an entity carrying Bevy's `Sprite` (bevy_sprite 0.20.1, `src/sprite.rs:17`) and the
//! `Anchor` it requires (`:303`). Bevy draws sprites batched, and only through a 2D camera: they
//! are queued into the `Transparent2d` phase (bevy_sprite_render 0.20.1,
//! `src/render/mod.rs:421-505`), which a view has only when its camera is a `Camera2d`
//! (bevy_core_pipeline 0.20.1, `src/core_2d/mod.rs:396`). So a game shows its sprites through a 2D
//! camera of its own, and what it draws in 2D lies over what it draws in 3D.
//!
//! [`install`] adds Bevy's `SpritePlugin` to every world with assets: it computes a sprite's
//! bounds and needs no GPU, so a world without a renderer holds, copies and saves sprites like one
//! that draws. [`install_rendering`] adds the renderer's half, and [`spawn_camera`] the Scene
//! panel's 2D camera.
//!
//! # The Scene panel's 2D camera
//!
//! The Scene panel's camera is 3D ([`crate::render::EngineCamera`]), so the engine keeps a 2D one
//! beside it, [`EngineCamera2d`], drawing after it into the same target and clearing nothing.
//! [`follow`] copies the 3D camera to it every frame (position, projection, viewport, render
//! layers and whether it is active), so whatever moves, aims, confines or turns off the engine's
//! camera does the same to this one, and nothing new crosses the boundary for it.
//!
//! Perspective works as well as orthographic: Bevy's sprite shader places a sprite with the view's
//! whole projection (bevy_sprite_render 0.20.1, `src/render/sprite.wesl:44`) and sorts sprites by
//! Z (`src/render/mod.rs:502`), assuming neither. So the Scene panel's 3D view shows a scene's
//! sprites as its 2D view does.
//!
//! # Its image, kept as a choice
//!
//! A sprite's image is a handle, which bytes from the editor cannot create and Bevy's reflection
//! cannot serialize. So the engine keeps it as one more of the component's choices
//! ([`crate::choice`]), at [`IMAGE_CHOICE`]: `null` for none, `{"shape":"Circle"}` for one of the
//! engine's shapes, and `{"image":"sprites/hero.png","guid":"..."}` for a file, found by its id
//! through the asset index first and by its path where the index does not know it, as a material
//! file's images are. A scene saves it, an instance overrides it, a copy carries it, and the
//! Inspector changes it like any enum, written whole ([`image_choice`], [`choose_image`]). A file
//! cut into slices also names the slice it shows, `"slice"`, by its id ([`sheet`]).
//!
//! # Its material
//!
//! A sprite can be drawn with a material file whose shader is a sprite's, through Bevy's own
//! drawing of it, extended by the shader: kept beside it, in [`material::SpriteShading`], as one
//! more choice; see [`material`].
//!
//! # Its order among cameras
//!
//! Its order is 1: after the engine's 3D camera (0) and before the in-game UI's (2) and the
//! editor's own (3), so a sprite draws over the scene and under every panel. Being the engine's,
//! it is never sent to the Game view ([`crate::render::GameView`]), and it turns off when the 3D
//! one does, by following it.
//!
//! # Five shapes
//!
//! A Square, a Circle, a Capsule, a Triangle and a Hexagon ([`Shape`]): white, so a sprite's Color
//! tints them, 128 pixels across (a pixel per unit, as Bevy's 2D camera shows them), with edges
//! softened over a pixel. A scene names one by its type, as it names one of the engine's meshes,
//! and any world with assets makes it the first time it is asked for
//! ([`crate::asset::AssetRegistry::shape_image`]), so a built game draws the same square the
//! editor did.
//!
//! # Sliced and Tiled at the image's own size
//!
//! Bevy draws a Sliced or Tiled sprite through a material made from the sprite, which measures the
//! corners and tiles against the image in pixels and the sprite in world units
//! (bevy_sprite_render 0.20.1, `src/sprite_mesh/sprite_mesh_material.rs:239-290`), as though a
//! pixel were a unit. Left alone, a sliced sprite's corners grow as it is stretched, up to a unit
//! per pixel, and a tile is a hundred times the image. [`scale_slices`] gives each such material
//! the sprite's values in world units, divided by its pixels per unit, while the sprite keeps them
//! as given: Max Corner Scale 1 keeps the corners at most their size in the image, and a stretch
//! of 1 tiles at the image's own size.

use bevy_app::App;
use bevy_camera::visibility::RenderLayers;
use bevy_camera::{Camera, Camera2d, ClearColorConfig, Projection, RenderTarget, Viewport};
use bevy_ecs::component::ComponentId;
use bevy_ecs::prelude::*;
use bevy_image::Image;
use bevy_math::Vec2;
use bevy_reflect::Reflect;
use bevy_reflect::std_traits::ReflectDefault;
use bevy_sprite::Sprite;
use bevy_transform::components::Transform;

use crate::engine::EngineOwned;
use crate::render::EngineCamera;

pub mod material;
pub mod preview;
pub(crate) mod shape;
pub mod sheet;
mod sorting;

pub(crate) use shape::hit;
pub use shape::{shows_at, world_triangles};
pub(crate) use sorting::render::sort_by_keys;
pub use sorting::{
    DEFAULT_LAYER, DrawKey, DrawOrder, SortAxis, SortingGroup, SortingLayer, SortingLayers,
    SortingOrder, draw_key, draw_order,
};

/// Where the Scene panel's 2D camera draws among the cameras drawing into one window: after the
/// engine's 3D camera, before the in-game interface's and the editor's own.
pub const ENGINE_2D_ORDER: isize = 1;

/// How many of an image's pixels make a world unit where nothing says otherwise: a 64-pixel sprite
/// is 0.64 units across, and a unit is a meter to Physics 2D. An image of the Sprite type says its
/// own, its Pixels Per Unit, in its sheet ([`sheet::Sheet::pixels_per_unit`]).
pub const PIXELS_PER_UNIT: f32 = 100.0;

/// The size a sprite is given, in world units, or none for the size its image gives it: its pixels
/// over its Pixels Per Unit. What a scene keeps and the inspector's Size edits; Bevy's
/// `Sprite::custom_size`, which it draws by, is the engine's to work out from it
/// ([`size_sprites`]), as Bevy would otherwise draw an image a unit a pixel.
#[derive(Component, Reflect, Clone, Copy, Debug, Default, PartialEq)]
#[reflect(Component, Default, Debug, PartialEq)]
pub struct SpriteSize {
    /// The size given, or none for the image's own.
    pub size: Option<Vec2>,
}

/// The Scene panel's 2D camera, which draws a scene's sprites over what the engine's 3D camera
/// drew; see the module's notes.
#[derive(Resource, Debug, Clone, Copy)]
pub struct EngineCamera2d {
    /// The camera [`install_rendering`] spawned.
    pub entity: Entity,
}

/// Adds Bevy's sprites to a world with assets: the component, its pivot and the bounds Bevy works
/// out for it, none of which needs a GPU. Safe to call more than once.
pub(crate) fn install(app: &mut App) {
    if !app.is_plugin_added::<bevy_sprite::SpritePlugin>() {
        app.add_plugins(bevy_sprite::SpritePlugin);
    }

    // A nine-sliced sprite's slicer has a default (bevy_sprite 0.20.1,
    // `src/texture_slice/slicer.rs:47-56`) that its reflection does not say it has (`:12-13`), so
    // a sprite could not be made Sliced from the inspector's Draw Mode, which starts a variant from
    // its fields' defaults (`crate::choice`).
    app.register_type_data::<bevy_sprite::TextureSlicer, ReflectDefault>();

    // What of a sprite's image shows, read once an image at a time for picking it and outlining it,
    // and let go of in the frame the image changes: after `PostUpdate`, where Bevy says so
    // (bevy_asset 0.20.1, `src/lib.rs:678-683`).
    app.init_resource::<shape::SpriteAlpha>();
    app.add_systems(bevy_app::Last, shape::forget_changed);

    // Where each sprite is drawn among the others.
    sorting::install(app);

    // The material file each is drawn with, if any.
    material::install(app);

    // The slices of the images cut into them, and how many of each image's pixels make a unit.
    sheet::install(app);

    // The size each is drawn at, in world units, before Bevy bounds it.
    if !app.world().contains_resource::<SizesSprites>() {
        use bevy_ecs::schedule::IntoScheduleConfigs;

        app.init_resource::<SizesSprites>();
        app.register_type::<SpriteSize>();
        app.register_required_components::<Sprite, SpriteSize>();
        // After what animates a sprite's image or slice, and a stand-in's copy of it; and before
        // the assets' events, as Bevy makes a sprite's mesh material from it (bevy_sprite_render
        // 0.20.1, `src/sprite_mesh/mod.rs:47-55`) in an order of its own with this one.
        let sized = size_sprites
            .after(crate::animation::AnimatorsSettled)
            .after(preview::follow)
            .before(bevy_camera::visibility::VisibilitySystems::CalculateBounds)
            .before(bevy_asset::AssetEventSystems);
        // After a panel's sprite is made, and the interface is laid out, whose systems take the
        // world as this does.
        #[cfg(feature = "ui")]
        let sized = sized.after(crate::ui::panel::make).after(bevy_ui::UiSystems::Layout);
        app.add_systems(bevy_app::PostUpdate, sized);
    }

    // A sprite drawn at another frame while the editor previews a clip on it.
    preview::install(app);
}

/// Adds Bevy's sprite renderer to a world that draws: before the render world is taken out of the
/// app, as everything that adds to it is; the camera comes once the engine's 3D camera is there,
/// from [`spawn_camera`].
pub(crate) fn install_rendering(app: &mut App) {
    install(app);
    app.add_plugins(bevy_sprite_render::SpriteRenderPlugin);
    sorting::render::install(app);
    material::install_rendering(app);
    // After Bevy has given each sprite its material in `PostUpdate`, and before the frame is
    // extracted, which copies a material as it is then: so a sprite is drawn with its corners and
    // tiles in units the frame its material is made.
    app.add_systems(bevy_app::Last, scale_slices);
}

/// Gives the material of each Sliced or Tiled sprite the sprite's corner scale and stretches in
/// world units, over its image's pixels per unit; see the module's notes. Worked out from the
/// sprite's own values each time and written only where they differ, so a material is never scaled
/// twice and one shared by sprites of one image is written once. A value of none or less counts as
/// one: a new Tiled sprite's stretch is zero, which Bevy would divide by. A sprite drawn with a
/// material file is drawn with Bevy's material extended ([`material`]), whose own part is scaled the
/// same.
pub(crate) fn scale_slices(
    sprites: Query<(
        &Sprite,
        &bevy_sprite_render::MeshMaterial2d<bevy_sprite_render::SpriteMeshMaterial>,
    )>,
    shaded_sprites: Query<(
        &Sprite,
        &bevy_sprite_render::MeshMaterial2d<crate::shading::sprite::ShadedSprite>,
    )>,
    images: Option<Res<bevy_asset::Assets<Image>>>,
    sheets: Option<Res<sheet::SpriteSheets>>,
    mut materials: ResMut<bevy_asset::Assets<bevy_sprite_render::SpriteMeshMaterial>>,
    mut shaded: Option<ResMut<bevy_asset::Assets<crate::shading::sprite::ShadedSprite>>>,
) {
    let wanted = |sprite: &Sprite| {
        if !sprite.image_mode.uses_slices() {
            return None;
        }
        let loaded =
            images.as_deref().and_then(|images| images.get(&sprite.image)).map(Image::size_f32)?;
        // One way: Bevy's corner scale and stretches are one number for both.
        let per_pixel = sheets.as_deref().map_or(1.0 / PIXELS_PER_UNIT, |sheets| {
            sheets.units_per_pixel(sprite.image.id(), loaded).x
        });
        Some(in_units(&sprite.image_mode, per_pixel))
    };

    for (sprite, material) in &sprites {
        let Some(wanted) = wanted(sprite) else {
            continue;
        };
        if materials.get(&material.0).is_some_and(|made| made.image_mode != wanted)
            && let Some(mut made) = materials.get_mut(&material.0)
        {
            made.image_mode = wanted;
        }
    }

    let Some(shaded) = shaded.as_deref_mut() else {
        return;
    };
    for (sprite, material) in &shaded_sprites {
        let Some(wanted) = wanted(sprite) else {
            continue;
        };
        if shaded.get(&material.0).is_some_and(|made| made.base.image_mode != wanted)
            && let Some(mut made) = shaded.get_mut(&material.0)
        {
            made.base.image_mode = wanted;
        }
    }
}

/// A sprite's image mode with its corner scale and stretches multiplied by `per_pixel`, the world
/// units one of its image's pixels is; each of none or less as one.
pub(crate) fn in_units(
    mode: &bevy_sprite::SpriteImageMode,
    per_pixel: f32,
) -> bevy_sprite::SpriteImageMode {
    use bevy_sprite::{SliceScaleMode, SpriteImageMode, TextureSlicer};

    let scaled = |value: f32| if value > 0.0 { value * per_pixel } else { per_pixel };
    let tiles = |mode: SliceScaleMode| match mode {
        SliceScaleMode::Tile { stretch_value } => {
            SliceScaleMode::Tile { stretch_value: scaled(stretch_value) }
        }
        stretched => stretched,
    };
    match mode {
        SpriteImageMode::Tiled { tile_x, tile_y, stretch_value } => SpriteImageMode::Tiled {
            tile_x: *tile_x,
            tile_y: *tile_y,
            stretch_value: scaled(*stretch_value),
        },
        SpriteImageMode::Sliced(slicer) => SpriteImageMode::Sliced(TextureSlicer {
            border: slicer.border,
            center_scale_mode: tiles(slicer.center_scale_mode),
            sides_scale_mode: tiles(slicer.sides_scale_mode),
            max_corner_scale: scaled(slicer.max_corner_scale),
        }),
        other => other.clone(),
    }
}

/// Spawns the Scene panel's 2D camera as the twin of the engine's 3D one, `twin`, where it is and
/// projecting as it does, and keeps it as [`EngineCamera2d`].
pub(crate) fn spawn_camera(world: &mut World, twin: Entity) -> Entity {
    let transform = world.get::<Transform>(twin).copied().unwrap_or_default();
    let projection = world.get::<Projection>(twin).cloned();

    let mut camera = world.spawn((
        Camera2d,
        Camera {
            order: ENGINE_2D_ORDER,
            // Over what the 3D camera drew, which clearing would wipe.
            clear_color: ClearColorConfig::None,
            // Its samples hold the 3D camera's already, which draws nothing after them that a copy
            // of its picture would bring back, but while it draws volumetric fog or light shafts;
            // see [`follow`].
            msaa_writeback: bevy_camera::MsaaWriteback::Off,
            ..Default::default()
        },
        transform,
        RenderLayers::default(),
        EngineOwned,
    ));
    if let Some(projection) = projection {
        camera.insert(projection);
    }

    let camera = camera.id();
    world.insert_resource(EngineCamera2d { entity: camera });
    camera
}

/// A camera as [`follow`] keeps the twin to it: what it draws, where it is, how it projects, where
/// it draws to, what it sees, whether it draws volumetric fog, and whether it draws a sky, whose
/// sun may cast light shafts.
type Twinned<'a> = (
    &'a mut Camera,
    &'a mut Transform,
    &'a mut Projection,
    &'a mut RenderTarget,
    Option<&'a mut RenderLayers>,
    Has<bevy_light::VolumetricFog>,
    Has<crate::sky::Sky>,
);

/// Makes the Scene panel's 2D camera the engine's 3D camera's twin: where it is, how it projects,
/// where it draws, what it sees and whether it draws. Writes nothing that is already so.
///
/// While the 3D camera draws volumetric fog, or a sky whose sun casts light shafts, which the Scene
/// panel's Sky switch gives it (`crate::scene_sky`), the twin copies the 3D camera's picture into
/// its samples before it draws: Bevy draws the fog into the picture after the samples are resolved
/// (bevy_pbr 0.20.1, `src/volumetric_fog/render.rs:408-409`), and so are the shafts
/// (`crate::shafts`), and the twin's own resolve would draw over them. Any sun with Shafts above 0
/// counts, seen or not: a copy too many costs a frame's copy, one too few the shafts.
///
/// Before transforms are propagated and before Bevy works out what each camera sees, so the frame
/// the 3D camera moves in is the frame its twin draws from where it went.
pub(crate) fn follow(
    engine: Option<Res<EngineCamera>>,
    flat: Option<Res<EngineCamera2d>>,
    mut cameras: Query<Twinned>,
    suns: Query<&crate::sun::Sun, With<bevy_light::DirectionalLight>>,
) {
    let (Some(engine), Some(flat)) = (engine, flat) else {
        return;
    };
    let Ok(
        [
            (seen_by, placed, projected, aimed, layers, fogged, sky),
            (mut camera, mut transform, mut projection, mut target, twin_layers, ..),
        ],
    ) = cameras.get_many_mut([engine.entity, flat.entity])
    else {
        return;
    };

    if *transform != *placed {
        *transform = *placed;
    }

    if camera.is_active != seen_by.is_active {
        camera.is_active = seen_by.is_active;
    }
    let shafts = sky && suns.iter().any(|sun| sun.shafts > 0.0);
    let writeback = if fogged || shafts {
        bevy_camera::MsaaWriteback::Auto
    } else {
        bevy_camera::MsaaWriteback::Off
    };
    if camera.msaa_writeback != writeback {
        camera.msaa_writeback = writeback;
    }
    if !same_viewport(camera.viewport.as_ref(), seen_by.viewport.as_ref()) {
        camera.viewport = seen_by.viewport.clone();
    }

    // Bevy does not notice a camera's target changing (see `crate::render::set_target`), and a
    // projection written is how it is told; so the two go across together.
    if projected.is_changed() || aimed.is_changed() {
        *projection = projected.clone();
        *target = aimed.clone();
    }

    let wanted = layers.map(|layers| RenderLayers::clone(&layers)).unwrap_or_default();
    if let Some(mut twin_layers) = twin_layers
        && *twin_layers != wanted
    {
        *twin_layers = wanted;
    }
}

/// Where a `Sprite` keeps its image among its choices; see the module's notes.
pub const IMAGE_CHOICE: &str = "image";

/// Whether `component` is Bevy's `Sprite`.
pub(crate) fn is_sprite(world: &World, component: ComponentId) -> bool {
    crate::component::is_component::<Sprite>(world, component)
}

/// The image an entity's sprite draws, as a scene keeps it: `null` for none, the engine's shape by
/// its name, or the file it was read from, by its path and the identity the asset index knows it
/// by, and the slice of it it shows, by the slice's, or waits to show. `None` for an entity with no
/// sprite, and for an image the engine neither made nor read from a file, which nothing could find
/// again.
pub(crate) fn image_choice(
    world: &World,
    registry: &crate::asset::AssetRegistry,
    entity: Entity,
) -> Option<String> {
    let mut named = image_written(
        registry,
        &world.get_entity(entity).ok()?.get::<Sprite>()?.image,
        &bevy_asset::Handle::default(),
    )?;
    let Some(path) = named.get("image").and_then(serde_json::Value::as_str).map(str::to_owned)
    else {
        return Some(named.to_string());
    };
    let path = path.as_str();

    let slice = world.get_resource::<sheet::SpriteSheets>().and_then(|sheets| {
        let shown = world
            .get::<Sprite>(entity)?
            .texture_atlas
            .as_ref()
            .and_then(|atlas| sheets.slice_of(atlas))
            .filter(|(of, _)| *of == path)
            .map(|(_, slice)| slice.id);
        shown.or_else(|| sheets.waiting_for(entity).filter(|(of, _)| *of == path).map(|(_, id)| id))
    });
    if let (Some(id), Some(object)) = (slice, named.as_object_mut()) {
        object.insert("slice".to_owned(), sheet::id_text(id).into());
    }

    Some(named.to_string())
}

/// Whether two entities' sprites draw the same image and the same part of it, or neither has a
/// sprite: what tells a scene whether a load gives a sprite its image as it is, which reflection
/// cannot read (`crate::implied`).
pub(crate) fn same_image(world: &World, entity: Entity, other: Entity) -> bool {
    let drawn =
        |entity| world.get::<Sprite>(entity).map(|sprite| (&sprite.image, &sprite.texture_atlas));
    drawn(entity) == drawn(other)
}

/// An image as a scene keeps it, a sprite's and a UI element's alike: `null` for none - `none`, the
/// handle that draws nothing there - the engine's shape by its name, or the file it was read from,
/// by its path and the identity the asset index knows it by. `None` for an image the engine neither
/// made nor read from a file, which nothing could find again.
pub(crate) fn image_written(
    registry: &crate::asset::AssetRegistry,
    handle: &bevy_asset::Handle<Image>,
    none: &bevy_asset::Handle<Image>,
) -> Option<serde_json::Value> {
    let image = registry.image_id(handle).unwrap_or(crate::asset::NO_ASSET);
    if image == crate::asset::NO_ASSET {
        return (handle == none).then_some(serde_json::Value::Null);
    }

    if let Some(shape) = registry.image_name(image) {
        return Some(serde_json::json!({ "shape": shape }));
    }

    let path = registry.asset_path(image).ok().filter(|path| !path.is_empty())?;
    Some(match registry.asset_index().id_of(path) {
        Some(id) => serde_json::json!({ "image": path, "guid": id.text() }),
        None => serde_json::json!({ "image": path }),
    })
}

/// The image `value` names, as [`image_written`] writes one, made or read: its id - [`NO_ASSET`]
/// for none - and, for a file, its path. A file is found by its identity where the asset index
/// knows it, and by its path where it does not.
///
/// [`NO_ASSET`]: crate::asset::NO_ASSET
///
/// # Errors
///
/// What `invalid` makes of why `value` names no image that way, and what reading the file refuses.
pub(crate) fn image_named(
    world: &mut World,
    registry: &mut crate::asset::AssetRegistry,
    value: &serde_json::Value,
    invalid: &dyn Fn(&str) -> crate::AbyssError,
) -> crate::AbyssResult<(u64, Option<String>)> {
    match value {
        serde_json::Value::Null => Ok((crate::asset::NO_ASSET, None)),
        serde_json::Value::Object(named) if named.contains_key("shape") => {
            let shape = named
                .get("shape")
                .and_then(serde_json::Value::as_str)
                .and_then(Shape::named)
                .ok_or_else(|| invalid("names no shape the engine makes"))?;
            Ok((registry.shape_image(world, shape)?, None))
        }
        serde_json::Value::Object(named) => {
            let id = named
                .get("guid")
                .and_then(serde_json::Value::as_str)
                .and_then(crate::asset::index::FileId::parse);
            let written = named.get("image").and_then(serde_json::Value::as_str);
            let path = match (written, id.and_then(|id| registry.asset_index().path_of(id))) {
                (Some(written), _) => registry.asset_index().placed(id, written),
                (None, Some(file)) => file.to_owned(),
                (None, None) => return Err(invalid("names no file")),
            };
            Ok((registry.load_image(world, &path)?, Some(path)))
        }
        _ => Err(invalid("is neither none, a shape nor a file")),
    }
}

/// Has an entity's sprite draw the image `json` names, as [`image_choice`] writes one: none, one of
/// the engine's shapes, or a file, found by its identity where the asset index knows it and by its
/// path where it does not, and of a file cut into slices the slice it names, or the whole image
/// where it names none ([`sheet::show`]).
///
/// # Errors
///
/// [`AbyssError::InvalidChoice`](crate::AbyssError::InvalidChoice) for JSON naming no image that
/// way, and what reading the file or giving the entity its image refuses.
pub(crate) fn choose_image(
    world: &mut World,
    registry: &mut crate::asset::AssetRegistry,
    entity: Entity,
    json: &str,
) -> crate::AbyssResult<()> {
    use crate::AbyssError;

    let invalid = |why: &str| AbyssError::InvalidChoice(format!("a sprite's image {why}: {json}"));
    let value: serde_json::Value =
        serde_json::from_str(json).map_err(|_| invalid("is not JSON"))?;

    let slice =
        match value.get("slice") {
            None => None,
            Some(id) => Some(id.as_str().and_then(sheet::parse_id).ok_or_else(|| {
                invalid("names a slice by what is not sixteen hexadecimal digits")
            })?),
        };

    let (image, sliced) = image_named(world, registry, &value, &invalid)?;

    if crate::asset::set_sprite_image(world, registry, entity, image)? {
        sheet::show(
            world,
            entity,
            sliced.as_deref().unwrap_or_default(),
            slice.filter(|_| sliced.is_some()),
        );
        Ok(())
    } else {
        Err(AbyssError::EntityNotFound(entity.to_bits()))
    }
}

/// For a test that measures a sprite in its image's pixels: `image` drawn a unit a pixel, as Bevy
/// draws one with nothing to say otherwise.
#[cfg(test)]
pub(crate) fn a_unit_a_pixel(world: &mut World, image: &bevy_asset::Handle<Image>) {
    world.init_resource::<sheet::SpriteSheets>();
    world.resource_mut::<sheet::SpriteSheets>().name_made(image.id(), 1.0);
}

/// Marks the world as sizing its sprites, so [`install`] adds that once.
#[derive(Resource, Default)]
struct SizesSprites;

/// The size an entity's sprite takes from its image, in world units, whatever size it is given:
/// the pixels of its rectangle of the image, its cell of a texture atlas, or the whole image, as
/// Bevy works out its bounds by (bevy_sprite 0.20.1, `src/lib.rs`, `calculate_bounds_2d`), over
/// the image's Pixels Per Unit. Zero for an image not read yet; `None` for an entity with no
/// sprite.
pub fn natural_size(world: &World, entity: Entity) -> Option<Vec2> {
    let sprite = world.get::<Sprite>(entity)?;
    let images = world.get_resource::<bevy_asset::Assets<Image>>();
    let layouts = world.get_resource::<bevy_asset::Assets<bevy_image::TextureAtlasLayout>>();
    let sheets = world.get_resource::<sheet::SpriteSheets>();
    Some(drawn_size(sprite, images, layouts, sheets).unwrap_or(Vec2::ZERO))
}

/// What [`natural_size`] says of a sprite, from what the world holds; `None` while its image is
/// not read.
fn drawn_size(
    sprite: &Sprite,
    images: Option<&bevy_asset::Assets<Image>>,
    layouts: Option<&bevy_asset::Assets<bevy_image::TextureAtlasLayout>>,
    sheets: Option<&sheet::SpriteSheets>,
) -> Option<Vec2> {
    let image = images.and_then(|images| images.get(&sprite.image)).map(Image::size_f32);

    // Its pixels, and the size of the image they are pixels of as it is loaded: a slice's layout is
    // fitted to that before its image is read, and an image not read counts its pixels as its own.
    let (pixels, loaded) = if let Some(rect) = sprite.rect {
        (rect.size(), image.unwrap_or(Vec2::ZERO))
    } else if let Some(atlas) = &sprite.texture_atlas {
        let layout = layouts?.get(&atlas.layout)?;
        (layout.textures.get(atlas.index)?.size().as_vec2(), image.unwrap_or(layout.size.as_vec2()))
    } else {
        let loaded = image?;
        (loaded, loaded)
    };

    let per_pixel = sheets.map_or(Vec2::splat(1.0 / PIXELS_PER_UNIT), |sheets| {
        sheets.units_per_pixel(sprite.image.id(), loaded)
    });
    Some(pixels * per_pixel)
}

/// Gives each sprite's `custom_size`, which Bevy draws, bounds and slices it by, the size it is
/// given ([`SpriteSize`]) or its image's in world units; none while its image is not read. Written
/// only where it changes, so a sprite is not marked changed at every frame.
fn size_sprites(
    mut sprites: Query<(&mut Sprite, &SpriteSize)>,
    images: Option<Res<bevy_asset::Assets<Image>>>,
    layouts: Option<Res<bevy_asset::Assets<bevy_image::TextureAtlasLayout>>>,
    sheets: Option<Res<sheet::SpriteSheets>>,
) {
    for (mut sprite, given) in &mut sprites {
        let size = given.size.or_else(|| {
            drawn_size(&sprite, images.as_deref(), layouts.as_deref(), sheets.as_deref())
        });
        if sprite.custom_size != size {
            sprite.custom_size = size;
        }
    }
}

/// The rectangle an entity's sprite is drawn in, in its own space, as its middle and half its size,
/// flat on Z: the size it is given, or the size its image gives it, placed by its pivot, as Bevy
/// works out a sprite's bounds (bevy_sprite 0.20.1, `src/lib.rs`, `calculate_bounds_2d`). `None`
/// for an entity with no sprite, and for one whose image is not read yet, which has no size.
pub fn local_bounds(world: &World, entity: Entity) -> Option<(bevy_math::Vec3, bevy_math::Vec3)> {
    let sprite = world.get::<Sprite>(entity)?;
    // The size given, which is always what it will be drawn at; then what Bevy draws it at, which
    // the engine works out at every frame; then its image's.
    let given = world.get::<SpriteSize>(entity).and_then(|given| given.size);
    let size = match given.or(sprite.custom_size) {
        Some(size) => size,
        None => natural_size(world, entity)?,
    };
    if size.x <= 0.0 && size.y <= 0.0 {
        return None;
    }

    let anchor =
        world.get::<bevy_sprite::Anchor>(entity).map_or(Vec2::ZERO, |anchor| anchor.as_vec());
    Some(((-anchor * size).extend(0.0), (size / 2.0).extend(0.0)))
}

/// How many of a game's sprites none of its cameras draws: every one shown where no 2D camera of
/// the game's is drawing, as only a 2D camera draws a sprite; none where one is. The engine's own
/// are not counted, sprites or cameras. What an editor's Game view warns by.
pub fn unseen(world: &mut World) -> u32 {
    let mut cameras = world.query_filtered::<&Camera, (With<Camera2d>, Without<EngineOwned>)>();
    if cameras.iter(world).any(|camera| camera.is_active) {
        return 0;
    }

    let mut sprites = world.query_filtered::<Entity, (With<Sprite>, Without<EngineOwned>)>();
    let sprites: Vec<Entity> = sprites.iter(world).collect();
    sprites.into_iter().filter(|&sprite| crate::pick::shown(world, sprite)).count() as u32
}

/// Whether two viewports cover the same pixels at the same depths: `Viewport` has no equality of
/// its own.
fn same_viewport(a: Option<&Viewport>, b: Option<&Viewport>) -> bool {
    match (a, b) {
        (None, None) => true,
        (Some(a), Some(b)) => {
            a.physical_position == b.physical_position
                && a.physical_size == b.physical_size
                && a.depth == b.depth
        }
        _ => false,
    }
}

/// One of the five white shapes the engine makes itself; see the module documentation.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub enum Shape {
    /// 128 pixels on a side.
    Square,
    /// 128 pixels across.
    Circle,
    /// 128 pixels across and 256 high, upright, its ends half circles.
    Capsule,
    /// Equilateral, 128 pixels along each side, pointing up.
    Triangle,
    /// Regular, 128 pixels from corner to corner, flat along its top and bottom.
    Hexagon,
}

/// How far across each shape is, in pixels.
const ACROSS: u32 = 128;

impl Shape {
    /// All five, in the order the editor's 2D Object menu lists them.
    pub const ALL: [Self; 5] =
        [Self::Square, Self::Circle, Self::Capsule, Self::Triangle, Self::Hexagon];

    /// What a scene calls its image: the name of its type.
    pub const fn name(self) -> &'static str {
        match self {
            Self::Square => "Square",
            Self::Circle => "Circle",
            Self::Capsule => "Capsule",
            Self::Triangle => "Triangle",
            Self::Hexagon => "Hexagon",
        }
    }

    /// The shape a name is the engine's for, if it is one; names are matched exactly.
    pub fn named(name: &str) -> Option<Self> {
        Self::ALL.into_iter().find(|shape| shape.name() == name)
    }

    /// Its width and height in pixels.
    pub fn size(self) -> (u32, u32) {
        // A triangle's height and a hexagon's are sqrt(3)/2 of their width, rounded.
        let short = (ACROSS as f32 * 3f32.sqrt() / 2.0).round() as u32;
        match self {
            Self::Square | Self::Circle => (ACROSS, ACROSS),
            Self::Capsule => (ACROSS, ACROSS * 2),
            Self::Triangle | Self::Hexagon => (ACROSS, short),
        }
    }

    /// Its pixels, 8-bit RGBA row by row from the top left: white, as opaque as the shape covers
    /// each.
    pub fn pixels(self) -> Vec<u8> {
        let (width, height) = self.size();
        let mut pixels = Vec::with_capacity((width * height * 4) as usize);
        for y in 0..height {
            for x in 0..width {
                let at = Vec2::new(x as f32 + 0.5, y as f32 + 0.5);
                // Over the pixel a shape's edge crosses, the share of it inside.
                let covered = (0.5 - self.outside(at, width as f32, height as f32)).clamp(0.0, 1.0);
                pixels.extend([255, 255, 255, (covered * 255.0).round() as u8]);
            }
        }
        pixels
    }

    /// Its image, sRGB, kept in the main world as every image the engine makes is.
    pub fn image(self) -> Image {
        let (width, height) = self.size();
        crate::asset::image_from_pixels(
            width,
            height,
            &self.pixels(),
            crate::asset::ImageColor::Srgb,
        )
        .expect("the engine's shapes are images of a size every GPU draws")
    }

    /// How far `at`, in pixels from the image's top left, is outside the shape: below zero inside.
    /// Exact for the square, the circle and the capsule; for the triangle and the hexagon the
    /// furthest of their sides' lines, which is exact everywhere but past a corner, where only the
    /// softened edge is measured by it.
    fn outside(self, at: Vec2, width: f32, height: f32) -> f32 {
        let middle = Vec2::new(width, height) / 2.0;
        let from = at - middle;
        match self {
            Self::Square => (from.abs() - middle).max_element(),
            Self::Circle => from.length() - middle.x,
            Self::Capsule => {
                let radius = middle.x;
                let reach = middle.y - radius;
                Vec2::new(from.x, from.y - from.y.clamp(-reach, reach)).length() - radius
            }
            Self::Triangle => {
                // Its corners: the top middle and the bottom two; the image's Y goes down.
                let side = width;
                let tall = side * 3f32.sqrt() / 2.0;
                let top = Vec2::new(middle.x, middle.y - tall / 2.0);
                let left = Vec2::new(0.0, middle.y + tall / 2.0);
                let right = Vec2::new(side, middle.y + tall / 2.0);
                [(top, right), (right, left), (left, top)]
                    .into_iter()
                    .map(|(a, b)| {
                        let along = b - a;
                        // Outward, for corners going round clockwise on the screen.
                        let out = Vec2::new(along.y, -along.x).normalize();
                        (at - a).dot(out)
                    })
                    .fold(f32::MIN, f32::max)
            }
            Self::Hexagon => {
                let apothem = middle.x * 3f32.sqrt() / 2.0;
                [30f32, 90.0, 150.0]
                    .into_iter()
                    .map(|degrees| {
                        let (sin, cos) = degrees.to_radians().sin_cos();
                        from.dot(Vec2::new(cos, sin)).abs() - apothem
                    })
                    .fold(f32::MIN, f32::max)
            }
        }
    }
}

#[cfg(test)]
mod tests;
