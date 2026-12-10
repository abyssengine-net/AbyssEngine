//! GStreamer's decoders, Linux's own: the engine reads the MP4 itself (`demux`) and hands each
//! track's encoded samples to a small pipeline of its own, `appsrc ! decodebin ! convert ! appsink`,
//! which GStreamer fills with whichever decoder the system has - VA-API's on the GPU, FFmpeg's
//! (`gst-libav`), Cisco's OpenH264 - and takes back pictures as NV12 and sound as floats at the
//! track's own channels and rate.
//!
//! # A pipeline a track
//!
//! One pipeline for every track would have GStreamer's demuxer push each track as fast as the
//! slowest one is read, and a sound track nobody hears is never read; so each track has its own,
//! and a sound track's is made as it is first heard. A seek starts a track's pipeline again from the
//! sample its decoder starts at, rather than asking GStreamer to seek, which a source fed sample by
//! sample cannot do.
//!
//! # As much as it takes
//!
//! A decoder gives a picture only once it has those it is made from, and FFmpeg's, decoding several
//! pictures at once on as many threads, holds as many back. So a track is given samples while it
//! gives nothing: a few ahead of what it gave at once, and one more each time it keeps nothing back
//! for a moment. Its sink holds only a few of what it gave, so a decoder ahead of what is taken
//! waits rather than filling memory.
//!
//! # Times
//!
//! GStreamer's times cannot be before zero, and a sound track's first samples are, as are some
//! pictures shown before the key picture a seek starts at. So each pipeline counts from a second
//! before the first sample it is given ([`Pipeline::base`]).

use std::ffi::{CString, c_int};
use std::ptr::null_mut;
use std::time::{Duration, Instant};

use super::demux::{self, Demuxer};
use super::mp4::samples::TrackSamples;
use super::{Picture, Run, SoundTrack, VideoSource};
use crate::gstreamer::{
    BUFFER_DTS, BUFFER_DURATION, BUFFER_PTS, CLOCK_TIME_NONE, Gst, MAP_READ, MISSING, MapInfo, Ptr,
    STATE_CHANGE_FAILURE, STATE_NULL, STATE_PLAYING,
};

/// What a game on a Linux without GStreamer says.
const NO_GSTREAMER: &str = "videos on Linux play through GStreamer, which is not installed: \
     install it with its base, good and libav plugins (gstreamer1.0-plugins-base, \
     gstreamer1.0-plugins-good and gstreamer1.0-libav on Ubuntu; gst-plugins-base, \
     gst-plugins-good and gst-libav on Arch)";

/// Decoders GStreamer may have for H.264, H.265 and AAC, any of which `decodebin` takes.
const H264: [&str; 6] =
    ["avdec_h264", "openh264dec", "vah264dec", "vaapih264dec", "nvh264dec", "v4l2h264dec"];
const H265: [&str; 5] = ["avdec_h265", "vah265dec", "vaapih265dec", "nvh265dec", "v4l2h265dec"];
const AAC: [&str; 3] = ["avdec_aac", "faad", "fdkaacdec"];

/// Samples a track is given ahead of what it gave before it is given one more only as it keeps
/// nothing back for [`NUDGE`].
const AHEAD: usize = 8;
const NUDGE: Duration = Duration::from_millis(4);

/// How long a track waits for its decoder to give anything at all before it says it stopped.
const STUCK: Duration = Duration::from_secs(10);

/// How far before its first sample a pipeline counts from, in seconds.
const BEFORE: f64 = 1.0;

/// A track's pipeline, fed sample by sample.
struct Pipeline {
    gst: &'static Gst,
    pipeline: Ptr,
    source: Ptr,
    sink: Ptr,
    /// The time a buffer's zero is, in seconds from the movie's start.
    base: f64,
    /// Samples given, and what was taken back.
    given: usize,
    taken: usize,
    ended: bool,
}

/// What a pipeline gave back: its time in seconds from the movie's start, its bytes, and a
/// picture's width and height as its caps say.
struct Given {
    time: f64,
    bytes: Vec<u8>,
    size: (u32, u32),
}

impl Pipeline {
    /// Starts the pipeline `text` describes, counting from `base` seconds.
    fn start(gst: &'static Gst, text: &str, base: f64) -> Result<Self, String> {
        let text = CString::new(text).map_err(|_| "its pipeline could not be described")?;
        // SAFETY: a nul-terminated description; what GStreamer makes is kept, each let go of once
        // as the pipeline drops, or here where it does not start.
        unsafe {
            let mut error = null_mut();
            let pipeline = (gst.parse_launch)(text.as_ptr(), &mut error);
            if !error.is_null() {
                if !pipeline.is_null() {
                    (gst.object_unref)(pipeline);
                }
                return Err(gst.taken(error));
            }
            let source = (gst.bin_get_by_name)(pipeline, c"source".as_ptr());
            let sink = (gst.bin_get_by_name)(pipeline, c"sink".as_ptr());
            if source.is_null() || sink.is_null() {
                for found in [source, sink, pipeline] {
                    if !found.is_null() {
                        (gst.object_unref)(found);
                    }
                }
                return Err("its pipeline has no source or sink".into());
            }
            let made = Self { gst, pipeline, source, sink, base, given: 0, taken: 0, ended: false };
            if (gst.set_state)(pipeline, STATE_PLAYING) == STATE_CHANGE_FAILURE {
                return Err(gst
                    .error_of(pipeline, 0, false)
                    .unwrap_or_else(|| "it did not start".into()));
            }
            Ok(made)
        }
    }

    /// Gives it a sample's `bytes`, shown at `time` for `duration`, in seconds.
    fn give(&mut self, bytes: &[u8], time: f64, duration: f64) -> Result<(), String> {
        let nanos = |seconds: f64| (seconds.max(0.0) * 1e9).round() as u64;
        // SAFETY: a buffer as long as the bytes, filled from them, its times written where
        // GStreamer keeps them (`crate::gstreamer`), then handed to the source, which takes it.
        let flow = unsafe {
            let buffer = (self.gst.buffer_new_allocate)(null_mut(), bytes.len(), null_mut());
            if buffer.is_null() {
                return Err("GStreamer had no room for a sample".into());
            }
            (self.gst.buffer_fill)(buffer, 0, bytes.as_ptr().cast(), bytes.len());
            let at = buffer.cast::<u8>();
            at.add(BUFFER_PTS).cast::<u64>().write_unaligned(nanos(time - self.base));
            at.add(BUFFER_DTS).cast::<u64>().write_unaligned(CLOCK_TIME_NONE);
            at.add(BUFFER_DURATION).cast::<u64>().write_unaligned(nanos(duration));
            (self.gst.push_buffer)(self.source, buffer)
        };
        if flow < 0 {
            return Err(self
                .failure()
                .unwrap_or_else(|| format!("its decoder refused a sample ({flow})")));
        }
        self.given += 1;
        Ok(())
    }

    /// Tells it nothing more comes, once.
    fn end(&mut self) {
        if !self.ended {
            // SAFETY: the source this pipeline holds.
            unsafe { (self.gst.end_of_stream)(self.source) };
            self.ended = true;
        }
    }

    /// What it gave back, waiting `wait` for it; none where it gave nothing in that time.
    fn take(&mut self, wait: Duration) -> Option<Given> {
        // SAFETY: the sink this pipeline holds; the sample taken, its buffer mapped to be read and
        // unmapped, its caps read, and the sample let go of.
        unsafe {
            let sample = (self.gst.try_pull_sample)(self.sink, wait.as_nanos() as u64);
            if sample.is_null() {
                return None;
            }
            let buffer = (self.gst.sample_get_buffer)(sample);
            let mut given = Given { time: self.base, bytes: Vec::new(), size: (0, 0) };
            if !buffer.is_null() {
                let pts = buffer.cast::<u8>().add(BUFFER_PTS).cast::<u64>().read_unaligned();
                if pts != CLOCK_TIME_NONE {
                    given.time = self.base + pts as f64 / 1e9;
                }
                let mut map = std::mem::zeroed::<MapInfo>();
                if (self.gst.buffer_map)(buffer, &mut map, MAP_READ) != 0 {
                    given.bytes = std::slice::from_raw_parts(map.data, map.size).to_vec();
                    (self.gst.buffer_unmap)(buffer, &mut map);
                }
            }
            let caps = (self.gst.sample_get_caps)(sample);
            if !caps.is_null() {
                let structure = (self.gst.caps_get_structure)(caps, 0);
                let (mut width, mut height): (c_int, c_int) = (0, 0);
                if !structure.is_null()
                    && (self.gst.structure_get_int)(structure, c"width".as_ptr(), &mut width) != 0
                    && (self.gst.structure_get_int)(structure, c"height".as_ptr(), &mut height) != 0
                {
                    given.size = (width.max(0) as u32, height.max(0) as u32);
                }
            }
            (self.gst.mini_object_unref)(sample);
            self.taken += 1;
            Some(given)
        }
    }

    /// Whether everything it was given has come out and been taken.
    fn finished(&self) -> bool {
        // SAFETY: the sink this pipeline holds.
        self.ended && unsafe { (self.gst.sink_is_eos)(self.sink) } != 0
    }

    /// Why it failed, where it did.
    fn failure(&self) -> Option<String> {
        self.gst.error_of(self.pipeline, 0, false)
    }
}

impl Drop for Pipeline {
    fn drop(&mut self) {
        // SAFETY: what `start` kept, each let go of once, the pipeline stopped first.
        unsafe {
            (self.gst.set_state)(self.pipeline, STATE_NULL);
            (self.gst.object_unref)(self.source);
            (self.gst.object_unref)(self.sink);
            (self.gst.object_unref)(self.pipeline);
        }
    }
}

/// A track's samples and the pipeline decoding them.
struct Track {
    samples: TrackSamples,
    /// The pipeline's description but where its source's samples' times start.
    text: String,
    next: usize,
    pipeline: Option<Pipeline>,
}

impl Track {
    /// Starts its pipeline again at the sample numbered `at`.
    fn start(&mut self, gst: &'static Gst, at: usize) -> Result<(), String> {
        self.pipeline = None;
        let first = self.samples.samples.get(at).map_or(0.0, |sample| sample.time);
        self.pipeline = Some(Pipeline::start(gst, &self.text, first - BEFORE)?);
        self.next = at;
        Ok(())
    }

    /// The next thing its decoder gives, giving it samples as it takes them; none at its end.
    fn next(&mut self, demuxer: &mut Demuxer) -> Result<Option<Given>, String> {
        let Some(pipeline) = &mut self.pipeline else {
            return Ok(None);
        };
        let started = Instant::now();
        let mut fed_at = Instant::now();
        loop {
            if let Some(given) = pipeline.take(Duration::ZERO) {
                return Ok(Some(given));
            }
            if let Some(why) = pipeline.failure() {
                return Err(why);
            }
            if pipeline.finished() {
                return Ok(None);
            }
            let waiting = pipeline.given.saturating_sub(pipeline.taken);
            if let Some(sample) = self.samples.samples.get(self.next).copied()
                && (waiting < AHEAD || fed_at.elapsed() >= NUDGE)
            {
                let bytes = demuxer.read(&sample)?;
                pipeline.give(&bytes, sample.time, sample.duration)?;
                self.next += 1;
                fed_at = Instant::now();
                continue;
            }
            if self.next >= self.samples.samples.len() {
                pipeline.end();
            }
            if let Some(given) = pipeline.take(Duration::from_millis(2)) {
                return Ok(Some(given));
            }
            if started.elapsed() > STUCK {
                return Err("its decoder stopped giving anything".into());
            }
        }
    }
}

/// A video read by the engine and decoded by GStreamer.
pub(crate) struct Decoder {
    gst: &'static Gst,
    demuxer: Demuxer,
    pictures: Option<Track>,
    size: Option<(u32, u32)>,
    /// Each sound track as it is heard, none for one not decoded, and its track once made.
    tracks: Vec<Option<SoundTrack>>,
    sounds: Vec<Option<Track>>,
    /// Where the last seek went: where a sound track made after it starts.
    at: f64,
}

// SAFETY: GStreamer's objects are counted and may be used from any thread; a source is given and a
// sink taken from on any thread (`gst/app/gstappsrc.c`, `gstappsink.c`, each behind its own lock).
// The decoder is used by one thread at a time, its feed's.
unsafe impl Send for Decoder {}

impl Decoder {
    /// Opens the video at `source` with a pipeline for its pictures; its sound tracks' are made as
    /// each is heard.
    ///
    /// # Errors
    ///
    /// What says why: a Linux without GStreamer or a decoder for its pictures, or a file that
    /// cannot be read.
    pub(crate) fn open(source: &VideoSource, file_channels: &[u16]) -> Result<Self, String> {
        let gst = crate::gstreamer::gst()
            .map_err(|why| if why == MISSING { NO_GSTREAMER.to_string() } else { why })?;
        let demuxer = Demuxer::open(source)?;
        let mut pictures = None;
        let mut size = None;
        if let Some(track) = demuxer.video {
            let samples = demuxer.samples(track)?;
            if !samples.samples.is_empty() {
                let text = picture_pipeline(gst, &samples)?;
                let mut made = Track { samples, text, next: 0, pipeline: None };
                made.start(gst, 0)?;
                pictures = Some(made);
                size = Some(demuxer.info.tracks[track].size);
            }
        }
        let can_hear = AAC.iter().any(|name| gst.has(name));
        let tracks = (0..demuxer.sounds.len())
            .map(|index| {
                let described = demuxer.described(demuxer.sounds[index])?;
                (described.codec == *b"mp4a" && !described.config.is_empty() && can_hear)
                    .then_some(())?;
                demuxer.heard_as(index, file_channels)
            })
            .collect::<Vec<_>>();
        let sounds = tracks.iter().map(|_| None).collect();
        Ok(Self { gst, demuxer, pictures, size, tracks, sounds, at: 0.0 })
    }

    /// Each sound track in the file's order, as it is heard; none for one GStreamer does not
    /// decode.
    pub(crate) fn sound_tracks(&self) -> Vec<Option<SoundTrack>> {
        self.tracks.clone()
    }

    pub(crate) fn picture_size(&self) -> Option<(u32, u32)> {
        self.size
    }

    /// The next picture, as NV12; none at the end.
    ///
    /// # Errors
    ///
    /// Where GStreamer could not decode it, saying why.
    pub(crate) fn picture(&mut self) -> Result<Option<Picture>, String> {
        let Some(pictures) = &mut self.pictures else {
            return Ok(None);
        };
        let Some(given) = pictures.next(&mut self.demuxer)? else {
            return Ok(None);
        };
        nv12_of(given).map(Some)
    }

    /// The next run of the sound track numbered `track`, its pipeline made as it is first asked;
    /// none at its end.
    ///
    /// # Errors
    ///
    /// Where GStreamer could not decode it, saying why.
    pub(crate) fn sound(&mut self, track: usize) -> Result<Option<Run>, String> {
        let Some(heard) = self.tracks.get(track).copied().flatten() else {
            return Ok(None);
        };
        if self.sounds[track].is_none() {
            let samples = self.demuxer.samples(self.demuxer.sounds[track])?;
            let text = sound_pipeline(&samples, heard);
            let mut made = Track { samples, text, next: 0, pipeline: None };
            let at = demux::sound_start(&made.samples, self.at);
            made.start(self.gst, at)?;
            self.sounds[track] = Some(made);
        }
        let Some(sound) = &mut self.sounds[track] else {
            return Ok(None);
        };
        loop {
            let Some(given) = sound.next(&mut self.demuxer)? else {
                return Ok(None);
            };
            let samples = given
                .bytes
                .as_chunks::<4>()
                .0
                .iter()
                .map(|bytes| f32::from_le_bytes(*bytes))
                .collect();
            let run = Run { time: given.time, samples };
            // A run all before the movie's start is passed over for the next.
            if let Some(run) = demux::from_zero(run, usize::from(heard.channels), heard.rate) {
                return Ok(Some(run));
            }
        }
    }

    /// Goes to `seconds` from the start: the pictures' pipeline from the key picture at or before
    /// it, each sound track's from just before it.
    ///
    /// # Errors
    ///
    /// Where a pipeline cannot be started again, saying why.
    pub(crate) fn seek(&mut self, seconds: f64) -> Result<(), String> {
        self.at = seconds;
        if let Some(pictures) = &mut self.pictures {
            let at = pictures.samples.start_for(seconds);
            pictures.start(self.gst, at)?;
        }
        for sound in self.sounds.iter_mut().flatten() {
            let at = demux::sound_start(&sound.samples, seconds);
            sound.start(self.gst, at)?;
        }
        Ok(())
    }
}

/// Bytes as a caps field's buffer: hexadecimal, as GStreamer writes and reads one.
fn hex(bytes: &[u8]) -> String {
    bytes.iter().map(|byte| format!("{byte:02x}")).collect()
}

/// The pipeline the picture track `samples` describes is decoded by.
///
/// # Errors
///
/// Where its pictures are in a codec GStreamer has no decoder for here, saying what to install.
fn picture_pipeline(gst: &Gst, samples: &TrackSamples) -> Result<String, String> {
    let (caps, decoders, name) = match &samples.codec {
        b"avc1" | b"avc3" => (
            format!(
                "video/x-h264,stream-format=(string){},alignment=(string)au",
                String::from_utf8_lossy(&samples.codec).replace("avc1", "avc")
            ),
            &H264[..],
            "H.264",
        ),
        b"hvc1" | b"hev1" => (
            format!(
                "video/x-h265,stream-format=(string){},alignment=(string)au",
                String::from_utf8_lossy(&samples.codec)
            ),
            &H265[..],
            "H.265",
        ),
        other => {
            return Err(format!(
                "its pictures are {}, which GStreamer is not given here: use H.264",
                String::from_utf8_lossy(other)
            ));
        }
    };
    if !decoders.iter().any(|decoder| gst.has(decoder)) {
        return Err(format!(
            "GStreamer has no {name} decoder: install its libav plugins (gstreamer1.0-libav on \
             Ubuntu, gst-libav on Arch)"
        ));
    }
    let data = if samples.config.is_empty() {
        String::new()
    } else {
        format!(",codec_data=(buffer){}", hex(&samples.config))
    };
    Ok(format!(
        "appsrc name=source format=time caps=\"{caps}{data}\" ! decodebin ! videoconvert ! \
         video/x-raw,format=NV12 ! appsink name=sink sync=false max-buffers=4"
    ))
}

/// The pipeline the AAC sound track `samples` describes is decoded by, into floats at `heard`'s
/// channels and rate.
fn sound_pipeline(samples: &TrackSamples, heard: SoundTrack) -> String {
    let SoundTrack { channels, rate } = heard;
    format!(
        "appsrc name=source format=time caps=\"audio/mpeg,mpegversion=(int)4,\
         stream-format=(string)raw,codec_data=(buffer){}\" ! decodebin ! audioconvert ! \
         audioresample ! audio/x-raw,format=F32LE,layout=interleaved,channels={channels},\
         rate={rate} ! appsink name=sink sync=false max-buffers=8",
        hex(&samples.config)
    )
}

/// A picture GStreamer gave as NV12 in its own layout - its rows as long as its width rounded up
/// to four, its color plane after its brightness rows rounded up to two (`video/video-info.c`,
/// `fill_planes`) - as tight NV12.
///
/// # Errors
///
/// Where its bytes are fewer than its size needs.
fn nv12_of(given: Given) -> Result<Picture, String> {
    let (width, height) = given.size;
    let (w, h) = (width as usize, height as usize);
    let rows = h.next_multiple_of(2);
    let stride = w.next_multiple_of(4);
    let (cw, ch) = (w.div_ceil(2), h.div_ceil(2));
    if w == 0 || given.bytes.len() < stride * (rows + rows / 2) {
        return Err(format!(
            "GStreamer gave a picture of {} bytes for {width} x {height}",
            given.bytes.len()
        ));
    }
    let mut picture = Picture {
        time: given.time,
        width,
        height,
        luma: Vec::with_capacity(w * h),
        chroma: Vec::with_capacity(cw * ch * 2),
    };
    for y in 0..h {
        picture.luma.extend_from_slice(&given.bytes[y * stride..y * stride + w]);
    }
    let color = stride * rows;
    for y in 0..ch {
        let start = color + y * stride;
        picture.chroma.extend_from_slice(&given.bytes[start..start + cw * 2]);
    }
    Ok(picture)
}

#[cfg(test)]
mod tests;
