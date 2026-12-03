//! Sounds an interface makes as it is used, as its stylesheets say: a button's hover and click, a
//! toggle turned on and off, a slider's ticks, a menu opening and closing.
//!
//! # Named once
//!
//! A sheet names a sound once, with what it plays and how, and its rules name it:
//!
//! ```css
//! @sound tap { src: url("audio/tap.ogg"), url("audio/tap-2.ogg"); volume: 0.35; bus: "UI"; }
//! button:active { sound-enter: tap; }
//! ```
//!
//! A sound of several files plays one of them, picked at random each time. A rule may name a file
//! instead, `sound-enter: url("audio/tap.ogg")`, played at its whole volume on Master. bevy_flair
//! reads no `@sound` (bevy_flair_css_parser 0.8.1, `src/parser.rs:567`): the engine reads a sheet's
//! sounds from its text itself, as an asset beside it ([`SheetSounds`], `ui/menu.css.sheet-sounds`),
//! and leaves them out of what flair parses (`super::logical`), which is also where a rule's file is
//! found from the sheet's folder, as flair finds an image ([`resolved`]). A document hears the
//! sounds of every sheet it is styled by, as it does their fonts and keyframes: the theme's, then
//! its own, a later sheet's over an earlier one's of the same name, and a sheet's own over those of
//! the sheets it imports.
//!
//! # Four moments
//!
//! - `sound-enter` plays as the element takes a state or a class - `:hover`, `:active`, `:checked`,
//!   `.low` - that gives it another `sound-enter`;
//! - `sound-leave` plays as it loses one that took its `sound-leave` away: the sound it had;
//! - `sound-change` as the player changes its value: a slider's ticks, a dropdown's pick;
//! - `sound-submit` as the player submits a text or number field.
//!
//! CSS gives an element one value of a property at a time, so taken from its value alone a button
//! let go of would play its `:hover` enter again, which its `:active` one had covered. So an enter
//! plays only as the element takes a state, and a leave only as it loses one ([`cue`]). An element
//! shown already in a state is quiet, so a menu opening plays no burst of its buttons; but a
//! document's top plays its enter as it is shown and its leave as it is hidden, a menu's open and
//! close. A value the game's code sets plays nothing. Sounds play only while the game plays.
//!
//! # Loaded ahead
//!
//! A sound played by its path waits for its file to be read the first time, so a menu's first
//! hover would come late. So the files a sheet names - its `@sound`s' and those its rules name
//! themselves ([`SheetSounds::files`]) - are loaded as soon as its sounds are read, in a game that
//! plays, and again as an editor plays the game ([`preload`]).
//!
//! # Every input presses
//!
//! A key or a gamepad's button that presses a button, a toggle or a dropdown gives it `:active` for
//! a moment, as the pointer's press does, so `:active` is its pressed look and its click whatever
//! pressed it ([`press_briefly`]). The pointer gives `:active` to what does not take it itself
//! ([`press_held`]): a dropdown and its options, which are the engine's, and a disabled control,
//! which Bevy's own are not given (bevy_ui_widgets 0.20.1, `src/button.rs:78-100`), so
//! `button:disabled:active` can say no.

use std::collections::hash_map::RandomState;
use std::hash::BuildHasher;
use std::path::{Path, PathBuf};

use bevy_app::App;
use bevy_asset::io::Reader;
use bevy_asset::{Asset, AssetApp, AssetLoader, Assets, Handle, LoadContext};
use bevy_ecs::entity::EntityHashSet;
use bevy_ecs::error::BevyError;
use bevy_ecs::message::Message;
use bevy_ecs::prelude::*;
use bevy_flair::core::{ComponentProperties, PropertyValue, ReflectValue};
use bevy_flair::parser::cssparser::{
    AtRuleParser, CowRcStr, DeclarationParser, ParseError, Parser, ParserInput, ParserState,
    QualifiedRuleParser, RuleBodyItemParser, RuleBodyParser, StyleSheetParser, Token,
};
use bevy_flair::parser::{CssError, CssErrorCode};
use bevy_flair::style::components::StyleData;
use bevy_input::ButtonState;
use bevy_input::keyboard::{KeyCode, KeyboardInput};
use bevy_input_focus::FocusedInput;
use bevy_picking::events::{PointerCancel, PointerPress, PointerRelease};
use bevy_reflect::{Reflect, TypePath, std_traits::ReflectDefault};
use bevy_time::{Real, Time};
use bevy_ui::{InteractionDisabled, Pressed};
use bevy_ui_widgets::{Button, Checkbox, Slider, SliderRange, SliderStep};

use crate::audio::{AudioRequests, ClipRef, Place, PlayOptions, bus};
use crate::game::GamePlay;

use super::canvas::CanvasPart;
use super::document::{DocumentPart, DocumentRoot};
use super::dropdown::{UiDropdown, UiDropdownOption};
use super::style::DocumentStyle;

/// What follows the path of a sheet whose sounds are read: `ui/menu.css.sheet-sounds`.
pub const SUFFIX: &str = ".sheet-sounds";

/// The extension [`SheetSoundsLoader`] reads, [`SUFFIX`] without its dot.
const EXTENSION: &str = "sheet-sounds";

/// The error a sound the engine cannot read is.
const UNREAD: CssErrorCode = CssErrorCode::new_custom(9104, "sound");

/// How long a key's or a gamepad's press shows `:active`, in seconds.
const PRESS_SHOWN: f64 = 0.1;

/// The least time between a slider's ticks, in seconds: a drag across a hundred steps ticks a few
/// at a time, not a hundred.
const TICK_GAP: f64 = 0.06;

/// What a slider ticks at where its step is none or as long as its range: tenths of it.
const TICKS_UNSTEPPED: f32 = 10.0;

/// The CSS names of [`UiSounds`]' fields, and their paths.
const CSS_NAMES: [(&str, &str); 4] = [
    ("sound-enter", ".enter"),
    ("sound-leave", ".leave"),
    ("sound-change", ".change"),
    ("sound-submit", ".submit"),
];

/// A sound a stylesheet gives an element for one of its moments.
#[derive(Reflect, Clone, Debug, Default, PartialEq, Eq)]
#[reflect(Default, Clone, PartialEq, Debug)]
pub enum UiSound {
    /// None: the element is quiet then.
    #[default]
    None,
    /// The sound an `@sound` of its sheets names so.
    Named(String),
    /// A file, by its path as the engine names one, played at its whole volume on Master.
    File(String),
}

impl std::fmt::Display for UiSound {
    /// As a sheet writes it: `none`, `tap`, `url("ui/tap.ogg")`.
    fn fmt(&self, out: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        match self {
            Self::None => out.write_str("none"),
            Self::Named(name) => out.write_str(name),
            Self::File(path) => write!(out, "url(\"{path}\")"),
        }
    }
}

/// The sounds an element makes at its moments, as its stylesheets say: CSS's `sound-enter`,
/// `sound-leave`, `sound-change` and `sound-submit`. See the module's notes.
#[derive(Component, ComponentProperties, Reflect, Clone, Debug, Default, PartialEq, Eq)]
#[reflect(Component, Default, Clone)]
#[properties(auto_insert_remove)]
pub struct UiSounds {
    /// As it takes a state or a class that gives it this.
    pub enter: UiSound,
    /// As it loses a state or a class that gave it this.
    pub leave: UiSound,
    /// As the player changes its value.
    pub change: UiSound,
    /// As the player submits it.
    pub submit: UiSound,
}

/// A sound an `@sound` of a sheet names: what it plays, how loud and on which bus.
#[derive(Clone, Debug, PartialEq)]
pub struct SoundDefinition {
    /// What rules name it by.
    pub name: String,
    /// Its files, by their paths as the engine names them: one played each time, picked at random.
    pub files: Vec<String>,
    /// How loud, from zero, silent, to one, each file as it is.
    pub volume: f32,
    /// The bus it plays on, by its name in the project's mix; Master where none.
    pub bus: Option<String>,
}

/// Something a sheet says of sounds that the engine cannot read, and the line it is on, from one.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct SoundProblem {
    /// The line, from one.
    pub line: u32,
    /// What is wrong.
    pub text: String,
}

/// What a sheet's text says of sounds: its `@sound` rules, the sheets it imports, by their paths as
/// the engine names them, and what of it cannot be read.
#[derive(Clone, Debug, Default, PartialEq)]
pub struct SoundsRead {
    /// Its sounds, in the order written; a later one of a name over an earlier one.
    pub sounds: Vec<SoundDefinition>,
    /// What it imports, in order.
    pub imports: Vec<String>,
    /// The files its rules name themselves, `sound-enter: url("tap.ogg")`, each once.
    pub files: Vec<String>,
    /// What cannot be read.
    pub problems: Vec<SoundProblem>,
}

/// The sounds of a sheet, read beside it ([`SheetSoundsLoader`]), and those of the sheets it
/// imports.
#[derive(Asset, TypePath, Debug)]
pub struct SheetSounds {
    /// Its own, as written.
    pub sounds: Vec<SoundDefinition>,
    /// The files its rules name themselves; see [`SoundsRead::files`].
    pub files: Vec<String>,
    /// Those of what it imports, in order.
    #[dependency]
    pub imports: Vec<Handle<SheetSounds>>,
}

/// A sound an interface played: what a test of it, or a game's code, can hear of it.
#[derive(Message, Clone, Debug, PartialEq)]
pub struct UiSoundPlayed {
    /// The element it was played for.
    pub element: Entity,
    /// The file played, by its path as the engine names it.
    pub file: String,
    /// How loud.
    pub volume: f32,
    /// The bus, by its identity in the project's mix.
    pub bus: u64,
}

/// An element as the sounds last found it: its states and classes, and its sounds; and, for a
/// document's top, whether it played as it was shown; for a slider, where it last ticked.
#[derive(Component, Clone, Debug, Default)]
pub(crate) struct SoundsSeen {
    held: Held,
    sounds: UiSounds,
    shown: bool,
    ticked: Option<(f64, i64)>,
}

/// The states and classes flair selects an element by.
#[derive(Clone, Debug, Default, PartialEq, Eq)]
struct Held {
    /// `:active`, `:hover`, `:focus`, `:focus-visible`, `:disabled` and `:checked`.
    states: [bool; 6],
    classes: Vec<String>,
}

/// An element given `:active` for a moment by a key or a gamepad, until a time by the real clock.
#[derive(Component, Clone, Copy, Debug)]
pub(crate) struct PressedBriefly {
    until: f64,
}

/// A control the engine gives `:active` while the pointer presses it: a disabled one, or a dropdown
/// or its option.
#[derive(Component, Clone, Copy, Debug)]
pub(crate) struct PressedWhileHeld;

/// What the sounds keep between frames: the dice a file is picked by, and the names already said
/// in the log not to be found, each said once.
#[derive(Resource)]
pub(crate) struct SoundDice {
    state: u64,
    said: std::collections::HashSet<String>,
}

impl Default for SoundDice {
    fn default() -> Self {
        // Never zero, which xorshift stays at.
        Self { state: RandomState::new().hash_one(0_u8) | 1, said: Default::default() }
    }
}

impl SoundDice {
    /// A number from zero to `below`, which is above zero.
    fn roll(&mut self, below: usize) -> usize {
        // xorshift64.
        self.state ^= self.state << 13;
        self.state ^= self.state >> 7;
        self.state ^= self.state << 17;
        (self.state % below as u64) as usize
    }

    /// Says `what` in the log, once.
    fn say(&mut self, what: String) {
        if self.said.insert(what.clone()) {
            bevy_log::warn!("{what}");
        }
    }
}

/// Registers [`UiSounds`] with bevy_flair, by its CSS names and how its values are read; the loader
/// of a sheet's sounds; and what plays them.
pub(crate) fn install(app: &mut App) {
    use bevy_flair::core::{
        CssPropertyRegistry, PropertyCanonicalName, PropertyPath, PropertyRegistry,
        RegisterComponentPropertiesExt,
    };

    app.register_type::<UiSound>();
    app.register_type::<UiSounds>();
    {
        let registry = app.world().resource::<AppTypeRegistry>().clone();
        let mut registry = registry.write();
        if let Some(registration) = registry.get_mut(std::any::TypeId::of::<UiSound>())
            && !registration.contains::<bevy_flair::parser::ReflectParseCss>()
        {
            registration.insert(bevy_flair::parser::ReflectParseCss(parse_sound));
        }
    }
    app.register_component_properties::<UiSounds>();
    // A rule that gives one leaves the others none, and one that stops gives none back.
    for (css, path) in CSS_NAMES {
        let name = PropertyCanonicalName::new(
            <UiSounds as TypePath>::type_path(),
            PropertyPath::parse(path),
        );
        app.world_mut()
            .resource_mut::<PropertyRegistry>()
            .set_unset_value(name.clone(), PropertyValue::Initial);
        app.world().resource::<CssPropertyRegistry>().register_property(css, name);
    }

    app.init_asset::<SheetSounds>();
    app.register_asset_loader(SheetSoundsLoader);
    app.add_message::<UiSoundPlayed>();
    app.init_resource::<SoundDice>();
    app.add_observer(press_by_key);
    app.add_observer(press_held);
    app.add_observer(let_go_held);
    app.add_observer(let_go_held_on_cancel);
    app.add_observer(pointer_takes_press);
    // As the real clock runs, so a press shows in a paused game's menu too; before the pointer and
    // the panels are routed, which take the world.
    app.add_systems(bevy_app::PreUpdate, let_go_brief_presses.before(super::panel::route));
    app.add_systems(bevy_app::Update, preload);
    // Once flair has written this frame's styles, and what is written over them: what each element
    // is selected by and what that gives it are as flair found them. Before layout, which takes the
    // world to place a dropdown's list.
    app.add_systems(
        bevy_app::PostUpdate,
        cue.after(bevy_flair::style::StyleSystems::ApplyComputedProperties)
            .after(crate::animation::hold_curves)
            .after(super::canvas::settle_styled)
            .before(bevy_ui::UiSystems::Layout),
    );
}

/// A `sound-enter`, `sound-leave`, `sound-change` or `sound-submit`: `none`, a sound's name, or a
/// file by `url()` or a string, which the engine has found from the sheet's folder as it read the
/// sheet ([`resolved`]).
fn parse_sound(parser: &mut Parser) -> Result<PropertyValue, CssError> {
    bevy_flair::parser::parse_property_value_with(parser, |parser| {
        if let Ok(path) = parser
            .try_parse(|parser| parser.expect_url_or_string().map(|path| path.as_ref().to_owned()))
        {
            return Ok(ReflectValue::new(UiSound::File(path)));
        }
        let unread = |what: String| CssError::new_unlocated(UNREAD, what);
        let word = parser
            .expect_ident()
            .map_err(|_| unread("a sound is none, a name an @sound gives, or a url()".into()))?
            .as_ref()
            .to_owned();
        Ok(ReflectValue::new(if word.eq_ignore_ascii_case("none") {
            UiSound::None
        } else {
            UiSound::Named(word)
        }))
    })
}

/// The path a sheet at `sheet` names a file by as `written`, as bevy_flair finds a file a sheet
/// names and as a web page's sheet does: a package's, `acme.demo://audio/tap.ogg`, as it is; from
/// the root of the sheet's own files after a slash, `/audio/tap.ogg`; and from the sheet's folder
/// otherwise (bevy_asset 0.20.1, `src/path.rs:352-372`). As `StyleSheetFiles.Resolved` finds one
/// for a build to pack.
pub(crate) fn resolved(sheet: &str, written: &str) -> String {
    let path = written.trim().replace('\\', "/");
    if crate::packages::split(&path).is_some() {
        return path;
    }
    let (package, inside) = match crate::packages::split(sheet) {
        Some((package, inside)) => (Some(package), inside),
        None => (None, sheet),
    };
    let within = match path.strip_prefix('/') {
        Some(from_root) => normalized(from_root),
        None => {
            let folder = inside.rfind('/').map_or("", |slash| &inside[..=slash]);
            normalized(&format!("{folder}{path}"))
        }
    };
    crate::packages::join(package, &within)
}

/// A path with no `.` and as few `..` as it can have, as Bevy normalizes one: one going above its
/// root keeps them.
fn normalized(path: &str) -> String {
    let mut parts: Vec<&str> = Vec::new();
    for part in path.split('/') {
        match part {
            "" | "." => {}
            ".." if parts.last().is_some_and(|last| *last != "..") => {
                parts.pop();
            }
            part => parts.push(part),
        }
    }
    parts.join("/")
}

/// The path the sounds of the sheet at `sheet` are read by: [`SUFFIX`] after it.
pub(crate) fn named(sheet: &str) -> String {
    format!("{sheet}{SUFFIX}")
}

/// The sheet whose sounds a reader is asked for, at `path`, which it reads as the sheet's own text:
/// `ui/menu.css` for `ui/menu.css.sheet-sounds`. `None` for any other path.
pub(crate) fn sheet_of(path: &Path) -> Option<PathBuf> {
    let name = path.file_name()?.to_str()?;
    let sheet = name.strip_suffix(SUFFIX).filter(|sheet| sheet.ends_with(".css"))?;
    Some(path.with_file_name(sheet))
}

/// Reads what the text of the sheet at `sheet` says of sounds: its `@sound` rules and its
/// `@import`s, at its top, each file found from the sheet's folder ([`resolved`]).
pub fn read(text: &str, sheet: &str) -> SoundsRead {
    let mut input = ParserInput::new(text);
    let mut parser = Parser::new(&mut input);
    let mut top = Top { sheet, read: SoundsRead::default() };
    let items: Vec<_> = StyleSheetParser::new(&mut parser, &mut top).collect();
    drop(items);
    top.read
}

/// Reads a sheet's top for its sounds and imports, passing over everything else.
struct Top<'s> {
    sheet: &'s str,
    read: SoundsRead,
}

/// An at-rule at a sheet's top, as far as its sounds go.
enum AtTop {
    /// `@sound` and its name, on its line.
    Sound(String, u32),
    /// `@import` and the sheet it names, as written.
    Import(String),
    /// Anything else.
    Other,
}

impl<'i> QualifiedRuleParser<'i> for Top<'_> {
    type Prelude = ();
    type QualifiedRule = ();
    type Error = ();

    fn parse_prelude<'t>(&mut self, input: &mut Parser<'i, 't>) -> Result<(), ParseError<'i, ()>> {
        while input.next().is_ok() {}
        Ok(())
    }

    fn parse_block<'t>(
        &mut self,
        (): (),
        _start: &ParserState,
        input: &mut Parser<'i, 't>,
    ) -> Result<(), ParseError<'i, ()>> {
        rule_files(input, self.sheet, &mut self.read.files);
        Ok(())
    }
}

/// Gathers the files a block names for its sounds itself - `sound-enter: url("tap.ogg")`, any of
/// the four moments - and those of the rules nested in it, each found from the sheet's folder as
/// flair finds it ([`resolved`]) and gathered once. A sound's name and `none` are not files, and
/// neither is what another property names.
fn rule_files(input: &mut Parser<'_, '_>, sheet: &str, files: &mut Vec<String>) {
    while let Ok(token) = input.next() {
        match token.clone() {
            Token::Ident(name)
                if CSS_NAMES.iter().any(|(css, _)| name.eq_ignore_ascii_case(css)) =>
            {
                let path = input.try_parse(|input| {
                    input.expect_colon()?;
                    input.expect_url_or_string().map(|path| path.as_ref().to_owned())
                });
                if let Ok(path) = path {
                    let file = resolved(sheet, &path);
                    if !files.contains(&file) {
                        files.push(file);
                    }
                }
            }
            Token::CurlyBracketBlock => {
                let _ = input.parse_nested_block(|nested| -> Result<(), ParseError<'_, ()>> {
                    rule_files(nested, sheet, files);
                    Ok(())
                });
            }
            _ => {}
        }
    }
}

impl<'i> AtRuleParser<'i> for Top<'_> {
    type Prelude = AtTop;
    type AtRule = ();
    type Error = ();

    fn parse_prelude<'t>(
        &mut self,
        name: CowRcStr<'i>,
        input: &mut Parser<'i, 't>,
    ) -> Result<AtTop, ParseError<'i, ()>> {
        let line = input.current_source_location().line + 1;
        let at = if name.eq_ignore_ascii_case("sound") {
            match input.expect_ident() {
                Ok(named) => AtTop::Sound(named.as_ref().to_owned(), line),
                Err(_) => {
                    self.problem(line, "an @sound is named: @sound tap { src: url(\"tap.ogg\"); }");
                    AtTop::Other
                }
            }
        } else if name.eq_ignore_ascii_case("import") {
            match input.expect_url_or_string() {
                Ok(path) => AtTop::Import(path.as_ref().to_owned()),
                Err(_) => AtTop::Other,
            }
        } else {
            AtTop::Other
        };
        // What else its prelude says: an import's media and layer, which say nothing of sounds.
        while input.next().is_ok() {}
        Ok(at)
    }

    fn rule_without_block(&mut self, at: AtTop, start: &ParserState) -> Result<(), ()> {
        match at {
            AtTop::Import(path) => self.read.imports.push(resolved(self.sheet, &path)),
            AtTop::Sound(name, _) => {
                let line = start.source_location().line + 1;
                self.problem(line, &format!("@sound {name} says what it plays in {{ }}"));
            }
            AtTop::Other => {}
        }
        Ok(())
    }

    fn parse_block<'t>(
        &mut self,
        at: AtTop,
        _start: &ParserState,
        input: &mut Parser<'i, 't>,
    ) -> Result<(), ParseError<'i, ()>> {
        // Another's block, such as an @media's, holds rules that may name files.
        let AtTop::Sound(name, line) = at else {
            rule_files(input, self.sheet, &mut self.read.files);
            return Ok(());
        };
        let mut body = SoundBody {
            sheet: self.sheet,
            files: Vec::new(),
            volume: 1.0,
            bus: None,
            problems: Vec::new(),
        };
        let items: Vec<_> = RuleBodyParser::new(input, &mut body).collect();
        drop(items);
        let SoundBody { files, volume, bus, problems, .. } = body;
        self.read.problems.extend(problems);
        if files.is_empty() {
            self.problem(line, &format!("@sound {name} plays nothing: give it a src"));
        } else {
            self.read.sounds.push(SoundDefinition { name, files, volume, bus });
        }
        Ok(())
    }
}

impl Top<'_> {
    fn problem(&mut self, line: u32, text: &str) {
        self.read.problems.push(SoundProblem { line, text: text.to_owned() });
    }
}

/// Reads an `@sound`'s block: `src`, `volume` and `bus`.
struct SoundBody<'s> {
    sheet: &'s str,
    files: Vec<String>,
    volume: f32,
    bus: Option<String>,
    problems: Vec<SoundProblem>,
}

impl<'i> DeclarationParser<'i> for SoundBody<'_> {
    type Declaration = ();
    type Error = ();

    fn parse_value<'t>(
        &mut self,
        name: CowRcStr<'i>,
        input: &mut Parser<'i, 't>,
        start: &ParserState,
    ) -> Result<(), ParseError<'i, ()>> {
        let line = start.source_location().line + 1;
        let mut problem = |text: String| self.problems.push(SoundProblem { line, text });
        match name.to_ascii_lowercase().as_str() {
            "src" => {
                let files: Result<Vec<String>, ParseError<'i, ()>> =
                    input.parse_comma_separated(|input| {
                        input
                            .expect_url_or_string()
                            .map(|path| path.as_ref().to_owned())
                            .map_err(ParseError::from)
                    });
                match files {
                    Ok(files) => {
                        self.files = files.iter().map(|file| resolved(self.sheet, file)).collect();
                    }
                    Err(_) => problem("a src is files by url(), apart by commas".to_owned()),
                }
            }
            "volume" => match input.next().cloned() {
                Ok(Token::Number { value, .. }) if (0.0..=1.0).contains(&value) => {
                    self.volume = value;
                }
                Ok(Token::Percentage { unit_value, .. }) if (0.0..=1.0).contains(&unit_value) => {
                    self.volume = unit_value;
                }
                _ => problem("a volume is from 0 to 1, or 0% to 100%".to_owned()),
            },
            "bus" => match input.next().cloned() {
                Ok(Token::Ident(bus) | Token::QuotedString(bus)) => {
                    self.bus = Some(bus.as_ref().to_owned());
                }
                _ => problem("a bus is named as the project's mix names it: \"UI\"".to_owned()),
            },
            other => problem(format!("an @sound has no {other}: it says src, volume and bus")),
        }
        while input.next().is_ok() {}
        Ok(())
    }
}

impl<'i> QualifiedRuleParser<'i> for SoundBody<'_> {
    type Prelude = ();
    type QualifiedRule = ();
    type Error = ();
}

impl<'i> AtRuleParser<'i> for SoundBody<'_> {
    type Prelude = ();
    type AtRule = ();
    type Error = ();
}

impl<'i> RuleBodyItemParser<'i, (), ()> for SoundBody<'_> {
    fn parse_declarations(&self) -> bool {
        true
    }

    fn parse_qualified(&self) -> bool {
        false
    }
}

/// A sheet's text as flair is given it, its `@sound` rules out: each made blank, its lines kept, so
/// what flair says of a line is of the line written. Comments and strings are as they are.
pub(crate) fn without_sounds(css: &str) -> std::borrow::Cow<'_, str> {
    if !css.to_ascii_lowercase().contains("@sound") {
        return std::borrow::Cow::Borrowed(css);
    }
    let mut out = String::with_capacity(css.len());
    let mut at = 0;
    while at < css.len() {
        let rest = &css[at..];
        if let Some(comment) = rest.strip_prefix("/*") {
            let close = comment.find("*/").map_or(rest.len(), |found| found + 4);
            out.push_str(&rest[..close]);
            at += close;
            continue;
        }
        if matches!(rest.as_bytes()[0], b'"' | b'\'') {
            let length = quoted(rest);
            out.push_str(&rest[..length]);
            at += length;
            continue;
        }
        if is_sound_rule(rest) {
            let length = rule_length(rest);
            out.extend(rest[..length].chars().filter(|letter| *letter == '\n'));
            at += length;
            continue;
        }
        let letter = rest.chars().next().map_or(1, char::len_utf8);
        out.push_str(&rest[..letter]);
        at += letter;
    }
    std::borrow::Cow::Owned(out)
}

/// Whether `rest` begins with an `@sound` rule.
fn is_sound_rule(rest: &str) -> bool {
    rest.get(..6).is_some_and(|name| name.eq_ignore_ascii_case("@sound"))
        && rest[6..].starts_with(|letter: char| letter.is_whitespace())
}

/// The length of the at-rule `rest` begins with: to its block's `}`, or its `;` where it has none,
/// past strings and comments; to the end where it never ends.
fn rule_length(rest: &str) -> usize {
    let mut depth = 0usize;
    let mut at = 0;
    while at < rest.len() {
        let here = &rest[at..];
        if let Some(comment) = here.strip_prefix("/*") {
            at += comment.find("*/").map_or(here.len(), |found| found + 4);
            continue;
        }
        match here.as_bytes()[0] {
            b'"' | b'\'' => {
                at += quoted(here);
                continue;
            }
            b'{' => depth += 1,
            b'}' => {
                depth = depth.saturating_sub(1);
                if depth == 0 {
                    return at + 1;
                }
            }
            b';' if depth == 0 => return at + 1,
            _ => {}
        }
        at += here.chars().next().map_or(1, char::len_utf8);
    }
    rest.len()
}

/// The length of the string literal `text` starts with, its closing quote included.
fn quoted(text: &str) -> usize {
    let quote = text.as_bytes()[0];
    let mut escaped = false;
    for (index, byte) in text.bytes().enumerate().skip(1) {
        match byte {
            _ if escaped => escaped = false,
            b'\\' => escaped = true,
            _ if byte == quote => return index + 1,
            _ => {}
        }
    }
    text.len()
}

/// Whether the declaration named `name` is one of the sounds, whose file `super::logical` finds
/// from the sheet's folder.
pub(crate) fn is_sound_property(name: &str) -> bool {
    CSS_NAMES.iter().any(|(css, _)| css.eq_ignore_ascii_case(name))
}

/// A sound property's value with the file it names by `url()` or a string found from the folder of
/// the sheet at `sheet` ([`resolved`]), as `url("...")`; any other value as it is.
pub(crate) fn value_found(value: &str, sheet: &str) -> Option<String> {
    let mut input = ParserInput::new(value);
    let mut parser = Parser::new(&mut input);
    let written = parser
        .parse_entirely(|parser| -> Result<String, ParseError<'_, ()>> {
            Ok(parser.expect_url_or_string()?.as_ref().to_owned())
        })
        .ok()?;
    let path = resolved(sheet, &written).replace('\\', "\\\\").replace('"', "\\\"");
    Some(format!("url(\"{path}\")"))
}

/// Reads the sounds of a sheet, by its path and [`SUFFIX`]: the sheet's own text, which every
/// reader of the engine's gives for such a path, and the sheets it imports, read the same way.
#[derive(TypePath)]
pub struct SheetSoundsLoader;

impl AssetLoader for SheetSoundsLoader {
    type Asset = SheetSounds;
    type Settings = ();
    type Error = BevyError;

    async fn load(
        &self,
        reader: &mut dyn Reader,
        _settings: &(),
        load_context: &mut LoadContext<'_>,
    ) -> Result<SheetSounds, BevyError> {
        let named = crate::packages::from_bevy(load_context.path());
        let sheet = named.strip_suffix(SUFFIX).unwrap_or(&named).to_owned();
        let mut bytes = Vec::new();
        reader.read_to_end(&mut bytes).await?;
        let found = read(&String::from_utf8_lossy(&bytes), &sheet);
        for problem in &found.problems {
            bevy_log::warn!("{sheet}, line {}: {}", problem.line, problem.text);
        }
        let imports = found
            .imports
            .iter()
            .map(|path| load_context.load(crate::packages::to_bevy(&self::named(path))))
            .collect();
        Ok(SheetSounds { sounds: found.sounds, files: found.files, imports })
    }

    fn extensions(&self) -> &[&str] {
        &[EXTENSION]
    }
}

/// The sound named `name` among `sheets`, in the order a document is styled by them: the last
/// sheet's that has it, and in a sheet its own last one, then the last of what it imports.
fn find<'a>(
    name: &str,
    sheets: &[Handle<SheetSounds>],
    assets: &'a Assets<SheetSounds>,
) -> Option<&'a SoundDefinition> {
    sheets.iter().rev().find_map(|sheet| find_in(name, sheet, assets, 0))
}

fn find_in<'a>(
    name: &str,
    sheet: &Handle<SheetSounds>,
    assets: &'a Assets<SheetSounds>,
    depth: usize,
) -> Option<&'a SoundDefinition> {
    // Bounded, so sheets that import each other stop.
    if depth > 16 {
        return None;
    }
    let read = assets.get(sheet)?;
    read.sounds.iter().rev().find(|sound| sound.name == name).or_else(|| {
        read.imports.iter().rev().find_map(|import| find_in(name, import, assets, depth + 1))
    })
}

/// A file to play, how loud, and on which bus by its name.
struct Chosen {
    file: String,
    volume: f32,
    bus: Option<String>,
}

/// What `sound` plays for an element styled by `sheets`: a file of the sound it names, picked by
/// `dice`, or the file it names. None for none, and for a name none of the sheets gives, which is
/// said in the log once.
fn choose(
    sound: &UiSound,
    sheets: &[Handle<SheetSounds>],
    assets: &Assets<SheetSounds>,
    dice: &mut SoundDice,
) -> Option<Chosen> {
    match sound {
        UiSound::None => None,
        UiSound::File(file) => Some(Chosen { file: file.clone(), volume: 1.0, bus: None }),
        UiSound::Named(name) => {
            let Some(found) = find(name, sheets, assets) else {
                dice.say(format!(
                    "No @sound of the interface's stylesheets is called {name}, so it plays nothing"
                ));
                return None;
            };
            let file = found.files[dice.roll(found.files.len())].clone();
            Some(Chosen { file, volume: found.volume, bus: found.bus.clone() })
        }
    }
}

/// Plays `chosen` for `element` as a 2D sound, and says so; its bus found by name, Master where the
/// mix has none of that name, which is said in the log once.
fn start(
    requests: &AudioRequests,
    dice: &mut SoundDice,
    element: Entity,
    chosen: Chosen,
) -> UiSoundPlayed {
    let bus = match &chosen.bus {
        None => bus::MASTER,
        Some(name) => requests.bus_named(name).unwrap_or_else(|| {
            dice.say(format!(
                "The mix has no bus called {name}, so the interface's sound plays on Master"
            ));
            bus::MASTER
        }),
    };
    let options = PlayOptions { volume: chosen.volume, bus, ..PlayOptions::default() };
    requests.play(ClipRef::Path(chosen.file.clone()), Place::Nowhere, options);
    UiSoundPlayed { element, file: chosen.file, volume: chosen.volume, bus }
}

/// Loads the files of the sheets' sounds before any is played, so an element's first sound starts
/// at once rather than once its file has been read: a sheet's as soon as its sounds are read, and
/// every sheet's as the game starts playing, as an editor plays it after Stop forgot every clip a
/// path loaded (`crate::audio`). Not while the game is edited or held, when nothing plays. An
/// interface names a few short sounds, so loading all of them ahead costs little.
fn preload(
    mut read: MessageReader<bevy_asset::AssetEvent<SheetSounds>>,
    sheets: Res<Assets<SheetSounds>>,
    requests: Option<Res<AudioRequests>>,
    play: Option<Res<GamePlay>>,
    mut was_playing: Local<bool>,
) {
    let playing = playing(play.as_deref());
    let started = playing && !*was_playing;
    *was_playing = playing;
    let changed: Vec<_> = read
        .read()
        .filter_map(|event| match event {
            bevy_asset::AssetEvent::Added { id } | bevy_asset::AssetEvent::Modified { id } => {
                Some(*id)
            }
            _ => None,
        })
        .collect();
    let Some(requests) = requests.filter(|_| playing) else {
        return;
    };
    let ids = if started { sheets.ids().collect() } else { changed };
    for sheet in ids.into_iter().filter_map(|id| sheets.get(id)) {
        for file in sheet.sounds.iter().flat_map(|sound| &sound.files).chain(&sheet.files) {
            requests.preload(file);
        }
    }
}

/// Whether the game plays, which the interface's sounds play only while it does: a game on its own
/// always, and in an editor not while it edits or holds the game.
fn playing(play: Option<&GamePlay>) -> bool {
    play.is_none_or(GamePlay::is_playing)
}

/// The sheets of the nearest top at or above `element` that a sheet of the engine's styles: its
/// document, or a template's instance in one.
fn sheets_of<'w>(
    element: Entity,
    styles: &'w Query<&DocumentStyle>,
    parents: &Query<&ChildOf>,
) -> &'w [Handle<SheetSounds>] {
    let mut at = Some(element);
    // Bounded by the entities a document can have above one, so a parent chain that somehow looped
    // would stop.
    for _ in 0..1024 {
        let Some(here) = at else {
            break;
        };
        if let Ok(style) = styles.get(here) {
            return style.sounds();
        }
        at = parents.get(here).ok().map(ChildOf::parent);
    }
    &[]
}

/// The states and classes `data` says flair selects its element by.
fn held_of(data: &StyleData) -> Held {
    let state = data.get_pseudo_state();
    Held {
        states: [
            state.pressed,
            state.hovered,
            state.focused,
            state.focused_and_visible,
            state.disabled,
            state.checked,
        ],
        classes: data.active_classes().iter().map(|class| class.to_string()).collect(),
    }
}

/// Whether `now` has a state or a class `before` had not.
fn took(before: &Held, now: &Held) -> bool {
    before.states.iter().zip(&now.states).any(|(was, is)| !was && *is)
        || now.classes.iter().any(|class| !before.classes.contains(class))
}

/// Plays each element's enter and leave as flair finds it has taken or lost a state, and a
/// document's top's enter as it is first styled; see the module's notes. An element is first found
/// as it is shown, quiet, and so is a value its sheets give it while it takes no state: as its
/// document's sheet is made, or read again.
#[allow(clippy::type_complexity, reason = "the elements changed, and what each is now")]
#[allow(clippy::too_many_arguments, reason = "one parameter for each thing a sound is found by")]
pub(crate) fn cue(
    mut commands: Commands,
    changed: Query<
        Entity,
        (
            With<DocumentPart>,
            Without<CanvasPart>,
            Or<(Changed<StyleData>, Changed<UiSounds>, Without<SoundsSeen>)>,
        ),
    >,
    mut removed: RemovedComponents<UiSounds>,
    mut elements: Query<
        (Option<&UiSounds>, &StyleData, Option<&mut SoundsSeen>, Has<DocumentRoot>),
        (With<DocumentPart>, Without<CanvasPart>),
    >,
    styles: Query<&DocumentStyle>,
    parents: Query<&ChildOf>,
    assets: Res<Assets<SheetSounds>>,
    requests: Option<Res<AudioRequests>>,
    play: Option<Res<GamePlay>>,
    mut dice: ResMut<SoundDice>,
    mut played: MessageWriter<UiSoundPlayed>,
) {
    let candidates: EntityHashSet = changed.iter().chain(removed.read()).collect();
    let heard = playing(play.as_deref()) && requests.is_some();
    for element in candidates {
        let Ok((sounds, data, seen, top)) = elements.get_mut(element) else {
            continue;
        };
        let sounds = sounds.cloned().unwrap_or_default();
        let mut wanted = Vec::new();
        match seen {
            None => {
                let held = held_of(data);
                commands.entity(element).insert(SoundsSeen { held, sounds, ..Default::default() });
                continue;
            }
            Some(mut seen) => {
                if top && !seen.shown && styles.get(element).is_ok_and(DocumentStyle::is_composed) {
                    seen.shown = true;
                    wanted.push(sounds.enter.clone());
                    seen.held = held_of(data);
                } else if seen.sounds != sounds || !same(&seen.held, data) {
                    let now = held_of(data);
                    if sounds.enter != seen.sounds.enter && took(&seen.held, &now) {
                        wanted.push(sounds.enter.clone());
                    }
                    if sounds.leave != seen.sounds.leave && took(&now, &seen.held) {
                        wanted.push(seen.sounds.leave.clone());
                    }
                    seen.held = now;
                }
                seen.sounds = sounds;
            }
        }
        let (true, Some(requests)) = (heard, requests.as_deref()) else {
            continue;
        };
        let sheets = sheets_of(element, &styles, &parents);
        for sound in wanted {
            if let Some(chosen) = choose(&sound, sheets, &assets, &mut dice) {
                played.write(start(requests, &mut dice, element, chosen));
            }
        }
    }
}

/// Whether `held` is what `data` says, without making a copy of it.
fn same(held: &Held, data: &StyleData) -> bool {
    let state = data.get_pseudo_state();
    held.states
        == [
            state.pressed,
            state.hovered,
            state.focused,
            state.focused_and_visible,
            state.disabled,
            state.checked,
        ]
        && held.classes.len() == data.active_classes().len()
        && held.classes.iter().zip(data.active_classes()).all(|(held, class)| held == class)
}

/// Which of an element's moments a sound is played for, that no state says.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(crate) enum Moment {
    /// The player changed its value.
    Change,
    /// The player submitted it.
    Submit,
    /// Its document's top is hidden.
    Leave,
}

/// Plays `element`'s sound for `moment`, as its sheets give it now, while the game plays.
pub(crate) fn play_moment(world: &mut World, element: Entity, moment: Moment) {
    let Some(sounds) = world.get::<UiSounds>(element) else {
        return;
    };
    let sound = match moment {
        Moment::Change => sounds.change.clone(),
        Moment::Submit => sounds.submit.clone(),
        Moment::Leave => sounds.leave.clone(),
    };
    if sound == UiSound::None
        || !playing(world.get_resource::<GamePlay>())
        || world.get::<CanvasPart>(element).is_some()
    {
        return;
    }
    let sheets: Vec<Handle<SheetSounds>> = {
        let mut at = Some(element);
        let mut found = Vec::new();
        for _ in 0..1024 {
            let Some(here) = at else {
                break;
            };
            if let Some(style) = world.get::<DocumentStyle>(here) {
                found = style.sounds().to_vec();
                break;
            }
            at = world.get::<ChildOf>(here).map(ChildOf::parent);
        }
        found
    };
    world.resource_scope(|world, mut dice: Mut<SoundDice>| {
        let (Some(assets), Some(requests)) =
            (world.get_resource::<Assets<SheetSounds>>(), world.get_resource::<AudioRequests>())
        else {
            return;
        };
        let Some(chosen) = choose(&sound, &sheets, assets, &mut dice) else {
            return;
        };
        let played = start(requests, &mut dice, element, chosen);
        world.write_message(played);
    });
}

/// Plays a slider's `sound-change` as the player moves it to `value`: as it passes each of its
/// steps, or each tenth of its range where it steps by none or the whole of it, and no more often
/// than [`TICK_GAP`], so a fast drag ticks a few times a second.
pub(crate) fn slid(world: &mut World, slider: Entity, value: f32) {
    let now = world.get_resource::<Time<Real>>().map_or(0.0, Time::elapsed_secs_f64);
    let Some(range) = world.get::<SliderRange>(slider).copied() else {
        return;
    };
    let span = range.span();
    let step = world.get::<SliderStep>(slider).map_or(0.0, |step| step.0);
    let detent = if step > 0.0 && step < span { step } else { span / TICKS_UNSTEPPED };
    if detent <= 0.0 || !detent.is_finite() {
        return;
    }
    #[allow(clippy::cast_possible_truncation, reason = "a step's number along a slider")]
    let at = ((value - range.start()) / detent).round() as i64;
    // Where it last ticked is kept with what the sounds found of it, once they have found it: one
    // made here would hold none of its states, and its first state found would seem taken.
    let ticks = match world.get_mut::<SoundsSeen>(slider) {
        Some(mut seen) => {
            let ticks = seen.ticked.is_none_or(|(when, was)| was != at && now - when >= TICK_GAP);
            if ticks {
                seen.ticked = Some((now, at));
            }
            ticks
        }
        None => true,
    };
    if ticks {
        play_moment(world, slider, Moment::Change);
    }
}

/// Gives `element` `:active` for a moment ([`PRESS_SHOWN`]), as a key or a gamepad's button
/// presses it; but one the pointer presses already, which it keeps.
pub(crate) fn press_briefly(world: &mut World, element: Entity) {
    let now = world.get_resource::<Time<Real>>().map_or(0.0, Time::elapsed_secs_f64);
    let Ok(mut found) = world.get_entity_mut(element) else {
        return;
    };
    if found.contains::<Pressed>() && !found.contains::<PressedBriefly>() {
        return;
    }
    found.insert((Pressed, PressedBriefly { until: now + PRESS_SHOWN }));
}

/// Takes the `:active` a key or a gamepad gave each element away once its moment is over.
fn let_go_brief_presses(
    time: Res<Time<Real>>,
    pressed: Query<(Entity, &PressedBriefly)>,
    mut commands: Commands,
) {
    let now = time.elapsed_secs_f64();
    for (element, brief) in &pressed {
        if now >= brief.until {
            commands.entity(element).remove::<(Pressed, PressedBriefly)>();
        }
    }
}

/// Gives a focused button or toggle `:active` for a moment as Enter or Space presses it, as Bevy's
/// own controls hear those keys (bevy_ui_widgets 0.20.1, `src/button.rs:39-58`,
/// `src/checkbox.rs:45-70`). Heard on the element focused, not again on those above it.
fn press_by_key(
    key: On<FocusedInput<KeyboardInput>>,
    controls: Query<(), HearsKeys>,
    mut commands: Commands,
) {
    let element = key.focused_entity;
    let input = &key.input;
    if element != key.original_event_target()
        || input.repeat
        || input.state != ButtonState::Pressed
        || !matches!(input.key_code, KeyCode::Enter | KeyCode::Space)
        || !controls.contains(element)
    {
        return;
    }
    commands.queue(move |world: &mut World| press_briefly(world, element));
}

/// A button or a toggle, which hears Enter and Space itself.
type HearsKeys = Or<(With<Button>, With<Checkbox>)>;

/// What a control is, as far as who gives it `:active` goes: Bevy's button, toggle and slider,
/// which press themselves while enabled, and the engine's dropdown and its option, which do not.
type Pressable<'a> = (
    Has<Button>,
    Has<Checkbox>,
    Has<Slider>,
    Has<UiDropdown>,
    Has<UiDropdownOption>,
    Has<InteractionDisabled>,
    Has<Pressed>,
);

/// Gives `:active` to what the pointer presses that does not give it itself: a disabled control,
/// which Bevy's do not, and a dropdown or its option, which are the engine's. Only the innermost
/// control the press is in, which it comes up through first, so an option in a list under its
/// dropdown does not press the dropdown too.
fn press_held(
    press: On<PointerPress>,
    controls: Query<Pressable>,
    parents: Query<&ChildOf>,
    mut commands: Commands,
) {
    if press.button != bevy_picking::pointer::PointerButton::Primary {
        return;
    }
    let is_control = |entity: Entity| {
        controls.get(entity).is_ok_and(|(button, toggle, slider, dropdown, option, ..)| {
            button || toggle || slider || dropdown || option
        })
    };
    let innermost = std::iter::once(press.original_event_target())
        .chain(parents.iter_ancestors(press.original_event_target()))
        .find(|&entity| is_control(entity));
    if innermost != Some(press.entity) {
        return;
    }
    let Ok((button, toggle, slider, dropdown, option, disabled, pressed)) =
        controls.get(press.entity)
    else {
        return;
    };
    let own = (button || toggle || slider) && !disabled;
    if !own && !pressed && (dropdown || option || disabled) {
        commands.entity(press.entity).insert((Pressed, PressedWhileHeld));
    }
}

/// Takes `:active` from what the engine gave it as the pointer lets go, wherever it is.
fn let_go_held(
    release: On<PointerRelease>,
    pressed: Query<Entity, With<PressedWhileHeld>>,
    mut commands: Commands,
) {
    if release.button == bevy_picking::pointer::PointerButton::Primary {
        for element in &pressed {
            commands.entity(element).remove::<(Pressed, PressedWhileHeld)>();
        }
    }
}

/// As [`let_go_held`], as the pointer's press is called off.
fn let_go_held_on_cancel(
    _cancel: On<PointerCancel>,
    pressed: Query<Entity, With<PressedWhileHeld>>,
    mut commands: Commands,
) {
    for element in &pressed {
        commands.entity(element).remove::<(Pressed, PressedWhileHeld)>();
    }
}

/// Gives the pointer an element a key pressed for a moment: its `:active` is the pointer's from then
/// on, taken away as it lets go.
fn pointer_takes_press(
    press: On<PointerPress>,
    mut commands: Commands,
    brief: Query<(), With<PressedBriefly>>,
) {
    if brief.contains(press.entity) {
        commands.entity(press.entity).remove::<PressedBriefly>();
    }
}

#[cfg(test)]
mod tests;
