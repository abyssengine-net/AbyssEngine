//! GStreamer, Linux's standard media framework: what the editor records a video with
//! (`crate::record`) and what a game plays one with (`crate::video`).
//!
//! # Loaded, never linked
//!
//! GStreamer's libraries are opened as a video is first made or played (`libloading`), as Windows'
//! Media Foundation is, so an engine on a Linux without them still runs, and says what to install
//! when a video is asked for. Of its stable 1.x ABI, only what is called is looked up, and three of
//! its structures are read and written where its headers lay them out on a 64-bit system: a
//! buffer's timestamps (`gst/gstbuffer.h`, `struct _GstBuffer`, after its 64-byte `GstMiniObject`
//! and its pool), a message's type (`gst/gstmessage.h`, `struct _GstMessage`, after its mini
//! object), and a buffer's bytes as mapped (`gst/gstmemory.h`, `GstMapInfo`).

#![cfg_attr(
    not(all(feature = "editor", feature = "video")),
    allow(dead_code, reason = "the recorder and a game's videos each call some of it")
)]

#[cfg(not(target_pointer_width = "64"))]
compile_error!("a buffer's times are read and written where a 64-bit GStreamer keeps them");

use std::ffi::{CStr, CString, c_char, c_int, c_uint, c_void};
use std::ptr::null_mut;
use std::sync::OnceLock;

pub(crate) type Ptr = *mut c_void;

/// GLib's error: its message, after its domain and code (`glib/gerror.h`).
#[repr(C)]
pub(crate) struct GError {
    domain: u32,
    code: c_int,
    message: *mut c_char,
}

/// `GstMapInfo`, a buffer's bytes as mapped, as `gst/gstmemory.h` lays it out.
#[repr(C)]
pub(crate) struct MapInfo {
    memory: Ptr,
    flags: c_int,
    pub(crate) data: *mut u8,
    pub(crate) size: usize,
    maxsize: usize,
    user_data: [Ptr; 4],
    reserved: [Ptr; 4],
}

/// Where a buffer keeps its presentation time, its decoding time and its duration.
pub(crate) const BUFFER_PTS: usize = 72;
pub(crate) const BUFFER_DTS: usize = 80;
pub(crate) const BUFFER_DURATION: usize = 88;

/// Where a message keeps its type.
const MESSAGE_TYPE: usize = 64;

/// GStreamer's `GstState`s this asks for, its `GstStateChangeReturn` for a failure, its
/// `GstMessageType`s for the end of a stream and an error, its `GST_CLOCK_TIME_NONE`, and its
/// `GST_MAP_READ`.
pub(crate) const STATE_NULL: c_int = 1;
pub(crate) const STATE_PLAYING: c_int = 4;
pub(crate) const STATE_CHANGE_FAILURE: c_int = 0;
const MESSAGE_EOS: c_uint = 1;
const MESSAGE_ERROR: c_uint = 1 << 1;
pub(crate) const CLOCK_TIME_NONE: u64 = u64::MAX;
pub(crate) const MAP_READ: c_int = 1;

/// What loading says where GStreamer's libraries are not there.
pub(crate) const MISSING: &str = "GStreamer is not installed";

/// GStreamer's functions this calls, looked up once, and its libraries, kept open for them.
pub(crate) struct Gst {
    init_check: unsafe extern "C" fn(*mut c_int, *mut *mut *mut c_char, *mut *mut GError) -> c_int,
    pub(crate) parse_launch: unsafe extern "C" fn(*const c_char, *mut *mut GError) -> Ptr,
    pub(crate) bin_get_by_name: unsafe extern "C" fn(Ptr, *const c_char) -> Ptr,
    pub(crate) set_state: unsafe extern "C" fn(Ptr, c_int) -> c_int,
    get_bus: unsafe extern "C" fn(Ptr) -> Ptr,
    pop_filtered: unsafe extern "C" fn(Ptr, u64, c_uint) -> Ptr,
    parse_error: unsafe extern "C" fn(Ptr, *mut *mut GError, *mut *mut c_char),
    pub(crate) mini_object_unref: unsafe extern "C" fn(Ptr),
    pub(crate) object_unref: unsafe extern "C" fn(Ptr),
    pub(crate) buffer_new_allocate: unsafe extern "C" fn(Ptr, usize, Ptr) -> Ptr,
    pub(crate) buffer_fill: unsafe extern "C" fn(Ptr, usize, *const c_void, usize) -> usize,
    pub(crate) buffer_map: unsafe extern "C" fn(Ptr, *mut MapInfo, c_int) -> c_int,
    pub(crate) buffer_unmap: unsafe extern "C" fn(Ptr, *mut MapInfo),
    pub(crate) sample_get_buffer: unsafe extern "C" fn(Ptr) -> Ptr,
    pub(crate) sample_get_caps: unsafe extern "C" fn(Ptr) -> Ptr,
    pub(crate) caps_get_structure: unsafe extern "C" fn(Ptr, c_uint) -> Ptr,
    pub(crate) structure_get_int: unsafe extern "C" fn(Ptr, *const c_char, *mut c_int) -> c_int,
    factory_find: unsafe extern "C" fn(*const c_char) -> Ptr,
    pub(crate) push_buffer: unsafe extern "C" fn(Ptr, Ptr) -> c_int,
    pub(crate) end_of_stream: unsafe extern "C" fn(Ptr) -> c_int,
    pub(crate) try_pull_sample: unsafe extern "C" fn(Ptr, u64) -> Ptr,
    pub(crate) sink_is_eos: unsafe extern "C" fn(Ptr) -> c_int,
    pub(crate) object_set: unsafe extern "C" fn(Ptr, *const c_char, ...),
    error_free: unsafe extern "C" fn(*mut GError),
    free: unsafe extern "C" fn(Ptr),
    _libraries: Vec<libloading::Library>,
}

/// GStreamer, started once for the whole process; why not, where it cannot be: [`MISSING`] where
/// it is not installed.
pub(crate) fn gst() -> Result<&'static Gst, String> {
    static LOADED: OnceLock<Result<Gst, String>> = OnceLock::new();
    LOADED.get_or_init(load).as_ref().map_err(Clone::clone)
}

/// A function of `library`'s, by its name with its nul.
fn find<T: Copy>(library: &libloading::Library, name: &str) -> Result<T, String> {
    // SAFETY: each is looked up as the type GStreamer's and GLib's headers declare it.
    let symbol: libloading::Symbol<T> = unsafe { library.get(name.as_bytes()) }
        .map_err(|error| format!("GStreamer has no {}: {error}", name.trim_end_matches('\0')))?;
    Ok(*symbol)
}

fn load() -> Result<Gst, String> {
    // SAFETY: GLib's and GStreamer's libraries, whose loading runs no code of the caller's.
    let open = |name: &str| unsafe { libloading::Library::new(name) }.map_err(|_| MISSING);
    let glib = open("libglib-2.0.so.0")?;
    let gobject = open("libgobject-2.0.so.0")?;
    let core = open("libgstreamer-1.0.so.0")?;
    let app = open("libgstapp-1.0.so.0")?;

    let gst = Gst {
        init_check: find(&core, "gst_init_check\0")?,
        parse_launch: find(&core, "gst_parse_launch\0")?,
        bin_get_by_name: find(&core, "gst_bin_get_by_name\0")?,
        set_state: find(&core, "gst_element_set_state\0")?,
        get_bus: find(&core, "gst_element_get_bus\0")?,
        pop_filtered: find(&core, "gst_bus_timed_pop_filtered\0")?,
        parse_error: find(&core, "gst_message_parse_error\0")?,
        mini_object_unref: find(&core, "gst_mini_object_unref\0")?,
        object_unref: find(&core, "gst_object_unref\0")?,
        buffer_new_allocate: find(&core, "gst_buffer_new_allocate\0")?,
        buffer_fill: find(&core, "gst_buffer_fill\0")?,
        buffer_map: find(&core, "gst_buffer_map\0")?,
        buffer_unmap: find(&core, "gst_buffer_unmap\0")?,
        sample_get_buffer: find(&core, "gst_sample_get_buffer\0")?,
        sample_get_caps: find(&core, "gst_sample_get_caps\0")?,
        caps_get_structure: find(&core, "gst_caps_get_structure\0")?,
        structure_get_int: find(&core, "gst_structure_get_int\0")?,
        factory_find: find(&core, "gst_element_factory_find\0")?,
        push_buffer: find(&app, "gst_app_src_push_buffer\0")?,
        end_of_stream: find(&app, "gst_app_src_end_of_stream\0")?,
        try_pull_sample: find(&app, "gst_app_sink_try_pull_sample\0")?,
        sink_is_eos: find(&app, "gst_app_sink_is_eos\0")?,
        object_set: find(&gobject, "g_object_set\0")?,
        error_free: find(&glib, "g_error_free\0")?,
        free: find(&glib, "g_free\0")?,
        _libraries: vec![glib, gobject, core, app],
    };

    let mut error = null_mut();
    // SAFETY: no arguments; safe to call from any thread, and again.
    if unsafe { (gst.init_check)(null_mut(), null_mut(), &mut error) } == 0 {
        return Err(format!("GStreamer did not start: {}", gst.taken(error)));
    }
    Ok(gst)
}

impl Gst {
    /// An error's message, the error let go of.
    pub(crate) fn taken(&self, error: *mut GError) -> String {
        if error.is_null() {
            return "it did not say why".into();
        }
        // SAFETY: an error GLib made, its message a nul-terminated string or none.
        unsafe {
            let message = (*error).message;
            let said = if message.is_null() {
                "it did not say why".into()
            } else {
                CStr::from_ptr(message).to_string_lossy().into_owned()
            };
            (self.error_free)(error);
            said
        }
    }

    /// Whether GStreamer has an element of `name`.
    pub(crate) fn has(&self, name: &str) -> bool {
        let Ok(name) = CString::new(name) else {
            return false;
        };
        // SAFETY: a nul-terminated name; the factory found is let go of.
        unsafe {
            let factory = (self.factory_find)(name.as_ptr());
            if factory.is_null() {
                return false;
            }
            (self.object_unref)(factory);
            true
        }
    }

    /// The error a pipeline's bus holds, or `waiting` nanoseconds' wait for one; the end of its
    /// stream, where it ended instead, is none.
    pub(crate) fn error_of(&self, pipeline: Ptr, waiting: u64, end_too: bool) -> Option<String> {
        // SAFETY: a pipeline GStreamer made; what is taken of its bus is let go of.
        unsafe {
            let bus = (self.get_bus)(pipeline);
            if bus.is_null() {
                return Some("its pipeline has no bus".into());
            }
            let wanted = if end_too { MESSAGE_ERROR | MESSAGE_EOS } else { MESSAGE_ERROR };
            let message = (self.pop_filtered)(bus, waiting, wanted);
            (self.object_unref)(bus);
            if message.is_null() {
                return end_too.then(|| "it was not finished in time".into());
            }

            let kind = message.cast::<u8>().add(MESSAGE_TYPE).cast::<c_uint>().read_unaligned();
            let error = if kind & MESSAGE_ERROR != 0 {
                let mut error = null_mut();
                let mut debug = null_mut();
                (self.parse_error)(message, &mut error, &mut debug);
                if !debug.is_null() {
                    (self.free)(debug.cast());
                }
                Some(self.taken(error))
            } else {
                None
            };
            (self.mini_object_unref)(message);
            error
        }
    }
}
