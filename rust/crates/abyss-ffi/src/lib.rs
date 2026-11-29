//! # abyss-ffi
//!
//! The C ABI for AbyssEngine. This crate contains no engine logic; everything interesting lives
//! in `abyss-core`, where it can be tested as ordinary Rust. The job here is narrow and
//! defensive:
//!
//! - hand out and take back opaque handles,
//! - validate every pointer and string that crosses the boundary,
//! - stop panics from unwinding into foreign code, which would be undefined behavior,
//! - translate [`AbyssError`] into stable integer codes plus a retrievable message.
//!
//! ## Calling contract
//!
//! Every function returns an `i32`: [`ABYSS_OK`] (zero) on success, a negative code otherwise.
//! Out-parameters are written only on success. After a non-zero return,
//! [`abyss_last_error_message`] yields a human-readable description on the same thread.
//!
//! Handles are not thread-safe: a world and everything derived from it is used from one thread
//! at a time.
//!
//! ## Poisoning
//!
//! If a panic is caught, the world it happened in is marked poisoned and every later call on it
//! fails at once: an engine invariant broke, and handing out raw pointers into a world of unknown
//! state must not happen. The only valid response is to destroy the world.
//!
//! The call that panicked fails with [`AbyssError::Panic`], and every later one with
//! [`AbyssError::Poisoned`], which carries what the panic said and where it was raised.
//! [`abyss_world_destroy`] still works. The world is the one the call had reached when it
//! panicked; a call that panicked before reaching one poisons nothing. A call made from the frame
//! callback that poisons the world ends [`abyss_app_run`] after that frame.
//!
//! A panic in a game's own systems never gets here; the engine catches it where the game's
//! schedules run (`abyss_core::game`, *A panic*).
//!
//! ## A game's own library
//!
//! This crate is also what a game with Rust plugins builds on. Its crate is a `cdylib` that
//! depends on this one and names its plugins with [`plugin!`]; every entry point here is exported
//! from the game's library as it is from this one, and C# loads that library in its place. See
//! `abyss_core::game` for why it is one library and not two.
//!
//! ## What only the editor calls
//!
//! An entry point only the editor calls - an importer, a preview, the trash, a game's icon made for
//! its executable, the Scene panel's grid, draw modes, outlines and marks - is marked
//! `#[editor_only]`. With the `editor` feature, on by default, it is as it is written; a game's
//! executable is built without it, and there the entry point is still exported, since the engine's
//! C# names it, and fails with [`AbyssError::NotInBuiltGame`]. See `abyss-macros`.

#![deny(unsafe_op_in_unsafe_fn)]
#![warn(missing_docs, clippy::undocumented_unsafe_blocks)]

use core::ffi::{CStr, c_char, c_void};
use core::panic::AssertUnwindSafe;
use core::ptr;
use core::slice;
use std::cell::{Cell, RefCell};
use std::panic;

use abyss_core::asset::index::FileId;
use abyss_core::layout::DeclaredField;
use abyss_core::native::{self, NativeColumn, NativeContext};
use abyss_core::shading::variants::{Target, Variant};
use abyss_core::{
    AbyssError, AbyssResult, AbyssWorld, Chunk, CommandHeader, CommandOutcome, ComponentSpec,
    FieldKind, Query, QueryFilter, QueryTerm, ResourceTerm, SystemSpec,
};
use abyss_macros::editor_only;

pub use abyss_core::error::ABYSS_OK;

/// Names a plugin to be installed into every world; see `abyss_core::game`.
pub use abyss_core::plugin;

/// Marks a game's component every field of which a scene writes, as `[SerializeAllFields]` marks
/// one declared from C#: `#[reflect(Component, Default, SerializeAllFields)]`. See
/// `abyss_core::implied`.
pub use abyss_core::implied::ReflectSerializeAllFields;

/// What a field of a game's component says about itself, as attributes say it of one declared
/// from C#: `#[reflect(@Range(0.0, 10.0))]`, `#[reflect(@Tooltip("..."))]`,
/// `#[reflect(@HideInInspector)]` and `#[reflect(@FormerlySerializedAs("distance"))]`, the last of
/// which can be on the component too, for what it was called; and on a field holding Bevy's
/// `Color`, `#[reflect(@ColorUsage(false, true))]` for one picked with no alpha and as HDR; and on a
/// `u64` holding an entity's bits, 0 for none, `#[reflect(@EntitySlot)]` for a slot an entity is
/// dragged onto, which a scene keeps. See `abyss_core::hint`.
pub use abyss_core::hint::{
    AssetRef, ColorUsage, EntitySlot, FormerlySerializedAs, HideInInspector, Range, Tooltip,
    VariantDefault,
};

/// What the editor has picked, for a game's systems to draw more for:
/// `selection: Res<EditorSelection>`, empty in a game on its own. See `abyss_core::game_gizmos`,
/// which says how a game draws with Bevy's `Gizmos` for the editor.
pub use abyss_core::game_gizmos::EditorSelection;

/// Particles, for a game's Rust systems: `particles: GameParticles` plays, stops and emits an emitter
/// and is asked how it is. See `abyss_core::particles`.
pub use abyss_core::particles::{
    GameParticles, ParticleBlending, ParticleBurst, ParticleColor, ParticleEmitter, ParticleNumber,
    ParticleShape, ParticleSpace, ParticleState,
};

/// Trails, for a game's Rust systems: `trails: GameTrails` turns a Trail's emitting on and off,
/// clears what it has left, adds points and reads them. See `abyss_core::trail`.
pub use abyss_core::particles::trails::RibbonAlignment;
pub use abyss_core::trail::{GameTrails, Trail};

/// Lines, for a game's Rust systems: `lines: GameLines` sets a Line's points, all at once or one by
/// its place, and reads them. See `abyss_core::line`.
pub use abyss_core::line::{GameLines, Line};

/// Tilemaps, for a game's Rust systems: `tilemaps: GameTilemaps` sets and reads a Tilemap's tiles
/// by where they are. See `abyss_core::tilemap`.
pub use abyss_core::tilemap::{GameTilemaps, Tile, TileCell, Tilemap};

/// 2D lights, for a game's Rust systems: plain components a system sets as any other, and
/// `light_at`, how lit a point is, for a system given the world. See `abyss_core::light2d`.
pub use abyss_core::light2d::{
    GlobalLight2D, PointLight2D, ShadowCaster2D, ShadowShape, Shadows2D, Unlit2D, light_at,
};

/// Pixel Perfect Cameras, for a game's Rust systems: a plain component a system sets as any other,
/// and the screen's point in the world and back, for a system given the world. See
/// `abyss_core::pixel_camera`.
pub use abyss_core::pixel_camera::{
    PixelFit, PixelPerfectCamera, screen_to_world, world_to_screen,
};

/// Parallax, for a game's Rust systems: a plain component a system sets as any other. See
/// `abyss_core::parallax`.
pub use abyss_core::parallax::Parallax2D;

/// Camera Follow 2D, for a game's Rust systems: plain components a system sets as any other, its
/// Target an entity's bits, and `shake`, for a system given the world. See
/// `abyss_core::camera_follow`.
pub use abyss_core::camera_follow::{CameraBounds2D, CameraFollow2D, VerticalFollow, shake};

/// Particle Force Fields, for a game's Rust systems: plain components a system sets as any other,
/// and the emitter's External Forces module. See `abyss_core::particles::field`.
pub use abyss_core::particles::field::{
    ForceFieldShape, ParticleExternalForces, ParticleForceField,
};

/// Sound, for a game's Rust systems: `audio: GameAudio` plays a clip by its path and is asked what
/// it plays; an entity with an `AudioListener` is where sound is heard from. See
/// `abyss_core::audio`.
pub use abyss_core::audio::{
    AudioListener, AudioSource, GameAudio, PlayOptions, Rolloff, Sound, SoundState,
};

/// Version of this ABI.
///
/// Bumped whenever an exported signature or a `#[repr(C)]` layout changes. The C# bindings check
/// it once at load time, turning a mismatched `abyss_ffi` binary into a clear startup error
/// rather than into memory corruption.
pub const ABYSS_ABI_VERSION: u32 = 205;

/// One pair of systems that cannot be in flight at the same time.
///
/// Crosses the boundary by value, so its layout is part of the ABI.
#[repr(C)]
#[derive(Debug, Clone, Copy)]
pub struct AbyssSystemConflict {
    /// The component ids responsible, `component_count` of them. Points into a buffer owned by
    /// the world and valid until the next call to [`abyss_schedule_conflicts`].
    pub components: *const u32,
    /// Id of the lower-numbered system.
    pub first_system: u32,
    /// Id of the higher-numbered system.
    pub second_system: u32,
    /// Number of entries in `components`.
    pub component_count: u32,
    /// Non-zero when the systems conflict on everything rather than on named components.
    pub total: u32,
}

// ---------------------------------------------------------------------------------------------
// Handles
// ---------------------------------------------------------------------------------------------

/// Opaque world handle. Created by [`abyss_world_create`], released by [`abyss_world_destroy`].
pub struct AbyssWorldHandle {
    world: AbyssWorld,
    /// What the panic that poisoned this world said, once one has; see `guard`.
    poisoned: Option<String>,
    /// Conflict list from the most recent [`abyss_schedule_conflicts`], kept alive for the caller.
    conflicts: Vec<AbyssSystemConflict>,
    /// Flat backing store the `components` pointers in `conflicts` point into. Filled completely
    /// before any pointer into it is taken, because pushing may reallocate.
    conflict_components: Vec<u32>,
    /// The UI documents wanted, from the most recent [`abyss_ui_wanted`], kept alive for the caller.
    ui_wanted: Vec<abyss_core::ui::UiWanted>,
    /// A shown document's entities, from the most recent [`abyss_ui_parts`], kept alive for the
    /// caller.
    ui_parts: Vec<u64>,
}

/// Opaque query handle. Created by [`abyss_query_create`], released by [`abyss_query_destroy`].
pub struct AbyssQueryHandle {
    query: Query,
}

/// Opaque snapshot handle. Created by [`abyss_world_snapshot`], released by
/// [`abyss_snapshot_destroy`].
pub struct AbyssSnapshotHandle {
    snapshot: abyss_core::snapshot::Snapshot,
}

/// Opaque shader compiler handle. Created by [`abyss_shader_compiler_create_for`], released by
/// [`abyss_shader_compiler_destroy`].
pub struct AbyssShaderCompilerHandle {
    compiler: abyss_core::shading::variants::Compiler,
}

/// Opaque pack handle, read from any thread: what a game's C# reads a scene out of while its world
/// reads the rest of the same pack. Created by [`abyss_pack_open`], released by
/// [`abyss_pack_destroy`].
pub struct AbyssPackHandle {
    pack: abyss_core::pack::Pack,
}

/// Opaque pack writer handle. Created by [`abyss_pack_writer_create`], made whole by
/// [`abyss_pack_writer_finish`] and released by [`abyss_pack_writer_destroy`].
pub struct AbyssPackWriterHandle {
    writer: Option<abyss_core::pack::PackWriter>,
}

// ---------------------------------------------------------------------------------------------
// Error reporting
// ---------------------------------------------------------------------------------------------

thread_local! {
    static LAST_ERROR: RefCell<String> = const { RefCell::new(String::new()) };

    /// The world the innermost call on this thread has reached, so that a panic caught under that
    /// call poisons it. Null until the call reaches one, through [`world_mut`] or
    /// [`abyss_app_run`].
    static IN_USE: Cell<*mut AbyssWorldHandle> = const { Cell::new(ptr::null_mut()) };
}

fn set_last_error(message: String) {
    LAST_ERROR.with(|slot| *slot.borrow_mut() = message);
}

/// Runs `body`, converting both errors and panics into ABI status codes.
fn guard<F>(body: F) -> i32
where
    F: FnOnce() -> AbyssResult<()>,
{
    // `AssertUnwindSafe` rests on the poisoning discipline: a caught panic marks the world the
    // call had reached unusable, so no caller can go on to observe state that a half-completed
    // operation left broken, and callers that ignore the error code and keep using the handle get
    // `Poisoned` from every later call, not silent corruption.
    //
    // Calls nest: the host's frame callback makes its own from inside `abyss_app_run`. So the
    // world the outer call had reached is put back once this one is done, whatever happened.
    let outer = IN_USE.replace(ptr::null_mut());
    let result = panic::catch_unwind(AssertUnwindSafe(body));
    let reached = IN_USE.replace(outer);

    match result {
        Ok(Ok(())) => ABYSS_OK,
        Ok(Err(error)) => {
            set_last_error(error.to_string());
            error.code()
        }
        Err(payload) => {
            let caught = abyss_core::caught::Caught::of(&*payload);
            let said = match caught.location {
                Some(location) => format!(
                    "panic caught at the FFI boundary, raised at {location}: {}",
                    caught.message
                ),
                None => format!("panic caught at the FFI boundary: {}", caught.message),
            };

            if !reached.is_null() {
                // SAFETY: `reached` was recorded during this call from a live handle. Only
                // `abyss_world_destroy` frees one, and destroying a world while a call on it is
                // still running breaks that function's own contract. The field is written through
                // the pointer, with no reference to the whole handle, since an outer call may be
                // holding one.
                unsafe { (*reached).poisoned = Some(said.clone()) };
            }

            set_last_error(said);
            AbyssError::Panic.code()
        }
    }
}

/// What an `#[editor_only]` entry point does in a game's executable, `entry` naming it: fails, as
/// [`AbyssError::NotInBuiltGame`] says, writing nothing. See `abyss-macros`.
#[cfg(not(feature = "editor"))]
fn refused_in_a_built_game(entry: &'static str) -> i32 {
    guard(|| Err(AbyssError::NotInBuiltGame(entry)))
}

/// Copies the current thread's last error message into `buffer` as UTF-8.
///
/// Returns the message's full length in bytes, which may exceed `capacity`; in that case the
/// message is truncated to `capacity` bytes and the caller can retry with a larger buffer. No
/// null terminator is written. Passing a null `buffer` with a zero `capacity` queries the length.
///
/// # Safety
///
/// `buffer` must be writable for `capacity` bytes, or null when `capacity` is zero.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_last_error_message(buffer: *mut u8, capacity: u32) -> i32 {
    LAST_ERROR.with(|slot| {
        let message = slot.borrow();
        let bytes = message.as_bytes();

        if !buffer.is_null() && capacity > 0 {
            let n = bytes.len().min(capacity as usize);
            // SAFETY: the caller guarantees `buffer` is writable for `capacity` bytes, and
            // `n <= capacity`. The two regions cannot overlap: `bytes` is owned by this
            // thread-local, which is not reachable from foreign code.
            unsafe { ptr::copy_nonoverlapping(bytes.as_ptr(), buffer, n) };
        }

        bytes.len() as i32
    })
}

/// Returns [`ABYSS_ABI_VERSION`].
#[unsafe(no_mangle)]
pub extern "C" fn abyss_abi_version() -> u32 {
    ABYSS_ABI_VERSION
}

// ---------------------------------------------------------------------------------------------
// The log
// ---------------------------------------------------------------------------------------------

/// One entry of the engine's log, as [`abyss_log_read`] reports it.
///
/// Crosses by value, so its layout is part of the ABI. The text is not in it: the entry says how
/// long each part is, and the caller's buffer receives them.
#[repr(C)]
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub struct AbyssLogEntry {
    /// Its place in the stream, counting from one; a reader passes it back to read the next.
    pub sequence: u64,
    /// How many entries between the one asked after and this one the engine no longer holds.
    pub missed: u64,
    /// When it was said, in milliseconds since the Unix epoch.
    pub unix_ms: i64,
    /// How serious it is: 0 trace, 1 debug, 2 info, 3 warning, 4 error.
    pub severity: u32,
    /// Bytes of UTF-8 naming who said it, first in the caller's buffer.
    pub target_len: u32,
    /// Bytes of UTF-8 saying what, straight after the target.
    pub message_len: u32,
    /// Always zero.
    pub reserved: u32,
}

/// Says something into the engine's log, as `target`.
///
/// Both strings are UTF-8 of the given length, not NUL-terminated, so a message may hold anything
/// a string can. See `abyss_core::log::write` for where it goes.
///
/// # Safety
///
/// `target` and `message` must each be null with a zero length, or valid for reading that many
/// bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_log_write(
    severity: u32,
    target: *const u8,
    target_len: u32,
    message: *const u8,
    message_len: u32,
) -> i32 {
    guard(|| {
        let severity = abyss_core::log::Severity::from_code(severity)
            .ok_or(AbyssError::UnknownLogSeverity(severity))?;

        // SAFETY: forwarded to the caller's obligations on both pointers.
        let (target, message) = unsafe {
            (
                slice_from(target, target_len, "target")?,
                slice_from(message, message_len, "message")?,
            )
        };
        let target = core::str::from_utf8(target).map_err(|_| AbyssError::InvalidUtf8)?;
        let message = core::str::from_utf8(message).map_err(|_| AbyssError::InvalidUtf8)?;

        abyss_core::log::write(severity, target, message);
        Ok(())
    })
}

/// Moves a file or a folder, and everything in it, to the platform's trash: the Recycle Bin on
/// Windows, the Trash elsewhere. See `abyss_core::recycle`.
///
/// `path` is UTF-8 of `path_len` bytes, and has to be a whole path. Fails with the code for
/// [`AbyssError::NotTrashed`] when nothing is there or the platform refused, and then nothing was
/// deleted; the message says why. Needs no world, and waits for the platform, which for a folder
/// of thousands of files is a while.
///
/// # Safety
///
/// `path` must be readable for `path_len` bytes, or null when `path_len` is zero.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_trash_put(path: *const u8, path_len: u32) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligation on the pointer.
        let path = unsafe { slice_from(path, path_len, "path")? };
        let path = core::str::from_utf8(path).map_err(|_| AbyssError::InvalidUtf8)?;
        abyss_core::recycle::put_in_trash(std::path::Path::new(path))
    })
}

/// Writes the text on the platform's clipboard into `out`, as null-terminated UTF-8. See
/// `abyss_core::clipboard`.
///
/// The same shape as [`abyss_entity_name`]: `out_written` always reports the bytes needed, and
/// `out_found` is zero when the clipboard holds no text - nothing, or an image - which an empty
/// text would otherwise be indistinguishable from. Each call reads the clipboard afresh, so another
/// program can have changed it between the call that asks how long and the one that copies. Fails
/// with the code for [`AbyssError::ClipboardRefused`] when the platform would not let it be read.
/// Needs no world.
///
/// # Safety
///
/// `out` must be null or valid for writing `capacity` bytes, and the out pointers valid for writing
/// a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_clipboard_text(
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        let text = abyss_core::clipboard::text()?;

        // SAFETY: forwarded to the caller's obligations on the pointers.
        unsafe {
            write_text(text.as_deref().unwrap_or_default(), out, capacity, out_written)?;
            write_out(out_found, u32::from(text.is_some()), "out_found")
        }
    })
}

/// Puts `text`, UTF-8 of `text_len` bytes, on the platform's clipboard in place of whatever was
/// there. Fails with the code for [`AbyssError::ClipboardRefused`] when the platform would not take
/// it, and what was there is then still there. Needs no world.
///
/// # Safety
///
/// `text` must be readable for `text_len` bytes, or null when `text_len` is zero.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_clipboard_set_text(text: *const u8, text_len: u32) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligation on the pointer.
        let text = unsafe { slice_from(text, text_len, "text")? };
        let text = core::str::from_utf8(text).map_err(|_| AbyssError::InvalidUtf8)?;
        abyss_core::clipboard::set_text(text)
    })
}

/// Lets go of the platform's clipboard, which the end of a program does: on X11, what it copied is
/// then handed to the desktop's clipboard manager, and would otherwise go with it. A later call
/// reaches the clipboard again. See `abyss_core::clipboard`.
#[unsafe(no_mangle)]
pub extern "C" fn abyss_clipboard_release() -> i32 {
    guard(|| {
        abyss_core::clipboard::release();
        Ok(())
    })
}

/// Opens `url`, a web page's link: in the system's browser, or in a new tab where the game plays in
/// a browser. Fails with the code for [`AbyssError::InvalidLink`] for what is not an `http` or
/// `https` link naming a site. Needs no world. See `abyss_core::link`.
///
/// # Safety
///
/// `url` must be a valid null-terminated UTF-8 string.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_open_link(url: *const c_char) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligation on `url`.
        let url = unsafe { text_arg(url, "url") }?;
        abyss_core::link::open(url)
    })
}

/// Says whether the browser asks before the game's page is left, `held` nonzero: its tab closed or
/// reloaded. Does nothing outside a browser. Needs no world. See `abyss_core::leave`.
#[unsafe(no_mangle)]
pub extern "C" fn abyss_hold_leave(held: u32) -> i32 {
    guard(|| {
        abyss_core::leave::hold(held != 0);
        Ok(())
    })
}

thread_local! {
    /// What the page last said, for [`abyss_page_text`] to hand out: a call's answer or a settled
    /// call's text in the first, and in a call from the page its arguments, class and method.
    static PAGE_TEXT: RefCell<[String; 3]> = RefCell::new(Default::default());
}

fn keep_page_text(texts: [String; 3]) {
    PAGE_TEXT.with(|kept| *kept.borrow_mut() = texts);
}

/// Calls `function` of the game's `web/<script>.js` with `args`, `args_len` bytes of UTF-8 holding a
/// JSON array, as call `call`. Writes to `out_kind` what the page said: 0 a value, its JSON kept for
/// [`abyss_page_text`]; 1 a promise, whose answer [`abyss_page_take_settled`] takes later; 2 an
/// error, its message kept. Fails with the code for [`AbyssError::NoPage`] outside a browser. Needs
/// no world. See `abyss_core::page`.
///
/// # Safety
///
/// `script` and `function` must be valid null-terminated UTF-8 strings, `args` valid for reading
/// `args_len` bytes, and `out_kind` valid for writing an `i32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_page_call(
    script: *const c_char,
    function: *const c_char,
    args: *const u8,
    args_len: u32,
    call: u32,
    out_kind: *mut i32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligation on `script`.
        let script = unsafe { text_arg(script, "script") }?;
        // SAFETY: forwarded to the caller's obligation on `function`.
        let function = unsafe { text_arg(function, "function") }?;
        // SAFETY: forwarded to the caller's obligation on `args`, `args_len` bytes long.
        let args = core::str::from_utf8(unsafe { slice_from(args, args_len, "args") }?)
            .map_err(|_| AbyssError::InvalidUtf8)?;
        let (kind, text) = match abyss_core::page::call(script, function, args, call)? {
            abyss_core::page::Answer::Value(json) => (0, json),
            abyss_core::page::Answer::Waiting => (1, String::new()),
            abyss_core::page::Answer::Failed(why) => (2, why),
        };
        keep_page_text([text, String::new(), String::new()]);
        // SAFETY: forwarded to the caller's obligation on `out_kind`.
        unsafe { write_out(out_kind, kind, "out_kind") }
    })
}

/// Takes the oldest call to the page that has settled: its number into `out_call`, whether it was
/// kept into `out_ok`, its text kept for [`abyss_page_text`], and 1 into `out_taken`; or 0 into
/// `out_taken` where none has. Needs no world.
///
/// # Safety
///
/// Each `out_` pointer must be valid for writing its value.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_page_take_settled(
    out_call: *mut u32,
    out_ok: *mut i32,
    out_taken: *mut i32,
) -> i32 {
    guard(|| {
        let Some(settled) = abyss_core::page::take_settled() else {
            // SAFETY: forwarded to the caller's obligation on `out_taken`.
            return unsafe { write_out(out_taken, 0, "out_taken") };
        };
        keep_page_text([settled.text, String::new(), String::new()]);
        // SAFETY: forwarded to the caller's obligations on each pointer.
        unsafe {
            write_out(out_call, settled.call, "out_call")?;
            write_out(out_ok, i32::from(settled.ok), "out_ok")?;
            write_out(out_taken, 1, "out_taken")
        }
    })
}

/// Takes the oldest call from the page to one of the game's `[JSExport]` methods: its number into
/// `out_call`, its arguments, class and method kept for [`abyss_page_text`] as 0, 1 and 2, and 1
/// into `out_taken`; or 0 into `out_taken` where there is none. Needs no world.
///
/// # Safety
///
/// Each `out_` pointer must be valid for writing its value.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_page_take_call(out_call: *mut u32, out_taken: *mut i32) -> i32 {
    guard(|| {
        let Some(taken) = abyss_core::page::take_call() else {
            // SAFETY: forwarded to the caller's obligation on `out_taken`.
            return unsafe { write_out(out_taken, 0, "out_taken") };
        };
        keep_page_text([taken.args, taken.type_name, taken.function]);
        // SAFETY: forwarded to the caller's obligations on each pointer.
        unsafe {
            write_out(out_call, taken.call, "out_call")?;
            write_out(out_taken, 1, "out_taken")
        }
    })
}

/// Writes the page's text `which` of the last call, settled call or call taken (see each) into
/// `out` as null-terminated UTF-8, in the two-call shape: the bytes it needs, with the null, always
/// go to `out_written`. A `which` past 2 is empty. Needs no world.
///
/// # Safety
///
/// `out` must be null or valid for writing `capacity` bytes, and `out_written` valid for writing a
/// `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_page_text(
    which: u32,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        PAGE_TEXT.with(|kept| {
            let kept = kept.borrow();
            let text = kept.get(which as usize).map_or("", String::as_str);
            // SAFETY: forwarded to the caller's obligations on `out` and `out_written`.
            unsafe { write_text(text, out, capacity, out_written) }
        })
    })
}

/// Answers the page's call `call` to one of the game's methods with `text`, `text_len` bytes of
/// UTF-8: what it gave as JSON where `ok` is not 0, or why it failed. Fails with the code for
/// [`AbyssError::NoPage`] outside a browser. Needs no world.
///
/// # Safety
///
/// `text` must be valid for reading `text_len` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_page_resolve(
    call: u32,
    ok: i32,
    text: *const u8,
    text_len: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligation on `text`.
        let text = core::str::from_utf8(unsafe { slice_from(text, text_len, "text") }?)
            .map_err(|_| AbyssError::InvalidUtf8)?;
        abyss_core::page::resolve(call, ok != 0, text)
    })
}

/// Reports the sequence number of the newest entry in the log, or zero while there is none.
///
/// A reader that starts from it reads only what is said afterwards.
///
/// # Safety
///
/// `out_sequence` must be valid for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_log_latest(out_sequence: *mut u64) -> i32 {
    // SAFETY: forwarded to the caller's obligation on `out_sequence`.
    guard(|| unsafe { write_out(out_sequence, abyss_core::log::latest(), "out_sequence") })
}

/// Reads the first entry of the log after `after`.
///
/// Zero reads from the oldest entry the engine still holds. `out_found` is zero once there is
/// nothing newer, and `out_entry` then holds zeroes.
///
/// **The text arrives only if it fits.** The entry is always written, saying how many bytes the
/// target and the message are; they are copied into `text`, target first, when `capacity` holds
/// both. A caller whose buffer was too small grows it and asks again with the same `after` - the
/// entry is still there unless the log has since let go of it, in which case `missed` says so.
///
/// # Safety
///
/// `out_entry` and `out_found` must be valid for writing; `text` must be null, or valid for
/// writing `capacity` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_log_read(
    after: u64,
    out_entry: *mut AbyssLogEntry,
    text: *mut u8,
    capacity: u32,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        if out_entry.is_null() {
            return Err(AbyssError::NullArgument("out_entry"));
        }

        let read = abyss_core::log::read_after(after, |entry, missed| {
            let target = entry.target.as_bytes();
            let message = entry.message.as_bytes();

            if !text.is_null() && capacity as usize >= target.len() + message.len() {
                // SAFETY: checked against `capacity` immediately above, which the caller guarantees
                // `text` is writable for; the ring's strings cannot overlap a caller's buffer.
                unsafe {
                    ptr::copy_nonoverlapping(target.as_ptr(), text, target.len());
                    ptr::copy_nonoverlapping(
                        message.as_ptr(),
                        text.add(target.len()),
                        message.len(),
                    );
                }
            }

            // Both fit in a `u32`: the target is a module path or a caller's name, and the message
            // is cut to `abyss_core::log::MESSAGE_LIMIT` when it is kept.
            AbyssLogEntry {
                sequence: entry.sequence,
                missed,
                unix_ms: entry.unix_ms,
                severity: entry.severity as u32,
                target_len: target.len() as u32,
                message_len: message.len() as u32,
                reserved: 0,
            }
        });

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_entry, read.unwrap_or_default(), "out_entry")?;
            write_out(out_found, u32::from(read.is_some()), "out_found")
        }
    })
}

// ---------------------------------------------------------------------------------------------
// Pointer helpers
// ---------------------------------------------------------------------------------------------

/// Turns a handle pointer into a mutable reference, refusing null, poisoned and unreachable worlds.
///
/// Once the loop is handed to Bevy the world is the runner's between frames and gone after the
/// loop; checking here makes both a named error code, in one place, so the internals may assume the
/// world is there. Inside the host's frame callback it is lent, so re-entering works.
///
/// # Safety
///
/// `world` must be null or a live pointer from [`abyss_world_create`].
unsafe fn world_mut<'a>(world: *mut AbyssWorldHandle) -> AbyssResult<&'a mut AbyssWorldHandle> {
    // SAFETY: the caller guarantees the pointer is live and from `abyss_world_create`; null is
    // handled here.
    let handle = unsafe { world.as_mut() }.ok_or(AbyssError::NullArgument("world"))?;

    if let Some(panic) = &handle.poisoned {
        return Err(AbyssError::Poisoned(panic.clone()));
    }

    // The world this call has reached, which a panic from here on poisons; see `guard`.
    IN_USE.set(world);

    handle.world.reachable()?;
    Ok(handle)
}

/// # Safety
///
/// `query` must be null or a live pointer from [`abyss_query_create`].
unsafe fn query_mut<'a>(query: *mut AbyssQueryHandle) -> AbyssResult<&'a mut AbyssQueryHandle> {
    // SAFETY: as above.
    unsafe { query.as_mut() }.ok_or(AbyssError::NullArgument("query"))
}

/// # Safety
///
/// `ptr` must be null, or valid for reads of `len` elements.
unsafe fn slice_from<'a, T>(ptr: *const T, len: u32, name: &'static str) -> AbyssResult<&'a [T]> {
    if len == 0 {
        return Ok(&[]);
    }
    if ptr.is_null() {
        return Err(AbyssError::NullArgument(name));
    }
    // SAFETY: the caller guarantees `ptr` is valid for `len` reads, and `len > 0` here.
    Ok(unsafe { slice::from_raw_parts(ptr, len as usize) })
}

/// # Safety
///
/// `out` must be null or valid for writing a `T`.
unsafe fn write_out<T>(out: *mut T, value: T, name: &'static str) -> AbyssResult<()> {
    if out.is_null() {
        return Err(AbyssError::NullArgument(name));
    }
    // SAFETY: checked non-null, and the caller guarantees it is writable for a `T`.
    unsafe { out.write(value) };
    Ok(())
}

/// What a settings pointer says, with null meaning nothing was said.
///
/// # Safety
///
/// `settings` must be null or valid for reading an `ImportSettings`.
unsafe fn import_settings(
    settings: *const abyss_core::import::ImportSettings,
) -> abyss_core::import::ImportSettings {
    if settings.is_null() {
        abyss_core::import::ImportSettings::NOTHING_SAID
    } else {
        // SAFETY: forwarded to this function's own obligation.
        unsafe { *settings }
    }
}

/// What a texture is imported for, a desktop's where `target` is null.
///
/// # Safety
///
/// `target` must be null or valid for reading an `ImportTarget`.
#[cfg(feature = "editor")]
unsafe fn import_target(
    target: *const abyss_core::import::ImportTarget,
) -> abyss_core::import::ImportTarget {
    if target.is_null() {
        abyss_core::import::ImportTarget::DESKTOP
    } else {
        // SAFETY: forwarded to this function's own obligation.
        unsafe { *target }
    }
}

/// A string argument as UTF-8, refusing null.
///
/// # Safety
///
/// `text` must be null or a live, null-terminated string.
unsafe fn text_arg<'a>(text: *const c_char, name: &'static str) -> AbyssResult<&'a str> {
    if text.is_null() {
        return Err(AbyssError::NullArgument(name));
    }

    // SAFETY: forwarded to this function's own obligation.
    unsafe { CStr::from_ptr(text) }.to_str().map_err(|_| AbyssError::InvalidUtf8)
}

/// `length` bytes at `bytes`, which may be null where there are none.
///
/// # Safety
///
/// `bytes` must be null with `length` zero, or valid for reading `length` bytes that live as long
/// as the slice is used.
unsafe fn bytes_arg<'a>(
    bytes: *const u8,
    length: u64,
    name: &'static str,
) -> AbyssResult<&'a [u8]> {
    if length == 0 {
        return Ok(&[]);
    }
    if bytes.is_null() {
        return Err(AbyssError::NullArgument(name));
    }

    let length = usize::try_from(length).map_err(|_| {
        AbyssError::InvalidPack(format!("{length} bytes are more than this build holds"))
    })?;
    // SAFETY: forwarded to this function's own obligation.
    Ok(unsafe { core::slice::from_raw_parts(bytes, length) })
}

/// Writes `bytes` to `out` where they fit in `capacity`, and how many there are to `out_written`
/// either way: the bytes counterpart of [`write_text`].
///
/// # Safety
///
/// `out` must be null or valid for writing `capacity` bytes, and `out_written` valid for writing a
/// `u32`.
unsafe fn write_bytes(
    bytes: &[u8],
    out: *mut u8,
    capacity: u32,
    out_written: *mut u32,
) -> AbyssResult<()> {
    if !out.is_null() && capacity as usize >= bytes.len() {
        // SAFETY: checked against `capacity` immediately above, and the caller guarantees the
        // buffer is valid for that many bytes.
        unsafe { core::ptr::copy_nonoverlapping(bytes.as_ptr(), out, bytes.len()) };
    }

    let needed = u32::try_from(bytes.len()).map_err(|_| {
        AbyssError::InvalidPack(format!("{} bytes are more than a call returns", bytes.len()))
    })?;
    // SAFETY: forwarded to the caller's obligation on `out_written`.
    unsafe { write_out(out_written, needed, "out_written") }
}

/// Writes as many of `rows` as fit in `capacity` to `out_rows`, none where it is null, and how many
/// it wrote and how many there are to the two counts.
///
/// # Safety
///
/// `out_rows` must be null or valid for writing `capacity` rows, and both counts valid for writing
/// a `u32`.
unsafe fn write_rows<T: Copy>(
    rows: &[T],
    out_rows: *mut T,
    capacity: u32,
    out_written: *mut u32,
    out_total: *mut u32,
) -> AbyssResult<()> {
    let written = if out_rows.is_null() { 0 } else { (rows.len() as u32).min(capacity) };
    for (i, row) in rows.iter().take(written as usize).enumerate() {
        // SAFETY: `i < written <= capacity`, and the caller guarantees `out_rows` is valid for that
        // many rows.
        unsafe { out_rows.add(i).write(*row) };
    }

    // SAFETY: forwarded to the caller's obligations on the out counts.
    unsafe {
        write_out(out_written, written, "out_written")?;
        write_out(out_total, rows.len() as u32, "out_total")
    }
}

/// Writes as many of `rows` as fit in `capacity` to `out`, none where it is null, and how many
/// there are to `out_total`, which `name` names in the error for a null one.
///
/// # Safety
///
/// `out` must be null or valid for writing `capacity` rows, and `out_total` valid for writing a
/// `u32`.
unsafe fn write_some<T: Copy>(
    rows: &[T],
    out: *mut T,
    capacity: u32,
    out_total: *mut u32,
    name: &'static str,
) -> AbyssResult<()> {
    let written = rows.len().min(capacity as usize);
    if !out.is_null() && written > 0 {
        // SAFETY: `written <= capacity`, and the caller guarantees `out` is valid for that many
        // rows; `rows` is the engine's memory, never the caller's, so the two cannot overlap.
        unsafe { core::ptr::copy_nonoverlapping(rows.as_ptr(), out, written) };
    }

    // SAFETY: forwarded to the caller's obligation on `out_total`.
    unsafe { write_out(out_total, rows.len() as u32, name) }
}

/// Copies `text` into `out` as null-terminated UTF-8 if it fits in `capacity`, and always writes the
/// bytes it needs to `out_written` - the two-call shape every call handing out text has.
///
/// # Safety
///
/// `out` must be null or valid for writing `capacity` bytes, and `out_written` valid for writing a
/// `u32`.
unsafe fn write_text(
    text: &str,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> AbyssResult<()> {
    let bytes = text.as_bytes();
    let needed = bytes.len() + 1;

    if !out.is_null() && capacity as usize >= needed {
        // SAFETY: checked against `capacity` immediately above, and the caller guarantees the
        // buffer is valid for that many bytes.
        unsafe {
            core::ptr::copy_nonoverlapping(bytes.as_ptr(), out.cast::<u8>(), bytes.len());
            out.add(bytes.len()).write(0);
        }
    }

    // SAFETY: forwarded to the caller's obligation on `out_written`.
    unsafe { write_out(out_written, needed as u32, "out_written") }
}

/// Reads an optional string - a title, a list of renames: null reads as empty.
///
/// # Safety
///
/// `text` must be null or a live, null-terminated UTF-8 string.
unsafe fn optional_text<'a>(text: *const c_char) -> AbyssResult<&'a str> {
    if text.is_null() {
        return Ok("");
    }

    // SAFETY: forwarded to the caller's obligation on `text`.
    unsafe { CStr::from_ptr(text) }.to_str().map_err(|_| AbyssError::InvalidUtf8)
}

// The C ABI by area, each function at the crate's root.
mod world;
pub use world::*;
mod windows;
pub use windows::*;
mod render;
pub use render::*;
mod input;
pub use input::*;
mod preferences;
pub use preferences::*;
mod session;
pub use session::*;
mod ui;
pub use ui::*;
mod capture;
pub use capture::*;
mod scene_view;
pub use scene_view::*;
mod assets;
pub use assets::*;
mod materials;
pub use materials::*;
mod audio;
pub use audio::*;
mod effects;
pub use effects::*;
mod two_d;
pub use two_d::*;
mod animation;
pub use animation::*;
mod packs;
pub use packs::*;
mod scene;
pub use scene::*;
mod paint;
pub use paint::*;
mod inspect;
pub use inspect::*;
mod ecs;
pub use ecs::*;
mod lists;
pub use lists::*;
mod shapes;
pub use shapes::*;
mod texts;
pub use texts::*;
mod localization;
pub use localization::*;
mod kin;
pub use kin::*;
mod systems;
pub use systems::*;
mod play;
pub use play::*;
mod profile;
pub use profile::*;

#[cfg(all(test, not(feature = "editor")))]
mod built_game_tests;

#[cfg(all(test, feature = "editor"))]
#[allow(
    clippy::undocumented_unsafe_blocks,
    reason = "every call passes pointers the test itself owns, as the entry point's doc asks"
)]
mod tests;
