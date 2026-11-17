//! Inspection: what an entity's components hold, read and written field by field.

use super::*;

// ---------------------------------------------------------------------------------------------
// Inspection
// ---------------------------------------------------------------------------------------------

/// Fills `out_ids` with a page of the world's entities, skipping the first `skip`.
///
/// `out_total` receives how many there are altogether, so a caller can page without asking twice.
///
/// **This walks and sorts every entity in the world.** An editor listing a world is inherently
/// doing that; what it must not do is call this every frame on a large one. See
/// `abyss_core::inspect` for why there is no cheaper answer.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_ids` must be null or valid for writing `capacity`
/// `EntityRow`s, and both out counts valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_world_entities(
    world: *mut AbyssWorldHandle,
    skip: u32,
    out_ids: *mut abyss_core::inspect::EntityRow,
    capacity: u32,
    out_written: *mut u32,
    out_total: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let mut empty: [abyss_core::inspect::EntityRow; 0] = [];
        // SAFETY: forwarded to the caller's obligation on `out_ids`. A null buffer takes the
        // borrowed-empty path, which is how a caller asks only for the total.
        let buffer: &mut [abyss_core::inspect::EntityRow] = if out_ids.is_null() || capacity == 0 {
            &mut empty
        } else {
            unsafe { slice::from_raw_parts_mut(out_ids, capacity as usize) }
        };

        let (written, total) = handle.world.entities(skip, buffer);

        // SAFETY: forwarded to the caller's obligations on the out counts.
        unsafe {
            write_out(out_written, written, "out_written")?;
            write_out(out_total, total, "out_total")
        }
    })
}

/// Fills `out_ids` with the component ids an entity carries.
///
/// # Safety
///
/// See [`abyss_world_entities`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_components(
    world: *mut AbyssWorldHandle,
    entity: u64,
    out_ids: *mut u32,
    capacity: u32,
    out_written: *mut u32,
    out_total: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let components = handle.world.components_of(entity)?;

        let written = (components.len() as u32).min(capacity);
        if !out_ids.is_null() {
            for (i, component) in components.iter().take(written as usize).enumerate() {
                // SAFETY: `i < written <= capacity`, and the caller guarantees `out_ids` is valid
                // for that many `u32`s.
                unsafe { out_ids.add(i).write(*component) };
            }
        }

        // SAFETY: forwarded to the caller's obligations on the out counts.
        unsafe {
            write_out(out_written, if out_ids.is_null() { 0 } else { written }, "out_written")?;
            write_out(out_total, components.len() as u32, "out_total")
        }
    })
}

/// Fills `out_ids` with the components Bevy puts on an entity along with this one — what it
/// requires, and what that requires. See `abyss_core::world::AbyssWorld::required_components`.
///
/// The same shape as [`abyss_entity_components`]: `out_total` always says how many there are.
///
/// # Safety
///
/// See [`abyss_world_entities`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_component_requires(
    world: *mut AbyssWorldHandle,
    component: u32,
    out_ids: *mut u32,
    capacity: u32,
    out_written: *mut u32,
    out_total: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let required = handle.world.required_components(component)?;

        let written = (required.len() as u32).min(capacity);
        if !out_ids.is_null() {
            for (i, id) in required.iter().take(written as usize).enumerate() {
                // SAFETY: `i < written <= capacity`, and the caller guarantees `out_ids` is valid
                // for that many `u32`s.
                unsafe { out_ids.add(i).write(*id) };
            }
        }

        // SAFETY: forwarded to the caller's obligations on the out counts.
        unsafe {
            write_out(out_written, if out_ids.is_null() { 0 } else { written }, "out_written")?;
            write_out(out_total, required.len() as u32, "out_total")
        }
    })
}

/// Writes to `out_given` what a load would give each of `asked` by itself, were the entity built
/// from `roots` the way a load builds it: what a scene need not write down. See
/// `abyss_core::implied`.
///
/// For each of `asked`, in order: one byte saying whether the load brings the component at all,
/// then one for each field of its table ([`abyss_component_fields`], in its order) and one for each
/// enum it holds ([`abyss_component_choices`], in its order) — 1 where the entity holds what the
/// load gives it, 0 otherwise. `out_total` says how many bytes that is, and at most `capacity` are
/// written: the caller, which knows both lists, sizes the buffer exactly and checks the total.
///
/// Into `out_differences`, as JSON: an array with an object for each of `asked`, from the path of
/// each enum that differs to what a scene writes of it, its variant with only the fields the load
/// does not give (`abyss_core::choice::difference`) — `[{"":{"Perspective":{"fov":0.5}}}]`.
/// An enum not in it is written whole. Written as [`abyss_component_choices`] writes, if it fits
/// in `differences_capacity`, and the bytes it needs always go to `out_differences_written`; a
/// caller whose buffer was too small asks again.
///
/// Structural: an entity is spawned and taken away to ask, so every chunk pointer is stale after.
///
/// # Safety
///
/// See [`abyss_world_create`]; `roots` and `asked` must be valid for reading their counts of
/// `u32`s, `out_given` for writing `capacity` bytes, `out_total` for one `u32`,
/// `out_differences` null or valid for writing `differences_capacity` bytes, and
/// `out_differences_written` valid for writing a `u32`.
#[unsafe(no_mangle)]
#[allow(clippy::too_many_arguments, reason = "an entity, two lists and two answers")]
pub unsafe extern "C" fn abyss_entity_given(
    world: *mut AbyssWorldHandle,
    entity: u64,
    roots: *const u32,
    root_count: u32,
    asked: *const u32,
    asked_count: u32,
    out_given: *mut u8,
    capacity: u32,
    out_total: *mut u32,
    out_differences: *mut c_char,
    differences_capacity: u32,
    out_differences_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        // SAFETY: forwarded to the caller's obligations on the two lists.
        let roots = unsafe { slice_from(roots, root_count, "roots") }?;
        // SAFETY: as above.
        let asked = unsafe { slice_from(asked, asked_count, "asked") }?;

        let answer = handle.world.given(entity, roots, asked)?;

        let bytes = answer
            .iter()
            .flat_map(|given| {
                core::iter::once(given.brought)
                    .chain(given.fields.iter().copied())
                    .chain(given.choices.iter().copied())
            })
            .map(u8::from)
            .collect::<Vec<_>>();

        if !bytes.is_empty() && capacity > 0 {
            if out_given.is_null() {
                return Err(AbyssError::NullArgument("out_given"));
            }

            for (i, byte) in bytes.iter().take(capacity as usize).enumerate() {
                // SAFETY: `i < capacity`, and the caller guarantees `out_given` is valid for that
                // many bytes.
                unsafe { out_given.add(i).write(*byte) };
            }
        }

        let mut differences = String::from("[");
        for (at, given) in answer.iter().enumerate() {
            if at > 0 {
                differences.push(',');
            }
            differences.push_str(&abyss_core::choice::values_json(&given.differences));
        }
        differences.push(']');

        // SAFETY: forwarded to the caller's obligations on the out pointers and the buffer.
        unsafe {
            write_out(out_total, bytes.len() as u32, "out_total")?;
            write_text(&differences, out_differences, differences_capacity, out_differences_written)
        }
    })
}

/// Writes into `out_bytes` what a new value of a component made from bytes starts as: its own
/// default where the engine declares it with one — a transform is the identity — and zero where it
/// was declared from C#. What a scene load spawns it with before writing what the file says. See
/// `AbyssWorld::start_value`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_bytes` must be valid for writing `capacity` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_component_start(
    world: *mut AbyssWorldHandle,
    component: u32,
    out_bytes: *mut u8,
    capacity: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        if out_bytes.is_null() {
            return Err(AbyssError::NullArgument("out_bytes"));
        }

        // SAFETY: forwarded to the caller's obligation on `out_bytes`.
        let buffer = unsafe { slice::from_raw_parts_mut(out_bytes, capacity as usize) };
        handle.world.start_value(component, buffer)
    })
}

/// Says what a new value of a component declared from C# starts as: `len` bytes at `start`, one
/// value, which its constructor made from its field initializers. Add Component, a scene load and
/// a spawn give it from then on. See `AbyssWorld::set_component_start`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `start` must be valid for reading `len` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_component_set_start(
    world: *mut AbyssWorldHandle,
    component: u32,
    start: *const u8,
    len: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        if start.is_null() {
            return Err(AbyssError::NullArgument("start"));
        }

        // SAFETY: forwarded to the caller's obligation on `start`.
        let bytes = unsafe { slice::from_raw_parts(start, len as usize) };
        handle.world.set_component_start(component, bytes)
    })
}

/// Fills `out_ids` with the component ids every entity in one archetype carries.
///
/// The archetype is the number an `EntityRow` carries. **The answer never changes for as long as
/// the world lives** — upstream never removes an archetype and never changes what one holds — so
/// a caller asks once per archetype and keeps it. See `abyss_core::inspect::archetype_components`
/// for the upstream lines that promise both.
///
/// # Safety
///
/// See [`abyss_world_entities`].
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_archetype_components(
    world: *mut AbyssWorldHandle,
    archetype: u32,
    out_ids: *mut u32,
    capacity: u32,
    out_written: *mut u32,
    out_total: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let components = handle.world.archetype_components(archetype)?;

        let written = (components.len() as u32).min(capacity);
        if !out_ids.is_null() {
            for (i, component) in components.iter().take(written as usize).enumerate() {
                // SAFETY: `i < written <= capacity`, and the caller guarantees `out_ids` is valid
                // for that many `u32`s.
                unsafe { out_ids.add(i).write(*component) };
            }
        }

        // SAFETY: forwarded to the caller's obligations on the out counts.
        unsafe {
            write_out(out_written, if out_ids.is_null() { 0 } else { written }, "out_written")?;
            write_out(out_total, components.len() as u32, "out_total")
        }
    })
}

/// Writes the id of the component registered under `name`, and zero to `out_found` if none is.
///
/// **The lookup a file needs.** Everything inside the process holds a component id; a name is what
/// survives being written down, and the id a name had in the world that wrote it means nothing in
/// the world reading it. Engine components are searched before declared ones.
///
/// A name nothing registered is not an error — a scene may well name a component this game does
/// not have, and that is something to report rather than to fail on.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` must be a null-terminated UTF-8 string and both out pointers
/// valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_component_by_name(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
    out_component: *mut u32,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        if name.is_null() {
            return Err(AbyssError::NullArgument("name"));
        }
        // SAFETY: the caller guarantees `name` is a live, null-terminated string.
        let name = unsafe { CStr::from_ptr(name) }.to_str().map_err(|_| AbyssError::InvalidUtf8)?;

        let found = handle.world.component_by_name(name);

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_component, found.unwrap_or_default(), "out_component")?;
            write_out(out_found, u32::from(found.is_some()), "out_found")
        }
    })
}

/// Fills `out_ids` with every component of a Rust type that says it was called `name` before —
/// `#[reflect(@FormerlySerializedAs("Orbit"))]` on the type — in the order of their type paths.
///
/// What a scene asks once nothing answers to a name it holds; see
/// `abyss_core::hint::formerly_named`. None is not an error, for the reason a name nothing has is
/// not one to [`abyss_component_by_name`]. Reports how many were written and how many there are,
/// so a caller may ask with a null buffer first.
///
/// # Safety
///
/// See [`abyss_world_create`]; `name` must be a null-terminated UTF-8 string, `out_ids` null or
/// valid for writing `capacity` `u32`s, and both counts valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_component_formerly_named(
    world: *mut AbyssWorldHandle,
    name: *const c_char,
    out_ids: *mut u32,
    capacity: u32,
    out_written: *mut u32,
    out_total: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        if name.is_null() {
            return Err(AbyssError::NullArgument("name"));
        }
        // SAFETY: the caller guarantees `name` is a live, null-terminated string.
        let name = unsafe { CStr::from_ptr(name) }.to_str().map_err(|_| AbyssError::InvalidUtf8)?;

        let components = handle.world.components_formerly_named(name);

        let written = (components.len() as u32).min(capacity);
        if !out_ids.is_null() {
            for (i, component) in components.iter().take(written as usize).enumerate() {
                // SAFETY: `i < written <= capacity`, and the caller guarantees `out_ids` is valid
                // for that many `u32`s.
                unsafe { out_ids.add(i).write(*component) };
            }
        }

        // SAFETY: forwarded to the caller's obligations on the out counts.
        unsafe {
            write_out(out_written, if out_ids.is_null() { 0 } else { written }, "out_written")?;
            write_out(out_total, components.len() as u32, "out_total")
        }
    })
}

/// Writes what a component is called into `out`, as UTF-8 with a trailing NUL.
///
/// Reports the number of bytes it wanted through `out_written`, including the NUL, so a caller may
/// ask with a null buffer first. Empty when the id names nothing.
///
/// The name is Bevy's short form — `Transform`, not
/// `bevy_transform::components::transform::Transform` — and it is **only meaningful because
/// `bevy_ecs`'s `debug` feature is on**; without it upstream reports a placeholder for every
/// component. See `abyss_core::inspect`.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out` must be null or valid for writing `capacity` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_component_name(
    world: *mut AbyssWorldHandle,
    component: u32,
    out: *mut c_char,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        let name = handle.world.component_name(component).unwrap_or_default();
        let bytes = name.as_bytes();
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
    })
}

/// Reports a component's size in bytes, and whether the id names anything at all.
///
/// # Safety
///
/// See [`abyss_world_create`]; both out pointers must be valid for writing a `u32`.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_component_size(
    world: *mut AbyssWorldHandle,
    component: u32,
    out_size: *mut u32,
    out_found: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;
        let size = handle.world.component_size(component);

        // SAFETY: forwarded to the caller's obligations on the out pointers.
        unsafe {
            write_out(out_size, size.unwrap_or(0), "out_size")?;
            write_out(out_found, u32::from(size.is_some()), "out_found")
        }
    })
}

/// Fills `out_fields` with a component's field table, found by id.
///
/// Whoever declared it: the engine, a C# registration, or — recovered through Bevy's type registry
/// the first time anybody asks — Bevy itself or a plugin. `out_total` is zero for a component with
/// nothing describable in it, a Rust enum say, which is a fact to report rather than an error.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_fields` must be null or valid for writing `capacity`
/// [`AbyssFieldDescriptor`]s.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_component_fields(
    world: *mut AbyssWorldHandle,
    component: u32,
    out_fields: *mut AbyssFieldDescriptor,
    capacity: u32,
    out_written: *mut u32,
    out_total: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        // Whoever declared it: an engine component's table came from the Rust compiler, a declared
        // one's from the managed compiler, and from here they are the same answer.
        let fields = handle.world.component_fields(component).unwrap_or(&[]);
        let written = (fields.len() as u32).min(capacity);

        if !out_fields.is_null() {
            for (i, field) in fields.iter().take(written as usize).enumerate() {
                // SAFETY: `i < written <= capacity`, and the caller guarantees `out_fields` is
                // valid for that many descriptors.
                unsafe {
                    out_fields.add(i).write(AbyssFieldDescriptor {
                        name: field.name.as_ptr(),
                        offset: field.offset,
                        kind: field.kind as u32,
                        count: field.count,
                    });
                }
            }
        }

        // SAFETY: forwarded to the caller's obligations on the out counts.
        unsafe {
            write_out(out_written, if out_fields.is_null() { 0 } else { written }, "out_written")?;
            write_out(out_total, fields.len() as u32, "out_total")
        }
    })
}

/// Copies one entity's component into `out_bytes`.
///
/// Safe for any component: what crosses is bytes, and nothing on either side turns them back into
/// a value. What a caller may *interpret* is whatever [`abyss_component_fields`] described.
///
/// # Safety
///
/// See [`abyss_world_create`]; `out_bytes` must be valid for writing `capacity` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_component_read(
    world: *mut AbyssWorldHandle,
    entity: u64,
    component: u32,
    out_bytes: *mut u8,
    capacity: u32,
    out_written: *mut u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        if out_bytes.is_null() {
            return Err(AbyssError::NullArgument("out_bytes"));
        }

        // SAFETY: forwarded to the caller's obligation on `out_bytes`.
        let buffer = unsafe { slice::from_raw_parts_mut(out_bytes, capacity as usize) };
        let written = handle.world.read_component(entity, component, buffer)?;

        // SAFETY: forwarded to the caller's obligation on `out_written`.
        unsafe { write_out(out_written, written, "out_written") }
    })
}

/// Writes `len` bytes into one entity's component at `offset`, and publishes the change.
///
/// **Refused unless the engine can vouch for the bytes**: the component must either have been
/// registered through the component API — whose contract is already plain data — or the write must
/// lie entirely inside a field the engine described, where every bit pattern is a valid value.
/// Anything else reports `ComponentNotWritable`, because a component with a handle, a `Vec` or a
/// niche-optimized integer in it is not bytes, and writing over one is undefined behavior reached
/// from a text box.
///
/// The change is published through Bevy's change detection, so a transform edited here propagates
/// exactly as one written by a system does.
///
/// # Safety
///
/// See [`abyss_world_create`]; `bytes` must be valid for reading `len` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_entity_component_write(
    world: *mut AbyssWorldHandle,
    entity: u64,
    component: u32,
    offset: u32,
    bytes: *const u8,
    len: u32,
) -> i32 {
    guard(|| {
        // SAFETY: forwarded to the caller's obligations.
        let handle = unsafe { world_mut(world) }?;

        if bytes.is_null() && len > 0 {
            return Err(AbyssError::NullArgument("bytes"));
        }

        // SAFETY: forwarded to the caller's obligation on `bytes`. The empty case takes the
        // borrowed-empty path, because `from_raw_parts` rejects null even for a zero length.
        let payload: &[u8] =
            if len == 0 { &[] } else { unsafe { slice::from_raw_parts(bytes, len as usize) } };

        handle.world.write_component(entity, component, offset, payload)
    })
}

/// The host's per-frame callback, invoked once per Bevy frame while [`abyss_app_run`] is running;
/// and its fixed-step callback, once per step of the fixed clock.
///
/// Receives the `user_data` given to [`abyss_app_run`] and the frame's time: the game's clock and
/// the real seconds since the previous frame, or in a fixed step the step (see
/// [`abyss_core::time::FrameTime`]), valid for the call. Returning non-zero asks the loop to end
/// after this frame.
pub type AbyssFrameCallback =
    extern "C" fn(user_data: *mut c_void, time: *const abyss_core::time::FrameTime) -> i32;

/// Hands the frame loop to Bevy, calling `frame` once per frame until it or Bevy asks to stop.
///
/// # Why a host would give up its loop
///
/// Because a window is not optional about it. `bevy_winit` installs a runner that takes the thread
/// and does not return it, which is what an event loop is; everything Bevy draws lives inside
/// that. So the host's frame stops being a call it makes and becomes a call it receives, with the
/// same world and the same order of work inside it.
///
/// **The world is usable from inside `frame`**, through this same handle, exactly as it is from a
/// host-driven loop. That is the whole point and it is not free — see `abyss_core::app` for why
/// nothing holds a Rust borrow across the callback, which is what makes the reentrancy sound
/// rather than lucky.
///
/// # This does not return until the loop ends, and then the world is gone
///
/// `App::run` moves the app into the runner and never gives it back, so once this returns the
/// world no longer exists. Every other call on the handle then reports `AppExited` (-29), and
/// [`abyss_world_destroy`] is the only thing left to do with it. That is Bevy's contract for a
/// windowed app rather than a decision made here.
///
/// # The callback runs on this thread
///
/// Bevy runs exclusive systems on the thread driving the schedule, which is the thread that called
/// this. A host with thread affinity does not have to arrange anything.
///
/// # A panic ends it
///
/// A panic in Bevy's frames unwinds out of this call, which fails with [`AbyssError::Panic`] and
/// poisons the world (see *Poisoning*). A panic in a call the host makes from the callback poisons
/// it too: the loop ends after that frame, whatever the callback returned, and this returns
/// [`AbyssError::Poisoned`] saying what the panic was.
///
/// # Fixed steps
///
/// `fixed`, which may be null, is called once for each step of the fixed clock, from inside
/// Bevy's `FixedUpdate`, before that frame's `frame`; its time's `delta` is the step. Every loop
/// has a clock: one that draws nothing is given Bevy's as it starts (see `abyss_core::app::run`).
///
/// # Safety
///
/// * See [`abyss_world_create`].
/// * `frame`, and `fixed` if it is given, must be valid function pointers for the whole life of
///   the loop, and `user_data` must stay valid for the same period. None of them is copied.
/// * The callbacks must not unwind into Rust. A managed host must catch its own exceptions and
///   report them by returning, which is what the C# binding does.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn abyss_app_run(
    world: *mut AbyssWorldHandle,
    frame: Option<AbyssFrameCallback>,
    fixed: Option<AbyssFrameCallback>,
    user_data: *mut c_void,
    out_exit_code: *mut i32,
) -> i32 {
    guard(|| {
        let Some(frame) = frame else {
            return Err(AbyssError::NullArgument("frame"));
        };

        if world.is_null() {
            return Err(AbyssError::NullArgument("world"));
        }

        // SAFETY: the caller guarantees a live handle, and nothing else holds it yet.
        if let Some(panic) = unsafe { (*world).poisoned.clone() } {
            return Err(AbyssError::Poisoned(panic));
        }

        // Reached, as `world_mut` would record it: a panic in Bevy's frames poisons it.
        IN_USE.set(world);

        // The pointer, not a reference: `abyss_core::app::run` must be free to let the host
        // re-enter this handle, and a `&mut AbyssWorldHandle` held across the loop would alias
        // every borrow the host's own FFI calls take.
        let engine = unsafe { &raw mut (*world).world };

        // `user_data` is a bare pointer and so neither `Send` nor `Sync`; the callback is invoked
        // only on the thread driving the schedule, which is this one.
        let host = HostFrame { frame, user_data, world };
        let step = fixed.map(|fixed| HostFrame { frame: fixed, user_data, world });
        let exit = unsafe {
            abyss_core::app::run(
                engine,
                move |time: &abyss_core::time::FrameTime| {
                    // Names the whole binding so the closure captures `HostFrame` rather than its
                    // pointer fields, which is where the `Send + Sync` claim is actually argued.
                    let host = &host;
                    let stop = (host.frame)(host.user_data, time) != 0;

                    // A call the host made from this frame panicked. Bevy must not run another
                    // frame of a world whose state nobody knows, whatever the host says. Read
                    // through the pointer between the host's calls, when none of them holds the
                    // handle.
                    stop || (*host.world).poisoned.is_some()
                },
                step.map(|step| {
                    move |time: &abyss_core::time::FrameTime| {
                        // As the frame's: captured whole, and a poisoned world ends the loop.
                        let step = &step;
                        let stop = (step.frame)(step.user_data, time) != 0;
                        stop || (*step.world).poisoned.is_some()
                    }
                }),
            )
        }?;

        // SAFETY: the loop has ended, so nothing else holds this handle.
        if let Some(panic) = unsafe { (*world).poisoned.clone() } {
            return Err(AbyssError::Poisoned(panic));
        }

        // SAFETY: as above.
        unsafe { write_out(out_exit_code, exit, "out_exit_code") }
    })
}

/// The host callback and its opaque argument, carried into a Bevy system.
///
/// # Safety
///
/// Bevy requires a system to be `Send + Sync`. This is sound because of where it is called rather
/// than what it points at: the frame callback runs only on the thread driving the schedule, which
/// is the thread that called [`abyss_app_run`] and gave the engine this pointer.
#[derive(Clone, Copy)]
struct HostFrame {
    frame: AbyssFrameCallback,
    user_data: *mut c_void,
    /// The handle being run, read between frames for whether a call from the last one poisoned it.
    world: *mut AbyssWorldHandle,
}

// SAFETY: see the type's documentation.
unsafe impl Send for HostFrame {}
// SAFETY: see the type's documentation.
unsafe impl Sync for HostFrame {}
