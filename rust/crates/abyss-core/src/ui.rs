//! A game's UI: Bevy's own UI, plus what Bevy leaves to a game.
//!
//! # Bevy's, not the engine's
//!
//! An element is an entity with a `Node`, laid out by Taffy (flexbox, grid and block), its text
//! shaped by parley, drawn by a UI pass in the camera that draws it, and picked by Bevy's UI
//! picking backend (bevy_ui 0.20.1, `src/lib.rs:146-204`; bevy_ui_render 0.20.1,
//! `src/lib.rs:212-308`). The unstyled controls of `bevy_ui_widgets` (a button is a `Button` that
//! sends `Activate`) are what is pressed (bevy_ui_widgets 0.20.1, `src/button.rs:24-58`). So an
//! element is drawn, laid out and hit like anything Bevy draws, and the engine adds on top: which
//! camera draws a game's document, the pointer that reaches it, its default font and its scale.
//!
//! # The pointer is the engine's
//!
//! Bevy's own mouse pointer reads the window's input directly (bevy_picking 0.20.1,
//! `src/input.rs:116-200`), so in the editor every click on a panel would be the game's. It is
//! left out, and the engine feeds its own pointer instead ([`pointer`](mod@pointer)) from what
//! the input gate says the game has: the cursor in the game's image while the game has the mouse,
//! on the target the UI camera draws to (the Game panel's image in the editor, the window in a
//! standalone game). The same path serves both.
//!
//! # Roboto, until a game names its own
//!
//! Bevy's text uses the font at the default asset id where an element names none (bevy_text 0.20.1,
//! `src/text.rs:546-550`), which its `default_font` feature fills with a subset of Fira Mono
//! (`src/lib.rs:84-86`, `:146-152`). The engine fills it with Roboto instead, the editor's own
//! font, from `assets/fonts/Roboto`: a variable font, so every weight from thin to black, covering
//! Latin, Greek and Cyrillic. It is compiled into the engine, so it ships with every game that has
//! an interface, and its license with it (`CREDITS.md`).
//!
//! # Left out of a game with none
//!
//! The interface is a module of the engine, the `ui` feature: a game whose packs hold no document,
//! stylesheet or font, and whose code shows none, is built without it, and without Bevy's UI, its
//! text, bevy_flair and the rest with it. What every game's C# says as it starts and asks each
//! frame - its theme, its reference resolution, its documents' events and those a scene wants
//! shown - is in every build (`ui/shared.rs`), and there answers that nothing happened
//! (`crate::world`'s `ui_left_out`).

#[cfg(feature = "ui")]
use bevy_app::App;
#[cfg(feature = "ui")]
use bevy_asset::{AssetId, Assets};
#[cfg(feature = "ui")]
use bevy_ecs::schedule::IntoScheduleConfigs;
#[cfg(feature = "ui")]
use bevy_text::Font;

#[cfg(feature = "ui")]
pub mod backdrop;
#[cfg(feature = "ui")]
pub mod canvas;
#[cfg(feature = "ui")]
mod click;
#[cfg(feature = "ui")]
pub(crate) mod conic;
#[cfg(feature = "ui")]
pub mod controls;
#[cfg(feature = "ui")]
pub mod document;
#[cfg(feature = "ui")]
mod drag_scroll;
#[cfg(feature = "ui")]
pub mod dropdown;
pub mod entry;
#[cfg(feature = "ui")]
pub mod follow;
#[cfg(feature = "ui")]
pub mod font;
#[cfg(feature = "ui")]
pub mod image;
#[cfg(feature = "ui")]
pub mod imported_fonts;
#[cfg(feature = "ui")]
pub(crate) mod interpolate;
#[cfg(feature = "ui")]
pub mod keyboard;
#[cfg(feature = "ui")]
pub mod localized;
#[cfg(feature = "ui")]
pub(crate) mod logical;
pub mod material;
#[cfg(feature = "ui")]
pub mod mirror;
#[cfg(feature = "ui")]
pub mod navigation;
#[cfg(feature = "ui")]
pub mod opacity;
#[cfg(feature = "ui")]
pub mod origin;
#[cfg(feature = "ui")]
pub mod panel;
#[cfg(feature = "ui")]
pub mod pointer;
#[cfg(feature = "ui")]
pub mod rich_text;
#[cfg(feature = "ui")]
pub mod rules;
#[cfg(feature = "ui")]
pub mod scrollbar;
#[cfg(feature = "ui")]
mod settled_text;
#[cfg(feature = "ui")]
mod shaders;
#[cfg(feature = "ui")]
pub(crate) mod shadow;
mod shared;
#[cfg(feature = "ui")]
pub mod sheet;
#[cfg(feature = "ui")]
pub mod sheet_image;
#[cfg(feature = "ui")]
pub mod sound;
#[cfg(feature = "ui")]
pub mod style;
#[cfg(feature = "ui")]
pub mod template;
#[cfg(feature = "ui")]
pub mod text_effects;
#[cfg(feature = "ui")]
pub mod text_material;
#[cfg(feature = "ui")]
pub mod text_outline;
#[cfg(feature = "ui")]
pub mod tinted_letters;
#[cfg(feature = "ui")]
pub(crate) mod visibility;

#[cfg(feature = "ui")]
pub use backdrop::{BackdropFilter, BackdropSettings, BackdropSource};
#[cfg(feature = "ui")]
pub use document::{
    DocumentRoot, Expected, UiDocument, UiEvents, click, expect, focus, focused, hide, parts,
    set_text, show, text_of, wanted,
};
#[cfg(feature = "ui")]
pub use dropdown::{
    UiDropdown, UiDropdownLabel, UiDropdownList, UiDropdownOpens, UiDropdownOption,
};
#[cfg(feature = "ui")]
pub use follow::UiFollow;
#[cfg(feature = "ui")]
pub use mirror::UiMirror;
#[cfg(feature = "ui")]
pub use opacity::UiOpacity;
#[cfg(feature = "ui")]
pub use origin::UiTransformOrigin;
#[cfg(feature = "ui")]
pub use pointer::POINTER;
#[cfg(feature = "ui")]
pub use scrollbar::UiScrollbar;
pub use shared::{DocumentPart, PanelSurface, UiEvent, UiReference, UiWanted, ui_event_kind};
#[cfg(feature = "ui")]
pub use sound::{UiSound, UiSoundPlayed, UiSounds};
#[cfg(feature = "ui")]
pub use style::{UiClasses, UiInline, UiPreviewClasses, UiStyleSheets, UiTheme, UiTouch};
#[cfg(feature = "ui")]
pub use template::TemplateRoot;

/// Roboto's bytes: the font a game's interface is drawn in until the game names its own.
#[cfg(feature = "ui")]
pub(crate) const DEFAULT_FONT: &[u8] =
    include_bytes!("../../../../assets/fonts/Roboto/Roboto-VariableFont_wdth,wght.ttf");

/// The family name Roboto registers itself under, which the generic sans-serif family is pointed
/// at.
#[cfg(feature = "ui")]
pub(crate) const DEFAULT_FONT_FAMILY: &str = "Roboto";

/// Adds Bevy's UI to a world with assets: layout, text, picking from the engine's pointer, focus
/// and the unstyled controls. A world with no renderer lays its interface out and hits it as a
/// drawn one does, which is what makes it testable without a window.
#[cfg(feature = "ui")]
pub(crate) fn install(app: &mut App) {
    use bevy_reflect::std_traits::ReflectDefault;

    // Once: a world that draws is given its assets first and asks again as it is given its
    // renderer, and a second observer would hear every click twice.
    if app.world().contains_resource::<UiEvents>() {
        return;
    }

    // What the interface's focus reads - buttons held, keys and wheels as they come
    // (bevy_ui 0.20.1, `src/focus.rs:169-177`; bevy_input_focus 0.20.1, `src/lib.rs:340-362`) -
    // which every world the engine makes has already, and an app made by hand may not.
    if !app.is_plugin_added::<bevy_input::InputPlugin>() {
        app.add_plugins(bevy_input::InputPlugin);
    }
    if !app.is_plugin_added::<bevy_text::TextPlugin>() {
        app.add_plugins(bevy_text::TextPlugin);
    }
    if !app.is_plugin_added::<bevy_input_focus::InputFocusPlugin>() {
        app.add_plugins(bevy_input_focus::InputFocusPlugin);
    }
    if !app.is_plugin_added::<bevy_input_focus::InputDispatchPlugin>() {
        app.add_plugins(bevy_input_focus::InputDispatchPlugin);
    }
    // Picking without Bevy's own input: the pointer is the engine's ([`pointer`]).
    if !app.is_plugin_added::<bevy_picking::PickingPlugin>() {
        app.add_plugins(bevy_picking::PickingPlugin);
    }
    if !app.is_plugin_added::<bevy_picking::InteractionPlugin>() {
        app.add_plugins(bevy_picking::InteractionPlugin);
    }
    if !app.is_plugin_added::<bevy_ui::UiPlugin>() {
        app.add_plugins(bevy_ui::UiPlugin);
    }
    // A text field reads what an input method composes (bevy_ui_widgets 0.20.1,
    // `src/text_input.rs:541-556`), which the window's plugin registers; a world with no window has
    // none to read and is given the message anyway, so the field is there and hears nothing.
    if !app.world().contains_resource::<bevy_ecs::message::Messages<bevy_window::Ime>>() {
        app.add_message::<bevy_window::Ime>();
    }
    app.add_plugins(bevy_ui_widgets::UiWidgetsPlugins);

    // Moving focus: Bevy's Tab order, its click to focus, and its directions between elements;
    // driven by the UI map, and modal documents held, by the engine (see [`navigation`]).
    if !app.is_plugin_added::<bevy_input_focus::tab_navigation::TabNavigationPlugin>() {
        app.add_plugins(bevy_input_focus::tab_navigation::TabNavigationPlugin);
    }
    if !app
        .is_plugin_added::<bevy_input_focus::directional_navigation::DirectionalNavigationPlugin>()
    {
        app.add_plugins(bevy_input_focus::directional_navigation::DirectionalNavigationPlugin);
    }
    controls::install(app);
    keyboard::install(app);
    dropdown::install(app);
    click::install(app);
    localized::install(app);
    app.init_resource::<navigation::ModalHold>();
    app.add_observer(navigation::forget_directions);
    app.add_observer(navigation::show_focused);

    // Stylesheets: CSS read by bevy_flair and applied to the elements' components; see [`style`].
    // It follows the window's theme for `prefers-color-scheme` and asks for a redraw as a style
    // moves (bevy_flair_style 0.8.1, `src/systems.rs`), which a world with no window is given the
    // messages of anyway.
    if !app.world().contains_resource::<bevy_ecs::message::Messages<bevy_window::WindowEvent>>() {
        app.add_message::<bevy_window::WindowEvent>();
    }
    if !app.world().contains_resource::<bevy_ecs::message::Messages<bevy_window::RequestRedraw>>() {
        app.add_message::<bevy_window::RequestRedraw>();
    }
    app.add_plugins(bevy_flair::FlairPlugin);
    // What flair keeps of an element it styles brought with its type, however the element's
    // components come: flair types widgets that bring no Node, as Bevy's Button does not
    // (bevy_flair_style 0.9.0, `src/lib.rs:354-365`; bevy_ui_widgets 0.20.1,
    // `src/button.rs:27-31`), and the type's hook refuses an element without it
    // (`src/components.rs:383-398`) - which a button added before its Node is, as the engine's
    // probe of what a load gives adds them.
    let _ = app.try_register_required_components::<
        bevy_flair::style::components::TypeName,
        bevy_flair::style::components::StyleData,
    >();
    // A sheet's conic gradients past half a turn as written, which flair reads as less.
    conic::install(app);
    // What moves an interface beyond what flair and Bevy draw: an element faded with what is
    // under it, `visibility` stepping through a transition as on the web, and the point an element
    // is scaled and turned around.
    opacity::install(app);
    // What an element does to the picture behind it: CSS's `backdrop-filter`, and liquid glass.
    backdrop::install(app);
    // Tags in a text shown as spans, once the language and the sheets have said what it is and how
    // it looks, before it is measured; and its letters moved and revealed once it is laid out. See
    // [`rich_text`] and [`text_effects`].
    text_effects::install(app);
    app.add_systems(
        bevy_app::PostUpdate,
        (rich_text::show, text_effects::restart)
            .chain()
            .after(localized::fill)
            .after(bevy_flair::style::StyleSystems::ApplyComputedProperties)
            // Clips, tweens and the canvas's settled sizes write the font and color its spans take.
            .after(crate::animation::hold_curves)
            .after(crate::tween::advance)
            .after(canvas::settle_styled)
            .before(bevy_ui::UiSystems::Content),
    );
    app.add_systems(bevy_app::PostUpdate, text_effects::look.after(bevy_ui::UiSystems::PostLayout));
    // A text whose material draws its letters; see [`text_material`].
    text_material::install(app);
    // Outlines and glows around a text's letters, found once it is laid out; see [`text_outline`].
    text_outline::install(app);
    // Letters of a font made from pictures that the text's color tints; see [`tinted_letters`].
    tinted_letters::install(app);
    visibility::install(app);
    interpolate::install(app);
    origin::install(app);
    // A bar on each element whose content scrolls, drawn over it and dragged; see [`scrollbar`].
    scrollbar::install(app);
    // A scroll area's content dragged by a finger or the mouse, and flung; see `drag_scroll`.
    drag_scroll::install(app);
    canvas::install(app);
    app.register_type::<UiClasses>();
    app.register_type::<UiPreviewClasses>();
    app.register_type::<UiInline>();
    app.register_type::<UiMirror>();
    app.register_type::<UiStyleSheets>();
    app.init_resource::<UiTheme>();
    app.init_resource::<UiTouch>();
    app.add_observer(style::finish_transition);

    // A button has a default (bevy_ui_widgets 0.20.1, `src/button.rs:27`) that its reflection does
    // not say it has (`:29-30`), so it could be neither added from the inspector nor made again by
    // a load, which starts a component from its default.
    app.register_type_data::<bevy_ui_widgets::Button, ReflectDefault>();

    default_font(app);
    // A font for each language, which a stylesheet names by its localized asset's path.
    crate::asset::localized::install_fonts(app);
    // The images a stylesheet names, read as the engine reads an image, a localized one too.
    sheet_image::install(app);
    // The sounds a stylesheet gives an interface as it is used; see [`sound`].
    sound::install(app);

    // A game's documents: each shown as it is built, which camera draws it, the engine's pointer,
    // the focus let go of while the game has no keyboard, the reference resolution and what the
    // game's code hears.
    app.init_resource::<UiEvents>();
    app.init_resource::<UiReference>();
    app.init_resource::<Expected>();
    app.init_resource::<pointer::Fed>();
    app.add_observer(document::heard_activate);
    app.add_observer(document::heard_press);
    panel::install(app);
    app.register_type::<UiFollow>();
    app.add_systems(
        bevy_app::PreUpdate,
        (panel::route, pointer::feed, pointer::unfocus)
            .chain()
            .after(crate::input::actions::InputActionSystems)
            .before(bevy_picking::PickingSystems::ProcessInput),
    );
    // Focus put back, and Tab taken into a modal document, before Bevy hands the keys to what has
    // focus; and that only while the game has the keyboard.
    app.add_systems(
        bevy_app::PreUpdate,
        navigation::tab_into_modal
            .run_if(pointer::game_has_keyboard)
            .after(pointer::unfocus)
            // The modal document held as it is this frame, which Tab goes into.
            .after(navigation::hold_for_modal)
            .after(bevy_input::InputSystems)
            .before(bevy_input_focus::InputFocusSystems::Dispatch),
    );
    app.configure_sets(
        bevy_app::PreUpdate,
        bevy_input_focus::InputFocusSystems::Dispatch.run_if(pointer::game_has_keyboard),
    );
    // And what an input method composes, as its keys: an editor's own field composed into while the
    // game does not have the keyboard is not the game's field's.
    app.configure_sets(
        bevy_app::PreUpdate,
        bevy_ui_widgets::ImeSystems::HandleEvents.run_if(pointer::game_has_keyboard),
    );
    // A panel engaged let go of before a modal document holds the game, so it finds the maps as the
    // game had them; one engaged by Submit after Bevy hands the keys to what has focus, so the
    // Enter that engages it presses nothing on it too (see [`panel`]).
    app.add_systems(
        bevy_app::PreUpdate,
        (
            panel::let_go,
            navigation::hold_for_modal,
            navigation::drive.after(navigation::tab_into_modal),
            panel::engage_by_keys.after(bevy_input_focus::InputFocusSystems::Dispatch),
        )
            .chain()
            .after(pointer::feed)
            .after(pointer::unfocus)
            .after(crate::input::actions::InputActionSystems),
    );
    app.add_systems(
        bevy_app::PreUpdate,
        navigation::give_keys_to_field.before(crate::input::actions::InputActionSystems),
    );
    app.add_systems(
        bevy_app::PostUpdate,
        (
            document::adopt,
            // After what else moves what is drawn before the interface is laid out: it makes
            // cameras and surfaces, and takes the world to do it. The sprites' frame preview
            // follows the editor's model preview, so this comes after both.
            panel::make.after(crate::sprite::preview::follow),
            document::place,
            pointer::scale,
        )
            .chain()
            .after(bevy_camera::CameraUpdateSystems)
            // After what animates it, Bevy's clips and the engine's curves and frames, as Bevy
            // prepares its own interface after its animation (bevy_ui 0.20.1, `src/lib.rs:161`).
            .after(crate::animation::AnimatorsSettled)
            .before(bevy_ui::UiSystems::Prepare),
    );
    // Each document's sheet made of its own and the theme once it is shown, before flair styles it;
    // a document being edited copied to its canvas before that, as it changes, and the copy shown
    // in place of the last once flair has styled it.
    app.add_systems(
        bevy_app::PostUpdate,
        (style::mark_touch, style::apply_classes, style::compose)
            .chain()
            .after(document::place)
            .before(bevy_flair::style::StyleSystems::Prepare),
    );
    // Each dropdown closed as focus leaves it, its label saying its option once the options' texts
    // are filled in the language shown, before its classes are given to flair; and each open one's
    // list placed once the documents are laid out, as Bevy places a popover (see [`dropdown`]).
    app.add_systems(
        bevy_app::PostUpdate,
        dropdown::follow
            .after(localized::fill)
            .before(style::mark_touch)
            .before(panel::make)
            .before(bevy_ui::UiSystems::Prepare),
    );
    app.add_systems(
        bevy_app::PostUpdate,
        dropdown::place
            .in_set(bevy_ui::UiSystems::Layout)
            .after(bevy_ui::ui_layout_system)
            .before(bevy_transform::TransformSystems::Propagate),
    );
    // Each of the whole world, so before what of the world's comes after the interface is laid out:
    // transforms placed, and the sounds played where they are.
    app.add_systems(
        bevy_app::PostUpdate,
        canvas::follow
            .after(pointer::scale)
            .after(crate::sprite::preview::follow)
            .before(style::mark_touch)
            .before(style::apply_classes)
            .before(style::compose)
            .before(bevy_transform::TransformSystems::Propagate),
    );
    // Interface a game built in code mirrored where it asked, as the language reads right to left,
    // before it is laid out (see [`mirror`]).
    app.add_systems(
        bevy_app::PostUpdate,
        mirror::follow
            // On what the frame has made of it: animated, its documents placed, its sliders'
            // thumbs, the canvas's copies.
            .after(crate::animation::AnimatorsSettled)
            .after(pointer::scale)
            .after(controls::place_thumbs)
            .after(canvas::hold_open)
            .before(bevy_ui::UiSystems::Prepare),
    );
    // A dropdown the canvas holds open opened, and a copy's top given `touch` as the canvas shows a
    // phone, once the copies are made and before the classes are given to flair.
    app.add_systems(
        bevy_app::PostUpdate,
        canvas::hold_open.after(canvas::follow).before(style::mark_touch),
    );
    // The states the editor holds an element of a document in, given to its copy as flair reads
    // what Bevy says of it.
    app.add_systems(
        bevy_app::PostUpdate,
        canvas::hold_states
            .after(bevy_flair::style::StyleSystems::SetStyleData)
            .before(bevy_flair::style::StyleSystems::MarkEntitiesForStyleRecalculation),
    );
    // What the game's code holds on an element written again where its sheets wrote over it this
    // frame, beneath what a clip holds of it; see [`style::keep_held`].
    app.add_systems(
        bevy_app::PostUpdate,
        style::keep_held
            .after(bevy_flair::style::StyleSystems::ApplyComputedProperties)
            .before(crate::animation::hold_curves)
            .before(bevy_ui::UiSystems::Content)
            .before(canvas::settle_styled)
            .before(bevy_transform::TransformSystems::Propagate),
    );
    // What a clip holds of an element written again where its sheets wrote over it this frame; see
    // `crate::animation`.
    app.add_systems(
        bevy_app::PostUpdate,
        crate::animation::hold_curves
            .after(bevy_flair::style::StyleSystems::ApplyComputedProperties)
            .before(bevy_ui::UiSystems::Content)
            .before(canvas::settle_styled)
            .before(bevy_transform::TransformSystems::Propagate),
    );
    app.add_systems(
        bevy_app::PostUpdate,
        canvas::settle_styled
            .after(bevy_flair::style::StyleSystems::ApplyComputedProperties)
            .before(bevy_ui::UiSystems::Layout)
            .before(bevy_transform::TransformSystems::Propagate),
    );
    // A text whose width is settled measured by the engine as Bevy measures it again, before it is
    // laid out, and by the width its sheets settled; see [`settled_text`].
    app.add_systems(
        bevy_app::PostUpdate,
        settled_text::measure
            .in_set(bevy_ui::UiSystems::Content)
            .after(bevy_ui::widget::measure_text_system)
            .after(canvas::settle_styled),
    );
    // A document following a point in the world moved after what the sheets and the clips write of
    // it, before it is laid out; see [`follow`].
    app.add_systems(
        bevy_app::PostUpdate,
        follow::follow
            .after(crate::animation::hold_curves)
            .after(canvas::settle_styled)
            .after(bevy_flair::style::StyleSystems::ApplyComputedProperties)
            .after(document::place)
            .after(bevy_camera::CameraUpdateSystems)
            .before(bevy_ui::UiSystems::Layout)
            .before(bevy_transform::TransformSystems::Propagate),
    );
}

/// Adds what draws the interface, to a world that draws.
#[cfg(feature = "ui")]
pub(crate) fn install_rendering(app: &mut App) {
    install(app);
    if !app.is_plugin_added::<bevy_ui_render::UiRenderPlugin>() {
        app.add_plugins(bevy_ui_render::UiRenderPlugin);
    }
    // An element faded as it is drawn, and a hard shadow's edge smoothed; see [`opacity`] and
    // [`shadow`].
    opacity::install_rendering(app);
    // Each letter of a moving text moved, colored and faded as it is extracted, before it is faded
    // with its element, its shadow told from its text as each is extracted; see [`text_effects`].
    if let Some(render) = app.get_sub_app_mut(bevy_render::RenderApp) {
        render.init_resource::<text_effects::ShadowGlyphs>().add_systems(
            bevy_render::ExtractSchedule,
            (
                text_effects::mark_shadows
                    .after(bevy_ui_render::RenderUiSystems::ExtractTextShadows)
                    .before(bevy_ui_render::RenderUiSystems::ExtractText),
                text_effects::apply_looks
                    .after(bevy_ui_render::RenderUiSystems::ExtractText)
                    .before(opacity::fade_extracted),
            ),
        );
    }
    // Letters drawn by a text material, taken from what Bevy draws once moved and faded; see
    // [`text_material`].
    text_material::install_rendering(app);
    // Outlines and glows drawn between a text's shadow and its letters; see [`text_outline`].
    text_outline::install_rendering(app);
    tinted_letters::install_rendering(app);
    shadow::install_rendering(app);
    scrollbar::install_rendering(app);
    // The interface's boxes and shadows drawn by shaders of the engine's; see [`shaders`].
    shaders::install_rendering(app);
    // The camera's picture blurred behind an element with a backdrop filter; see [`backdrop`].
    if !app.is_plugin_added::<backdrop::draw::BackdropPlugin>() {
        app.add_plugins(backdrop::draw::BackdropPlugin);
    }
    // A document shown in the world, on a panel; see [`panel`].
    panel::install_rendering(app);
    // A UI element drawn with a material running a game's shader; see `crate::shading`.
    if !app.is_plugin_added::<bevy_ui_render::UiMaterialPlugin<crate::shading::ShaderMaterial>>() {
        app.add_plugins(
            bevy_ui_render::UiMaterialPlugin::<crate::shading::ShaderMaterial>::default(),
        );
    }
}

/// A message of the log as the sheet it speaks of was written: what bevy_flair and Bevy's asset
/// server say of a sheet names the engine's twins of `background` and `background-image` (see
/// [`conic`]) and the path an image a sheet names is read by (see [`sheet_image`]), which the person
/// reading it never wrote. `None` where it names neither.
#[cfg(feature = "ui")]
pub(crate) fn as_written(message: &str) -> Option<String> {
    match conic::as_written(message) {
        Some(twins) => Some(sheet_image::as_written(&twins).unwrap_or(twins)),
        None => sheet_image::as_written(message),
    }
}

/// Puts Roboto where an element that names no font finds one, as Bevy's own `default_font` puts
/// Fira Mono there (bevy_text 0.20.1, `src/lib.rs:146-152`).
#[cfg(feature = "ui")]
fn default_font(app: &mut App) {
    let mut fonts = app.world_mut().resource_mut::<Assets<Font>>();
    if fonts.get(AssetId::<Font>::default()).is_none() {
        // The default id is free in a world nothing has loaded into yet, which is every world here.
        let _ = fonts.insert(AssetId::default(), Font::from_bytes(DEFAULT_FONT.to_vec()));
    }
}

#[cfg(all(test, feature = "ui"))]
mod tests;
