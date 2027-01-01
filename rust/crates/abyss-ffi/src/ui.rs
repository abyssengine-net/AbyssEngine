//! A game's interface: its documents opened, laid out and styled, their events and values; and the
//! display's settings.

use super::*;

// ---------------------------------------------------------------------------------------------
// A game's interface
// ---------------------------------------------------------------------------------------------

/// Writes the sizes of `abyss_core::ui::UiEvent` and `abyss_core::ui::UiWanted`, so mirrors can be
/// checked.
///
/// # Safety
///
/// Both out pointers must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_layout(
    out_event_size: *mut u32,
    out_wanted_size: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(
                out_event_size,
                core::mem::size_of::<abyss_core::ui::UiEvent>() as u32,
                "out_event_size",
            )?;
            write_out(
                out_wanted_size,
                core::mem::size_of::<abyss_core::ui::UiWanted>() as u32,
                "out_wanted_size",
            )
        }
    })
}

/// Shows the tree under `root` as the UI document `owner` shows; see `abyss_core::ui::show`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_show(world: *mut AbyssWorldHandle, root: u64, owner: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.show_ui_document(root, owner)
    })
}

/// Takes the template's instance built under `root` into the document its parent element is part
/// of, writing that document's root into `out_host`; see `abyss_core::ui::template::show`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_host` must be valid for writing a `u64`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_show_template(
    world: *mut AbyssWorldHandle,
    root: u64,
    out_host: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let host = handle.world.show_ui_template(root)?;
        // SAFETY: forwarded to the caller's obligation on `out_host`.
        unsafe { write_out(out_host, host, "out_host") }
    })
}

/// Every UI Document in the world and the root of the document shown for it, where one is:
/// `out_wanted` pointing at `out_count` `abyss_core::ui::UiWanted`s, kept until the next call.
///
/// # Safety
///
/// See [`abyss_world_create`]; both out pointers must be valid for writing their types.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_wanted(
    world: *mut AbyssWorldHandle,
    out_wanted: *mut *const abyss_core::ui::UiWanted,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.ui_wanted = handle.world.ui_wanted()?;
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_wanted, handle.ui_wanted.as_ptr(), "out_wanted")?;
            write_out(out_count, handle.ui_wanted.len() as u32, "out_count")
        }
    })
}

/// Makes a scene a UI document being edited, if `draft` is not zero - everything in it a draft that
/// every query leaves out, and whatever is put in it after - or a scene again, and writes how many
/// entities are in it to `out_count`; see `abyss_core::ui::canvas::set_draft`. Returns
/// [`AbyssError::NotAScene`] for an entity that is not a scene.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_count` must be valid for writing a `u32`.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_scene_set_draft(
    world: *mut AbyssWorldHandle,
    scene: u64,
    draft: u32,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let count = handle.world.set_scene_draft(scene, draft != 0)?;

        // SAFETY: forwarded to the caller's obligation on `out_count`.
        unsafe { write_out(out_count, count as u32, "out_count") }
    })
}

/// Draws the draft scene `scene` on the canvas: into paint texture `texture`, `width` by `height`
/// physical pixels, laid out as a screen `screen_width` by `screen_height` pixels, its camera made
/// the first time. Saying the same again changes nothing. See `abyss_core::ui::canvas`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_canvas_show(
    world: *mut AbyssWorldHandle,
    scene: u64,
    texture: u32,
    width: u32,
    height: u32,
    screen_width: f32,
    screen_height: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.show_ui_canvas_in(scene, texture, width, height, screen_width, screen_height)
    })
}

/// Stops drawing the canvas, its copy taken away. See `abyss_core::ui::canvas::hide`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_canvas_hide(world: *mut AbyssWorldHandle) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.hide_ui_canvas()
    })
}

/// The elements of the draft drawn under the point `x`, `y` of the canvas's picture, as shares of
/// its width and its height, the one on top first, as entity bits: as many as fit in `capacity` written to `out_elements`,
/// how many to `out_written` and how many there are to `out_total`; a null buffer asks only how
/// many. See `abyss_core::ui::canvas::pick`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_elements` must be null or valid for writing `capacity` `u64`s,
/// and both counts valid for writing a `u32`.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_canvas_pick(
    world: *mut AbyssWorldHandle,
    x: f32,
    y: f32,
    out_elements: *mut u64,
    capacity: u32,
    out_written: *mut u32,
    out_total: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let hits = handle.world.ui_canvas_pick(x, y)?;
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { write_rows(&hits, out_elements, capacity, out_written, out_total) }
    })
}

/// Where the element of the draft `element` is drawn on the canvas: its corners as shares of the
/// picture's width and height, from the top left round clockwise, each `x` then `y`, written to the
/// eight floats at
/// `out_corners`, and whether it is drawn at all to `out_drawn`. See
/// `abyss_core::ui::canvas::corners`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_corners` must be valid for writing eight `f32`s and
/// `out_drawn` a `u32`.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_canvas_corners(
    world: *mut AbyssWorldHandle,
    element: u64,
    out_corners: *mut [f32; 8],
    out_drawn: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let corners = handle.world.ui_canvas_corners(element)?;
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_corners, corners.unwrap_or_default(), "out_corners")?;
            write_out(out_drawn, u32::from(corners.is_some()), "out_drawn")
        }
    })
}

/// How the element of the draft `element` is laid out on the canvas, in the document's pixels: the
/// element drawn for it to `out_drawn`, zero where it is not drawn; and to the seven floats at
/// `out_laid` its width and height, where its top left corner is from the inside of its parent's
/// border, what a share of its size or its insets is of, each `x` then `y`, and the screen's pixels
/// to one of the document's. See `abyss_core::ui::canvas::laid`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_laid` must be valid for writing seven `f32`s and `out_drawn` a
/// `u64`.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_canvas_laid(
    world: *mut AbyssWorldHandle,
    element: u64,
    out_laid: *mut [f32; 7],
    out_drawn: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let laid = handle.world.ui_canvas_laid(element)?;
        let numbers = laid.map_or([0.0; 7], |laid| laid.numbers());
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_laid, numbers, "out_laid")?;
            write_out(out_drawn, laid.map_or(0, |laid| laid.drawn.to_bits()), "out_drawn")
        }
    })
}

/// Writes into `out`, as JSON, each field of the element of the draft `element` a stylesheet's rule
/// sets as it is drawn on the canvas, with the rule: see `abyss_core::ui::rules::of` and
/// `abyss_core::ui::rules::json`. An empty array where it is not drawn.
///
/// # Safety
///
/// As [`abyss_entity_choices`].
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_canvas_rules(
    world: *mut AbyssWorldHandle,
    element: u64,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let text = abyss_core::ui::rules::json(&handle.world.ui_canvas_rules(element)?);

        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_text(&text, out, capacity, out_written) }
    })
}

/// Writes into `out`, as JSON, every rule of the document's sheets applying to an element drawn on
/// the canvas, with the elements of the draft it applies to: see
/// `abyss_core::ui::rules::matched_json`. An empty array while the canvas is hidden.
///
/// # Safety
///
/// As [`abyss_entity_choices`].
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_canvas_matched(
    world: *mut AbyssWorldHandle,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let text = abyss_core::ui::rules::matched_json(&handle.world.ui_canvas_matched()?);

        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_text(&text, out, capacity, out_written) }
    })
}

/// Writes into `out`, as JSON, what a selector can name the element of the draft `element` by on
/// the canvas - its kind, its name, its classes - or `null` where it is not drawn: see
/// `abyss_core::ui::rules::named_json`.
///
/// # Safety
///
/// As [`abyss_entity_choices`].
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_canvas_named(
    world: *mut AbyssWorldHandle,
    element: u64,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let named = handle.world.ui_canvas_named(element)?;
        let text = abyss_core::ui::rules::named_json(named.as_ref());

        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_text(&text, out, capacity, out_written) }
    })
}

/// Holds the element of the draft `element` in `states` on the canvas - `:hover` 1, `:focus` 2,
/// `:active` 4, `:checked` 8 - or lets it go with zero. See `abyss_core::ui::canvas::hold`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_canvas_hold(
    world: *mut AbyssWorldHandle,
    element: u64,
    states: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.ui_canvas_hold(element, states)
    })
}

/// The entities of the UI document shown under `root`, `root` first and each before what is under
/// it: `out_parts` pointing at `out_count` entity bits, kept until the next call; none where `root`
/// is no shown document's.
///
/// # Safety
///
/// See [`abyss_world_create`]; both out pointers must be valid for writing their types.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_parts(
    world: *mut AbyssWorldHandle,
    root: u64,
    out_parts: *mut *const u64,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.ui_parts = handle.world.ui_parts(root)?;
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_parts, handle.ui_parts.as_ptr(), "out_parts")?;
            write_out(out_count, handle.ui_parts.len() as u32, "out_count")
        }
    })
}

/// What the shown UI documents' elements did since the last call: `out_events` pointing at
/// `out_count` `abyss_core::ui::UiEvent`s, kept by the world until the next call.
///
/// # Safety
///
/// See [`abyss_world_create`]; both out pointers must be valid for writing their types.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_events(
    world: *mut AbyssWorldHandle,
    out_events: *mut *const abyss_core::ui::UiEvent,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let events = handle.world.take_ui_events()?;
        let (pointer, count) = (events.as_ptr(), events.len() as u32);
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_events, pointer, "out_events")?;
            write_out(out_count, count, "out_count")
        }
    })
}

/// An element's text as UTF-8, copied into `out` where `capacity` holds it: its length into
/// `out_written`, and into `out_has` whether it has text at all.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes, and the
/// other out pointers valid for writing a `u32`.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_text(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
    out_has: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let text = handle.world.ui_text(entity)?;
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_bytes(
                text.as_deref().unwrap_or_default().as_bytes(),
                out.cast::<u8>(),
                capacity,
                out_written,
            )?;
            write_out(out_has, u32::from(text.is_some()), "out_has")
        }
    })
}

/// Shows the instance whose top is `root`, asked for and not built yet, as the document `owner`'s
/// UI Document names, in the frame it is built; with `owner` zero it is not expected any more,
/// and with `root` zero, nothing is. See `abyss_core::ui::expect`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_expect(
    world: *mut AbyssWorldHandle,
    root: u64,
    owner: u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.expect_ui_document(root, owner)
    })
}

/// Gives an element the interface's focus, or, with `entity` zero, takes it from whatever has
/// it; writes into `out_focused` the element that has it now, as its bits, zero for none.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_focused` must be null or valid for writing a `u64`.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_focus(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_focused: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        if entity != 0 {
            handle.world.focus_ui(entity)?;
        }
        let focused = handle.world.ui_focused()?;
        if out_focused.is_null() {
            return Ok(());
        }
        // SAFETY: forwarded to the caller's obligation on `out_focused`.
        unsafe { write_out(out_focused, focused, "out_focused") }
    })
}

/// Engages a panel in the world, as Submit engages the one in front: focus on its first element and
/// the game's maps held until it is let go of; with `panel` zero, only asks. Writes into
/// `out_engaged` the panel engaged now, as its bits, zero for none.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_engaged` must be null or valid for writing a `u64`.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_engage(
    world: *mut AbyssWorldHandle,
    panel: u64,
    out_engaged: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let engaged = handle.world.engage_ui_panel(panel)?;
        if out_engaged.is_null() {
            return Ok(());
        }
        // SAFETY: forwarded to the caller's obligation on `out_engaged`.
        unsafe { write_out(out_engaged, engaged, "out_engaged") }
    })
}

/// Lets go of the panel in the world engaged, as Cancel does; writes into `out_released` one where
/// one was, zero where none was.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_released` must be null or valid for writing a `u32`.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_release(
    world: *mut AbyssWorldHandle,
    out_released: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let released = handle.world.release_ui_panel()?;
        if out_released.is_null() {
            return Ok(());
        }
        // SAFETY: forwarded to the caller's obligation on `out_released`.
        unsafe { write_out(out_released, u32::from(released), "out_released") }
    })
}

/// Writes into `out_panel` the panel in the world in front of the player, which Submit engages, as
/// its bits; zero for none.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_panel` must be valid for writing a `u64`.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_panel_in_front(
    world: *mut AbyssWorldHandle,
    out_panel: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let panel = handle.world.ui_panel_in_front()?;
        // SAFETY: forwarded to the caller's obligation on `out_panel`.
        unsafe { write_out(out_panel, panel, "out_panel") }
    })
}

/// Writes into `out`, as JSON, the rules of the stylesheet whose text is the `length` bytes of UTF-8
/// at `text`, each with where it and its declarations are written: see
/// `abyss_core::ui::sheet::outline`. Needs no world: the text is all it reads.
///
/// # Safety
///
/// `text` must be null with `length` zero, or valid for reading `length` bytes; `out` null with
/// `capacity` zero, or valid for writing `capacity` bytes; `out_written` valid for writing a `u32`.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_sheet_outline(
    text: *const u8,
    length: u32,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let bytes = unsafe { bytes_arg(text, u64::from(length), "text") }?;
        let text = core::str::from_utf8(bytes).map_err(|_| AbyssError::InvalidUtf8)?;
        let json = abyss_core::ui::sheet::outline_json(text);
        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_text(&json, out, capacity, out_written) }
    })
}

/// Writes into `out` why the `length` bytes of UTF-8 at `selector` are no selector bevy_flair reads -
/// nested in a rule where `nested` is one - or nothing where they are one: see
/// `abyss_core::ui::sheet::selector_problem`.
///
/// # Safety
///
/// As [`abyss_ui_sheet_outline`].
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_selector_problem(
    selector: *const u8,
    length: u32,
    nested: u32,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let bytes = unsafe { bytes_arg(selector, u64::from(length), "selector") }?;
        let selector = core::str::from_utf8(bytes).map_err(|_| AbyssError::InvalidUtf8)?;
        let problem = abyss_core::ui::sheet::selector_problem(selector, nested != 0);
        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_text(problem.as_deref().unwrap_or(""), out, capacity, out_written) }
    })
}

/// Writes into `out`, as JSON, every property a stylesheet's rule can set, with what each is and
/// what it starts as: see `abyss_core::ui::sheet::properties`.
///
/// # Safety
///
/// See [`abyss_world_create`]; as [`abyss_ui_sheet_outline`] for the buffer.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_sheet_properties(
    world: *mut AbyssWorldHandle,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let json = handle.world.ui_sheet_properties()?;
        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_text(&json, out, capacity, out_written) }
    })
}

/// Writes into `out`, as JSON, what the rule at `rule` among the rules of the sheet whose text is at
/// `text` sets: see `abyss_core::ui::sheet::values`.
///
/// # Safety
///
/// See [`abyss_world_create`]; as [`abyss_ui_sheet_outline`] for the text and the buffer.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_sheet_values(
    world: *mut AbyssWorldHandle,
    text: *const u8,
    length: u32,
    rule: u32,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let bytes = unsafe { bytes_arg(text, u64::from(length), "text") }?;
        let text = core::str::from_utf8(bytes).map_err(|_| AbyssError::InvalidUtf8)?;
        let json = handle.world.ui_sheet_values(text, rule as usize)?;
        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_text(&json, out, capacity, out_written) }
    })
}

/// Writes into `out` the text of the sheet at `text` with the edit the JSON at `edit` says done to
/// it, and one to `out_done`; or why it cannot be, and zero: see `abyss_core::ui::sheet::edit_in`.
///
/// # Safety
///
/// See [`abyss_world_create`]; as [`abyss_ui_sheet_outline`] for each text and the buffer; `out_done`
/// valid for writing a `u32`.
#[module("ui")]
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments, reason = "two texts in, a text and whether it is done out")]
pub unsafe extern "C" fn abyss_ui_sheet_edit(
    world: *mut AbyssWorldHandle,
    text: *const u8,
    length: u32,
    edit: *const u8,
    edit_length: u32,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
    out_done: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let bytes = unsafe { bytes_arg(text, u64::from(length), "text") }?;
        let text = core::str::from_utf8(bytes).map_err(|_| AbyssError::InvalidUtf8)?;
        // SAFETY: as above.
        let bytes = unsafe { bytes_arg(edit, u64::from(edit_length), "edit") }?;
        let edit = core::str::from_utf8(bytes).map_err(|_| AbyssError::InvalidUtf8)?;
        let (written, done) = match handle.world.ui_sheet_edit(text, edit)? {
            Ok(edited) => (edited, 1u32),
            Err(why) => (why, 0u32),
        };
        // SAFETY: forwarded to the caller's obligation on `out_done`.
        unsafe { write_out(out_done, done, "out_done") }?;
        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_text(&written, out, capacity, out_written) }
    })
}

/// Writes into `out` why the value at `value` is no value of the property named at `css` that
/// bevy_flair reads, or nothing where it is one: see `abyss_core::ui::sheet::value_problem`.
///
/// # Safety
///
/// See [`abyss_world_create`]; as [`abyss_ui_sheet_outline`] for each text and the buffer.
#[module("ui")]
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments, reason = "two texts in, one out")]
pub unsafe extern "C" fn abyss_ui_sheet_value_problem(
    world: *mut AbyssWorldHandle,
    css: *const u8,
    css_length: u32,
    value: *const u8,
    value_length: u32,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let bytes = unsafe { bytes_arg(css, u64::from(css_length), "css") }?;
        let css = core::str::from_utf8(bytes).map_err(|_| AbyssError::InvalidUtf8)?;
        // SAFETY: as above.
        let bytes = unsafe { bytes_arg(value, u64::from(value_length), "value") }?;
        let value = core::str::from_utf8(bytes).map_err(|_| AbyssError::InvalidUtf8)?;
        let problem = handle.world.ui_sheet_value_problem(css, value)?;
        // SAFETY: forwarded to the caller's obligations on the buffer and the out pointer.
        unsafe { write_text(problem.as_deref().unwrap_or(""), out, capacity, out_written) }
    })
}

/// Presses an element as a click on it would: for a test of a game's interface.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_simulate_click(world: *mut AbyssWorldHandle, entity: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.click_ui(entity)
    })
}

/// Gives an element the `length` bytes of UTF-8 at `text`, making it a text element where it was
/// none: bytes and a length rather than a string, so a caller formats into a buffer of its own and
/// makes no string to say it.
///
/// # Safety
///
/// See [`abyss_world_create`]; `text` must be null with `length` zero, or valid for reading
/// `length` bytes.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_set_text(
    world: *mut AbyssWorldHandle,
    entity: u64,
    text: *const u8,
    length: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let bytes = unsafe { bytes_arg(text, u64::from(length), "text") }?;
        let text = core::str::from_utf8(bytes).map_err(|_| AbyssError::InvalidUtf8)?;
        handle.world.set_ui_text(entity, text)
    })
}

/// Has an element draw the image `image` - one the game made or loaded, `0` for none - or the
/// rectangle `region` of it, left, top, right and bottom in its pixels, the whole of it where
/// `region` is null; see `abyss_core::ui::image::set_image`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `region` must be null or valid for reading four `f32`s.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_set_image(
    world: *mut AbyssWorldHandle,
    entity: u64,
    image: u64,
    region: *const [f32; 4],
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees `region` is null or valid for a read.
        let region = unsafe { region.as_ref() }.copied();

        handle.world.set_ui_image(entity, image, region)
    })
}

/// Puts an element at `(x, y)` from its parent's top-left, in its document's units; see
/// `abyss_core::ui::document::move_to`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_move(
    world: *mut AbyssWorldHandle,
    entity: u64,
    x: f32,
    y: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.move_ui(entity, x, y)
    })
}

/// Gives back to an element's stylesheets what the game's code set on it of what `fields` names -
/// each a clip's name of a number, as a tween names it, one to a line; see
/// `abyss_core::ui::style::clear`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `fields` must be a null-terminated UTF-8 string.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_clear_style(
    world: *mut AbyssWorldHandle,
    entity: u64,
    fields: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let fields = unsafe { text_arg(fields, "fields") }?;
        let fields: Vec<&str> = fields.split('\n').collect();
        handle.world.clear_ui_style(entity, &fields)
    })
}

/// Where the pointer is over the game's picture, in its documents' units, to `out_at`, and 1 to
/// `out_on` where it is over it, 0 where it is not; see `abyss_core::ui::pointer::position`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_at` must be valid for writing two `f32`s, and `out_on` a `u32`.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_pointer(
    world: *mut AbyssWorldHandle,
    out_at: *mut [f32; 2],
    out_on: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let at = handle.world.ui_pointer()?;
        // SAFETY: the caller guarantees both are valid for a write.
        unsafe {
            write_out(out_at, at.map_or([0.0; 2], |at| [at.x, at.y]), "out_at")?;
            write_out(out_on, u32::from(at.is_some()), "out_on")
        }
    })
}

/// Shows the document of identity `document` - its file's first eight bytes and its last - on an
/// entity of its own, modal where `modal` is not 0, and writes the entity to `out_owner`; despawning
/// it takes the document away. See `abyss_core::ui::document::open`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_owner` must be valid for writing a `u64`.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_open(
    world: *mut AbyssWorldHandle,
    first: u64,
    last: u64,
    modal: u32,
    sort_order: i32,
    out_owner: *mut u64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let owner = handle.world.open_ui([first, last], modal != 0, sort_order)?;
        // SAFETY: the caller guarantees `out_owner` is valid for a write.
        unsafe { write_out(out_owner, owner, "out_owner") }
    })
}

/// Shows the game as `settings` say from the next frame: the main window's mode and whether it
/// waits for the display, and the most frames a second it draws; see `abyss_core::display::apply`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `settings` must be valid for reading an
/// `abyss_core::display::DisplaySettings`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_display_apply(
    world: *mut AbyssWorldHandle,
    settings: *const abyss_core::display::DisplaySettings,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees `settings` is valid for a read.
        let settings = unsafe { settings.as_ref() }.ok_or(AbyssError::NullArgument("settings"))?;
        handle.world.apply_display(settings)
    })
}

/// How the game is shown now, to `out_settings`; see `abyss_core::display::settings_of`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_settings` must be valid for writing an
/// `abyss_core::display::DisplaySettings`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_display(
    world: *mut AbyssWorldHandle,
    out_settings: *mut abyss_core::display::DisplaySettings,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let settings = handle.world.display()?;
        // SAFETY: the caller guarantees `out_settings` is valid for a write.
        unsafe { write_out(out_settings, settings, "out_settings") }
    })
}

/// How many frames a second are drawn, as last counted, to `out_rate`; see
/// `abyss_core::display::frame_rate`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_rate` must be valid for writing an `f32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_display_frame_rate(
    world: *mut AbyssWorldHandle,
    out_rate: *mut f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let rate = handle.world.frame_rate()?;
        // SAFETY: the caller guarantees `out_rate` is valid for a write.
        unsafe { write_out(out_rate, rate, "out_rate") }
    })
}

/// The part of the screen the device itself leaves, as how far in from each edge it starts, in
/// logical pixels, to `out_safe`: an iPhone's notch, rounded corners and home bar outside it, none
/// of the game's own views over it; none on a desktop. See
/// `abyss_core::display::device_safe_area`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_safe` must be valid for writing a `SafeArea`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_display_device_safe_area(
    world: *mut AbyssWorldHandle,
    out_safe: *mut abyss_core::display::SafeArea,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let safe = handle.world.device_safe_area()?;
        // SAFETY: the caller guarantees `out_safe` is valid for a write.
        unsafe { write_out(out_safe, safe, "out_safe") }
    })
}

/// Tells what a view of the game's own over the screen, called by the UTF-8 name at `by`, covers of
/// it: how far in from each edge it reaches, in logical pixels, the device's safe area beside it
/// included; all none once it covers nothing. See `abyss_core::display::set_covered`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `by` must be valid for reading `by_len` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_display_set_covered(
    world: *mut AbyssWorldHandle,
    by: *const u8,
    by_len: u32,
    top: f32,
    right: f32,
    bottom: f32,
    left: f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: the caller guarantees `by` is valid for `by_len` reads.
        let by = unsafe { slice_from(by, by_len, "by") }?;
        let by = core::str::from_utf8(by).map_err(|_| AbyssError::InvalidUtf8)?;
        let covered = abyss_core::display::SafeArea { top, right, bottom, left };
        handle.world.set_covered(by, covered)
    })
}

/// The part of the screen nothing covers, as how far in from each edge it starts, in logical pixels,
/// to `out_safe`: an iPhone's notch, rounded corners and home bar outside it, and what the game's
/// own views over it cover, as a banner ad; none on a desktop. See
/// `abyss_core::display::safe_area`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_safe` must be valid for writing a `SafeArea`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_display_safe_area(
    world: *mut AbyssWorldHandle,
    out_safe: *mut abyss_core::display::SafeArea,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let safe = handle.world.safe_area()?;
        // SAFETY: the caller guarantees `out_safe` is valid for a write.
        unsafe { write_out(out_safe, safe, "out_safe") }
    })
}

/// How far up from the bottom of the screen a phone's on-screen keyboard reaches, in logical
/// pixels, to `out_bottom`: none while none is shown, and on a desktop. See
/// `abyss_core::ui::keyboard::ScreenKeyboard`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_bottom` must be valid for writing an `f32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_display_keyboard(
    world: *mut AbyssWorldHandle,
    out_bottom: *mut f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let bottom = handle.world.screen_keyboard()?;
        // SAFETY: the caller guarantees `out_bottom` is valid for a write.
        unsafe { write_out(out_bottom, bottom, "out_bottom") }
    })
}

/// The text or number field being typed into, for a keyboard the engine does not show itself:
/// the field's bits to `out_field`, zero where none has focus and in a game built without the
/// interface, so the rest is left as it was; the keys it takes to `out_keys`, as
/// `abyss_core::ui::entry::Keys` numbers them; how many times a keyboard was asked for to
/// `out_asked`; and its left, top, width and height to `out_rect`. Not of the interface's module,
/// so a game that asks it is not built with the interface for it. See
/// `abyss_core::ui::keyboard::typing`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_field`, `out_keys` and `out_asked` must be valid for writing a
/// `u64`, a `u32` and a `u32`, and `out_rect` for writing four `f32`s.
#[unsafe(no_mangle)]
#[leaf]
pub unsafe extern "C" fn abyss_ui_typing(
    world: *mut AbyssWorldHandle,
    out_field: *mut u64,
    out_keys: *mut u32,
    out_asked: *mut u32,
    out_rect: *mut f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let typing = handle.world.ui_typing()?;
        let field = typing.map_or(0, |typing| typing.field.to_bits());
        // SAFETY: the caller guarantees `out_field` is valid for a write.
        unsafe { write_out(out_field, field, "out_field") }?;
        let Some(typing) = typing else {
            return Ok(());
        };
        // SAFETY: the caller guarantees each out pointer is valid for its writes.
        unsafe {
            write_out(out_keys, typing.keys as u32, "out_keys")?;
            write_out(out_asked, typing.asked, "out_asked")?;
            for (at, side) in typing.rect.into_iter().enumerate() {
                write_out(out_rect.wrapping_add(at), side, "out_rect")?;
            }
        }
        Ok(())
    })
}

/// The refresh rates the game's display shows, in hertz, highest first: as many as `capacity` to
/// `out_rates`, how many there are to `out_count`, which may be more, and the one it shows now to
/// `out_now`, 0 where it is not known. See `abyss_core::display::refresh_rates`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_rates` must be null or valid for writing `capacity` `f32`s,
/// and `out_count` and `out_now` valid for writing a `u32` and an `f32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_display_refresh_rates(
    world: *mut AbyssWorldHandle,
    out_rates: *mut f32,
    capacity: u32,
    out_count: *mut u32,
    out_now: *mut f32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let shown = handle.world.refresh_rates()?;
        if !out_rates.is_null() {
            for (at, rate) in shown.rates.iter().take(capacity as usize).enumerate() {
                // SAFETY: the caller guarantees `out_rates` is valid for `capacity` writes, and
                // `at` is below it.
                unsafe { out_rates.add(at).write(*rate) };
            }
        }
        // SAFETY: the caller guarantees `out_count` is valid for a write.
        unsafe { write_out(out_count, shown.rates.len() as u32, "out_count") }?;
        // SAFETY: the caller guarantees `out_now` is valid for a write.
        unsafe { write_out(out_now, shown.now, "out_now") }
    })
}

/// The ways the game's screen can be shown, up to `capacity` of them to `out_modes`, and how many
/// there are to `out_count`; see `abyss_core::display::screen_modes`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_modes` must be null or valid for writing `capacity`
/// `abyss_core::display::ScreenMode`s, and `out_count` valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_display_screen_modes(
    world: *mut AbyssWorldHandle,
    out_modes: *mut abyss_core::display::ScreenMode,
    capacity: u32,
    out_count: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let modes = handle.world.screen_modes()?;
        if !out_modes.is_null() {
            for (at, mode) in modes.iter().take(capacity as usize).enumerate() {
                // SAFETY: the caller guarantees `out_modes` is valid for `capacity` writes, and
                // `at` is below it.
                unsafe { out_modes.add(at).write(*mode) };
            }
        }
        // SAFETY: the caller guarantees `out_count` is valid for a write.
        unsafe { write_out(out_count, modes.len() as u32, "out_count") }
    })
}

/// Writes the screens the game can be shown on to `out_screens`, as many as fit in `capacity`, and
/// how many there are to `out_count`; their names one after another to `out_names`, where all fit
/// in `names_capacity` bytes, and how many bytes they are to `out_names_length`; and the place of
/// the one the game is on now to `out_now`, -1 for none. Two calls: one with null buffers for the
/// counts, one with buffers. See `abyss_core::display::screens`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_screens` must be null or valid for writing `capacity`
/// `abyss_core::display::ScreenRow`s, `out_names` null or valid for writing `names_capacity`
/// bytes, and the other three valid for a write each.
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments)]
pub unsafe extern "C" fn abyss_display_screens(
    world: *mut AbyssWorldHandle,
    out_screens: *mut abyss_core::display::ScreenRow,
    capacity: u32,
    out_count: *mut u32,
    out_names: *mut u8,
    names_capacity: u32,
    out_names_length: *mut u32,
    out_now: *mut i32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let (screens, now) = handle.world.screens()?;
        if !out_screens.is_null() {
            for (at, screen) in screens.iter().take(capacity as usize).enumerate() {
                // SAFETY: the caller guarantees `out_screens` is valid for `capacity` writes, and
                // `at` is below it.
                unsafe { out_screens.add(at).write(screen.row) };
            }
        }
        let names: Vec<u8> = screens.iter().flat_map(|screen| screen.name.bytes()).collect();
        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe { write_bytes(&names, out_names, names_capacity, out_names_length) }?;
        let now = now.map_or(-1, |at| at as i32);
        // SAFETY: the caller guarantees `out_now` is valid for a write.
        unsafe { write_out(out_now, now, "out_now") }?;
        // SAFETY: the caller guarantees `out_count` is valid for a write.
        unsafe { write_out(out_count, screens.len() as u32, "out_count") }
    })
}

/// Adds (`change` 1), takes away (2) or toggles (3) the class of the `length` bytes of UTF-8 at
/// `name` on an element, or asks after it (0), and writes to `out_has` whether the element has it
/// after: bytes and a length, so a caller keeps a class's name as bytes and makes no string to say
/// it. See `abyss_core::ui::style::change_class`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` must be valid for reading `length` bytes, and `out_has`
/// valid for writing a `u32`.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_class(
    world: *mut AbyssWorldHandle,
    entity: u64,
    name: *const u8,
    length: u32,
    change: u32,
    out_has: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let bytes = unsafe { bytes_arg(name, u64::from(length), "name") }?;
        let name = core::str::from_utf8(bytes).map_err(|_| AbyssError::InvalidUtf8)?;
        let change = abyss_core::ui::style::ClassChange::from_u32(change).ok_or_else(|| {
            AbyssError::InvalidUiClass(format!("no change to a class is numbered {change}"))
        })?;
        let has = handle.world.change_ui_class(entity, name, change)?;
        // SAFETY: forwarded to the caller's obligation on `out_has`.
        unsafe { write_out(out_has, u32::from(has), "out_has") }
    })
}

/// Writes to `out_value` the value an element holds - a toggle's, one or zero, a slider's, a
/// dropdown's picked option's place, a number field's number - and to `out_kind` what holds it:
/// zero none, one a toggle, two a slider, three a dropdown, four a number field. See
/// `abyss_core::ui::controls::value_of`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_value` and `out_kind` must be valid for writing.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_value(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_value: *mut f64,
    out_kind: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let (kind, value) = handle.world.ui_value(entity)?;
        // SAFETY: forwarded to the caller's obligation on `out_value`.
        unsafe { write_out(out_value, value, "out_value") }?;
        // SAFETY: forwarded to the caller's obligation on `out_kind`.
        unsafe { write_out(out_kind, kind as u32, "out_kind") }
    })
}

/// Sets the value an element holds: a toggle on for anything but zero, a slider to `value` kept
/// in its range, a number field to it kept as the field keeps one; its class is not told. See `abyss_core::ui::controls::set_value`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_set_value(
    world: *mut AbyssWorldHandle,
    entity: u64,
    value: f64,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.set_ui_value(entity, value)
    })
}

/// Writes to `out_revealed` whether an element's typewriter has shown its last letter: one if it
/// has, or it has no typewriter, zero if not. See `abyss_core::ui::text_effects::revealed`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_revealed` must be valid for writing.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_text_revealed(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_revealed: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let revealed = handle.world.ui_text_revealed(entity)?;
        // SAFETY: forwarded to the caller's obligation on `out_revealed`.
        unsafe { write_out(out_revealed, u32::from(revealed), "out_revealed") }
    })
}

/// Shows all of an element's text at once where its typewriter is revealing it; it says it is
/// revealed as it is next drawn. See `abyss_core::ui::text_effects::reveal_all`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_reveal_text(world: *mut AbyssWorldHandle, entity: u64) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.reveal_ui_text(entity)
    })
}

/// Writes to `out_password` whether a text field shows a bullet for each character: one if it
/// does, zero if not. See `abyss_core::ui::controls::password_of`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_password` must be valid for writing.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_password(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_password: *mut u8,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let password = handle.world.ui_password(entity)?;
        // SAFETY: forwarded to the caller's obligation on `out_password`.
        unsafe { write_out(out_password, u8::from(password), "out_password") }
    })
}

/// Has a text field show a bullet for each character where `password` is not zero, or its text
/// again; its class is not told. See `abyss_core::ui::controls::set_password`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_set_password(
    world: *mut AbyssWorldHandle,
    entity: u64,
    password: u8,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.set_ui_password(entity, password != 0)
    })
}

/// What ends each of a dropdown's options' words as they cross, one string: the record separator,
/// which no word a player reads holds. Ended rather than apart, so one option with no words is not
/// none.
#[cfg(feature = "ui")]
const OPTION_SEPARATOR: char = '\u{1e}';

/// Writes to `out` the words of each of a dropdown's options, in order, each ended by U+001E, as UTF-8,
/// where `capacity` bytes hold them, and to `out_written` how many bytes they are, so a caller
/// with too few asks again. See `abyss_core::ui::dropdown::options`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes, and
/// `out_written` valid for writing.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_dropdown_options(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let words = handle.world.ui_dropdown_options(entity)?;
        let mut joined = String::new();
        for word in &words {
            joined.push_str(word);
            joined.push(OPTION_SEPARATOR);
        }
        // SAFETY: forwarded to the caller's obligations on `out` and `out_written`.
        unsafe { write_bytes(joined.as_bytes(), out.cast::<u8>(), capacity, out_written) }
    })
}

/// Gives a dropdown the options whose words are the `length` bytes of UTF-8 at `words`, each ended
/// by U+001E; none for no bytes. See `abyss_core::ui::dropdown::set_options`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `words` must be valid for reading `length` bytes.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_dropdown_set_options(
    world: *mut AbyssWorldHandle,
    entity: u64,
    words: *const u8,
    length: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let bytes = unsafe { bytes_arg(words, u64::from(length), "words") }?;
        let text = core::str::from_utf8(bytes).map_err(|_| AbyssError::InvalidUtf8)?;
        let words: Vec<&str> = text.split_terminator(OPTION_SEPARATOR).collect();
        handle.world.set_ui_dropdown_options(entity, &words)
    })
}

/// Opens a dropdown's list for `open` not zero, or closes it; and writes to `out_open`, where it is
/// not null, whether it is open after. With `open` above one it is only asked. See
/// `abyss_core::ui::dropdown::open`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_open` must be null or valid for writing.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_dropdown_open(
    world: *mut AbyssWorldHandle,
    entity: u64,
    open: u32,
    out_open: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        if open <= 1 {
            handle.world.open_ui_dropdown(entity, open == 1)?;
        }
        let now = handle.world.ui_dropdown_is_open(entity)?;
        if out_open.is_null() {
            return Ok(());
        }
        // SAFETY: forwarded to the caller's obligation on `out_open`.
        unsafe { write_out(out_open, u32::from(now), "out_open") }
    })
}

/// Mirrors a node the game spawned, and what is under it, while the game is shown right to left, for
/// `mirrored` not zero; or no longer, for zero. See `abyss_core::ui::mirror`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_mirror(
    world: *mut AbyssWorldHandle,
    entity: u64,
    mirrored: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.set_ui_mirror(entity, mirrored != 0)
    })
}

/// Says the game is on a touch screen for `touch` one, or not for zero, over what its platform says;
/// and writes to `out_touch`, where it is not null, whether it is taken to be after. With `touch`
/// above one it is only asked. See `abyss_core::ui::UiTouch`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_touch` must be null or valid for writing.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_touch(
    world: *mut AbyssWorldHandle,
    touch: u32,
    out_touch: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        if touch <= 1 {
            handle.world.set_ui_touch(touch == 1)?;
        }
        let now = handle.world.ui_touch()?;
        if out_touch.is_null() {
            return Ok(());
        }
        // SAFETY: forwarded to the caller's obligation on `out_touch`.
        unsafe { write_out(out_touch, u32::from(now), "out_touch") }
    })
}

/// Gives the project's interface a theme, the stylesheet every document is styled by beneath its
/// own: the file the `length` bytes of JSON at `json` name, `{"css":"ui/theme.css","guid":"..."}`,
/// or none for `null`. See `abyss_core::ui::style`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `json` must be valid for reading `length` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_set_theme(
    world: *mut AbyssWorldHandle,
    json: *const u8,
    length: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let bytes = unsafe { bytes_arg(json, u64::from(length), "json") }?;
        let json = core::str::from_utf8(bytes).map_err(|_| AbyssError::InvalidUtf8)?;
        handle.world.set_ui_theme(json)
    })
}

/// Reads the stylesheet at the path of the `length` bytes of UTF-8 at `path`, under the asset root,
/// again, and restyles each document it styles once it is read: what the editor asks as a sheet is
/// saved.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be valid for reading `length` bytes.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_reload_style_sheet(
    world: *mut AbyssWorldHandle,
    path: *const u8,
    length: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let bytes = unsafe { bytes_arg(path, u64::from(length), "path") }?;
        let path = core::str::from_utf8(bytes).map_err(|_| AbyssError::InvalidUtf8)?;
        handle.world.reload_style_sheet(path)
    })
}

/// Lays a game's interface out for a screen `width` by `height` pixels big, scaled with the screen
/// it is drawn to from there - matching its width at `match_height` zero, its height at one -
/// or, with `on` zero, not scaled at all; see `abyss_core::ui::UiReference`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_set_reference(
    world: *mut AbyssWorldHandle,
    width: f32,
    height: f32,
    match_height: f32,
    on: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.set_ui_reference(abyss_core::ui::UiReference::new(
            width,
            height,
            match_height,
            on != 0,
        ))
    })
}

/// Whether glass whose backdrop filter shows everything behind it shows the interface under it,
/// `shows` not zero, or the scene alone; see `abyss_core::ui::BackdropSettings`.
///
/// # Safety
///
/// See [`abyss_world_create`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_set_glass(world: *mut AbyssWorldHandle, shows: u32) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        handle.world.set_ui_glass_shows_interface(shows != 0)
    })
}

/// Makes the font a bitmap font's importer describes - `spec`, an
/// `abyss_core::asset::image_font::ImageFontSpec` as JSON, its pages by their paths - and writes
/// it to the file `out`, as an OpenType font. Takes no world, so it may be called from any thread.
/// See `abyss_core::asset::image_font::build`.
///
/// # Safety
///
/// `spec` and `out` must be null-terminated UTF-8 strings.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_image_font_build(spec: *const c_char, out: *const c_char) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let spec = unsafe { text_arg(spec, "spec") }?;
        // SAFETY: as above.
        let out = unsafe { text_arg(out, "out") }?;
        let bytes = abyss_core::asset::image_font::build_json(spec)?;
        let out = std::path::Path::new(out);
        if let Some(folder) = out.parent() {
            std::fs::create_dir_all(folder).map_err(|error| {
                AbyssError::InvalidFont(format!("{} cannot be made: {error}", folder.display()))
            })?;
        }
        std::fs::write(out, bytes).map_err(|error| {
            AbyssError::InvalidFont(format!("{} cannot be written: {error}", out.display()))
        })
    })
}

/// Says the font imported from the project's file `path` - a path as the engine names one - is
/// kept at `kept`, so a sheet naming the file reads it, and has it read again where it has been
/// read. See `abyss_core::ui::imported_fonts::imported`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` and `kept` must be null-terminated UTF-8 strings.
#[editor_only]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_font_imported(
    world: *mut AbyssWorldHandle,
    path: *const c_char,
    kept: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        // SAFETY: as above.
        let kept = unsafe { text_arg(kept, "kept") }?;
        abyss_core::ui::imported_fonts::imported(
            handle.world.bevy_world_mut(),
            path,
            std::path::PathBuf::from(kept),
        );
        Ok(())
    })
}

/// Has an element's text drawn in the font at `path`, a path as the engine names one: a font file's,
/// or one an importer made of a file. See `abyss_core::ui::font::set_font`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `path` must be a null-terminated UTF-8 string.
#[module("ui")]
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_ui_set_font(
    world: *mut AbyssWorldHandle,
    entity: u64,
    path: *const c_char,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: as above.
        let path = unsafe { text_arg(path, "path") }?;
        handle.world.set_ui_font(entity, path)
    })
}
