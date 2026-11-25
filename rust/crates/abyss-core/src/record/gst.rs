//! A video written by GStreamer, Linux's own media framework: the pictures and the sound it is
//! given, encoded by the encoders the system has, into an MP4 or a WebM.
//!
//! # Loaded, never linked
//!
//! GStreamer's libraries are opened as a video is made (`libloading`), as Windows' Media
//! Foundation is, so an editor on a Linux without them still runs, and says what to install when a
//! video is asked for. Of its stable 1.x ABI, only what is called is looked up, and two of its
//! structures are read and written where its headers lay them out on a 64-bit system: a buffer's
//! times (`gst/gstbuffer.h`, `struct _GstBuffer`, after its 64-byte `GstMiniObject` and its pool)
//! and a message's type (`gst/gstmessage.h`, `struct _GstMessage`, after its mini object).
//!
//! # Which encoders
//!
//! The first pipeline that starts, of:
//!
//! 1. **An MP4 of H.264 and AAC**, as Windows and macOS write: H.264 on the GPU where GStreamer
//!    reaches an encoder there (VA-API's `vah264enc`, `vah264lpenc` or the older `vaapih264enc`,
//!    NVIDIA's `nvh264enc`), or else Cisco's OpenH264 (`openh264enc`); AAC by FFmpeg's encoder
//!    through `avenc_aac`, or `voaacenc`, or `fdkaacenc`. Never x264's encoder, which is GPL.
//! 2. **A WebM of VP9 and Opus** (`vp9enc`, `opusenc`), from GStreamer's good and base plugins,
//!    which a desktop's GStreamer has where it has no H.264 encoder: a Steam Deck's, say.
//! 3. **A WebM of VP8 and Vorbis**, where VP9 or Opus is missing.
//!
//! A WebM's file takes its own extension in place of the one asked for ([`VideoWriter::path`]).
//!
//! # Pictures and sound
//!
//! Pictures are given as NV12 in the numbers [`VideoSpec::matrix`] picks, as Windows' encoders are
//! ([`nv12`]), their colorimetry said in their caps; sound as two channels of sixteen-bit samples.
//! Each buffer is given its time by how many came before it, in nanoseconds. Neither source holds
//! back what it is given, so pictures and sound arriving far apart wait in the pipeline for each
//! other rather than one stopping the thread that gives the other.

#[cfg(not(target_pointer_width = "64"))]
compile_error!("a buffer's times are written where a 64-bit GStreamer keeps them");

use std::ffi::{CStr, CString, c_char, c_int, c_uint, c_void};
use std::os::unix::ffi::OsStrExt;
use std::path::{Path, PathBuf};
use std::ptr::null_mut;
use std::sync::OnceLock;

use super::{Matrix, SoundSpec, VideoSpec, nv12};
use crate::error::{AbyssError, AbyssResult};

type Ptr = *mut c_void;

/// GLib's error: its message, after its domain and code (`glib/gerror.h`).
#[repr(C)]
pub(super) struct GError {
    domain: u32,
    code: c_int,
    message: *mut c_char,
}

/// Where a buffer keeps its presentation time, its decoding time and its duration.
const BUFFER_PTS: usize = 72;
const BUFFER_DTS: usize = 80;
const BUFFER_DURATION: usize = 88;

/// Where a message keeps its type.
const MESSAGE_TYPE: usize = 64;

/// GStreamer's `GstState`s this asks for, its `GstStateChangeReturn` for a failure, its
/// `GstMessageType`s for the end of a stream and an error, and its `GST_CLOCK_TIME_NONE`.
const STATE_NULL: c_int = 1;
const STATE_PLAYING: c_int = 4;
const STATE_CHANGE_FAILURE: c_int = 0;
const MESSAGE_EOS: c_uint = 1;
const MESSAGE_ERROR: c_uint = 1 << 1;
const CLOCK_TIME_NONE: u64 = u64::MAX;

/// How long a video may take to be finished once it has been given everything: a slow encoder's
/// last pictures, and the file closed.
const FINISH_WITHIN_NS: u64 = 120_000_000_000;

/// What an editor on a Linux without GStreamer is told.
const NO_GSTREAMER: &str = "videos on Linux are recorded with GStreamer, which is not installed: \
     install it with its base and good plugins (gst-plugins-base and gst-plugins-good on Arch, \
     gstreamer1.0-plugins-base and gstreamer1.0-plugins-good on Ubuntu)";

/// What an editor whose GStreamer has none of the encoders this writes with is told.
const NO_ENCODER: &str = "GStreamer has no encoder a video is recorded with: install its good \
     plugins (gst-plugins-good on Arch, gstreamer1.0-plugins-good on Ubuntu), which write a WebM \
     of VP9";

/// GStreamer's functions this calls, looked up once, and its libraries, kept open for them.
pub(super) struct Gst {
    init_check: unsafe extern "C" fn(*mut c_int, *mut *mut *mut c_char, *mut *mut GError) -> c_int,
    pub(super) parse_launch: unsafe extern "C" fn(*const c_char, *mut *mut GError) -> Ptr,
    pub(super) bin_get_by_name: unsafe extern "C" fn(Ptr, *const c_char) -> Ptr,
    pub(super) set_state: unsafe extern "C" fn(Ptr, c_int) -> c_int,
    get_bus: unsafe extern "C" fn(Ptr) -> Ptr,
    pop_filtered: unsafe extern "C" fn(Ptr, u64, c_uint) -> Ptr,
    parse_error: unsafe extern "C" fn(Ptr, *mut *mut GError, *mut *mut c_char),
    pub(super) mini_object_unref: unsafe extern "C" fn(Ptr),
    pub(super) object_unref: unsafe extern "C" fn(Ptr),
    buffer_new_allocate: unsafe extern "C" fn(Ptr, usize, Ptr) -> Ptr,
    buffer_fill: unsafe extern "C" fn(Ptr, usize, *const c_void, usize) -> usize,
    factory_find: unsafe extern "C" fn(*const c_char) -> Ptr,
    push_buffer: unsafe extern "C" fn(Ptr, Ptr) -> c_int,
    end_of_stream: unsafe extern "C" fn(Ptr) -> c_int,
    pub(super) object_set: unsafe extern "C" fn(Ptr, *const c_char, ...),
    error_free: unsafe extern "C" fn(*mut GError),
    free: unsafe extern "C" fn(Ptr),
    _libraries: Vec<libloading::Library>,
}

/// GStreamer, started once for the whole process; why not, where it cannot be.
pub(super) fn gst() -> AbyssResult<&'static Gst> {
    static LOADED: OnceLock<Result<Gst, String>> = OnceLock::new();
    LOADED.get_or_init(load).as_ref().map_err(|why| AbyssError::InvalidRecording(why.clone()))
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
    let open = |name: &str| unsafe { libloading::Library::new(name) }.map_err(|_| NO_GSTREAMER);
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
        factory_find: find(&core, "gst_element_factory_find\0")?,
        push_buffer: find(&app, "gst_app_src_push_buffer\0")?,
        end_of_stream: find(&app, "gst_app_src_end_of_stream\0")?,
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
    pub(super) fn taken(&self, error: *mut GError) -> String {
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
    fn has(&self, name: &str) -> bool {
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
    pub(super) fn error_of(&self, pipeline: Ptr, waiting: u64, end_too: bool) -> Option<String> {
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

/// What a video is made of: its container, the extension its file takes, and how its pictures
/// and its sound are encoded, as pipeline text.
struct Recipe {
    extension: &'static str,
    muxer: &'static str,
    video: String,
    sound: String,
}

/// Every recipe GStreamer has the elements for, best first.
fn recipes(gst: &Gst, spec: VideoSpec, sound: bool) -> Vec<Recipe> {
    let (bits, kilobits, every) = (spec.bitrate, spec.bitrate.div_ceil(1000), spec.fps * 2);
    let threads = std::thread::available_parallelism().map_or(2, usize::from).min(8);
    let mut made = Vec::new();

    let h264 = [
        ("vah264enc", format!("vah264enc bitrate={kilobits} key-int-max={every}")),
        ("vah264lpenc", format!("vah264lpenc bitrate={kilobits} key-int-max={every}")),
        ("vaapih264enc", format!("vaapih264enc bitrate={kilobits} keyframe-period={every}")),
        ("nvh264enc", format!("nvh264enc bitrate={kilobits} gop-size={every}")),
        ("openh264enc", format!("openh264enc bitrate={bits} gop-size={every}")),
    ];
    let aac = ["avenc_aac", "voaacenc", "fdkaacenc"]
        .into_iter()
        .find(|name| gst.has(name))
        .map(|name| format!("{name} bitrate=192000 ! aacparse"));
    if gst.has("mp4mux") && gst.has("h264parse") && (!sound || aac.is_some()) {
        for (name, encoder) in h264 {
            if gst.has(name) {
                made.push(Recipe {
                    extension: "mp4",
                    muxer: "mp4mux",
                    video: format!("{encoder} ! h264parse"),
                    sound: aac.clone().unwrap_or_default(),
                });
            }
        }
    }

    if gst.has("webmmux") {
        let vp9 = format!(
            "vp9enc deadline=1 cpu-used=8 row-mt=true threads={threads} end-usage=vbr \
             target-bitrate={bits} keyframe-max-dist={every} lag-in-frames=0"
        );
        let vp8 = format!(
            "vp8enc deadline=1 cpu-used=8 threads={threads} end-usage=vbr target-bitrate={bits} \
             keyframe-max-dist={every}"
        );
        for (video, encoder, voice, sound_text) in [
            ("vp9enc", vp9, "opusenc", "opusenc bitrate=128000"),
            ("vp8enc", vp8, "vorbisenc", "vorbisenc"),
        ] {
            if gst.has(video) && (!sound || gst.has(voice)) {
                made.push(Recipe {
                    extension: "webm",
                    muxer: "webmmux",
                    video: encoder,
                    sound: sound_text.into(),
                });
            }
        }
    }
    made
}

/// A video being written: pictures given as RGBA, and sound given as two channels of floats, each
/// given its time by how many came before it. Made, written and finished on one thread, as on
/// Windows and macOS.
pub struct VideoWriter {
    gst: &'static Gst,
    pipeline: Ptr,
    pictures_source: Ptr,
    sound_source: Option<(Ptr, SoundSpec)>,
    spec: VideoSpec,
    pictures: u64,
    frames: u64,
    converted: Vec<u8>,
    samples: Vec<u8>,
    path: PathBuf,
}

impl VideoWriter {
    /// Opens a file to write a video of `spec` into, with sound of `sound` where there is any: at
    /// `path`, or beside it with a WebM's extension where it is one ([`path`](Self::path)), a file
    /// there already written over.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidRecording`] for a spec or sound that cannot be made, a Linux without
    /// GStreamer or without an encoder it writes with, or a file that cannot be written.
    pub fn create(path: &Path, spec: VideoSpec, sound: Option<SoundSpec>) -> AbyssResult<Self> {
        spec.check()?;
        if let Some(sound) = sound {
            sound.check()?;
        }
        let gst = gst()?;

        let recipes = recipes(gst, spec, sound.is_some());
        if recipes.is_empty() {
            return Err(AbyssError::InvalidRecording(NO_ENCODER.into()));
        }

        let mut why = String::new();
        for recipe in recipes {
            let written = path.with_extension(recipe.extension);
            let there = written.exists();
            match Self::open(gst, &recipe, &written, spec, sound) {
                Ok((pipeline, pictures_source, sound_source)) => {
                    return Ok(Self {
                        gst,
                        pipeline,
                        pictures_source,
                        sound_source: sound_source.zip(sound),
                        spec,
                        pictures: 0,
                        frames: 0,
                        converted: Vec::new(),
                        samples: Vec::new(),
                        path: written,
                    });
                }
                Err(error) => {
                    // A sink makes its file as it goes to READY, before the encoders upstream of it
                    // do (gstbasesink.c, NULL_TO_READY calls `start`): one that would not start
                    // leaves an empty file, where the next recipe writes beside it.
                    if !there {
                        let _ = std::fs::remove_file(&written);
                    }
                    why = error;
                }
            }
        }
        Err(AbyssError::InvalidRecording(why))
    }

    /// The pipeline of `recipe`, writing `path`, started; its sources of pictures and of sound.
    fn open(
        gst: &Gst,
        recipe: &Recipe,
        path: &Path,
        spec: VideoSpec,
        sound: Option<SoundSpec>,
    ) -> Result<(Ptr, Ptr, Option<Ptr>), String> {
        let colorimetry = match spec.matrix() {
            Matrix::Bt709 => "bt709",
            Matrix::Bt601 => "bt601",
        };
        let mut text = format!(
            "appsrc name=pictures format=time block=false caps=\"video/x-raw,format=NV12,\
             width={},height={},framerate={}/1,pixel-aspect-ratio=1/1,\
             interlace-mode=progressive,colorimetry={colorimetry}\" ! queue ! videoconvert ! {} \
             ! queue ! mux. ",
            spec.width, spec.height, spec.fps, recipe.video
        );
        if let Some(sound) = sound {
            text.push_str(&format!(
                "appsrc name=sound format=time block=false caps=\"audio/x-raw,format=S16LE,\
                 layout=interleaved,rate={},channels=2,channel-mask=(bitmask)0x3\" ! queue ! \
                 audioconvert ! audioresample ! {} ! queue ! mux. ",
                sound.rate, recipe.sound
            ));
        }
        text.push_str(&format!("{} name=mux ! filesink name=file", recipe.muxer));
        let text = CString::new(text).map_err(|_| "a pipeline of text with a nul".to_string())?;
        let location = CString::new(path.as_os_str().as_bytes())
            .map_err(|_| format!("{} is not a path GStreamer can name", path.display()))?;

        // SAFETY: GStreamer's own calls, each on what it made; whatever is taken is let go of on
        // every way out.
        unsafe {
            let mut error = null_mut();
            let pipeline = (gst.parse_launch)(text.as_ptr(), &mut error);
            if !error.is_null() {
                if !pipeline.is_null() {
                    (gst.object_unref)(pipeline);
                }
                return Err(gst.taken(error));
            }
            if pipeline.is_null() {
                return Err("GStreamer made no pipeline".into());
            }

            let file = (gst.bin_get_by_name)(pipeline, c"file".as_ptr());
            (gst.object_set)(file, c"location".as_ptr(), location.as_ptr(), null_mut::<c_char>());
            (gst.object_unref)(file);
            let pictures = (gst.bin_get_by_name)(pipeline, c"pictures".as_ptr());
            let sound = sound.map(|_| (gst.bin_get_by_name)(pipeline, c"sound".as_ptr()));

            let let_go = |why: String| {
                (gst.set_state)(pipeline, STATE_NULL);
                (gst.object_unref)(pictures);
                if let Some(sound) = sound {
                    (gst.object_unref)(sound);
                }
                (gst.object_unref)(pipeline);
                why
            };
            if (gst.set_state)(pipeline, STATE_PLAYING) == STATE_CHANGE_FAILURE {
                let why =
                    gst.error_of(pipeline, 0, false).unwrap_or_else(|| "it did not start".into());
                return Err(let_go(format!("{} could not be written: {why}", path.display())));
            }
            Ok((pipeline, pictures, sound))
        }
    }

    /// How many pictures it has been given.
    pub fn pictures(&self) -> u64 {
        self.pictures
    }

    /// Its spec.
    pub fn spec(&self) -> VideoSpec {
        self.spec
    }

    /// Where it is written: where it was asked to be, or beside it with `.webm` for a WebM.
    pub fn path(&self) -> &Path {
        &self.path
    }

    /// Writes the next picture: `rgba`, the video's size from the top left, `stride` bytes a row.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidRecording`] for fewer bytes than the picture, or a pipeline that
    /// refuses it.
    pub fn picture(&mut self, rgba: &[u8], stride: usize) -> AbyssResult<()> {
        let (width, height) = (self.spec.width as usize, self.spec.height as usize);
        if stride < width * 4 || rgba.len() < stride * (height - 1) + width * 4 {
            return Err(AbyssError::InvalidRecording(format!(
                "a picture of {width} by {height} was given {} bytes, {stride} a row",
                rgba.len()
            )));
        }

        nv12(
            rgba,
            stride,
            self.spec.width,
            self.spec.height,
            self.spec.matrix(),
            &mut self.converted,
        );
        let fps = u128::from(self.spec.fps);
        let at = |index: u64| (u128::from(index) * 1_000_000_000 / fps) as u64;
        let (time, duration) = (at(self.pictures), at(self.pictures + 1) - at(self.pictures));
        self.push(self.pictures_source, &self.converted, time, duration)?;
        self.pictures += 1;
        Ok(())
    }

    /// Writes the next run of sound: frames of two channels, each between -1 and 1. Nothing where
    /// the video has no sound.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidRecording`] for a pipeline that refuses it.
    pub fn sound(&mut self, frames: &[[f32; 2]]) -> AbyssResult<()> {
        let Some((source, spec)) = self.sound_source else {
            return Ok(());
        };
        if frames.is_empty() {
            return Ok(());
        }

        let mut samples = std::mem::take(&mut self.samples);
        samples.clear();
        for frame in frames {
            for channel in frame {
                #[allow(clippy::cast_possible_truncation, reason = "held between -1 and 1")]
                let sample = (channel.clamp(-1.0, 1.0) * 32767.0).round() as i16;
                samples.extend_from_slice(&sample.to_le_bytes());
            }
        }

        let at = |frames: u64| (u128::from(frames) * 1_000_000_000 / u128::from(spec.rate)) as u64;
        let end = self.frames + frames.len() as u64;
        let pushed = self.push(source, &samples, at(self.frames), at(end) - at(self.frames));
        self.samples = samples;
        pushed?;
        self.frames = end;
        Ok(())
    }

    /// Hands `bytes` to `source` as one buffer, at `time` for `duration` nanoseconds.
    fn push(&self, source: Ptr, bytes: &[u8], time: u64, duration: u64) -> AbyssResult<()> {
        let gst = self.gst;
        // SAFETY: a buffer GStreamer makes as large as the bytes, filled, timed where its
        // structure keeps its times, and given to the source, which takes it.
        let flow = unsafe {
            let buffer = (gst.buffer_new_allocate)(null_mut(), bytes.len(), null_mut());
            if buffer.is_null() {
                return Err(AbyssError::InvalidRecording(format!(
                    "GStreamer could not hold {} bytes",
                    bytes.len()
                )));
            }
            (gst.buffer_fill)(buffer, 0, bytes.as_ptr().cast(), bytes.len());
            let at = buffer.cast::<u8>();
            at.add(BUFFER_PTS).cast::<u64>().write_unaligned(time);
            at.add(BUFFER_DTS).cast::<u64>().write_unaligned(CLOCK_TIME_NONE);
            at.add(BUFFER_DURATION).cast::<u64>().write_unaligned(duration);
            (gst.push_buffer)(source, buffer)
        };
        if flow != 0 {
            let why = gst
                .error_of(self.pipeline, 0, false)
                .unwrap_or_else(|| format!("GStreamer refused it ({flow})"));
            return Err(AbyssError::InvalidRecording(why));
        }
        Ok(())
    }

    /// Finishes the file, which is not a video until then: what is given so far encoded and
    /// written, and the file closed.
    ///
    /// # Errors
    ///
    /// [`AbyssError::InvalidRecording`] for a video given no pictures, or one GStreamer could not
    /// finish.
    pub fn finish(self) -> AbyssResult<()> {
        if self.pictures == 0 {
            return Err(AbyssError::InvalidRecording(
                "a video of no pictures is not written".into(),
            ));
        }
        let gst = self.gst;
        // SAFETY: the sources of a pipeline GStreamer made, each ended once.
        unsafe {
            (gst.end_of_stream)(self.pictures_source);
            if let Some((sound, _)) = self.sound_source {
                (gst.end_of_stream)(sound);
            }
        }
        match gst.error_of(self.pipeline, FINISH_WITHIN_NS, true) {
            Some(why) => Err(AbyssError::InvalidRecording(why)),
            None => Ok(()),
        }
    }
}

impl Drop for VideoWriter {
    fn drop(&mut self) {
        let gst = self.gst;
        // SAFETY: what `open` took, let go of once.
        unsafe {
            (gst.set_state)(self.pipeline, STATE_NULL);
            (gst.object_unref)(self.pictures_source);
            if let Some((sound, _)) = self.sound_source {
                (gst.object_unref)(sound);
            }
            (gst.object_unref)(self.pipeline);
        }
    }
}
