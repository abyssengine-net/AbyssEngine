//! Rendering: a GPU device, a render graph, a camera, and meshes to draw with it.
//!
//! Enough of Bevy's renderer is installed to draw a lit 3D scene: an asset server, a wgpu
//! device, the core render graph, the PBR pipeline, a camera and a light; a game supplies meshes
//! and materials through [`crate::asset`]. Bevy's sprites are installed too, drawn through a 2D
//! camera beside the Scene panel's 3D one (see [`crate::sprite`]), as are Bevy's post-processing
//! effects, each a camera component (see [`crate::post`]), and the engine's own sky (see
//! [`crate::sky`]). Bevy's gizmos are installed for a game to draw with, but the editor draws
//! them; see [`crate::game_gizmos`]. Bevy's glTF loader is not installed: a model is read from
//! its import in the project's cache, whatever its file type, never from its source; see
//! [`crate::model`] and `crate::asset::AssetRegistry::load_mesh`.
//!
//! [`enable_assets`] installs the asset server and asset types without the renderer, since a
//! dedicated server wants meshes for collision without a GPU, and tests want meshes with
//! neither. Rendering enables assets itself when they are missing.
//!
//! `RenderPlugin` requests a wgpu adapter and device on a task pool and reports
//! `PluginsState::Adding` until they arrive. Bevy's runner waits; a host driving frames itself
//! gets `false` from [`crate::world::AbyssWorld::update_bevy`] and should retry next frame.
//!
//! The engine adds a light because a lit material in an unlit scene is black, which on a dark
//! background looks like nothing was drawn; it steps aside once the world has a directional
//! light of its own (see [`EngineLight`]).
//!
//! # The `tonemapping_luts` feature is required
//!
//! `Camera3d` requires `Tonemapping`, whose default `TonyMcMapface` reads a lookup table behind
//! `bevy_core_pipeline`'s `tonemapping_luts` feature. Without the feature the table falls back to
//! a one-pixel magenta texture (bevy_core_pipeline 0.20.1, `src/tonemapping/mod.rs:417`), so
//! every tone-mapped pixel is magenta while the untone-mapped clear color stays right, and frame
//! times and visibility counts all look fine. The feature costs `ktx2` and `zstd`; recheck it on
//! every Bevy upgrade like any other cited invariant.

use bevy_app::App;
use bevy_asset::AssetApp;
use bevy_camera::visibility::{InheritedVisibility, Visibility};
use bevy_camera::{Camera3d, ClearColor};
use bevy_color::Color;
use bevy_ecs::hierarchy::ChildOf;
use bevy_ecs::prelude::{Component, Entity, Query, With, Without};
use bevy_math::Vec3;
pub use bevy_render::view::Msaa;
use bevy_transform::components::Transform;

/// Installs the asset server and the asset types the engine can create, and nothing else.
///
/// Safe to call more than once, and called for you by [`enable_rendering`]. Assets are not a
/// rendering concept: a physics or navigation system wants mesh data with no pixels, and a headless
/// world holding meshes is what makes the asset boundary testable. It costs an `AssetServer` and
/// the asset collections.
pub fn enable_assets(app: &mut App, root: Option<&str>) {
    if app.is_plugin_added::<bevy_asset::AssetPlugin>() {
        return;
    }

    // The asset server loads on Bevy's task pools, which transform propagation has usually
    // installed by now; a world that somehow reached here without them still needs them.
    if !app.is_plugin_added::<bevy_app::TaskPoolPlugin>() {
        app.add_plugins(bevy_app::TaskPoolPlugin::default());
    }

    // The root is where every loaded path is resolved from, and it is the only thing standing
    // between a path from a script and the rest of the disk. Bevy's own default is `assets`
    // beside the executable, which is right for a game and wrong for an editor whose project
    // lives somewhere a person chose.
    let mut assets = bevy_asset::AssetPlugin::default();
    if let Some(root) = root {
        assets.file_path = root.to_owned();
    }

    // No file of a project has a `.meta` of Bevy's beside it: how one is read is said by the
    // engine's own import settings (`crate::import`). Left to Bevy's default, the asset server
    // asks for one before every load (bevy_asset 0.20.1, `src/lib.rs:317-331`): a file looked
    // for on a desktop, and a request a web game's host answers with a 404.
    assets.meta_check = bevy_asset::AssetMetaCheck::Never;

    // Read through the packs mounted first, for what Bevy's own loaders read from a built game's
    // pack: its stylesheets. See `crate::pack::reader`.
    let packs = crate::pack::reader::SharedPacks::default();
    bevy_asset::AssetApp::register_asset_source(
        app,
        bevy_asset::io::AssetSourceId::Default,
        crate::pack::reader::source(&assets.file_path, packs.clone()),
    );

    // Every package's files, through one source whose table of packages changes as they are put
    // in and taken out, as Bevy's sources cannot. See `crate::packages`.
    let packages = crate::packages::Packages::default();
    bevy_asset::AssetApp::register_asset_source(
        app,
        bevy_asset::io::AssetSourceId::Name(crate::packages::SOURCE.into()),
        crate::packages::source(packages.clone(), packs.clone()),
    );
    app.insert_resource(packages);
    app.insert_resource(packs);

    app.add_plugins(assets);
    app.add_plugins(bevy_mesh::MeshPlugin);

    // What makes a file on disk become an `Image`: the asset type, and the loader that decodes it.
    //
    // `ImagePlugin` only **preregisters** `ImageLoader` (bevy_image 0.20.1, `src/image.rs:258`),
    // reserving the extensions so the server waits for the real loader; that registration is in
    // `bevy_render`'s texture plugin (bevy_render 0.20.1, `src/texture/mod.rs:59`), which a
    // headless world lacks, so without the loader below a `.png` sits in `Loading` for ever,
    // silently.
    //
    // Registered with no compressed formats, as no decoding feature is enabled here: an image is
    // bytes until something uploads it, so this half needs no GPU.
    //
    // **Only when the renderer will not register its own**, which it does when it finishes: two
    // loaders for one extension make Bevy warn at every start (bevy_asset 0.20.1,
    // `src/server/loaders.rs:45-66`) and resolve to the last (`:248-252`), the renderer's. Whether
    // it will is known only once every plugin is in, so this waits for `finish` too.
    if !app.is_plugin_added::<bevy_image::ImagePlugin>() {
        app.add_plugins(bevy_image::ImagePlugin::default());
        app.add_plugins(HeadlessImageLoader);
    }

    // Registering the asset type is not the same as installing the pipeline that draws it.
    // `MaterialPlugin` does both and needs a GPU; this half needs neither, which is what lets a
    // headless world hold a material.
    app.init_asset::<bevy_pbr::StandardMaterial>();

    // And a material drawn without an image that could not be read, rather than not at all; see
    // `crate::asset::unread`.
    crate::asset::unread::install(app);

    // And the component that puts one on an entity, described to reflection as `MaterialPlugin`
    // describes it (bevy_pbr 0.20.1, `src/material.rs:448`). Bevy registers types for reflection by
    // itself only when they are not generic, and this one is, so without it a headless world holds
    // the component and cannot copy it - which a snapshot has to (see `crate::snapshot`).
    app.register_type::<bevy_pbr::MeshMaterial3d<bevy_pbr::StandardMaterial>>();

    // And the material a game's own shaders run as, with the shader asset type it needs - which a
    // world with no renderer does not otherwise have. See `crate::shading`.
    app.add_plugins(crate::shading::ShadingPlugin);

    // A model's clips, played by its animator, with Bevy's clock they move on by: a clip is an
    // asset, and a world with no renderer plays one as well as a drawn one. See `crate::animation`.
    crate::animation::install(app);
    // Tweens, which move what clips move, from game code; see `crate::tween`.
    crate::tween::install(app);
    // A model's blend shapes, Bevy's weights kept to the engine's lists; see `crate::shapes`.
    crate::shapes::install(app);
    // The editor's preview of a model, which a game has none of; see `crate::preview`.
    #[cfg(feature = "editor")]
    crate::preview::install(app);
    // Bevy's sprites, which a world with no renderer holds and saves as a drawn one does; see
    // `crate::sprite`.
    crate::sprite::install(app);
    // The physics packages' colliders, which particles and cameras cast against in a world with no
    // renderer as in a drawn one; see `crate::colliders`.
    crate::colliders::install(app);
    // Particles, which a world with no renderer moves as a drawn one does; see `crate::particles`.
    crate::particles::install(app);
    // What a game will draw, drawn once before it is seen; with no renderer, nothing compiles and a
    // batch is done after its frames. See `crate::prepare`.
    crate::prepare::install(app);
    // And Trails, which a world with no renderer leaves as a drawn one does; see `crate::trail`.
    crate::trail::install(app);
    // And Lines, which a world with no renderer holds and saves as a drawn one does; see
    // `crate::line`.
    crate::line::install(app);
    // And Splines, which a world with no renderer holds, saves and reads along as a drawn one does;
    // see `crate::spline`.
    crate::spline::install(app);
    // And Tilemaps, which a world with no renderer holds and saves as a drawn one does; see
    // `crate::tilemap`.
    crate::tilemap::install(app);
    // And Terrains, which a world with no renderer holds, saves and reads heights of as a drawn one
    // does; see `crate::terrain`.
    crate::terrain::install(app);
    // And 2D lights, which a world with no renderer holds, saves and answers how lit a point is
    // with as a drawn one does; see `crate::light2d`.
    crate::light2d::install(app);
    // And Pixel Perfect Cameras, which a world with no renderer holds and saves as a drawn one
    // does; see `crate::pixel_camera`.
    crate::pixel_camera::install(app);
    // And render textures, which a camera draws into in place of the screen, in a world with no
    // renderer as in a drawn one; see `crate::render_texture`.
    crate::render_texture::install(app);
    // And Video Players, which a world with no renderer holds and saves as a drawn one does, and
    // plays where it has the video module; see `crate::video`.
    crate::video::install(app);
    // And Parallax 2D, which a world with no renderer holds and saves as a drawn one does; see
    // `crate::parallax`.
    crate::parallax::install(app);
    // And Camera Follow 2D and Camera Bounds 2D, which a world with no renderer holds and saves as
    // a drawn one does; see `crate::camera_follow`.
    crate::camera_follow::install(app);
    // And the Camera Director, its shots and what makes their poses, which a world with no
    // renderer holds and saves as a drawn one does; see `crate::camera_shots`.
    crate::camera_shots::install(app);
    // Bevy's UI, which a world with no renderer lays out and hits as a drawn one does; see
    // `crate::ui`. A game built without the interface has none.
    #[cfg(feature = "ui")]
    crate::ui::install(app);
}

/// The image loader a world with no renderer needs, registered when the app finishes and only if
/// the renderer's texture plugin is not going to register one.
///
/// `RenderPlugin` adds that plugin as it is built (bevy_render 0.20.1, `src/lib.rs:411`), so by the
/// time anything finishes whether it is there is settled. See [`enable_assets`].
struct HeadlessImageLoader;

impl bevy_app::Plugin for HeadlessImageLoader {
    fn build(&self, _: &mut App) {}

    fn finish(&self, app: &mut App) {
        if !app.is_plugin_added::<bevy_render::texture::TexturePlugin>() {
            app.register_asset_loader(bevy_image::ImageLoader::new(
                bevy_image::CompressedImageFormats::NONE,
            ));
        }
    }
}

/// How the engine should set up rendering.
#[derive(Debug, Clone)]
pub struct RenderSpec {
    /// The color the window is cleared to each frame, as linear RGBA in 0..1.
    pub clear_color: [f32; 4],
    /// The MSAA a 2D or 3D camera draws with where it says none of its own; none for Bevy's,
    /// four samples. See [`camera_msaa`].
    pub camera_msaa: Option<Msaa>,
    /// Whether there is a GPU to draw on. Without one, Bevy's renderer is built as it is with one -
    /// its shader library loaded, its assets' types registered - and nothing is drawn, as Bevy's
    /// renderer runs with no backend (bevy_render 0.20.1, `src/settings.rs:269-272`,
    /// `src/lib.rs:393-404`); and it needs no window. For a game built on a computer with no GPU,
    /// whose shaders are compiled against that library.
    pub gpu: bool,
}

impl Default for RenderSpec {
    fn default() -> Self {
        // A dark blue-gray. Deliberately not black: a black window is indistinguishable from one
        // that is not being drawn at all, which is the exact question this first renderer exists
        // to answer.
        Self { clear_color: [0.10, 0.12, 0.17, 1.0], camera_msaa: None, gpu: true }
    }
}

/// Gives every 2D and 3D camera without an MSAA setting of its own `msaa`, instead of Bevy's
/// four samples.
///
/// # Why phones draw without it
///
/// Bevy draws a camera's image in several passes (opaque, transparent, then UI), and with MSAA each
/// pass after the first loads every sample from memory and stores it again (bevy_render 0.20.1,
/// `src/texture/texture_attachment.rs:40-56`: `LoadOp::Load`, `StoreOp::Store` on the multisampled
/// texture). A desktop GPU barely notices; a phone's tiled GPU pays for every byte leaving tile
/// memory, some 90 MB a pass at 2340 by 1080 and four samples, which can halve a game's frame rate.
/// Mobile GPUs draw MSAA cheaply only when samples resolve in the tile and are never stored, which
/// Bevy's passes do not allow.
///
/// # A camera's own setting is kept
///
/// `Msaa` is a requirement of `Camera2d` and `Camera3d`, which Bevy applies before `Camera`'s
/// (bevy_render 0.20.1, `src/camera.rs:66`), since indirect requirements come after direct ones
/// (bevy_ecs 0.20.1, `src/component/required.rs`), so a camera given its own `Msaa` keeps it. A
/// scene writes a camera's `Msaa` only when it differs from what a load gives in the editor
/// (`crate::implied`), so one left at four samples there takes this value.
pub fn camera_msaa(app: &mut App, msaa: Msaa) {
    // A requirement is made by a function, which holds nothing: one for each.
    let made: fn() -> Msaa = match msaa {
        Msaa::Off => || Msaa::Off,
        Msaa::Sample2 => || Msaa::Sample2,
        Msaa::Sample4 => || Msaa::Sample4,
        Msaa::Sample8 => || Msaa::Sample8,
    };
    // Refused only where the same requirement is made already, which is kept.
    let _ = app.try_register_required_components_with::<bevy_camera::Camera2d, Msaa>(made);
    let _ = app.try_register_required_components_with::<bevy_camera::Camera3d, Msaa>(made);
}

/// The entities [`enable_rendering`] spawned, so a game can move them.
///
/// Handed back, not configured in [`RenderSpec`]: the camera is an ordinary entity with an ordinary
/// `Transform`, which C# already writes for everything else, so nothing new crosses the boundary.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct RenderEntities {
    /// The camera the render graph draws through while the game has none of its own, and an
    /// editor's Scene view always; see [`EngineCamera`].
    pub camera: bevy_ecs::entity::Entity,
    /// The directional light a scene is lit by while it has none of its own; see [`EngineLight`].
    pub light: bevy_ecs::entity::Entity,
}

/// Installs rendering into `app` and spawns the camera and light that drive it.
///
/// Called after [`crate::window::open_window`] where there is a window, as the renderer presents
/// into its surface. With none, cameras draw only into images.
pub fn enable_rendering(app: &mut App, spec: &RenderSpec) -> RenderEntities {
    // Order matters and is not arbitrary. `RenderPlugin` reads the `AssetServer` out of the world
    // while it builds, so assets come first - and `enable_assets` is also where `ImagePlugin`
    // lives now, because an image is an asset before it is a texture and a headless world needs
    // it too. `TimePlugin` is next because the render world receives time through a channel
    // `RenderPlugin` opens as it builds.
    enable_assets(app, None);

    // `bevy_render` extracts the frame number into the render world every frame, so the counter
    // that produces it is not optional.
    app.add_plugins(bevy_diagnostic::FrameCountPlugin);
    // Installed with the assets already, for a model's clips; see `crate::animation`.
    if !app.is_plugin_added::<bevy_time::TimePlugin>() {
        app.add_plugins(bevy_time::TimePlugin);
    }
    if !spec.gpu {
        crate::log::no_render_world();
    }
    // A world with no window - one with no GPU, or one drawing only into images, as the sky's
    // picture tests do - still has cameras that read the windows' messages (bevy_render 0.20.1,
    // `src/camera.rs:355-357`, `camera_system`): Bevy's window plugin with none, as its own runs
    // with no window do.
    if !app.is_plugin_added::<bevy_window::WindowPlugin>() {
        app.add_plugins(bevy_window::WindowPlugin {
            primary_window: None,
            primary_cursor_options: None,
            exit_condition: bevy_window::ExitCondition::DontExit,
            ..Default::default()
        });
    }
    // And no GPU to say which compressed images it takes, which Bevy's image loader asks of the
    // device as the renderer finishes and warns of where none said (bevy_render 0.20.1,
    // `src/texture/mod.rs:48-56`): none, as nothing is drawn.
    if !spec.gpu {
        app.insert_resource(bevy_image::CompressedImageFormatSupport(
            bevy_image::CompressedImageFormats::NONE,
        ));
    }
    app.add_plugins(if spec.gpu {
        bevy_render::RenderPlugin::default()
    } else {
        bevy_render::RenderPlugin {
            render_creation: bevy_render::settings::WgpuSettings {
                backends: None,
                ..Default::default()
            }
            .into(),
            ..Default::default()
        }
    });
    // What wgpu said, when it refuses a frame, in the log. Bevy's own handler quits with the
    // error's kind and nothing else - "Quitting the application due to Validation RenderError"
    // (bevy_render 0.20.1, `src/error_handler.rs:76-81`) - and the line it logs as the error is
    // caught is wgpu's `Display`, which is the words "Validation Error" (`:139`). The description
    // that says which texture and which pass is in the error it hands the handler, and nowhere
    // else; see [`say_and_quit`]. What it does is still Bevy's: it quits.
    app.insert_resource(bevy_render::error_handler::RenderErrorHandler(say_and_quit));
    // `bevy_camera::CameraPlugin` and `bevy_render::camera::CameraPlugin` are two different
    // plugins with the same name, and `RenderPlugin` installs only the second. The first is what
    // brings `VisibilityPlugin`, and without it `ViewVisibility` is never set: every mesh is in
    // the world, correctly positioned, and never submitted. Nothing errors - the frame is simply
    // empty, which is the failure `visible_count` exists to make visible.
    app.add_plugins(bevy_camera::CameraPlugin);
    app.add_plugins(bevy_core_pipeline::CorePipelinePlugin);
    if let Some(msaa) = spec.camera_msaa {
        camera_msaa(app, msaa);
    }
    // `LightPlugin` is not part of `PbrPlugin` and is not optional with it: PBR's own
    // `extract_lights` reads `PointLightShadowMap`, which only this installs, so a scene with no
    // light at all still panics on its first frame without it. Bevy's `DefaultPlugins` adds the
    // two separately, which is why it is easy to miss when assembling a subset by hand. A game
    // built without 3D has neither, nor what draws on them below: only these name their systems,
    // render passes and shaders, so what is not installed is not linked either.
    #[cfg(feature = "3d")]
    app.add_plugins(bevy_light::LightPlugin);
    #[cfg(feature = "3d")]
    app.add_plugins(bevy_pbr::PbrPlugin::default());
    // Nothing drawn for the frames the game runs while the platform moves a window by its title
    // bar; see `crate::window::moving`. After the lights, whose views it leaves made.
    #[cfg(target_os = "windows")]
    crate::window::moving::draw_nothing_while_moved(app);
    // And a camera switched off let go of by the renderer, which Bevy's extraction leaves out; see
    // `crate::active`.
    crate::active::install_rendering(app);
    // What draws a game's own shaders: one material type, whose shader is a field. See
    // `crate::shading`.
    #[cfg(feature = "3d")]
    app.add_plugins(bevy_pbr::MaterialPlugin::<crate::shading::ShaderMaterial>::default());
    // What draws sprites, through a 2D camera; see `crate::sprite`.
    crate::sprite::install_rendering(app);
    // What draws particles, in 3D facing the camera or flat among sprites; see `crate::particles`.
    crate::particles::install_rendering(app);
    // What draws Tilemaps, a square of tiles a mesh among sprites; see `crate::tilemap`.
    crate::tilemap::install_rendering(app);
    // What lights what a 2D camera draws; see `crate::light2d`.
    crate::light2d::install_rendering(app);
    // What draws a Pixel Perfect Camera small and shows it large; see `crate::pixel_camera`.
    crate::pixel_camera::install_rendering(app);
    // What fills a render texture with mipmaps, and leaves out a camera drawing into one only when
    // asked between; see `crate::render_texture`.
    crate::render_texture::install_rendering(app);
    // What draws a video's picture into its render texture; see `crate::video`.
    crate::video::install_rendering(app);
    // What draws a Parallax 2D layer where the game's camera would see it; see `crate::parallax`.
    crate::parallax::install_rendering(app);
    // What moves a following camera after its target, and shakes a camera; see
    // `crate::camera_follow`.
    crate::camera_follow::install_rendering(app);
    // What puts a directed camera at its live shot; see `crate::camera_shots`.
    crate::camera_shots::install_rendering(app);
    // What draws a game's interface, in the camera each document is drawn by; see `crate::ui`.
    #[cfg(feature = "ui")]
    crate::ui::install_rendering(app);
    // What tells a game preparing what it will draw that the renderer is still compiling; see
    // `crate::prepare`.
    crate::prepare::install_rendering(app);
    // Nothing drawn while the game's view is covered on iOS, which would wait for the view to be
    // back; see `crate::display::covered`.
    crate::display::install_rendering(app);
    // What a camera draws after its scene, Bevy's bloom, depth of field and the rest; see
    // `crate::post`.
    crate::post::install_rendering(app);
    // Volumetric fog drawn with the engine's shader, and taken off in a build for WebGL2, which
    // Bevy draws none in; see `crate::volumetric`.
    #[cfg(feature = "3d")]
    crate::volumetric::install_rendering(app);
    // A camera's sky, behind everything it sees; see `crate::sky`.
    #[cfg(feature = "3d")]
    crate::sky::install_rendering(app);
    // The lights in a sky, worked out once a frame for the sky, its clouds, its shafts and its fog,
    // and the scene lit by each sun's and moon's tinted light; see `crate::sky::lights`.
    #[cfg(feature = "3d")]
    crate::sky::lights::install_rendering(app);
    // A sky's light in place of the world's flat ambient light; see `crate::skybox`.
    #[cfg(feature = "3d")]
    crate::skybox::install_rendering(app);
    // What draws Terrains, patches of one grid lifted from their heights; see `crate::terrain`.
    #[cfg(feature = "3d")]
    crate::terrain::install_rendering(app);
    // A camera's clouds, after its sky; see `crate::clouds`.
    #[cfg(feature = "clouds")]
    crate::clouds::install_rendering(app);
    // The light shafts around what hides a camera's sun, through gaps in its clouds; see
    // `crate::shafts`.
    #[cfg(feature = "3d")]
    crate::shafts::install_rendering(app);
    // The Scene panel lit by the editor's lights while its own are switched off; see
    // `crate::scene_lighting`.
    #[cfg(feature = "editor")]
    crate::scene_lighting::install_rendering(app);
    // What takes an editor's screenshots of the Game view; see `crate::capture`.
    #[cfg(feature = "editor")]
    crate::capture::install_rendering(app);
    // What draws the Project panel's pictures of materials; see `crate::thumbnail`.
    #[cfg(feature = "editor")]
    crate::thumbnail::install_rendering(app);
    // What records an editor's videos of the Game view; see `crate::record`.
    #[cfg(feature = "editor")]
    crate::record::install_rendering(app);
    // The render world on a thread of its own: a frame is drawn while the next one's game world
    // runs, the two meeting only to copy what is drawn across (bevy_render 0.20.1,
    // `src/pipelined_rendering.rs:111-135`). After every plugin that adds to the render world,
    // which it takes out of the app when the app is cleaned up (`:148-168`); what adds to the
    // render world does so as it is built or finished, before that. Not in a browser, where a game
    // has one thread and Bevy has no such plugin (`src/lib.rs:68-69`, declared only off `wasm32`):
    // there a frame is drawn after its game world has run.
    #[cfg(not(target_arch = "wasm32"))]
    app.add_plugins(bevy_render::pipelined_rendering::PipelinedRenderingPlugin);
    // In a browser a directional light casts shadows nearer; see [`BROWSER_SHADOW_REACH`].
    #[cfg(target_arch = "wasm32")]
    app.add_systems(bevy_app::PostUpdate, shadows_near_in_a_browser);

    let [r, g, b, a] = spec.clear_color;
    app.insert_resource(ClearColor(Color::linear_rgba(r, g, b, a)));

    // One camera, because a render graph with no camera driving it produces nothing and looks
    // exactly like a renderer that is broken. Backed off along +z and looking at the origin, which
    // is where a game with no opinion about cameras will have put its first mesh - and a game with
    // an opinion moves it, through the transform every other entity uses, or brings a camera of
    // its own, which this one then stands aside for; see [`EngineCamera`].
    //
    // The engine's, and marked so: an editor draws its Scene view through it, and that camera is
    // the editor's, not a part of the scene for its hierarchy to list. A snapshot leaves it alone
    // for the same reason (`crate::snapshot`).
    let camera = app
        .world_mut()
        .spawn((
            Camera3d::default(),
            Transform::from_xyz(0.0, 2.5, 6.0).looking_at(Vec3::ZERO, Vec3::Y),
            crate::engine::EngineOwned,
            // Every layer of the project's, as an editor's Scene panel draws, picks and moves what
            // is on any of them.
            crate::layer::every_layer(),
        ))
        .id();

    use bevy_ecs::schedule::IntoScheduleConfigs;

    app.insert_resource(EngineCamera { entity: camera, shown: true });
    app.init_resource::<GameView>();

    // And its 2D twin, which draws a scene's sprites over what it drew; see `crate::sprite`.
    crate::sprite::spawn_camera(app.world_mut(), camera);

    app.add_systems(
        bevy_app::PostUpdate,
        (
            route_game_cameras,
            stand_aside,
            crate::sprite::follow.before(bevy_transform::TransformSystems::Propagate),
        )
            .chain()
            // After the cameras drawing into render textures are known, which draw no screen.
            .after(crate::render_texture::Paced)
            .before(bevy_camera::CameraUpdateSystems),
    );

    // See the module docs: an unlit scene renders a lit material black, which is the same color
    // as "nothing was drawn". The engine's, and marked so, as the camera is; see [`EngineLight`].
    let light = engine_light(app);

    RenderEntities { camera, light }
}

/// Spawns the engine's light, marked as the engine's, and has it stand aside for a world's own;
/// see [`EngineLight`].
fn engine_light(app: &mut App) -> bevy_ecs::entity::Entity {
    use bevy_ecs::schedule::IntoScheduleConfigs;

    let light = app
        .world_mut()
        .spawn((
            bevy_light::DirectionalLight { illuminance: 10_000.0, ..Default::default() },
            Transform::from_xyz(4.0, 8.0, 4.0).looking_at(Vec3::ZERO, Vec3::Y),
            crate::engine::EngineOwned,
            // Lighting every layer, as a light of a game's does.
            crate::layer::every_layer(),
        ))
        .id();

    app.insert_resource(EngineLight { entity: light });
    // After the animators, which have the whole world to themselves, so in an order with them.
    app.add_systems(
        bevy_app::PostUpdate,
        light_aside
            .after(crate::animation::AnimatorsSettled)
            .before(bevy_camera::visibility::VisibilitySystems::VisibilityPropagate),
    );

    light
}

/// An entity's own visibility and its parent: what [`seen_now`] reads of it and its ancestors.
pub(crate) type Shown = (&'static Visibility, Option<&'static ChildOf>);

/// The entities [`seen_now`] reads: those Bevy carries visibility through, never one of the
/// `Drawn` entities whose visibility the caller sets.
pub(crate) type Showing<Drawn> = (With<InheritedVisibility>, Without<Drawn>);

/// Whether `entity` is seen this frame, as Bevy is about to say from its own visibility and its
/// ancestors' (`visibility_propagate_system`, bevy_camera 0.20.1 `src/visibility/mod.rs:651`).
///
/// For what draws an entity as others whose visibility it sets before Bevy carries visibility, so
/// that one shown this frame is culled as shown this frame: the entity's `InheritedVisibility` is
/// then still the last frame's. One Bevy does not carry visibility through is seen.
pub(crate) fn seen_now<Drawn: Component>(
    entity: Entity,
    shown: &Query<Shown, Showing<Drawn>>,
) -> bool {
    let mut at = entity;
    loop {
        let Ok((visibility, parent)) = shown.get(at) else {
            return true;
        };
        match (visibility, parent) {
            (Visibility::Visible, _) | (Visibility::Inherited, None) => return true,
            (Visibility::Hidden, _) => return false,
            (Visibility::Inherited, Some(parent)) => at = parent.parent(),
        }
    }
}

/// Logs what wgpu said about a frame it refused, then quits as Bevy's own handler does.
///
/// Quitting is upstream's reasoning, kept: an error wgpu reports is the renderer used wrongly, and
/// going on would meet it again at every frame (bevy_render 0.20.1, `src/error_handler.rs:68-75`).
/// What changes is that the log says what it was.
fn say_and_quit(
    error: &bevy_render::error_handler::RenderError,
    main_world: &mut bevy_ecs::world::World,
    _: &mut bevy_ecs::world::World,
) -> bevy_render::error_handler::RenderErrorPolicy {
    // The description is often the kind again; what wgpu found is the chain of sources under it.
    let mut said = error.description.trim().to_owned();
    let mut cause: Option<&(dyn core::error::Error + 'static)> =
        error.source.as_ref().map(|source| &***source as &(dyn core::error::Error + 'static));

    while let Some(found) = cause {
        said.push_str(": ");
        said.push_str(found.to_string().trim());
        cause = found.source();
    }

    bevy_log::error!(
        "the renderer refused a frame ({:?}), so the application stops: {said}",
        error.ty
    );
    main_world.write_message(bevy_app::AppExit::error());
    bevy_render::error_handler::RenderErrorPolicy::StopRendering
}

/// Changes the color the window is cleared to, in sRGB.
pub fn set_clear_color(app: &mut App, color: [f32; 4]) {
    let [r, g, b, a] = color;
    app.insert_resource(ClearColor(Color::srgba(r, g, b, a)));
}

/// What the renderer is actually running on, once it has a device.
///
/// A cleared window looks the same with no device, a software fallback or the real GPU; naming the
/// adapter and backend makes it checkable, and is the first question when a game is slow on one
/// machine.
///
/// `None` until the device is built, which is asynchronous: see the module docs.
pub fn adapter_description(world: &bevy_ecs::world::World) -> Option<String> {
    let info = world.get_resource::<bevy_render::renderer::RenderAdapterInfo>()?;

    Some(format!("{} ({:?}, {:?})", info.name, info.device_type, info.backend))
}

/// Confines the engine's camera to a rectangle of the window, or `None` to fill it.
///
/// An editor draws its interface over the game's frame, and the scene should appear in the space
/// the panels leave, not cropped behind them. The rectangle is in physical pixels, where the
/// camera writes into the surface: the caller knows the scale it laid out with and converts
/// once, since converting here too gives a viewport right at only one display scale. Only the
/// engine's camera moves; the interface's cameras draw over the whole window.
///
/// # Errors
///
/// [`AbyssError::NoRenderer`](crate::AbyssError::NoRenderer) if rendering was never enabled, and
/// [`AbyssError::InvalidPaintFrame`](crate::AbyssError::InvalidPaintFrame) for an empty
/// rectangle, since a zero-sized viewport makes `wgpu` refuse the render pass with a panic from
/// inside the driver.
pub fn set_viewport(
    world: &mut bevy_ecs::world::World,
    camera: bevy_ecs::entity::Entity,
    rect: Option<(u32, u32, u32, u32)>,
) -> crate::error::AbyssResult<()> {
    use crate::error::AbyssError;

    if let Some((_, _, width, height)) = rect
        && (width == 0 || height == 0)
    {
        return Err(AbyssError::InvalidPaintFrame(format!(
            "a viewport of {width} by {height} has no pixels in it"
        )));
    }

    let mut entity = world.get_entity_mut(camera).map_err(|_| AbyssError::NoRenderer)?;
    let mut found = entity.get_mut::<bevy_camera::Camera>().ok_or(AbyssError::NoRenderer)?;

    found.viewport = rect.map(|(x, y, width, height)| bevy_camera::Viewport {
        physical_position: bevy_math::UVec2::new(x, y),
        physical_size: bevy_math::UVec2::new(width, height),
        ..Default::default()
    });

    Ok(())
}

/// Points the engine's camera at a window: the primary for `None`, or one opened beside it.
///
/// Bevy does not notice a camera's target changing: `camera_system` recomputes what it knows
/// about the target (size, scale) when a window is created or resized, the viewport changes
/// size, or the projection changes (bevy_render 0.20.1, `src/camera.rs:354`), and a changed
/// `RenderTarget` is none of those. A camera moved to a window of another size would keep
/// clamping its viewport to the old one, so a Scene panel dragged to a smaller monitor would draw
/// into a corner of itself. So the projection is marked changed, the cheapest trigger and one
/// that recomputes nothing else. Pointing at the camera's current window does nothing, so a
/// caller may set it every frame.
///
/// # Errors
///
/// [`AbyssError::NoRenderer`](crate::AbyssError::NoRenderer) if the camera is gone.
pub fn set_target(
    world: &mut bevy_ecs::world::World,
    camera: bevy_ecs::entity::Entity,
    window: Option<bevy_ecs::entity::Entity>,
) -> crate::error::AbyssResult<()> {
    use crate::error::AbyssError;
    use bevy_camera::RenderTarget;
    use bevy_window::WindowRef;

    let wanted = window.map_or(WindowRef::Primary, WindowRef::Entity);

    let mut entity = world.get_entity_mut(camera).map_err(|_| AbyssError::NoRenderer)?;

    // A camera spawned without one has the default, which is the primary window. `WindowRef` has
    // no equality of its own, so the two cases are matched out.
    let already = match (entity.get::<RenderTarget>(), wanted) {
        (None | Some(RenderTarget::Window(WindowRef::Primary)), WindowRef::Primary) => true,
        (Some(RenderTarget::Window(WindowRef::Entity(current))), WindowRef::Entity(wanted)) => {
            *current == wanted
        }
        _ => false,
    };

    if already {
        return Ok(());
    }

    entity.insert(RenderTarget::Window(wanted));

    if let Some(mut projection) = entity.get_mut::<bevy_camera::Projection>() {
        use bevy_ecs::change_detection::DetectChangesMut;
        projection.set_changed();
    }

    Ok(())
}

/// How the engine's camera projects, as the editor's Scene panel asks for it. `#[repr(C)]`, 16
/// bytes, mirrored in C#.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct SceneProjection {
    /// Its field of view, from the top of the view to the bottom, in radians; zero for an
    /// orthographic projection.
    pub fov: f32,
    /// How far along where it looks its near plane is, in world units: in front of it for a
    /// perspective projection, and anywhere for an orthographic one, behind it included.
    pub near: f32,
    /// How far its far plane is, which Bevy culls what is beyond by.
    pub far: f32,
    /// For an orthographic projection, how much of the world its view shows across its shorter
    /// side, in world units; the longer side shows as much more as the view is longer.
    pub across: f32,
}

/// Has the engine's camera project as `projection` says: in perspective, Bevy's infinite far plane
/// in its picture and `far` what it culls by; or orthographic, `across` of the world along the
/// view's shorter side (`ScalingMode::AutoMin`), and its near plane where `near` puts it, behind it
/// if that is below zero, as Bevy's own 2D camera's is. Writes nothing where it projects so
/// already, so the editor may ask every frame and Bevy works out nothing again for it.
///
/// # Errors
///
/// [`AbyssError::NoRenderer`] if the camera is gone, and [`AbyssError::InvalidProjection`] for a
/// projection that projects nothing.
///
/// [`AbyssError::NoRenderer`]: crate::error::AbyssError::NoRenderer
/// [`AbyssError::InvalidProjection`]: crate::error::AbyssError::InvalidProjection
pub fn set_projection(
    world: &mut bevy_ecs::world::World,
    camera: bevy_ecs::entity::Entity,
    projection: &SceneProjection,
) -> crate::error::AbyssResult<()> {
    use crate::error::AbyssError;
    use bevy_camera::{OrthographicProjection, PerspectiveProjection, Projection, ScalingMode};

    let SceneProjection { fov, near, far, across } = *projection;
    let numbers = [fov, near, far, across].iter().all(|number| number.is_finite());
    let orthographic = fov == 0.0;
    let why = if !numbers {
        Some("a number that is not one")
    } else if orthographic && across <= 0.0 {
        Some("an orthographic view of no size")
    } else if !orthographic && !(fov > 0.0 && fov < core::f32::consts::PI) {
        Some("a field of view that is not one")
    } else if !orthographic && near <= 0.0 {
        Some("a perspective near plane at or behind the camera")
    } else if far <= near {
        Some("a far plane no further than the near one")
    } else {
        None
    };
    if let Some(why) = why {
        return Err(AbyssError::InvalidProjection(why.to_owned()));
    }

    let mut entity = world.get_entity_mut(camera).map_err(|_| AbyssError::NoRenderer)?;
    let mut current = entity.get_mut::<Projection>().ok_or(AbyssError::NoRenderer)?;

    match (&*current, orthographic) {
        (Projection::Perspective(now), false)
            if now.fov == fov && now.near == near && now.far == far => {}
        (Projection::Orthographic(now), true)
            if now.near == near
                && now.far == far
                && matches!(
                    now.scaling_mode,
                    ScalingMode::AutoMin { min_width, min_height }
                        if min_width == across && min_height == across
                ) => {}
        (Projection::Perspective(now), false) => {
            *current = Projection::Perspective(PerspectiveProjection { fov, near, far, ..*now });
        }
        (_, false) => {
            *current = Projection::Perspective(PerspectiveProjection {
                fov,
                near,
                far,
                ..PerspectiveProjection::default()
            });
        }
        (_, true) => {
            *current = Projection::Orthographic(OrthographicProjection {
                near,
                far,
                scaling_mode: ScalingMode::AutoMin { min_width: across, min_height: across },
                ..OrthographicProjection::default_3d()
            });
        }
    }

    Ok(())
}

/// How a camera projects, as [`set_projection`] takes it: a perspective one's field of view, near
/// and far planes, `across` zero; an orthographic one with a field of view of zero, `across` the
/// least it shows of the world across its shorter side, as `ScalingMode::AutoMin` says, or the
/// height of its view for another scaling.
///
/// # Errors
///
/// [`AbyssError::NoRenderer`] if the entity is gone or projects nothing.
///
/// [`AbyssError::NoRenderer`]: crate::error::AbyssError::NoRenderer
pub fn projection_of(
    world: &bevy_ecs::world::World,
    camera: bevy_ecs::entity::Entity,
) -> crate::error::AbyssResult<SceneProjection> {
    use bevy_camera::{Projection, ScalingMode};

    let projection = world
        .get_entity(camera)
        .ok()
        .and_then(|entity| entity.get::<Projection>())
        .ok_or(crate::error::AbyssError::NoRenderer)?;

    Ok(match projection {
        Projection::Perspective(perspective) => SceneProjection {
            fov: perspective.fov,
            near: perspective.near,
            far: perspective.far,
            across: 0.0,
        },
        Projection::Orthographic(orthographic) => SceneProjection {
            fov: 0.0,
            near: orthographic.near,
            far: orthographic.far,
            across: match orthographic.scaling_mode {
                ScalingMode::AutoMin { min_width, .. } => min_width,
                _ => orthographic.area.height(),
            },
        },
        // A projection of a game's own making says nothing these four numbers can.
        Projection::Custom(_) => SceneProjection { fov: 0.0, near: 0.0, far: 0.0, across: 0.0 },
    })
}

/// How far a camera sees through the air: Bevy's `DistanceFog` on it, as a game asks for it.
/// `#[repr(C)]`, 52 bytes, mirrored in C#.
///
/// Colors are sRGB with alpha, as a person picks them; `sun_color` is the glow the fog takes toward
/// a directional light, none for a clear one, `sun_exponent` how tight it is. `falloff` 0 is linear
/// from `start` to `end`, 1 exponential and 2 exponential squared by `density`.
#[repr(C)]
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct CameraFog {
    /// What it fogs to, sRGB with alpha, alpha how much of it there is at its thickest.
    pub color: [f32; 4],
    /// What it glows toward a directional light, sRGB with alpha; none for no glow.
    pub sun_color: [f32; 4],
    /// How tight the glow is: higher, a smaller glow.
    pub sun_exponent: f32,
    /// 0 linear, 1 exponential, 2 exponential squared.
    pub falloff: u32,
    /// Where a linear fog starts, in meters from the camera.
    pub start: f32,
    /// Where a linear fog is whole.
    pub end: f32,
    /// How fast an exponential fog thickens.
    pub density: f32,
}

/// Fogs a camera as `fog` says, or clears it of fog for none; nothing is written where it is fogged
/// so already, so a game may ask every frame.
///
/// # Errors
///
/// [`AbyssError::InvalidFog`] for an entity that is no camera, or a fog that fogs nothing: a
/// falloff there is none of, a linear one whose end is not past its start or starts behind the
/// camera, a density not more than nothing, or a number that is not one.
///
/// [`AbyssError::InvalidFog`]: crate::error::AbyssError::InvalidFog
pub fn set_fog(
    world: &mut bevy_ecs::world::World,
    camera: bevy_ecs::entity::Entity,
    fog: Option<&CameraFog>,
) -> crate::error::AbyssResult<()> {
    use crate::error::AbyssError;
    use bevy_color::Color;
    use bevy_pbr::{DistanceFog, FogFalloff};

    if projection_of(world, camera).is_err() {
        return Err(AbyssError::InvalidFog(format!("entity {} is no camera", camera.to_bits())));
    }

    let Some(fog) = fog else {
        world.entity_mut(camera).remove::<DistanceFog>();
        return Ok(());
    };

    let numbers = fog
        .color
        .iter()
        .chain(&fog.sun_color)
        .chain(&[fog.sun_exponent, fog.start, fog.end, fog.density])
        .all(|number| number.is_finite());
    let falloff = match fog.falloff {
        _ if !numbers => return Err(AbyssError::InvalidFog("a number that is not one".into())),
        0 if fog.start < 0.0 || fog.end <= fog.start => {
            return Err(AbyssError::InvalidFog(
                "a linear fog ends past where it starts, and starts no nearer than the camera"
                    .into(),
            ));
        }
        0 => FogFalloff::Linear { start: fog.start, end: fog.end },
        1 | 2 if fog.density <= 0.0 => {
            return Err(AbyssError::InvalidFog(
                "an exponential fog has a density more than nothing".into(),
            ));
        }
        1 => FogFalloff::Exponential { density: fog.density },
        2 => FogFalloff::ExponentialSquared { density: fog.density },
        other => {
            return Err(AbyssError::InvalidFog(format!(
                "{other} is no falloff: 0 linear, 1 exponential, 2 exponential squared"
            )));
        }
    };

    let [r, g, b, a] = fog.color;
    let [sr, sg, sb, sa] = fog.sun_color;
    let wanted = DistanceFog {
        color: Color::srgba(r, g, b, a),
        directional_light_color: Color::srgba(sr, sg, sb, sa),
        directional_light_exponent: fog.sun_exponent,
        falloff,
    };

    let mut entity = world.entity_mut(camera);
    match entity.get_mut::<DistanceFog>() {
        Some(now) if fog_as(&now) == Some(*fog) => {}
        Some(mut now) => *now = wanted,
        None => {
            entity.insert(wanted);
        }
    }

    Ok(())
}

/// How a camera is fogged, as [`set_fog`] takes it; none where it is not, or where its fog falls
/// off in a way these numbers cannot say.
///
/// # Errors
///
/// [`AbyssError::InvalidFog`] for an entity that is no camera.
///
/// [`AbyssError::InvalidFog`]: crate::error::AbyssError::InvalidFog
pub fn fog_of(
    world: &bevy_ecs::world::World,
    camera: bevy_ecs::entity::Entity,
) -> crate::error::AbyssResult<Option<CameraFog>> {
    if projection_of(world, camera).is_err() {
        return Err(crate::error::AbyssError::InvalidFog(format!(
            "entity {} is no camera",
            camera.to_bits()
        )));
    }

    Ok(world.get::<bevy_pbr::DistanceFog>(camera).and_then(fog_as))
}

// A fog of Bevy's as the numbers a game gives one.
fn fog_as(fog: &bevy_pbr::DistanceFog) -> Option<CameraFog> {
    use bevy_color::ColorToComponents;
    use bevy_pbr::FogFalloff;

    let (falloff, start, end, density) = match fog.falloff {
        FogFalloff::Linear { start, end } => (0, start, end, 0.0),
        FogFalloff::Exponential { density } => (1, 0.0, 0.0, density),
        FogFalloff::ExponentialSquared { density } => (2, 0.0, 0.0, density),
        _ => return None,
    };

    Some(CameraFog {
        color: fog.color.to_srgba().to_f32_array(),
        sun_color: fog.directional_light_color.to_srgba().to_f32_array(),
        sun_exponent: fog.directional_light_exponent,
        falloff,
        start,
        end,
        density,
    })
}

/// Switches the engine's camera on or off.
///
/// Off is `Camera::is_active` false, which Bevy does not merely skip drawing for: an inactive
/// camera is not extracted into the render world at all (bevy_render 0.20.1,
/// `src/camera.rs:546-552`), so nothing about the scene reaches the GPU. Saying what it already is
/// changes nothing, because `Camera` is change-detected and the camera systems recompute on it.
///
/// # Errors
///
/// [`AbyssError::NoRenderer`](crate::error::AbyssError::NoRenderer) if the camera is gone.
pub fn set_active(
    world: &mut bevy_ecs::world::World,
    camera: bevy_ecs::entity::Entity,
    active: bool,
) -> crate::error::AbyssResult<()> {
    use crate::error::AbyssError;

    let mut entity = world.get_entity_mut(camera).map_err(|_| AbyssError::NoRenderer)?;
    let mut found = entity.get_mut::<bevy_camera::Camera>().ok_or(AbyssError::NoRenderer)?;

    if found.is_active != active {
        found.is_active = active;
    }

    Ok(())
}

/// The window the engine's camera draws into: `None` for the primary.
pub fn target(
    world: &bevy_ecs::world::World,
    camera: bevy_ecs::entity::Entity,
) -> Option<bevy_ecs::entity::Entity> {
    match world.get::<bevy_camera::RenderTarget>(camera) {
        Some(bevy_camera::RenderTarget::Window(bevy_window::WindowRef::Entity(window))) => {
            Some(*window)
        }
        _ => None,
    }
}

/// How far a directional light's shadows reach in a browser, in meters from the camera, in one
/// cascade.
///
/// WebGL2 gives a light one shadow cascade where a desktop has four (bevy_light 0.20.1,
/// `src/cascade.rs:142-157`), and Bevy's one reaches as far as its four, 150 m: spread over one
/// map, a texel covers enough ground to step every shadow's edge, and every mesh in reach is drawn
/// into it, dear on a browser's one thread. Nearer, the map is sharper and fewer draw into it; past
/// it nothing casts a shadow. WebGPU keeps this reach too, for the same cost.
pub const BROWSER_SHADOW_REACH: f32 = 64.0;

/// Gives each directional light made in a browser one cascade reaching [`BROWSER_SHADOW_REACH`].
#[cfg(target_arch = "wasm32")]
fn shadows_near_in_a_browser(
    mut commands: bevy_ecs::system::Commands,
    lights: bevy_ecs::system::Query<
        bevy_ecs::entity::Entity,
        bevy_ecs::query::Added<bevy_light::DirectionalLight>,
    >,
) {
    for light in &lights {
        let near = bevy_light::CascadeShadowConfigBuilder {
            num_cascades: 1,
            maximum_distance: BROWSER_SHADOW_REACH,
            first_cascade_far_bound: BROWSER_SHADOW_REACH,
            ..Default::default()
        };
        commands.entity(light).insert(near.build());
    }
}

/// The engine's own camera, and whether whoever shows the world wants it drawn.
///
/// A game without cameras of its own is drawn through this one, which is why the engine spawns
/// it (see [`enable_rendering`]). A game that brings one (in its scene, such as a *Main
/// Camera*) would otherwise have two cameras drawing into one window in an order Bevy can only
/// guess, so this one draws only where no game camera does: [`stand_aside`] disables it while
/// a non-engine camera is active and aimed at the same target, and re-enables it when none is.
/// An editor draws its Scene view through it and the game's cameras into a Game view of their
/// own ([`GameView`]), so there the two never meet.
///
/// `shown` belongs to the host: an editor whose Scene panel is closed sets it off, and the rule
/// above can only keep it off, never turn it on against that. See
/// [`crate::world::AbyssWorld::set_camera_active`].
#[derive(bevy_ecs::resource::Resource, Debug, Clone, Copy)]
pub struct EngineCamera {
    /// The camera [`enable_rendering`] spawned.
    pub entity: bevy_ecs::entity::Entity,
    /// Whether its host wants it drawn.
    pub shown: bool,
}

/// The directional light [`enable_rendering`] spawned, which lights a world that has none.
///
/// Without a light a lit material draws black (see the module docs), so the renderer brings
/// one; once a scene brings its own, two suns would light it twice as brightly. So
/// [`light_aside`] hides the engine's light while any non-engine directional light is in the
/// world, and shows it again when none is. It is in every world that renders, the game's
/// included, since a game drawn black looks broken.
///
/// It is hidden through its [`bevy_camera::visibility::Visibility`], which Bevy checks before
/// extracting a directional light (bevy_pbr 0.20.1, `src/render/light.rs:757-765`). A disabled
/// light, as the editor's Inspector disables an entity, does not count: "Disabled entities do
/// not show up in queries unless the query explicitly mentions them" (bevy_ecs 0.20.1,
/// `src/entity_disabling.rs:1`). A hidden one still does.
#[derive(bevy_ecs::resource::Resource, Debug, Clone, Copy)]
pub struct EngineLight {
    /// The light [`enable_rendering`] spawned.
    pub entity: bevy_ecs::entity::Entity,
}

/// Hides the engine's light while the world has a directional light of its own; see
/// [`EngineLight`].
///
/// Before visibility is propagated, so the frame it changes in is the frame that draws it.
fn light_aside(
    engine: Option<bevy_ecs::system::Res<EngineLight>>,
    lights: bevy_ecs::system::Query<
        (),
        (
            bevy_ecs::query::With<bevy_light::DirectionalLight>,
            bevy_ecs::query::Without<crate::engine::EngineOwned>,
        ),
    >,
    mut visibility: bevy_ecs::system::Query<&mut bevy_camera::visibility::Visibility>,
) {
    use bevy_camera::visibility::Visibility;

    let Some(engine) = engine else {
        return;
    };

    let wanted = if lights.is_empty() { Visibility::Inherited } else { Visibility::Hidden };

    if let Ok(mut shown) = visibility.get_mut(engine.entity)
        && *shown != wanted
    {
        *shown = wanted;
    }
}

/// Where the game's cameras draw while an editor shows the game in a view of its own.
///
/// # Why a texture
///
/// The Game view shows what the game's cameras draw, as the built game would look, beside a
/// Scene view with its own camera. The Scene view is a window rectangle the engine's camera is
/// confined to, which works because that camera is the editor's. The game's cameras are not:
/// confining one means writing its `Camera::viewport`, which a scene keeps and a game may set.
/// So the game is drawn whole into an image, as a game drawing into a window of that size would
/// be, and the panel shows the image. A camera's target is its own component, `RenderTarget`,
/// which a scene does not keep (see `crate::computed`), so nothing else of the game's is written.
///
/// [`route_game_cameras`] points every camera not marked [`crate::engine::EngineOwned`] at the
/// image every frame, before Bevy resolves camera targets. That catches cameras a scene brought,
/// a game spawned during play, or Stop restored, without anyone telling the editor.
///
/// While a screenshot at its own size is taken, the cameras draw into its image instead
/// ([`GameView::capture`]), which the panel does not show; the panel's image keeps its last frame
/// until they come back. See `crate::capture`.
#[derive(bevy_ecs::resource::Resource, Debug, Clone, Default)]
pub struct GameView {
    target: Option<bevy_camera::ImageRenderTarget>,
    capture: Option<bevy_camera::ImageRenderTarget>,
}

impl GameView {
    /// The image the panel shows, once an editor has asked for one.
    pub fn image(&self) -> Option<&bevy_asset::Handle<bevy_image::Image>> {
        self.target.as_ref().map(|target| &target.handle)
    }

    /// The image the panel shows and the scale it is drawn at, once an editor has asked for one.
    pub fn shown(&self) -> Option<&bevy_camera::ImageRenderTarget> {
        self.target.as_ref()
    }

    /// Where the game's cameras draw and the scale they draw at: a screenshot's own image while one
    /// is taken, and the panel's otherwise, once an editor has asked for one. What a camera drawing
    /// there says its target is.
    pub fn target(&self) -> Option<&bevy_camera::ImageRenderTarget> {
        self.capture.as_ref().or(self.target.as_ref())
    }

    /// Has the game's cameras draw into a screenshot's own image from the next frame on, or into
    /// the panel's again where `capture` is `None`.
    pub fn capture(&mut self, capture: Option<bevy_camera::ImageRenderTarget>) {
        self.capture = capture;
    }

    /// The screenshot's image the game's cameras draw into, while one is taken.
    pub fn captured(&self) -> Option<&bevy_camera::ImageRenderTarget> {
        self.capture.as_ref()
    }
}

/// The game's cameras that draw the screen: every camera the engine did not spawn for its own use,
/// but one that draws into a render texture or waits for one (`crate::render_texture`).
type GameCamera = (
    bevy_ecs::query::With<bevy_camera::Camera>,
    bevy_ecs::query::Without<crate::engine::EngineOwned>,
    bevy_ecs::query::Without<crate::render_texture::DrawsInto>,
    bevy_ecs::query::Without<crate::render_texture::DrawWhen>,
);

/// Points the game's cameras at the Game view; see [`GameView`].
///
/// Only when one is somewhere else, and then its projection is touched, for the reason
/// [`set_target`] gives: Bevy does not notice a camera's target changing. A Pixel Perfect Camera
/// draws into a picture of its own, which its presenter shows in the Game view
/// (`crate::pixel_camera`).
#[allow(clippy::type_complexity, reason = "the game's cameras but a Pixel Perfect Camera, at once")]
fn route_game_cameras(
    view: bevy_ecs::system::Res<GameView>,
    mut cameras: bevy_ecs::system::Query<
        (&mut bevy_camera::RenderTarget, Option<&mut bevy_camera::Projection>),
        (GameCamera, bevy_ecs::query::Without<crate::pixel_camera::PixelPerfectCamera>),
    >,
) {
    use bevy_camera::RenderTarget;
    use bevy_ecs::change_detection::DetectChangesMut;

    let Some(wanted) = view.target() else {
        return;
    };

    for (mut target, projection) in &mut cameras {
        let already = matches!(
            &*target,
            RenderTarget::Image(current)
                if current.handle == wanted.handle && current.scale_factor == wanted.scale_factor
        );

        if already {
            continue;
        }

        *target = RenderTarget::Image(wanted.clone());

        if let Some(mut projection) = projection {
            projection.set_changed();
        }
    }
}

/// Switches the engine's camera off where a camera of the game's draws; see [`EngineCamera`].
#[allow(clippy::type_complexity, reason = "each camera, whose it is and where it draws, at once")]
fn stand_aside(
    engine: Option<bevy_ecs::system::Res<EngineCamera>>,
    primary: bevy_ecs::system::Query<
        bevy_ecs::entity::Entity,
        bevy_ecs::query::With<bevy_window::PrimaryWindow>,
    >,
    mut cameras: bevy_ecs::system::Query<(
        bevy_ecs::entity::Entity,
        &mut bevy_camera::Camera,
        &bevy_camera::RenderTarget,
        bevy_ecs::query::Has<crate::engine::EngineOwned>,
        bevy_ecs::query::Has<crate::pixel_camera::PixelPresenter>,
    )>,
) {
    let Some(engine) = engine else {
        return;
    };

    let primary = primary.iter().next();
    let Ok((_, _, target, _, _)) = cameras.get(engine.entity) else {
        return;
    };
    let drawn_into = target.normalize(primary);

    // A Pixel Perfect Camera's presenter is the game's, drawing its camera's picture there.
    let covered = cameras.iter().any(|(entity, camera, target, engine_owned, presenter)| {
        entity != engine.entity
            && (!engine_owned || presenter)
            && camera.is_active
            && target.normalize(primary) == drawn_into
    });

    let wanted = engine.shown && !covered;

    if let Ok((_, mut camera, _, _, _)) = cameras.get_mut(engine.entity)
        && camera.is_active != wanted
    {
        camera.is_active = wanted;
    }
}

/// How many of the game's cameras are drawing: active, and not the engine's.
///
/// What an editor's Game view says "no cameras rendering" by. The engine's own camera is not
/// counted, because in an editor it is the Scene view's, and a Game view that showed the Scene
/// view's angle would be the confusion the Game view exists to end.
pub fn game_cameras(world: &mut bevy_ecs::world::World) -> u32 {
    let mut query = world.query_filtered::<&bevy_camera::Camera, bevy_ecs::query::Without<crate::engine::EngineOwned>>();

    query.iter(world).filter(|camera| camera.is_active).count() as u32
}

/// Shows the game in an image rather than a window: every camera of the game's draws into it from
/// the next frame on. See [`GameView`].
///
/// # Errors
///
/// [`crate::error::AbyssError::InvalidPaintFrame`] for a scale that is not a positive number.
pub fn show_game_in(
    world: &mut bevy_ecs::world::World,
    image: bevy_asset::Handle<bevy_image::Image>,
    scale: f32,
) -> crate::error::AbyssResult<()> {
    if !(scale.is_finite() && scale > 0.0) {
        return Err(crate::error::AbyssError::InvalidPaintFrame(format!(
            "a Game view drawn at a scale of {scale} has no size"
        )));
    }

    world.get_resource_or_init::<GameView>().target =
        Some(bevy_camera::ImageRenderTarget { handle: image, scale_factor: scale });

    Ok(())
}

/// How many entities the renderer decided to draw on the last frame.
///
/// `ViewVisibility` is **the renderer's own answer**: Bevy's `check_visibility` sets it in
/// `PostUpdate` for every entity that passed frustum culling for some view, and only those are
/// submitted, so this is as close to "did you draw this" as the main world gets without reading a
/// pixel. Zero with entities in the world means a camera or a transform problem, not an asset one.
///
/// Only entities with a `Mesh3d` are counted, so a camera and a light do not add two, and the
/// editor's painted meshes are excluded as they are no part of the scene.
pub fn visible_count(world: &mut bevy_ecs::world::World) -> u32 {
    let mut query = world.query_filtered::<&bevy_camera::visibility::ViewVisibility, (
        bevy_ecs::prelude::With<bevy_mesh::Mesh3d>,
        bevy_ecs::prelude::Without<crate::paint::PaintSurface>,
    )>();

    query.iter(world).filter(|visibility| visibility.get()).count() as u32
}

/// The version of Bevy the engine is built on, as the workspace's `Cargo.lock` pins it; a test
/// holds the two to each other, so an upgrade that forgets this is a failing test.
pub const BEVY_VERSION: &str = "0.20.1";

/// What the editor's Help > About says of the engine a world runs, as JSON: the Bevy it is built
/// on, and the graphics adapter its renderer chose and the API it draws through -
/// `{"bevy": "0.20.1", "adapter": "NVIDIA GeForce RTX 5080", "backend": "Vulkan"}` - the last two
/// null for a world that draws nothing.
///
/// The adapter is the one Bevy keeps in the main world as well as the render world once it has
/// made its renderer (bevy_render 0.20.1, `src/settings.rs:197`).
pub fn about(world: &bevy_ecs::world::World) -> String {
    let adapter = world.get_resource::<bevy_render::renderer::RenderAdapterInfo>();
    // wgpu's own names for its backends (wgpu-types 30.0.2, `src/backend.rs:67`), as people know
    // them.
    let backend = adapter.map(|adapter| {
        match adapter.backend.to_str() {
            "vulkan" => "Vulkan",
            "metal" => "Metal",
            "dx12" => "DirectX 12",
            "gl" => "OpenGL",
            "webgpu" => "WebGPU",
            other => other,
        }
        .to_string()
    });

    serde_json::json!({
        "bevy": BEVY_VERSION,
        "adapter": adapter.map(|adapter| adapter.name.clone()),
        "backend": backend,
    })
    .to_string()
}

#[cfg(test)]
mod tests {
    use super::*;

    /// The Bevy the engine says it is built on is the one the workspace's lock pins.
    #[test]
    fn the_bevy_named_is_the_one_locked() {
        let lock = include_str!("../../../Cargo.lock");
        let locked = lock
            .split("[[package]]")
            .find(|package| package.contains("name = \"bevy_ecs\""))
            .and_then(|package| package.lines().find(|line| line.starts_with("version = ")))
            .map(|line| line.trim_start_matches("version = ").trim_matches('"'));
        assert_eq!(locked, Some(BEVY_VERSION));
    }

    /// Bevy's renderer is built to compile a pipeline on a thread of its own, so a frame drawing
    /// something new does not wait for it: built without `multi_threaded`, it compiles each on the
    /// render thread (bevy_render 0.20.1, `src/render_resource/pipeline_cache.rs:1058-1090`). No
    /// test draws with a GPU, so the workspace's manifest is what says so.
    #[test]
    fn pipelines_are_compiled_off_the_frame() {
        let manifest = include_str!("../../../Cargo.toml");
        let features = manifest
            .lines()
            .find(|line| line.starts_with("bevy_render = "))
            .and_then(|line| line.split("features = [").nth(1));
        assert!(features.is_some_and(|features| features.contains("\"multi_threaded\"")));
    }

    /// A 2D and a 3D camera that say no MSAA of their own take the one the renderer was given, in
    /// place of the four samples every camera has from Bevy; one that says its own keeps it. Bevy's
    /// requirement made first, as its renderer makes it before the engine's.
    #[test]
    fn a_camera_with_no_msaa_of_its_own_takes_the_one_given() {
        let mut app = App::new();
        app.register_required_components::<bevy_camera::Camera, Msaa>();
        camera_msaa(&mut app, Msaa::Off);

        let world = app.world_mut();
        let flat = world.spawn(bevy_camera::Camera2d).id();
        let deep = world.spawn(Camera3d::default()).id();
        let own = world.spawn((bevy_camera::Camera2d, Msaa::Sample8)).id();
        let bare = world.spawn(bevy_camera::Camera::default()).id();
        assert_eq!(world.get::<Msaa>(flat), Some(&Msaa::Off));
        assert_eq!(world.get::<Msaa>(deep), Some(&Msaa::Off));
        assert_eq!(world.get::<Msaa>(own), Some(&Msaa::Sample8), "its own kept");
        assert_eq!(
            world.get::<Msaa>(bare),
            Some(&Msaa::Sample4),
            "a camera neither 2D nor 3D, Bevy's"
        );

        // Given again, as a second world in the same process would give it: nothing refused.
        camera_msaa(&mut app, Msaa::Sample2);
        let again = app.world_mut().spawn(bevy_camera::Camera2d).id();
        assert_eq!(app.world().get::<Msaa>(again), Some(&Msaa::Off), "the first kept");
    }

    /// A file is loaded without a `.meta` of Bevy's looked for beside it: a broken one there is
    /// never read, where Bevy's default fails the load on it.
    #[test]
    fn a_file_is_loaded_without_looking_for_a_meta_beside_it() {
        use bevy_asset::{AssetServer, LoadState};

        let root = std::env::temp_dir().join(format!("abyss-no-meta-{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&root);
        std::fs::create_dir_all(&root).unwrap();
        image::RgbaImage::from_pixel(2, 2, image::Rgba([255, 0, 0, 255]))
            .save(root.join("red.png"))
            .unwrap();
        std::fs::write(root.join("red.png.meta"), "not a meta of Bevy's").unwrap();

        let setup = crate::world::WorldSetup::assets(Some(root.to_str().unwrap()));
        let mut world = crate::world::AbyssWorld::with(&setup).unwrap();
        let image =
            world.bevy_world().resource::<AssetServer>().load::<bevy_image::Image>("red.png");
        let deadline = std::time::Instant::now() + std::time::Duration::from_secs(10);
        let state = loop {
            world.update_bevy().unwrap();
            let state = world.bevy_world().resource::<AssetServer>().load_state(&image);
            if !matches!(state, LoadState::NotLoaded | LoadState::Loading)
                || std::time::Instant::now() > deadline
            {
                break state;
            }
            std::thread::sleep(std::time::Duration::from_millis(2));
        };
        assert!(state.is_loaded(), "{state:?}");
        let _ = std::fs::remove_dir_all(root);
    }

    /// A world that draws nothing is about its Bevy alone.
    #[test]
    fn a_world_without_a_renderer_names_no_adapter() {
        let world = bevy_ecs::world::World::new();
        let said: serde_json::Value = serde_json::from_str(&about(&world)).unwrap();
        assert_eq!(said["bevy"], BEVY_VERSION);
        assert!(said["adapter"].is_null() && said["backend"].is_null(), "{said}");
    }

    /// A projection is laid out as C# reads one.
    #[test]
    fn a_projection_is_laid_out_as_csharp_reads_it() {
        assert_eq!(core::mem::size_of::<SceneProjection>(), 16);
        assert_eq!(core::mem::offset_of!(SceneProjection, near), 4);
        assert_eq!(core::mem::offset_of!(SceneProjection, far), 8);
        assert_eq!(core::mem::offset_of!(SceneProjection, across), 12);
    }

    /// The engine's camera projects as the Scene panel asks: in perspective by the field of view
    /// and the planes given; orthographic, as much of the world as asked along its view's shorter
    /// side and its near plane behind it; and back. Asked again the same, nothing is written, so
    /// Bevy works nothing out again. A projection that projects nothing is refused, and a camera
    /// gone is no renderer.
    #[test]
    fn the_engine_camera_projects_as_the_scene_panel_asks() {
        use bevy_camera::{Projection, ScalingMode};
        use bevy_ecs::change_detection::DetectChanges;

        let mut world = bevy_ecs::world::World::new();
        let camera =
            world.spawn((bevy_camera::Camera::default(), bevy_camera::Projection::default())).id();
        let changed = |world: &bevy_ecs::world::World| {
            world.entity(camera).get_ref::<Projection>().expect("a projection").is_changed()
        };

        let perspective = SceneProjection { fov: 0.5, near: 0.01, far: 2000.0, across: 0.0 };
        set_projection(&mut world, camera, &perspective).unwrap();
        match world.get::<Projection>(camera) {
            Some(Projection::Perspective(now)) => {
                assert_eq!((now.fov, now.near, now.far), (0.5, 0.01, 2000.0));
            }
            other => panic!("in perspective, not {other:?}"),
        }
        world.clear_trackers();
        set_projection(&mut world, camera, &perspective).unwrap();
        assert!(!changed(&world), "asked again the same");

        let flat = SceneProjection { fov: 0.0, near: -4000.0, far: 4000.0, across: 4.0 };
        set_projection(&mut world, camera, &flat).unwrap();
        match world.get::<Projection>(camera) {
            Some(Projection::Orthographic(now)) => {
                assert_eq!((now.near, now.far), (-4000.0, 4000.0));
                assert!(matches!(
                    now.scaling_mode,
                    ScalingMode::AutoMin { min_width: 4.0, min_height: 4.0 }
                ));
            }
            other => panic!("orthographic, not {other:?}"),
        }
        world.clear_trackers();
        set_projection(&mut world, camera, &flat).unwrap();
        assert!(!changed(&world), "asked again the same, orthographic");

        set_projection(&mut world, camera, &perspective).unwrap();
        assert!(matches!(world.get::<Projection>(camera), Some(Projection::Perspective(_))));

        for nothing in [
            SceneProjection { fov: 4.0, ..perspective },
            SceneProjection { near: 0.0, ..perspective },
            SceneProjection { far: 0.001, ..perspective },
            SceneProjection { far: f32::NAN, ..perspective },
            SceneProjection { across: 0.0, ..flat },
        ] {
            assert!(
                matches!(
                    set_projection(&mut world, camera, &nothing),
                    Err(crate::error::AbyssError::InvalidProjection(_))
                ),
                "{nothing:?}"
            );
        }

        world.despawn(camera);
        assert!(matches!(
            set_projection(&mut world, camera, &perspective),
            Err(crate::error::AbyssError::NoRenderer)
        ));
    }

    /// A viewport with no pixels in it is refused rather than handed to the driver.
    ///
    /// It is the shape an interface produces the moment a panel is dragged shut, and what `wgpu`
    /// does with it is refuse the render pass from inside the driver - which surfaces as a panic
    /// with no mention of a viewport in it.
    #[test]
    fn a_viewport_with_no_pixels_is_refused() {
        let mut world = bevy_ecs::world::World::new();
        let camera = world.spawn(bevy_camera::Camera::default()).id();

        assert!(set_viewport(&mut world, camera, Some((0, 0, 0, 100))).is_err());
        assert!(set_viewport(&mut world, camera, Some((0, 0, 100, 0))).is_err());
        assert!(set_viewport(&mut world, camera, Some((0, 0, 100, 100))).is_ok());
        assert!(set_viewport(&mut world, camera, None).is_ok(), "filling the window is allowed");
    }

    /// Moving the camera to another window makes Bevy recompute what it knows about its target.
    ///
    /// `camera_system` does not notice a changed `RenderTarget` on its own, so the projection is
    /// touched. And moving it to where it already is touches nothing, because the editor says where
    /// the scene is every frame and a recompute every frame is a cost for nothing.
    #[test]
    fn moving_the_camera_to_another_window_makes_bevy_recompute_its_target() {
        use bevy_ecs::change_detection::DetectChanges;

        let mut world = bevy_ecs::world::World::new();
        let camera =
            world.spawn((bevy_camera::Camera::default(), bevy_camera::Projection::default())).id();
        let window = world.spawn(bevy_window::Window::default()).id();

        let touched = |world: &bevy_ecs::world::World| {
            world
                .entity(camera)
                .get_ref::<bevy_camera::Projection>()
                .expect("a projection")
                .is_changed()
        };

        world.clear_trackers();
        set_target(&mut world, camera, None).expect("a camera");
        assert!(!touched(&world), "it was already drawing into the primary");
        assert_eq!(target(&world, camera), None);

        set_target(&mut world, camera, Some(window)).expect("a camera");
        assert!(touched(&world));
        assert_eq!(target(&world, camera), Some(window));

        world.clear_trackers();
        set_target(&mut world, camera, Some(window)).expect("a camera");
        assert!(!touched(&world), "and moving it where it already is changes nothing");

        set_target(&mut world, camera, None).expect("a camera");
        assert_eq!(target(&world, camera), None, "and it can go back");
    }

    /// Switching the camera off is `is_active`, and saying what it already is is not a change.
    #[test]
    fn switching_the_camera_off_and_on_changes_only_when_it_differs() {
        use bevy_ecs::change_detection::DetectChanges;

        let mut world = bevy_ecs::world::World::new();
        let camera = world.spawn(bevy_camera::Camera::default()).id();

        let read = |world: &bevy_ecs::world::World| {
            let found = world.entity(camera).get_ref::<bevy_camera::Camera>().expect("a camera");
            (found.is_active, found.is_changed())
        };

        world.clear_trackers();
        set_active(&mut world, camera, true).expect("a camera");
        assert_eq!(read(&world), (true, false), "it was already on");

        set_active(&mut world, camera, false).expect("a camera");
        assert_eq!(read(&world), (false, true));

        let nobody = world.spawn_empty().id();
        assert!(set_active(&mut world, nobody, false).is_err());
    }

    /// Every camera of the game's is pointed at the Game view, and the engine's own is left where
    /// it was - once, since pointing one where it already is would recompute it at every frame - and
    /// so is one that draws into a render texture.
    #[test]
    fn the_game_s_cameras_draw_into_the_game_view_and_the_engine_s_does_not() {
        use bevy_camera::RenderTarget;
        use bevy_ecs::change_detection::DetectChanges;
        use bevy_ecs::system::RunSystemOnce;

        let mut world = bevy_ecs::world::World::new();
        world.init_resource::<GameView>();

        let game =
            world.spawn((bevy_camera::Camera::default(), bevy_camera::Projection::default())).id();
        let engine = world.spawn((bevy_camera::Camera::default(), crate::engine::EngineOwned)).id();
        let picture = bevy_asset::Handle::<bevy_image::Image>::default();
        let monitor = world
            .spawn((
                bevy_camera::Camera::default(),
                crate::render_texture::DrawsInto(picture.clone()),
            ))
            .id();

        world.run_system_once(route_game_cameras).expect("it runs");
        assert!(
            matches!(world.get::<RenderTarget>(game), Some(RenderTarget::Window(_))),
            "with no Game view, a camera draws where it did",
        );

        let image = bevy_asset::Handle::<bevy_image::Image>::default();
        show_game_in(&mut world, image.clone(), 1.5).expect("a scale");
        world.clear_trackers();
        world.run_system_once(route_game_cameras).expect("it runs");

        let routed = |world: &bevy_ecs::world::World| match world.get::<RenderTarget>(game) {
            Some(RenderTarget::Image(target)) => Some((target.handle.clone(), target.scale_factor)),
            _ => None,
        };
        let touched = |world: &bevy_ecs::world::World| {
            world.entity(game).get_ref::<bevy_camera::Projection>().expect("one").is_changed()
        };

        assert_eq!(routed(&world), Some((image.clone(), 1.5)));
        assert!(touched(&world), "Bevy has to be told the target changed");
        assert!(matches!(world.get::<RenderTarget>(engine), Some(RenderTarget::Window(_))));
        assert!(
            matches!(world.get::<RenderTarget>(monitor), Some(RenderTarget::Window(_))),
            "a camera drawing into a render texture is not the Game view's",
        );

        world.clear_trackers();
        world.run_system_once(route_game_cameras).expect("it runs");
        assert!(!touched(&world), "and pointing it where it already is changes nothing");

        assert!(show_game_in(&mut world, image, 0.0).is_err(), "a scale of nothing is refused");
    }

    /// The engine's camera draws only where no camera of the game's does, and never against its
    /// host's wish.
    #[test]
    fn the_engine_s_camera_stands_aside_where_a_game_s_draws() {
        use bevy_camera::RenderTarget;
        use bevy_ecs::system::RunSystemOnce;

        let mut world = bevy_ecs::world::World::new();
        world.spawn((bevy_window::Window::default(), bevy_window::PrimaryWindow));
        let engine = world.spawn((bevy_camera::Camera::default(), crate::engine::EngineOwned)).id();
        world.insert_resource(EngineCamera { entity: engine, shown: true });

        let active = |world: &mut bevy_ecs::world::World| {
            world.run_system_once(stand_aside).expect("it runs");
            world.get::<bevy_camera::Camera>(engine).expect("a camera").is_active
        };

        assert!(active(&mut world), "alone, it draws");

        let game = world.spawn(bevy_camera::Camera::default()).id();
        assert!(!active(&mut world), "a game's camera in the same window takes over");

        world.get_mut::<bevy_camera::Camera>(game).expect("a camera").is_active = false;
        assert!(active(&mut world), "and one switched off does not");

        world.get_mut::<bevy_camera::Camera>(game).expect("a camera").is_active = true;
        world
            .entity_mut(game)
            .insert(RenderTarget::Image(bevy_asset::Handle::<bevy_image::Image>::default().into()));
        assert!(active(&mut world), "nor one drawing somewhere else, as in an editor's Game view");

        world.spawn((bevy_camera::Camera::default(), crate::engine::EngineOwned));
        assert!(active(&mut world), "nor the engine's other cameras, which draw its interfaces");

        world.resource_mut::<EngineCamera>().shown = false;
        assert!(!active(&mut world), "and its host's switch is kept");
    }

    /// The engine's light is hidden while the world has a directional light of its own, and shown
    /// again when it has none: one taken away, or switched off, gives the scene back its light.
    #[test]
    fn the_engine_s_light_stands_aside_for_a_scene_s() {
        use bevy_camera::visibility::Visibility;
        use bevy_ecs::entity_disabling::Disabled;
        use bevy_ecs::system::RunSystemOnce;
        use bevy_light::DirectionalLight;

        let mut world = bevy_ecs::world::World::new();
        let engine = world.spawn((DirectionalLight::default(), crate::engine::EngineOwned)).id();
        world.insert_resource(EngineLight { entity: engine });

        let shown = |world: &mut bevy_ecs::world::World| {
            world.run_system_once(light_aside).expect("it runs");
            *world.get::<Visibility>(engine).expect("a light is visible or not")
        };

        assert_eq!(shown(&mut world), Visibility::Inherited, "alone, it lights the scene");

        world.spawn(bevy_light::PointLight::default());
        assert_eq!(shown(&mut world), Visibility::Inherited, "a lamp is not a sun");

        let sun = world.spawn(DirectionalLight::default()).id();
        assert_eq!(shown(&mut world), Visibility::Hidden, "a scene's sun takes over");

        world.entity_mut(sun).insert(Visibility::Hidden);
        assert_eq!(shown(&mut world), Visibility::Hidden, "hidden, it is still the scene's sun");

        world.entity_mut(sun).insert(Disabled);
        assert_eq!(shown(&mut world), Visibility::Inherited, "switched off, it is not there");

        world.entity_mut(sun).remove::<Disabled>();
        assert_eq!(shown(&mut world), Visibility::Hidden);

        world.entity_mut(sun).remove::<DirectionalLight>();
        assert_eq!(
            shown(&mut world),
            Visibility::Inherited,
            "and its light taken off, the engine's comes back"
        );

        world.spawn((DirectionalLight::default(), crate::engine::EngineOwned));
        assert_eq!(
            shown(&mut world),
            Visibility::Inherited,
            "the engine's own lights do not count"
        );
    }

    /// The light the renderer brings is the engine's, which a hierarchy leaves out, and stands
    /// aside by itself, at every frame, once a scene brings its own.
    #[test]
    fn the_renderer_s_light_is_the_engine_s_and_stands_aside_by_itself() {
        use bevy_camera::visibility::Visibility;

        let mut app = App::new();
        let light = engine_light(&mut app);

        assert!(app.world().entity(light).contains::<crate::engine::EngineOwned>());
        assert_eq!(app.world().resource::<EngineLight>().entity, light);

        app.update();
        assert_eq!(app.world().get::<Visibility>(light), Some(&Visibility::Inherited));

        app.world_mut().spawn(bevy_light::DirectionalLight::default());
        app.update();
        assert_eq!(app.world().get::<Visibility>(light), Some(&Visibility::Hidden));
    }

    /// The game's cameras are the ones that are not the engine's, and only the active ones count.
    #[test]
    fn the_game_s_cameras_are_counted_and_the_engine_s_are_not() {
        let mut world = bevy_ecs::world::World::new();
        world.spawn((bevy_camera::Camera::default(), crate::engine::EngineOwned));

        assert_eq!(game_cameras(&mut world), 0);

        let game = world.spawn(bevy_camera::Camera::default()).id();
        assert_eq!(game_cameras(&mut world), 1);

        world.get_mut::<bevy_camera::Camera>(game).expect("a camera").is_active = false;
        assert_eq!(game_cameras(&mut world), 0);
    }

    /// Confining a camera that is not there says so rather than doing nothing.
    #[test]
    fn a_viewport_on_a_camera_that_does_not_exist_is_refused() {
        let mut world = bevy_ecs::world::World::new();
        let nobody = world.spawn_empty().id();

        assert!(set_viewport(&mut world, nobody, None).is_err());
    }

    /// The default is a color somebody can see, not black.
    ///
    /// Nothing here installs the renderer: it needs a GPU device and a window surface, neither of
    /// which a test harness has. The renderer is demonstrated by the sample the docs name, the
    /// same way the window is.
    #[test]
    fn the_default_clear_color_is_distinguishable_from_nothing_being_drawn() {
        let spec = RenderSpec::default();

        assert!(spec.clear_color[3] > 0.0, "a transparent clear proves nothing");
        assert!(
            spec.clear_color[..3].iter().any(|channel| *channel > 0.01),
            "black is what a window that is not being drawn to looks like",
        );
    }

    /// Assets without a renderer, which is what makes the asset boundary testable at all.
    #[test]
    fn assets_can_be_enabled_with_no_gpu_in_sight() {
        let mut app = App::new();
        enable_assets(&mut app, None);

        assert!(app.world().get_resource::<bevy_asset::Assets<bevy_mesh::Mesh>>().is_some());
        assert!(
            app.world().get_resource::<bevy_asset::Assets<bevy_pbr::StandardMaterial>>().is_some()
        );
    }

    /// Calling it twice is a no-op rather than a panic, because `enable_rendering` calls it too.
    #[test]
    fn enabling_assets_twice_is_harmless() {
        let mut app = App::new();
        enable_assets(&mut app, None);
        enable_assets(&mut app, None);

        assert!(app.world().get_resource::<bevy_asset::Assets<bevy_mesh::Mesh>>().is_some());
    }
}
