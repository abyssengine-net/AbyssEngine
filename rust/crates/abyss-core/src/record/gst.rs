//! A video written by GStreamer, Linux's standard media framework: the frames and sound it is
//! given, encoded with the system's encoders into an MP4 or a WebM.
//!
//! # Loaded, never linked
//!
//! GStreamer's libraries are opened when a video is made (`crate::gstreamer`), as Windows' Media
//! Foundation is, so an editor on a Linux without them still runs, and says what to install when
//! a video is requested.
//!
//! # Which encoders
//!
//! The first pipeline that starts, of:
//!
//! 1. **An MP4 of H.264 and AAC**, as on Windows and macOS: H.264 on the GPU where GStreamer has
//!    an encoder for it (VA-API's `vah264enc`, `vah264lpenc` or the older `vaapih264enc`,
//!    NVIDIA's `nvh264enc`), otherwise Cisco's OpenH264 (`openh264enc`); AAC by FFmpeg's encoder
//!    through `avenc_aac`, or `voaacenc`, or `fdkaacenc`. Never x264, which is GPL.
//! 2. **A WebM of VP9 and Opus** (`vp9enc`, `opusenc`), from GStreamer's good and base plugins,
//!    which a desktop's GStreamer has where it lacks an H.264 encoder (a Steam Deck's, say).
//! 3. **A WebM of VP8 and Vorbis**, where VP9 or Opus is missing.
//!
//! A WebM file takes its own extension in place of the requested one ([`VideoWriter::path`]).
//!
//! # Frames and sound
//!
//! Frames are given as NV12 with the coefficients [`VideoSpec::matrix`] picks, as for Windows'
//! encoders ([`nv12`]), their colorimetry stated in their caps; sound as two channels of 16-bit
//! samples. Each buffer's timestamp comes from how many came before it, in nanoseconds. Neither
//! source holds back what it is given, so frames and sound arriving far apart wait in the pipeline
//! for each other rather than one blocking the thread feeding the other.

use std::ffi::{CString, c_char};
use std::os::unix::ffi::OsStrExt;
use std::path::{Path, PathBuf};
use std::ptr::null_mut;

use super::{Matrix, SoundSpec, VideoSpec, nv12};
use crate::error::{AbyssError, AbyssResult};
use crate::gstreamer::{
    BUFFER_DTS, BUFFER_DURATION, BUFFER_PTS, CLOCK_TIME_NONE, Gst, MISSING, Ptr,
    STATE_CHANGE_FAILURE, STATE_NULL, STATE_PLAYING,
};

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

/// GStreamer, started once for the whole process (`crate::gstreamer`); why not, where it cannot be.
pub(super) fn gst() -> AbyssResult<&'static Gst> {
    crate::gstreamer::gst().map_err(|why| {
        AbyssError::InvalidRecording(if why == MISSING { NO_GSTREAMER.into() } else { why })
    })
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
